// =============================================================================
// OSWTools — Functions/StreamSession/OSWStreamSession.cs         ★ NEW (2026-12-13)
//
// THE SHARED STREAM TRACKER: "which stream are we in, and is it still going?"
// The rules are listed at the top of StreamSessionModels.cs. This file
// applies them.
//
// WHO CALLS IT
//   • Stream Online / Offline (Twitch), Broadcast Started / Ended (YouTube),
//     Stream Online / Offline (Kick), from the Achievement System's OnEvent
//     and/or the Watch Streak's wrapper. Wiring both is fine: a repeat
//     event changes nothing.
//   • Chat (Touch): "the stream is still alive", so a restart can tell a
//     missed end from a quiet chat.
//   • The popup (answers) and the manual actions (Start New Stream, End Stream).
//
// NOTHING HERE TALKS TO STREAMER.BOT. It only reads and writes two small JSON
// files, so the popup (which runs on its own thread, where CPH isn't safe)
// can call it too. Messages for the Streamer.bot log are collected in Notes
// and written out by the next OSWLib call (see OSWLib.StreamSession.cs).
//
// LEARNING NOTE — "lazy" timers
//   Nothing ticks in the background while you're offline, even for 48 hours.
//   The timer is a saved time ("everything went offline at 9:42 PM"). The
//   next time anyone asks a question, ApplyTimers compares it with the clock.
//   That's why a long timer costs nothing.
//
// ★ 2026-12-17 — SAFE WITH TWO DLL COPIES LOADED
//   Streamer.bot can end up with two OSWTools.dll copies loaded (the
//   "Two different OSWTools.dll files are loaded" warning). Each copy has its
//   OWN static fields, so each kept its own cached copy of this tracker. The
//   Watch Streak got Stream Online/Offline on one copy, the Achievement
//   System read the other copy's frozen cache, so SAS's first chatters
//   never moved on to the next stream (and its saves could overwrite the
//   real state). Two changes fix that:
//   1. The cache re-reads the files when another copy changed them on disk
//      (checked at most once a second: one cheap "when was it last written?"
//      look at the file).
//   2. The run id is now per Streamer.bot PROCESS (process id + start time),
//      not per DLL copy, so two copies in the same Streamer.bot agree that
//      nothing restarted.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;   // ★ 2026-12-17: Process (run id)
using System.Globalization;
using System.IO;            // ★ 2026-12-17: file timestamps
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using OSWTools.Data;

namespace OSWTools.Functions.StreamSession
{
    public static class OSWStreamSession
    {
        // ── Files ────────────────────────────────────────────────────────────
        internal const string Folder     = "ToolsConfig";
        internal const string ConfigFile = "stream_session";
        internal const string StateFile  = "stream_session_state";

        /// <summary>The three platforms, in display order.</summary>
        public static readonly string[] AllPlatforms = { "twitch", "youtube", "kick" };

        /// <summary>How long the "Is this a new stream?" popup waits before deciding "yes".</summary>
        public static readonly TimeSpan NewStreamQuestionTimeout = TimeSpan.FromMinutes(2);

        // Chat touches are saved at most this often (the in-memory time is always exact).
        private static readonly TimeSpan TouchSaveInterval = TimeSpan.FromMinutes(1);

        // ── Test hooks (internal: the test harness swaps the clock/run) ─────
        internal static Func<DateTime> Clock = () => DateTime.UtcNow;
        /// <summary>
        /// A new id every time Streamer.bot STARTS. If the state file was
        /// written by a different run, Streamer.bot was restarted in between.
        /// ★ 2026-12-17: was a new Guid per DLL load, so a second DLL copy in
        /// the same Streamer.bot looked like a restart. Now it's the process
        /// id + process start time, which every copy in one Streamer.bot shares.
        /// </summary>
        internal static string CurrentRunId = ProcessRunId();

        private static string ProcessRunId()
        {
            try
            {
                using (var p = Process.GetCurrentProcess())
                    return p.Id.ToString(CultureInfo.InvariantCulture) + "-" +
                           p.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture);
            }
            catch { return Guid.NewGuid().ToString("N"); }   // (no access to the process: old behaviour)
        }

        /// <summary>★ 2026-12-17: how often the cache checks whether another DLL copy changed the files.</summary>
        internal static TimeSpan DiskCheckInterval = TimeSpan.FromSeconds(1);

