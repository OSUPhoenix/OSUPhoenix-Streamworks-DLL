// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Functions/Achievements/AchievementLeaderboard.cs   ★ 2026-12-18
//
//  The Achievement System's side of the OSW Leaderboard: it hands the
//  points table to the leaderboard hub (OSWLeaderboards, Extensions/) as
//  the board "achievements", and asks the hub to show it.
//
//  ── WHICH VISUAL ────────────────────────────────────────────────────
//  SAS → Visuals tab → "Leaderboard on screen" (SasSettings.LeaderboardVisual):
//    "Streamworks"  the OSW Leaderboard overlay (styled in the Style Picker)
//    "Premade"      the old "[Alert] Leaderboard" OBS scene (code stays in
//                   the SAS script; nothing worth hiding there)
//    "Off"          no visual: the leaderboard method posts the top 5 in chat
//    ""             never chosen (settings from before 2026-12-18):
//                   "Premade" if the alerts use OBS Premade, else "Off",
//                   so nobody's stream changes until they pick.
//
//  ── KEEPING THE HUB'S COPY CURRENT ──────────────────────────────────
//  The hub can also show the board without asking SAS (!leaderboard
//  command, hotkey, timer on its Show action). It shows the scores SAS
//  last published, so SAS publishes whenever points change:
//    • after every award (the engine calls Changed()),
//    • after a reset (InvalidateAchievementStats),
//    • at most once every PublishEvery: a burst of awards (a raid of
//      first chatters, a hype train) is ONE rebuild, not twenty. A change
//      inside that window is published by the next award or chat message,
//      and always right before SAS shows the board itself.
//  Only while "Streamworks" is chosen: with any other choice SAS doesn't
//  write a board file at all.
//
//  ── ★ 2026-12-21: TWO BOARDS ────────────────────────────────────────
//    "achievements"         all time (subtitle "All time")
//    "achievements-stream"  points earned THIS stream (title "Top Achievers",
//                           subtitle "This stream"). Between streams it
//                           keeps the last stream, so it works as a recap on
//                           the "Stream Ended" trigger. When a new stream
//                           opens, the board is published empty (on the next
//                           award or chat), so it never shows last stream's
//                           numbers as "this stream".
//  Both are published together, under the same throttle and the same
//  setting. The hub's !leaderboard command finds the second one with
//  "!leaderboard stream".
//
//  ── WHAT GOES TO THE HUB ────────────────────────────────────────────
//  Everyone with points (AchievementStats.AllTime, the same cached list
//  the Info Panel uses), each with platform + user ID so a renamed viewer
//  stays one person. The hub sorts, removes Bot Eliminator names, keeps
//  the top N and looks up profile pictures.
// ═══════════════════════════════════════════════════════════════════

