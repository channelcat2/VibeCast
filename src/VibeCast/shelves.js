// For services whose catalogue is only known to their own pages: reads the rows of pictures that the page underneath has drawn, so the
// living-room screen can show them. It reads what any such page has, a heading over a line of linked pictures, so it is not tied to how
// a service writes its page, and it lets the page go on loading rows (by scrolling it, unseen) while the person looks at the first ones.
function vibecastShelves({ titles, skip, clean = s => s, picture, titleOf, asks }) {
  const words = s => (s || '').replace(/\s+/g, ' ').trim();
  const roots = (scope = document) => { const found = [scope]; for (const e of scope.querySelectorAll('*')) if (e.shadowRoot) found.push(...roots(e.shadowRoot)); return found; };
  const links = () => roots().flatMap(r => [...r.querySelectorAll('a[href]')]).filter(a => titles.test(new URL(a.href, location.href).pathname) && !skip?.(a));
  const keyOf = a => { const u = new URL(a.href, location.href); return u.pathname.replace(/\/$/, ''); };
  const imageOf = e => {
    let best = null, size = 0;
    for (const i of [e, ...e.querySelectorAll('img, picture source, [style*="background-image"]')]) {
      let src = i.tagName === 'IMG' ? i.currentSrc || i.src : i.tagName === 'SOURCE' ? i.srcset?.split(',').at(-1)?.trim().split(' ')[0] : i.style?.backgroundImage?.match(/url\(["']?([^"')]+)/)?.[1];
      // A picture that loads only once it is in view shows a tiny stand-in until then. Its <source> already names the real one.
      if (i.tagName === 'IMG' && i.parentElement?.tagName === 'PICTURE' && (!i.complete || i.naturalWidth <= 2))
        src = [...i.parentElement.querySelectorAll('source')].map(s => s.srcset?.split(',').at(-1)?.trim().split(' ')[0]).find(Boolean) || src;
      if (!src || src.startsWith('data:')) continue;
      const r = i.getBoundingClientRect(), s = i.tagName === 'SOURCE' ? 1 : r.width * r.height || i.naturalWidth * i.naturalHeight || 1;
      if (s >= size) [best, size] = [{ src, tall: r.height > r.width * 1.2, alt: i.alt }, s];
    }
    return best && { ...best, src: picture ? picture(best.src) : best.src };
  };
  /** How far the person is with a title, as its card shows it: a bar with a value or a width, or words such as "12 min left". */
  function marksOf(card) {
    let share = 0;
    for (const b of card.querySelectorAll('progress, meter, [role=progressbar], [role=meter], [class*="progress" i], [data-testid*="progress" i]')) {
      const n = k => parseFloat(b.getAttribute(k)), low = n('aria-valuemin') || 0, high = n('aria-valuemax') || 100;
      if (b.localName === 'progress' || b.localName === 'meter') share = b.hasAttribute('value') ? b.value / b.max * 100 : 0;
      else if (n('aria-valuenow') >= 0) share = (n('aria-valuenow') - low) / (high - low) * 100;
      else for (const e of [b, ...b.querySelectorAll('[style]')]) {
        const s = e.style, wide = s?.width?.match(/^([\d.]+)%$/)?.[1], drawn = s?.transform?.match(/scaleX\(([\d.]+)\)/)?.[1];
        if (wide !== undefined || drawn !== undefined) share = drawn !== undefined ? drawn * 100 : +wide;
        if (share > 0 && share < 100) break;
      }
      if (share > 0) break;
    }
    if (!(share > 1)) return {};
    if (share >= 95) return { done: true };
    const m = [card.innerText, ...[card, ...card.querySelectorAll('[aria-label]')].map(e => e.getAttribute('aria-label'))].join(' ').match(/(?:(\d+)\s*h(?:r|rs|ours?)?\.?,?\s*)?(?:(\d+)\s*m(?:ins?|inutes?)?\.?\s*)(?:left|remaining)/i);
    return { seen: share, ...m && { left: (+(m[1] || 0) * 60 + +m[2]) * 60 } };
  }
  const heading = 'h1, h2, h3, h4, h5, [role=heading]';
  /** The box of one title: the largest thing around the link that holds no other title. */
  function cardOf(a, key) {
    let c = a;
    while (c.parentElement && c.parentElement !== document.body) {
      const up = c.parentElement, inside = [...up.querySelectorAll('a[href]')].filter(o => titles.test(new URL(o.href, location.href).pathname) && keyOf(o) !== key);
      if (inside.length) break;
      c = up;
    }
    return c;
  }
  /** The name over a line: the nearest heading before it, or in it, that is not inside one of its cards. */
  function nameOf(shelf, cards) {
    const before = h => shelf.contains(h) || !!(h.compareDocumentPosition(shelf) & Node.DOCUMENT_POSITION_FOLLOWING);
    for (let s = shelf; s && s !== document.body; s = s.parentElement) {
      const own = [...s.querySelectorAll(heading)].filter(h => before(h) && !cards.some(c => c.contains(h)) && words(h.innerText).length > 1).at(-1);
      if (own) return words(own.innerText);
      const label = s.getAttribute('aria-label');
      if (label && words(label).length > 2 && !/^(carousel|list|slider)$/i.test(label)) return words(label);
      if (s.parentElement && [...s.parentElement.querySelectorAll('a[href]')].filter(o => titles.test(new URL(o.href, location.href).pathname)).length > cards.length * 3) break; // Already in the next line.
    }
    return '';
  }

  /** Every line of titles on the page, top to bottom: { name, items }. */
  function read() {
    const seen = new Map();
    for (const a of links()) {
      const key = keyOf(a);
      const card = cardOf(a, key), img = imageOf(card) || imageOf(a);
      if (!img) continue;
      const known = seen.get(card);
      if (!known) seen.set(card, { a, key, card, img });
    }
    // A line is the closest box around a card that holds two or more of them.
    const lines = new Map();
    for (const c of seen.values()) {
      let s = c.card.parentElement;
      while (s && s !== document.body && [...seen.keys()].filter(k => s.contains(k)).length < 2) s = s.parentElement;
      if (!s || s === document.body) continue;
      if (!lines.has(s)) lines.set(s, []);
      lines.get(s).push(c);
    }
    const rows = [];
    for (const [shelf, cards] of lines) {
      const known = new Set(), items = [];
      for (const c of cards) {
        if (known.has(c.key)) continue;
        known.add(c.key);
        const named = c.card.querySelector(heading), label = c.a.getAttribute('aria-label') || c.card.getAttribute('aria-label');
        const title = clean(words(titleOf?.(c.card, c.a)) || words(named?.innerText) || words(label) || words(c.img.alt) || words(c.a.innerText).split(' · ')[0]);
        if (!title) continue;
        const r = c.card.getBoundingClientRect();
        items.push({ id: c.key, title, image: c.img.src, wide: c.img.tall ? '' : c.img.src, tall: c.img.tall, ...marksOf(c.card), url: c.a.href, x: r.left, link: c.a });
      }
      // One picture alone, or the numbered slides of a banner, is not a row to choose from.
      if (items.length > 1) rows.push({ name: nameOf(shelf, cards.map(c => c.card)), items, y: shelf.getBoundingClientRect().top + scrollY, shelf });
    }
    return rows.sort((a, b) => a.y - b.y);
  }

  // The page loads its lines as they come into view. It is scrolled along underneath, unseen, a screen at a time.
  let grown = 0, scrolling = false;
  async function grow(times = 8) {
    if (scrolling) return;
    scrolling = true;
    try {
      const box = [document.scrollingElement, ...document.querySelectorAll('main, [role=main], #root > div, #app > div')].find(e => e && e.scrollHeight > e.clientHeight + 200) || document.scrollingElement;
      for (let i = 0; i < times; i++) {
        box.scrollTop += innerHeight * 1.5;
        grown++;
        await new Promise(r => setTimeout(r, 450));
      }
    } finally { scrolling = false; }
  }

  /** The page came, but with nothing on it to choose, such as a note that the service is down. */
  const dead = () => document.readyState === 'complete' && !roots().some(r => !r.host?.localName.startsWith('vibecast') && r.querySelector('a[href], button, input, [role=button], iframe'));

  /** Waits until the page has drawn some lines, at most a while. Fails when nothing can come of it. */
  async function ready(ms = 15000) {
    let asked = 0, nothing = 0;
    for (const end = Date.now() + ms; Date.now() < end; await new Promise(r => setTimeout(r, 250))) {
      if (read().length) return true;
      asked = asks?.() ? asked + 1 : 0;
      if (asked > 5) return false; // A sign-in, which nobody should have to wait for.
      nothing = dead() ? nothing + 1 : 0;
      if (nothing > 20) throw new Error('The page is empty');
    }
    return false;
  }

  /** Rows for the living-room screen: as many as asked, each one read when its turn comes. */
  function rows(add, count = 24) {
    let known = null, first = null;
    // Lines already read keep their place, also when the page drops them again as it scrolls on.
    const take = () => {
      for (const r of read()) {
        const same = known.find(k => k.shelf === r.shelf || (k.name === r.name && k.items[0]?.id === r.items[0]?.id));
        // Cards show how far somebody is a little later than the rest, and differently after a film.
        if (same) for (const v of r.items) { const o = same.items.find(o => o.id === v.id); if (o) { for (const k of ['seen', 'left', 'done']) delete o[k]; Object.assign(o, v.done ? { done: true } : v.seen ? { seen: v.seen, left: v.left } : {}); } }
        if (same) { if (r.items.length > same.items.length) same.items = r.items; same.shelf = r.shelf; } else known.push(r);
      }
      return known;
    };
    const now = async () => {
      if (known?.length) take();
      if (!known) { await (first ??= ready()); if (!known) { known = []; take(); grow(); } }
      return known;
    };
    for (let i = 0; i < count; i++) add(`#${i + 1}`, async () => {
      let all = await now();
      // Further lines arrive while the page is scrolled underneath.
      for (let t = 0; t < 20 && !all[i] && (scrolling || grown < 40); t++) { if (!scrolling) grow(4); await new Promise(r => setTimeout(r, 400)); all = take(); }
      const r = all[i];
      return r ? { name: !r.name || /^(title|slide|item) (number )?\d+/i.test(r.name) ? (i ? 'More' : 'Featured') : r.name, items: r.items.map(({ x, link, ...v }) => v) } : { items: [] };
    });
  }

  return { read, rows, ready, grow, imageOf };
}

/**
 * The living-room screen for a service whose rows are read from its own home page (see vibecastShelves). Its titles open on the service's own
 * page of that title, chosen with the remote, with Play already chosen, and the film plays in the service's own player, under the same bar
 * of buttons as the other services. "s" says where things are on that site:
 * { name, accent, home: path test, titles: path test of a title's page, film: path test of a playing film, signInUrl, search(words),
 *   logo(), account: [[id, name, icon, address]], who(), picture(url), clean(title), titleOf(card, link),
 *   closePlayer(), video(): the playing film, where the page hides it,
 *   reach: { at(), length(), to(s) }, where the clock of its video is not the film's, advert(): whether one is on }
 */
function vibecastShelfScreen(s) {
  const asks = () => !!document.querySelector('input[type=password], input[type=email], input[autocomplete=username]');
  const shelves = vibecastShelves({ titles: s.titles, picture: s.picture, clean: s.clean, titleOf: s.titleOf, asks });
  const area = v => { const r = v.getBoundingClientRect(); return r.width * r.height; };
  const isFilm = path => !!s.film?.(path);
  // Only the real player: a title's page plays a trailer across its top.
  const film = () => isFilm(location.pathname) && (s.video ? s.video() : [...document.querySelectorAll('video')].filter(v => v.readyState > 0 || v.currentSrc).sort((a, b) => area(b) - area(a))[0]) || null;
  const words = t => (t || '').replace(/\s+/g, ' ').trim();
  // A home page that shows no titles, but a sign-in or a welcome, belongs to the site itself.
  let gaveUp = '';
  const isHome = path => s.home(path) && gaveUp !== path;

  // The page that lists a title: Play is chosen at once, so OK starts it. Once for each page, and not after the person has moved.
  let chosenOn = '', movedOn = '';
  addEventListener('keydown', e => { if (e.isTrusted) movedOn = location.pathname; }, true);
  function choosePlay(tries = 30) {
    const here = location.pathname;
    if (isFilm(here) || s.home(here) || chosenOn === here || movedOn === here) return;
    const seen = b => { const r = b.getBoundingClientRect(); return r.width > 20 && r.height > 20 && r.top >= 0 && r.bottom <= innerHeight; };
    const all = [...document.querySelectorAll('button, a[href], [role=button]')].filter(seen).map(b => [b, words(b.innerText || b.getAttribute('aria-label'))]);
    const play = (all.find(([, t]) => /^(play|resume|continue|watch|start)\b/i.test(t) && !/trailer/i.test(t)) || all.find(([, t]) => /^(play|watch)\b/i.test(t)))?.[0];
    if (play) { chosenOn = here; window.__vibecast?.choose?.(play); }
    else if (tries > 0) setTimeout(choosePlay, 200, tries - 1);
  }

  const screen = vibecastScreen({
    name: s.name, accent: s.accent, sameDocument: true,
    isHome,
    menu: [],
    renews: true,
    logo: s.logo,
    signedIn: () => !gaveUp && (s.signedIn?.() ?? true),
    account: { who: s.who || (async () => ({})), menu: s.account || [] },
    get signInUrl() { return typeof s.signInUrl === 'function' ? s.signInUrl() : s.signInUrl; },
    searchUrl: s.search,
    rows(name, arg, { add }) {
      if (name !== 'home') return;
      shelves.rows(add);
      // Nothing to show: the site's own page takes over, for its sign-in or its profiles.
      shelves.ready(20000).then(found => {
        if (found || !s.home(location.pathname)) return;
        gaveUp = location.pathname;
        screen.check();
        // It may go on to its titles without another address, as after a profile was picked.
        const look = setInterval(() => {
          if (gaveUp && (gaveUp !== location.pathname || asks() || !shelves.read().length)) return;
          clearInterval(look);
          if (!gaveUp) return;
          gaveUp = '';
          screen.afresh();
          screen.check();
        }, 1000);
      }, () => {}); // Each row says so.
    },
    /** Lets the site open the title itself, as a click would, so its own page is there at once. */
    go(url) {
      const want = new URL(url, location.href).pathname.replace(/\/$/, '');
      const link = [...document.querySelectorAll('a[href]')].find(a => a.isConnected && new URL(a.href, location.href).pathname.replace(/\/$/, '') === want);
      if (link) link.click(); else location.assign(url);
      choosePlay();
    },
    film,
    seek: false, // Not tried yet with setting the film's time directly, so their players keep their own Left and Right.
    // A party moves the video itself, as others who watch together with these services do.
    reach: s.reach || {
      at: () => film()?.currentTime,
      length: () => { const v = film(); return v && Number.isFinite(v.duration) ? v.duration : NaN; },
      to: t => { const v = film(); if (v) v.currentTime = t; },
    },
    advert: s.advert,
    isFilm,
    /** The title's own page, or a question of the site such as a sign-in, rather than a film. */
    blocked: () => !isFilm(location.pathname) || asks(),
    about: () => ({ title: s.title?.() || words(document.title.replace(s.titleEnd || / [|\-–] .*$/, '')), by: s.name }),
    buttons: () => [],
  });
  if (!s.home(location.pathname)) addEventListener('load', () => choosePlay());
  // Back to the home page from a film or a title: forget that the home page was given up, in case the person has signed in meanwhile.
  window.navigation?.addEventListener('currententrychange', () => { if (gaveUp && gaveUp !== location.pathname) { gaveUp = ''; screen.afresh(); } if (!s.home(location.pathname)) choosePlay(); });
  // Back in a player that lies over the page of its title closes the player, and leaves the page.
  addEventListener('vibecast', e => { if (e.detail === 'back' && !e.defaultPrevented && (s.closePlayer && window.__vibecast?.watching?.() && window.__vibecast.keeps?.() || s.closePlayer?.())) e.preventDefault(); });
  return screen;
}
