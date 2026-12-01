// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Functions/SubTree/SubTreeEvents.cs           Sub Tree v1.0.3
//
//  Turns ONE Streamer.bot sub event into the list of people it was
//  about. A gift sub, for example, is about two people: the gifter and
//  the recipient.
//
//  WHICH EVENT FIRED?
//    Streamer.bot puts the event type in the "__source" arg (an EventType
//    value such as TwitchGiftSub). One "Sub Tree - Record" action can
//    therefore carry every trigger, and this class works out the rest.
//
//  THE 12 EVENTS  (arg names from docs.streamer.bot)
//    Twitch   TwitchSub, TwitchReSub          → user
//             TwitchGiftSub                    → user (gifter) + recipientUser/UserName/Id
//             TwitchGiftBomb                   → user (gifter) + gift.recipientUser#/UserName#/Id#
//                                                (the ONLY source of bomb recipients: Streamer.bot
//                                                 runs no actions for a bomb's individual gift subs)
//    Kick     KickSubscription, KickResubscription → user
//             KickGiftSubscription             → user (gifter) + recipient.userName/userLogin/userId/profilePicture
//             KickMassGiftSubscription         → user (gifter) + recipient.#.* (count)
//    YouTube  YouTubeNewSponsor, YouTubeMemberMileStone → user (+ userProfileUrl)
//             YouTubeMembershipGift            → user (gifter, + userProfileUrl), count
//             YouTubeGiftMembershipReceived    → user (recipient) + gifterUser/UserName/UserId/ProfileUrl
//
//  AVATARS
//    Twitch:  your DLL's GetProfilePictureFor (stored, else Twitch API).
//    YouTube: every event carries the picture; it's also saved to the
//             user's stored var so other OSW tools can use it.
//    Kick:    gift recipients carry a picture. For everyone else, the
//             "Get User Info for Target" sub-action (in the Kick action)
//             supplies targetUserProfileImageUrl; otherwise the stored var.
//    Anything not found stays "" and the overlay draws initials instead.
// ═══════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.SubTree
{
    internal sealed class SubTreeEvents
    {
        private const int MaxIndexed = 200;   // safety cap for gift bomb / mass gift loops

        private readonly IInlineInvokeProxy _cph;
        private readonly OSWLib _lib;

        internal SubTreeEvents(IInlineInvokeProxy cph, OSWLib lib)
        {
            _cph = cph;
            _lib = lib;
        }

        /// <summary>The event type name, e.g. "TwitchGiftSub". "" if unknown.</summary>
        internal string EventName()
        {
            // Manual override, handy for testing from a button.
            string forced = Str("subTreeEvent");
            if (forced.Length > 0) return forced;
            return Str("__source");
        }

        /// <summary>
        /// Everyone the current event was about. Empty list = not a sub event
        /// (or an anonymous gift with no recipient info).
        /// </summary>
        internal List<SubTreeCandidate> Read(string eventName)
        {
            var list = new List<SubTreeCandidate>();

            switch (eventName)
            {
                // ── Twitch ──────────────────────────────────────────────
                case "TwitchSub":   AddUser(list, "twitch", SubTreeKind.NewSub); break;
                case "TwitchReSub": AddUser(list, "twitch", SubTreeKind.Resub);  break;

                case "TwitchGiftSub":
                    // Part of a gift bomb? Then the TwitchGiftBomb event already
                    // counted the gifter (with the full number of gifts), so only
                    // the recipient is added here. Otherwise a 10-sub bomb would
                    // count the gifter 20 times.
                    if (!IsAnonymous() && !Bool("fromGiftBomb"))
                        AddUser(list, "twitch", SubTreeKind.Gifter, 1);
                    AddTwitch(list, Str("recipientId"), Str("recipientUserName"), Str("recipientUser"),
                              SubTreeKind.GiftRecipient);
                    break;

                case "TwitchGiftBomb":
                {
                    // CHANGED (1.0.3): Streamer.bot does NOT run actions for the
                    // individual gift subs inside a bomb (confirmed in a live log:
                    // 7-gift bomb, zero Gift Sub actions ran). So this event is the
                    // ONLY place bomb recipients come from. Read every
                    // gift.recipientUserName0, 1, 2... until one is missing, instead
                    // of trusting the "gifts" count (if that arg were ever missing,
                    // the old loop read just the first recipient).
                    int found = 0;
                    var recipients = new List<SubTreeCandidate>();
                    for (int i = 0; i < MaxIndexed; i++)
                    {
                        string login = Str("gift.recipientUserName" + i);
                        string id    = Str("gift.recipientId" + i);
                        if (login.Length == 0 && id.Length == 0) break;
                        AddTwitch(recipients, id, login, Str("gift.recipientUser" + i), SubTreeKind.GiftRecipient);
                        found++;
                    }

                    // Gifter first (so they're spotlit first), credited with the full count.
                    int gifts = Math.Max(Int("gifts"), found);
                    if (!IsAnonymous()) AddUser(list, "twitch", SubTreeKind.Gifter, gifts);
                    list.AddRange(recipients);
                    break;
                }

                // ── Kick ────────────────────────────────────────────────
                case "KickSubscription":   AddUser(list, "kick", SubTreeKind.NewSub); break;
                case "KickResubscription": AddUser(list, "kick", SubTreeKind.Resub);  break;

                case "KickGiftSubscription":
                    AddUser(list, "kick", SubTreeKind.Gifter, 1);
                    AddKickRecipient(list, "recipient.");
                    break;

                case "KickMassGiftSubscription":
                {
                    int count = Int("count");
                    AddUser(list, "kick", SubTreeKind.Gifter, count);
                    for (int i = 0; i < MaxIndexed; i++)
                    {
                        if (!AddKickRecipient(list, "recipient." + i + ".")) break;
                    }
                    break;
                }

                // ── YouTube ─────────────────────────────────────────────
                case "YouTubeNewSponsor":      AddUser(list, "youtube", SubTreeKind.NewSub); break;
                case "YouTubeMemberMileStone": AddUser(list, "youtube", SubTreeKind.Resub);  break;

                case "YouTubeMembershipGift":
                    AddUser(list, "youtube", SubTreeKind.Gifter, Int("count"));
                    break;

                case "YouTubeGiftMembershipReceived":
                    AddUser(list, "youtube", SubTreeKind.GiftRecipient);
                    AddYouTube(list, Str("gifterUserId"), Str("gifterUserName"), Str("gifterUser"),
                               Str("gifterProfileUrl"), SubTreeKind.Gifter, 1);
                    break;
            }

            return list;
        }

        // ═════════════════════════════════════════════════════════════
        //  PER-PLATFORM BUILDERS
        // ═════════════════════════════════════════════════════════════

        /// <summary>The event's own user (the subscriber, resubber or gifter).</summary>
        private void AddUser(List<SubTreeCandidate> list, string platform, SubTreeKind kind, int gifts = 0)
        {
            string id    = Str("userId");
            string login = Str("userName");
            string name  = Str("user");

            switch (platform)
            {
                case "twitch":  AddTwitch(list, id, login, name, kind, gifts); break;
                case "youtube": AddYouTube(list, id, login, name, Str("userProfileUrl"), kind, gifts); break;
                case "kick":    AddKick(list, id, login, name, KickTargetPicture(id, login), kind, gifts); break;
            }
        }

        private void AddTwitch(List<SubTreeCandidate> list, string id, string login, string name,
                               SubTreeKind kind, int gifts = 0)
        {
            if (id.Length == 0 && login.Length == 0) return;
            string pic = _lib.GetProfilePictureFor("twitch", NullIfEmpty(id), NullIfEmpty(login));
            list.Add(Make("twitch", id, login, name, pic, kind, gifts));
        }

        private void AddYouTube(List<SubTreeCandidate> list, string id, string login, string name,
                                string pic, SubTreeKind kind, int gifts = 0)
        {
            if (id.Length == 0 && login.Length == 0 && name.Length == 0) return;

            pic = CleanUrl(pic);
            if (pic.Length > 0 && id.Length > 0)
                _lib.SetUserVarById("youtube", id, OSWLib.ProfilePictureVar, pic);   // share with other OSW tools
            else if (pic.Length == 0)
                pic = _lib.GetProfilePictureFor("youtube", NullIfEmpty(id), NullIfEmpty(login.Length > 0 ? login : name));

            list.Add(Make("youtube", id, login.Length > 0 ? login : name, name, pic, kind, gifts));
        }

        private void AddKick(List<SubTreeCandidate> list, string id, string login, string name,
                             string pic, SubTreeKind kind, int gifts = 0)
        {
            if (id.Length == 0 && login.Length == 0) return;

            pic = CleanUrl(pic);
            if (pic.Length > 0)
            {
                if (id.Length > 0) _lib.SetUserVarById("kick", id, OSWLib.ProfilePictureVar, pic);
            }
            else
            {
                pic = _lib.GetProfilePictureFor("kick", NullIfEmpty(id), NullIfEmpty(login), false);
            }

            list.Add(Make("kick", id, login, name, pic, kind, gifts));
        }

        /// <summary>One Kick gift recipient. prefix = "recipient." or "recipient.3.". False = not present.</summary>
        private bool AddKickRecipient(List<SubTreeCandidate> list, string prefix)
        {
            string id    = Str(prefix + "userId");
            string login = Str(prefix + "userLogin");
            string name  = Str(prefix + "userName");
            if (id.Length == 0 && login.Length == 0 && name.Length == 0) return false;

            AddKick(list, id, login.Length > 0 ? login : name, name,
                    Str(prefix + "profilePicture"), SubTreeKind.GiftRecipient);
            return true;
        }

        /// <summary>
        /// The picture from "Kick → Get User Info for Target", but only if that
        /// lookup was about THIS user (so a stale target never gives someone
        /// else's face).
        /// </summary>
        private string KickTargetPicture(string id, string login)
        {
            string targetId    = Str("targetUserId");
            string targetLogin = Str("targetUserName").ToLowerInvariant();
            bool sameUser = (id.Length > 0 && targetId == id)
                         || (login.Length > 0 && targetLogin == login.ToLowerInvariant());
            if (!sameUser) return "";

            string pic = Str("targetUserProfileImageUrl");
            return pic.Length > 0 ? pic : Str("targetUserProfileImageUrlEscaped");
        }

        private static SubTreeCandidate Make(string platform, string id, string login, string name,
                                             string pic, SubTreeKind kind, int gifts)
        {
            return new SubTreeCandidate
            {
                Platform = platform,
                UserId   = id,
                Login    = login,
                Name     = name.Length > 0 ? name : login,
                Avatar   = pic ?? "",
                Kind     = kind,
                Gifts    = gifts
            };
        }

        // ═════════════════════════════════════════════════════════════
        //  ARG HELPERS  (never throw; missing args read as ""/0/false)
        // ═════════════════════════════════════════════════════════════

        private bool IsAnonymous()
        {
            if (Bool("anonymous")) return true;
            // Twitch's stand-in account for anonymous gifts
            return Str("userName").Equals("ananonymousgifter", StringComparison.OrdinalIgnoreCase);
        }

        private string Str(string name)
        {
            try
            {
                object o;
                if (_cph.TryGetArg(name, out o) && o != null)
                    return o.ToString().Trim();   // enums (like __source) become their name
            }
            catch { }
            return "";
        }

        private int Int(string name)
        {
            int v;
            return int.TryParse(Str(name), out v) ? v : 0;
        }

        private bool Bool(string name)
        {
            bool v;
            return bool.TryParse(Str(name), out v) && v;
        }

        private static string NullIfEmpty(string s)
        {
            return string.IsNullOrWhiteSpace(s) ? null : s;
        }

        private static string CleanUrl(string url)
        {
            url = (url ?? "").Trim();
            return url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? url : "";
        }
    }
}
