// =============================================================================
// OSWTools — Functions/Achievements/Settings/AchievementSettingsForm.SettingsTab.cs
//
// Tab 4: behaviour, exclusions, money, streams, integration info.
//
// ★ Phase 3 additions:
//   MONEY   — which currency money achievements count in
//             (SasSettings.CurrencyCode; blank = this PC's region). Amount
//             filters like ">5" mean 5 of this currency, and Super Chats or
//             donations in other currencies are converted first.
//   STREAMS — the shared stream settings every OSW tool uses (the same two
//             the Watch Streak settings show): how long to "save my place"
//             after every platform goes offline, and whether to ask with a
//             popup. Saved to OSWData/ToolsConfig/stream_session.json.
//
// ★ 2026-12-17:
//   FIRST CHATTERS — how many get a position per stream, and how many
//             minutes of chat before Stream Online still count. Saved in
//             SAS's settings.json (SasSettings.FirstChatters*). Who is never
//             counted (your own accounts, bots) = the EXCLUSION LISTS above.
// =============================================================================

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OSWTools.BotEliminator;
using OSWTools.Functions.StreamSession;
using OSWTools.Theme;
using OSWTools.Utilities;

namespace OSWTools.Functions.Achievements
{
    internal partial class AchievementSettingsForm
    {
        // =========================================================================
        // Tab 4: Settings
        // =========================================================================
        private void BuildSettingsTab()
        {
            _tabSettings.Paint += OSWTheme.PaintWatermark;
            _tabSettings.AutoScroll = true;   // ★ Phase 3: more sections than fit on small screens
            int y = 10;
            const int LM = 12;
            const int LW = 140;
            const int IW = 340;
            // ── Behaviour ─────────────────────────────────────────────────────────
            AddSettingsHeader("BEHAVIOUR", ref y, LM);
            _chkNativePyramid = OSWControls.MkCheck("Override built in Pyramid system and use Streamer.bot native pyramid detection (Twitch only)");
            _chkNativePyramid.SetBounds(LM, y, 500, 24);
            _tabSettings.Controls.Add(_chkNativePyramid);
            y += 30;
            _chkOnlyOne = OSWControls.MkCheck("Only one achievement fires per message/event");
            _chkOnlyOne.SetBounds(LM, y, 500, 24);
            _tabSettings.Controls.Add(_chkOnlyOne);
            y += 30;
            // ★ 2026-12-17
            _chkOnlyDuringStream = OSWControls.MkCheck("No achievements until the stream starts");
            _chkOnlyDuringStream.SetBounds(LM, y, 500, 24);
            _tabSettings.Controls.Add(_chkOnlyDuringStream);
            y += 24;
            AddNote("Nothing counts between streams. Uses Stream Online/Offline and the \"save my place\" time under STREAMS.", LM + 20, y);
            y += 30;
            // ── Exclusion Lists ───────────────────────────────────────────────────
            AddSettingsHeader("Bot Eliminator (one username per line)", ref y, LM);
            var excludeHint = new Label
            {
                Text = "Users in these lists will never earn achievements. Case-insensitive. @ is stripped automatically. Shared with Bot Eliminator standalone tool.",
                Font = FnH,
                ForeColor = CDim,
                BackColor = CBg,
                AutoSize = true,
                Left = LM,
                Top = y
            };
            _tabSettings.Controls.Add(excludeHint);
            y += 20;
            void AddExcludeBox(string label, ref TextBox txt)
            {
                var lbl = OSWControls.MkFieldLbl(label);
                lbl.SetBounds(LM, y + 2, LW, 18);
                _tabSettings.Controls.Add(lbl);
                txt = new TextBox
                {
                    BackColor = CIn,
                    ForeColor = CTxt,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = Fn,
                    Multiline = true,
                    Height = 80,
                    ScrollBars = ScrollBars.Vertical,
                    Left = LM + LW + 6,
                    Top = y,
                    Width = IW
                };
                _tabSettings.Controls.Add(txt);
                y += 90;
            }

            AddExcludeBox("Twitch:", ref _txtExcludeTwitch);
            AddExcludeBox("YouTube:", ref _txtExcludeYouTube);
            AddExcludeBox("Kick:", ref _txtExcludeKick);
            // ── ★ Phase 3: Money ──────────────────────────────────────────────────
            y += 4;
            AddSettingsHeader("CURRENCY TYPE", ref y, LM);
            var lblCur = OSWControls.MkFieldLbl("Currency:");
            lblCur.SetBounds(LM, y + 4, LW, 18);
            _tabSettings.Controls.Add(lblCur);
            _cboCurrency = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = CIn,
                ForeColor = CTxt,
                FlatStyle = FlatStyle.Flat,
                Font = Fn,
                Left = LM + LW + 6,
                Top = y,
                Width = IW
            };
            foreach (var c in CurrencyChoices())
                _cboCurrency.Items.Add(c);
            _tabSettings.Controls.Add(_cboCurrency);
            y += 32;
            var curHint = new Label
            {
                Text = "Monetary based achievements count in this currency, foreign currencies convert to your currency if able.",
                Font = FnH,
                ForeColor = CDim,
                BackColor = CBg,
                AutoSize = false,
                Left = LM,
                Top = y,
                Width = 600,
                Height = 34
            };
            _tabSettings.Controls.Add(curHint);
            y += 42;

