// =============================================================================
// OSWTools — Functions/Valentines/ValentineSettingsForm.cs        ★ NEW FILE (step 5)
//
// The Valentines settings window. Open it with the action
// "Valentines - Settings" (no trigger, run by hand).
//
// HOW IT WORKS (the same recipe as the Sub Tree window)
//   1. The engine hands this window its own COPY of the settings.
//   2. Everything you do here changes the copy. Cancel throws it away.
//   3. Save & Close: the engine writes config.json. The next heart uses it.
//   The Season tab is the exception: Clear and Undo act right away.
//
// THE TABS
//   Messages    good on the left, bad on the right, a check box each
//   Neutral     the same grid for hearts that don't change love
//   Sending     random shares, overlay, channel points, achievements
//   Love        points per heart and the level names
//   Chat        every chat reply; an empty one is off
//   Season      totals, cleanup, undo
//
// ADDING A SETTING LATER
//   1) a property in ValentineConfig   2) a control in a Build...() method
//   3) one line in LoadFrom() and one in ReadInto()
//   A new chat reply needs only one line, in Replies below.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using OSWTools.Functions.Karma;
using OSWTools.Theme;
using OSWTools.Utilities;

namespace OSWTools.Functions.Valentines
{
    internal sealed class ValentineSettingsForm : Form
    {
        /// <summary>Jobs that need Streamer.bot. The engine lends them, so this window never touches CPH.</summary>
        internal sealed class Tools
        {
            public Action<ValentineConfig> TestHeart;
            public Func<string>            SeasonSummary;
            public Func<bool>              ClearSeason;
            public Func<bool>              UndoClear;
        }

        private const int FormW    = 900;
        private const int FormH    = 700;
        private const int PadX     = 20;
        private const int ContentW = FormW - PadX * 2 - 24;     // 24 = room for a scroll bar

        // The chat replies: what the window calls it, and the setting's name.
        private static readonly string[][] Replies =
        {
            new[] { "Good heart",                          "Msg_Good" },
            new[] { "Bad heart",                           "Msg_Bad" },
            new[] { "Neutral heart",                       "Msg_Neutral" },
            new[] { "Heart for the whole chat",            "Msg_Everyone" },
            new[] { "Love check",                          "Msg_Love" },
            new[] { "Love check without a name",           "Msg_LoveUsage" },
            new[] { "Opted out",                           "Msg_OptedOut" },
            new[] { "Opted back in",                       "Msg_OptedIn" },
            new[] { "Points refunded",                     "Msg_Refunded" },
            new[] { "Person not found",                    "Msg_NotFound" },
            new[] { "Two people with that name",           "Msg_TwoFound" },
            new[] { "Heart to yourself",                   "Msg_Self" },
            new[] { "Heart to a bot",                      "Msg_Bot" },
            new[] { "Receiver opted out",                  "Msg_Refused" },
            new[] { "Bad hearts are off",                  "Msg_NoBad" },
            new[] { "Leaderboard is empty",                "Msg_NoScores" },
            new[] { "Something went wrong",                "Msg_Problem" }
        };

        private readonly ValentineConfig _cfg;
        private readonly Tools _tools;

        private Control _cur;                 // the page being built
        private int _y;                       // how far down we are on it

        private DataGridView _good, _bad, _neutral, _levels;
        private CheckBox _enabled, _allowBad, _showNames, _refund, _achievements;
        private NumericUpDown _shareGood, _shareBad, _shareNeutral, _seconds, _goodPoints, _badPoints;
        private Label _shares, _season;
        private TextBox _mixed;
        private readonly Dictionary<string, TextBox> _replies = new Dictionary<string, TextBox>();

        internal ValentineSettingsForm(ValentineConfig copy, Tools tools)
        {
            _cfg   = copy;
            _tools = tools;

            Text = "Valentines - Settings";
            ClientSize = new Size(FormW, FormH);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            BackColor = OSWTheme.CBg;
            ForeColor = OSWTheme.CTxt;
            Font = OSWTheme.Fn;

            BuildFrame();
            LoadFrom(_cfg);
        }

