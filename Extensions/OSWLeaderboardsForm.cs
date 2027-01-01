// =============================================================================
// OSWTools — Extensions/OSWLeaderboardsForm.cs                        (NEW)
//
// The Leaderboard settings window. Opened by OSWLeaderboards.OpenSettings().
//
// BEHAVIOR ONLY: how long each board stays up and how many people are sent.
// Colors, position, size and animations belong to the style picker, so there's
// one large button for it just above the footer, like in the Info Panel.
//
// DESIGN NOTES
//   * One line per board that has published scores. A new widget's board
//     shows up here by itself; nothing has to be added in this file.
//   * 0 seconds is shown as "same as above": the board uses the default time.
//   * Test uses the number in the box, also when it isn't saved yet, and runs
//     through the real Show action. If that action is missing, it says so.
//   * The window works on its own copy. Cancel throws the copy away.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using OSWTools.Theme;
using OSWTools.Utilities;

namespace OSWTools
{
    internal class LeaderboardSettingsForm : Form
    {
        /// <summary>The edited settings. Only valid when DialogResult is OK.</summary>
        public LeaderboardSettings Result { get; private set; }

        private const int FormW = 620;
        private const int PadX = 22;

        private readonly LeaderboardSettings _settings;
        private readonly Dictionary<string, string> _boards;              // id -> title
        private readonly Func<string, int, bool> _test;                   // (board id or "", seconds) -> did it start?
        private readonly Action _openPicker;

        private readonly Dictionary<string, NumericUpDown> _own = new Dictionary<string, NumericUpDown>();
        private NumericUpDown _numDefault;
        private NumericUpDown _numPeople;
        private Label _lblStatus;

        public LeaderboardSettingsForm(LeaderboardSettings settings, Dictionary<string, string> boards,
                                       Func<string, int, bool> test, Action openPicker)
        {
            _settings = settings;
            _boards = boards;
            _test = test;
            _openPicker = openPicker;

            Text = "Leaderboard - Settings";
            ClientSize = new Size(FormW, 600);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = OSWTheme.CBg;
            ForeColor = OSWTheme.CTxt;
            Font = OSWTheme.Fn;
            DoubleBuffered = true;

            BuildUi();
        }

        private void BuildUi()
        {
            // ---- header ----------------------------------------------------
            var header = new OSWHeader("Leaderboard", 64);   // [HEADER] style picker look (Theme/OSWHeader.cs)

            // ---- body --------------------------------------------------------
            var body = new Panel { Dock = DockStyle.Fill, BackColor = OSWTheme.CBg, AutoScroll = true };
            body.Paint += OSWTheme.PaintWatermark;
            int w = FormW - PadX * 2 - 20, y = 10;                        // 20 = room for a scrollbar

            y = Section(body, "TIME ON SCREEN", y, w);
            y = Hint(body, "Seconds from the first row flying in until the last one is gone. The animations always fit inside it.", y, w, 32);
            _numDefault = OSWControls.MkSpinner(OSWLeaderboards.MinSeconds, OSWLeaderboards.MaxSeconds, _settings.DefaultSeconds);
            y = Line(body, "Every leaderboard", _numDefault, "", y, w);

            foreach (var b in _boards.OrderBy(x => x.Value))
            {
                int own;
                _settings.Seconds.TryGetValue(b.Key, out own);
                var num = OSWControls.MkSpinner(0, OSWLeaderboards.MaxSeconds, own);
                _own[b.Key] = num;
                y = Line(body, b.Value, num, b.Key, y, w);
            }
            y = Hint(body, _boards.Count > 0
                ? "0 = the same as \"Every leaderboard\". The lowest time is " + OSWLeaderboards.MinSeconds + " seconds."
                : "Each leaderboard gets its own line here once its widget has sent scores. Until then, Test shows sample scores.", y, w, 32);

            y = Section(body, "PEOPLE", y + 6, w);
            _numPeople = OSWControls.MkSpinner(1, OSWLeaderboards.MaxPeople, _settings.People);
            y = Line(body, "People on the list", _numPeople, null, y, w);
            y = Hint(body, "How many are sent to the overlay. The style picker decides how many rows fit on screen; the rest are only seen when scrolling is on.", y, w, 32);

            // ---- status line + the big look button ------------------------------
            var strip = new Panel { Dock = DockStyle.Bottom, Height = 86, BackColor = OSWTheme.CPnl };
            _lblStatus = new Label
            {
                Left = PadX, Top = 6, Width = FormW - PadX * 2, Height = 20,
                Font = OSWTheme.Fn, ForeColor = OSWTheme.CPrev, BackColor = Color.Transparent
            };
            var look = OSWControls.MkBtn("Edit Leaderboard Look", OSWTheme.CIn);
            look.Font = OSWTheme.FnCrd;
            look.SetBounds(PadX, 32, FormW - PadX * 2, 42);
            look.Click += (s, e) =>
            {
                try { _openPicker(); Say("The style picker opened in your browser.", false); }
                catch (Exception ex) { Say("The style picker couldn't be opened: " + ex.Message, true); }
            };
            strip.Controls.Add(_lblStatus);
            strip.Controls.Add(look);

            // ---- footer --------------------------------------------------------
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = OSWTheme.CPnl };
            footer.Paint += OSWTheme.PaintFooterGradient;
            var links = new FlowLayoutPanel { AutoSize = true, BackColor = Color.Transparent, Location = new Point(10, 20) };
            links.Controls.Add(OSWControls.MkLink("Explore Website", "https://osuphoenix.com/"));
            links.Controls.Add(OSWControls.MkLink("Contact", "mailto:OSUPhoenix.Gaming@gmail.com"));
            links.Controls.Add(OSWControls.MkLink("Join Discord", "https://discord.gg/TGPwXM7Kfv"));
            footer.Controls.Add(links);
            var save = OSWControls.MkBtn("Save && Close", OSWTheme.CAcc);      // "&&" shows as "&"; a single one would be a shortcut marker
            save.SetBounds(FormW - 14 - 140, 13, 140, 32);
            save.Click += (s, e) => { Result = Read(); DialogResult = DialogResult.OK; Close(); };
            var cancel = OSWControls.MkBtn("Cancel", OSWTheme.CIn);
            cancel.SetBounds(save.Left - 98, 13, 90, 32);
            cancel.DialogResult = DialogResult.Cancel;
            footer.Controls.Add(save);
            footer.Controls.Add(cancel);
            AcceptButton = save;
            CancelButton = cancel;

