// =============================================================================
// OSWTools — Functions/Achievements/AchievementProgress.cs       ★ NEW (SAS Phase 1)
//
// EACH VIEWER'S PROGRESS
//
// Every viewer has one Streamer.bot user variable, OSUP_SAS_Progress, holding
// JSON like:
//
//     { "a1b2-…": { "Count": 42, "Points": 150, "Awarded": false }, … }
//
// i.e. achievement Id → ProgState. This file reads and writes that, including
// the two OLDER formats it may still find from SAS v1/v2 (see Deserialize).
//
// Moved from the script (DeserializeProgress / SumAchievementPoints /
// LoadUserProgress / SaveUserProgress), unchanged in behavior.
// =============================================================================

using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace OSWTools.Functions.Achievements
{
    public static class AchievementProgress
    {
        // ── User-variable names (shared with the script and other tools) ─────
        /// <summary>Per-viewer progress JSON.</summary>
        public const string ProgressVar = "OSUP_SAS_Progress";
        /// <summary>Per-viewer spendable points (the redeem balance).</summary>
        public const string RedeemPointsVar = "OSUP_SAS_UserPoints";
        /// <summary>Per-viewer counted chat messages.</summary>
        public const string ChatCountVar = "OSUP_SAS_ChatCount";

        // ── Read / write one viewer ──────────────────────────────────────────

        /// <summary>
        /// Load one viewer's progress. If it was in an old format it's
        /// converted AND saved back in the new format straight away.
        /// </summary>
        public static Dictionary<string, ProgState> Load(OSWLib lib, string platform, string user)
        {
            string json = lib.GetUserVar<string>(platform.ToLowerInvariant(), user, ProgressVar, "{}");
            bool migrated;
            var map = Deserialize(json, user, out migrated);
            if (migrated)
            {
                lib.LogInfo($"[Progress] Migrated legacy format for {platform}/{user}.");
                Save(lib, platform, user, map);
            }
            return map;
        }

        public static void Save(OSWLib lib, string platform, string user, Dictionary<string, ProgState> map)
        {
            lib.SetUserVar(platform.ToLowerInvariant(), user, ProgressVar, JsonConvert.SerializeObject(map));
        }

        /// <summary>A viewer's achievement-point total (0 if they have none).</summary>
        public static int GetPoints(OSWLib lib, string platform, string user)
        {
            string json = lib.GetUserVar<string>(platform.ToLowerInvariant(), user, ProgressVar, "{}");
            bool migrated;
            return SumPoints(Deserialize(json, user, out migrated));
        }

        // ── Pure helpers (no Streamer.bot involved) ──────────────────────────

        public static int SumPoints(Dictionary<string, ProgState> map)
        {
            int total = 0;
            if (map == null) return 0;
            foreach (var kv in map)
                if (kv.Value != null)
                    total += kv.Value.Points;
            return total;
        }

        /// <summary>
        /// Turn stored progress JSON into achievementId → ProgState, whatever
        /// format it was saved in. `migrated` is true when it was an OLD format
        /// (the caller should save it back so the conversion happens once).
        ///
        /// Formats tried, in order:
        ///   1. Current:   { "achId": { "Count":1, "Points":5, "Awarded":false } }
        ///   2. Count-only (old): { "achId": 7 }
        ///   3. Nested (oldest):  { "achId": { "userName": { …ProgState… } } }
        ///
        /// Why "try, and on failure try the next": each format is a different
        /// shape. Asking Newtonsoft for shape 1 on shape-2 data throws, so the
        /// throw itself tells us "not this format". It never escapes; a file
        /// matching none of them gives an empty map.
        ///
        /// KNOWN QUIRK (kept exactly as the script had it): step 1 also
        /// "succeeds" on the nested format (Newtonsoft ignores the unknown
        /// "userName" key and hands back an empty ProgState), so step 3 is
        /// effectively never reached and nested data loads as zeros. That format predates SAS
        /// v2, so it's left alone rather than changing behavior during a move.
        /// </summary>
        public static Dictionary<string, ProgState> Deserialize(string json, string currentUser, out bool migrated)
        {
            migrated = false;
            var flat = new Dictionary<string, ProgState>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(json))
                return flat;

            // 1) Current flat format
            try
            {
                var direct = JsonConvert.DeserializeObject<Dictionary<string, ProgState>>(json);
                if (direct != null && direct.Count > 0)
                {
                    foreach (var kv in direct)
                        flat[kv.Key] = kv.Value ?? new ProgState();
                    return flat;
                }
            }
            catch { }

            // 2) Legacy count-only
            try
            {
                var countOnly = JsonConvert.DeserializeObject<Dictionary<string, object>>(json);
                if (countOnly != null && countOnly.Count > 0)
                {
                    migrated = true;
                    foreach (var kv in countOnly)
                    {
                        if (kv.Value is long l)
                            flat[kv.Key] = new ProgState { Count = (int)l };
                        else if (kv.Value is int i)
                            flat[kv.Key] = new ProgState { Count = i };
                        else
                        {
                            var tok = kv.Value as JToken;
                            flat[kv.Key] = tok != null ? (tok.ToObject<ProgState>() ?? new ProgState()) : new ProgState();
                        }
                    }
                    return flat;
                }
            }
            catch { }

            // 3) Oldest nested format
            try
            {
                var nested = JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, ProgState>>>(json);
                if (nested != null && nested.Count > 0)
                {
                    migrated = true;
                    foreach (var ach in nested)
                        if (ach.Value != null && ach.Value.TryGetValue(currentUser ?? "", out var ps))
                            flat[ach.Key] = ps ?? new ProgState();
                    return flat;
                }
            }
            catch { }

            return flat;
        }
    }
}
