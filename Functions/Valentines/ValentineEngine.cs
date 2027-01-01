// =============================================================================
// OSWTools — Functions/Valentines/ValentineEngine.cs              ★ NEW FILE
//
// All the rules of the Valentines feature. The Streamer.bot side is a few
// one-line calls, so there's little to copy from an exported action.
//
// WHAT A HEART GOES THROUGH
//
//   command or reward
//        │
//        ▼
//   who sent it?  ──►  who is it for?  ──►  is that allowed?
//                                                │
//        ┌───────────────────────────────────────┘
//        ▼
//   pick a message  ──►  save the karma  ──►  drop the heart  ──►  tell chat
//                                                            ──►  update the boards, achievements (★ step 5)
//
//   Any "no" on the way ends in Refuse(): one chat reply and nothing saved. If it
//   came from a Twitch reward, the points go back (★ step 5).
//   The order matters: SAVE first, SHOW second, so the screen
//   never shows a heart that wasn't kept.
//
// ACTIONS (all use the same small script; the action's NAME picks the job)
//   "Valentines - Random"      a random kind
//   "Valentines - Good"        always good
//   "Valentines - Bad"         always bad
//   "Valentines - Love"        how do they feel about you?
//   "Valentines - Opt Out"     stop or start receiving hearts
//   "Valentines - Learn"       First Words triggers: remembers names
//   "Valentines - Check"       run by hand: checks your message list
//   "Valentines - Test"        run by hand: drops a pretend heart
//   "Valentines - Settings"    run by hand: the settings window (★ step 5)
//   "Valentines - Top Given"       show: who gave the most hearts
//   "Valentines - Top Received"    show: who received the most
//   "Valentines - Top Liked"       show: who received the most good hearts
//   "Valentines - Top Neglected"   show: who received the most bad hearts
//   "Valentines - Clear Season"    run by hand: end-of-Valentine's cleanup
//   "Valentines - Undo Clear"      run by hand: brings the cleared season back
//
// WHAT STREAMER.BOT DECIDES
//   Command names, reward names, cooldowns and permissions are all set there.
//   This code never checks which command was used, so rename them freely.
//   (CHANGED 2026-12-22: the cooldown that used to be in here is gone.)
//
// WHY "LEARN" EXISTS
//   A chat command only gives us a NAME. Karma needs the user ID. Twitch can
//   look one up; YouTube and Kick can't, so there we remember everyone who
//   chats. It writes once per person per day, not once per message.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using OSWTools.BotEliminator;
using OSWTools.Functions.Achievements;
using OSWTools.Functions.Events;
using OSWTools.Functions.Karma;
using OSWTools.Utilities;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Valentines
{
    public sealed class ValentineEngine
    {
        public const string ToolName    = "Valentines";
        public const string ToolVersion = "1.0.0";
        internal const string ModuleCode = "VALN";       // for the integration registry

        // ★ step 5. Sent to the Achievement System as "Custom Event" qualifiers.
        // Renaming one breaks achievements that use it, so treat them as permanent.
        private const string AchGiven = "valentine-given", AchGood = "valentine-good", AchBad = "valentine-bad", AchReceived = "valentine-received";
        internal static readonly string[] AchievementQualifiers = { AchGiven, AchGood, AchBad, AchReceived };

        private static bool _declared;
        private static readonly Random _dice = new Random();  // guarded by lock (_dice): Random isn't thread-safe

        private readonly IInlineInvokeProxy _cph;
        private readonly OSWLib             _lib;
        private readonly ValentineConfig    _cfg;
        private readonly KarmaBook          _book;
        private readonly ValentineSeason    _season;    // ★ step 4

        /// <summary>A fresh engine per action run. Cheap: it reads one small file.</summary>
        public ValentineEngine(IInlineInvokeProxy cph)
        {
            if (cph == null) throw new ArgumentNullException("cph");
            _cph  = cph;
            _lib  = new OSWLib(cph, ToolName);
            _cfg  = ValentineConfig.Load(_lib.LogWarn);
            _book = KarmaBook.Open(ToolName, _cfg.ToKarmaRules(), _lib.LogWarn);
            _season = new ValentineSeason(cph, _book);

            if (!_declared) { _declared = true; _lib.DeclareInstalled(ModuleCode, ToolVersion); }
        }

        // ═════════════════════════════════════════════════════════════════════
        //  ENTRY POINTS (they return true so the rest of the action carries on)
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>Picks the job from the action's name. This is what the script calls.</summary>
        public bool Auto()
        {
            // Look at whole words after the dash, so "Valentines" itself, or a
            // word that merely contains "bad", can't confuse it.
            string name = OSWEventArgs.Str(_cph, "actionName");
            var words = name.ToLowerInvariant().Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);

            if (words.Contains("settings"))  return OpenSettings();    // ★ step 5
            // ★ step 4. "undo" before "clear": "Undo Clear" has both words.
            if (words.Contains("undo"))      return UndoClear();
            if (words.Contains("clear"))     return ClearSeason();
            if (words.Contains("given"))     return ShowBoard("valentines-given");
            if (words.Contains("received"))  return ShowBoard("valentines-received");
            if (words.Contains("liked"))     return ShowBoard("valentines-liked");
            if (words.Contains("neglected")) return ShowBoard("valentines-neglected");

            if (words.Contains("random")) return SendRandom();
            if (words.Contains("good"))   return SendGood();
            if (words.Contains("bad"))    return SendBad();
            if (words.Contains("love"))   return Love();
            if (words.Contains("opt"))    return ToggleOptOut();
            if (words.Contains("learn"))  return Learn();
            if (words.Contains("check"))  return CheckMessages();
            if (words.Contains("test"))   return TestHeart();          // ★ step 3

            _lib.LogWarn("The action \"" + name + "\" needs one of these words in its name: Random, Good, Bad, Love, Opt Out, Learn, Check, Test, Given, Received, Liked, Neglected, Clear, Undo or Settings.");
            return true;
        }

        public bool SendRandom() { return Send(null); }
        public bool SendGood()   { return Send(KarmaDeed.Good); }
        public bool SendBad()    { return Send(KarmaDeed.Bad); }

        // ═════════════════════════════════════════════════════════════════════
        //  SEND
        // ═════════════════════════════════════════════════════════════════════

        // LEARNING NOTE: "KarmaDeed?" with a question mark can also be null.
        // Here null means "you choose", which is what random is.
        private bool Send(KarmaDeed? wanted)
        {
            return ForViewer((from, typed) =>
            {
                string to = FirstName(typed);
                if (wanted == KarmaDeed.Bad && !_cfg.AllowBadHearts) return Refuse(_cfg.Msg_NoBad, from, to);

                // ── Who is it for? No name = the whole chat. ─────────────────
                KarmaPerson target = null;
                if (typed.Length > 0)
                {
                    bool several;
                    target = FindTarget(from.Platform, typed, out several);
                    if (several)        return Refuse(_cfg.Msg_TwoFound, from, to);
                    if (target == null) return Refuse(_cfg.Msg_NotFound, from, to);
                    to = target.Name;
                    if (target.GetKey() == from.GetKey()) return Refuse(_cfg.Msg_Self, from, to);
                    if (IsBot(target))                    return Refuse(_cfg.Msg_Bot, from, to);
                    if (ValentineOptOuts.Has(target))     return Refuse(_cfg.Msg_Refused, from, to);
                }

                // ── What does it say? ────────────────────────────────────────
                KarmaDeed kind;
                string message;
                if (!Pick(wanted, out kind, out message))
                {
                    _lib.LogWarn("No message to pick from. Check at least one " + (wanted == null ? "" : wanted + " ") + "message that fits on a heart.");
                    return Refuse(_cfg.Msg_Problem, from, to);
                }

                // ── Save, then show. ─────────────────────────────────────────
                if (target == null)
                {
                    // For everyone: no single person can feel something about it,
                    // so no karma. That also keeps it off the leaderboards.
                    _lib.LogInfo(from.Name + " -> everyone: " + kind + " \"" + message + "\"");
                    Show(message, kind, from.Name, "everyone");      // ★ step 3
                    Say(_cfg.Msg_Everyone, from, "message", message);
                    return true;
                }

                var result = _book.Record(from, target, kind);
                if (!result.Success)
                {
                    _lib.LogError(result.Error);
                    return Refuse(_cfg.Msg_Problem, from, to);
                }

                KarmaChange c = result.Data;
                _lib.LogInfo(from.Name + " -> " + to + ": " + kind + " \"" + message + "\", love " + c.Before.Points + " -> " + c.After.Points + " (" + c.After.Level + ")");

                Show(message, kind, from.Name, to);                  // ★ step 3
                string template = kind == KarmaDeed.Good ? _cfg.Msg_Good : kind == KarmaDeed.Bad ? _cfg.Msg_Bad : _cfg.Msg_Neutral;
                Say(template, from, "message", message, "love", c.After.Points.ToString(),
                    "change", c.PointsMoved.ToString("+0;-0;0"), "level", c.After.Level, "to", to);
                _season.PublishBoards();                             // ★ step 4. Last: chat and the heart shouldn't wait for it
                TellAchievements(from, target, kind);                // ★ step 5
                return true;
            });
        }

        /// <summary>
        /// Picks the kind first, then a message of that kind. Kinds without any
        /// usable message are left out, so random keeps working with one list.
        /// </summary>
        private bool Pick(KarmaDeed? wanted, out KarmaDeed kind, out string message)
        {
            message = "";
            kind = wanted ?? KarmaDeed.Good;

            if (wanted == null)
            {
                var shares = new List<KeyValuePair<KarmaDeed, int>>
                {
                    new KeyValuePair<KarmaDeed, int>(KarmaDeed.Good,    _cfg.RandomGoodShare),
                    new KeyValuePair<KarmaDeed, int>(KarmaDeed.Bad,     _cfg.RandomBadShare),
                    new KeyValuePair<KarmaDeed, int>(KarmaDeed.Neutral, _cfg.RandomNeutralShare)
                }.Where(s => s.Value > 0 && _cfg.Pickable(s.Key).Count > 0).ToList();
                if (shares.Count == 0) return false;

                // Like a raffle: Good holds 40 tickets, Bad 40, Neutral 20. Draw
                // one, then walk along the holders until we reach its owner.
                int ticket = Roll(shares.Sum(s => s.Value));
                foreach (var share in shares)
                {
                    kind = share.Key;
                    if (ticket < share.Value) break;
                    ticket -= share.Value;
                }
            }

            var messages = _cfg.Pickable(kind);
            if (messages.Count == 0) return false;
            message = messages[Roll(messages.Count)];
            return true;
        }

        private static int Roll(int sides) { lock (_dice) return _dice.Next(sides); }

        // ═════════════════════════════════════════════════════════════════════
        //  THE OTHER COMMANDS
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>How the named person feels about the viewer, and the other way around.</summary>
        public bool Love()
        {
            return ForViewer((from, typed) =>
            {
                if (typed.Length == 0) return Refuse(_cfg.Msg_LoveUsage, from, "");

                bool several;
                KarmaPerson target = FindTarget(from.Platform, typed, out several);
                if (several)        return Refuse(_cfg.Msg_TwoFound, from, FirstName(typed));
                if (target == null) return Refuse(_cfg.Msg_NotFound, from, FirstName(typed));
                if (target.GetKey() == from.GetKey()) return Refuse(_cfg.Msg_Self, from, target.Name);

                KarmaFeeling theirs = _book.Feeling(target, from), mine = _book.Feeling(from, target);
                Say(_cfg.Msg_Love, from, "love", theirs.Points.ToString(), "level", theirs.Level,
                    "theirLove", mine.Points.ToString(), "theirLevel", mine.Level, "to", target.Name);
                return true;
            });
        }

        /// <summary>Stop receiving hearts, or start again.</summary>
        public bool ToggleOptOut()
        {
            return ForViewer((from, typed) =>
            {
                bool nowOut = ValentineOptOuts.Toggle(from);
                _lib.LogInfo(from.Name + (nowOut ? " opted out of hearts." : " can receive hearts again."));
                Say(nowOut ? _cfg.Msg_OptedOut : _cfg.Msg_OptedIn, from);
                return true;
            });
        }

        /// <summary>For First Words triggers: remember this viewer's name and ID.</summary>
        public bool Learn()
        {
            if (!_cfg.Enabled) return true;
            string typed;
            KarmaPerson who = ReadSender(out typed);
            if (who != null && who.Id.Length > 0 && !IsBot(who)) _book.Remember(who);
            return true;
        }

        /// <summary>Run by hand: logs what can be picked, and every message that doesn't fit.</summary>
        public bool CheckMessages()
        {
            foreach (var kind in new[] { KarmaDeed.Good, KarmaDeed.Bad, KarmaDeed.Neutral })
                _lib.LogInfo(kind + ": " + _cfg.Pickable(kind).Count + " of " + _cfg.Messages.Count(m => m.Kind == kind) + " messages can be picked.");

            int bad = 0;
            foreach (var m in _cfg.Messages)
            {
                string problem = ValentineHeartText.Problem(m.Text);
                if (problem.Length == 0) continue;
                bad++;
                _lib.LogWarn("\"" + m.Text + "\" is skipped. " + problem);
            }
            if (bad == 0) _lib.LogInfo("Every message fits on a heart.");
            return true;
        }

        /// <summary>
        /// ★ NEW (step 3). Run by hand: drops a pretend heart, for placing the
        /// overlay in OBS. Nothing is saved and chat hears nothing.
        /// </summary>
        public bool TestHeart()
        {
            KarmaDeed kind;
            string message;
            if (!Pick(null, out kind, out message)) { kind = KarmaDeed.Good; message = "BE MINE"; }
            Show(message, kind, "Test Sender", "Test Receiver");
            _lib.LogInfo("Test heart sent to the overlay: \"" + message + "\"");
            return true;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  ★ NEW (step 4): BOARDS AND CLEANUP
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Shows a board through the leaderboard hub. Works from a command, but
        /// also from a hotkey or timer, where there's no viewer.
        /// </summary>
        private bool ShowBoard(string board)
        {
            if (!_cfg.Enabled) return true;
            try
            {
                if (_season.Count(board) > 0)
                {
                    bool shown = _season.ShowBoard(board);            // the hub logs it if its Show action is missing
                    OSWRewards.Finish(_cph, shown, _cfg.RefundRewards, _lib.LogWarn);        // ★ step 5
                    return true;
                }
                OSWRewards.Finish(_cph, false, _cfg.RefundRewards, _lib.LogWarn);            // ★ step 5

                _lib.LogInfo("There's nobody on " + board + " yet, so there's nothing to show.");
                string typed;
                KarmaPerson from = ReadSender(out typed, false);
                if (from != null && !IsBot(from)) Say(_cfg.Msg_NoScores, from);
            }
            catch (Exception ex) { _lib.LogError("Showing " + board + " failed: " + ex.Message, ex); }
            return true;
        }

        /// <summary>The cleanup, with a question first. Run it by hand.</summary>
        public bool ClearSeason()
        {
            // The window opens on the streamer's own screen, so even if this
            // action ever got a chat command by mistake, a viewer couldn't
            // press Yes.
            int hearts = _season.TotalHearts();
            if (!Window("This clears " + hearts + (hearts == 1 ? " heart" : " hearts") + ": every love score, every remembered name and all four Valentines leaderboards.\n\n" +
                        "Your messages, settings and the opt-out list stay.\n\n" +
                        "One copy is kept, so \"Valentines - Undo Clear\" can bring this season back until the next hearts are sent.\n\nClear it now?", true)) return true;
            Window(ClearSeasonNow() ? "Done. Valentines is ready for a new season." : "Something went wrong. The Streamer.bot log says what.", false);
            return true;
        }

        /// <summary>The cleanup without a question. For the settings window, which asks by itself.</summary>
        public bool ClearSeasonNow()
        {
            try
            {
                _season.Clear();
                _lib.LogInfo("The season was cleared. One copy is kept for Undo Clear.");
                return true;
            }
            catch (Exception ex) { _lib.LogError("Clearing the season failed: " + ex.Message, ex); return false; }
        }

        /// <summary>Brings the last cleared season back.</summary>
        public bool UndoClear()
        {
            Window(UndoClearNow() ? "The last season is back, leaderboards included."
                                  : "Nothing was changed. Either there's no cleared season to bring back, or new hearts were sent since (they would be lost).", false);
            return true;
        }

        /// <summary>Undo without a window. False = nothing was changed.</summary>
        public bool UndoClearNow()
        {
            try
            {
                bool back = _season.Undo();
                _lib.LogInfo(back ? "The last season was brought back." : "Undo Clear: nothing to bring back, or new hearts were already sent.");
                return back;
            }
            catch (Exception ex) { _lib.LogError("Undo Clear failed: " + ex.Message, ex); return false; }
        }

        // A message box in front of everything. True = Yes (or OK).
        private static bool Window(string text, bool ask)
        {
            bool yes = false;
            StaThread.Run(() =>                                       // windows need this kind of thread (DLL: StaThread)
            {
                using (var front = new Form { TopMost = true })       // an unseen owner that keeps it on top
                    yes = MessageBox.Show(front, text, "Valentines",
                        ask ? MessageBoxButtons.YesNo : MessageBoxButtons.OK,
                        ask ? MessageBoxIcon.Warning : MessageBoxIcon.Information,
                        ask ? MessageBoxDefaultButton.Button2 : MessageBoxDefaultButton.Button1) != DialogResult.No;   // Enter by accident = No
            });
            return yes;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  ★ NEW (step 5): SETTINGS AND ACHIEVEMENTS
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>Opens the settings window and waits until it's closed. Keep this action OUT of the Valentines queue, or hearts wait too.</summary>
        public bool OpenSettings()
        {
            var tools = new ValentineSettingsForm.Tools
            {
                TestHeart     = DropTest,
                SeasonSummary = () => _season.TotalHearts() + " hearts sent between " + _season.People() + " people.",
                ClearSeason   = ClearSeasonNow,
                UndoClear     = UndoClearNow
            };
            try
            {
                DpiHelper.EnsureDpiAware();
                StaThread.Run(() =>
                {
                    Application.EnableVisualStyles();
                    // _cfg is this run's own copy, so Cancel has nothing to undo.
                    using (var form = new ValentineSettingsForm(_cfg, tools))
                    {
                        form.StartPosition = FormStartPosition.CenterScreen;
                        if (form.ShowDialog() != DialogResult.OK) return;
                        _cfg.Save();
                        _lib.LogInfo("Settings saved. The next heart uses them.");
                    }
                });
            }
            catch (Exception ex) { _lib.LogError("The settings window failed: " + ex.Message, ex); }
            return true;
        }

        // The window's test button: uses what's in the window now, saved or not.
        private void DropTest(ValentineConfig cfg)
        {
            var any = new[] { KarmaDeed.Good, KarmaDeed.Bad, KarmaDeed.Neutral }.SelectMany(cfg.Pickable).ToList();
            ValentineOverlay.Heart(_cph, cfg, any.Count == 0 ? "BE MINE" : any[Roll(any.Count)], KarmaDeed.Good, "Test Sender", "Test Receiver");
        }

        // Through the bridge every OSW tool uses (DLL: Core/Bridge.cs). It never
        // throws, and without the Achievement System nothing happens.
        private void TellAchievements(KarmaPerson from, KarmaPerson to, KarmaDeed kind)
        {
            if (!_cfg.SendToAchievements) return;
            Action<KarmaPerson, string> fire = (who, what) =>
                _lib.FireAchievementEvent(ModuleCode, "CustomEvent", OSWEvents.NormalizePlatform(who.Platform), who.Name, what);

            fire(from, AchGiven);
            if (kind != KarmaDeed.Neutral) fire(from, kind == KarmaDeed.Good ? AchGood : AchBad);
            fire(to, AchReceived);
        }

        // ★ step 3
        private void Show(string message, KarmaDeed kind, string from, string to)
        {
            string problem = ValentineOverlay.Heart(_cph, _cfg, message, kind, from, to);
            if (problem.Length > 0) _lib.LogWarn("The overlay couldn't be told about a heart. " + problem);
        }

        // ═════════════════════════════════════════════════════════════════════
        //  WHO?
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// The start every viewer command shares: find the viewer, skip bots,
        /// remember their name, then run the job. If anything goes wrong, it's
        /// logged and the viewer is told, and the Streamer.bot action carries on.
        /// </summary>
        // LEARNING NOTE: Func<KarmaPerson, string, bool> is "a piece of code that
        // takes a person and some text, and returns true or false". Passing the
        // job in like this means the safety steps are written once, not three times.
        private bool ForViewer(Func<KarmaPerson, string, bool> job)
        {
            // ★ step 5: the job's answer (true = it worked) now decides what
            // happens to the viewer's channel points.
            KarmaPerson from;
            bool worked = Try(job, out from);
            var reward = OSWRewards.Finish(_cph, worked, _cfg.RefundRewards, _lib.LogWarn);
            if (reward == OSWRewardResult.Refunded && from != null) Say(_cfg.Msg_Refunded, from);
            return true;
        }

        private bool Try(Func<KarmaPerson, string, bool> job, out KarmaPerson from)
        {
            from = null;
            if (!_cfg.Enabled) return false;
            string typed;
            KarmaPerson who = ReadSender(out typed);
            if (who == null || IsBot(who)) return false;     // no reply to bots: two bots could chat forever
            from = who;
            try
            {
                if (from.Id.Length > 0) _book.Remember(from); // they chatted, so now others can send to them
                return job(from, typed);
            }
            catch (Exception ex)
            {
                _lib.LogError("A Valentines command failed: " + ex.Message, ex);
                Say(_cfg.Msg_Problem, from);
                return false;
            }
        }

        /// <summary>The viewer behind this event, and the text they typed. Null = nobody (logged).</summary>
        private KarmaPerson ReadSender(out string typed, bool needed = true)
        {
            var e = OSWEvents.Read(_cph);

            // First Words and Kick rewards aren't in the shared reader's list yet.
            // They carry the same arguments as a command, so read them as one.
            if (e.Kind == OSWEventKind.Unknown) e = OSWEvents.ReadAs(_cph, OSWEventKind.Command);

            typed = e.Input;
            var person = KarmaPerson.Viewer(e.Platform, e.UserId, e.DisplayName);
            if (e.HasUser && person.GetKey().Length > 0) return person;

            if (needed) _lib.LogWarn("There's no viewer in this event. Use a chat command to test, not Test Trigger.");
            return null;
        }

        /// <summary>
        /// Name -> person. Twitch and Kick names are one word. A YouTube name can
        /// have spaces, and more text may follow it ("Jo Smith you rock"), so we
        /// try the longest version first and drop words until someone matches.
        /// </summary>
        private KarmaPerson FindTarget(string platform, string typed, out bool several)
        {
            several = false;
            string[] words = typed.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return null;

            for (int n = platform == "youtube" ? Math.Min(words.Length, 6) : 1; n >= 1; n--)
            {
                var found = _book.FindByName(platform, string.Join(" ", words.Take(n)));
                if (found.Count == 1) return found[0];
                if (found.Count > 1 && platform != "twitch") { several = true; return null; }
            }
            if (platform != "twitch") return null;

            // Not seen in chat yet, or two entries because a name changed hands.
            // Twitch names are unique, so Twitch can settle it. (DLL: TwitchExtensions)
            var info = _lib.GetTwitchUserInfo(words[0].TrimStart('@').ToLowerInvariant());
            return info == null || string.IsNullOrWhiteSpace(info.UserId) ? null
                : KarmaPerson.Viewer("twitch", info.UserId, info.UserName);
        }

        private bool IsBot(KarmaPerson p) { return new BotEliminatorManager(_cph).IsExcluded(p.Name); }

        // For replies about someone we couldn't find: the first word, shortened,
        // so nobody can make the bot repeat a whole sentence.
        private static string FirstName(string typed)
        {
            string w = (typed ?? "").Split(' ')[0].TrimStart('@');
            return w.Length > 25 ? w.Substring(0, 25) : w;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  CHAT
        // ═════════════════════════════════════════════════════════════════════

        // One exit for every "no", so a refusal always looks the same.
        // ★ step 5: returns false ("it didn't work"), which refunds a reward.
        private bool Refuse(string template, KarmaPerson from, string to, params string[] more)
        {
            Say(template, from, more.Concat(new[] { "to", to ?? "" }).ToArray());
            return false;
        }

        // Replies go to the platform the viewer is on. (DLL: Core/Chat.cs)
        private void Say(string template, KarmaPerson from, params string[] tokens)
        {
            if (string.IsNullOrWhiteSpace(template)) return;       // this reply is turned off
            _lib.SendMessageToPlatform(from.Platform, _lib.ApplyTemplate(template, tokens.Concat(new[] { "from", from.Name }).ToArray()));
        }
    }
}
