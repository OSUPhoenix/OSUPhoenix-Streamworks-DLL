// =============================================================================
// OSWTools — Functions/Events/OSWEvents.cs                       ★ NEW (shared event layer)
//
// THE SHARED EVENT READER
//
//     var e = OSWEvents.Read(CPH);   // inside any action fired by a stream event
//
// Returns an OSWStreamEvent (see OSWStreamEvent.cs). NEVER returns null and
// NEVER throws: anything it doesn't understand comes back as Kind = Unknown,
// so a product's `switch (e.Kind)` just falls through to `default`.
//
// HOW IT WORKS — two steps:
//   1. CLASSIFY: turn Streamer.bot's EventType into an OSWEventKind + platform.
//   2. FILL:     read the args that kind needs, trying every known arg name.
//
// ── Why EventType is matched by NAME (a string), not by the enum ──────────────
// The scripts write `case EventType.TwitchCheer:`. If this DLL did the same,
// then the day Streamer.bot renames or drops ONE EventType member, the whole
// DLL would stop compiling, and every OSW product with it. Matching on
// `CPH.GetEventType().ToString()` keeps compiling no matter what, and an
// unknown name just becomes Kind = Unknown. The trade-off is that the compiler
// can't catch a typo in a name, so every name below was copied from code that
// already runs in the SAS and Info Panel scripts, and the test harness checks
// each one.
//
// ── Forcing a kind ────────────────────────────────────────────────────────────
// ReadAs(CPH, kind) skips step 1. Use it in actions wired to ONE known trigger
// (SAS's "Chat Message" action, its separate Kick sub actions), where the
// event type is already known and could be generic.
// =============================================================================

