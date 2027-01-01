// =============================================================================
// OSWTools — Functions/Karma/KarmaModels.cs                       ★ NEW FILE
//
// THE SHAPES OF KARMA DATA. Read this file first; it's the map.
//
// WHAT KARMA IS
//   A reusable engine that remembers how people feel about each other. It
//   knows nothing about hearts or Valentine's Day. A feature opens its own
//   "book", reports good, bad and neutral deeds, and asks for the results.
//
// THE BIG IDEA: A FEELING HAS A DIRECTION
//   "Sam's feeling about Alex" and "Alex's feeling about Sam" are two separate
//   records (two "bonds"). When Alex does something bad to Sam:
//       Sam's feeling about Alex goes DOWN
//       Alex's feeling about Sam doesn't change
//
// WHY GOOD AND BAD ARE COUNTED SEPARATELY
//   With only one number, 0 could mean "never met" or "ten good and ten bad".
//   Fallout: New Vegas solves this with two counters, fame and infamy. We keep
//   the score (Points) AND the counters (Good, Bad, Neutral).
//
// WHAT'S IN THE FILE   OSWData/Karma/book_<name>.json
//   People   "twitch:111" -> name, platform, ID
//   Bonds    "twitch:222" (who FEELS it) -> "twitch:111" (about WHOM) -> bond
//
// Property names are also the JSON keys. Renaming one later would make old
// files load as if that value were missing, so add new ones, never rename.
// =============================================================================

using System;
using System.Collections.Generic;
using OSWTools.Functions.Events;
using OSWTools.Utilities;

namespace OSWTools.Functions.Karma
{
    /// <summary>
    /// What kind of thing someone did. Saved as a NUMBER in the JSON, so never
    /// renumber these. New ones go at the end.
    /// </summary>
    public enum KarmaDeed
    {
        Good    = 0,
        Bad     = 1,
        Neutral = 2
    }

    /// <summary>What a leaderboard counts. Used by KarmaBook.Top().</summary>
    public enum KarmaCount
    {
        Given,          // every deed someone did
        Received,       // every deed done to someone
        GoodGiven,
        BadGiven,
        GoodReceived,
        BadReceived
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  WHO
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>Someone (or something) in a karma book.</summary>
    public class KarmaPerson
    {
        /// <summary>"twitch", "youtube", "kick", or your own word such as "faction".</summary>
        public string Platform { get; set; } = "";

        /// <summary>The platform's user ID. Names can change, IDs can't.</summary>
        public string Id { get; set; } = "";

        /// <summary>Latest name we saw. For showing only, never for matching up records.</summary>
        public string Name { get; set; } = "";

        /// <summary>When we last saw them (UTC), to the nearest day or so.</summary>
        public DateTime LastSeenUtc { get; set; }

        /// <summary>A viewer: KarmaPerson.Viewer("Twitch", "12345", "Sam").</summary>
        public static KarmaPerson Viewer(string platform, string userId, string userName)
        {
            // Reuses the shared event reader's rule, so "TWITCH" and "Twitch " match.
            return new KarmaPerson
            {
                Platform = OSWEvents.NormalizePlatform(platform).ToLowerInvariant(),
                Id       = (userId ?? "").Trim(),
                Name     = (userName ?? "").Trim().TrimStart('@')
            };
        }

        /// <summary>
        /// Something that isn't a viewer, for later projects:
        /// KarmaPerson.Thing("faction", "Raiders").
        /// </summary>
        public static KarmaPerson Thing(string kind, string name)
        {
            return new KarmaPerson
            {
                Platform = (kind ?? "").Trim().ToLowerInvariant(),
                Id       = ProfileHelper.CleanHandle(name),
                Name     = (name ?? "").Trim()
            };
        }

        /// <summary>
        /// The key used in the file: "twitch:12345". With no ID we fall back to
        /// the name ("twitch:name:sam"). "" means there's too little to go on.
        /// A method and not a property, so it isn't saved in the JSON.
        /// </summary>
        public string GetKey()
        {
            if (string.IsNullOrWhiteSpace(Platform)) return "";
            if (!string.IsNullOrWhiteSpace(Id)) return Platform + ":" + Id;
            string clean = ProfileHelper.CleanHandle(Name);
            return clean.Length == 0 ? "" : Platform + ":name:" + clean;
        }

        internal KarmaPerson Copy() => (KarmaPerson)MemberwiseClone();
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  WHAT'S SAVED
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>One person's feeling about one other person.</summary>
    public class KarmaBond
    {
        public int Points  { get; set; }
        public int Good    { get; set; }
        public int Bad     { get; set; }
        public int Neutral { get; set; }

