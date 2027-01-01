// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Functions/Achievements/AchievementStats.cs   DLL v1.3.0
//
//  ★ NEW FILE. Read-only achievement numbers: leaderboards and point
//  totals. Before this, the same "loop every user on every platform and
//  add up their points" code was copied into SAS (ShowTop5,
//  ShowLeaderboardVisual, ShowCombinedStats) and into the Info Panel
//  (GetAllTimeTopAchiever, EnsureDailyBaseline, GetTodaysTopAchiever).
//  It lives here once now.
//
//  ── ALL-TIME LEADERBOARD: CACHED ────────────────────────────────────
//  The Info Panel used to rescan EVERY viewer's progress JSON on EVERY
//  snapshot, which means every Timer tick and every follow, sub and
//  cheer, and it did it twice (all-time + today). On a channel with
//  thousands of viewers that's a lot of JSON parsing for a number that
//  only changes when an achievement is awarded.
//
//  Now the scan result is cached and only redone when:
//    • the feed's version changes (a new award was published), or
//    • the cache is older than maxAgeSeconds (catches manual edits), or
//    • someone calls Invalidate() (SAS's reset commands do).
//
//  ── TODAY'S TOP: A RUNNING TALLY ────────────────────────────────────
//  The old method snapshotted everyone's total at the first Timer tick
//  of the day and later subtracted it. Points earned before that first
//  tick were missed, and an admin reset produced negative "today"
//  numbers. Now the feed adds each award's points to a small file as it
//  happens:  OSWData/SAS/daily_points.json
//            { "Day": "2026-11-26", "Points": { "twitch/name": 120 } }
//
//  "Day" is the UTC date, matching how the Info Panel's other "today"
//  leaderboards (gifters, bits, ...) already roll over.
// ═══════════════════════════════════════════════════════════════════

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OSWTools.Data;
using OSWTools.Functions.StreamSession;   // ★ 2026-12-21: "this stream" tally
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Achievements
{
    internal static class AchievementStats
    {
        /// <summary>The per-user SAS progress variable. Must match SAS's ProgressVar.</summary>
        internal const string ProgressVar = AchievementProgress.ProgressVar; // one definition, in AchievementProgress.cs

        private static readonly string[] Platforms = { "twitch", "youtube", "kick" };

        // ── All-time cache ─────────────────────────────────────────────────
        private static readonly object _cacheLock = new object();
        private static List<AchievementLeader> _allTime;          // sorted, highest first
        private static string _allTimeFeedVersion = "";
        private static DateTime _allTimeComputedUtc = DateTime.MinValue;

        // ── Daily tally ────────────────────────────────────────────────────
        private const string DataTool  = "SAS";
        private const string DailyFile = "daily_points";
        private static readonly object _dailyLock = new object();
        private static DailyTally _daily;                        // loaded lazily

        // ── ★ 2026-12-21: "This stream" tally ──────────────────────────────
        // Points earned during ONE stream, for the OSW Leaderboard board
        // "achievements-stream". It belongs to the shared tracker's stream
        // number (same rule as first chatters):
        //   "stream:52"   a stream is open: awards count here
        //   "run:<id>"    the tracker was never wired: one tally per
        //                 Streamer.bot start (the best it can do)
        //   (none)        tracker in use, no stream open: awards between
        //                 streams don't belong to any stream, so they're
        //                 not added
        // The tally is NOT wiped when the stream ends: it stays the "last
        // stream" until the next one opens, so a recap on "Stream Ended"
        // shows the stream that just finished.
        private const string StreamFile = "stream_points";
        private static readonly object _streamLock = new object();
        private static StreamTally _stream;                      // loaded lazily

        private sealed class StreamTally
        {
            public string Key { get; set; } = "";
            public Dictionary<string, int> Points { get; set; } = new Dictionary<string, int>();
        }

        private sealed class DailyTally
        {
            public string Day { get; set; } = "";
            public Dictionary<string, int> Points { get; set; } = new Dictionary<string, int>();
        }

        // ── Points for one viewer ──────────────────────────────────────────

        /// <summary>
        /// Adds up the Points in one viewer's SAS progress JSON
        /// ({ achievementId: { Count, Points, Awarded } }).
        ///
        /// Reads the JSON loosely (JObject) rather than into a class, so a
        /// field SAS adds later can't break it. Old formats that have no
        /// Points count as 0, which matches what SAS itself does with them.
        /// </summary>
        internal static int SumPoints(string progressJson)
        {
            if (string.IsNullOrWhiteSpace(progressJson)) return 0;
            try
            {
                var root = JObject.Parse(progressJson);
                int total = 0;
                foreach (var prop in root.Properties())
                {
                    var entry = prop.Value as JObject;
                    if (entry == null) continue;
                    var pts = entry.GetValue("Points", StringComparison.OrdinalIgnoreCase);
                    if (pts != null && (pts.Type == JTokenType.Integer || pts.Type == JTokenType.Float))
                        total += pts.Value<int>();
                }
                return total;
            }
            catch
            {
                return 0;
            }
        }

        // ── All-time leaderboard ───────────────────────────────────────────

        /// <summary>
        /// Every viewer with more than 0 points, highest first. Returns a copy,
        /// so callers can't mess up the cache.
        /// </summary>
        internal static List<AchievementLeader> AllTime(OSWLib lib, IInlineInvokeProxy cph, int maxAgeSeconds)
        {
            string feedVersion = AchievementFeed.Version(cph);
            lock (_cacheLock)
            {
                bool fresh = _allTime != null
                             && _allTimeFeedVersion == feedVersion
                             && (DateTime.UtcNow - _allTimeComputedUtc).TotalSeconds < Math.Max(5, maxAgeSeconds);
                if (!fresh)
                {
                    _allTime = Scan(lib);
                    _allTimeFeedVersion = feedVersion;
                    _allTimeComputedUtc = DateTime.UtcNow;
                }
                return _allTime.Select(Clone).ToList();
            }
        }

        /// <summary>Forget the cached leaderboard. The next read rescans.</summary>
        internal static void Invalidate()
        {
            lock (_cacheLock)
            {
                _allTime = null;
            }
        }

        private static List<AchievementLeader> Scan(OSWLib lib)
        {
            var rows = new List<AchievementLeader>();
            foreach (var platform in Platforms)
            {
                // lib.GetUsersVar already swallows errors and returns an empty
                // list, e.g. when nobody on that platform has progress yet.
                foreach (var entry in lib.GetUsersVar<string>(platform, ProgressVar))
                {
                    if (entry == null) continue;
                    int pts = SumPoints(entry.Value);
                    if (pts <= 0) continue;
                    rows.Add(new AchievementLeader
                    {
                        User = entry.UserName,
                        UserId = entry.UserId ?? "",   // ★ 2026-12-18
                        Platform = AchievementFeed.ProperPlatform(platform),
                        Points = pts
                    });
                }
            }
            // Stable sort: ties keep scan order (Twitch, YouTube, Kick), the same
            // tie rule the old Info Panel loop had.
            return rows.OrderByDescending(r => r.Points).ToList();
        }

        // ── Today's tally ──────────────────────────────────────────────────

        private static string TodayKey() => DateTime.UtcNow.ToString("yyyy-MM-dd");

        private static string Key(string platform, string user) =>
            (platform ?? "").Trim().ToLowerInvariant() + "/" + (user ?? "").Trim();

        /// <summary>Called by the feed for every award. Adds its points to today's total.</summary>
        internal static void AddToToday(AchievementAward award)
        {
            if (award == null || award.Points <= 0 || string.IsNullOrWhiteSpace(award.User)) return;
            lock (_dailyLock)
            {
                var tally = LoadDaily();
                string key = Key(award.Platform, award.User);
                int current;
                tally.Points.TryGetValue(key, out current);
                tally.Points[key] = current + award.Points;
                OSWData.Save(DataTool, DailyFile, tally);
            }
        }

        /// <summary>Today's viewers with points, highest first.</summary>
        internal static List<AchievementLeader> TodayTop(int count)
        {
            lock (_dailyLock)
            {
                var tally = LoadDaily();
                return tally.Points
                    .Where(kv => kv.Value > 0)
                    .OrderByDescending(kv => kv.Value)
                    .Take(Math.Max(1, count))
                    .Select(kv =>
                    {
                        int slash = kv.Key.IndexOf('/');
                        return new AchievementLeader
                        {
                            Platform = AchievementFeed.ProperPlatform(slash > 0 ? kv.Key.Substring(0, slash) : ""),
                            User = slash > 0 ? kv.Key.Substring(slash + 1) : kv.Key,
                            Points = kv.Value
                        };
                    })
                    .ToList();
            }
        }

        // ── ★ 2026-12-21: "This stream" ─────────────────────────────────────

        /// <summary>Which stream an award belongs to right now (see StreamTally above), or null.</summary>
        internal static string CurrentStreamKey()
        {
            int n = OSWStreamSession.OpenStreamNumber();
            if (n > 0) return "stream:" + n;
            return OSWStreamSession.IsInUse ? null : "run:" + OSWStreamSession.CurrentRunId;
        }

        /// <summary>Called for every award (next to AddToToday). Adds its points to this stream's total.</summary>
        internal static void AddToStream(AchievementAward award)
        {
            if (award == null || award.Points <= 0 || string.IsNullOrWhiteSpace(award.User)) return;
            string key = CurrentStreamKey();
            if (key == null) return;   // between streams
            lock (_streamLock)
            {
                var tally = LoadStream();
                if (tally.Key != key)
                    _stream = tally = new StreamTally { Key = key, Points = NewMap() };   // a new stream starts empty
                string k = Key(award.Platform, award.User);
                int current;
                tally.Points.TryGetValue(k, out current);
                tally.Points[k] = current + award.Points;
                OSWData.Save(DataTool, StreamFile, tally);
            }
        }

        /// <summary>
        /// Everyone with points in this stream, highest first. A stream that
        /// just opened (no awards yet) is empty; between streams it's the last
        /// stream's results. UserId comes from the all-time list (cached).
        /// </summary>
        internal static List<AchievementLeader> StreamAll(OSWLib lib, IInlineInvokeProxy cph)
        {
            string current = CurrentStreamKey();
            Dictionary<string, int> points;
            lock (_streamLock)
            {
                var tally = LoadStream();
                if (current != null && tally.Key != current) return new List<AchievementLeader>();
                points = new Dictionary<string, int>(tally.Points, StringComparer.OrdinalIgnoreCase);
            }
            var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (lib != null && cph != null)
                foreach (var l in AllTime(lib, cph, 300))
                    ids[Key(l.Platform, l.User)] = l.UserId ?? "";
            return points
                .Where(kv => kv.Value > 0)
                .OrderByDescending(kv => kv.Value)
                .Select(kv =>
                {
                    int slash = kv.Key.IndexOf('/');
                    string id;
                    ids.TryGetValue(kv.Key, out id);
                    return new AchievementLeader
                    {
                        Platform = AchievementFeed.ProperPlatform(slash > 0 ? kv.Key.Substring(0, slash) : ""),
                        User = slash > 0 ? kv.Key.Substring(slash + 1) : kv.Key,
                        UserId = id ?? "",
                        Points = kv.Value
                    };
                })
                .ToList();
        }

        /// <summary>The key the "this stream" board is showing (changes when a new stream opens).</summary>
        internal static string StreamBoardKey()
        {
            string current = CurrentStreamKey();
            if (current != null) return current;
            lock (_streamLock) return LoadStream().Key;   // between streams: the last stream
        }

        /// <summary>Wipes this stream's tally (SAS's "reset everything").</summary>
        internal static void ClearStream()
        {
            lock (_streamLock)
            {
                _stream = new StreamTally { Key = CurrentStreamKey() ?? "", Points = NewMap() };
                OSWData.Save(DataTool, StreamFile, _stream);
            }
        }

        private static StreamTally LoadStream()
        {
            if (_stream != null) return _stream;
            StreamTally loaded = null;
            try { loaded = OSWData.Load<StreamTally>(DataTool, StreamFile); }
            catch { /* unreadable file → start fresh */ }
            _stream = loaded ?? new StreamTally();
            var merged = NewMap();   // case-insensitive again, merged by hand (see LoadDaily)
            foreach (var kv in _stream.Points ?? new Dictionary<string, int>())
            {
                int existing;
                merged.TryGetValue(kv.Key, out existing);
                merged[kv.Key] = existing + kv.Value;
            }
            _stream.Points = merged;
            return _stream;
        }

        /// <summary>Wipes today's tally (used by SAS's "reset everything").</summary>
        internal static void ClearToday()
        {
            lock (_dailyLock)
            {
                _daily = new DailyTally { Day = TodayKey(), Points = NewMap() };
                OSWData.Save(DataTool, DailyFile, _daily);
            }
        }

        /// <summary>The in-memory tally for today. A new UTC day starts empty.</summary>
        private static DailyTally LoadDaily()
        {
            string today = TodayKey();
            if (_daily == null)
            {
                DailyTally loaded = null;
                try { loaded = OSWData.Load<DailyTally>(DataTool, DailyFile); }
                catch { /* unreadable file → start fresh */ }
                _daily = loaded ?? new DailyTally();
                // JSON loading drops the case-insensitive comparer, so put it
                // back. "OSUPhoenix" and "osuphoenix" are one viewer. Merge by
                // hand: copying the dictionary straight into a case-insensitive
                // one would throw if a hand-edited file had both spellings.
                var merged = NewMap();
                foreach (var kv in _daily.Points ?? new Dictionary<string, int>())
                {
                    int existing;
                    merged.TryGetValue(kv.Key, out existing);
                    merged[kv.Key] = existing + kv.Value;
                }
                _daily.Points = merged;
            }
            if (_daily.Day != today)
                _daily = new DailyTally { Day = today, Points = NewMap() };
            return _daily;
        }

        private static Dictionary<string, int> NewMap() =>
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private static AchievementLeader Clone(AchievementLeader l) =>   // ★ 2026-12-18: copies UserId too
            new AchievementLeader { User = l.User, UserId = l.UserId, Platform = l.Platform, Points = l.Points };
    }
}
