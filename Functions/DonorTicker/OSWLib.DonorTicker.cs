// =============================================================================
// OSWTools — Functions/DonorTicker/OSWLib.DonorTicker.cs
//
// NEW FILE (2026-12-21, partial class OSWLib). The Donor Ticker's engine,
// moved out of the 1,354-line script (Donor Ticker 1.0.1). The script keeps
// one-line forwarders; everything below runs in the DLL.
//
// WHERE A DONATION COMES FROM
//   The ticker no longer reads donation triggers itself. The OSW Donation
//   action (Functions/Donations) reads each donation once and, when the
//   ticker is installed (OSUP_Dono_Installed), calls DonorTickerRecord(e).
//   The ticker's own "Record Donation" method forwards to that same action,
//   so a 1.x setup keeps working without rewiring.
//
// WHAT CHANGED FROM 1.x (search "★ 1.x fix" below)
//   • Totals in ONE currency: €10 + $10 is converted, not added as "$20".
//   • Tiltify, and every service, credited from the shared event reader
//     (1.x called Tiltify donations "DonorDrive").
//   • Three totals per donor (all time / this stream / this campaign); the
//     setting picks which one scrolls.
//   • Bot Eliminator applies (in the OSW Donation action, before us).
//   • A $0 "donation" isn't recorded.
//   • The old overlay's strip gets the field it actually reads, avatarUrl
//     (1.x sent only profileImage, so avatars never showed in the strip).
//     This fixes the unchanged 1.0 overlay too. (Its "Show amounts" checkbox
//     can't be fixed from here: the overlay copies only the config fields it
//     knows and then reads a different one. donation-ticker.html 1.1 fixes it.)
//   • Top donors go to the leaderboard hub: boards "donations",
//     "donations-stream" and "donations-campaign".
//
// ★ 2026-12-29 (STEP C: THE STYLE PICKER)
//   • New overlay osw-donor-ticker-overlay.html + component osw-ticker.js/.css
//     (Panels/). The look is the picker's now; the settings window keeps
//     behaviour only (OSW Panels Builder's Guide, "the one rule").
//   • "Both" totals: this stream AND all time on each donor.
//   • snapshot.json (OSWData/Dono/): the last settings and list, so a
//     reloaded overlay gets its donors straight back (OSWPanels getFile).
//   • Every message carries widget: "DonorTicker" (Builder's Guide rule).
//   • Leaderboards send the currency (board info) instead of finished text,
//     so scores count up and show the right symbol (the hub's "donations"
//     board defaults to USD).
//
// OVERLAY MESSAGES (unchanged event name, so donation-ticker.html 1.x works)
//   { event: "DonorTicker", command: "config" | "setDonations" | "donationCard" | "clear", ... }
// =============================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using OSWTools.Data;
using OSWTools.Functions.Achievements;
using OSWTools.Functions.Donations;
using OSWTools.Functions.DonorTicker;
using OSWTools.Functions.Events;
using OSWTools.Functions.StreamSession;

namespace OSWTools
{
    public partial class OSWLib
    {
        /// <summary>Product code (master product sheet) and integration-registry code.</summary>
        public const string DonorTickerModuleCode = "Dono";
        /// <summary>The overlay's event name. Same as 1.x.</summary>
        public const string DonorTickerEvent = "DonorTicker";

        public const string DonationBoardAllTime  = "donations";            // built into the leaderboard component
        public const string DonationBoardStream   = "donations-stream";
        public const string DonationBoardCampaign = "donations-campaign";

        private static bool _donorTickerStarted;
        private static readonly object _donorTickerStartGate = new object();

