// =============================================================================
// OSWTools — Functions/Valentines/ValentineConfig.cs              ★ NEW FILE
//
// Every setting of the Valentines feature, and the starting list of messages.
// Saved as OSWData/Valentines/config.json. Change it with the
// "Valentines - Settings" window, or by hand. Changes work right away.
//
// CHANGED 2026-12-22: the cooldown setting and its chat reply are gone.
// Streamer.bot's own command and reward cooldowns do that job. An older
// config.json that still has them loads fine; they're simply ignored.
//
// ADDING A SETTING LATER: add a property with a default value here. Files made
// before it existed get the default by themselves.
//
// ⚠ A TRAP WORTH KNOWING: LISTS WITH DEFAULTS
//   Newtonsoft ADDS what's in the file to a list that already has items. If
//   Messages started out filled, every load would add the defaults again and
//   your deleted ones would come back. So lists start as null, and Tidy()
//   fills them only when the file had none.
// =============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using OSWTools.Data;
using OSWTools.Functions.Karma;

namespace OSWTools.Functions.Valentines
{
    /// <summary>One message that can be stamped on a heart.</summary>
    public class ValentineMessage
    {
        public string Text { get; set; } = "";

        /// <summary>Good, Bad or Neutral. Saved as a word, so the file is easy to edit.</summary>
        [JsonConverter(typeof(StringEnumConverter))]
        public KarmaDeed Kind { get; set; }

        /// <summary>The check box: may this one be picked?</summary>
        public bool Allowed { get; set; } = true;
    }

    public class ValentineConfig
    {
        internal const string Tool     = "Valentines";     // folder under OSWData/
        internal const string FileName = "config";

        // ── Sending ──────────────────────────────────────────────────────────
        public bool Enabled { get; set; } = true;

        /// <summary>Off = nobody can send a bad heart, and random never picks one.</summary>
        public bool AllowBadHearts { get; set; } = true;

        // What "random" picks. Shares, not percentages: 40/40/20 and 2/2/1 mean
        // the same. It's by KIND, so a long list of good messages doesn't make
        // good hearts more likely.
        public int RandomGoodShare    { get; set; } = 40;
        public int RandomBadShare     { get; set; } = 40;
        public int RandomNeutralShare { get; set; } = 20;

        // ── Overlay ──────────────────────────────────────  ★ NEW (step 3) ──
        /// <summary>How long a heart rests on screen, in seconds (2 to 30).</summary>
        public double HeartSeconds { get; set; } = 4.5;

        /// <summary>The small From / To tag under each heart.</summary>
        public bool ShowNames { get; set; } = true;

        // ── Channel points and achievements ──────────────  ★ NEW (step 5) ──
        /// <summary>Give Twitch channel points back when a heart can't be sent.</summary>
        public bool RefundRewards { get; set; } = true;

        /// <summary>Tell the Achievement System about every heart.</summary>
        public bool SendToAchievements { get; set; } = true;

        // ── Love ─────────────────────────────────────────────────────────────
        public int GoodPoints { get; set; } = 10;
        public int BadPoints  { get; set; } = -10;
        public List<KarmaLevel> Levels { get; set; }        // null on purpose, see the trap above
        public string MixedLevel { get; set; } = "It's complicated";

        // ── Chat replies ─────────────────────────────────────────────────────
        // Clear one ("") to turn that reply off.
        // Tokens: {from} {to} {message} {love} {change} {level}
        //         {theirLove} {theirLevel} (only in Msg_Love)
        public string Msg_Good      { get; set; } = "{from} gave {to} a candy heart: \"{message}\" 💗 {to}'s love for {from}: {love} ({level})";
        public string Msg_Bad       { get; set; } = "{from} gave {to} a sour heart: \"{message}\" 💔 {to}'s love for {from}: {love} ({level})";
        public string Msg_Neutral   { get; set; } = "{from} gave {to} a candy heart: \"{message}\" 🍬";
        public string Msg_Everyone  { get; set; } = "{from} tossed a candy heart to the whole chat: \"{message}\" 🍬";
        public string Msg_Love      { get; set; } = "{to}'s love for {from}: {love} ({level}). {from}'s love for {to}: {theirLove} ({theirLevel}).";
        public string Msg_LoveUsage { get; set; } = "@{from} add a name to see how they feel about you.";
        public string Msg_OptedOut  { get; set; } = "@{from} nobody can send you hearts now. Use the command again to turn them back on.";
        public string Msg_OptedIn   { get; set; } = "@{from} you can receive hearts again.";
        public string Msg_Refunded  { get; set; } = "@{from} your channel points were refunded.";      // ★ step 5
        // Msg_NotFound doesn't repeat {to}: it's whatever the viewer typed, and
        // your bot shouldn't say just anything out loud. The same goes for Msg_TwoFound.
        public string Msg_NotFound  { get; set; } = "@{from} I couldn't find that person. They may need to say something in chat first.";
        public string Msg_TwoFound  { get; set; } = "@{from} more than one person here has that name, so I can't tell who you mean.";
        public string Msg_Self      { get; set; } = "@{from} self-love is great, but this heart needs someone else.";
        public string Msg_Bot       { get; set; } = "@{from} bots don't eat candy.";
        public string Msg_Refused   { get; set; } = "@{from} {to} isn't taking hearts right now.";
        public string Msg_NoBad     { get; set; } = "@{from} sour hearts are turned off.";
        public string Msg_NoScores  { get; set; } = "@{from} nobody is on that board yet.";      // ★ step 4
        public string Msg_Problem   { get; set; } = "@{from} that heart got lost in the mail. Please try again.";

