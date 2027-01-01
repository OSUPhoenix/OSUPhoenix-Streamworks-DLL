// =============================================================================
// OSWTools — Functions/StreamSession/StreamSessionPrompt.cs      ★ NEW (2026-12-13)
//
// THE TWO POPUPS (only if "Ask me when the stream goes offline" is on)
//
//   "Did the stream end?"      — every platform just went offline.
//       [Yes, it ended]            → the stream is over now.
//       [No, I'm coming back]      → held open, no timer.
//       no answer                  → closes itself when the timer runs out;
//                                    the timer wins.
//
//   "Is this a new stream?"    — Streamer.bot was closed when the last stream
//                                ended, and a platform just came online.
//       [Yes, new stream]          → watch streaks move on.
//       [No, same stream]          → everyone keeps their place.
//       no answer (2 minutes)      → new stream.
//
// LEARNING NOTE — why a separate thread, and why no CPH here
//   A WinForms window needs its own "STA" thread with a message loop
//   (Application.Run). If we opened it on Streamer.bot's action thread, the
//   action would sit there until you clicked, and chat would queue up behind
//   it. So it gets a background thread of its own. Streamer.bot's CPH isn't
//   safe to use from another thread, so the buttons only call
//   OSWStreamSession (plain file I/O); the decision is written to the log by
//   the next OSW call on Streamer.bot's side (OSWLib.FlushStreamNotes).
//
// ★ 2026-12-15 FIX — clicking a button froze the window and hung Streamer.bot
//   The button saved the answer to disk RIGHT ON THE WINDOW'S THREAD. The
//   save code waits for an async write, and that write wanted to finish on
//   the window's thread, which was busy waiting for it: a deadlock. The
//   window froze while still holding the tracker's lock, so the next Stream
//   Online/Offline (or chat) waited on that lock forever.
//   Two fixes, either one alone would have prevented it:
//     1. Data/SafeWriter.cs no longer needs the caller's thread to finish
//        (ConfigureAwait(false)): the root cause, fixed for every tool.
//     2. This window never does tracker work on its own thread anymore. It
//        hands each call to a background worker (OffWindowThread) and only
//        updates labels itself. Any error is caught and logged later
//        instead of popping up WinForms' crash dialog.
//
// LEARNING NOTE — the window closes itself when its question stops mattering
//   Once a second it asks the tracker "is this still undecided?". If you came
//   back online, answered from another window, or the timer ran out, the
//   answer is no, and the window closes. Nothing has to "send" it a message.
// =============================================================================

using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using OSWTools.Theme;
using OSWTools.Utilities;

namespace OSWTools.Functions.StreamSession
{
    internal sealed class StreamSessionPrompt : Form
    {
        private static int _open;   // 0 = no popup showing, 1 = one is (only one at a time)

        private readonly bool _askingIfNew;
        private readonly Label _countdown;
        private readonly System.Windows.Forms.Timer _tick;

        // ── Opening (safe to call from any thread) ───────────────────────────

        /// <summary>Show "Did the stream end?". Returns false if a popup is already up.</summary>
        internal static bool ShowEnded() => Open(false);

        /// <summary>Show "Is this a new stream?". Returns false if a popup is already up.</summary>
        internal static bool ShowIsNew() => Open(true);

