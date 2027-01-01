// =============================================================================
// OSWTools — Functions/Achievements/Settings/AchievementSettingsForm.Hints.cs
//
// Category hints: the help text shown beside the editor for each Category.
// =============================================================================

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OSWTools.BotEliminator;
using OSWTools.Functions.StreamSession;
using OSWTools.Theme;
using OSWTools.Utilities;

namespace OSWTools.Functions.Achievements
{
    internal partial class AchievementSettingsForm
    {
        // =========================================================================
        // Category hints — dynamic help shown beside the editor when the user
        // picks a Category. Brings back the contextual guidance the pre-DLL v2
        // form had so new users don't need to cross-reference the docs.
        //
        // FieldLabel : what the "Qualifier / Filter" row is renamed to for this
        //              category (e.g. "Emote Name(s)" for Emotes, "Amount Filter"
        //              for Bits)
        // QualifierHelp : one-line explanation shown under the qualifier field
        //                 (small italic, dim color)
        // ThresholdHelp : one-line explanation of what Threshold means for this
        //                 category (it varies a lot: "every N messages" vs
        //                 "be raided by N+ viewers" vs "awards once per hit")
        // UsesMatchMode : whether the MatchMode combo is meaningful here.
        //                 When false, the combo is disabled and greyed so users
        //                 aren't misled into thinking it does something.
        // HasQualifier  : whether the Qualifier field applies at all. When false,
        //                 the label shows "—" and a help message explains why
        //                 the field is empty/ignored.
        // =========================================================================
        private struct CategoryHint
        {
            public string FieldLabel;
            public string QualifierHelp;
            public string ThresholdHelp;
            public bool UsesMatchMode;
            public bool HasQualifier;
        }

