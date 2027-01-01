// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Functions/Achievements/OSWLib.Achievements.cs DLL v1.3.0
//
//  ★ NEW FILE. The public achievement API on OSWLib ("Lib.*").
//
//  This file only forwards calls and handles errors. The real work is in
//  AchievementFeed and AchievementStats, which are `internal`: visible
//  inside OSWTools.dll, invisible to scripts. Scripts get a small,
//  stable set of methods and nothing else to depend on, the same split
//  GifBattlerEngine uses.
//
//  ── WHO CALLS WHAT ──────────────────────────────────────────────────
//   Achievement System (sender)
//     Lib.RegisterAchievementTriggers()         at start-up
//     Lib.PublishAchievementAward(award)        each time one is earned
//     Lib.InvalidateAchievementStats(...)       after reset commands
//
//   Info Panel / other widgets (readers)
//     Lib.RegisterAchievementTriggers()         at start-up
//     Lib.TakeNewAchievementAwards("INFO")      on the trigger AND on the Timer
//     Lib.GetTopAchiever()                      all-time #1 (cached)
//     Lib.GetTodaysTopAchiever()                today's #1 (running tally)
//     Lib.GetAchievementLeaderboard(5)          top N all-time
//     Lib.GetAchievementPoints(platform, user)  one viewer's total
//
//  ── STREAMER.BOT SETUP (once) ───────────────────────────────────────
//  Add a trigger to the Info Panel action that runs
//  OnInfoPanelAchievementEvent:
//      Custom → OSWTools → Achievements → "Achievement Awarded"
//  Without it everything still works; updates just wait for the next
//  Info Panel Timer tick instead of appearing instantly.
// ═══════════════════════════════════════════════════════════════════

using System;
using System.Collections.Generic;
using System.Linq;
using OSWTools.Functions.Achievements;

namespace OSWTools
{
    public partial class OSWLib
    {
        /// <summary>
        /// Registers the "Achievement Awarded" custom trigger (once per session).
        /// Safe to call from every tool's start-up.
        /// </summary>
        public bool RegisterAchievementTriggers()
        {
            bool ok = AchievementFeed.RegisterTrigger(_CPH);
            if (!ok)
                LogWarn("[Achievements] Couldn't register the 'Achievement Awarded' trigger. " +
                        "Readers will still update on their Timer.");
            return ok;
        }

        /// <summary>
        /// SAS calls this once per earned achievement. Stores the award as one
        /// complete record, adds it to today's tally, then rings the
        /// "Achievement Awarded" trigger.
        ///
        /// Returns the award's Seq, or 0 if it was rejected (no user / name).
        /// Never throws: a feed problem must not stop SAS from awarding.
        /// </summary>
        public int PublishAchievementAward(AchievementAward award)
        {
            if (award == null || string.IsNullOrWhiteSpace(award.User) || string.IsNullOrWhiteSpace(award.Name))
            {
                LogWarn("[Achievements] Publish skipped: award is missing a user or a name.");
                return 0;
            }

            int seq;
            try
            {
                seq = AchievementFeed.Append(_CPH, award);
            }
            catch (Exception ex)
            {
                LogError("[Achievements] Couldn't store award in the feed: " + ex.Message);
                return 0;
            }

            // Tally and doorbell are separate try-blocks: if one fails, the
            // other still happens, and the award is already safely stored.
            try { AchievementStats.AddToToday(award); }
            catch (Exception ex) { LogWarn("[Achievements] Today's tally not updated: " + ex.Message); }

            // ★ 2026-12-21: the "this stream" tally (OSW Leaderboard board "achievements-stream")
            try { AchievementStats.AddToStream(award); }
            catch (Exception ex) { LogWarn("[Achievements] This stream's tally not updated: " + ex.Message); }

            try { AchievementFeed.RingDoorbell(_CPH, award); }
            catch (Exception ex) { LogWarn("[Achievements] Trigger not fired (readers will catch up on their Timer): " + ex.Message); }

            LogDebug($"[Achievements] Published #{seq}: {award.Platform}/{award.User} earned '{award.Name}' (+{award.Points}).");
            return seq;
        }

        /// <summary>
        /// Every award this reader hasn't received yet, oldest first. Each award is
        /// given to each reader exactly once, even when the trigger and the Timer
        /// both ask at the same moment. Use a short fixed name per tool ("INFO").
        /// </summary>
        public List<AchievementAward> TakeNewAchievementAwards(string consumerKey)
        {
            try
            {
                int skipped;
                var list = AchievementFeed.TakeNew(_CPH, consumerKey, out skipped);
                if (skipped > 0)
                    LogWarn($"[Achievements] '{consumerKey}' missed {skipped} older award(s): they'd already " +
                            $"dropped out of the last-{AchievementFeed.MaxRecords} buffer.");
                return list;
            }
            catch (Exception ex)
            {
                LogError("[Achievements] Couldn't read the feed: " + ex.Message);
                return new List<AchievementAward>();
            }
        }

