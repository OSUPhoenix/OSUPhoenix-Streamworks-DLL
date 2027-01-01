// =============================================================================
// OSWTools — Functions/watchstreak/WatchStreakSettingsForm.cs
//
// NEW FILE. The Watch Streak settings window, plus lib.ShowWatchStreakSettings()
// which opens it. Styled with the DLL's existing OSWTheme colours and
// OSWControls builders, so it matches the other OSW tools.
//
// Three tabs:
//   General        — on/off, which platforms, crash grace window, Twitch share
//   Announcements  — when to post (Off / Automatic / Command / ChannelPoint),
//                    minimum streak to announce, leaderboard size
//   Messages       — every chat message, pre-filled with the defaults, each
//                    with a "Default" button to put the original text back
//
// LEARNING NOTE — why the form never touches CPH
//   WinForms windows must run on an "STA" thread, so ShowWatchStreakSettings
//   opens the form with StaThread.Run (Utilities/StaThread.cs). Streamer.bot's
//   CPH object is NOT safe to use from that other thread. So the form only
//   edits a WatchStreakConfig object in memory; saving to disk (plain file
//   I/O) is fine, and the logging happens after the window closes, back on
//   Streamer.bot's thread. Same rule the Achievement System follows.
//
// LEARNING NOTE — editing a COPY
//   The form gets a copy of the settings (CloneConfig). If the streamer
//   presses Cancel, the copy is thrown away and nothing changed. Only Save
//   hands the copy back to be stored.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Newtonsoft.Json;
using OSWTools.Functions.StreamSession;   // ★ 2026-12-13
using OSWTools.Functions.WatchStreak;
using OSWTools.Theme;
using OSWTools.Utilities;

namespace OSWTools
{
    public partial class OSWLib
    {
        /// <summary>
        /// Opens the Watch Streak settings window. Blocks until it's closed.
        /// Call from a Streamer.bot action you run by hand (or bind to a hotkey).
        /// </summary>
        public bool ShowWatchStreakSettings()
        {
            EnsureWatchStreakStarted();
            DpiHelper.EnsureDpiAware();

            // Read the platform status here, on Streamer.bot's thread.
            string status = DescribeWatchStreakPlatforms();
            WatchStreakConfig working = WatchStreakSettingsForm.CloneConfig(WatchStreakStore.GetConfig());
            StreamSessionConfig session = GetStreamSessionConfig();   // ★ 2026-12-13: shared stream settings (a copy)
            WatchStreakConfig result = null;
            StreamSessionConfig sessionResult = null;

            StaThread.Run(() =>
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var form = new WatchStreakSettingsForm(working, session, status))
                {
                    form.StartPosition = FormStartPosition.CenterScreen;
                    if (form.ShowDialog() == DialogResult.OK)
                    {
                        result = form.Result;
                        sessionResult = form.SessionResult;
                    }
                }
            });

            // Back on Streamer.bot's thread: safe to save and log.
            if (result != null)
            {
                WatchStreakStore.SaveConfig(result);
                if (sessionResult != null) SaveStreamSessionConfig(sessionResult);
                LogInfo("[WatchStreak] Settings saved. Announce mode: " + result.AnnounceMode + ".");
            }
            return true;
        }

        /// <summary>
        /// The shared tracker's status ("Stream #52 is live. Twitch: stream #42 (live)…")
        /// plus how many viewers each platform has. ★ 2026-12-13
        /// </summary>
        private string DescribeWatchStreakPlatforms()
        {
            string session = OSWStreamSession.DescribeStatus();
            string viewers = WatchStreakStore.Read(d =>
            {
                var parts = new List<string>();
                foreach (var plat in new[] { "twitch", "youtube", "kick" })
                {
                    int n = 0;
                    foreach (var v in d.Viewers.Values)
                        if (string.Equals(v.Platform, plat, StringComparison.OrdinalIgnoreCase)) n++;
                    parts.Add(PlatformDisplay(plat) + ": " + n + " viewers tracked");
                }
                return string.Join("   ", parts);
            });
            return session + Environment.NewLine + viewers;
        }
    }
}

namespace OSWTools.Functions.WatchStreak
{
    internal class WatchStreakSettingsForm : Form
    {
        /// <summary>The edited settings, set only when the streamer presses Save.</summary>
        public WatchStreakConfig Result { get; private set; }

        /// <summary>★ 2026-12-13: the edited SHARED stream settings (all OSW tools).</summary>
        public StreamSessionConfig SessionResult { get; private set; }

        private readonly WatchStreakConfig _cfg;
        private readonly StreamSessionConfig _session;
        private CheckBox _chkAskEnded;