        // ── Cache + lock (same pattern as WatchStreakStore) ─────────────────
        private static readonly object _gate = new object();
        private static StreamSessionData _data;
        private static StreamSessionConfig _config;
        private static DateTime _lastTouchSaved = DateTime.MinValue;
        private static readonly List<string> _notes = new List<string>();
        private static readonly List<StreamSessionSignal> _signals = new List<StreamSessionSignal>();   // ★ 2026-12-17
        // ★ 2026-12-17: each file's "last written" time when THIS copy last read
        // or wrote it. A different time on disk = another copy changed it.
        private static DateTime _stateStamp = DateTime.MinValue;
        private static DateTime _configStamp = DateTime.MinValue;
        private static DateTime _lastDiskCheck = DateTime.MinValue;   // real time, for the once-a-second limit

        // =====================================================================
        // SETTINGS
        // =====================================================================

        /// <summary>A COPY of the settings (edit it, then SaveConfig).</summary>
        public static StreamSessionConfig GetConfig()
        {
            lock (_gate)
            {
                var c = Config();
                return new StreamSessionConfig { GraceMinutes = c.GraceMinutes, AskWhenStreamEnds = c.AskWhenStreamEnds };
            }
        }

        public static void SaveConfig(StreamSessionConfig config)
        {
            if (config == null) return;
            config.Normalise();
            lock (_gate)
            {
                _config = new StreamSessionConfig { GraceMinutes = config.GraceMinutes, AskWhenStreamEnds = config.AskWhenStreamEnds };
                OSWData.Save(Folder, ConfigFile, _config);
                _configStamp = FileStamp(ConfigFile);   // ★ 2026-12-17: our own write isn't "someone else's change"
            }
        }

        // =====================================================================
        // STREAM ONLINE / OFFLINE
        // =====================================================================

        /// <summary>A platform went live (or Streamer.bot was told it is, via Mark Live).</summary>
        public static StreamSessionChange PlatformOnline(string platform)
        {
            string plat = Normalise(platform);
            var change = new StreamSessionChange { Platform = plat ?? "" };
            if (plat == null) return change;

            lock (_gate)
            {
                var d = Data();
                var cfg = Config();
                DateTime now = Clock();
                ApplyTimers(d, cfg, now);
                var st = P(d, plat);

                if (d.AskingIfNew)
                {
                    // Still waiting for "Is this a new stream?". Remember this
                    // platform so it joins whichever stream the answer picks.
                    if (!d.AskingIfNewPlatforms.Contains(plat)) d.AskingIfNewPlatforms.Add(plat);
                    st.IsLive = true;
                    change.Outcome = StreamOnlineOutcome.AskingIfNew;
                    change.Note = Display(plat) + " is live; still waiting for \"Is this a new stream?\".";
                }
                else if (d.State == StreamSessionState.Live && MissedLastEnd(d, cfg, now))
                {
                    // Streamer.bot was restarted, and the stream it thought was
                    // live has been quiet for longer than the timer: the last
                    // stream ended while Streamer.bot wasn't listening.
                    string gap = Describe(now - (d.LastSeenLiveUtc ?? now));
                    if (cfg.AskWhenStreamEnds)
                    {
                        d.AskingIfNew = true;
                        d.AskingIfNewSinceUtc = now;
                        d.AskingIfNewPlatforms = new List<string> { plat };
                        st.IsLive = true;
                        change.Outcome = StreamOnlineOutcome.AskingIfNew;
                        change.ShowNewStreamPrompt = true;
                        change.Note = "Streamer.bot missed the end of the last stream (last seen " + gap + " ago). Asking if this is a new stream.";
                    }
                    else
                    {
                        StartNew(d, now, new[] { plat }, "Streamer.bot missed the end (it was closed)");
                        change.Outcome = StreamOnlineOutcome.NewStream;
                        change.Note = "Streamer.bot missed the end of the last stream (last seen " + gap + " ago, timer " + cfg.GraceMinutes + " min). Started stream #" + d.SessionNumber + ".";
                    }
                }
                else if (d.State == StreamSessionState.None || d.State == StreamSessionState.Ended)
                {
                    StartNew(d, now, new[] { plat });
                    change.Outcome = StreamOnlineOutcome.NewStream;
                    change.Note = "Stream #" + d.SessionNumber + " started on " + Display(plat) + ".";
                }
                else
                {
                    // Live or Paused: the SAME stream continues.
                    bool wasPaused = d.State == StreamSessionState.Paused;
                    d.State = StreamSessionState.Live;
                    d.Held = false;
                    d.EndPendingSinceUtc = null;

                    if (!st.InSession)
                    {
                        st.StreamNumber += 1;          // first time this platform is in this stream
                        st.InSession = true;
                        st.IsLive = true;
                        st.LastOnlineUtc = now;
                        change.Outcome = StreamOnlineOutcome.JoinedStream;
                        change.Note = Display(plat) + " joined stream #" + d.SessionNumber + ".";
                    }
                    else if (st.IsLive)
                    {
                        change.Outcome = StreamOnlineOutcome.AlreadyLive;
                        change.Note = Display(plat) + " is already live (repeat event).";
                    }
                    else
                    {
                        st.IsLive = true;
                        st.LastOnlineUtc = now;
                        change.Outcome = StreamOnlineOutcome.Reconnected;
                        change.Note = Display(plat) + " is back" + (wasPaused ? " within the timer" : "") + ": same stream #" + d.SessionNumber + ", everyone keeps their place.";
                    }
                }

                d.LastSeenLiveUtc = now;
                Save(d);
                change.SessionNumber = d.SessionNumber;
                change.PlatformStreamNumber = st.StreamNumber;
            }
            return change;
        }

