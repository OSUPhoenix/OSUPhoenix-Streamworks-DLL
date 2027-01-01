// =============================================================================
// OSWTools — Functions/watchstreak/WatchStreakMessages.cs
//
// NEW FILE (partial class OSWLib). Everything the Watch Streak SAYS in chat:
//   • the streak update after a viewer is counted   (BuildSituationMessage)
//   • the !streak command                           (WatchStreakOnCommand)
//   • the leaderboard command                       (WatchStreakOnLeaderboardCommand)
//   • the channel point / reward redeem             (WatchStreakOnRedeem)
//
// WHAT CHANGED FROM THE ORIGINAL
//   • Messages go back to the platform the viewer is on, using the DLL's
//     existing SendMessageToPlatform. The original always used
//     CPH.SendMessage, which is Twitch-only.
//   • The three hard-coded messages ("claimed the lead", "still holding",
//     "keep going to dethrone") are now templates the streamer can edit in
//     the settings window, with the original wording as the defaults.
//   • The leaderboard joins entries with " | " instead of "\n". Twitch,
//     YouTube and Kick chat all ignore line breaks, so the original's list
//     came out as one squashed line anyway.
//
// WHICH MESSAGE IS PICKED (BuildSituationMessage), in priority order:
//   1. Reset      → MsgReset      "your 12 stream streak ended..."
//   2. Started    → MsgStarted    "your watch streak starts now..."
//   3. Took lead  → MsgTookLead   "you have claimed the lead..."
//   4. Is leader  → MsgIsLeader   "still holding the top watch streak..."
//   5. Otherwise  → MsgContinued  "keep going to dethrone {leader}..."
// =============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using OSWTools.Functions.WatchStreak;

namespace OSWTools
{
    public partial class OSWLib
    {
        // ═════════════════════════════════════════════════════════════════════
        //  COMMANDS AND REDEEMS (called from the Streamer.bot wrappers)
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// The !streak command. Works on Twitch, YouTube and Kick (turn all
        /// three sources on in the command's settings).
        ///
        /// • Announce Mode = Command, and the viewer has been counted this
        ///   stream but not announced yet → posts their streak update
        ///   (the same message Automatic mode would have posted).
        /// • Otherwise → posts their status: streak, best, total, leader.
        /// </summary>
        public bool WatchStreakOnCommand()
        {
            EnsureWatchStreakStarted();
            string plat     = DetectStreakPlatform();
            string userName = GetFlexibleArg(new[] { "user", "userName", "displayName" });
            string userId   = GetFlexibleArg(new[] { "userId" });
            if (string.IsNullOrWhiteSpace(userName)) return true;

            var cfg = WatchStreakStore.GetConfig();
            if (!cfg.Enabled || !cfg.IsPlatformEnabled(plat)) return true;

            // A command is a chat message too, so it also counts them as
            // attending (and does nothing if they're already counted).
            RecordWatchStreakAttendance(plat, userId, userName, "command");

            if (cfg.AnnounceMode == WatchStreakAnnounceMode.Command && TryAnnounceOnce(plat, userId, userName))
                return true;

            SendStatusMessage(cfg, plat, userId, userName);
            return true;
        }

        /// <summary>
        /// The channel point / reward redeem.
        ///
        /// Only does something when Announce Mode = ChannelPoint. Redeeming
        /// counts the viewer as attending (they're clearly here), then posts
        /// their streak update. Redeeming again in the same stream posts
        /// their status instead, so it's never silent.
        /// </summary>
        public bool WatchStreakOnRedeem()
        {
            EnsureWatchStreakStarted();
            var cfg = WatchStreakStore.GetConfig();
            if (cfg.AnnounceMode != WatchStreakAnnounceMode.ChannelPoint)
            {
                LogDebug("[WatchStreak] Redeem ignored: Announce Mode is " + cfg.AnnounceMode + ".");
                return true;
            }

            string plat     = DetectStreakPlatform();
            string userName = GetFlexibleArg(new[] { "user", "userName", "displayName" });
            string userId   = GetFlexibleArg(new[] { "userId" });
            if (string.IsNullOrWhiteSpace(userName)) return true;

            RecordWatchStreakAttendance(plat, userId, userName, "redeem");
            if (!TryAnnounceOnce(plat, userId, userName))
                SendStatusMessage(cfg, plat, userId, userName);
            return true;
        }

