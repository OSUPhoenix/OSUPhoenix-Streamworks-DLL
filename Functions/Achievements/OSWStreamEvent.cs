// =============================================================================
// OSWTools — Functions/Events/OSWStreamEvent.cs                  ★ NEW (shared event layer)
//
// ONE SHAPE FOR "SOMETHING HAPPENED ON STREAM"
//
// Streamer.bot hands every trigger a different bag of args: Twitch says
// "userName", YouTube says "user", Kick calls a mass-gift count "count" in one
// version and "giftsCount" in another, and every donation service names its
// amount differently. Every product used to untangle that on its own.
//
// OSWEvents.Read(CPH) untangles it ONCE and returns an OSWStreamEvent. Products
// then only decide what to DO about the event:
//
//     var e = OSWEvents.Read(CPH);          // or Lib.ReadStreamEvent()
//     switch (e.Kind)
//     {
//         case OSWEventKind.Sub:
//         case OSWEventKind.Resub:
//             ShowSubAlert(e.Platform, e.User, e.Tier);
//             break;
//     }
//
// RULES FOR CHANGING THIS FILE (other products depend on it):
//   • OSWEventKind is APPEND-ONLY. Give every new kind the next number. Never
//     renumber, rename or remove one: a product saving a kind as a number, or
//     compiled against an older DLL, would silently read the wrong kind.
//   • Fields may be ADDED. Never rename or remove one.
//   • This file holds FACTS ONLY (who, where, how much). No decisions like
//     "should this user be ignored?" — those belong to each product.
// =============================================================================

using System;

namespace OSWTools.Functions.Events
{
    /// <summary>
    /// What kind of thing happened. Explicit numbers on purpose: see the
    /// APPEND-ONLY rule at the top of this file.
    /// </summary>
    public enum OSWEventKind
    {
        Unknown            = 0,   // not an event OSWEvents understands — just ignore it

        // ── Chat / commands ──────────────────────────────────────────────
        ChatMessage        = 1,
        Command            = 2,

        // ── Community ────────────────────────────────────────────────────
        Follow             = 3,   // Twitch follow, Kick follow, YouTube new subscriber
        Raid               = 4,   // Twitch raid, Kick host/raid. Count = viewers

        // ── Subscriptions / memberships ──────────────────────────────────
        Sub                = 5,   // Twitch or Kick new sub
        Resub              = 6,   // Twitch or Kick resub
        GiftSub            = 7,   // ONE gifted sub. User = gifter, Recipient = who got it
        GiftBomb           = 8,   // community / mass gift. Count = number of gifts
        NewMember          = 9,   // YouTube paid membership join. TierName = level name
        MemberMilestone    = 10,  // YouTube membership milestone. Months = months
        MembershipGift     = 11,  // YouTube gifted memberships. Count = number gifted

        // ── Twitch extras ────────────────────────────────────────────────
        Cheer              = 12,  // Count = bits
        ChannelPointRedeem = 13,  // Item = reward name, Input = viewer's text
        PowerUp            = 14,  // Item = power-up title, Count = bit cost (if found)
        WatchStreak        = 15,  // Streak = streak (0 if Streamer.bot sent none)
        HypeTrainStart     = 16,
        HypeTrainLevelUp   = 17,  // Count = new level
        HypeTrainEnd       = 18,
        PyramidSuccess     = 19,  // Count = pyramid width

        // ── Money / gifts ────────────────────────────────────────────────
        SuperChat          = 20,  // Amount/Currency/AmountDisplay
        SuperSticker       = 21,  // Amount/Currency/AmountDisplay
        JewelsGifted       = 22,  // YouTube Jewels. Count = jewels
        KicksGifted        = 23,  // Kick "Kicks". Count = kicks, Item = gift name
        Donation           = 24,  // Streamlabs, Ko-fi, StreamElements… Service says which
        MerchPurchase      = 25,  // Fourthwall, Shopify… Item = product name

        // ── Stream state (no viewer involved) ────────────────────────────
        StreamOnline       = 26,
        StreamOffline      = 27,
        ViewerCountUpdate  = 28,  // Count = current viewers
        AdUpcoming         = 29,  // use Lib.ReadTwitchUpcomingAd() for the details
        AdRun              = 30,  // use Lib.BeginTwitchAdRun() for the details
    }

    /// <summary>
    /// A normalized stream event. Every field is always safe to read: text is
    /// never null (it's "" when missing) and numbers are 0 when missing.
    /// </summary>
    public sealed class OSWStreamEvent
    {
        // ── What happened ────────────────────────────────────────────────
        public OSWEventKind Kind { get; set; } = OSWEventKind.Unknown;

        /// <summary>Streamer.bot's own EventType name, e.g. "TwitchGiftBomb". Handy for logs.</summary>
        public string EventTypeName { get; set; } = "";

