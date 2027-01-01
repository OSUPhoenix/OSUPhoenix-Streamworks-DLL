// =============================================================================
// OSWTools — Functions/watchstreak/WatchStreak.cs
//
// NEW FILE (partial class OSWLib). The engine of the Watch Streak.
//
// WHAT THIS REPLACES
//   The original "Main Code" action:
//     1. read Twitch's watchStreak number from the event,
//     2. saved it in a Twitch user variable,
//     3. compared it to everyone else's and posted one of three messages.
//   Steps 1–2 only worked on Twitch, and Twitch decided when a streak broke.
//   The new engine counts streams itself on Twitch, YouTube and Kick, and
//   step 3 survives as the announcement messages (now editable in settings).
//
// ─────────────────────────────────────────────────────────────────────────────
// THE RULE, IN ONE PICTURE
//
//   Stream #:        10     11     12     13     14
//   Ann attends:     ✔      ✔      ✔      ✘      ✔
//   Ann's streak:    1      2      3      (3)    1   ← missed #13, so reset
//
//   When a viewer is counted in stream N we look at the last stream they
//   were counted in (LastStream):
//     LastStream == N      → already counted this stream, do nothing
//     LastStream == N - 1  → they came last time too: streak + 1
//     LastStream == 0      → brand new viewer: streak = 1
//     anything else        → they missed at least one: streak = 1
//
//   Notice we never need a "reset everyone" job at the start of a stream.
//   A missed stream is discovered LAZILY, the next time the viewer shows up.
//   For leaderboards we work out a "live" streak on the fly (see
//   GetLiveStreak) so people who stopped coming drop off the board.
//
// HOW A STREAM IS COUNTED (★ 2026-12-13: by the shared stream tracker)
//   Stream Online  (Twitch / Kick) or Broadcast Started (YouTube)
//     → WatchStreakStreamOnline(platform) → OSWStreamSession decides:
//       new stream (that platform's number + 1), joined, or reconnected.
//   Stream Offline / Broadcast Ended
//     → WatchStreakStreamOffline(platform). When EVERY platform is offline,
//       the "save my place" timer starts (shared setting, default 30 min).
//   Back on air within the timer = the SAME stream (a crash shouldn't break
//   or double anyone's streak).
//
// WHAT COUNTS AS ATTENDING (decided with the streamer)
//   • Chatting at least once during the stream (all three platforms)
//   • Sharing Twitch's own watch streak (Twitch only)
//   • Redeeming the streak reward, when Announce Mode = ChannelPoint
//
// ★ 2026-12-13 — STREAMS NOW COME FROM THE SHARED STREAM TRACKER
//   The stream numbers, "is it live?" and the crash window used to live in
//   this file (streaks.json → Platforms). They now come from
//   Functions/StreamSession (OSWStreamSession), shared with the Achievement
//   System's first chatters, so every OSW tool agrees on what "this stream"
//   is. What that adds:
//     • one stream across all platforms; it only ends when ALL are offline,
//     • the "save my place" timer is adjustable up to 48 h (settings),
//     • optional "Did the stream end?" popup, plus Start New Stream / End
//       Stream actions,
//     • Streamer.bot closed when a stream ended no longer freezes streaks.
//   The streak RULE below is unchanged: it still compares stream numbers
//   per platform. Existing stream numbers were carried over on first run.
//   Search "★ 2026-12-13" for every change in this folder.
//
// ACHIEVEMENTS
//   Every time a viewer is counted, we fire the existing bridge:
//     FireAchievementEvent("WSTREAK", "WatchStreak", platform, user,
//                          qualifier: "top" if they just took #1, else "",
//                          amount:    their streak)
//   The Achievement System (v3.4.0+) turns that into its WatchStreak
//   achievements, including ">=10" and "top" qualifiers, on any platform.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using OSWTools.BotEliminator;
using OSWTools.Functions.StreamSession;   // ★ 2026-12-13
using OSWTools.Functions.WatchStreak;

namespace OSWTools
{
    public partial class OSWLib
    {
        // ── Constants ───────────────────────────────────────────────────────

        /// <summary>
        /// Our code in the OSW integration registry. The Achievement Bridge
        /// only accepts events from registered tools, so we "declare
        /// installed" under this code at startup.
        /// </summary>
        public const string WatchStreakModuleCode = "WSTREAK";
        public const string WatchStreakVersion    = "1.0.0";

