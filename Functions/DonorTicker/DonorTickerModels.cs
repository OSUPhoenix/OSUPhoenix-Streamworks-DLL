// =============================================================================
// OSWTools — Functions/DonorTicker/DonorTickerModels.cs
//
// NEW FILE (2026-12-21, Donor Ticker 2.0 step A). What the Donor Ticker
// saves, in OSWData/Dono/:
//   settings.json  DonorTickerSettings   (private: the settings window's file)
//   donors.json    DonorTickerData       (names, totals, pictures)
//
// THREE TOTALS PER DONOR, ALWAYS KEPT
//   AllTime   everything they've given since the ticker was installed
//   Stream    this stream only (the shared stream tracker says which one)
//   Campaign  since you last pressed "Start a new campaign" (the old
//             "Clear donor list" did this; a charity drive, a month…)
//   The "Totals shown" setting picks which one the ticker scrolls. All three
//   are always counted and sent to the overlay, so a future layout can show
//   two at once ("$40 tonight · $310 all time") without anyone losing data.
//
// ONE CURRENCY FOR TOTALS
//   Totals are kept in ONE currency (data.Currency), so €10 + $10 is never
//   "$20". A donation in another currency is converted when it arrives,
//   using the DLL's daily rates. Each donor's last donation keeps its
//   original amount and currency, for the alert card.
// =============================================================================

using System;
using System.Collections.Generic;

namespace OSWTools.Functions.DonorTicker
{
    /// <summary>Which total the ticker scrolls.</summary>
    public static class DonorTotals
    {
        public const string AllTime  = "AllTime";
        public const string Stream   = "Stream";
        public const string Campaign = "Campaign";
        /// <summary>★ 2026-12-29: this stream AND all time ("$40 this stream · $310 all time").</summary>
        public const string Both     = "Both";

        public static string Normalise(string s)
        {
            if (string.Equals(s, Stream, StringComparison.OrdinalIgnoreCase)) return Stream;
            if (string.Equals(s, Both, StringComparison.OrdinalIgnoreCase)) return Both;
            if (string.Equals(s, Campaign, StringComparison.OrdinalIgnoreCase)) return Campaign;
            return AllTime;
        }
    }

    /// <summary>
    /// settings.json. The first block is behaviour. The second block is the
    /// OLD overlay's look, with the exact names Donor Ticker 1.x saved, so the
    /// 1.x settings global loads straight into this class. Step C (the new
    /// overlay on the Style Picker) retires the look block.
    /// </summary>
    public class DonorTickerSettings
    {
        public int SchemaVersion { get; set; } = 2;

        // ── Behaviour ───────────────────────────────────────────────────────
        /// <summary>Which total the ticker shows: AllTime, Stream, Campaign or Both (★ 2026-12-29).</summary>
        public string TotalsShown { get; set; } = DonorTotals.AllTime;
        /// <summary>ISO code. "" = automatic: the Achievement System's currency if it has one, else this PC's region.</summary>
        public string CurrencyCode { get; set; } = "";
        public int MaxDonors { get; set; } = 0;          // 0 = everyone
        public bool HideAnonymous { get; set; } = false;

        // ── Old overlay look (Donor Ticker 1.x names and defaults) ──────────
        // ★ 2026-12-29 (step C): no longer in the settings window. The look
        // lives in the style picker now. These are KEPT, unchanged, because
        // until a ticker's first Save in the picker the new overlay turns
        // them into a look (OSWTicker.fromSettings), so an existing setup
        // looks the same after updating. donation-ticker.html 1.x reads them too.
        public bool ShowAvatar { get; set; } = true;
        public string Orientation { get; set; } = "horizontal";
        public string StylePreset { get; set; } = "pill";
        public string HighlightColor { get; set; } = "#ff3b3b";
        public string AlertColor { get; set; } = "#ff9c00";
        public string BackgroundColor { get; set; } = "#000000";
        public string TextColor { get; set; } = "#ffffff";
        public int FontSizePx { get; set; } = 24;
        public int ScrollDurationSec { get; set; } = 20;
        public int AlertDurationMs { get; set; } = 4000;
        public string FontFamily { get; set; } = "Segoe UI";
        public bool FontIsGoogle { get; set; } = false;
        public bool ShowTotalAmount { get; set; } = true;
        public bool ShowStroke { get; set; } = false;
        public string StrokeColor { get; set; } = "#000000";
        public bool TextShadowEnabled { get; set; } = true;
        public string TextShadowColor { get; set; } = "#000000";
        public bool CardShadowEnabled { get; set; } = true;
        public string CardShadowColor { get; set; } = "#000000";
        public int StripOpacityPercent { get; set; } = 100;
        public int CardOpacityPercent { get; set; } = 100;

        /// <summary>A copy, so the settings window's Cancel changes nothing.</summary>
        public DonorTickerSettings Clone() => (DonorTickerSettings)MemberwiseClone();
    }

    /// <summary>One donor. Anonymous donations share one "Anonymous" donor, as in 1.x.</summary>
    public class DonorRecord
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = "";
        /// <summary>The service of their latest donation ("Ko-fi", "Tiltify"…).</summary>
        public string Service { get; set; } = "";
        public string ProfileImage { get; set; } = "";
        public bool IsAnonymous { get; set; }

        // Totals, in DonorTickerData.Currency.
        public decimal AllTime { get; set; }
        public decimal Campaign { get; set; }
        public decimal Stream { get; set; }
        /// <summary>Which stream Stream belongs to. A different key = 0 this stream.</summary>
        public string StreamKey { get; set; } = "";

        public int Donations { get; set; }
        public decimal LastAmount { get; set; }          // as given, before converting
        public string LastCurrency { get; set; } = "";
        public DateTime LastDonationUtc { get; set; }
    }

    /// <summary>donors.json.</summary>
    public class DonorTickerData
    {
        public int SchemaVersion { get; set; } = 2;
        /// <summary>The currency every total is in. Changing the setting converts them.</summary>
        public string Currency { get; set; } = "";
        public DateTime CampaignStartedUtc { get; set; } = DateTime.UtcNow;
        /// <summary>The stream the latest "this stream" money belongs to. Between streams the ticker keeps showing it.</summary>
        public string LastStreamKey { get; set; } = "";
        /// <summary>True once the 1.x globals were copied in (they're left in place as a backup).</summary>
        public bool MigratedFromGlobals { get; set; }
        public List<DonorRecord> Donors { get; set; } = new List<DonorRecord>();
    }

    /// <summary>The shape Donor Ticker 1.x saved in ODURDgoal_Ticker_DonorsJson.</summary>
    internal class LegacyDonorEntry
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; }
        public string ProfileImage { get; set; }
        public string Platform { get; set; }
    }
}
