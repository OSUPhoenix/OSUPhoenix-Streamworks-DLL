// =============================================================================
// OSWTools — Functions/Karma/KarmaBook.cs                         ★ NEW FILE
//
// THE PART OTHER FEATURES USE.
//
//   var lib   = new OSWLib(CPH, "Valentines");
//   var book  = KarmaBook.Open("Valentines", rules, lib.LogWarn);
//
//   var alex  = KarmaPerson.Viewer("twitch", "111", "Alex");
//   var sam   = KarmaPerson.Viewer("twitch", "222", "Sam");
//
//   var result = book.Record(alex, sam, KarmaDeed.Bad);     // Alex did it TO Sam
//   if (result.Success)
//       lib.LogInfo("Sam's feeling: " + result.Data.Before.Points
//                                     + " -> " + result.Data.After.Points);
//
// WHY "BOOKS"?
//   Every feature gets its own file, so clearing Valentine's data can't touch
//   the karma of another project. Opening a book is cheap: do it in each action.
//
// WHY Record() RETURNS A RESULT INSTEAD OF THROWING
//   It uses the DLL's existing OSWApiResult<T>: Success, Data, Error. The
//   caller must know whether the karma was SAVED before it shows anything on
//   stream, and `if (!result.Success)` is easy to get right.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using OSWTools.Utilities;

namespace OSWTools.Functions.Karma
{
    public sealed class KarmaBook
    {
        private readonly string         _id;
        private readonly KarmaRules     _rules;
        private readonly Action<string> _warn;

        private KarmaBook(string id, KarmaRules rules, Action<string> warn)
        {
            _id    = id;
            _rules = rules;
            _warn  = warn;
        }

        /// <summary>Opens a book. The file is created by the first change.</summary>
        /// <param name="name">Your feature's name. Becomes OSWData/Karma/book_&lt;name&gt;.json.</param>
        /// <param name="rules">Points and level names. Left out: +10 / -10 and no levels.</param>
        /// <param name="warn">Where warnings go, normally lib.LogWarn.</param>
        public static KarmaBook Open(string name, KarmaRules rules = null, Action<string> warn = null)
        {
            // Same clean-up rule as leaderboard names: safe to use in a file name.
            string id = OSWLeaderboards.BoardId(name);
            if (id.Length == 0) throw new ArgumentException("A karma book needs a name with letters or digits.", "name");
            return new KarmaBook(id, rules ?? new KarmaRules(), warn);
        }

        // ═════════════════════════════════════════════════════════════════════
        //  SOMETHING HAPPENED
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// "from" did something to "to". Changes how TO feels about FROM, and
        /// saves it before returning. Success = it's on disk.
        /// </summary>
        public OSWApiResult<KarmaChange> Record(KarmaPerson from, KarmaPerson to, KarmaDeed deed)
        {
            string fromKey = from == null ? "" : from.GetKey();
            string toKey   = to   == null ? "" : to.GetKey();
            if (fromKey.Length == 0 || toKey.Length == 0)
                return OSWApiResult<KarmaChange>.Fail("Both people need a platform and an ID or a name.");
            if (fromKey == toKey)
                return OSWApiResult<KarmaChange>.Fail("Nobody can give karma to themselves.");

            KarmaChange result = null;
            try
            {
                KarmaStore.Change(_id, _warn, data =>
                {
                    DateTime now = DateTime.UtcNow;
                    Meet(data, fromKey, from, now);
                    Meet(data, toKey, to, now);

                    // The bond lives with the person who FEELS it: the receiver.
                    Dictionary<string, KarmaBond> feelings;
                    if (!data.Bonds.TryGetValue(toKey, out feelings))
                        data.Bonds[toKey] = feelings = new Dictionary<string, KarmaBond>();

                    KarmaBond bond;
                    feelings.TryGetValue(fromKey, out bond);
                    KarmaFeeling before = Describe(bond);
                    if (bond == null) feelings[fromKey] = bond = new KarmaBond();

                    bond.Points = _rules.KeepInRange(bond.Points + _rules.PointsFor(deed));
                    if      (deed == KarmaDeed.Good) bond.Good++;
                    else if (deed == KarmaDeed.Bad)  bond.Bad++;
                    else                             bond.Neutral++;
                    bond.LastUtc = now;

                    result = new KarmaChange
                    {
                        From = data.People[fromKey].Copy(), To = data.People[toKey].Copy(),
                        Deed = deed, Before = before, After = Describe(bond)
                    };
                    return true;
                });
            }
            catch (Exception ex)
            {
                return OSWApiResult<KarmaChange>.Fail("The karma couldn't be saved: " + ex.Message);
            }
            return OSWApiResult<KarmaChange>.Ok(result);
        }

        // ═════════════════════════════════════════════════════════════════════
        //  QUESTIONS
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// How does "of" feel about "toward"? The order matters. Never null:
        /// strangers get 0 points and HasHistory = false.
        /// </summary>
        public KarmaFeeling Feeling(KarmaPerson of, KarmaPerson toward)
        {
            string ofKey = of == null ? "" : of.GetKey(), towardKey = toward == null ? "" : toward.GetKey();
            return KarmaStore.Read(_id, _warn, data =>
            {
                Dictionary<string, KarmaBond> feelings;
                KarmaBond bond = null;
                if (data.Bonds.TryGetValue(ofKey, out feelings)) feelings.TryGetValue(towardKey, out bond);
                return Describe(bond);
            });
        }

