# OSWTools DLL — Developer Reference

> **Purpose of this document:** Paste this into any new conversation where you need help coding for the OSWTools DLL. It gives Claude all the context needed to write correct code without re-reading the full source.

> **Last updated:** 2026-05-21 (adds Bridge cross-tool integration, IntegrationRegistry, and UpdateRequiredForm documentation)

---

## What This Project Is

OSWTools is a C# class library (DLL) that runs inside **Streamer.bot** (SB). It provides shared utilities for a suite of streaming tools built by OSUPhoenix / StreamWorks. Streamers install the DLL into their Streamer.bot folder, and individual tools (Achievement System, GIF Display, Bot Eliminator, etc.) reference it from their inline C# scripts.

The DLL is **not** a standalone app — it has no entry point. It's loaded by Streamer.bot at runtime and accessed via `new OSWLib(CPH, "ToolName")` from SB's Execute C# Code actions.

---

## Build Environment

| Setting | Value |
|---------|-------|
| **Framework** | .NET Framework 4.8.1 |
| **C# Language Version** | 7.3 |
| **Output Type** | Class Library (DLL) |
| **Root Namespace** | `OSWTools` |
| **Assembly Name** | `OSWTools` |
| **NuGet** | Disabled — all references are local DLLs |
| **IDE** | Visual Studio / VS Code with SB extension |

### Key Constraints from the Build Target

Because this targets **.NET Framework 4.8.1** (not .NET Core / .NET 5+), the following are **NOT available**:

- `Math.Clamp()` — use `Math.Max(min, Math.Min(max, value))` instead
- `Index` / `Range` syntax (`array[^1]`, `array[1..3]`)
- Default interface implementations
- `IAsyncEnumerable<T>`
- `System.Text.Json` — use `Newtonsoft.Json` (bundled with SB)
- Nullable reference types (`string?` annotations)
- `switch` expressions (C# 8.0+)
- Pattern matching with `and`/`or`/`not` (C# 9.0+)
- Records (C# 9.0+)
- Top-level statements (C# 9.0+)

**What IS available** (C# 7.3 features):

- Value tuples: `(byte R, byte G, byte B, byte A)` and deconstruction `var (r, g, b, a) = ...`
- `out` variables inline: `if (_CPH.TryGetArg("key", out string val))`
- Pattern matching: `is`, basic `switch` patterns
- Local functions: `double Linearize(byte c) { ... }` inside methods
- `ref` returns and locals
- Expression-bodied members

---

## Referenced Assemblies

### Streamer.bot DLLs (in `dlls/` subfolder — not redistributed)

| Assembly | Purpose |
|----------|---------|
| `Streamer.bot.Plugin.Interface.dll` | Provides `IInlineInvokeProxy` (the `CPH` object), all CPH methods, model types like `TwitchUserInfoEx`, `TwitchUserInfo`, `UserVariableValue<T>` |
| `Streamer.bot.Common.dll` | Shared enums and types used by SB internally |
| `Newtonsoft.Json.dll` | JSON serialization — bundled with SB, used throughout |

### Framework References

`System`, `System.Core`, `System.Net.Http`, `System.Data`, `System.Xml`, `System.Xml.Linq`, `Microsoft.CSharp`, `System.Windows.Forms`, `System.Drawing`

---

## Project Structure

```
OSWTools/
├── OSWLib.cs                          ← Root partial class + constructor
├── OSWTools.csproj                    ← Project file (wildcard globs for subfolders)
├── dlls/                              ← SB assemblies (gitignored)
│   ├── Streamer.bot.Plugin.Interface.dll
│   ├── Streamer.bot.Common.dll
│   └── Newtonsoft.Json.dll
│
├── Core/                              ← Shared CPH wrappers (partial class OSWLib)
│   ├── Actions.cs                     ← RunAction, RunActionById, Wait
│   ├── Bridge.cs                      ← FireAchievementEvent — cross-tool event routing into SAS
│   ├── Chat.cs                        ← SendTwitchMessage, SendYouTubeMessage, SendKickMessage,
│   │                                    BroadcastMessage, SendTemplate
│   ├── Globals.cs                     ← GetGlobal, SetGlobal, UnsetGlobal
│   ├── GlobalsExtensions.cs           ← (v3.2.0) IncrementInGlobalDict, ReadFromGlobalDict
│   ├── Logging.cs                     ← LogInfo, LogWarn, LogError, LogDebug
│   ├── Notifications.cs               ← ShowToast
│   ├── UserVars.cs                    ← Platform-aware Get/Set/UnsetUserVar
│   └── UserVarsExtensions.cs          ← (v3.2.0) ResetUserVarsAcrossUsers
│
├── Extensions/                        ← Platform-specific helpers (partial class OSWLib)
│   ├── CurrencyExtensions.cs          ← (v3.2.0) ParseCurrencyArg
│   ├── DiscordExtensions.cs           ← (v3.2.0) PostDiscordWebhook + DiscordEmbedBuilder
│   ├── DonationExtensions.cs          ← GetDonorName, GetDonationAmount, service detection
│   ├── EmoteExtensions.cs             ← (v3.1.0) GetChannelEmotes, GetGlobalEmotes,
│   │                                    IsKnownEmote, IsTwitchEmoteToken, RefreshEmoteCache
│   ├── KickExtensions.cs              ← GetKickProfilePicture, GetKickUserId
│   ├── MerchExtensions.cs             ← GetMerchBuyerName, GetMerchServiceName
│   ├── ObsExtensions.cs               ← OBS WebSocket wrappers (scenes, sources, transforms,
│   │                                    Move filters)
│   ├── ObsScreenshotExtensions.cs     ← (v3.2.0) ObsCaptureSourceScreenshot
│   ├── OSWLib_Tiltify.cs              ← Tiltify OAuth + campaign polling
│   ├── OSWLib_TiltifyUI.cs            ← Tiltify settings WinForms UI
│   ├── PredictionExtensions.cs        ← TwitchCreatePrediction, TwitchResolvePrediction
│   ├── ProfilePictureExtensions.cs    ← GetProfilePicture (unified, auto-detects platform)
│   ├── TwitchExtensions.cs            ← Twitch profile, subs, bits, channel points,
│   │                                    revenue split
│   └── YouTubeExtensions.cs           ← GetYouTubeProfilePicture, GetYouTubeUserId
│
├── Data/                              ← JSON file storage system
│   ├── DataMigration.cs               ← One-time migration step framework
│   ├── FileManager.cs                 ← Internal: path construction, folder management
│   ├── OSWData.cs                     ← Public API: Save, Load, LoadOrDefault, Exists, Delete
│   └── SafeWriter.cs                  ← Internal: atomic writes with tmp/bak strategy
│
├── Theme/                             ← WinForms dark theme
│   └── OSWTheme.cs                    ← Colors, fonts, paint helpers (OSW brand palette)
│
├── Utilities/                         ← Pure helpers (no CPH dependency unless noted)
│   ├── ColorUtils.cs                  ← Hex/RGBA/OBS/HSL/HSV color conversions
│   ├── ColorUtilsExtensions.cs        ← (v3.2.0) GetRandomHexColor, GetRandomColorInt
│   ├── DpiHelper.cs                   ← Per-monitor DPI awareness for WinForms
│   ├── JsonHelper.cs                  ← Clone, SafeDeserialize, Serialize, SerializePretty
│   ├── ObsBuilder.cs                  ← Idempotent EnsureScene/Source/Filter creation
│   ├── ObsTargeting.cs                ← AimMoveFilterAtSource — calculates Move filter
│   │                                    targets from live OBS transform data
│   ├── OSWControls.cs                 ← WinForms control factory (MkBtn, MkInput, MkCombo, etc.)
│   ├── OSWLogger.cs                   ← Dual-channel logger (SB log + file log to C:\OSW\Logs\)
│   ├── OSWPyramid.cs                  ← (v3.2.0) Generic chat pyramid state machine
│   ├── ProfileHelper.cs               ← CleanHandle, StripSurrogates, DetectPlatform
│   ├── QualifierHelper.cs             ← (v3.2.0) MatchesThreshold, MatchesCurrencyThreshold,
│   │                                    MakeSafeFileName
│   ├── ReflectionHelper.cs            ← Safe property readers for SB's opaque return types
│   ├── StaThread.cs                   ← STA thread wrapper for WinForms from MTA context
│   └── UrlHelper.cs                   ← URL validation, domain allowlist checking
│
├── BotEliminator/                     ← Bot Eliminator tool (self-contained)
│   ├── BotEliminatorData.cs           ← Data model (Twitch/YouTube/Kick exclusion lists)
│   ├── BotEliminatorManager.cs        ← Business logic, platform detection, migration
│   └── BotEliminatorForm.cs           ← WinForms settings UI
│
└── Versioning/                        ← Version tracking and auto-update
    ├── IntegrationRegistry.cs         ← DeclareInstalled / IsModuleInstalled / IsIntegrationAllowed —
    │                                    the install-flag registry the bridge validates against
    ├── OSWVersion.cs                  ← Current version constant, GitHub repo coordinates
    ├── ProductManifest.cs             ← Schema for the master-list product manifest (planned)
    ├── ProductRegistry.cs             ← (Planned) Future master-sheet update sweep
    ├── ProductRegistryClient.cs       ← (Planned) Fetches/parses the master product manifest
    ├── UpdateChecker.cs               ← GitHub release check, download staging, batch swap
    ├── UpdateManager.cs               ← CheckForUpdates() one-liner on OSWLib (partial class)
    ├── UpdatePromptForm.cs            ← Themed WinForms dialog for the auto-update flow
    ├── UpdateRequiredForm.cs          ← (NEW) In-your-face dialog when a tool requires a newer DLL —
    │                                    pops on Register() incompatibility, links to GitHub releases
    └── Versioning.cs                  ← Tool registration, compatibility checking, diagnostics
```

**Files added since the last README revision:**

- **v3.1.0:** `EmoteExtensions.cs`
- **v3.2.0:** `OSWPyramid.cs`, `DiscordExtensions.cs`, `ObsScreenshotExtensions.cs`, `QualifierHelper.cs`, `CurrencyExtensions.cs`, `ColorUtilsExtensions.cs`, `UserVarsExtensions.cs`, `GlobalsExtensions.cs`
- **Late March work (now documented here):** `ObsBuilder.cs`, `ObsTargeting.cs`, `OSWLib_Tiltify.cs`, `OSWLib_TiltifyUI.cs`
- **May 2026 bridge work (this revision):** `Bridge.cs`, `IntegrationRegistry.cs`, `UpdateRequiredForm.cs`. Planned but not yet wired into production: `ProductManifest.cs`, `ProductRegistry.cs`, `ProductRegistryClient.cs`

---

## Architecture — The Partial Class Pattern

The core of the DLL is a single class: `OSWLib`. It's split across many files using C#'s `partial class` feature. Every `.cs` file in `Core/` and `Extensions/` adds methods to the same `OSWLib` class.

This pattern lets new functionality be added in self-contained files without touching existing code. All the v3.1.0 and v3.2.0 additions follow this convention — they declare `public partial class OSWLib` and add methods to the shared instance.

A few `Utilities/` files use plain `public static class` instead (e.g. `OSWPyramid`, `QualifierHelper`, `ColorUtils`) when the helper has no dependency on the live CPH proxy.

### Shared Fields (defined in `OSWLib.cs`, accessible from all partials)

```csharp
private readonly IInlineInvokeProxy _CPH;   // The live SB proxy — never null
private readonly string _ToolName;           // Prefix for all log messages
private readonly bool _DebugMode;            // Controlled by global "osw_DebugMode"
```

### How Tools Use It

```csharp
// In any Streamer.bot Execute C# Code action:
using OSWTools;

public class CPHInline
{
    public bool Execute()
    {
        var lib = new OSWLib(CPH, "Achievement System");
        var reg = lib.Register("3.2.0", minDllVersion: "1.1.0");
        lib.CheckForUpdates();    // one-liner: check GitHub, prompt if update available

        lib.LogInfo("Tool started.");
        string pic = lib.GetProfilePicture();          // auto-detects platform
        lib.SetUserVar("twitch", "someUser", "key", "value");
        lib.SendTwitchMessage("Hello chat!");

        return true;
    }
}
```

---

## Key APIs — Quick Reference

### Logging (Core/Logging.cs)

```csharp
lib.LogInfo("message");     // → [ToolName] message
lib.LogWarn("message");     // → [ToolName] message
lib.LogError("message");    // → [ToolName] message
lib.LogDebug("message");    // → only when osw_DebugMode global is true
```

Note: `LogDebug` routes through `_CPH.LogInfo()` with a `[DEBUG]` prefix (intentional — ensures visibility when debug mode is on).

### Global Variables (Core/Globals.cs + Core/GlobalsExtensions.cs)

```csharp
int val    = lib.GetGlobal("key", 5);              // persisted, with fallback
string s   = lib.GetGlobalSession<string>("key");   // session-only (resets on SB restart)
lib.SetGlobal("key", value);                        // persisted by default
lib.SetGlobal("key", value, persisted: false);      // session-only
lib.UnsetGlobal("key");
```

**Dictionary-in-global helpers (v3.2.0):** for the common pattern of a single global storing a JSON dictionary.

```csharp
// Atomic-ish increment of dict[user] += amount inside a JSON dict global.
// Returns the new value at dictKey, or 0 on failure.
int newTotal = lib.IncrementInGlobalDict("Leaderboard", "Phoenix", 50, persisted: true);

// Read the current value at a key inside a JSON dict global. Returns 0 if missing.
int current  = lib.ReadFromGlobalDict("Leaderboard", "Phoenix", persisted: true);
```

CONCURRENCY caveat: `IncrementInGlobalDict` is read-modify-write, NOT a CAS. Concurrent callers can race and lose increments. Acceptable for chat-driven leaderboards; not appropriate for billing.

### User Variables (Core/UserVars.cs + Core/UserVarsExtensions.cs)

Platform-aware routing — pass `"twitch"`, `"youtube"`, or `"kick"`:

```csharp
T val = lib.GetUserVar<T>(platform, userName, key, fallback);
lib.SetUserVar(platform, userName, key, value);
lib.UnsetUserVar(platform, userName, key);

// Bulk: get all users who have a value for a key
var all = lib.GetUsersVar<string>("twitch", "OSUP_SAS_Progress");

// Find which platform a user exists on
string plat = lib.ResolveUserPlatform("username", "someVarKey");
```

**Bulk reset (v3.2.0):** unset multiple vars across every user on a platform.

```csharp
// Returns count of (user × var) pairs processed.
// Use for "reset everyone's achievements" admin commands.
int n = lib.ResetUserVarsAcrossUsers("twitch",
    "OSUP_SAS_Progress",
    "OSUP_SAS_UserPoints",
    "OSUP_SAS_ChatCount");
```

Errors per-user are caught and logged so one bad user doesn't abort the sweep.

### Chat (Core/Chat.cs)

```csharp
lib.SendTwitchMessage("Hello!", asBot: true, fallback: true);   // Twitch
lib.SendYouTubeMessage("Hello!", asBot: false, broadcastId: null); // YouTube (broadcastId optional)
lib.SendKickMessage("Hello!", asBot: false, fallback: true);     // Kick
lib.SendMessageToPlatform("youtube", "Hello!", asBot: false);    // by platform string
lib.BroadcastMessage("Hello!", asBot: false);                    // all three, one each, no duplicates
lib.SendTemplate("Hi {user}!", "user", "Phoenix");               // token replacement (sends to Twitch)
lib.SendMessage("Hello!");                                       // backward compat — delegates to SendTwitchMessage
```

**Underlying CPH signatures:**
- Twitch:  `CPH.SendMessage(message, useBot, fallback)`
- YouTube: `CPH.SendYouTubeMessage(message, useBot, fallback, broadcastId)`
- Kick:    `CPH.SendKickMessage(message, useBot, fallback)`

All three share the same `useBot`/`fallback` pattern. `CPH.SendMessage()` is Twitch-specific despite its generic name.

### Profile Pictures (Extensions/)

```csharp
string pic = lib.GetProfilePicture();                // auto-detects platform from event args
string pic = lib.GetTwitchProfilePicture("username"); // Twitch by login
string pic = lib.GetTwitchProfilePictureById("12345"); // Twitch by ID
string pic = lib.GetYouTubeProfilePicture();         // from current YT event args
string pic = lib.GetKickProfilePicture();            // requires "Get User Info for Target" sub-action first
string pic = lib.GetProfilePictureIfMissing(platform, userName); // lazy fetch — checks stored var first
string pic = lib.GetProfilePictureFromUserVars(userName);        // cross-platform stored var lookup (no API call)
```

### Twitch Emotes (Extensions/EmoteExtensions.cs) — v3.1.0

Three-tier cache: in-memory static → `OSWData/EmoteCache/twitch.json` → live Helix fetch. Thread-safe via static lock; one shared `HttpClient` per process. The cache is shared across all OSW tools in the same SB session.

```csharp
HashSet<string> channel = lib.GetChannelEmotes();   // defensive copy — safe to mutate
HashSet<string> global  = lib.GetGlobalEmotes();
bool isEmote            = lib.IsKnownEmote("PhoenixHype");  // channel ∪ global

// Validate against IRC `emotes` tag (e.g. "12345:0-3,5-8/67890:10-15")
bool spans = lib.IsTwitchEmoteToken(token, fullMessage, ircEmotesTag);

// Force refresh from Helix (bypasses TTL). Used by the manual "Refresh Emotes" path.
lib.RefreshEmoteCache(force: true);
```

`Lib.GetChannelEmotes()` and `Lib.GetGlobalEmotes()` return defensive copies on each call. Inside loops, capture into a local variable once per message rather than calling per-iteration.

### Discord Webhooks (Extensions/DiscordExtensions.cs) — v3.2.0

```csharp
var embed = new DiscordEmbedBuilder()
    .WithTitle("Achievement Unlocked")
    .WithColor(0xCC0000)
    .WithDescription("PhoenixHype reached 100 messages!")
    .WithAuthor("PhoenixHype", profilePicUrl, "https://twitch.tv/phoenixhype")
    .AddField("Time", DateTime.UtcNow.ToString("u"), inline: false)
    .AddField("Tier", "1", inline: true)
    .WithFooter("OSUPhoenix StreamWorks", iconUrl);

// attachmentPath is optional. If supplied AND file exists, it's posted as
// "file" and the embed's image is auto-set to "attachment://<filename>".
bool ok = lib.PostDiscordWebhook(webhookUrl, embed, attachmentPath: screenshotPath);
```

Returns true on HTTP 2xx, false otherwise. All exceptions caught and logged — never throws. Uses one shared static `HttpClient` for the whole process to avoid socket exhaustion.

### OBS WebSocket (Extensions/ObsExtensions.cs)

All methods use `CPH.ObsSendRaw()` and are safe to call when OBS is disconnected:

```csharp
string scene = lib.ObsGetCurrentScene();
bool exists  = lib.ObsSceneExists("Scene Name");
lib.ObsCreateScene("Scene Name");

int itemId   = lib.ObsGetSceneItemId("Scene", "Source", recursive: true);
bool found   = lib.ObsSourceExistsInScene("Scene", "Source");

lib.ObsCreateMediaSource("Scene", "Source", @"C:\video.mp4", looping: true);
lib.ObsCreateBrowserSource("Scene", "Source", "http://localhost:1234");
lib.ObsCreateColorSource("Scene", "Background", "#1C1C1C");

var t = lib.ObsGetSceneItemTransform("Scene", itemId);  // returns ObsTransform

// Move Source Filter plugin helpers
lib.ObsCreateMoveFilter("Scene", "FilterName", "TargetSource", posX, posY, ...);
lib.ObsEnsureMoveFilter(...);   // create only if not present
lib.ObsUpdateMoveFilter("Scene", "FilterName", posX, posY, durationMs: 2000);
bool has = lib.ObsFilterExists("Source", "FilterName");
```

### OBS Screenshots (Extensions/ObsScreenshotExtensions.cs) — v3.2.0

```csharp
// Capture, wait for file readiness, optionally crop in-place. Returns true if
// the file ended up at filePath and is non-empty.
bool ok = lib.ObsCaptureSourceScreenshot(
    sourceName: "[Alert] Achievements",
    filePath:   path,
    cropTo:     new Rectangle(0, 0, 1000, 250),  // optional
    waitMs:     4000);                            // file-appearance timeout
```

### OBS Builder (Utilities/ObsBuilder.cs)

Idempotent helpers for building scenes/sources without duplicates. All are safe to call repeatedly — they check before creating.

```csharp
lib.EnsureSceneExists("MyScene");
lib.EnsureSourceExists("MyScene", "MySource", "browser_source", inputSettings, ...);
lib.EnsureFilterExists("MySource", "MyFilter", "color_filter_v2", filterSettings);
lib.EnsureMoveSourceFilterExists(...);
int sceneItemId = lib.GetSceneItemId("MyScene", "MySource");
```

### OBS Targeting (Utilities/ObsTargeting.cs)

Calculates Move-filter destinations from live OBS transform data. Handles all 9 alignment positions (top-left through bottom-right) and respects scale/rotation.

```csharp
lib.AimMoveFilterAtSource(scene, moveFilterName, targetSource, ...);
```

### Data Storage (Data/OSWData.cs)

All data lives under `{SB folder}/OSWData/{toolName}/{fileName}.json`:

```csharp
OSWData.Save("ToolName", "fileName", myObject);       // atomic write with backup
var obj = OSWData.Load<MyType>("ToolName", "fileName"); // returns null if missing
var obj = OSWData.LoadOrDefault("ToolName", "fileName", new MyType()); // never null
bool exists = OSWData.Exists("ToolName", "fileName");
OSWData.Delete("ToolName", "fileName");                // removes file + .bak
bool restored = OSWData.RestoreBackup("ToolName", "fileName"); // .bak → main
```

### Twitch-Specific (Extensions/TwitchExtensions.cs)

```csharp
int tier         = lib.GetTwitchSubTier();           // 1000, 2000, 3000
string label     = lib.GetTwitchSubTierLabel();      // "Tier 1", "Tier 2", etc.
double cost      = lib.GetTwitchSubViewerCost();     // $5.99, $9.99, $24.99
double gain      = lib.GetTwitchSubStreamerGain(TwitchRevenueSplit.Standard);
double bitsValue = lib.GetTwitchBitsValue(1000);     // $10.00

string rewardId    = lib.GetTwitchRewardId();
string rewardTitle = lib.GetTwitchRewardTitle();
int rewardCost     = lib.GetTwitchRewardCost();
string input       = lib.GetTwitchRewardInput();

TwitchUserInfoEx info = lib.GetExtendedUserInfo(userId: "123", userLogin: "phoenix");
string displayName    = lib.GetTwitchDisplayName("username");
```

### Donations & Merch (Extensions/)

Flexible arg reading that works across Streamlabs, StreamElements, Ko-fi, DonorDrive, FourthWall, TipeeeStream, Pally.gg:

```csharp
string donor    = lib.GetDonorName();           // tries 11 possible arg names
decimal amount  = lib.GetDonationAmount();       // tries 6 possible arg names
string currency = lib.GetDonationCurrency();     // defaults to "USD"
string service  = lib.GetDonationServiceName();  // "Streamlabs", "Ko-Fi", etc.

string buyer   = lib.GetMerchBuyerName();
string product = lib.GetMerchProductName();
string store   = lib.GetMerchServiceName();
```

**Currency arg parser (v3.2.0):** for cases where you know the exact arg name and want to skip the multi-name detection.

```csharp
double amount = lib.ParseCurrencyArg("donationAmount");        // strips $, commas, spaces
double amount = lib.ParseCurrencyArg("tipAmount", fallback: 0);
```

CAVEAT: Treats `5,00` (European decimal) as `500` because the comma is stripped. For locale-aware parsing, parse the raw arg yourself.

### Predictions (Extensions/PredictionExtensions.cs)

```csharp
var pred = lib.TwitchCreatePrediction("Who wins?", "Team A", "Team B", 60);
// pred.PredictionId, pred.Outcome1Id, pred.Outcome2Id

bool ok = lib.TwitchResolvePrediction(pred.PredictionId, pred.Outcome1Id);
lib.TwitchCancelPrediction(pred.PredictionId);
```

### Tiltify (Extensions/OSWLib_Tiltify.cs + OSWLib_TiltifyUI.cs)

OAuth 2.0 client-credentials flow + campaign polling for Tiltify charity campaigns. Persists state at `OSWData/Tiltify/state.json`.

```csharp
lib.TiltifySetCredentials(clientId, clientSecret);
lib.TiltifySetCampaign(campaignPublicId);
lib.TiltifyInitialize();
lib.TiltifyPoll();             // call from an SB Timer; fires custom triggers per-donation
lib.TiltifyResetPollState();   // clear the rolling dedupe list
```

The polling loop fires four custom OSW triggers (`OSUP_Tiltify_Donation`, `OSUP_Tiltify_GoalReached`, etc.) and deduplicates by maintaining a rolling list of the last 20 donation IDs.

`TiltifyShowSettings()` (in `OSWLib_TiltifyUI.cs`) opens a dark-themed WinForms config panel via `StaThread.Run()`.

### Pure Helpers (Utilities/)

**OSWPyramid (v3.2.0)** — chat pyramid state machine, no CPH dependency beyond storage:

```csharp
var result = OSWPyramid.ProcessMessage(
    cph:           CPH,
    platform:      "Twitch",
    message:       msg,
    validateToken: tok => Lib.IsKnownEmote(tok)
                       || Lib.IsTwitchEmoteToken(tok, msg, ircEmotes));

if (result.Completed)
{
    // result.Peak is the size, result.Emote is the token
}

OSWPyramid.Reset(CPH, "Twitch");   // wipe state on stream end
```

State stored as session globals: `osw_PyramidState_<Platform>`. Pass `validateToken: null` to accept any uniform-token row (useful for non-Twitch platforms that don't have an emote API to check against).

**QualifierHelper (v3.2.0)** — threshold qualifier parsing:

```csharp
// Plain numeric: ">100,<500" means value ≥ 100 AND value ≤ 500
bool match = QualifierHelper.MatchesThreshold(">100,<500", 250);  // true

// Currency: qualifier in dollars, value in cents
bool match = QualifierHelper.MatchesCurrencyThreshold(">5", 500);  // true ($5.00 ≥ $5)

// Filesystem-safe filename: replaces invalid chars with '_', returns "Unknown" for null
string safe = QualifierHelper.MakeSafeFileName("hello/world?.png"); // "hello_world_.png"
```

Note: `>` means "greater-or-equal", `<` means "less-or-equal" — matches existing user-facing semantics in SAS achievement configs.

**ColorUtils (Utilities/ColorUtils.cs + ColorUtilsExtensions.cs)** — color conversions plus random color generators:

```csharp
// Conversions (existing)
string hex = ColorUtils.RgbaToHex(255, 128, 0, 255);
var (r, g, b, a) = ColorUtils.HexToRgba("#FF8000FF");

// Random (v3.2.0)
string randomHex = ColorUtils.GetRandomHexColor();   // "0x1F8A3C" format
int    randomInt = ColorUtils.GetRandomColorInt();   // 0..0xFFFFFF
```

### Versioning & Registration (Versioning/)

```csharp
var reg = lib.Register("3.2.0", minDllVersion: "1.1.0");
if (!reg.IsCompatible) lib.LogWarn(reg.Message);

string report = OSWLib.GetDiagnosticsReport();  // all registered tools
bool known    = OSWLib.IsRegistered("Achievement System");
```

### Bridge & Cross-Tool Integration (Core/Bridge.cs + Versioning/IntegrationRegistry.cs)

**Purpose:** Lets any OSW tool fire an achievement event into the Achievement System (SAS) without coupling to SAS directly. The bridge is the spine of cross-tool integration — GIF Display awards, Watch Streak rewards, and any future tool's award flows all go through here.

**The minimum integration is two API calls.**

```csharp
// 1. Declare the tool installed (idempotent — safe to call repeatedly).
//    The bridge rejects events from senders that aren't declared.
lib.DeclareInstalled("GIFB", "1.0.0");

// 2. Fire an event. Returns false if the bridge dropped it; check the log
//    for [Bridge] Drop: ... to see why.
bool fired = lib.FireAchievementEvent(
    sourceTool: "GIFB",
    category:   "GIFs",      // SAS Category enum NAME (not index — reorder-safe)
    platform:   "Twitch",
    user:       winnerUser,
    qualifier:  "win",       // optional; SAS achievements can filter on this
    amount:     1);          // optional; defaults to 1
```

**Where the event ends up.** The bridge sets six `OSW_Bridge_*` session globals and calls `CPH.TriggerCodeEvent("OSW.ExternalAchievementEvent", useArgs: false)`. SAS has a sub-action with a **Custom Code Event** trigger matching that exact name, method-bound to `OnExternalAchievementEvent`. That handler re-validates everything (defense in depth) and dispatches into SAS's normal `ProcessEvent` flow.

**The payload contract** (canonical globals the bridge writes before dispatch — overwritten on every event, session-scoped, not persisted):

| Global key | Type | Required | Notes |
|---|---|---|---|
| `OSW_Bridge_SourceTool` | string | yes | Registered OSWIntegration code (e.g. `"GIFB"`) |
| `OSW_Bridge_Category` | string | yes | SAS Category enum **name** — pass `"GIFs"`, not `23` |
| `OSW_Bridge_Platform` | string | yes | `"Twitch"`, `"YouTube"`, `"Kick"`, or `"Any"` |
| `OSW_Bridge_User` | string | yes | Viewer who earned the event |
| `OSW_Bridge_Qualifier` | string | no | Per-category sub-filter (e.g. `"win"`, `"post"`) |
| `OSW_Bridge_Amount` | int | no | Trigger amount; 0/missing/negative → 1 |

**Why pass the category NAME, not the index.** The SAS `Category` enum follows append-only discipline — values are never reordered or inserted in the middle, but the index of any given value is still tied to its compile-time position. Passing the string name (`"GIFs"`) instead of the index (`23`) makes integrations reorder-safe across SAS versions.

**Fail-closed behavior.** Every drop path logs an `[Bridge] Drop:` line at Info level so a missing event is always traceable. Reasons the bridge will reject an event:

| Drop reason | What to fix |
|---|---|
| `empty sourceTool` | Caller passed `null`/whitespace — pass a real module code |
| `'X' is not a registered OSW integration` | Call `Lib.DeclareInstalled("X", version)` first |
| `empty category` | Pass a SAS Category enum name (e.g. `"GIFs"`) |
| `empty user` | Pass the viewer's name (post-relay-extraction if needed) |
| `TriggerCodeEvent threw: ...` | SB is in an unusual state; caller doesn't crash, but the event is lost |

**The successful-fire log line** (visible only when `osw_DebugMode = true` is set as a global):

```
[GIF Display] [DEBUG] [Bridge] Fire from 'GIFB': category=GIFs, platform=Twitch, user=osuphoenix, qualifier=win, amount=1
```

**IntegrationRegistry API** — the install-flag registry the bridge validates against:

```csharp
// One-time declaration per SB session (typically guarded by a static bool
// so it only writes the global once — see "lazy registration pattern" below).
lib.DeclareInstalled("GIFB", "1.0.0");

// Check whether a module is installed (returns true once DeclareInstalled has run).
bool ok = lib.IsModuleInstalled("GIFB");

// Check whether the calling tool's integration is allowed under SAS's rules.
// Used inside SAS to gate sub-flows (e.g. "only run CGGC handler if CGGC integration is enabled").
bool allowed = lib.IsIntegrationAllowed("CGGC");
```

The registry persists across SB sessions via two globals per module:

| Persisted global | Type | Purpose |
|---|---|---|
| `OSUP_<MODULE>_Installed` | bool | Set true by `DeclareInstalled` |
| `OSUP_<MODULE>_Version` | string | Set/updated by `DeclareInstalled` |

### Update-Required Dialog (Versioning/UpdateRequiredForm.cs) — May 2026

When `Register()` detects an incompatible DLL version, it pops a themed modal dialog in front of Streamer.bot (and OBS — it uses `TopMost = true`) telling the user which tool is complaining and linking to the GitHub releases page. This is the in-your-face counterpart to `ShowToastNotification` for the case where the user genuinely cannot continue without updating.

**Behavior:**

- Dedup is per-tool, per-SB-session (HashSet keyed by tool name).
- The dialog runs on its own STA thread — `Register()` returns immediately, the tool's `Execute()` doesn't freeze waiting for OK.
- The GitHub releases URL is built from `OSWVersion.GitHubOwner` + `OSWVersion.GitHubRepo` so it auto-corrects when those constants change.
- Major-version mismatches show an additional red `⚠ MAJOR update` banner.

**Future-proofed for the master-sheet sweep** via a static escape hatch:

```csharp
// When the planned master-sheet version sweep is wired up, set this flag at
// SB startup. The per-tool dialog will silently stand down for the rest of
// the session, leaving the consolidated "Updates Available" dialog as the
// single source of update notifications.
OSWLib.MasterUpdateCheckActive = true;
```

No edits to `Register()` are needed when that day comes — the interim per-tool dialog already knows how to step aside.

### Auto-Update System (Versioning/)

The DLL has a built-in auto-update system that checks GitHub for new releases, prompts the user with a themed dialog, downloads the update, and stages it for the next Streamer.bot restart.

**For tool scripts — one-liner at startup:**

```csharp
var lib = new OSWLib(CPH, "Achievement System");
lib.Register("3.2.0", minDllVersion: "1.1.0");
lib.CheckForUpdates();   // ← does everything, safe to call from every tool
```

**For settings forms — manual check button:**

```csharp
lib.ForceCheckForUpdates();  // bypasses the session throttle
```

**The full flow when `CheckForUpdates()` runs:**

1. **Session throttle** — static flag `_updateCheckedThisSession` ensures the GitHub check runs only once per SB session, no matter how many tools call it. Every subsequent call is an instant no-op.
2. **GitHub API check** — `UpdateChecker.CheckAsync()` hits `api.github.com/repos/OSUPhoenix/OSWTools/releases/latest`, compares the tag against `OSWVersion.Current`, and pulls the release notes.
3. **Skip check** — if the user previously clicked "Skip" for this specific version, the persisted global `osw_SkippedUpdateVersion` matches and the prompt is suppressed. They will be prompted again for the *next* release.
4. **Already-staged check** — if `OSWTools.dll.pending` already exists from a prior download, a toast says "restart SB to apply" instead of re-downloading.
5. **Update dialog** — `UpdatePromptForm` opens on an STA thread (via `StaThread.Run()`), styled with the OSW dark theme. Shows current vs latest version, release notes from GitHub, and two buttons: "Download & Install" and "Skip."
6. **Download with progress** — progress bar fills as the DLL downloads from GitHub to `OSWTools.dll.pending` next to the current DLL.
7. **Stage the swap** — `UpdateChecker.ApplyUpdate()` writes `osw_update.bat` — a batch script that waits ~3 seconds for SB to close, copies `.pending` over the live DLL, then deletes itself.
8. **User restarts SB** — the batch script runs in the background, swaps the file, and the new DLL loads on next launch.

**Why a batch script?** Windows locks loaded DLLs. While Streamer.bot is running, `OSWTools.dll` cannot be overwritten. The batch script uses `ping 127.0.0.1 -n 4` as a ~3 second delay (a classic batch sleep trick), then does the file swap after SB has released the lock.

**Key files:**

| File | Role |
|------|------|
| `UpdateManager.cs` | Partial class on `OSWLib` — provides `CheckForUpdates()` and `ForceCheckForUpdates()`. Handles session throttle, skip logic, already-staged check, and showing the form on an STA thread. |
| `UpdatePromptForm.cs` | Internal WinForms dialog — shows version info, release notes, download progress bar, and status messages. Calls `UpdateChecker.DownloadUpdateAsync()` and `UpdateChecker.ApplyUpdate()`. |
| `UpdateChecker.cs` | Static methods for the raw mechanics: `CheckAsync()` hits GitHub API, `DownloadUpdateAsync()` downloads to `.pending`, `ApplyUpdate()` writes the batch swap script. |
| `OSWVersion.cs` | Single source of truth: `Current = "1.1.0"`, `GitHubOwner`, `GitHubRepo`, and computed URLs for the API and download. |

**Persisted globals used by the update system:**

| Global Key | Purpose |
|------------|---------|
| `osw_SkippedUpdateVersion` | Stores the version string the user clicked "Skip" on — suppresses the prompt for that version only |

---

## Bridge Integrator's Guide — Adding a New OSW Tool

This is the playbook for hooking a new tool into the bridge so it can award SAS achievements. The GIF Display widget is the reference implementation — the patterns below are pulled verbatim from `full_gif_system.cs`.

### Step 1: Pick a module code

A short uppercase code that uniquely identifies your tool. SAS uses these internally and the registry's persisted globals are named after them.

| Existing code | Tool |
|---|---|
| `SAS` | Achievement System (the receiver — reserved) |
| `CGGC` | Custom Guessing Game Creator |
| `GIFB` | GIF Display / Battler |

Pick something not already in use. 4-letter codes have been the norm but it's just convention.

### Step 2: Declare the module in SAS's OSUPIntegrations rules

In `AchievementSystem.cs`, the `OSUPIntegrations` class holds a `Rules` array — one entry per registered module. SAS uses these rules to gate integration features and surface upgrade prompts. Add an entry for your tool:

```csharp
public const string GIFB = "GIFB";  // ← add the const

public static readonly Rule[] Rules = {
    // ... existing rules ...
    new Rule
    {
        ModuleCode           = GIFB,
        ModuleName           = "GIF Battle",
        MinVersion           = "1.0.0",
        MaxTestedVersion     = "1.0.0",
        AllowOlder           = false,
        AllowNewer           = true,
        RequiresSasMinVersion = SAS_VERSION,
        UpgradeMessage       = "Update GIF Battle to v1.0.0+ for achievement integration."
    },
};
```

Without a Rule entry, the bridge's `IsRegisteredOswModule` check returns false on the SAS side, and events from your tool will silently drop.

### Step 3: Add a Category to SAS's Category enum (append-only)

If your tool needs a new event category that doesn't already exist, append it to the `Category` enum in `AchievementSystem.cs`:

```csharp
public enum Category
{
    // ... existing values — NEVER reorder, NEVER insert in the middle ...
    Follow,
    Raid,
    GIFs   // ← append your new category at the end
}
```

**Why append-only matters.** Each enum value's index is serialized into stored achievement JSON. If you insert a value in the middle, every existing achievement with a higher index silently shifts to mean something different — and there's no validation that catches it. Always append at the end, even when alphabetical order would put your value elsewhere.

### Step 4: From your tool's C# action, declare installed and fire events

In the SB Execute Code action where your tool processes its event (the action that determines a win, completion, milestone, etc.):

```csharp
using OSWTools;

public class CPHInline
{
    // Module code constant — keep it in sync with the SAS-side OSUPIntegrations.GIFB.
    private const string OSUPIntegrations_GIFB = "GIFB";

    // Lazy registration flag — static so it survives between Execute() calls
    // within the same SB session. We only need to DeclareInstalled once per
    // session; doing it on every event would be a wasted CPH call.
    private static bool _gifbRegistered = false;

    public bool Execute()
    {
        var lib = new OSWLib(CPH, "GIF Display");
        var reg = lib.Register("1.0.0", minDllVersion: "1.0.0");
        if (!reg.IsCompatible) lib.LogWarn(reg.Message);

        // ... your tool's normal event logic determines a winner ...
        string winnerUser = "...";

        // Make sure GIFB is declared before firing. EnsureGifbRegistered is
        // idempotent — the first call sets the global, subsequent calls
        // return immediately via the static flag.
        EnsureGifbRegistered(lib);

        // Fire the achievement event into the bridge.
        lib.FireAchievementEvent(
            sourceTool: OSUPIntegrations_GIFB,
            category:   "GIFs",
            platform:   "Twitch",
            user:       winnerUser,
            qualifier:  "win",
            amount:     1);

        return true;
    }

    private void EnsureGifbRegistered(OSWLib lib)
    {
        if (_gifbRegistered) return;
        _gifbRegistered = true;
        lib.DeclareInstalled(OSUPIntegrations_GIFB, "1.0.0");
        lib.LogInfo("GIF Display registered with OSW bridge as '"
                  + OSUPIntegrations_GIFB + "' v1.0.0.");
    }
}
```

### Step 5: Configure the SB sub-action SAS listens on (one-time)

The bridge fires `CPH.TriggerCodeEvent("OSW.ExternalAchievementEvent", useArgs: false)`. SAS needs a sub-action with a matching trigger to catch it. On the SAS action in Streamer.bot:

1. Add a sub-action → **Code → Execute Method**
2. Method name: `OnExternalAchievementEvent`
3. On that sub-action, add a trigger → **Custom Code Event**
4. Event name: `OSW.ExternalAchievementEvent` (exact case)

**Custom Code Event vs Custom Event.** These are two different trigger types in SB. `CPH.TriggerCodeEvent` only fires triggers of type **Custom Code Event**; `CPH.TriggerEvent` only fires triggers of type **Custom Event**. They look identical in the UI but they don't interoperate. The bridge uses `TriggerCodeEvent`, so the SAS trigger must be a Custom Code Event.

### Step 6: HTML widgets — the indirect path

HTML/JavaScript widgets cannot call C# methods directly. The pattern is:

1. The widget sends a WebSocket message back to SB describing what happened (e.g., `{"event": "gif_battle_result", "winnerUsername": "phoenix"}`)
2. SB has an action with a matching WebSocket trigger
3. That action's C# code calls `lib.FireAchievementEvent(...)` as shown in Step 4

In short: the HTML widget never talks to SAS. The widget's own router action does. SAS doesn't need to know HTML exists.

### Step 7: Verifying the integration end-to-end

Set the global `osw_DebugMode = true` (Boolean, persisted) in Streamer.bot. Trigger your event once. You should see this sequence in `C:\OSW\Logs\OSW_YYYY-MM-DD.log`:

```
[INFO ] [GIF Display] GIF Display registered with OSW bridge as 'GIFB' v1.0.0.
[DEBUG] [GIF Display] [Bridge] Fire from 'GIFB': category=GIFs, platform=Twitch, user=phoenix, qualifier=win, amount=1
[INFO ] [SAS] [Award] Twitch/phoenix earned 'GIF Champion' (+50 pts) [Standard]
```

If you see lines 1 and 2 but not line 3:
- Check that the SAS sub-action (Step 5) is wired up correctly
- Check that you have an achievement configured with the right Category, Qualifier, and Platform
- Check that the user isn't on the exclusions list

If you see line 1 but not line 2: `FireAchievementEvent` is being entered but dropping the event. Look for a `[Bridge] Drop:` line that tells you why.

If you see neither: your C# code never reached the bridge call. Most common cause is the SB action containing stale code — Streamer.bot compiles inline code once per session and caches the compiled instance, so saving an edit isn't enough on its own. Click Save in SB after your edits, then either restart SB or trigger the action enough times to force a recompile.

---

### Naming

- **Global variables:** `osw_` prefix for DLL-wide settings (e.g., `osw_DebugMode`, `osw_SkippedUpdateVersion`). Tool-specific globals use `ToolName_SettingName` (e.g., `ClipPlayer_DelaySeconds`).
- **DLL-managed session globals:** `osw_<Subsystem>State_<Variant>` (e.g., `osw_PyramidState_Twitch`).
- **User variables:** Tool-specific prefix (e.g., `OSUP_SAS_Progress`). Profile pics stored as `targetUserPic`.
- **OSWData file names:** Lowercase, no extension needed (`.json` is appended automatically). e.g., `OSWData.Save("BotEliminator", "exclusions", data)`.
- **Log prefix:** All log messages are auto-prefixed with `[ToolName]` by the `Prefix()` helper.

### Error Handling

Every CPH call is wrapped in try/catch. Methods return sensible defaults on failure (empty string, 0, false, null) and log warnings/errors rather than throwing. This prevents one tool's failure from crashing another.

### Platform Strings

- User-facing / data storage: `"Twitch"`, `"YouTube"`, `"Kick"` (title case)
- Internal routing in `NormalisePlatform`: always lowercased — `"twitch"`, `"youtube"`, `"kick"`
- Unknown platforms default to Twitch

### WinForms Threading

Streamer.bot runs on MTA threads. WinForms requires STA. Always wrap window creation:

```csharp
StaThread.Run(() =>
{
    DpiHelper.EnsureDpiAware();
    Application.EnableVisualStyles();
    using (var form = new MyForm())
    {
        form.StartPosition = FormStartPosition.CenterScreen;
        if (form.ShowDialog() == DialogResult.OK)
            Save(form.Result);
    }
});
```

**Critical:** `CPH` is NOT thread-safe and must never be called inside `StaThread.Run()`. File I/O (`OSWData`, `JsonConvert`) is fine inside — only `CPH.*` must stay out. Capture data before entering the STA thread, write data after exiting.

### GDI Resources

Always wrap `Pen`, `SolidBrush`, `LinearGradientBrush`, `Font` (when created locally) in `using` blocks, especially in Paint event handlers which fire repeatedly.

### HttpClient Pattern

Use one static `HttpClient` per subsystem (Discord, Emotes, Tiltify each have their own). Spinning up a new client per call leaks sockets. Examples in the codebase:

```csharp
private static readonly HttpClient _emoteHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
private static readonly HttpClient _discordHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
```

---

## Streamer.bot CPH Reference (Verified Methods)

These CPH methods are used in the DLL and confirmed against the SB docs at `docs.streamer.bot`:

**Logging:** `LogInfo`, `LogWarn`, `LogError`, `LogDebug`, `LogVerbose`
**Actions:** `RunAction(name, runImmediately)`, `RunActionById(id, runImmediately)`, `Wait(ms)`
**Chat:** `SendMessage(msg, useBot, fallback)` ← Twitch-specific despite name; DLL wraps as `SendTwitchMessage`. `SendYouTubeMessage(msg, useBot, fallback, broadcastId)`, `SendKickMessage(msg, useBot, fallback)`
**Globals:** `GetGlobalVar<T>(key, persisted)`, `SetGlobalVar(key, value, persisted)`, `UnsetGlobalVar(key, persisted)`
**User Vars:** `Get/Set/Unset` + `Twitch/YouTube/Kick` + `UserVar/UserVarById` (12 combinations)
**Bulk:** `GetTwitchUsersVar<T>`, `GetYouTubeUsersVar<T>`, `GetKickUsersVar<T>`
**Args:** `TryGetArg<T>(name, out value)`, `GetSource()`
**Twitch:** `TwitchGetBroadcaster()`, `TwitchGetExtendedUserInfoByLogin/ById()`, `TwitchPredictionCreate/Resolve/Cancel()`, `TwitchClientId`, `TwitchOAuthToken` (properties for Helix auth)
**OBS:** `ObsGetCurrentScene()`, `ObsSendRaw(requestType, json, connection)`, `ObsSetGdiText`, `ObsSetBrowserSource`, `ObsSetSourceVisibility`
**Notifications:** `ShowToastNotification(title, message)`

### Important SB Method Signatures

```csharp
// All three chat methods share the useBot/fallback pattern:
//   Twitch:  CPH.SendMessage(message, useBot, fallback)
//   YouTube: CPH.SendYouTubeMessage(message, useBot, fallback, broadcastId)
//   Kick:    CPH.SendKickMessage(message, useBot, fallback)
// CPH.SendMessage is TWITCH-SPECIFIC despite its generic name.
// The DLL wraps it as SendTwitchMessage; SendMessage kept for backward compat.
void SendMessage(string message, bool useBot = true, bool fallback = true)

// OBS raw returns a JSON string
string ObsSendRaw(string requestType, string data, int obsConnection)

// TryGetArg is the safe way to read event args (never use args[] directly)
bool TryGetArg<T>(string name, out T value)

// Global vars: second param is persisted (true) or session-only (false)
T GetGlobalVar<T>(string key, bool persisted)
void SetGlobalVar<T>(string key, T value, bool persisted)
```

---

## Known Quirks & Things to Watch For

1. **`CPH.SendMessage()` is Twitch-only** despite its generic name. The DLL wraps it as `SendTwitchMessage` for clarity. The old `SendMessage` method is kept for backward compatibility but delegates to `SendTwitchMessage`. `BroadcastMessage` calls each platform's explicit method (`SendTwitchMessage` + `SendYouTubeMessage` + `SendKickMessage`) so there are no duplicate sends.

2. **Kick profile pictures** require a prerequisite sub-action: `Kick → User → Get User Info for Target` must run before `GetKickProfilePicture()` will work. YouTube profile pics come from event args directly, and Twitch uses API calls.

3. **`ReflectionHelper`** exists because SB returns many objects (clips, predictions, user info) as opaque types whose properties can only be accessed via reflection. The helper wraps this safely.

4. **OSWLogger vs OSWLib.LogX:** Two separate logging systems. `OSWLib.LogInfo/Warn/Error/Debug` are instance methods that prefix with `[ToolName]` and route through CPH. `OSWLogger` is a static dual-channel logger that writes to both SB's log AND a file at `C:\OSW\Logs\`. They serve different purposes — use `OSWLib.Log*` for tool-level logging, `OSWLogger` for system-wide diagnostics.

5. **Static initialization** runs once per SB session (guarded by `_staticInitialized` + double-check locking). It ensures the `OSWData` root folder exists.

6. **The `dynamic` keyword** is used in `TwitchCreatePrediction` to iterate outcome IDs from SB's opaque return type. This requires the `Microsoft.CSharp` assembly reference (already in the project).

7. **The auto-update system** uses three layers of throttling: a static session flag (once per SB session), a persisted skip global (per-version), and an already-staged file check. `CheckForUpdates()` never blocks a tool from running — all errors are caught and logged as warnings. The update dialog runs on an STA thread via `StaThread.Run()` and the download uses `Progress<int>` to marshal progress updates back to the UI thread. The batch swap script (`osw_update.bat`) deletes itself after running.

8. **Defensive copies on emote sets** (v3.1.0). `Lib.GetChannelEmotes()` and `Lib.GetGlobalEmotes()` return new HashSet instances on every call so callers can't mutate the shared cache. In tight loops, capture the result into a local variable once per chat message.

9. **`IncrementInGlobalDict` is NOT atomic** (v3.2.0). It's read-modify-write — concurrent callers can race. Acceptable for chat-driven counters; not for anything safety-relevant.

10. **`MatchesThreshold` operator semantics** (v3.2.0). `>` means "greater-or-equal", `<` means "less-or-equal" — matches existing user-facing semantics in SAS achievement configs. NOT strict inequality.

11. **`OSWPyramid` storage migration note** (v3.2.0). State now lives at `osw_PyramidState_<Platform>` instead of legacy tool-specific keys like `OSUP_SAS_Pyramid_<Platform>`. In-progress pyramids on upgrade are lost — that's fine, pyramids are ephemeral.

12. **Tiltify polling deduplication.** `OSWLib_Tiltify.cs` keeps a rolling list of the last 20 donation IDs to avoid double-firing on overlapping polls. If you change the polling interval drastically, consider whether 20 is still sufficient.

13. **`TriggerCodeEvent` vs `TriggerEvent` are not interchangeable** (May 2026 bridge work). Streamer.bot has two parallel custom-event systems that look identical in the UI: `CPH.TriggerCodeEvent(name)` fires only triggers of type **Custom Code Event**, while `CPH.TriggerEvent(name)` fires only triggers of type **Custom Event**. Picking the wrong one creates a silent dead-letter: no error, no log, the event just goes nowhere. `Bridge.cs` uses `TriggerCodeEvent`, so the SAS listener must be a **Custom Code Event** trigger. If you ever see globals correctly written but no downstream action queued, this mismatch is the first thing to check.

14. **SB inline code is compiled once per session and cached.** When you edit an Execute Code action and click Save, SB stores your edit — but the running compiled instance doesn't update until the action is re-triggered enough times for SB to recompile, or until SB restarts. During the GIF bridge debugging we lost half a day to a stale compiled instance running code that didn't have the bridge call. If you've edited code and behavior hasn't changed, restart SB before assuming the bug is elsewhere. A `lib.LogWarn("TRACER: reached line X")` planted at the suspect spot is the fastest way to prove you're running the version you think you are.

15. **The SB globals viewer only shows variables that have been written at least once.** `osw_DebugMode` won't appear in the variables list until some code calls `SetGlobalVar("osw_DebugMode", ...)`. To enable debug logging, create the variable in the SB UI (Global Variables → Add → Boolean, name `osw_DebugMode`, value true, persisted). The DLL reads it via the partial class constructor and falls back to false if missing.

16. **`Category` enum append-only discipline.** SAS's `Category` enum in `AchievementSystem.cs` is the source of truth for achievement category indices in stored JSON. Inserting a value in the middle silently shifts every subsequent value's index, which means existing achievements suddenly mean something different. Always append at the end, even when alphabetical order would put your value elsewhere. There's no validation that catches this — the comment block above the enum in code is the only warning.

17. **Bridge events are session-scoped, not persisted.** The `OSW_Bridge_*` globals are set with `persisted: false` and are overwritten on every event. Don't read them from outside the bridge → SAS round-trip — they're transient and shared. The integration registry globals (`OSUP_<MODULE>_Installed`, `OSUP_<MODULE>_Version`) ARE persisted because they represent durable install state.

---

## Current Version

`OSWVersion.Current = "1.1.0"`
GitHub: `OSUPhoenix/OSWTools`

> **⚠ VERSION RECONCILIATION NEEDED:** This README states `Current = "1.1.0"`, but `OSWVersion.cs` in the latest project snapshot reads `"1.0.0"`, and recent logs from your test runs showed the actual built DLL reporting `v1.0.2`. The bridge work (Bridge.cs, IntegrationRegistry.cs, UpdateRequiredForm.cs) hasn't been claimed by a version yet. Before the next public release, decide which constant value is correct, update `OSWVersion.cs` accordingly, and update the version history table below. This is the kind of drift the planned master-sheet version checker (Path 1) will help eliminate.

**Version history:**

| DLL Version | Release | What landed |
|---|---|---|
| 1.0.0 | initial | Core, Extensions, Data, Theme, Utilities, BotEliminator, Versioning |
| 1.1.0 | (per this README) | + EmoteExtensions, OSWPyramid, DiscordExtensions, ObsScreenshotExtensions, QualifierHelper, CurrencyExtensions, ColorUtilsExtensions, UserVarsExtensions, GlobalsExtensions, OSWLib_Tiltify, OSWLib_TiltifyUI, ObsBuilder, ObsTargeting |
| _TBD_ | (May 2026 bridge work, pending version reconciliation) | + Bridge.cs, IntegrationRegistry.cs, UpdateRequiredForm.cs. Planned but not yet wired into production: ProductManifest.cs, ProductRegistry.cs, ProductRegistryClient.cs |

**Tool compatibility:**

| Tool | Min DLL Version | Notes |
|---|---|---|
| Achievement System v3.0.0 | 1.0.0 | Legacy — uses pre-migration patterns |
| Achievement System v3.1.0 | 1.1.0 | Requires EmoteExtensions; consolidated Personal + Beta builds, adds WatchStreak Category, GIFs Category for bridge integration |
| Achievement System v3.2.0 | 1.1.0 | Requires all v3.2 helpers |
| GIF Display / Battler v1.0.0 | TBD (Bridge.cs version) | First reference implementation of bridge integration |
