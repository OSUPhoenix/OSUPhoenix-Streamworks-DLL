/* osw-leaderboard.js — the Leaderboard component (v0.2).

   CHANGED IN v0.2 (2026-12-18): a board can be given a TOTAL time.
   Search for [TIME] to find every change.
     - New payload field `duration`: seconds from the moment the message
       arrives until the last row is off screen, animations included. The DLL
       sends it, then waits exactly that long.
     - Slow animations are sped up, and a long scrolling list scrolls faster,
       when they wouldn't fit.
     - `hide` is quick now, also while the board is still flying in.
     - `hold` still works as before (the time BETWEEN the animations).

   Needs osw-panels.js 1.9+ first. Ships next to it in OSWData/osw-panels/.

   ONE component, ANY leaderboard: achievements, watch streaks, gifted subs...
   It never calculates scores. Streamer.bot sends a finished list; this shows it.

   SAME WORDS AS OSWAchievement
     update(root, style)     show a whole saved look (look.json, or the picker's preview)
     setLook(root, changes)  merge a few changes
     enqueue(root, event)    show a board after any current/queued one
     play(root, event)       show a board now; returns a Promise
     stop(root)              cancel everything, instantly
     release(root)           end the hold early (the board slides out)
     describe(), defaults()  what the style picker needs
   NEW HERE
     handle(root, payload)   give it the Streamer.bot payload as-is (show / update / hide)
     setData(root, event)    change the scores on a board that's on screen: rows
                             slide to their new places
     registerBoard(id, def)  add a kind of leaderboard
     sample(id, count)       made-up data for previews

   THE PAYLOAD
     {
       event: "OSW_Leaderboard",
       op: "show",                     show | update (only if on screen) | hide
       board: "watch-streaks",         which leaderboard (see BOARDS)
       title: "Watch Streaks",         optional: replaces the board's own headline
       subtitle: "This month",         optional second line
       duration: 12,                   [TIME] seconds from message to gone, animations included
       hold: 12,                       or: seconds BETWEEN the animations, or "manual" (until hide)
       entries: [
         { user: "PixelPilot42", value: 48, platform: "twitch",
           id: "12345",                the platform's user ID. Best key there is: it
                                       never changes, even when a name does
           avatar: "https://...",      no picture = initials
           detail: "Best: 51",         optional small line under the name
           rank: 1,                    optional: left out = worked out from value
           previousRank: 3 }           optional: shows an up/down arrow
       ]
     }

   THE LOOK is flat, like every look.json: library keys, plus this widget's own
     design   "strips" | "card"
     lb       { position, size, scrolling, entrance... }   see DEFAULT_LOOK
     alerts   one entry per board: color, headline, bursts. Each board is a
              "kind", so the picker's existing Alerts tab styles them.        */
