// =============================================================================
// OSWTools — Functions/StreamSession/OSWLib.StreamSession.cs     ★ NEW (2026-12-13)
//
// How tools use the shared stream tracker, from Streamer.bot's side:
//
//     Lib.StreamWentOnline("twitch");     // Stream Online / Broadcast Started
//     Lib.StreamWentOffline("youtube");   // Stream Offline / Broadcast Ended
//     Lib.StartNewStream();               // manual action
//     Lib.EndStream();                    // manual action
//
// These wrap OSWStreamSession (the rules) with the things only Streamer.bot's
// thread should do: writing to the log, and opening the popup when the
// streamer asked for it.
//
// ★ 2026-12-17 — ONE PLACE FOR STREAM ONLINE / OFFLINE
//   Two shared actions, "OSW Stream Online" and "OSW Stream Offline", carry
//   all six triggers (Twitch Stream Online/Offline, YouTube Broadcast
//   Started/Ended, Kick Stream Online/Offline) and each call one method:
//
//     Lib.StreamOnlineFromTrigger();    // reads the platform from the trigger
//     Lib.StreamOfflineFromTrigger();
//
//   The SAS and Watch Streak methods still work (a repeated event changes
//   nothing), so older setups keep working; new setups only need these two.
//
//   Two custom triggers (Custom → OSWTools → Streams) let any action react
//   to REAL stream boundaries instead of raw Stream Online:
//     "Stream Started"  a NEW stream (not a reconnect inside the timer)
//     "Stream Ended"    the stream is over (popup Yes, End Stream, the timer
//                       running out, or a missed end found after a restart)
//   Args: oswStream.number, .reason, .platforms, .startedUtc, .endedUtc,
//         .minutes (how long it ran, for Ended)
//
//   Why "Stream Ended" can be late: the "save my place" timer is lazy
//   (nothing runs in the background), so a timer that ran out is noticed
//   on the next OSW call: a stream event, a chat message, or the optional
//   "OSW Stream Check" timed action. Its oswStream.endedUtc is still the
//   real end (when everything went offline). The popup can't fire triggers
//   from its own window, so popup answers fire on the next OSW call too.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OSWTools.Functions.Events;
using OSWTools.Functions.StreamSession;

namespace OSWTools
{
    public partial class OSWLib
    {
        // ── ★ 2026-12-17: one place for Stream Online / Offline ─────────────
        private const string StreamEvt_Started = "osw_stream_started";
        private const string StreamEvt_Ended   = "osw_stream_ended";
        private static bool _streamTriggersRegistered;
        private static readonly object _streamTriggersGate = new object();

        /// <summary>
        /// The "OSW Stream Online" action: Twitch Stream Online, YouTube
        /// Broadcast Started or Kick Stream Online. The platform comes from the
        /// trigger. (Run by hand with a "platform" argument to mark one live.)
        /// </summary>
        public bool StreamOnlineFromTrigger() => StreamFromTrigger(true);

        /// <summary>The "OSW Stream Offline" action (the three offline triggers).</summary>
        public bool StreamOfflineFromTrigger() => StreamFromTrigger(false);

        // Forgiving on purpose: if an offline trigger ends up on the online
        // action (or the other way round), the TRIGGER wins and the log says so.
        private bool StreamFromTrigger(bool online)
        {
            EnsureStreamTriggers();
            var e = OSWEvents.Read(_CPH);
            bool isOnline = online;
            string platform = null;
            if (e.Kind == OSWEventKind.StreamOnline || e.Kind == OSWEventKind.StreamOffline)
            {
                isOnline = e.Kind == OSWEventKind.StreamOnline;
                platform = e.Platform;
                if (isOnline != online)
                    LogWarn("[Stream] " + e.EventTypeName + " is attached to the OSW Stream " + (online ? "Online" : "Offline") +
                            " action; treated as " + (isOnline ? "online" : "offline") + ". Move it to the other action when you can.");
            }
            else
            {
                // Run by hand / from another action: say which platform with an argument.
                object a;
                if (_CPH.TryGetArg("platform", out a) && a != null) platform = Convert.ToString(a, CultureInfo.InvariantCulture);
            }
            if (OSWStreamSession.Normalise(platform) == null)
            {
                LogWarn("[Stream] OSW Stream " + (online ? "Online" : "Offline") + " ran without a stream trigger or a \"platform\" argument (" +
                        (string.IsNullOrEmpty(e.EventTypeName) ? "no trigger" : e.EventTypeName) + "). Nothing changed.");
                return true;
            }
            if (isOnline) StreamWentOnline(platform); else StreamWentOffline(platform);
            return true;
        }

        /// <summary>
        /// The optional "OSW Stream Check" timed action (every few minutes):
        /// notices a "save my place" timer that ran out and popup answers, so
        /// "Stream Ended" fires within minutes even when nothing else happens.
        /// </summary>
        public bool StreamCheck()
        {
            EnsureStreamTriggers();
            FlushStreamNotes();
            return true;
        }

        /// <summary>Adds "Stream Started" / "Stream Ended" under Custom → OSWTools → Streams. Once per Streamer.bot session.</summary>
        public void EnsureStreamTriggers()
        {
            lock (_streamTriggersGate)
            {
                if (_streamTriggersRegistered) return;
                _streamTriggersRegistered = true;
            }
            string[] categories = { "OSWTools", "Streams" };
            try
            {
                _CPH.RegisterCustomTrigger("Stream Started", StreamEvt_Started, categories);
                _CPH.RegisterCustomTrigger("Stream Ended",   StreamEvt_Ended,   categories);
            }
            catch (Exception ex)
            {
                LogWarn("[Stream] RegisterCustomTrigger failed: " + ex.Message);
            }
        }

