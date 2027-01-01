// =============================================================================
// OSWTools — Functions/Achievements/Settings/AchievementSettingsForm.RedeemsTab.cs
//
// Tab 2: redeemables.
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
        // Tab 2: Redeemables
        // =========================================================================
        private void BuildRedeemsTab()
        {
            // Header panel
            var pnlHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 42,
                BackColor = CPnl
            };
            pnlHeader.Paint += OSWTheme.PaintHeaderBg;
            var btnAdd = OSWControls.MkBtn("+ Add", 4, 7, 90, 28);
            var btnRemove = OSWControls.MkBtn("Remove", 98, 7, 80, 28);
            btnRemove.BackColor = Color.FromArgb(100, 30, 20);
            pnlHeader.Controls.AddRange(new Control[] { btnAdd, btnRemove });
            // Log path bar
            var pnlLog = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 44,
                BackColor = CPnl
            };
            pnlLog.Paint += (s, e) => e.Graphics.DrawLine(new Pen(CDiv, 1), 0, 0, pnlLog.Width, 0);
            var lblPath = OSWControls.MkFieldLbl("Redeem log file:");
            lblPath.AutoSize = true;
            lblPath.Top = 13;
            lblPath.Left = 14;
            _txtRedeemLogPath = OSWControls.MkInput();
            _txtRedeemLogPath.Height = 24;
            _txtRedeemLogPath.Top = 10;
            var btnBrowse = OSWControls.MkBtn("Browse…", 0, 9, 80, 26);
            btnBrowse.Click += (_, __) =>
            {
                using (var dlg = new SaveFileDialog
                {
                    Title = "Select Redeem Log File",
                    Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
                    FileName = Path.GetFileName(_txtRedeemLogPath.Text ?? ""),
                    InitialDirectory = !string.IsNullOrWhiteSpace(_txtRedeemLogPath.Text) ? Path.GetDirectoryName(_txtRedeemLogPath.Text) : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                }

                )
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                        _txtRedeemLogPath.Text = dlg.FileName;
            };
            pnlLog.Controls.AddRange(new Control[] { lblPath, _txtRedeemLogPath, btnBrowse });
            pnlLog.Resize += (s, e) =>
            {
                int lx = lblPath.Right + 10;
                _txtRedeemLogPath.Left = lx;
                _txtRedeemLogPath.Width = pnlLog.Width - lx - btnBrowse.Width - 16;
                btnBrowse.Left = _txtRedeemLogPath.Right + 6;
            };
            pnlLog.HandleCreated += (s, e) =>
            {
                lblPath.Width = lblPath.PreferredWidth;
                int lx = lblPath.Right + 10;
                _txtRedeemLogPath.Left = lx;
                _txtRedeemLogPath.Width = pnlLog.Width - lx - btnBrowse.Width - 16;
                btnBrowse.Left = _txtRedeemLogPath.Right + 6;
            };
            // Grid
            _redeemSrc = new BindingSource
            {
                DataSource = _redeems
            };
            _redeemGrid = new DataGridView
            {
                DataSource = _redeemSrc,
                Dock = DockStyle.Fill,
                AutoGenerateColumns = false,
                AllowUserToAddRows = false,
                BackgroundColor = CPnl,
                GridColor = CDiv,
                BorderStyle = BorderStyle.None,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                Font = Fn,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersHeight = 32,
                RowTemplate =
                {
                    Height = 28
                },
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            };
            _redeemGrid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = CDiv,
                ForeColor = CLnk,
                Font = FnSec,
                SelectionBackColor = CDiv,
                SelectionForeColor = CLnk,
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Padding = new Padding(6, 0, 0, 0)
            };
            _redeemGrid.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = CPnl,
                ForeColor = CTxt,
                SelectionBackColor = OSWTheme.FC("#252525"),
                SelectionForeColor = CTxt,
                Padding = new Padding(4, 0, 0, 0)
            };
            _redeemGrid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = OSWTheme.FC("#1F1F1F"),
                ForeColor = CTxt,
                SelectionBackColor = OSWTheme.FC("#252525"),
                SelectionForeColor = CTxt,
                Padding = new Padding(4, 0, 0, 0)
            };
            _redeemGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Name", DataPropertyName = "Name", FillWeight = 35 });
            _redeemGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Cost (pts)", DataPropertyName = "Cost", FillWeight = 12 });
            _redeemGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Var Prefix", DataPropertyName = "VarPrefix", FillWeight = 28 });
            _redeemGrid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Log to File", DataPropertyName = "LogToFile", FillWeight = 15 });
            btnAdd.Click += (s, e) =>
            {
                _redeems.Add(new RedeemOption { Id = Guid.NewGuid().ToString(), Name = "NewRedeem", Cost = 0, VarPrefix = "PREFIX", LogToFile = false });
                _redeemSrc.ResetBindings(false);
            };
            btnRemove.Click += (s, e) =>
            {
                if (_redeemGrid.CurrentRow == null)
                    return;
                _redeems.Remove((RedeemOption)_redeemGrid.CurrentRow.DataBoundItem);
                _redeemSrc.ResetBindings(false);
            };
            _tabRedeems.Controls.Add(_redeemGrid);
            _tabRedeems.Controls.Add(pnlLog);
            _tabRedeems.Controls.Add(pnlHeader);
            _redeemGrid.Paint += (s, e) =>
            {
                if (_redeemGrid.Rows.Count == 0)
                    OSWTheme.PaintWatermark(_redeemGrid, e);
            };
            _redeemSrc.ListChanged += (s, e) => _redeemGrid.Invalidate();
        }
    }
}
