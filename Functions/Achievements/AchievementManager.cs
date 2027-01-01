// =============================================================================
// OSWTools — Functions/Achievements/AchievementManager.cs        ★ NEW (SAS Phase 1)
//
// The in-memory list of achievements, and the rule for "which achievements
// does this event count toward?" (GetMatching). Plus the tiny RedeemManager.
//
// Moved from the script unchanged in behavior. Same public names, so the
// script's settings form and event handlers keep compiling as-is.
//
// ONE COPY FOR EVERYONE: a static class inside the DLL exists once per
// Streamer.bot session, shared by every action. When it lived in the script,
// each recompile of the script started with an empty list until
// EnsureInitialized ran. SAS still calls Initialize on start-up and after the
// settings window saves, exactly as before.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Linq;

namespace OSWTools.Functions.Achievements
{
    public static class AchievementManager
    {
        private static List<Achievement> _achievements = new List<Achievement>();

        public static void Initialize(List<Achievement> achievements)
        {
            _achievements = achievements ?? new List<Achievement>();
            // Older files used "Both"; it means the same as "Any".
            foreach (var a in _achievements)
                if (string.Equals(a.Platform, "Both", StringComparison.OrdinalIgnoreCase))
                    a.Platform = "Any";
        }

        public static List<Achievement> GetAll() => _achievements;

        /// <summary>
        /// Achievements on this platform (or "Any"), in this category, whose
        /// qualifier matches. A blank qualifier on the achievement means "match
        /// everything", EXCEPT for the categories in BlankOnlyMatchesBlank:
        /// there a blank one only matches the blank call, because the handlers
        /// make one blank call PLUS one call per matching qualifier.
        /// </summary>
        public static List<Achievement> GetMatching(string platform, Category category, string qualifier)
        {
            bool blankIsWildcard = !BlankOnlyMatchesBlank(category);

            return _achievements.Where(a =>
            {
                if (!(string.Equals(a.Platform, platform, StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(a.Platform, "Any", StringComparison.OrdinalIgnoreCase)))
                    return false;
                if (a.Category != category)
                    return false;

                string cfg = a.Qualifier ?? string.Empty;
                string input = qualifier ?? string.Empty;

                if (string.IsNullOrWhiteSpace(cfg))
                    return blankIsWildcard || string.IsNullOrWhiteSpace(input);
                if (string.IsNullOrWhiteSpace(input))
                    return false;

                switch (a.QualifierMatchMode)
                {
                    case QualifierMatchMode.Contains:
                        // Substring: "yo hello there friend" matches "hello there".
                        return input.IndexOf(cfg, StringComparison.OrdinalIgnoreCase) >= 0;

                    case QualifierMatchMode.ContainsAll:
                        // Every configured comma-separated token must be present.
                        return Tokens(cfg).IsSubsetOf(Tokens(input));

                    case QualifierMatchMode.ContainsAny:
                        // At least one configured token must be present.
                        return Tokens(cfg).Overlaps(Tokens(input));

                    case QualifierMatchMode.Any:   // legacy: treated as Exact
                    case QualifierMatchMode.Exact:
                    default:
                        return string.Equals(cfg, input, StringComparison.OrdinalIgnoreCase);
                }
            }).ToList();
        }

        /// <summary>
        /// Categories whose handler makes one blank "this happened" call and
        /// then one extra call per matching filter (amount filters, streak
        /// clauses). If a blank achievement also matched those extra calls it
        /// would be counted several times for ONE event.
        ///
        /// ★ (2026-12-11) WatchStreak added. A 12-stream streak with "top" and
        /// "&gt;=10" achievements used to count a blank "Streaker" achievement
        /// three times. Now it counts once per streak event, like bits/money.
        /// </summary>
        internal static bool BlankOnlyMatchesBlank(Category category) =>
            category == Category.Donations || category == Category.Bits ||
            category == Category.SuperChat || category == Category.SuperStickers ||
            category == Category.WatchStreak;

        /// <summary>
        /// The different non-blank qualifiers configured for a category on a
        /// platform, each listed ONCE. Handlers loop over these (not over
        /// achievements) so two achievements that share a filter, e.g. two
        /// "&gt;=10" watch-streak tiers, don't make the event count twice.
        /// </summary>
        internal static List<string> DistinctQualifiers(Category category, string platform = null)
        {
            return _achievements
                .Where(a => a.Category == category && !string.IsNullOrWhiteSpace(a.Qualifier))
                .Where(a => platform == null ||
                            string.Equals(a.Platform, platform, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(a.Platform, "Any", StringComparison.OrdinalIgnoreCase))
                .Select(a => a.Qualifier)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // "PogChamp, KEKW" → {PogChamp, KEKW}, case-insensitive.
        private static HashSet<string> Tokens(string s) =>
            new HashSet<string>(
                s.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                 .Select(t => t.Trim())
                 .Where(t => t.Length > 0),
                StringComparer.OrdinalIgnoreCase);
    }

    public static class RedeemManager
    {
        private static List<RedeemOption> _options = new List<RedeemOption>();

        public static void Initialize(List<RedeemOption> options) => _options = options ?? new List<RedeemOption>();

        public static List<RedeemOption> GetAll() => _options;

        /// <summary>Find by Name, Id or VarPrefix (case-insensitive).</summary>
        public static RedeemOption Find(string key) => _options.FirstOrDefault(x =>
            string.Equals(x.Name, key, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(x.Id, key, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(x.VarPrefix, key, StringComparison.OrdinalIgnoreCase));
    }
}
