// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Versioning/ProcessOnce.cs                       NEW FILE
//
//  "Do this once per Streamer.bot process" — even when Streamer.bot has
//  loaded OSWTools.dll more than once.
//
//  WHY A static bool ISN'T ENOUGH:
//    A static field belongs to ONE loaded copy of the DLL. If Streamer.bot
//    loads OSWTools.dll several times (actions pointing at different
//    paths, an old copy in the Streamer.bot folder plus the one in dlls\,
//    and so on), every copy gets its own fresh statics. So every copy
//    thought it was first and showed its own "Restart Needed" popup — that
//    is where 7 popups came from — and launched its own swap script.
//
//  WHAT WORKS ACROSS COPIES: A NAMED MUTEX
//    A named mutex is a Windows kernel object, not a .NET one, so every
//    copy of the DLL sees the same one. Creating it tells you, atomically,
//    whether it already existed ("createdNew"). The first caller creates
//    it and wins; everyone after that opens the existing one and loses.
//    We never lock or wait on it — we only use "does it exist yet?".
//
//    The winner keeps the mutex open (in _held) for the rest of the
//    session. Windows deletes it when the last handle closes, i.e. when
//    Streamer.bot exits, so the next session starts clean.
//
//  THE NAME:
//    Local\OSWTools.<job>.<process id>
//      Local\       = this Windows login session only
//      process id   = two Streamer.bot installs running at once (rare)
//                     don't block each other
//    Keep this naming FOREVER. Future builds must use the same names so
//    old and new copies loaded side by side still agree on who's first.
//
//  ★ 2026-12-31: WHO WON? NOW READABLE BY EVERY COPY
//    Streamer.bot gives each compiled C# action its own private copy of the
//    DLL, in its own "AppDomain" (a walled-off area inside one process).
//    So ONE file on disk = many copies in memory. That's normal.
//    The winner's name used to be posted with AppDomain.SetData, which only
//    its own area can read, so every other copy saw "unknown" and OSWStartup
//    reported "two different OSWTools.dll files". It's now posted in an
//    environment variable, which belongs to the whole process.
// ═══════════════════════════════════════════════════════════════════

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace OSWTools.Versioning
{
    internal static class ProcessOnce
    {
        // Job names. Shared constants so a typo can't create a second gate.
        internal const string Startup      = "Startup";
        internal const string RestartPopup = "RestartPopup";
        internal const string SwapScript   = "SwapScript";

        // Mutexes this copy won. Holding the handle keeps the claim alive.
        private static readonly Dictionary<string, Mutex> _held = new Dictionary<string, Mutex>();
        private static readonly object _lock = new object();

        /// <summary>
        /// True exactly once per Streamer.bot process for <paramref name="job"/>,
        /// however many copies of OSWTools.dll are loaded. Never throws: if
        /// the mutex can't be created at all, falls back to "yes, go ahead"
        /// so the work still happens (at worst twice, as before).
        /// </summary>
        internal static bool TryClaim(string job)
        {
            lock (_lock)
            {
                if (_held.ContainsKey(job)) return false;   // this copy already won it earlier

                try
                {
                    bool createdNew;
                    var m = new Mutex(false, MutexName(job), out createdNew);
                    if (!createdNew)
                    {
                        m.Dispose();                        // someone else owns the job
                        return false;
                    }

                    _held[job] = m;
                    Remember(job);
                    return true;
                }
                catch (Exception)
                {
                    return true;
                }
            }
        }

        /// <summary>
        /// Gives a claim back, so another attempt can win it later. Used when
        /// the claimed work failed before it really started (e.g. the swap
        /// script couldn't be launched).
        /// </summary>
        internal static void Release(string job)
        {
            lock (_lock)
            {
                Mutex m;
                if (!_held.TryGetValue(job, out m)) return;
                _held.Remove(job);
                try { m.Dispose(); } catch { }
            }
        }

        /// <summary>
        /// Which copy of OSWTools.dll won <paramref name="job"/>, e.g.
        /// "C:\Streamer.bot\dlls\OSWTools.dll v1.2.3". Null if unknown.
        /// For log messages only.
        /// </summary>
        internal static string ClaimedBy(string job)
        {
            try { return Environment.GetEnvironmentVariable(NoticeName(job)); }   // ★ 2026-12-31
            catch { return null; }
        }

        /// <summary>This copy, described for logs: its file path and version.</summary>
        internal static string ThisCopy
        {
            get
            {
                string loc;
                try   { loc = typeof(ProcessOnce).Assembly.Location; }
                catch { loc = ""; }
                if (string.IsNullOrEmpty(loc)) loc = "(loaded from memory)";
                return loc + " v" + OSWVersion.Current;
            }
        }

        // ── internals ─────────────────────────────────────────────────────

        private static string MutexName(string job)
        {
            return @"Local\OSWTools." + job + "." + Process.GetCurrentProcess().Id;
        }

        // ★ 2026-12-31: the noticeboard for "who won" is a process environment
        // variable (was AppDomain data; see the header). It isn't atomic, so it
        // can't be the gate itself. The process id is in the name because child
        // processes inherit these variables. Nothing is saved in Windows: it's
        // gone when Streamer.bot closes.
        private static string NoticeName(string job)
        {
            return "OSWTools_ClaimedBy_" + job + "_" + Process.GetCurrentProcess().Id;
        }

        private static void Remember(string job)
        {
            try { Environment.SetEnvironmentVariable(NoticeName(job), ThisCopy); }
            catch { }
        }
    }
}