        /// <summary>
        /// ★ 2026-12-31: temporary global (cleared when Streamer.bot closes),
        /// true once the Watch Streak has started. The Achievement System reads
        /// it to know the widget is really in use, so it hands ALL streaks over.
        /// (config.json alone can't tell: it stays behind after an uninstall.
        /// A global also works when two copies of the DLL are loaded.)
        /// </summary>
        public const string WatchStreakRunningVar = "OSUP_WSTREAK_Running";

        /// <summary>Category NAME in the Achievement System's Category enum.</summary>
        private const string WatchStreakAchievementCategory = "WatchStreak";

        // Custom trigger names (Custom → OSWTools → Watch Streak → ...)
        private const string StreakEvt_Counted   = "osw_watchstreak_counted";
        private const string StreakEvt_Reset     = "osw_watchstreak_reset";
        private const string StreakEvt_NewLeader = "osw_watchstreak_new_leader";

        // Runs once per Streamer.bot session (static = shared by all actions).
        private static bool _watchStreakStarted;
        private static readonly object _watchStreakStartGate = new object();

        // ═════════════════════════════════════════════════════════════════════
        //  STARTUP
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// One-time setup: registers with the integration registry (so the
        /// Achievement Bridge accepts our events), adds our custom triggers to
        /// Streamer.bot's menu, and loads settings.
        ///
        /// Every public Watch Streak method calls this first, so you never
        /// HAVE to call it yourself. After the first call it's a bool check.
        /// </summary>
        public void EnsureWatchStreakStarted()
        {
            // LEARNING NOTE — "double-checked locking"
            //   The first `if` is a cheap check with no lock. Only if it
            //   looks like we haven't started do we take the lock and check
            //   AGAIN (another action might have started us while we waited).
            if (_watchStreakStarted) return;
            lock (_watchStreakStartGate)
            {
                if (_watchStreakStarted) return;
                _watchStreakStarted = true;
            }

            DeclareInstalled(WatchStreakModuleCode, WatchStreakVersion);
            _CPH.SetGlobalVar(WatchStreakRunningVar, true, false);   // ★ 2026-12-31
            RegisterWatchStreakTriggers();
            WatchStreakStore.GetConfig(); // creates config.json on first run
            LogInfo("[WatchStreak] Ready (v" + WatchStreakVersion + ").");
        }

        /// <summary>
        /// Adds "Streak Counted", "Streak Reset" and "New Streak Leader" to
        /// Streamer.bot's trigger menu under Custom → OSWTools → Watch Streak,
        /// so overlays and alerts can react without any C#.
        /// </summary>
        private void RegisterWatchStreakTriggers()
        {
            string[] categories = { "OSWTools", "Watch Streak" };
            try
            {
                _CPH.RegisterCustomTrigger("Streak Counted",    StreakEvt_Counted,   categories);
                _CPH.RegisterCustomTrigger("Streak Reset",      StreakEvt_Reset,     categories);
                _CPH.RegisterCustomTrigger("New Streak Leader", StreakEvt_NewLeader, categories);
            }
            catch (Exception ex)
            {
                LogWarn("[WatchStreak] RegisterCustomTrigger failed: " + ex.Message);
            }
        }

        // ═════════════════════════════════════════════════════════════════════
        //  1. STREAM ONLINE / OFFLINE
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Call from the platform's "Stream Online" (Twitch, Kick) or
        /// "Broadcast Started" (YouTube) trigger.
        ///
        /// ★ 2026-12-13: hands the event to the shared stream tracker, which
        /// decides new stream / joined / reconnected (see OSWStreamSession).
        /// The Achievement System may report the same event too; a repeat
        /// changes nothing.
        /// </summary>
        /// <param name="platform">"twitch", "youtube" or "kick".</param>
        /// <returns>This platform's stream number now in progress.</returns>
        public int WatchStreakStreamOnline(string platform)
        {
            EnsureWatchStreakStarted();
            string plat = NormaliseStreakPlatform(platform);
            if (plat == null)
            {
                LogWarn("[WatchStreak] StreamOnline: unknown platform '" + platform + "'.");
                return 0;
            }
            return StreamWentOnline(plat).PlatformStreamNumber;   // logs "[Stream] ..."
        }

