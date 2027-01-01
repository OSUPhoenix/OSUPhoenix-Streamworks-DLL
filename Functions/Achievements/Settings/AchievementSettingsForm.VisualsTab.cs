// =============================================================================
// OSWTools — Functions/Achievements/Settings/AchievementSettingsForm.VisualsTab.cs
//
// Tab 3: visuals, plus the OBS helpers behind "Create OBS Scene".
//
// ★ Phase 3: three ways to show an achievement (SasSettings.VisualMode):
//   Premade      — OBS Premade: the window builds the OBS scene, and the
//                  alert plays your videos in it.
//   Custom       — your own visuals, optionally run by the
//                  "Achievement Visuals (Custom)" action.
//   StylePicker  — Streamworks Style Picker: alerts play in the Streamworks
//                  achievement overlay; the button opens the picker to style it.
// Discord posting is shared by all three.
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
        // Tab 3: Visuals
        // =========================================================================
        private void BuildVisualsTab()
        {
            // Mode bar
            var pnlMode = new Panel
            {
                Dock = DockStyle.Top,
                Height = 56,
                BackColor = CPnl
            };
            pnlMode.Paint += OSWTheme.PaintHeaderBg;
            var lblChoose = OSWControls.MkFieldLbl("How do you want to manage visuals?");
            lblChoose.AutoSize = true;
            lblChoose.Location = new Point(12, 8);
            // ★ Phase 3: three choices, laid out left to right by a FlowLayoutPanel
            // (it places each radio after the previous one, so the labels can be
            // any length without overlapping).
            Func<string, RadioButton> mkMode = text => new RadioButton
            {
                Text = text,
                Font = ModeFontOff,
                ForeColor = CTxt,
                BackColor = CPnl,
                AutoSize = true,
                Margin = new Padding(0, 0, 28, 0)
            };
            _rbPremade = mkMode("OBS Premade");
            _rbCustom = mkMode("Custom");
            _rbStylePicker = mkMode("Streamworks Style Picker");
            var flowModes = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                BackColor = Color.Transparent,
                Location = new Point(12, 28)
            };
            flowModes.Controls.AddRange(new Control[] { _rbPremade, _rbCustom, _rbStylePicker });
            foreach (var rb in new[] { _rbPremade, _rbCustom, _rbStylePicker })
            {
                var me = rb;
                me.CheckedChanged += (s, e) =>
                {
                    if (me.Checked)
                        RefreshVisLayout();
                };
            }
            pnlMode.Controls.AddRange(new Control[] { lblChoose, flowModes });
            // Scrollable area
            _pnlVisScroll = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = CBg
            };
            _pnlVisInner = new Panel
            {
                BackColor = CBg,
                Left = 0,
                Top = 0
            };
            _pnlVisInner.Paint += OSWTheme.PaintWatermark;
            _pnlVisScroll.Controls.Add(_pnlVisInner);
            _visRows.Clear();
            BuildVisSections();
            _tabVisuals.Controls.Add(_pnlVisScroll);
            _tabVisuals.Controls.Add(pnlMode);
        }

        private void BuildVisSections()
        {
            // ── Premade: info labels ──────────────────────────────────────────────
            AddVisInfoRow("premade", "Scene:", PREMADE_SCENE);
            AddVisInfoRow("premade", "Text (Name):", PREMADE_TXT_NAME);
            AddVisInfoRow("premade", "Text (Points):", PREMADE_TXT_PTS);
            AddVisInfoRow("premade", "Browser (Profile Pic):", PREMADE_BROWSER);
            AddVisInfoRow("premade", "Media (Video):", PREMADE_VIDEO);
            // Create OBS scene button
            var btnObs = OSWControls.MkBtn("Create OBS Scene", OSWTheme.FC("#1A6B1A"));
            btnObs.Size = new Size(170, 32);
            btnObs.Click += (s, e) =>
            {
                try
                {
                    EnsurePremadeObs();
                    MessageBox.Show("Done! Achievement scene ready.", "OBS Setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("OBS setup failed.\n\n" + ex.Message, "OBS Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            var btnLbl = new Label
            {
                Text = "",
                BackColor = CBg
            };
            _visRows.Add((btnLbl, btnObs, null, "premade"));
            _pnlVisInner.Controls.AddRange(new Control[] { btnLbl, btnObs });
            // Video file pickers
            AddVisBrowseRow("premade", "Exclusive:", ref _txtFileExclusive, isFolder: false);
            AddVisBrowseRow("premade", "Hype:", ref _txtFileHype, isFolder: false);
            AddVisBrowseRow("premade", "Multiplier:", ref _txtFileMulti, isFolder: false);
            AddVisBrowseRow("premade", "Standard:", ref _txtFileStandard, isFolder: false);
            AddVisBrowseRow("premade", "Screenshot Folder:", ref _txtScreenshotFolder, isFolder: true);
            _chkScreenshots = OSWControls.MkCheck("Enable screenshots when achievements trigger");
            var chkSsLbl = new Label
            {
                Text = "",
                BackColor = CBg
            };
            _visRows.Add((chkSsLbl, _chkScreenshots, null, "premade"));
            _pnlVisInner.Controls.AddRange(new Control[] { chkSsLbl, _chkScreenshots });
            // ── Custom section ────────────────────────────────────────────────────
            _chkRunCustom = OSWControls.MkCheck("Automatically run 'Achievement Visuals (Custom)' action");
            var chkRCLbl = new Label
            {
                Text = "",
                BackColor = CBg
            };
            _visRows.Add((chkRCLbl, _chkRunCustom, null, "custom"));
            _pnlVisInner.Controls.AddRange(new Control[] { chkRCLbl, _chkRunCustom });
            var docsLink = OSWControls.MkLink("Docs & variable guide", DOCS_URL);
            var docsLbl = OSWControls.MkFieldLbl("Custom variables:");
            _visRows.Add((docsLbl, docsLink, null, "custom"));
            _pnlVisInner.Controls.AddRange(new Control[] { docsLbl, docsLink });
            AddVisInputRow("custom", "OBS Scene:", ref _txtObsScene);
            AddVisInputRow("custom", "Text: Achievement Name:", ref _txtObsTextName);
            AddVisInputRow("custom", "Text: Points:", ref _txtObsTextPoints);
            AddVisInputRow("custom", "Browser (Profile Pic):", ref _txtObsBrowser);
            AddVisInputRow("custom", "Video Source:", ref _txtObsVideo);
            // ── ★ Phase 3: Streamworks Style Picker section ───────────────────────
            AddVisHintRow("picker",
                "Achievements play in the Streamworks achievement overlay (a Browser Source in OBS), "
                + "styled with the Streamworks Style Picker: shapes, skins, colors, fonts and the coin.");
            var btnPicker = OSWControls.MkBtn("Open Style Picker", CAcc);
            btnPicker.Size = new Size(170, 32);
            btnPicker.Click += (s, e) =>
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
            };
            var btnPickerLbl = new Label
            {
                Text = "",
                BackColor = CBg
            };
            _visRows.Add((btnPickerLbl, btnPicker, null, "picker"));
            _pnlVisInner.Controls.AddRange(new Control[] { btnPickerLbl, btnPicker });
            AddVisHintRow("picker",
                "Add osw-achievement-overlay.html to OBS as a Browser Source (Local file, 1920 × 1080). "
                + "The picker opens in your web browser and needs Streamer.bot's WebSocket server running.");

            // ── ★ 2026-12-18: Leaderboard on screen ──────────────────────────────
            // Shown under every visual mode: the leaderboard is its own choice.
            _cboLeaderboard = OSWControls.MkCombo(new object[]
            {
                "Off (post the top 5 in chat)",
                "Streamworks Leaderboard (overlay + Style Picker)",
                "OBS Premade scene ([Alert] Leaderboard)"
            });
            _cboLeaderboard.SelectedIndexChanged += (s, e) => RefreshVisLayout();   // shows that choice's help
            var cboLbLbl = OSWControls.MkFieldLbl("Show the leaderboard with:");
            _visRows.Add((cboLbLbl, _cboLeaderboard, null, "leaderboard"));
            _pnlVisInner.Controls.AddRange(new Control[] { cboLbLbl, _cboLeaderboard });
            AddVisHintRow("leaderboard",
                "Used by ShowLeaderboardVisual (all time) and ShowStreamLeaderboard (this stream; "
                + "try it on the \"Stream Ended\" trigger). ShowTop5 always posts in chat.");
            AddVisHintRow("leaderboard-sw",
                "Needs the OSW Leaderboard: osw-leaderboard-overlay.html in OBS and the \"OSW Leaderboard - Show\" action. "
                + "Its \"OSW Leaderboard - Settings\" action sets how long it stays up and how many people it shows.");
            var btnLbPicker = OSWControls.MkBtn("Style the Leaderboard", CAcc);
            btnLbPicker.Size = new Size(170, 32);
            btnLbPicker.Click += (s, e) =>
            {
                if (_hooks.OpenLeaderboardPicker == null)
                {
                    MessageBox.Show(this, "The Style Picker can't be opened from here.", "Style Picker", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string problem;
                try { problem = _hooks.OpenLeaderboardPicker(); }
                catch (Exception ex) { problem = ex.Message; }
                if (!string.IsNullOrEmpty(problem))
                    MessageBox.Show(this, "The Style Picker didn't open.\n\n" + problem, "Style Picker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            var btnLbPickerLbl = new Label { Text = "", BackColor = CBg };
            _visRows.Add((btnLbPickerLbl, btnLbPicker, null, "leaderboard-sw"));
            _pnlVisInner.Controls.AddRange(new Control[] { btnLbPickerLbl, btnLbPicker });
            AddVisHintRow("leaderboard-premade",
                "Uses the \"[Alert] Leaderboard\" scene (LB Profile / LB Name / LB Score 1–5) and the "
                + "\"LB On\" / \"LB Off\" filters on ALL ALERTS, as before.");

            // ── Discord section ───────────────────────────────────────────────────
            _chkDiscord = OSWControls.MkCheck("Enable Discord Posting");
            _txtWebhook = OSWControls.MkInput();
            var discChkLbl = new Label
            {
                Text = "",
                BackColor = CBg
            };
            var discTxtLbl = OSWControls.MkFieldLbl("Webhook URL:");
            _visRows.Add((discChkLbl, _chkDiscord, null, "discord"));
            _visRows.Add((discTxtLbl, _txtWebhook, null, "discord"));
            _pnlVisInner.Controls.AddRange(new Control[] { discChkLbl, _chkDiscord, discTxtLbl, _txtWebhook });
        }

        // Two fonts made once and reused (each new Font holds a Windows handle).
        private static readonly Font ModeFontOn = new Font("Segoe UI", 10f, FontStyle.Bold);
        private static readonly Font ModeFontOff = new Font("Segoe UI", 10f, FontStyle.Regular);

        // ★ Phase 3: a full-width line of help text (a "label-only" row).
        private void AddVisHintRow(string mode, string text)
        {
            var hint = new Label
            {
                Text = text,
                Font = FnH,
                ForeColor = CDim,
                BackColor = CBg,
                AutoSize = false,
                Height = 38
            };
            _visRows.Add((hint, null, null, mode));
            _pnlVisInner.Controls.Add(hint);
        }

        private void AddVisInfoRow(string mode, string label, string value)
        {
            var lbl = OSWControls.MkFieldLbl(label);
            var val = new Label
            {
                Text = value,
                Font = FnB,
                ForeColor = CLnk,
                BackColor = CBg,
                Height = 20,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _visRows.Add((lbl, val, null, mode));
            _pnlVisInner.Controls.AddRange(new Control[] { lbl, val });
        }

        private void AddVisInputRow(string mode, string label, ref TextBox txt)
        {
            txt = OSWControls.MkInput();
            var lbl = OSWControls.MkFieldLbl(label);
            var cap = txt;
            _visRows.Add((lbl, cap, null, mode));
            _pnlVisInner.Controls.AddRange(new Control[] { lbl, cap });
        }

        private void AddVisBrowseRow(string mode, string label, ref TextBox txt, bool isFolder)
        {
            txt = OSWControls.MkInput();
            var lbl = OSWControls.MkFieldLbl(label);
            var btn = OSWControls.MkBtn(isFolder ? "Folder" : "Browse", Color.FromArgb(44, 44, 44));
            btn.Width = 80;
            var cap = txt;
            if (isFolder)
            {
                btn.Click += (s, e) =>
                {
                    using (var d = new FolderBrowserDialog
                    {
                        Description = "Choose folder"
                    }

                    )
                    {
                        if (!string.IsNullOrWhiteSpace(cap.Text) && Directory.Exists(cap.Text))
                            d.SelectedPath = cap.Text;
                        if (d.ShowDialog(this) == DialogResult.OK)
                            cap.Text = d.SelectedPath;
                    }
                };
            }
            else
            {
                btn.Click += (s, e) =>
                {
                    string init = "";
                    try
                    {
                        if (File.Exists(cap.Text))
                            init = Path.GetDirectoryName(cap.Text) ?? "";
                    }
                    catch
                    {
                    }

                    using (var ofd = new OpenFileDialog
                    {
                        Title = "Select video",
                        Filter = "Video Files|*.mp4;*.mov;*.mkv;*.webm;*.avi|All Files|*.*"
                    }

                    )
                    {
                        if (!string.IsNullOrWhiteSpace(init))
                            ofd.InitialDirectory = init;
                        if (ofd.ShowDialog(this) == DialogResult.OK)
                            cap.Text = ofd.FileName;
                    }
                };
            }

            _visRows.Add((lbl, cap, btn, mode));
            _pnlVisInner.Controls.AddRange(new Control[] { lbl, cap, btn });
        }

        private void RefreshVisLayout()
        {
            if (_pnlVisScroll == null || _pnlVisInner == null || _rbPremade == null)
                return;
            int w = _pnlVisScroll.ClientSize.Width;
            if (w < 100)
                w = ClientSize.Width - 20;
            if (w < 100)
                return;
            _pnlVisInner.Width = w;
            // ★ Phase 3: three modes
            string activeMode = _rbPremade.Checked ? "premade"
                              : (_rbStylePicker != null && _rbStylePicker.Checked) ? "picker"
                              : "custom";
            ClearVisHeaders();   // ★ Phase 3 fix (see ClearVisHeaders)
            const int LM = 24;
            int y = 20;
            int labelW = 210;
            int btnW = 86;
            int inputX = LM + labelW + 8;
            int inputW = w - inputX - LM - btnW - 6;
            int inputWN = w - inputX - LM;
            y = DrawVisSectionHeader(activeMode == "premade" ? "OBS PREMADE ALERT"
                                   : activeMode == "picker" ? "STREAMWORKS STYLE PICKER"
                                   : "CUSTOM VARIABLES", y, w);
            bool discordHeaderDrawn = false;
            bool lbHeaderDrawn = false;   // ★ 2026-12-18
            int lbChoice = _cboLeaderboard != null ? _cboLeaderboard.SelectedIndex : 0;
            foreach (var row in _visRows)
            {
                bool visible = (row.mode == activeMode || row.mode == "discord"
                                || row.mode == "leaderboard"                              // ★ 2026-12-18
                                || (row.mode == "leaderboard-sw" && lbChoice == 1)
                                || (row.mode == "leaderboard-premade" && lbChoice == 2));
                if (row.mode.StartsWith("leaderboard") && !lbHeaderDrawn)
                {
                    y += 10;
                    y = DrawVisSectionHeader("LEADERBOARD ON SCREEN", y, w);
                    lbHeaderDrawn = true;
                }
                if (row.mode == "discord" && !discordHeaderDrawn)
                {
                    y += 10;
                    y = DrawVisSectionHeader("DISCORD POSTING  (optional)", y, w);
                    discordHeaderDrawn = true;
                }

                if (!visible)
                {
                    if (row.lbl != null)
                        row.lbl.Visible = false;
                    if (row.inp != null)
                        row.inp.Visible = false;
                    if (row.btn != null)
                        row.btn.Visible = false;
                    continue;
                }

                // Button-only row (Create OBS Scene, Open Style Picker)
                if (row.btn == null && row.inp is Button obsBtn)
                {
                    if (row.lbl != null)
                        row.lbl.Visible = false;
                    obsBtn.SetBounds(LM, y, 170, 32);
                    obsBtn.Visible = true;
                    y += 42;
                    continue;
                }

                // Checkbox full-width
                if (row.lbl != null && row.lbl.Text == "" && row.inp is CheckBox chk)
                {
                    row.lbl.Visible = false;
                    chk.SetBounds(LM, y, w - LM * 2, 24);
                    chk.Visible = true;
                    y += 30;
                    continue;
                }

                // Label-only (hint or link)
                if (row.inp == null && row.btn == null)
                {
                    row.lbl.SetBounds(LM, y, w - LM * 2, row.lbl.Height);
                    row.lbl.Visible = true;
                    y += row.lbl.Height + 6;
                    continue;
                }

                // Info row (two labels)
                if (row.inp is Label valLbl)
                {
                    row.lbl.SetBounds(LM, y, labelW, 20);
                    valLbl.SetBounds(inputX, y, inputWN, 20);
                    row.lbl.Visible = valLbl.Visible = true;
                    y += 26;
                    continue;
                }

                // Browse row (label + textbox + button)
                if (row.btn != null)
                {
                    row.lbl.SetBounds(LM, y, labelW, 26);
                    row.inp.SetBounds(inputX, y - 1, inputW, 26);
                    row.btn.SetBounds(inputX + inputW + 6, y - 1, btnW, 26);
                    row.lbl.Visible = row.inp.Visible = row.btn.Visible = true;
                    y += 32;
                    continue;
                }

                // Standard input row
                row.lbl.SetBounds(LM, y, labelW, 26);
                row.inp.SetBounds(inputX, y - 1, inputWN, 26);
                row.lbl.Visible = row.inp.Visible = true;
                y += 32;
            }

            _pnlVisInner.Height = y + 20;
            // The chosen mode shows in the link color and bold.
            foreach (var rb in new[] { _rbPremade, _rbCustom, _rbStylePicker })
            {
                if (rb == null) continue;
                rb.ForeColor = rb.Checked ? CLnk : CTxt;
                rb.Font = rb.Checked ? ModeFontOn : ModeFontOff;
            }
        }

        // ★ Phase 3 fix: every header + divider drawn by the last layout, so the
        // next layout can remove ALL of them. The old code only removed a header
        // with the SAME title, so after switching modes the previous mode's
        // title stayed on top of the new one (and dividers piled up).
        private readonly List<Control> _visHeaders = new List<Control>();

        private void ClearVisHeaders()
        {
            foreach (var c in _visHeaders)
            {
                _pnlVisInner.Controls.Remove(c);
                c.Dispose();
            }
            _visHeaders.Clear();
        }

        private int DrawVisSectionHeader(string title, int y, int w)
        {

            var hdr = new Label
            {
                Text = title,
                Font = FnSec,
                ForeColor = CLnk,
                BackColor = CBg,
                AutoSize = false
            };
            var div = new Label
            {
                BackColor = CDiv,
                AutoSize = false,
                Height = 1
            };
            hdr.SetBounds(24, y, w - 48, 22);
            div.SetBounds(24, y + 24, w - 48, 1);
            _pnlVisInner.Controls.Add(hdr);
            _pnlVisInner.Controls.Add(div);
            _visHeaders.Add(hdr);
            _visHeaders.Add(div);
            return y + 34;
        }

        // =========================================================================
        // OBS helpers for Visuals tab (Create OBS Scene button)
        // These are used only by the form — identical logic to original Visual Settings
        // =========================================================================
        private void EnsurePremadeObs()
        {
            if (!ObsSceneExists(PREMADE_SCENE))
                ObsCall("CreateScene", new JObject { ["sceneName"] = PREMADE_SCENE });
            EnsureObsInput(PREMADE_TXT_NAME, "text_gdiplus_v3", new JObject { ["align"] = "center", ["read_from_file"] = false, ["text"] = "" });
            EnsureObsInput(PREMADE_TXT_PTS, "text_gdiplus_v3", new JObject { ["align"] = "center", ["read_from_file"] = false, ["text"] = "150" });
            EnsureObsInput(PREMADE_BROWSER, "browser_source", new JObject { ["url"] = "about:blank", ["width"] = 300, ["height"] = 300, ["fps"] = 30, ["shutdown"] = true });
            EnsureObsInput(PREMADE_VIDEO, "ffmpeg_source", new JObject { ["local_file"] = "", ["is_local_file"] = true, ["looping"] = false, ["restart_on_activate"] = true, ["close_when_inactive"] = true });
            foreach (var src in new[]
            {
                PREMADE_TXT_NAME,
                PREMADE_TXT_PTS,
                PREMADE_BROWSER,
                PREMADE_VIDEO
            }

            )
                EnsureSceneHasSource(PREMADE_SCENE, src);
        }

        private bool ObsSceneExists(string name)
        {
            var r = ObsCallSafe("GetSceneList", new JObject());
            var a = r?["scenes"] as JArray;
            if (a == null)
                return false;
            foreach (var s in a)
                if (string.Equals(s?["sceneName"]?.ToString(), name, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        private bool ObsInputExists(string name)
        {
            var r = ObsCallSafe("GetInputList", new JObject());
            var a = r?["inputs"] as JArray;
            if (a == null)
                return false;
            foreach (var i in a)
                if (string.Equals(i?["inputName"]?.ToString(), name, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        private void EnsureObsInput(string name, string kind, JObject settings)
        {
            if (ObsInputExists(name))
                return;
            ObsCall("CreateInput", new JObject { ["sceneName"] = PREMADE_SCENE, ["inputName"] = name, ["inputKind"] = kind, ["inputSettings"] = settings, ["sceneItemEnabled"] = true });
        }

        private void EnsureSceneHasSource(string scene, string source)
        {
            try
            {
                var items = ObsCallSafe("GetSceneItemList", new JObject { ["sceneName"] = scene });
                var arr = items?["sceneItems"] as JArray;
                if (arr != null)
                    foreach (var it in arr)
                        if (string.Equals(it?["sourceName"]?.ToString(), source, StringComparison.OrdinalIgnoreCase))
                            return;
                ObsCall("CreateSceneItem", new JObject { ["sceneName"] = scene, ["sourceName"] = source, ["sceneItemEnabled"] = true });
            }
            catch (Exception ex)
            {
                // Log but don't crash the form
                System.Diagnostics.Debug.WriteLine("[OBS] EnsureSceneHasSource: " + ex.Message);
            }
        }

        private void ObsCall(string requestType, JObject data)
        {
            if (_obsDelegate == null)
                throw new InvalidOperationException("OBS delegate not configured.");
            string raw = _obsDelegate(requestType, (data ?? new JObject()).ToString(Formatting.None));
            if (string.IsNullOrWhiteSpace(raw))
                throw new Exception("OBS returned empty response for " + requestType);
            var res = JObject.Parse(raw);
            if (res["requestStatus"] != null)
            {
                bool ok = res["requestStatus"]?["result"]?.ToObject<bool?>() ?? false;
                if (!ok)
                    throw new Exception($"OBS failed ({requestType}): {res["requestStatus"]?["comment"]}");
            }
        }

        private JObject ObsCallSafe(string requestType, JObject data)
        {
            try
            {
                if (_obsDelegate == null)
                    return null;
                string raw = _obsDelegate(requestType, (data ?? new JObject()).ToString(Formatting.None));
                if (string.IsNullOrWhiteSpace(raw))
                    return null;
                return JObject.Parse(raw);
            }
            catch
            {
                return null;
            }
        }
    }
}