        // General tab
        private CheckBox _chkEnabled, _chkTwitch, _chkYouTube, _chkKick;
        private CheckBox _chkTwitchShare, _chkAsBot, _chkAchievements;
        private NumericUpDown _numGrace;

        // Announcements tab
        private ComboBox _cmbMode;
        private NumericUpDown _numMinStreak, _numBoardSize;

        // Messages tab: one textbox per message, keyed by its config property name
        private readonly Dictionary<string, TextBox> _msgBoxes = new Dictionary<string, TextBox>();

        private const int Pad = 16;
        private const int FieldW = 600;

        public WatchStreakSettingsForm(WatchStreakConfig cfg, StreamSessionConfig session, string platformStatus)
        {
            _cfg = cfg ?? new WatchStreakConfig();
            _session = session ?? new StreamSessionConfig();

            Text            = "OSW Watch Streak — Settings";
            Width           = 700;
            Height          = 640;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox     = false;
            BackColor       = OSWTheme.CBg;
            ForeColor       = OSWTheme.CTxt;
            Font            = OSWTheme.Fn;

            // ── Header ──────────────────────────────────────────────────
            var header = new OSWHeader("Watch Streak", 56);   // [HEADER] style picker look (Theme/OSWHeader.cs)

            // ── Footer with Save / Cancel ───────────────────────────────
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 56 };
            footer.Paint += OSWTheme.PaintFooterGradient;
            var btnSave   = OSWControls.MkBtn("Save", OSWTheme.CAcc);
            var btnCancel = OSWControls.MkBtn("Cancel", OSWTheme.CDiv);
            btnSave.Size   = new Size(100, 32);
            btnCancel.Size = new Size(100, 32);
            btnCancel.Location = new Point(Width - 2 * 100 - 3 * Pad, 12);
            btnSave.Location   = new Point(Width - 100 - 2 * Pad, 12);
            btnSave.Click   += (s, e) => { Result = Collect(); SessionResult = CollectSession(); DialogResult = DialogResult.OK; Close(); };
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            footer.Controls.Add(btnSave);
            footer.Controls.Add(btnCancel);

            // ── Tabs ────────────────────────────────────────────────────
            var tabs = new TabControl { Dock = DockStyle.Fill, Font = OSWTheme.FnB };
            tabs.TabPages.Add(BuildGeneralTab(platformStatus));
            tabs.TabPages.Add(BuildAnnounceTab());
            tabs.TabPages.Add(BuildMessagesTab());

            // Order matters with Dock: Fill must be added FIRST so it takes
            // whatever space Top and Bottom leave.
            Controls.Add(tabs);
            Controls.Add(header);
            Controls.Add(footer);
        }

        // ═════════════════════════════════════════════════════════════════
        //  TABS
        // ═════════════════════════════════════════════════════════════════

        private TabPage BuildGeneralTab(string platformStatus)
        {
            var page = NewPage("General");
            int y = Pad;

            y = AddSection(page, "SYSTEM", y);
            _chkEnabled = AddCheck(page, "Watch Streak is on", _cfg.Enabled, ref y);

            y = AddSection(page, "PLATFORMS (each counts only its own streams)", y);
            _chkTwitch  = AddCheck(page, "Twitch",  _cfg.TwitchEnabled,  ref y);
            _chkYouTube = AddCheck(page, "YouTube", _cfg.YouTubeEnabled, ref y);
            _chkKick    = AddCheck(page, "Kick",    _cfg.KickEnabled,    ref y);

            // ★ 2026-12-13: these two are SHARED by every OSW tool (the
            // Achievement System's first chatters use the same stream).
            y = AddSection(page, "STREAMS (shared by all OSW tools)", y);
            _numGrace = AddSpinner(page, "Save viewers' place: if every platform is back on air within this many minutes, it's the same stream (up to 2880 = 48 h):",
                                   0, StreamSessionConfig.MaxGraceMinutes, _session.GraceMinutes, ref y);
            _chkAskEnded = AddCheck(page, "When every platform goes offline, ask me \"Did the stream end?\" (no answer = the timer decides)", _session.AskWhenStreamEnds, ref y);

            y = AddSection(page, "EXTRAS", y);
            _chkTwitchShare  = AddCheck(page, "Twitch: use Twitch's own streak number when a viewer shares a higher one", _cfg.UseTwitchShareValue, ref y);
            _chkAsBot        = AddCheck(page, "Send messages as the bot account", _cfg.SendAsBot, ref y);
            _chkAchievements = AddCheck(page, "Send streaks to the Achievement System", _cfg.SendToAchievements, ref y);

            y = AddSection(page, "STATUS", y);
            page.Controls.Add(new Label
            {
                Text = platformStatus ?? "", ForeColor = OSWTheme.CDim, Font = OSWTheme.FnSm,
                BackColor = Color.Transparent, AutoSize = true, Location = new Point(Pad, y)
            });
            return page;
        }

