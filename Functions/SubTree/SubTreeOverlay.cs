// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Functions/SubTree/SubTreeOverlay.cs          Sub Tree v1.0.1
//
//  Everything the engine SAYS to the tree overlay over the WebSocket.
//  One file = the whole contract, so the C# side and the HTML can't
//  drift apart.
//
//  HOW IT TRAVELS
//    CPH.WebsocketBroadcastJson(...) → every Streamer.bot WebSocket
//    client gets a General.Custom event. The overlay (tree-link.js)
//    listens for General.Custom and reads data.event.
//
//  THE MESSAGES  (data.event)
//    SubTree_State   everything at once: look settings + who's in every
//                    slot. Sent when the overlay says hello, when settings
//                    are saved, and when the roster is cleared.
//    SubTree_Slot    one slot changed: { slot, sub | null, isNew }
//                    sub = null means "empty this slot".
//    SubTree_Fx      an effect: { fx: "flash" | "chase" }
//    SubTree_Hello   NEW (v1.0.1): "overlay, please introduce yourself".
//                    Sent when the engine has something to show but no
//                    overlay has said hello since the DLL loaded (e.g. the
//                    code was recompiled while OBS stayed connected). The
//                    overlay answers with its hello, and the tree rebuilds.
//
//  THE OVERLAY SAYS (DoAction → "Sub Tree - Overlay", arg "op")
//    hello    { slots: 18, toppers: "star,santa,tophat" }
//    testSub / flash / chase   (debug buttons)
// ═══════════════════════════════════════════════════════════════════
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.SubTree
{
    internal sealed class SubTreeOverlay
    {
        internal const string EvState = "SubTree_State";
        internal const string EvSlot  = "SubTree_Slot";
        internal const string EvFx    = "SubTree_Fx";
        internal const string EvHello = "SubTree_Hello";

        private readonly IInlineInvokeProxy _cph;

        internal SubTreeOverlay(IInlineInvokeProxy cph)
        {
            _cph = cph;
        }

        private void Send(object payload)
        {
            _cph.WebsocketBroadcastJson(JsonConvert.SerializeObject(payload));
        }

        /// <summary>Full picture: look + every slot. The overlay redraws from this.</summary>
        internal void State(SubTreeConfig cfg, string[] assignments, int rosterCount)
        {
            var slots = new List<object>();
            foreach (string key in assignments)
                slots.Add(MemberBlock(SubTreeRoster.Find(key)));

            Send(new
            {
                @event   = EvState,
                display  = DisplayBlock(cfg),
                slots    = slots,
                roster   = rosterCount,
                rotating = rosterCount > assignments.Length
            });
        }

        /// <summary>Several slot changes, sent one message each (in order).</summary>
        internal void Slots(IEnumerable<SlotChange> changes)
        {
            foreach (var c in changes)
            {
                Send(new
                {
                    @event = EvSlot,
                    slot   = c.Slot,
                    sub    = c.Key == null ? null : MemberBlock(SubTreeRoster.Find(c.Key)),
                    isNew  = c.IsNew
                });
            }
        }

        internal void Fx(string fx)
        {
            Send(new { @event = EvFx, fx = fx });
        }

        /// <summary>NEW: ask every connected tree overlay to send its hello again.</summary>
        internal void RequestHello()
        {
            Send(new { @event = EvHello });
        }

        /// <summary>The look settings the overlay applies. Field names match tree-link.js.</summary>
        internal static object DisplayBlock(SubTreeConfig cfg)
        {
            return new
            {
                theme       = cfg.LightTheme,
                density     = cfg.LightDensityPercent / 100.0,
                glow        = cfg.GlowSize / 1000.0,
                halo        = cfg.HaloPercent / 100.0,
                core        = cfg.CoreSize / 10000.0,
                twinkle     = cfg.TwinkleSpeedPercent / 100.0,
                topper      = cfg.Topper,
                tucked      = cfg.TuckedBrightnessPercent / 100.0,
                celebrate   = cfg.Celebrate
            };
        }

        /// <summary>What the overlay needs to draw one ornament. null for an unknown key.</summary>
        internal static object MemberBlock(SubTreeMember m)
        {
            if (m == null) return null;
            return new
            {
                key      = m.Key,        // stable identity: same key = same person (bounce, don't swap)
                name     = m.Name,
                platform = m.Platform,
                avatar   = m.Avatar ?? "",
                kind     = m.PrimaryKind
            };
        }
    }
}
