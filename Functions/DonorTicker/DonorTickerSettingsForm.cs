// =============================================================================
// OSWTools — Functions/DonorTicker/DonorTickerSettingsForm.cs
//
// NEW FILE (2026-12-21). The Donor Ticker settings window, moved out of the
// script.
//
// ★ 2026-12-29 (STEP C) — WHAT CHANGED
//   • The look is gone from this window: colors, fonts, shadows, opacity,
//     orientation, card style, font size, scroll speed, card time. All of it
//     is in the Style Picker now, so every Streamworks widget is styled the
//     same way (Gene: "Overlay look in the current UI should all be moved to
//     the style picker for uniform appearance"). One big "Edit Panel Look"
//     button opens the picker on the Donor Ticker tab.
//   • The old look values stay in settings.json, untouched. Until the first
//     Save in the picker, the overlay turns them into a look, so nothing
//     changes on stream after updating.
//   • Totals shown has a 4th choice: "This stream + all time".
//   • The Streamworks header (OSWHeader), like the SAS, Tiltify and BUE
//     windows, with the shared dark theme (OSWTheme).
//
// WHAT'S LEFT HERE = BEHAVIOUR (the Builder's Guide's "one rule": a setting
// that changes WHAT is shown lives here; HOW it looks lives in the picker)
//   • Totals shown, Currency, Max donors, Hide anonymous
//   • Tiltify setup…, Start a new campaign, Clear everything…
//
// LEARNING NOTE: no "local functions" here (the 1.x form declared
// AddLabelControl inside its constructor). Private methods do the same job
// and are easier to find, test and reuse.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using OSWTools.Functions.DonorTicker;
using OSWTools.Theme;
using OSWTools.Utilities;

namespace OSWTools
{
    public partial class OSWLib
    {
        /// <summary>
        /// Opens the Donor Ticker settings window and waits for it to close.
        /// Save sends the new settings to the overlay straight away.
        /// </summary>
        public bool DonorTickerOpenSettings()
        {
            DpiHelper.EnsureDpiAware();
            var current = DonorTickerStore.LoadSettings(_CPH);
            string why;
            DonorTickerCurrency(current, out why);
            string sas = AchievementSystemCurrency();
            DateTime campaign;
            lock (DonorTickerStore.Gate) campaign = DonorTickerStore.LoadData(_CPH).CampaignStartedUtc;

            var hooks = new DonorTickerFormHooks
            {
                AutoCurrencyText = sas.Length == 3
                    ? "Automatic (Achievement System: " + sas + ")"
                    : "Automatic (this PC's region: " + OSWCurrencies.LocalCode() + ")",
                CampaignStartedLocal = campaign.ToLocalTime(),
                NewCampaign = () => DonorTickerNewCampaign(),
                ClearAll = () => DonorTickerClearAll(),
                OpenTiltify = OpenTiltifyWindowNoWait,
                // ★ 2026-12-29: the picker, opened on the Donor Ticker tab.
                // OpenPicker writes picker-config.js and opens the page in the
                // default browser; it logs its own reason when it can't.
                OpenStylePicker = () => OSWPanels.OpenPicker(_CPH, DonorTickerWidgetId)
                    ? null
                    : "See the Streamer.bot log for the reason (lines starting with [OSW Panels])."
            };

            DonorTickerSettings saved = null;
            StaThread.Run(() =>
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var f = new DonorTickerSettingsForm(current.Clone(), hooks))
                {
                    if (f.ShowDialog() == DialogResult.OK) saved = f.Result;
                }
            });

            if (saved == null) return false;
            DonorTickerStore.SaveSettings(saved);
            LogInfo("[Donor Ticker] Settings saved. Showing " + saved.TotalsShown + " totals.");
            DonorTickerSync();   // converts totals if the currency changed, then updates the overlay
            return true;
        }

        // Tiltify's own window, on its own thread, WITHOUT waiting for it:
        // TiltifyOpenSettings() waits (Join), which would freeze this window
        // until Tiltify's closed.
        private void OpenTiltifyWindowNoWait()
        {
            var t = new Thread(() =>
            {
                try
                {
                    Application.EnableVisualStyles();
                    Application.Run(new TiltifySettingsForm());
                }
                catch (Exception ex) { LogWarn("[Donor Ticker] Couldn't open Tiltify setup: " + ex.Message); }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }
    }
}

namespace OSWTools.Functions.DonorTicker
{
    /// <summary>What the window can ask the DLL to do while it's open.</summary>
    internal sealed class DonorTickerFormHooks
    {
        public string AutoCurrencyText = "Automatic";
        public DateTime CampaignStartedLocal = DateTime.Now;
        public Func<bool> NewCampaign;
        public Func<bool> ClearAll;
        public Action OpenTiltify;
        /// <summary>★ 2026-12-29: opens the Style Picker. Returns null, or why it didn't open.</summary>
        public Func<string> OpenStylePicker;
    }