        /// <summary>
        /// The leaderboard command (replaces the original "Leaderboard" action).
        /// Shows the top viewers on the platform the command was typed on.
        /// </summary>
        public bool WatchStreakOnLeaderboardCommand()
        {
            EnsureWatchStreakStarted();
            var cfg = WatchStreakStore.GetConfig();
            string plat = DetectStreakPlatform();
            if (!cfg.Enabled || !cfg.IsPlatformEnabled(plat)) return true;

            var board = GetWatchStreakLeaderboard(plat, cfg.LeaderboardSize);
            if (board.Count == 0)
            {
                SendWatchStreakMessage(plat, ApplyTemplate(cfg.MsgLeaderboardEmpty, "platform", PlatformDisplay(plat)));
                return true;
            }

            string header = ApplyTemplate(cfg.MsgLeaderboardHeader,
                "count", board.Count.ToString(),
                "platform", PlatformDisplay(plat));

            var parts = board.Select(e => ApplyTemplate(cfg.MsgLeaderboardEntry,
                "rank",   e.Rank.ToString(),
                "user",   e.UserName,
                "streak", e.Streak.ToString(),
                "best",   e.BestStreak.ToString()));

            SendWatchStreakMessage(plat, header + " " + string.Join(" | ", parts));
            return true;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  MESSAGE BUILDING
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Picks the right streak-update message for what just happened to
        /// the viewer (see the priority list at the top of this file) and
        /// fills in the tokens.
        /// </summary>
        internal string BuildSituationMessage(WatchStreakConfig cfg, WatchStreakViewer v,
                                              string plat, string leaderName, int leaderStreak)
        {
            bool isLeader = string.Equals(leaderName, v.UserName, StringComparison.OrdinalIgnoreCase);

            string template;
            if (v.LastOutcome == WatchStreakOutcome.Reset)        template = cfg.MsgReset;
            else if (v.LastOutcome == WatchStreakOutcome.Started) template = cfg.MsgStarted;
            else if (v.LastTookLead)                              template = cfg.MsgTookLead;
            else if (isLeader)                                    template = cfg.MsgIsLeader;
            else                                                  template = cfg.MsgContinued;

            return FillStreakTokens(template, v, plat, leaderName, leaderStreak);
        }

        /// <summary>
        /// Replaces every {token} in a template with this viewer's numbers.
        /// Uses the DLL's existing ApplyTemplate (Core/Chat.cs).
        /// </summary>
        internal string FillStreakTokens(string template, WatchStreakViewer v,
                                         string plat, string leaderName, int leaderStreak)
        {
            return ApplyTemplate(template,
                "user",         v.UserName ?? "",
                "streak",       v.Streak.ToString(),
                "best",         v.BestStreak.ToString(),
                "previous",     v.PreviousStreak.ToString(),
                "total",        v.TotalStreams.ToString(),
                "leader",       string.IsNullOrEmpty(leaderName) ? "nobody yet" : leaderName,
                "leaderStreak", leaderStreak.ToString(),
                "platform",     PlatformDisplay(plat));
        }

        /// <summary>
        /// Sends a message to the viewer's own platform, as the bot if the
        /// settings say so. Thin layer over the DLL's SendMessageToPlatform.
        /// </summary>
        internal void SendWatchStreakMessage(string plat, string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            var cfg = WatchStreakStore.GetConfig();
            SendMessageToPlatform(plat, message, cfg.SendAsBot);
        }

        // ── Internal helpers ────────────────────────────────────────────────

        /// <summary>
        /// Posts the streak update for a viewer who was counted this stream
        /// but hasn't had it announced yet. Returns false (and posts nothing)
        /// if there's nothing new to announce.
        ///
        /// Marks the announcement INSIDE the store's lock so a double-click
        /// on a redeem, or two !streak commands, can't announce twice.
        /// </summary>
        private bool TryAnnounceOnce(string plat, string userId, string userName)
        {
            var cfg = WatchStreakStore.GetConfig();
            string key = WatchStreakViewer.MakeKey(plat, userId, userName);

            WatchStreakViewer snapshot = null;
            string leaderName = "";
            int leaderStreak = 0;
            WatchStreakPlatformState st = SessionState(plat);   // ★ 2026-12-13: shared tracker

            bool go = WatchStreakStore.Mutate(d =>
            {
                WatchStreakViewer v;
                if (st.CurrentStream <= 0) return false;
                if (!d.Viewers.TryGetValue(key, out v)) return false;
                if (v.LastStream != st.CurrentStream) return false;          // not counted this stream
                if (v.LastAnnouncedStream == st.CurrentStream) return false;  // already announced
                if (v.Streak < cfg.AnnounceMinStreak) return false;

                v.LastAnnouncedStream = st.CurrentStream;

                string leaderKey;
                FindStreakLeader(d, plat, st, out leaderKey, out leaderStreak);
                WatchStreakViewer leader;
                leaderName = (leaderKey != null && d.Viewers.TryGetValue(leaderKey, out leader)) ? leader.UserName : "";
                snapshot = WatchStreakStore.Copy(v);
                return true;
            });

            if (!go) return false;
            SendWatchStreakMessage(plat, BuildSituationMessage(cfg, snapshot, plat, leaderName, leaderStreak));
            return true;
        }

        /// <summary>Posts "your streak is X (best Y)..." or "you don't have a streak yet".</summary>
        private void SendStatusMessage(WatchStreakConfig cfg, string plat, string userId, string userName)
        {
            var v = GetWatchStreakViewer(plat, userId, userName);
            var board = GetWatchStreakLeaderboard(plat, 1);
            string leaderName   = board.Count > 0 ? board[0].UserName : "";
            int    leaderStreak = board.Count > 0 ? board[0].Streak   : 0;

            if (v == null || v.Streak <= 0)
            {
                var blank = new WatchStreakViewer { UserName = userName, Platform = plat };
                if (v != null) { blank.BestStreak = v.BestStreak; blank.TotalStreams = v.TotalStreams; }
                SendWatchStreakMessage(plat, FillStreakTokens(cfg.MsgNoStreak, blank, plat, leaderName, leaderStreak));
                return;
            }

            SendWatchStreakMessage(plat, FillStreakTokens(cfg.MsgStatus, v, plat, leaderName, leaderStreak));
        }
    }
}
