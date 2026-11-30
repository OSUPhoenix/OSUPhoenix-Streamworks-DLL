// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Functions/SubTree/SubTreeEngine.cs           Sub Tree v1.0.2
//
//  The Subscriber Christmas Tree "engine". Every rule lives in the DLL;
//  the Streamer.bot side is a set of one-line calls, and the HTML
//  overlay only draws what it's told.
//
//  ── HOW IT FITS TOGETHER ────────────────────────────────────────────
//
//    Streamer.bot action ──► CPHInline method (1 line)
//                               │
//                               ▼
//                     new SubTreeEngine(CPH).Record()
//                               │
//       ┌──────────────┬────────┴───────┬────────────────┐
//       ▼              ▼                ▼                ▼
//   SubTreeEvents  SubTreeRoster  SubTreeRotation  SubTreeOverlay
//   (read args)    (roster.json)  (who's where)    (WebSocket → HTML)
//
//  ── NEW (1.0.2): Auto() ─────────────────────────────────────────────
//    The script's Execute() calls Auto(), which works out which job this
//    run is from what Streamer.bot passes in. So an action works whether it
//    uses "Execute C# Code" (always runs Execute) or "Execute C# Method".
//
//  ── PUBLIC ENTRY POINTS (one per Streamer.bot action) ───────────────
//    Record()              "Sub Tree - Record" / "Sub Tree - Record Kick"
//                          all 12 sub / resub / gift triggers
//    Rotate()              "Sub Tree - Rotate" timer (every 2 seconds)
//    OverlayRequest()      "Sub Tree - Overlay" (no trigger; the overlay
//                          runs it over the WebSocket)
//    OpenSettings()        "Sub Tree - Settings" (run by hand)
//    ClearRoster()         "Sub Tree - Clear Roster" (new season)
//    AddTestSubscriber()   "Sub Tree - Test Sub" (run by hand)
//    SetTopperFromChat()   optional "!topper santa" command / reward
//    SendState()           re-send everything to the overlay
//
//  Every entry point returns true so the rest of the action carries on.
//
//  ── WHY STATIC STATE ────────────────────────────────────────────────
//  Streamer.bot builds a new engine for each action run, but the DLL
//  stays loaded. Who's in which slot (_rotation) must survive between
//  runs, so it's static. If Streamer.bot restarts, the overlay
//  reconnects, says hello, and the tree is rebuilt from roster.json.
// ═══════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using OSWTools.Data;
using OSWTools.Utilities;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.SubTree
{
    public sealed class SubTreeEngine
    {
        // ── Identity ──────────────────────────────────────────────────
        public const string ToolName      = "Sub Tree";
        public const string ToolVersion   = "1.0.2";
        public const string MinDllVersion = "1.2.0";
        internal const string IntegrationCode = "TREE";

        // ── Streamer.bot names (for the setup guide and log messages) ─
        //  plain hyphens only — em dashes break Enable/DisableAction
        public const string ACTION_RECORD      = "Sub Tree - Record";
        public const string ACTION_RECORD_KICK = "Sub Tree - Record Kick";
        public const string ACTION_ROTATE      = "Sub Tree - Rotate";
        public const string ACTION_OVERLAY     = "Sub Tree - Overlay";
        public const string ACTION_SETTINGS    = "Sub Tree - Settings";

        // ── Timing ────────────────────────────────────────────────────
        private const int FlashCooldownSec     = 4;    // a 50-sub gift bomb flashes once, not 50 times
        private const int SpotlightCooldownSec = 15;   // same person, two events from one purchase

        private static readonly HashSet<string> SubEvents = new HashSet<string>
        {
            "TwitchSub", "TwitchReSub", "TwitchGiftSub", "TwitchGiftBomb",
            "KickSubscription", "KickResubscription", "KickGiftSubscription", "KickMassGiftSubscription",
            "YouTubeNewSponsor", "YouTubeMemberMileStone", "YouTubeMembershipGift", "YouTubeGiftMembershipReceived"
        };

        private static readonly string[] DefaultToppers = { "star", "santa", "tophat" };

        // ── Session state (shared by every action run) ────────────────
        private static readonly SubTreeRotation _rotation = new SubTreeRotation();
        private static readonly object _stateLock = new object();
        private static string[] _overlayToppers = new string[0];   // from the overlay's hello
        private static DateTime _lastFlashUtc   = DateTime.MinValue;
        private static DateTime _lastHelloAskUtc = DateTime.MinValue;   // NEW (1.0.1)
        private const int HelloAskEverySec = 10;                         // NEW (1.0.1)
        private static bool     _declared;

        private readonly IInlineInvokeProxy _cph;
        private readonly OSWLib             _lib;
        private SubTreeConfig               _cfg;   // reloaded after the Settings window saves
        private readonly SubTreeEvents      _events;
        private readonly SubTreeOverlay     _overlay;

        /// <summary>Build a fresh engine per action run. Cheap: wraps CPH and reads config.json.</summary>
        public SubTreeEngine(IInlineInvokeProxy cph)
        {
            if (cph == null) throw new ArgumentNullException("cph");

            _cph     = cph;
            _lib     = new OSWLib(cph, ToolName);
            _cfg     = SubTreeConfig.Load();
            _events  = new SubTreeEvents(cph, _lib);
            _overlay = new SubTreeOverlay(cph);

            lock (_stateLock)
            {
                if (!_declared)
                {
                    var reg = _lib.Register(ToolVersion, MinDllVersion);
                    if (!reg.IsCompatible) _lib.LogWarn(reg.Message);
                    _lib.DeclareInstalled(IntegrationCode, ToolVersion);
                    _declared = true;
                }
            }
        }

        // ═════════════════════════════════════════════════════════════
        //  NEW (1.0.2): AUTO  (what the script's Execute() calls)
        // ═════════════════════════════════════════════════════════════

        /// <summary>
        /// Picks the right job for this run, in this order:
        ///   1. an "op" arg              → the overlay ran us  → OverlayRequest
        ///   2. a sub/resub/gift trigger                       → Record
        ///   3. a timer trigger                                → Rotate
        ///   4. words in the action's name: overlay, rotate, setting,
        ///      test, clear, topper (e.g. "Sub Tree - Rotate Ornaments")
        /// </summary>
        public bool Auto()
        {
            if (Arg("op").Length > 0) return OverlayRequest();

            string source = _events.EventName();
            if (SubEvents.Contains(source)) return Record();
            if (source == "TimedAction")    return Rotate();

            string action = Arg("actionName").ToLowerInvariant();
            if (action.Contains("overlay")) return OverlayRequest();
            if (action.Contains("rotat"))   return Rotate();
            if (action.Contains("setting")) return OpenSettings();
            if (action.Contains("test"))    return AddTestSubscriber();
            if (action.Contains("clear"))   return ClearRoster();
            if (action.Contains("topper"))  return SetTopperFromChat();

            _lib.LogInfo("Execute() couldn't tell what '" + Arg("actionName") + "' (trigger: " +
                         (source.Length > 0 ? source : "none") + ") should do. Use Execute C# Method and " +
                         "pick the method, or put overlay/rotate/settings/test/clear/topper in the action's name.");
            return true;
        }

        // ═════════════════════════════════════════════════════════════
        //  RECORD  (sub / resub / gift triggers)
        // ═════════════════════════════════════════════════════════════

        /// <summary>
        /// Adds everyone the current event was about to the roster, puts them
        /// on the tree (if Spotlight is on) and flashes the lights.
        /// </summary>
        public bool Record()
        {
            string ev = _events.EventName();
            if (!SubEvents.Contains(ev))
            {
                _lib.LogDebug("Record: '" + ev + "' isn't a sub event, nothing to do. " +
                              "Check this action's triggers.");
                return true;
            }

            var people = _events.Read(ev);
            if (people.Count == 0)
            {
                _lib.LogDebug("Record: " + ev + " had nobody to add (anonymous gift?).");
                return true;
            }

            DateTime now = DateTime.UtcNow;
            var spotlight = new List<string>();

            // Everyone is recorded, even if a filter hides them right now.
            // That way turning a platform back on in Settings brings them back.
            foreach (var c in people)
            {
                var up = SubTreeRoster.Upsert(c, now);
                _lib.LogInfo((up.IsNewPerson ? "Added " : "Updated ") + Describe(c));
                if (IsEligible(up.Member)) spotlight.Add(up.Member.Key);
            }

            if (spotlight.Count == 0) return true;

            PushChanges(spotlight, now);
            if (_cfg.Celebrate) Flash(now);
            return true;
        }

        // ═════════════════════════════════════════════════════════════
        //  ROTATE  (timer, every 2 seconds)
        // ═════════════════════════════════════════════════════════════

        /// <summary>Swaps every slot whose time is up. Does nothing until an overlay has said hello.</summary>
        public bool Rotate()
        {
            // CHANGED (1.0.1): no overlay known yet? Ask for a hello every 10 s.
            // This heals the tree after the code is recompiled (or the DLL
            // reloads) while OBS stays connected and never reconnects.
            if (_rotation.SlotCount == 0) { AskForHello(false); return true; }

            var changes = _rotation.Tick(EligibleKeys(), DateTime.UtcNow,
                                         _cfg.RotateEverySeconds, _cfg.RotateJitterSeconds);
            if (changes.Count > 0) _overlay.Slots(changes);
            return true;
        }

        // ═════════════════════════════════════════════════════════════
        //  OVERLAY REQUESTS  (the overlay runs "Sub Tree - Overlay")
        // ═════════════════════════════════════════════════════════════

        public bool OverlayRequest()
        {
            string op = Arg("op").ToLowerInvariant();
            switch (op)
            {
                case "hello":   return Hello();
                case "testsub": return AddTestSubscriber();
                case "flash":   _overlay.Fx("flash"); return true;
                case "chase":   _overlay.Fx("chase"); return true;
                default:
                    _lib.LogWarn("Overlay request with unknown op '" + op + "'.");
                    return true;
            }
        }

        /// <summary>
        /// The overlay just loaded (or reconnected). It tells us how many
        /// ornament slots it has and which toppers exist; we answer with the
        /// full state.
        /// </summary>
        private bool Hello()
        {
            int slots;
            int.TryParse(Arg("slots"), out slots);

            string toppers = Arg("toppers");
            if (toppers.Length > 0)
            {
                lock (_stateLock)
                    _overlayToppers = toppers.Split(',')
                                             .Select(t => t.Trim().ToLowerInvariant())
                                             .Where(t => t.Length > 0).Distinct().ToArray();
            }

            bool reset = _rotation.SetSlotCount(slots);
            _rotation.Sync(EligibleKeys(), DateTime.UtcNow, _cfg.RotateEverySeconds, _cfg.RotateJitterSeconds);

            _lib.LogInfo("Overlay connected: " + slots + " slots" + (reset ? " (tree rebuilt)" : "") +
                         ", " + SubTreeRoster.Count + " people on the roster.");
            SendState();
            return true;
        }

        // ═════════════════════════════════════════════════════════════
        //  MANUAL ACTIONS
        // ═════════════════════════════════════════════════════════════

        /// <summary>Re-sends looks + every slot to the overlay.</summary>
        public bool SendState()
        {
            if (_rotation.SlotCount == 0) return true;
            _overlay.State(_cfg, _rotation.Assignments(), EligibleKeys().Count);
            return true;
        }

        /// <summary>
        /// Adds a pretend subscriber so you can watch the whole flow. Test
        /// people live in memory only: they're never saved, and they disappear
        /// when Streamer.bot restarts or you clear test subs.
        /// </summary>
        public bool AddTestSubscriber()
        {
            var rng = new Random();
            string[] platforms = { "twitch", "twitch", "twitch", "kick", "youtube" };
            string[] names = { "PixelPanda", "NovaKnight", "CozyFox", "Mistletoad", "Tinsel", "Frosty",
                               "Juniper", "Krampus", "Waffles", "Comet", "Blitzen", "Yeti", "Ember", "Sprocket" };
            string tag = Guid.NewGuid().ToString("N").Substring(0, 6);

            var c = new SubTreeCandidate
            {
                Platform = platforms[rng.Next(platforms.Length)],
                UserId   = "test-" + tag,
                Login    = "test" + tag,
                Name     = names[rng.Next(names.Length)] + " (test)",
                Avatar   = "",
                Kind     = (SubTreeKind)rng.Next(4),
                Gifts    = 1
            };

            DateTime now = DateTime.UtcNow;
            var up = SubTreeRoster.Upsert(c, now, isTest: true);
            _lib.LogInfo("Test subscriber added: " + c.Name + " on " + c.Platform + ".");

            PushChanges(new List<string> { up.Member.Key }, now);
            if (_cfg.Celebrate) Flash(now);
            return true;
        }

        public bool ClearTestSubscribers()
        {
            int n = SubTreeRoster.ClearTests();
            _rotation.Sync(EligibleKeys(), DateTime.UtcNow, _cfg.RotateEverySeconds, _cfg.RotateJitterSeconds);
            SendState();
            _lib.LogInfo("Removed " + n + " test subscriber(s).");
            return true;
        }

        /// <summary>New season: forget everyone and empty the tree.</summary>
        public bool ClearRoster()
        {
            int before = SubTreeRoster.Count;
            SubTreeRoster.Clear();
            _rotation.Clear();
            SendState();
            _lib.LogInfo("Roster cleared (" + before + " people removed). The tree is empty.");
            return true;
        }

        /// <summary>
        /// Optional chat command / channel point reward: "!topper santa".
        /// Reads the first word of the input. Only toppers the overlay
        /// actually has are accepted.
        /// </summary>
        public bool SetTopperFromChat()
        {
            string input = Arg("input0");
            if (input.Length == 0) input = Arg("rawInput");
            input = input.Trim().ToLowerInvariant().Split(' ')[0];

            var allowed = AvailableToppers();
            if (input.Length == 0 || !allowed.Contains(input))
            {
                _lib.LogInfo("Topper '" + input + "' isn't available. Choices: " + string.Join(", ", allowed));
                return true;
            }

            _cfg.Topper = input;
            _cfg.Save();
            SendState();
            _lib.LogInfo("Topper changed to " + input + ".");
            return true;
        }

        /// <summary>Opens the Settings window. Save &amp; Close updates the overlay straight away.</summary>
        public bool OpenSettings()
        {
            SubTreeConfig copy = _cfg.Clone();
            string path   = OSWData.GetFilePath(SubTreeConfig.DataFolder, SubTreeConfig.FileName);
            bool   saved  = false;
            string failed = null;

            // The window's Clear / Test buttons call back into the engine.
            // CPH is safe to call from the window's thread.
            var tools = new SubTreeSettingsForm.Tools
            {
                Toppers       = AvailableToppers(),
                OverlayLinked = _rotation.SlotCount > 0,
                RosterSummary = RosterSummary,
                AddTest       = () => AddTestSubscriber(),
                ClearTests    = () => ClearTestSubscribers(),
                ClearRoster   = () => ClearRoster()
            };

            DpiHelper.EnsureDpiAware();
            StaThread.Run(() =>
            {
                Application.EnableVisualStyles();
                try { Application.SetCompatibleTextRenderingDefault(false); }
                catch (InvalidOperationException) { /* already set earlier in this process - fine */ }

                using (var form = new SubTreeSettingsForm(copy, path, tools))
                {
                    form.StartPosition = FormStartPosition.CenterScreen;
                    if (form.ShowDialog() == DialogResult.OK)
                    {
                        try { form.Result.Save(); saved = true; }
                        catch (Exception ex) { failed = ex.Message; }
                    }
                }
            });

            if (failed != null)
                _lib.LogError("Sub Tree settings could not be saved: " + failed);

            if (saved)
            {
                _cfg = SubTreeConfig.Load();
                // Filters may have changed who's eligible, so tidy the slots first.
                _rotation.Sync(EligibleKeys(), DateTime.UtcNow, _cfg.RotateEverySeconds, _cfg.RotateJitterSeconds);
                SendState();
                _lib.LogInfo("Sub Tree settings saved to " + path);
            }
            return saved;
        }

        // ═════════════════════════════════════════════════════════════
        //  HELPERS
        // ═════════════════════════════════════════════════════════════

        /// <summary>Spotlight (or just sync) these people and tell the overlay.</summary>
        private void PushChanges(List<string> keys, DateTime now)
        {
            if (_rotation.SlotCount == 0)
            {
                // CHANGED (1.0.1): was a debug-only log and a silent skip. Now we
                // ask the overlay to say hello; when it does, everyone appears.
                AskForHello(true);
                return;
            }

            var roster  = EligibleKeys();
            var changes = new List<SlotChange>();
            if (_cfg.SpotlightOnEvent)
            {
                foreach (string k in keys)
                    changes.AddRange(_rotation.Spotlight(k, roster, now, _cfg.RotateEverySeconds,
                                                         _cfg.RotateJitterSeconds, SpotlightCooldownSec));
            }
            else
            {
                changes.AddRange(_rotation.Sync(roster, now, _cfg.RotateEverySeconds, _cfg.RotateJitterSeconds));
            }
            _overlay.Slots(changes);
        }

        /// <summary>
        /// NEW (1.0.1): broadcast SubTree_Hello so any open tree overlay
        /// re-introduces itself. Rate-limited so it can't flood the WebSocket.
        /// </summary>
        private void AskForHello(bool logIt)
        {
            DateTime now = DateTime.UtcNow;
            lock (_stateLock)
            {
                if ((now - _lastHelloAskUtc).TotalSeconds < HelloAskEverySec) return;
                _lastHelloAskUtc = now;
            }
            _overlay.RequestHello();
            if (logIt)
                _lib.LogInfo("No tree overlay has said hello yet, so I asked it to. If ornaments still " +
                             "don't appear: is the overlay open, and does the action '" + ACTION_OVERLAY +
                             "' exist (Execute C# Method -> OverlayRequest)?");
        }

        private void Flash(DateTime now)
        {
            lock (_stateLock)
            {
                if ((now - _lastFlashUtc).TotalSeconds < FlashCooldownSec) return;
                _lastFlashUtc = now;
            }
            _overlay.Fx("flash");
        }

        /// <summary>Does this person show on the tree with the current filters?</summary>
        private bool IsEligible(SubTreeMember m)
        {
            if (m.IsTest) return true;

            bool platformOn =
                (m.Platform == "twitch"  && _cfg.TwitchEnabled) ||
                (m.Platform == "kick"    && _cfg.KickEnabled)   ||
                (m.Platform == "youtube" && _cfg.YouTubeEnabled);
            if (!platformOn) return false;

            return (m.IsSub           && _cfg.IncludeNewSubs)
                || (m.IsResub         && _cfg.IncludeResubs)
                || (m.IsGifter        && _cfg.IncludeGifters)
                || (m.IsGiftRecipient && _cfg.IncludeGiftRecipients);
        }

        /// <summary>Keys of everyone who should be on the tree, in roster order.</summary>
        private List<string> EligibleKeys()
        {
            return SubTreeRoster.Snapshot().Where(IsEligible).Select(m => m.Key).ToList();
        }

        private string[] AvailableToppers()
        {
            string[] fromOverlay;
            lock (_stateLock) fromOverlay = _overlayToppers;
            var list = (fromOverlay.Length > 0 ? fromOverlay : DefaultToppers).ToList();
            if (!list.Contains("none")) list.Add("none");
            return list.ToArray();
        }

        private string RosterSummary()
        {
            var by = SubTreeRoster.CountByPlatform();
            Func<string, int> n = p => by.ContainsKey(p) ? by[p] : 0;
            string s = $"{n("twitch")} Twitch, {n("kick")} Kick, {n("youtube")} YouTube";
            int tests = SubTreeRoster.TestCount;
            if (tests > 0) s += $" (+{tests} test)";
            int shown = EligibleKeys().Count;
            int slots = _rotation.SlotCount;
            if (slots > 0)
                s += shown > slots
                    ? $" · {shown} on the tree, rotating through {slots} slots"
                    : $" · {shown} on the tree, {slots - shown} empty slots";
            return s;
        }

        private static string Describe(SubTreeCandidate c)
        {
            string what;
            switch (c.Kind)
            {
                case SubTreeKind.Gifter:        what = "gifter (" + Math.Max(1, c.Gifts) + " gift" + (c.Gifts == 1 ? "" : "s") + ")"; break;
                case SubTreeKind.GiftRecipient: what = "gift recipient"; break;
                case SubTreeKind.Resub:         what = "resub"; break;
                default:                        what = "new sub"; break;
            }
            return Cap(c.Platform) + " " + what + ": " + c.Name + (c.Avatar.Length == 0 ? " (no picture yet)" : "");
        }

        private static string Cap(string p)
        {
            return p == "youtube" ? "YouTube" : (p.Length > 0 ? char.ToUpper(p[0]) + p.Substring(1) : p);
        }

        private string Arg(string name)
        {
            try
            {
                object o;
                if (_cph.TryGetArg(name, out o) && o != null) return o.ToString().Trim();
            }
            catch { }
            return "";
        }
    }
}