            // Docking order: the Fill control first, then the edges. Whatever is
            // added last is placed first.
            Controls.Add(body);
            Controls.Add(strip);
            Controls.Add(footer);
            Controls.Add(header);
        }

        private LeaderboardSettings Read()
        {
            var r = new LeaderboardSettings { DefaultSeconds = (int)_numDefault.Value, People = (int)_numPeople.Value };
            // Keep the times of boards that aren't listed right now.
            foreach (var kv in _settings.Seconds) if (!_own.ContainsKey(kv.Key)) r.Seconds[kv.Key] = kv.Value;
            foreach (var kv in _own) if (kv.Value.Value > 0) r.Seconds[kv.Key] = Math.Max(OSWLeaderboards.MinSeconds, (int)kv.Value.Value);
            return r;
        }

        private void Say(string text, bool bad)
        {
            _lblStatus.ForeColor = bad ? OSWTheme.CError : OSWTheme.CPrev;
            _lblStatus.Text = text;
        }

        // ---- layout helpers: each adds something at y and returns the next y ----
        private static int Section(Control to, string title, int y, int w)
        {
            var h = OSWControls.MkSecHdr(title); h.SetBounds(PadX, y, w, 22);
            var d = OSWControls.MkDivider(); d.SetBounds(PadX, y + 23, w, 1);
            to.Controls.Add(h); to.Controls.Add(d);
            return y + 32;
        }

        private static int Hint(Control to, string text, int y, int w, int height)
        {
            to.Controls.Add(new Label
            {
                Text = text, Font = OSWTheme.FnH, ForeColor = OSWTheme.CDim, BackColor = Color.Transparent,
                Left = PadX, Top = y, Width = w, Height = height
            });
            return y + height + 4;
        }

        // board: null = no Test button, "" = the default line (tests with sample scores)
        private int Line(Control to, string text, NumericUpDown num, string board, int y, int w)
        {
            to.Controls.Add(new Label
            {
                Text = text, Font = OSWTheme.FnB, ForeColor = OSWTheme.CTxt, BackColor = Color.Transparent, AutoEllipsis = true,
                UseMnemonic = false,                                      // a title may contain "&"
                Left = PadX, Top = y, Width = w - 250, Height = 26, TextAlign = ContentAlignment.MiddleLeft
            });
            num.SetBounds(PadX + w - 240, y + 1, 70, 26);
            to.Controls.Add(num);
            to.Controls.Add(new Label
            {
                Text = board == null ? "people" : "seconds", Font = OSWTheme.Fn, ForeColor = OSWTheme.CDim, BackColor = Color.Transparent,
                Left = num.Right + 8, Top = y, Width = 60, Height = 26, TextAlign = ContentAlignment.MiddleLeft
            });
            if (board != null)
            {
                var test = OSWControls.MkBtn("Test", OSWTheme.CIn);
                test.SetBounds(PadX + w - 80, y, 80, 26);
                test.Click += (s, e) =>
                {
                    int secs = Math.Max(OSWLeaderboards.MinSeconds, (int)(num.Value > 0 ? num.Value : _numDefault.Value));
                    if (_test(board, secs)) Say("Showing \"" + text + "\" for " + secs + " seconds.", false);
                    else Say("There's no action named \"" + OSWLeaderboards.ShowActionName + "\" yet.", true);
                };
                to.Controls.Add(test);
            }
            return y + 32;
        }
    }
}
