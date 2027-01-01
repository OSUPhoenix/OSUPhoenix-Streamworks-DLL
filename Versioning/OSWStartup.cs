// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Versioning/OSWStartup.cs                        NEW FILE
//
//  The once-per-session startup work, callable from ANY entry point.
//
//  WHY THIS EXISTS:
//    The DLL-location check used to live inside the OSWLib constructor.
//    But some tools never create an OSWLib — OSW Panels, for example,
//    calls the static OSWPanels.Handle(CPH, args). For those, the check
//    never ran, so users with only those tools never got the move.
//
//    Now the work lives here, behind one method. OSWLib's constructor
//    calls it, and so does every static entry point:
//
//        OSWStartup.EnsureStarted(cph);
//
//  WHAT IT DOES (first call per Streamer.bot session only):
//    1. Makes sure the OSWData folder exists.
//    2. Checks where OSWTools.dll lives (DllInstaller.CheckLocation) and
//       schedules the move / reference fix if needed.
//    3. Shows the "Restart Needed" popup if a restart would finish it.
//  Every later call is a single bool check — effectively free.
//
//  CHANGED (1.2.3): "first call per session" now means per Streamer.bot
//  PROCESS, not per loaded copy of this DLL. The _started bool below only
//  covers one copy; when Streamer.bot had OSWTools.dll loaded several
//  times, every copy ran the check and showed its own popup (7 widgets =
//  up to 7 popups). ProcessOnce.TryClaim(Startup) lets exactly one copy
//  do the work. The others write one log line saying where they were
//  loaded from — useful when tracking down duplicate DLLs.
//
//  TIP FOR TOOL ACTIONS:
//    Streamer.bot calls a C# sub-action's  public void Init()  when it
//    compiles the code at startup, before any trigger fires. A tool that
//    adds
//        public void Init() { OSWTools.OSWStartup.EnsureStarted(CPH); }
//    gets the check (and popup) right at Streamer.bot launch.
// ═══════════════════════════════════════════════════════════════════

using System;
using Streamer.bot.Plugin.Interface;
using OSWTools.Versioning;

namespace OSWTools
{
    public static class OSWStartup
    {
        private static bool _started = false;
        private static readonly object _lock = new object();

        /// <summary>True once the startup work has run this session.</summary>
        public static bool HasStarted
        {
            get { return _started; }
        }

        /// <summary>
        /// Runs the once-per-session startup work the first time it's called.
        /// Thread-safe, never throws. Call it at the top of any entry point
        /// that doesn't create an OSWLib.
        /// </summary>
        public static void EnsureStarted(IInlineInvokeProxy cph)
        {
            // Fast path: one bool read, no lock.
            if (_started || cph == null) return;

            lock (_lock)
            {
                // Double-check: another thread may have finished while we waited.
                if (_started) return;

                // Set FIRST, so even if something below throws we never run
                // this twice or retry on every action.
                _started = true;

                try
                {
                    OSWTools.Data.FileManager.EnsureRootFolder();
                }
                catch (Exception ex)
                {
                    SafeLog(cph, true, "[OSWTools] Could not create the OSWData folder: " + ex.Message);
                }

                // NEW (1.2.3): only ONE copy of OSWTools.dll per Streamer.bot
                // process runs the location check and the popup.
                if (!ProcessOnce.TryClaim(ProcessOnce.Startup))
                {
                    LogSkippedCopy(cph);
                    return;
                }

                try
                {
                    // Read as a string: an unset global comes back null/empty,
                    // which we treat as "on". Only an explicit false turns it off.
                    string autoMove = cph.GetGlobalVar<string>("osw_AutoRelocateDll", true);
                    bool   enabled  = !string.Equals(autoMove, "false", StringComparison.OrdinalIgnoreCase);

                    RestartReason reason = DllInstaller.CheckLocation(
                        enabled,
                        msg => SafeLog(cph, false, msg),
                        msg => SafeLog(cph, true, msg),
                        (title, msg) =>
                        {
                            try   { cph.ShowToastNotification(title, msg); }
                            catch { SafeLog(cph, false, "[OSWTools] " + title + ": " + msg); }
                        });

                    if (reason != RestartReason.None)
                        SafeLog(cph, false, "[OSWTools] Showing popup: " + reason);

                    DllInstaller.ShowRestartPromptAsync(reason);
                }
                catch (Exception ex)
                {
                    SafeLog(cph, true, "[OSWTools] Startup check failed: " + ex.Message);
                }
            }
        }

        /// <summary>
        /// NEW (1.2.3): this copy lost the startup claim to another copy.
        /// Same file loaded twice → info. A DIFFERENT file → warning, because
        /// two different OSWTools.dll files in one session is exactly what
        /// causes "Could not load type ... from assembly 'OSWTools'" errors.
        ///
        /// ★ 2026-12-31 (false alarm fixed): it used to warn when it did NOT
        /// KNOW which file the winner came from ("... and another copy"), and it
        /// never knew. Now it only warns when it can name a second file. The
        /// normal case (each action has its own copy of the same file) is a
        /// debug line.
        /// </summary>
        private static void LogSkippedCopy(IInlineInvokeProxy cph)
        {
            string me     = ProcessOnce.ThisCopy;
            string winner = ProcessOnce.ClaimedBy(ProcessOnce.Startup);
            bool   known  = !string.IsNullOrEmpty(winner);
            bool   sameFile = known && PathPart(me).Equals(PathPart(winner), StringComparison.OrdinalIgnoreCase);

            if (!known || sameFile)
            {
                try { cph.LogDebug("[OSWTools] Startup check already done this session (" + (winner ?? "winner unknown") + ")."); }
                catch { }
            }
            else
                SafeLog(cph, true, "[OSWTools] Two different OSWTools.dll files are loaded: " + me
                                 + " and " + winner + ". Some OSW tools may fail until only "
                                 + DllInstaller.TargetDllPath + " is left. Close Streamer.bot to let "
                                 + "OSWTools tidy this up, or delete the extra copy by hand.");
        }

        /// <summary>"C:\x\OSWTools.dll v1.2.3" → "C:\x\OSWTools.dll"</summary>
        private static string PathPart(string copy)
        {
            int v = copy.LastIndexOf(" v", StringComparison.Ordinal);
            return v > 0 ? copy.Substring(0, v) : copy;
        }

        private static void SafeLog(IInlineInvokeProxy cph, bool warn, string msg)
        {
            try
            {
                if (warn) cph.LogWarn(msg);
                else      cph.LogInfo(msg);
            }
            catch { }
        }
    }
}