        // ═════════════════════════════════════════════════════════════════════
        //  THE FRAME: header, tabs, footer
        // ═════════════════════════════════════════════════════════════════════
        private void BuildFrame()
        {
            var tabs = new TabControl { Dock = DockStyle.Fill, Font = OSWTheme.FnB };
            AddPage(tabs, "Messages", BuildMessages);
            AddPage(tabs, "Neutral",  BuildNeutral);
            AddPage(tabs, "Sending",  BuildSending);
            AddPage(tabs, "Love",     BuildLove);
            AddPage(tabs, "Chat",     BuildChat);
            AddPage(tabs, "Season",   BuildSeason);

            var footer = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = OSWTheme.CPnl };
            footer.Paint += OSWTheme.PaintFooterGradient;
            var save = OSWControls.MkBtn("Save & Close", OSWTheme.CAcc);
            save.UseMnemonic = false;                             // or "&" would underline a letter
            save.SetBounds(FormW - 154, 13, 140, 32);
            save.Click += OnSave;
            var cancel = OSWControls.MkBtn("Cancel", OSWTheme.CIn);
            cancel.SetBounds(FormW - 252, 13, 90, 32);
            cancel.DialogResult = DialogResult.Cancel;
            footer.Controls.Add(save);
            footer.Controls.Add(cancel);

            var header = new OSWHeader("Candy Heart Valentines", 60);   // [HEADER] style picker look (Theme/OSWHeader.cs)

            Controls.Add(tabs);
            Controls.Add(footer);
            Controls.Add(header);
        }

        private void AddPage(TabControl tabs, string title, Action build)
        {
            var page = new TabPage(title) { BackColor = OSWTheme.CBg, AutoScroll = true, Font = OSWTheme.Fn };
            tabs.TabPages.Add(page);
            _cur = page;
            _y = 12;
            build();
            page.AutoScrollMinSize = new Size(0, _y + 12);
        }

        // ═════════════════════════════════════════════════════════════════════
        //  MESSAGES + NEUTRAL
        // ═════════════════════════════════════════════════════════════════════
        private void BuildMessages()
        {
            Help("A checked message can be picked. Up to " + ValentineHeartText.MaxCharacters + " characters, " + ValentineHeartText.MaxLines +
                 " lines, and " + ValentineHeartText.MaxWordLength + " letters per word, so it stays readable on the heart.", 20);

            // The "mass" buttons: they flip check boxes, nothing else.
            Btn("Only good", OSWTheme.CIn, PadX, 110).Click       += (s, e) => CheckAll(true, false, false);
            Btn("Only bad",  OSWTheme.CIn, PadX + 118, 110).Click += (s, e) => CheckAll(false, true, false);
            Btn("All",       OSWTheme.CIn, PadX + 236, 110).Click += (s, e) => CheckAll(true, true, true);
            Btn("Bring back missing classics", OSWTheme.CIn, PadX + ContentW - 210, 210).Click += (s, e) => AddMissingClassics();
            _y += 42;

            int half = (ContentW - 16) / 2;
            _good = MessageGrid("GOOD: love goes up", PadX, half, 368);
            _bad  = MessageGrid("BAD: love goes down", PadX + half + 16, half, 368);
            _y += 440;
        }

        private void BuildNeutral()
        {
            Help("Neutral hearts count as sent and received, but don't change love. Only a random heart can be neutral.", 20);
            _neutral = MessageGrid("NEUTRAL: love stays the same", PadX, ContentW, 410);
            _y += 480;
        }