        /// <summary>A platform went offline.</summary>
        public static StreamSessionChange PlatformOffline(string platform)
        {
            string plat = Normalise(platform);
            var change = new StreamSessionChange { Platform = plat ?? "" };
            if (plat == null) return change;

            lock (_gate)
            {
                var d = Data();
                var cfg = Config();
                DateTime now = Clock();
                ApplyTimers(d, cfg, now);
                var st = P(d, plat);

                if (!st.IsLive)
                {
                    change.Note = Display(plat) + " was already offline.";
                }
                else
                {
                    st.IsLive = false;
                    st.LastOfflineUtc = now;
                    d.LastSeenLiveUtc = now;

                    var stillLive = d.Platforms.Where(kv => kv.Value.IsLive).Select(kv => Display(kv.Key)).ToList();
                    if (stillLive.Count > 0)
                    {
                        change.Note = Display(plat) + " went offline; stream #" + d.SessionNumber + " continues on " + string.Join(", ", stillLive) + ".";
                    }
                    else if (d.AskingIfNew)
                    {
                        change.Note = Display(plat) + " went offline while waiting for \"Is this a new stream?\".";
                    }
                    else if (d.State == StreamSessionState.Live)
                    {
                        d.State = StreamSessionState.Paused;
                        d.EndPendingSinceUtc = now;
                        d.Held = false;
                        change.AllOffline = true;
                        change.ShowEndedPrompt = cfg.AskWhenStreamEnds;
                        change.Note = "Every platform is offline. Stream #" + d.SessionNumber + " ends in " + cfg.GraceMinutes
                                      + " min unless you come back" + (cfg.AskWhenStreamEnds ? " (or answer the popup)." : ".");
                    }
                    Save(d);
                }
                change.SessionNumber = d.SessionNumber;
                change.PlatformStreamNumber = st.StreamNumber;
            }
            return change;
        }

        /// <summary>
        /// "The stream is still alive." Called on chat. Cheap: the time is
        /// kept in memory and saved at most once a minute.
        /// </summary>
        public static void Touch()
        {
            lock (_gate)
            {
                var d = Data();
                if (d.State != StreamSessionState.Live || d.AskingIfNew) return;
                DateTime now = Clock();
                if (d.RunId != CurrentRunId)
                {
                    // First chat since Streamer.bot (re)started while a stream
                    // was marked live:
                    //   • restarted within the timer → a mid-stream crash; the
                    //     stream is still going, so claim it for this run.
                    //   • restarted later than that → maybe the stream ended
                    //     while we were closed (people chatting before the
                    //     next stream). Leave it for Stream Online to decide.
                    if (MissedLastEnd(d, Config(), now)) return;
                    d.LastSeenLiveUtc = now;
                    Save(d);
                    _lastTouchSaved = now;
                    return;
                }
                d.LastSeenLiveUtc = now;
                if (now - _lastTouchSaved >= TouchSaveInterval)
                {
                    Save(d);
                    _lastTouchSaved = now;
                }
            }
        }

