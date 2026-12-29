// =============================================================================
// OSWTools — Extensions/OSWLeaderboards.cs
//
// CHANGED 2026-12-26. Search for [REMOVE] to find every change.
//   + Remove(): deletes a board completely, for a widget whose season is over.
//     (Publishing an empty list only empties it: the board stays in the list
//     and keeps its old rank arrows.)
//   Nothing was removed or renamed, so existing calls keep working.
//
// CHANGED 2026-12-18 (second version). Search for [PATHS] to find every change.
//   + PublishAndShow(): one call for a widget's own command or trigger.
//   + A command can be added straight to the Show action. "!achievements"
//     finds the achievements board by its own name, no argument needed.
//   + Dashes don't matter when looking for a board: "!watchstreaks" finds
//     watch-streaks.
//   Nothing was removed or renamed, so existing calls keep working.
//
// The leaderboard HUB. Every widget hands its scores to this one place, and
// this puts them on screen through the Leaderboard overlay.
//
// THE IDEA: PUBLISH IS NOT SHOW
//   Publish   "here are my latest scores."      Saves them. Shows nothing.
//   Show      "put that leaderboard up."        Waits until it's gone again.
//   Hide      "take it down now."
//   Request   "put it up when it's its turn."   For widgets and commands.
//
//   A widget publishes whenever its scores change and never thinks about the
//   screen. Showing is a separate action, so a command, a hotkey, a timer or
//   the widget itself can all do it, and none of them needs the widget to be
//   running at that moment: the scores are in a file.
//
// FROM A WIDGET'S C#
//   using OSWTools;
//
//   OSWLeaderboards.Publish(CPH, "watch-streaks",
//       streaks.Select(s => new LeaderboardEntry(s.Platform, s.UserId, s.UserName, s.Count)));
//
//   OSWLeaderboards.Request(CPH, "watch-streaks");      // optional: also show it
//
// [PATHS] TWO WAYS TO A BOARD, THE STREAMER PICKS (or uses both)
//
//   the widget's own command --> widget C#: PublishAndShow() --+
//                                                              +--> Show action --> screen
//   !leaderboard achievements, hotkey, timer ------------------+   (blocking queue)
//
//   Both end at the same action in the same queue, so they can't overlap and
//   look the same. For the second path the widget must have called Publish
//   before, because that path reads the saved scores without asking the widget.
//   So: Publish whenever scores change, PublishAndShow in the widget's command.
//
// THE THREE STREAMER.BOT ACTIONS (each is one Execute C# Code sub-action)
//   "OSW Leaderboard - Show"       return OSWTools.OSWLeaderboards.ShowAction(CPH, args);
//                                  *** in a BLOCKING queue ***
//   "OSW Leaderboard - Hide"       return OSWTools.OSWLeaderboards.Hide(CPH);
//   "OSW Leaderboard - Settings"   return OSWTools.OSWLeaderboards.OpenSettings(CPH);
//
// HOW THE TIMING WORKS
//   The streamer picks a TOTAL time per board. Show waits
//
//       500 ms  |  total: fly in, stay, fly out  |  500 ms
//
//   and then returns, so the blocking queue starts the next action. The
//   overlay gets the same total and fits its animations inside it. That's why
//   this file knows nothing about animation speeds, and never has to.
//
// HOW LIVE UPDATES WORK
//   While Show waits, it looks once a second whether the board's file changed,
//   and sends the new scores if it did. So Publish only ever writes a file,
//   and 50 score changes in one second become one update on screen.
//
// FILES   OSWData/Leaderboard/
//   settings.json          time per board, how many people to send
//   board_<id>.json        the latest scores (written by Publish only)
//   shown_<id>.json        everyone's rank the last time it was on screen, for
//                          the up/down arrows (written by Show only)
//   look.json              the style picker's file. This code never opens it.
//   Each file has ONE writer, so two actions can't overwrite each other's work.
//
// WHY A TEMPORARY GLOBAL FOR "WHAT'S ON SCREEN"
//   Hide runs in another action than Show. BUEStore.cs explains that separate
//   actions may each hold their own copy of a static class, so a static field
//   isn't a safe way to pass a message between them. A session global is.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OSWTools.BotEliminator;
using OSWTools.Data;
using OSWTools.Utilities;
using Streamer.bot.Plugin.Interface;

