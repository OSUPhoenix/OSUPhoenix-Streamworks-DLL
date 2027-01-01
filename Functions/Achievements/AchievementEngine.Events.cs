// =============================================================================
// OSWTools — Functions/Achievements/AchievementEngine.Events.cs  ★ NEW (SAS Phase 2)
//
// WHAT TO DO WHEN SOMETHING HAPPENS ON STREAM
//
// This is the second half of AchievementEngine (`partial class` = one class
// written across two files). AchievementEngine.cs decides "which achievements
// did that complete?"; this file turns a stream event into the right
// ProcessEvent call(s).
//
// Every handler follows the same three steps:
//   1. READ   — OSWEvents.Read(CPH) gives a clean OSWStreamEvent (the shared
//               event layer from Phase 0), so no Streamer.bot arg names here.
//   2. FILTER — skip blank / excluded users (BotEliminator lists).
//   3. COUNT  — ProcessEvent(platform, category, qualifier, user, amount).
//
// The script's entry points are now one-liners that call these, e.g.
//     public bool OnEvent() { EnsureInitialized(); return Engine.HandleEvent(); }
//
// Behavior is the same as the SAS v3.4.0 script handlers, except for the
// changes Gene approved for Phase 2 (each marked ★ DECISION below):
//   • Gift subs credit the GIFTER, and single gifts that are part of a gift
//     bomb are skipped (the bomb already counted them).
//   • Money is counted in exact cents, in the streamer's currency
//     (SasSettings.CurrencyCode); other currencies are converted first.
//   • Hype Train start/end now also set the flag the point-doubling reads.
//
// ★ 2026-12-31: when the OSW Watch Streak widget is in use it always replaces
// SAS's own Twitch-only streak handling. See WidgetIsCountingTwitchStreaks.
//
// ★ 2026-12-31: a Watch Streak report that arrives twice in one stream (the
// widget installed twice) counts once. See IsRepeatedStreakReport.
//
// ★ 2026-12-30 (double messages): one chat message now counts toward each
// phrase or emote achievement at most ONCE. See the two marked spots in
// HandleChatMessageCore. (The other half of the fix is in AchievementEngine.cs.)
// =============================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using OSWTools.BotEliminator;
using OSWTools.Data;
using OSWTools.Functions.Donations;   // ★ 2026-12-21: one donation, counted once
using OSWTools.Functions.Events;
using OSWTools.Functions.StreamSession;  // ★ 2026-12-13: shared "which stream are we in?"
using OSWTools.Functions.WatchStreak;   // ★ 2026-12-11: to ask the Watch Streak widget whether it is counting
using OSWTools.Utilities;

namespace OSWTools.Functions.Achievements
{
    public sealed partial class AchievementEngine
    {
        // Watch-streak table: OSWData/SAS/watchstreaks.json (user → streak)
        private const string WatchStreakFile = "watchstreaks";

        private BotEliminatorManager _botElim;
        private BotEliminatorManager BotElim => _botElim ?? (_botElim = new BotEliminatorManager(_cph));

        // =====================================================================
        // ENTRY POINTS (called by the script's public On… methods)
        // =====================================================================

        /// <summary>
        /// The script's OnEvent: Twitch + YouTube + donations + merch. Kick
        /// events are ignored here on purpose: Kick has its own entry points
        /// (HandleKickEvent), exactly as before, so wiring a Kick trigger to
        /// both can't count it twice.
        /// </summary>
        public bool HandleEvent()
        {
            var e = OSWEvents.Read(_cph);

            // ★ 2026-12-13: stream start/end on ANY platform (Kick included)
            // feed the shared stream tracker. Wire Stream Online/Offline,
            // YouTube Broadcast Started/Ended and Kick Stream Online/Offline
            // to OnEvent. If the Watch Streak reports them too, the repeat
            // changes nothing.
            if (e.Kind == OSWEventKind.StreamOnline)  { _lib.StreamWentOnline(e.Platform);  return true; }
            if (e.Kind == OSWEventKind.StreamOffline) { _lib.StreamWentOffline(e.Platform); return true; }

            if (e.Platform == "Kick")
                return true;

            switch (e.Kind)
            {
                case OSWEventKind.Cheer:              return OnCheer(e);
                case OSWEventKind.ChannelPointRedeem: return OnChannelPointRedeem(e);
                case OSWEventKind.Sub:
                case OSWEventKind.Resub:              return OnTwitchSub(e);
                case OSWEventKind.GiftSub:            return OnTwitchGiftSub(e);
                case OSWEventKind.GiftBomb:           return OnTwitchGiftBomb(e);
                case OSWEventKind.HypeTrainStart:     return SetHypeActive(true);
                case OSWEventKind.HypeTrainEnd:       return SetHypeActive(false);
                case OSWEventKind.HypeTrainLevelUp:   return OnHypeTrainLevel(e);
                case OSWEventKind.PyramidSuccess:     return OnNativePyramid(e);
                case OSWEventKind.WatchStreak:        return OnWatchStreak(e);
                case OSWEventKind.Follow:             return e.Platform == "Twitch" ? OnSimple(e, Category.Follow, 1) : true; // SAS never counted YouTube "new subscriber"
                case OSWEventKind.Raid:               return OnSimple(e, Category.Raid, e.Count > 0 ? e.Count : 1);
                case OSWEventKind.SuperChat:          return OnYouTubeMoney(e, Category.SuperChat);
                case OSWEventKind.SuperSticker:       return OnYouTubeMoney(e, Category.SuperStickers);
                case OSWEventKind.MemberMilestone:    return OnYouTubeCount(e, Category.MemberMilestone, e.Months);
                case OSWEventKind.MembershipGift:     return OnYouTubeCount(e, Category.GiftMembership, e.Count);
                case OSWEventKind.NewMember:          return OnYouTubeNewMember(e);
                case OSWEventKind.Donation:           return OnDonation(e);
                case OSWEventKind.MerchPurchase:      return OnMerch(e);
                default:                              return true;
            }
        }

        /// <summary>
        /// The script's Kick entry points (OnKickSubscription, OnKickFollow…).
        /// Each Streamer.bot Kick trigger is wired to its own action, so the
        /// script says which kind it is; the platform is always Kick.
        /// </summary>
        public bool HandleKickEvent(OSWEventKind kind)
        {
            var e = OSWEvents.ReadAs(_cph, kind);
            e.Platform = "Kick";
            string user = OSWEventArgs.Str(_cph, "userName", "user");   // Kick: credit the login name, like before
            if (string.IsNullOrWhiteSpace(user) || ShouldIgnore("Kick", user))
                return true;

            switch (kind)
            {
                case OSWEventKind.Sub:      ProcessEvent("Kick", Category.Subscriptions, "sub", user, 1); break;
                case OSWEventKind.Resub:    ProcessEvent("Kick", Category.Subscriptions, "resub", user, 1); break;
                case OSWEventKind.GiftSub:  ProcessEvent("Kick", Category.Subscriptions, "gift", user, 1); break;
                case OSWEventKind.GiftBomb: ProcessEvent("Kick", Category.Subscriptions, "giftbomb", user, e.Count > 0 ? e.Count : 1); break;
                case OSWEventKind.Follow:   ProcessEvent("Kick", Category.Follow, string.Empty, user, 1); break;
                case OSWEventKind.Raid:     ProcessEvent("Kick", Category.Raid, string.Empty, user, e.Count > 0 ? e.Count : 1); break;
            }
            return true;
        }

