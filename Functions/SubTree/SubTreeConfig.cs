// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Functions/SubTree/SubTreeConfig.cs           Sub Tree v1.0.0
//
//  The ONE definition of the Subscriber Christmas Tree's settings.
//
//  STORAGE:
//    Saved by OSWData at  .../OSWData/SubTree/config.json
//    Edited from the Settings window (SubTreeSettingsForm.cs).
//
//  ADDING A SETTING LATER:
//    1) add a property with a default value here
//    2) clamp it in Sanitize()
//    3) a control in the Settings window
//    4) if the overlay needs it, one line in SubTreeOverlay.DisplayBlock
//    Newtonsoft fills in defaults for properties missing from an older
//    config.json, so old files upgrade themselves without a migration.
// ═══════════════════════════════════════════════════════════════════
using System;
using System.Linq;
using OSWTools.Data;

namespace OSWTools.Functions.SubTree
{
    public class SubTreeConfig
    {
        internal const string DataFolder = "SubTree";
        internal const string FileName   = "config.json";

        // ═════════════════════════════════════════════════════════════
        //  WHO GOES ON THE TREE
        // ═════════════════════════════════════════════════════════════

        public bool TwitchEnabled  { get; set; } = true;
        public bool KickEnabled    { get; set; } = true;
        public bool YouTubeEnabled { get; set; } = true;

        /// <summary>New subs (Twitch / Kick) and new members (YouTube).</summary>
        public bool IncludeNewSubs       { get; set; } = true;
        /// <summary>Resubs (Twitch / Kick) and member milestones (YouTube).</summary>
        public bool IncludeResubs        { get; set; } = true;
        /// <summary>People who gift subs or memberships.</summary>
        public bool IncludeGifters       { get; set; } = true;
        /// <summary>People who RECEIVE a gifted sub or membership.</summary>
        public bool IncludeGiftRecipients { get; set; } = true;

        // ═════════════════════════════════════════════════════════════
        //  ROTATION  (only runs when there are more people than slots)
        // ═════════════════════════════════════════════════════════════

        /// <summary>Each slot swaps to the next person after this many seconds...</summary>
        public int RotateEverySeconds  { get; set; } = 8;
        /// <summary>...plus up to this many random extra seconds, so slots don't swap together.</summary>
        public int RotateJitterSeconds { get; set; } = 5;

        /// <summary>
        /// true = when someone subs, resubs or gifts, they get a spot on the
        /// tree right away (an empty slot, or they replace someone).
        /// </summary>
        public bool SpotlightOnEvent { get; set; } = true;

        /// <summary>Flash the lights and celebrate the topper for new events.</summary>
        public bool Celebrate { get; set; } = true;

        // ═════════════════════════════════════════════════════════════
        //  LOOK  (sent to the overlay in every state message)
        // ═════════════════════════════════════════════════════════════

        /// <summary>"classic", "warm", "cool" or "brand".</summary>
        public string LightTheme { get; set; } = "classic";
        /// <summary>Percent of the bulbs that are lit (30–100).</summary>
        public int LightDensityPercent { get; set; } = 70;
        /// <summary>Glow radius, in thousandths of the stage width (5–40). Gene's tuned value: 20.</summary>
        public int GlowSize { get; set; } = 20;
        /// <summary>Halo strength, in percent (0–250). Gene's tuned value: 150.</summary>
        public int HaloPercent { get; set; } = 150;
        /// <summary>Bulb core size, in ten-thousandths of the stage width (10–60). Gene's tuned value: 20.</summary>
        public int CoreSize { get; set; } = 20;
        /// <summary>Twinkle speed in percent (25–300). 100 = normal.</summary>
        public int TwinkleSpeedPercent { get; set; } = 100;

        /// <summary>Topper key from toppers.js ("star", "santa", "tophat"...) or "none".</summary>
        public string Topper { get; set; } = "star";

        /// <summary>Brightness of tucked ornaments in percent (50–100).</summary>
        public int TuckedBrightnessPercent { get; set; } = 80;

        // ═════════════════════════════════════════════════════════════
        //  ALLOWED VALUES (shared by Sanitize and the Settings window)
        // ═════════════════════════════════════════════════════════════

        internal static readonly string[] LightThemes = { "classic", "warm", "cool", "brand" };

        // ═════════════════════════════════════════════════════════════
        //  LOAD / SAVE
        // ═════════════════════════════════════════════════════════════

        public static SubTreeConfig Load()
        {
            var cfg = OSWData.Load<SubTreeConfig>(DataFolder, FileName);
            if (cfg != null)
            {
                cfg.Sanitize();
                return cfg;
            }

            cfg = new SubTreeConfig();
            OSWData.Save(DataFolder, FileName, cfg);
            return cfg;
        }

        public void Save()
        {
            Sanitize();
            OSWData.Save(DataFolder, FileName, this);
        }

        /// <summary>A copy for the Settings window to edit, so Cancel changes nothing.</summary>
        public SubTreeConfig Clone()
        {
            return (SubTreeConfig)MemberwiseClone();   // every property is a value type or string
        }

        /// <summary>Keeps hand-edited config.json files inside safe ranges.</summary>
        public void Sanitize()
        {
            RotateEverySeconds      = Clamp(RotateEverySeconds, 3, 600);
            RotateJitterSeconds     = Clamp(RotateJitterSeconds, 0, 600);
            LightDensityPercent     = Clamp(LightDensityPercent, 30, 100);
            GlowSize                = Clamp(GlowSize, 5, 40);
            HaloPercent             = Clamp(HaloPercent, 0, 250);
            CoreSize                = Clamp(CoreSize, 10, 60);
            TwinkleSpeedPercent     = Clamp(TwinkleSpeedPercent, 25, 300);
            TuckedBrightnessPercent = Clamp(TuckedBrightnessPercent, 50, 100);

            LightTheme = (LightTheme ?? "").Trim().ToLowerInvariant();
            if (!LightThemes.Contains(LightTheme)) LightTheme = "classic";

            // The topper list lives in the overlay (toppers.js), so here we
            // only tidy the text. The engine checks it against the overlay's
            // list when one is connected.
            Topper = string.IsNullOrWhiteSpace(Topper) ? "star" : Topper.Trim().ToLowerInvariant();
        }

        private static int Clamp(int v, int min, int max)
        {
            return v < min ? min : (v > max ? max : v);
        }
    }
}
