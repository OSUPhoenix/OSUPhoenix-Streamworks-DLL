// =============================================================================
// OSWTools — Functions/Achievements/AchievementEngine.cs         ★ NEW (SAS Phase 1)
//
// THE HEART OF THE ACHIEVEMENT SYSTEM
//
//     var engine = new AchievementEngine(CPH, Lib, () => Settings);
//     engine.ShowVisual = v => ObsAlert(...);          // optional hook
//     engine.ProcessEvent("Twitch", Category.Bits, "", "gene", 500);
//
// ProcessEvent answers: "this viewer just did <category> <amount> times —
// which achievements did that complete, and what happens now?" For each one
// completed it adds points, updates the leaderboards and the redeem balance,
// saves progress, publishes the award to the feed (Info Panel etc.), posts
// the chat message, and asks for the visual.
//
// Moved from the script's ProcessEvent + CalculateFinalPoints + IsGateOpen +
// AwardRedeemablePoints, with every step in the SAME ORDER as v3.3.1 so
// overlays and actions that read SAS's globals see exactly what they did.
//
// ── The ShowVisual hook (a "callback") ───────────────────────────────────────
// The OBS alert (ObsAlert) still lives in the script until Phase 4. The engine
// can't call a script method directly — the DLL is compiled first and has
// never heard of the script. So the script hands the engine a function to
// call instead:
//
//     engine.ShowVisual = v => ObsAlert(v.Name, v.AchievementPlatform, …);
//
// `Action<AchievementVisual>` means "a method that takes an AchievementVisual
// and returns nothing". When Phase 4 moves the visuals into the DLL, the
// engine will do them itself and this hook becomes optional.
//
// ── ★ 2026-12-31: chat messages go only to the platform the award was earned
//    on (see Announce). Before, every award was posted to all three chats.
//
// ── ★ 2026-12-30: DOUBLE-MESSAGE FIX (decide first, announce second) ─────────
// ProcessEvent used to load a viewer's progress, play the whole alert, and
// only then save again. Streamer.bot can run two actions at once, so:
//   • two actions could load the same "not earned yet" progress, and both
//     award it (two chat messages);
//   • a chat message handled WHILE an alert was playing was erased when that
//     alert finished and saved its old copy, so the same award was earned
//     and announced again a moment later;
//   • an exclusive was only claimed after its alert, so a second viewer could
//     claim it too in the meantime.
// Programmers call this a "race condition". Now there are two steps:
//   1. DecideAwards: load, count, claim, save. Fast, and behind a lock, so
//      only one event can do it at a time.
//   2. Announce: globals, feed, chat message, visual. Slow, so it runs
//      outside the lock and never touches saved progress.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using OSWTools.Functions.StreamSession;   // ★ 2026-12-17: "is a stream open?" for OnlyDuringStream
using OSWTools.Utilities;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Achievements
{
    /// <summary>Everything the visual step needs about one award (same values ObsAlert always got).</summary>
    public sealed class AchievementVisual
    {
        public string Name { get; set; } = "";
        /// <summary>The achievement's own Platform setting ("Any", "Twitch"…).</summary>
        public string AchievementPlatform { get; set; } = "";
        public int Points { get; set; }
        public bool Multiplier { get; set; }
        public bool Hype { get; set; }
        public bool IsExclusive { get; set; }
        public string User { get; set; } = "";
        /// <summary>The platform the viewer earned it on.</summary>
        public string Platform { get; set; } = "";
        /// <summary>The achievement's configured qualifier.</summary>
        public string Qualifier { get; set; } = "";
        public int Threshold { get; set; }
        /// <summary>"Standard", "Exclusive", "Hype" or "Multiplier".</summary>
        public string AlertType { get; set; } = "Standard";
    }

    public sealed partial class AchievementEngine
    {
        /// <summary>Global flag set by Hype Train start/end. Persisted=false, like the script.</summary>
        public const string HypeActiveVar = "OSUP_SAS_HypeActive";

        private readonly IInlineInvokeProxy _cph;
        private readonly OSWLib _lib;
        private readonly Func<SasSettings> _settings;
        private SasSettings _ownSettings;   // only used if no provider was given

        /// <summary>Called once per award, after the chat message. Null = no visual.</summary>
        public Action<AchievementVisual> ShowVisual { get; set; }

        /// <param name="settings">
        /// How to get the CURRENT settings. The script passes () => Settings so
        /// a change saved in the settings window is seen immediately. Leave it
        /// out and the engine loads settings.json itself.
        /// </param>
        public AchievementEngine(IInlineInvokeProxy cph, OSWLib lib, Func<SasSettings> settings = null)
        {
            if (cph == null) throw new ArgumentNullException("cph");
            if (lib == null) throw new ArgumentNullException("lib");
            _cph = cph;
            _lib = lib;
            _settings = settings;
        }

        private SasSettings Settings
        {
            get
            {
                var s = _settings != null ? _settings() : null;
                if (s != null) return s;
                return _ownSettings ?? (_ownSettings = AchievementStore.LoadSettings(_cph));
            }
        }

        public bool IsHypeActive => _cph.GetGlobalVar<bool>(HypeActiveVar, false);

        // =====================================================================
        // ★ 2026-12-17 — "No achievements until the stream starts"
        // =====================================================================
        // The shared stream tracker knows whether a stream is open. "Open"
        // includes the "save my place" time after every platform goes offline,
        // so a disconnect mid-stream doesn't switch achievements off.
        // If the tracker has never seen a Stream Online (not wired), it can't
        // know, so achievements are allowed and the log says why, once.
        //
        // Logging: one INFO line when blocking starts (per gap between
        // streams), then DEBUG lines only, so chat between streams doesn't
        // flood the log.
        private static bool _gateBlocking;           // true from the first blocked event until a stream opens
        private static bool _gateUnwiredNoticed;

        private bool StreamAllowsAchievements(string platform, Category category, string user)
        {
            if (!Settings.OnlyDuringStream)
                return true;

            if (!OSWStreamSession.IsInUse)
            {
                if (!_gateUnwiredNoticed)
                {
                    _gateUnwiredNoticed = true;
                    _lib.LogWarn("[Stream gate] \"No achievements until the stream starts\" is on, but Stream Online/Offline " +
                                 "haven't reached the OSW stream tracker yet, so achievements are allowed. " +
                                 "Wire Stream Online/Offline (SAS or the Watch Streak wrapper) to use this option.");
                }
                return true;
            }

            if (OSWStreamSession.OpenStreamNumber() > 0)
            {
                _gateBlocking = false;   // the next gap gets its own notice
                return true;
            }

            if (!_gateBlocking)
            {
                _gateBlocking = true;
                _lib.LogInfo("[Stream gate] No stream is live, so achievements are paused until the next Stream Online.");
            }
            _lib.LogDebug($"[Stream gate] Skipped {category} for {platform}/{user}: no stream open.");
            return false;
        }

        // =====================================================================
        // ProcessEvent
        // =====================================================================
        public void ProcessEvent(string platform, Category category, string qualifier, string user, int triggerAmount)
        {
            var hits = AchievementManager.GetMatching(platform, category, qualifier)
                .Select(a => new AchievementHit { Achievement = a, Qualifier = qualifier, Amount = triggerAmount })
                .ToList();
            ProcessHits(platform, category, user, hits);
        }

        /// <summary>★ 2026-12-30: one achievement this event counts toward, and by how much.</summary>
        private sealed class AchievementHit
        {
            public Achievement Achievement;
            public string Qualifier;   // what the viewer matched ({qualifier} in custom messages)
            public int Amount;
        }

        /// <summary>★ 2026-12-30: an award that's decided and saved, waiting to be announced.</summary>
        private sealed class PendingAward
        {
            public Achievement Achievement;
            public string Qualifier;
            public int Points;
            public int UserTotal;      // the viewer's total right after this award
            public bool Multiplier;
            public bool Hype;
        }

        // ★ 2026-12-30: the "one at a time" lock for step 1. `static` = shared by
        // every engine in this DLL. One lock for all viewers (not one each)
        // because exclusives and the leaderboard totals are shared by everyone.
        private static readonly object _awardGate = new object();

        /// <summary>
        /// ★ 2026-12-30: the shared core of ProcessEvent. Handlers whose single
        /// event can match in several ways (phrases, emotes) build the list
        /// themselves, with each achievement in it ONCE, and call this once.
        /// </summary>
        private void ProcessHits(string platform, Category category, string user, List<AchievementHit> hits)
        {
            // ★ 2026-12-17: "No achievements until the stream starts". Every
            // handler (chat, subs, bits, watch streaks, the bridge…) ends up
            // here, so this one check covers them all, before any progress is
            // counted.
            if (!StreamAllowsAchievements(platform, category, user))
                return;

            List<PendingAward> awards;
            lock (_awardGate)
                awards = DecideAwards(platform, user, hits);

            foreach (var award in awards)
                Announce(platform, category, user, award);
        }

        // ── Step 1: count, decide, save ──────────────────────────────────────
        // Must hold _awardGate. Nothing slow in here: no Wait, chat or visuals.
        private List<PendingAward> DecideAwards(string platform, string user, List<AchievementHit> hits)
        {
            var awards = new List<PendingAward>();
            var progressMap = AchievementProgress.Load(_lib, platform, user); // migrates + saves old formats

            bool onlyOne = Settings.OnlyOnePerMessage;

            // Lowest threshold first; among equal thresholds, open time-gated ones first.
            var ordered = hits
                .OrderBy(h => h.Achievement.Threshold)
                .ThenBy(h => (h.Achievement.IsTimeGated && IsGateOpen(h.Achievement)) ? 0 : 1)
                .ToList();

            var exclusiveOwners = AchievementStore.LoadExclusiveOwners(_cph);
            bool exclusiveOwnersDirty = false;

            foreach (var hit in ordered)
            {
                var ach = hit.Achievement;
                ProgState st;
                if (!progressMap.TryGetValue(ach.Id, out st) || st == null)
                {
                    st = new ProgState();
                    progressMap[ach.Id] = st;
                }

                // ── Exclusive: only the first person ever gets it ────────────
                if (ach.IsExclusive)
                {
                    if (st.Awarded)
                    {
                        _lib.LogInfo($"[Exclusive] '{ach.Name}' already awarded to {platform}/{user}.");
                        continue;
                    }
                    ExclusiveClaim existingClaim;
                    if (exclusiveOwners.TryGetValue(ach.Id, out existingClaim))
                    {
                        _lib.LogInfo($"[Exclusive] '{ach.Name}' owned by {existingClaim.Platform}/{existingClaim.User}.");
                        continue;
                    }
                }

                // ── Time gate ────────────────────────────────────────────────
                if (ach.IsTimeGated && !IsGateOpen(ach))
                {
                    if (ach.GateProgressMode == GateProgressMode.Reset && st.Count > 0)
                    {
                        _lib.LogInfo($"[Gate] '{ach.Name}' closed + Reset: clearing {platform}/{user}.");
                        st.Count = 0;
                    }
                    continue;
                }

                // ── Count it, and did that cross a threshold? ────────────────
                int oldTotal = st.Count;
                int newTotal = oldTotal + hit.Amount;
                st.Count = newTotal;

                if (!JustReachedThreshold(ach, oldTotal, newTotal))
                    continue;

                // ── Award: work out the points and record them ───────────────
                int finalPoints = CalculateFinalPoints(ach, hit.Amount, ach.PointValue, oldTotal);
                st.Points += finalPoints;

                // Per-platform leaderboard dictionary global
                string lbKey = platform.Equals("Twitch", StringComparison.OrdinalIgnoreCase) ? "SAS_Twitch_Leaderboard"
                             : platform.Equals("YouTube", StringComparison.OrdinalIgnoreCase) ? "SAS_YouTube_Leaderboard"
                             : "SAS_Kick_Leaderboard";
                _lib.IncrementInGlobalDict(lbKey, user, finalPoints, persisted: true);
                AwardRedeemablePoints(user, platform, finalPoints);

                // ★ 2026-12-30: claimed HERE, before the alert, so nobody else
                // can claim it while the alert plays (and a broken alert can't
                // lose the claim).
                if (ach.IsExclusive)
                {
                    st.Awarded = true;
                    exclusiveOwners[ach.Id] = new ExclusiveClaim
                    {
                        User = user,
                        Platform = platform,
                        EarnedAt = DateTime.UtcNow.ToString("o")
                    };
                    exclusiveOwnersDirty = true;
                }

                awards.Add(new PendingAward
                {
                    Achievement = ach,
                    Qualifier = hit.Qualifier,
                    Points = finalPoints,
                    UserTotal = AchievementProgress.SumPoints(progressMap),
                    Multiplier = ach.UseMultiplier && ach.MultiplierThreshold > 0 && newTotal >= ach.MultiplierThreshold,
                    Hype = ach.DoubleOnHype && IsHypeActive
                });

                if (onlyOne)
                    break;
            }

            // ★ 2026-12-30: the ONLY save. There used to be a second one after the
            // alert, which wrote an old copy over anything earned meanwhile.
            AchievementProgress.Save(_lib, platform, user, progressMap);
            if (exclusiveOwnersDirty)
                AchievementStore.SaveExclusiveOwners(exclusiveOwners);
            return awards;
        }

        // ── Step 2: tell everyone ────────────────────────────────────────────
        // Same steps in the same order as before. Can take many seconds (OBS
        // alerts), so it runs outside the lock and changes no saved progress.
        private void Announce(string platform, Category category, string user, PendingAward award)
        {
            var ach = award.Achievement;

            // Visual type + Discord embed colour
            string alertType = "Standard";
            string embed = "0xCC0000";
            if (ach.IsExclusive)       { alertType = "Exclusive";  embed = "0xEAEE00"; }
            else if (award.Hype)       { alertType = "Hype";       embed = ColorUtils.GetRandomHexColor(); }
            else if (award.Multiplier) { alertType = "Multiplier"; embed = "0x7200BF"; }

            int colorInt = Convert.ToInt32(embed.Substring(2), 16);
            _cph.SetGlobalVar("hex", colorInt, false);

            // Runtime globals for existing overlays and the custom visual action.
            _cph.SetGlobalVar("OSUP_SAS_LastAchievementName", ach.Name, false);
            _cph.Wait(10);
            _cph.SetGlobalVar("OSUP_SAS_LastUser", user, false);
            _cph.SetGlobalVar("OSUP_SAS_Temp_Visual_Exclusive", ach.IsExclusive, false);
            _cph.SetGlobalVar("OSUP_SAS_Temp_Visual_Hype", award.Hype, false);
            _cph.SetGlobalVar("OSUP_SAS_Temp_Visual_Multiplier", award.Multiplier, false);
            _cph.SetGlobalVar("OSUP_SAS_Temp_Visual_Standard", alertType == "Standard", false);
            _cph.SetGlobalVar("OSUP_SAS_UserTotalPoints", award.UserTotal, false);
            _cph.SetGlobalVar("OSUP_SAS_LastPointsEarned", award.Points, false);
            _lib.LogInfo($"[Award] {platform}/{user} earned '{ach.Name}' (+{award.Points} pts) [{alertType}]");

            // Tell every other OSW tool (Info Panel…). Never throws.
            _lib.PublishAchievementAward(new AchievementAward
            {
                AchievementId = ach.Id ?? "",
                Name = ach.Name ?? "",
                User = user,
                Platform = platform,
                Points = award.Points,
                UserTotal = award.UserTotal,
                AlertType = alertType,
                IsExclusive = ach.IsExclusive,
                Multiplier = award.Multiplier,
                Hype = award.Hype,
                Category = category.ToString(), // the NAME, never the number
                Qualifier = award.Qualifier ?? "",
                Threshold = ach.Threshold
            });

            // ★ 2026-12-18: keep the OSW Leaderboard's "achievements" board current
            // (only when "Leaderboard on screen" is Streamworks; bursts are throttled).
            AchievementLeaderboard.Changed(_lib, _cph, Settings);

            // Chat announcement
            // ★ 2026-12-31: only to the platform it was EARNED on. This used to
            // be BroadcastMessage, which posts to Twitch, YouTube and Kick.
            _lib.SendMessageToPlatform(platform, BuildChatMessage(ach, user, platform, award.Qualifier, award.Points, award.UserTotal));

            // Visual (ObsAlert in the script)
            var visual = ShowVisual;
            if (visual == null)
                return;
            try
            {
                visual(new AchievementVisual
                {
                    Name = ach.Name,
                    AchievementPlatform = ach.Platform,
                    Points = award.Points,
                    Multiplier = award.Multiplier,
                    Hype = award.Hype,
                    IsExclusive = ach.IsExclusive,
                    User = user,
                    Platform = platform,
                    Qualifier = ach.Qualifier,
                    Threshold = ach.Threshold,
                    AlertType = alertType
                });
            }
            catch (Exception ex)
            {
                // A broken alert must not stop the next award from being
                // announced. (This one is already saved.) Log and carry on.
                _lib.LogError($"[Award] Visual for '{ach.Name}' failed: {ex.Message}");
            }
        }

        // =====================================================================
        // Threshold maths
        // =====================================================================
        // Non-repeatable: fires once, the moment the count first reaches Threshold.
        //
        // Repeatable ("IsIncremental"): fires every Threshold counts, starting at
        // StartThreshold and stopping at MaxThreshold (0 = no max). It works in
        // "buckets": with Start 0 and Threshold 10, counts 0-9 are bucket 0,
        // 10-19 bucket 1… An award happens when this event moved the count into
        // a higher bucket. Big jumps (a 500-bit cheer) still award only once.
        internal static bool JustReachedThreshold(Achievement ach, int oldTotal, int newTotal)
        {
            if (ach.IsIncremental && ach.Threshold > 0)
            {
                int start = ach.StartThreshold;
                int max = ach.MaxThreshold;
                int cappedOld = (max > 0) ? Math.Min(oldTotal, max) : oldTotal;
                int cappedNew = (max > 0) ? Math.Min(newTotal, max) : newTotal;
                int prevBuckets = cappedOld < start ? -1 : (cappedOld - start) / ach.Threshold;
                int newBuckets  = cappedNew < start ? -1 : (cappedNew - start) / ach.Threshold;
                return newBuckets > prevBuckets;
            }
            return (oldTotal < ach.Threshold) && (newTotal >= ach.Threshold);
        }

        private int CalculateFinalPoints(Achievement ach, int triggerAmount, int basePoints, int oldTotal)
        {
            bool hypeActive = IsHypeActive;
            int pts = basePoints;
            if (ach.UseMultiplier && ach.MultiplierThreshold > 0 && (oldTotal + triggerAmount) >= ach.MultiplierThreshold)
            {
                pts = (int)Math.Round(basePoints * ach.MultiplierFactor);
                _lib.LogInfo($"[Points] Multiplier: {basePoints}×{ach.MultiplierFactor} → {pts}");
            }
            if (ach.DoubleOnHype && hypeActive)
            {
                pts *= 2;
                _lib.LogInfo($"[Points] Hype double → {pts}");
            }
            return pts;
        }

        private void AwardRedeemablePoints(string user, string platform, int amount)
        {
            string p = platform.ToLowerInvariant();
            int total = _lib.GetUserVar<int>(p, user, AchievementProgress.RedeemPointsVar, 0) + amount;
            _lib.SetUserVar(p, user, AchievementProgress.RedeemPointsVar, total);
            _lib.LogInfo($"[Redeem] {platform}/{user} {AchievementProgress.RedeemPointsVar} = {total}");
        }

        private static string BuildChatMessage(Achievement ach, string user, string platform, string qualifier,
                                               int finalPoints, int userTotal)
        {
            if (string.IsNullOrWhiteSpace(ach.CustomChatMessage))
                return $"Congratulations {user}! You earned: {ach.Name} ‒ (+{finalPoints})";

            return ach.CustomChatMessage
                .Replace("{user}", user)
                .Replace("{achievement}", ach.Name ?? "")
                .Replace("{points}", finalPoints.ToString())
                .Replace("{platform}", platform)
                .Replace("{total}", userTotal.ToString())
                .Replace("{qualifier}", qualifier ?? "");
        }

        // =====================================================================
        // Time gates
        // =====================================================================
        /// <summary>
        /// Is this achievement's gate open right now?
        ///   DateWindow:  GateValue "start:end" (e.g. "2026-12-20:2026-12-31"),
        ///                compared with the streamer's LOCAL date.
        ///   StreamEvent: GateValue "HypeTrain,GiftBomb"; open if any matching
        ///                OSUP_SAS_Gate_&lt;name&gt; global is true (or a Hype Train
        ///                is running, for "HypeTrain").
        /// </summary>
        public bool IsGateOpen(Achievement ach)
        {
            if (!ach.IsTimeGated)
                return true;

            if (ach.GateType == GateType.DateWindow)
            {
                if (string.IsNullOrWhiteSpace(ach.GateValue))
                    return false;
                var parts = ach.GateValue.Split(':');
                if (parts.Length < 2)
                    return false;
                DateTime start, end;
                if (!DateTime.TryParse(parts[0], out start)) return false;
                if (!DateTime.TryParse(parts[1], out end))   return false;
                // Local date on purpose (v3.3.0 fix): "starts 4/26" means the
                // streamer's 4/26, not UTC's.
                var now = DateTime.Now.Date;
                return now >= start.Date && now <= end.Date;
            }

            // StreamEvent
            if (string.IsNullOrWhiteSpace(ach.GateValue))
                return false;
            var events = ach.GateValue.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                                      .Select(e => e.Trim())
                                      .Where(e => e.Length > 0);
            foreach (var ev in events)
            {
                string key = "OSUP_SAS_Gate_" + ev.Replace(" ", "_");
                if (_cph.GetGlobalVar<bool>(key, false))
                    return true;
                if (ev.Equals("HypeTrain", StringComparison.OrdinalIgnoreCase) && IsHypeActive)
                    return true;
            }
            return false;
        }
    }
}
