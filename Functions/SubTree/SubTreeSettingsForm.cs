// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Functions/SubTree/SubTreeSettingsForm.cs     Sub Tree v1.0.0
//
//  The Subscriber Christmas Tree Settings window.
//
//  HOW TO OPEN IT:
//    Action "Sub Tree - Settings" (no trigger), Execute C# Method →
//    OpenSettings. Run it by hand from Streamer.bot.
//
//  FLOW (same recipe as the GIF Battler window):
//    1. The engine hands this window a COPY of config.json.
//    2. The window edits the copy. Cancel throws it away.
//    3. Save & Close → the engine saves it and pushes the new look to
//       the overlay straight away.
//    The Roster tab's buttons (test sub, clear) act immediately; they
//    don't wait for Save.
//
//  LOOK:
//    Built from OSWTheme + OSWControls like every OSWTools window.
//
//  ADDING A SETTING LATER:
//    1) property + clamp in SubTreeConfig  2) a control in a Build…Tab
//    3) one line in LoadFromConfig and one in ReadControlsInto.
// ═══════════════════════════════════════════════════════════════════
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using OSWTools.Theme;
using OSWTools.Utilities;

namespace OSWTools.Functions.SubTree
{
    internal sealed class SubTreeSettingsForm : Form
    {
        /// <summary>Things the engine lends the window (lists and buttons that act right away).</summary>
        internal sealed class Tools
        {
            public string[]     Toppers;         // from the overlay's toppers.js, plus "none"
            public bool         OverlayLinked;   // has an overlay said hello this session?
            public Func<string> RosterSummary;
            public Action       AddTest;
            public Action       ClearTests;
            public Action       ClearRoster;
        }

        private const int FormW    = 640;
        private const int PadX     = 22;
        private const int ContentW = FormW - PadX * 2 - 24;   // 24 = room for a scrollbar
        private const int NumW     = 110;
        private const string DocsUrl = "https://osuphoenix.com";

        private static readonly string[] TabNames = { "Who's on the Tree", "Rotation", "Look", "Roster" };

        private static readonly string[][] ThemeChoices =
        {
            new[] { "Classic multicolor", "classic" },
            new[] { "Warm white",         "warm"    },
            new[] { "Icy blue",           "cool"    },
            new[] { "Brand colors",       "brand"   },
        };

        public SubTreeConfig Result { get; private set; }

        private readonly SubTreeConfig _cfg;
        private readonly string _configPath;
        private readonly Tools _tools;

        private TabControl _tabs;
        private readonly TabPage[] _pages = new TabPage[4];
        private Control _cur;
        private int _y;

        // Who
        private CheckBox _chkTwitch, _chkKick, _chkYouTube;
        private CheckBox _chkNew, _chkResub, _chkGifters, _chkRecipients;
        // Rotation
        private NumericUpDown _numEvery, _numJitter;
        private CheckBox _chkSpotlight, _chkCelebrate;
        // Look
        private ComboBox _cboTheme, _cboTopper;
        private NumericUpDown _numDensity, _numGlow, _numHalo, _numCore, _numTwinkle, _numTucked;
        // Roster
        private Label _lblRoster;

        private Button _btnSave, _btnCancel;

        public SubTreeSettingsForm(SubTreeConfig config, string configPath, Tools tools)
        {
            _cfg        = config ?? new SubTreeConfig();
            _configPath = configPath ?? "";
            _tools      = tools ?? new Tools();
            if (_tools.Toppers == null || _tools.Toppers.Length == 0)
                _tools.Toppers = new[] { "star", "santa", "tophat", "none" };

            Text = "Sub Tree - Settings";
            ClientSize = new Size(FormW, 640);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = OSWTheme.CBg;
            ForeColor = OSWTheme.CTxt;
            Font = OSWTheme.Fn;
            DoubleBuffered = true;

            BuildUi();
            LoadFromConfig();
        }

        // ── layout helpers (same as the GIF Battler window) ─────────────
        private T Place<T>(T control, int height) where T : Control
        {
            control.Left = PadX;
            control.Top = _y;
            control.Width = ContentW;
            control.Height = height;
            _cur.Controls.Add(control);
            _y += height;
            return control;
        }

        private void Gap(int pixels) { _y += pixels; }

        private Label Help(string text, int height)
        {
            var l = new Label
            {
                Text = text, Font = OSWTheme.FnH, ForeColor = OSWTheme.CDim,
                BackColor = Color.Transparent, AutoSize = false
            };
            return Place(l, height);
        }

