// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Functions/SubTree/SubTreeRoster.cs           Sub Tree v1.0.0
//
//  The list of everyone who belongs on the tree this season.
//
//  STORAGE:
//    .../OSWData/SubTree/roster.json   (survives Streamer.bot restarts)
//
//  WHY A STATIC CACHE:
//    Streamer.bot builds a fresh engine for every action run, but the DLL
//    itself stays loaded, so a static field lives for the whole session.
//    The rotation timer runs every couple of seconds; reading roster.json
//    from disk each time would be wasteful. So the list is read from disk
//    once, kept in memory, and written back only when it changes.
//
//  ONE PERSON = ONE ENTRY PER PLATFORM:
//    Matched by user ID first (IDs never change, names can), then by login
//    name for events that don't carry an ID. "Alex" on Kick and "Alex" on
//    Twitch are two different people and get two entries.
// ═══════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using OSWTools.Data;

namespace OSWTools.Functions.SubTree
{
    /// <summary>What someone did to earn their spot. One person can be several.</summary>
    internal enum SubTreeKind { NewSub, Resub, Gifter, GiftRecipient }

    internal sealed class SubTreeMember
    {
        public string Platform { get; set; } = "";   // "twitch" | "kick" | "youtube"
        public string UserId   { get; set; } = "";
        public string Login    { get; set; } = "";   // lower-case login / handle
        public string Name     { get; set; } = "";   // display name shown on the ornament
        public string Avatar   { get; set; } = "";   // profile picture URL ("" = overlay draws initials)

        public bool IsSub           { get; set; }
        public bool IsResub         { get; set; }
        public bool IsGifter        { get; set; }
        public bool IsGiftRecipient { get; set; }
        public int  GiftsGiven      { get; set; }

        public DateTime FirstSeenUtc { get; set; }
        public DateTime LastEventUtc { get; set; }

        /// <summary>Made by the Test button. Lives in memory only, never saved to roster.json.</summary>
        [JsonIgnore]
        public bool IsTest { get; set; }

        /// <summary>Unique key, e.g. "twitch:12345" (or "kick:name:alex" with no ID).</summary>
        [JsonIgnore]
        public string Key
        {
            get
            {
                if (!string.IsNullOrEmpty(UserId)) return Platform + ":" + UserId;
                return Platform + ":name:" + (Login ?? Name ?? "").ToLowerInvariant();
            }
        }

        /// <summary>The main reason they're on the tree, for the overlay (gifter wins).</summary>
        [JsonIgnore]
        public string PrimaryKind
        {
            get
            {
                if (IsGifter)        return "gifter";
                if (IsResub)         return "resub";
                if (IsSub)           return "sub";
                if (IsGiftRecipient) return "gifted";
                return "sub";
            }
        }
    }

    /// <summary>Who an event was about, before it's merged into the roster.</summary>
    internal sealed class SubTreeCandidate
    {
        public string      Platform;
        public string      UserId;
        public string      Login;
        public string      Name;
        public string      Avatar;
        public SubTreeKind Kind;
        public int         Gifts;   // gifters only: how many they gave in this event
    }

    internal sealed class RosterUpsert
    {
        public SubTreeMember Member;
        public bool          IsNewPerson;
    }

    internal static class SubTreeRoster
    {
        private const string FileName = "roster.json";

        private static readonly object _lock = new object();
        private static List<SubTreeMember> _members;   // null until first use

        // ── reading ───────────────────────────────────────────────────

        private static List<SubTreeMember> Members
        {
            get
            {
                if (_members == null)
                {
                    _members = OSWData.Load<List<SubTreeMember>>(SubTreeConfig.DataFolder, FileName)
                               ?? new List<SubTreeMember>();
                    _members.RemoveAll(m => m == null || string.IsNullOrEmpty(m.Platform));
                }
                return _members;
            }
        }

        internal static int Count
        {
            get { lock (_lock) return Members.Count; }
        }

        /// <summary>A copy of the list, safe to loop over while events keep arriving.</summary>
        internal static List<SubTreeMember> Snapshot()
        {
            lock (_lock) return Members.ToList();
        }

        internal static SubTreeMember Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            lock (_lock) return Members.FirstOrDefault(m => m.Key == key);
        }

        /// <summary>Counts per platform, for the Settings window and logs.</summary>
        internal static Dictionary<string, int> CountByPlatform()
        {
            lock (_lock)
                return Members.Where(m => !m.IsTest)
                              .GroupBy(m => m.Platform)
                              .ToDictionary(g => g.Key, g => g.Count());
        }

        internal static int TestCount
        {
            get { lock (_lock) return Members.Count(m => m.IsTest); }
        }

        // ── writing ───────────────────────────────────────────────────

        /// <summary>
        /// Adds someone, or updates them if they're already on the list.
        /// Newer non-empty details win (name changes, new avatar).
        /// </summary>
        internal static RosterUpsert Upsert(SubTreeCandidate c, DateTime nowUtc, bool isTest = false)
        {
            lock (_lock)
            {
                var list = Members;
                string id    = c.UserId ?? "";
                string login = (c.Login ?? "").ToLowerInvariant();

                // 1) same platform + same ID   2) same platform + same login (when either has no ID)
                SubTreeMember m = null;
                if (id.Length > 0)
                    m = list.FirstOrDefault(x => x.Platform == c.Platform && x.UserId == id);
                if (m == null && login.Length > 0)
                    m = list.FirstOrDefault(x => x.Platform == c.Platform && x.Login == login
                                              && (x.UserId.Length == 0 || id.Length == 0));

                bool isNew = m == null;
                if (isNew)
                {
                    m = new SubTreeMember { Platform = c.Platform, FirstSeenUtc = nowUtc, IsTest = isTest };
                    list.Add(m);
                }

                if (id.Length > 0)                          m.UserId = id;
                if (login.Length > 0)                       m.Login  = login;
                if (!string.IsNullOrWhiteSpace(c.Name))     m.Name   = c.Name.Trim();
                if (string.IsNullOrWhiteSpace(m.Name))      m.Name   = m.Login;
                if (!string.IsNullOrWhiteSpace(c.Avatar))   m.Avatar = c.Avatar.Trim();

                switch (c.Kind)
                {
                    case SubTreeKind.NewSub:        m.IsSub = true; break;
                    case SubTreeKind.Resub:         m.IsResub = true; break;
                    case SubTreeKind.GiftRecipient: m.IsGiftRecipient = true; break;
                    case SubTreeKind.Gifter:
                        m.IsGifter = true;
                        m.GiftsGiven += Math.Max(1, c.Gifts);
                        break;
                }
                m.LastEventUtc = nowUtc;

                if (!isTest) Save();
                return new RosterUpsert { Member = m, IsNewPerson = isNew };
            }
        }

        /// <summary>Start a new season: forget everyone.</summary>
        internal static void Clear()
        {
            lock (_lock)
            {
                Members.Clear();
                Save();
            }
        }

        /// <summary>Remove only the test people (real subscribers stay).</summary>
        internal static int ClearTests()
        {
            lock (_lock) return Members.RemoveAll(m => m.IsTest);
        }

        /// <summary>Drop the cache so the next read comes from disk (after a hand edit).</summary>
        internal static void Reload()
        {
            lock (_lock) _members = null;
        }

        private static void Save()
        {
            // Caller holds the lock. Test people are never written to disk.
            var real = (_members ?? new List<SubTreeMember>()).Where(m => !m.IsTest).ToList();
            OSWData.Save(SubTreeConfig.DataFolder, FileName, real);
        }
    }
}