namespace OSWTools
{
    // =========================================================================
    //  What a widget passes in
    // =========================================================================

    /// <summary>One person on a leaderboard.</summary>
    public class LeaderboardEntry
    {
        /// <summary>"twitch", "youtube" or "kick". Decides the badge, the picture and the bot check.</summary>
        public string Platform { get; set; }
        /// <summary>The platform's user ID. Send it if you have it: a name can change, an ID can't.</summary>
        public string UserId { get; set; }
        /// <summary>Display name, as it should appear on stream.</summary>
        public string User { get; set; }
        /// <summary>The score. Highest is #1.</summary>
        public double Value { get; set; }
        /// <summary>Optional: text to show instead of the number, e.g. "3h 20m".</summary>
        public string ValueText { get; set; }
        /// <summary>Optional: a small line under the name, e.g. "Best: 51".</summary>
        public string Detail { get; set; }
        /// <summary>Optional: a picture link. Left out, the hub looks it up.</summary>
        public string Avatar { get; set; }

        public LeaderboardEntry() { }

        public LeaderboardEntry(string platform, string userId, string user, double value)
        {
            Platform = platform;
            UserId = userId;
            User = user;
            Value = value;
        }
    }

    /// <summary>Optional texts for a board. Anything left out uses the overlay's own.</summary>
    public class LeaderboardInfo
    {
        /// <summary>Replaces the board's headline, e.g. "Top Achievers of December".</summary>
        public string Title { get; set; }
        /// <summary>A second line, e.g. "This month".</summary>
        public string Subtitle { get; set; }
        /// <summary>The word after one point, e.g. "stream".</summary>
        public string Unit { get; set; }
        /// <summary>The word after several, e.g. "streams". Left out: Unit is used for both.</summary>
        public string UnitPlural { get; set; }
        /// <summary>e.g. "USD": shows scores as money.</summary>
        public string Currency { get; set; }
        /// <summary>An icon name from the panel library (trophy, crown, star...) or an image link.</summary>
        public string Icon { get; set; }
    }

    /// <summary>OSWData/Leaderboard/settings.json. Behavior only: the look belongs to the style picker.</summary>
    public class LeaderboardSettings
    {
        /// <summary>Seconds on screen, animations included, for boards without their own time.</summary>
        public int DefaultSeconds { get; set; } = 12;
        /// <summary>How many people are sent to the overlay. More than fit on screen only matters when scrolling is on.</summary>
        public int People { get; set; } = 20;
        /// <summary>Board id -> its own seconds.</summary>
        public Dictionary<string, int> Seconds { get; set; } = new Dictionary<string, int>();
    }

    // What's inside board_<id>.json
    internal class LeaderboardFile
    {
        public string Board { get; set; }
        public LeaderboardInfo Info { get; set; }
        public List<LeaderboardEntry> Entries { get; set; }
    }

    // =========================================================================
    //  The hub
    // =========================================================================
    public static class OSWLeaderboards
    {
        // ---- Names ----------------------------------------------------------
        public const string Tool = "Leaderboard";                         // OSWData/Leaderboard/, and the widget id in the style picker
        public const string ShowActionName = "OSW Leaderboard - Show";    // what Request() runs. Must be in a blocking queue
        public const string BroadcastEvent = "OSW_Leaderboard";           // what the overlay listens for
        private const string GlobalOnScreen = "OSW_Leaderboard_OnScreen"; // temporary: "watch-streaks|3f9c12ab"

        // ---- Timing (ms) ------------------------------------------------------
        private const int BufferMs = 500;          // before and after every board
        private const int HideMs = 1500;           // the overlay is gone within 1.4 s of a Hide
        private const int CheckMs = 1000;          // how often Show looks for new scores
        private const int PictureBudgetMs = 2500;  // most time spent asking Twitch for pictures

        // ---- Limits -----------------------------------------------------------
        public const int MinSeconds = 5;
        public const int MaxSeconds = 600;
        public const int MaxPeople = 50;           // saved per board; the overlay can't scroll through more