        /// <summary>The script's OnCommandTriggered: counts the command toward CommandUsed achievements.</summary>
        public bool HandleCommand()
        {
            var e = OSWEvents.Read(_cph);
            if (e.Kind != OSWEventKind.Command)
                return true;
            // Chat names stay as-is for now (decision 2026-12-07): commands and
            // chat credit the DISPLAY name ("user"), like SAS always has.
            string user = e.DisplayName;
            if (ShouldIgnore(e.Platform, user))
                return true;
            ProcessEvent(e.Platform, Category.CommandUsed, e.Command.ToLowerInvariant(), user, 1);
            return true;
        }

        /// <summary>The script's OnCustomEvent: your own actions set three globals, then run it.</summary>
        public bool HandleCustomEvent()
        {
            string user = _cph.GetGlobalVar<string>("OSUP_CustomEvent_User", false) ?? "";
            string platform = _cph.GetGlobalVar<string>("OSUP_CustomEvent_Platform", false) ?? "Twitch";
            string qualifier = _cph.GetGlobalVar<string>("OSUP_CustomEvent_Qualifier", false) ?? "";
            if (string.IsNullOrWhiteSpace(user) || ShouldIgnore(platform, user))
                return true;
            ProcessEvent(platform, Category.CustomEvent, qualifier, user, 1);
            return true;
        }