    internal sealed class DonorTickerSettingsForm : Form
    {
        /// <summary>The edited settings; set only when OK is pressed.</summary>
        public DonorTickerSettings Result { get; private set; }

        private readonly DonorTickerSettings _s;
        private readonly DonorTickerFormHooks _hooks;

        // Donations
        private ComboBox cboTotals, cboCurrency;
        private NumericUpDown numMaxDonors;
        private CheckBox cbHideAnonymous;
        private Label lblCampaign;

        private Panel _scrollHost;
        private int _y = 10;
        private const int LabelX = 14, ControlX = 220, Spacing = 30, RowWidth = 520;

        // Same list as the Achievement System's currency setting.
        private static readonly string[] CommonCurrencies =
        {
            "USD", "EUR", "GBP", "CAD", "AUD", "NZD", "JPY", "KRW", "CNY", "HKD", "TWD", "SGD",
            "INR", "PHP", "IDR", "MYR", "THB", "BRL", "MXN", "ARS", "CLP", "COP", "PEN",
            "CHF", "SEK", "NOK", "DKK", "PLN", "CZK", "HUF", "RON", "TRY", "ZAR", "ILS", "AED", "SAR"
        };

        private sealed class Choice
        {
            public string Value, Text;
            public override string ToString() => Text;
        }

        public DonorTickerSettingsForm(DonorTickerSettings s, DonorTickerFormHooks hooks)
        {
            _s = s ?? new DonorTickerSettings();
            _hooks = hooks ?? new DonorTickerFormHooks();

            Text = "Donor Ticker Settings";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            ClientSize = new Size(580, 640);
            MinimumSize = new Size(520, 420);
            DoubleBuffered = true;
            BackColor = OSWTheme.CBg;
            ForeColor = OSWTheme.CTxt;
            Font = OSWTheme.Fn;

            // Docking order: the Fill panel FIRST, then the edges. WinForms lays
            // docked controls out from the last added to the first, so the
            // header and the buttons claim their strips and the Fill panel
            // gets what's left (OSWHeader.cs says the same).
            _scrollHost = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = OSWTheme.CBg };
            _scrollHost.Paint += OSWTheme.PaintWatermark;
            Controls.Add(_scrollHost);
            Controls.Add(BuildButtons());
            Controls.Add(new OSWHeader("Donor Ticker", 64));   // [HEADER] style picker look (Theme/OSWHeader.cs)

            BuildLookSection();
            BuildDonationsSection();
            BuildHelpSection();
        }

        // ── Layout helpers ──────────────────────────────────────────────────

        private void AddRow(string text, Control ctl)
        {
            _scrollHost.Controls.Add(new Label { Text = text, Left = LabelX, Top = _y + 4, AutoSize = true, ForeColor = OSWTheme.CTxt, BackColor = Color.Transparent });
            ctl.Left = ControlX;
            ctl.Top = _y;
            _scrollHost.Controls.Add(ctl);
            _y += Spacing;
        }

        private void AddSection(string text)
        {
            _y += 6;
            _scrollHost.Controls.Add(new Label
            {
                Text = text.ToUpperInvariant(), Left = LabelX, Top = _y, AutoSize = true,
                UseMnemonic = false,
                Font = OSWTheme.FnSec, ForeColor = OSWTheme.CAcc, BackColor = Color.Transparent
            });
            _y += 22;
            // A thin line under the title, like the other Streamworks windows.
            _scrollHost.Controls.Add(new Panel { Left = LabelX, Top = _y, Width = RowWidth, Height = 1, BackColor = OSWTheme.CDiv });
            _y += 10;
        }

        private void AddHint(string text)
        {
            var l = new Label
            {
                Text = text, Left = LabelX, Top = _y, Width = RowWidth, AutoSize = false,
                ForeColor = OSWTheme.CDim, Font = OSWTheme.FnH, BackColor = Color.Transparent
            };
            // Height from the text, so long hints wrap instead of being cut off.
            l.Height = TextRenderer.MeasureText(text, l.Font, new Size(l.Width, 0), TextFormatFlags.WordBreak).Height + 4;
            _scrollHost.Controls.Add(l);
            _y += l.Height + 6;
        }

        private CheckBox Check(string text, bool value)
            => new CheckBox { Text = text, AutoSize = true, ForeColor = OSWTheme.CTxt, BackColor = Color.Transparent, Checked = value };

        private static NumericUpDown Number(int min, int max, int value, int step = 1)
        {
            var n = new NumericUpDown { Width = 80, Minimum = min, Maximum = max, Increment = step, BackColor = OSWTheme.CIn, ForeColor = OSWTheme.CTxt };
            n.Value = Math.Max(min, Math.Min(max, value));
            return n;
        }

