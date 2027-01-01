// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Functions/Achievements/AchievementFeed.cs    DLL v1.3.0
//
//  ★ NEW FILE. The "mailbox + doorbell" between the Achievement System
//  and everything that wants to know when an achievement is earned.
//
//  ── THE PROBLEM IT SOLVES ───────────────────────────────────────────
//  The Info Panel used to poll four loose SAS globals on a timer and
//  compare a "name|user|points|exclusive" signature with the last one
//  it saw. That approach:
//    • swallowed repeat awards (same viewer + same achievement + same
//      points gives the same signature, so it looked like "nothing new"),
//    • lost every award but the last when several landed between ticks,
//    • could read the globals half-written (SAS writes them one by one
//      with a Wait(10) in between),
//    • never told the panel which platform the viewer was on.
//
//  ── HOW IT WORKS NOW ────────────────────────────────────────────────
//
//    SAS ProcessEvent
//        │  Lib.PublishAchievementAward(award)
//        ▼
//    ┌─ MAILBOX (this file) ─────────────────────────────────────────┐
//    │ 1. stamp award with the next sequence number (Seq)           │
//    │ 2. append it to the feed (last 50 kept)                       │
//    │ 3. add its points to today's tally (AchievementStats)         │
//    └───────────────────────────────────────────────────────────────┘
//        │  then ring the DOORBELL:
//        ▼  TriggerCodeEvent("osw_achievement_awarded")
//    Streamer.bot runs every action with the custom trigger
//    OSWTools → Achievements → "Achievement Awarded"
//        │
//        ▼
//    Info Panel: Lib.TakeNewAchievementAwards("INFO")
//        "Give me everything after the last Seq I saw."
//
//  The doorbell only says "check your mail"; the feed holds the data.
//  So if a doorbell ring is missed (trigger not wired, action queue
//  busy, Info Panel recompiled), the next Timer tick still finds every
//  award in the mailbox. Each reader keeps its own bookmark (cursor), so
//  each award is handed to each reader exactly once.
//
//  ── WHERE THE DATA LIVES ────────────────────────────────────────────
//  Non-persisted Streamer.bot globals. They're shared by every script in
//  the Streamer.bot process and are wiped on restart, which is what we
//  want: the feed is "what happened this session". Lasting results (the
//  panel's "Latest Achievement" slide) are saved by each reader itself.
//
//    OSW_AchFeed_Session      random id, new each SB session
//    OSW_AchFeed_Seq          highest Seq handed out so far
//    OSW_AchFeed_Records      JSON array of the last 50 awards
//    OSW_AchFeed_Cursor_<X>   reader X's bookmark: "<session>|<seq>"
//
//  The session id is why a restart can't confuse a reader. A bookmark
//  from an old session ("abc|57") doesn't match the new session, so the
//  reader starts again from 0 instead of waiting for Seq 58.
// ═══════════════════════════════════════════════════════════════════

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Achievements
{
    internal static class AchievementFeed
    {
        // ── Custom trigger (the doorbell) ──────────────────────────────────
        // eventName is permanent: actions in Streamer.bot are wired to it.
        internal const string EventName          = "osw_achievement_awarded";
        internal const string TriggerDisplayName = "Achievement Awarded";
        private static readonly string[] TriggerCategories = { "OSWTools", "Achievements" };

        // Args the doorbell passes along, for anyone who wants to build their
        // own action on it (%oswAchievement.name%, %oswAchievement.user%, ...).
        // The Info Panel doesn't need them: it reads the mailbox instead.
        internal const string ArgPrefix = "oswAchievement.";

        // ── Mailbox storage (non-persisted globals) ────────────────────────
        private const string G_Session      = "OSW_AchFeed_Session";
        private const string G_Seq          = "OSW_AchFeed_Seq";
        private const string G_Records      = "OSW_AchFeed_Records";
        private const string G_CursorPrefix = "OSW_AchFeed_Cursor_";

        /// <summary>How many recent awards the mailbox keeps.</summary>
        internal const int MaxRecords = 50;

        // One lock for every read-modify-write below. Two SAS events can run at
        // the same time (Streamer.bot runs actions in parallel unless they share
        // a blocking queue), and without the lock both could claim Seq 42.
        private static readonly object _lock = new object();

        private static bool _triggerRegistered;

        // ── Doorbell registration ──────────────────────────────────────────

        /// <summary>
        /// Makes "Achievement Awarded" appear under Custom → OSWTools →
        /// Achievements in Streamer.bot's trigger menu. Once per session.
        /// Both SAS and the Info Panel call this at start-up, so the trigger
        /// shows up whichever one loads first.
        /// </summary>
        internal static bool RegisterTrigger(IInlineInvokeProxy cph)
        {
            lock (_lock)
            {
                if (_triggerRegistered) return true;
                try
                {
                    _triggerRegistered = cph.RegisterCustomTrigger(TriggerDisplayName, EventName, TriggerCategories);
                }
                catch
                {
                    _triggerRegistered = false;
                }
                return _triggerRegistered;
            }
        }

        // ── Writer side (SAS) ──────────────────────────────────────────────

        /// <summary>
        /// Stores the award and returns its Seq. Doesn't ring the doorbell:
        /// the caller does that AFTER the lock is released (see OSWLib).
        /// </summary>
        internal static int Append(IInlineInvokeProxy cph, AchievementAward award)
        {
            lock (_lock)
            {
                string session = cph.GetGlobalVar<string>(G_Session, false);
                if (string.IsNullOrEmpty(session))
                {
                    session = Guid.NewGuid().ToString("N");
                    cph.SetGlobalVar(G_Session, session, false);
                }

                int seq = cph.GetGlobalVar<int>(G_Seq, false) + 1;

                award.Seq = seq;
                award.Platform = ProperPlatform(award.Platform);
                if (string.IsNullOrWhiteSpace(award.EarnedUtc))
                    award.EarnedUtc = DateTime.UtcNow.ToString("o");

                var records = ReadRecords(cph);
                records.Add(award);
                if (records.Count > MaxRecords)
                    records.RemoveRange(0, records.Count - MaxRecords);

                // Records first, Seq second. Every reader takes the same lock, so
                // the order doesn't matter today. It still protects a future
                // reader that peeks at Seq without locking.
                cph.SetGlobalVar(G_Records, JsonConvert.SerializeObject(records), false);
                cph.SetGlobalVar(G_Seq, seq, false);

                return seq;
            }
        }

        /// <summary>
        /// Rings the doorbell. The listening actions get the award as
        /// %oswAchievement.*% args. useArgs: true is what forwards those args;
        /// with false the listener would receive nothing.
        /// </summary>
        internal static void RingDoorbell(IInlineInvokeProxy cph, AchievementAward a)
        {
            cph.SetArgument(ArgPrefix + "seq",           a.Seq);
            cph.SetArgument(ArgPrefix + "achievementId", a.AchievementId ?? "");
            cph.SetArgument(ArgPrefix + "name",          a.Name ?? "");
            cph.SetArgument(ArgPrefix + "user",          a.User ?? "");
            cph.SetArgument(ArgPrefix + "platform",      a.Platform ?? "");
            cph.SetArgument(ArgPrefix + "points",        a.Points);
            cph.SetArgument(ArgPrefix + "userTotal",     a.UserTotal);
            cph.SetArgument(ArgPrefix + "alertType",     a.AlertType ?? "Standard");
            cph.SetArgument(ArgPrefix + "isExclusive",   a.IsExclusive);
            cph.SetArgument(ArgPrefix + "multiplier",    a.Multiplier);
            cph.SetArgument(ArgPrefix + "hype",          a.Hype);
            cph.SetArgument(ArgPrefix + "category",      a.Category ?? "");
            cph.SetArgument(ArgPrefix + "qualifier",     a.Qualifier ?? "");
            cph.SetArgument(ArgPrefix + "threshold",     a.Threshold);
            cph.SetArgument(ArgPrefix + "earnedUtc",     a.EarnedUtc ?? "");
            cph.TriggerCodeEvent(EventName, true);
        }

        // ── Reader side (Info Panel, future widgets) ───────────────────────

        /// <summary>
        /// Returns every award this reader hasn't seen yet (oldest first) and
        /// moves its bookmark to the newest one. Reading and moving the
        /// bookmark happen under one lock, so the Timer tick and the doorbell
        /// action can't both receive the same award.
        ///
        /// skipped = awards that were already pushed out of the 50-record
        /// mailbox before this reader got to them (only on very busy streams
        /// with the reader switched off for a while).
        /// </summary>
        internal static List<AchievementAward> TakeNew(IInlineInvokeProxy cph, string consumer, out int skipped)
        {
            skipped = 0;
            var empty = new List<AchievementAward>();
            if (string.IsNullOrWhiteSpace(consumer)) return empty;

            lock (_lock)
            {
                string session = cph.GetGlobalVar<string>(G_Session, false);
                if (string.IsNullOrEmpty(session)) return empty; // nothing awarded yet this session

                int newest = cph.GetGlobalVar<int>(G_Seq, false);
                string cursorKey = G_CursorPrefix + consumer.Trim();
                int seen = ReadCursor(cph.GetGlobalVar<string>(cursorKey, false), session);

                // Fast path, which is what almost every Timer tick hits: one int
                // compare, no JSON parsing.
                if (newest <= seen) return empty;

                var fresh = ReadRecords(cph).Where(r => r != null && r.Seq > seen)
                                            .OrderBy(r => r.Seq)
                                            .ToList();

                int firstAvailable = fresh.Count > 0 ? fresh[0].Seq : newest + 1;
                skipped = Math.Max(0, firstAvailable - seen - 1);

                cph.SetGlobalVar(cursorKey, session + "|" + newest, false);
                return fresh;
            }
        }

        /// <summary>The newest award this session, or null. Doesn't move any bookmark.</summary>
        internal static AchievementAward Latest(IInlineInvokeProxy cph)
        {
            lock (_lock)
            {
                return ReadRecords(cph).OrderByDescending(r => r.Seq).FirstOrDefault();
            }
        }

        /// <summary>"session|seq". Used by AchievementStats to tell when its cache is stale.</summary>
        internal static string Version(IInlineInvokeProxy cph)
        {
            lock (_lock)
            {
                return (cph.GetGlobalVar<string>(G_Session, false) ?? "") + "|" +
                       cph.GetGlobalVar<int>(G_Seq, false);
            }
        }

        // ── Helpers ────────────────────────────────────────────────────────

        private static List<AchievementAward> ReadRecords(IInlineInvokeProxy cph)
        {
            string json = cph.GetGlobalVar<string>(G_Records, false);
            if (string.IsNullOrWhiteSpace(json)) return new List<AchievementAward>();
            try
            {
                return (JsonConvert.DeserializeObject<List<AchievementAward>>(json) ?? new List<AchievementAward>())
                       .Where(r => r != null).ToList();
            }
            catch
            {
                // A damaged mailbox shouldn't take SAS down with it. Start fresh.
                return new List<AchievementAward>();
            }
        }

        /// <summary>Bookmark "session|seq": the seq if it's from THIS session, otherwise 0.</summary>
        internal static int ReadCursor(string raw, string session)
        {
            if (string.IsNullOrEmpty(raw)) return 0;
            int bar = raw.LastIndexOf('|');
            if (bar <= 0) return 0;
            if (!string.Equals(raw.Substring(0, bar), session, StringComparison.Ordinal)) return 0;
            int seq;
            return int.TryParse(raw.Substring(bar + 1), out seq) && seq > 0 ? seq : 0;
        }

        /// <summary>"twitch"/"TWITCH"/"yt" → "Twitch"/"YouTube"/"Kick". Unknown values pass through.</summary>
        internal static string ProperPlatform(string platform)
        {
            string p = (platform ?? "").Trim().ToLowerInvariant();
            if (p.Contains("youtube") || p == "yt") return "YouTube";
            if (p.Contains("kick")) return "Kick";
            if (p.Contains("twitch")) return "Twitch";
            return (platform ?? "").Trim();
        }
    }
}
