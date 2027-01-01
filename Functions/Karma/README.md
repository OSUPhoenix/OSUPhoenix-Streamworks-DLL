# OSW Karma

**Folder:** `Functions/Karma/` in OSWTools.dll · **Data:** `<Streamer.bot>\OSWData\Karma\` · **Version:** 1.0.0

A reusable engine that remembers how people feel about each other. It knows nothing about hearts: Valentines is only its first user.

## Files

| File | What it does |
|---|---|
| `KarmaModels.cs` | The shapes of the data: people, bonds, levels, rules. Read this first. |
| `KarmaBook.cs` | The part your features call. |
| `KarmaStore.cs` | Loading and saving, one change at a time. Features never call it directly. |

**Reused from the DLL:** `OSWData` (files and backups), `OSWEvents.NormalizePlatform`, `ProfileHelper.CleanHandle`, `OSWLeaderboards.BoardId` (safe file names), `OSWApiResult<T>` (results). No existing file was changed.

## Setup

Copy this folder to `Functions\Karma` in the project and build. `OSWTools.csproj` already includes `Functions\**\*.cs`.

## Using it

```csharp
var rules = new KarmaRules
{
    GoodPoints = 10, BadPoints = -10,
    Levels = new List<KarmaLevel>
    {
        new KarmaLevel(-100, "Outlaw"), new KarmaLevel(-9, "Stranger"), new KarmaLevel(50, "Hero")
    }
};
var book = KarmaBook.Open("My Feature", rules, lib.LogWarn);

var from = KarmaPerson.Viewer("twitch", userId, userName);
var to   = KarmaPerson.Thing("faction", "Raiders");        // or another Viewer

var result = book.Record(from, to, KarmaDeed.Bad);
if (!result.Success) { lib.LogWarn(result.Error); return true; }   // not saved: show nothing
```

| Call | Answers |
|---|---|
| `Record(from, to, deed)` | Did it save, and what was the feeling before and after? |
| `Feeling(of, toward)` | How does one person feel about another? |
| `Top(count, howMany)` | Who gave or received the most, good, bad or all? |
| `Remember(person)` | Learns a name and ID without any karma |
| `FindByName(platform, name)` | Everyone with that name (YouTube names aren't unique) |
| `Clear()` / `UndoClear()` | End the season / bring it back |

## Three ideas worth remembering

1. **A feeling has a direction.** `Feeling(sam, alex)` and `Feeling(alex, sam)` are two different records.
2. **Read-change-save must be one step.** Two hearts at the same moment would otherwise both start from the old file, and the second save would erase the first. `KarmaStore.Change` makes the second one wait.
3. **Save first, show second.** Check `result.Success` before the overlay plays, so the screen never shows something that wasn't kept.

## Files on disk

| File | What it is |
|---|---|
| `book_<name>.json` | The current season |
| `book_<name>.json.bak` | The save before that, restored on its own after a crash |
| `lastseason_<name>.json` | The last cleared season, replaced at the next `Clear()` |
| `book_<name>.json.damaged` | Only there if a file couldn't be read |