        private static ComboBox Combo(int width)
            => new ComboBox { Width = width, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = OSWTheme.CIn, ForeColor = OSWTheme.CTxt, FlatStyle = FlatStyle.Flat };

        private static Button FlatButton(string text, int width, int height, Color back, EventHandler click)
        {
            var b = new Button { Text = text, Width = width, Height = height, ForeColor = Color.White, BackColor = back, FlatStyle = FlatStyle.Flat, UseMnemonic = false };
            b.FlatAppearance.BorderColor = OSWTheme.CDivLight;
            if (click != null) b.Click += click;
            return b;
        }

        // ── LOOK (★ 2026-12-29: one button, the rest is in the picker) ─────

        private void BuildLookSection()
        {
            AddSection("Look");
            var btn = FlatButton("Edit Panel Look  (Style Picker)", RowWidth, 40, OSWTheme.CAcc, OnOpenPicker);
            btn.Font = OSWTheme.FnCrd;
            btn.FlatAppearance.BorderColor = OSWTheme.CAccHov;
            btn.FlatAppearance.MouseOverBackColor = OSWTheme.CAccHov;
            btn.FlatAppearance.MouseDownBackColor = OSWTheme.CAccPrs;
            btn.Left = LabelX; btn.Top = _y;
            _scrollHost.Controls.Add(btn);
            _y += 48;
            AddHint("Style, colors, size, scroll speed, where the ticker sits, the picture for donors without one, " +
                    "and the donation alert under the ticker are all set in the Style Picker, like every Streamworks widget. " +
                    "Add osw-donor-ticker-overlay.html to OBS first: it introduces itself to the picker the first time it connects.");
        }