        // =====================================================================
        // ANSWERS (popup) AND MANUAL ACTIONS
        // =====================================================================

        /// <summary>Popup "Yes, the stream ended" (or the manual End Stream action).</summary>
        public static void EndStream(string why = "Stream ended")
        {
            lock (_gate)
            {
                var d = Data();
                DateTime now = Clock();
                foreach (var st in d.Platforms.Values)
                {
                    if (st.IsLive) st.LastOfflineUtc = now;
                    st.IsLive = false;
                }
                bool wasOpen = d.State == StreamSessionState.Live || d.State == StreamSessionState.Paused || d.AskingIfNew;
                if (wasOpen) SignalEnded(d, why, d.EndPendingSinceUtc ?? now);   // ★ 2026-12-17 (before the platforms are cleared below)
                d.State = d.State == StreamSessionState.None ? StreamSessionState.None : StreamSessionState.Ended;
                d.Held = false;
                d.EndPendingSinceUtc = null;
                ClearQuestion(d);
                Save(d);
                Note(wasOpen ? why + ": stream #" + d.SessionNumber + " is over. The next Stream Online starts a new stream."
                             : why + ": no stream was open.");
            }
        }

        /// <summary>Popup "No, I'm coming back": hold the stream open, no timer.</summary>
        public static void HoldStream()
        {
            lock (_gate)
            {
                var d = Data();
                ApplyTimers(d, Config(), Clock());
                if (d.State != StreamSessionState.Paused) return;
                d.Held = true;
                Save(d);
                Note("Stream #" + d.SessionNumber + " is on hold: places are saved until you go live again (no timer).");
            }
        }

        /// <summary>Popup answer to "Is this a new stream?" (also called when it times out).</summary>
        public static void AnswerIsNewStream(bool isNew)
        {
            lock (_gate)
            {
                var d = Data();
                if (!d.AskingIfNew) return;
                DateTime now = Clock();
                var plats = d.AskingIfNewPlatforms.ToList();
                if (isNew)
                {
                    StartNew(d, now, plats, "You answered \"Is this a new stream?\": yes");
                    Note("New stream confirmed: stream #" + d.SessionNumber + ".");
                }
                else
                {
                    ClearQuestion(d);
                    d.State = StreamSessionState.Live;
                    foreach (var p in plats)
                    {
                        var st = P(d, p);
                        st.IsLive = true;
                        if (!st.InSession) { st.StreamNumber += 1; st.InSession = true; st.LastOnlineUtc = now; }
                    }
                    Note("Same stream confirmed: stream #" + d.SessionNumber + " continues, everyone keeps their place.");
                }
                d.LastSeenLiveUtc = now;
                Save(d);
            }
        }

        /// <summary>
        /// Manual "Start New Stream": whatever is live now becomes a NEW stream
        /// (watch streaks move on by one). If nothing is live, the current
        /// stream is ended so the next Stream Online starts fresh.
        /// </summary>
        public static StreamSessionChange StartNewStream()
        {
            var change = new StreamSessionChange();
            lock (_gate)
            {
                var d = Data();
                DateTime now = Clock();
                var live = d.Platforms.Where(kv => kv.Value.IsLive).Select(kv => kv.Key).ToList();
                if (live.Count > 0)
                {
                    StartNew(d, now, live, "A new stream was started by hand");
                    change.Outcome = StreamOnlineOutcome.NewStream;
                    change.Note = "Started stream #" + d.SessionNumber + " by hand on " + string.Join(", ", live.Select(Display)) + ".";
                }
                else
                {
                    if (d.State != StreamSessionState.None) d.State = StreamSessionState.Ended;
                    d.Held = false;
                    d.EndPendingSinceUtc = null;
                    ClearQuestion(d);
                    change.Note = "Nothing is live: the next Stream Online will start a new stream.";
                }
                Save(d);
                change.SessionNumber = d.SessionNumber;
            }
            return change;
        }

        // =====================================================================
        // QUESTIONS OTHER TOOLS ASK
        // =====================================================================