const OSWLeaderboard = (() => {
  'use strict';
  const P = window.OSWPanels;

  /* ======================================================================
     [BOARDS] The kinds of leaderboard. Adding one is one entry here, or
     registerBoard() from your own file.
       label     its name in the style picker
       headline  the title on stream (payload title and the picker win over it)
       icon      a name from OSWPanels.assets.icons, or an image URL
       unit      "pts", or ["stream", "streams"] for one / many
       currency  "USD": show values as money
     ====================================================================== */
  const BOARDS = {
    'achievements':  { label: 'Achievements',  headline: 'Top Achievers',    icon: 'trophy', unit: 'pts' },
    'watch-streaks': { label: 'Watch streaks', headline: 'Watch Streaks',    icon: 'live',   unit: ['stream', 'streams'] },
    'watch-time':    { label: 'Watch time',    headline: 'Most Hours Watched', icon: 'clock', unit: ['hour', 'hours'] },
    'gifted-subs':   { label: 'Gifted subs',   headline: 'Top Gifters',      icon: 'gift',   unit: ['sub', 'subs'] },
    'bits':          { label: 'Bits',          headline: 'Top Cheerers',     icon: 'star',   unit: 'bits' },
    'donations':     { label: 'Donations',     headline: 'Top Supporters',   icon: 'heart',  unit: '', currency: 'USD' },
    'chatters':      { label: 'Chatters',      headline: 'Most Active Chatters', icon: 'chat', unit: ['message', 'messages'] },
    // ★ 2026-12-26: Valentines (Functions/Valentines/ValentineSeason.cs)
    'valentines-given':     { label: 'Valentines: given',     headline: 'Biggest Sweethearts', icon: 'gift',  unit: ['heart', 'hearts'] },
    'valentines-received':  { label: 'Valentines: received',  headline: 'Most Valentines',     icon: 'heart', unit: ['heart', 'hearts'] },
    'valentines-liked':     { label: 'Valentines: liked',     headline: 'Most Liked',          icon: 'star',  unit: ['heart', 'hearts'] },
    'valentines-neglected': { label: 'Valentines: neglected', headline: 'Most Neglected',      icon: 'heart', unit: ['sour heart', 'sour hearts'] }
  };
  const GENERIC = { label: 'Leaderboard', headline: 'Leaderboard', icon: 'crown', unit: '' };
  const boardKey = (id) => P.normalize('board', id || '');          // "WatchStreaks" -> "watch-streaks"
  const boardOf = (id) => BOARDS[boardKey(id)] || GENERIC;
  function registerBoard(id, def) { BOARDS[boardKey(id)] = Object.assign({}, GENERIC, def); }

  /* ======================================================================
     [LOOK] Defaults. `lb` holds everything only a leaderboard has.
     ====================================================================== */
  const OWN_KEYS = ['design', 'lb', 'alerts', '_overrides'];
  const DEFAULT_LOOK = {
    shape: 'chamfer-right', skin: 'solid', texture: 'none', effect: 'none', accent: '#e0121d',
    design: 'strips',
    lb: {
      // where it sits
      position: 'left',            // left | right (a column), top | bottom (a row)
      align: 'center',             // along that edge: start | center | end
      edge: 24,                    // px from the screen edge
      mirror: true,                // on the right side, put pictures by the screen edge
      // sizes (px)
      row: 72, width: 430, card: 340, gap: 8,
      leader: 1.2,                 // #1 is this much bigger
      // what each row shows
      rows: 5,                     // rows on screen at once
      header: true, rank: 'medal', // medal | number | off
      avatar: true, badge: true, value: true, move: true, meter: false,
      rowColor: 'theme',           // theme | podium | platform
      effectOn: 'top',             // which parts get the look's effect: top (header + #1) | first | all
      // scrolling (when there are more entries than rows)
      scroll: 'off',               // off | loop | return
      max: 20,                     // entries in a scrolling list
      speed: 40,                   // px per second
      // entrance and exit
      motion: 'slide',             // slide | bounce | swing
      reveal: 'top',               // top (1 first) | countdown (1 last) | together
      time: 0.7,                   // seconds each part takes to fly in
      stagger: 90,                 // ms between one row and the next
      countUp: true                // scores count up as their row lands
    },
    // One entry per board (OSWPanels.resolveAlert). "platform" = the accent:
    // a board has no platform of its own. bursts play on #1 as it lands.
    alerts: { default: { color: 'platform', bursts: ['shockwave'], flare: true } }
  };
  // Settings only the entrance shows. An overlay replays when one changes
  // (update() returns the changed names, "lb.position" style).
  const REPLAY_KEYS = ['design', 'lb.position', 'lb.align', 'lb.motion', 'lb.reveal', 'lb.time', 'lb.stagger', 'lb.countUp', 'lb.scroll'];

  /* Skins that draw OUTSIDE their panel need room, or neighbours overlap:
     [above + below, left + right] in px. */
  const SKIN_ROOM = { gate: [38, 18], wings: [0, 58], 'neon-lines': [16, 0], echo: [20, 10], speedlines: [34, 6], shards: [18, 20], deco: [12, 8], tag: [0, 12], neon: [12, 8], chevron: [0, 16] };
  // Shapes with a left and a right version swap when the board is mirrored.
  const MIRROR_SHAPE = { 'chamfer-right': 'chamfer-left', 'chamfer-left': 'chamfer-right' };
  const PODIUM = ['#f2b632', '#b9c0ca', '#c67d45'];

  /* ======================================================================
     HELPERS
     ====================================================================== */
  const clone = (o) => JSON.parse(JSON.stringify(o === undefined ? null : o));
  const same = (a, b) => JSON.stringify(a === undefined ? null : a) === JSON.stringify(b === undefined ? null : b);
  const clamp = (v, lo, hi, fb = lo) => { const n = Number(v); return isFinite(n) ? Math.min(hi, Math.max(lo, n)) : fb; };
  const oneOf = (v, list) => list.includes(v) ? v : list[0];
  const wait = (ms) => new Promise(r => setTimeout(r, ms));
  const calm = () => window.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches;
  function make(cls, parent, tag = 'div') {
    const el = document.createElement(tag);
    el.className = cls;
    if (parent) parent.appendChild(el);
    return el;
  }
  const svgUrl = (svg) => 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg);
  // No picture: initials on the platform's color. "PixelPilot42" -> "PP"
  function initials(name, color) {
    const caps = String(name || '').match(/\p{Lu}/gu) || [];
    const letters = (caps.length > 1 ? caps.slice(0, 2).join('') : String(name || '').replace(/[^\p{L}\p{N}]/gu, '').slice(0, 1).toUpperCase()) || '?';
    const esc = letters.replace(/[&<>]/g, '');
    return svgUrl(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100"><defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1">` +
      `<stop offset="0" stop-color="${color}"/><stop offset="1" stop-color="#16161a"/></linearGradient></defs><rect width="100" height="100" fill="url(#g)"/>` +
      `<text x="50" y="50" dy=".35em" text-anchor="middle" font-family="Segoe UI,Arial,sans-serif" font-weight="700" font-size="42" fill="#fff">${esc}</text></svg>`);
  }
  // Black (X, Threads) would vanish on a dark panel.
  const brandOf = (platform) => { const c = platform ? P.assets.brandColor(platform) : '#6b7280'; return c === '#000000' ? '#8b8f98' : c; };

  /* ======================================================================
     STATE. Everything about one board on the page lives in one object.
     A WeakMap ties it to the root element without keeping that element
     alive once the page drops it.
     ====================================================================== */
  const states = new WeakMap();
  const roots = new Set();
  function stateOf(root) {
    let s = states.get(root);
    if (!s) {
      s = { look: clone(DEFAULT_LOOK), token: 0, chain: Promise.resolve(), queued: 0,
            ev: null, phase: 'idle', until: 0, released: false,
            deadline: 0, pace: 1, flying: [],              // [TIME] see THE TIMELINE
            dock: null, sets: [], scroll: null, geo: null, shownLook: null };
      states.set(root, s);
      roots.add(root);
      root.classList.add('osw-lb');
    }
    return s;
  }
  const vertical = (lb) => lb.position !== 'top' && lb.position !== 'bottom';
  const mirrored = (lb) => lb.position === 'right' && !!lb.mirror;

  // A web font arrives after the look is applied and has another width.
  document.fonts.addEventListener('loadingdone', () => roots.forEach(r => { if (states.get(r).ev) fitNames(r); }));

  /* ======================================================================
     DATA: the payload's entries -> a clean, ranked list
     ====================================================================== */
  function cleanEvent(ev) {
    const e = Object.assign({ board: '' }, ev);
    let list = (Array.isArray(e.entries) ? e.entries : []).filter(x => x && (x.user || x.name)).map(x => ({
      id: x.id, user: String(x.user || x.name), platform: String(x.platform || '').toLowerCase(),
      value: x.value === '' || x.value === null || x.value === undefined || isNaN(Number(x.value)) ? null : Number(x.value),
      valueText: x.valueText, avatar: x.avatar || '', detail: x.detail || '',
      rank: Number(x.rank) > 0 ? Number(x.rank) : null, previousRank: Number(x.previousRank) > 0 ? Number(x.previousRank) : null, isNew: !!x.isNew
    }));
    if (list.some(x => x.rank === null)) {
      // No ranks sent: sort by score. Equal scores share a rank (1, 2, 2, 4).
      if (list.every(x => x.value !== null)) list.sort((a, b) => b.value - a.value);
      list.forEach((x, i) => { x.rank = i && x.value !== null && x.value === list[i - 1].value ? list[i - 1].rank : i + 1; });
    } else list.sort((a, b) => a.rank - b.rank);
    // The key says "this is the same person", so a row can be moved instead
    // of rebuilt. The platform is part of it: Alex on Kick isn't Alex on Twitch.
    const seen = new Set();
    list = list.filter(x => { x.key = x.platform + ':' + (x.id || x.user.toLowerCase()); if (seen.has(x.key)) return false; seen.add(x.key); return true; });
    e.entries = list;
    return e;
  }

  function scoreText(ev, n) {
    const cur = ev.currency || (ev.unit === undefined ? boardOf(ev.board).currency : null);
    if (cur) return P.util.formatMoney(n, cur);
    if (Math.abs(n) >= 1e6) return new Intl.NumberFormat('en', { notation: 'compact', maximumFractionDigits: 1 }).format(n);
    return new Intl.NumberFormat('en', { maximumFractionDigits: 2 }).format(n);
  }
  function unitText(ev, n) {
    const u = ev.unit !== undefined ? ev.unit : boardOf(ev.board).unit;
    return Array.isArray(u) ? (n === 1 ? u[0] : u[1]) : (u || '');
  }

  /* ======================================================================
     STYLE: one look -> a style for the header and for each row
     ====================================================================== */
  const styleFor = (look, ev) => P.resolveAlert(look.alerts, ev && ev.board);
  function colorFor(look, ev) {
    const c = styleFor(look, ev).color, accent = look.accent || '#e0121d';
    if (c === 'theme') return look.alert || accent;
    return !c || c === 'platform' ? accent : c;
  }
  function panelStyle(s) {
    const out = {};
    Object.keys(s.look).forEach(k => { if (!OWN_KEYS.includes(k)) out[k] = s.look[k]; });
    // These two are ours: rows fly in from off screen, pictures stay in the row.
    delete out.motion; delete out.iconPosition;
    out.accent = colorFor(s.look, s.ev);
    if (mirrored(s.look.lb) && s.look.design !== 'card') out.shape = MIRROR_SHAPE[P.normalize('shape', out.shape)] || out.shape;
    return out;
  }
  // Where an effect runs. Canvas effects (embers, hex glow) on 20 rows cost
  // real CPU while streaming, so the default is the header and #1 only.
  function withEffect(style, on, index) {
    if (!on) { style.effect = 'none'; delete style.effectOptions; }
    else if (style.effect === 'shine' && index) style.effectOptions = Object.assign({ delay: index * 160 }, style.effectOptions);   // a wave, not a flash
    return style;
  }
  function tintFor(s, entry) {
    const mode = s.look.lb.rowColor;
    if (mode === 'podium') return PODIUM[entry.rank - 1] || null;
    if (mode === 'platform' && entry.platform) return brandOf(entry.platform);
    return null;
  }

  /* ======================================================================
     BUILD: make the parts, or bring existing ones up to date
     ----------------------------------------------------------------------
     render() is used for the first showing, a score update AND a live look
     change. Rows are matched by key, so an update keeps the same elements:
     pictures don't reload and effects don't restart.
     ====================================================================== */
  function dispose(el) {               // stop a panel's effect before dropping it
    if (el.classList.contains('osw-panel')) P.reset(el);
    el.querySelectorAll('.osw-panel').forEach(p => P.reset(p));
    el.remove();
  }
  function teardown(root) {
    const s = stateOf(root);
    if (s.scroll) { s.scroll.cancel(); s.scroll = null; }
    root.querySelectorAll('.osw-panel').forEach(p => P.reset(p));
    root.replaceChildren();
    root.classList.remove('osw-lb--live', 'is-scrolling');
    s.dock = null; s.sets = []; s.geo = null;
  }

  function buildShell(root, s) {
    teardown(root);
    const card = s.look.design === 'card';
    const dock = make('osw-lb__dock', root);
    let holder = dock;
    if (card) {
      s.card = make('osw-panel osw-lb__card', dock);
      s.card.dataset.oswManual = '';
      holder = make('osw-panel__content', s.card);
    } else s.card = null;

    const head = make((card ? '' : 'osw-panel ') + 'osw-lb__head', holder);
    head.dataset.oswManual = '';
    const line = make(card ? 'osw-lb__line' : 'osw-panel__content', head);
    s.headIcon = make('osw-icon', line);
    const stack = make('osw-stack', line);
    s.headTitle = make('osw-title', stack);
    s.headSub = make('osw-sub', stack);
    s.head = head;

    s.view = make('osw-lb__view', holder);
    s.track = make('osw-lb__track', s.view);
    s.sets = [{ el: make('osw-lb__set', s.track), rows: new Map() }];
    s.dock = dock;
    s.builtAs = s.look.design + (vertical(s.look.lb) ? 'v' : 'h');
  }

  function buildRow(s) {
    const card = s.look.design === 'card';
    const el = document.createElement('div');
    el.className = (card ? '' : 'osw-panel ') + 'osw-lb__row';
    el.dataset.oswManual = '';
    const line = make(card ? 'osw-lb__line' : 'osw-panel__content', el);
    const r = { el, shown: null };
    r.rank = make('osw-lb__rank', line); r.rankNum = make('', r.rank, 'b');
    r.face = make('osw-lb__face', line);
    r.icon = make('osw-icon', r.face);
    r.img = make('', r.icon, 'img'); r.img.alt = '';
    r.img.referrerPolicy = 'no-referrer';                  // YouTube's picture server can refuse other sites
    r.badge = make('osw-lb__badge', r.face, 'span');
    r.stack = make('osw-stack', line);
    r.name = make('osw-title', r.stack);
    r.detail = make('osw-sub', r.stack);
    r.score = make('osw-lb__score', line);
    r.num = make('osw-lb__num', r.score, 'b');
    const under = make('osw-lb__under', r.score);          // arrow + unit share a line, so names keep their room
    r.move = make('osw-lb__move', under, 'span');
    r.unit = make('osw-lb__unit', under, 'small');
    r.meter = make('osw-lb__meter', null);
    // The library re-measures a panel's safe text area when its size or
    // shape changes; refit the name when it does.
    el.addEventListener('osw:safearea', () => fitName(r));
    return r;
  }

  function fillRow(s, r, entry, index, top) {
    const lb = s.look.lb, ev = s.ev, before = r.entry;
    r.entry = entry;
    const { el } = r;
    el.dataset.rank = entry.rank;
    el.toggleAttribute('data-first', index === 0);
    if (index === 0 && lb.leader > 1) el.style.setProperty('--lb-k', lb.leader); else el.style.removeProperty('--lb-k');

    r.rank.hidden = lb.rank === 'off';
    r.rankNum.textContent = entry.rank;
    r.rank.classList.toggle('is-medal', lb.rank === 'medal' && entry.rank <= 3);

    r.face.hidden = !lb.avatar;
    const brand = brandOf(entry.platform);
    const fallback = initials(entry.user, brand);
    if (r.src !== entry.avatar || !r.img.src) {
      r.src = entry.avatar;
      r.img.onerror = () => { r.img.onerror = null; r.img.src = fallback; };    // dead link: initials
      r.img.src = entry.avatar || fallback;
    }
    r.badge.hidden = !lb.badge || !entry.platform;
    if (!r.badge.hidden && r.platform !== entry.platform) {
      r.platform = entry.platform;
      r.badge.style.setProperty('--_brand', brand);
      const logo = P.assets.platformLogo(entry.platform, 16);
      if (logo) { r.badge.innerHTML = logo; r.badge.firstChild.removeAttribute('style'); }
      else {                                               // TikTok, Facebook...: your SB-Social-Packs icon
        const im = document.createElement('img');
        im.alt = ''; im.onerror = () => { r.badge.hidden = true; };
        im.src = P.assets.socialIconUrl(P.assets.platformKey(entry.platform));
        r.badge.replaceChildren(im);
      }
    }

    r.name.textContent = entry.user;                       // textContent, never innerHTML: names come from chat
    r.detail.textContent = entry.detail; r.detail.hidden = !entry.detail;

    const hasScore = lb.value && (entry.value !== null || !!entry.valueText);
    r.num.hidden = !hasScore;
    r.unit.textContent = entry.value === null ? '' : unitText(ev, entry.value); r.unit.hidden = !hasScore || !r.unit.textContent;
    const to = entry.value, from = r.shown;
    if (entry.valueText || to === null) { r.num.textContent = entry.valueText || ''; r.shown = null; }
    else if (before && from !== null && from !== to) countTo(s, r, from, to, 700);
    else if (!r.counting) { r.num.textContent = scoreText(ev, to); r.shown = to; }

    // Movement: from this update if the board was already up, else from the payload.
    const was = before ? before.rank : entry.previousRank;
    if (before ? before.rank !== entry.rank : true) {
      const d = was ? was - entry.rank : 0;
      r.dir = !was && entry.isNew ? ['new', 'NEW'] : d > 0 ? ['up', '▲' + d] : d < 0 ? ['down', '▼' + -d] : null;
    }
    r.move.hidden = !lb.move || !r.dir;
    if (r.dir) { r.move.dataset.dir = r.dir[0]; r.move.textContent = r.dir[1]; }
    r.score.hidden = !hasScore && r.move.hidden;

    // Style. OSWPanels.update() only applies what changed.
    const tint = tintFor(s, entry);
    if (s.look.design === 'card') {
      if (tint) el.style.setProperty('--osw-accent', tint); else el.style.removeProperty('--osw-accent');
    } else {
      const st = panelStyle(s);
      if (tint) {
        st.accent = tint;
        // A fixed frame color (a theme's silver gradient) would hide the tint.
        if (st.frameColor && !/--osw-accent/.test(st.frameColor)) delete st.frameColor;
      }
      P.update(el, withEffect(st, lb.effectOn === 'all' || index === 0, index + 1));
    }

    if (lb.meter && to !== null && top > 0) {
      const home = s.look.design === 'card' ? el : el.querySelector(':scope > .osw-panel__fill');
      if (r.meter.parentNode !== home) home.prepend(r.meter);
      r.meter.style.setProperty('--lb-share', clamp(to / top, 0, 1));
    } else r.meter.remove();
  }

  function render(root) {
    const s = stateOf(root), { look, ev } = s, lb = look.lb;
    const orient = vertical(lb) ? 'v' : 'h';
    if (!s.dock || s.builtAs !== look.design + orient) buildShell(root, s);

    const room = look.design === 'card' ? [0, 0] : SKIN_ROOM[P.normalize('skin', look.skin || '')] || [0, 0];
    const cardRoom = SKIN_ROOM[P.normalize('skin', look.skin || '')] || [0, 0];
    const set = (k, v) => root.style.setProperty(k, v + 'px');
    root.dataset.position = lb.position; root.dataset.orient = orient;
    root.dataset.align = lb.align; root.dataset.design = look.design;
    root.classList.toggle('is-mirrored', mirrored(lb));
    set('--lb-row', clamp(lb.row, 28, 200, 72));
    set('--lb-w', clamp(lb.width, 160, 1200, 430));
    set('--lb-card', clamp(lb.card, 120, 800, 340));
    set('--lb-gap', Math.max(clamp(lb.gap, 0, 80, 8), room[orient === 'v' ? 0 : 1]));
    set('--lb-edge', Math.max(clamp(lb.edge, 0, 400, 24), cardRoom[orient === 'v' ? 1 : 0]));

    // ---- header
    const b = boardOf(ev.board), st = styleFor(look, ev);
    s.head.hidden = !lb.header;
    s.headTitle.textContent = ev.title || st.headline || b.headline;
    s.headSub.textContent = ev.subtitle || ''; s.headSub.hidden = !ev.subtitle;
    const icon = ev.icon || b.icon;
    if (s.iconShown !== icon || !s.headIcon.firstChild) {
      s.iconShown = icon;
      if (P.assets.icons[icon]) s.headIcon.innerHTML = P.assets.icons[icon];
      else { const im = document.createElement('img'); im.alt = ''; im.src = icon; s.headIcon.replaceChildren(im); }
    }
    if (s.card) P.update(s.card, panelStyle(s));
    else P.update(s.head, withEffect(panelStyle(s), lb.effectOn !== 'first', 0));

    // ---- rows
    const scrolling = lb.scroll !== 'off';
    const list = ev.entries.slice(0, scrolling ? clamp(lb.max, 1, 50, 20) : clamp(lb.rows, 1, 50, 5));
    const top = Math.max(0, ...ev.entries.map(e => e.value || 0));
    s.sets.forEach(setObj => fillSet(s, setObj, list, top));
    s.list = list;
  }
  function fillSet(s, setObj, list, top) {
    const keep = new Set(list.map(e => e.key));
    [...setObj.rows].forEach(([key, r]) => { if (!keep.has(key)) { setObj.rows.delete(key); dispose(r.el); } });
    list.forEach((entry, i) => {
      let r = setObj.rows.get(entry.key);
      if (!r) { r = buildRow(s); setObj.rows.set(entry.key, r); }
      if (setObj.el.children[i] !== r.el) setObj.el.insertBefore(r.el, setObj.el.children[i] || null);
      fillRow(s, r, entry, i, top);
    });
  }

  function fitName(r) {
    if (!r.el.isConnected || !r.stack.clientWidth) return;
    r.name.style.fontSize = '';
    // Start from the size the CSS gives it. fitText() multiplies by the
    // look's text size itself, so take that back out first.
    const px = parseFloat(getComputedStyle(r.name).fontSize) / P.fontScaleOf(r.name);
    P.fitText(r.name, { max: px, min: px * 0.6, container: r.stack });
  }
  function fitNames(root) {
    const s = stateOf(root);
    s.sets.forEach(x => x.rows.forEach(fitName));
    if (!s.head || s.head.hidden) return;
    s.headTitle.style.fontSize = '';
    const px = parseFloat(getComputedStyle(s.headTitle).fontSize) / P.fontScaleOf(s.headTitle);
    P.fitText(s.headTitle, { max: px, min: px * 0.55, container: s.headTitle.parentElement });
  }

  /* ======================================================================
     LAYOUT: how many rows fit, and does the list need to scroll?
     ----------------------------------------------------------------------
     Measured from the real elements, so a bigger #1, a tall header or an
     unusual shape can't push rows off the screen.
     ====================================================================== */
  function layout(root) {
    const s = stateOf(root), lb = s.look.lb, v = vertical(lb);
    const main = (el) => v ? el.offsetHeight : el.offsetWidth;
    const startOf = (el) => v ? el.offsetTop : el.offsetLeft;
    const ordered = [...s.sets[0].el.children];

    root.classList.remove('is-scrolling');
    ordered.forEach(el => { el.hidden = false; });
    if (!ordered.length) { s.geo = { count: 0, scroll: false }; return; }

    // Space for the list = the screen, minus both edges, minus everything
    // in the dock that isn't the list (header, gaps, the card's padding).
    const cs = getComputedStyle(root);
    const screen = (v ? root.clientHeight : root.clientWidth) - parseFloat(v ? cs.paddingTop : cs.paddingLeft) * 2;
    const gap = parseFloat(cs.getPropertyValue('--lb-gap')) || 0;
    let other = 0;
    if (!s.head.hidden) other += main(s.head) + gap;
    if (s.card) {
      const pc = getComputedStyle(s.card.querySelector(':scope > .osw-panel__content'));
      other += parseFloat(v ? pc.paddingTop : pc.paddingLeft) + parseFloat(v ? pc.paddingBottom : pc.paddingRight);
    }
    const room = screen - other;
    const endOf = (i) => startOf(ordered[i]) + main(ordered[i]);

    let count = Math.min(ordered.length, clamp(lb.rows, 1, 50, 5));
    while (count > 1 && endOf(count - 1) > room) count--;

    const scroll = lb.scroll !== 'off' && ordered.length > count && !calm();
    const total = endOf(ordered.length - 1);
    s.geo = { count, scroll, gap, view: endOf(count - 1), total };
    if (scroll) {
      root.classList.add('is-scrolling');
      root.style.setProperty('--lb-view', s.geo.view + 'px');
    } else ordered.forEach((el, i) => { el.hidden = i >= count; });

    // An endless loop needs the list twice: as the first copy leaves at one
    // end, the second is already arriving at the other.
    const want = scroll && lb.scroll === 'loop' ? 2 : 1;
    while (s.sets.length > want) { const x = s.sets.pop(); x.rows.forEach(r => dispose(r.el)); x.el.remove(); }
    if (s.sets.length < want) {
      const x = { el: make('osw-lb__set', s.track), rows: new Map() };
      x.el.setAttribute('aria-hidden', 'true');
      s.sets.push(x);
      fillSet(s, x, s.list, Math.max(0, ...s.ev.entries.map(e => e.value || 0)));
    }
    fitNames(root);
  }

  /* ---- scrolling ----------------------------------------------------------
     One Web Animation on the track. The browser runs it off the main thread,
     so it stays smooth while other things on the page are busy. Distance and
     time come from the measured list, so the speed is the same for 8 entries
     or 40. */
  const REST = 1800;                   // ms to read the top before moving
  function startScroll(root) {
    const s = stateOf(root), g = s.geo, lb = s.look.lb;
    if (s.scroll) { s.scroll.cancel(); s.scroll = null; }
    if (!g || !g.scroll) return 0;
    // [TIME] How long until the LAST person has been on screen: the pause at
    // the top, the way down, and a moment to read it.
    const seen = REST + (g.total - g.view) / clamp(lb.speed, 5, 600, 40) * 1000 + 800;
    const speed = clamp(lb.speed, 5, 600, 40), axis = (px) => vertical(lb) ? `0 ${-px}px` : `${-px}px 0`;
    if (lb.scroll === 'loop') {
      // Move by exactly one copy plus one gap, then jump back: the picture
      // is identical at both ends, so the jump can't be seen.
      const dist = g.total + g.gap, ms = dist / speed * 1000;
      s.scroll = s.track.animate([{ translate: axis(0) }, { translate: axis(dist) }], { duration: ms, delay: REST, iterations: Infinity });
      paceScroll(s, seen);
      return REST + ms;
    }
    const dist = g.total - g.view, go = dist / speed * 1000, back = Math.max(700, go / 3);
    const ms = REST + go + REST + back;
    s.scroll = s.track.animate([
      { translate: axis(0), offset: 0 }, { translate: axis(0), offset: REST / ms, easing: 'ease-in-out' },
      { translate: axis(dist), offset: (REST + go) / ms }, { translate: axis(dist), offset: (REST * 2 + go) / ms, easing: 'ease-in-out' },
      { translate: axis(0), offset: 1 }
    ], { duration: ms, iterations: Infinity });
    paceScroll(s, seen);
    return ms;
  }
  // [TIME] With a total time, the list can't just stay longer. If the last
  // person wouldn't be reached, the same animation plays faster. playbackRate
  // is a fast-forward button: nothing has to be worked out again. Capped at
  // 8x, because past that nobody can read it anyway.
  function paceScroll(s, needed) {
    if (!s.deadline) return;
    const have = s.deadline - exitLength(s) - performance.now();
    if (needed > have) s.scroll.playbackRate = Math.min(8, needed / Math.max(200, have));
  }

  /* ======================================================================
     MOTION
     ====================================================================== */
  // How far a part must move to be completely off the edge it belongs to.
  // getBoundingClientRect gives SCREEN pixels; dividing by k turns them back
  // into layout pixels when a preview shows the overlay scaled down.
  function offEdge(root, el) {
    const R = root.getBoundingClientRect(), r = el.getBoundingClientRect();
    const k = R.width / root.offsetWidth || 1, extra = 70;      // glow, wings, badge
    switch (stateOf(root).look.lb.position) {
      case 'right':  return [(R.right - r.left) / k + extra, 0];
      case 'top':    return [0, -((r.bottom - R.top) / k + extra)];
      case 'bottom': return [0, (R.bottom - r.top) / k + extra];
      default:       return [-((r.right - R.left) / k + extra), 0];
    }
  }
  function flyFrames(root, el, motion) {
    const [x, y] = offEdge(root, el), pos = stateOf(root).look.lb.position;
    const off = { translate: `${x}px ${y}px` }, on = { translate: '0px 0px' };
    if (motion === 'swing') {
      // A door hinged on the screen edge, opening as it arrives.
      const turn = { left: 'rotateY(-75deg)', right: 'rotateY(75deg)', top: 'rotateX(75deg)', bottom: 'rotateX(-75deg)' }[pos];
      const hinge = { left: '0% 50%', right: '100% 50%', top: '50% 0%', bottom: '50% 100%' }[pos];
      off.transform = `perspective(900px) ${turn}`; off.transformOrigin = hinge;
      on.transform = 'perspective(900px) rotateY(0deg)'; on.transformOrigin = hinge;
    }
    return [off, on];
  }
  const EASE = {
    slide: 'cubic-bezier(.16, 1, .3, 1)',
    bounce: 'cubic-bezier(.3, 1.42, .5, 1)',               // a value over 1 goes past the end, then settles
    swing: 'cubic-bezier(.2, .9, .25, 1.06)',
    out: 'cubic-bezier(.6, 0, .9, .4)', move: 'cubic-bezier(.3, 1.1, .4, 1)'
  };

  // The rows on screen right now, in order (while looping, from either copy).
  function visibleRows(root) {
    const s = stateOf(root), v = vertical(s.look.lb), all = [];
    const box = s.view.getBoundingClientRect();
    s.sets.forEach(x => [...x.el.children].forEach(el => {
      if (el.hidden) return;
      const r = el.getBoundingClientRect();
      if (v ? (r.bottom > box.top + 2 && r.top < box.bottom - 2) : (r.right > box.left + 2 && r.left < box.right - 2)) all.push(el);
    }));
    return all;
  }
  const recordOf = (s, el) => { for (const x of s.sets) for (const r of x.rows.values()) if (r.el === el) return r; return null; };

  function countTo(s, r, from, to, ms) {
    const id = (r.counting = {}), ev = s.ev, t0 = performance.now();
    const whole = Number.isInteger(from) && Number.isInteger(to);
    const tick = (now) => {
      if (r.counting !== id) return;                       // a newer count took over
      const t = Math.min(1, Math.max(0, (now - t0) / ms)), e = 1 - Math.pow(1 - t, 3);
      const v = t === 1 ? to : from + (to - from) * e;
      r.shown = whole ? Math.round(v) : v;
      r.num.textContent = scoreText(ev, whole ? r.shown : Math.round(v * 100) / 100);
      if (t < 1) requestAnimationFrame(tick); else { r.counting = null; r.shown = to; }
    };
    requestAnimationFrame(tick);
  }

  // Play keyframes; "backwards" holds the first one during the delay, so a
  // part waiting its turn is already off screen. Resolves false if cancelled.
  const run = (el, frames, opts, list) => {
    const a = el.animate(frames, opts);
    if (list) list.push(a);                                // [TIME] so release() can speed it up
    return a.finished.then(() => true, () => false);
  };

  /* [TIME] How long the entrance and exit take with this look. One place
     works it out, and enter(), exit() and the clock all use it, so they can't
     disagree.  T = one part's flight, step = the wait between two parts,
     first = when the first row sets off (after the header).
     s.pace is 1 normally, or less when everything has to go faster to fit. */
  function tempo(s, leaving) {
    const lb = s.look.lb, quick = calm(), k = s.pace * (leaving ? 0.6 : 1);
    const T = quick ? 1 : clamp(lb.time, 0.1, 4, 0.7) * 1000 * k;
    const step = quick || lb.reveal === 'together' ? 0 : clamp(lb.stagger, 0, 2000, 90) * k;
    const first = s.card ? T * 0.5 : s.head && !s.head.hidden && step ? Math.max(step, T * 0.25) : 0;
    return { T, step, first };
  }
  const rowsUp = (s) => s.geo ? s.geo.count : 0;           // rows on screen at once
  function enterLength(s) {
    const { T, step, first } = tempo(s);
    const last = first + Math.max(0, rowsUp(s) - 1) * step;
    return Math.max(T, last + (s.card ? T * 0.7 : T));
  }
  function exitLength(s) {
    const { T, step } = tempo(s, true);
    // strips: every row, then the header. While scrolling, one extra row can
    // be half in view.
    const parts = s.card ? 1 : rowsUp(s) + (s.head && !s.head.hidden ? 1 : 0) + (s.geo && s.geo.scroll ? 1 : 0);
    return T + Math.max(0, parts - 1) * step;
  }
  // [TIME] Wait for animations, but never much longer than they should take.
  // OBS pauses animations of a source that isn't visible; without this, the
  // board would wait there forever and be in the way of the next one.
  const settle = (jobs, ms) => Promise.race([Promise.all(jobs), wait(ms + 400)]);

  async function enter(root, alive) {
    const s = stateOf(root), lb = s.look.lb;
    const quick = calm(), { T, step, first } = tempo(s);   // [TIME]
    const ease = EASE[lb.motion] || EASE.slide;
    const rows = visibleRows(root), jobs = [];
    const order = lb.reveal === 'countdown' ? [...rows].reverse() : rows;

    const land = (el, at) => {                             // what happens as a row arrives
      const r = recordOf(s, el);
      if (lb.countUp && !quick && r && r.entry.value !== null && !r.entry.valueText) {
        r.num.textContent = scoreText(s.ev, 0); r.shown = 0;
        setTimeout(() => { if (alive() && r.el.isConnected) countTo(s, r, 0, r.entry.value, 800); }, at + T * 0.45);
      }
      // The board's celebration goes off as #1 lands.
      if (el.hasAttribute('data-first')) setTimeout(() => {
        if (!alive() || !el.isConnected) return;
        P.playAlert(s.card || el, styleFor(s.look, s.ev));
      }, at + T * 0.6);
    };

    if (s.card) {
      jobs.push(run(s.card, flyFrames(root, s.card, lb.motion), { duration: T, easing: ease, fill: 'backwards' }, s.flying));
      const [x, y] = vertical(lb) ? [lb.position === 'right' ? 26 : -26, 0] : [0, lb.position === 'bottom' ? 16 : -16];
      order.forEach((el, i) => {
        const at = first + i * step;
        land(el, at);
        jobs.push(run(el, [{ opacity: 0, translate: `${x}px ${y}px` }, { opacity: 1, translate: '0px 0px' }],
          { duration: T * 0.7, delay: at, easing: EASE.slide, fill: 'backwards' }, s.flying));
      });
    } else {
      if (!s.head.hidden) jobs.push(run(s.head, flyFrames(root, s.head, lb.motion), { duration: T, easing: ease, fill: 'backwards' }, s.flying));
      order.forEach((el, i) => {
        const at = first + i * step;
        land(el, at);
        jobs.push(run(el, flyFrames(root, el, lb.motion), { duration: T, delay: at, easing: ease, fill: 'backwards' }, s.flying));
      });
    }
    root.classList.add('osw-lb--live');                    // every animation is set up: safe to show
    await settle(jobs, enterLength(s));
    s.flying = [];
  }

  async function exit(root) {
    const s = stateOf(root), lb = s.look.lb;
    // [TIME] Hidden early: whoever asked is waiting, so be gone within 0.9 s.
    if (s.released && exitLength(s) > 900) s.pace *= 900 / exitLength(s);
    const { T, step } = tempo(s, true);                    // [TIME]
    if (s.scroll) s.scroll.pause();
    const parts = s.card ? [s.card] : [...visibleRows(root).reverse(), s.head].filter(el => !el.hidden);
    await settle(parts.map((el, i) => run(el, flyFrames(root, el, lb.motion).reverse(),
      { duration: T, delay: i * step, easing: EASE.out, fill: 'both' })), T + parts.length * step);
  }

  /* ======================================================================
     THE TIMELINE
     ----------------------------------------------------------------------
     [TIME] With `duration`, the END is fixed first and everything else is
     planned backwards from it:

       message                                                   deadline
         |  load  |  fly in  |          hold            |  fly out  |

     The sender only has to know the total. A slower look or a slow picture
     makes the hold shorter; the deadline never moves.
     ====================================================================== */
  const totalOf = (ev) => ev && ev.hold !== 'manual' && Number(ev.duration) > 0 ? clamp(ev.duration, 2, 3600, 12) * 1000 : 0;

  // Give pictures (and web fonts) a moment to load, so nobody slides in
  // without a face. Never longer than 1.2 s: a slow server mustn't hold up
  // the board. [TIME] On a short board, at most a fifth of its time.
  function picturesReady(root) {
    const imgs = [...root.querySelectorAll('.osw-lb__face img')], total = totalOf(stateOf(root).ev);
    const ready = [document.fonts.ready, ...imgs.map(im => im.decode ? im.decode().catch(() => {}) : null)];
    return Promise.race([Promise.all(ready), wait(total ? Math.min(1200, total * 0.2) : 1200)]);
  }

  async function play(root, event) {
    const s = stateOf(root);
    const tok = ++s.token;                                 // anything already playing sees a new number and quits
    const alive = () => s.token === tok;
    s.ev = cleanEvent(event);
    s.released = false; s.flying = []; s.pace = 1;
    const total = totalOf(s.ev);                           // [TIME] the clock starts now
    s.deadline = total ? performance.now() + total : 0;
    const phase = (name) => { s.phase = name; if (s.ev && s.ev.onPhase) s.ev.onPhase(name); };
    if (!s.ev.entries.length) { phase('idle'); s.ev = null; return; }    // nothing to rank yet: stay off screen

    teardown(root);
    phase('build');
    render(root);
    await picturesReady(root);
    if (!alive()) return;
    if (s.released) { teardown(root); s.ev = null; s.phase = 'idle'; return; }   // [TIME] hidden before it was even up
    layout(root);
    // [TIME] The animations may use up to 60% of what's left. More than that
    // and nobody could read the board, so they play faster instead.
    if (s.deadline) s.pace = Math.min(1, (s.deadline - performance.now()) * 0.6 / (enterLength(s) + exitLength(s)));

    phase('enter');
    await enter(root, alive);
    if (!alive()) return;

    phase('hold');
    const pass = startScroll(root);
    extendHold(s, pass);
    while (alive() && !s.released && performance.now() < s.until) await wait(Math.min(80, Math.max(5, s.until - performance.now())));
    if (!alive()) return;

    phase('exit');
    await exit(root);
    if (!alive()) return;
    teardown(root);
    const done = s.ev;
    s.ev = null; s.phase = 'idle';
    if (done.onPhase) done.onPhase('idle');
  }
  // A scrolling list always gets at least one full pass, so the last
  // person on it is never skipped.
  function extendHold(s, pass) {
    if (s.deadline) { s.until = s.deadline - exitLength(s); return; }   // [TIME] planned backwards
    // No hold in the payload: the board's Duration from the picker's Alerts
    // tab, if one was set there, else 12 seconds.
    const A = s.look.alerts || {}, own = A[boardKey(s.ev.board)] || {};
    const h = s.ev.hold !== undefined ? s.ev.hold : own.duration || (A.default || {}).duration || 12;
    s.until = h === 'manual' ? Infinity : performance.now() + Math.max(clamp(h, 1, 3600, 12) * 1000, pass || 0);
  }

  // Boards wait their turn: each job starts when the one before it ends.
  function enqueue(root, event) {
    const s = stateOf(root), gen = (s.gen = s.gen || 0);
    const job = s.chain.then(() => s.gen === gen ? play(root, event) : null);
    s.chain = job.catch(err => console.error('[OSW Leaderboard]', err));
    return job;
  }
  function stop(root) {
    const s = stateOf(root);
    s.token++; s.gen = (s.gen || 0) + 1;                   // quit what's playing, forget what's queued
    s.chain = Promise.resolve();
    teardown(root);
    s.ev = null; s.phase = 'idle';
  }
  function release(root) {
    const s = stateOf(root), busy = s.phase !== 'idle';
    s.released = true;
    // [TIME] Still flying in: finish that within 0.4 s. Speeding it up looks
    // natural; jumping to the end or turning around halfway doesn't.
    s.flying.forEach(a => {
      const t = a.effect.getComputedTiming(), left = t.endTime - (a.currentTime || 0);
      if (a.playState === 'running' && left > 400) a.updatePlaybackRate(left / 400);
    });
    return busy;
  }

  /* ======================================================================
     LIVE SCORES: rows slide to their new places
     ----------------------------------------------------------------------
     The FLIP technique. First: note where each row is. Last: put everything
     in its new order at once. Invert: shift each row back to where it was.
     Play: animate that shift to zero. The browser works out the layout, and
     only a cheap translate is ever animated.
     ====================================================================== */
  function setData(root, event) {
    const s = stateOf(root);
    const next = cleanEvent(Object.assign({}, event, { onPhase: s.ev && s.ev.onPhase }));
    if (!s.ev || !s.dock || !next.entries.length) return false;
    const busy = s.phase === 'hold';
    const spots = s.sets.map(x => new Map([...x.rows].map(([k, r]) => [k, r.el.hidden ? null : [r.el.offsetLeft, r.el.offsetTop, r.entry.rank]])));
    const sizeBefore = s.geo ? s.geo.total + '|' + s.geo.count + '|' + s.geo.scroll : '';

    if (event.hold === undefined) next.hold = s.ev.hold;
    if (event.duration === undefined) next.duration = s.ev.duration;      // [TIME]
    if (event.title === undefined) next.title = s.ev.title;
    if (event.subtitle === undefined) next.subtitle = s.ev.subtitle;
    s.ev = next;
    render(root);
    layout(root);
    if (!busy || calm()) return true;                      // still flying in: just correct the content

    s.sets.forEach((x, i) => {
      const was = spots[i]; if (!was) return;
      x.rows.forEach((r, key) => {
        const el = r.el; if (el.hidden) return;
        const old = was.get(key);
        if (!old) {                                        // new on the board: fly in from the edge
          el.animate(s.card ? [{ opacity: 0 }, { opacity: 1 }] : flyFrames(root, el, 'slide'), { duration: 650, delay: 180, easing: EASE.slide, fill: 'backwards' });
          return;
        }
        const dx = old[0] - el.offsetLeft, dy = old[1] - el.offsetTop;
        if (!dx && !dy) return;
        const up = r.entry.rank < old[2];
        if (up) {
          el.classList.add('is-climbing');                 // pass in front of the rows it overtakes
          if (!s.card) P.burst(el, 'impact', { impactFlash: 0.35, impactShake: 0, impactDuration: 600 });
        }
        el.animate([{ translate: `${dx}px ${dy}px` }, { translate: '0px 0px' }], { duration: 700, easing: EASE.move })
          .finished.catch(() => {}).then(() => el.classList.remove('is-climbing'));
      });
    });
    // Only restart the scroll when the list's length changed.
    if (s.geo.total + '|' + s.geo.count + '|' + s.geo.scroll !== sizeBefore) startScroll(root);
    return true;
  }

  /* handle(root, payload): everything an overlay has to call.
       show    this board is already up -> refresh its scores and its time
               otherwise -> queue it
       update  refresh it if it's up, otherwise ignore
       hide    slide out now and forget the queue */
  function handle(root, payload) {
    const p = payload || {}, s = stateOf(root), op = String(p.op || 'show').toLowerCase();
    if (op === 'hide') { s.gen = (s.gen || 0) + 1; s.chain = s.phase === 'idle' ? Promise.resolve() : s.chain; release(root); return; }
    const up = s.ev && (s.phase === 'hold' || s.phase === 'enter') && boardKey(s.ev.board) === boardKey(p.board);
    if (up) {
      if (!setData(root, p) || op !== 'show') return;
      const total = totalOf(s.ev);                         // [TIME] "show" again = its full time again
      s.deadline = total ? performance.now() + total : 0;
      if (s.phase === 'hold') extendHold(s, 0);
      return;
    }
    if (op === 'show') enqueue(root, p);
  }

  /* ======================================================================
     THE LOOK
     ====================================================================== */
  function setLook(root, changes) {
    const s = stateOf(root), L = s.look;
    Object.entries(changes || {}).forEach(([k, v]) => {
      if (k === '_overrides') return;
      if (k === 'lb') L.lb = Object.assign(clone(DEFAULT_LOOK.lb), L.lb, v || {});
      else if (k === 'alerts') L.alerts = v || clone(DEFAULT_LOOK.alerts);
      else if (k === 'design') L.design = DESIGNS.some(d => d.id === v) ? v : 'strips';
      else if (v === null || v === undefined) delete L[k];
      else L[k] = v;
    });
    const lb = L.lb;
    lb.position = oneOf(lb.position, ['left', 'right', 'top', 'bottom']);
    lb.align = oneOf(lb.align, ['center', 'start', 'end']);
    lb.scroll = oneOf(lb.scroll, ['off', 'loop', 'return']);
    if (s.ev && s.dock && s.phase !== 'exit') {             // on screen: restyle it in place
      const live = root.classList.contains('osw-lb--live');
      render(root);
      if (s.phase !== 'build') layout(root);
      if (live) root.classList.add('osw-lb--live');
      if (s.phase === 'hold' && s.deadline) extendHold(s, 0);             // [TIME] another speed = another start of the exit
      if (s.phase === 'hold') { if (s.geo.scroll) startScroll(root); else if (s.scroll) { s.scroll.cancel(); s.scroll = null; } }
    }
    return L;
  }

  // Show a WHOLE saved look. Works out what changed and returns those names.
  // A first look replaces the defaults: library keys it doesn't mention go
  // back to the LIBRARY's default, so the board matches the other widgets.
  function update(root, style) {
    const s = stateOf(root), next = clone(style && typeof style === 'object' ? style : {}), prev = s.shownLook;
    s.shownLook = next;
    const base = prev || Object.fromEntries(Object.keys(DEFAULT_LOOK).map(k => [k, undefined]));
    const changes = {}, names = [];
    new Set(Object.keys(base).concat(Object.keys(next))).forEach(k => {
      if (k === '_overrides' || (prev && same(prev[k], next[k]))) return;
      if (k === 'lb') {
        const a = Object.assign({}, DEFAULT_LOOK.lb, prev && prev.lb), b = Object.assign({}, DEFAULT_LOOK.lb, next.lb);
        Object.keys(b).forEach(x => { if (!prev || !same(a[x], b[x])) names.push('lb.' + x); });
        changes.lb = b;
      } else { changes[k] = k in next ? next[k] : null; names.push(k); }
    });
    if (names.length) setLook(root, changes);
    return names;
  }
  const defaults = () => clone(DEFAULT_LOOK);

  /* ======================================================================
     [OPTIONS] For the style picker's "Leaderboard" tab (osw-get-options).
     Same field format as OSWAchievement, so the picker needs no changes.
     ====================================================================== */
  const SECTIONS = [
    { title: 'Where it sits', hint: 'left and right stack, top and bottom line up', fields: [
      { type: 'segment', key: 'lb.position', label: 'Position', replay: true,
        options: [{ v: 'left', l: 'Left' }, { v: 'right', l: 'Right' }, { v: 'top', l: 'Top' }, { v: 'bottom', l: 'Bottom' }] },
      { type: 'segment', key: 'lb.align', label: 'Along that edge', replay: true,
        options: [{ v: 'start', l: 'Top / left' }, { v: 'center', l: 'Middle' }, { v: 'end', l: 'Bottom / right' }] },
      { type: 'range', key: 'lb.edge', label: 'Distance from the edge', min: 0, max: 200, step: 2, unit: 'px' },
      { type: 'toggle', key: 'lb.mirror', label: 'On the right, put pictures by the screen edge' } ] },
    { title: 'Size', hint: 'row height scales everything in a row', fields: [
      { type: 'range', key: 'lb.row', label: 'Row height', min: 36, max: 140, step: 2, unit: 'px' },
      { type: 'range', key: 'lb.leader', label: 'Make #1 bigger', min: 1, max: 1.6, step: 0.1, unit: '×' },
      { type: 'range', key: 'lb.width', label: 'Width (left / right)', min: 220, max: 800, step: 10, unit: 'px' },
      { type: 'range', key: 'lb.card', label: 'Entry width (top / bottom)', min: 160, max: 520, step: 10, unit: 'px' },
      { type: 'range', key: 'lb.gap', label: 'Space between rows', min: 0, max: 40, step: 1, unit: 'px' } ] },
    { title: 'What it shows', hint: '', fields: [
      { type: 'range', key: 'lb.rows', label: 'Rows on screen', min: 1, max: 15, step: 1, unit: '' },
      { type: 'select', key: 'lb.rank', label: 'Rank', options: [{ v: 'medal', l: 'Medals for the top 3' }, { v: 'number', l: 'Numbers' }, { v: 'off', l: 'Hidden' }] },
      { type: 'select', key: 'lb.rowColor', label: 'Row color', options: [{ v: 'theme', l: 'Theme accent' }, { v: 'podium', l: 'Gold, silver, bronze' }, { v: 'platform', l: 'Each platform’s color' }] },
      { type: 'select', key: 'lb.effectOn', label: 'Effect runs on', options: [{ v: 'top', l: 'Header and #1' }, { v: 'first', l: '#1 only' }, { v: 'all', l: 'Every row' }] },
      { type: 'toggle', key: 'lb.header', label: 'Header with the leaderboard’s name' },
      { type: 'toggle', key: 'lb.avatar', label: 'Profile pictures' },
      { type: 'toggle', key: 'lb.badge', label: 'Platform icon on the picture' },
      { type: 'toggle', key: 'lb.value', label: 'Scores' },
      { type: 'toggle', key: 'lb.move', label: 'Up / down arrows' },
      { type: 'toggle', key: 'lb.meter', label: 'Fill each row in proportion to #1' } ] },
    { title: 'Scrolling', hint: 'when there are more entries than rows', fields: [
      { type: 'segment', key: 'lb.scroll', label: 'Scroll', replay: true,
        options: [{ v: 'off', l: 'Off' }, { v: 'loop', l: 'Endless loop' }, { v: 'return', l: 'Down and back' }] },
      { type: 'range', key: 'lb.max', label: 'Entries in the list', min: 5, max: 50, step: 1, unit: '' },
      { type: 'range', key: 'lb.speed', label: 'Speed', min: 10, max: 200, step: 5, unit: 'px/s' } ] },
    { title: 'Entrance', hint: 'the exit plays it backwards', fields: [
      { type: 'segment', key: 'lb.motion', label: 'Movement', replay: true,
        options: [{ v: 'slide', l: 'Slide' }, { v: 'bounce', l: 'Bounce' }, { v: 'swing', l: 'Swing' }] },
      { type: 'segment', key: 'lb.reveal', label: 'Order', replay: true,
        options: [{ v: 'top', l: '#1 first' }, { v: 'countdown', l: 'Count down to #1' }, { v: 'together', l: 'All at once' }] },
      { type: 'range', key: 'lb.time', label: 'Time per row', min: 0.2, max: 2, step: 0.1, unit: 's', replay: true },
      { type: 'range', key: 'lb.stagger', label: 'Wait between rows', min: 0, max: 800, step: 10, unit: 'ms', replay: true },
      { type: 'toggle', key: 'lb.countUp', label: 'Scores count up', replay: true } ] }
  ];
  const DESIGNS = [
    { id: 'strips', label: 'Strips', blurb: 'The header and every row are their own panels, flying in one after another.', sections: SECTIONS },
    { id: 'card', label: 'One Card', blurb: 'A single panel holds the whole list. It slides in, then its rows appear.', sections: SECTIONS }
  ];
  const describe = () => ({ tab: 'Leaderboard', designKey: 'design', designs: clone(DESIGNS), defaults: { design: DEFAULT_LOOK.design, lb: clone(DEFAULT_LOOK.lb) } });
  // For 'osw-get-alerts': every board is a kind.
  const kinds = () => Object.entries(BOARDS).map(([id, b]) => ({ id, label: b.label, platforms: [], example: b.headline }));

  /* Made-up people for previews and the picker. */
  const NAMES = ['PixelPilot42', 'LateNightLuna', 'Thee_Gerald', 'NovaKnight', 'CaptainWaffles', 'quietstorm', 'RetroRosa', 'ByteSizedBen', 'MapleMoth',
    'ZeroLagZoe', 'GrizzlyGamer', 'TacoTuesdayTim', 'EchoVale', 'SirSpawnsALot', 'bluejay_77', 'WanderingWren', 'CritHitKira', 'DustyJoystick', 'NightOwl_TV', 'Ferngully'];
  function sample(id, count = 12) {
    const top = { achievements: 2450, 'watch-streaks': 48, 'watch-time': 312, 'gifted-subs': 120, bits: 25400, donations: 350, chatters: 8120 }[boardKey(id)] || 100;
    const entries = NAMES.slice(0, Math.min(count, NAMES.length)).map((user, i) => ({
      id: 'sample' + i, user, platform: ['twitch', 'youtube', 'twitch', 'kick'][i % 4],
      value: Math.max(1, Math.round(top * Math.pow(0.84, i))), previousRank: [1, 4, 2, 3, 5, 8, 6, 7][i] || i + 1 }));
    return { event: 'OSW_Leaderboard', op: 'show', board: boardKey(id) || 'achievements', subtitle: 'All time', hold: 12, entries };
  }

  return { VERSION: '0.2.0', handle, play, enqueue, setData, stop, release, setLook, update, defaults, describe, kinds, sample, registerBoard,
    BOARDS, DESIGNS, DEFAULT_LOOK, REPLAY_KEYS, phase: (root) => stateOf(root).phase };
})();
