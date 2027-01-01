// =============================================================================
// OSWTools — Functions/Achievements/AchievementStore.cs          ★ NEW (SAS Phase 1)
//
// WHERE SAS KEEPS ITS FILES
//
//   {Streamer.bot}/OSWData/SAS/settings.json          SasSettings
//   {Streamer.bot}/OSWData/SAS/achievements.json      List<Achievement>
//   {Streamer.bot}/OSWData/SAS/redeems.json           List<RedeemOption>
//   {Streamer.bot}/OSWData/SAS/exclusive_owners.json  achievementId → ExclusiveClaim
//
// Same files, same names, same JSON as the script used. Each Migrate*
// method copies data out of the OLD Streamer.bot global variables (SAS v2
// kept everything in globals) the first time, and does nothing once the file
// exists.
//
// Moved from the script: LoadSettings / SaveSettings / MigrateFromGlobals,
// Load/Save/MigrateAchievements, Load/Save/MigrateRedeems, and the exclusive
// owner registry.
// =============================================================================

using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using OSWTools.Data;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Achievements
{
    public static class AchievementStore
    {
        public const string Tool = "SAS";

        private const string SettingsFile  = "settings";
        private const string ListFile      = "achievements";
        private const string RedeemsFile   = "redeems";
        private const string OwnersFile    = "exclusive_owners";

        // Old (SAS v2) global variables the migrations read from.
        private const string LegacyListGlobal    = "OSUP_SAS_Config";
        private const string LegacyRedeemsGlobal = "OSUP_SAS_Redeems_Config";
        private const string LegacyOwnersGlobal  = "OSUP_SAS_ExclusiveOwners";

        // ── Settings ─────────────────────────────────────────────────────────

        public static SasSettings LoadSettings(IInlineInvokeProxy cph)
        {
            MigrateSettingsIfNeeded(cph);
            return OSWData.LoadOrDefault(Tool, SettingsFile, new SasSettings());
        }

        public static void SaveSettings(SasSettings settings)
            => OSWData.Save(Tool, SettingsFile, settings ?? new SasSettings());

        /// <summary>First run on a v2 install: build settings.json from the old globals.</summary>
        public static void MigrateSettingsIfNeeded(IInlineInvokeProxy cph)
        {
            GlobalsMigration.MigrateIfMissing(Tool, SettingsFile, cph, r => new SasSettings
            {
                VisualMode        = r.GetString("OSUP_Visual_Mode", "Custom"),
                RunCustomVisual   = r.GetBool("OSUP_SAS_Visual_RunCustom"),
                ObsScene          = r.GetString("OSUP_SAS_OBS_Scene", "[Alert] Achievements"),
                ObsVideoSource    = r.GetString("OSUP_SAS_OBS_VideoSource", "[V] Achievement"),
                ObsBrowserSource  = r.GetString("OSUP_SAS_OBS_BrowserSource", "[B] ACH Profile Pic"),
                ObsTextName       = r.GetString("OSUP_SAS_OBS_TextName", "[T] ACH Name"),
                ObsTextPoints     = r.GetString("OSUP_SAS_OBS_TextPoints", "[T] ACH Points"),
                FileExclusive     = r.GetString("OSUP_SAS_File_Exclusive"),
                FileHype          = r.GetString("OSUP_SAS_File_Hype"),
                FileMultiplier    = r.GetString("OSUP_SAS_File_Multiplier"),
                FileStandard      = r.GetString("OSUP_SAS_File_Standard"),
                ScreenshotEnabled = r.GetBool("OSUP_SAS_Visual_ScreenshotEnabled"),
                ScreenshotFolder  = r.GetString("OSUP_SAS_Visual_ScreenshotPath"),
                DiscordEnabled    = r.GetBool("OSUP_SAS_Discord_Enable"),
                DiscordWebhook    = r.GetString("OSUP_SAS_Discord_Webhook"),
                UseNativePyramid  = r.GetBool("OSUP_SAS_UseNativePyramid"),
                OnlyOnePerMessage = r.GetBool("OSUP_SAS_OnlyOneAchievementPerMessage"),
                // Exclusion lists aren't migrated here: BotEliminator owns them.
                RedeemLogPath     = r.GetString("OSUP_RedeemLogPath"),
            });
        }

        // ── Achievement list ─────────────────────────────────────────────────

        public static List<Achievement> LoadAchievements()
            => OSWData.LoadOrDefault(Tool, ListFile, new List<Achievement>());

        public static void SaveAchievements(List<Achievement> list)
            => OSWData.Save(Tool, ListFile, list);

        public static void MigrateAchievementsIfNeeded(IInlineInvokeProxy cph)
            => GlobalsMigration.MigrateJsonGlobalIfMissing(Tool, ListFile, cph,
                   sourceGlobalKey: LegacyListGlobal, fallbackOnError: new List<Achievement>());

        // ── Redeemables ──────────────────────────────────────────────────────

        public static List<RedeemOption> LoadRedeems()
            => OSWData.LoadOrDefault(Tool, RedeemsFile, new List<RedeemOption>());

        public static void SaveRedeems(List<RedeemOption> list)
            => OSWData.Save(Tool, RedeemsFile, list);

        public static void MigrateRedeemsIfNeeded(IInlineInvokeProxy cph)
            => GlobalsMigration.MigrateJsonGlobalIfMissing(Tool, RedeemsFile, cph,
                   sourceGlobalKey: LegacyRedeemsGlobal, fallbackOnError: new List<RedeemOption>());

        /// <summary>Run all three one-time migrations (each is a no-op once its file exists).</summary>
        public static void MigrateAllIfNeeded(IInlineInvokeProxy cph)
        {
            MigrateSettingsIfNeeded(cph);
            MigrateAchievementsIfNeeded(cph);
            MigrateRedeemsIfNeeded(cph);
        }

        // ── Exclusive owners (first claimer of an exclusive achievement) ─────

        public static Dictionary<string, ExclusiveClaim> LoadExclusiveOwners(IInlineInvokeProxy cph)
        {
            if (OSWData.Exists(Tool, OwnersFile))
                return OSWData.LoadOrDefault(Tool, OwnersFile,
                    new Dictionary<string, ExclusiveClaim>(StringComparer.OrdinalIgnoreCase));

            // Not migrated yet: read the old global once and write the file.
            string json = cph.GetGlobalVar<string>(LegacyOwnersGlobal, true) ?? "{}";
            try
            {
                var owners = JsonConvert.DeserializeObject<Dictionary<string, ExclusiveClaim>>(json)
                             ?? new Dictionary<string, ExclusiveClaim>(StringComparer.OrdinalIgnoreCase);
                OSWData.Save(Tool, OwnersFile, owners);
                return owners;
            }
            catch
            {
                return new Dictionary<string, ExclusiveClaim>(StringComparer.OrdinalIgnoreCase);
            }
        }

        public static void SaveExclusiveOwners(Dictionary<string, ExclusiveClaim> owners)
            => OSWData.Save(Tool, OwnersFile, owners);

        /// <summary>Who owns an exclusive achievement, or null if nobody yet.</summary>
        public static ExclusiveClaim GetExclusiveOwner(IInlineInvokeProxy cph, string achievementId)
        {
            ExclusiveClaim claim;
            return LoadExclusiveOwners(cph).TryGetValue(achievementId ?? "", out claim) ? claim : null;
        }

        /// <summary>Forget every exclusive claim (used by the full reset).</summary>
        public static void ClearExclusiveOwners()
            => OSWData.Delete(Tool, OwnersFile);
    }
}