using System;
using System.Collections.Generic;
using System.Linq;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Achievements
{
    internal static class AchievementLeaderboard
    {
        /// <summary>The hub's board id. Built into the leaderboard component (title, icon, unit).</summary>
        internal const string BoardId = "achievements";
        /// <summary>★ 2026-12-21: points earned this stream. Not built into the component, so its title comes from Info().</summary>
        internal const string StreamBoardId = "achievements-stream";

        internal const string ModeOff = "Off";
        internal const string ModeStreamworks = "Streamworks";
        internal const string ModePremade = "Premade";

        /// <summary>Longest a change waits before it's published (bursts of awards = one publish).</summary>
        internal static TimeSpan PublishEvery = TimeSpan.FromSeconds(15);
        internal static Func<DateTime> Clock = () => DateTime.UtcNow;   // tests replace this

        private static readonly object _gate = new object();
        private static bool _dirty = true;                  // true at start: publish once after Streamer.bot starts
        private static DateTime _lastPublish = DateTime.MinValue;
        private static string _publishedStreamKey;          // ★ 2026-12-21: the stream the hub's "this stream" board is about

        /// <summary>The visual to use, with "never chosen" worked out (see the top of the file).</summary>
        internal static string Mode(SasSettings s)
        {
            string m = (s == null ? "" : s.LeaderboardVisual) ?? "";
            if (m.Equals(ModeStreamworks, StringComparison.OrdinalIgnoreCase)) return ModeStreamworks;
            if (m.Equals(ModePremade, StringComparison.OrdinalIgnoreCase)) return ModePremade;
            if (m.Equals(ModeOff, StringComparison.OrdinalIgnoreCase)) return ModeOff;
            // Never chosen: keep what the stream already had.
            return s != null && (s.VisualMode ?? "").Equals("Premade", StringComparison.OrdinalIgnoreCase)
                ? ModePremade : ModeOff;
        }

        // ★ 2026-12-21: while a chat message is being handled, awards only mark
        // the board as changed; the chat handler publishes once at the end, so
        // the board carries ALL of that message's awards (a chat counter point,
        // a first-chatter spot and a phrase can all land on one message).
        // ThreadStatic: each Streamer.bot action runs on its own thread.
        [ThreadStatic] private static int _deferDepth;

        /// <summary>Hold publishing until EndDefer (the chat handler wraps each message).</summary>
        internal static void BeginDefer() { _deferDepth++; }
        internal static void EndDefer() { if (_deferDepth > 0) _deferDepth--; }

        /// <summary>Points changed: publish now, or soon (see PublishEvery).</summary>
        internal static void Changed(OSWLib lib, IInlineInvokeProxy cph, SasSettings s)
        {
            lock (_gate) _dirty = true;
            if (_deferDepth > 0) return;   // the chat handler publishes at the end of the message
            MaybePublish(lib, cph, s, force: false);
        }

        /// <summary>
        /// Publish if something changed and the last publish is old enough
        /// (or force). Cheap when nothing changed, so it's fine on every chat
        /// message. Returns true if it published.
        /// </summary>
        internal static bool MaybePublish(OSWLib lib, IInlineInvokeProxy cph, SasSettings s, bool force)
        {
            if (Mode(s) != ModeStreamworks) return false;
            string streamKey = AchievementStats.StreamBoardKey();   // ★ 2026-12-21
            lock (_gate)
            {
                if (streamKey != _publishedStreamKey) _dirty = true;   // a new stream opened: its board starts empty
                if (!_dirty && !force) return false;
                if (!force && Clock() - _lastPublish < PublishEvery) return false;
                _dirty = false;
                _lastPublish = Clock();
                _publishedStreamKey = streamKey;
            }
            try
            {
                OSWLeaderboards.Publish(cph, BoardId, Entries(lib, cph, BoardId), Info(BoardId));
                OSWLeaderboards.Publish(cph, StreamBoardId, Entries(lib, cph, StreamBoardId), Info(StreamBoardId));   // ★ 2026-12-21
                return true;
            }
            catch (Exception ex)
            {
                lock (_gate) _dirty = true;   // try again next time
                lib.LogWarn("[Leaderboard] Couldn't publish the achievements board: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Show the board through the hub (its "OSW Leaderboard - Show" action
        /// and the blocking display queue). Publishes fresh numbers first.
        /// False = the hub couldn't take it (the Show action is missing).
        /// </summary>
        internal static bool Show(OSWLib lib, IInlineInvokeProxy cph, string boardId)   // ★ 2026-12-21: which board
        {
            List<LeaderboardEntry> entries;
            try { entries = Entries(lib, cph, boardId); }
            catch (Exception ex)
            {
                lib.LogWarn("[Leaderboard] Couldn't read the points: " + ex.Message);
                return false;
            }
            bool shown;
            try { shown = OSWLeaderboards.PublishAndShow(cph, boardId, entries, Info(boardId)); }
            catch (Exception ex)
            {
                lib.LogWarn("[Leaderboard] The leaderboard hub failed: " + ex.Message);
                return false;
            }
            // PublishAndShow saved this board. The other one may still be waiting, so the
            // throttle isn't reset; the next award or chat publishes it if needed.
            if (boardId == StreamBoardId) lock (_gate) _publishedStreamKey = AchievementStats.StreamBoardKey();
            return shown;
        }

        /// <summary>Forget the throttle (tests).</summary>
        internal static void Reset()
        {
            lock (_gate) { _dirty = true; _lastPublish = DateTime.MinValue; _publishedStreamKey = null; }
        }

        // Everyone with points, as the hub wants them. maxAge 300 s like the
        // Info Panel: a new award changes the feed version, which rescans anyway.
        private static List<LeaderboardEntry> Entries(OSWLib lib, IInlineInvokeProxy cph, string boardId)
        {
            var leaders = boardId == StreamBoardId
                ? AchievementStats.StreamAll(lib, cph)        // ★ 2026-12-21
                : AchievementStats.AllTime(lib, cph, 300);
            return leaders
                .Select(l => new LeaderboardEntry((l.Platform ?? "").ToLowerInvariant(), l.UserId ?? "", l.User ?? "", l.Points))
                .ToList();
        }

        // ★ 2026-12-21: "achievements" is built into the component (title, icon,
        // unit). "achievements-stream" isn't, so it gets its title here.
        private static LeaderboardInfo Info(string boardId) => boardId == StreamBoardId
            ? new LeaderboardInfo { Title = "Top Achievers", Subtitle = "This stream" }
            : new LeaderboardInfo { Subtitle = "All time" };
    }
}