        // =====================================================================
        // PUBLISH — a widget handing over its scores
        // =====================================================================
        /// <summary>
        /// Save a board's latest scores. Shows nothing by itself; if the board is
        /// on screen right now, its rows move within a second.
        ///
        /// Pass everyone, in any order: this sorts, drops bots, and keeps the top
        /// 50. An empty list clears the board. Safe to call often: nothing is
        /// written when nothing changed.
        /// </summary>
        /// <param name="board">The board's id, e.g. "watch-streaks". Any new id makes a new board.</param>
        public static bool Publish(IInlineInvokeProxy cph, string board, IEnumerable<LeaderboardEntry> entries, LeaderboardInfo info = null)
        {
            string id = BoardId(board);
            if (id.Length == 0 || id == SampleBoard) { cph.LogWarn("[OSW Leaderboard] Publish: \"" + board + "\" can't be used as a board name."); return false; }
            try
            {
                var bots = LoadBots(cph);
                var data = new LeaderboardFile
                {
                    Board = id,
                    Info = info,
                    Entries = (entries ?? Enumerable.Empty<LeaderboardEntry>())
                        .Where(e => e != null && !string.IsNullOrWhiteSpace(e.User) && !double.IsNaN(e.Value) && !double.IsInfinity(e.Value) && !IsBot(bots, e))
                        .OrderByDescending(e => e.Value)
                        .Take(MaxPeople)
                        .ToList()
                };

                // Compare the text with what's on disk. Widgets may publish on
                // every chat message, and rewriting an identical file each time
                // would be wasted work (and would look like a change to Show).
                string path = OSWData.GetFilePath(Tool, BoardFile(id));
                string now = JsonConvert.SerializeObject(data, Formatting.Indented);
                if (File.Exists(path) && ReadText(path) == now) return true;

                OSWData.Save(Tool, BoardFile(id), data);
                return true;
            }
            catch (Exception ex)
            {
                // A leaderboard must never break the widget that publishes to it.
                cph.LogError("[OSW Leaderboard] Publish '" + id + "' failed: " + ex.Message);
                return false;
            }
        }

        // =====================================================================
        // REMOVE — [REMOVE] a season is over
        // =====================================================================
        /// <summary>
        /// Deletes a board's scores and its remembered ranks. If it's on screen,
        /// it's taken down first. Its time in the settings stays, so next season
        /// starts with it. False if the files couldn't be deleted (see the log).
        /// </summary>
        public static bool Remove(IInlineInvokeProxy cph, string board)
        {
            string id = BoardId(board);
            if (id.Length == 0) return false;
            try
            {
                if (OnScreen(cph).StartsWith(id + "|", StringComparison.Ordinal)) Hide(cph);
                OSWData.Delete(Tool, BoardFile(id));       // OSWData.Delete takes the .bak along
                OSWData.Delete(Tool, ShownFile(id));
                return true;
            }
            catch (Exception ex)
            {
                cph.LogError("[OSW Leaderboard] Remove '" + id + "' failed: " + ex.Message);
                return false;
            }
        }

        // =====================================================================
        // PUBLISH AND SHOW — [PATHS] for a widget's own command or trigger
        // =====================================================================
        /// <summary>
        /// Save the scores and ask for the board, in one call. Returns right away;
        /// the board shows when it's its turn. False if the scores couldn't be
        /// saved or the Show action is missing (the log says which), so a widget
        /// can fall back to, for example, its chat message.
        /// </summary>
        public static bool PublishAndShow(IInlineInvokeProxy cph, string board, IEnumerable<LeaderboardEntry> entries, LeaderboardInfo info = null, int seconds = 0)
        {
            return Publish(cph, board, entries, info) && Request(cph, board, seconds);
        }