        // ═════════════════════════════════════════════════════════════════════
        //  STARTUP
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Marks the ticker installed (so the OSW Donation action records for
        /// it and the Style Picker lists it), adds the donation triggers, and
        /// moves 1.x data in. Once per session; the script calls it first.
        /// </summary>
        public void DonorTickerStart(string scriptVersion)
        {
            if (_donorTickerStarted) return;
            lock (_donorTickerStartGate)
            {
                if (_donorTickerStarted) return;
                _donorTickerStarted = true;
            }
            DeclareInstalled(DonorTickerModuleCode, scriptVersion ?? "");
            EnsureDonationTriggers();
            var s = DonorTickerStore.LoadSettings(_CPH);          // creates / migrates settings.json
            lock (DonorTickerStore.Gate) DonorTickerStore.LoadData(_CPH);   // creates / migrates donors.json
            string why;
            LogInfo("[Donor Ticker] Ready (v" + scriptVersion + "). Totals in " + DonorTickerCurrency(s, out why) + " (" + why + ").");
        }

        // ═════════════════════════════════════════════════════════════════════
        //  RECORDING (called by the OSW Donation action)
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>Adds one donation to the donor's totals, updates the overlay and the leaderboards.</summary>
        internal void DonorTickerRecord(OSWStreamEvent e)
        {
            var s = DonorTickerStore.LoadSettings(_CPH);
            string why;
            string home = DonorTickerCurrency(s, out why);
            string given = string.IsNullOrEmpty(e.Currency) ? home : e.Currency;   // no currency = already yours (as SAS does)
            decimal inHome = ToHome(e.Amount, given, home);
            string streamKey = DonorStreamKey();

            DonorRecord donor;
            DonorTickerData data;
            lock (DonorTickerStore.Gate)
            {
                data = DonorTickerStore.LoadData(_CPH);
                EnsureCurrency(data, home);

                bool anon = e.IsAnonymous || string.IsNullOrWhiteSpace(e.User);
                string name = anon ? OSWDonations.AnonymousName : e.User.Trim();
                donor = data.Donors.FirstOrDefault(d => anon ? d.IsAnonymous : (!d.IsAnonymous && string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)));
                if (donor == null)
                {
                    donor = new DonorRecord { Name = name, IsAnonymous = anon };
                    data.Donors.Add(donor);
                }
                else if (!anon)
                    donor.Name = name;   // keep their latest spelling ("ann" → "Ann")

                donor.AllTime += inHome;
                donor.Campaign += inHome;
                if (streamKey != null)
                {
                    if (donor.StreamKey != streamKey) { donor.Stream = 0m; donor.StreamKey = streamKey; }
                    donor.Stream += inHome;
                    data.LastStreamKey = streamKey;
                }
                donor.Donations++;
                donor.LastAmount = e.Amount;
                donor.LastCurrency = given;
                donor.LastDonationUtc = DateTime.UtcNow;
                if (!string.IsNullOrEmpty(e.Service)) donor.Service = e.Service;
                if (!anon)
                {
                    string pic = e.AvatarUrl;
                    if (string.IsNullOrWhiteSpace(pic))
                        try { pic = GetDonationProfilePicture(name); } catch { pic = ""; }
                    if (!string.IsNullOrWhiteSpace(pic)) donor.ProfileImage = pic;
                }
                DonorTickerStore.SaveData(data);
            }

            LogInfo("[Donor Ticker] " + donor.Name + " +" + OSWDonations.Show(inHome, home) +
                    (given != home ? " (" + OSWDonations.Show(e.Amount, given) + ")" : "") +
                    ": all time " + OSWDonations.Show(donor.AllTime, home) + ".");

            SendDonorList(s, data, home);
            SendDonationCard(s, data, home, donor, e.Amount, given, e.Message);
            PublishDonationBoards(data, home);
        }

        // ═════════════════════════════════════════════════════════════════════
        //  ACTIONS (the script's forwarders)
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>Sends the settings and the donor list to the overlay (1.x: SyncTickerFromGlobals).</summary>
        public bool DonorTickerSync()
        {
            var s = DonorTickerStore.LoadSettings(_CPH);
            string why;
            string home = DonorTickerCurrency(s, out why);
            DonorTickerData data;
            lock (DonorTickerStore.Gate)
            {
                data = DonorTickerStore.LoadData(_CPH);
                if (EnsureCurrency(data, home)) DonorTickerStore.SaveData(data);
            }
            SendDonorConfig(s, home);
            SendDonorList(s, data, home);
            PublishDonationBoards(data, home);
            return true;
        }

        /// <summary>
        /// Starts a new campaign: every donor's campaign total goes back to 0.
        /// All-time and this-stream totals are kept. (1.x: ClearDonorList,
        /// which wiped everything; that's now DonorTickerClearAll.)
        /// </summary>
        public bool DonorTickerNewCampaign()
        {
            DonorTickerData data;
            lock (DonorTickerStore.Gate)
            {
                data = DonorTickerStore.LoadData(_CPH);
                foreach (var d in data.Donors) d.Campaign = 0m;
                data.CampaignStartedUtc = DateTime.UtcNow;
                DonorTickerStore.SaveData(data);
            }
            LogInfo("[Donor Ticker] New campaign started: campaign totals reset (all-time totals kept).");
            return DonorTickerSync();
        }

