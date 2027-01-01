// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Functions/SubTree/SubTreeRotation.cs         Sub Tree v1.0.0
//
//  The tree's "brain": who hangs in which slot, and when each slot
//  swaps to someone new.
//
//  THE RULES
//    • Fewer people than slots: everyone gets a slot and stays there.
//      The rest of the slots stay empty.
//    • More people than slots: every slot runs its own timer
//      (RotateEverySeconds + a random 0..RotateJitterSeconds). When it
//      runs out, the slot swaps to the next person who ISN'T on the tree,
//      going round the list in order, so everyone gets a turn before
//      anyone repeats.
//    • Spotlight: when someone subs/resubs/gifts, they go up right away:
//      an empty slot if there is one, otherwise they replace someone.
//      If they're already showing, their ornament just bounces.
//
//  NO STREAMER.BOT CALLS IN HERE
//    This class only works with keys ("twitch:12345") and times, and
//    returns a list of changes. The engine turns those changes into
//    overlay messages. Keeping it pure means it can be unit-tested
//    without Streamer.bot running (see the tests in the project notes).
//
//  THREADING
//    Streamer.bot can run the Record action and the Rotate timer at the
//    same moment, so every public method takes the same lock.
// ═══════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace OSWTools.Functions.SubTree
{
    /// <summary>One slot changing. Key == null means "make this slot empty".</summary>
    internal sealed class SlotChange
    {
        public int    Slot;
        public string Key;
        public bool   IsNew;   // true = celebrate (bounce) this ornament

        public override string ToString() => $"slot {Slot} -> {Key ?? "(empty)"}{(IsNew ? " *new*" : "")}";
    }

    internal sealed class SubTreeRotation
    {
        private readonly object _lock = new object();
        private readonly Random _rng;

        private string[]   _assign   = new string[0];   // key shown in each slot (null = empty)
        private DateTime[] _next     = new DateTime[0]; // when each slot swaps next (MinValue = not scheduled)
        private int        _rr;                         // round-robin position in the roster
        private readonly Dictionary<string, DateTime> _lastSpotlight = new Dictionary<string, DateTime>();

        internal SubTreeRotation(int? seed = null)
        {
            _rng = seed.HasValue ? new Random(seed.Value) : new Random();
        }

        /// <summary>How many slots the connected overlay has. 0 = no overlay yet.</summary>
        internal int SlotCount
        {
            get { lock (_lock) return _assign.Length; }
        }

        /// <summary>A copy of who's in each slot (null = empty).</summary>
        internal string[] Assignments()
        {
            lock (_lock) return (string[])_assign.Clone();
        }

        /// <summary>
        /// The overlay told us how many slots it has. Same number as before =
        /// keep everyone where they are (an OBS refresh shouldn't reshuffle the
        /// tree). Different number = start fresh.
        /// </summary>
        internal bool SetSlotCount(int count)
        {
            lock (_lock)
            {
                count = Math.Max(0, Math.Min(count, 500));
                if (count == _assign.Length) return false;
                _assign = new string[count];
                _next   = new DateTime[count];
                return true;
            }
        }

        /// <summary>Empty every slot (new season / roster cleared).</summary>
        internal List<SlotChange> Clear()
        {
            lock (_lock)
            {
                var changes = new List<SlotChange>();
                for (int i = 0; i < _assign.Length; i++)
                {
                    if (_assign[i] != null) changes.Add(new SlotChange { Slot = i, Key = null });
                    _assign[i] = null;
                    _next[i]   = DateTime.MinValue;
                }
                _rr = 0;
                _lastSpotlight.Clear();
                return changes;
            }
        }

        /// <summary>
        /// Makes the slots match the roster without any timed swaps:
        /// removes people no longer on the roster and fills empty slots.
        /// </summary>
        internal List<SlotChange> Sync(IList<string> roster, DateTime now, int everySec, int jitterSec)
        {
            lock (_lock)
            {
                var changes = new List<SlotChange>();
                SyncLocked(roster, now, everySec, jitterSec, changes);
                return changes;
            }
        }

        /// <summary>
        /// Called by the Rotate timer. Fills empty slots, then swaps every slot
        /// whose time is up (only when there are more people than slots).
        /// </summary>
        internal List<SlotChange> Tick(IList<string> roster, DateTime now, int everySec, int jitterSec)
        {
            lock (_lock)
            {
                var changes = new List<SlotChange>();
                SyncLocked(roster, now, everySec, jitterSec, changes);
                if (!IsRotating(roster)) return changes;

                for (int i = 0; i < _assign.Length; i++)
                {
                    if (_next[i] == DateTime.MinValue || now < _next[i]) continue;

                    string key = NextHidden(roster);
                    if (key != null)
                    {
                        _assign[i] = key;
                        changes.Add(new SlotChange { Slot = i, Key = key });
                    }
                    _next[i] = now.AddSeconds(Interval(everySec, jitterSec));
                }
                return changes;
            }
        }

        /// <summary>
        /// Put someone on the tree right now (they just subbed, resubbed or
        /// gifted). cooldownSec stops the same person bouncing twice when one
        /// purchase fires two events (e.g. Gift Bomb + Gift Sub).
        /// </summary>
        internal List<SlotChange> Spotlight(string key, IList<string> roster, DateTime now,
                                            int everySec, int jitterSec, int cooldownSec = 15)
        {
            lock (_lock)
            {
                var changes = new List<SlotChange>();
                if (_assign.Length == 0 || string.IsNullOrEmpty(key)) return changes;

                DateTime last;
                if (_lastSpotlight.TryGetValue(key, out last) && (now - last).TotalSeconds < cooldownSec)
                    return changes;
                _lastSpotlight[key] = now;

                int slot = Array.IndexOf(_assign, key);
                if (slot < 0)
                {
                    // 1) an empty slot  2) someone who wasn't JUST spotlighted
                    //    (so a gift bomb doesn't knock the previous recipient
                    //    straight off again)  3) anyone.
                    var empty = Enumerable.Range(0, _assign.Length).Where(i => _assign[i] == null).ToList();
                    var settled = Enumerable.Range(0, _assign.Length)
                                            .Where(i => !RecentlySpotlit(_assign[i], now, 60)).ToList();
                    if (empty.Count > 0)        slot = empty[_rng.Next(empty.Count)];
                    else if (settled.Count > 0) slot = settled[_rng.Next(settled.Count)];
                    else                        slot = _rng.Next(_assign.Length);
                    _assign[slot] = key;
                }

                changes.Add(new SlotChange { Slot = slot, Key = key, IsNew = true });

                // Give them a full turn before this slot swaps again.
                _next[slot] = IsRotating(roster)
                    ? now.AddSeconds(Interval(everySec, jitterSec))
                    : DateTime.MinValue;

                // Keep everything else tidy (e.g. fill slots if the roster grew).
                SyncLocked(roster, now, everySec, jitterSec, changes);
                return changes;
            }
        }

        // ── internals (caller holds the lock) ─────────────────────────

        private bool IsRotating(IList<string> roster)
        {
            return roster.Count > _assign.Length;
        }

        private bool RecentlySpotlit(string key, DateTime now, int withinSec)
        {
            DateTime t;
            return key != null && _lastSpotlight.TryGetValue(key, out t) && (now - t).TotalSeconds < withinSec;
        }

        private void SyncLocked(IList<string> roster, DateTime now, int everySec, int jitterSec,
                                List<SlotChange> changes)
        {
            var onRoster = new HashSet<string>(roster);

            // 1) Remove anyone who isn't on the roster any more, and duplicates.
            var seen = new HashSet<string>();
            for (int i = 0; i < _assign.Length; i++)
            {
                string k = _assign[i];
                if (k == null) continue;
                if (!onRoster.Contains(k) || !seen.Add(k))
                {
                    _assign[i] = null;
                    changes.Add(new SlotChange { Slot = i, Key = null });
                }
            }

            // 2) Fill empty slots with people who aren't showing.
            for (int i = 0; i < _assign.Length; i++)
            {
                if (_assign[i] != null) continue;
                string key = NextHidden(roster);
                if (key == null) break;
                _assign[i] = key;
                changes.Add(new SlotChange { Slot = i, Key = key });
            }

            // 3) Timers: only needed while rotating. A slot that has never had a
            //    timer gets a random start somewhere in the first cycle, so the
            //    slots begin out of step with each other.
            bool rotating = IsRotating(roster);
            for (int i = 0; i < _assign.Length; i++)
            {
                if (!rotating)
                    _next[i] = DateTime.MinValue;
                else if (_next[i] == DateTime.MinValue)
                    _next[i] = now.AddSeconds(_rng.NextDouble() * (everySec + jitterSec));
            }

            // 4) Forget old spotlight times so the dictionary can't grow forever.
            if (_lastSpotlight.Count > 1000)
            {
                foreach (var k in _lastSpotlight.Where(p => (now - p.Value).TotalMinutes > 5)
                                                .Select(p => p.Key).ToList())
                    _lastSpotlight.Remove(k);
            }
        }

        /// <summary>Next person (in roster order) who isn't in a slot. null = everyone's showing.</summary>
        private string NextHidden(IList<string> roster)
        {
            if (roster.Count == 0) return null;
            var shown = new HashSet<string>(_assign.Where(k => k != null));
            for (int n = 0; n < roster.Count; n++)
            {
                string key = roster[_rr % roster.Count];
                _rr = (_rr + 1) % roster.Count;
                if (!shown.Contains(key)) return key;
            }
            return null;
        }

        private double Interval(int everySec, int jitterSec)
        {
            return everySec + _rng.NextDouble() * Math.Max(0, jitterSec);
        }
    }
}
