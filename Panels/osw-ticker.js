/* osw-ticker.js — the Donor Ticker component (v0.1.1, 2026-12-30; 0.1.1 = CSS only, the square bar).

   Needs osw-panels.js 1.9+ first. Ships next to it in OSWData/osw-panels/.

   The scrolling donor list and its donation alert, built from library panels:
   every donor and the alert card are .osw-panel elements, so the picker's
   shape, skin, texture, effect, colors and fonts apply to them like to every
   other Streamworks widget. Replaces the hand-made styles of donation-ticker
   1.x (its ten card styles are library presets: pill, barEdge, neonGlow...).

   SAME WORDS AS OSWLeaderboard
     update(root, look)          show a whole look; returns the names of what changed
     handle(root, payload)       give it a Streamer.bot "DonorTicker" message as-is
     setDonations(root, payload) the list (command "setDonations")
     enqueue(root, card)         one donation alert, after any already waiting
     clear(root), stop(root)
     describe(), kinds(), defaults(), sample(), sampleCard()   for the picker
     fromSettings(config)        Donor Ticker 1.x / Streamer.bot settings -> a look

   THE PAYLOADS (sent by OSWTools.dll, Functions/DonorTicker)
     { event: "DonorTicker", command: "setDonations", totalsShown: "AllTime",
       donations: [ { id, name, isAnonymous, totalAmountDisplay,
                      streamDisplay, streamAmount, allTimeDisplay, campaignDisplay,
                      avatarUrl, platform } ] }
     { event: "DonorTicker", command: "donationCard", id, name, amountDisplay,
       message, avatarUrl, platform }
     { event: "DonorTicker", command: "clear" }

   THE LOOK is flat, like every look.json: library keys, plus
     ticker   { position, size, speed, avatar, placeholder, alert... }   see DEFAULT_LOOK
     alerts   the donation alert's color, headline, duration and celebration
              (the picker's Alerts tab; one kind: "donation")

   LEARNING NOTE — one animation, never restarted
     The list scrolls with ONE Web Animation on the track. When the list or the
     look changes, the new animation starts at the same point of its loop the
     old one had reached, so a new donor arriving doesn't make the ticker jump
     back to the start.                                                         */
