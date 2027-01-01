// =============================================================================
// OSWTools — Functions/DonorTicker/DonorTickerStore.cs
//
// NEW FILE (2026-12-21). Loads and saves the Donor Ticker's two files in
// OSWData/Dono/, and moves Donor Ticker 1.x's data in on first run.
//
// MOVING IN FROM 1.x (once, automatically)
//   1.x kept everything in two persisted globals:
//     ODURDgoal_Ticker_Settings   → settings.json (same property names)
//     ODURDgoal_Ticker_DonorsJson → donors.json
//   Each 1.x donor becomes a record with AllTime = Campaign = their 1.x total
//   (1.x's "Clear donor list" made that list a campaign, so both fit), and
//   Stream = 0. 1.x totals were labelled with the donor's LAST currency, so
//   that is the currency we convert them from (USD if it had none, as 1.x
//   assumed). The globals are left alone as a backup.
//
// WHY THERE IS NO CACHE
//   Donations are rare (a few per stream), and two copies of the DLL can be
//   loaded at once (see the 2026-12-17 stream-tracker notes). Reading the
//   file fresh, inside a lock, every time is cheap and means both copies
//   always see the same totals.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using OSWTools.Data;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.DonorTicker
{
    public static class DonorTickerStore
    {
        /// <summary>OSWData folder. Matches the product code ("Dono") and OSWPanels.WidgetFolders.</summary>
        public const string Tool = "Dono";
        private const string SettingsFile = "settings";
        private const string DonorsFile = "donors";

        // Donor Ticker 1.x globals.
        public const string LegacySettingsVar = "ODURDgoal_Ticker_Settings";
        public const string LegacyDonorsVar = "ODURDgoal_Ticker_DonorsJson";

        /// <summary>Held while reading-changing-saving donors.json.</summary>
        internal static readonly object Gate = new object();

        // ── Settings ─────────────────────────────────────────────────────────

        public static DonorTickerSettings LoadSettings(IInlineInvokeProxy cph)
        {
            MigrateSettings(cph);
            var s = OSWData.LoadOrDefault(Tool, SettingsFile, new DonorTickerSettings()) ?? new DonorTickerSettings();
            s.TotalsShown = DonorTotals.Normalise(s.TotalsShown);
            s.CurrencyCode = (s.CurrencyCode ?? "").Trim().ToUpperInvariant();
            if (s.MaxDonors < 0) s.MaxDonors = 0;
            return s;
        }

        public static void SaveSettings(DonorTickerSettings s)
            => OSWData.Save(Tool, SettingsFile, s ?? new DonorTickerSettings());

        private static void MigrateSettings(IInlineInvokeProxy cph)
        {
            if (cph == null || OSWData.Exists(Tool, SettingsFile)) return;
            var s = new DonorTickerSettings();
            try
            {
                string json = cph.GetGlobalVar<string>(LegacySettingsVar, true);
                if (!string.IsNullOrWhiteSpace(json))
                {
                    // 1.x property names are the same as ours, so this fills
                    // the look block; the new behaviour settings keep defaults.
                    var old = JsonConvert.DeserializeObject<DonorTickerSettings>(json);
                    if (old != null) { s = old; s.SchemaVersion = 2; }
                    cph.LogInfo("[Donor Ticker] Moved 1.x settings into OSWData/Dono/settings.json.");
                }
            }
            catch (Exception ex)
            {
                cph.LogWarn("[Donor Ticker] Couldn't read the 1.x settings (" + ex.Message + "). Using defaults.");
            }
            SaveSettings(s);
        }

        // ── Donors ───────────────────────────────────────────────────────────

        /// <summary>Call inside lock (Gate) when you mean to save afterwards.</summary>
        public static DonorTickerData LoadData(IInlineInvokeProxy cph)
        {
            MigrateDonors(cph);
            var d = OSWData.LoadOrDefault(Tool, DonorsFile, new DonorTickerData()) ?? new DonorTickerData();
            if (d.Donors == null) d.Donors = new List<DonorRecord>();
            return d;
        }

        public static void SaveData(DonorTickerData d)
            => OSWData.Save(Tool, DonorsFile, d ?? new DonorTickerData());

        private static void MigrateDonors(IInlineInvokeProxy cph)
        {
            if (cph == null || OSWData.Exists(Tool, DonorsFile)) return;
            var data = new DonorTickerData { MigratedFromGlobals = true };
            try
            {
                string json = cph.GetGlobalVar<string>(LegacyDonorsVar, true);
                var old = string.IsNullOrWhiteSpace(json) ? null : JsonConvert.DeserializeObject<List<LegacyDonorEntry>>(json);
                if (old != null && old.Count > 0)
                {
                    foreach (var o in old.Where(x => x != null && !string.IsNullOrWhiteSpace(x.Name)))
                    {
                        bool anon = o.Name.Trim().Equals("Anonymous", StringComparison.OrdinalIgnoreCase);
                        data.Donors.Add(new DonorRecord
                        {
                            Id = string.IsNullOrWhiteSpace(o.Id) ? Guid.NewGuid().ToString() : o.Id,
                            Name = o.Name.Trim(),
                            IsAnonymous = anon,
                            Service = o.Platform ?? "",
                            ProfileImage = o.ProfileImage ?? "",
                            AllTime = Math.Max(0m, o.Amount),
                            Campaign = Math.Max(0m, o.Amount),
                            // What the 1.x total was labelled with; converted
                            // into the ticker's currency on first use.
                            LastCurrency = string.IsNullOrWhiteSpace(o.Currency) ? "USD" : o.Currency.Trim().ToUpperInvariant()
                        });
                    }
                    // Currency "" = "1.x totals, not converted yet" (see DonorTicker.EnsureCurrency).
                    data.Currency = "";
                    cph.LogInfo("[Donor Ticker] Moved " + data.Donors.Count + " donors from 1.x into OSWData/Dono/donors.json.");
                }
            }
            catch (Exception ex)
            {
                cph.LogWarn("[Donor Ticker] Couldn't read the 1.x donor list (" + ex.Message + "). Starting empty; the global is untouched.");
                data.Donors.Clear();
            }
            SaveData(data);
        }
    }
}
