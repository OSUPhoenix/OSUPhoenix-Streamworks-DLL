/* osw-achievement.js — the Achievements reveal component (v0.9).
   Needs osw-panels.js 1.9+ first. Ships next to it in OSWData/osw-panels/.
   v0.9 ★ 2026-12-31: the background no longer goes missing after a few
   alerts. Each alert ends by fading the panel to invisible, and the next
   one has to CANCEL that fade. reset() asked the browser for the list of
   animations (getAnimations), but OBS's browser drops a finished animation
   from that list once it tidies its memory, even though the animation still
   applies. So the fade stayed on: text and coin, no panel. Now we keep our
   own list (see `ours`), so nothing can be missed.
   v0.8 ★ 2026-12-16: nothing shows between alerts. The root gets the class
   osw-ach--live while an alert plays; the CSS only shows the panel while
   it's there.
   v0.7 [DESIGNS]: an achievement DESIGN is now a choice in the look
   (`design`). "Coin Pop & Stretch" (id "coin-stretch") is the first one: the
   coin bounces in, the bar stretches out of it, the coin flips to the
   viewer's picture. More designs plug in with registerDesign(). The overlay's
   markup is now just <div class="osw-ach"></div>: each design builds its own
   parts inside it (old pages that still carry the coin markup keep working).
   describe() tells the style picker which designs exist and which settings
   each one has, so the picker draws the "Achievement" tab from it.
   v0.6: update(root, style) shows a whole saved look cheaply (like
   OSWPanels.update); _overrides (the style picker's list of a widget's own
   changes) is never passed on to the panel. */
/* =====================================================================
   [LIBRARY] OSWAchievement
   ---------------------------------------------------------------------
   setLook(root, look)        live tweaks (merges, like apply())
   setLook(root, look, { fresh: true })   a whole saved look.json (replaces)
   play(root, event)          one reveal; returns a Promise
   enqueue(root, event)       play after any current/queued one
   stop(root)                 cancel current + queued
   release(root)              end a hold: "manual" hold early

   look = {                                  (flat, like every look.json)
     shape, skin, texture, effect, accent,   any OSWPanels.apply() keys...
     font, fontIsGoogle, weight, fontScale,  ...including the text ones
     text, textDim, strokeWidth, strokeColor, textShadow,
     labelColor: "accent" | "#hex",          this widget's own keys:
     coin:   { placement: "left"|"center"|"right", bounce: 0-2,
               arcs: { count, length, speed, direction }, front, back },
     layout: { fill, maxGrow, align: "center"|"coin", margin },
     alerts: { default: {...}, standard: { color, headline }, ... }
   }
   event = { type, user, title, label, avatar, hold (ms or "manual"), speed }

   The timeline uses the Web Animations API: el.animate(keyframes, options)
   returns an Animation whose .finished is a Promise, so the sequence reads
   top to bottom with await, and the hold time can change per alert.
   ===================================================================== */
