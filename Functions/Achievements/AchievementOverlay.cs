// =============================================================================
// OSWTools — Functions/Achievements/AchievementOverlay.cs
//
// ★ NEW (2026-12-16): sends one achievement to the Streamworks Achievements
// overlay (osw-achievement-overlay.html). Used when the Achievement System's
// visual mode is "Streamworks Style Picker".
//
// THE MESSAGE (a WebSocket broadcast; overlays receive it as General.Custom):
//   { event: "OSW_Achievement", widget: "Achievements",
//     type:  "standard" | "multiplier" | "hype-train" | "exclusive",
//     title: achievement name, user, platform, avatar (profile picture URL
//     or ""), points }
//
// The overlay picks the colors, headline, celebration and timing from its
// look (the style picker's Alerts tab), so none of that is sent from here.
//
// LEARNING NOTE — why a broadcast and not an OBS call
//   The Premade mode drives OBS directly (show a video, set a text source).
//   A browser overlay is its own little program: we just tell every
//   connected overlay "this happened" and it draws the alert itself. That's
//   why the same look can be previewed live in the picker: the picker's
//   frame is the very same overlay page.
// =============================================================================

using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Achievements
{
    public static class AchievementOverlay
    {
        /// <summary>The overlay's widget id (its style-picker tab and look.json).</summary>
        public const string WidgetId = "Achievements";

        /// <summary>The broadcast's "event" name the overlay listens for.</summary>
        public const string EventName = "OSW_Achievement";

        /// <summary>
        /// The overlay's type id for an AchievementVisual.AlertType
        /// ("Standard", "Multiplier", "Hype", "Exclusive").
        /// </summary>
        public static string TypeFor(string alertType)
        {
            switch ((alertType ?? "").Trim().ToLowerInvariant())
            {
                case "exclusive": return "exclusive";
                case "multiplier": return "multiplier";
                case "hype":
                case "hypetrain":
                case "hype-train": return "hype-train";
                default: return "standard";
            }
        }

        /// <summary>Broadcasts one achievement to the overlay. Never throws.</summary>
        public static void Send(IInlineInvokeProxy cph, string title, string user, string platform,
                                string alertType, string avatarUrl, int points)
        {
            try
            {
                var o = new JObject
                {
                    ["event"] = EventName,
                    ["widget"] = WidgetId,
                    ["type"] = TypeFor(alertType),
                    ["title"] = title ?? "",
                    ["user"] = user ?? "",
                    ["platform"] = platform ?? "",
                    // Only web addresses: the overlay ignores anything else.
                    ["avatar"] = (avatarUrl ?? "").StartsWith("http", StringComparison.OrdinalIgnoreCase) ? avatarUrl : "",
                    ["points"] = points
                };
                cph.WebsocketBroadcastJson(o.ToString(Formatting.None));
            }
            catch (Exception ex)
            {
                try { cph.LogWarn("[SAS] Couldn't send the achievement to the overlay: " + ex.Message); } catch { }
            }
        }
    }
}