        private void Section(string title)
        {
            Gap(10);
            Place(OSWControls.MkSecHdr(title), 22);
            Place(OSWControls.MkDivider(), 1);
            Gap(8);
        }

        private NumericUpDown Num(string label, decimal min, decimal max)
        {
            Place(OSWControls.MkFieldLbl(label), 18);
            var n = Place(OSWControls.MkSpinner(min, max, min), 26);
            n.Width = NumW;
            Gap(4);
            return n;
        }

        private CheckBox Check(string text)
        {
            return Place(OSWControls.MkCheck(text), 24);
        }

        private ComboBox Combo(string label, object[] items)
        {
            Place(OSWControls.MkFieldLbl(label), 18);
            var c = Place(OSWControls.MkCombo(items), 26);
            c.Width = 300;
            Gap(4);
            return c;
        }

        private Button Btn(string text, Color color, int width)
        {
            var b = OSWControls.MkBtn(text, color);
            b.UseMnemonic = false;
            b.Size = new Size(width, 30);
            b.Left = PadX;
            b.Top = _y;
            _cur.Controls.Add(b);
            return b;
        }

        private void NewPage(int index)
        {
            var pg = _pages[index];
            pg.AutoScroll = true;
            _cur = pg;
            _y = 8;
        }

        private void FinishPage(int index)
        {
            _pages[index].AutoScrollMinSize = new Size(0, _y + 16);
        }

        // ── building the window ─────────────────────────────────────────
        private void BuildUi()
        {
            _tabs = new TabControl { Dock = DockStyle.Fill, Font = OSWTheme.FnB, BackColor = OSWTheme.CBg };
            for (int i = 0; i < _pages.Length; i++)
            {
                var pg = new TabPage(TabNames[i]) { BackColor = OSWTheme.CBg, Padding = new Padding(0) };
                pg.Paint += OSWTheme.PaintWatermark;
                _pages[i] = pg;
                _tabs.TabPages.Add(pg);
            }

            // footer
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = OSWTheme.CPnl };
            footer.Paint += OSWTheme.PaintFooterGradient;
            var links = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight, AutoSize = true, BackColor = Color.Transparent,
                Anchor = AnchorStyles.Left | AnchorStyles.Top, Location = new Point(10, 16)
            };
            OSWControls.AddOswFooterLinks(links, DocsUrl);
            footer.Controls.Add(links);
            _btnSave = OSWControls.MkBtn("Save & Close", OSWTheme.CAcc);
            _btnSave.UseMnemonic = false;
            _btnSave.Size = new Size(140, 32);
            _btnSave.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            _btnSave.Click += OnSaveClick;
            _btnCancel = OSWControls.MkBtn("Cancel", OSWTheme.CIn);
            _btnCancel.Size = new Size(90, 32);
            _btnCancel.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            _btnCancel.DialogResult = DialogResult.Cancel;
            footer.Resize += (s, e) =>
            {
                int top = (footer.Height - _btnSave.Height) / 2;
                _btnSave.Location = new Point(footer.Width - _btnSave.Width - 14, top);
                _btnCancel.Location = new Point(_btnSave.Left - _btnCancel.Width - 8, top);
            };
            footer.Controls.Add(_btnSave);
            footer.Controls.Add(_btnCancel);

