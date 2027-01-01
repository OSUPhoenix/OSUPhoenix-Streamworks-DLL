// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Functions/Achievements/AchievementModels.cs  DLL v1.3.0
//
//  ★ NEW FILE. Shared data shapes for the achievement feed.
//
//  These are the "envelopes" that travel between the Achievement
//  System (SAS, the sender) and any reader (Info Panel today, other
//  widgets later). Keeping them in the DLL means both scripts agree on
//  the exact same shape, with no copy-pasted look-alike classes like
//  the old SasProgStateLite in the Info Panel.
//
//  ── WHY ONE RECORD INSTEAD OF SEVERAL GLOBALS ───────────────────────
//  The old hand-off was four separate globals (name, user, points,
//  exclusive) written one at a time. A reader could catch them half-
//  written. An AchievementAward is built completely FIRST and stored in
//  one step, so a reader sees either the whole award or none of it.
//
//  ── COMPATIBILITY RULE ──────────────────────────────────────────────
//  These classes are serialised to JSON. Add new properties freely;
//  never rename or remove existing ones (older readers would silently
//  get blanks).
// ═══════════════════════════════════════════════════════════════════

namespace OSWTools.Functions.Achievements
{
    /// <summary>
    /// One achievement that was just earned. SAS fills in the details and
    /// calls Lib.PublishAchievementAward(award). The feed stamps Seq and
    /// EarnedUtc before storing it.
    /// </summary>
    public sealed class AchievementAward
    {
        /// <summary>
        /// Position in the feed (1, 2, 3, ...) for this Streamer.bot session.
        /// Set by the feed, so senders can leave it at 0. Readers use it as a
        /// bookmark: "give me everything after #41".
        /// </summary>
        public int Seq { get; set; }

        public string AchievementId { get; set; } = "";
        public string Name { get; set; } = "";
        public string User { get; set; } = "";

        /// <summary>"Twitch", "YouTube" or "Kick". The feed fixes the capitalisation.</summary>
        public string Platform { get; set; } = "";

        /// <summary>Points earned by THIS award (after multiplier / hype doubling).</summary>
        public int Points { get; set; }

        /// <summary>The viewer's achievement-point total after this award.</summary>
        public int UserTotal { get; set; }

        /// <summary>"Standard", "Exclusive", "Hype" or "Multiplier" (same values SAS uses for visuals).</summary>
        public string AlertType { get; set; } = "Standard";

        public bool IsExclusive { get; set; }
        public bool Multiplier { get; set; }
        public bool Hype { get; set; }

        /// <summary>SAS Category enum NAME, e.g. "ChatCount". Names, never numbers (reorder-safe).</summary>
        public string Category { get; set; } = "";

        public string Qualifier { get; set; } = "";
        public int Threshold { get; set; }

        /// <summary>ISO-8601 UTC time. Filled in by the feed if the sender leaves it blank.</summary>
        public string EarnedUtc { get; set; } = "";
    }

    /// <summary>
    /// One row of an achievement leaderboard (all-time or today).
    /// </summary>
    public sealed class AchievementLeader
    {
        public string User { get; set; } = "";

        /// <summary>★ 2026-12-18: the platform's user ID (so the leaderboard keeps a renamed viewer as one person). Can be empty.</summary>
        public string UserId { get; set; } = "";

        /// <summary>"Twitch", "YouTube" or "Kick".</summary>
        public string Platform { get; set; } = "";

        public int Points { get; set; }
    }
}
