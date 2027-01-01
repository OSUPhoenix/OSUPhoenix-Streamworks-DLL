// =============================================================================
// OSWTools — Functions/watchstreak/WatchStreakModels.cs
//
// NEW FILE. The "shapes" of every piece of data the Watch Streak stores.
// Read this file first: it is the map of the whole system.
//
// WHAT CHANGED FROM THE ORIGINAL WATCH STREAK
//   The original action trusted Twitch's built-in "watchStreak" number and
//   stored it in a Twitch-only user variable ("latestStreak"). That meant:
//     • YouTube and Kick viewers could never have a streak.
//     • We had no say in WHEN a streak broke (Twitch decided).
//   Now the DLL counts streams itself, for each platform separately, and
//   decides the streak with one simple rule:
//
//     "Did you attend the stream right before this one?"
//        yes → streak + 1
//        no  → streak starts over at 1
//
//   Days don't matter at all, only streams. A streamer who goes live every
//   Tuesday and Friday never breaks anyone's streak by taking days off.
//
// HOW THE DATA FITS TOGETHER
//
//   WatchStreakData  (one JSON file: OSWData\WatchStreak\streaks.json)
//    ├─ Platforms   — one WatchStreakPlatformState per platform:
//    │                  twitch → "we are on stream #42, currently live"
//    │                  youtube → "we are on stream #17, offline"
//    └─ Viewers     — one WatchStreakViewer per viewer per platform, keyed
//                     "twitch:12345678" (platform + user ID).
//
//   WatchStreakConfig (OSWData\WatchStreak\config.json) — streamer settings,
//                      edited by the settings window (WatchStreakSettingsForm).
//
// LEARNING NOTE — why classes with only properties?
//   These are "data models" (POCOs: Plain Old CLR Objects). They hold data
//   and nothing else; the LOGIC lives in WatchStreak.cs. Keeping them apart
//   means Newtonsoft.Json can turn them into JSON and back without
//   surprises. Same pattern as CreditSystem/CreditModels.cs.
//
// LEARNING NOTE — [JsonConverter(typeof(StringEnumConverter))]
//   Enums normally save to JSON as numbers ("AnnounceMode": 1). That's hard
//   to read and breaks if someone reorders the enum later. The converter
//   saves the NAME instead ("AnnounceMode": "Automatic").
// =============================================================================