        private static readonly Dictionary<Category, CategoryHint> _categoryHints = new Dictionary<Category, CategoryHint>
        {
            {
                Category.ChatCount,
                new CategoryHint
                {
                    FieldLabel = "—",
                    QualifierHelp = "No qualifier needed — any chat message counts.",
                    ThresholdHelp = "Awards once every N messages from the same viewer.",
                    UsesMatchMode = false,
                    HasQualifier = false
                }
            },
            {
                Category.SpecificPhrase,
                new CategoryHint
                {
                    FieldLabel = "Phrase to Detect",
                    QualifierHelp = "Phrase to listen for in chat. Use Match Mode = Contains for substring matching, or Exact to require the message equals the phrase.",
                    ThresholdHelp = "Awards once per phrase occurrence (set Repeatable for multiple).",
                    UsesMatchMode = true,
                    HasQualifier = true
                }
            },
            {
                Category.Emotes,
                new CategoryHint
                {
                    FieldLabel = "Emote Name(s)",
                    QualifierHelp = "Comma-separated emote names (e.g. PogChamp, KEKW) — use 'streamer'/'global' to match all. Match Mode = ContainsAny means any listed emote triggers; ContainsAll requires every listed emote in one message.",
                    ThresholdHelp = "Awards every N matching emote uses.",
                    UsesMatchMode = true,
                    HasQualifier = true
                }
            },
            {
                Category.CommandUsed,
                new CategoryHint
                {
                    FieldLabel = "Command Name",
                    QualifierHelp = "Match exactly what's in the Name field of your Streamer.bot command (usually 'lurk' without the !; some setups use '!lurk'). Leave blank for any command.",
                    ThresholdHelp = "Awards every N matching command uses.",
                    UsesMatchMode = true,
                    HasQualifier = true
                }
            },
            {
                Category.ChannelPointsUsed,
                new CategoryHint
                {
                    FieldLabel = "Reward Name",
                    QualifierHelp = "Exact name of the channel point reward. Leave blank for any redemption.",
                    ThresholdHelp = "Awards every N matching redemptions.",
                    UsesMatchMode = true,
                    HasQualifier = true
                }
            },
            {
                Category.Subscriptions,
                new CategoryHint
                {
                    FieldLabel = "Sub Type",
                    QualifierHelp = "e.g. 'sub', 'resub', 'gift', 'giftbomb'. Add ',tier2' for tier filter, ',count5' for bomb size.",
                    ThresholdHelp = "Awards every N matching sub events.",
                    UsesMatchMode = false,
                    HasQualifier = true
                }
            },
            {
                Category.Bits,
                new CategoryHint
                {
                    FieldLabel = "Amount Filter (bits)",
                    QualifierHelp = "'>N' = N or more, '<N' = N or less (e.g. '>100,<500' = 100–500 bits). Leave blank for any cheer.",   // ★ 2026-12-21: the limits are included (was "'>99,<501' = 100–500")
                    ThresholdHelp = "Awards every N matching cheers.",
                    UsesMatchMode = false,
                    HasQualifier = true
                }
            },
            {
                Category.Donations,
                new CategoryHint
                {
                    FieldLabel = "Amount Filter (your currency)", // ★ v3.5.0
                    QualifierHelp = "'>N' = N or more, '<N' = N or less (e.g. '>5' = 5 or more). Leave blank for any donation.",   // ★ 2026-12-21
                    ThresholdHelp = "Awards every N matching donations.",
                    UsesMatchMode = false,
                    HasQualifier = true
                }
            },
            {
                Category.SuperChat,
                new CategoryHint
                {
                    FieldLabel = "Amount Filter (your currency)", // ★ v3.5.0
                    QualifierHelp = "'>N' = N or more, '<N' = N or less. Leave blank for any Super Chat.",   // ★ 2026-12-21
                    ThresholdHelp = "Awards every N matching Super Chats.",
                    UsesMatchMode = false,
                    HasQualifier = true
                }
            },
            {
                Category.SuperStickers,
                new CategoryHint
                {
                    FieldLabel = "Amount Filter (your currency)", // ★ v3.5.0
                    QualifierHelp = "'>N' = N or more, '<N' = N or less. Leave blank for any Super Sticker.",   // ★ 2026-12-21
                    ThresholdHelp = "Awards every N matching Super Stickers.",
                    UsesMatchMode = false,
                    HasQualifier = true
                }
            },
            {
                Category.MerchPurchase,
                new CategoryHint
                {
                    FieldLabel = "Product Name",
                    QualifierHelp = "Exact product name, or leave blank for any purchase.",
                    ThresholdHelp = "Awards every N matching purchases.",
                    UsesMatchMode = true,
                    HasQualifier = true
                }
            },
            {
                Category.GameWins,
                new CategoryHint
                {
                    FieldLabel = "Game Name",
                    QualifierHelp = "Must match the gameName global you set before firing the OnGameWin action.",
                    ThresholdHelp = "Awards every N matching game wins.",
                    UsesMatchMode = true,
                    HasQualifier = true
                }
            },
            {
                Category.CustomEvent,
                new CategoryHint
                {
                    FieldLabel = "Event Qualifier",
                    QualifierHelp = "Must match the OSUP_CustomEvent_Qualifier global set by your action.",
                    ThresholdHelp = "Awards every N matching custom events.",
                    UsesMatchMode = true,
                    HasQualifier = true
                }
            },
            {
                Category.CustomGuessingGameCreator,
                new CategoryHint
                {
                    FieldLabel = "Game Info",
                    QualifierHelp = "Matches the CGGC_GameIdentifier global from the Guessing Game Creator add-on.",
                    ThresholdHelp = "Awards every N matching game wins.",
                    UsesMatchMode = true,
                    HasQualifier = true
                }
            },
            {
                Category.PositionInChat,
                new CategoryHint
                {
                    FieldLabel = "Position Number",
                    QualifierHelp = "1 = first chatter of the stream, 2 = second, etc.",
                    ThresholdHelp = "Usually set to 1 — the position number goes in Qualifier.",
                    UsesMatchMode = false,
                    HasQualifier = true
                }
            },
            {
                Category.WatchStreak,
                new CategoryHint
                {
                    FieldLabel = "Streak Match",
                    // ★ Phase 3: a bare number now means "exactly" (DLL change of 2026-12-15)
                    QualifierHelp = "'3' = exactly 3, '>=10' = 10 or more, '<20', '>20, <60' (comma = AND), 'top' = took the lead.",
                    ThresholdHelp = "Fires every Nth qualifying stream when IsIncremental=true, or once total when false. Use 1 for most cases.",
                    UsesMatchMode = false,
                    HasQualifier = true
                }
            },
            {
                Category.HypeTrain,
                new CategoryHint
                {
                    FieldLabel = "Level",
                    QualifierHelp = "e.g. 'Level2' = level 2 and above. Leave blank for any level-up event.",
                    ThresholdHelp = "Awards every N qualifying hype train events.",
                    UsesMatchMode = false,
                    HasQualifier = true
                }
            },
            {
                Category.PyramidSuccess,
                new CategoryHint
                {
                    FieldLabel = "Pyramid Size",
                    QualifierHelp = "A number like 3 or 5. Leave blank for any completed pyramid.",
                    ThresholdHelp = "Awards every N completed pyramids.",
                    UsesMatchMode = false,
                    HasQualifier = true
                }
            },
            {
                Category.ChannelMembership,
                new CategoryHint
                {
                    FieldLabel = "Tier",
                    QualifierHelp = "e.g. 'membership,tier1'. Leave blank for any new member.",
                    ThresholdHelp = "Awards every N new-member events.",
                    UsesMatchMode = false,
                    HasQualifier = true
                }
            },
            {
                Category.GiftMembership,
                new CategoryHint
                {
                    FieldLabel = "Gift Type",
                    QualifierHelp = "e.g. 'gift' for single, 'bomb,count5' for a bomb of 5+.",
                    ThresholdHelp = "Awards every N matching gift events.",
                    UsesMatchMode = false,
                    HasQualifier = true
                }
            },
            {
                Category.MemberMilestone,
                new CategoryHint
                {
                    FieldLabel = "Tier / Month",
                    QualifierHelp = "e.g. 'membership,tier1'. Leave blank for any milestone.",
                    ThresholdHelp = "Awards every N milestone events.",
                    UsesMatchMode = false,
                    HasQualifier = true
                }
            },
            {
                Category.Follow,
                new CategoryHint
                {
                    FieldLabel = "—",
                    QualifierHelp = "No qualifier needed — every follow fires this achievement.",
                    ThresholdHelp = "Usually 1 for a one-time 'welcome' reward.",
                    UsesMatchMode = false,
                    HasQualifier = false
                }
            },
            {
                Category.Raid,
                new CategoryHint
                {
                    FieldLabel = "—",
                    QualifierHelp = "No qualifier needed — Threshold is the minimum raider count.",
                    ThresholdHelp = "Minimum viewers in the raid for this to trigger (e.g. 25 = raids of 25+).",
                    UsesMatchMode = false,
                    HasQualifier = false
                }
            },
        };
    }
}
