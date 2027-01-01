// =============================================================================
// OSWTools — Functions/Valentines/ValentineOverlay.cs             ★ NEW FILE (step 3)
//
// Everything the DLL says to the heart overlay. One file = the whole contract,
// the same idea as SubTreeOverlay. If you change a name here, change it in
// "Valentine Hearts Overlay.html" too (search there for Valentine_Heart).
//
// HOW IT TRAVELS
//   WebsocketBroadcastJson ──► every overlay connected to Streamer.bot gets a
//   General.Custom event ──► ours looks at data.event and ignores the rest.
//
// THE MESSAGE
//   { "event": "Valentine_Heart", "message": "BE MINE", "kind": "good",
//     "from": "Alex", "to": "Sam", "seconds": 4.5, "showNames": true }
//
// The overlay only draws. It doesn't know the rules, the love scores or the
// message list, so reading its code tells nobody how the feature works.
// =============================================================================

using System;
using Newtonsoft.Json;
using OSWTools.Functions.Karma;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Valentines
{
    internal static class ValentineOverlay
    {
        internal const string EvHeart = "Valentine_Heart";

        /// <summary>
        /// Drops one heart. Returns "" or what went wrong. It never throws: the
        /// love is already saved by now, and chat should still hear about it.
        /// </summary>
        internal static string Heart(IInlineInvokeProxy cph, ValentineConfig cfg, string message, KarmaDeed kind, string from, string to)
        {
            try
            {
                cph.WebsocketBroadcastJson(JsonConvert.SerializeObject(new
                {
                    // LEARNING NOTE: "event" is a C# keyword. The @ says "I mean the name".
                    @event    = EvHeart,
                    message   = message,
                    kind      = kind.ToString().ToLowerInvariant(),
                    from      = from,
                    to        = to,
                    seconds   = cfg.HeartSeconds,
                    showNames = cfg.ShowNames
                }));
                return "";
            }
            catch (Exception ex) { return ex.Message; }
        }
    }
}