        /// <summary>Forgets every donor and every total. The settings window asks first.</summary>
        public bool DonorTickerClearAll()
        {
            lock (DonorTickerStore.Gate)
            {
                var data = DonorTickerStore.LoadData(_CPH);
                data.Donors.Clear();
                data.CampaignStartedUtc = DateTime.UtcNow;
                data.LastStreamKey = "";
                DonorTickerStore.SaveData(data);
            }
            BroadcastDonor(new Dictionary<string, object> { ["command"] = "clear" });
            LogInfo("[Donor Ticker] All donors cleared.");
            return DonorTickerSync();
        }

        /// <summary>
        /// Shows a donation leaderboard through the leaderboard hub.
        /// which: "alltime", "stream", "campaign", or "" for the ticker's own setting.
        /// </summary>
        public bool ShowDonationLeaderboard(string which = "")
        {
            var s = DonorTickerStore.LoadSettings(_CPH);
            string scope = string.IsNullOrWhiteSpace(which) ? s.TotalsShown : ScopeFromWord(which);
            string why;
            string home = DonorTickerCurrency(s, out why);
            DonorTickerData data;
            lock (DonorTickerStore.Gate) data = DonorTickerStore.LoadData(_CPH);
            string board = BoardFor(scope);
            try
            {
                if (!OSWLeaderboards.PublishAndShow(_CPH, board, BoardEntries(data, home, scope), BoardInfo(scope, home)))
                    LogWarn("[Donor Ticker] The \"OSW Leaderboard - Show\" action is missing, so the board was saved but not shown.");
            }
            catch (Exception ex) { LogWarn("[Donor Ticker] Couldn't show the leaderboard: " + ex.Message); }
            return true;
        }

        /// <summary>Called by the stream tracker when a new stream opens: a "this stream" ticker starts empty.</summary>
        internal void DonorTickerStreamStarted()
        {
            var s = DonorTickerStore.LoadSettings(_CPH);
            string why;
            string home = DonorTickerCurrency(s, out why);
            DonorTickerData data;
            lock (DonorTickerStore.Gate) data = DonorTickerStore.LoadData(_CPH);
            if (s.TotalsShown == DonorTotals.Stream || s.TotalsShown == DonorTotals.Both) SendDonorList(s, data, home);
            PublishDonationBoards(data, home);
        }

        // ═════════════════════════════════════════════════════════════════════
        //  CURRENCY
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// The ticker's currency. Like the other OSW widgets, blank = automatic:
        ///   1. the ticker's own choice, if set;
        ///   2. else the Achievement System's currency, if it's installed and has one;
        ///   3. else this PC's region (Windows "Region" setting).
        /// </summary>
        public string DonorTickerCurrency(DonorTickerSettings s, out string source)
        {
            string own = (s?.CurrencyCode ?? "").Trim().ToUpperInvariant();
            if (own.Length == 3) { source = "chosen in the ticker's settings"; return own; }
            string sas = AchievementSystemCurrency();
            if (sas.Length == 3) { source = "same as the Achievement System"; return sas; }
            source = "this PC's region";
            string local = OSWCurrencies.LocalCode();
            return string.IsNullOrEmpty(local) ? "USD" : local.ToUpperInvariant();
        }

        /// <summary>The Achievement System's chosen currency, or "". Never creates SAS files.</summary>
        internal static string AchievementSystemCurrency()
        {
            try
            {
                if (!OSWData.Exists(AchievementStore.Tool, "settings")) return "";
                var sas = OSWData.LoadOrDefault<SasSettings>(AchievementStore.Tool, "settings", null);
                return (sas?.CurrencyCode ?? "").Trim().ToUpperInvariant();
            }
            catch { return ""; }
        }

        // An amount in another currency → the ticker's currency. If today's
        // rates can't be fetched it counts at face value and says so (the same
        // rule as the Achievement System's money achievements).
        private decimal ToHome(decimal amount, string from, string home)
        {
            if (amount <= 0 || string.IsNullOrEmpty(from) || from.Equals(home, StringComparison.OrdinalIgnoreCase))
                return Math.Max(0m, amount);
            var r = ConvertCurrency(amount, from, home);
            if (r != null && r.Success) return Math.Round(r.Data, 2, MidpointRounding.AwayFromZero);
            LogWarn("[Donor Ticker] Couldn't convert " + from + " to " + home + " (" + (r?.Error ?? "no rates") + "); counting " + amount + " at face value.");
            return amount;
        }