        // =====================================================================
        // REQUEST — "show this when it's its turn"
        // =====================================================================
        /// <summary>
        /// Puts the Show action in its queue and returns right away. This is what a
        /// widget or a command calls.
        ///
        /// WHY NOT CALL Show() DIRECTLY? An action started from another action
        /// normally runs inside THAT action's queue and skips its own. The "false"
        /// below means "don't run it now: put it in its own queue", which is the
        /// whole point of the blocking queue.
        /// </summary>
        public static bool Request(IInlineInvokeProxy cph, string board, int seconds = 0)
        {
            // Arguments travel along with the action that's started.
            cph.SetArgument("board", BoardId(board));
            cph.SetArgument("boardSeconds", seconds);
            if (cph.RunAction(ShowActionName, false)) return true;
            cph.LogWarn("[OSW Leaderboard] There's no enabled action named \"" + ShowActionName + "\". Create it and put it in a blocking queue.");
            return false;
        }

        // =====================================================================
        // SHOW ACTION — the code inside "OSW Leaderboard - Show"
        // =====================================================================
        /// <summary>
        /// [PATHS] Which board? The first of these that fits:
        ///   1. the "board" argument      (widgets, and a Set Argument sub-action)
        ///   2. what was typed after it   "!leaderboard streaks"  -> watch-streaks
        ///   3. the command itself        "!achievements"         -> achievements
        /// </summary>
        public static bool ShowAction(IInlineInvokeProxy cph, IDictionary<string, object> args)
        {
            string board = Arg(args, "board"), typed = Arg(args, "rawInput"), command = Arg(args, "command");

            int seconds;
            int.TryParse(Arg(args, "boardSeconds"), out seconds);

            // The settings window's Test button. Only through the argument, so a
            // viewer typing "!leaderboard sample" doesn't get it.
            if (board == SampleBoard) return ShowSample(cph, seconds > 0 ? seconds : LoadSettings(cph).DefaultSeconds);

            // An argument is a clear instruction: if that board doesn't exist, say
            // so. Don't go guessing from what a viewer happened to type.
            string asked = !string.IsNullOrWhiteSpace(board) ? board : (command + " " + typed).Trim();
            string id = !string.IsNullOrWhiteSpace(board) ? FindBoard(board) : FindBoard(typed) ?? FindBoard(command);
            if (id == null)
            {
                var all = SavedBoards();
                cph.LogWarn("[OSW Leaderboard] " + (asked.Length == 0 ? "Show: no board given." : "Show: no board matches \"" + asked + "\".") +
                            (all.Count > 0 ? " Boards with scores: " + string.Join(", ", all) + "." : " No widget has published scores yet."));
                return false;
            }
            return Show(cph, id, seconds);
        }

        // =====================================================================
        // SHOW — on screen, and wait until it's gone
        // =====================================================================
        /// <summary>
        /// Shows a board and WAITS until it has left the screen. Run it only from
        /// the action in the blocking queue; everyone else uses Request().
        /// </summary>
        /// <param name="seconds">Total time on screen. 0 = the time from the settings.</param>
        public static bool Show(IInlineInvokeProxy cph, string board, int seconds = 0)
        {
            string id = BoardId(board);
            LeaderboardFile data = LoadBoard(cph, id);
            if (data == null || data.Entries.Count == 0)
            {
                // Return without waiting, so an empty board doesn't hold up the queue.
                cph.LogInfo("[OSW Leaderboard] '" + id + "' has no scores yet, so there's nothing to show.");
                return false;
            }
            var settings = LoadSettings(cph);
            return Run(cph, id, data, seconds > 0 ? seconds : SecondsFor(settings, id), settings.People, true);
        }

