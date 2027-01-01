# OSW Watch Streak

**Folder:** `Functions/watchstreak/` in OSWTools.dll · **Data:** `<Streamer.bot>\OSWData\WatchStreak\` · **Version:** 1.0.0

A watch streak for Twitch, YouTube and Kick. A viewer's streak goes up by one for every stream they attend in a row, and starts over when they miss a stream. Days don't matter, only streams, so streamers who don't stream daily never break anyone's streak by taking a day off.

This replaces the original Twitch-only "Main Code" and "Leaderboard" actions, which depended on Twitch's built-in watch streak.

---

## Files

| File | What it does |
|---|---|
| `WatchStreakModels.cs` | Data shapes: viewers, per-platform stream counters, settings, default messages. Read this first; it's the map. |
| `WatchStreakStore.cs` | Loads/saves the JSON through the existing `OSWData` → `SafeWriter`. Owns the lock that makes parallel actions safe. |
| `WatchStreak.cs` | The engine: stream online/offline, counting attendance, the reset rule, leaderboards, achievements, custom triggers. |
| `WatchStreakMessages.cs` | Everything said in chat: streak updates, `!streak`, the leaderboard, the redeem. |
| `WatchStreakSettingsForm.cs` | The settings window (General / Announcements / Messages tabs). |

### Existing DLL code this reuses

`OSWData` (JSON storage), `SendMessageToPlatform` and `ApplyTemplate` (chat), `GetFlexibleArg` (reading args), `FireAchievementEvent` (the Achievement Bridge), `DeclareInstalled` (integration registry), `BotEliminatorManager` (bot exclusions), `StaThread`, `DpiHelper`, `OSWTheme`, `OSWControls` (settings window), and the `Log*` methods. Nothing existing in the DLL was modified.

---

## How it works

### 1. Streams are counted per platform

```
Twitch Stream Online      → twitch  stream #41 → #42
YouTube Broadcast Started → youtube stream #16 → #17
Kick Stream Online        → kick    stream #8  → #9
```

Twitch only counts Twitch streams, YouTube only YouTube, Kick only Kick. If you stream on Twitch alone one day, YouTube viewers' streaks are untouched.

If a stream drops and comes back within **Restart grace** minutes (default 30), it's the same stream, so a crash never breaks or doubles anyone's streak.

### 2. Attending = chatting (or sharing a Twitch watch streak)

The first time a viewer chats during a stream, they're counted. Every message after that in the same stream is skipped with a quick in-memory check (no disk write).

```
LastStream == this stream       → already counted, nothing happens
LastStream == previous stream   → streak + 1
never counted before            → streak = 1
anything else (missed one)      → streak = 1, old streak remembered for the message
```

**Twitch watch-streak shares** also count. If Twitch's own number is higher than ours (for example on day one, when everyone starts at 1), we take Twitch's number, so your regulars keep the streak they already earned. Turn this off in settings if you'd rather everyone start fresh.

### 3. Missed streams are noticed lazily

Nothing resets everyone at the start of a stream. A viewer's broken streak is discovered the next time they show up. For leaderboards, a streak only counts as alive if the viewer attended the current or previous stream, so people who stopped coming drop off the board on their own.

### 4. Announcements

| Announce mode | When the streak message is posted |
|---|---|
| Off | Never. Streaks still count, and `!streak` still answers. |
| Automatic (default) | The first time the viewer counts each stream. Same as the original action. |
| Command | When the viewer types `!streak`. |
| Channel point | When the viewer redeems your streak reward. Redeeming also counts them as attending. |

Messages go back to the viewer's **own** platform. Every message is editable in the settings window, pre-filled with defaults based on the original action's wording. Tokens: `{user} {streak} {best} {previous} {total} {leader} {leaderStreak} {platform}` (leaderboard also has `{count} {rank}`).

### 5. Achievements

Each counted stream fires the existing bridge:

```
FireAchievementEvent("WSTREAK", "WatchStreak", "YouTube", "Ann", qualifier: "top" or "", amount: 12)
```

The Achievement System (v3.4.0, provided alongside) evaluates your existing WatchStreak achievements (`>=10`, `<20`, `top`, blank) on the viewer's platform.

### 6. Custom triggers and globals

Triggers menu → **Custom → OSWTools → Watch Streak**: `Streak Counted`, `Streak Reset`, `New Streak Leader`. Args: `oswStreak.platform`, `.user`, `.userId`, `.streak`, `.best`, `.previous`, `.total`, `.outcome`, `.tookLead`.

Globals: `OSUP_WatchStreak_Leader_<Twitch|YouTube|Kick>` and `OSUP_WatchStreak_LeaderValue_<Platform>`. For Twitch it also keeps writing `topStreak` and `OSUP_SAS_WatchStreak_Leader/_LeaderValue`, so existing overlays keep working.

---

## Setup

### Step 0: add the files to the DLL

Copy this folder into your local repo as `Functions/watchstreak/`. `OSWTools.csproj` already includes `Functions\**\*.cs`, and `Functions/` is git-ignored, so nothing here gets pushed. Build the DLL as usual.

### Step 1: the action

1. Create an action **OSW Watch Streak**, add an **Execute C# Code** sub-action, and paste `OSW_Watch_Streak_Action.cs`.
2. References: `OSWTools.dll` and `Newtonsoft.Json.dll`. Turn on **Precompile on Application Start**. Compile.

### Step 2: point the triggers at it

For each row, make a small action with the trigger, and an **Execute C# Method** sub-action that calls *OSW Watch Streak* → the method. (This is the same method-bound pattern the Achievement System uses.)

| Trigger | Method |
|---|---|
| Twitch → Channel → Stream Online / Stream Offline | `TwitchOnline` / `TwitchOffline` |
| YouTube → Broadcast → Broadcast Started / Broadcast Ended | `YouTubeOnline` / `YouTubeOffline` |
| Kick → Channel → Stream Online / Stream Offline | `KickOnline` / `KickOffline` |
| Twitch Chat Message, YouTube Message, Kick Chat Message | `OnChat` |
| Twitch → Chat → Watch Streak | `OnTwitchShare` |
| Command `!streak` (Twitch, YouTube, Kick sources on) | `OnStreakCommand` |
| Command `!streakleaders` (all three sources on) | `OnLeaderboardCommand` |
| Your streak reward redeem (only if using Channel point mode) | `OnRedeem` |

### Step 3: settings

Run the **OSW Watch Streak** action by hand (Test Trigger) to open the settings window.

### Step 4: Achievement System

Replace your Achievement System code with **Achievement System v3.4.0.cs**, then remove the Twitch **Watch Streak** trigger from the Achievement System's OnEvent action (the DLL handles it now). Search the file for `◆` to see every change.

---

## Troubleshooting

- **Nobody is being counted.** Streamer.bot probably started after you went live, so it never saw Stream Online. Run the `MarkLive` method with an argument `platform` = `twitch`, `youtube` or `kick`. The log line `[WatchStreak] ... isn't marked live` (debug level) confirms this.
- **A bot gets a streak.** Add it to the Bot Eliminator list; the Watch Streak uses the same list as the Achievement System.
- **I edited streaks.json by hand.** Restart Streamer.bot so the cached copy is re-read.
