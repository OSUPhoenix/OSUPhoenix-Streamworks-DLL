// =============================================================================
// OSWTools — Functions/watchstreak/WatchStreakStore.cs
//
// NEW FILE. Loads and saves the Watch Streak's two JSON files through the
// DLL's EXISTING storage layer (Data/OSWData.cs → SafeWriter atomic writes
// with .bak backups). Nothing in this file talks to Streamer.bot.
//
//   OSWData\WatchStreak\streaks.json  — stream counters + every viewer
//   OSWData\WatchStreak\config.json   — streamer settings
//
// WHAT CHANGED FROM THE ORIGINAL
//   The original stored streaks in Streamer.bot Twitch user variables
//   (CPH.SetTwitchUserVar "latestStreak"). User variables are per-platform
//   and you can only read them one platform at a time, which made a
//   combined leaderboard and "who's #1" checks awkward. One JSON file holds
//   all three platforms and is easy to open and read yourself.
//
// ─────────────────────────────────────────────────────────────────────────────
// THE BIG IDEA: "read-modify-write under one lock"
//   (Same pattern as CreditSystem/CreditStore.cs.)
//
//   Streamer.bot runs actions IN PARALLEL. On a busy stream, two viewers
//   can send their first chat message at the same moment:
//
//     Action A: load file (100 viewers) ─────────── add Ann → save (101)
//     Action B:      load file (100 viewers) ── add Bob → save (101)   ← Ann LOST
//
//   This is called a "race condition". The fix: every change goes through
//   Mutate(), which holds ONE lock for the whole load → change → save
//   cycle. Action B simply waits a few milliseconds until A is finished.
//
// CACHING
//   The data is read from disk once, then kept in memory. Every Mutate()
//   saves to disk before returning, so the file is always up to date; the
//   cache just skips re-reading it on every chat message.
//
//   "static" here means "shared by every action, for as long as
//   Streamer.bot is open", because Streamer.bot loads the DLL once.
// =============================================================================

using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using OSWTools.Data;

namespace OSWTools.Functions.WatchStreak
{
    internal static class WatchStreakStore
    {
        // ── File locations (passed to OSWData) ──────────────────────────────
        internal const string DataTool   = "WatchStreak";
        private  const string DataFile   = "streaks";
        private  const string ConfigFile = "config";

        // ── The one lock ────────────────────────────────────────────────────
        // A plain object used only as a lock "key". All reads and writes of
        // the caches below happen inside lock (_gate) { ... }.
        private static readonly object _gate = new object();

        // ── In-memory caches (null = not loaded yet) ────────────────────────
        private static WatchStreakData   _data;
        private static WatchStreakConfig _config;

        // ── Data ────────────────────────────────────────────────────────────

        /// <summary>
        /// Runs <paramref name="change"/> on the live data and saves the
        /// result, all while holding the lock. Whatever the function returns
        /// is handed back to the caller.
        ///
        /// LEARNING NOTE — Func&lt;WatchStreakData, T&gt;
        ///   A "Func" is a piece of code passed around like a value. The
        ///   caller writes the change as a lambda:
        ///
        ///     int n = WatchStreakStore.Mutate(d => { d.Viewers.Clear(); return 0; });
        ///
        ///   and Mutate decides WHEN it runs (inside the lock, between the
        ///   load and the save). That's how one method can guard every kind
        ///   of change without knowing what the change is.
        /// </summary>
        internal static T Mutate<T>(Func<WatchStreakData, T> change)
        {
            lock (_gate)
            {
                EnsureDataLoaded();
                T result = change(_data);
                OSWData.Save(DataTool, DataFile, _data);
                return result;
            }
        }

        /// <summary>
        /// Runs a READ-ONLY look at the data under the lock (no save).
        /// Use for leaderboards and !streak replies.
        /// </summary>
        internal static T Read<T>(Func<WatchStreakData, T> look)
        {
            lock (_gate)
            {
                EnsureDataLoaded();
                return look(_data);
            }
        }

        /// <summary>
        /// Forget the cache so the next call re-reads the file. Useful if you
        /// edited streaks.json by hand while Streamer.bot was running.
        /// </summary>
        internal static void Reload()
        {
            lock (_gate)
            {
                _data   = null;
                _config = null;
            }
        }

        // Must be called while holding _gate.
        private static void EnsureDataLoaded()
        {
            if (_data != null) return;

            WatchStreakData loaded = null;
            try
            {
                loaded = OSWData.Load<WatchStreakData>(DataTool, DataFile);
            }
            catch (JsonException)
            {
                // A damaged file shouldn't take down chat. SafeWriter keeps a
                // .bak copy next to the file if you need to recover it.
                loaded = null;
            }

            _data = loaded ?? new WatchStreakData();

            // JSON loading creates plain dictionaries (case-SENSITIVE). Re-wrap
            // them so "Twitch" and "twitch" are the same key.
            _data.Platforms = new Dictionary<string, WatchStreakPlatformState>(
                _data.Platforms ?? new Dictionary<string, WatchStreakPlatformState>(),
                StringComparer.OrdinalIgnoreCase);
            _data.Viewers = new Dictionary<string, WatchStreakViewer>(
                _data.Viewers ?? new Dictionary<string, WatchStreakViewer>(),
                StringComparer.OrdinalIgnoreCase);
        }

        // ── Config ──────────────────────────────────────────────────────────

        /// <summary>
        /// Returns the settings (loaded once, then cached). Never null.
        /// </summary>
        internal static WatchStreakConfig GetConfig()
        {
            lock (_gate)
            {
                if (_config == null)
                {
                    WatchStreakConfig loaded = null;
                    try { loaded = OSWData.Load<WatchStreakConfig>(DataTool, ConfigFile); }
                    catch (JsonException) { loaded = null; }

                    _config = loaded ?? new WatchStreakConfig();
                    _config.Normalise();

                    // First run: write the defaults so the file exists and
                    // the streamer can see every option in it.
                    if (loaded == null)
                        OSWData.Save(DataTool, ConfigFile, _config);
                }
                return _config;
            }
        }

        /// <summary>Saves new settings (from the settings window).</summary>
        internal static void SaveConfig(WatchStreakConfig config)
        {
            if (config == null) return;
            config.Normalise();
            lock (_gate)
            {
                _config = config;
                OSWData.Save(DataTool, ConfigFile, _config);
            }
        }

        // ── Small helper ────────────────────────────────────────────────────

        /// <summary>
        /// Makes a separate copy of a viewer, so code OUTSIDE the lock can
        /// read it safely while other actions keep changing the real one.
        /// </summary>
        internal static WatchStreakViewer Copy(WatchStreakViewer v)
        {
            if (v == null) return null;
            return new WatchStreakViewer
            {
                Platform            = v.Platform,
                UserId              = v.UserId,
                UserName            = v.UserName,
                Streak              = v.Streak,
                BestStreak          = v.BestStreak,
                TotalStreams        = v.TotalStreams,
                LastStream          = v.LastStream,
                PreviousStreak      = v.PreviousStreak,
                LastOutcome         = v.LastOutcome,
                LastTookLead        = v.LastTookLead,
                LastAnnouncedStream = v.LastAnnouncedStream,
                LastSeenUtc         = v.LastSeenUtc
            };
        }
    }
}