        private static bool Run(IInlineInvokeProxy cph, string id, LeaderboardFile data, int seconds, int people, bool real)
        {
            int total = Clamp(seconds, MinSeconds, MaxSeconds) * 1000;
            people = Clamp(people, 1, MaxPeople);

            if (!string.IsNullOrEmpty(OnScreen(cph)))
                cph.LogWarn("[OSW Leaderboard] Another leaderboard is still on screen. Is \"" + ShowActionName + "\" in a blocking queue?");

            // "This board, this showing." Hide removes it, and that's how the
            // waiting loop below finds out.
            string ticket = id + "|" + Guid.NewGuid().ToString("N").Substring(0, 8);
            cph.SetGlobalVar(GlobalOnScreen, ticket, false);
            try
            {
                // ---- buffer before. The picture lookups happen during it. ----
                var clock = Stopwatch.StartNew();
                var before = real ? LoadShown(id) : new Dictionary<string, int>();
                FillPictures(cph, data, people, PictureBudgetMs);
                DateTime stamp = StampOf(id);
                if (clock.ElapsedMilliseconds < BufferMs) cph.Wait(BufferMs - (int)clock.ElapsedMilliseconds);
                if (OnScreen(cph) != ticket) return true;                     // hidden before it was up

                // ---- on screen -------------------------------------------------
                Send(cph, "show", id, data, people, before, total);
                clock.Restart();
                bool hidden = false;
                long nextCheck = CheckMs;
                while (clock.ElapsedMilliseconds < total)
                {
                    cph.Wait((int)Math.Max(1, Math.Min(100, total - clock.ElapsedMilliseconds)));
                    if (OnScreen(cph) != ticket) { hidden = true; break; }

                    // New scores? Not in the last 2 s: the board is leaving.
                    if (!real || clock.ElapsedMilliseconds < nextCheck || clock.ElapsedMilliseconds > total - 2000) continue;
                    nextCheck += CheckMs;
                    DateTime latest = StampOf(id);
                    if (latest == stamp) continue;
                    LeaderboardFile fresh = LoadBoard(cph, id);
                    if (fresh == null || fresh.Entries.Count == 0) continue;  // being written right now, or cleared: look again next time
                    stamp = latest;
                    data = fresh;
                    FillPictures(cph, data, people, 0);                       // 0 = stored pictures only, so the clock isn't held up
                    Send(cph, "update", id, data, people, before, 0);
                }
                if (hidden) cph.Wait(HideMs);

                // ---- buffer after ------------------------------------------------
                // [REMOVE] Not if the board was deleted meanwhile, or its old ranks
                // would come back as arrows next season.
                if (real && File.Exists(OSWData.GetFilePath(Tool, BoardFile(id)))) SaveShown(cph, id, data);
                cph.Wait(BufferMs);
                return true;
            }
            finally
            {
                // Runs whatever happens above, also after an error, so a board
                // can't be "on screen" forever.
                if (OnScreen(cph) == ticket) cph.SetGlobalVar(GlobalOnScreen, "", false);
            }
        }

        // =====================================================================
        // HIDE
        // =====================================================================
        /// <summary>
        /// Takes the board down now, and lets the waiting Show action finish early
        /// so the queue moves on. Keep this action OUT of the blocking queue, or it
        /// would wait for the board it's meant to remove.
        /// </summary>
        public static bool Hide(IInlineInvokeProxy cph)
        {
            cph.WebsocketBroadcastJson(new JObject { ["event"] = BroadcastEvent, ["op"] = "hide" }.ToString(Formatting.None));
            cph.SetGlobalVar(GlobalOnScreen, "", false);
            return true;
        }

        // =====================================================================
        // SAMPLE — the Test button, for a board nobody has published to yet
        // =====================================================================
        /// <summary>Shows made-up scores. Waits like Show does.</summary>
        public static bool ShowSample(IInlineInvokeProxy cph, int seconds)
        {
            string[] names = { "PixelPilot42", "NightOwl_TV", "Juniper", "CaptainMorsel", "LunaByte", "RetroRaccoon", "Sir Lagsalot", "MapleMoose", "QuietStorm", "BeanCounter" };
            string[] platforms = { "twitch", "youtube", "kick" };
            var data = new LeaderboardFile
            {
                Board = SampleBoard,
                Info = new LeaderboardInfo { Subtitle = "Sample scores" },
                Entries = names.Select((n, i) => new LeaderboardEntry(platforms[i % 3], "sample-" + i, n, 100 - i * 9)).ToList()
            };
            return Run(cph, data.Board, data, seconds, names.Length, false);
        }