        private TabPage BuildAnnounceTab()
        {
            var page = NewPage("Announcements");
            int y = Pad;

            y = AddSection(page, "WHEN TO POST A VIEWER'S STREAK", y);
            page.Controls.Add(Field("Announce mode", Pad, y)); y += 20;

            // Shown to the streamer as friendly text; the index matches the enum order.
            _cmbMode = OSWControls.MkCombo(new object[]
            {
                "Off: never post (streaks still count, !streak still answers)",
                "Automatic: post the first time a viewer counts each stream",
                "Command: post only when the viewer types !streak",
                "Channel point: post only when the viewer redeems the reward"
            });
            _cmbMode.Width = FieldW;
            _cmbMode.Location = new Point(Pad, y);
            _cmbMode.SelectedIndex = (int)_cfg.AnnounceMode;
            page.Controls.Add(_cmbMode);
            y += 40;

            _numMinStreak = AddSpinner(page, "Only announce streaks of at least:", 1, 1000, _cfg.AnnounceMinStreak, ref y);

            y = AddSection(page, "LEADERBOARD", y);
            _numBoardSize = AddSpinner(page, "Number of viewers the leaderboard command shows:", 1, 10, _cfg.LeaderboardSize, ref y);
            return page;
        }

        private TabPage BuildMessagesTab()
        {
            var page = NewPage("Messages");
            page.AutoScroll = true;
            int y = Pad;

            page.Controls.Add(new Label
            {
                Text = "Tokens: {user} {streak} {best} {previous} {total} {leader} {leaderStreak} {platform}" + Environment.NewLine +
                       "Leaderboard only: {count} {rank}. Leave a box empty to use the default.",
                ForeColor = OSWTheme.CPrev, Font = OSWTheme.FnSm, BackColor = Color.Transparent,
                AutoSize = true, Location = new Point(Pad, y)
            });
            y += 40;

            AddMessage(page, "MsgStarted",   "First stream ever",                 _cfg.MsgStarted,   WatchStreakDefaults.MsgStarted,   ref y);
            AddMessage(page, "MsgContinued", "Streak went up",                    _cfg.MsgContinued, WatchStreakDefaults.MsgContinued, ref y);
            AddMessage(page, "MsgReset",     "Missed a stream, starting over",    _cfg.MsgReset,     WatchStreakDefaults.MsgReset,     ref y);
            AddMessage(page, "MsgTookLead",  "Just took #1",                      _cfg.MsgTookLead,  WatchStreakDefaults.MsgTookLead,  ref y);
            AddMessage(page, "MsgIsLeader",  "Still #1",                          _cfg.MsgIsLeader,  WatchStreakDefaults.MsgIsLeader,  ref y);
            AddMessage(page, "MsgStatus",    "!streak reply",                     _cfg.MsgStatus,    WatchStreakDefaults.MsgStatus,    ref y);
            AddMessage(page, "MsgNoStreak",  "!streak reply, no streak yet",      _cfg.MsgNoStreak,  WatchStreakDefaults.MsgNoStreak,  ref y);
            AddMessage(page, "MsgLeaderboardHeader", "Leaderboard header",        _cfg.MsgLeaderboardHeader, WatchStreakDefaults.MsgLeaderboardHeader, ref y);
            AddMessage(page, "MsgLeaderboardEntry",  "Leaderboard line (per viewer)", _cfg.MsgLeaderboardEntry, WatchStreakDefaults.MsgLeaderboardEntry, ref y);
            AddMessage(page, "MsgLeaderboardEmpty",  "Leaderboard, nobody yet",   _cfg.MsgLeaderboardEmpty,  WatchStreakDefaults.MsgLeaderboardEmpty,  ref y);
            return page;
        }

        // ═════════════════════════════════════════════════════════════════
        //  COLLECT: read every control back into a config object
        // ═════════════════════════════════════════════════════════════════