        // Fires the custom triggers for every boundary the tracker collected.
        private void FireStreamSignals()
        {
            List<StreamSessionSignal> signals;
            try { signals = OSWStreamSession.DrainSignals(); } catch { return; }
            if (signals.Count == 0) return;
            EnsureStreamTriggers();
            foreach (var sg in signals)
            {
                try
                {
                    string plats = string.Join(", ", sg.Platforms.Select(OSWStreamSession.Display));
                    _CPH.SetArgument("oswStream.number",     sg.SessionNumber);
                    _CPH.SetArgument("oswStream.reason",     sg.Reason ?? "");
                    _CPH.SetArgument("oswStream.platforms",  plats);
                    _CPH.SetArgument("oswStream.startedUtc", sg.StartedUtc.HasValue ? sg.StartedUtc.Value.ToString("o") : "");
                    _CPH.SetArgument("oswStream.endedUtc",   sg.EndedUtc.HasValue ? sg.EndedUtc.Value.ToString("o") : "");
                    int minutes = sg.StartedUtc.HasValue && sg.EndedUtc.HasValue
                        ? Math.Max(0, (int)Math.Round((sg.EndedUtc.Value - sg.StartedUtc.Value).TotalMinutes)) : 0;
                    _CPH.SetArgument("oswStream.minutes",    minutes);
                    LogInfo("[Stream] Trigger \"" + (sg.Started ? "Stream Started" : "Stream Ended") + "\": stream #" + sg.SessionNumber +
                            (plats.Length > 0 ? " (" + plats + ")" : "") + ", " + sg.Reason + ".");
                    // useArgs: true, so actions on these triggers SEE the oswStream.* args.
                    _CPH.TriggerCodeEvent(sg.Started ? StreamEvt_Started : StreamEvt_Ended, true);
                }
                catch (Exception ex)
                {
                    LogWarn("[Stream] Couldn't fire the stream trigger: " + ex.Message);
                }
            }

            // ★ 2026-12-21 (Donor Ticker): a new stream means a "this stream"
            // ticker and board start empty. Done here, so nobody has to attach
            // the ticker to the Stream Started trigger by hand.
            if (signals.Any(sg => sg.Started) &&
                _CPH.GetGlobalVar<bool>("OSUP_" + DonorTickerModuleCode + "_Installed", true))
            {
                try { DonorTickerStreamStarted(); }
                catch (Exception ex) { LogWarn("[Stream] Couldn't refresh the Donor Ticker: " + ex.Message); }
            }
        }

        /// <summary>A platform went live. Safe to call from several actions for the same event.</summary>
        public StreamSessionChange StreamWentOnline(string platform)
        {
            var change = OSWStreamSession.PlatformOnline(platform);
            FlushStreamNotes();
            if (change.Outcome != StreamOnlineOutcome.Ignored && change.Outcome != StreamOnlineOutcome.AlreadyLive)
                LogInfo("[Stream] " + change.Note);
            if (change.ShowNewStreamPrompt)
                StreamSessionPrompt.ShowIsNew();
            return change;
        }

        /// <summary>A platform went offline. Safe to call from several actions for the same event.</summary>
        public StreamSessionChange StreamWentOffline(string platform)
        {
            var change = OSWStreamSession.PlatformOffline(platform);
            FlushStreamNotes();
            if (!string.IsNullOrEmpty(change.Note) && change.Note.IndexOf("already offline") < 0)
                LogInfo("[Stream] " + change.Note);
            if (change.ShowEndedPrompt)
                StreamSessionPrompt.ShowEnded();
            return change;
        }

        /// <summary>Manual action "Start New Stream": what's live now becomes a new stream.</summary>
        public bool StartNewStream()
        {
            var change = OSWStreamSession.StartNewStream();
            FlushStreamNotes();
            LogInfo("[Stream] " + change.Note);
            return true;
        }

        /// <summary>Manual action "End Stream": the stream is over now (no timer).</summary>
        public bool EndStream()
        {
            OSWStreamSession.EndStream("Ended by hand");
            FlushStreamNotes();
            return true;
        }

        /// <summary>"The stream is still alive" (call on chat). Very cheap.</summary>
        public void TouchStream()
        {
            OSWStreamSession.Touch();
            FlushStreamNotes();   // ★ 2026-12-17: chat also delivers popup answers / an expired timer (log + triggers)
        }

        /// <summary>Settings shared by every OSW tool: a copy to edit, then SaveStreamSessionConfig.</summary>
        public StreamSessionConfig GetStreamSessionConfig() => OSWStreamSession.GetConfig();

        public void SaveStreamSessionConfig(StreamSessionConfig config)
        {
            OSWStreamSession.SaveConfig(config);
            LogInfo("[Stream] Settings saved: timer " + config.GraceMinutes + " min, popup " + (config.AskWhenStreamEnds ? "on" : "off") + ".");
        }

        /// <summary>
        /// Writes out what happened while nobody could log (popup answers,
        /// timers that ran out). Called by every method above.
        /// </summary>
        public void FlushStreamNotes()
        {
            FireStreamSignals();   // ★ 2026-12-17 (first: it applies the timers, which can add notes)
            foreach (var n in OSWStreamSession.DrainNotes())
                LogInfo("[Stream] " + n);
        }
    }
}
