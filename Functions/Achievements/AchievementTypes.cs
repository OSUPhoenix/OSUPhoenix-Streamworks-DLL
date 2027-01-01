// =============================================================================
// OSWTools — Functions/Achievements/AchievementTypes.cs          ★ NEW (SAS Phase 1)
//
// THE SHAPES OF ACHIEVEMENT DATA
//
// Moved here from the top of the Achievement System script, unchanged. These
// classes only describe what the data LOOKS like; the logic that uses them is
// in AchievementEngine.cs / AchievementProgress.cs / AchievementStore.cs.
//
// ── READ THIS BEFORE CHANGING AN ENUM ─────────────────────────────────────────
// achievements.json and every viewer's progress store these enums as NUMBERS
// ("Category": 7 means Bits). Newtonsoft writes the number, not the name, and
// doesn't record which class or namespace a value came from. That's why moving
// these types from the script into the DLL is safe: the file only ever said
// "7", and 7 still means Bits here.
//
// It's also why every value below now has an explicit "= number". Before, the
// numbers came from the ORDER of the lines, so moving one line up would have
// silently turned everyone's Bits achievements into something else. Now:
//   • NEVER renumber, reorder or delete a value.
//   • New values go at the END with the next number.
//
// We deliberately do NOT add [JsonConverter(typeof(StringEnumConverter))]
// (Blow Up Emote uses it to save names). Saving names would make files that
// an older SAS couldn't read if a streamer had to roll back.
// =============================================================================

namespace OSWTools.Functions.Achievements
{
    // ── Enums ────────────────────────────────────────────────────────────────

    public enum Category
    {
        ChatCount                 = 0,
        SpecificPhrase            = 1,
        Emotes                    = 2,
        CommandUsed               = 3,
        ChannelPointsUsed         = 4,
        Subscriptions             = 5,
        MerchPurchase             = 6,
        Bits                      = 7,
        GameWins                  = 8,
        CustomEvent               = 9,
        CustomGuessingGameCreator = 10,
        PositionInChat            = 11,
        WatchStreak               = 12,
        Donations                 = 13,
        HypeTrain                 = 14,
        PyramidSuccess            = 15,
        SuperStickers             = 16,
        SuperChat                 = 17,
        ChannelMembership         = 18,
        GiftMembership            = 19,
        MemberMilestone           = 20,
        Follow                    = 21,
        Raid                      = 22,
        GIFs                      = 23,
    }

    public enum QualifierMatchMode
    {
        Any         = 0, // legacy wildcard — kept for back-compat, treated as Exact at runtime
        Exact       = 1, // input must equal qualifier exactly
        ContainsAll = 2, // (Emotes) all qualifier tokens must appear in input
        ContainsAny = 3, // (Emotes) any qualifier token must appear in input
        Contains    = 4, // qualifier must appear as a substring within input (SpecificPhrase)
    }

    public enum GateType
    {
        DateWindow  = 0,
        StreamEvent = 1,
    }

    public enum GateProgressMode
    {
        Freeze = 0,
        Resume = 1,
        Reset  = 2,
    }

    // ── Data models (property names = JSON keys: never rename) ──────────────

