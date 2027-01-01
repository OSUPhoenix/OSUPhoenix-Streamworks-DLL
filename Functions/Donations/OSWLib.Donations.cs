// =============================================================================
// OSWTools — Functions/Donations/OSWLib.Donations.cs
//
// NEW FILE (2026-12-21, partial class OSWLib). The "OSW Donation" action:
// one Streamer.bot action that every donation trigger is attached to.
//
//   OSW Donation action   →  return new OSWLib(CPH, "OSW Donations").DonationReceived();
//   (Init:                     new OSWLib(CPH, "OSW Donations").EnsureDonationTriggers();)
//
// WHAT HAPPENS TO A DONATION (DonationReceived)
//   1. Read it once with OSWEvents.Read (every service, Tiltify included).
//   2. Throw out what isn't a donation: Tiltify's "Donation Updated", an
//      amount of 0, a name on the Bot Eliminator list, the same donation
//      coming through the door twice.
//   3. Donor Ticker installed? It records the donation (OSWLib.DonorTicker.cs).
//   4. Fire "Donation Received" (Custom → OSWTools → Donations) with clean
//      hand-off arguments. The Achievement System and your own alert actions
//      listen there. See OSWDonations.cs for the argument list.
//
// DONATIONS STREAMER.BOT CAN'T HEAR (DonationManual)
//   A PayPal webhook, a donation typed in by a mod, etc. Set arguments, then
//   run the "Record Manual Donation" method:
//     donorName (or user), amount, currency (optional),
//     service (optional, default "Manual"), message (optional),
//     anonymous (optional, true/false)
//   It goes through steps 2 to 4 like any other donation.
//
// CUSTOM TRIGGERS (docs.streamer.bot: register in Init())
//   EnsureDonationTriggers adds "Donation Received" and makes sure Tiltify's
//   four triggers are in the menu too, so they can be attached before
//   Tiltify is set up. Call it from the action's Init() and turn on
//   "Precompile on Application Start" for that action, so the triggers exist
//   from the moment Streamer.bot starts (custom triggers aren't saved between
//   restarts; they exist only once something registers them).
// =============================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OSWTools.BotEliminator;
using OSWTools.Functions.Donations;
using OSWTools.Functions.Events;
using OSWTools.Utilities;

namespace OSWTools
{
    public partial class OSWLib
    {
        private static bool _donationTriggersRegistered;
        private static readonly object _donationTriggersGate = new object();

        // ═════════════════════════════════════════════════════════════════════
        //  TRIGGERS
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Adds "Donation Received" under Custom → OSWTools → Donations, and
        /// Tiltify's triggers under Custom → OSW → Tiltify. Once per
        /// Streamer.bot session; safe to call as often as you like.
        /// </summary>
        public void EnsureDonationTriggers()
        {
            lock (_donationTriggersGate)
            {
                if (_donationTriggersRegistered) return;
                _donationTriggersRegistered = true;
            }
            try
            {
                _CPH.RegisterCustomTrigger(OSWDonations.ReceivedTriggerName, OSWDonations.ReceivedEvent, OSWDonations.TriggerCategories);
                LogInfo("[Donations] Trigger ready: Custom → OSWTools → Donations → Donation Received.");
            }
            catch (Exception ex)
            {
                LogWarn("[Donations] Couldn't add the Donation Received trigger: " + ex.Message);
            }
            TiltifyEnsureTriggers();
        }

        // ═════════════════════════════════════════════════════════════════════
        //  THE DOOR
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// The OSW Donation action. Attach every donation trigger to it:
        /// Streamlabs, Streamlabs Charity, StreamElements, Ko-fi, DonorDrive,
        /// Fourthwall, Pally.gg, TipeeeStream, and Tiltify's Donation Received.
        /// </summary>
        public bool DonationReceived()
        {
            EnsureDonationTriggers();

            // The OSW Donation action must never listen to its own output:
            // it would fire "Donation Received" again, forever.
            if (OSWDonations.IsHandoff(_CPH))
            {
                LogWarn("[Donations] The OSW Donation action ran from its own \"Donation Received\" trigger. " +
                        "Remove that trigger from this action (it belongs on the Achievement System and your alert actions). Skipped.");
                return true;
            }

            var e = OSWEvents.Read(_CPH);
            if (e.Kind != OSWEventKind.Donation)
            {
                // Tiltify's "Donation Updated" lands here on purpose (an edited
                // or refunded donation must not count again).
                // Run by hand: Streamer.bot reports the event type as "None".
                if (e.EventTypeName.Length == 0 || e.EventTypeName == "None")
                    LogWarn("[Donations] OSW Donation ran without a donation trigger. To record one by hand, use the manual donation method.");
                else
                    LogInfo("[Donations] " + Describe(e) + " isn't a new donation. Skipped.");
                return true;
            }
            return HandleDonation(e, OSWDonations.KeyFor(_CPH, e));
        }

