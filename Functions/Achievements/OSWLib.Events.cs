// =============================================================================
// OSWTools — Functions/Events/OSWLib.Events.cs                   ★ NEW (shared event layer)
//
// Convenience doors onto OSWEvents for code that already has a Lib:
//
//     var e = Lib.ReadStreamEvent();
//
// Exactly the same as OSWEvents.Read(CPH). Engines inside the DLL that hold a
// CPH but no Lib (e.g. GifBattlerEngine) call OSWEvents.Read(cph) directly.
// =============================================================================

using OSWTools.Functions.Events;

namespace OSWTools
{
    public partial class OSWLib
    {
        /// <summary>Read the event that triggered this action. Never null, never throws.</summary>
        public OSWStreamEvent ReadStreamEvent() => OSWEvents.Read(_CPH);

        /// <summary>Read the current event as a kind you already know (single-trigger actions).</summary>
        public OSWStreamEvent ReadStreamEventAs(OSWEventKind kind) => OSWEvents.ReadAs(_CPH, kind);
    }
}
