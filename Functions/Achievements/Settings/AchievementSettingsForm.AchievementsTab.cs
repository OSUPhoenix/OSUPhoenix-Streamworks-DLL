// =============================================================================
// OSWTools — Functions/Achievements/Settings/AchievementSettingsForm.AchievementsTab.cs
//
// Tab 1: the achievement list and editor.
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
        // Tab 1: Achievements
        // =========================================================================
        private void BuildAchievementsTab()
        {
            // ── Toolbar ───────────────────────────────────────────────────────────
            var toolbar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 42,
                BackColor = CPnl
            };
            toolbar.Paint += OSWTheme.PaintHeaderBg;
            var btnNew = OSWControls.MkBtn("+ New", 4, 7, 90, 28);
            var btnDup = OSWControls.MkBtn("Duplicate", 98, 7, 90, 28);
            var btnDel = OSWControls.MkBtn("Delete", 192, 7, 80, 28);
            btnDel.BackColor = Color.FromArgb(100, 30, 20);
            _btnSaveAch = OSWControls.MkBtn("Save", 280, 7, 70, 28);
            _btnSaveAch.BackColor = Color.FromArgb(30, 80, 50);
            _btnSaveAch.Enabled = false;
            _lblAchDirty = new Label
            {
                Text = "",
                Font = FnH,
                ForeColor = Color.FromArgb(230, 180, 60),
                BackColor = CPnl,
                AutoSize = true,
                Location = new Point(356, 13)
            };
            _txtAchSearch = OSWControls.MkInput();
            _txtAchSearch.Width = 170;
            _txtAchSearch.Location = new Point(440, 9);
            SetPlaceholder(_txtAchSearch, "Search achievements…");
            _txtAchSearch.TextChanged += (s, e) => BuildAchievementList();
            toolbar.Controls.AddRange(new Control[] { btnNew, btnDup, btnDel, _btnSaveAch, _lblAchDirty, _txtAchSearch });
            // ── Split: list (left) | editor (right) ───────────────────────────────
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                BackColor = CDiv
            };
            split.Panel1.BackColor = CBg;
            split.Panel2.BackColor = CBg;
            // Set splitter distance safely in Layout event
            bool _splitterSet = false;
            split.Layout += (s, e) =>
            {
                if (_splitterSet)
                    return;
                if (split.Width > 200)
                {
                    split.SplitterDistance = 300;
                    _splitterSet = true;
                }
            };
            // List panel
            _achList = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = CBg
            };
            split.Panel1.Controls.Add(_achList);
            // Editor panel — scrollable viewport
            _achEditViewport = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = CBg
            };
            _achEditContent = new Panel
            {
                BackColor = CBg,
                Left = 0,
                Top = 0,
                Width = 500
            };
            _achEditContent.Paint += OSWTheme.PaintWatermark;
            _achEditViewport.Controls.Add(_achEditContent);
            // "Nothing selected" placeholder — also gets the watermark so it's
            // visible in both editor-active and no-selection states.
            _achNoSel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = CBg
            };
            _achNoSel.Paint += OSWTheme.PaintWatermark;
            var lblNoSel = new Label
            {
                Text = "Select an achievement to edit",
                Font = FnH,
                ForeColor = CDim,
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter
            };
            _achNoSel.Controls.Add(lblNoSel);
            split.Panel2.Controls.Add(_achEditViewport);
            split.Panel2.Controls.Add(_achNoSel);
            _achEditViewport.Visible = false;
            _achNoSel.Visible = true;
            btnNew.Click += (s, e) =>
            {
                SaveCurrentAchievement();
                var a = new Achievement
                {
                    Id = Guid.NewGuid().ToString(),
                    Name = "New Achievement",
                    Platform = "Any",
                    Category = Category.ChatCount,
                    Threshold = 10,
                    PointValue = 50
                };
                _achievements.Add(a);
                BuildAchievementList();
                SelectAchievement(a);
            };
            btnDup.Click += (s, e) =>
            {
                if (_currentAch == null)
                    return;
                SaveCurrentAchievement();
                var json = JsonConvert.SerializeObject(_currentAch);
                var copy = JsonConvert.DeserializeObject<Achievement>(json);
                copy.Id = Guid.NewGuid().ToString();
                copy.Name = _currentAch.Name + " (Copy)";
                _achievements.Add(copy);
                BuildAchievementList();
                SelectAchievement(copy);
            };
            btnDel.Click += (s, e) =>
            {
                if (_currentAch == null)
                    return;
                if (MessageBox.Show($"Delete \"{_currentAch.Name}\"?", "Confirm", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
                _achievements.Remove(_currentAch);
                _currentAch = null;
                _achDirty = false;
                UpdateDirtyUi();
                BuildAchievementList();
                _achEditViewport.Visible = false;
                _achNoSel.Visible = true;
            };
            _btnSaveAch.Click += (s, e) =>
            {
                if (_currentAch == null)
                    return;
                SaveCurrentAchievement();
                BuildAchievementList(); // refresh card in case Name changed
            };
            BuildAchievementEditor();
            _tabAchievements.Controls.Add(split);
            _tabAchievements.Controls.Add(toolbar);
        }

        private void BuildAchievementList()
        {
            string filter = (_txtAchSearch?.Text ?? "").Trim().ToLowerInvariant();
            if (filter == "search achievements…")
                filter = "";
            _achList.SuspendLayout();
            _achList.Controls.Clear();
            int y = 0;
            // Group: time-gated first, then by category
            var sorted = _achievements.Where(a => string.IsNullOrEmpty(filter) || a.Name.ToLowerInvariant().Contains(filter) || a.Category.ToString().ToLowerInvariant().Contains(filter)).OrderBy(a => a.IsTimeGated ? 0 : 1).ThenBy(a => a.Category.ToString()).ThenBy(a => a.Name).ToList();
            if (sorted.Count == 0)
            {
                var lbl = new Label
                {
                    Text = "No achievements. Click + New to add one.",
                    Font = FnH,
                    ForeColor = CDim,
                    BackColor = CBg,
                    AutoSize = false,
                    Width = _achList.Width - 4,
                    Height = 40,
                    Top = 10,
                    Left = 2,
                    TextAlign = ContentAlignment.MiddleCenter
                };
                _achList.Controls.Add(lbl);
                _achList.ResumeLayout();
                return;
            }

            string lastGroup = null;
            foreach (var ach in sorted)
            {
                string group = ach.IsTimeGated ? "● TIME-GATED" : $"● {ach.Category}";
                if (group != lastGroup)
                {
                    var hdr = new Label
                    {
                        Text = group,
                        Font = FnSec,
                        ForeColor = CLnk,
                        BackColor = CPnl,
                        AutoSize = false,
                        Width = _achList.Width - 4,
                        Height = 22,
                        Left = 2,
                        Top = y,
                        TextAlign = ContentAlignment.MiddleLeft,
                        Padding = new Padding(8, 0, 0, 0)
                    };
                    _achList.Controls.Add(hdr);
                    y += 22;
                    lastGroup = group;
                }

                var card = BuildAchievementCard(ach);
                card.Top = y;
                card.Left = 2;
                card.Width = _achList.Width - 4;
                _achList.Controls.Add(card);
                y += 62;
            }

            _achList.AutoScrollMinSize = new Size(0, y + 10);
            _achList.AutoScrollPosition = new Point(0, 0);
            _achList.ResumeLayout();
        }

        private Panel BuildAchievementCard(Achievement ach)
        {
            bool isSelected = _currentAch != null && _currentAch.Id == ach.Id;
            var card = new Panel
            {
                Height = 60,
                BackColor = isSelected ? Color.FromArgb(40, 100, 200) : CPnl,
                Cursor = Cursors.Hand
            };
            // Cyan accent bar on left when selected
            card.Paint += (s, e) =>
            {
                if (isSelected)
                    e.Graphics.FillRectangle(new SolidBrush(CLnk), 0, 0, 3, card.Height);
                e.Graphics.DrawLine(new Pen(CDiv, 1), 0, card.Height - 1, card.Width, card.Height - 1);
            };
            // Status dot
            var dot = new Label
            {
                Size = new Size(10, 10),
                Location = new Point(10, 25),
                BackColor = ach.IsTimeGated ? CPrev : CLnk
            };
            var lblName = new Label
            {
                Text = ach.Name,
                Font = FnCrd,
                ForeColor = CTxt,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(26, 8)
            };
            var lblInfo = new Label
            {
                Text = $"{ach.Category} | Threshold: {ach.Threshold} | {ach.PointValue} pts | {ach.Platform}",
                Font = FnSm,
                ForeColor = CDim,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(26, 30)
            };
            // Tags
            int tagX = 26;
            int tagY = 46;
            if (ach.IsTimeGated)
                tagX += AddTag(card, "TIMED", CPrev, tagX, tagY) + 4;
            if (ach.IsIncremental)
                tagX += AddTag(card, "REPEAT", CLnk, tagX, tagY) + 4;
            if (ach.IsExclusive)
                tagX += AddTag(card, "EXCLUSIVE", Color.FromArgb(162, 87, 237), tagX, tagY) + 4;
            card.Controls.AddRange(new Control[] { dot, lblName, lblInfo });
            void SelectThis(object s, EventArgs e)
            {
                SaveCurrentAchievement();
                SelectAchievement(ach);
            }

            card.Click += SelectThis;
            lblName.Click += SelectThis;
            lblInfo.Click += SelectThis;
            dot.Click += SelectThis;
            return card;
        }

        private int AddTag(Panel card, string text, Color color, int x, int y)
        {
            var tag = new Label
            {
                Text = text,
                Font = FnTag,
                ForeColor = CBg,
                BackColor = color,
                AutoSize = false,
                Height = 14,
                Location = new Point(x, y),
                TextAlign = ContentAlignment.MiddleCenter,
                Padding = new Padding(3, 0, 3, 0)
            };
            using (var g = tag.CreateGraphics())
                tag.Width = (int)g.MeasureString(text, FnTag).Width + 8;
            card.Controls.Add(tag);
            return tag.Width;
        }

        private void SelectAchievement(Achievement ach)
        {
            _currentAch = ach;
            _achNoSel.Visible = false;
            _achEditViewport.Visible = true;
            LoadAchievementToEditor(ach);
            _achEditViewport.AutoScrollPosition = new Point(0, 0);
            _achDirty = false;
            UpdateDirtyUi();
            BuildAchievementList(); // refresh card highlight
        }

        // =========================================================================
        // Achievement editor (right panel)
        // =========================================================================
        private void BuildAchievementEditor()
        {
            _achEditContent.Controls.Clear();
            int y = 10;
            int lw = 160;
            int iw = 260;
            int lx = 10;
            int ix = lx + lw + 6;
            // Helper lambdas
            Action<string> AddSecHdr = title =>
            {
                var d = new Label
                {
                    BackColor = CDiv,
                    Height = 1,
                    AutoSize = false,
                    Left = lx,
                    Top = y,
                    Width = 460
                };
                _achEditContent.Controls.Add(d);
                y += 5;
                var h = new Label
                {
                    Text = title,
                    Font = FnSec,
                    ForeColor = CLnk,
                    BackColor = CBg,
                    AutoSize = true,
                    Left = lx,
                    Top = y
                };
                _achEditContent.Controls.Add(h);
                y += 24;
            };
            Func<string, Control, Control> AddRow = (labelText, ctrl) =>
            {
                var lbl = OSWControls.MkFieldLbl(labelText);
                lbl.SetBounds(lx, y + 4, lw, 18);
                _achEditContent.Controls.Add(lbl);
                ctrl.SetBounds(ix, y, iw, ctrl.Height);
                _achEditContent.Controls.Add(ctrl);
                y += Math.Max(ctrl.Height, 22) + 4;
                return ctrl;
            };
            // ── Identity ──────────────────────────────────────────────────────────
            AddSecHdr("IDENTITY");
            _txtAchName = OSWControls.MkInput();
            AddRow("Name", _txtAchName);
            _cboPlatform = OSWControls.MkCombo(new object[] { "Any", "Twitch", "YouTube", "Kick" });
            AddRow("Platform", _cboPlatform);
            _cboCat = OSWControls.MkCombo(Enum.GetNames(typeof(Category)).Cast<object>().ToArray());
            _cboCat.SelectedIndexChanged += (s, e) =>
            {
                if (!_achLoading)
                    ApplyCategoryHints();
            };
            AddRow("Category", _cboCat);
            // ── Match Mode row ────────────────────────────────────────────────
            _cboMatchMode = OSWControls.MkCombo(new object[] { "Exact", "Contains", "ContainsAny", "ContainsAll" });
            _lblMatchModeRow = OSWControls.MkFieldLbl("Match Mode");
            _lblMatchModeRow.SetBounds(lx, y + 4, lw, 18);
            _achEditContent.Controls.Add(_lblMatchModeRow);
            _cboMatchMode.SetBounds(ix, y, iw, _cboMatchMode.Height);
            _achEditContent.Controls.Add(_cboMatchMode);
            y += Math.Max(_cboMatchMode.Height, 22) + 4;
            // ── Qualifier row with help blurb ─────────────────────────────────
            _lblQualifierRow = OSWControls.MkFieldLbl("Qualifier / Filter");
            _lblQualifierRow.SetBounds(lx, y + 4, lw, 18);
            _achEditContent.Controls.Add(_lblQualifierRow);
            _txtQualifier = OSWControls.MkInput();
            _txtQualifier.SetBounds(ix, y, iw, _txtQualifier.Height);
            _achEditContent.Controls.Add(_txtQualifier);
            y += Math.Max(_txtQualifier.Height, 22) + 2;
            // Help blurb directly under the qualifier input
            _lblQualifierHelp = new Label
            {
                Font = FnH,
                ForeColor = CDim,
                BackColor = CBg,
                AutoSize = false,
                Width = iw + 40
            };
            _lblQualifierHelp.SetBounds(ix, y, iw + 40, 32);
            _achEditContent.Controls.Add(_lblQualifierHelp);
            y += 34;
            // ── Threshold row with help blurb ─────────────────────────────────
            var lblThresholdRow = OSWControls.MkFieldLbl("Threshold");
            lblThresholdRow.SetBounds(lx, y + 4, lw, 18);
            _achEditContent.Controls.Add(lblThresholdRow);
            _txtThreshold = OSWControls.MkInput();
            _txtThreshold.SetBounds(ix, y, iw, _txtThreshold.Height);
            _achEditContent.Controls.Add(_txtThreshold);
            y += Math.Max(_txtThreshold.Height, 22) + 2;
            _lblThresholdHelp = new Label
            {
                Font = FnH,
                ForeColor = CDim,
                BackColor = CBg,
                AutoSize = false,
                Width = iw + 40
            };
            _lblThresholdHelp.SetBounds(ix, y, iw + 40, 18);
            _achEditContent.Controls.Add(_lblThresholdHelp);
            y += 22;
            // ── Behaviour ─────────────────────────────────────────────────────────
            AddSecHdr("BEHAVIOUR");
            _chkRepeatable = OSWControls.MkCheck("Repeatable (award at each threshold multiple)");
            _chkRepeatable.SetBounds(ix, y, iw + 20, 24);
            _achEditContent.Controls.Add(_chkRepeatable);
            y += 28;
            _pnlRepeat = new Panel
            {
                BackColor = CBg,
                Height = 60
            };
            _pnlRepeat.SetBounds(ix, y, iw, 60);
            var lblSA = OSWControls.MkFieldLbl("Start At");
            lblSA.SetBounds(0, 4, 80, 18);
            _txtStartAt = OSWControls.MkInput();
            _txtStartAt.SetBounds(85, 2, 80, 24);
            var lblST = OSWControls.MkFieldLbl("Stop At");
            lblST.SetBounds(0, 34, 80, 18);
            _txtStopAt = OSWControls.MkInput();
            _txtStopAt.SetBounds(85, 32, 80, 24);
            _pnlRepeat.Controls.AddRange(new Control[] { lblSA, _txtStartAt, lblST, _txtStopAt });
            _achEditContent.Controls.Add(_pnlRepeat);
            y += 68;
            _chkRepeatable.CheckedChanged += (s, e) =>
            {
                if (!_achLoading)
                    _pnlRepeat.Visible = _chkRepeatable.Checked;
            };
            // ── Points ────────────────────────────────────────────────────────────
            AddSecHdr("POINTS");
            _txtPoints = OSWControls.MkInput();
            AddRow("Point Value", _txtPoints);
            _chkMultiplier = OSWControls.MkCheck("Enable Multiplier");
            _chkMultiplier.SetBounds(ix, y, iw, 24);
            _achEditContent.Controls.Add(_chkMultiplier);
            y += 28;
            _pnlMult = new Panel
            {
                BackColor = CBg,
                Height = 60
            };
            _pnlMult.SetBounds(ix, y, iw, 60);
            var lblMT = OSWControls.MkFieldLbl("Multiplier Threshold");
            lblMT.SetBounds(0, 4, 140, 18);
            _txtMultThresh = OSWControls.MkInput();
            _txtMultThresh.SetBounds(145, 2, 80, 24);
            var lblFact = OSWControls.MkFieldLbl("Multiplier Factor");
            lblFact.SetBounds(0, 34, 140, 18);
            _txtFactor = OSWControls.MkInput();
            _txtFactor.SetBounds(145, 32, 80, 24);
            _pnlMult.Controls.AddRange(new Control[] { lblMT, _txtMultThresh, lblFact, _txtFactor });
            _achEditContent.Controls.Add(_pnlMult);
            y += 68;
            _chkMultiplier.CheckedChanged += (s, e) =>
            {
                if (!_achLoading)
                    _pnlMult.Visible = _chkMultiplier.Checked;
            };
            _chkHype = OSWControls.MkCheck("Double points during Hype Train");
            _chkHype.SetBounds(ix, y, iw + 20, 24);
            _achEditContent.Controls.Add(_chkHype);
            y += 28;
            _chkExclusive = OSWControls.MkCheck("Exclusive (first claimer only)");
            _chkExclusive.SetBounds(ix, y, iw + 20, 24);
            _achEditContent.Controls.Add(_chkExclusive);
            y += 28;
            // ── Custom Message ────────────────────────────────────────────────────
            AddSecHdr("CUSTOM CHAT MESSAGE");
            var hintMsg = new Label
            {
                Text = "Tokens: {user} {achievement} {points} {platform} {total} {qualifier}",
                Font = FnH,
                ForeColor = CDim,
                BackColor = CBg,
                AutoSize = true,
                Left = ix,
                Top = y
            };
            _achEditContent.Controls.Add(hintMsg);
            y += 18;
            _txtCustomMsg = new TextBox
            {
                BackColor = CIn,
                ForeColor = CTxt,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Fn,
                Multiline = true,
                Height = 54,
                ScrollBars = ScrollBars.Vertical
            };
            _txtCustomMsg.SetBounds(ix, y, iw, 54);
            _achEditContent.Controls.Add(_txtCustomMsg);
            y += 60;
            // Notes field
            AddSecHdr("PRIVATE NOTES");
            _txtAchNotes = new TextBox
            {
                BackColor = CIn,
                ForeColor = CTxt,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Fn,
                Multiline = true,
                Height = 46,
                ScrollBars = ScrollBars.Vertical
            };
            _txtAchNotes.SetBounds(ix, y, iw, 46);
            _achEditContent.Controls.Add(_txtAchNotes);
            var lblNotesHint = new Label
            {
                Text = "Private — never shown in chat",
                Font = FnH,
                ForeColor = CDim,
                BackColor = CBg,
                AutoSize = true,
                Left = ix,
                Top = y + 50
            };
            _achEditContent.Controls.Add(lblNotesHint);
            y += 72;
            // ── Time Gate ─────────────────────────────────────────────────────────
            AddSecHdr("TIME GATE");
            _chkTimeGated = OSWControls.MkCheck("Enable Time Gate");
            _chkTimeGated.SetBounds(ix, y, iw, 24);
            _achEditContent.Controls.Add(_chkTimeGated);
            y += 28;
            _pnlGate = new Panel
            {
                BackColor = CBg
            };
            _pnlGate.SetBounds(ix, y, iw + 60, 200);
            _rdDateWindow = new RadioButton
            {
                Text = "Date Window",
                ForeColor = CTxt,
                BackColor = CBg,
                AutoSize = true,
                Location = new Point(0, 0)
            };
            _rdStreamEvent = new RadioButton
            {
                Text = "Stream Event",
                ForeColor = CTxt,
                BackColor = CBg,
                AutoSize = true,
                Location = new Point(0, 22)
            };
            _pnlDateFields = new Panel
            {
                BackColor = CBg,
                Height = 48
            };
            _pnlDateFields.SetBounds(0, 46, iw, 48);
            var lblStart = OSWControls.MkFieldLbl("Start Date");
            lblStart.SetBounds(0, 4, 90, 18);
            var lblEnd = OSWControls.MkFieldLbl("End Date");
            lblEnd.SetBounds(0, 28, 90, 18);
            // Reuse _txtStartAt/_txtStopAt for gate dates when date window is selected
            var txtGateStart = OSWControls.MkInput();
            txtGateStart.SetBounds(94, 2, 140, 24);
            var txtGateEnd = OSWControls.MkInput();
            txtGateEnd.SetBounds(94, 26, 140, 24);
            txtGateStart.Tag = "gatestart";
            txtGateEnd.Tag = "gateend";
            _pnlDateFields.Controls.AddRange(new Control[] { lblStart, txtGateStart, lblEnd, txtGateEnd });
            _pnlEventChecks = new Panel
            {
                BackColor = CBg,
                Height = 70
            };
            _pnlEventChecks.SetBounds(0, 46, iw, 70);
            _chkGateHypeTrain = OSWControls.MkCheck("Hype Train active");
            _chkGateHypeTrain.Location = new Point(0, 0);
            _chkGateGiftBomb = OSWControls.MkCheck("Gift Bomb active");
            _chkGateGiftBomb.Location = new Point(0, 24);
            _pnlEventChecks.Controls.AddRange(new Control[] { _chkGateHypeTrain, _chkGateGiftBomb });
            _chkGateHidden = OSWControls.MkCheck("Hidden until gate opens");
            _chkGateHidden.SetBounds(0, 120, iw, 24);
            var lblGateProgress = OSWControls.MkFieldLbl("Progress on close");
            lblGateProgress.SetBounds(0, 150, 130, 18);
            _cboGateProgress = OSWControls.MkCombo(new object[] { "Freeze", "Resume", "Reset" });
            _cboGateProgress.SetBounds(134, 148, 120, 24);
            _pnlGate.Controls.AddRange(new Control[] { _rdDateWindow, _rdStreamEvent, _pnlDateFields, _pnlEventChecks, _chkGateHidden, lblGateProgress, _cboGateProgress });
            _achEditContent.Controls.Add(_pnlGate);
            _rdDateWindow.CheckedChanged += (s, e) =>
            {
                if (!_achLoading)
                {
                    _pnlDateFields.Visible = _rdDateWindow.Checked;
                    _pnlEventChecks.Visible = !_rdDateWindow.Checked;
                }
            };
            _rdStreamEvent.CheckedChanged += (s, e) =>
            {
                if (!_achLoading)
                {
                    _pnlEventChecks.Visible = _rdStreamEvent.Checked;
                    _pnlDateFields.Visible = !_rdStreamEvent.Checked;
                }
            };
            _chkTimeGated.CheckedChanged += (s, e) =>
            {
                if (!_achLoading)
                    _pnlGate.Visible = _chkTimeGated.Checked;
            };
            y += 210;
            // Size the inner panel
            _achEditContent.Height = y + 20;
            _achEditContent.Width = 480;
            _achEditViewport.AutoScrollMinSize = new Size(0, y + 20);
            WireDirtyTrackingRecursive(_achEditContent);
        }

        private void WireDirtyTrackingRecursive(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                // Recurse into panels / group boxes — most fields live inside
                // _pnlRepeat, _pnlMult, _pnlGate, _pnlDateFields, _pnlEventChecks.
                if (c.HasChildren)
                    WireDirtyTrackingRecursive(c);
                // TextBox — fires on every keystroke. Covers Name, Notes, Qualifier,
                // Threshold, Points, StartAt, StopAt, MultThresh, Factor, CustomMsg,
                // and the date gate fields.
                if (c is TextBox tb)
                {
                    tb.TextChanged += (s, e) => MarkAchDirty();
                }
                // ComboBox — platform, category, match mode, gate progress mode
                else if (c is ComboBox cb)
                {
                    cb.SelectedIndexChanged += (s, e) => MarkAchDirty();
                    cb.TextChanged += (s, e) => MarkAchDirty();
                }
                // CheckBox — repeatable, multiplier, hype, exclusive, time-gated,
                // gate-hidden, hype-train gate, gift-bomb gate
                else if (c is CheckBox chk)
                {
                    chk.CheckedChanged += (s, e) => MarkAchDirty();
                }
                // RadioButton — date-window vs stream-event gate type
                else if (c is RadioButton rb)
                {
                    rb.CheckedChanged += (s, e) => MarkAchDirty();
                }
            }
        }

        private void LoadAchievementToEditor(Achievement a)
        {
            if (a == null)
                return;
            _achLoading = true;
            _txtAchName.Text = a.Name ?? "";
            _txtAchNotes.Text = a.Notes ?? "";
            _txtQualifier.Text = a.Qualifier ?? "";
            _txtThreshold.Text = a.Threshold.ToString();
            _txtPoints.Text = a.PointValue.ToString();
            _txtCustomMsg.Text = a.CustomChatMessage ?? "";
            _txtStartAt.Text = a.StartThreshold.ToString();
            _txtStopAt.Text = a.MaxThreshold.ToString();
            _txtMultThresh.Text = a.MultiplierThreshold.ToString();
            _txtFactor.Text = a.MultiplierFactor.ToString();
            SetComboValue(_cboPlatform, a.Platform ?? "Any");
            SetComboValue(_cboCat, a.Category.ToString());
            SetComboValue(_cboMatchMode, a.QualifierMatchMode.ToString());
            _chkRepeatable.Checked = a.IsIncremental;
            _chkMultiplier.Checked = a.UseMultiplier;
            _chkHype.Checked = a.DoubleOnHype;
            _chkExclusive.Checked = a.IsExclusive;
            _chkTimeGated.Checked = a.IsTimeGated;
            _chkGateHidden.Checked = a.GateHidden;
            // Gate type
            _rdDateWindow.Checked = a.GateType == GateType.DateWindow;
            _rdStreamEvent.Checked = a.GateType == GateType.StreamEvent;
            // Gate value
            if (a.GateType == GateType.DateWindow && !string.IsNullOrEmpty(a.GateValue))
            {
                var parts = a.GateValue.Split(':');
                var txtGs = _pnlDateFields.Controls.OfType<TextBox>().FirstOrDefault(t => t.Tag?.ToString() == "gatestart");
                var txtGe = _pnlDateFields.Controls.OfType<TextBox>().FirstOrDefault(t => t.Tag?.ToString() == "gateend");
                if (txtGs != null)
                    txtGs.Text = parts.Length > 0 ? parts[0] : "";
                if (txtGe != null)
                    txtGe.Text = parts.Length > 1 ? parts[1] : "";
            }
            else if (a.GateType == GateType.StreamEvent && !string.IsNullOrEmpty(a.GateValue))
            {
                var events = a.GateValue.ToLowerInvariant();
                _chkGateHypeTrain.Checked = events.Contains("hypetrain");
                _chkGateGiftBomb.Checked = events.Contains("giftbomb");
            }

            SetComboValue(_cboGateProgress, a.GateProgressMode.ToString());
            // Show/hide sub-panels
            _pnlRepeat.Visible = a.IsIncremental;
            _pnlMult.Visible = a.UseMultiplier;
            _pnlGate.Visible = a.IsTimeGated;
            _pnlDateFields.Visible = a.GateType == GateType.DateWindow;
            _pnlEventChecks.Visible = a.GateType == GateType.StreamEvent;
            ApplyCategoryHints();
            _achLoading = false;
        }

        private void SaveCurrentAchievement()
        {
            if (_currentAch == null || _achLoading)
                return;
            _currentAch.Name = _txtAchName.Text.Trim();
            _currentAch.Notes = _txtAchNotes.Text.Trim();
            _currentAch.Qualifier = _txtQualifier.Text.Trim();
            _currentAch.CustomChatMessage = _txtCustomMsg.Text.Trim();
            int.TryParse(_txtThreshold.Text, out int thr);
            _currentAch.Threshold = thr;
            int.TryParse(_txtPoints.Text, out int pts);
            _currentAch.PointValue = pts;
            int.TryParse(_txtStartAt.Text, out int sa);
            _currentAch.StartThreshold = sa;
            int.TryParse(_txtStopAt.Text, out int so);
            _currentAch.MaxThreshold = so;
            int.TryParse(_txtMultThresh.Text, out int mt);
            _currentAch.MultiplierThreshold = mt;
            double.TryParse(_txtFactor.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double mf);
            _currentAch.MultiplierFactor = mf;
            _currentAch.Platform = _cboPlatform.SelectedItem?.ToString() ?? "Any";
            Category cat;
            if (Enum.TryParse(_cboCat.SelectedItem?.ToString() ?? "", out cat))
                _currentAch.Category = cat;
            QualifierMatchMode qmm;
            if (Enum.TryParse(_cboMatchMode.SelectedItem?.ToString() ?? "", out qmm))
                _currentAch.QualifierMatchMode = qmm;
            _currentAch.IsIncremental = _chkRepeatable.Checked;
            _currentAch.UseMultiplier = _chkMultiplier.Checked;
            _currentAch.DoubleOnHype = _chkHype.Checked;
            _currentAch.IsExclusive = _chkExclusive.Checked;
            _currentAch.IsTimeGated = _chkTimeGated.Checked;
            _currentAch.GateHidden = _chkGateHidden.Checked;
            _currentAch.GateType = _rdDateWindow.Checked ? GateType.DateWindow : GateType.StreamEvent;
            GateProgressMode gpm;
            if (Enum.TryParse(_cboGateProgress.SelectedItem?.ToString() ?? "Freeze", out gpm))
                _currentAch.GateProgressMode = gpm;
            if (_currentAch.GateType == GateType.DateWindow)
            {
                var txtGs = _pnlDateFields.Controls.OfType<TextBox>().FirstOrDefault(t => t.Tag?.ToString() == "gatestart");
                var txtGe = _pnlDateFields.Controls.OfType<TextBox>().FirstOrDefault(t => t.Tag?.ToString() == "gateend");
                _currentAch.GateValue = $"{txtGs?.Text.Trim()}:{txtGe?.Text.Trim()}";
            }
            else
            {
                var parts = new List<string>();
                if (_chkGateHypeTrain.Checked)
                    parts.Add("HypeTrain");
                if (_chkGateGiftBomb.Checked)
                    parts.Add("GiftBomb");
                _currentAch.GateValue = string.Join(",", parts);
            }

            // v3.3.0 public: clear dirty flag after commit so the Save button
            // disables and the indicator goes away.
            _achDirty = false;
            UpdateDirtyUi();
        }

        private void MarkAchDirty()
        {
            if (_achLoading || _currentAch == null)
                return;
            if (_achDirty)
                return; // already dirty, no need to rerun UI update
            _achDirty = true;
            UpdateDirtyUi();
        }

        private void UpdateDirtyUi()
        {
            if (_btnSaveAch == null)
                return;
            bool canSave = _currentAch != null && _achDirty;
            _btnSaveAch.Enabled = canSave;
            if (_lblAchDirty != null)
                _lblAchDirty.Text = canSave ? "● Unsaved" : "";
        }

        private void ApplyCategoryHints()
        {
            if (_lblQualifierRow == null || _lblQualifierHelp == null || _lblThresholdHelp == null || _lblMatchModeRow == null)
                return;
            // Parse the current category selection. Falls back to ChatCount if
            // the combo somehow has no valid selection (shouldn't happen but
            // hint UI shouldn't crash the form if it does).
            Category cat = Category.ChatCount;
            string sel = _cboCat.SelectedItem?.ToString();
            if (!string.IsNullOrEmpty(sel))
            {
                Category parsed;
                if (Enum.TryParse(sel, out parsed))
                    cat = parsed;
            }

            CategoryHint hint;
            if (!_categoryHints.TryGetValue(cat, out hint))
            {
                // No hint defined for this category — fall back to a neutral default
                hint = new CategoryHint
                {
                    FieldLabel = "Qualifier / Filter",
                    QualifierHelp = "",
                    ThresholdHelp = "",
                    UsesMatchMode = true,
                    HasQualifier = true
                };
            }

            // Update qualifier label + help blurb
            _lblQualifierRow.Text = hint.FieldLabel;
            _lblQualifierHelp.Text = hint.QualifierHelp ?? "";
            // When the category has no qualifier, grey the input to signal it's
            // ignored (rather than hiding it, which would shift layout and
            // confuse users who expect a consistent field set).
            _txtQualifier.Enabled = hint.HasQualifier;
            _txtQualifier.BackColor = hint.HasQualifier ? CIn : CPnl;
            // Update threshold help blurb (threshold field itself always applies)
            _lblThresholdHelp.Text = hint.ThresholdHelp ?? "";
            // Match Mode: grey out when the category doesn't use it. Leaves the
            // row visible so the layout doesn't jump, but makes clear it's
            // inactive for this category.
            _cboMatchMode.Enabled = hint.UsesMatchMode;
            _lblMatchModeRow.ForeColor = hint.UsesMatchMode ? CTxt : CDim;
        }
    }
}