        /// <summary>
        /// "Twitch", "YouTube" or "Kick". EMPTY for donations and merch: those
        /// come from outside services and don't say which platform the person
        /// watches on. A product that needs it can call Lib.ResolveUserPlatform.
        /// </summary>
        public string Platform { get; set; } = "";

        /// <summary>
        /// Where the event came from: the platform for platform events, or the
        /// service name for donations/merch ("Streamlabs", "Ko-fi", "Fourthwall"…).
        /// </summary>
        public string Service { get; set; } = "";

        // ── Who ──────────────────────────────────────────────────────────
        /// <summary>
        /// The person to credit. Twitch/Kick: the "userName" arg (login name).
        /// YouTube: the "user" arg. Donations/merch: the service's name field.
        /// For gifts this is the GIFTER.
        /// </summary>
        public string User { get; set; } = "";

        /// <summary>The "user" arg (the display name as typed by the viewer), or User if missing.</summary>
        public string DisplayName { get; set; } = "";

        public string UserId { get; set; } = "";

        /// <summary>Profile picture URL when the event carries one (YouTube, Kick, some donation services).</summary>
        public string AvatarUrl { get; set; } = "";

        /// <summary>GiftSub only: who RECEIVED the sub.</summary>
        public string Recipient { get; set; } = "";

        /// <summary>True when Twitch says the gifter chose to stay anonymous.</summary>
        public bool IsAnonymous { get; set; }

        /// <summary>
        /// GiftSub only: true when this single gift is one piece of a gift bomb.
        /// (Twitch sends one GiftBomb event AND one GiftSub per gift, so a
        /// product counting gifts should skip these to avoid counting twice.)
        /// </summary>
        public bool FromGiftBomb { get; set; }

        // ── How much ─────────────────────────────────────────────────────
        /// <summary>
        /// The main number for this kind (bits, gifts, raid viewers, jewels,
        /// kicks, hype level, pyramid width, viewer count…). See the comment on
        /// each OSWEventKind value. 0 when not applicable or missing.
        /// </summary>
        public int Count { get; set; }

        /// <summary>Twitch sub tier 1/2/3 (unknown is treated as 1, like both scripts did). 0 when not a Twitch sub event.</summary>
        public int Tier { get; set; }

        /// <summary>True for Twitch Prime subs (Tier is still 1).</summary>
        public bool IsPrime { get; set; }

        /// <summary>YouTube membership level name, when sent.</summary>
        public string TierName { get; set; } = "";

        /// <summary>Watch streak value (raw — 0 if Streamer.bot didn't send one).</summary>
        public int Streak { get; set; }

        /// <summary>Months: YouTube milestone months, or Twitch resub cumulative months.</summary>
        public int Months { get; set; }

        /// <summary>Money amount in the viewer's currency (Super Chats, stickers, donations). 0 if none.</summary>
        public decimal Amount { get; set; }

        /// <summary>
        /// Three-letter currency code when the event says so ("USD", "JPY").
        /// EMPTY when the event doesn't say: the product decides what to assume
        /// (e.g. the streamer's own currency).
        /// </summary>
        public string Currency { get; set; } = "";

        /// <summary>The amount exactly as the platform showed it ("¥1,000"), when sent.</summary>
        public string AmountDisplay { get; set; } = "";

        // ── Content ──────────────────────────────────────────────────────
        /// <summary>Chat text, cheer message, Super Chat message, donation note.</summary>
        public string Message { get; set; } = "";

        /// <summary>Command only: the command that ran (e.g. "!lurk").</summary>
        public string Command { get; set; } = "";

        /// <summary>Text the viewer typed after a command, or into a channel-point reward.</summary>
        public string Input { get; set; } = "";

        /// <summary>The thing redeemed/bought/sent: reward name, power-up title, merch item, Kicks gift name.</summary>
        public string Item { get; set; } = "";

        /// <summary>ChatMessage only: Streamer.bot's raw "emotes" arg (Twitch emote positions).</summary>
        public string EmotesRaw { get; set; } = "";

        /// <summary>When OSWEvents read this event.</summary>
        public DateTime ReceivedUtc { get; set; } = DateTime.UtcNow;

        // ── Conveniences ─────────────────────────────────────────────────
        /// <summary>True when there's a person to credit (User isn't blank).</summary>
        public bool HasUser => !string.IsNullOrWhiteSpace(User);

        /// <summary>Money as whole cents, rounded UP — the way SAS has always counted money.</summary>
        public int AmountCents => Amount <= 0 ? 0 : (int)Math.Ceiling(Amount * 100m);

        public override string ToString()
            => $"{Kind} [{(Platform.Length > 0 ? Platform : Service)}] user='{User}' count={Count} amount={Amount}{(Currency.Length > 0 ? " " + Currency : "")} item='{Item}'";
    }
}
