// =============================================================================
// OSWTools — Functions/Achievements/Settings/AchievementSettingsWindow.cs
//
// ★ NEW (SAS Phase 3, 2026-12-15): opens the Achievement System's settings
// window and saves what the streamer changed. The script's ShowSettings()
// is now one call:
//
//     var result = AchievementSettingsWindow.Show(CPH, Lib, Settings, SAS_VERSION);
//     if (result.Saved) _settings = result.Settings;
//
// WHAT IT DOES, IN ORDER
//   1. Loads everything the window edits: achievements, redeems, a COPY of
//      the settings, the bot exclusion lists, the shared stream settings.
//   2. Opens the window on its own STA thread and waits for it to close
//      (Streamer.bot's action waits too, so CPH stays usable meanwhile).
//   3. If you pressed "Save & Close": writes every file, reloads the
//      achievement and redeem lists the engine uses, and saves the stream
//      settings. Cancel (closing the window) changes nothing.
//
// LEARNING NOTE — why the saving happens AFTER the window closes
//   The window's thread runs a WinForms message loop. Doing file work
//   there is how the stream popup deadlocked (see Data/SafeWriter.cs,
//   2026-12-15). So the window only COLLECTS the results; this method saves
//   them back on Streamer.bot's own thread once the window is gone.
//
// LEARNING NOTE — why a copy of the settings
//   The engine reads the live settings object on every event. Editing a
//   copy means nothing changes mid-stream until you press Save, and Cancel
//   really is "no changes".
// =============================================================================

using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Newtonsoft.Json;
using OSWTools.BotEliminator;
using OSWTools.Functions.StreamSession;
using OSWTools.Theme;
using OSWTools.Utilities;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Achievements
{
    /// <summary>What happened in the settings window.</summary>
    public sealed class AchievementSettingsResult
    {
        /// <summary>True when "Save & Close" was pressed and everything was written.</summary>
        public bool Saved { get; internal set; }
        /// <summary>The saved settings (the caller should start using this object).</summary>
        public SasSettings Settings { get; internal set; }
        /// <summary>How many achievements are loaded now.</summary>
        public int AchievementCount { get; internal set; }
    }

    public static class AchievementSettingsWindow
    {
        /// <summary>The Streamworks Style Picker's id for the achievement overlay.</summary>
        public const string StylePickerWidgetId = "Achievements";

        /// <summary>
        /// Opens the settings window and waits for it to close. Call from the
        /// script's ShowSettings (a Streamer.bot action thread).
        /// </summary>
        /// <param name="cph">The script's CPH.</param>
        /// <param name="lib">The script's OSWLib (logging + shared stream settings).</param>
        /// <param name="current">The settings in use now. Not changed: a copy is edited.</param>
        /// <param name="sasVersion">Shown in the window's title.</param>
        public static AchievementSettingsResult Show(IInlineInvokeProxy cph, OSWLib lib, SasSettings current, string sasVersion)
        {
            var result = new AchievementSettingsResult { Settings = current };

            // ── 1. Load ─────────────────────────────────────────────────────
            DpiHelper.EnsureDpiAware();
            AchievementStore.MigrateAllIfNeeded(cph);
            var achievements = AchievementStore.LoadAchievements();
            var redeems = AchievementStore.LoadRedeems();
            var settingsCopy = Copy(current ?? AchievementStore.LoadSettings(cph));
            var botElim = new BotEliminatorManager(cph);
            var exclusions = botElim.Load();
            var streamBefore = lib.GetStreamSessionConfig();

            var hooks = new AchievementSettingsForm.Hooks
            {
                SasVersion = sasVersion ?? "",
                Stream = streamBefore,
                // OBS: the window's "Create OBS Scene" button sends requests
                // through Streamer.bot's own OBS connection (connection 0).
                ObsSendRaw = (request, json) => cph.ObsSendRaw(request, json, 0),
                // The picker writes its config and opens the page in the
                // default browser; OpenPicker logs any problem itself.
                OpenStylePicker = () => OSWPanels.OpenPicker(cph, StylePickerWidgetId)
                    ? null
                    : "See the Streamer.bot log for the reason (lines starting with [OSW Panels]).",
                // ★ 2026-12-18: the same picker, opened on the Leaderboard tab.
                OpenLeaderboardPicker = () => OSWPanels.OpenPicker(cph, "Leaderboard")
                    ? null
                    : "See the Streamer.bot log for the reason (lines starting with [OSW Panels])."
            };

            // ── 2. Show ─────────────────────────────────────────────────────
            List<Achievement> outAch = null;
            List<RedeemOption> outRedeems = null;
            SasSettings outSettings = null;
            BotEliminatorData outExclusions = null;
            StreamSessionConfig outStream = null;
            bool ok = false;

            StaThread.Run(() =>
            {
                Application.EnableVisualStyles();
                try { Application.SetCompatibleTextRenderingDefault(false); }
                catch (InvalidOperationException) { /* already set by an earlier window this session */ }
                using (var form = new AchievementSettingsForm(achievements, redeems, settingsCopy, exclusions, hooks))
                {
                    form.StartPosition = FormStartPosition.CenterScreen;
                    if (form.ShowDialog() == DialogResult.OK)
                    {
                        // Only collect here. Saving happens below, off this thread.
                        outAch = form.ResultAchievements;
                        outRedeems = form.ResultRedeems;
                        outSettings = form.ResultSettings;
                        outExclusions = form.ResultExclusions;
                        outStream = form.ResultStream;
                        ok = true;
                    }
                }
            });

            if (!ok)
                return result;

            // ── 3. Save (back on Streamer.bot's thread) ─────────────────────
            AchievementStore.SaveAchievements(outAch);
            AchievementStore.SaveRedeems(outRedeems);
            AchievementStore.SaveSettings(outSettings);
            if (outExclusions != null)
                botElim.Save(outExclusions);
            AchievementManager.Initialize(outAch);
            RedeemManager.Initialize(outRedeems);

            // The stream settings are shared with the Watch Streak's window,
            // so only write (and log) them when they actually changed.
            if (outStream != null && (outStream.GraceMinutes != streamBefore.GraceMinutes
                                      || outStream.AskWhenStreamEnds != streamBefore.AskWhenStreamEnds))
                lib.SaveStreamSessionConfig(outStream);

            result.Saved = true;
            result.Settings = outSettings;
            result.AchievementCount = outAch?.Count ?? 0;
            return result;
        }

        // A deep copy through JSON: simple, and it copies every property,
        // including ones added later, without a hand-written list.
        private static SasSettings Copy(SasSettings s)
        {
            return JsonConvert.DeserializeObject<SasSettings>(JsonConvert.SerializeObject(s ?? new SasSettings()))
                   ?? new SasSettings();
        }
    }
}