            // header
            var header = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = OSWTheme.CPnl };
            header.Paint += OSWTheme.PaintHeaderBg;
            header.Controls.Add(new Label
            {
                Text = "Subscriber Christmas Tree", Font = OSWTheme.FnT, ForeColor = OSWTheme.CTxt,
                BackColor = Color.Transparent, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter
            });
            header.Controls.Add(new PictureBox
            {
                ImageLocation = OSWTheme.LogoUrl, SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(52, 52), Location = new Point(10, 6), BackColor = Color.Transparent
            });

            // Fill first, then the edges: the last one added docks outermost.
            Controls.Add(_tabs);
            Controls.Add(footer);
            Controls.Add(header);

            BuildWhoTab();
            BuildRotationTab();
            BuildLookTab();
            BuildRosterTab();
        }

        private void BuildWhoTab()
        {
            NewPage(0);

            var saved = new Label
            {
                Text = "Saved to: " + _configPath, Font = OSWTheme.FnSm, ForeColor = OSWTheme.CDim,
                BackColor = Color.Transparent, AutoSize = false, AutoEllipsis = true
            };
            Place(saved, 18);
            string folder = "";
            try { folder = Path.GetDirectoryName(_configPath) ?? ""; } catch (Exception) { folder = ""; }
            if (folder.Length > 0)
            {
                var link = OSWControls.MkLink("Open settings folder", folder);
                link.Left = PadX; link.Top = _y;
                _cur.Controls.Add(link);
                _y += 22;
            }

            Section("PLATFORMS");
            _chkTwitch  = Check("Twitch subscribers");
            _chkKick    = Check("Kick subscribers");
            _chkYouTube = Check("YouTube members");

            Section("WHO EARNS A SPOT");
            _chkNew        = Check("New subs / new members");
            _chkResub      = Check("Resubs / member milestones");
            _chkGifters    = Check("People who gift subs or memberships");
            _chkRecipients = Check("People who receive a gifted sub or membership");
            Gap(6);
            Help("Everyone is always recorded, even when a box is off. Turning a box back on brings those people "
                 + "back onto the tree. Anonymous gifts are skipped (there's no one to show).", 48);

            FinishPage(0);
        }

        private void BuildRotationTab()
        {
            NewPage(1);

            Section("SWAPPING ORNAMENTS");
            Help("Only happens when more people are on the roster than the tree has slots. "
                 + "Each slot keeps its own timer, so ornaments swap one at a time, not all together.", 34);
            _numEvery  = Num("Each ornament stays at least (seconds)", 3, 600);
            _numJitter = Num("Plus up to this many random extra seconds", 0, 600);
            Help("Needs the \"Sub Tree - Rotate\" timer running (every 2 seconds).", 20);

            Section("NEW EVENTS");
            _chkSpotlight = Check("Put people on the tree right away when they sub, resub or gift");
            Help("They take an empty slot, or replace someone. If they're already showing, their ornament bounces.", 34);
            _chkCelebrate = Check("Flash the lights and celebrate the topper");
            Help("A gift bomb only flashes once.", 20);

            FinishPage(1);
        }

        private void BuildLookTab()
        {
            NewPage(2);

            Section("LIGHTS");
            _cboTheme   = Combo("Color theme", ThemeChoices.Select(c => (object)c[0]).ToArray());
            _numDensity = Num("Bulbs lit (%)", 30, 100);
            _numGlow    = Num("Glow size (default 20)", 5, 40);
            _numHalo    = Num("Halo strength % (default 150)", 0, 250);
            _numCore    = Num("Bulb size (default 20)", 10, 60);
            _numTwinkle = Num("Twinkle speed % (100 = normal)", 25, 300);

            Section("TREE");
            _cboTopper = Combo("Topper", _tools.Toppers.Select(t => (object)Pretty(t)).ToArray());
            if (!_tools.OverlayLinked)
                Help("Open the overlay once so this list shows every topper it has.", 20);
            _numTucked = Num("Tucked ornament brightness (%)", 50, 100);
            Help("Tucked ornaments sit deeper in the tree, behind the branch tips.", 20);

            FinishPage(2);
        }

        private void BuildRosterTab()
        {
            NewPage(3);

            Section("THIS SEASON");
            _lblRoster = new Label
            {
                Font = OSWTheme.FnB, ForeColor = OSWTheme.CPrev, BackColor = Color.Transparent, AutoSize = false
            };
            Place(_lblRoster, 40);
            RefreshRoster();

            Section("TESTING");
            Help("Test subscribers are pretend people. They show on the tree like real ones, "
                 + "but they're never saved and vanish when Streamer.bot restarts.", 34);
            var add = Btn("Add a test subscriber", OSWTheme.CIn, 190);
            add.Click += (s, e) => { Run(_tools.AddTest); };
            var rem = Btn("Remove test subscribers", OSWTheme.CIn, 190);
            rem.Left = PadX + 200;
            rem.Click += (s, e) => { Run(_tools.ClearTests); };
            _y += 40;

            Section("NEW SEASON");
            Help("Removes everyone from the roster and empties the tree. The old list is kept as "
                 + "roster.json.bak in the settings folder, but only until the next sub comes in.", 34);
            var clear = Btn("Clear the roster...", OSWTheme.CAcc, 190);
            clear.Click += (s, e) =>
            {
                var answer = MessageBox.Show(this,
                    "Remove everyone from the Sub Tree roster and empty the tree?",
                    "Clear roster", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (answer == DialogResult.Yes) Run(_tools.ClearRoster);
            };
            _y += 40;

            FinishPage(3);
        }

        // ── config <-> controls ─────────────────────────────────────────
        private void LoadFromConfig()
        {
            _chkTwitch.Checked     = _cfg.TwitchEnabled;
            _chkKick.Checked       = _cfg.KickEnabled;
            _chkYouTube.Checked    = _cfg.YouTubeEnabled;
            _chkNew.Checked        = _cfg.IncludeNewSubs;
            _chkResub.Checked      = _cfg.IncludeResubs;
            _chkGifters.Checked    = _cfg.IncludeGifters;
            _chkRecipients.Checked = _cfg.IncludeGiftRecipients;

            SetNum(_numEvery,  _cfg.RotateEverySeconds);
            SetNum(_numJitter, _cfg.RotateJitterSeconds);
            _chkSpotlight.Checked = _cfg.SpotlightOnEvent;
            _chkCelebrate.Checked = _cfg.Celebrate;

            int t = Array.FindIndex(ThemeChoices, c => c[1] == _cfg.LightTheme);
            _cboTheme.SelectedIndex = t >= 0 ? t : 0;
            SetNum(_numDensity, _cfg.LightDensityPercent);
            SetNum(_numGlow,    _cfg.GlowSize);
            SetNum(_numHalo,    _cfg.HaloPercent);
            SetNum(_numCore,    _cfg.CoreSize);
            SetNum(_numTwinkle, _cfg.TwinkleSpeedPercent);

            int tp = Array.IndexOf(_tools.Toppers, _cfg.Topper);
            _cboTopper.SelectedIndex = tp >= 0 ? tp : 0;
            SetNum(_numTucked, _cfg.TuckedBrightnessPercent);
        }

        private void ReadControlsInto(SubTreeConfig c)
        {
            c.TwitchEnabled         = _chkTwitch.Checked;
            c.KickEnabled           = _chkKick.Checked;
            c.YouTubeEnabled        = _chkYouTube.Checked;
            c.IncludeNewSubs        = _chkNew.Checked;
            c.IncludeResubs         = _chkResub.Checked;
            c.IncludeGifters        = _chkGifters.Checked;
            c.IncludeGiftRecipients = _chkRecipients.Checked;

            c.RotateEverySeconds  = (int)_numEvery.Value;
            c.RotateJitterSeconds = (int)_numJitter.Value;
            c.SpotlightOnEvent    = _chkSpotlight.Checked;
            c.Celebrate           = _chkCelebrate.Checked;

            c.LightTheme          = ThemeChoices[Math.Max(0, _cboTheme.SelectedIndex)][1];
            c.LightDensityPercent = (int)_numDensity.Value;
            c.GlowSize            = (int)_numGlow.Value;
            c.HaloPercent         = (int)_numHalo.Value;
            c.CoreSize            = (int)_numCore.Value;
            c.TwinkleSpeedPercent = (int)_numTwinkle.Value;

            c.Topper                  = _tools.Toppers[Math.Max(0, _cboTopper.SelectedIndex)];
            c.TuckedBrightnessPercent = (int)_numTucked.Value;
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            ReadControlsInto(_cfg);
            Result = _cfg;
            DialogResult = DialogResult.OK;
            Close();
        }

        // ── small helpers ───────────────────────────────────────────────
        private void Run(Action a)
        {
            if (a == null) return;
            try { a(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Sub Tree", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            RefreshRoster();
        }

        private void RefreshRoster()
        {
            string s = "";
            try { s = _tools.RosterSummary != null ? _tools.RosterSummary() : ""; } catch (Exception) { }
            if (!_tools.OverlayLinked) s += (s.Length > 0 ? "\n" : "") + "Overlay not connected yet this session.";
            _lblRoster.Text = s.Length > 0 ? s : "Nobody yet.";
        }

        private static void SetNum(NumericUpDown n, int v)
        {
            n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, v));
        }

        private static string Pretty(string topper)
        {
            switch (topper)
            {
                case "star":   return "Star";
                case "santa":  return "Santa hat";
                case "tophat": return "Top hat";
                case "none":   return "No topper";
                default:       return topper.Length > 0 ? char.ToUpper(topper[0]) + topper.Substring(1) : topper;
            }
        }
    }
}