        /// <summary>
        /// Should a viewer on this platform be counted for the current stream?
        /// True while the stream is open (live, or offline but inside the timer
        /// or held) and this platform has been part of it. False while the
        /// "Is this a new stream?" question is open, so nobody is counted into
        /// the wrong stream.
        /// </summary>
        public static bool IsCountable(string platform)
        {
            string plat = Normalise(platform);
            if (plat == null) return false;
            lock (_gate)
            {
                var d = Data();
                ApplyTimers(d, Config(), Clock());
                if (d.AskingIfNew) return false;
                if (d.State != StreamSessionState.Live && d.State != StreamSessionState.Paused) return false;
                StreamPlatformStatus st;
                return d.Platforms.TryGetValue(plat, out st) && st.InSession;
            }
        }

        /// <summary>This platform's stream number (what watch streaks count). 0 = never live.</summary>
        public static int PlatformStreamNumber(string platform)
        {
            string plat = Normalise(platform);
            if (plat == null) return 0;
            lock (_gate)
            {
                StreamPlatformStatus st;
                return Data().Platforms.TryGetValue(plat, out st) ? st.StreamNumber : 0;
            }
        }

        /// <summary>The overall stream number, or 0 if no stream is open right now.</summary>
        public static int OpenStreamNumber()
        {
            lock (_gate)
            {
                var d = Data();
                ApplyTimers(d, Config(), Clock());
                return (d.State == StreamSessionState.Live || d.State == StreamSessionState.Paused) && !d.AskingIfNew
                    ? d.SessionNumber : 0;
            }
        }

        /// <summary>
        /// ★ 2026-12-17: when the open stream started (UTC), or null if no
        /// stream is open. First chatters use it to seat people who chatted
        /// just before Stream Online arrived.
        /// </summary>
        public static DateTime? OpenStreamStartedUtc()
        {
            lock (_gate)
            {
                var d = Data();
                ApplyTimers(d, Config(), Clock());
                return (d.State == StreamSessionState.Live || d.State == StreamSessionState.Paused) && !d.AskingIfNew
                    ? d.StartedUtc : null;
            }
        }

        /// <summary>True once the tracker has seen at least one Stream Online (i.e. it's wired up).</summary>
        public static bool IsInUse
        {
            get { lock (_gate) return Data().SessionNumber > 0; }
        }

        /// <summary>Is the "Did the stream end?" question still worth asking?</summary>
        public static bool IsWaitingForEnd(out DateTime? decidesAtUtc)
        {
            lock (_gate)
            {
                var d = Data();
                var cfg = Config();
                ApplyTimers(d, cfg, Clock());
                bool waiting = d.State == StreamSessionState.Paused && !d.Held && d.EndPendingSinceUtc.HasValue;
                decidesAtUtc = waiting ? d.EndPendingSinceUtc.Value.AddMinutes(cfg.GraceMinutes) : (DateTime?)null;
                return waiting;
            }
        }

        /// <summary>Is the "Is this a new stream?" question still open?</summary>
        public static bool IsAskingIfNew(out DateTime? decidesAtUtc)
        {
            lock (_gate)
            {
                var d = Data();
                decidesAtUtc = d.AskingIfNew && d.AskingIfNewSinceUtc.HasValue
                    ? d.AskingIfNewSinceUtc.Value + NewStreamQuestionTimeout : (DateTime?)null;
                return d.AskingIfNew;
            }
        }

        /// <summary>One-paragraph status for settings windows and logs.</summary>
        public static string DescribeStatus()
        {
            lock (_gate)
            {
                var d = Data();
                var cfg = Config();
                ApplyTimers(d, cfg, Clock());
                string head;
                switch (d.State)
                {
                    case StreamSessionState.None:   head = "No stream tracked yet (wire Stream Online/Offline)."; break;
                    case StreamSessionState.Live:   head = d.AskingIfNew ? "Asking whether this is a new stream." : "Stream #" + d.SessionNumber + " is live."; break;
                    case StreamSessionState.Paused: head = "Stream #" + d.SessionNumber + " is offline, " + (d.Held ? "held open." : "waiting for the timer."); break;
                    default:                        head = "Stream #" + d.SessionNumber + " has ended."; break;
                }
                var parts = AllPlatforms.Select(p =>
                {
                    StreamPlatformStatus st;
                    if (!d.Platforms.TryGetValue(p, out st) || st.StreamNumber == 0) return Display(p) + ": never live";
                    return Display(p) + ": stream #" + st.StreamNumber + (st.IsLive ? " (live)" : st.InSession ? " (in this stream, offline)" : "");
                });
                return head + Environment.NewLine + string.Join(Environment.NewLine, parts);
            }
        }