        /// <summary>When the last deed happened (UTC). Also breaks ties on leaderboards.</summary>
        public DateTime LastUtc { get; set; }
    }

    /// <summary>Everything in one book_&lt;name&gt;.json file.</summary>
    public class KarmaBookData
    {
        /// <summary>Lets a future DLL recognize and upgrade an older file.</summary>
        public int FileVersion { get; set; } = 1;

        public Dictionary<string, KarmaPerson> People { get; set; }
            = new Dictionary<string, KarmaPerson>();

        /// <summary>Outer key: who feels it. Inner key: about whom.</summary>
        public Dictionary<string, Dictionary<string, KarmaBond>> Bonds { get; set; }
            = new Dictionary<string, Dictionary<string, KarmaBond>>();
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  THE RULES (each feature brings its own)
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>A named level that starts at a score, e.g. "Crush" from 10 points.</summary>
    public class KarmaLevel
    {
        public string Name  { get; set; } = "";
        public int    From  { get; set; }

        public KarmaLevel() { }                       // the JSON reader needs this one
        public KarmaLevel(int from, string name) { From = from; Name = name; }
    }

    /// <summary>
    /// How a feature wants karma to work. The rules are NOT saved in the book:
    /// they belong in the feature's own settings. Changing a level name takes
    /// effect at once; changing the points only affects deeds from then on.
    /// </summary>
    public class KarmaRules
    {
        public int GoodPoints    { get; set; } = 10;
        public int BadPoints     { get; set; } = -10;
        public int NeutralPoints { get; set; } = 0;

        /// <summary>The score can't leave this range, so nobody is ever beyond winning back.</summary>
        public int Lowest  { get; set; } = -100;
        public int Highest { get; set; } = 100;

        /// <summary>In any order. A score gets the highest level it has reached.</summary>
        public List<KarmaLevel> Levels { get; set; } = new List<KarmaLevel>();

        /// <summary>Shown when there's plenty of good AND bad, e.g. "It's complicated". "" = off.</summary>
        public string MixedName { get; set; } = "";

        /// <summary>How many of each it takes before a bond can be "mixed".</summary>
        public int MixedFrom { get; set; } = 3;

        public int PointsFor(KarmaDeed deed)
        {
            switch (deed)
            {
                case KarmaDeed.Good: return GoodPoints;
                case KarmaDeed.Bad:  return BadPoints;
                default:             return NeutralPoints;
            }
        }

        public int KeepInRange(int points) => Math.Max(Lowest, Math.Min(Highest, points));

        /// <summary>The level name for a bond. "" if the rules have no levels.</summary>
        public string LevelFor(KarmaBond bond)
        {
            int points = bond == null ? 0 : bond.Points;

            // Mixed = enough of both, and neither is more than double the other.
            if (bond != null && !string.IsNullOrEmpty(MixedName))
            {
                int less = Math.Min(bond.Good, bond.Bad), more = Math.Max(bond.Good, bond.Bad);
                if (less >= Math.Max(1, MixedFrom) && less * 2 >= more) return MixedName;
            }

            KarmaLevel best = null, lowest = null;
            foreach (var level in Levels ?? new List<KarmaLevel>())
            {
                if (level == null) continue;
                if (lowest == null || level.From < lowest.From) lowest = level;
                if (level.From <= points && (best == null || level.From > best.From)) best = level;
            }
            // A score below every level still gets the lowest one, not a blank.
            var found = best ?? lowest;
            return found == null ? "" : found.Name;
        }
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  THE ANSWERS (copies, so changing one never changes the book)
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>How one person feels about another right now.</summary>
    public class KarmaFeeling
    {
        /// <summary>False if nothing has ever happened between them.</summary>
        public bool   HasHistory { get; internal set; }
        public int    Points     { get; internal set; }
        public string Level      { get; internal set; } = "";
        public int    Good       { get; internal set; }
        public int    Bad        { get; internal set; }
        public int    Neutral    { get; internal set; }
    }

    /// <summary>What one deed did: the receiver's feeling about the doer, before and after.</summary>
    public class KarmaChange
    {
        public KarmaPerson  From   { get; internal set; }
        public KarmaPerson  To     { get; internal set; }
        public KarmaDeed    Deed   { get; internal set; }
        public KarmaFeeling Before { get; internal set; }
        public KarmaFeeling After  { get; internal set; }

        /// <summary>Can be smaller than the rule says, when the score hit its limit.</summary>
        public int  PointsMoved  => After.Points - Before.Points;
        public bool LevelChanged => Before.Level != After.Level;
    }

    /// <summary>One row of KarmaBook.Top().</summary>
    public class KarmaRank
    {
        public KarmaPerson Person { get; internal set; }
        public int         Value  { get; internal set; }
    }
}