        /// <summary>
        /// The highest counts, best first. Ties go to whoever got there first.
        ///
        /// LEARNING NOTE: we add the bonds up each time and don't keep separate
        /// totals. A saved total is a second copy of the truth, and one missed
        /// update makes it wrong forever. Adding up can't drift, and even
        /// thousands of bonds take a few milliseconds.
        /// </summary>
        public List<KarmaRank> Top(KarmaCount count, int howMany = 10)
        {
            bool byGiver = count == KarmaCount.Given || count == KarmaCount.GoodGiven || count == KarmaCount.BadGiven;

            return KarmaStore.Read(_id, _warn, data =>
            {
                var totals = new Dictionary<string, int>();
                var last   = new Dictionary<string, DateTime>();
                foreach (var holder in data.Bonds)              // holder = who received the deeds
                    foreach (var about in holder.Value)         // about  = who did them
                    {
                        int n = Pick(about.Value, count);
                        if (n <= 0) continue;
                        string key = byGiver ? about.Key : holder.Key;

                        int soFar;
                        totals.TryGetValue(key, out soFar);     // 0 when it isn't there yet
                        totals[key] = soFar + n;

                        DateTime latest;
                        if (!last.TryGetValue(key, out latest) || about.Value.LastUtc > latest) last[key] = about.Value.LastUtc;
                    }

                return totals
                    .OrderByDescending(t => t.Value)
                    .ThenBy(t => last[t.Key])
                    .Take(Math.Max(0, howMany))
                    .Select(t => new KarmaRank { Person = PersonFor(data, t.Key), Value = t.Value })
                    .ToList();
            });
        }

        // ═════════════════════════════════════════════════════════════════════
        //  NAMES
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Learn who someone is without any karma, e.g. from a First Words
        /// trigger. Needed on YouTube and Kick, where a name can't be looked up.
        /// Safe to call often: it only writes for a new person, a changed name,
        /// or someone we haven't seen for a day. True = something was saved.
        /// </summary>
        public bool Remember(KarmaPerson person)
        {
            string key = person == null ? "" : person.GetKey();
            if (key.Length == 0) return false;
            return KarmaStore.Change(_id, _warn, data => Meet(data, key, person, DateTime.UtcNow));
        }

        /// <summary>
        /// Everyone with this name on this platform, most recently seen first.
        /// A LIST, because YouTube display names aren't unique. With more than
        /// one match, ask the viewer; don't guess who gets the karma.
        /// </summary>
        public List<KarmaPerson> FindByName(string platform, string name)
        {
            string p = KarmaPerson.Viewer(platform, "", "").Platform;
            string want = ProfileHelper.CleanHandle(name);   // drops @, capitals and invisible characters
            if (p.Length == 0 || want.Length == 0) return new List<KarmaPerson>();
            return KarmaStore.Read(_id, _warn, data => data.People.Values
                .Where(x => x.Platform == p && ProfileHelper.CleanHandle(x.Name) == want)
                .OrderByDescending(x => x.LastSeenUtc)
                .Select(x => x.Copy())
                .ToList());
        }

        // ═════════════════════════════════════════════════════════════════════
        //  END OF SEASON
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Forgets everyone and everything in this book. Unless keepCopy is
        /// false, one copy of the finished season is kept until the next Clear.
        /// </summary>
        public void Clear(bool keepCopy = true) { KarmaStore.Clear(_id, keepCopy, _warn); }

        /// <summary>
        /// Oops-button for Clear. False when there's nothing to bring back, or
        /// when new karma was already recorded (it won't overwrite that).
        /// </summary>
        public bool UndoClear() { return KarmaStore.UndoClear(_id, _warn); }

        // ═════════════════════════════════════════════════════════════════════
        //  HELPERS
        // ═════════════════════════════════════════════════════════════════════

        // Adds or updates someone in the address book. True = something changed.
        private static bool Meet(KarmaBookData data, string key, KarmaPerson who, DateTime now)
        {
            KarmaPerson known;
            if (!data.People.TryGetValue(key, out known))
            {
                known = who.Copy();
                known.LastSeenUtc = now;
                data.People[key] = known;
                return true;
            }
            bool renamed = who.Name.Length > 0 && who.Name != known.Name;
            if (!renamed && (now - known.LastSeenUtc).TotalHours < 24) return false;
            if (renamed) known.Name = who.Name;
            known.LastSeenUtc = now;
            return true;
        }

        private KarmaFeeling Describe(KarmaBond b)
        {
            if (b == null) return new KarmaFeeling { Level = _rules.LevelFor(null) };
            return new KarmaFeeling
            {
                HasHistory = true, Points = b.Points, Level = _rules.LevelFor(b),
                Good = b.Good, Bad = b.Bad, Neutral = b.Neutral
            };
        }

        private static int Pick(KarmaBond b, KarmaCount count)
        {
            switch (count)
            {
                case KarmaCount.GoodGiven:
                case KarmaCount.GoodReceived: return b.Good;
                case KarmaCount.BadGiven:
                case KarmaCount.BadReceived:  return b.Bad;
                default:                      return b.Good + b.Bad + b.Neutral;
            }
        }

        private static KarmaPerson PersonFor(KarmaBookData data, string key)
        {
            KarmaPerson p;
            // Only missing if someone edited the file by hand. Show the key then.
            return data.People.TryGetValue(key, out p) ? p.Copy() : new KarmaPerson { Name = key };
        }
    }
}
