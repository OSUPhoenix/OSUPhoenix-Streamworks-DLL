// =============================================================================
// OSWTools — Functions/StreamSession/StreamSessionModels.cs      ★ NEW (2026-12-13)
//
// THE SHAPES OF "WHICH STREAM ARE WE IN?"
//
// One shared answer for every OSW tool (Watch Streak, the Achievement
// System's first chatters, later the Info Panel), so they can never disagree
// about when a stream started or ended.
//
//   OSWData\ToolsConfig\stream_session.json        StreamSessionConfig (settings)
//   OSWData\ToolsConfig\stream_session_state.json  StreamSessionData   (live state)
//
// ── THE RULES (decided with Gene, 2026-12-13) ────────────────────────────────
//   • ONE stream covers all platforms. It starts when the FIRST platform goes
//     live. If one platform drops, the stream stays open while any other is
//     still live; it only starts ENDING when ALL of them are offline.
//   • Each platform still has its OWN stream number (for watch streaks), and
//     it only goes up when that platform joins a new stream. A Twitch-only day
//     doesn't break YouTube viewers' streaks.
//   • When everything is offline, a "save my place" timer starts
//     (GraceMinutes, default 30, up to 48 hours). Back on air in time = same
//     stream. Covers disconnects, OBS / Streamer.bot crashes, sub-a-thon breaks.
//   • Optional popup (AskWhenStreamEnds): "Did the stream end?"
//       Yes → ended now.  No → held open, however long.  No answer → timer.
//   • If Streamer.bot was closed when the stream ended, it never hears "Stream
//     Offline". The next Stream Online after a restart, with a gap longer
//     than the timer, is treated as a new stream (popup on: it asks first).
//   • Manual actions: Start New Stream, End Stream.
//
// LEARNING NOTE — enums saved as NAMES
//   [JsonConverter(typeof(StringEnumConverter))] writes "Live", not 1, so the
//   file is readable and the enum can grow without old files changing meaning.
// =============================================================================

