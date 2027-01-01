// =============================================================================
// OSWTools — Functions/Donations/OSWDonations.cs
//
// NEW FILE (2026-12-21). Shared helpers for "a donation arrived", used by the
// OSW Donation action (OSWLib.Donations.cs), the Donor Ticker and the
// Achievement System.
//
// THE IDEA: ONE DOOR FOR DONATIONS
//
//   Streamlabs ─┐
//   Ko-fi ──────┤
//   Tiltify ────┼──► OSW Donation action ──► Donor Ticker records it
//   ...         │    (read ONCE here)    └─► fires "Donation Received"
//   (any donation trigger)                    (Custom → OSWTools → Donations)
//                                                  │
//                         Achievement System ◄─────┤  each listener gets the
//                         your own alert action ◄──┘  same clean details
//
//   Before, every widget read the raw donation itself, each with its own
//   guesses at the argument names, so they could disagree (the old ticker
//   called Tiltify donations "DonorDrive"). Now the reading happens in one
//   place (OSWEvents.Read) and everyone else listens for the result.
//
// THE HAND-OFF ARGUMENTS
//   When the OSW Donation action fires "Donation Received" it adds these
//   arguments (they win over the raw ones when OSWEvents reads the event):
//     oswHandoff      true                — "this came through OSW Donation"
//     oswEventKind    "Donation"
//     oswService      "Streamlabs", "Ko-fi", "Tiltify", "Manual", ...
//     oswDonor        donor name ("" when anonymous)
//     oswAnonymous    true / false
//     oswAmount       amount as text, e.g. "25.00" (invariant culture)
//     oswCurrency     ISO code, e.g. "USD" ("" = the service didn't say)
//     oswAmountText   ready to show, e.g. "$25.00"
//     oswMessage      the donor's message
//     oswAvatar       picture URL, if known
//     oswDonationKey  the donation's identity (see KeyFor)
//     oswSourceEvent  the original trigger, e.g. "KofiDonation"
//     oswPlatform     "Twitch" for Twitch Charity; "" for donation services
//     oswUserId       the donor's platform user ID, when oswPlatform is set
//   The raw arguments from the original trigger are still there too.
//
// WHY A DUPLICATE GUARD (and why it pairs PATHS, not just keys)
//   Customers updating from older versions already have the donation
//   triggers on the Achievement System's event action. If they add
//   "Donation Received" there as well, every donation would reach SAS twice:
//   once raw and once through the hand-off. SAS must count it once.
//
//   A plain "seen this key recently? skip it" rule would also eat honest
//   repeats: someone who donates $5 twice on a service that gives no
//   donation ID produces the same key twice. So the guard pairs arrivals by
//   PATH: a donation is a duplicate only when the same key has already come
//   in through the OTHER path and hasn't been paired yet.
//
//     raw $5   → counted   (waiting: raw ×1)
//     raw $5   → counted   (waiting: raw ×2)   ← honest repeat, same path
//     hand-off → skipped   (pairs with a waiting raw: raw ×1)
//     hand-off → skipped   (pairs with the other: raw ×0)
//     total: 2 counted, which is right.
//
//   Someone with only one path wired (either one) never has anything to pair
//   with, so nothing is ever skipped.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using OSWTools.Functions.Events;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Donations
{
    /// <summary>Shared donation helpers: argument names, donation keys, the duplicate guards.</summary>
    public static class OSWDonations
    {
        // ── Names ────────────────────────────────────────────────────────────

        /// <summary>Internal name of "Donation Received" (Custom → OSWTools → Donations).</summary>
        public const string ReceivedEvent = "osw_donation_received";
        public const string ReceivedTriggerName = "Donation Received";
        public static readonly string[] TriggerCategories = { "OSWTools", "Donations" };

        public const string ArgHandoff    = "oswHandoff";
        public const string ArgKind       = "oswEventKind";
        public const string ArgService    = "oswService";
        public const string ArgDonor      = "oswDonor";
        public const string ArgAnonymous  = "oswAnonymous";
        public const string ArgAmount     = "oswAmount";
        public const string ArgCurrency   = "oswCurrency";
        public const string ArgAmountText = "oswAmountText";
        public const string ArgMessage    = "oswMessage";
        public const string ArgAvatar     = "oswAvatar";
        public const string ArgKey        = "oswDonationKey";
        public const string ArgSource     = "oswSourceEvent";
        // ★ 2026-12-29: only for donations made ON a platform (Twitch Charity):
        // the donor's own account, so listeners credit them even on a first visit.
        public const string ArgPlatform   = "oswPlatform";
        public const string ArgUserId     = "oswUserId";

        /// <summary>The name a donor without a name gets on screen.</summary>
        public const string AnonymousName = "Anonymous";

        // ── Is this run a hand-off? ──────────────────────────────────────────

        /// <summary>True when the current action was started by "Donation Received" (our hand-off).</summary>
        public static bool IsHandoff(IInlineInvokeProxy cph)
            => OSWEventArgs.Bool(cph, ArgHandoff);

        // ── Donation keys ────────────────────────────────────────────────────

        // ID arguments the donation services send. The first one present wins.
        // (Tiltify: donationId. StreamElements: tipId. Ko-fi: messageId /
        // kofiTransactionId. Others: the generic names, when they send one.)
        private static readonly string[] IdArgs =
        {
            "donationId", "tipId", "kofiTransactionId", "messageId",
            "transactionId", "charityDonationId", "fw.id"
        };

        /// <summary>
        /// The identity of a donation, the same whichever path it arrives by.
        ///   1. A key handed over by the OSW Donation action (oswDonationKey).
        ///   2. The service's own donation ID:  "id:Tiltify:8c1f…"
        ///   3. No ID: who, how much, which currency:
        ///      "who:Ko-fi:ann:500:USD" (amount in cents)
        /// Both paths see the same raw arguments (the hand-off passes them
        /// along), so they always work out the same key.
        /// </summary>
        public static string KeyFor(IInlineInvokeProxy cph, OSWStreamEvent e)
        {
            string handed = OSWEventArgs.Str(cph, ArgKey);
            if (handed.Length > 0) return handed;

            string service = (e?.Service ?? "").Trim();
            string id = OSWEventArgs.Str(cph, IdArgs);
            if (id.Length > 0) return "id:" + service + ":" + id;

            long cents = (long)Math.Round((e?.Amount ?? 0m) * 100m, MidpointRounding.AwayFromZero);
            string who = (e?.User ?? "").Trim().ToLowerInvariant();
            return "who:" + service + ":" + who + ":" + cents.ToString(CultureInfo.InvariantCulture) + ":" + (e?.Currency ?? "");
        }

        // ── Guard 1: SAS (pairs raw and hand-off arrivals) ───────────────────

        /// <summary>How long an unpaired arrival waits for its twin. Queues can be slow, so be generous.</summary>
        public static TimeSpan PairWindow = TimeSpan.FromMinutes(10);

        /// <summary>Clock, replaceable in tests.</summary>
        public static Func<DateTime> Clock = () => DateTime.UtcNow;

        private static readonly object _pairLock = new object();
        // consumer|key → arrival times still waiting for a twin, per path
        private static readonly Dictionary<string, Waiting> _waiting =
            new Dictionary<string, Waiting>(StringComparer.Ordinal);

        private sealed class Waiting
        {
            public readonly Queue<DateTime> Raw = new Queue<DateTime>();
            public readonly Queue<DateTime> Handoff = new Queue<DateTime>();
        }

        /// <summary>
        /// For a listener that may be wired to BOTH the raw donation triggers
        /// and "Donation Received" (the Achievement System). Returns true when
        /// this arrival is the second copy of a donation already counted
        /// through the other path; the caller should skip it.
        /// </summary>
        public static bool IsSecondCopy(string consumer, string key, bool viaHandoff)
        {
            if (string.IsNullOrEmpty(key)) return false;
            DateTime now = Clock();
            lock (_pairLock)
            {
                Prune(now);
                string k = (consumer ?? "") + "|" + key;
                Waiting w;
                if (!_waiting.TryGetValue(k, out w)) _waiting[k] = w = new Waiting();

                var other = viaHandoff ? w.Raw : w.Handoff;
                var mine  = viaHandoff ? w.Handoff : w.Raw;
                if (other.Count > 0)
                {
                    other.Dequeue();               // paired: this is the twin
                    if (w.Raw.Count == 0 && w.Handoff.Count == 0) _waiting.Remove(k);
                    return true;
                }
                mine.Enqueue(now);                 // first copy: count it, wait for a twin
                return false;
            }
        }

        private static void Prune(DateTime now)
        {
            if (_waiting.Count == 0) return;
            var empty = new List<string>();
            foreach (var kv in _waiting)
            {
                while (kv.Value.Raw.Count > 0 && now - kv.Value.Raw.Peek() > PairWindow) kv.Value.Raw.Dequeue();
                while (kv.Value.Handoff.Count > 0 && now - kv.Value.Handoff.Peek() > PairWindow) kv.Value.Handoff.Dequeue();
                if (kv.Value.Raw.Count == 0 && kv.Value.Handoff.Count == 0) empty.Add(kv.Key);
            }
            foreach (var k in empty) _waiting.Remove(k);
        }

        // ── Guard 2: the OSW Donation action itself (same door twice) ────────

        /// <summary>
        /// Two entry actions on the same trigger (say the old Donor Ticker
        /// action AND the new OSW Donation action, both on "Ko-fi Donation")
        /// would record every donation twice. Same key within this window =
        /// the same donation. Kept short so honest repeats on services
        /// without an ID still count.
        /// </summary>
        public static TimeSpan EntryWindow = TimeSpan.FromSeconds(5);

        private static readonly object _entryLock = new object();
        private static readonly Dictionary<string, DateTime> _entries = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        /// <summary>True if this key already came through the door within EntryWindow.</summary>
        public static bool EnteredTwice(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            DateTime now = Clock();
            lock (_entryLock)
            {
                if (_entries.Count > 200)
                {
                    var old = new List<string>();
                    foreach (var kv in _entries) if (now - kv.Value > EntryWindow) old.Add(kv.Key);
                    foreach (var k in old) _entries.Remove(k);
                }
                DateTime seen;
                if (_entries.TryGetValue(key, out seen) && now - seen <= EntryWindow)
                    return true;
                _entries[key] = now;
                return false;
            }
        }

        /// <summary>Tests only: forget everything both guards remember.</summary>
        internal static void ResetGuards()
        {
            lock (_pairLock) _waiting.Clear();
            lock (_entryLock) _entries.Clear();
        }

        // ── Small shared bits ────────────────────────────────────────────────

        /// <summary>Amount as invariant text ("25.00" or "1250"), for the hand-off arguments.</summary>
        public static string AmountArg(decimal amount)
            => amount.ToString("0.00######", CultureInfo.InvariantCulture);

        /// <summary>Money for people: "$25.00", or "25.00" when the currency is unknown.</summary>
        public static string Show(decimal amount, string currency)
            => string.IsNullOrEmpty(currency)
                ? amount.ToString("0.00", CultureInfo.CurrentCulture)
                : OSWCurrencies.Format(amount, currency);
    }
}