        /// <summary>
        /// The script's OnExternalAchievementEvent (the Streamworks bridge).
        /// Other OSW tools send OSW_Bridge_* arguments with the event
        /// (★ 2026-12-15; the globals are the fallback for older senders).
        /// </summary>
        /// <param name="isKnownSource">
        /// The script decides which tool codes are allowed (its
        /// OSUPIntegrations catalog), so the list stays editable there.
        /// </param>
        public bool HandleExternalEvent(Func<string, bool> isKnownSource)
        {
            // ★ 2026-12-15: read the payload from this run's ARGUMENTS first.
            // The bridge now sends it with each event, so two events that
            // arrive close together can't overwrite each other. Senders that
            // only set the OSW_Bridge_* globals (older scripts) still work:
            // with no sourceTool argument, we read the globals as before.
            string sourceTool, categoryName, platform, user, qualifier;
            int amount;
            string argSource = BridgeArg("OSW_Bridge_SourceTool");
            if (!string.IsNullOrWhiteSpace(argSource))
            {
                sourceTool = argSource;
                categoryName = BridgeArg("OSW_Bridge_Category") ?? "";
                platform = BridgeArg("OSW_Bridge_Platform") ?? "Twitch";
                user = BridgeArg("OSW_Bridge_User") ?? "";
                qualifier = BridgeArg("OSW_Bridge_Qualifier") ?? "";
                int.TryParse(BridgeArg("OSW_Bridge_Amount") ?? "", NumberStyles.Integer, CultureInfo.InvariantCulture, out amount);
            }
            else
            {
                sourceTool = _cph.GetGlobalVar<string>("OSW_Bridge_SourceTool", false) ?? "";
                categoryName = _cph.GetGlobalVar<string>("OSW_Bridge_Category", false) ?? "";
                platform = _cph.GetGlobalVar<string>("OSW_Bridge_Platform", false) ?? "Twitch";
                user = _cph.GetGlobalVar<string>("OSW_Bridge_User", false) ?? "";
                qualifier = _cph.GetGlobalVar<string>("OSW_Bridge_Qualifier", false) ?? "";
                amount = _cph.GetGlobalVar<int>("OSW_Bridge_Amount", false);
            }
            if (string.IsNullOrWhiteSpace(platform))
                platform = "Twitch";
            if (amount <= 0)
                amount = 1;
            _lib.LogDebug($"[OnExternalAchievementEvent] source='{sourceTool}', category='{categoryName}', platform='{platform}', user='{user}', qualifier='{qualifier}', amount={amount}");

            if (string.IsNullOrWhiteSpace(sourceTool))
            {
                _lib.LogInfo("[Skip] External event dropped: no sourceTool arg.");
                return true;
            }
            if (isKnownSource == null || !isKnownSource(sourceTool))
            {
                _lib.LogInfo($"[Skip] External event from '{sourceTool}' dropped: not a registered OSW integration.");
                return true;
            }
            // Category by NAME (reorder-safe), never by number.
            Category category;
            if (!Enum.TryParse(categoryName, true, out category))
            {
                _lib.LogInfo($"[Skip] External event from '{sourceTool}' dropped: unknown category '{categoryName}'.");
                return true;
            }
            if (string.IsNullOrWhiteSpace(user))
            {
                _lib.LogInfo($"[Skip] External event from '{sourceTool}' dropped: empty user arg.");
                return true;
            }
            if (ShouldIgnore(platform, user))
                return true; // ShouldIgnore logs its own [Exclude] line

            // ★ (2026-12-11) Watch streaks from the OSW Watch Streak widget
            // (sourceTool "WSTREAK") or any other tool: Amount is the viewer's
            // STREAK, not "how many more". Adding 12 to a counter would be
            // wrong, so these go through the same evaluation as Twitch's own
            // watch streak. Qualifier "top" = they just took #1.
            if (category == Category.WatchStreak)
            {
                // ★ 2026-12-31: the same streak again in the same stream?
                if (IsRepeatedStreakReport(sourceTool, platform, user, amount))
                {
                    _lib.LogWarn($"[WatchStreak] Skipped a repeat: {platform}/{user} streak {amount} was already counted this stream. " +
                                 "Two Watch Streak setups are probably running; remove one set of its actions.");
                    return true;
                }
                _lib.LogInfo($"[WatchStreak] {platform}/{user} streak {amount}{(IsTop(qualifier) ? " (took #1)" : "")} from {sourceTool}.");
                EvaluateWatchStreak(platform, user, amount, IsTop(qualifier));
                return true;
            }

            ProcessEvent(platform, category, qualifier, user, amount);
            return true;
        }

        // ── ★ 2026-12-31: Watch Streak installed twice ───────────────────────
        // The widget reports each viewer once per stream. If it's installed
        // twice (say, an old import next to a new one), BOTH report, and every
        // streak award was given and announced twice. So SAS remembers which
        // reports it has seen this stream and skips an identical one.
        // The streak NUMBER is part of the key: when Twitch's share corrects a
        // viewer from 3 to 31, that's news, not a repeat, and still counts.
        // A HashSet is a list that holds each item once: Add returns false when
        // the item is already in it, which is exactly the question we're asking.
        private static readonly object _streakReportGate = new object();
        private static readonly HashSet<string> _streakReports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static string _streakReportStream = "";

        private static bool IsRepeatedStreakReport(string sourceTool, string platform, string user, int streak)
        {
            // Only our own widget promises "once per stream"; other tools may not.
            if (!string.Equals(sourceTool, "WSTREAK", StringComparison.OrdinalIgnoreCase))
                return false;
            int stream = OSWStreamSession.OpenStreamNumber();
            if (stream <= 0)
                return false;   // no stream open: can't tell a repeat from a new stream
            string key = "stream:" + stream;
            lock (_streakReportGate)
            {
                if (_streakReportStream != key)
                {
                    _streakReports.Clear();   // new stream, fresh list
                    _streakReportStream = key;
                }
                return !_streakReports.Add($"{platform}/{user}/{streak}");
            }
        }

        // One OSW_Bridge_* argument as text (null when absent). Arguments can
        // arrive as string or int, so everything goes through ToString.
        private string BridgeArg(string name)
        {
            object v;
            if (!_cph.TryGetArg(name, out v) || v == null) return null;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static bool IsTop(string qualifier) =>
            string.Equals((qualifier ?? "").Trim(), "top", StringComparison.OrdinalIgnoreCase);

        /// <summary>The script's OnCustomGuessingGameCreatorWin (Who's That Game Character).</summary>
        public bool HandleGuessingGameWin(string integrationCode)
        {
            if (!_lib.IsIntegrationAllowed(integrationCode))
                return true;
            string user = _cph.GetGlobalVar<string>("CGGC_Winner", false) ?? "";
            string platform = _cph.GetGlobalVar<string>("CGGC_Platform", false) ?? "Twitch";
            string qualifier = _cph.GetGlobalVar<string>("CGGC_GameIdentifier", false) ?? "";
            if (string.IsNullOrWhiteSpace(user) || ShouldIgnore(platform, user))
                return true;
            ProcessEvent(platform, Category.CustomGuessingGameCreator, qualifier, user, 1);
            return true;
        }

        /// <summary>
        /// The script's OnGameWin. Your game action sets these TEMPORARY
        /// (non-persisted) globals, then runs OnGameWin:
        ///   player        who won
        ///   gamePlatform  Twitch / YouTube / Kick (blank = Twitch)
        ///   gameName      which game (★ 2026-12-31). Matches the achievement's
        ///                 "Game Name" box; achievements with a blank box count
        ///                 every game.
        /// The settings window always described gameName, but this method never
        /// read it, so achievements for one specific game could never fire.
        /// Globals keep their value: set gameName every time, or the last
        /// game's name is still there.
        /// </summary>
        public bool HandleGameWin()
        {
            string user = _cph.GetGlobalVar<string>("player", false) ?? "";
            string platform = _cph.GetGlobalVar<string>("gamePlatform", false) ?? "Twitch";
            string game = (_cph.GetGlobalVar<string>("gameName", false) ?? "").Trim();   // ★ 2026-12-31
            if (string.IsNullOrWhiteSpace(user) || ShouldIgnore(platform, user))
                return true;
            ProcessEvent(platform, Category.GameWins, game, user, 1);
            return true;
        }

        // =====================================================================
        // CHAT (the script's OnChatMessage)
        // =====================================================================
        // One message can count toward several things, in this order:
        //   raw chat count → first-chatters position → specific phrases →
        //   pyramids → emotes → chat-count achievements.
        // With "Only one achievement per message" on, the first one that
        // awards something stops the rest.
        public bool HandleChatMessage()
        {
            // ★ 2026-12-21: the leaderboard check runs at the END of every chat
            // message (whichever way it returns), so a board that goes out
            // includes this message's awards. (On 12-18 it ran before them, and
            // the 15 s window then held this message's awards back.)
            AchievementLeaderboard.BeginDefer();
            try { return HandleChatMessageCore(); }
            finally
            {
                AchievementLeaderboard.EndDefer();
                AchievementLeaderboard.MaybePublish(_lib, _cph, Settings, force: false);
            }
        }

        private bool HandleChatMessageCore()
        {
            var e = OSWEvents.ReadAs(_cph, OSWEventKind.ChatMessage);
            _lib.TouchStream();   // ★ 2026-12-13: "the stream is still alive" (cheap; saved once a minute)
            string platform = e.Platform;
            string user = e.DisplayName;   // chat credits the display name (unchanged, see HandleCommand)
            // The RAW message, not e.Message (which is trimmed): Twitch's
            // "emotes" arg gives character positions inside the original text.
            string msg = Convert.ToString(OSWEventArgs.Raw(_cph, "message"), CultureInfo.InvariantCulture) ?? "";

            if (platform == "YouTube")
                CaptureYouTubeIds(persisted: true);

            if (string.IsNullOrWhiteSpace(user))
                return true;
            user = TryExtractRelayedUser(platform, user, msg);   // Restream/StreamElements relays
            if (ShouldIgnore(platform, user))
                return true;
            if (ShouldIgnoreGlobalFlags(platform))
                return true;

            _lib.GetProfilePictureIfMissing(platform, user);
            bool onlyOne = Settings.OnlyOnePerMessage;

            BumpRawChatCount(platform, user, msg);

            if (HandlePositionInChat(platform, user) && onlyOne)
                return true;

            // Specific phrases (Contains = substring, otherwise exact message)
            // ★ 2026-12-30: this used to call ProcessEvent once per matching
            // achievement, but each of those calls counted EVERY achievement
            // that fit the phrase. Two achievements for "gg" = each counted
            // twice, so repeatable ones posted twice. Now we collect the
            // matches first and count them together, each one once.
            if (!string.IsNullOrWhiteSpace(msg))
            {
                var onPlatform = AchievementManager.GetAll()
                    .Where(a => a.Category == Category.SpecificPhrase && PlatformMatches(a, platform)).ToList();
                var hits = onPlatform
                    .Where(a => !string.IsNullOrWhiteSpace(a.Qualifier) && PhraseMatches(a, msg))
                    .Select(a => new AchievementHit { Achievement = a, Qualifier = a.Qualifier, Amount = 1 })
                    .ToList();
                if (hits.Count > 0)
                {
                    // A blank phrase means "any of the phrases" (unchanged).
                    string first = hits[0].Qualifier;
                    hits.AddRange(onPlatform
                        .Where(a => string.IsNullOrWhiteSpace(a.Qualifier))
                        .Select(a => new AchievementHit { Achievement = a, Qualifier = first, Amount = 1 }));
                    ProcessHits(platform, Category.SpecificPhrase, user, hits);
                    if (onlyOne)
                        return true;
                }
            }

            // Pyramids (unless Streamer.bot's own Twitch pyramid event is used)
            bool pyramidFired = !Settings.UseNativePyramid && HandlePyramidDetection(platform, user, msg, e.EmotesRaw);
            if (pyramidFired && onlyOne)
                return true;

            // Emotes (Twitch only — uses the DLL's cached channel/global emote sets)
            if (platform.Equals("Twitch", StringComparison.OrdinalIgnoreCase))
            {
                var channelEmotes = _lib.GetChannelEmotes();
                var globalEmotes = _lib.GetGlobalEmotes();
                if (channelEmotes.Count > 0 || globalEmotes.Count > 0)
                {
                    string rawEmotes = e.EmotesRaw;
                    var emoteCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                    foreach (var tok in msg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        bool isEmote = channelEmotes.Contains(tok) || globalEmotes.Contains(tok) ||
                                       (!string.IsNullOrWhiteSpace(rawEmotes) && _lib.IsTwitchEmoteToken(tok, msg, rawEmotes));
                        if (!isEmote)
                            continue;
                        int existing;
                        emoteCounts.TryGetValue(tok, out existing);
                        emoteCounts[tok] = existing + 1;
                    }
                    // ★ 2026-12-30: one ProcessEvent per different emote meant an
                    // "any emote" achievement could post once per emote in the
                    // same message. Now the uses are added up per achievement
                    // first ("PogChamp KEKW KEKW" = 3) and counted in one go.
                    if (emoteCounts.Count > 0)
                    {
                        var hits = new Dictionary<Achievement, AchievementHit>();
                        foreach (var kv in emoteCounts)
                        {
                            foreach (var ach in AchievementManager.GetMatching(platform, Category.Emotes, kv.Key))
                            {
                                AchievementHit hit;
                                if (!hits.TryGetValue(ach, out hit))
                                    hits[ach] = hit = new AchievementHit { Achievement = ach, Qualifier = kv.Key };
                                hit.Amount += kv.Value;
                            }
                        }
                        ProcessHits(platform, Category.Emotes, user, hits.Values.ToList());
                        if (onlyOne)
                            return true;
                    }
                }
            }

            HandleChatCount(platform, user);
            return true;
        }

        // Does this message contain (or equal) the achievement's phrase?
        private static bool PhraseMatches(Achievement ach, string msg) =>
            ach.QualifierMatchMode == QualifierMatchMode.Contains
                ? msg.IndexOf(ach.Qualifier, StringComparison.OrdinalIgnoreCase) >= 0
                : string.Equals(msg.Trim(), ach.Qualifier.Trim(), StringComparison.OrdinalIgnoreCase);

        // =====================================================================
        // EXCLUSIONS
        // =====================================================================
        /// <summary>
        /// True if this viewer must never earn achievements: blank names, and
        /// anyone on the BotEliminator list for that platform. Also checks the
        /// event's other name args (displayName, userDisplayName, login).
        /// </summary>
        public bool ShouldIgnore(string platform, string username)
        {
            if (string.IsNullOrWhiteSpace(username))
                return true;
            string u = ProfileHelper.CleanHandle(username);
            string alt1 = ProfileHelper.CleanHandle(RawString("displayName"));
            string alt2 = ProfileHelper.CleanHandle(RawString("userDisplayName"));
            string alt3 = ProfileHelper.CleanHandle(RawString("login"));

            var data = BotElim.Load();   // cached by the manager — cheap to call per event
            List<string> list;
            if (string.Equals(platform, "YouTube", StringComparison.OrdinalIgnoreCase)) list = data.YouTube;
            else if (string.Equals(platform, "Kick", StringComparison.OrdinalIgnoreCase)) list = data.Kick;
            else list = data.Twitch;

            bool hit = NameInList(list, u) ||
                       (!string.IsNullOrEmpty(alt1) && NameInList(list, alt1)) ||
                       (!string.IsNullOrEmpty(alt2) && NameInList(list, alt2)) ||
                       (!string.IsNullOrEmpty(alt3) && NameInList(list, alt3));
            if (hit)
                _lib.LogInfo($"[Exclude] Blocked '{username}' on {platform}.");
            return hit;
        }

        private static bool NameInList(List<string> list, string clean)
        {
            if (list == null || string.IsNullOrEmpty(clean))
                return false;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], clean, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        // =====================================================================
        // TWITCH
        // =====================================================================
        private bool OnCheer(OSWStreamEvent e)
        {
            if (!e.HasUser || e.Count <= 0 || ShouldIgnore("Twitch", e.User))
                return true;
            ProcessEvent("Twitch", Category.Bits, string.Empty, e.User, e.Count);
            // Bits achievements with an amount filter (">99,<501") fire once per matching cheer.
            // ★ (2026-12-11) once per DIFFERENT filter: two achievements sharing
            // ">99" no longer make one cheer count twice.
            foreach (var q in AchievementManager.DistinctQualifiers(Category.Bits))
                if (QualifierHelper.MatchesThreshold(q, e.Count))
                    ProcessEvent("Twitch", Category.Bits, q, e.User, 1);
            return true;
        }

        private bool OnChannelPointRedeem(OSWStreamEvent e)
        {
            if (!e.HasUser || ShouldIgnore("Twitch", e.User))
                return true;
            ProcessEvent("Twitch", Category.ChannelPointsUsed, e.Item.ToLowerInvariant(), e.User, 1);
            return true;
        }

        // Subscription qualifiers cascade from most to least specific, and only
        // the FIRST one that some achievement uses is counted:
        //   "sub,tier2" → "sub" → "" (any subscription)
        private bool OnTwitchSub(OSWStreamEvent e)
        {
            if (!e.HasUser || ShouldIgnore("Twitch", e.User))
                return true;
            string subType = e.Kind == OSWEventKind.Sub ? "sub" : "resub";
            CountSubCascade(e.User, $"{subType},tier{TierOf(e)}", subType, 1);
            return true;
        }

        private bool OnTwitchGiftSub(OSWStreamEvent e)
        {
            // ★ DECISION (2026-12-07): no double counting. Twitch sends ONE
            // GiftBomb event for "gifted 10" AND ten single GiftSub events.
            // The bomb already counted all ten, so the singles inside it are
            // skipped. A one-off gift (not from a bomb) still counts here.
            if (e.FromGiftBomb)
                return true;
            // ★ DECISION: credit the GIFTER (e.User). The old script read the
            // recipient's name first.
            if (!e.HasUser || ShouldIgnore("Twitch", e.User))
                return true;
            CountSubCascade(e.User, $"gift,tier{TierOf(e)}", "gift", 1);
            return true;
        }

        private bool OnTwitchGiftBomb(OSWStreamEvent e)
        {
            if (!e.HasUser || ShouldIgnore("Twitch", e.User))
                return true;
            int gifts = e.Count > 0 ? e.Count : 1;
            CountSubCascade(e.User, $"giftbomb,count{gifts}", "giftbomb", gifts);
            return true;
        }

        private static int TierOf(OSWStreamEvent e) => e.Tier >= 1 && e.Tier <= 3 ? e.Tier : 1;

        private void CountSubCascade(string user, string specific, string flat, int amount)
        {
            var subs = AchievementManager.GetAll()
                .Where(a => a.Category == Category.Subscriptions && PlatformMatches(a, "Twitch"))
                .ToList();
            if (subs.Any(a => string.Equals(a.Qualifier, specific, StringComparison.OrdinalIgnoreCase)))
                ProcessEvent("Twitch", Category.Subscriptions, specific, user, amount);
            else if (subs.Any(a => string.Equals(a.Qualifier, flat, StringComparison.OrdinalIgnoreCase)))
                ProcessEvent("Twitch", Category.Subscriptions, flat, user, amount);
            else if (subs.Any(a => string.IsNullOrWhiteSpace(a.Qualifier)))
                ProcessEvent("Twitch", Category.Subscriptions, "", user, amount);
        }

        // ★ DECISION (fix): the old Hype Train handlers wrote the PERSISTED
        // global, but point-doubling and the "HypeTrain" gate read the
        // TEMPORARY one (Streamer.bot keeps those as two separate lists), so
        // "Double points during Hype Train" never switched on from a real
        // Hype Train. Now both are written: the temporary one for SAS, the
        // persisted one for any overlay that already reads it.
        private bool SetHypeActive(bool active)
        {
            _cph.SetGlobalVar(HypeActiveVar, active, true);
            _cph.SetGlobalVar(HypeActiveVar, active, false);
            return true;
        }

        private bool OnHypeTrainLevel(OSWStreamEvent e)
        {
            if (!e.HasUser || ShouldIgnore("Twitch", e.User))
                return true;
            ProcessEvent("Twitch", Category.HypeTrain, e.Count.ToString(CultureInfo.InvariantCulture), e.User, 1);
            return true;
        }

        // Streamer.bot's own pyramid event — only used when the setting asks for it.
        private bool OnNativePyramid(OSWStreamEvent e)
        {
            if (!Settings.UseNativePyramid)
                return true; // SAS's own chat-based detection handles pyramids instead
            if (!e.HasUser || ShouldIgnore("Twitch", e.User))
                return true;
            ProcessEvent("Twitch", Category.PyramidSuccess, e.Count.ToString(CultureInfo.InvariantCulture), e.User, 1);
            return true;
        }

        private bool OnSimple(OSWStreamEvent e, Category category, int amount)
        {
            if (!e.HasUser || ShouldIgnore(e.Platform, e.User))
                return true;
            ProcessEvent(e.Platform, category, string.Empty, e.User, amount);
            return true;
        }

        // ── Watch streaks ────────────────────────────────────────────────────
        // Two sources can report a streak:
        //   1. Twitch's own Watch Streak share (this handler). Twitch only
        //      sends one when the viewer shares it, and not at every number,
        //      so filters are ranges: ">=10" fires for ANY streak of 10+.
        //   2. The OSW Watch Streak widget (Functions/watchstreak), which counts
        //      streams itself on Twitch, YouTube and Kick, syncs up to Twitch's
        //      number, and reports through the bridge (HandleExternalEvent).
        // ★ 2026-12-31: the widget REPLACES this handler whenever it's in use
        // (see WidgetIsCountingTwitchStreaks). This one is only the fallback for
        // streamers who don't have the widget.
        //
        // Stores every viewer's latest streak, publishes the current leader to
        // OSUP_SAS_WatchStreak_Leader / _LeaderValue, then evaluates the
        // achievements (EvaluateWatchStreak).
        private bool OnWatchStreak(OSWStreamEvent e)
        {
            if (!e.HasUser)
                return true;
            int streak = e.Streak > 0 ? e.Streak : 1;   // SAS has always treated a missing streak as 1
            string user = e.User;
            if (ShouldIgnore("Twitch", user))
                return true;
            if (WidgetIsCountingTwitchStreaks())
            {
                if (_lib.IsWatchStreakLive("twitch"))
                    _lib.LogDebug($"[WatchStreak] Twitch share from {user} ({streak}) left to the OSW Watch Streak widget.");
                else
                    _lib.LogWarn($"[WatchStreak] Twitch share from {user} ({streak}) not counted: the OSW Watch Streak widget handles streaks, " +
                                 "and it hasn't seen Twitch go live. If you ARE live, check its Stream Online trigger.");
                return true;
            }

            var streaks = LoadWatchStreaks();
            string priorLeaderUser; int priorLeaderValue;
            FindWatchStreakLeader(streaks, out priorLeaderUser, out priorLeaderValue);

            streaks[user] = streak;
            OSWData.Save(AchievementStore.Tool, WatchStreakFile, streaks);

            string newLeaderUser; int newLeaderValue;
            FindWatchStreakLeader(streaks, out newLeaderUser, out newLeaderValue);
            _cph.SetGlobalVar("OSUP_SAS_WatchStreak_Leader", newLeaderUser ?? "", true);
            _cph.SetGlobalVar("OSUP_SAS_WatchStreak_LeaderValue", newLeaderValue, true);

            bool tookTopSpot = string.Equals(newLeaderUser, user, StringComparison.OrdinalIgnoreCase) &&
                               !string.Equals(priorLeaderUser, user, StringComparison.OrdinalIgnoreCase) &&
                               streak > priorLeaderValue;

            EvaluateWatchStreak("Twitch", user, streak, tookTopSpot);
            return true;
        }

        /// <summary>
        /// One streak event → each watch-streak achievement counts AT MOST ONCE:
        ///   • blank qualifier: counts every streak event;
        ///   • a filter (">=10", "&lt;20", ">20, &lt;60", "top"): counts when the
        ///     streak passes it. Each different filter is checked once, so a
        ///     "Streaker" with no filter is no longer counted again for every
        ///     filter that matched (★ fix 2026-12-11; see
        ///     AchievementManager.BlankOnlyMatchesBlank).
        /// Works for any platform: the widget reports YouTube and Kick too.
        /// </summary>
        private void EvaluateWatchStreak(string platform, string user, int streak, bool tookTopSpot)
        {
            ProcessEvent(platform, Category.WatchStreak, string.Empty, user, 1);
            foreach (var q in AchievementManager.DistinctQualifiers(Category.WatchStreak, platform))
                if (MatchesWatchStreakQualifier(q, streak, tookTopSpot))
                    ProcessEvent(platform, Category.WatchStreak, q, user, 1);
        }

        /// <summary>
        /// True when the OSW Watch Streak widget is in charge of streaks, so SAS
        /// must leave Twitch's own shares alone. All of these must hold:
        ///   • the widget has started since Streamer.bot opened (its "running"
        ///     global; a leftover config.json from an uninstalled widget
        ///     doesn't count),
        ///   • it's switched on, for Twitch, with "Send streaks to the
        ///     Achievement System" ticked.
        ///
        /// ★ 2026-12-31 (Gene: "the standalone should overwrite the internal
        /// one"): this also used to require the widget to know Twitch is live,
        /// and otherwise SAS counted the share itself. So a share just before
        /// Stream Online was counted by SAS, and that viewer again by the
        /// widget. Now the widget always wins while it's in use.
        /// Anything unexpected → false (SAS counts it), never an exception.
        /// </summary>
        internal bool WidgetIsCountingTwitchStreaks()
        {
            try
            {
                if (!_cph.GetGlobalVar<bool>(OSWLib.WatchStreakRunningVar, false))
                    return false;
                if (!OSWData.Exists(WatchStreakStore.DataTool, "config"))
                    return false;
                var cfg = WatchStreakStore.GetConfig();
                return cfg.Enabled && cfg.TwitchEnabled && cfg.SendToAchievements;
            }
            catch
            {
                return false;
            }
        }

        private static Dictionary<string, int> LoadWatchStreaks()
        {
            var loaded = OSWData.Load<Dictionary<string, int>>(AchievementStore.Tool, WatchStreakFile);
            return loaded == null
                ? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, int>(loaded, StringComparer.OrdinalIgnoreCase);
        }

        private static void FindWatchStreakLeader(Dictionary<string, int> streaks, out string leaderUser, out int leaderValue)
        {
            leaderUser = "";
            leaderValue = 0;
            foreach (var kv in streaks)
                if (kv.Value > leaderValue) { leaderUser = kv.Key; leaderValue = kv.Value; }
        }

        /// <summary>
        /// Comma-separated clauses, ALL must pass: "top", "&lt;20", "&lt;=20",
        /// "&gt;20", "&gt;=20", "=20", or a bare number ("20" = exactly 20,
        /// ★ 2026-12-15). An unreadable clause fails the achievement
        /// (and logs why) rather than awarding it by accident.
        /// </summary>
        internal bool MatchesWatchStreakQualifier(string qualifier, int streak, bool tookTopSpot)
        {
            if (string.IsNullOrWhiteSpace(qualifier))
                return true;
            foreach (var raw in qualifier.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string clause = (raw ?? "").Trim();
                if (clause.Length == 0)
                    continue;
                if (string.Equals(clause, "top", StringComparison.OrdinalIgnoreCase))
                {
                    if (!tookTopSpot) return false;
                    continue;
                }
                // Two-character operators first, so "<=" isn't read as "<".
                string op = null;
                foreach (var candidate in new[] { "<=", ">=", "<", ">", "=" })
                    if (clause.StartsWith(candidate, StringComparison.Ordinal)) { op = candidate; break; }

                // ★ 2026-12-15: a bare number means "exactly". "3" is read as "=3",
                //   so streamers don't have to know the operators for the
                //   simple case. (Ranges still need one: ">=3", "<20", ...)
                int bare;
                if (op == null && int.TryParse(clause, NumberStyles.Integer, CultureInfo.InvariantCulture, out bare))
                {
                    op = "=";
                    clause = "=" + bare.ToString(CultureInfo.InvariantCulture);
                }

                if (op == null)
                {
                    _lib.LogWarn($"[WatchStreak] Unrecognised qualifier clause '{clause}' — skipping achievement.");
                    return false;
                }
                int n;
                if (!int.TryParse(clause.Substring(op.Length).Trim(), out n))
                {
                    _lib.LogWarn($"[WatchStreak] Couldn't parse number in qualifier clause '{clause}' — skipping achievement.");
                    return false;
                }
                bool ok = op == "<" ? streak < n
                        : op == "<=" ? streak <= n
                        : op == ">" ? streak > n
                        : op == ">=" ? streak >= n
                        : streak == n;
                if (!ok)
                    return false;
            }
            return true;
        }

        // =====================================================================
        // YOUTUBE
        // =====================================================================
        private bool OnYouTubeMoney(OSWStreamEvent e, Category category)
        {
            if (!e.HasUser || ShouldIgnore("YouTube", e.User))
                return true;
            CaptureYouTubeIds(persisted: false);
            CountMoney("YouTube", category, e.User, MoneyCents(e));
            return true;
        }

        private bool OnYouTubeCount(OSWStreamEvent e, Category category, int count)
        {
            if (!e.HasUser || ShouldIgnore("YouTube", e.User))
                return true;
            ProcessEvent("YouTube", category, string.Empty, e.User, count > 0 ? count : 1);
            return true;
        }

        private bool OnYouTubeNewMember(OSWStreamEvent e)
        {
            if (!e.HasUser || ShouldIgnore("YouTube", e.User))
                return true;
            CaptureYouTubeIds(persisted: false);
            ProcessEvent("YouTube", Category.ChannelMembership, e.TierName.ToLowerInvariant(), e.User, 1);
            return true;
        }

        // Older overlays/actions read the last YouTube viewer's picture and
        // channel id from these globals (chat writes them persisted, money
        // and membership events temporary — unchanged from the script).
        private void CaptureYouTubeIds(bool persisted)
        {
            object pic = OSWEventArgs.Raw(_cph, "userProfileUrl");
            if (pic != null)
                _cph.SetGlobalVar("OSUP_YT_ProfileUrl", Convert.ToString(pic, CultureInfo.InvariantCulture) ?? "", persisted);
            object id = OSWEventArgs.Raw(_cph, "userId");
            if (id != null)
                _cph.SetGlobalVar("OSUP_YT_UserId", Convert.ToString(id, CultureInfo.InvariantCulture) ?? "", persisted);
        }

        // =====================================================================
        // DONATIONS + MERCH (outside services: work out the platform from the name)
        // =====================================================================
        private bool OnDonation(OSWStreamEvent e)
        {
            // ★ 2026-12-21 (Donor Ticker): donations can now reach this action
            // two ways: straight from a donation trigger (Ko-fi, Tiltify…) and
            // from the OSW Donation action's "Donation Received" hand-off.
            // Someone who updates and attaches both would see each donation
            // twice. The guard pairs the two copies and lets only the first
            // one count. With only one path wired, nothing is ever skipped.
            // (Checked first, so both copies take the same road through here.)
            string donationKey = OSWDonations.KeyFor(_cph, e);
            if (OSWDonations.IsSecondCopy("SAS", donationKey, OSWDonations.IsHandoff(_cph)))
            {
                _lib.LogInfo("[Donations] Already counted this donation (it arrived from its own trigger AND from " +
                             "OSW Donation). Skipping the copy. Tip: keep only \"Donation Received\" on this action.");
                return true;
            }
            if (string.IsNullOrEmpty(e.User))
            {
                _lib.LogInfo("[Donations] No user found, skipping.");
                return true;
            }
            // ★ 2026-12-29: a donation made ON a platform (Twitch Charity) already
            // says whose account it is, so a first-time viewer counts too.
            // Donation services don't, so they're looked up by name as before.
            string platform = OSWEvents.NormalizePlatform(e.Platform);
            if (string.IsNullOrEmpty(platform))
                platform = _lib.ResolveUserPlatform(e.User, AchievementProgress.ProgressVar);
            if (string.IsNullOrEmpty(platform))
            {
                _lib.LogInfo($"[Donations] Unknown user '{e.User}', skipping.");
                return true;
            }
            if (platform == "YouTube")
                CaptureYouTubeIds(persisted: false);
            if (ShouldIgnore(platform, e.User))
                return true;
            CountMoney(platform, Category.Donations, e.User, MoneyCents(e));
            return true;
        }

        private bool OnMerch(OSWStreamEvent e)
        {
            if (string.IsNullOrEmpty(e.User))
            {
                _lib.LogInfo($"[MerchPurchase] No user for '{e.Item}', skipping.");
                return true;
            }
            string platform = _lib.ResolveUserPlatform(e.User, AchievementProgress.ProgressVar);
            if (string.IsNullOrEmpty(platform))
            {
                _lib.LogInfo($"[MerchPurchase] Unknown user '{e.User}', skipping.");
                return true;
            }
            if (ShouldIgnore(platform, e.User))
                return true;
            ProcessEvent(platform, Category.MerchPurchase, e.Item, e.User, 1);
            return true;
        }

        // =====================================================================
        // MONEY
        // =====================================================================
        /// <summary>
        /// The streamer's currency for money achievements: the SAS setting, or
        /// this PC's region when blank (same rule as the Info Panel).
        /// </summary>
        public string MyCurrency =>
            string.IsNullOrWhiteSpace(Settings.CurrencyCode)
                ? OSWCurrencies.LocalCode()
                : Settings.CurrencyCode.Trim().ToUpperInvariant();

        /// <summary>
        /// ★ DECISION (2026-12-07): money → whole cents of the STREAMER'S
        /// currency, exactly.
        ///   • Another currency (a ¥1,000 Super Chat) is converted first using
        ///     the DLL's daily rates (cached 12 h). If rates can't be fetched it
        ///     counts at face value, as before, and says so in the log.
        ///   • No currency given (most donation services) = already yours.
        ///   • decimal maths, then round UP to the cent: $1.10 → 110 (the old
        ///     double maths made it 111).
        /// </summary>
        internal int MoneyCents(OSWStreamEvent e)
        {
            decimal amount = e.Amount;
            string from = e.Currency;
            string mine = MyCurrency;
            if (amount > 0 && from.Length == 3 && !from.Equals(mine, StringComparison.OrdinalIgnoreCase))
            {
                var converted = _lib.ConvertCurrency(amount, from, mine);
                if (converted.Success)
                {
                    _lib.LogInfo($"[Money] {OSWCurrencies.Format(amount, from)} → {OSWCurrencies.Format(converted.Data, mine)} for achievements.");
                    amount = converted.Data;
                }
                else
                {
                    _lib.LogWarn($"[Money] Couldn't convert {from} to {mine} ({converted.Error}); counting {amount} at face value.");
                }
            }
            return amount <= 0 ? 0 : (int)Math.Ceiling(amount * 100m);
        }

        // Total toward blank-qualifier achievements, then once per DIFFERENT
        // amount filter (">4.99") the money matches. The filter list isn't
        // narrowed by platform here: ProcessEvent does that (unchanged).
        private void CountMoney(string platform, Category category, string user, int cents)
        {
            ProcessEvent(platform, category, string.Empty, user, cents);
            foreach (var q in AchievementManager.DistinctQualifiers(category))
                if (QualifierHelper.MatchesCurrencyThreshold(q, cents))
                    ProcessEvent(platform, category, q, user, 1);
        }

        // =====================================================================
        // CHAT HELPERS
        // =====================================================================
        // Another action can say "ignore the next chat message" (e.g. a bot reply).
        private bool ShouldIgnoreGlobalFlags(string platform)
        {
            if (_cph.GetGlobalVar<bool>("OSUP_SAS_IgnoreNextMessage", false))
            {
                _cph.SetGlobalVar("OSUP_SAS_IgnoreNextMessage", false, false);
                return true;
            }
            string key = $"OSUP_SAS_IgnoreNextMessage_{platform}";
            if (_cph.GetGlobalVar<bool>(key, false))
            {
                _cph.SetGlobalVar(key, false, false);
                return true;
            }
            return false;
        }

        // ChatCount achievements only start once the viewer has a counted message.
        private void HandleChatCount(string platform, string user)
        {
            int count = _lib.GetUserVar<int>(platform.ToLowerInvariant(), user, AchievementProgress.ChatCountVar, 0);
            if (count <= 0)
                return;
            ProcessEvent(platform, Category.ChatCount, string.Empty, user, 1);
        }

        // Counts "real" messages: not commands, not emote-only (Twitch).
        private void BumpRawChatCount(string platform, string user, string msg)
        {
            if (string.IsNullOrWhiteSpace(msg) || msg.TrimStart().StartsWith("!"))
                return;
            if (platform.Equals("Twitch", StringComparison.OrdinalIgnoreCase))
            {
                var channelEmotes = _lib.GetChannelEmotes();
                var globalEmotes = _lib.GetGlobalEmotes();
                if (channelEmotes.Count > 0 || globalEmotes.Count > 0)
                {
                    var tokens = msg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (tokens.All(t => channelEmotes.Contains(t) || globalEmotes.Contains(t)))
                        return;
                }
            }
            string p = platform.ToLowerInvariant();
            int next = _lib.GetUserVar<int>(p, user, AchievementProgress.ChatCountVar, 0) + 1;
            _lib.SetUserVar(p, user, AchievementProgress.ChatCountVar, next);
        }

        // ── First chatters (PositionInChat) ──────────────────────────────────
        // The first N different chatters per platform (N = FirstChattersCount,
        // default 5) get positions 1–N, once PER STREAM.
        //
        // ★ 2026-12-13: the lists used to be a temporary Streamer.bot global
        // that nothing ever cleared. Now they live in
        // OSWData/SAS/chat_positions.json and belong to the SHARED tracker's
        // stream number, so a new stream starts fresh and a crash/restart
        // inside the timer keeps them. If Stream Online/Offline were never
        // wired (the tracker has never seen a stream), the old rule applies:
        // fresh every time Streamer.bot starts.
        //
        // ★ 2026-12-17 (Gene: "doesn't reset with a new stream… sometimes
        // doesn't catch"):
        //   • The real cause of "doesn't reset" was two DLL copies: SAS read a
        //     frozen copy of the tracker. Fixed in OSWStreamSession.cs.
        //   • Between streams nobody takes a position any more. Before, chat
        //     while offline filled a throwaway list, and those awards weren't
        //     for any stream.
        //   • Chat in the last few minutes BEFORE Stream Online
        //     (FirstChattersEarlyMinutes, default 5) isn't lost: those chatters
        //     are remembered and seated first, in the order they spoke, as soon
        //     as the stream opens. (Stream Online can arrive a little after the
        //     first viewers say hi.)
        //   • Who never takes a position (the streamer's own accounts, bots like
        //     felixthemanager) is the exclusion lists' job: HandleChatMessage
        //     checks Bot Eliminator (ShouldIgnore) before it gets here. On the
        //     12-15 test stream OSUPhoenix and felixthemanager took 2 of
        //     Twitch's 5 spots because they weren't in those lists.
        // Reset them by hand with the ResetFirstChatters action.
        private const string PositionsFile = "chat_positions";
        private const int MaxPositions = 100;           // ★ 2026-12-17: the user decides (settings window: 1–100)
        private const int MaxEarlyMinutes = 30;
        private static readonly object _positionsGate = new object();
        private static PositionBook _positions;   // cached; one copy per Streamer.bot session

        private sealed class PositionBook
        {
            /// <summary>"stream:52" or "run:&lt;id&gt;": which stream these lists belong to.</summary>
            public string Key { get; set; } = "";
            public Dictionary<string, List<string>> Lists { get; set; } =
                new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>★ 2026-12-17: someone who chatted while no stream was open.</summary>
        private sealed class EarlyChat
        {
            public string Platform;
            public string User;
            public DateTime Utc;
        }
        // In memory only: if Streamer.bot restarts before the stream, nobody
        // needs to be remembered from before the restart.
        private static readonly List<EarlyChat> _early = new List<EarlyChat>();

        /// <summary>One position handed out (awarded after the lock is released).</summary>
        private struct Seat
        {
            public string Platform, User;
            public int Position;
        }

        // Which list are we filling?
        //   "stream:N"  a stream is open (the normal case)
        //   "run:<id>"  the tracker was never used: fresh per Streamer.bot start (old rule)
        //   null        ★ 2026-12-17: the tracker is in use but no stream is open
        private static string CurrentPositionKey()
        {
            int stream = OSWStreamSession.OpenStreamNumber();
            if (stream > 0) return "stream:" + stream;
            return OSWStreamSession.IsInUse ? null : "run:" + OSWStreamSession.CurrentRunId;
        }

        // Must hold _positionsGate. Loads once, then switches to a fresh book
        // whenever the stream changes. fresh = "this is a brand-new book".
        private static PositionBook Positions(string key, out bool fresh)
        {
            fresh = false;
            if (_positions == null)
            {
                try { _positions = OSWData.Load<PositionBook>(AchievementStore.Tool, PositionsFile); } catch { _positions = null; }
                if (_positions == null) _positions = new PositionBook();
                _positions.Lists = new Dictionary<string, List<string>>(
                    _positions.Lists ?? new Dictionary<string, List<string>>(), StringComparer.OrdinalIgnoreCase);
            }
            if (_positions.Key != key)
            {
                _positions = new PositionBook { Key = key };
                fresh = true;
            }
            return _positions;
        }

        // Must hold _positionsGate. Adds the user if there's room; returns the
        // new position, or 0 (already has one / list full).
        private static int TakeSeat(PositionBook book, string platform, string user, int max)
        {
            List<string> list;
            if (!book.Lists.TryGetValue(platform, out list))
            {
                list = new List<string>();
                book.Lists[platform] = list;
            }
            if (list.Contains(user, StringComparer.OrdinalIgnoreCase) || list.Count >= max)
                return 0;
            list.Add(user);
            return list.Count;
        }

        // Must hold _positionsGate. Remember a chatter while no stream is open.
        private static void RememberEarly(string platform, string user, int earlyMinutes)
        {
            DateTime now = OSWStreamSession.Clock();
            // Forget anyone older than the window: only the last few minutes before going live count.
            _early.RemoveAll(e => now - e.Utc > TimeSpan.FromMinutes(Math.Max(earlyMinutes, 0)));
            if (earlyMinutes <= 0) return;
            if (_early.Any(e => e.Platform.Equals(platform, StringComparison.OrdinalIgnoreCase) &&
                                e.User.Equals(user, StringComparison.OrdinalIgnoreCase)))
                return;   // only their FIRST message counts (it sets their place in line)
            if (_early.Count < 200)   // a raid before going live can't grow this forever
                _early.Add(new EarlyChat { Platform = platform, User = user, Utc = now });
        }

        // Must hold _positionsGate. A new stream's book just opened: seat the
        // early chatters first, in the order they spoke.
        private static void SeatEarlyChatters(PositionBook book, int max, int earlyMinutes, List<Seat> seats)
        {
            DateTime? started = OSWStreamSession.OpenStreamStartedUtc();
            if (started.HasValue && earlyMinutes > 0)
            {
                DateTime from = started.Value - TimeSpan.FromMinutes(earlyMinutes);
                foreach (var e in _early.Where(x => x.Utc >= from).OrderBy(x => x.Utc))
                {
                    int pos = TakeSeat(book, e.Platform, e.User, max);
                    if (pos > 0) seats.Add(new Seat { Platform = e.Platform, User = e.User, Position = pos });
                }
            }
            _early.Clear();
        }

        private bool HandlePositionInChat(string platform, string user)
        {
            var s = Settings;
            int max = Math.Max(1, Math.Min(MaxPositions, s.FirstChattersCount));
            int earlyMinutes = Math.Max(0, Math.Min(MaxEarlyMinutes, s.FirstChattersEarlyMinutes));

            var seats = new List<Seat>();
            lock (_positionsGate)
            {
                string key = CurrentPositionKey();
                if (key == null)
                {
                    // Between streams: remember, don't award.
                    RememberEarly(platform, user, earlyMinutes);
                    return false;
                }
                bool fresh;
                var book = Positions(key, out fresh);
                if (fresh) SeatEarlyChatters(book, max, earlyMinutes, seats);
                int pos = TakeSeat(book, platform, user, max);
                if (pos > 0) seats.Add(new Seat { Platform = platform, User = user, Position = pos });
                if (seats.Count > 0 || fresh)
                    OSWData.Save(AchievementStore.Tool, PositionsFile, book);   // at most N saves per platform per stream
            }

            // Award outside the lock (ProcessEvent can take a while: visuals, Discord…).
            bool thisMessage = false;
            foreach (var seat in seats)
            {
                bool early = !(seat.User.Equals(user, StringComparison.OrdinalIgnoreCase) && seat.Platform == platform);
                _lib.LogInfo($"[ChatPos] {seat.Platform}/{seat.User} is position #{seat.Position}" + (early ? " (chatted just before the stream went live)" : ""));
                ProcessEvent(seat.Platform, Category.PositionInChat, seat.Position.ToString(CultureInfo.InvariantCulture), seat.User, 1);
                if (!early) thisMessage = true;
            }
            return thisMessage;
        }

        /// <summary>Manual action: forget this stream's first chatters, so the next N per platform get #1–N.</summary>
        public bool ResetFirstChatters()
        {
            lock (_positionsGate)
            {
                // ★ 2026-12-17: between streams the key is null; "" means "no stream", so the next stream still starts fresh.
                _positions = new PositionBook { Key = CurrentPositionKey() ?? "" };
                _early.Clear();
                OSWData.Save(AchievementStore.Tool, PositionsFile, _positions);
            }
            // Clear the old temporary globals too, in case an older SAS left them behind.
            foreach (var p in new[] { "Twitch", "YouTube", "Kick" })
                _cph.SetGlobalVar($"OSUP_SAS_PositionList_{p}", "[]", false);
            int n = Math.Max(1, Math.Min(MaxPositions, Settings.FirstChattersCount));
            _lib.LogInfo($"[ChatPos] First chatters reset: the next {n} chatters per platform get #1–{n}.");
            return true;
        }

        /// <summary>Manual action "Start New Stream" (shared tracker): what's live now becomes a new stream.</summary>
        public bool StartNewStream() => _lib.StartNewStream();

        /// <summary>Manual action "End Stream" (shared tracker): the stream is over now, no timer.</summary>
        public bool EndStream() => _lib.EndStream();

        // Relay bots post "[viewer]: message" — credit the viewer, not the bot.
        private static string TryExtractRelayedUser(string platform, string rawUser, string message)
        {
            string u = ProfileHelper.CleanHandle(rawUser);
            bool isRelay = u == "restreambot" || u == "streamelements" || u == "streamlabs" || u == "nightbot";
            if (!isRelay || string.IsNullOrWhiteSpace(message))
                return rawUser;
            int colon = message.IndexOf(':');
            if (colon > 0 && colon <= 32)
            {
                var candidate = message.Substring(0, colon).Trim().TrimStart('[').TrimEnd(']');
                if (!string.IsNullOrEmpty(ProfileHelper.CleanHandle(candidate)))
                    return candidate;
            }
            return rawUser;
        }

        // SAS's own pyramid detection (OSWPyramid). On Twitch only real emotes
        // count as pyramid bricks; elsewhere any repeated word does.
        private bool HandlePyramidDetection(string platform, string user, string msg, string rawEmotes)
        {
            Func<string, bool> validator = null;
            if (platform.Equals("Twitch", StringComparison.OrdinalIgnoreCase))
                validator = tok => _lib.IsKnownEmote(tok) ||
                                   (!string.IsNullOrWhiteSpace(rawEmotes) && _lib.IsTwitchEmoteToken(tok, msg, rawEmotes));

            var result = OSWPyramid.ProcessMessage(_cph, platform, msg, validator);
            if (!result.Completed)
                return false;
            _lib.LogInfo($"[Pyramid:{platform}] Size-{result.Peak} complete! By: {user}");
            _cph.SetGlobalVar("OSUP_SAS_LastPyramidSize", result.Peak, false);
            _cph.SetGlobalVar("OSUP_SAS_LastPyramidUser", user, false);
            _cph.SetGlobalVar("OSUP_SAS_LastPyramidPlatform", platform, false);
            ProcessEvent(platform, Category.PyramidSuccess, result.Peak.ToString(CultureInfo.InvariantCulture), user, 1);
            return true;
        }

        // =====================================================================
        // SMALL HELPERS
        // =====================================================================
        private static bool PlatformMatches(Achievement a, string platform) =>
            string.Equals(a.Platform, platform, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a.Platform, "Any", StringComparison.OrdinalIgnoreCase);

        private string RawString(string argName)
        {
            object o = OSWEventArgs.Raw(_cph, argName);
            return o == null ? null : Convert.ToString(o, CultureInfo.InvariantCulture);
        }
    }
}