        /// <summary>
        /// Records a donation Streamer.bot has no trigger for. Set the
        /// arguments listed at the top of this file first.
        /// </summary>
        public bool DonationManual()
        {
            // ★ 2026-12-29 LOOP GUARD (same problem as Tiltify's test): every
            // manual entry gets a new key, so the repeat guard can't stop a
            // chain. A run started by OSWTools' "Donation Received" carries
            // oswHandoff = true; recording a donation from there would start
            // the action again, and again...
            if (OSWDonations.IsHandoff(_CPH))
            {
                LogWarn("[Donations] Manual donation refused: this run was started by OSWTools' \"Donation Received\" trigger, " +
                        "so it would loop forever. Run DonationManual from an action with no donation triggers.");
                return false;
            }
            EnsureDonationTriggers();
            var e = new OSWStreamEvent
            {
                Kind = OSWEventKind.Donation,
                EventTypeName = "Manual",
                ReceivedUtc = DateTime.UtcNow,
                Service = OSWEventArgs.Str(_CPH, "service", "oswService"),
                User = OSWEventArgs.Str(_CPH, "donorName", "user", "userName", "name"),
                Amount = OSWEventArgs.Money(_CPH, "amount", "donationAmount"),
                Currency = OSWEventArgs.Str(_CPH, "currency", "currencyCode").ToUpperInvariant(),
                Message = OSWEventArgs.Str(_CPH, "message", "donationMessage"),
                AvatarUrl = OSWEventArgs.Str(_CPH, "avatarUrl", "profileImage"),
                IsAnonymous = OSWEventArgs.Bool(_CPH, "anonymous", "isAnonymous")
            };
            if (e.Service.Length == 0) e.Service = "Manual";
            if (e.Currency.Length != 3) e.Currency = "";
            if (e.IsAnonymous) e.User = "";
            e.DisplayName = e.User;
            // A manual entry is always its own donation: never "the same one twice".
            return HandleDonation(e, "manual:" + Guid.NewGuid().ToString("N"));
        }

        /// <summary>
        /// ★ 2026-12-29: logs EVERY argument the trigger sent, not just the
        /// names we expect. Call it from a script as Lib.DonationDebugArgs(args):
        /// only the script can see Streamer.bot's full argument list.
        /// </summary>
        public bool DonationDebugArgs(IDictionary<string, object> args)
        {
            DonationDebugArgs();
            if (args == null) return true;
            LogInfo("=== [Donations] Every argument (" + args.Count + ") ===");
            foreach (var kv in args.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                string v;
                try { v = kv.Value == null ? "(null)" : Convert.ToString(kv.Value, CultureInfo.InvariantCulture); }
                catch { v = "(unreadable)"; }
                if (v.Length > 200) v = v.Substring(0, 200) + "…";
                LogInfo("  " + kv.Key + " = " + v + (kv.Value == null ? "" : " (" + kv.Value.GetType().Name + ")"));
            }
            LogInfo("=== [Donations] End of arguments ===");
            return true;
        }