const OSWTicker = (() => {
  'use strict';
  const P = window.OSWPanels;
  const VERSION = '0.1.1';

  /* ======================================================================
     [LOOK] Defaults. `ticker` holds everything only the ticker has.
     ====================================================================== */
  const OWN_KEYS = ['ticker', 'alerts', '_overrides'];
  const DEFAULT_LOOK = {
    preset: 'pill', accent: '#ff3b3b', alert: '#ff9c00',
    ticker: {
      position: 'top',             // top | bottom (a row), left | right (a column)
      edge: 0,                     // px from the source's edge
      width: 380,                  // column width (left / right)
      size: 64,                    // one donor's height: everything scales with it
      gap: 14,                     // space between donors
      speed: 60,                   // px per second
      bar: true,                   // the bar behind the list
      barColor: '#000000',
      barOpacity: 0.65,
      avatar: true,                // profile pictures
      amounts: true,               // the amount under each name
      placeholder: 'heart',        // no picture: heart | gift
      placeholderImage: null,      // ...or your own picture (the picker stores it in the look)
      labels: 'stream',            // wording when two totals show: see LABELS
      effectOn: 'top',             // which donors run the look's effect: top | all | none
      alert: true,                 // show the donation alert card
      alertMessage: false,         // show the donor's message on the card
      alertWidth: 520
    },
    alerts: { default: { color: 'theme', headline: 'New donation!', bursts: ['coins'], duration: 5, flare: true } }
  };
  // Settings only the alert's ENTRANCE shows: the picker replays the sample.
  const REPLAY_KEYS = ['ticker.alert', 'ticker.alertMessage', 'ticker.alertWidth', 'motion', 'alerts'];

  // The two words used when "This stream + all time" is chosen in Streamer.bot.
  const LABELS = {
    stream:  ['this stream', 'all time'],
    today:   ['today', 'total'],
    tonight: ['tonight', 'all time'],
    none:    ['', '']
  };

  /* ======================================================================
     HELPERS
     ====================================================================== */
  const clone = (o) => JSON.parse(JSON.stringify(o === undefined ? null : o));
  const same = (a, b) => JSON.stringify(a === undefined ? null : a) === JSON.stringify(b === undefined ? null : b);
  const clamp = (v, lo, hi, fb) => { const n = Number(v); return isFinite(n) ? Math.min(hi, Math.max(lo, n)) : fb; };
  const oneOf = (v, list) => list.includes(v) ? v : list[0];
  const wait = (ms) => new Promise(r => setTimeout(r, ms));
  const calm = () => window.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches;
  function make(cls, parent, tag = 'div') {
    const el = document.createElement(tag);
    if (cls) el.className = cls;
    if (parent) parent.appendChild(el);
    return el;
  }
  // Pictures come from chat and donation services: web addresses only.
  const webPic = (u) => typeof u === 'string' && /^https?:\/\//i.test(u) ? u : '';
  const ownPic = (u) => typeof u === 'string' && /^(data:image\/|https?:\/\/)/i.test(u) ? u : '';

  /* ======================================================================
     STATE. Everything about one ticker lives in one object, tied to its
     root element.
     ====================================================================== */
  const states = new WeakMap();
  function stateOf(root) {
    let s = states.get(root);
    if (!s) {
      s = { look: clone(DEFAULT_LOOK), shownLook: null, list: [], totalsShown: 'AllTime',
            chain: Promise.resolve(), gen: 0, playing: null, scroll: null, geo: '', built: false };
      states.set(root, s);
      root.classList.add('osw-tk');
    }
    return s;
  }
  const tk = (s) => s.look.ticker;
  const vertical = (t) => t.position === 'left' || t.position === 'right';

  /* ======================================================================
     BUILD
     ====================================================================== */
  function build(root, s) {
    if (s.built) return;
    root.replaceChildren();
    const dock = make('osw-tk__dock', root);
    s.strip = make('osw-tk__strip', dock);
    s.view = make('osw-tk__view', s.strip);
    s.track = make('osw-tk__track', s.view);
    s.sets = [{ el: make('osw-tk__set', s.track), items: new Map() }];
    s.alertBox = make('osw-tk__alert', dock);
    s.alertBox.hidden = true;
    s.card = make('osw-panel osw-tk__card', s.alertBox);
    s.card.dataset.oswManual = '';
    const line = make('osw-panel__content', s.card);
    s.cardIcon = make('osw-icon', line);
    const stack = make('osw-stack', line);
    s.cardSub = make('osw-sub', stack);
    s.cardTitle = make('osw-title', stack);
    s.cardMsg = make('osw-tk__msg', stack);
    s.cardAmt = make('osw-tk__amt', line);
    s.built = true;
  }

  // The library keys of the look, for one panel. Own keys (ticker, alerts)
  // aren't the library's business.
  function panelStyle(s) {
    const out = {};
    Object.keys(s.look).forEach(k => { if (!OWN_KEYS.includes(k)) out[k] = s.look[k]; });
    // The ticker moves the list itself; panels don't play an entrance motion.
    return out;
  }
  // Canvas effects (embers, hex glow) on 30 donors cost real CPU while
  // streaming, so by default only the top donor runs the effect.
  function withEffect(style, on) {
    if (!on) { style.effect = 'none'; delete style.effectOptions; }
    return style;
  }
  function effectFor(s, index) {
    const on = tk(s).effectOn;
    return on === 'all' || (on === 'top' && index === 0);
  }

  // A picture, or the placeholder: your own picture, else the heart / gift.
  function fillIcon(s, icon, url) {
    const t = tk(s), pic = t.avatar ? webPic(url) : '';
    const own = ownPic(t.placeholderImage);
    const key = pic ? 'pic:' + pic : own ? 'own:' + own.length + own.slice(-24) : 'icon:' + t.placeholder;
    if (icon._tkKey === key) return;
    icon._tkKey = key;
    icon.classList.toggle('is-placeholder', !pic && !own);
    const placeholder = () => {
      icon.classList.add('is-placeholder');
      icon.innerHTML = P.assets.icons[t.placeholder] || P.assets.icons.heart || '';
    };
    if (pic || own) {
      const img = document.createElement('img');
      img.alt = ''; img.referrerPolicy = 'no-referrer';  // YouTube's picture server can refuse other sites
      img.onerror = () => { icon._tkKey = ''; placeholder(); };          // dead link: the icon
      img.src = pic || own;
      icon.replaceChildren(img);
    } else placeholder();
  }

  function amountText(s, d) {
    if (s.totalsShown !== 'Both') return d.totalAmountDisplay || '';
    // "$40 this stream · $310 all time"; nothing yet this stream -> all time only.
    const [a, b] = LABELS[tk(s).labels] || LABELS.stream;
    const part = (amt, word) => word ? amt + ' ' + word : amt;
    const all = part(d.allTimeDisplay || d.totalAmountDisplay || '', b);
    return Number(d.streamAmount) > 0 ? part(d.streamDisplay, a) + ' · ' + all : all;
  }

  function buildItem() {
    const el = document.createElement('div');
    el.className = 'osw-panel osw-tk__item';
    el.dataset.oswManual = '';
    const line = make('osw-panel__content', el);
    const r = { el };
    r.icon = make('osw-icon', line);
    const stack = make('osw-stack', line);
    r.name = make('osw-title', stack);
    r.sub = make('osw-sub', stack);
    return r;
  }
  function fillItem(s, r, d, index) {
    const t = tk(s);
    r.d = d;
    r.el.toggleAttribute('data-first', index === 0);
    r.icon.hidden = false;
    fillIcon(s, r.icon, d.avatarUrl || d.profileImage);
    r.name.textContent = d.name || 'Anonymous';                 // textContent, never innerHTML: names come from chat
    r.sub.textContent = amountText(s, d);
    r.sub.hidden = !t.amounts || !r.sub.textContent;
    P.update(r.el, withEffect(panelStyle(s), effectFor(s, index)));
  }
  function fillSet(s, setObj) {
    const keep = new Set(s.list.map(d => d._key));
    [...setObj.items].forEach(([key, r]) => { if (!keep.has(key)) { P.reset(r.el); r.el.remove(); setObj.items.delete(key); } });
    s.list.forEach((d, i) => {
      let r = setObj.items.get(d._key);
      if (!r) { r = buildItem(); setObj.items.set(d._key, r); }
      if (setObj.el.children[i] !== r.el) setObj.el.insertBefore(r.el, setObj.el.children[i] || null);
      fillItem(s, r, d, i);
    });
  }

  /* ======================================================================
     RENDER: the look and the list onto the page
     ====================================================================== */
  function render(root) {
    const s = stateOf(root), t = tk(s);
    build(root, s);
    const px = (k, v) => root.style.setProperty(k, v + 'px');
    root.dataset.position = t.position;
    root.dataset.orient = vertical(t) ? 'v' : 'h';
    px('--tk-size', clamp(t.size, 28, 200, 64));
    px('--tk-w', clamp(t.width, 160, 1200, 380));
    px('--tk-gap', clamp(t.gap, 0, 120, 14));
    px('--tk-edge', clamp(t.edge, 0, 400, 0));
    px('--tk-card-w', clamp(t.alertWidth, 240, 1400, 520));
    const rgb = P.util.hexToRgb(t.barColor || '#000000');
    root.style.setProperty('--tk-bar', `rgba(${rgb.r}, ${rgb.g}, ${rgb.b}, ${clamp(t.barOpacity, 0, 1, 0.65)})`);
    root.classList.toggle('has-bar', !!t.bar);

    // Nothing to show = nothing on screen: no empty bar, no dark box.
    s.strip.hidden = !s.list.length;
    s.sets.forEach(x => fillSet(s, x));
    P.update(s.card, panelStyle(s));
    layout(root);
  }

  /* ======================================================================
     SCROLLING: an endless loop
     ----------------------------------------------------------------------
     The list is there twice. The track moves by exactly one copy plus its
     spacing, then starts over: at that moment the picture is identical, so
     the jump can't be seen. A list shorter than the strip gets extra space
     after it, so a donor leaves one end as the next copy enters the other
     (Donor Ticker 1.x's "wheel"), instead of two copies on screen at once.
     ====================================================================== */
  function layout(root) {
    const s = stateOf(root), t = tk(s), v = vertical(t);
    if (!s.list.length) { stopScroll(s); return; }
    const first = s.sets[0].el;
    const len = (el) => v ? el.offsetHeight : el.offsetWidth;
    const viewLen = len(s.view), setLen = len(first);
    if (!viewLen || !setLen) return;                       // not laid out yet (hidden source)
    const gap = clamp(t.gap, 0, 120, 14);
    // One period = a copy plus the space before the next copy.
    const period = Math.max(setLen + gap, viewLen + gap);
    if (s.sets.length < 2) {
      const x = { el: make('osw-tk__set', s.track), items: new Map() };
      x.el.setAttribute('aria-hidden', 'true');
      s.sets.push(x);
      fillSet(s, x);
    }
    s.sets[1].el.style[v ? 'marginTop' : 'marginLeft'] = (period - setLen - gap) + 'px';
    s.sets[0].el.style.margin = '';

    const speed = clamp(t.speed, 5, 600, 60);
    const geo = [v, period, speed].join('|');
    if (calm()) { stopScroll(s); s.geo = geo; return; }
    if (s.scroll && s.geo === geo) return;                 // same loop: keep it going
    // [LEARNING NOTE] keep the place in the loop: same fraction of the new one.
    const was = s.scroll ? (s.scroll.currentTime || 0) / (s.scrollMs || 1) % 1 : 0;
    stopScroll(s);
    const ms = period / speed * 1000;
    const axis = (n) => v ? `0 ${-n}px` : `${-n}px 0`;
    s.scroll = s.track.animate([{ translate: axis(0) }, { translate: axis(period) }], { duration: ms, iterations: Infinity });
    s.scroll.currentTime = was * ms;
    s.scrollMs = ms;
    s.geo = geo;
  }
  function stopScroll(s) { if (s.scroll) { s.scroll.cancel(); s.scroll = null; } }

  /* ======================================================================
     DATA
     ====================================================================== */
  function setDonations(root, payload) {
    const s = stateOf(root);
    const list = (payload && Array.isArray(payload.donations) ? payload.donations : []).filter(d => d && (d.name || d.isAnonymous));
    // The key says "same donor", so a row can be updated instead of rebuilt
    // (pictures don't reload, effects don't restart).
    list.forEach((d, i) => { d._key = d.id ? 'id:' + d.id : 'n:' + String(d.name || '').toLowerCase() + ':' + i; });
    s.list = list;
    s.totalsShown = payload && payload.totalsShown ? String(payload.totalsShown) : 'AllTime';
    render(root);
  }
  function clear(root) {
    const s = stateOf(root);
    s.list = [];
    stop(root);
    render(root);
  }

  /* ======================================================================
     THE DONATION ALERT
     ----------------------------------------------------------------------
     One card at a time, under the strip (beside a column). Ten donations in
     one second play one after another, never on top of each other: each job
     starts when the one before it ends.
     ====================================================================== */
  const styleFor = (look, ev) => P.resolveAlert(look.alerts, 'donation', ev && ev.platform);
  function colorFor(look, st) {
    const c = st.color, accent = look.accent || '#e0121d';
    if (c === 'theme') return look.alert || accent;
    return !c || c === 'platform' ? accent : c;
  }

  function fillCard(s, ev, st) {
    fillIcon(s, s.cardIcon, ev.avatarUrl || ev.profileImage);
    s.cardSub.textContent = st.headline || 'New donation!';
    s.cardTitle.textContent = ev.name || 'Anonymous';
    s.cardAmt.textContent = ev.amountDisplay || '';
    s.cardAmt.hidden = !s.cardAmt.textContent;
    const msg = tk(s).alertMessage ? String(ev.message || '').trim() : '';
    s.cardMsg.textContent = msg;
    s.cardMsg.hidden = !msg;
    const style = panelStyle(s);
    style.accent = colorFor(s.look, st);
    P.update(s.card, style);
  }

  async function playCard(root, ev, hold) {
    const s = stateOf(root);
    if (!tk(s).alert) return;
    const st = styleFor(s.look, ev), token = (s.playing = {});
    const alive = () => s.playing === token;
    s.alertBox.hidden = false;
    fillCard(s, ev, st);
    P.fitText(s.cardTitle, { max: parseFloat(getComputedStyle(s.cardTitle).fontSize) / P.fontScaleOf(s.cardTitle), min: 10, container: s.cardTitle.parentElement });
    await P.show(s.card);
    if (!alive()) return;
    P.playAlert(s.card, st);
    flareDonor(s, ev);
    if (hold === 'manual') return;                         // the picker keeps it up for styling
    await wait(st.duration * 1000);
    if (!alive()) return;
    await P.hide(s.card);
    if (alive()) { s.alertBox.hidden = true; s.playing = null; }
  }
  // The donor's own entry in the strip flashes as their alert plays.
  function flareDonor(s, ev) {
    const name = String(ev.name || '').toLowerCase();
    s.sets.forEach(x => x.items.forEach(r => {
      if (r.d && ((ev.id && r.d.id === ev.id) || String(r.d.name || '').toLowerCase() === name)) P.play(r.el);
    }));
  }

  function enqueue(root, ev) {
    const s = stateOf(root), gen = s.gen;
    const job = s.chain.then(() => s.gen === gen ? playCard(root, ev) : null);
    s.chain = job.catch(err => console.error('[OSW Ticker]', err));
    return job;
  }
  // Cancel the alert on screen and forget the queue.
  function stop(root) {
    const s = stateOf(root);
    s.gen++; s.playing = null; s.chain = Promise.resolve();
    if (s.alertBox) { s.alertBox.hidden = true; s.card.classList.remove('is-entering', 'is-leaving'); s.card.hidden = false; }
  }

  /* handle(root, payload): everything an overlay has to call for a
     Streamer.bot "DonorTicker" message. ("config" is the old settings; the
     overlay turns those into a look with fromSettings.) */
  function handle(root, payload) {
    const p = payload || {};
    switch (String(p.command || '')) {
      case 'setDonations': setDonations(root, p); break;
      case 'donationCard': enqueue(root, p); break;
      case 'clear': clear(root); break;
    }
  }

  /* ======================================================================
     THE LOOK
     ====================================================================== */
  function setLook(root, changes) {
    const s = stateOf(root), L = s.look;
    Object.entries(changes || {}).forEach(([k, v]) => {
      if (k === '_overrides') return;
      if (k === 'ticker') L.ticker = Object.assign(clone(DEFAULT_LOOK.ticker), L.ticker, v || {});
      else if (k === 'alerts') L.alerts = v || clone(DEFAULT_LOOK.alerts);
      else if (v === null || v === undefined) delete L[k];
      else L[k] = v;
    });
    const t = L.ticker;
    t.position = oneOf(t.position, ['top', 'bottom', 'left', 'right']);
    t.placeholder = oneOf(t.placeholder, ['heart', 'gift']);
    t.effectOn = oneOf(t.effectOn, ['top', 'all', 'none']);
    t.labels = oneOf(t.labels, Object.keys(LABELS));
    render(root);
    return L;
  }
  // Show a WHOLE look. Works out what changed and returns those names
  // ("ticker.speed" style), so the overlay knows whether to replay the sample.
  function update(root, style) {
    const s = stateOf(root), next = clone(style && typeof style === 'object' ? style : {}), prev = s.shownLook;
    s.shownLook = next;
    const base = prev || Object.fromEntries(Object.keys(DEFAULT_LOOK).map(k => [k, undefined]));
    const changes = {}, names = [];
    new Set(Object.keys(base).concat(Object.keys(next))).forEach(k => {
      if (k === '_overrides' || (prev && same(prev[k], next[k]))) return;
      if (k === 'ticker') {
        const a = Object.assign({}, DEFAULT_LOOK.ticker, prev && prev.ticker), b = Object.assign({}, DEFAULT_LOOK.ticker, next.ticker);
        Object.keys(b).forEach(x => { if (!prev || !same(a[x], b[x])) names.push('ticker.' + x); });
        changes.ticker = b;
      } else { changes[k] = k in next ? next[k] : null; names.push(k); }
    });
    if (names.length) setLook(root, changes);
    return names;
  }
  const defaults = () => clone(DEFAULT_LOOK);

  /* Donor Ticker 1.x settings (the Streamer.bot "config" message, also in
     snapshot.json) -> a look, so an existing setup looks the same until its
     first Save in the picker. The library part is OSWPanels.fromDonorTicker. */
  function fromSettings(c) {
    if (!c) return defaults();
    const look = Object.assign(defaults(), P.fromDonorTicker(c));
    const t = look.ticker;
    t.position = c.orientation === 'vertical' ? 'left' : 'top';
    if (c.showAvatar !== undefined) t.avatar = !!c.showAvatar;
    if (c.showTotalAmount !== undefined) t.amounts = !!c.showTotalAmount;
    if (Number(c.fontSizePx) > 0) t.size = Math.round(clamp(c.fontSizePx, 10, 80, 24) * 2.6);   // 24px text -> 64px donor
    if (c.backgroundColor) t.barColor = c.backgroundColor;
    if (c.stripOpacity !== undefined) t.barOpacity = clamp(c.stripOpacity, 0, 1, 0.65);
    if (Number(c.alertDurationMs) > 0) look.alerts.default.duration = clamp(c.alertDurationMs / 1000, 1, 60, 5);
    return look;
  }

  /* ======================================================================
     [OPTIONS] The picker's "Donor Ticker" tab (osw-get-options). Same field
     format as OSWAchievement and OSWLeaderboard.
     ====================================================================== */
  const SECTIONS = [
    { title: 'Where it sits', hint: 'top and bottom run across, left and right run down', fields: [
      { type: 'segment', key: 'ticker.position', label: 'Position',
        options: [{ v: 'top', l: 'Top' }, { v: 'bottom', l: 'Bottom' }, { v: 'left', l: 'Left' }, { v: 'right', l: 'Right' }] },
      { type: 'range', key: 'ticker.edge', label: 'Distance from the edge', min: 0, max: 200, step: 2, unit: 'px' },
      { type: 'range', key: 'ticker.width', label: 'Width (left / right)', min: 200, max: 900, step: 10, unit: 'px' } ] },
    { title: 'Size and speed', hint: 'the donor height scales everything in a donor', fields: [
      { type: 'range', key: 'ticker.size', label: 'Donor height', min: 36, max: 140, step: 2, unit: 'px' },
      { type: 'range', key: 'ticker.gap', label: 'Space between donors', min: 0, max: 80, step: 1, unit: 'px' },
      { type: 'range', key: 'ticker.speed', label: 'Scroll speed', min: 10, max: 300, step: 5, unit: 'px/s' } ] },
    { title: 'Each donor', hint: '', fields: [
      { type: 'toggle', key: 'ticker.avatar', label: 'Profile pictures' },
      { type: 'toggle', key: 'ticker.amounts', label: 'Amounts' },
      { type: 'segment', key: 'ticker.placeholder', label: 'No picture: show',
        options: [{ v: 'heart', l: 'Heart' }, { v: 'gift', l: 'Gift' }] },
      { type: 'image', key: 'ticker.placeholderImage', label: 'Or your own picture', empty: 'The heart or gift above' },
      { type: 'select', key: 'ticker.labels', label: 'Two totals read as', options: [
        { v: 'stream', l: '$40 this stream · $310 all time' }, { v: 'today', l: '$40 today · $310 total' },
        { v: 'tonight', l: '$40 tonight · $310 all time' }, { v: 'none', l: '$40 · $310' }] },
      { type: 'select', key: 'ticker.effectOn', label: 'Effect runs on', options: [
        { v: 'top', l: 'The top donor' }, { v: 'all', l: 'Every donor' }, { v: 'none', l: 'Nobody' }] } ] },
    { title: 'Background bar', hint: 'hidden by itself while there are no donors', fields: [
      { type: 'toggle', key: 'ticker.bar', label: 'Bar behind the list' },
      { type: 'color', key: 'ticker.barColor', label: 'Bar color' },
      { type: 'range', key: 'ticker.barOpacity', label: 'Bar strength', min: 0, max: 1, step: 0.05, unit: '%' } ] },
    { title: 'Donation alert', hint: 'color, headline, time on screen and celebration: Alerts tab', fields: [
      { type: 'toggle', key: 'ticker.alert', label: 'Show a card for each new donation', replay: true },
      { type: 'toggle', key: 'ticker.alertMessage', label: 'Show the donor’s message', replay: true },
      { type: 'range', key: 'ticker.alertWidth', label: 'Widest the card gets', min: 280, max: 1000, step: 10, unit: 'px', replay: true } ] }
  ];
  const DESIGNS = [{ id: 'ticker', label: 'Donor Ticker', blurb: 'Your donors scroll past; a card under the strip thanks each new one.', sections: SECTIONS }];
  const describe = () => ({ tab: 'Donor Ticker', designKey: 'design', designs: clone(DESIGNS),
    defaults: { design: 'ticker', ticker: clone(DEFAULT_LOOK.ticker) } });
  // For 'osw-get-alerts': one kind, the donation.
  const kinds = () => [{ id: 'donation', label: 'Donation', platforms: [], example: '$25.00' }];

  /* Made-up donors for previews and the picker. */
  const NAMES = ['PixelPilot42', 'LateNightLuna', 'Anonymous', 'Thee_Gerald', 'NovaKnight', 'CaptainWaffles', 'RetroRosa', 'MapleMoth'];
  function sample(totalsShown) {
    const amounts = [250, 120, 75, 50, 40, 25, 20, 10];
    const money = (n) => P.util.formatMoney(n, 'USD');
    return { event: 'DonorTicker', command: 'setDonations', totalsShown: totalsShown || 'AllTime',
      donations: NAMES.map((name, i) => ({ id: 'sample' + i, name, isAnonymous: name === 'Anonymous',
        totalAmountDisplay: money(amounts[i]), allTimeDisplay: money(amounts[i] * 3),
        streamAmount: i % 3 ? amounts[i] : 0, streamDisplay: money(i % 3 ? amounts[i] : 0), avatarUrl: '' })) };
  }
  const sampleCard = () => ({ event: 'DonorTicker', command: 'donationCard', id: 'sample1', name: 'LateNightLuna',
    amountDisplay: P.util.formatMoney(25, 'USD'), message: 'Keep up the great streams!', platform: 'tiltify' });

  return { VERSION, handle, setDonations, enqueue, playCard, stop, clear, setLook, update, defaults, fromSettings,
    describe, kinds, sample, sampleCard, DEFAULT_LOOK, REPLAY_KEYS, LABELS };
})();