        private static bool Open(bool askingIfNew)
        {
            // Interlocked: "set to 1 if it was 0" in one step, so two events
            // arriving together can't both open a window.
            if (Interlocked.CompareExchange(ref _open, 1, 0) != 0) return false;
            var thread = new Thread(() =>
            {
                try
                {
                    Application.EnableVisualStyles();
                    using (var f = new StreamSessionPrompt(askingIfNew))
                        Application.Run(f);
                }
                catch { /* a popup must never take anything else down */ }
                finally { Interlocked.Exchange(ref _open, 0); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;   // never keeps Streamer.bot from closing
            thread.Start();
            return true;
        }

        // ── The window ───────────────────────────────────────────────────────

        private StreamSessionPrompt(bool askingIfNew)
        {
            _askingIfNew = askingIfNew;

            Text = "OSW: " + (askingIfNew ? "Is this a new stream?" : "Did the stream end?");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            TopMost = true;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(460, 210);
            BackColor = OSWTheme.CBg;
            ForeColor = OSWTheme.CTxt;
            Font = OSWTheme.Fn;

            var title = new Label
            {
                Text = askingIfNew ? "Is this a new stream?" : "Did the stream end?",
                Font = OSWTheme.FnT, ForeColor = OSWTheme.CTxt, BackColor = Color.Transparent,
                AutoSize = true, Location = new Point(18, 14)
            };
            var body = new Label
            {
                Text = askingIfNew
                    ? "Streamer.bot was closed when your last stream ended, so it didn't hear it end.\n"
                      + "New stream: watch streaks move on by one.  Same stream: everyone keeps their place."
                    : "Every platform just went offline.\n"
                      + "Coming back? Viewers keep their place (watch streaks, first chatters).",
                ForeColor = OSWTheme.CDim, BackColor = Color.Transparent,
                AutoSize = false, Size = new Size(424, 54), Location = new Point(18, 56)
            };
            _countdown = new Label
            {
                ForeColor = OSWTheme.CPrev, BackColor = Color.Transparent,
                AutoSize = false, Size = new Size(424, 20), Location = new Point(18, 116)
            };

            var yes = OSWControls.MkBtn(askingIfNew ? "Yes, new stream" : "Yes, it ended", OSWTheme.CAcc);
            var no  = OSWControls.MkBtn(askingIfNew ? "No, same stream" : "No, I'm coming back", OSWTheme.CDiv);
            yes.Size = no.Size = new Size(200, 34);
            yes.Location = new Point(18, 154);
            no.Location = new Point(242, 154);
            yes.Click += (s, e) => { Answer(true); };
            no.Click  += (s, e) => { Answer(false); };

            Controls.AddRange(new Control[] { title, body, _countdown, yes, no });

            _tick = new System.Windows.Forms.Timer { Interval = 1000 };
            _tick.Tick += (s, e) => Refresh_();
            Shown += (s, e) => { Refresh_(); _tick.Start(); };
            FormClosed += (s, e) => _tick.Stop();
        }

        // ★ 2026-12-15: run tracker work on a background (thread-pool) thread.
        //   Thread-pool threads have no window to "come back to", so nothing
        //   they await can deadlock against this window. The window waits a
        //   few milliseconds for the file write, then carries on.
        private static void OffWindowThread(Action work)
        {
            Task.Run(work).GetAwaiter().GetResult();
        }

        private void Answer(bool yes)
        {
            _tick.Stop();
            try
            {
                OffWindowThread(() =>
                {
                    if (_askingIfNew) OSWStreamSession.AnswerIsNewStream(yes);
                    else if (yes)     OSWStreamSession.EndStream("You answered \"Yes, it ended\"");
                    else              OSWStreamSession.HoldStream();
                });
            }
            catch (Exception ex)
            {
                OSWStreamSession.AddNote("The popup couldn't save your answer: " + ex.Message);
            }
            Close();
        }

        // Once a second: still undecided? Update the countdown, or close.
        private void Refresh_()
        {
            DateTime? decidesAt = null;
            bool open = false;
            try
            {
                OffWindowThread(() =>
                {
                    DateTime? at;
                    open = _askingIfNew ? OSWStreamSession.IsAskingIfNew(out at)
                                        : OSWStreamSession.IsWaitingForEnd(out at);
                    decidesAt = at;
                });
            }
            catch (Exception ex)
            {
                _tick.Stop();
                OSWStreamSession.AddNote("The popup stopped checking the stream: " + ex.Message);
                Close();
                return;
            }
            if (!open || !decidesAt.HasValue) { _tick.Stop(); Close(); return; }

            TimeSpan left = decidesAt.Value - DateTime.UtcNow;
            if (left <= TimeSpan.Zero)
            {
                // Time's up: the timer wins. For "new stream?" that means yes.
                _tick.Stop();
                try { if (_askingIfNew) OffWindowThread(() => OSWStreamSession.AnswerIsNewStream(true)); }
                catch (Exception ex) { OSWStreamSession.AddNote("The popup couldn't save the timeout: " + ex.Message); }
                Close();
                return;
            }
            string when = decidesAt.Value.ToLocalTime().ToString("h:mm tt");
            _countdown.Text = (_askingIfNew ? "No answer = new stream in " : "No answer = stream ends in ")
                              + Format(left) + " (" + when + ").";
        }

        private static string Format(TimeSpan t)
        {
            if (t.TotalHours >= 1) return (int)t.TotalHours + " h " + t.Minutes.ToString("00") + " min";
            return t.Minutes + ":" + t.Seconds.ToString("00");
        }
    }
}
