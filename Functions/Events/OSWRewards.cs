// =============================================================================
// OSWTools — Functions/Events/OSWRewards.cs                       ★ NEW FILE
//
// Finishes a Twitch channel point redemption: accept it when things worked,
// give the points back when they didn't.
//
// The idea comes from GIF Battler's FinishRedemption. It lives here so any
// tool can use it. GIF Battler still has its own copy: it works, so there was
// no reason to touch it. It can switch to this one whenever you're in there.
//
// WHEN A REFUND IS POSSIBLE (Twitch's rules, not ours)
//   - The reward was created in Streamer.bot (an app may only manage its own).
//   - "Skip redemption requests queue" is OFF (a skipped one is already final).
//   Kick rewards can't be refunded from Streamer.bot's C#.
// =============================================================================

using System;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Events
{
    public enum OSWRewardResult
    {
        NotAReward = 0,    // a command, a hotkey, a Kick reward... nothing to finish
        Accepted   = 1,
        Refunded   = 2,
        Failed     = 3     // Twitch said no (reason in the log)
    }

    public static class OSWRewards
    {
        /// <summary>Call once, at the end. Safe in every action: without a Twitch redemption it does nothing.</summary>
        /// <param name="worked">True = keep the points. False = give them back.</param>
        /// <param name="refund">The streamer's setting. False = keep the points even if it didn't work.</param>
        public static OSWRewardResult Finish(IInlineInvokeProxy cph, bool worked, bool refund, Action<string> warn)
        {
            string rewardId     = OSWEventArgs.Str(cph, "rewardId");
            string redemptionId = OSWEventArgs.Str(cph, "redemptionId");
            if (rewardId.Length == 0 || redemptionId.Length == 0) return OSWRewardResult.NotAReward;

            try
            {
                if (worked || !refund)
                    return cph.TwitchRedemptionFulfill(rewardId, redemptionId) ? OSWRewardResult.Accepted : OSWRewardResult.Failed;

                if (cph.TwitchRedemptionCancel(rewardId, redemptionId)) return OSWRewardResult.Refunded;
                if (warn != null) warn("The points couldn't be refunded. The reward must be created in Streamer.bot, with \"Skip redemption requests queue\" off.");
            }
            catch (Exception ex) { if (warn != null) warn("Finishing the reward failed: " + ex.Message); }
            return OSWRewardResult.Failed;
        }
    }
}