    public class Achievement
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Platform { get; set; }
        public Category Category { get; set; }
        public string Qualifier { get; set; }
        public QualifierMatchMode QualifierMatchMode { get; set; } = QualifierMatchMode.Exact;
        public int Threshold { get; set; }
        public bool IsIncremental { get; set; }
        public int PointValue { get; set; }
        public bool UseMultiplier { get; set; }
        public int MultiplierThreshold { get; set; }
        public double MultiplierFactor { get; set; }
        public bool DoubleOnHype { get; set; }
        public bool IsExclusive { get; set; }
        public int StartThreshold { get; set; } = 0;
        public int MaxThreshold { get; set; } = 0;
        public string Notes { get; set; } = "";
        public string CustomChatMessage { get; set; } = "";
        public bool IsTimeGated { get; set; } = false;
        public GateType GateType { get; set; } = GateType.DateWindow;
        public string GateValue { get; set; } = "";
        public bool GateHidden { get; set; } = false;
        public GateProgressMode GateProgressMode { get; set; } = GateProgressMode.Freeze;
    }

    /// <summary>One viewer's progress on one achievement.</summary>
    public class ProgState
    {
        public int Count { get; set; }
        public int Points { get; set; }
        public bool Awarded { get; set; }
    }

    /// <summary>Who claimed an exclusive (first-claimer-only) achievement.</summary>
    public class ExclusiveClaim
    {
        public string User { get; set; }
        public string Platform { get; set; }
        public string EarnedAt { get; set; }
    }

    public class RedeemOption
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Cost { get; set; }
        public string VarPrefix { get; set; }
        public bool LogToFile { get; set; }
    }

    public class SasSettings
    {
        // ── Visual ───────────────────────────────────────────────────────────
        public string VisualMode { get; set; } = "Custom";
        public bool RunCustomVisual { get; set; } = false;
        // OBS source names
        public string ObsScene { get; set; } = "[Alert] Achievements";
        public string ObsVideoSource { get; set; } = "[V] Achievement";
        public string ObsBrowserSource { get; set; } = "[B] ACH Profile Pic";
        public string ObsTextName { get; set; } = "[T] ACH Name";
        public string ObsTextPoints { get; set; } = "[T] ACH Points";
        // Video file paths
        public string FileExclusive { get; set; } = "";
        public string FileHype { get; set; } = "";
        public string FileMultiplier { get; set; } = "";
        public string FileStandard { get; set; } = "";
        // Screenshots
        public bool ScreenshotEnabled { get; set; } = false;
        public string ScreenshotFolder { get; set; } = "";
        // ── Discord ──────────────────────────────────────────────────────────
        public bool DiscordEnabled { get; set; } = false;
        public string DiscordWebhook { get; set; } = "";
        // ── Behavior flags ───────────────────────────────────────────────────
        public bool UseNativePyramid { get; set; } = false;
        public bool OnlyOnePerMessage { get; set; } = false;

        /// <summary>
        /// ★ 2026-12-17: "No achievements until the stream starts". When on,
        /// nothing counts or is awarded unless the shared stream tracker has a
        /// stream open (live, or inside the "save my place" time after going
        /// offline). Chat between streams, pre-stream testing, events that
        /// arrive after the stream ended: all ignored. Off by default, so
        /// existing setups behave exactly as before.
        /// </summary>
        public bool OnlyDuringStream { get; set; } = false;

        /// <summary>
        /// ★ 2026-12-18: "Leaderboard on screen" (Visuals tab): "Streamworks"
        /// (the OSW Leaderboard overlay), "Premade" (the old OBS scene) or
        /// "Off" (chat only). "" = never chosen: Premade if the alerts use OBS
        /// Premade, otherwise Off (see AchievementLeaderboard.Mode).
        /// </summary>
        public string LeaderboardVisual { get; set; } = "";
        // Exclusion lists are NOT stored here (v3.0.0+): BotEliminator owns
        // them (OSWData/BotEliminator/exclusions.json).
        // ── Redeem log ───────────────────────────────────────────────────────
        public string RedeemLogPath { get; set; } = "";

        // ── Money (★ SAS Phase 2) ────────────────────────────────────────────
        /// <summary>
        /// The currency money achievements count in ("USD", "EUR"…). Amount
        /// filters like "&gt;5" mean 5 of THIS currency, and Super Chats /
        /// donations in other currencies are converted into it first.
        /// Blank = this PC's region (same default as the Info Panel).
        /// A new property is safe for old settings.json files: when Newtonsoft
        /// doesn't find the key it simply keeps the default "".
        /// </summary>
        public string CurrencyCode { get; set; } = "";

        // ── First chatters (★ 2026-12-17) ────────────────────────────────────
        // Old settings.json files don't have these keys, so Newtonsoft keeps
        // the defaults below (same reason CurrencyCode is safe).

        // Who is NOT counted (the streamer's own accounts, bots) is the
        // exclusion lists' job (Bot Eliminator, Settings tab): SAS checks them
        // before first chatters, so there's no second list here.

        /// <summary>How many first chatters get a position, per platform, per stream (1–100).</summary>
        public int FirstChattersCount { get; set; } = 5;

        /// <summary>
        /// Chat up to this many minutes BEFORE Stream Online counts (0–30).
        /// Those chatters are seated first, in the order they spoke, when the
        /// stream opens. Chat between streams, earlier than this, never counts.
        /// </summary>
        public int FirstChattersEarlyMinutes { get; set; } = 5;
    }
}