        // ── Messages ─────────────────────────────────────────────────────────
        public List<ValentineMessage> Messages { get; set; }   // null on purpose, see the trap above

        // ═════════════════════════════════════════════════════════════════════
        //  LOAD / SAVE
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Never null. A typo in a hand-edited file falls back to the defaults
        /// for now and says so; your file is left alone so you can fix it.
        /// </summary>
        public static ValentineConfig Load(Action<string> warn = null)
        {
            ValentineConfig cfg;
            try
            {
                // A crash in the middle of a save can leave only the backup file.
                string path = FileManager.GetFilePath(Tool, FileName), backup = FileManager.GetBackupPath(path);
                // So can a save that's happening right now (★ step 5: the settings
                // window), so give that a moment before stepping in.
                for (int i = 0; i < 10 && !File.Exists(path) && File.Exists(backup); i++) Thread.Sleep(30);
                if (!File.Exists(path) && File.Exists(backup)) File.Copy(backup, path);

                cfg = OSWData.Load<ValentineConfig>(Tool, FileName);
            }
            catch (Exception ex)
            {
                if (warn != null) warn("config.json couldn't be read, so the defaults are used until it's fixed. " + ex.Message);
                cfg = new ValentineConfig();
                cfg.Tidy();
                return cfg;
            }

            bool isNew = cfg == null;
            if (isNew) cfg = new ValentineConfig();
            cfg.Tidy();
            if (isNew)
            {
                try { cfg.Save(); }                            // so there's a file to edit
                catch (Exception ex) { if (warn != null) warn("config.json couldn't be created. " + ex.Message); }
            }
            return cfg;
        }

        public void Save()
        {
            Tidy();
            OSWData.Save(Tool, FileName, this);
        }

        private void Tidy()
        {
            RandomGoodShare    = Math.Max(0, RandomGoodShare);
            RandomBadShare     = Math.Max(0, RandomBadShare);
            RandomNeutralShare = Math.Max(0, RandomNeutralShare);
            HeartSeconds       = Math.Max(2, Math.Min(30, HeartSeconds));      // ★ step 3
            if (Messages == null) Messages = DefaultMessages();
            Messages.RemoveAll(m => m == null);
            if (Levels == null || Levels.Count == 0) Levels = DefaultLevels();
        }

        // ═════════════════════════════════════════════════════════════════════
        //  QUESTIONS
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>The messages of one kind that are checked AND fit on a heart.</summary>
        public List<string> Pickable(KarmaDeed kind)
        {
            if (kind == KarmaDeed.Bad && !AllowBadHearts) return new List<string>();
            return Messages
                .Where(m => m.Kind == kind && m.Allowed && ValentineHeartText.Problem(m.Text).Length == 0)
                .Select(m => ValentineHeartText.Clean(m.Text))
                .ToList();
        }

        /// <summary>Our settings in the shape the Karma engine wants.</summary>
        internal KarmaRules ToKarmaRules()
        {
            return new KarmaRules
            {
                GoodPoints = GoodPoints, BadPoints = BadPoints, NeutralPoints = 0,
                Levels = Levels, MixedName = MixedLevel ?? ""
            };
        }

        // ═════════════════════════════════════════════════════════════════════
        //  STARTING VALUES
        // ═════════════════════════════════════════════════════════════════════

        public static List<KarmaLevel> DefaultLevels()
        {
            return new List<KarmaLevel>
            {
                new KarmaLevel(50,   "Smitten"),
                new KarmaLevel(10,   "Crush"),
                new KarmaLevel(-9,   "Just friends"),
                new KarmaLevel(-49,  "Cold shoulder"),
                new KarmaLevel(-100, "Heartbroken")
            };
        }

        /// <summary>Good and neutral: all 26 from the approved heart page. Bad: new.</summary>
        public static List<ValentineMessage> DefaultMessages()
        {
            var list = new List<ValentineMessage>();
            Add(list, KarmaDeed.Good,
                "BE MINE", "XOXO", "HUG ME", "CUTIE PIE", "TRUE LOVE", "KISS ME", "SO FINE", "MY HERO", "SOUL MATE", "ME + YOU",
                "SAY YES", "ALL MINE", "YOU ROCK", "LOVE YOU", "BFF", "GG BAE", "LURK LOVE", "BIG W", "BEST PAL", "LUV U FAM", "HEART U", "MARRY ME", "U R HOT", "LOVE BUG");
            Add(list, KarmaDeed.Bad,
                "AS IF", "NOPE", "GO AWAY", "GET LOST", "NOT YOU", "BYE", "MEH", "JUST NO", "HARD PASS", "CAN YOU NOT", "BITE ME", "NOT TODAY", "NO THX", "YOU WISH", "ICK", "TRULY NEVER",
                "BIG L", "SKILL ISSUE", "TOUCH GRASS", "LEFT ON READ", "FRIEND ZONE", "LAG LORD");
            Add(list, KarmaDeed.Neutral,
                "TEXT ME", "FOLLOW ME", "CLIP IT", "MUTE", "MOD ME", "TIRED", "HYPE?",
                "STAY COZY", "1V1 ME", "RAID ME", "NEXT");
            return list;
        }

        private static void Add(List<ValentineMessage> list, KarmaDeed kind, params string[] texts)
        {
            foreach (string t in texts) list.Add(new ValentineMessage { Text = t, Kind = kind });
        }
    }
}