        /// <summary>
        /// ★ 2026-12-17: hand over (and clear) the stream boundaries since the
        /// last call, oldest first. Applies the timers first, so a timer that
        /// ran out since the last event is noticed now.
        /// </summary>
        public static List<StreamSessionSignal> DrainSignals()
        {
            lock (_gate)
            {
                ApplyTimers(Data(), Config(), Clock());
                var copy = _signals.ToList();
                _signals.Clear();
                return copy;
            }
        }

        /// <summary>Hand over (and clear) log messages written by code that can't log, e.g. the popup.</summary>
        public static List<string> DrainNotes()
        {
            lock (_gate)
            {
                var copy = _notes.ToList();
                _notes.Clear();
                return copy;
            }
        }

        /// <summary>
        /// ★ 2026-12-15: lets the popup leave a message for the log (it can't
        /// log itself). Waits at most 2 seconds for the lock, so a problem
        /// elsewhere can never freeze the popup here too.
        /// </summary>
        internal static void AddNote(string message)
        {
            if (!Monitor.TryEnter(_gate, TimeSpan.FromSeconds(2))) return;
            try { Note(message); }
            finally { Monitor.Exit(_gate); }
        }

        /// <summary>Forget the cache (after editing the JSON by hand, or in tests).</summary>
        internal static void Reload()
        {
            lock (_gate)
            {
                _data = null; _config = null; _lastTouchSaved = DateTime.MinValue; _notes.Clear(); _signals.Clear();
                _stateStamp = _configStamp = _lastDiskCheck = DateTime.MinValue;   // ★ 2026-12-17
            }
        }

        // =====================================================================
        // INTERNALS (all called while holding _gate)
        // =====================================================================

        // The timers, applied on demand:
        //   • Paused, not held, and the timer has run out → Ended.
        //   • "Is this a new stream?" unanswered for 2 minutes → yes, new stream.
        private static void ApplyTimers(StreamSessionData d, StreamSessionConfig cfg, DateTime now)
        {
            bool changed = false;
            if (d.State == StreamSessionState.Paused && !d.Held && d.EndPendingSinceUtc.HasValue
                && now - d.EndPendingSinceUtc.Value >= TimeSpan.FromMinutes(cfg.GraceMinutes))
            {
                SignalEnded(d, "The \"save my place\" timer ran out", d.EndPendingSinceUtc);   // ★ 2026-12-17: ended when everything went offline
                d.State = StreamSessionState.Ended;
                d.EndPendingSinceUtc = null;
                Note("The timer ran out: stream #" + d.SessionNumber + " is over.");
                changed = true;
            }
            if (d.AskingIfNew && d.AskingIfNewSinceUtc.HasValue && now - d.AskingIfNewSinceUtc.Value >= NewStreamQuestionTimeout)
            {
                StartNew(d, now, d.AskingIfNewPlatforms.ToList(), "No answer to \"Is this a new stream?\"");
                Note("No answer to \"Is this a new stream?\": treated as new, stream #" + d.SessionNumber + ".");
                changed = true;
            }
            if (changed) Save(d);
        }

        // Was the "live" stream really left over from before a restart?
        private static bool MissedLastEnd(StreamSessionData d, StreamSessionConfig cfg, DateTime now)
        {
            if (d.RunId == CurrentRunId) return false;          // Streamer.bot has been running throughout
            var last = d.LastSeenLiveUtc ?? d.StartedUtc ?? DateTime.MinValue;
            return now - last > TimeSpan.FromMinutes(cfg.GraceMinutes);
        }