using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace OSWTools.Functions.StreamSession
{
    /// <summary>Where the current stream is in its life.</summary>
    [JsonConverter(typeof(StringEnumConverter))]
    public enum StreamSessionState
    {
        /// <summary>No stream has ever been tracked.</summary>
        None,
        /// <summary>At least one platform is live.</summary>
        Live,
        /// <summary>Every platform is offline; waiting for the timer, the popup, or a reconnect.</summary>
        Paused,
        /// <summary>The stream is over. The next Stream Online starts a new one.</summary>
        Ended
    }

    /// <summary>What a Stream Online meant.</summary>
    public enum StreamOnlineOutcome
    {
        /// <summary>A brand-new stream started.</summary>
        NewStream,
        /// <summary>This platform joined a stream already running on another platform.</summary>
        JoinedStream,
        /// <summary>This platform came back after dropping (same stream, places saved).</summary>
        Reconnected,
        /// <summary>Already live: a repeat event (YouTube can send Broadcast Started twice).</summary>
        AlreadyLive,
        /// <summary>Streamer.bot missed the last stream's end; the popup is asking "new stream?".</summary>
        AskingIfNew,
        /// <summary>Not a platform we know.</summary>
        Ignored
    }

    /// <summary>Settings shared by every OSW tool (OSWData\ToolsConfig\stream_session.json).</summary>
    public class StreamSessionConfig
    {
        public const int MaxGraceMinutes = 2880;   // 48 hours
        public const int DefaultGraceMinutes = 30;

        /// <summary>
        /// "Save my place" window: if every platform is offline for less than
        /// this many minutes, coming back is the SAME stream.
        /// </summary>
        public int GraceMinutes { get; set; } = DefaultGraceMinutes;

        /// <summary>Show the "Did the stream end?" popup when every platform goes offline.</summary>
        public bool AskWhenStreamEnds { get; set; } = false;

        public void Normalise()
        {
            if (GraceMinutes < 0) GraceMinutes = 0;
            if (GraceMinutes > MaxGraceMinutes) GraceMinutes = MaxGraceMinutes;
        }
    }

    /// <summary>One platform's part in the current stream.</summary>
    public class StreamPlatformStatus
    {
        /// <summary>This platform's own stream counter (what watch streaks count). 0 = never live.</summary>
        public int StreamNumber { get; set; }

        /// <summary>Live right now (between its Stream Online and Stream Offline).</summary>
        public bool IsLive { get; set; }

        /// <summary>Has been live at some point in the CURRENT stream.</summary>
        public bool InSession { get; set; }

        public DateTime? LastOnlineUtc { get; set; }
        public DateTime? LastOfflineUtc { get; set; }
    }

    /// <summary>The tracker's saved state (OSWData\ToolsConfig\stream_session_state.json).</summary>
    public class StreamSessionData
    {
        public int SchemaVersion { get; set; } = 1;

        /// <summary>Counts every stream across all platforms (1, 2, 3…).</summary>
        public int SessionNumber { get; set; }

        public StreamSessionState State { get; set; } = StreamSessionState.None;

        public DateTime? StartedUtc { get; set; }

        /// <summary>When the LAST platform went offline (the timer counts from here).</summary>
        public DateTime? EndPendingSinceUtc { get; set; }

        /// <summary>The streamer answered "No, I'm coming back": ignore the timer.</summary>
        public bool Held { get; set; }

        /// <summary>The last time any tool saw this stream alive (events, chat).</summary>
        public DateTime? LastSeenLiveUtc { get; set; }

        /// <summary>
        /// Which Streamer.bot run last wrote this file. A different run means
        /// Streamer.bot was restarted in between, so it may have missed events.
        /// </summary>
        public string RunId { get; set; } = "";

        /// <summary>Waiting for the "Is this a new stream?" answer.</summary>
        public bool AskingIfNew { get; set; }
        public DateTime? AskingIfNewSinceUtc { get; set; }
        /// <summary>Platforms that came online while we were asking.</summary>
        public List<string> AskingIfNewPlatforms { get; set; } = new List<string>();

        /// <summary>Key: "twitch" / "youtube" / "kick".</summary>
        public Dictionary<string, StreamPlatformStatus> Platforms { get; set; }
            = new Dictionary<string, StreamPlatformStatus>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>What a Stream Online / Offline call did (for logs and popups).</summary>
    /// <summary>
    /// ★ 2026-12-17: a stream boundary, for the custom triggers "Stream
    /// Started" / "Stream Ended" (Custom → OSWTools → Streams). The tracker
    /// collects these; OSWLib fires them on Streamer.bot's thread.
    /// </summary>
    public sealed class StreamSessionSignal
    {
        /// <summary>true = "Stream Started", false = "Stream Ended".</summary>
        public bool Started { get; set; }
        /// <summary>The overall stream number (same for every platform).</summary>
        public int SessionNumber { get; set; }
        /// <summary>Why, in plain words ("Twitch went live", "The timer ran out"…).</summary>
        public string Reason { get; set; } = "";
        /// <summary>The platforms in this stream ("twitch", "youtube", "kick").</summary>
        public List<string> Platforms { get; set; } = new List<string>();
        public DateTime? StartedUtc { get; set; }
        /// <summary>
        /// Ended only: when the stream REALLY ended (e.g. when everything went
        /// offline), even if the trigger fires later. A timer that ran out is
        /// only noticed on the next event, so this can be earlier than "now".
        /// </summary>
        public DateTime? EndedUtc { get; set; }
    }

    public class StreamSessionChange
    {
        public StreamOnlineOutcome Outcome { get; set; } = StreamOnlineOutcome.Ignored;
        public string Platform { get; set; } = "";
        public int SessionNumber { get; set; }
        /// <summary>This platform's stream number after the change.</summary>
        public int PlatformStreamNumber { get; set; }
        /// <summary>A Stream Offline made EVERY platform offline (the timer started).</summary>
        public bool AllOffline { get; set; }
        /// <summary>The caller should show the "Did the stream end?" popup.</summary>
        public bool ShowEndedPrompt { get; set; }
        /// <summary>The caller should show the "Is this a new stream?" popup.</summary>
        public bool ShowNewStreamPrompt { get; set; }
        /// <summary>Plain-English summary for the Streamer.bot log.</summary>
        public string Note { get; set; } = "";
    }
}