        /// <summary>The newest award this session (or null). Doesn't affect any reader's position.</summary>
        public AchievementAward GetLatestAchievementAward()
        {
            try { return AchievementFeed.Latest(_CPH); }
            catch { return null; }
        }

        /// <summary>
        /// All-time leaderboard, highest first. Cached: rebuilt only after a new
        /// award or once the cache is older than maxAgeSeconds.
        /// </summary>
        public List<AchievementLeader> GetAchievementLeaderboard(int count = 5, int maxAgeSeconds = 300)
        {
            try
            {
                return AchievementStats.AllTime(this, _CPH, maxAgeSeconds).Take(Math.Max(1, count)).ToList();
            }
            catch (Exception ex)
            {
                LogWarn("[Achievements] Leaderboard read failed: " + ex.Message);
                return new List<AchievementLeader>();
            }
        }

        /// <summary>All-time #1, or null if nobody has points yet.</summary>
        public AchievementLeader GetTopAchiever(int maxAgeSeconds = 300) =>
            GetAchievementLeaderboard(1, maxAgeSeconds).FirstOrDefault();

        /// <summary>Today's (UTC) #1 by points earned today, or null.</summary>
        public AchievementLeader GetTodaysTopAchiever()
        {
            try { return AchievementStats.TodayTop(1).FirstOrDefault(); }
            catch (Exception ex)
            {
                LogWarn("[Achievements] Today's leaderboard read failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>One viewer's total achievement points (reads SAS's progress directly, not the cache).</summary>
        public int GetAchievementPoints(string platform, string user)
        {
            if (string.IsNullOrWhiteSpace(user)) return 0;
            string json = GetUserVar<string>((platform ?? "twitch").ToLowerInvariant(), user,
                                             AchievementStats.ProgressVar, "{}");
            return AchievementStats.SumPoints(json);
        }

        /// <summary>
        /// Forget cached leaderboard numbers. SAS calls this after its reset
        /// commands; pass clearToday: true to also wipe today's tally.
        /// </summary>
        public void InvalidateAchievementStats(bool clearToday = false)
        {
            AchievementStats.Invalidate();
            if (clearToday)
            {
                try { AchievementStats.ClearToday(); }
                catch (Exception ex) { LogWarn("[Achievements] Couldn't clear today's tally: " + ex.Message); }
                try { AchievementStats.ClearStream(); }   // ★ 2026-12-21
                catch (Exception ex) { LogWarn("[Achievements] Couldn't clear this stream's tally: " + ex.Message); }
            }
            // ★ 2026-12-18: a reset changes the leaderboard: publish it now.
            try { AchievementLeaderboard.Changed(this, _CPH, AchievementStore.LoadSettings(_CPH)); }
            catch (Exception ex) { LogWarn("[Leaderboard] Couldn't update the board after the reset: " + ex.Message); }
        }

        // ── ★ 2026-12-18: the OSW Leaderboard ─────────────────────────────────

        /// <summary>
        /// "Streamworks", "Premade" or "Off": what SAS's leaderboard method
        /// should show (Visuals tab → Leaderboard on screen).
        /// </summary>
        public string AchievementLeaderboardMode(SasSettings settings) => AchievementLeaderboard.Mode(settings);

        /// <summary>
        /// Shows the achievements board on the OSW Leaderboard overlay (through
        /// the hub's "OSW Leaderboard - Show" action and its blocking queue),
        /// with fresh numbers. Returns false if the hub couldn't take it, so
        /// the caller can post to chat instead.
        /// </summary>
        public bool ShowAchievementLeaderboard()
        {
            bool shown = AchievementLeaderboard.Show(this, _CPH, AchievementLeaderboard.BoardId);
            if (!shown)
                LogWarn("[Leaderboard] The board wasn't shown: add the \"OSW Leaderboard - Show\" action (see the OSW Leaderboard README). Posting to chat instead.");
            return shown;
        }

        /// <summary>
        /// ★ 2026-12-21: shows "This stream" (points earned during the current
        /// stream, or the last one between streams) on the OSW Leaderboard
        /// overlay. False = the hub couldn't take it (post to chat instead).
        /// </summary>
        public bool ShowAchievementStreamLeaderboard()
        {
            bool shown = AchievementLeaderboard.Show(this, _CPH, AchievementLeaderboard.StreamBoardId);
            if (!shown)
                LogWarn("[Leaderboard] The \"This stream\" board wasn't shown: add the \"OSW Leaderboard - Show\" action. Posting to chat instead.");
            return shown;
        }

        /// <summary>★ 2026-12-21: this stream's top viewers (for the chat version), highest first.</summary>
        public List<AchievementLeader> GetStreamAchievementTop(int count)
        {
            try { return AchievementStats.StreamAll(this, _CPH).Take(Math.Max(1, count)).ToList(); }
            catch (Exception ex)
            {
                LogWarn("[Achievements] Couldn't read this stream's points: " + ex.Message);
                return new List<AchievementLeader>();
            }
        }
    }
}