        /// <summary>Writes what the OSW Donation action sees to the log. Attach it next to OSW Donation while testing a new service.</summary>
        public bool DonationDebugArgs()
        {
            var e = OSWEvents.Read(_CPH);
            LogInfo("=== [Donations] Debug: " + (e.EventTypeName.Length > 0 ? e.EventTypeName : "no trigger") + " ===");
            LogInfo("  Read as: " + e.Kind + " | " + Describe(e) + " | key " + OSWDonations.KeyFor(_CPH, e));
            string[] names =
            {
                "amount", "donorAmount", "donationAmount", "tipAmount", "tipNetAmount", "charityDonationAmount",
                "userName", "displayName", "donorName", "from", "donationFrom", "tipUsername", "tipDisplayName", "fw.username", "username", "user",
                "currency", "donationCurrency", "currencyCode",
                "donationId", "tipId", "messageId", "kofiTransactionId", "transactionId",
                "message", "donationMessage", "tipMessage", "donorComment",
                "profileImage", "profileImageUrl", "donorAvatarUrl", "avatarUrl", "avatar", "tipAvatar",
                "isAnonymous", "donorIsAnonymous", "donorMessage",
                "charity.amount.value", "charity.amount.valueMinor", "charity.amount.currency", "charity.name", "userId",
                "oswEventKind", "oswService", "oswHandoff"
            };
            foreach (var n in names)
            {
                object v;
                try
                {
                    if (_CPH.TryGetArg(n, out v) && v != null)
                        LogInfo("  " + n + " = " + Convert.ToString(v, CultureInfo.InvariantCulture) + " (" + v.GetType().Name + ")");
                }
                catch { }
            }
            LogInfo("=== [Donations] Debug done. Send these lines to support to get a new service added. ===");
            return true;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  STEPS 2–4
        // ═════════════════════════════════════════════════════════════════════

        private bool HandleDonation(OSWStreamEvent e, string key)
        {
            if (e.User.Length == 0) e.IsAnonymous = true;   // no name given = anonymous
            string who = e.IsAnonymous ? OSWDonations.AnonymousName : e.User;

            if (e.Amount <= 0)
            {
                LogWarn("[Donations] " + Describe(e) + " has no amount. Skipped. (Run the debug method on this trigger to see its arguments.)");
                return true;
            }
            if (!e.IsAnonymous && IsDonorExcluded(e.User))
            {
                LogInfo("[Donations] " + who + " is on the Bot Eliminator list. Skipped.");
                return true;
            }
            if (OSWDonations.EnteredTwice(key))
            {
                LogWarn("[Donations] " + Describe(e) + " arrived twice within " + OSWDonations.EntryWindow.TotalSeconds +
                        " s. Two donation actions are on the same trigger: keep it on OSW Donation only. Counted once.");
                return true;
            }

            LogInfo("[Donations] " + Describe(e) + ".");

            // Step 3: the Donor Ticker, if it's installed.
            if (_CPH.GetGlobalVar<bool>("OSUP_" + DonorTickerModuleCode + "_Installed", true))
            {
                try { DonorTickerRecord(e); }
                catch (Exception ex) { LogWarn("[Donations] The Donor Ticker couldn't record it: " + ex.Message); }
            }

            // Step 4: tell everyone else.
            FireDonationReceived(e, key);
            return true;
        }

        private void FireDonationReceived(OSWStreamEvent e, string key)
        {
            try
            {
                _CPH.SetArgument(OSWDonations.ArgHandoff, true);
                _CPH.SetArgument(OSWDonations.ArgKind, "Donation");
                _CPH.SetArgument(OSWDonations.ArgService, e.Service ?? "");
                _CPH.SetArgument(OSWDonations.ArgDonor, e.IsAnonymous ? "" : e.User);
                _CPH.SetArgument(OSWDonations.ArgAnonymous, e.IsAnonymous);
                _CPH.SetArgument(OSWDonations.ArgAmount, OSWDonations.AmountArg(e.Amount));
                _CPH.SetArgument(OSWDonations.ArgCurrency, e.Currency ?? "");
                _CPH.SetArgument(OSWDonations.ArgAmountText, OSWDonations.Show(e.Amount, e.Currency));
                _CPH.SetArgument(OSWDonations.ArgMessage, e.Message ?? "");
                _CPH.SetArgument(OSWDonations.ArgAvatar, e.AvatarUrl ?? "");
                _CPH.SetArgument(OSWDonations.ArgKey, key ?? "");
                _CPH.SetArgument(OSWDonations.ArgSource, e.EventTypeName ?? "");
                _CPH.SetArgument(OSWDonations.ArgPlatform, e.Platform ?? "");   // ★ 2026-12-29
                _CPH.SetArgument(OSWDonations.ArgUserId, e.UserId ?? "");
                // true = every action on "Donation Received" gets a COPY of these
                // arguments, so the next donation can't overwrite them while an
                // action is still waiting in its queue.
                _CPH.TriggerCodeEvent(OSWDonations.ReceivedEvent, true);
            }
            catch (Exception ex)
            {
                LogWarn("[Donations] Couldn't fire Donation Received: " + ex.Message);
            }
        }

        /// <summary>
        /// Bot Eliminator blocks a name from everything. A donor has no
        /// streaming platform, so all three lists are checked.
        /// </summary>
        private bool IsDonorExcluded(string name)
        {
            string me = ProfileHelper.CleanHandle(name);
            if (me.Length == 0) return false;
            try
            {
                var data = new BotEliminatorManager(_CPH).Load();
                foreach (var list in new[] { data.Twitch, data.YouTube, data.Kick })
                    if (list != null && list.Any(n => ProfileHelper.CleanHandle(n) == me))
                        return true;
            }
            catch (Exception ex)
            {
                LogWarn("[Donations] Couldn't read the Bot Eliminator list: " + ex.Message);
            }
            return false;
        }

        private static string Describe(OSWStreamEvent e)
        {
            string who = e.IsAnonymous || string.IsNullOrEmpty(e.User) ? OSWDonations.AnonymousName : e.User;
            string service = string.IsNullOrEmpty(e.Service) ? e.EventTypeName : e.Service;
            return service + " donation from " + who + " (" + OSWDonations.Show(e.Amount, e.Currency) + ")";
        }
    }
}