        private static void StartNew(StreamSessionData d, DateTime now, IEnumerable<string> livePlatforms, string endReason = "A new stream started")
        {
            // ★ 2026-12-17: a stream that was still open ends here (missed end
            // after a restart, "Is this a new stream?" → yes, manual Start New Stream).
            if (d.SessionNumber > 0 && (d.State == StreamSessionState.Live || d.State == StreamSessionState.Paused))
                SignalEnded(d, endReason, d.EndPendingSinceUtc ?? d.LastSeenLiveUtc ?? now);
            livePlatforms = livePlatforms.ToList();
            d.SessionNumber += 1;
            d.State = StreamSessionState.Live;
            d.StartedUtc = now;
            d.Held = false;
            d.EndPendingSinceUtc = null;
            ClearQuestion(d);
            foreach (var st in d.Platforms.Values) { st.InSession = false; st.IsLive = false; }
            foreach (var p in livePlatforms)
            {
                var st = P(d, p);
                st.StreamNumber += 1;
                st.InSession = true;
                st.IsLive = true;
                st.LastOnlineUtc = now;
            }
            d.LastSeenLiveUtc = now;
            // ★ 2026-12-17
            _signals.Add(new StreamSessionSignal
            {
                Started = true,
                SessionNumber = d.SessionNumber,
                Reason = string.Join(", ", livePlatforms.Select(Display)) + " went live",
                Platforms = livePlatforms.ToList(),
                StartedUtc = now
            });
        }

        // ★ 2026-12-17: "Stream Ended" for the stream in d (call BEFORE its platforms are cleared).
        private static void SignalEnded(StreamSessionData d, string reason, DateTime? endedUtc)
        {
            _signals.Add(new StreamSessionSignal
            {
                Started = false,
                SessionNumber = d.SessionNumber,
                Reason = reason,
                Platforms = d.Platforms.Where(kv => kv.Value.InSession).Select(kv => kv.Key).ToList(),
                StartedUtc = d.StartedUtc,
                EndedUtc = endedUtc
            });
        }

        private static void ClearQuestion(StreamSessionData d)
        {
            d.AskingIfNew = false;
            d.AskingIfNewSinceUtc = null;
            d.AskingIfNewPlatforms = new List<string>();
        }

        private static StreamPlatformStatus P(StreamSessionData d, string plat)
        {
            StreamPlatformStatus st;
            if (!d.Platforms.TryGetValue(plat, out st))
            {
                st = new StreamPlatformStatus();
                d.Platforms[plat] = st;
            }
            return st;
        }

        private static void Save(StreamSessionData d)
        {
            d.RunId = CurrentRunId;
            OSWData.Save(Folder, StateFile, d);
            _stateStamp = FileStamp(StateFile);   // ★ 2026-12-17
        }

        // ★ 2026-12-17 — when was this file last written? (MinValue = no file)
        private static DateTime FileStamp(string file)
        {
            try
            {
                string path = OSWData.GetFilePath(Folder, file);
                return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            }
            catch { return DateTime.MinValue; }
        }

        // ★ 2026-12-17 — drop a cache another DLL copy has made out of date.
        // Must hold _gate. At most one look at the disk per DiskCheckInterval.
        private static void CheckDisk()
        {
            DateTime now = DateTime.UtcNow;
            if (now - _lastDiskCheck < DiskCheckInterval) return;
            _lastDiskCheck = now;
            if (_config != null && FileStamp(ConfigFile) != _configStamp)
                _config = null;
            if (_data != null && FileStamp(StateFile) != _stateStamp)
            {
                // Keep our newest "still alive" time: chat touches are only saved
                // once a minute, so the file can be a little behind us.
                var mine = _data;
                _data = null;
                var fresh = Data();
                if (fresh.SessionNumber == mine.SessionNumber && mine.LastSeenLiveUtc.HasValue &&
                    (!fresh.LastSeenLiveUtc.HasValue || mine.LastSeenLiveUtc > fresh.LastSeenLiveUtc))
                    fresh.LastSeenLiveUtc = mine.LastSeenLiveUtc;
            }
        }

        private static void Note(string s) { _notes.Add(s); }

        private static StreamSessionConfig Config()
        {
            CheckDisk();   // ★ 2026-12-17
            if (_config != null) return _config;
            _configStamp = FileStamp(ConfigFile);   // ★ 2026-12-17 (taken BEFORE reading: a change while we read is seen next time)
            StreamSessionConfig loaded = null;
            try { loaded = OSWData.Load<StreamSessionConfig>(Folder, ConfigFile); } catch { loaded = null; }
            if (loaded == null)
            {
                loaded = new StreamSessionConfig();
                // First run: carry over the Watch Streak's own restart window.
                try
                {
                    var ws = OSWData.Load<JObject>("WatchStreak", "config");
                    var g = ws?["RestartGraceMinutes"];
                    if (g != null && g.Type == JTokenType.Integer) loaded.GraceMinutes = (int)g;
                }
                catch { }
                loaded.Normalise();
                OSWData.Save(Folder, ConfigFile, loaded);
                _configStamp = FileStamp(ConfigFile);   // ★ 2026-12-17
            }
            loaded.Normalise();
            _config = loaded;
            return _config;
        }