        private WatchStreakConfig Collect()
        {
            var c = CloneConfig(_cfg);
            c.Enabled             = _chkEnabled.Checked;
            c.TwitchEnabled       = _chkTwitch.Checked;
            c.YouTubeEnabled      = _chkYouTube.Checked;
            c.KickEnabled         = _chkKick.Checked;
            c.RestartGraceMinutes = (int)_numGrace.Value;   // kept in step with the shared setting
            c.UseTwitchShareValue = _chkTwitchShare.Checked;
            c.SendAsBot           = _chkAsBot.Checked;
            c.SendToAchievements  = _chkAchievements.Checked;

            c.AnnounceMode      = (WatchStreakAnnounceMode)Math.Max(0, _cmbMode.SelectedIndex);
            c.AnnounceMinStreak = (int)_numMinStreak.Value;
            c.LeaderboardSize   = (int)_numBoardSize.Value;

            c.MsgStarted           = _msgBoxes["MsgStarted"].Text;
            c.MsgContinued         = _msgBoxes["MsgContinued"].Text;
            c.MsgReset             = _msgBoxes["MsgReset"].Text;
            c.MsgTookLead          = _msgBoxes["MsgTookLead"].Text;
            c.MsgIsLeader          = _msgBoxes["MsgIsLeader"].Text;
            c.MsgStatus            = _msgBoxes["MsgStatus"].Text;
            c.MsgNoStreak          = _msgBoxes["MsgNoStreak"].Text;
            c.MsgLeaderboardHeader = _msgBoxes["MsgLeaderboardHeader"].Text;
            c.MsgLeaderboardEntry  = _msgBoxes["MsgLeaderboardEntry"].Text;
            c.MsgLeaderboardEmpty  = _msgBoxes["MsgLeaderboardEmpty"].Text;

            c.Normalise(); // blank boxes → defaults
            return c;
        }

        /// <summary>★ 2026-12-13: the shared stream settings from the General tab.</summary>
        private StreamSessionConfig CollectSession()
        {
            var s = new StreamSessionConfig
            {
                GraceMinutes      = (int)_numGrace.Value,
                AskWhenStreamEnds = _chkAskEnded.Checked
            };
            s.Normalise();
            return s;
        }

        /// <summary>
        /// Deep copy via JSON: turn it into text and back. Slower than copying
        /// each field by hand, but it can't forget a field added later.
        /// </summary>
        internal static WatchStreakConfig CloneConfig(WatchStreakConfig c)
        {
            if (c == null) return new WatchStreakConfig();
            return JsonConvert.DeserializeObject<WatchStreakConfig>(JsonConvert.SerializeObject(c));
        }

        // ═════════════════════════════════════════════════════════════════
        //  LAYOUT HELPERS
        //  Each takes `ref int y` (the next free row) and moves it down, so
        //  the tab builders above read like a list of rows.
        // ═════════════════════════════════════════════════════════════════

        private static TabPage NewPage(string title)
        {
            return new TabPage(title) { BackColor = OSWTheme.CPnl, ForeColor = OSWTheme.CTxt, Font = OSWTheme.Fn };
        }

        private static int AddSection(Control parent, string text, int y)
        {
            var hdr = OSWControls.MkSecHdr(text);
            hdr.Width = FieldW;
            hdr.Location = new Point(Pad, y + 6);
            parent.Controls.Add(hdr);
            return y + 32;
        }

        private static CheckBox AddCheck(Control parent, string text, bool value, ref int y)
        {
            var chk = OSWControls.MkCheck(text, value);
            chk.Width = FieldW;
            chk.Location = new Point(Pad, y);
            parent.Controls.Add(chk);
            y += 26;
            return chk;
        }

        private static NumericUpDown AddSpinner(Control parent, string label, int min, int max, int value, ref int y)
        {
            parent.Controls.Add(Field(label, Pad, y));
            y += 20;
            var num = OSWControls.MkSpinner(min, max, value);
            num.Width = 90;
            num.Location = new Point(Pad, y);
            parent.Controls.Add(num);
            y += 36;
            return num;
        }

        private void AddMessage(Control parent, string key, string label, string value, string fallback, ref int y)
        {
            parent.Controls.Add(Field(label, Pad, y));
            y += 20;

            var box = OSWControls.MkMultilineInput(44);
            box.Width = FieldW - 90;
            box.Location = new Point(Pad, y);
            box.Text = value ?? fallback;
            parent.Controls.Add(box);
            _msgBoxes[key] = box;

            var btn = OSWControls.MkBtn("Default", OSWTheme.CDiv);
            btn.Size = new Size(80, 26);
            btn.Location = new Point(Pad + FieldW - 80, y);
            btn.Click += (s, e) => box.Text = fallback; // put the original text back
            parent.Controls.Add(btn);

            y += 56;
        }

        private static Label Field(string text, int x, int y)
        {
            var lbl = OSWControls.MkFieldLbl(text);
            lbl.Width = FieldW;
            lbl.Location = new Point(x, y);
            return lbl;
        }
    }
}
