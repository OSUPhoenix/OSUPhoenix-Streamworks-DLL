// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Versioning/SbRestart.cs
//
//  Closes Streamer.bot politely, so the swap script can move files.
//
//  CHANGED (1.2.3): CLOSE ONLY, NO REOPEN
//    This used to close Streamer.bot AND have the swap script reopen it
//    (CloseAndRelaunch). In practice the reopen often got stuck and users
//    had to restart by hand anyway. So now it only closes Streamer.bot;
//    the popup tells the user to open it again. What we need — SB closed
//    so the locked DLL can be moved — still happens.
//    (The class keeps its old name so nothing else has to change.)
//
//  WHY CLOSING IS POSSIBLE:
//    Streamer.bot has no CPH method to exit. But our DLL is loaded INSIDE
//    Streamer.bot's own process, so we can reach its main window and ask
//    it to close — exactly like the user clicking the X. Streamer.bot then
//    runs its normal shutdown (saving everything).
//
//  WHAT WE NEVER DO:
//    Kill the process. If Streamer.bot asks "are you sure?" and the user
//    says no, or it hides in the tray instead of closing, we respect that
//    and tell the user to close it themselves.
//
//  WHY REFLECTION:
//    Streamer.bot's window is WPF. Referencing WPF directly would mean
//    three extra assembly references in the csproj (PresentationFramework,
//    PresentationCore, WindowsBase). Instead we find WPF's Application
//    class at run time from the assemblies Streamer.bot already loaded.
//    If anything isn't there, we fall back to Process.CloseMainWindow().
// ═══════════════════════════════════════════════════════════════════

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace OSWTools.Versioning
{
    public static class SbRestart
    {
        // Older builds dropped this file to ask the swap script to reopen
        // Streamer.bot. We no longer write it, but still delete any that
        // are left over, so an old request can never reopen SB by surprise.
        private const string RelaunchFlagName = "relaunch.flag";

        // CHANGED (1.2.3): internal again — the swap script deletes this
        // flag so an OLDER build's script can't reopen SB mid-cleanup.
        internal static string RelaunchFlagPath
        {
            get { return Path.Combine(DllInstaller.UpdaterFolder, RelaunchFlagName); }
        }

        // REMOVED (1.2.3): SbExePath — only the reopen step needed it.

        /// <summary>
        /// Removes a relaunch request left over from an older OSWTools build.
        /// Called at startup.
        /// </summary>
        internal static void ClearStaleRelaunchRequest()
        {
            try { if (File.Exists(RelaunchFlagPath)) File.Delete(RelaunchFlagPath); }
            catch { }
        }

        /// <summary>
        /// NEW (1.2.3, replaces CloseAndRelaunch): asks Streamer.bot to close
        /// and waits up to <paramref name="waitSeconds"/> for it to exit.
        ///
        /// If SB DOES exit, this method never returns — the process ends
        /// around us, which is the point. If it returns false, SB is still
        /// running (user cancelled, or it went to the tray); the caller tells
        /// the user to close it from the tray. The swap script keeps waiting
        /// either way, so the move happens whenever SB finally closes.
        ///
        /// Must be called from a background thread (never SB's UI thread),
        /// because it sleeps while waiting.
        /// </summary>
        public static bool RequestClose(int waitSeconds = 30)
        {
            if (!TryCloseWpfMainWindow())
            {
                // Not WPF, or reflection failed: fall back to the plain
                // Windows "close your main window" message.
                try { Process.GetCurrentProcess().CloseMainWindow(); }
                catch { }
            }

            // If SB is shutting down, this thread dies with the process
            // somewhere in this loop. Background threads don't block exit.
            // 30 s leaves time for SB's own "are you sure?" question, so our
            // "still open" message doesn't pop up on top of it too soon.
            for (int i = 0; i < waitSeconds * 2; i++)
                Thread.Sleep(500);

            return false;   // still here → SB didn't close
        }

        // ── WPF via reflection ────────────────────────────────────────────

        /// <summary>
        /// Equivalent to this WPF code, written without a compile-time
        /// reference to WPF:
        ///
        ///     var app = System.Windows.Application.Current;
        ///     app.Dispatcher.BeginInvoke(new Action(() => app.MainWindow.Close()));
        ///
        /// BeginInvoke matters: WPF windows may only be touched from the UI
        /// thread that created them. The Dispatcher queues our code to run
        /// on that thread.
        /// </summary>
        private static bool TryCloseWpfMainWindow()
        {
            try
            {
                // Only look at assemblies SB already loaded — don't load WPF ourselves.
                Assembly wpf = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => a.GetName().Name == "PresentationFramework");
                if (wpf == null) return false;

                Type appType = wpf.GetType("System.Windows.Application");
                object app   = appType == null ? null : appType.GetProperty("Current").GetValue(null);
                if (app == null) return false;

                object dispatcher = appType.GetProperty("Dispatcher").GetValue(app);
                if (dispatcher == null) return false;

                Action closeMain = () =>
                {
                    object win = appType.GetProperty("MainWindow").GetValue(app);
                    if (win != null)
                        win.GetType().GetMethod("Close", Type.EmptyTypes).Invoke(win, null);
                };

                // Dispatcher.BeginInvoke(Delegate method, params object[] args)
                MethodInfo beginInvoke = dispatcher.GetType().GetMethod(
                    "BeginInvoke", new[] { typeof(Delegate), typeof(object[]) });
                if (beginInvoke == null) return false;

                beginInvoke.Invoke(dispatcher, new object[] { closeMain, new object[0] });
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
