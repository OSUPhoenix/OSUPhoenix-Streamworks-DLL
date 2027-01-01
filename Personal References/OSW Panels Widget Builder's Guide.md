# OSW Panels: Widget Builder's Guide

Dec 7, 2026 · updated Dec 16, 2026 (Achievements overlay, live events) · @OSUPhoenix

## How it fits together

Every Streamworks widget gets its look from one shared system. The panel library draws it, the style picker edits it, and OSWTools.dll stores it and delivers it. A widget's own code only decides **what** to show and **when**. It never hard-codes how the panel looks.

| Part | Job | Lives in |
| --- | --- | --- |
| Panel library (`osw-panels.css` / `.js`) | Draws panels: shape, skin, texture, effect, colors, fonts, alert celebrations | Built into the DLL, unpacked to `OSWData/osw-panels/` |
| Components (`osw-achievement.css` / `.js`, more later) | Bigger pieces built on the library, each with its own designs | Same as the library |
| Style picker (`osw-style-picker.html`) | Edits looks: the shared theme, each widget's changes, each widget's own tab | Same; opened by the OSW Panels action |
| `OSWPanels.cs` and the **OSW Panels** action | Unpacks the library, saves and reads looks, lists widgets, answers the shop catalog | The DLL, plus one imported action |
| Widget overlay (HTML) | Shows the data, applies its look, answers the picker. References: `InfoPanel_Overlay.html`, `osw-achievement-overlay.html` | Anywhere the user puts it (an OBS Local file) |
| Widget's Streamer.bot import | Behavior: triggers, data, timing, its settings window | Streamer.bot, with settings in `OSWData/<folder>/settings.json` |

**The one rule:** behavior lives in the widget's Streamer.bot settings window, and the look lives in the style picker. A settings window has no color or shape controls, just an **Edit Panel Look** button that opens the picker on that widget.

*Diagram: Looks flow from the picker through the DLL to every overlay (how the parts connect · 5 parts)*

The picker previews straight into the overlay, saves through the OSW Panels action, and the action writes the files the overlay loads and tells it the look changed.

## Files and where they live

Everything a user never touches goes inside the DLL. When Streamer.bot starts, the DLL copies it out to `OSWData/osw-panels/`, and overlays load it from there.

