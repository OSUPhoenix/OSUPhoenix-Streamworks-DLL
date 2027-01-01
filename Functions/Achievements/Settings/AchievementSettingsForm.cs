// =============================================================================
// OSWTools — Functions/Achievements/Settings/AchievementSettingsForm.cs
//
// ★ NEW (SAS Phase 3, 2026-12-15): the Achievement System's settings window,
// moved out of the Streamer.bot script (it was ~2,270 of its lines). This
// file: fields, constructor, layout, load/save of every tab, small helpers.
// The tabs live in their own files (AchievementSettingsForm.*Tab.cs).
//
// WHAT CHANGED ON THE WAY IN (all marked ★ Phase 3):
//   • Visuals has THREE modes: OBS Premade, Custom, Streamworks Style Picker
//     (Style Picker shows an "Open Style Picker" button).
//   • "Create OBS Scene" works: the window is now handed a way to talk to
//     OBS (Hooks.ObsSendRaw). Before, it always said "OBS delegate not
//     configured".
//   • Settings tab: money currency (SasSettings.CurrencyCode) and the shared
//     stream settings ("save my place" timer + ask-when-offline popup).
//   • The title shows the real SAS version (it said "v3.0").
//
// LEARNING NOTE — why a "Hooks" object instead of passing CPH in
//   The window runs on its own thread (WinForms needs an STA thread). It
//   only needs two things from Streamer.bot: "send this to OBS" and "open
//   the style picker". Handing it exactly those two functions keeps the
//   window from depending on Streamer.bot at all, which also makes it easy
//   to open in a test with fake hooks.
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
    internal partial class AchievementSettingsForm : Form
    {
        // ── ★ Phase 3: what the window may ask Streamer.bot to do ─────────────────
        internal sealed class Hooks
        {
            /// <summary>Achievement System version shown in the title and Settings tab.</summary>
            public string SasVersion = "";
            /// <summary>OBS WebSocket request → raw JSON reply (CPH.ObsSendRaw). Null = no OBS.</summary>
            public Func<string, string, string> ObsSendRaw;
            /// <summary>Opens the Streamworks Style Picker. Returns null if it opened, else why not.</summary>
            public Func<string> OpenStylePicker;
            /// <summary>★ 2026-12-18: opens the Style Picker on the Leaderboard tab. Null if it opened, else why not.</summary>
            public Func<string> OpenLeaderboardPicker;
            /// <summary>The shared stream settings (timer + popup) to show; edited copy comes back in ResultStream.</summary>
            public StreamSessionConfig Stream;
        }

        // Visual modes as stored in SasSettings.VisualMode (strings, so old files keep working)
        internal const string ModePremade = "Premade";
        // ★ 2026-12-18: the "Leaderboard on screen" choices, in dropdown order.
        internal static readonly string[] LeaderboardModes =
            { AchievementLeaderboard.ModeOff, AchievementLeaderboard.ModeStreamworks, AchievementLeaderboard.ModePremade };
        internal const string ModeCustom = "Custom";
        internal const string ModeStylePicker = "StylePicker";   // ★ Phase 3

        private readonly Hooks _hooks;

        // ── Results ───────────────────────────────────────────────────────────────
        public List<Achievement> ResultAchievements { get; private set; }
        public List<RedeemOption> ResultRedeems { get; private set; }
        public SasSettings ResultSettings { get; private set; }
        public BotEliminatorData ResultExclusions { get; private set; }
        public StreamSessionConfig ResultStream { get; private set; }   // ★ Phase 3

        // ── Data ──────────────────────────────────────────────────────────────────
        private List<Achievement> _achievements;
        private List<RedeemOption> _redeems;
        private SasSettings _settings;
        private BotEliminatorData _initialExclusions;
        // ── Tab pages ─────────────────────────────────────────────────────────────
        private TabControl _tabs;
        private TabPage _tabAchievements, _tabRedeems, _tabVisuals, _tabSettings;
        // ── Achievements tab state ────────────────────────────────────────────────
        private Panel _achList, _achEditViewport, _achEditContent, _achNoSel;
        private TextBox _txtAchSearch;
        private Achievement _currentAch;
        private bool _achLoading;
        private bool _achInited;
        // v3.1.0 public: track unsaved editor changes so the Save button can enable
        // and the "● Unsaved" indicator can show. Set by any editor control change
        // while !_achLoading; cleared by SaveCurrentAchievement and LoadAchievementToEditor.
        private bool _achDirty;
        private Button _btnSaveAch;
        private Label _lblAchDirty;
        // Achievement field controls
        private TextBox _txtAchName, _txtAchNotes, _txtQualifier, _txtThreshold;
        private TextBox _txtPoints, _txtStartAt, _txtStopAt;
        private TextBox _txtMultThresh, _txtFactor, _txtCustomMsg;
        private ComboBox _cboPlatform, _cboCat, _cboMatchMode, _cboGateProgress;
        private CheckBox _chkRepeatable, _chkMultiplier, _chkHype, _chkExclusive;
        private CheckBox _chkTimeGated, _chkGateHypeTrain, _chkGateGiftBomb, _chkGateHidden;
        private RadioButton _rdDateWindow, _rdStreamEvent;
        private Panel _pnlRepeat, _pnlMult, _pnlGate, _pnlDateFields, _pnlEventChecks;
        private Panel _pnlTokenRef;
        private Label _lblQualifierRow, _lblQualifierHelp;
        private Label _lblThresholdHelp;
        private Label _lblMatchModeRow; // captured so we can grey it when inapplicable
        // ── Redeems tab state ─────────────────────────────────────────────────────
        private DataGridView _redeemGrid;
        private BindingSource _redeemSrc;
        private TextBox _txtRedeemLogPath;
        // ── Visuals tab state ─────────────────────────────────────────────────────
        private RadioButton _rbPremade, _rbCustom, _rbStylePicker;   // ★ Phase 3: + Style Picker
        private ComboBox _cboLeaderboard;                              // ★ 2026-12-18: Leaderboard on screen
        private TextBox _txtObsScene, _txtObsVideo, _txtObsBrowser, _txtObsTextName, _txtObsTextPoints;
        private TextBox _txtFileExclusive, _txtFileHype, _txtFileMulti, _txtFileStandard;
        private TextBox _txtScreenshotFolder;
        private CheckBox _chkScreenshots, _chkRunCustom;
        private Panel _pnlVisScroll, _pnlVisInner;
        private List<(Control lbl, Control inp, Control btn, string mode)> _visRows = new List<(Control, Control, Control, string)>();
        // ── Settings tab state ────────────────────────────────────────────────────
        private TextBox _txtExcludeTwitch, _txtExcludeYouTube, _txtExcludeKick;
        private CheckBox _chkNativePyramid, _chkOnlyOne;
        private CheckBox _chkDiscord;
        private TextBox _txtWebhook;
        // ── Theme ─────────────────────────────────────────────────────────────────
        // (Uses OSWTheme constants directly — form created in DLL context)
        private static readonly Color CBg = OSWTheme.CBg;
        private static readonly Color CPnl = OSWTheme.CPnl;
        private static readonly Color CIn = OSWTheme.CIn;
        private static readonly Color CDiv = OSWTheme.CDiv;
        private static readonly Color CAcc = OSWTheme.CAcc;
        private static readonly Color CTxt = OSWTheme.CTxt;
        private static readonly Color CDim = OSWTheme.CDim;
        private static readonly Color CLnk = OSWTheme.CLnk;
        private static readonly Color CPrev = OSWTheme.CPrev;
        private static readonly Font Fn = OSWTheme.Fn;
        private static readonly Font FnB = OSWTheme.FnB;
        private static readonly Font FnSm = OSWTheme.FnSm;
        private static readonly Font FnH = OSWTheme.FnH;
        private static readonly Font FnSec = OSWTheme.FnSec;
        private static readonly Font FnCrd = OSWTheme.FnCrd;
        private static readonly Font FnTag = OSWTheme.FnTag;
        private static readonly Font FnT = OSWTheme.FnT;
        // ── Const ─────────────────────────────────────────────────────────────────
        private const string PREMADE_SCENE = "[Alert] Achievements";
        private const string PREMADE_TXT_NAME = "[T] ACH Name";
        private const string PREMADE_TXT_PTS = "[T] ACH Points";
        private const string PREMADE_BROWSER = "[B] ACH Profile Pic";
        private const string PREMADE_VIDEO = "[V] Achievement";
        private const string DOCS_URL = "https://www.osuphoenix.com/docs/achievement-system-v4/";

        // =========================================================================
        public AchievementSettingsForm(List<Achievement> achievements, List<RedeemOption> redeems, SasSettings settings, BotEliminatorData exclusions, Hooks hooks = null)
        {
            _hooks = hooks ?? new Hooks();
            _obsDelegate = _hooks.ObsSendRaw;   // ★ Phase 3: "Create OBS Scene" finally has OBS to talk to
            _achievements = achievements ?? new List<Achievement>();
            _redeems = redeems ?? new List<RedeemOption>();
            _settings = settings ?? new SasSettings();
            _initialExclusions = exclusions ?? new BotEliminatorData();
            Text = "Achievement System — Settings";
            Width = 1100;
            Height = 820;
            MinimumSize = new Size(900, 700);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            BackColor = CBg;
            Font = Fn;
            DoubleBuffered = true;
            BuildLayout();
            LoadAllFromData();
            Shown += (s, e) =>
            {
                if (!_achInited)
                {
                    BuildAchievementList();
                    _achInited = true;
                }

                RefreshVisLayout();
            };
            Resize += (s, e) => RefreshVisLayout();
        }

        // =========================================================================
        // Layout
        // =========================================================================
        private void BuildLayout()
        {
            // ── Header ────────────────────────────────────────────────────────────
            var pnlHeader = new OSWHeader("Achievement System", 64, string.IsNullOrWhiteSpace(_hooks.SasVersion) ? "" : "v" + _hooks.SasVersion);   // [HEADER] style picker look (Theme/OSWHeader.cs)
            // ── Footer ────────────────────────────────────────────────────────────
            var pnlFooter = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 58,
                BackColor = CPnl
            };
            pnlFooter.Paint += OSWTheme.PaintFooterGradient;
            var fLinks = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                AutoSize = true,
                BackColor = Color.Transparent,
                Anchor = AnchorStyles.Left | AnchorStyles.Top,
                Location = new Point(10, 16)
            };
            OSWControls.AddOswFooterLinks(fLinks, DOCS_URL);
            pnlFooter.Controls.Add(fLinks);
            var btnSave = OSWControls.MkBtn("Save & Close", CAcc);
            btnSave.Size = new Size(140, 32);
            btnSave.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            btnSave.Click += (s, e) =>
            {
                CollectAllFromUI();
                ResultAchievements = _achievements;
                ResultRedeems = _redeems;
                ResultSettings = _settings;
                ResultStream = CollectStreamSettings();   // ★ Phase 3
                DialogResult = DialogResult.OK;
                Close();
            };
            pnlFooter.Resize += (s, e) => btnSave.Location = new Point(pnlFooter.Width - btnSave.Width - 14, (pnlFooter.Height - btnSave.Height) / 2);
            pnlFooter.Controls.Add(btnSave);
            // ── Tab control ───────────────────────────────────────────────────────
            _tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = FnB,
                BackColor = CBg
            };
            _tabAchievements = new TabPage("Achievements")
            {
                BackColor = CBg,
                Padding = new Padding(0)
            };
            _tabRedeems = new TabPage("Redeemables")
            {
                BackColor = CBg,
                Padding = new Padding(0)
            };
            _tabVisuals = new TabPage("Visuals")
            {
                BackColor = CBg,
                Padding = new Padding(0)
            };
            _tabSettings = new TabPage("Settings")
            {
                BackColor = CBg,
                Padding = new Padding(4)
            };
            _tabs.TabPages.Add(_tabAchievements);
            _tabs.TabPages.Add(_tabRedeems);
            _tabs.TabPages.Add(_tabVisuals);
            _tabs.TabPages.Add(_tabSettings);
            _tabs.SelectedIndexChanged += (s, e) =>
            {
                if (_tabs.SelectedTab == _tabAchievements && !_achInited)
                {
                    BuildAchievementList();
                    _achInited = true;
                }
            };
            BuildAchievementsTab();
            BuildRedeemsTab();
            BuildVisualsTab();
            BuildSettingsTab();
            Controls.Add(_tabs);
            Controls.Add(pnlFooter);
            Controls.Add(pnlHeader);
        }

        // =========================================================================
        // Load / Save all tabs
        // =========================================================================
        private void LoadAllFromData()
        {
            var s = _settings;
            // Visuals tab
            if (_rbPremade != null)
            {
                // ★ Phase 3: three modes. Anything unknown (or blank) reads as Custom, as before.
                string mode = s.VisualMode ?? "";
                _rbPremade.Checked = mode.Equals(ModePremade, StringComparison.OrdinalIgnoreCase);
                _rbStylePicker.Checked = mode.Equals(ModeStylePicker, StringComparison.OrdinalIgnoreCase);
                _rbCustom.Checked = !_rbPremade.Checked && !_rbStylePicker.Checked;
            }
            if (_cboLeaderboard != null)   // ★ 2026-12-18 ("never chosen" shows what the stream does today)
                _cboLeaderboard.SelectedIndex = Math.Max(0, Array.IndexOf(LeaderboardModes, AchievementLeaderboard.Mode(s)));

            if (_txtFileExclusive != null)
                _txtFileExclusive.Text = s.FileExclusive;
            if (_txtFileHype != null)
                _txtFileHype.Text = s.FileHype;
            if (_txtFileMulti != null)
                _txtFileMulti.Text = s.FileMultiplier;
            if (_txtFileStandard != null)
                _txtFileStandard.Text = s.FileStandard;
            if (_chkScreenshots != null)
                _chkScreenshots.Checked = s.ScreenshotEnabled;
            if (_txtScreenshotFolder != null)
                _txtScreenshotFolder.Text = s.ScreenshotFolder;
            if (_chkRunCustom != null)
                _chkRunCustom.Checked = s.RunCustomVisual;
            if (_txtObsScene != null)
                _txtObsScene.Text = s.ObsScene;
            if (_txtObsVideo != null)
                _txtObsVideo.Text = s.ObsVideoSource;
            if (_txtObsBrowser != null)
                _txtObsBrowser.Text = s.ObsBrowserSource;
            if (_txtObsTextName != null)
                _txtObsTextName.Text = s.ObsTextName;
            if (_txtObsTextPoints != null)
                _txtObsTextPoints.Text = s.ObsTextPoints;
            if (_chkDiscord != null)
                _chkDiscord.Checked = s.DiscordEnabled;
            if (_txtWebhook != null)
                _txtWebhook.Text = s.DiscordWebhook;
            // Sane defaults for custom source names
            if (_txtObsScene != null && string.IsNullOrWhiteSpace(_txtObsScene.Text))
                _txtObsScene.Text = PREMADE_SCENE;
            if (_txtObsVideo != null && string.IsNullOrWhiteSpace(_txtObsVideo.Text))
                _txtObsVideo.Text = PREMADE_VIDEO;
            if (_txtObsBrowser != null && string.IsNullOrWhiteSpace(_txtObsBrowser.Text))
                _txtObsBrowser.Text = PREMADE_BROWSER;
            if (_txtObsTextName != null && string.IsNullOrWhiteSpace(_txtObsTextName.Text))
                _txtObsTextName.Text = PREMADE_TXT_NAME;
            if (_txtObsTextPoints != null && string.IsNullOrWhiteSpace(_txtObsTextPoints.Text))
                _txtObsTextPoints.Text = PREMADE_TXT_PTS;
            // Redeems tab
            if (_txtRedeemLogPath != null)
                _txtRedeemLogPath.Text = s.RedeemLogPath;
            // Settings tab
            if (_chkNativePyramid != null)
                _chkNativePyramid.Checked = s.UseNativePyramid;
            if (_chkOnlyOne != null)
                _chkOnlyOne.Checked = s.OnlyOnePerMessage;
            // v3.0.0: Exclusion textboxes populated from BotEliminator data
            // (passed in via constructor), not from settings.json.
            if (_txtExcludeTwitch != null)
                _txtExcludeTwitch.Text = ListToText(_initialExclusions.Twitch);
            if (_txtExcludeYouTube != null)
                _txtExcludeYouTube.Text = ListToText(_initialExclusions.YouTube);
            if (_txtExcludeKick != null)
                _txtExcludeKick.Text = ListToText(_initialExclusions.Kick);
            // ★ Phase 3: money currency + shared stream settings
            LoadMoneyAndStreams();
            LoadFirstChatters();   // ★ 2026-12-17
        }

        // Convert a List<string> from BotEliminatorData into the newline-delimited
        // text the textboxes display. Filters blank entries for clean display.
        private static string ListToText(List<string> list)
        {
            if (list == null || list.Count == 0)
                return "";
            return string.Join(Environment.NewLine, list.Where(s => !string.IsNullOrWhiteSpace(s)));
        }

        // Reverse direction — split textbox content into a clean List<string>
        // matching what BotEliminator stores. Trim whitespace, drop blanks,
        // dedupe case-insensitively.
        private static List<string> TextToList(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();
            foreach (var line in raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string clean = ProfileHelper.CleanHandle(line);
                if (string.IsNullOrEmpty(clean))
                    continue;
                if (seen.Add(clean))
                    result.Add(clean);
            }

            return result;
        }

        private void CollectAllFromUI()
        {
            // Save current achievement if one is selected
            SaveCurrentAchievement();
            // Collect settings
            _settings.VisualMode = (_rbPremade != null && _rbPremade.Checked) ? ModePremade
                                 : (_rbStylePicker != null && _rbStylePicker.Checked) ? ModeStylePicker
                                 : ModeCustom;   // ★ Phase 3: third mode
            if (_cboLeaderboard != null && _cboLeaderboard.SelectedIndex >= 0)   // ★ 2026-12-18
                _settings.LeaderboardVisual = LeaderboardModes[_cboLeaderboard.SelectedIndex];
            _settings.RunCustomVisual = _chkRunCustom?.Checked ?? false;
            _settings.FileExclusive = _txtFileExclusive?.Text?.Trim() ?? "";
            _settings.FileHype = _txtFileHype?.Text?.Trim() ?? "";
            _settings.FileMultiplier = _txtFileMulti?.Text?.Trim() ?? "";
            _settings.FileStandard = _txtFileStandard?.Text?.Trim() ?? "";
            _settings.ScreenshotEnabled = _chkScreenshots?.Checked ?? false;
            _settings.ScreenshotFolder = _txtScreenshotFolder?.Text?.Trim() ?? "";
            _settings.DiscordEnabled = _chkDiscord?.Checked ?? false;
            _settings.DiscordWebhook = _txtWebhook?.Text?.Trim() ?? "";
            if (_rbPremade != null && _rbPremade.Checked)
            {
                _settings.ObsScene = PREMADE_SCENE;
                _settings.ObsVideoSource = PREMADE_VIDEO;
                _settings.ObsBrowserSource = PREMADE_BROWSER;
                _settings.ObsTextName = PREMADE_TXT_NAME;
                _settings.ObsTextPoints = PREMADE_TXT_PTS;
            }
            else
            {
                _settings.ObsScene = _txtObsScene?.Text?.Trim() ?? "";
                _settings.ObsVideoSource = _txtObsVideo?.Text?.Trim() ?? "";
                _settings.ObsBrowserSource = _txtObsBrowser?.Text?.Trim() ?? "";
                _settings.ObsTextName = _txtObsTextName?.Text?.Trim() ?? "";
                _settings.ObsTextPoints = _txtObsTextPoints?.Text?.Trim() ?? "";
            }

            _settings.RedeemLogPath = _txtRedeemLogPath?.Text?.Trim() ?? "";
            _settings.UseNativePyramid = _chkNativePyramid?.Checked ?? false;
            _settings.OnlyOnePerMessage = _chkOnlyOne?.Checked ?? false;
            _settings.CurrencyCode = SelectedCurrencyCode();   // ★ Phase 3
            CollectFirstChatters();   // ★ 2026-12-17
            // v3.0.0: Exclusion lists go to ResultExclusions (a BotEliminatorData)
            // instead of into _settings. The caller (ShowSettings) reads this and
            // persists via BotEliminatorManager.Save(), which writes to the
            // BotEliminator JSON shared with the BotEliminator UI.
            ResultExclusions = new BotEliminatorData
            {
                Twitch = TextToList(_txtExcludeTwitch?.Text),
                YouTube = TextToList(_txtExcludeYouTube?.Text),
                Kick = TextToList(_txtExcludeKick?.Text)
            };
            // Redeems — commit any in-progress grid edit
            _redeemGrid?.EndEdit();
        }

        // OBS delegate — ★ Phase 3: set from Hooks.ObsSendRaw in the constructor
        private Func<string, string, string> _obsDelegate;
        // =========================================================================
        // Utility helpers
        // =========================================================================
        private static void SetComboValue(ComboBox combo, string value)
        {
            if (combo == null || value == null)
                return;
            int idx = combo.Items.IndexOf(value);
            if (idx >= 0)
                combo.SelectedIndex = idx;
            else if (combo.Items.Count > 0)
                combo.SelectedIndex = 0;
        }

        private static void SetPlaceholder(TextBox txt, string placeholder)
        {
            txt.Text = placeholder;
            txt.ForeColor = OSWTheme.CDim;
            txt.Enter += (s, e) =>
            {
                if (txt.Text == placeholder)
                {
                    txt.Text = "";
                    txt.ForeColor = OSWTheme.CTxt;
                }
            };
            txt.Leave += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(txt.Text))
                {
                    txt.Text = placeholder;
                    txt.ForeColor = OSWTheme.CDim;
                }
            };
        }
    }
}