        private static StreamSessionData Data()
        {
            CheckDisk();   // ★ 2026-12-17
            if (_data != null) return _data;
            _stateStamp = FileStamp(StateFile);   // ★ 2026-12-17 (before reading, like Config())
            StreamSessionData loaded = null;
            try { loaded = OSWData.Load<StreamSessionData>(Folder, StateFile); } catch { loaded = null; }
            if (loaded == null)
                loaded = SeedFromWatchStreak() ?? new StreamSessionData();
            loaded.Platforms = new Dictionary<string, StreamPlatformStatus>(
                loaded.Platforms ?? new Dictionary<string, StreamPlatformStatus>(), StringComparer.OrdinalIgnoreCase);
            if (loaded.AskingIfNewPlatforms == null) loaded.AskingIfNewPlatforms = new List<string>();
            _data = loaded;
            return _data;
        }

        /// <summary>
        /// First run after an update: the Watch Streak used to keep its own
        /// stream numbers (streaks.json → Platforms). Start from those so
        /// nobody's streak changes. RunId stays blank ("an earlier run"), so a
        /// platform that was stuck "live" is checked for a missed end.
        /// </summary>
        private static StreamSessionData SeedFromWatchStreak()
        {
            try
            {
                var ws = OSWData.Load<JObject>("WatchStreak", "streaks");
                var plats = ws?["Platforms"] as JObject;
                if (plats == null) return null;

                var d = new StreamSessionData();
                DateTime? lastSeen = null;
                foreach (var prop in plats.Properties())
                {
                    string plat = Normalise(prop.Name);
                    var o = prop.Value as JObject;
                    if (plat == null || o == null) continue;
                    var st = new StreamPlatformStatus
                    {
                        StreamNumber   = (int?)o["CurrentStream"] ?? 0,
                        IsLive         = (bool?)o["IsLive"] ?? false,
                        LastOnlineUtc  = (DateTime?)o["LastOnlineUtc"],
                        LastOfflineUtc = (DateTime?)o["LastOfflineUtc"],
                    };
                    st.InSession = st.IsLive;
                    d.Platforms[plat] = st;
                    foreach (var t in new[] { st.LastOnlineUtc, st.LastOfflineUtc })
                        if (t.HasValue && (!lastSeen.HasValue || t.Value > lastSeen.Value)) lastSeen = t;
                }
                if (d.Platforms.Count == 0) return null;

                bool anyLive = d.Platforms.Values.Any(s => s.IsLive);
                d.SessionNumber = Math.Max(1, d.Platforms.Values.Max(s => s.StreamNumber));
                d.State = anyLive ? StreamSessionState.Live : StreamSessionState.Ended;
                d.LastSeenLiveUtc = lastSeen;
                d.RunId = "";   // written by "an earlier Streamer.bot run"
                Note("Carried over the Watch Streak's stream numbers into the shared stream tracker.");
                OSWData.Save(Folder, StateFile, d);
                return d;
            }
            catch
            {
                return null;
            }
        }

        // ── Small helpers ────────────────────────────────────────────────────
        /// <summary>"Twitch" / "YOUTUBE" / "kick " → "twitch" / "youtube" / "kick"; anything else → null.</summary>
        public static string Normalise(string platform)
        {
            string p = (platform ?? "").Trim().ToLowerInvariant();
            if (p.Contains("youtube")) return "youtube";
            if (p.Contains("kick"))    return "kick";
            if (p.Contains("twitch"))  return "twitch";
            return null;
        }

        public static string Display(string plat)
        {
            switch (Normalise(plat))
            {
                case "youtube": return "YouTube";
                case "kick":    return "Kick";
                default:        return "Twitch";
            }
        }

        internal static string Describe(TimeSpan t)
        {
            if (t.TotalMinutes < 1) return "under a minute";
            if (t.TotalHours < 1) return (int)t.TotalMinutes + " min";
            if (t.TotalHours < 48) return Math.Round(t.TotalHours, 1) + " h";
            return Math.Round(t.TotalDays, 1) + " days";
        }
    }
}