        // =====================================================================
        // SETTINGS
        // =====================================================================
        /// <summary>Opens the settings window and waits until it's closed. True if the user saved.</summary>
        public static bool OpenSettings(IInlineInvokeProxy cph)
        {
            LeaderboardSettings result = null;
            var settings = LoadSettings(cph);
            var boards = SavedBoards().ToDictionary(b => b, b => TitleOf(LoadBoard(cph, b), b));

            DpiHelper.EnsureDpiAware();
            StaThread.Run(() =>
            {
                Application.EnableVisualStyles();
                try { Application.SetCompatibleTextRenderingDefault(false); }
                catch (InvalidOperationException) { /* already set earlier in this process: fine */ }

                // The window has no CPH of its own, so its buttons get their jobs passed in.
                using (var form = new LeaderboardSettingsForm(settings, boards,
                    (board, seconds) => StartTest(cph, board, seconds),
                    () => OSWPanels.OpenPicker(cph, Tool)))
                {
                    form.StartPosition = FormStartPosition.CenterScreen;
                    if (form.ShowDialog() == DialogResult.OK) result = form.Result;
                }
            });

            if (result == null) return false;
            OSWData.Save(Tool, "settings", result);
            cph.LogInfo("[OSW Leaderboard] Settings saved.");
            return true;
        }

        // The Test button. Goes through the real action and its queue, so it
        // also tests that the action exists.
        private static bool StartTest(IInlineInvokeProxy cph, string board, int seconds)
        {
            return Request(cph, string.IsNullOrEmpty(board) ? SampleBoard : board, seconds);
        }
        private const string SampleBoard = "sample";

        public static LeaderboardSettings LoadSettings(IInlineInvokeProxy cph)
        {
            LeaderboardSettings s = null;
            try { s = OSWData.Load<LeaderboardSettings>(Tool, "settings"); }
            catch (Exception ex) { cph.LogWarn("[OSW Leaderboard] settings.json couldn't be read (" + ex.Message + "). Using the defaults until it's fixed."); }
            if (s == null) s = new LeaderboardSettings();
            if (s.Seconds == null) s.Seconds = new Dictionary<string, int>();
            s.DefaultSeconds = Clamp(s.DefaultSeconds, MinSeconds, MaxSeconds);
            s.People = Clamp(s.People, 1, MaxPeople);
            return s;
        }

        private static int SecondsFor(LeaderboardSettings s, string id)
        {
            int own;
            return s.Seconds.TryGetValue(id, out own) && own > 0 ? own : s.DefaultSeconds;
        }

        // =====================================================================
        // SENDING
        // =====================================================================
        private static void Send(IInlineInvokeProxy cph, string op, string id, LeaderboardFile data, int people, Dictionary<string, int> before, int totalMs)
        {
            var info = data.Info ?? new LeaderboardInfo();
            var o = new JObject { ["event"] = BroadcastEvent, ["op"] = op, ["board"] = id };
            Put(o, "title", info.Title);
            Put(o, "subtitle", info.Subtitle);
            Put(o, "icon", info.Icon);
            Put(o, "currency", info.Currency);
            if (!string.IsNullOrEmpty(info.Unit))
                o["unit"] = string.IsNullOrEmpty(info.UnitPlural) ? (JToken)info.Unit : new JArray(info.Unit, info.UnitPlural);
            if (totalMs > 0) o["duration"] = totalMs / 1000.0;                // the overlay plans everything inside this

            int[] ranks = Ranks(data.Entries);
            var list = new JArray();
            for (int i = 0; i < data.Entries.Count && i < people; i++)
            {
                var e = data.Entries[i];
                var j = new JObject { ["user"] = e.User, ["value"] = e.Value, ["rank"] = ranks[i] };
                Put(j, "id", e.UserId);
                Put(j, "platform", Platform(e));
                Put(j, "valueText", e.ValueText);
                Put(j, "detail", e.Detail);
                Put(j, "avatar", e.Avatar);

                // Arrows compare with the last time the AUDIENCE saw this board,
                // not with the last score change. First showing ever: no arrows.
                int was;
                if (before.TryGetValue(Key(e), out was)) j["previousRank"] = was;
                else if (before.Count > 0) j["isNew"] = true;
                list.Add(j);
            }
            o["entries"] = list;
            cph.WebsocketBroadcastJson(o.ToString(Formatting.None));
        }

        private static void Put(JObject o, string key, string value)
        {
            if (!string.IsNullOrEmpty(value)) o[key] = value;
        }