            // ── ★ Phase 3: Streams (shared by every OSW tool) ─────────────────────
            AddSettingsHeader("STREAMS PROTECTION  (shared by all OSW tools)", ref y, LM);
            var lblGrace = OSWControls.MkFieldLbl("Save viewers' place for:");
            lblGrace.SetBounds(LM, y + 4, LW, 18);
            _tabSettings.Controls.Add(lblGrace);
            _numGrace = new NumericUpDown
            {
                Minimum = 0,
                Maximum = StreamSessionConfig.MaxGraceMinutes,
                Increment = 5,
                BackColor = CIn,
                ForeColor = CTxt,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Fn,
                Left = LM + LW + 6,
                Top = y,
                Width = 90
            };
            _tabSettings.Controls.Add(_numGrace);
            var lblMin = new Label
            {
                Text = "minutes after every platform goes offline (up to 2880 = 48 hours)",
                Font = FnH,
                ForeColor = CDim,
                BackColor = CBg,
                AutoSize = true,
                Left = LM + LW + 6 + 96,
                Top = y + 5
            };
            _tabSettings.Controls.Add(lblMin);
            y += 34;
            _chkAskEnded = OSWControls.MkCheck("Ask me with a POPUP when the stream goes offline (\"Did the stream end?\")");
            _chkAskEnded.SetBounds(LM, y, 600, 24);
            _tabSettings.Controls.Add(_chkAskEnded);
            y += 28;
            var streamHint = new Label
            {
                Text = "Coming back within this time continues the same stream, so viewers keep their place "
                     + "(watch streaks, first chatters). Covers disconnects, crashes, restarts and sub-a-thon breaks. "
                     + "The Watch Streak settings show these same two options.",
                Font = FnH,
                ForeColor = CDim,
                BackColor = CBg,
                AutoSize = false,
                Left = LM,
                Top = y,
                Width = 600,
                Height = 50
            };
            _tabSettings.Controls.Add(streamHint);
            y += 58;

            // ── ★ 2026-12-17: First chatters ──────────────────────────────────────
            BuildFirstChattersSection(ref y, LM, LW, IW);

            // ── Integration info ──────────────────────────────────────────────────
            AddSettingsHeader("INTEGRATION INFO", ref y, LM);
            var lblIntegInfo = new Label
            {
                Text = $"Achievement System v{_hooks.SasVersion} | Data stored in OSWData\\SAS\\ folder",   // ★ Phase 3: version comes in through Hooks
                Font = FnH,
                ForeColor = CDim,
                BackColor = CBg,
                AutoSize = true,
                Left = LM,
                Top = y
            };
            _tabSettings.Controls.Add(lblIntegInfo);
        }

        // =========================================================================
        // ★ 2026-12-17: First chatters
        // =========================================================================
        private NumericUpDown _numFirstCount;
        private NumericUpDown _numFirstEarly;
        private CheckBox _chkOnlyDuringStream;   // (BEHAVIOUR section)