        /// <summary>
        /// Call from "Stream Offline" (Twitch, Kick) or "Broadcast Ended" (YouTube).
        /// ★ 2026-12-13: the shared tracker starts the "save my place" timer
        /// once EVERY platform is offline (and shows the popup if it's on).
        /// </summary>
        public void WatchStreakStreamOffline(string platform)
        {
            EnsureWatchStreakStarted();
            string plat = NormaliseStreakPlatform(platform);
            if (plat == null) return;
            StreamWentOffline(plat);   // logs "[Stream] ..."
        }

        /// <summary>
        /// Is the Watch Streak counting viewers on this platform right now?
        /// ★ 2026-12-13: true while the platform is part of an open stream,
        /// including while it's offline inside the "save my place" timer.
        /// (The Achievement System asks this to avoid counting a Twitch share twice.)
        /// </summary>
        public bool IsWatchStreakLive(string platform)
        {
            string plat = NormaliseStreakPlatform(platform);
            return plat != null && OSWStreamSession.IsCountable(plat);
        }

        /// <summary>
        /// ★ 2026-12-13: the platform's stream number and "counting?" flag,
        /// from the shared tracker, in the shape the streak rule already uses.
        /// Taken BEFORE entering the store's lock (the two locks never nest).
        /// </summary>
        private static WatchStreakPlatformState SessionState(string plat)
        {
            return new WatchStreakPlatformState
            {
                CurrentStream = OSWStreamSession.PlatformStreamNumber(plat),
                IsLive        = OSWStreamSession.IsCountable(plat)
            };
        }