        // Equal scores share a rank: 1, 2, 2, 4. The list is sorted already.
        private static int[] Ranks(List<LeaderboardEntry> list)
        {
            var r = new int[list.Count];
            for (int i = 0; i < r.Length; i++)
                r[i] = i > 0 && list[i].Value == list[i - 1].Value ? r[i - 1] : i + 1;
            return r;
        }

        // =====================================================================
        // PICTURES
        // =====================================================================
        // Only for people who'll be sent, and only when the board is shown: a
        // widget that publishes 500 people doesn't cause 500 lookups.
        // budgetMs: how long Twitch may be asked. After that (and always for
        // YouTube and Kick, which can't be asked) only stored pictures are used.
        // A picture Twitch does send is stored, so next time it's instant.
        private static void FillPictures(IInlineInvokeProxy cph, LeaderboardFile data, int people, int budgetMs)
        {
            OSWLib lib = null;
            var clock = Stopwatch.StartNew();
            foreach (var e in data.Entries.Take(people))
            {
                if (!string.IsNullOrWhiteSpace(e.Avatar)) continue;
                string p = Platform(e);
                if (p != "twitch" && p != "youtube" && p != "kick") continue;
                if ((e.UserId ?? "").StartsWith("sample-", StringComparison.Ordinal)) continue;
                try
                {
                    if (lib == null) lib = new OSWLib(cph, "OSW Leaderboard");
                    e.Avatar = lib.GetProfilePictureFor(p, e.UserId, e.User, clock.ElapsedMilliseconds < budgetMs);
                }
                catch (Exception ex)
                {
                    cph.LogWarn("[OSW Leaderboard] No picture for " + e.User + ": " + ex.Message);   // the overlay shows initials
                }
            }
        }

        // =====================================================================
        // BOTS
        // =====================================================================
        // BotEliminatorManager.IsExcluded() checks the platform of the CURRENT
        // EVENT. A leaderboard mixes platforms and may be published by a timer,
        // so this checks each person against the list of their own platform.
        private static BotEliminatorData LoadBots(IInlineInvokeProxy cph)
        {
            try { return new BotEliminatorManager(cph).Load(); }
            catch (Exception ex)
            {
                cph.LogWarn("[OSW Leaderboard] Bot list couldn't be read (" + ex.Message + "); nobody is skipped.");
                return null;
            }
        }

        private static bool IsBot(BotEliminatorData bots, LeaderboardEntry e)
        {
            if (bots == null) return false;
            string name = e.User.Trim().TrimStart('@');
            Func<List<string>, bool> on = list => list != null && list.Any(b => string.Equals((b ?? "").Trim().TrimStart('@'), name, StringComparison.OrdinalIgnoreCase));
            switch (Platform(e))
            {
                case "twitch": return on(bots.Twitch);
                case "youtube": return on(bots.YouTube);
                case "kick": return on(bots.Kick);
                default: return on(bots.Twitch) || on(bots.YouTube) || on(bots.Kick);
            }
        }

        // =====================================================================
        // FILES
        // =====================================================================
        private static string BoardFile(string id) { return "board_" + id; }
        private static string ShownFile(string id) { return "shown_" + id; }

        private static DateTime StampOf(string id)
        {
            return File.GetLastWriteTimeUtc(OSWData.GetFilePath(Tool, BoardFile(id)));   // a fixed old date if there's no file
        }

