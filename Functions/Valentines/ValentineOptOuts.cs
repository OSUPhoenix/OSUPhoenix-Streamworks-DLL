// =============================================================================
// OSWTools — Functions/Valentines/ValentineOptOuts.cs             ★ NEW FILE
//
// Remembers who doesn't want to receive hearts (the Opt Out action).
// Saved as OSWData/Valentines/optouts.json: person's key -> their name.
//
// It's read fresh each time. The file is tiny, and that way every loaded copy
// of the DLL sees the same list (the same choice BUEStore makes for its state).
// =============================================================================

using System.Collections.Generic;
using OSWTools.Data;
using OSWTools.Functions.Karma;

namespace OSWTools.Functions.Valentines
{
    internal static class ValentineOptOuts
    {
        private const string FileName = "optouts";
        private static readonly object _gate = new object();

        internal static bool Has(KarmaPerson person)
        {
            lock (_gate) return Load().ContainsKey(person.GetKey());
        }

        /// <summary>Flips someone's choice. True = they're now opted OUT.</summary>
        internal static bool Toggle(KarmaPerson person)
        {
            lock (_gate)
            {
                var all = Load();
                string key = person.GetKey();
                bool nowOut = !all.Remove(key);     // Remove() says whether it was there
                if (nowOut) all[key] = person.Name;
                OSWData.Save(ValentineConfig.Tool, FileName, all);
                return nowOut;
            }
        }

        // An unreadable file throws on purpose. The engine then sends nothing,
        // which is kinder than hearts for someone who asked not to get them.
        private static Dictionary<string, string> Load()
        {
            return OSWData.LoadOrDefault(ValentineConfig.Tool, FileName, new Dictionary<string, string>());
        }
    }
}