        // A number box in this tab's style.
        private NumericUpDown MkNumber(int min, int max, int x, int y)
        {
            var n = new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                BackColor = CIn,
                ForeColor = CTxt,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Fn,
                Left = x,
                Top = y,
                Width = 70
            };
            _tabSettings.Controls.Add(n);
            return n;
        }

        // A dim note to the right of a control.
        private void AddNote(string text, int x, int y)
        {
            _tabSettings.Controls.Add(new Label
            {
                Text = text, Font = FnH, ForeColor = CDim, BackColor = CBg,
                AutoSize = true, Left = x, Top = y
            });
        }

        private void BuildFirstChattersSection(ref int y, int LM, int LW, int IW)
        {
            AddSettingsHeader("FIRST CHATTERS  (\"Position in Chat\" achievements)", ref y, LM);
            int fx = LM + LW + 6;   // where the inputs start (same column as the sections above)

            var lblCount = OSWControls.MkFieldLbl("Positions per stream:");
            lblCount.SetBounds(LM, y + 4, LW, 18);
            _tabSettings.Controls.Add(lblCount);
            _numFirstCount = MkNumber(1, 100, fx, y);   // ★ 2026-12-17: was 1–10
            AddNote("first different chatters on each platform get #1, #2, …", fx + 76, y + 5);
            y += 34;

            var lblEarly = OSWControls.MkFieldLbl("Count early chat:");
            lblEarly.SetBounds(LM, y + 4, LW, 18);
            _tabSettings.Controls.Add(lblEarly);
            _numFirstEarly = MkNumber(0, 30, fx, y);
            AddNote("minutes before the stream goes live (0 = only after Stream Online)", fx + 76, y + 5);
            y += 32;

            _tabSettings.Controls.Add(new Label
            {
                Text = "A new stream starts a new list (see STREAMS above). Chat between streams never takes a position; "
                     + "people who chatted just before you went live are seated first, in the order they spoke. "
                     + "To keep your own accounts or bots out, add them to the EXCLUSION LISTS above.",
                Font = FnH, ForeColor = CDim, BackColor = CBg,
                AutoSize = false, Left = LM, Top = y, Width = 600, Height = 50
            });
            y += 58;
        }

        private void LoadFirstChatters()
        {
            if (_numFirstCount == null) return;
            _numFirstCount.Value = Math.Max(1, Math.Min(100, _settings.FirstChattersCount));
            if (_chkOnlyDuringStream != null) _chkOnlyDuringStream.Checked = _settings.OnlyDuringStream;
            _numFirstEarly.Value = Math.Max(0, Math.Min(30, _settings.FirstChattersEarlyMinutes));
        }

        // Writes into _settings (the window's own COPY, so Cancel still changes nothing).
        private void CollectFirstChatters()
        {
            if (_numFirstCount == null) return;
            _settings.FirstChattersCount = (int)_numFirstCount.Value;
            if (_chkOnlyDuringStream != null) _settings.OnlyDuringStream = _chkOnlyDuringStream.Checked;
            _settings.FirstChattersEarlyMinutes = (int)_numFirstEarly.Value;
        }

        private void AddSettingsHeader(string title, ref int y, int lm)
        {
            var div = new Label
            {
                BackColor = CDiv,
                AutoSize = false,
                Height = 1,
                Left = lm,
                Top = y,
                Width = 600
            };
            _tabSettings.Controls.Add(div);
            y += 5;
            var hdr = new Label
            {
                Text = title,
                Font = FnSec,
                ForeColor = CLnk,
                BackColor = CBg,
                AutoSize = true,
                Left = lm,
                Top = y
            };
            _tabSettings.Controls.Add(hdr);
            y += 26;
        }
        // =========================================================================
        // ★ Phase 3: Money + Streams load/save
        // =========================================================================
        private ComboBox _cboCurrency;
        private NumericUpDown _numGrace;
        private CheckBox _chkAskEnded;

        // One entry in the currency list. ToString() is what the dropdown shows.
        private sealed class CurrencyChoice
        {
            public string Code;    // "" = this PC's region
            public string Text;
            public override string ToString() => Text;
        }

        // The common streaming currencies, plus whatever this PC's region uses.
        // Blank (first) = "follow this PC's region", the same default as before.
        private static readonly string[] CommonCurrencies =
        {
            "USD", "EUR", "GBP", "CAD", "AUD", "NZD", "JPY", "KRW", "CNY", "HKD", "TWD", "SGD",
            "INR", "PHP", "IDR", "MYR", "THB", "BRL", "MXN", "ARS", "CLP", "COP", "PEN",
            "CHF", "SEK", "NOK", "DKK", "PLN", "CZK", "HUF", "RON", "TRY", "ZAR", "ILS", "AED", "SAR"
        };

        private static List<CurrencyChoice> CurrencyChoices()
        {
            string region = RegionCurrency();
            var list = new List<CurrencyChoice>
            {
                new CurrencyChoice { Code = "", Text = "This PC's region" + (region.Length > 0 ? " (" + region + ")" : "") }
            };
            var codes = new List<string>(CommonCurrencies);
            if (region.Length > 0 && !codes.Contains(region)) codes.Add(region);
            foreach (var code in codes.OrderBy(c => c, StringComparer.Ordinal))
                list.Add(new CurrencyChoice { Code = code, Text = code + "  —  " + CurrencyName(code) });
            return list;
        }

        // The ISO code for this PC's region ("USD" in the US), or "" if Windows can't say.
        private static string RegionCurrency()
        {
            try { return new RegionInfo(CultureInfo.CurrentCulture.Name).ISOCurrencySymbol ?? ""; }
            catch { return ""; }
        }

        // An English name for a currency code, from .NET's region data.
        // (Several regions share a currency, e.g. EUR; the first match is fine.)
        private static string CurrencyName(string code)
        {
            try
            {
                foreach (var ci in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
                {
                    RegionInfo r;
                    try { r = new RegionInfo(ci.Name); } catch { continue; }
                    if (string.Equals(r.ISOCurrencySymbol, code, StringComparison.OrdinalIgnoreCase))
                        return r.CurrencyEnglishName;
                }
            }
            catch { }
            return code;
        }

        private void LoadMoneyAndStreams()
        {
            if (_cboCurrency != null)
            {
                string want = (_settings.CurrencyCode ?? "").Trim().ToUpperInvariant();
                int idx = 0;
                for (int i = 0; i < _cboCurrency.Items.Count; i++)
                    if (((CurrencyChoice)_cboCurrency.Items[i]).Code == want) { idx = i; break; }
                // A code typed into settings.json by hand that isn't in the list: add it, so saving keeps it.
                if (idx == 0 && want.Length > 0)
                {
                    _cboCurrency.Items.Add(new CurrencyChoice { Code = want, Text = want });
                    idx = _cboCurrency.Items.Count - 1;
                }
                _cboCurrency.SelectedIndex = idx;
            }
            var st = _hooks.Stream ?? new StreamSessionConfig();
            if (_numGrace != null)
                _numGrace.Value = Math.Max(_numGrace.Minimum, Math.Min(_numGrace.Maximum, st.GraceMinutes));
            if (_chkAskEnded != null)
                _chkAskEnded.Checked = st.AskWhenStreamEnds;
        }

        private string SelectedCurrencyCode()
        {
            var c = _cboCurrency?.SelectedItem as CurrencyChoice;
            return c?.Code ?? (_settings.CurrencyCode ?? "");
        }

        // A NEW config object (never the one we were given), so Cancel changes nothing.
        private StreamSessionConfig CollectStreamSettings()
        {
            var st = new StreamSessionConfig
            {
                GraceMinutes = _numGrace != null ? (int)_numGrace.Value : (_hooks.Stream?.GraceMinutes ?? 30),
                AskWhenStreamEnds = _chkAskEnded?.Checked ?? (_hooks.Stream?.AskWhenStreamEnds ?? false)
            };
            st.Normalise();
            return st;
        }
    }
}
