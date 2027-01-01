// =============================================================================
// OSWTools — Functions/Valentines/ValentineSeason.cs              ★ NEW FILE (step 4)
//
// Two jobs that look at the whole season instead of one heart:
//   1. the four leaderboards
//   2. the end-of-Valentine's cleanup, and its undo
//
// THE BOARDS
//   Karma counts, this file translates, and the leaderboard hub
//   (OSWLeaderboards) does everything else: sorting out bots, pictures, the
//   queue and the overlay. The titles, icons and units are in
//   Panels/osw-leaderboard.js, next to the other boards, so the style picker
//   can change them.
//
//   Nothing here keeps its own totals. Karma adds up the relationships each
//   time, so a board can't disagree with the love scores.
//
// THE CLEANUP
//   Gone:   relationships, names, the four boards (scores and rank arrows)
//   Stays:  config.json (messages and settings) and optouts.json, because
//           "don't send me hearts" shouldn't expire without the viewer knowing
//   One copy of the finished season is kept until the next cleanup: Undo.
// =============================================================================

using System.Collections.Generic;
using System.Linq;
using OSWTools.Functions.Karma;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Valentines
{
    internal sealed class ValentineSeason
    {
        // Board id  ->  which count fills it. To add a board: one line here, and
        // one line in BOARDS in Panels/osw-leaderboard.js.
        private static readonly Dictionary<string, KarmaCount> Boards = new Dictionary<string, KarmaCount>
        {
            { "valentines-given",     KarmaCount.Given },          // every heart sent
            { "valentines-received",  KarmaCount.Received },       // every heart received
            { "valentines-liked",     KarmaCount.GoodReceived },   // good hearts received
            { "valentines-neglected", KarmaCount.BadReceived }     // bad hearts received
        };

        private readonly IInlineInvokeProxy _cph;
        private readonly KarmaBook          _book;

        internal ValentineSeason(IInlineInvokeProxy cph, KarmaBook book)
        {
            _cph  = cph;
            _book = book;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  BOARDS
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Hands all four boards to the hub. Nothing shows by itself, but a board
        /// that's on screen right now moves along. The hub doesn't write a file
        /// when nothing changed, so calling this after every heart is fine.
        /// </summary>
        internal void PublishBoards()
        {
            foreach (var board in Boards)
                OSWLeaderboards.Publish(_cph, board.Key, Entries(board.Value));
        }

        /// <summary>How many people are on this board (0 = nothing to show).</summary>
        internal int Count(string board) { return _book.Top(Boards[board], 1).Count; }

        /// <summary>Asks the hub to show a board when it's its turn. False = the hub's Show action is missing.</summary>
        internal bool ShowBoard(string board)
        {
            return OSWLeaderboards.PublishAndShow(_cph, board, Entries(Boards[board]));
        }

        private List<LeaderboardEntry> Entries(KarmaCount count)
        {
            return _book.Top(count, OSWLeaderboards.MaxPeople)
                .Select(r => new LeaderboardEntry(r.Person.Platform, r.Person.Id, r.Person.Name, r.Value))
                .ToList();
        }

        // ═════════════════════════════════════════════════════════════════════
        //  END OF SEASON
        // ═════════════════════════════════════════════════════════════════════

        /// <summary>All hearts sent to someone this season.</summary>
        internal int TotalHearts() { return _book.Top(KarmaCount.Given, int.MaxValue).Sum(r => r.Value); }

        /// <summary>★ step 5. Everyone who gave or received a heart.</summary>
        internal int People()
        {
            return _book.Top(KarmaCount.Given, int.MaxValue).Concat(_book.Top(KarmaCount.Received, int.MaxValue))
                .Select(r => r.Person.GetKey()).Distinct().Count();
        }

        internal void Clear()
        {
            _book.Clear();                                        // keeps one copy for Undo
            foreach (string board in Boards.Keys) OSWLeaderboards.Remove(_cph, board);
        }

        /// <summary>False = there's no copy, or new hearts were already sent.</summary>
        internal bool Undo()
        {
            if (!_book.UndoClear()) return false;
            PublishBoards();                                      // the boards come back from the relationships
            return true;
        }
    }
}
