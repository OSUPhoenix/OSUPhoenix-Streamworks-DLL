// =============================================================================
// OSWTools — Functions/Karma/KarmaStore.cs                        ★ NEW FILE
//
// Loads and saves karma books, one change at a time. Features never use this
// directly; they go through KarmaBook.
//
// IT REUSES the DLL's storage (Data/OSWData.cs, which writes safely and keeps
// a .bak) and the "Mutate" idea from WatchStreakStore: load -> change -> save
// as ONE step, so two hearts sent at the same moment can't erase each other.
//
// ── THREE THINGS IT DOES DIFFERENTLY, AND WHY ────────────────────────────────
//
// 1. A NAMED MUTEX instead of lock(...)
//    A lock works inside one loaded copy of the DLL. ProcessOnce.cs explains
//    that Streamer.bot can load several copies, each with its own locks. A
//    named mutex belongs to Windows, so all copies share it. Think of one key
//    to one room: whoever has the key goes in, everyone else waits.
//
// 2. IT CHECKS THE FILE BEFORE TRUSTING ITS MEMORY
//    (Same trick as BUEStore.) The book stays in memory for speed, but if the
//    file's date or size changed, because another copy of the DLL or you
//    edited it, it's read again.
//
// 3. IT RESTORES THE BACKUP BEFORE GIVING UP
//    Saving removes the old file a split second before the new one takes its
//    place. If the PC crashes right then, only the .bak is left. We bring
//    that back. Starting blank would lose everyone's karma, and later saves
//    would overwrite the good backup too.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Newtonsoft.Json;
using OSWTools.Data;

namespace OSWTools.Functions.Karma
{
    internal static class KarmaStore
    {
        /// <summary>Folder under OSWData/.</summary>
        internal const string Tool = "Karma";

        // How long to wait for our turn. A save takes milliseconds, so running
        // out means something is badly stuck, and an error beats a frozen action.
        private const int WaitForTurnMs = 10000;

        // One book held in memory, and what its file looked like at that time.
        private sealed class Entry
        {
            public KarmaBookData Data;
            public DateTime      Stamp;
            public long          Size;
        }

        private static readonly Dictionary<string, Entry> _cache = new Dictionary<string, Entry>();
        private static readonly object _cacheGate = new object();   // guards the dictionary itself

        private static string BookFile(string id)       { return "book_" + id; }
        private static string LastSeasonFile(string id) { return "lastseason_" + id; }

        // ═════════════════════════════════════════════════════════════════════
        //  READ AND CHANGE
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Look at a book without changing it. Copy what you need: don't let the
        /// live objects leave the function.
        /// </summary>
        internal static T Read<T>(string id, Action<string> warn, Func<KarmaBookData, T> look)
        {
            return OneAtATime(id, () => look(Load(id, warn)));
        }

        /// <summary>
        /// Change a book and save it, as one step. The function returns true when
        /// it changed something; on false nothing is written.
        ///
        /// ALL OR NOTHING: if the change or the save fails, the copy in memory is
        /// thrown away and the error goes to the caller. Memory and file can't
        /// end up telling different stories.
        /// </summary>
        internal static bool Change(string id, Action<string> warn, Func<KarmaBookData, bool> change)
        {
            return OneAtATime(id, () =>
            {
                try
                {
                    KarmaBookData data = Load(id, warn);
                    if (!change(data)) return false;
                    OSWData.Save(Tool, BookFile(id), data);
                    Remember(id, data);
                    return true;
                }
                catch
                {
                    Forget(id);
                    throw;
                }
            });
        }

        // ═════════════════════════════════════════════════════════════════════
        //  END OF SEASON
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Empties the book. With keepCopy, the finished season is saved first,
        /// replacing the season before it. An already empty book never replaces
        /// that copy, so clicking twice can't destroy it.
        /// </summary>
        internal static void Clear(string id, bool keepCopy, Action<string> warn)
        {
            OneAtATime(id, () =>
            {
                KarmaBookData data = Load(id, warn);
                if (keepCopy && data.Bonds.Count > 0)
                {
                    // Save keeps a .bak of what it replaces, which would leave
                    // TWO old seasons on disk. Delete removes both files first.
                    OSWData.Delete(Tool, LastSeasonFile(id));
                    OSWData.Save(Tool, LastSeasonFile(id), data);
                }
                OSWData.Delete(Tool, BookFile(id));   // the .bak goes too, or it would be "restored"
                Forget(id);
                return true;
            });
        }

        /// <summary>
        /// Brings the last cleared season back. Refuses (false) when there's no
        /// copy, or when the current book already has new karma in it.
        /// </summary>
        internal static bool UndoClear(string id, Action<string> warn)
        {
            return OneAtATime(id, () =>
            {
                if (Load(id, warn).Bonds.Count > 0) return false;
                var old = OSWData.Load<KarmaBookData>(Tool, LastSeasonFile(id));
                if (old == null) return false;
                Tidy(old);
                OSWData.Save(Tool, BookFile(id), old);
                Remember(id, old);
                return true;
            });
        }