using System;
using System.Collections.Generic;
using OSWTools.Utilities;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Events
{
    public static class OSWEvents
    {
        // ─────────────────────────────────────────────────────────────────────
        // STEP 1 DATA: Streamer.bot EventType name → our kind.
        // The platform comes from the name's prefix (Twitch…/YouTube…/Kick…).
        // Names that don't start with a platform (donations, merch, commands)
        // get their platform/service elsewhere.
        // ─────────────────────────────────────────────────────────────────────
        private static readonly Dictionary<string, OSWEventKind> KindByEventType =
            new Dictionary<string, OSWEventKind>(StringComparer.OrdinalIgnoreCase)
        {
            // Twitch
            { "TwitchCheer",              OSWEventKind.Cheer },
            { "TwitchRewardRedemption",   OSWEventKind.ChannelPointRedeem },
            { "TwitchSub",                OSWEventKind.Sub },
            { "TwitchReSub",              OSWEventKind.Resub },
            { "TwitchGiftSub",            OSWEventKind.GiftSub },
            { "TwitchGiftBomb",           OSWEventKind.GiftBomb },
            { "TwitchHypeTrainStart",     OSWEventKind.HypeTrainStart },
            { "TwitchHypeTrainLevelUp",   OSWEventKind.HypeTrainLevelUp },
            { "TwitchHypeTrainEnd",       OSWEventKind.HypeTrainEnd },
            { "TwitchPyramidSuccess",     OSWEventKind.PyramidSuccess },
            { "TwitchWatchStreak",        OSWEventKind.WatchStreak },
            { "TwitchFollow",             OSWEventKind.Follow },
            { "TwitchRaid",               OSWEventKind.Raid },
            { "TwitchStreamOnline",       OSWEventKind.StreamOnline },
            { "TwitchStreamOffline",      OSWEventKind.StreamOffline },
            { "TwitchViewerCountUpdate",  OSWEventKind.ViewerCountUpdate },
            { "TwitchUpcomingAd",         OSWEventKind.AdUpcoming },
            { "TwitchAdRun",              OSWEventKind.AdRun },

            // YouTube
            { "YouTubeSuperChat",         OSWEventKind.SuperChat },
            { "YouTubeSuperSticker",      OSWEventKind.SuperSticker },
            { "YouTubeNewSponsor",        OSWEventKind.NewMember },
            { "YouTubeMemberMileStone",   OSWEventKind.MemberMilestone },
            { "YouTubeMembershipGift",    OSWEventKind.MembershipGift },
            { "YouTubeNewSubscriber",     OSWEventKind.Follow },
            { "YouTubeJewelsGifted",      OSWEventKind.JewelsGifted },

            // Kick
            { "KickSubscription",         OSWEventKind.Sub },
            { "KickResubscription",       OSWEventKind.Resub },
            { "KickGiftSubscription",     OSWEventKind.GiftSub },
            { "KickMassGiftSubscription", OSWEventKind.GiftBomb },
            { "KickFollow",               OSWEventKind.Follow },
            { "KickKicksGifted",          OSWEventKind.KicksGifted },
            { "KickViewerCountUpdate",    OSWEventKind.ViewerCountUpdate },

            // Anywhere
            { "CommandTriggered",         OSWEventKind.Command },

            // Donations (Service is filled in by FillDonation)
            { "StreamlabsDonation",        OSWEventKind.Donation },
            { "StreamlabsCharityDonation", OSWEventKind.Donation },
            { "DonorDriveDonation",        OSWEventKind.Donation },
            { "FourthwallDonation",        OSWEventKind.Donation },
            { "PallyggCampaignTip",        OSWEventKind.Donation },
            { "StreamElementsTip",         OSWEventKind.Donation },
            { "KofiDonation",              OSWEventKind.Donation },
            { "TipeeeStreamDonation",      OSWEventKind.Donation },
            // ★ 2026-12-29: Twitch's own charity (Twitch Charity Donation trigger).
            // Missed before, so these never counted. ClassifyByPattern catches
            // other spellings of the name too.
            { "TwitchCharityDonation",     OSWEventKind.Donation },

            // Merch
            { "FourthwallOrderPlaced",     OSWEventKind.MerchPurchase },
            { "ShopifyOrderCreated",       OSWEventKind.MerchPurchase },
            { "StreamElementsMerch",       OSWEventKind.MerchPurchase },
            { "StreamlabsMerchandise",     OSWEventKind.MerchPurchase },
            { "KofiShopOrder",             OSWEventKind.MerchPurchase },
        };

        /// <summary>
        /// Every EventType name this reader knows, for tests and diagnostics.
        /// (Chat, power-up and Kick host are recognized by pattern instead —
        /// see ClassifyByPattern.)
        /// </summary>
        public static IEnumerable<string> KnownEventTypeNames => KindByEventType.Keys;

        // ─────────────────────────────────────────────────────────────────────
        // PUBLIC API
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Read the event that triggered the current action. Never null, never throws.
        /// </summary>
        public static OSWStreamEvent Read(IInlineInvokeProxy cph)
            => ReadCore(cph, null);

        /// <summary>
        /// Same as Read, but you say what kind it is (for actions wired to a
        /// single trigger, e.g. a "Chat Message" action). The platform is still
        /// worked out from the event.
        /// </summary>
        public static OSWStreamEvent ReadAs(IInlineInvokeProxy cph, OSWEventKind kind)
            => ReadCore(cph, kind);

        /// <summary>"twitch" / "YOUTUBE" / "Kick " → "Twitch" / "YouTube" / "Kick". Anything else → "".</summary>
        public static string NormalizePlatform(string raw)
        {
            string p = (raw ?? "").Trim().ToLowerInvariant();
            if (p.Contains("youtube")) return "YouTube";
            if (p.Contains("kick"))    return "Kick";
            if (p.Contains("twitch"))  return "Twitch";
            return "";
        }

        // ─────────────────────────────────────────────────────────────────────
        // THE READER
        // ─────────────────────────────────────────────────────────────────────
        private static OSWStreamEvent ReadCore(IInlineInvokeProxy cph, OSWEventKind? forcedKind)
        {
            var e = new OSWStreamEvent { ReceivedUtc = DateTime.UtcNow };
            if (cph == null) return e;

            try
            {
                // ── Step 1: classify ─────────────────────────────────────────
                e.EventTypeName = SafeEventTypeName(cph);

                OSWEventKind kind;
                if (forcedKind.HasValue)
                    kind = forcedKind.Value;
                else if (!KindByEventType.TryGetValue(e.EventTypeName, out kind))
                    kind = ClassifyByPattern(e.EventTypeName);
                // ★ 2026-12-21: OSW's own custom triggers say what they are with
                // an argument (Tiltify's "Donation Received" sets
                // oswEventKind = "Donation"), because Streamer.bot gives every
                // custom trigger the same event type.
                if (!forcedKind.HasValue && kind == OSWEventKind.Unknown &&
                    OSWEventArgs.Str(cph, "oswEventKind").Equals("Donation", StringComparison.OrdinalIgnoreCase))
                    kind = OSWEventKind.Donation;
                e.Kind = kind;

                e.Platform = PlatformFromName(e.EventTypeName);
                if (e.Platform.Length == 0 && kind != OSWEventKind.Donation && kind != OSWEventKind.MerchPurchase)
                    e.Platform = DetectPlatformFromArgs(cph);
                e.Service = e.Platform;

                if (kind == OSWEventKind.Unknown) return e;

                // ── Step 2: fill ─────────────────────────────────────────────
                if (kind == OSWEventKind.Donation)      { FillDonation(cph, e); return e; }
                if (kind == OSWEventKind.MerchPurchase) { FillMerch(cph, e);    return e; }

                FillWho(cph, e);
                FillDetails(cph, e);
            }
            catch (Exception ex)
            {
                // Keep whatever we got. A half-filled event is still better
                // than taking the product down with an exception.
                try { cph.LogWarn("[OSWEvents] Couldn't fully read " + e.EventTypeName + ": " + ex.Message); } catch { }
            }
            return e;
        }

        // ── Step 1 helpers ───────────────────────────────────────────────────

        private static string SafeEventTypeName(IInlineInvokeProxy cph)
        {
            try { return cph.GetEventType().ToString() ?? ""; }
            catch { return ""; }
        }

        // Events we can only recognize by a pattern in their name:
        //   • Stream start/end on YouTube and Kick (★ 2026-12-13).
        //   • Chat: Streamer.bot names differ per platform/version
        //     ("TwitchChatMessage", "KickChatMessage", "YouTubeMessage").
        //   • Power-ups: the exact member name isn't documented (same approach
        //     the Info Panel already uses).
        //   • Kick host/raid: named differently across Streamer.bot versions.
        private static OSWEventKind ClassifyByPattern(string name)
        {
            if (string.IsNullOrEmpty(name)) return OSWEventKind.Unknown;

            if (name.IndexOf("PowerUp", StringComparison.OrdinalIgnoreCase) >= 0)
                return OSWEventKind.PowerUp;

            // ★ 2026-12-29: "TwitchCharityDonation" (or however a Streamer.bot
            // version spells it). Charity Started/Progress/Completed don't match.
            if (name.IndexOf("Charity", StringComparison.OrdinalIgnoreCase) >= 0 &&
                name.IndexOf("Donat", StringComparison.OrdinalIgnoreCase) >= 0)
                return OSWEventKind.Donation;

            if (name.EndsWith("ChatMessage", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("YouTubeMessage", StringComparison.OrdinalIgnoreCase))
                return OSWEventKind.ChatMessage;

            // ★ 2026-12-13: stream start/end on every platform (Twitch's are in
            // the table above): YouTube "BroadcastStarted/Ended", Kick
            // "StreamOnline/Offline". Matched by pattern because the exact
            // member names differ across Streamer.bot versions.
            if (name.IndexOf("BroadcastStarted", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("StreamOnline", StringComparison.OrdinalIgnoreCase) >= 0)
                return OSWEventKind.StreamOnline;
            if (name.IndexOf("BroadcastEnded", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("StreamOffline", StringComparison.OrdinalIgnoreCase) >= 0)
                return OSWEventKind.StreamOffline;

            if (name.StartsWith("Kick", StringComparison.OrdinalIgnoreCase) &&
                (name.IndexOf("Host", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 name.IndexOf("Raid", StringComparison.OrdinalIgnoreCase) >= 0))
                return OSWEventKind.Raid;

            return OSWEventKind.Unknown;
        }

        private static string PlatformFromName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            if (name.StartsWith("Twitch",  StringComparison.OrdinalIgnoreCase)) return "Twitch";
            if (name.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase)) return "YouTube";
            if (name.StartsWith("Kick",    StringComparison.OrdinalIgnoreCase)) return "Kick";
            return "";
        }

        // For events whose type doesn't say the platform (commands, chat read
        // with ReadAs). Same order SAS used: "eventSource", then the shared
        // ProfileHelper.DetectPlatform heuristics (which default to Twitch).
        private static string DetectPlatformFromArgs(IInlineInvokeProxy cph)
        {
            string p = NormalizePlatform(OSWEventArgs.Str(cph, "eventSource"));
            if (p.Length > 0) return p;

            p = NormalizePlatform(ProfileHelper.DetectPlatform(n =>
            {
                string v = OSWEventArgs.Str(cph, n);
                return v.Length > 0 ? v : null;
            }));
            return p.Length > 0 ? p : "Twitch";
        }

        // ── Step 2: who ──────────────────────────────────────────────────────

        // Twitch & Kick: "userName" is the login name both scripts credit.
        // YouTube: both scripts credit "user".
        private static void FillWho(IInlineInvokeProxy cph, OSWStreamEvent e)
        {
            e.User = e.Platform == "YouTube"
                ? OSWEventArgs.Str(cph, "user", "userName")
                : OSWEventArgs.Str(cph, "userName", "user");

            e.DisplayName = OSWEventArgs.Str(cph, "user");
            if (e.DisplayName.Length == 0) e.DisplayName = e.User;

            e.UserId = OSWEventArgs.Str(cph, "userId", "targetUserId");

            e.AvatarUrl = OSWEventArgs.Str(cph,
                "userProfileUrl", "userProfileUrlEscaped",                   // YouTube
                "targetUserProfileImageUrl", "targetUserProfileImageUrlEscaped"); // Kick (after "Get User Info for Target")
            if (e.AvatarUrl.Length > 0)
                e.AvatarUrl = ProfileHelper.StripSurrogates(e.AvatarUrl);

            e.IsAnonymous = OSWEventArgs.Bool(cph, "anonymous", "isAnonymous");
        }

        // ── Step 2: details per kind ─────────────────────────────────────────
        private static void FillDetails(IInlineInvokeProxy cph, OSWStreamEvent e)
        {
            switch (e.Kind)
            {
                case OSWEventKind.ChatMessage:
                    e.Message   = OSWEventArgs.Str(cph, "message", "messageStripped", "rawInput");
                    e.EmotesRaw = OSWEventArgs.Str(cph, "emotes");
                    break;

                case OSWEventKind.Command:
                    e.Command = OSWEventArgs.Str(cph, "command");
                    e.Input   = OSWEventArgs.Str(cph, "rawInput");
                    break;

                case OSWEventKind.Raid:
                    // Kick has used both names across versions.
                    e.Count = OSWEventArgs.Int(cph, "viewers", "viewerCount");
                    break;

                case OSWEventKind.Sub:
                case OSWEventKind.Resub:
                    FillTwitchTier(cph, e);
                    if (e.Kind == OSWEventKind.Resub)
                        e.Months = OSWEventArgs.Int(cph, "cumulative", "cumulativeMonths", "months");
                    break;

                case OSWEventKind.GiftSub:
                    FillTwitchTier(cph, e);
                    e.Count        = 1;
                    e.Recipient    = OSWEventArgs.Str(cph, "recipientUserName", "recipientUsername", "recipientUser");
                    e.FromGiftBomb = OSWEventArgs.Bool(cph, "fromGiftBomb");
                    break;

                case OSWEventKind.GiftBomb:
                    FillTwitchTier(cph, e);
                    // Twitch: "gifts". Kick: "count" or "giftsCount" depending
                    // on version — SAS read one, the Info Panel the other.
                    e.Count = OSWEventArgs.Int(cph, "gifts", "count", "giftsCount");
                    break;

                case OSWEventKind.NewMember:
                    e.TierName = OSWEventArgs.Str(cph, "levelName");
                    break;

                case OSWEventKind.MemberMilestone:
                    e.Months   = OSWEventArgs.Int(cph, "months");
                    e.TierName = OSWEventArgs.Str(cph, "levelName");
                    e.Message  = OSWEventArgs.Str(cph, "message");
                    break;

                case OSWEventKind.MembershipGift:
                    // SAS read "amount", the Info Panel read "count".
                    e.Count    = OSWEventArgs.Int(cph, "count", "amount");
                    e.TierName = OSWEventArgs.Str(cph, "levelName");
                    break;

                case OSWEventKind.Cheer:
                    e.Count   = OSWEventArgs.Int(cph, "bits");
                    e.Message = OSWEventArgs.Str(cph, "messageStripped", "message");
                    break;

                case OSWEventKind.ChannelPointRedeem:
                    e.Item  = OSWEventArgs.Str(cph, "rewardName");
                    e.Input = OSWEventArgs.Str(cph, "rawInput", "userInput");
                    e.Count = OSWEventArgs.Int(cph, "rewardCost");
                    break;

                case OSWEventKind.PowerUp:
                    // Arg names aren't documented yet — same guesses as the
                    // Info Panel, in the same order.
                    e.Count = OSWEventArgs.Int(cph, "customPowerUp.bits", "powerUpBits", "customPowerUpBits", "bits", "cost");
                    e.Item  = OSWEventArgs.Str(cph, "customPowerUp.title", "powerUpTitle", "customPowerUpTitle", "title", "powerUpName", "rewardName");
                    if (e.Item.Length == 0)
                        e.Item = FriendlyPowerUpType(OSWEventArgs.Str(cph, "type", "rewardType"));
                    break;

                case OSWEventKind.WatchStreak:
                    // Raw on purpose: SAS treats a missing streak as 1, the
                    // Info Panel ignores the event. That's a product decision.
                    e.Streak = OSWEventArgs.Int(cph, "streak", "watchStreak");
                    e.Message = OSWEventArgs.Str(cph, "message");
                    break;

                case OSWEventKind.HypeTrainLevelUp:
                    e.Count = OSWEventArgs.Int(cph, "level");
                    break;

                case OSWEventKind.PyramidSuccess:
                    e.Count = OSWEventArgs.Int(cph, "pyramidWidth", "width");
                    break;

                case OSWEventKind.SuperChat:
                case OSWEventKind.SuperSticker:
                    FillYouTubeMoney(cph, e);
                    e.Message = OSWEventArgs.Str(cph, "message");
                    break;

                case OSWEventKind.JewelsGifted:
                    e.Count = OSWEventArgs.Int(cph, "gift.jewelsAmount", "jewelsAmount", "jewels");
                    e.Item  = OSWEventArgs.Str(cph, "gift.name", "giftName");
                    break;

                case OSWEventKind.KicksGifted:
                    e.Count   = OSWEventArgs.Int(cph, "kicks.amount", "amount");
                    e.Item    = OSWEventArgs.Str(cph, "kicks.name");
                    e.Message = OSWEventArgs.Str(cph, "kicks.message", "message");
                    break;

                case OSWEventKind.ViewerCountUpdate:
                    e.Count = OSWEventArgs.Int(cph, "viewerCount", "viewers");
                    break;

                // Follow, HypeTrainStart/End, StreamOnline/Offline, AdUpcoming,
                // AdRun: nothing beyond "who" (or nothing at all). Ads have
                // their own DLL readers: Lib.ReadTwitchUpcomingAd / BeginTwitchAdRun.
            }
        }

        // Twitch "subTier": "tier1"/"prime"/"tier2"/"tier3" or "1000"/"2000"/"3000".
        // Same mapping as Lib.GetTwitchSubTier, then 1000→1 etc. Unknown → 1,
        // which is exactly what both scripts did with a 0 result.
        // Kick subs have no tiers, so Tier stays 0 there.
        private static void FillTwitchTier(IInlineInvokeProxy cph, OSWStreamEvent e)
        {
            if (e.Platform != "Twitch") return;

            string raw = OSWEventArgs.Str(cph, "subTier", "tier").ToLowerInvariant();
            e.IsPrime = raw == "prime";

            int t;
            switch (raw)
            {
                case "tier3": case "3000": case "3": t = 3; break;
                case "tier2": case "2000": case "2": t = 2; break;
                default:                             t = 1; break;
            }
            e.Tier = t;
        }

        // YouTube money, the Info Panel's currency-aware way:
        //   • "microAmount" + "currencyCode" are exact (5,000,000 micros = 5.00).
        //   • Otherwise fall back to the "amount" text with the currency left
        //     EMPTY, so the product decides what currency to assume.
        //   • AmountDisplay keeps the text YouTube showed ("¥1,000").
        private static void FillYouTubeMoney(IInlineInvokeProxy cph, OSWStreamEvent e)
        {
            e.AmountDisplay = OSWEventArgs.Str(cph, "amount");
            string code = OSWEventArgs.Str(cph, "currencyCode", "currency").ToUpperInvariant();
            long micros = OSWEventArgs.Long(cph, "microAmount");

            if (micros > 0 && code.Length == 3)
            {
                e.Amount   = micros / 1000000m;
                e.Currency = code;
            }
            else
            {
                e.Amount   = OSWEventArgs.MoneyText(e.AmountDisplay);
                e.Currency = code.Length == 3 ? code : "";
            }
        }

        private static string FriendlyPowerUpType(string type)
        {
            if (string.IsNullOrWhiteSpace(type)) return "";
            switch (type)
            {
                case "gigantify_an_emote": return "Gigantify an Emote";
                case "message_effect":     return "Message Effect";
                case "celebration":        return "On-Screen Celebration";
            }
            return System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(type.Replace('_', ' '));
        }

        // ── Donations ────────────────────────────────────────────────────────
        // Each service gets its EXACT arg names first (copied from SAS's
        // HandleDonation, so nobody's donation is credited differently), then
        // the generic names DonationExtensions knows as a safety net.
        private static void FillDonation(IInlineInvokeProxy cph, OSWStreamEvent e)
        {
            // ★ 2026-12-21 (Donor Ticker): a donation handed over by the OSW
            // Donation action ("Donation Received" trigger) was already read
            // once, there, from its original trigger. Use that reading as it
            // is, so every listener credits exactly the same person and amount.
            // (Re-reading here would only see the custom trigger's event type,
            // not "KofiDonation", and fall back to guessing argument names.)
            if (OSWEventArgs.Bool(cph, "oswHandoff"))
            {
                FillHandedOverDonation(cph, e);
                return;
            }

            // ★ 2026-12-29: Twitch's own charity. The donor is a real Twitch
            // viewer (so e.Platform stays "Twitch" and they're credited there
            // even on their first visit), and the money is in "charity.amount.*".
            if (IsTwitchCharity(e.EventTypeName))
            {
                e.Service = "Twitch Charity";
                e.Platform = "Twitch";
                e.User = OSWEventArgs.Str(cph, "userName", "user", "userLogin");
                e.DisplayName = OSWEventArgs.Str(cph, "user", "userName");
                e.UserId = OSWEventArgs.Str(cph, "userId");
                e.Amount = OSWEventArgs.Money(cph, "charity.amount.value");
                if (e.Amount <= 0)
                {
                    decimal minor = OSWEventArgs.Money(cph, "charity.amount.valueMinor");
                    if (minor > 0) e.Amount = minor / 100m;   // 525 = 5.25
                }
                e.Currency = OSWEventArgs.Str(cph, "charity.amount.currency").ToUpperInvariant();
                if (e.Currency.Length != 3) e.Currency = "";
                e.Message = OSWEventArgs.Str(cph, "message");
                if (e.DisplayName.Length == 0) e.DisplayName = e.User;
                return;
            }

            switch (e.EventTypeName)
            {
                case "StreamlabsDonation":
                    e.Service = "Streamlabs";
                    e.User    = OSWEventArgs.Str(cph, "donationFrom");
                    e.Amount  = OSWEventArgs.Money(cph, "donationAmount");
                    break;
                case "StreamlabsCharityDonation":
                    e.Service = "Streamlabs Charity";
                    e.User    = OSWEventArgs.Str(cph, "charityDonationFrom");
                    e.Amount  = OSWEventArgs.Money(cph, "charityDonationAmount");
                    break;
                case "DonorDriveDonation":
                    e.Service = "DonorDrive";
                    e.User    = OSWEventArgs.Str(cph, "donorName");
                    e.Amount  = OSWEventArgs.Money(cph, "donorAmount");
                    // ★ 2026-12-29: DonorDrive says "anonymous" its own way (docs.streamer.bot)
                    if (OSWEventArgs.Bool(cph, "donorIsAnonymous")) e.IsAnonymous = true;
                    break;
                case "FourthwallDonation":
                    e.Service = "Fourthwall";
                    e.User    = OSWEventArgs.Str(cph, "fw.username");
                    e.Amount  = OSWEventArgs.Money(cph, "amount");
                    break;
                case "PallyggCampaignTip":
                    e.Service = "Pally.gg";
                    e.User    = OSWEventArgs.Str(cph, "tipDisplayName");
                    e.Amount  = OSWEventArgs.Money(cph, "tipNetAmount");
                    break;
                case "StreamElementsTip":
                    e.Service = "StreamElements";
                    e.User    = OSWEventArgs.Str(cph, "tipUsername");
                    e.Amount  = OSWEventArgs.Money(cph, "tipAmount");
                    break;
                case "KofiDonation":
                    e.Service = "Ko-fi";
                    e.User    = OSWEventArgs.Str(cph, "from");
                    e.Amount  = OSWEventArgs.Money(cph, "amount");
                    break;
                case "TipeeeStreamDonation":
                    e.Service = "TipeeeStream";
                    e.User    = OSWEventArgs.Str(cph, "username");
                    e.Amount  = OSWEventArgs.Money(cph, "amount");
                    break;
            }

            // ★ 2026-12-21: OSW custom triggers name their service (Tiltify).
            if (string.IsNullOrEmpty(e.Service))
                e.Service = OSWEventArgs.Str(cph, "oswService");

            // Safety nets (only fill what's still empty).
            if (e.User.Length == 0)
                e.User = OSWEventArgs.Str(cph, "donorName", "donationFrom", "tipUsername", "tipDisplayName",
                                               "fw.username", "charityDonationFrom", "from", "username", "userName", "user");
            if (e.Amount <= 0)
                e.Amount = OSWEventArgs.Money(cph, "amount", "donorAmount", "donationAmount", "tipAmount",
                                                   "charityDonationAmount", "tipNetAmount");

            e.DisplayName   = e.User;
            e.Currency      = OSWEventArgs.Str(cph, "currency", "donationCurrency", "currencyCode").ToUpperInvariant();
            if (e.Currency.Length != 3) e.Currency = "";
            e.Message       = OSWEventArgs.Str(cph, "donationMessage", "message", "tipMessage", "charityDonationMessage",
                                                    "donorComment",    // ★ 2026-12-21: Tiltify
                                                    "donorMessage");   // ★ 2026-12-29: DonorDrive
            // ★ 2026-12-21: an anonymous donation belongs to nobody (Tiltify sends
            // donorName "Anonymous" + isAnonymous true). Never credit a viewer
            // who happens to be called "Anonymous".
            if (e.IsAnonymous ||   // ★ 2026-12-29: DonorDrive's donorIsAnonymous, set above
                OSWEventArgs.Str(cph, "isAnonymous").Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                e.User = e.DisplayName = "";
                e.IsAnonymous = true;   // ★ 2026-12-21: say so, too (the Donor Ticker shows "Anonymous")
            }
            e.AvatarUrl     = OSWEventArgs.Str(cph, "profileImage", "profileImageUrl", "donorAvatarUrl",
                                                    "avatarUrl", "avatar", "tipAvatar", "fw.buyer_avatar_url");
        }

        /// <summary>★ 2026-12-29: Twitch's charity donation, whatever this Streamer.bot version calls it.</summary>
        internal static bool IsTwitchCharity(string eventTypeName)
            => !string.IsNullOrEmpty(eventTypeName)
               && eventTypeName.StartsWith("Twitch", StringComparison.OrdinalIgnoreCase)
               && eventTypeName.IndexOf("Charity", StringComparison.OrdinalIgnoreCase) >= 0
               && eventTypeName.IndexOf("Donat", StringComparison.OrdinalIgnoreCase) >= 0;

        // ★ 2026-12-21: the hand-off arguments set by the OSW Donation action
        // (names in Functions/Donations/OSWDonations.cs). The amount travels
        // as invariant text ("25.00") so no PC's number style can garble it.
        private static void FillHandedOverDonation(IInlineInvokeProxy cph, OSWStreamEvent e)
        {
            e.Service     = OSWEventArgs.Str(cph, "oswService");
            e.User        = OSWEventArgs.Str(cph, "oswDonor");
            e.DisplayName = e.User;
            e.IsAnonymous = OSWEventArgs.Bool(cph, "oswAnonymous");
            if (e.IsAnonymous) e.User = e.DisplayName = "";
            e.Amount      = OSWEventArgs.MoneyText(OSWEventArgs.Str(cph, "oswAmount"));
            e.Currency    = OSWEventArgs.Str(cph, "oswCurrency").ToUpperInvariant();
            if (e.Currency.Length != 3) e.Currency = "";
            e.Message     = OSWEventArgs.Str(cph, "oswMessage");
            e.AvatarUrl   = OSWEventArgs.Str(cph, "oswAvatar");
            // ★ 2026-12-29: set for donations that come from a platform itself
            // (Twitch Charity), so listeners credit the right account.
            e.Platform    = OSWEventArgs.Str(cph, "oswPlatform");
            e.UserId      = OSWEventArgs.Str(cph, "oswUserId");
            string source = OSWEventArgs.Str(cph, "oswSourceEvent");
            if (source.Length > 0) e.EventTypeName = source;   // "KofiDonation", not the custom trigger
        }

        // ── Merch ────────────────────────────────────────────────────────────
        // Exact names copied from SAS's HandleMerchPurchase.
        private static void FillMerch(IInlineInvokeProxy cph, OSWStreamEvent e)
        {
            switch (e.EventTypeName)
            {
                case "FourthwallOrderPlaced":
                    e.Service = "Fourthwall";
                    e.User    = OSWEventArgs.Str(cph, "fw.username");
                    e.Item    = OSWEventArgs.Str(cph, "fw.variants[#].name");
                    break;
                case "ShopifyOrderCreated":
                    e.Service = "Shopify";
                    e.User    = OSWEventArgs.Str(cph, "shopify.name");
                    e.Item    = OSWEventArgs.Str(cph, "shopify.line_items[#].name");
                    break;
                case "StreamElementsMerch":
                    e.Service = "StreamElements";
                    e.User    = OSWEventArgs.Str(cph, "merchUsername");
                    e.Item    = OSWEventArgs.Str(cph, "itemName");
                    break;
                case "StreamlabsMerchandise":
                    e.Service = "Streamlabs";
                    e.User    = OSWEventArgs.Str(cph, "merchandiseFrom");
                    e.Item    = OSWEventArgs.Str(cph, "itemName");
                    break;
                case "KofiShopOrder":
                    e.Service = "Ko-fi";
                    e.User    = OSWEventArgs.Str(cph, "from");
                    e.Item    = OSWEventArgs.Str(cph, "productName");
                    break;
            }
            e.DisplayName = e.User;
        }
    }
}