const OSWAchievement = (() => {
  // The glitter skin is part of the library from 1.9.0.
  if (!OSWPanels.SKINS.includes('glitter')) console.warn('[OSW Achievement] osw-panels 1.9+ is needed for the glitter skin.');

  // Phase lengths in ms, measured from the 6 s Blender render (20 ms frames).
  // coinIn is longer than 0.1 so the bounce has room to read.
  const T = { coinIn: 1000, open: 520, flip: 600, textIn: 500, flipBack: 600, textOut: 300, close: 450, coinOut: 550 };
  const PHASES = ['Coin in', 'Open', 'Reveal', 'Text', 'Hold', 'Flip back', 'Close', 'Coin out'];
  const EASE = {
    out:   'cubic-bezier(.22,1,.36,1)',
    in:    'cubic-bezier(.55,0,1,.45)',
    inOut: 'cubic-bezier(.65,0,.35,1)'
  };
  // The kinds this widget has, for the style picker's Alerts tab
  // (same idea as the Info Panel's ALERT_KINDS)
  const TYPES = [
    { id: 'standard',   label: 'Standard' },
    { id: 'multiplier', label: 'Multiplier' },
    { id: 'hype-train', label: 'Hype Train' },
    { id: 'exclusive',  label: 'Exclusive' }
  ];
  // v0.4: the look is FLAT, like every widget's look.json. Everything that
  // isn't one of OWN_KEYS is a normal OSWPanels.apply() style (shape, skin,
  // colors, fonts...), so the picker's existing tabs edit it unchanged.
  // apply() ignores keys it doesn't know, so the widget's own keys can sit
  // in the same object.
  const OWN_KEYS = ['design', 'coin', 'layout', 'alerts', 'labelColor', '_overrides'];
  const DEFAULT_LOOK = {
    // ---- panel + text: library keys ----
    shape: 'pill', skin: 'glitter', texture: 'none', effect: 'none', accent: '#e01b24',
    font: 'Barlow Semi Condensed', fontIsGoogle: true, weight: 700,
    text: '#f4f5f7', textDim: '#c9ccd3', textShadow: '0 2px 4px rgba(0,0,0,.8)',
    // ---- this widget's own keys ----
    design: 'coin-stretch',        // [DESIGNS] which achievement design (animation + parts)
    labelColor: 'accent',          // "accent" = the type color, lightened; or any color
    coin: { placement: 'left', bounce: 1, arcs: { count: 2, length: 0.4, speed: 3.2, direction: 'cw' }, front: null, back: null },
    // (was "text" in v0.3, renamed: the library already uses `text` for the text color)
    // fill: grow the title into empty space. maxGrow: largest size, as a
    // multiple of the normal size. align: "center" splits leftover space
    // evenly, "coin" keeps the text against the coin. margin: px kept clear
    // at the far end, on top of the shape's own safe area.
    layout: { fill: true, maxGrow: 1.6, align: 'center', margin: 16 },
    alerts: {
      default:      { bursts: [], headline: 'Achievement Unlocked' },   // no particles until we add yours
      standard:     { color: 'theme' },      // follows the theme: alert color, else accent (v0.5)
      multiplier:   { color: '#ffb020', headline: 'Multiplier Achievement' },
      'hype-train': { color: '#9147ff', headline: 'Hype Train Achievement' },
      exclusive:    { color: '#d7dbe3', headline: 'Exclusive Achievement' }
    }
  };

  const looks = new WeakMap();     // root -> current look
  const chains = new WeakMap();    // root -> promise of the last queued job
  const tokens = new WeakMap();    // root -> number; bumping it cancels
  const current = new WeakMap();   // root -> the event on screen (for live recolor)
  const releases = new WeakMap();  // root -> function that ends a manual hold
  const known = new Set();         // every root set up, for re-fitting when fonts arrive

  // A Google font downloads AFTER the look is applied, and it's a different
  // width than the fallback font, so re-fit any alert on screen when it lands.
  document.fonts.addEventListener('loadingdone', () => known.forEach(r => { if (current.has(r)) layoutText(r); }));

  // ---------- default art (generated SVG, so it follows the type color) ----------
  const safeColor = (c, fb = '#e01b24') => /^#[0-9a-f]{3,8}$/i.test(c || '') ? c : fb;
  const esc = s => String(s).replace(/[&<>"']/g, ch => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[ch]);
  const svgUrl = svg => 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg);
  const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, Number(v) || 0));

  function starPoints(cx, cy, R, r) {
    const pts = [];
    for (let i = 0; i < 10; i++) {
      const a = -Math.PI / 2 + i * Math.PI / 5, rad = i % 2 ? r : R;
      pts.push((cx + Math.cos(a) * rad).toFixed(1) + ',' + (cy + Math.sin(a) * rad).toFixed(1));
    }
    return pts.join(' ');
  }

  function defaultCoin(kind, color) {
    const a = safeColor(color);
    const trophy =
      `<g fill="none" stroke="url(#s)" stroke-width="7" stroke-linecap="round">
         <path d="M68 66H52c0 20 8 30 22 32"/><path d="M132 66h16c0 20-8 30-22 32"/></g>
       <path d="M66 56h68v22c0 26-15 42-34 46-19-4-34-20-34-46z" fill="url(#s)"/>
       <path d="M93 122h14v16H93z" fill="url(#s)"/>
       <path d="M78 138h44l5 14H73z" fill="url(#s)"/>
       <polygon points="${starPoints(100, 84, 13, 5.5)}" fill="${a}"/>`;
    const star = `<polygon points="${starPoints(100, 102, 48, 20)}" fill="url(#s)" stroke="${a}" stroke-width="3" stroke-linejoin="round"/>`;
    return svgUrl(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 200">
      <defs>
        <linearGradient id="s" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stop-color="#fbfbfd"/><stop offset=".42" stop-color="#9ea1aa"/>
          <stop offset=".58" stop-color="#e3e5ea"/><stop offset="1" stop-color="#5d6069"/></linearGradient>
        <radialGradient id="m" cx=".5" cy=".35" r=".7">
          <stop offset="0" stop-color="#34343b"/><stop offset=".65" stop-color="#151518"/><stop offset="1" stop-color="#08080a"/></radialGradient>
      </defs>
      <circle cx="100" cy="100" r="99" fill="url(#s)"/>
      <circle cx="100" cy="100" r="92" fill="${a}"/>
      <circle cx="100" cy="100" r="86" fill="url(#m)"/>
      <circle cx="100" cy="100" r="79" fill="none" stroke="#c9ccd3" stroke-opacity=".35" stroke-width="2" stroke-dasharray="1.5 4.5"/>
      ${kind === 'back' ? star : trophy}
    </svg>`);
  }

  // Fallback avatar: initials on a color gradient. "PixelPilot42" -> "PP"
  function initialsAvatar(name, color) {
    const caps = (name || '').match(/\p{Lu}/gu) || [];
    const letters = (caps.length ? caps.slice(0, 2).join('') : (name || '').replace(/[^\p{L}\p{N}]/gu, '').slice(0, 1).toUpperCase()) || '?';
    return svgUrl(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 200">
      <defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1">
        <stop offset="0" stop-color="${safeColor(color)}"/><stop offset="1" stop-color="#16161a"/></linearGradient></defs>
      <rect width="200" height="200" fill="url(#g)"/>
      <text x="100" y="100" dy=".35em" text-anchor="middle" font-family="Arial,sans-serif" font-weight="700" font-size="84" fill="#fff">${esc(letters)}</text>
    </svg>`);
  }

  // Arcs as a conic-gradient: `count` segments spaced evenly, each `length`
  // of its slot, fading accent -> white-hot -> accent. Between segments the
  // color stops go transparent -> transparent, so nothing is drawn there.
  function arcGradient(count, length) {
    const n = Math.round(clamp(count, 1, 12)), slot = 360 / n, len = slot * clamp(length, 0.05, 0.95);
    const stops = [];
    for (let i = 0; i < n; i++) {
      const a = i * slot, f = x => (a + len * x).toFixed(2) + 'deg';
      stops.push(`transparent ${f(0)}`, `var(--ach-accent) ${f(.12)}`, `var(--ach-hot) ${f(.5)}`, `var(--ach-accent) ${f(.88)}`, `transparent ${f(1)}`);
    }
    return `conic-gradient(from 20deg, ${stops.join(', ')}, transparent 360deg)`;
  }

  // ---------- helpers ----------
  const cssUrl = src => `url("${String(src).replace(/"/g, '%22')}")`;
  const wait = ms => new Promise(r => setTimeout(r, ms));
  // ★ v0.9: every animation we start, per overlay root, so reset() can cancel
  // them all. A plain list of our own is reliable; the browser's isn't (see
  // the top of the file). Holding them here also keeps the browser from
  // tidying them away early.
  const ours = new WeakMap();      // root -> Set of Animations
  // fill:'forwards' keeps the end state after an animation finishes
  const run = (el, frames, opts) => {
    const a = el.animate(frames, { fill: 'forwards', ...opts });
    const root = el.closest('.osw-ach');
    if (root) {
      if (!ours.has(root)) ours.set(root, new Set());
      ours.get(root).add(a);
    }
    return a.finished;
  };
  // ★ v0.8: the root carries this class only while an alert plays.
  const LIVE = 'osw-ach--live';

  // ---------- [DESIGNS] ----------
  // A design = the parts inside the root + how they move. Every design
  // shares the library panel (.osw-ach__bar, so shape/skin/texture/colors
  // from the theme work) and the text lines; what's around them and the
  // timeline are its own.
  //
  // Adding one (in its own file, after this one):
  //   OSWAchievement.registerDesign('slide-banner', {
  //     label: 'Slide Banner', blurb: 'One line about how it moves.',
  //     markup: '<div class="osw-ach__bar" data-osw-manual data-osw-safe="off"></div> ...',
  //     key: 'slide', defaults: { ... },      // its own settings: look.slide
  //     sections: [ ...fields, as below ],    // what the picker shows for it
  //     look(root, look, api) { },            // after the shared look is applied
  //     play(root, event, api) { }            // one alert; return a Promise
  //   });
  // api = { parts, run, wait, alive, colorFor, styleFor, layoutText, EASE }
  //
  // Field types the picker understands (key = a path in the look):
  //   segment { key, label, options: [{ v, l }] }        a row of buttons
  //   range   { key, label, min, max, step, unit }       unit: px, s, ×, %
  //   select  { key, label, options: [{ v, l }] }
  //   toggle  { key, label }
  //   image   { key, label, empty }                      picked from the PC, saved in the look
  //   color   { key, label, auto: { v, l } }             a color, or an "automatic" value
  //   replay: true on a field = changing it replays the entrance (the picker
  //   can't show a bounce on a panel that's already open).
  const COIN_MARKUP =
    '<div class="osw-ach__bar" data-osw-manual data-osw-safe="off"></div>' +
    '<div class="osw-ach__text osw-ach__main"><div class="osw-ach__label"></div><div class="osw-ach__title"></div><div class="osw-ach__user"></div></div>' +
    '<div class="osw-ach__text osw-ach__side"><div class="osw-ach__label osw-ach__by">Earned by</div><div class="osw-ach__user"></div></div>' +
    '<div class="osw-medal">' +
      '<div class="osw-medal__face osw-medal__face--coin osw-medal__face--front"></div>' +
      '<div class="osw-medal__face osw-medal__face--avatar"><img alt=""></div>' +
      '<div class="osw-medal__face osw-medal__face--coin osw-medal__face--back"></div>' +
      '<div class="osw-medal__arcs"><i></i></div>' +
    '</div>';
  const DESIGNS = {
    'coin-stretch': {
      id: 'coin-stretch', builtIn: true,
      label: 'Coin Pop & Stretch',
      blurb: 'A coin bounces in, the bar stretches out from behind it, and the coin flips to the viewer’s picture.',
      markup: COIN_MARKUP, key: 'coin',
      sections: [
        { title: 'The coin', hint: 'Where it lands and how it bounces in.', fields: [
          { type: 'segment', key: 'coin.placement', label: 'Placement', replay: true,
            options: [{ v: 'left', l: 'Left' }, { v: 'center', l: 'Center' }, { v: 'right', l: 'Right' }] },
          { type: 'range', key: 'coin.bounce', label: 'Bounce', min: 0, max: 2, step: 0.1, unit: '×', replay: true },
          { type: 'image', key: 'coin.front', label: 'Coin front', empty: 'Trophy (follows the type color)' },
          { type: 'image', key: 'coin.back', label: 'Coin back', empty: 'Star (follows the type color)' }
        ] },
        { title: 'Glow arcs', hint: 'The glowing rings that spin around the coin.', fields: [
          { type: 'range', key: 'coin.arcs.count', label: 'Arcs', min: 1, max: 6, step: 1, unit: '' },
          { type: 'range', key: 'coin.arcs.length', label: 'Arc length', min: 0.1, max: 0.9, step: 0.05, unit: '%' },
          { type: 'range', key: 'coin.arcs.speed', label: 'One turn every', min: 0.4, max: 10, step: 0.1, unit: 's' },
          { type: 'select', key: 'coin.arcs.direction', label: 'Direction',
            options: [{ v: 'cw', l: 'Clockwise' }, { v: 'ccw', l: 'Counter-clockwise' }, { v: 'still', l: 'Still' }] }
        ] },
        { title: 'Text', hint: 'How the text fills the bar.', fields: [
          { type: 'color', key: 'labelColor', label: 'Label color', auto: { v: 'accent', l: 'Follow the type color' } },
          { type: 'toggle', key: 'layout.fill', label: 'Grow the title to fill empty space' },
          { type: 'range', key: 'layout.maxGrow', label: 'Largest title size', min: 1, max: 2.5, step: 0.1, unit: '×' },
          { type: 'segment', key: 'layout.align', label: 'Space left over', options: [{ v: 'center', l: 'Center the text' }, { v: 'coin', l: 'Keep by the coin' }] },
          { type: 'range', key: 'layout.margin', label: 'Margin from the far end', min: 0, max: 120, step: 2, unit: 'px' }
        ] }
      ]
    }
  };
  const designOf = (look) => DESIGNS[look && look.design] || DESIGNS['coin-stretch'];
  function registerDesign(id, def) {
    if (!/^[a-z0-9-]{1,40}$/.test(id) || !def || typeof def.play !== 'function' || !def.markup) {
      console.warn('[OSW Achievement] registerDesign: needs an id like "slide-banner", markup and play().'); return false;
    }
    DESIGNS[id] = Object.assign({ label: id, blurb: '', sections: [] }, def, { id, builtIn: false });
    if (def.key && def.defaults && !(def.key in DEFAULT_LOOK)) DEFAULT_LOOK[def.key] = structuredClone(def.defaults);
    return true;
  }
  // Build the design's parts inside the root (once per design change).
  // A page that already has the coin markup (overlays made before v0.7) is
  // left alone.
  const mounted = new WeakMap();   // root -> design id
  function mount(root, def) {
    if (mounted.get(root) === def.id) return;
    const hasCoinMarkup = !!root.querySelector('.osw-medal');
    if (!(def.id === 'coin-stretch' && hasCoinMarkup && !mounted.has(root))) {
      root.getAnimations({ subtree: true }).forEach(a => a.cancel());
      root.innerHTML = def.markup;
    }
    root.dataset.design = def.id;
    mounted.set(root, def.id);
  }

  function parts(root) {
    const q = s => root.querySelector(s);
    return {
      bar: q('.osw-ach__bar'), medal: q('.osw-medal'),
      front: q('.osw-medal__face--front'), back: q('.osw-medal__face--back'),
      avatar: q('.osw-medal__face--avatar'), avatarImg: q('.osw-medal__face--avatar img'),
      arcs: q('.osw-medal__arcs'), spinner: q('.osw-medal__arcs i'),
      label: q('.osw-ach__main .osw-ach__label'), title: q('.osw-ach__title'),
      users: [...root.querySelectorAll('.osw-ach__user')],
      blocks: [...root.querySelectorAll('.osw-ach__text')]
    };
  }

  // Cancel our own script animations so everything snaps back to the CSS
  // starting state. CSS animations (glitter twinkle, arc spin, library
  // effects) keep running.
  function reset(root) {
    // ★ v0.9: our own list first: it's complete, the browser's may not be.
    const mine = ours.get(root);
    if (mine) { mine.forEach(a => a.cancel()); mine.clear(); }
    root.getAnimations({ subtree: true }).forEach(a => { if (!(a instanceof CSSAnimation)) a.cancel(); });
    const m = parts(root).medal; if (m) m.style.translate = '';
  }

  // ---------- text layout ----------
  // How far text must stay from each END of the panel, for this shape.
  // The library already knows how to measure that: updateSafeArea() scans
  // the shape that's really drawn (slants, curves, frame) and returns the
  // largest safe box as insets. The bar normally has measuring turned off
  // (data-osw-safe="off") because its width animates; here we switch it on
  // for one measurement at full width, then off again.
  function farInsets(p, W, H) {
    const bar = p.bar;
    const keepWidth = bar.style.width;
    bar.style.width = W + 'px';                 // (a running width animation wins anyway, also at W)
    bar.dataset.oswSafe = 'on';
    const s = OSWPanels.updateSafeArea(bar);
    bar.dataset.oswSafe = 'off';
    bar.style.width = keepWidth;
    const fallback = H * 0.36;
    return s ? { l: s.l, r: s.r } : { l: fallback, r: fallback };
  }

  const shown = el => !el.hidden && getComputedStyle(el).display !== 'none';

  // Lay out every visible text block for the alert on screen:
  //   1. far edge = safe inset + margin
  //   2. grow the block's "hero" line (title; username on center's right
  //      side) 1px at a time until it no longer fits, then step back
  //   3. if it's still too long at normal size, shrink it (down to 55%)
  //   4. split what's left over, so the group sits centred in its area
  function layoutText(root) {
    const look = looks.get(root), p = parts(root);
    const W = root.clientWidth, H = root.clientHeight, t = look.layout;
    const far = farInsets(p, W, H), m = clamp(t.margin, 0, 300);
    root.style.setProperty('--ach-far-l', Math.round(far.l + m) + 'px');
    root.style.setProperty('--ach-far-r', Math.round(far.r + m) + 'px');

    p.blocks.forEach(blk => { blk.style.paddingLeft = blk.style.paddingRight = ''; });
    p.blocks.filter(shown).forEach(blk => {
      const isSide = blk.classList.contains('osw-ach__side');
      const hero = blk.querySelector(isSide ? '.osw-ach__user' : '.osw-ach__title');
      const lines = [...blk.children].filter(shown);
      if (!hero || !shown(hero)) return;

      // Height of the whole group of lines (they're stacked with a gap)
      const gap = parseFloat(getComputedStyle(blk).rowGap) || 0;
      const groupH = () => lines.reduce((h, l) => h + l.offsetHeight, 0) + gap * (lines.length - 1);
      const roomH = H * 0.84;
      // "Doesn't fit": wider than its block, more lines than allowed (center
      // wraps to 2), or the group taller than the panel's inside.
      // The line-count test only runs when the hero may wrap, and allows half
      // a line of slack: many fonts draw a pixel or two outside their line
      // box (their ascent is taller than line-height), which isn't a 3rd line.
      const wraps = getComputedStyle(hero).whiteSpace !== 'nowrap';
      const tooManyLines = () => wraps && hero.scrollHeight > hero.clientHeight + parseFloat(getComputedStyle(hero).fontSize) * 0.5;
      // Width is strict: even a fraction of a pixel over makes the browser draw "…".
      const over = () => hero.scrollWidth > hero.clientWidth || tooManyLines() || groupH() > roomH;

      // The other lines (label, username) never grow, but they shrink if
      // their side is narrow (center placement), down to 60%. Done first,
      // because the hero's height limit depends on their size.
      lines.filter(l => l !== hero).forEach(l => {
        l.style.fontSize = '';
        let s = parseFloat(getComputedStyle(l).fontSize);
        const floor = s * 0.6;
        while (l.scrollWidth > l.clientWidth + 1 && s > floor) l.style.fontSize = (--s) + 'px';
      });

      hero.style.fontSize = '';
      const base = parseFloat(getComputedStyle(hero).fontSize);
      let size = base;
      if (t.fill) {
        const max = base * clamp(t.maxGrow, 1, 3);
        while (size + 1 <= max) {
          hero.style.fontSize = (size + 1) + 'px';
          if (over()) { hero.style.fontSize = size + 'px'; break; }
          size++;
        }
      }
      const min = base * 0.55;
      while (over() && size > min) hero.style.fontSize = (--size) + 'px';

      // Leftover space: half of it goes on the coin side, which pushes the
      // group to the middle of its area. (Lines still share one edge.)
      if (t.align === 'center') {
        const widest = Math.max(...lines.map(l => l.offsetWidth));
        const spare = blk.clientWidth - widest;
        if (spare > 2) {
          const towardCoinIsLeft = isSide || look.coin.placement === 'left';
          blk.style[towardCoinIsLeft ? 'paddingLeft' : 'paddingRight'] = Math.floor(spare / 2) + 'px';
        }
      }
    });
  }

  // ---------- look ----------
  // The library part of a look: everything except this widget's own keys.
  const panelStyle = look => Object.fromEntries(Object.entries(look).filter(([k]) => !OWN_KEYS.includes(k)));

  // Copy the text tokens from the panel (where apply() and the skin set them)
  // to the component's root, where the text can inherit them. Computed values
  // are used, so a skin's own defaults come along too, and something like
  // "0 0 8px var(--osw-accent)" arrives with the real color filled in.
  const TEXT_TOKENS = ['--osw-font', '--osw-text', '--osw-text-dim', '--osw-weight', '--osw-stroke-w',
    '--osw-stroke-color', '--osw-text-shadow', '--osw-font-scale'];
  function syncTextTokens(root) {
    // Clear our copies FIRST. The panel sits inside the root, and custom
    // properties inherit downward, so a token the panel doesn't set itself
    // (like --osw-font-scale) would otherwise be inherited from our own old
    // copy, read back, and copied again: a loop that can never reset.
    TEXT_TOKENS.forEach(t => root.style.removeProperty(t));
    const cs = getComputedStyle(parts(root).bar);   // read after clearing: styles recompute on access
    TEXT_TOKENS.forEach(t => {
      const v = cs.getPropertyValue(t).trim();
      if (v) root.style.setProperty(t, v); else root.style.removeProperty(t);
    });
    const lc = looks.get(root)?.labelColor;
    if (lc && lc !== 'accent') root.style.setProperty('--ach-label-color', lc);
    else root.style.removeProperty('--ach-label-color');
  }

  // The picker's theme keys (INTEGRATION.md, "Theme vs. entire look").
  const THEME_KEYS = ['accent', 'accent2', 'alert', 'text', 'textDim', 'fill', 'font', 'fontIsGoogle', 'fontScale', 'weight',
    'strokeWidth', 'strokeColor', 'textShadow', 'textureColor', 'frameColor'];

  // setLook(root, look)                  merge a few changes (live tweaks)
  // setLook(root, look, { fresh: true }) replace the whole look: use this for
  //   a saved look.json (OSW_Style, getLook). Anything the saved look doesn't
  //   mention goes back to its default. For the theme keys that's the
  //   LIBRARY's default, not this widget's: when "apply to all" copies a
  //   theme with no font, the picker removes `font` from this look on
  //   purpose, so the text should match the Info Panel's default font, not
  //   fall back to Barlow.
  function setLook(root, look = {}, opts = {}) {
    let cur = looks.get(root);
    const first = !cur || !!opts.fresh;
    if (!cur || opts.fresh) {
      cur = structuredClone(DEFAULT_LOOK);
      if (opts.fresh) THEME_KEYS.forEach(k => delete cur[k]);
    }
    look = { ...look };
    // Saves from v0.2/0.3 of this prototype: { panel: {...}, text: {layout} }
    if (look.panel) { Object.assign(look, look.panel); delete look.panel; }
    if (look.text && typeof look.text === 'object') { look.layout = look.text; delete look.text; }

    // Library keys: merge; null removes a setting (back to the skin's default)
    const style = panelStyle(look);
    Object.entries(style).forEach(([k, v]) => { if (v === null) delete cur[k]; else cur[k] = v; });
    if (look.coin) {
      const { arcs, ...rest } = look.coin;
      Object.assign(cur.coin, rest);
      if (arcs) Object.assign(cur.coin.arcs, arcs);
    }
    if (look.layout) Object.assign(cur.layout, look.layout);
    if ('labelColor' in look) cur.labelColor = look.labelColor || 'accent';
    if ('design' in look) cur.design = DESIGNS[look.design] ? look.design : 'coin-stretch';
    const def = designOf(cur);
    if (!def.builtIn && def.key && look[def.key]) cur[def.key] = Object.assign({}, cur[def.key] || def.defaults || {}, look[def.key]);
    // [DESIGNS] A different design: rebuild the parts, and apply the panel fresh.
    const designChanged = mounted.get(root) !== def.id;
    if (designChanged) { if (current.has(root)) stop(root); mount(root, def); }
    if (look.alerts) cur.alerts = look.alerts;      // replaced whole: it's one table
    looks.set(root, cur);
    known.add(root);
    const p = parts(root);

    // The panel. Two ways to apply, like integration rule 5 says:
    //  - the design changed (shape, skin, texture, effect...): apply the whole
    //    look "fresh", so nothing from the old design is left behind;
    //  - only tokens changed (colors, font, weight, outline...): MERGE just
    //    those, so a running effect like embers doesn't restart on every tick.
    const AXES = ['preset', 'shape', 'skin', 'texture', 'texturePalette', 'textureColors', 'effect', 'effectOptions', 'motion', 'iconShape', 'iconPosition'];
    const accent = colorFor(cur, current.get(root));
    if (first || designChanged || AXES.some(k => k in style)) {
      OSWPanels.apply(p.bar, { ...panelStyle(cur), accent }, { fresh: true });
    } else if (Object.keys(style).length) {
      OSWPanels.apply(p.bar, { ...style, accent });
    }

    // Another design: it does the rest itself.
    if (!def.builtIn) {
      root.classList.remove('osw-ach--left', 'osw-ach--center', 'osw-ach--right');
      if (def.look) def.look(root, cur, api);
      paint(root);
      if (current.has(root)) layoutText(root);
      return cur;
    }

    // Placement only changes classes; positions are worked out at play time
    root.classList.remove('osw-ach--left', 'osw-ach--center', 'osw-ach--right');
    root.classList.add('osw-ach--' + (['left', 'center', 'right'].includes(cur.coin.placement) ? cur.coin.placement : 'left'));

    // Arcs: pattern, speed, direction. Speed is "seconds per turn".
    const A = cur.coin.arcs;
    p.spinner.style.background = arcGradient(A.count, A.length);
    root.style.setProperty('--ach-arc-turn', clamp(A.speed, 0.2, 60) + 's');
    p.spinner.style.animationDirection = A.direction === 'ccw' ? 'reverse' : 'normal';
    p.spinner.style.animationPlayState = A.direction === 'still' ? 'paused' : 'running';

    paint(root);
    // An alert on screen (e.g. held for styling)? Re-fit its text to the new look.
    if (current.has(root)) layoutText(root);
    return cur;
  }

  // The color for an event, using the library's alert color words:
  //   "#hex"      that color
  //   "theme"     the look's alert color (`alert`), else its accent. This is
  //               what makes a type follow "apply to all": the Info Panel's
  //               theme sets accent/alert, and a "theme" type picks them up.
  //   "platform"  a platform's brand color. Achievements have no platform,
  //               so this (and anything missing) means the accent.
  function styleFor(look, ev) { return OSWPanels.resolveAlert(look.alerts, ev && ev.type); }
  function colorFor(look, ev) {
    const c = styleFor(look, ev).color;
    const accent = safeColor(look.accent);
    if (c === 'theme') return safeColor(look.alert, accent);
    return safeColor(c, accent);
  }

  // Apply color, coin art and labels for the event on screen (or a neutral
  // preview). Called by play() and whenever the look changes, so color edits
  // show live while an alert is held.
  function paint(root) {
    const look = looks.get(root); if (!look) return;
    const ev = current.get(root);
    const st = styleFor(look, ev), color = colorFor(look, ev), p = parts(root);
    root.style.setProperty('--ach-accent', color);
    OSWPanels.apply(p.bar, { accent: color });
    syncTextTokens(root);
    // Coin art: a type can bring its own coin; else the look's; else the default
    if (p.front) p.front.style.backgroundImage = cssUrl(st.front || look.coin.front || defaultCoin('front', color));
    if (p.back) p.back.style.backgroundImage = cssUrl(st.back || look.coin.back || defaultCoin('back', color));
    if (ev) {
      if (p.label) p.label.textContent = ev.label || st.headline || 'Achievement Unlocked';
      if (!ev.avatar && p.avatarImg) p.avatarImg.src = initialsAvatar(ev.user, color);
    }
  }

  // ---------- the timeline ----------
  // Flip: old face turns edge-on (0 -> 90deg), then the new face turns in (-90 -> 0)
  async function flip(from, to, dur) {
    await run(from, [{ transform: 'rotateY(0deg)' }, { transform: 'rotateY(90deg)' }], { duration: dur / 2, easing: EASE.in });
    await run(to, [{ transform: 'rotateY(-90deg)' }, { transform: 'rotateY(0deg)' }], { duration: dur / 2, easing: EASE.out });
  }

  // Arcs flare during a flip: brighter, bigger, and the CSS spin sped up.
  // A CSS animation is a real Animation object too, so we can change its rate.
  function flare(p, dur, settle) {
    run(p.arcs, [{ scale: 1 }, { opacity: 1, scale: 1.16, offset: .35 }, { opacity: settle, scale: 1 }], { duration: dur, easing: 'ease-out' });
    const spin = p.spinner.getAnimations()[0];
    if (spin) { spin.updatePlaybackRate(5); setTimeout(() => spin.updatePlaybackRate(1), dur); }
  }

  // Bounce keyframes. b = 0 is a plain grow; 1 is the default; 2 is rubbery.
  // Each keyframe's own `easing` shapes the move to the NEXT keyframe:
  // fast out of the start, then soft turns at every overshoot.
  function bounceIn(b) {
    const k = (s, r, offset, easing = 'ease-in-out') => ({ scale: s, rotate: r + 'deg', offset, easing });
    return [
      k(0, -30, 0, 'cubic-bezier(.2,.9,.3,1)'),
      k(1 + .32 * b, 10 * b, .38),
      k(1 - .16 * b, -5 * b, .58),
      k(1 + .07 * b, 2 * b, .76),
      k(1 - .025 * b, 0, .9, 'ease-out'),
      k(1, 0, 1)
    ];
  }

  async function play(root, event = {}) {
    const o = { type: 'standard', label: '', title: '', user: '', avatar: null, hold: 2600, speed: 1, onPhase: () => {}, ...event };
    // Cancellation: stop() bumps the token; after each step we check it
    const now = () => tokens.get(root) || 0;
    const tok = now();
    const alive = () => now() === tok;
    const d = ms => ms / Math.max(0.1, o.speed);
    const phase = i => o.onPhase(i, PHASES[i]);
    const look = looks.get(root) || setLook(root);   // (first: builds the design's parts)
    const p = parts(root);
    // [DESIGNS] Another design plays its own timeline.
    const def = designOf(look);
    if (!def.builtIn) {
      reset(root);
      root.classList.add(LIVE);   // ★ v0.8: show the panel while this alert plays
      current.set(root, o);
      await document.fonts.ready;
      paint(root);
      try { return await def.play(root, o, Object.assign({}, api, { alive, hold: (ms) => ms === 'manual' ? new Promise(r => releases.set(root, r)) : wait(ms) })); }
      finally { releases.delete(root); if (alive()) { current.delete(root); root.classList.remove(LIVE); } }
    }
    const coin = look.coin, b = clamp(coin.bounce, 0, 2);

    reset(root);
    root.classList.add(LIVE);     // ★ v0.8: show the panel while this alert plays
    current.set(root, o);
    await document.fonts.ready;   // measure text with the real font

    // Content. textContent (never innerHTML): names come from chat.
    p.title.textContent = o.title;
    p.users.forEach(u => { u.textContent = o.user; u.hidden = !o.user; });
    root.querySelector('.osw-ach__by').hidden = !o.user;
    if (o.avatar) p.avatarImg.src = o.avatar;
    paint(root);                               // color, coins, label, initials
    p.bar.style.opacity = '';
    layoutText(root);                          // far edges, fill, centring

    // Geometry: the coin starts centred, then goes to its seat
    const W = root.clientWidth, H = root.clientHeight, C = p.medal.offsetWidth;
    const centerX = (W - C) / 2;
    const seatX = { left: (H - C) / 2, right: W - (H + C) / 2, center: centerX }[coin.placement] ?? (H - C) / 2;
    p.medal.style.translate = `${centerX}px 0`;
    // With bounce, the open overshoots a little (y2 > 1 in the curve = goes past the end)
    const openEase = b > 0 ? `cubic-bezier(.5,0,.25,${(1 + .3 * b).toFixed(2)})` : EASE.inOut;

    // 1) coin bounces in at the centre
    phase(0);
    await run(p.medal, bounceIn(b), { duration: d(T.coinIn), easing: 'linear' });
    if (!alive()) return;

    // 2) panel grows out of the coin while the coin goes to its seat
    phase(1);
    await Promise.all([
      run(p.bar, [{ width: C + 'px' }, { width: W + 'px' }], { duration: d(T.open), easing: openEase }),
      run(p.medal, [{ translate: `${centerX}px 0` }, { translate: `${seatX}px 0` }], { duration: d(T.open), easing: openEase })
    ]);
    if (!alive()) return;

    // 3) flip: front coin -> profile picture. At the reveal, the library's
    //    playAlert() flares the panel's effect and plays the type's bursts.
    phase(2);
    flare(p, d(T.flip * 1.8), 0.9);
    await flip(p.front, p.avatar, d(T.flip));
    if (!alive()) return;
    OSWPanels.playAlert(p.bar, styleFor(look, o));

    // 4) text lines slide in one after another, out of the coin's side
    phase(3);
    const lines = [];
    p.blocks.forEach(blk => {
      if (getComputedStyle(blk).display === 'none') return;
      const fromRight = blk.classList.contains('osw-ach__main') && coin.placement !== 'left';
      [...blk.children].filter(l => !l.hidden && getComputedStyle(l).display !== 'none')
        .forEach(l => lines.push({ l, fromRight }));
    });
    await Promise.all(lines.map(({ l, fromRight }, i) =>
      run(l, [{ opacity: 0, translate: (fromRight ? 24 : -24) + 'px 0', clipPath: fromRight ? 'inset(0 0 0 100%)' : 'inset(0 100% 0 0)' },
              { opacity: 1, translate: '0 0', clipPath: 'inset(0 0% 0 0%)' }],
        { duration: d(T.textIn), delay: d(i * 110), easing: EASE.out })));
    if (!alive()) return;

    // 5) hold: real seconds (speed doesn't change it), or "manual" until release()
    phase(4);
    if (o.hold === 'manual') await new Promise(r => releases.set(root, r));
    else await wait(o.hold);
    releases.delete(root);
    if (!alive()) return;

    // 6) flip: profile picture -> back coin
    phase(5);
    flare(p, d(T.flipBack * 1.8), 0.9);
    await flip(p.avatar, p.back, d(T.flipBack));
    if (!alive()) return;

    // 7) text out, panel shrinks back into the coin, coin returns to centre
    phase(6);
    await Promise.all(lines.map(({ l }) => run(l, [{ opacity: 1 }, { opacity: 0 }], { duration: d(T.textOut) })));
    await Promise.all([
      run(p.bar, [{ width: W + 'px' }, { width: C + 'px' }], { duration: d(T.close), easing: EASE.inOut }),
      run(p.medal, [{ translate: `${seatX}px 0` }, { translate: `${centerX}px 0` }], { duration: d(T.close), easing: EASE.inOut }),
      run(p.arcs, [{ opacity: 0.9 }, { opacity: 0 }], { duration: d(T.close) })
    ]);
    if (!alive()) return;

    // 8) coin pops out; the coin-sized panel behind it fades first
    phase(7);
    run(p.bar, [{ opacity: 1 }, { opacity: 0 }], { duration: d(160) });
    await run(p.medal, [{ scale: 1, rotate: '0deg' }, { scale: 1 + .12 * Math.max(b, .5), rotate: '-6deg', offset: .3 }, { scale: 0, rotate: '30deg' }],
      { duration: d(T.coinOut), easing: EASE.in });
    current.delete(root);
    root.classList.remove(LIVE);  // ★ v0.8: idle again, so the panel is hidden
    phase(8);
  }

  // Alerts can arrive faster than they play. Each new one waits for the one
  // before it: chain = chain.then(next).
  function enqueue(root, event) {
    const tok = tokens.get(root) || 0;
    const prev = chains.get(root) || Promise.resolve();
    const job = prev.then(() => (tokens.get(root) || 0) === tok ? play(root, event) : null);
    chains.set(root, job.catch(err => { if (err?.name !== 'AbortError') console.error('[OSW Achievement]', err); }));
    return job;
  }

  function stop(root) {
    tokens.set(root, (tokens.get(root) || 0) + 1);   // every running/queued job sees a new token and quits
    chains.set(root, Promise.resolve());
    const r = releases.get(root); if (r) r();         // let a manual hold finish so play() can see it was stopped
    current.delete(root);
    root.classList.remove(LIVE);    // ★ v0.8: stopped = idle = hidden
    reset(root);
  }

  function release(root) { const r = releases.get(root); if (r) r(); return !!r; }

  // update(root, style): show a WHOLE look (a saved look.json style, or the
  // style picker's preview) without restarting effects on every change.
  // First time: load it fresh. After that: pass only what changed, with
  // null for anything that went away, and setLook() decides whether the
  // panel needs a fresh apply (design changed) or a merge (tokens changed).
  // Returns the names of the changed keys, so the overlay can tell when the
  // motion itself changed (coin placement) and replay the reveal.
  // [DESIGNS] What another design's look()/play() get to work with.
  const api = { parts, run, wait, colorFor, styleFor, layoutText, paint, EASE, clamp };

  const shownLook = new WeakMap();
  const clone = (o) => JSON.parse(JSON.stringify(o === undefined ? null : o));
  function update(root, style) {
    const next = style && typeof style === 'object' ? clone(style) : {};
    const prev = shownLook.get(root);
    shownLook.set(root, next);
    if (!prev) { setLook(root, next, { fresh: true }); return Object.keys(next); }
    const changes = {};
    new Set(Object.keys(prev).concat(Object.keys(next))).forEach(k => {
      if (JSON.stringify(prev[k]) !== JSON.stringify(next[k])) changes[k] = k in next ? next[k] : null;
    });
    // Own sections that went away go back to the widget's defaults.
    ['coin', 'layout'].concat(Object.values(DESIGNS).map(d => d.key).filter(Boolean))
      .forEach(k => { if (changes[k] === null && DEFAULT_LOOK[k]) changes[k] = clone(DEFAULT_LOOK[k]); });
    if (changes.alerts === null) changes.alerts = clone(DEFAULT_LOOK.alerts);
    if (Object.keys(changes).length) setLook(root, changes);
    return Object.keys(changes);
  }

  // The look the widget shows with no saved look: its defaults. The style
  // picker asks for it (osw-get-look) so a first Save keeps it.
  const defaults = () => clone(DEFAULT_LOOK);

  // [DESIGNS] What the style picker needs to draw this widget's own tab
  // (the overlay sends it as the 'osw-options' answer). defaults = the own
  // settings with nothing saved, so the picker shows real values.
  function describe() {
    const own = {};
    Object.keys(DEFAULT_LOOK).forEach(k => { if (OWN_KEYS.includes(k) && k !== 'alerts') own[k] = clone(DEFAULT_LOOK[k]); });
    Object.values(DESIGNS).forEach(d => { if (d.key && d.defaults && !(d.key in own)) own[d.key] = clone(d.defaults); });
    return {
      tab: 'Achievement', designKey: 'design',
      designs: Object.values(DESIGNS).map(d => ({ id: d.id, label: d.label, blurb: d.blurb, sections: clone(d.sections || []) })),
      defaults: own
    };
  }

  return { setLook, update, defaults, describe, registerDesign, DESIGNS, play, enqueue, stop, release, defaultCoin, arcGradient, PHASES, TYPES, DEFAULT_LOOK, THEME_KEYS, timing: T };
})();