        private static LeaderboardFile LoadBoard(IInlineInvokeProxy cph, string id)
        {
            if (id == SampleBoard) return null;
            // A save replaces the file, so for a split second it's missing or in
            // use. Trying again a moment later is all it takes.
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    var f = OSWData.Load<LeaderboardFile>(Tool, BoardFile(id));
                    if (f == null && attempt < 3) { cph.Wait(40); continue; }
                    if (f != null && f.Entries == null) f.Entries = new List<LeaderboardEntry>();
                    return f;
                }
                catch (IOException) when (attempt < 4) { cph.Wait(40); }
                catch (Exception ex)
                {
                    cph.LogWarn("[OSW Leaderboard] board_" + id + ".json couldn't be read: " + ex.Message);
                    return null;
                }
            }
        }

        private static string ReadText(string path)
        {
            try { return File.ReadAllText(path); }
            catch (IOException) { return null; }                              // busy: treat it as different and save
        }

        private static Dictionary<string, int> LoadShown(string id)
        {
            try { return OSWData.Load<Dictionary<string, int>>(Tool, ShownFile(id)) ?? new Dictionary<string, int>(); }
            catch (Exception) { return new Dictionary<string, int>(); }       // only costs one round of arrows
        }

        private static void SaveShown(IInlineInvokeProxy cph, string id, LeaderboardFile data)
        {
            try
            {
                int[] ranks = Ranks(data.Entries);
                var map = new Dictionary<string, int>();
                for (int i = 0; i < ranks.Length; i++) map[Key(data.Entries[i])] = ranks[i];
                OSWData.Save(Tool, ShownFile(id), map);
            }
            catch (Exception ex) { cph.LogWarn("[OSW Leaderboard] Couldn't save the ranks of '" + id + "': " + ex.Message); }
        }

        /// <summary>Ids of every board that has been published, e.g. "achievements", "watch-streaks".</summary>
        public static List<string> SavedBoards()
        {
            return OSWData.GetAllSavedFiles(Tool)
                .Select(Path.GetFileNameWithoutExtension)
                .Where(n => n.StartsWith("board_", StringComparison.OrdinalIgnoreCase))
                .Select(n => n.Substring("board_".Length))
                .OrderBy(n => n)
                .ToList();
        }

        // =====================================================================
        // SMALL HELPERS
        // =====================================================================
        // "WatchStreaks", "watch_streaks" and "Watch Streaks" are all
        // "watch-streaks". The overlay uses the same rule. Anything that isn't a
        // letter, digit or dash is dropped, because the id ends up in a file name.
        public static string BoardId(string name)
        {
            string s = Regex.Replace((name ?? "").Trim(), "([a-z0-9])([A-Z])", "$1-$2");
            s = Regex.Replace(s, @"[\s_]+", "-").ToLowerInvariant();
            s = Regex.Replace(s, "[^a-z0-9-]", "").Trim('-');
            return s.Length > 40 ? s.Substring(0, 40) : s;
        }

        // [PATHS] Exact id first, then without looking at dashes ("watchstreaks"),
        // then "is it part of exactly one board's name?" ("streaks"). At least
        // three letters for that last one, so "!s" doesn't hit something by luck.
        private static string FindBoard(string asked)
        {
            string want = BoardId(asked);
            if (want.Length == 0) return null;
            var all = SavedBoards();
            if (all.Contains(want)) return want;

            Func<string, string> plain = b => b.Replace("-", "");
            want = plain(want);
            string same = all.FirstOrDefault(b => plain(b) == want);
            if (same != null) return same;
            var part = want.Length < 3 ? new List<string>() : all.Where(b => plain(b).Contains(want)).ToList();
            return part.Count == 1 ? part[0] : null;
        }

        private static string TitleOf(LeaderboardFile f, string id)
        {
            if (f != null && f.Info != null && !string.IsNullOrWhiteSpace(f.Info.Title)) return f.Info.Title;
            string s = id.Replace('-', ' ');
            return s.Length == 0 ? id : char.ToUpperInvariant(s[0]) + s.Substring(1);   // "watch-streaks" -> "Watch streaks"
        }

        private static string OnScreen(IInlineInvokeProxy cph) { return cph.GetGlobalVar<string>(GlobalOnScreen, false) ?? ""; }

        private static string Platform(LeaderboardEntry e) { return (e.Platform ?? "").Trim().ToLowerInvariant(); }

        // Who is this? Platform + ID, or platform + name if there's no ID.
        private static string Key(LeaderboardEntry e)
        {
            return Platform(e) + ":" + (string.IsNullOrWhiteSpace(e.UserId) ? e.User.Trim().ToLowerInvariant() : e.UserId.Trim());
        }

        private static int Clamp(int v, int lo, int hi) { return Math.Max(lo, Math.Min(hi, v)); }

        private static string Arg(IDictionary<string, object> args, string key)
        {
            object v;
            return args != null && args.TryGetValue(key, out v) && v != null ? v.ToString() : null;
        }
    }
}