        // Title, grid and its two buttons. All three message grids come from here.
        private DataGridView MessageGrid(string title, int x, int width, int height)
        {
            var head = OSWControls.MkSecHdr(title);
            head.SetBounds(x, _y, width, 22);
            _cur.Controls.Add(head);

            var g = Grid(x, _y + 24, width, height);
            g.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Use", FillWeight = 14 });
            g.Columns.Add(new DataGridViewTextBoxColumn  { HeaderText = "Message", FillWeight = 43, MaxInputLength = 60 });
            g.Columns.Add(new DataGridViewTextBoxColumn  { HeaderText = "On the heart", FillWeight = 43, ReadOnly = true });
            g.CellValueChanged += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 1) ShowFit(g.Rows[e.RowIndex]); };
            // A check box normally counts as changed only after you leave the cell. This makes it instant.
            g.CurrentCellDirtyStateChanged += (s, e) => { if (g.CurrentCell is DataGridViewCheckBoxCell && g.IsCurrentCellDirty) g.CommitEdit(DataGridViewDataErrorContexts.Commit); };

            int save = _y;
            _y += 24 + height + 8;
            Btn("Add a message", OSWTheme.CIn, x, 130).Click += (s, e) =>
            {
                AddRow(g, true, "");
                g.Focus();
                g.CurrentCell = g.Rows[g.Rows.Count - 1].Cells[1];
                g.BeginEdit(true);
            };
            Btn("Remove", OSWTheme.CIn, x + 138, 90).Click += (s, e) =>
            {
                if (g.CurrentRow != null) g.Rows.Remove(g.CurrentRow);
            };
            _y = save;
            return g;
        }

        private static void AddRow(DataGridView g, bool use, string text)
        {
            ShowFit(g.Rows[g.Rows.Add(use, text, "")]);
        }

        // Third column: how the heart breaks it into lines, or why it doesn't fit.
        private static void ShowFit(DataGridViewRow row)
        {
            string text = TextOf(row), problem = ValentineHeartText.Problem(text);
            var cell = row.Cells[2];
            cell.Value = text.Length == 0 ? "" : problem.Length > 0 ? problem : string.Join(" / ", ValentineHeartText.Lines(text));
            cell.ToolTipText = problem;
            cell.Style.ForeColor = cell.Style.SelectionForeColor = problem.Length > 0 ? OSWTheme.CError : OSWTheme.CDim;
        }

        private static string TextOf(DataGridViewRow row) { return ValentineHeartText.Clean(Convert.ToString(row.Cells[1].Value)); }
        private static bool   UseOf(DataGridViewRow row)  { return row.Cells[0].Value is bool && (bool)row.Cells[0].Value; }

        private void CheckAll(bool good, bool bad, bool neutral)
        {
            foreach (var pair in new[] { Tuple.Create(_good, good), Tuple.Create(_bad, bad), Tuple.Create(_neutral, neutral) })
            {
                pair.Item1.EndEdit();
                foreach (DataGridViewRow row in pair.Item1.Rows) row.Cells[0].Value = pair.Item2;
            }
        }

        private void AddMissingClassics()
        {
            var have = new HashSet<string>(new[] { _good, _bad, _neutral }.SelectMany(g => g.Rows.Cast<DataGridViewRow>()).Select(TextOf));
            foreach (var m in ValentineConfig.DefaultMessages().Where(m => !have.Contains(m.Text)))
                AddRow(GridOf(m.Kind), true, m.Text);
        }

        private DataGridView GridOf(KarmaDeed kind)
        {
            return kind == KarmaDeed.Good ? _good : kind == KarmaDeed.Bad ? _bad : _neutral;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  SENDING
        // ═════════════════════════════════════════════════════════════════════
        private void BuildSending()
        {
            _enabled  = Check("Valentines is on");
            _allowBad = Check("Allow bad hearts (off: nobody can send one, and random never picks one)");

            Section("RANDOM HEARTS");
            Help("How often a random heart is good, bad or neutral. A kind with no checked messages is left out.", 20);
            _shareGood    = Num("Good", PadX, 0, 100, 0);
            _shareBad     = Num("Bad", PadX + 130, 0, 100, 0);
            _shareNeutral = Num("Neutral", PadX + 260, 0, 100, 0);
            _shares = new Label { ForeColor = OSWTheme.CPrev, BackColor = Color.Transparent };
            _shares.SetBounds(PadX + 400, _y + 21, 420, 22);
            _cur.Controls.Add(_shares);
            foreach (var n in new[] { _shareGood, _shareBad, _shareNeutral }) n.ValueChanged += (s, e) => ShowShares();
            _y += 52;

            Section("OVERLAY");
            _seconds = Num("Seconds on screen", PadX, 2, 30, 1);
            _y += 52;
            _showNames = Check("Show the From / To tag under each heart");
            Btn("Drop a test heart", OSWTheme.CIn, PadX, 150).Click += (s, e) => { ReadInto(_cfg); _tools.TestHeart(_cfg); };
            _y += 40;

            Section("CHANNEL POINTS (TWITCH)");
            _refund = Check("Give the points back when a heart can't be sent");
            Help("The reward must be created in Streamer.bot, with \"Skip redemption requests queue\" off. Kick can't refund.", 20);

            Section("ACHIEVEMENT SYSTEM");
            _achievements = Check("Tell the Achievement System about hearts");
            Help("Use the category Custom Event with one of these as the qualifier: " + string.Join(", ", ValentineEngine.AchievementQualifiers) + ".", 36);
        }

        private void ShowShares()
        {
            decimal total = _shareGood.Value + _shareBad.Value + _shareNeutral.Value;
            Func<decimal, string> pc = v => Math.Round(v * 100 / total) + "%";
            _shares.Text = total == 0 ? "All three are 0, so random can't pick anything."
                : "= " + pc(_shareGood.Value) + " good, " + pc(_shareBad.Value) + " bad, " + pc(_shareNeutral.Value) + " neutral";
        }

        // ═════════════════════════════════════════════════════════════════════
        //  LOVE
        // ═════════════════════════════════════════════════════════════════════
        private void BuildLove()
        {
            Section("POINTS PER HEART");
            _goodPoints = Num("Good heart", PadX, 1, 100, 0);
            _badPoints  = Num("Bad heart", PadX + 130, -100, -1, 0);
            _y += 52;
            Help("Love runs from -100 to 100. A change counts for hearts sent from now on. Scores that already exist stay as they are.", 20);

            Section("LEVELS");
            Help("Each level starts at its score and lasts until the next one up.", 20);
            _levels = Grid(PadX, _y, 420, 180);
            _levels.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "From score", FillWeight = 30 });
            _levels.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Name", FillWeight = 70, MaxInputLength = 40 });
            _y += 192;

            Place(OSWControls.MkFieldLbl("Name when someone got a lot of good and bad hearts from the same person (empty = don't use it)"), 18);
            _mixed = Place(OSWControls.MkInput(), 26);
            _mixed.Width = 420;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  CHAT
        // ═════════════════════════════════════════════════════════════════════
        private void BuildChat()
        {
            Help("Clear a box to turn that reply off. You can use {from}, {to}, {message}, {love}, {change} and {level}. " +
                 "The love check also knows {theirLove} and {theirLevel}: how the person asking feels in return.", 36);
            foreach (var r in Replies)
            {
                Place(OSWControls.MkFieldLbl(r[0]), 18);
                _replies[r[1]] = Place(OSWControls.MkInput(), 26);
                _y += 4;
            }
            _y += 6;
            Btn("Put all the original texts back", OSWTheme.CIn, PadX, 220).Click += (s, e) => LoadReplies(new ValentineConfig());
            _y += 40;
        }

        // LEARNING NOTE: this is "reflection": finding a property by its name
        // while the program runs. It lets one loop handle all 17 replies.
        private void LoadReplies(ValentineConfig from)
        {
            foreach (var r in _replies) r.Value.Text = (string)typeof(ValentineConfig).GetProperty(r.Key).GetValue(from, null) ?? "";
        }

        // ═════════════════════════════════════════════════════════════════════
        //  SEASON
        // ═════════════════════════════════════════════════════════════════════
        private void BuildSeason()
        {
            Section("THIS SEASON");
            _season = Place(new Label { Font = OSWTheme.FnB, ForeColor = OSWTheme.CPrev, BackColor = Color.Transparent }, 44);

            Section("END OF VALENTINE'S");
            Help("Clears every love score, every remembered name and the four leaderboards. Your messages, settings and the opt-out list stay. " +
                 "One copy is kept, so you can undo it until the next heart is sent to someone.", 36);
            Btn("Clear this season...", OSWTheme.CAcc, PadX, 170).Click += (s, e) =>
            {
                if (MessageBox.Show(this, "Clear all love scores, names and Valentines leaderboards now?\n\nThis happens right away, also if you press Cancel in the settings window afterwards.",
                    "Valentines", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                Tell(_tools.ClearSeason() ? "Done. Valentines is ready for a new season." : "Something went wrong. The Streamer.bot log says what.");
            };
            Btn("Undo the last clear", OSWTheme.CIn, PadX + 180, 170).Click += (s, e) =>
                Tell(_tools.UndoClear() ? "The last season is back." : "Nothing was changed. There's no cleared season, or new hearts were sent since.");
            _y += 40;
        }

        private void Tell(string text)
        {
            _season.Text = _tools.SeasonSummary();
            MessageBox.Show(this, text, "Valentines", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ═════════════════════════════════════════════════════════════════════
        //  SETTINGS <-> CONTROLS
        // ═════════════════════════════════════════════════════════════════════
        private void LoadFrom(ValentineConfig c)
        {
            foreach (var m in c.Messages) AddRow(GridOf(m.Kind), m.Allowed, m.Text);
            foreach (var g in new[] { _good, _bad, _neutral }) g.ClearSelection();

            _enabled.Checked      = c.Enabled;
            _allowBad.Checked     = c.AllowBadHearts;
            _showNames.Checked    = c.ShowNames;
            _refund.Checked       = c.RefundRewards;
            _achievements.Checked = c.SendToAchievements;
            Set(_shareGood, c.RandomGoodShare);
            Set(_shareBad, c.RandomBadShare);
            Set(_shareNeutral, c.RandomNeutralShare);
            Set(_seconds, (decimal)c.HeartSeconds);
            Set(_goodPoints, c.GoodPoints);
            Set(_badPoints, c.BadPoints);
            ShowShares();

            foreach (var l in c.Levels.OrderByDescending(l => l.From)) _levels.Rows.Add(l.From.ToString(), l.Name);
            _levels.ClearSelection();
            _mixed.Text  = c.MixedLevel ?? "";
            _season.Text = _tools.SeasonSummary();
            LoadReplies(c);
        }

        private void ReadInto(ValentineConfig c)
        {
            foreach (var g in new[] { _good, _bad, _neutral, _levels }) g.EndEdit();   // a cell you're still typing in counts too

            c.Messages = Read(_good, KarmaDeed.Good).Concat(Read(_bad, KarmaDeed.Bad)).Concat(Read(_neutral, KarmaDeed.Neutral)).ToList();

            c.Enabled            = _enabled.Checked;
            c.AllowBadHearts     = _allowBad.Checked;
            c.ShowNames          = _showNames.Checked;
            c.RefundRewards      = _refund.Checked;
            c.SendToAchievements = _achievements.Checked;
            c.RandomGoodShare    = (int)_shareGood.Value;
            c.RandomBadShare     = (int)_shareBad.Value;
            c.RandomNeutralShare = (int)_shareNeutral.Value;
            c.HeartSeconds       = (double)_seconds.Value;
            c.GoodPoints         = (int)_goodPoints.Value;
            c.BadPoints          = (int)_badPoints.Value;

            // A level without a proper number or name is skipped (OnSave warns first).
            c.Levels = _levels.Rows.Cast<DataGridViewRow>().Where(r => LevelProblem(r).Length == 0)
                .Select(r => new KarmaLevel(ScoreOf(r).Value, Convert.ToString(r.Cells[1].Value).Trim())).ToList();
            c.MixedLevel = _mixed.Text.Trim();

            foreach (var r in _replies) typeof(ValentineConfig).GetProperty(r.Key).SetValue(c, r.Value.Text.Trim(), null);
        }

        private static IEnumerable<ValentineMessage> Read(DataGridView g, KarmaDeed kind)
        {
            return g.Rows.Cast<DataGridViewRow>().Where(r => TextOf(r).Length > 0)      // empty rows are dropped
                .Select(r => new ValentineMessage { Text = TextOf(r), Kind = kind, Allowed = UseOf(r) });
        }

        private static int? ScoreOf(DataGridViewRow r)
        {
            int n;
            return int.TryParse(Convert.ToString(r.Cells[0].Value), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n) && n >= -100 && n <= 100 ? n : (int?)null;
        }

        private static string LevelProblem(DataGridViewRow r)
        {
            if (ScoreOf(r) == null) return "\"" + r.Cells[0].Value + "\" isn't a whole number from -100 to 100.";
            return string.IsNullOrWhiteSpace(Convert.ToString(r.Cells[1].Value)) ? "The level from " + r.Cells[0].Value + " has no name." : "";
        }

        /// <summary>What's worth knowing before saving. "" = all good.</summary>
        internal string Warnings()
        {
            foreach (var g in new[] { _good, _bad, _neutral, _levels }) g.EndEdit();
            var list = new List<string>();

            var tooBig = new[] { _good, _bad, _neutral }.SelectMany(g => g.Rows.Cast<DataGridViewRow>())
                .Where(r => UseOf(r) && TextOf(r).Length > 0 && ValentineHeartText.Problem(TextOf(r)).Length > 0).Select(TextOf).ToList();
            if (tooBig.Count > 0) list.Add("These don't fit on a heart, so they won't be used: " + string.Join(", ", tooBig) + ".");

            Func<DataGridView, bool> none = g => !g.Rows.Cast<DataGridViewRow>().Any(r => UseOf(r) && ValentineHeartText.Problem(TextOf(r)).Length == 0);
            if (none(_good)) list.Add("No good message is checked, so the good command and reward can't send anything.");
            if (none(_bad) && _allowBad.Checked) list.Add("No bad message is checked, so the bad command and reward can't send anything.");

            list.AddRange(_levels.Rows.Cast<DataGridViewRow>().Select(LevelProblem).Where(p => p.Length > 0).Select(p => "Love level skipped: " + p));
            return string.Join("\n\n", list);
        }

        private void OnSave(object sender, EventArgs e)
        {
            string warnings = Warnings();
            if (warnings.Length > 0 && MessageBox.Show(this, warnings + "\n\nSave anyway?", "Valentines", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
            ReadInto(_cfg);
            DialogResult = DialogResult.OK;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  SMALL BUILDING BLOCKS
        // ═════════════════════════════════════════════════════════════════════
        private T Place<T>(T control, int height) where T : Control
        {
            control.AutoSize = false;
            control.SetBounds(PadX, _y, ContentW, height);
            _cur.Controls.Add(control);
            _y += height;
            return control;
        }

        private void Help(string text, int height)
        {
            Place(new Label { Text = text, Font = OSWTheme.FnH, ForeColor = OSWTheme.CDim, BackColor = Color.Transparent }, height);
            _y += 4;
        }

        private void Section(string title)
        {
            _y += 10;
            Place(OSWControls.MkSecHdr(title), 22);
            Place(OSWControls.MkDivider(), 1);
            _y += 8;
        }

        private CheckBox Check(string text) { return Place(OSWControls.MkCheck(text), 26); }

        // Numbers can sit side by side, so this one doesn't move _y.
        private NumericUpDown Num(string label, int x, int min, int max, int decimals)
        {
            var l = OSWControls.MkFieldLbl(label);
            l.SetBounds(x, _y, 120, 18);                       // narrow enough for a neighbor at x + 130
            var n = OSWControls.MkSpinner(min, max, min, decimals);
            n.SetBounds(x, _y + 18, 100, 26);
            if (decimals > 0) n.Increment = 0.5m;
            _cur.Controls.Add(n);
            _cur.Controls.Add(l);
            return n;
        }

        private Button Btn(string text, Color color, int x, int width)
        {
            var b = OSWControls.MkBtn(text, color);
            b.SetBounds(x, _y, width, 30);
            _cur.Controls.Add(b);
            return b;
        }

        // The same dark grid as the Achievement System's Redeems tab.
        private DataGridView Grid(int x, int y, int width, int height)
        {
            var cells = new DataGridViewCellStyle
            {
                BackColor = OSWTheme.CPnl, ForeColor = OSWTheme.CTxt, Padding = new Padding(4, 0, 0, 0),
                SelectionBackColor = OSWTheme.CDiv, SelectionForeColor = OSWTheme.CTxt, Font = OSWTheme.Fn
            };
            var g = new DataGridView
            {
                AutoGenerateColumns = false, AllowUserToAddRows = false, AllowUserToResizeRows = false, MultiSelect = false,
                BackgroundColor = OSWTheme.CPnl, GridColor = OSWTheme.CDiv, BorderStyle = BorderStyle.None,
                RowHeadersVisible = false, EnableHeadersVisualStyles = false, Font = OSWTheme.Fn,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing, ColumnHeadersHeight = 30,
                DefaultCellStyle = cells,
                ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle(cells) { BackColor = OSWTheme.CDiv, ForeColor = OSWTheme.CLnk, SelectionBackColor = OSWTheme.CDiv, SelectionForeColor = OSWTheme.CLnk }
            };
            g.RowTemplate.Height = 26;
            g.SetBounds(x, y, width, height);
            _cur.Controls.Add(g);
            return g;
        }

        private static void Set(NumericUpDown n, decimal v) { n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, v)); }
    }
}