using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace OSWTools.Functions.WatchStreak
{
    // ── Enums ────────────────────────────────────────────────────────────────

    /// <summary>
    /// WHEN the streak message is posted in chat.
    /// (The streak itself is ALWAYS counted, whichever mode is chosen.
    ///  This only controls the chat message.)
    /// </summary>
    [JsonConverter(typeof(StringEnumConverter))]
    public enum WatchStreakAnnounceMode
    {
        /// <summary>Never post a streak update. Counting still happens.</summary>
        Off,
        /// <summary>Post the first time the viewer counts for a stream (matches the original action).</summary>
        Automatic,
        /// <summary>Only post when the viewer uses the streak command (!streak).</summary>
        Command,
        /// <summary>Only post when the viewer redeems a channel point / reward.</summary>
        ChannelPoint
    }

    /// <summary>
    /// What happened to a viewer's streak the LAST time they were counted.
    /// Stored on the viewer, so a later !streak or redeem can still say
    /// "your 12 streak ended" even though the counting happened earlier.
    /// </summary>
    [JsonConverter(typeof(StringEnumConverter))]
    public enum WatchStreakOutcome
    {
        /// <summary>Nothing recorded yet.</summary>
        None,
        /// <summary>First stream we've ever counted for this viewer.</summary>
        Started,
        /// <summary>They attended the previous stream, so the streak went up.</summary>
        Continued,
        /// <summary>They missed at least one stream, so the streak started over at 1.</summary>
        Reset
    }

    /// <summary>
    /// The answer RecordWatchStreakAttendance gives back to the caller.
    /// </summary>
    public enum WatchStreakCountResult
    {
        /// <summary>The viewer was counted for this stream (streak changed).</summary>
        Counted,
        /// <summary>Already counted for this stream; nothing changed.</summary>
        AlreadyCounted,
        /// <summary>The platform isn't live, so there's no stream to count.</summary>
        NotLive,
        /// <summary>Viewer is on the Bot Eliminator list (or is the broadcaster).</summary>
        Excluded,
        /// <summary>The system is switched off in settings, or the platform is disabled.</summary>
        Disabled,
        /// <summary>Missing user name / ID, so nothing could be recorded.</summary>
        BadInput
    }

    // ── Stored data ──────────────────────────────────────────────────────────

    /// <summary>
    /// Everything the Watch Streak saves in streaks.json.
    /// </summary>
    public class WatchStreakData
    {
        /// <summary>
        /// Bump this if the file's shape ever changes, so a future version
        /// can recognise an old file and upgrade it.
        /// </summary>
        public int SchemaVersion { get; set; } = 1;

        /// <summary>
        /// Per-platform stream counters. Key: "twitch" / "youtube" / "kick".
        /// ★ 2026-12-13: NO LONGER UPDATED. The shared stream tracker
        /// (OSWData\ToolsConfig\stream_session_state.json) owns stream numbers
        /// now; it copied these on its first run. Kept so older files load.
        /// </summary>
        public Dictionary<string, WatchStreakPlatformState> Platforms { get; set; }
            = new Dictionary<string, WatchStreakPlatformState>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Every viewer we've ever counted. Key: "platform:userId" (see WatchStreakViewer.MakeKey).</summary>
        public Dictionary<string, WatchStreakViewer> Viewers { get; set; }
            = new Dictionary<string, WatchStreakViewer>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The stream counter for ONE platform.
    ///
    /// Each time the platform goes live, CurrentStream goes up by one.
    /// A viewer's streak only cares about these numbers, never the calendar.
    /// </summary>
    public class WatchStreakPlatformState
    {
        /// <summary>Number of the current (or most recent) stream. 0 = never been live.</summary>
        public int CurrentStream { get; set; }

        /// <summary>True between Stream Online and Stream Offline.</summary>
        public bool IsLive { get; set; }

        /// <summary>When the current stream started (UTC).</summary>
        public DateTime? LastOnlineUtc { get; set; }

        /// <summary>When the last stream ended (UTC). Used for the "crash grace" window.</summary>
        public DateTime? LastOfflineUtc { get; set; }
    }

    /// <summary>
    /// One viewer on one platform.
    ///
    /// The same person on Twitch and YouTube is TWO viewers on purpose:
    /// Twitch only counts Twitch streams, YouTube only counts YouTube.
    /// </summary>
    public class WatchStreakViewer
    {
        /// <summary>"twitch" / "youtube" / "kick".</summary>
        public string Platform { get; set; } = "";

        /// <summary>
        /// The platform's user ID. Names can change; IDs can't, so the streak
        /// follows the person through a rename.
        /// </summary>
        public string UserId { get; set; } = "";

        /// <summary>Latest display name we saw, used in chat messages.</summary>
        public string UserName { get; set; } = "";

        /// <summary>Current streak, in streams.</summary>
        public int Streak { get; set; }

        /// <summary>The longest streak this viewer has ever had.</summary>
        public int BestStreak { get; set; }

        /// <summary>How many streams they've attended in total (never resets).</summary>
        public int TotalStreams { get; set; }

        /// <summary>The stream number they were last counted in.</summary>
        public int LastStream { get; set; }

        /// <summary>The streak they LOST the last time it reset (for "your 12 streak ended").</summary>
        public int PreviousStreak { get; set; }

        /// <summary>What happened the last time they were counted.</summary>
        public WatchStreakOutcome LastOutcome { get; set; } = WatchStreakOutcome.None;

        /// <summary>True if their last count made them the new #1 on their platform.</summary>
        public bool LastTookLead { get; set; }

        /// <summary>Stream number in which we last POSTED their streak (stops repeat announcements).</summary>
        public int LastAnnouncedStream { get; set; }

        /// <summary>When they were last counted (UTC). Just for your own reference.</summary>
        public DateTime? LastSeenUtc { get; set; }

        /// <summary>
        /// Builds the dictionary key for a viewer: "twitch:12345678".
        /// If a platform gives us no user ID, we fall back to the lowercase
        /// name so the viewer can still be tracked.
        /// </summary>
        public static string MakeKey(string platform, string userId, string userName)
        {
            string id = !string.IsNullOrWhiteSpace(userId)
                ? userId.Trim()
                : "name:" + (userName ?? "").Trim().ToLowerInvariant();
            return (platform ?? "").ToLowerInvariant() + ":" + id;
        }
    }

    // ── Settings ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Streamer settings, saved in config.json and edited in the settings window.
    ///
    /// Every message has a default below. If the streamer clears a message in
    /// the settings window, WatchStreakConfig.Normalise() puts the default
    /// back, so a blank box never produces a blank chat message.
    ///
    /// Message tokens you can use in any message:
    ///   {user}          viewer's name
    ///   {streak}        their current streak
    ///   {best}          their best streak ever
    ///   {previous}      the streak they just lost (reset messages)
    ///   {total}         total streams attended
    ///   {leader}        current #1 on this platform
    ///   {leaderStreak}  #1's streak
    ///   {platform}      Twitch / YouTube / Kick
    /// </summary>
    public class WatchStreakConfig
    {
        // ── General ──────────────────────────────────────────────────────

        /// <summary>Master on/off switch.</summary>
        public bool Enabled { get; set; } = true;

        public bool TwitchEnabled  { get; set; } = true;
        public bool YouTubeEnabled { get; set; } = true;
        public bool KickEnabled    { get; set; } = true;

        /// <summary>
        /// ★ 2026-12-13: MOVED to the shared setting (StreamSessionConfig.
        /// GraceMinutes, OSWData\ToolsConfig\stream_session.json), shared by
        /// every OSW tool. The settings window edits that one now. This copy
        /// is only kept so older config files load, and was carried over once.
        /// </summary>
        public int RestartGraceMinutes { get; set; } = 30;

        /// <summary>
        /// Twitch only: when a viewer shares Twitch's own watch streak and
        /// Twitch's number is higher than ours, use Twitch's number. This lets
        /// existing Twitch regulars keep the streak they already earned
        /// instead of everyone starting at 1 on day one.
        /// </summary>
        public bool UseTwitchShareValue { get; set; } = true;

        /// <summary>Send messages as the bot account (falls back to broadcaster).</summary>
        public bool SendAsBot { get; set; } = true;

        /// <summary>Fire achievement events into the Achievement System.</summary>
        public bool SendToAchievements { get; set; } = true;

        // ── Announcements ────────────────────────────────────────────────

        public WatchStreakAnnounceMode AnnounceMode { get; set; } = WatchStreakAnnounceMode.Automatic;

        /// <summary>Don't announce streaks below this number (1 = announce everyone).</summary>
        public int AnnounceMinStreak { get; set; } = 1;

        /// <summary>How many viewers the leaderboard command lists.</summary>
        public int LeaderboardSize { get; set; } = 5;

        // ── Messages (defaults come from WatchStreakDefaults) ────────────

        public string MsgStarted   { get; set; } = WatchStreakDefaults.MsgStarted;
        public string MsgContinued { get; set; } = WatchStreakDefaults.MsgContinued;
        public string MsgReset     { get; set; } = WatchStreakDefaults.MsgReset;
        public string MsgTookLead  { get; set; } = WatchStreakDefaults.MsgTookLead;
        public string MsgIsLeader  { get; set; } = WatchStreakDefaults.MsgIsLeader;
        public string MsgStatus    { get; set; } = WatchStreakDefaults.MsgStatus;
        public string MsgNoStreak  { get; set; } = WatchStreakDefaults.MsgNoStreak;
        public string MsgLeaderboardHeader { get; set; } = WatchStreakDefaults.MsgLeaderboardHeader;
        public string MsgLeaderboardEntry  { get; set; } = WatchStreakDefaults.MsgLeaderboardEntry;
        public string MsgLeaderboardEmpty  { get; set; } = WatchStreakDefaults.MsgLeaderboardEmpty;

        /// <summary>
        /// Fills in anything missing or blank, and clamps numbers into sane
        /// ranges. Called every time the config is loaded or saved.
        ///
        /// LEARNING NOTE — why "Normalise" instead of trusting the file?
        ///   config.json is a plain text file. The streamer (or an older
        ///   version of this code) might leave a field out or blank. Fixing
        ///   it in ONE place means the rest of the code never has to check.
        /// </summary>
        public void Normalise()
        {
            if (RestartGraceMinutes < 0)   RestartGraceMinutes = 0;
            if (RestartGraceMinutes > 2880) RestartGraceMinutes = 2880;   // ★ 2026-12-13: 48 h, same as the shared setting
            if (AnnounceMinStreak < 1)     AnnounceMinStreak = 1;
            if (LeaderboardSize < 1)       LeaderboardSize = 1;
            if (LeaderboardSize > 10)      LeaderboardSize = 10;

            MsgStarted   = OrDefault(MsgStarted,   WatchStreakDefaults.MsgStarted);
            MsgContinued = OrDefault(MsgContinued, WatchStreakDefaults.MsgContinued);
            MsgReset     = OrDefault(MsgReset,     WatchStreakDefaults.MsgReset);
            MsgTookLead  = OrDefault(MsgTookLead,  WatchStreakDefaults.MsgTookLead);
            MsgIsLeader  = OrDefault(MsgIsLeader,  WatchStreakDefaults.MsgIsLeader);
            MsgStatus    = OrDefault(MsgStatus,    WatchStreakDefaults.MsgStatus);
            MsgNoStreak  = OrDefault(MsgNoStreak,  WatchStreakDefaults.MsgNoStreak);
            MsgLeaderboardHeader = OrDefault(MsgLeaderboardHeader, WatchStreakDefaults.MsgLeaderboardHeader);
            MsgLeaderboardEntry  = OrDefault(MsgLeaderboardEntry,  WatchStreakDefaults.MsgLeaderboardEntry);
            MsgLeaderboardEmpty  = OrDefault(MsgLeaderboardEmpty,  WatchStreakDefaults.MsgLeaderboardEmpty);
        }

        /// <summary>Is counting switched on for this platform?</summary>
        public bool IsPlatformEnabled(string platform)
        {
            switch ((platform ?? "").ToLowerInvariant())
            {
                case "twitch":  return TwitchEnabled;
                case "youtube": return YouTubeEnabled;
                case "kick":    return KickEnabled;
                default:        return false;
            }
        }

        private static string OrDefault(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value;
        }
    }

    /// <summary>
    /// The default chat messages, in one place. The settings window's
    /// "Reset to default" button and Normalise() both read from here.
    ///
    /// MsgContinued keeps the wording of the original action's
    /// "Keep going to see if you can dethrone..." message.
    /// </summary>
    public static class WatchStreakDefaults
    {
        public const string MsgStarted =
            "Welcome {user}! Your watch streak starts now. Come back next stream to keep it going!";
        public const string MsgContinued =
            "{user} currently holds a {streak} stream watch streak. Keep going to see if you can dethrone {leader}'s streak of {leaderStreak}!";
        public const string MsgReset =
            "Welcome back {user}! Your {previous} stream streak ended, so you're starting fresh at 1. Your best is {best}.";
        public const string MsgTookLead =
            "Congratulations {user}! You have claimed the lead for longest watch streak with {streak} streams!";
        public const string MsgIsLeader =
            "{user} is still holding the top watch streak of {streak}! Keep it up!";
        public const string MsgStatus =
            "{user}, your watch streak is {streak} (best {best}, {total} streams total). Top streak on {platform}: {leader} with {leaderStreak}.";
        public const string MsgNoStreak =
            "{user}, you don't have a watch streak yet. Chat during a stream to start one!";
        public const string MsgLeaderboardHeader =
            "Top {count} {platform} watch streaks:";
        public const string MsgLeaderboardEntry =
            "{rank}) {user}: {streak}";
        public const string MsgLeaderboardEmpty =
            "No one has a watch streak on {platform} yet. Be the first!";
    }

    // ── Results handed back to callers ───────────────────────────────────────

    /// <summary>
    /// What RecordWatchStreakAttendance did. Wrappers can log it or use it;
    /// most will just ignore it.
    /// </summary>
    public class WatchStreakUpdate
    {
        public WatchStreakCountResult Result { get; set; }
        public string Platform { get; set; } = "";
        public string UserName { get; set; } = "";
        public int    Streak   { get; set; }
        public int    PreviousStreak { get; set; }
        public WatchStreakOutcome Outcome { get; set; } = WatchStreakOutcome.None;
        public bool   TookLead { get; set; }
        public bool   Announced { get; set; }

        /// <summary>A copy of the viewer's record (safe to read; changing it does nothing).</summary>
        public WatchStreakViewer Viewer { get; set; }
    }

    /// <summary>One row of a leaderboard.</summary>
    public class WatchStreakLeaderboardEntry
    {
        public int    Rank     { get; set; }
        public string UserName { get; set; } = "";
        public string UserId   { get; set; } = "";
        public int    Streak   { get; set; }
        public int    BestStreak { get; set; }
    }
}