**In the DLL project** (`Panels/` folder, each file's Build Action **Embedded Resource**):

| File | What it is |
| --- | --- |
| `osw-panels.css`, `osw-panels.js` | The panel library |
| `osw-achievement.css`, `osw-achievement.js` | The Achievements component and its designs |
| `osw-style-picker.html` | The style picker |

Any file dropped into `Panels/` is copied out automatically, with no code change. The library version is a fingerprint of **all** of them, so changing any one file in a DLL update re-copies them and makes overlays reload their copies.

**On the user's PC:**

```
<Streamer.bot folder>/OSWData/
├─ osw-panels/          copied from the DLL at start (only when the version changes)
│  ├─ osw-panels.css / .js, osw-achievement.css / .js, osw-style-picker.html
│  ├─ version.txt       the fingerprint
│  ├─ widgets.json      where each overlay lives (written when overlays register)
│  └─ picker-config.js  written each time the picker is opened from Streamer.bot
├─ _theme/look.json     the shared theme (the picker's All widgets tab)
├─ INFO/                one folder per widget
│  ├─ settings.json     behavior (Streamer.bot settings window). Private.
│  ├─ look.json         its look (the picker): already combined with the theme
│  └─ snapshot.json     last data, so a reloaded overlay isn't blank
├─ SAS/                 the Achievement System's folder; the Achievements
│  └─ look.json         overlay's look lives here too (WidgetFolders)
└─ <WIDGET>/ …
```

**What a widget ships:** its Streamer.bot import (actions and C#) and its overlay HTML. The overlay never carries a copy of the library. It loads the one in OSWData, so every widget is always on the same version.

## Building a new widget

A new widget is done when it passes all twelve steps below. Steps 1 and 2 are the Streamer.bot side, steps 3 to 10 the overlay, steps 11 and 12 the release. The Info Panel is the reference: copy from it rather than starting fresh.

**Streamer.bot side**

1. **Pick a widget id and a folder.** The id is what the overlay registers with and what the picker tab and the sheet use, e.g. `DonorTicker`. Letters, digits and `_` only, up to 40. Add one line to `WidgetFolders` at the top of `OSWPanels.cs` if its folder isn't the id itself: `{ "DonorTicker", "DONOR" },`. Existing entries: `InfoPanel` → `INFO`, `Achievements` → `SAS`.
2. **Keep the settings window to behavior only.** No colors, shapes or fonts. Add one large **Edit Panel Look** button just above the footer that calls `OSWPanels.OpenPicker(CPH, "DonorTicker")`. Its C# calls `lib.DeclareInstalled("<Product Code>", "<version>")` once on start, so the picker knows it's installed.

**The overlay**

3. **Load the library from OSWData.** Copy the `OSWLib` loader block and `oswAsk()` from the top of the Info Panel's script as they are. Only the on-screen note and the `widget` in `oswReport` mention the widget's name. The overlay must be an OBS **Local file** source. **Built on a component** (like Achievements)? Load the component's `.css` and `.js` right after the library, in the same loader, and count the overlay as ready only when both are there. The Achievements overlay shows exactly how: its changes to the copied loader are marked `★ ACHIEVEMENTS`.
4. **Use the library's panel markup.** It's a `.osw-panel` with `data-osw-manual`, holding `.osw-panel__content` > `.osw-icon` + `.osw-stack` (`.osw-sub`, `.osw-title`). Don't style the panel yourself: anything the picker can change must come from the look.
5. **On connect:** run `register` (skip this inside the picker's frame, when `window.top !== window`). Then run `getFile` for its data and `getLook` together, and wait up to 3 seconds for both.
6. **Apply the look with `OSWPanels.update(panel, style)`.** It only re-applies what changed, so effects don't restart on every data update. Apply again on every `OSW_Style` broadcast for its own id.
7. **No saved look?** Fall back to the old settings through an adapter (`OSWPanels.fromDonorTicker(settings)`), so existing setups look the same until the first save.
8. **Alerts** (if it has any): map each event to a kind and platform, take its style from `OSWPanels.resolveAlert(look.alerts, kind, platform)`, recolor, show the headline, and call `OSWPanels.playAlert(panel, style)`. Live events reach the overlay as a broadcast from the widget's C# (section "Live events").
9. **Answer the picker** (section "Talking to the picker"): preview, preview-end, get-look, get-alerts, test-alert, and report `library-ready`.
10. **Fit text** with `OSWPanels.fitText(el, { max, min, block })`. Re-fit on the panel's `osw:safearea` event and when fonts finish loading.

**Release**

11. **Settings of its own?** Answer `osw-get-options` (section "A widget's own tab") and the picker grows a tab for them.
12. **Add it to the product registry sheet:** **Panel Widget** = its id, plus a **Tagline**. Do this only once the overlay works with the picker. From then on, users who don't have it see it in the picker's shop cards.

## The look

A look is one JSON object, and every key in it is either a **library key** (it can follow the shared theme) or an **own key** (it belongs to that widget only). What an overlay receives is always the finished, combined look.

```
what the overlay gets = { ...theme, ...this widget's changes, ...this widget's own settings }
```

| Kind | Keys | Where it's edited | Follows the theme? |
| --- | --- | --- | --- |
| Design (library) | `preset`, `shape`, `skin`, `texture`, `texturePalette`, `textureColors`, `effect`, `effectOptions`, `motion`, `iconShape`, `iconPosition` | Presets, Shape, Skin, Texture, Effect, Icon tabs | Yes |
| Tokens (library) | `accent`, `accent2`, `alert`, `fill`, `frameColor`, `text`, `textDim`, `font`, `fontIsGoogle`, `fontScale`, `weight`, `textShadow`, `glow`, sizes such as `chamfer`, `radius`, `scoop`, `frameWidth` | Theme, Shape and Skin tabs | Yes |
| Own | `alerts` | Alerts tab | No: each widget has different kinds |
| Own | `design`, `coin`, `layout`, `labelColor` (Achievements) | The widget's own tab | No |

The exact library list is `OSWPanels.STYLE_KEYS`. Anything not in it is treated as an own key automatically, so a widget can add settings without touching the library.

**How saving works:**

- The theme is saved as a pretend widget, `_theme`, in `OSWData/_theme/look.json`.
- Each widget's `look.json` holds its **combined** look, plus `_overrides`: the library keys changed on its own tab. Overlays ignore `_overrides`; it exists only so the picker can rebuild "theme + changes". **Overlays never read the theme file.**
- When the theme changes, Save rewrites every widget that follows it, all in one call.
- In a widget's changes, `null` means "library default here, not the theme's value".
- `style: null`, or no file at all, means no saved look: the widget uses its Streamer.bot settings (step 7 above).

```json
{ "schema": 1, "widget": "Achievements",
  "style": { "shape": "pill", "skin": "neon", "accent": "#e01b24", "coin": { "placement": "left" }, "_overrides": ["shape"] },
  "savedAt": "2026-12-07T14:02:11Z" }
```

In this example the widget follows the theme everywhere except `shape`, and `coin` is its own setting.

## Talking to the picker

The picker shows each widget's **real overlay** in a frame (and every overlay in a tile on All widgets). It talks to it with browser messages, `postMessage`, never through Streamer.bot. Every overlay answers the same set:

| Picker sends | Overlay does | Overlay replies |
| --- | --- | --- |
| `{ type: 'osw-style-preview', style }` | Shows that look without saving it (always the combined look) | nothing |
| `{ type: 'osw-style-preview-end' }` | Goes back to its saved look or its Streamer.bot settings | nothing |
| `{ type: 'osw-get-look' }` | Reports what it shows when nothing is previewed | `{ type: 'osw-look', widget, style, from: 'saved' \| 'settings' \| 'none' }` |
| `{ type: 'osw-get-alerts' }` | Lists its alert kinds | `{ type: 'osw-alerts', widget, kinds: [{ id, label, platforms, example }], defaults? }` |
| `{ type: 'osw-test-alert', kind, platform }` | Plays one sample alert with the look being previewed | nothing |
| `{ type: 'osw-get-options' }` | Describes its own settings, if it has any | `{ type: 'osw-options', widget, tab, designKey, designs, defaults }` |

The overlay also posts `{ type: 'osw-overlay-status', stage: 'library-ready' }` to its parent once the library runs. The picker waits for it, then sends the look.

Notes:

- **`osw-alerts` `defaults`** is the widget's own built-in alert table, if it has one (Achievements: purple Hype Train, gold Multiplier). The Alerts tab starts from it instead of the library's generic defaults.
- **`osw-get-look`** is how "Keep its look" keeps exactly what's on stream for a widget that has never been saved.
- A widget without alerts replies with an empty `kinds` list. A widget without settings of its own replies with no `designs`. Either way, the picker hides that tab.
- `overlays/demo-overlay.js` in the demo zip handles all six messages in about 40 lines. It's the quickest starting point for a new overlay.

## Live events: how Streamer.bot tells an overlay something happened

The look travels one way (picker → DLL → overlay). Live data travels another: the widget's own C# **broadcasts** a small JSON message over Streamer.bot's WebSocket, and every connected overlay receives it as a `General.Custom` event. Each overlay checks the `event` name (and `widget`) and ignores everything else.

```csharp
// C# (in the DLL): one message, sent to every connected overlay
var o = new JObject { ["event"] = "OSW_Achievement", ["widget"] = "Achievements",
                      ["type"] = "hype-train", ["title"] = name, ["user"] = user, ["avatar"] = url };
cph.WebsocketBroadcastJson(o.ToString(Formatting.None));
```

```js
// overlay
client.on('General.Custom', (payload) => {
  const inner = payload && payload.data;
  if (inner && inner.event === 'OSW_Achievement' && inner.widget === CONFIG.widgetId) playAchievement(inner);
});
```

There are two shapes, and a widget picks the one that fits its data:

| Shape | Use it when | Example |
| --- | --- | --- |
| **Snapshot**: the whole current state, every time | The overlay always shows something (latest donors, a goal bar). A reloaded overlay must come back with the same picture. | Info Panel: `OSUP_InfoPanel` carries the full snapshot, also saved as `snapshot.json` (step 5 reads it with `getFile`). An alert rides inside it as `Popup` with a `Nonce`, so a repeated snapshot never replays it. |
| **Event**: one thing that just happened | The overlay is empty between events (alerts). Missing one while the overlay was closed doesn't matter. | Achievements: `OSW_Achievement`, one message per award. No file, no nonce. |

Rules:

- **Name the event `OSW_<Widget>` (or `OSW_<Thing>`) and always send `widget`.** Every overlay sees every broadcast.
- **Send data, not looks.** Colors, headlines, durations and celebrations come from the overlay's look (Alerts tab). The C# never sends them.
- **The overlay queues alerts.** Ten awards in one second play one after another (`OSWAchievement.enqueue`), never on top of each other.
- **Only send when that output is switched on.** The Achievement System sends `OSW_Achievement` only when its visual mode is **Streamworks Style Picker**; the OBS Premade and Custom modes don't.
- **Web addresses only** for pictures (`avatar` starts with `http`); the overlay ignores anything else, since it comes from chat.

The full list of broadcasts is in "Quick reference".

## Reference overlays

Two overlays cover the patterns a new widget needs. Copy from the one closest to it.

| | Info Panel (`InfoPanel_Overlay.html`) | Achievements (`osw-achievement-overlay.html`) |
| --- | --- | --- |
| On screen | Always: a rotating panel, with alert pop-ups | Only during an alert |
| Drawn by | The library's `.osw-panel` markup | The Achievements component (`<div class="osw-ach">`); the design builds its parts |
| Data | Snapshot (`OSUP_InfoPanel` + `snapshot.json`) | Event (`OSW_Achievement`) |
| No saved look | The Streamer.bot settings, through an adapter (`fromInfoPanelSnapshot`) | The component's defaults (`OSWAchievement.defaults()`); `osw-get-look` answers with those, `from: 'settings'` |
| In the picker | Shows its live data | Holds a sample alert open (`hold: 'manual'`) so there's something to style; replays it when a `replay: true` setting changes (350 ms after the last change) |
| Own tab | none | Achievement tab, straight from `OSWAchievement.describe()` |
| OBS source | 560 × 88 panel, placed by CSS variables | 1920 × 1080, alert bottom-centre (`CONFIG.position`, `--ach-bottom`), scaled down on narrow sources |

**A widget with a panel and alerts** (the Donor Ticker) starts from the Info Panel: same markup, snapshot and adapter (`OSWPanels.fromDonorTicker` already exists). If its alerts need a queue, take `playAchievement()` and the queue idea from the Achievements overlay.

## A widget's own tab

A widget with settings no other widget has describes them, and the picker draws the form. The picker never needs changing for a new widget or a new setting. Achievements uses this for its Achievement tab.

```js
// in the overlay, on { type: 'osw-get-options' }
reply({ type: 'osw-options', widget: 'Achievements',
  tab: 'Achievement',            // the tab's name in the picker
  designKey: 'design',           // the key the design cards set
  designs: [{ id: 'coin-stretch', label: 'Coin Pop & Stretch', blurb: '…',
              sections: [{ title: 'The coin', hint: '…', fields: [ … ] }] }],
  defaults: { design: 'coin-stretch', coin: { … }, layout: { … } } });
```

A widget with only settings and no real choice of design sends a single design. The picker then shows one card and its sections.

**Field types:**

| Type | Shows as | Extra properties |
| --- | --- | --- |
| `segment` | A row of buttons | `options: [{ v, l }]` |
| `range` | A slider with its value | `min`, `max`, `step`, `unit`: `px`, `s`, `×` or `%` (0.4 shows as 40%) |
| `select` | A dropdown | `options: [{ v, l }]` |
| `toggle` | A checkbox | none |
| `image` | A picture picked from the PC, with Use default | `empty`: what shows with no picture |
| `color` | A color, or an automatic value | `auto: { v: 'accent', l: 'Follow the type color' }` |

Every field has `key` and `label`. `replay: true` marks settings only the entrance shows, such as bounce.

**Rules the picker follows:**

- **`key` is a path** into the look: `coin.arcs.count`. When nothing is saved, the field shows the value from `defaults`.
- **Writing copies the whole top-level object first.** So `look.coin` is always complete, never half an object.
- **Own settings never follow the theme** and get no theme badges. They are saved in the widget's `look.json`, like alerts.
- **Pictures** are shrunk to 384 px, saved as WebP **inside the look** (usually 5 to 40 KB), and `null` means the default art. A browser can't reveal a picked file's path, and OBS couldn't open it anyway.
- **The overlay replays its entrance itself** when a replay setting changes. Wait about 350 ms first, so dragging a slider replays once, not twenty times.

## Achievement designs

An achievement **design** is one animation style: its parts and how they move. `look.design` picks it, and the first one is **`coin-stretch`, "Coin Pop & Stretch"**: the coin bounces in, the bar stretches out of it, and the coin flips to the viewer's picture. A new design goes in its own file, loaded after `osw-achievement.js`, and appears in the picker as another card with no other changes.

```js
OSWAchievement.registerDesign('slide-banner', {
  label: 'Slide Banner',
  blurb: 'The banner slides in from the edge and the picture drops onto it.',
  markup: '<div class="osw-ach__bar" data-osw-manual data-osw-safe="off"></div>' +
          '<div class="osw-ach__text osw-ach__main"><div class="osw-ach__label"></div>' +
          '<div class="osw-ach__title"></div><div class="osw-ach__user"></div></div> …',
  key: 'slide',                  // its own settings live in look.slide
  defaults: { from: 'left', speed: 1 },
  sections: [ /* picker fields, as in "A widget's own tab" */ ],
  look(root, look, api) { /* after the shared look is applied */ },
  async play(root, event, api) { /* one alert, start to finish */ }
});
```

**What every design shares:**

- **The library panel** `.osw-ach__bar`. The theme's shape, skin, texture, colors and fonts apply to it automatically.
- **The text lines** `.osw-ach__label`, `.osw-ach__title`, `.osw-ach__user`, and the fill-the-space text layout (`api.layoutText`).
- **The alert table:** the four types (Standard, Multiplier, Hype Train, Exclusive), each with its color, headline and celebration (confetti, coins, gems…). `api.styleFor(look, event)` and `api.colorFor(look, event)` give a design the current type's style.
- **The queue, test alerts and the picker's Alerts tab.**

**What `api` gives `play()`:** `parts`, `run` (`run(el, keyframes, options)` plays one Web Animations step and resolves when it ends), `wait(ms)`, `alive()` (false once a newer alert or `stop()` took over: check it after every `await`), `hold(ms | 'manual')`, `paint`, `EASE`, `clamp`.

**Rules for a new design:**

- Build everything inside the root from `markup`. The overlay page holds only `<div class="osw-ach"></div>`, and switching designs in the picker rebuilds the parts live.
- Keep its settings under its own `key`. Never reuse `coin`: that belongs to Coin Pop & Stretch.
- Animate with the Web Animations API through `api.run`, so `stop()` can cancel it cleanly.
- Mark every setting that only the entrance shows with `replay: true`.
- **Blender to here:** one keyframed move becomes one `run` step with the same timing and easing. A particle burst becomes an alert celebration (`bursts`) or a new burst added to the library.

## Growing the library

A new shape, skin, texture or effect is added once, in the library, and every widget and the picker get it with the next DLL build. Each kind has one list to add to:

| Adding | CSS (`osw-panels.css`) | JS (`osw-panels.js`) | Picker (`osw-style-picker.html`) |
| --- | --- | --- | --- |
| Shape | `.osw-shape--<name>` (clip-path on the panel, frame and safe area) | add to `SHAPES` | If it uses a size token (chamfer, radius…), add it to that entry's `shapes` in `SHAPE_FIELDS` |
| Skin | `.osw-skin--<name>` (frame, fill, glow) | add to `SKINS` | If it glows, multiply each glow size by `var(--osw-glow, 1)` and add it to `GLOW_SKINS` |
| One-color texture | a mask in the texture section | add to `MASK_TEXTURES` | none |
| Multi-color pattern | none | add to `PATTERNS` | none |
| Effect | optional CSS | `registerEffect('name', factory, meta)` | effect options are listed in `EFFECT_UI` |
| Preset | none | add to `PRESETS` (a named combination of the above) | none |
| A new setting | read it as `var(--osw-<name>, default)` | add `name: ['--osw-<name>']` to `VARS` | a control in the right tab (`rangeField`, `colorField`, `paintField`…) |

The picker draws swatches from these lists, so a new entry appears in the picker with no other change. Most of a new setting is automatic too: everything in `VARS` becomes a library key that can follow the theme.

**Versioning:**

- **Bump the version on every library change:** `VERSION` in `osw-panels.js`, `--osw-version` in `osw-panels.css`, and the change note at the top of each file. The picker shows it as "library 1.9.0".
- **Users don't need the version number to update.** The DLL fingerprints every file in `Panels/`. Any change re-copies them all, and overlays reload their copies at their next start.
- **A key that changes meaning needs an upgrade step** (`OSWPanels.upgrade`) so old saved looks still read correctly. Prefer adding a new key to changing an old one.
- **Components carry their own version** in their header (Achievements is v0.7) and state the library version they need.
- **Overlays carry a version too** in their header comment (the Achievements overlay is v1.0.0). They ship with the widget, not the DLL, so a user only gets a new one when they download it.

## The shop catalog

The picker shows panel widgets a streamer doesn't have yet, drawn in their own theme, with a link to buy them. The list comes from the **product registry sheet** (the same one the update checker reads), so a new product shows up in every user's picker as soon as its row is filled in.

| Sheet column | Used for |
| --- | --- |
| **Panel Widget** | Its widget id. **Filled in = listed in the picker.** Leave it empty until the overlay works with the picker. |
| **Tagline** | The one line on its card |
| **Product Webpage** | The card's button (`https://` only; otherwise osuphoenix.com) |
| **Status** | `coming-soon` or `planned` shows a "Coming soon" card. `hidden`, `deprecated` or `retired` leaves it out. Anything else shows normally. |
| **Product Code** and **Owns / Provides** | Which `OSUP_<Code>_Installed` values count as "installed" |

**Which card a product gets:**

| The user has | Card |
| --- | --- |
| Its overlay open in the picker | No card; it already has a tab |
| Nothing | **Not installed**, with **Get it in the shop** |
| The Streamer.bot import, but the overlay never connected | **Installed**, with how to add the overlay to OBS, and "Update available" when the sheet's Current Version is newer |

**What makes it work:**

- **"Installed" only works if the tool reports it.** Each product's C# calls `lib.DeclareInstalled(code, version)`. Without it, someone who owns the product but hasn't added its overlay is told it's not installed.
- **Plan for delays when testing.** Google republishes the CSV a few minutes after an edit, and the DLL keeps the sheet in memory for an hour. Restart Streamer.bot to see changes sooner.
- **No internet, or an older DLL:** the section quietly doesn't appear.
- **Streamers can hide the cards.** The "How it works" guide links back to the shop.

## Testing

Build against the demo first, then test on the real setup. The demo runs the real picker with no Streamer.bot, so most of a widget can be finished in a browser.

**The demo** (`osw-picker-demo.zip`):

- **`picker-config.js`** sets `window.OSW_PICKER_CLIENT`, a stand-in Streamer.bot client that answers `listWidgets`, `getLook`, `save` and `catalog` from files kept in the browser. Add the new widget to its `WIDGETS` list (and to `CATALOG` to test shop cards).
- **`overlays/demo-overlay.js`** answers every picker message. A new widget's test page is its panel markup plus a `DemoOverlay({ widget, settings, kinds, options, show, testAlert })` call.
- **Show saved files** shows what would be in each `look.json`. **Reset demo** starts over.
- Serve the folder over `http://` (for example `python -m http.server`). Some browsers block frames between `file://` pages.

**Testing the real overlay without Streamer.bot:** the overlay loads the Streamer.bot client from cdn.jsdelivr.net. A test can answer that request with a stand-in client instead (an automated browser such as Playwright can swap any web request). The stand-in calls `onConnect`, answers `getGlobal` (`OSW_Lib_Path`, `OSW_Lib_Version`), answers `doAction` ops the way the OSW Panels action would (`getLook` → `OSW_Style`, `listWidgets` → `OSW_Widgets`, `catalog`, `save`), and can push a live event (`OSW_Achievement`) on cue. The same stand-in in the **real** picker page shows the widget's tab exactly as a user will see it. That's how the Achievements overlay was tested on Dec 16.

**Seeing what's going on:**

- **In the picker:** in DevTools, `OSWPicker.state()` shows the theme, each widget's changes and what Save would write.
- **In Streamer.bot:** the log has `[OSW Panels]` lines (unpack, save, errors) and `[Registry]` lines (sheet fetches for the catalog).
- **In OSWData:** open a widget's `look.json` to see exactly what its overlay receives.

**Release checklist for a widget:**

- [ ] Settings window has behavior only, plus the Edit Panel Look button
- [ ] `DeclareInstalled` is called with the sheet's Product Code
- [ ] Overlay loads the library from OSWData, registers, and reads its look and data
- [ ] With no saved look, it looks the same as before (adapter)
- [ ] Picker preview, Use Streamer.bot settings and Keep its look all work
- [ ] Every alert kind plays from the Alerts tab, in every platform color
- [ ] A live event from Streamer.bot plays (and a burst of them queues instead of overlapping)
- [ ] Text fits at 50% and 200% text size, with long names
- [ ] Shown inside every shape in the picker without text cut off
- [ ] Works on Stream, Checker, Light and Green backgrounds
- [ ] Sheet row has Panel Widget and Tagline
- [ ] DLL rebuilt if anything in `Panels/` changed

## Conventions and gotchas

These are the rules that keep every widget working the same way, plus the traps already hit once.

**Conventions:**

- **Big data goes in files, never globals.** Streamer.bot globals hold only `OSW_Lib_Path` and `OSW_Lib_Version`. Everything else lives in a JSON file in the widget's OSWData folder.
- **The OSW Panels action is the only door.** Overlays and the picker call it with an `op`. Answers come back as `General.Custom` broadcasts matched by `requestId`, because `doAction` returns no data.
- **The DLL stores looks but never reads inside them.** Adding a skin never touches C#.
- **Overlay files can live anywhere.** They register where they are, so never assume a path.
- **Names users see are plain words:** "Panel fill", not `--osw-fill`. Keys and ids stay in code.

**Gotchas:**

- **Don't run `register` inside the picker's frame.** That copy runs from a different address and would overwrite where the real overlay lives.
- **Re-applying the whole look restarts effects** like embers. Use `OSWPanels.update` (step 6), which only applies what changed.
- **`settings.json` is private.** It can hold API keys. Only files named in `ShareableFiles` are ever broadcast.
- **Don't share a file between the settings window and the picker.** The settings window saves `settings.json` whole and would wipe the look, which is why the look has its own file.
- **A widget following the theme can still keep its own value.** On All widgets, the picker says so ("Achievements keeps its own shape"), and **↺ theme** on that widget's tab hands it back to the theme.
- **The accent is always one color.** Glows and text shadows use it, and a shadow can't be a gradient. Gradients go on the fill, frame or texture.
- **Google fonts only load with internet.** Without it, the overlay falls back to a system font. Text fitting re-runs when fonts load.
- **Restart Streamer.bot after a DLL build.** It only loads the DLL at start.
- **A component's `const` isn't on `window`.** `osw-achievement.js` declares `const OSWAchievement` at the top of its script. Every script on the page can use it, but `window.OSWAchievement` is always undefined. Check with `typeof OSWAchievement !== 'undefined'`. (`OSWPanels` is a real `window` property, so `window.OSWPanels` works.)
- **A widget with no saved look shows as "Streamer.bot settings" in the picker**, even when what it shows is a component's defaults (Achievements). That's the picker's wording for "not saved yet"; it goes away after the first Save.
- **Picker answers can come before the library has loaded.** Queue `osw-get-options`, `osw-get-alerts` and `osw-get-look` until the overlay is ready and answer them then (the Achievements overlay's `whenReady`). The picker also retries `osw-get-look`.

## Quick reference

The **OSW Panels** action: everything calls it with `{ op, ... }`.

| `op` | Arguments | Called by | Answer (`General.Custom` broadcast) |
| --- | --- | --- | --- |
| `init` | none | Streamer.bot Started trigger; an overlay that finds the library missing | none (sets `OSW_Lib_Path`, `OSW_Lib_Version`) |
| `register` | `widget`, `name`, `url`, `host`, `port`, `password` | Each overlay on connect | none (writes `widgets.json`) |
| `getLook` | `widget`, `requestId` | Overlays on connect; the picker (`_theme` too) | `OSW_Style { widget, style, from: file \| none \| broken }` |
| `getFile` | `widget`, `name`, `requestId` | Overlays on connect (`snapshot`) | `OSW_File { widget, name, data }` |
| `save` | `styles` (JSON: `{ id: style \| null }`) | The picker | `OSW_Style { widget, style, from: saved }` per widget |
| `listWidgets` | `requestId` | The picker | `OSW_Widgets { widgets }` |
| `openPicker` | `widget` | The settings button (or `OSWPanels.OpenPicker(CPH, id)`) | none (opens the browser) |
| `catalog` | `requestId` | The picker, in the background | `OSW_Catalog { online, shopUrl, products }` |

**Broadcasts** (`General.Custom`; overlays match `event`, and `widget` where there is one):

| `event` | Sent by | Carries |
| --- | --- | --- |
| `OSW_Style` | OSW Panels (`getLook`, `save`) | `widget, style, from, requestId?` |
| `OSW_File` | OSW Panels (`getFile`) | `widget, name, data, requestId` |
| `OSW_Widgets` | OSW Panels (`listWidgets`) | `widgets, requestId` |
| `OSW_Catalog` | OSW Panels (`catalog`) | `online, shopUrl, products, requestId` |
| `OSUP_InfoPanel` | Info Panel (Streamer.bot) | `data`: the snapshot, with `Popup { Nonce, Category, Event }` |
| `OSW_Achievement` | Achievement System, Style Picker mode (`AchievementOverlay.Send`) | `widget: "Achievements", type: standard \| multiplier \| hype-train \| exclusive, title, user, platform, avatar, points` |

**Library calls an overlay uses** (`OSWPanels.*`):

| Call | Does |
| --- | --- |
| `update(panel, style)` | Applies a look, only what changed (use this) |
| `apply(panel, style, { fresh })` | Applies a look in full |
| `resolveAlert(alerts, kind, platform)` | The style for one alert: color, headline, duration, bursts |
| `playAlert(panel, style)` | Plays its celebration |
| `fitText(el, { max, min, block })` | Fits text to the panel's safe area |
| `fromInfoPanelSnapshot`, `fromDonorTicker`, `fromSocialRotator` | Old settings into a look (adapters) |

**Achievements** (`OSWAchievement.*`): `setLook`, `update`, `play`, `enqueue`, `stop`, `release`, `describe`, `registerDesign`, `defaults`, `TYPES`, `DESIGNS`.

The full contract, with every field, is `osw-panels-INTEGRATION.md` in the project.