        // ═════════════════════════════════════════════════════════════════════
        //  LOADING
        // ═════════════════════════════════════════════════════════════════════

        // Only call this while holding the mutex.
        private static KarmaBookData Load(string id, Action<string> warn)
        {
            string file = BookFile(id);
            string path = OSWData.GetFilePath(Tool, file);
            string backup = path + ".bak";

            // 1. Crashed in the middle of a save? Put the backup back.
            if (!File.Exists(path) && File.Exists(backup) && OSWData.RestoreBackup(Tool, file))
                Say(warn, "The book '" + id + "' was missing after an interrupted save. Restored its backup.");

            // 2. Is the copy in memory still right?
            var info = new FileInfo(path);
            DateTime stamp = info.Exists ? info.LastWriteTimeUtc : DateTime.MinValue;
            long size = info.Exists ? info.Length : -1;
            lock (_cacheGate)
            {
                Entry e;
                if (_cache.TryGetValue(id, out e) && e.Stamp == stamp && e.Size == size) return e.Data;
            }

            // 3. Read it. No file at all simply means a new book.
            KarmaBookData data = info.Exists ? TryLoad(file) : new KarmaBookData();
            if (data == null)
            {
                // The file is damaged. Keep it for a look later, then try the backup.
                File.Copy(path, path + ".damaged", true);
                if (OSWData.RestoreBackup(Tool, file)) data = TryLoad(file);
                Say(warn, data != null
                    ? "The book '" + id + "' was damaged. Restored its backup; the very last change may be missing."
                    : "The book '" + id + "' and its backup can't be read, so it starts empty. The old file is kept as " + path + ".damaged");
                if (data == null) data = new KarmaBookData();
            }

            Tidy(data);
            Remember(id, data);
            return data;
        }

        // null = the contents make no sense. A file that's only BUSY (a virus
        // scanner, say) is not damaged: try again, then let the error out.
        private static KarmaBookData TryLoad(string file)
        {
            for (int attempt = 1; ; attempt++)
            {
                try { return OSWData.Load<KarmaBookData>(Tool, file); }
                catch (JsonException) { return null; }
                catch (IOException) when (attempt < 4) { Thread.Sleep(40); }
            }
        }

        // A hand-edited file can have holes in it. Fill them so the rest of the
        // code never has to check for null.
        private static void Tidy(KarmaBookData d)
        {
            if (d.People == null) d.People = new Dictionary<string, KarmaPerson>();
            if (d.Bonds == null)  d.Bonds  = new Dictionary<string, Dictionary<string, KarmaBond>>();
            RemoveEmpty(d.People);
            RemoveEmpty(d.Bonds);
            foreach (var about in d.Bonds.Values) RemoveEmpty(about);
        }

        private static void RemoveEmpty<T>(Dictionary<string, T> map) where T : class
        {
            // Collect first, remove second: a dictionary can't change while
            // you're looping over it.
            var empty = new List<string>();
            foreach (var pair in map) if (pair.Value == null) empty.Add(pair.Key);
            foreach (string key in empty) map.Remove(key);
        }

        // ═════════════════════════════════════════════════════════════════════
        //  MEMORY
        // ═════════════════════════════════════════════════════════════════════

        private static void Remember(string id, KarmaBookData data)
        {
            var info = new FileInfo(OSWData.GetFilePath(Tool, BookFile(id)));
            lock (_cacheGate)
                _cache[id] = new Entry
                {
                    Data  = data,
                    Stamp = info.Exists ? info.LastWriteTimeUtc : DateTime.MinValue,
                    Size  = info.Exists ? info.Length : -1
                };
        }

        private static void Forget(string id)
        {
            lock (_cacheGate) _cache.Remove(id);
        }

        // ═════════════════════════════════════════════════════════════════════
        //  ONE AT A TIME
        // ═════════════════════════════════════════════════════════════════════

        private static T OneAtATime<T>(string id, Func<T> job)
        {
            // Same naming style as ProcessOnce.cs. The process ID keeps two
            // Streamer.bot installs apart. Keep this name forever: old and new
            // copies of the DLL must agree on it.
            string name = @"Local\OSWTools.Karma." + id + "." + Process.GetCurrentProcess().Id;
            using (var mutex = new Mutex(false, name))
            {
                bool myTurn;
                try { myTurn = mutex.WaitOne(WaitForTurnMs); }
                catch (AbandonedMutexException) { myTurn = true; }   // the last owner died; it's ours now
                if (!myTurn) throw new TimeoutException("The karma book '" + id + "' stayed busy for " + WaitForTurnMs / 1000 + " seconds.");

                try { return job(); }
                finally { mutex.ReleaseMutex(); }   // runs even after an error, so nobody waits forever
            }
        }

        private static void Say(Action<string> warn, string text)
        {
            if (warn == null) return;
            try { warn("[Karma] " + text); } catch { /* a log problem must not stop a save */ }
        }
    }
}