        // ═════════════════════════════════════════════════════════════════════
        //  2. ATTENDANCE (the heart of the system)
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Wrapper-friendly: call from a Chat Message trigger (Twitch, YouTube
        /// and Kick can all point at the same action). Reads the platform,
        /// user and user ID from the event args.
        /// </summary>
        public WatchStreakUpdate WatchStreakOnChat()
        {
            TouchStream();   // ★ 2026-12-13: "the stream is still alive" (cheap)
            string platform = DetectStreakPlatform();
            string userName = GetFlexibleArg(new[] { "user", "userName", "displayName" });
            string userId   = GetFlexibleArg(new[] { "userId" });
            return RecordWatchStreakAttendance(platform, userId, userName, "chat");
        }

        /// <summary>
        /// Wrapper-friendly: call from Twitch's "Watch Streak" trigger (a
        /// viewer shared their Twitch watch streak in chat). This counts as
        /// attending, and can lift our streak up to Twitch's number (see
        /// WatchStreakConfig.UseTwitchShareValue).
        /// </summary>
        public WatchStreakUpdate WatchStreakOnTwitchShare()
        {
            // ★ 2026-12-13: display name FIRST ("user"), like chat. Reading
            // the login first made a share rename "Ann" to "ann" in messages.
            // (Viewers are keyed by user ID, so no streak is affected.)
            string userName = GetFlexibleArg(new[] { "user", "displayName", "userName" });
            string userId   = GetFlexibleArg(new[] { "userId" });

            // The original action read "watchStreak"; older Achievement System
            // code read "streak". Try both so either Streamer.bot version works.
            int twitchValue;
            int.TryParse(GetFlexibleArg(new[] { "watchStreak", "streak" }, "0"), out twitchValue);

            return RecordWatchStreakAttendance("twitch", userId, userName, "twitch-share", twitchValue);
        }

        /// <summary>
        /// Counts one viewer as attending the current stream on their platform,
        /// updates their streak, fires achievements and (depending on
        /// Announce Mode) posts the streak message to THEIR platform's chat.
        ///
        /// Safe to call on every chat message: after the first one in a stream
        /// it returns AlreadyCounted straight away.
        /// </summary>
        /// <param name="platform">"twitch", "youtube" or "kick".</param>
        /// <param name="userId">Platform user ID (preferred: survives name changes).</param>
        /// <param name="userName">Display name.</param>
        /// <param name="source">"chat", "twitch-share", "redeem"... only used in logs.</param>
        /// <param name="twitchShareValue">Twitch's own streak number, if known (0 = not known).</param>
        public WatchStreakUpdate RecordWatchStreakAttendance(
            string platform, string userId, string userName, string source, int twitchShareValue = 0)
        {
            EnsureWatchStreakStarted();
            var update = new WatchStreakUpdate { UserName = userName ?? "" };

            // ── Guard clauses: bail out early on anything we can't count ────
            // LEARNING NOTE — "guard clauses"
            //   Instead of nesting the real work inside five if-blocks, we
            //   check each "can't continue" case up front and return. The
            //   main logic below then reads straight down with no nesting.
            string plat = NormaliseStreakPlatform(platform);
            update.Platform = plat ?? "";
            if (plat == null || string.IsNullOrWhiteSpace(userName))
            {
                update.Result = WatchStreakCountResult.BadInput;
                return update;
            }

            var cfg = WatchStreakStore.GetConfig();
            if (!cfg.Enabled || !cfg.IsPlatformEnabled(plat))
            {
                update.Result = WatchStreakCountResult.Disabled;
                return update;
            }

            if (IsStreakExcluded(userName))
            {
                update.Result = WatchStreakCountResult.Excluded;
                return update;
            }

            string key = WatchStreakViewer.MakeKey(plat, userId, userName);
            DateTime now = DateTime.UtcNow;

            // Filled in inside the lock, used after it.
            WatchStreakViewer snapshot = null;
            string leaderName = "";
            int leaderStreak = 0;
            bool shouldAnnounce = false;

            bool twitchUpgrade = plat == "twitch" && cfg.UseTwitchShareValue && twitchShareValue > 0;

            // ★ 2026-12-13: stream number + "counting?" from the shared tracker.
            WatchStreakPlatformState st = SessionState(plat);

            // ── Fast path: no disk write for the 2nd, 3rd, 100th message ────
            // Most chat messages come from viewers already counted this
            // stream. A quick READ (no save) answers those, so a busy chat
            // doesn't rewrite streaks.json on every line.
            WatchStreakCountResult quick = WatchStreakStore.Read(d =>
            {
                if (!st.IsLive || st.CurrentStream <= 0)
                    return WatchStreakCountResult.NotLive;
                WatchStreakViewer v0;
                if (d.Viewers.TryGetValue(key, out v0) && v0.LastStream == st.CurrentStream
                    && !(twitchUpgrade && twitchShareValue > v0.Streak))
                    return WatchStreakCountResult.AlreadyCounted;
                return WatchStreakCountResult.Counted; // "go ahead and do the real work"
            });
            if (quick != WatchStreakCountResult.Counted)
            {
                update.Result = quick;
                if (quick == WatchStreakCountResult.NotLive)
                    LogDebug("[WatchStreak] " + userName + " active but " + PlatformDisplay(plat) + " isn't marked live; not counted.");
                return update;
            }

            // ── The read-modify-write, under the store's lock ───────────────
            WatchStreakCountResult result = WatchStreakStore.Mutate(d =>
            {
                if (!st.IsLive || st.CurrentStream <= 0)
                    return WatchStreakCountResult.NotLive;

                WatchStreakViewer v;
                if (!d.Viewers.TryGetValue(key, out v))
                {
                    v = new WatchStreakViewer { Platform = plat, UserId = userId ?? "" };
                    d.Viewers[key] = v;
                }
                v.UserName = userName; // keep the newest display name

                // Already counted this stream? Usually that's the end of it.
                // Exception: their chat message got them counted first, and
                // THEN their Twitch watch-streak share arrived with a bigger
                // number. We still want to honour Twitch's number.
                bool alreadyThisStream = v.LastStream == st.CurrentStream;
                if (alreadyThisStream && !(twitchUpgrade && twitchShareValue > v.Streak))
                    return WatchStreakCountResult.AlreadyCounted;

                // Who was #1 BEFORE this viewer's update? (Ties: the existing
                // leader keeps the spot, same as the Achievement System.)
                string priorLeaderKey;
                int priorLeaderValue;
                FindStreakLeader(d, plat, st, out priorLeaderKey, out priorLeaderValue);

                // ── THE RULE (see the picture at the top of the file) ──────
                if (alreadyThisStream)
                {
                    // Twitch upgrade only (handled just below). Don't count
                    // the stream twice in TotalStreams.
                    v.TotalStreams -= 1;
                }
                else if (v.LastStream == 0)
                {
                    v.Streak = 1;
                    v.LastOutcome = WatchStreakOutcome.Started;
                }
                else if (v.LastStream == st.CurrentStream - 1)
                {
                    v.Streak += 1;
                    v.LastOutcome = WatchStreakOutcome.Continued;
                }
                else
                {
                    v.PreviousStreak = v.Streak;   // remember what they lost
                    v.Streak = 1;
                    v.LastOutcome = WatchStreakOutcome.Reset;
                }

                // Twitch regulars keep the streak Twitch already gave them.
                // (A share means Twitch says they never broke it, so this
                //  counts as Continued even if our own count had reset.)
                if (twitchUpgrade && twitchShareValue > v.Streak)
                {
                    v.Streak = twitchShareValue;
                    v.LastOutcome = WatchStreakOutcome.Continued;
                    v.PreviousStreak = 0;
                }

                v.LastStream   = st.CurrentStream;
                v.TotalStreams += 1;
                v.LastSeenUtc  = now;
                if (v.Streak > v.BestStreak) v.BestStreak = v.Streak;

                v.LastTookLead = !string.Equals(priorLeaderKey, key, StringComparison.OrdinalIgnoreCase)
                                 && v.Streak > priorLeaderValue;

                // Leader AFTER the update, for the message tokens.
                string newLeaderKey;
                FindStreakLeader(d, plat, st, out newLeaderKey, out leaderStreak);
                WatchStreakViewer leader;
                leaderName = (newLeaderKey != null && d.Viewers.TryGetValue(newLeaderKey, out leader))
                    ? leader.UserName : "";

                // Decide the announcement INSIDE the lock, and mark it, so two
                // chat messages at once can't both announce.
                shouldAnnounce = cfg.AnnounceMode == WatchStreakAnnounceMode.Automatic
                                 && v.Streak >= cfg.AnnounceMinStreak
                                 && v.LastAnnouncedStream != st.CurrentStream;
                if (shouldAnnounce) v.LastAnnouncedStream = st.CurrentStream;

                snapshot = WatchStreakStore.Copy(v);
                return WatchStreakCountResult.Counted;
            });

            update.Result = result;
            if (result != WatchStreakCountResult.Counted)
                return update; // another action counted them a split-second earlier

            // ── Outside the lock: talk to Streamer.bot ──────────────────────
            // (Chat sends and triggers can be slow; we never hold the lock for them.)
            update.Viewer         = snapshot;
            update.Streak         = snapshot.Streak;
            update.PreviousStreak = snapshot.PreviousStreak;
            update.Outcome        = snapshot.LastOutcome;
            update.TookLead       = snapshot.LastTookLead;

            LogInfo("[WatchStreak] " + PlatformDisplay(plat) + " " + userName + " counted via " + source
                    + ": " + snapshot.LastOutcome + ", streak " + snapshot.Streak
                    + (snapshot.LastTookLead ? " (new leader)" : "") + ".");

            UpdateStreakLeaderGlobals(plat, leaderName, leaderStreak);
            FireStreakTriggers(snapshot);

            if (cfg.SendToAchievements)
            {
                FireAchievementEvent(
                    WatchStreakModuleCode,
                    WatchStreakAchievementCategory,
                    PlatformDisplay(plat),
                    userName,
                    snapshot.LastTookLead ? "top" : "",
                    snapshot.Streak);
            }

            if (shouldAnnounce)
            {
                SendWatchStreakMessage(plat, BuildSituationMessage(cfg, snapshot, plat, leaderName, leaderStreak));
                update.Announced = true;
            }

            return update;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  3. READING STREAKS (leaderboards, lookups)
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// The viewer's streak as it stands RIGHT NOW. A stored streak is only
        /// still alive if the viewer hasn't missed a stream since:
        ///   • while live (stream N):  they attended N or N-1
        ///   • while offline after N:  they attended N
        /// Otherwise the streak is already broken, so it counts as 0.
        /// </summary>
        private static int GetLiveStreak(WatchStreakViewer v, WatchStreakPlatformState st)
        {
            if (v == null || st == null || v.LastStream <= 0) return 0;
            int oldestAlive = st.IsLive ? st.CurrentStream - 1 : st.CurrentStream;
            return v.LastStream >= oldestAlive ? v.Streak : 0;
        }

        /// <summary>
        /// Top viewers on one platform, by live streak (highest first).
        /// Replaces the original "Leaderboard" action.
        /// </summary>
        public List<WatchStreakLeaderboardEntry> GetWatchStreakLeaderboard(string platform, int count = 5)
        {
            EnsureWatchStreakStarted();
            string plat = NormaliseStreakPlatform(platform);
            if (plat == null) return new List<WatchStreakLeaderboardEntry>();

            WatchStreakPlatformState st = SessionState(plat);   // ★ 2026-12-13
            return WatchStreakStore.Read(d =>
            {
                if (st.CurrentStream <= 0)
                    return new List<WatchStreakLeaderboardEntry>();

                // LEARNING NOTE — LINQ
                //   Where/Select/OrderByDescending/Take read like a sentence:
                //   "viewers on this platform, with their live streak, keep
                //   the ones above 0, biggest first, top N".
                var rows = d.Viewers.Values
                    .Where(v => string.Equals(v.Platform, plat, StringComparison.OrdinalIgnoreCase))
                    .Select(v => new { V = v, Live = GetLiveStreak(v, st) })
                    .Where(x => x.Live > 0)
                    .OrderByDescending(x => x.Live)
                    .ThenBy(x => x.V.LastSeenUtc ?? DateTime.MaxValue) // tie: who got there first
                    .Take(Math.Max(1, count))
                    .ToList();

                var list = new List<WatchStreakLeaderboardEntry>();
                for (int i = 0; i < rows.Count; i++)
                {
                    list.Add(new WatchStreakLeaderboardEntry
                    {
                        Rank       = i + 1,
                        UserName   = rows[i].V.UserName,
                        UserId     = rows[i].V.UserId,
                        Streak     = rows[i].Live,
                        BestStreak = rows[i].V.BestStreak
                    });
                }
                return list;
            });
        }

        /// <summary>
        /// One viewer's record (a copy), with Streak replaced by their LIVE
        /// streak. Returns null if we've never counted them.
        /// </summary>
        public WatchStreakViewer GetWatchStreakViewer(string platform, string userId, string userName)
        {
            EnsureWatchStreakStarted();
            string plat = NormaliseStreakPlatform(platform);
            if (plat == null) return null;
            string key = WatchStreakViewer.MakeKey(plat, userId, userName);

            WatchStreakPlatformState st = SessionState(plat);   // ★ 2026-12-13
            return WatchStreakStore.Read(d =>
            {
                WatchStreakViewer v;
                if (!d.Viewers.TryGetValue(key, out v)) return null;
                var copy = WatchStreakStore.Copy(v);
                copy.Streak = GetLiveStreak(v, st);
                return copy;
            });
        }

        // ── Settings access (used by the settings window and wrappers) ───────

        /// <summary>Current settings. Change them, then call SaveWatchStreakConfig.</summary>
        public WatchStreakConfig GetWatchStreakConfig()
        {
            EnsureWatchStreakStarted();
            return WatchStreakStore.GetConfig();
        }

        /// <summary>Saves settings to OSWData\WatchStreak\config.json.</summary>
        public void SaveWatchStreakConfig(WatchStreakConfig config)
        {
            WatchStreakStore.SaveConfig(config);
        }

        // ═════════════════════════════════════════════════════════════════════
        //  HELPERS
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Finds #1 on a platform by live streak. Returns (null, 0) if nobody
        /// has a live streak. Ties: whoever reached it first keeps it.
        /// </summary>
        private static void FindStreakLeader(WatchStreakData d, string plat, WatchStreakPlatformState st,
                                             out string leaderKey, out int leaderValue)
        {
            leaderKey = null;
            leaderValue = 0;
            DateTime leaderSeen = DateTime.MaxValue;

            foreach (var kv in d.Viewers)
            {
                if (!string.Equals(kv.Value.Platform, plat, StringComparison.OrdinalIgnoreCase)) continue;
                int live = GetLiveStreak(kv.Value, st);
                DateTime seen = kv.Value.LastSeenUtc ?? DateTime.MaxValue;
                if (live > leaderValue || (live == leaderValue && live > 0 && seen < leaderSeen))
                {
                    leaderKey   = kv.Key;
                    leaderValue = live;
                    leaderSeen  = seen;
                }
            }
        }

        /// <summary>
        /// "Twitch", "TWITCH", "twitch" → "twitch". Anything that isn't one of
        /// our three platforms → null (so we never guess wrongly).
        /// </summary>
        internal static string NormaliseStreakPlatform(string platform)
        {
            string p = (platform ?? "").Trim().ToLowerInvariant();
            if (p.Contains("youtube")) return "youtube";
            if (p.Contains("kick"))    return "kick";
            if (p.Contains("twitch"))  return "twitch";
            return null;
        }

        /// <summary>"twitch" → "Twitch", for messages and the Achievement System.</summary>
        internal static string PlatformDisplay(string plat)
        {
            switch (plat)
            {
                case "youtube": return "YouTube";
                case "kick":    return "Kick";
                default:        return "Twitch";
            }
        }

        /// <summary>
        /// Works out which platform the current event came from.
        /// Order: explicit "platform" arg → eventSource / commandSource /
        /// userType args → Streamer.bot's own GetSource().
        /// </summary>
        private string DetectStreakPlatform()
        {
            string fromArgs = GetFlexibleArg(new[] { "platform", "commandSource", "userType", "eventSource" });
            string plat = NormaliseStreakPlatform(fromArgs);
            if (plat != null) return plat;

            try { plat = NormaliseStreakPlatform(_CPH.GetSource().ToString()); }
            catch { plat = null; }
            return plat ?? "twitch";
        }

        /// <summary>Respects the shared Bot Eliminator exclusion list.</summary>
        private bool IsStreakExcluded(string userName)
        {
            try
            {
                return new BotEliminatorManager(_CPH).IsExcluded(userName);
            }
            catch
            {
                return false; // if the list can't be read, don't block real viewers
            }
        }

        /// <summary>
        /// Same globals as before, but one set per platform. Overlays can show
        /// %OSUP_WatchStreak_Leader_Twitch% and %OSUP_WatchStreak_LeaderValue_Twitch%.
        /// Also keeps writing the older Twitch globals ("topStreak" from the
        /// original action, OSUP_SAS_WatchStreak_Leader/_LeaderValue from the
        /// Achievement System) so existing overlays keep working.
        /// </summary>
        private void UpdateStreakLeaderGlobals(string plat, string leaderName, int leaderStreak)
        {
            try
            {
                string suffix = PlatformDisplay(plat);
                _CPH.SetGlobalVar("OSUP_WatchStreak_Leader_" + suffix, leaderName ?? "", true);
                _CPH.SetGlobalVar("OSUP_WatchStreak_LeaderValue_" + suffix, leaderStreak, true);
                if (plat == "twitch")
                {
                    // Globals older overlays already read, kept working:
                    _CPH.SetGlobalVar("topStreak", leaderName ?? "", false);                       // original action
                    _CPH.SetGlobalVar("OSUP_SAS_WatchStreak_Leader", leaderName ?? "", true);       // Achievement System v3.3
                    _CPH.SetGlobalVar("OSUP_SAS_WatchStreak_LeaderValue", leaderStreak, true);
                }
            }
            catch (Exception ex)
            {
                LogWarn("[WatchStreak] Couldn't update leader globals: " + ex.Message);
            }
        }

        /// <summary>
        /// Fires our custom triggers with the details as args (oswStreak.*).
        /// Args: oswStreak.platform, .user, .userId, .streak, .best, .previous,
        ///       .total, .outcome (Started/Continued/Reset), .tookLead
        /// </summary>
        private void FireStreakTriggers(WatchStreakViewer v)
        {
            try
            {
                _CPH.SetArgument("oswStreak.platform", PlatformDisplay(v.Platform));
                _CPH.SetArgument("oswStreak.user",     v.UserName);
                _CPH.SetArgument("oswStreak.userId",   v.UserId);
                _CPH.SetArgument("oswStreak.streak",   v.Streak);
                _CPH.SetArgument("oswStreak.best",     v.BestStreak);
                _CPH.SetArgument("oswStreak.previous", v.PreviousStreak);
                _CPH.SetArgument("oswStreak.total",    v.TotalStreams);
                _CPH.SetArgument("oswStreak.outcome",  v.LastOutcome.ToString());
                _CPH.SetArgument("oswStreak.tookLead", v.LastTookLead);

                _CPH.TriggerCodeEvent(StreakEvt_Counted, true);
                if (v.LastOutcome == WatchStreakOutcome.Reset)
                    _CPH.TriggerCodeEvent(StreakEvt_Reset, true);
                if (v.LastTookLead)
                    _CPH.TriggerCodeEvent(StreakEvt_NewLeader, true);
            }
            catch (Exception ex)
            {
                // The streak is already saved; an alert problem mustn't undo that.
                LogWarn("[WatchStreak] Couldn't fire custom triggers: " + ex.Message);
            }
        }
    }
}