        private void OnOpenPicker(object sender, EventArgs e)
        {
            if (_hooks.OpenStylePicker == null)
            {
                MessageBox.Show(this, "The Style Picker can't be opened from here.", "Style Picker", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string problem;
            try { problem = _hooks.OpenStylePicker(); }
            catch (Exception ex) { problem = ex.Message; }
            if (!string.IsNullOrEmpty(problem))
                MessageBox.Show(this, "The Style Picker didn't open.\n\n" + problem, "Style Picker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // ── DONATIONS ───────────────────────────────────────────────────────

        private void BuildDonationsSection()
        {
            AddSection("Donations");

            cboTotals = Combo(240);
            cboTotals.Items.Add(new Choice { Value = DonorTotals.AllTime, Text = "All time" });
            cboTotals.Items.Add(new Choice { Value = DonorTotals.Stream, Text = "This stream" });
            cboTotals.Items.Add(new Choice { Value = DonorTotals.Both, Text = "This stream + all time" });   // ★ 2026-12-29
            cboTotals.Items.Add(new Choice { Value = DonorTotals.Campaign, Text = "This campaign" });
            Select(cboTotals, DonorTotals.Normalise(_s.TotalsShown));
            AddRow("Totals shown:", cboTotals);

            cboCurrency = Combo(300);
            cboCurrency.Items.Add(new Choice { Value = "", Text = _hooks.AutoCurrencyText });
            foreach (var code in CommonCurrencies.OrderBy(c => c, StringComparer.Ordinal))
                cboCurrency.Items.Add(new Choice { Value = code, Text = code + "  —  " + CurrencyName(code) });
            string want = (_s.CurrencyCode ?? "").Trim().ToUpperInvariant();
            if (want.Length > 0 && !CommonCurrencies.Contains(want))
                cboCurrency.Items.Add(new Choice { Value = want, Text = want });   // typed into settings.json by hand: keep it
            Select(cboCurrency, want);
            AddRow("Currency:", cboCurrency);

            numMaxDonors = Number(0, 999, _s.MaxDonors);
            AddRow("Max donors (0 = all):", numMaxDonors);

            cbHideAnonymous = Check("Hide anonymous donors", _s.HideAnonymous);
            AddRow("Anonymous donors:", cbHideAnonymous);

            AddHint("Every donor's all-time, this-stream and this-campaign totals are always counted; this picks what the ticker shows. " +
                    "\"This stream + all time\" lists tonight's donors first, each with both amounts, then everyone else. " +
                    "Donations in another currency are converted with today's rates. Changing the currency converts the saved totals.");

            var row = new FlowLayoutPanel { Left = LabelX, Top = _y, Width = RowWidth, Height = 34, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent };
            row.Controls.Add(FlatButton("Tiltify setup…", 130, 28, OSWTheme.CPnl, (o, e) => _hooks.OpenTiltify?.Invoke()));
            row.Controls.Add(FlatButton("Start a new campaign", 170, 28, OSWTheme.CPnl, OnNewCampaign));
            row.Controls.Add(FlatButton("Clear everything…", 150, 28, OSWTheme.CPnl, OnClearAll));
            _scrollHost.Controls.Add(row);
            _y += 38;

            lblCampaign = new Label { Left = LabelX, Top = _y, AutoSize = true, ForeColor = OSWTheme.CDim, BackColor = Color.Transparent };
            ShowCampaign(_hooks.CampaignStartedLocal);
            _scrollHost.Controls.Add(lblCampaign);
            _y += 26;
        }

        private void ShowCampaign(DateTime local)
            => lblCampaign.Text = "This campaign started " + local.ToString("d MMM yyyy, HH:mm", CultureInfo.CurrentCulture) + ".";

        private void OnNewCampaign(object sender, EventArgs e)
        {
            if (MessageBox.Show(this, "Start a new campaign?\n\nEvery donor's campaign total goes back to 0. All-time totals are kept.",
                    "Donor Ticker", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            if (_hooks.NewCampaign != null && _hooks.NewCampaign()) ShowCampaign(DateTime.Now);
        }

        private void OnClearAll(object sender, EventArgs e)
        {
            if (MessageBox.Show(this, "Clear EVERYTHING?\n\nEvery donor and every total (all time, stream and campaign) is deleted. This can't be undone.",
                    "Donor Ticker", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            if (_hooks.ClearAll != null && _hooks.ClearAll()) ShowCampaign(DateTime.Now);
        }

        private static void Select(ComboBox box, string value)
        {
            for (int i = 0; i < box.Items.Count; i++)
                if (((Choice)box.Items[i]).Value == value) { box.SelectedIndex = i; return; }
            if (box.Items.Count > 0) box.SelectedIndex = 0;
        }

        private static string Selected(ComboBox box, string fallback)
            => (box.SelectedItem as Choice)?.Value ?? fallback;

        private static string CurrencyName(string code)
        {
            try
            {
                foreach (var ci in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
                {
                    RegionInfo r;
                    try { r = new RegionInfo(ci.Name); } catch { continue; }
                    if (string.Equals(r.ISOCurrencySymbol, code, StringComparison.OrdinalIgnoreCase)) return r.CurrencyEnglishName;
                }
            }
            catch { }
            return code;
        }

        // ── HELP (the 1.x header's links, kept) ─────────────────────────────

        private void BuildHelpSection()
        {
            AddSection("Help");
            var links = new FlowLayoutPanel { Left = LabelX, Top = _y, Width = RowWidth, Height = 24, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent };
            links.Controls.Add(Link("Instructions", "https://www.osuphoenix.com/docs/donor-ticker/"));
            links.Controls.Add(Link("More Widgets", "https://www.osuphoenix.com/store/streamerbot/"));
            links.Controls.Add(Link("Join Discord", "https://discord.gg/TGPwXM7Kfv"));
            links.Controls.Add(Link("Contact", "mailto:OSUPhoenix.Gaming@gmail.com"));
            _scrollHost.Controls.Add(links);
            _y += 34;
        }

        private static LinkLabel Link(string text, string url)
        {
            var link = new LinkLabel
            {
                Text = text, AutoSize = true, LinkBehavior = LinkBehavior.HoverUnderline,
                LinkColor = OSWTheme.CLnk, ActiveLinkColor = Color.DeepSkyBlue, Margin = new Padding(0, 0, 14, 0), BackColor = Color.Transparent
            };
            link.LinkClicked += (o, e) => { try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { } };
            return link;
        }

        // ── OK / Cancel ─────────────────────────────────────────────────────

        private Control BuildButtons()
        {
            var panel = new Panel { Dock = DockStyle.Bottom, Height = 46, BackColor = OSWTheme.CPnl };
            panel.Paint += OSWTheme.PaintFooterGradient;
            var ok = FlatButton("OK", 90, 30, OSWTheme.CAcc, null);
            ok.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            var cancel = FlatButton("Cancel", 90, 30, OSWTheme.CIn, null);
            cancel.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            cancel.DialogResult = DialogResult.Cancel;
            ok.Click += (o, e) => { Result = Collect(); DialogResult = DialogResult.OK; Close(); };
            panel.Resize += (o, e) => { ok.Left = panel.Width - 204; cancel.Left = panel.Width - 104; ok.Top = cancel.Top = 8; };
            panel.Controls.Add(ok);
            panel.Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            return panel;
        }

        /// <summary>
        /// The window's values as new settings (a copy; the original is untouched).
        /// ★ 2026-12-29: the old look fields aren't in the window any more, so
        /// Clone() carries them over exactly as they were saved.
        /// </summary>
        internal DonorTickerSettings Collect()
        {
            var r = _s.Clone();
            r.TotalsShown = Selected(cboTotals, DonorTotals.AllTime);
            r.CurrencyCode = Selected(cboCurrency, "");
            r.MaxDonors = (int)numMaxDonors.Value;
            r.HideAnonymous = cbHideAnonymous.Checked;
            return r;
        }
    }
}