        /// <summary>
        /// Makes every total be in `home`. Returns true if anything changed.
        ///   • data.Currency "" = totals moved in from 1.x: each donor's total
        ///     is converted from the currency 1.x labelled it with.
        ///   • data.Currency differs = the setting was changed: convert all.
        /// </summary>
        private bool EnsureCurrency(DonorTickerData data, string home)
        {
            if (string.Equals(data.Currency, home, StringComparison.OrdinalIgnoreCase)) return false;
            bool fromLegacy = string.IsNullOrEmpty(data.Currency);
            foreach (var d in data.Donors)
            {
                string from = fromLegacy ? (string.IsNullOrEmpty(d.LastCurrency) ? home : d.LastCurrency) : data.Currency;
                if (from.Equals(home, StringComparison.OrdinalIgnoreCase)) continue;
                d.AllTime = ToHome(d.AllTime, from, home);
                d.Campaign = ToHome(d.Campaign, from, home);
                d.Stream = ToHome(d.Stream, from, home);
            }
            if (data.Donors.Count > 0)
                LogInfo(fromLegacy
                    ? "[Donor Ticker] 1.x totals converted into " + home + "."
                    : "[Donor Ticker] Totals converted from " + data.Currency + " to " + home + " (the currency setting changed).");
            data.Currency = home;
            return true;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  TOTALS
        // ═════════════════════════════════════════════════════════════════════

        // Same rule as the Achievement System's "this stream" board, so both
        // agree on what "this stream" means:
        //   stream open            → "stream:12"
        //   tracker in use, between streams → null (money still counts all-time
        //                                     and campaign; the ticker keeps
        //                                     showing the last stream)
        //   tracker never wired    → "run:<this Streamer.bot session>"
        private static string DonorStreamKey()
        {
            int n = OSWStreamSession.OpenStreamNumber();
            if (n > 0) return "stream:" + n;
            return OSWStreamSession.IsInUse ? null : "run:" + OSWStreamSession.CurrentRunId;
        }

        private static decimal TotalFor(DonorRecord d, string scope, string streamKey)
        {
            switch (scope)
            {
                case DonorTotals.Stream:   return !string.IsNullOrEmpty(streamKey) && d.StreamKey == streamKey ? d.Stream : 0m;
                case DonorTotals.Campaign: return d.Campaign;
                // ★ 2026-12-29: Both lists everyone with an all-time total
                // (and sorts by this stream first, see Ranked).
                default:                   return d.AllTime;
            }
        }

        // The stream "this stream" totals mean right now: the open one, or
        // between streams the last one (so the ticker doesn't go blank the
        // moment the stream ends).
        private static string ShownStreamKey(DonorTickerData data)
            => DonorStreamKey() ?? data.LastStreamKey ?? "";

        private static List<DonorRecord> Ranked(DonorTickerData data, string scope, bool hideAnonymous, int max)
        {
            string key = ShownStreamKey(data);
            var list = data.Donors
                .Where(d => TotalFor(d, scope, key) > 0m && !(hideAnonymous && d.IsAnonymous))
                // ★ 2026-12-29: Both = tonight's donors first, then everyone by all time.
                .OrderByDescending(d => TotalFor(d, scope == DonorTotals.Both ? DonorTotals.Stream : scope, key))
                .ThenByDescending(d => scope == DonorTotals.Both ? d.AllTime : 0m)
                .ThenBy(d => d.LastDonationUtc)
                .ToList();
            return max > 0 && list.Count > max ? list.GetRange(0, max) : list;
        }

        private static string ScopeFromWord(string w)
        {
            string s = (w ?? "").Trim().ToLowerInvariant();
            if (s.StartsWith("stream") || s == "today" || s == "tonight") return DonorTotals.Stream;
            if (s.StartsWith("camp")) return DonorTotals.Campaign;
            return DonorTotals.AllTime;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  OVERLAY MESSAGES
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>The widget id the style picker and the overlay use (Builder's Guide step 1).</summary>
        public const string DonorTickerWidgetId = "DonorTicker";

        private void BroadcastDonor(Dictionary<string, object> payload)
        {
            payload["event"] = DonorTickerEvent;
            payload["widget"] = DonorTickerWidgetId;     // ★ 2026-12-29: every overlay sees every broadcast
            try { _CPH.WebsocketBroadcastJson(JsonConvert.SerializeObject(payload, Formatting.None)); }
            catch (Exception ex) { LogWarn("[Donor Ticker] Couldn't send to the overlay: " + ex.Message); }
        }

        // ★ 2026-12-29: OSWData/Dono/snapshot.json = { config, list }, the last
        // of each message. A reloaded overlay asks for it (OSWPanels "getFile",
        // and "snapshot" is already a shareable name), so it comes back with the
        // same donors at once. Only what's on screen anyway: names, amounts,
        // pictures, look settings. Never settings.json, which is private.
        private static readonly object _snapshotGate = new object();
        private void SaveSnapshot(string part, Dictionary<string, object> payload)
        {
            try
            {
                lock (_snapshotGate)
                {
                    var snap = OSWData.LoadOrDefault(DonorTickerStore.Tool, "snapshot", new Dictionary<string, object>())
                               ?? new Dictionary<string, object>();
                    snap[part] = payload;
                    snap["savedUtc"] = DateTime.UtcNow.ToString("o");
                    OSWData.Save(DonorTickerStore.Tool, "snapshot", snap);
                }
            }
            catch (Exception ex) { LogWarn("[Donor Ticker] Couldn't save snapshot.json: " + ex.Message); }
        }

        private static string Symbol(string code)
        {
            var info = OSWCurrencies.Get(code);
            return info != null && !string.IsNullOrEmpty(info.Symbol) ? info.Symbol : (code ?? "");
        }

        private static double Num(decimal d) => (double)d;   // JSON numbers for the overlay

        private void SendDonorConfig(DonorTickerSettings s, string home)
        {
            double strip = Math.Max(0, Math.Min(100, s.StripOpacityPercent)) / 100.0;
            double card = Math.Max(0, Math.Min(100, s.CardOpacityPercent)) / 100.0;
            var config = new Dictionary<string, object>
            {
                ["command"] = "config",
                ["showAvatar"] = s.ShowAvatar,
                ["orientation"] = s.Orientation,
                ["stylePreset"] = s.StylePreset,
                ["highlightColor"] = s.HighlightColor,
                ["alertColor"] = s.AlertColor,
                ["backgroundColor"] = s.BackgroundColor,
                ["textColor"] = s.TextColor,
                ["fontSizePx"] = s.FontSizePx,
                ["scrollDurationSec"] = s.ScrollDurationSec,
                ["alertDurationMs"] = s.AlertDurationMs,
                ["fontFamily"] = s.FontFamily,
                ["fontIsGoogle"] = s.FontIsGoogle,
                ["showTotalAmount"] = s.ShowTotalAmount,
                ["hideAnonymous"] = s.HideAnonymous,
                ["showStroke"] = s.ShowStroke,
                ["strokeColor"] = s.StrokeColor,
                ["textShadowEnabled"] = s.TextShadowEnabled,
                ["textShadowColor"] = s.TextShadowColor,
                ["cardShadowEnabled"] = s.CardShadowEnabled,
                ["cardShadowColor"] = s.CardShadowColor,
                ["stripOpacity"] = strip,
                ["cardOpacity"] = card,
                // new in 2.0 (the old overlay ignores these)
                ["totalsShown"] = s.TotalsShown,
                ["currency"] = home,
                ["currencySymbol"] = Symbol(home)
            };
            BroadcastDonor(config);
            SaveSnapshot("config", config);
        }

        private Dictionary<string, object> DonorItem(DonorRecord d, string scope, string home, string streamKey)
        {
            decimal shown = TotalFor(d, scope, streamKey);
            decimal stream = TotalFor(d, DonorTotals.Stream, streamKey);
            return new Dictionary<string, object>
            {
                ["id"] = d.Id,
                ["name"] = d.Name,
                ["isAnonymous"] = d.IsAnonymous,
                ["totalAmount"] = Num(shown),
                ["totalAmountDisplay"] = OSWDonations.Show(shown, home),
                ["currency"] = home,
                ["currencySymbol"] = Symbol(home),
                ["profileImage"] = d.ProfileImage ?? "",
                ["avatarUrl"] = d.ProfileImage ?? "",        // ★ 1.x fix: the old overlay's strip reads avatarUrl
                ["platform"] = d.Service ?? "",
                ["donations"] = d.Donations,
                // All three totals, always (for a layout that shows two at once).
                ["allTimeAmount"] = Num(d.AllTime),
                ["allTimeDisplay"] = OSWDonations.Show(d.AllTime, home),
                ["streamAmount"] = Num(stream),
                ["streamDisplay"] = OSWDonations.Show(stream, home),
                ["campaignAmount"] = Num(d.Campaign),
                ["campaignDisplay"] = OSWDonations.Show(d.Campaign, home)
            };
        }

        private void SendDonorList(DonorTickerSettings s, DonorTickerData data, string home)
        {
            string key = ShownStreamKey(data);
            var items = Ranked(data, s.TotalsShown, s.HideAnonymous, s.MaxDonors)
                .Select(d => DonorItem(d, s.TotalsShown, home, key))
                .ToList();
            var list = new Dictionary<string, object>
            {
                ["command"] = "setDonations",
                ["totalsShown"] = s.TotalsShown,
                ["donations"] = items
            };
            BroadcastDonor(list);
            SaveSnapshot("list", list);
        }

        private void SendDonationCard(DonorTickerSettings s, DonorTickerData data, string home, DonorRecord d,
                                      decimal amount, string currency, string message)
        {
            if (s.HideAnonymous && d.IsAnonymous) return;
            var p = DonorItem(d, s.TotalsShown, home, ShownStreamKey(data));
            p["command"] = "donationCard";
            p["amount"] = Num(amount);                                  // THIS donation, as given
            p["currency"] = currency;
            p["currencySymbol"] = Symbol(currency);
            p["amountDisplay"] = OSWDonations.Show(amount, currency);
            p["totalAmountDisplay"] = OSWDonations.Show(TotalFor(d, s.TotalsShown, ShownStreamKey(data)), home);   // ★ 1.x fix: in the ticker's currency
            p["message"] = message ?? "";
            BroadcastDonor(p);
        }

        // ═════════════════════════════════════════════════════════════════════
        //  LEADERBOARDS
        // ═════════════════════════════════════════════════════════════════════

        private static string BoardFor(string scope)
            => scope == DonorTotals.Stream ? DonationBoardStream   // Both → the all-time board
             : scope == DonorTotals.Campaign ? DonationBoardCampaign
             : DonationBoardAllTime;

        private static LeaderboardInfo BoardInfo(string scope, string home)
        {
            switch (scope)
            {
                case DonorTotals.Stream:   return new LeaderboardInfo { Title = "Top Donors", Subtitle = "This stream", Currency = home, Icon = "heart" };
                case DonorTotals.Campaign: return new LeaderboardInfo { Title = "Top Donors", Subtitle = "This campaign", Currency = home, Icon = "heart" };
                default:                   return new LeaderboardInfo { Title = "Top Donors", Subtitle = "All time", Currency = home, Icon = "heart" };
            }
        }

        private List<LeaderboardEntry> BoardEntries(DonorTickerData data, string home, string scope)
        {
            string key = ShownStreamKey(data);
            // Anonymous isn't a person to rank. The hub keeps the top 50.
            return Ranked(data, scope, hideAnonymous: true, max: 0)
                .Select(d =>
                {
                    decimal v = TotalFor(d, scope, key);
                    // A donor has no streaming platform; the ID is the ticker's own.
                    return new LeaderboardEntry("", d.Id, d.Name, Num(v))
                    {
                        // ★ 2026-12-29: no ValueText. The board's Currency formats the
                        // number, so it counts up as it lands, in the right currency.
                        Avatar = d.ProfileImage ?? "",
                        Detail = d.Donations == 1 ? "1 donation" : d.Donations + " donations"
                    };
                })
                .ToList();
        }

        private void PublishDonationBoards(DonorTickerData data, string home)
        {
            try
            {
                OSWLeaderboards.Publish(_CPH, DonationBoardAllTime,  BoardEntries(data, home, DonorTotals.AllTime),  BoardInfo(DonorTotals.AllTime, home));
                OSWLeaderboards.Publish(_CPH, DonationBoardStream,   BoardEntries(data, home, DonorTotals.Stream),   BoardInfo(DonorTotals.Stream, home));
                OSWLeaderboards.Publish(_CPH, DonationBoardCampaign, BoardEntries(data, home, DonorTotals.Campaign), BoardInfo(DonorTotals.Campaign, home));
            }
            catch (Exception ex)
            {
                LogWarn("[Donor Ticker] Couldn't update the donation leaderboards: " + ex.Message);
            }
        }
    }
}
