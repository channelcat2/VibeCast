// Instagram, as reels: one fills the height of the screen, and Up and Down go to the one before and the next. It is Instagram's own page of reels, which
// loads, plays and counts them itself. This only makes the current one as large as the window and gives it VibeCast's buttons. Everything else, such as
// the search or somebody's profile, is the website as it is, worked with the highlight of remote.js.
// What people see without an account is up to Instagram: one reel that was opened by its address, and a few of the others until it asks for a sign-in.
if (window === window.top && /(^|\.)instagram\.com$/.test(location.hostname)) {
  const send = (vibecast, more) => window.chrome?.webview?.postMessage({ vibecast, ...more });
  const reel = /^\/(?:[\w.]+\/)?reels?\/([\w-]{8,60})\/?$/, feed = '/reels/', store = 'vibecast-instagram';
  const codeOf = path => reel.exec(path)?.[1] ?? '', addressOf = code => `/reels/${code}/`;
  const signedIn = () => /(^|; )ds_user_id=\d/.test(document.cookie);
  const onReels = () => location.pathname === feed || !!codeOf(location.pathname);
  // The small page of a single post plays the same reel, but not large and not with the next ones.
  if (codeOf(location.pathname) && !location.pathname.startsWith(feed)) location.replace(addressOf(codeOf(location.pathname)));

  // ---- The reel in front, as large as the window ----

  // The site notices which reel is in sight by where its boxes are, and stops noticing when they are hidden with "visibility" or taken out of the list.
  // So its list stays, only larger, and all that lies around a video is made transparent.
  const looks = new CSSStyleSheet();
  looks.replaceSync(`
    html[vibecast-reels] { background: #000 !important; overflow: hidden !important }
    html[vibecast-small]::before { display: none !important }
    html[vibecast-reels], html[vibecast-reels] body, html[vibecast-reels] [vibecast-around] { scrollbar-width: none !important }
    html[vibecast-reels] body { background: none !important; overflow: hidden !important }
    html[vibecast-reels]::before { content: ""; position: fixed; inset: -80px; z-index: -1; background: var(--vibecast-behind, none) center / cover; filter: blur(44px) brightness(.4) saturate(1.2) }
    html[vibecast-reels] [vibecast-around] { background: none !important; opacity: 1 !important }
    html[vibecast-reels] [vibecast-around] > :not([vibecast-around], [vibecast-list]) { opacity: 0 !important; pointer-events: none !important }
    html[vibecast-reels] [vibecast-list] { position: fixed !important; inset: 0 !important; width: 100vw !important; height: 100vh !important; max-width: none !important; max-height: none !important; margin: 0 !important; padding: 0 !important; border: 0 !important; background: none !important; scrollbar-width: none !important }
    html[vibecast-reels] [vibecast-reel] { display: block !important; position: relative !important; inset: auto !important; flex: none !important; width: 100vw !important; height: 100vh !important; min-width: 0 !important; min-height: 0 !important; max-width: none !important; max-height: none !important; margin: 0 !important; padding: 0 !important; border: 0 !important; border-radius: 0 !important; background: none !important }
    html[vibecast-reels] [vibecast-reel]:not(video) { transform: none !important }
    html[vibecast-reels] [vibecast-reel] > :not([vibecast-reel]) { position: absolute !important; opacity: 0 !important; pointer-events: none !important }
    html[vibecast-reels] video[vibecast-reel] { object-fit: contain !important }
  `);
  document.adoptedStyleSheets.push(looks);
  const root = () => document.documentElement, on = () => root().hasAttribute('vibecast-reels');
  /** A question of the site, such as whether to sign in. It is shown as it is. */
  const question = () => [...document.querySelectorAll('[role=dialog]')].find(d => d.getBoundingClientRect().width > 100);
  let list = null;
  const itemOf = v => { let e = v; while (e && e.parentElement !== list) e = e.parentElement; return e; };
  /** The reel that is in sight, or null between two. */
  const item = () => list?.isConnected && on() ? [...list.children].find(e => Math.abs(e.getBoundingClientRect().top) < 4) : null;
  /** The address follows a moment after the reel, and until then it is the one before. */
  let leaving = null;
  const film = () => {
    if (!codeOf(location.pathname) || leaving && leaving.path === location.pathname && performance.now() - leaving.when < 3000) return null;
    leaving = null;
    return item()?.querySelector('video') ?? null;
  };
  function lay() {
    const ask = question();
    if (!onReels() || ask) { root().removeAttribute('vibecast-reels'); return; }
    const first = document.querySelector('main video, video');
    let s = first?.parentElement;
    while (s && s !== document.body && getComputedStyle(s).scrollSnapType === 'none') s = s.parentElement;
    if (!s || s === document.body) return;
    const fresh = list !== s || !on(), at = list === s && !on() ? s.scrollTop / Math.max(1, s.firstElementChild?.offsetHeight || 1) : null;
    if (list !== s) { for (const e of document.querySelectorAll('[vibecast-list], [vibecast-around]')) for (const a of ['vibecast-list', 'vibecast-around']) e.removeAttribute(a); list = s; }
    s.setAttribute('vibecast-list', '');
    for (let e = s.parentElement; e && e !== root(); e = e.parentElement) if (!e.hasAttribute('vibecast-around')) e.setAttribute('vibecast-around', '');
    for (const v of s.querySelectorAll('video')) for (let e = v; e && e !== s; e = e.parentElement) if (!e.hasAttribute('vibecast-reel')) e.setAttribute('vibecast-reel', '');
    // One without its video yet is as high as the others.
    for (const e of s.children) if (!e.hasAttribute('vibecast-reel')) e.setAttribute('vibecast-reel', '');
    if (!fresh) return;
    root().setAttribute('vibecast-reels', '');
    if (at !== null) s.scrollTo({ top: Math.round(at) * innerHeight, behavior: 'instant' });
  }
  addEventListener('resize', () => { const i = lastAt; requestAnimationFrame(() => { if (on() && list) list.scrollTo({ top: i * innerHeight, behavior: 'instant' }); }); });
  let lastAt = 0;

  /** The page of a reel that can't be shown. It has no video, whatever the language, and by then the site has said why. */
  let without = 0;
  const gone = () => !!codeOf(location.pathname) && without > 12 && !question() && !document.querySelector('video');

  // ---- What is known of it ----

  const pictureOf = e => [...e?.querySelectorAll('img') ?? []].filter(i => /^https:/.test(i.src)).sort((a, b) => b.naturalWidth * b.naturalHeight - a.naturalWidth * a.naturalHeight).find(i => i.naturalHeight > 200)?.src || document.querySelector('meta[property="og:image"]')?.content || '';
  const by = e => /^\/([\w.]+)\//.exec(e?.querySelector('a[href$="/reels/"], a[role=link][href^="/"]')?.getAttribute('href') ?? '')?.[1] ?? '';
  /** What was written about it. The longest text of the item, for the site gives its boxes no names. */
  const words = e => [...e?.querySelectorAll('[dir=auto], [role=presentation], h1') ?? []].filter(x => !x.querySelector('svg, video, a[href$="/reels/"]')).map(x => (x.innerText || x.textContent).trim()).filter(x => x.length > 3 && /\p{L}{2}/u.test(x) && !/^@?[\w.]+$/.test(x)).sort((a, b) => b.length - a.length)[0] ?? '';
  let known = { path: '' };
  function facts() {
    const path = location.pathname, e = film() && item();
    if (e && (known.path !== path || !known.title || !known.image || performance.now() - known.when > 2000)) {
      const who = by(e) || (known.path === path ? known.who : ''), about = words(e), line = about.split('\n')[0].trim();
      known = { path, when: performance.now(), who, about, image: pictureOf(e) || (known.path === path ? known.image : ''), title: line ? line.length > 90 ? line.slice(0, 88).trimEnd() + '…' : line : who ? `Reel by ${who}` : 'Instagram reel' };
    }
    return known.path === path ? known : {};
  }
  const thisReel = () => { const f = facts(), code = codeOf(location.pathname); return code && film() ? { url: location.origin + addressOf(code), title: f.title || 'Instagram reel', image: f.image } : null; };

  // ---- In a party ----

  // Reels that somebody only looks through in a party are their own. One that was opened for it, by its address or with Play now, is everyone's, and with
  // the host so are the ones that follow.
  let meant = !!codeOf(location.pathname), told = 0, more = false, guest = false, heardAt = -1e9;
  const inParty = () => !!window.__vibecastInParty;
  /** VibeCast says these again and again while a party watches this page, also the small one in the corner. */
  const goesOn = () => more && performance.now() - heardAt < 5000, follows = () => guest && performance.now() - heardAt < 5000;
  const ask = (...what) => screen.ask(...what);
  function choose(tools) {
    const r = thisReel();
    if (!r) return;
    const play = () => { send('chosen', { ...r, at: 0, seek: true }); meant = true; told = performance.now(); const v = film(); if (v) { v.currentTime = 0; v.play().catch(() => {}); } };
    if (!ask(r, { x: innerWidth * .42, y: innerHeight * .45 }, play)) tools?.say('Start a party to add reels to its queue');
  }

  // Instagram begins every reel anew when it is over. In a party the next one of the queue comes instead. With none there it begins anew for everyone:
  // the host's does, and the others wait at their last picture until they hear that.
  let waits = 0;
  addEventListener('ended', e => {
    clearTimeout(waits);
    if (e.target !== film() || !meant || !(goesOn() || follows())) return;
    e.stopImmediatePropagation();
    const v = e.target, again = () => { if (v !== film() || !v.ended) return; if (goesOn()) waits = setTimeout(again, 4000); else v.play().catch(() => {}); };
    waits = setTimeout(again, goesOn() ? 8000 : 3000);
  }, true);

  // ---- From one to another ----

  let flipped = -1e9;
  /** @param by 1 is the next reel and -1 the one before. */
  function flip(by, tools) {
    if (performance.now() - flipped < 260 || !on() || !list) return;
    if (meant && follows()) { flipped = performance.now(); if (!window.__vibecast?.refuses()) tools?.say('Only the host can go to the next reel'); return; }
    const to = Math.round(list.scrollTop / innerHeight) + by, e = list.children[to];
    flipped = performance.now();
    if (!e) { if (by > 0) tools?.say('Loading…'); return; }
    leaving = { path: location.pathname, when: performance.now() };
    lastAt = to;
    list.scrollTo({ top: to * innerHeight, behavior: 'instant' });
    if (!matchMedia('(prefers-reduced-motion: reduce)').matches) e.animate([{ transform: `translateY(${by * 60}px)`, opacity: .2 }, { transform: 'none', opacity: 1 }], { duration: 240, easing: 'cubic-bezier(.2, .7, .2, 1)' });
    behind();
  }
  function behind() {
    const src = pictureOf(item()), now = src ? `url("${src.replace(/["\\]/g, '')}")` : '';
    if (now && root().style.getPropertyValue('--vibecast-behind') !== now) root().style.setProperty('--vibecast-behind', now);
  }
  /** Opens a reel by its address. Within the page of reels the site changes it itself. */
  function go(path) {
    const code = codeOf(new URL(path, location.href).pathname);
    if (!code || !onReels() || !list?.isConnected) { location.assign(code ? addressOf(code) : path); return; }
    meant = true;
    told = performance.now();
    if (codeOf(location.pathname) === code) { const v = film(); if (v) { v.currentTime = 0; v.play().catch(() => {}); } return; }
    // In place of the one before, so that Back leaves the reels and doesn't go through them.
    history.replaceState({}, '', addressOf(code));
    dispatchEvent(new PopStateEvent('popstate', { state: {} }));
  }
  // A reel among the results of a search or on a profile opens large as well.
  addEventListener('click', e => {
    const a = e.target.closest?.('a[href]'), path = a && new URL(a.href, location.href).pathname;
    if (on() && e.isTrusted && !e.button && list?.contains(e.target)) { e.preventDefault(); e.stopImmediatePropagation(); if (inParty() && !meant) choose(); else window.__vibecast?.toggle(); return; }
    if (!a || onReels() || !(codeOf(path) || /\/p\/[\w-]+\/?$/.test(path) && a.querySelector('svg[aria-label="Clip"], svg[aria-label="Reel"]'))) return;
    const code = codeOf(path) || /\/p\/([\w-]+)/.exec(path)[1], picture = a.querySelector('img'), r = { url: location.origin + addressOf(code), title: (picture?.alt || 'Instagram reel').slice(0, 90), image: picture?.src || '' };
    e.preventDefault();
    e.stopImmediatePropagation();
    const open = () => { send('chosen', { ...r, at: 0, seek: true }); location.assign(r.url); };
    const box = a.getBoundingClientRect();
    if (!ask(r, { x: box.x + box.width / 2, y: box.y + box.height / 2 }, open)) open();
  }, true);
  let rolled = -1e9;
  addEventListener('wheel', e => {
    if (!on() || !list || e.composedPath().some(p => p.localName === 'vibecast-watch')) return;
    e.preventDefault();
    // A touchpad goes on for a while after a swipe. That is still the same one, and goes one reel further.
    const goesOn = performance.now() - rolled < 150 && Math.abs(vibecastTurned(e)) < 120;
    rolled = performance.now();
    if (!goesOn && Math.abs(e.deltaY) > 3 && performance.now() - flipped > 420) flip(Math.sign(e.deltaY), shown);
  }, { capture: true, passive: false });

  // ---- The heart, and the way to the rest of Instagram ----

  /** The heart of the reel. Its drawing is the same in every language, its name is not. */
  function heart() {
    const all = [...item()?.querySelectorAll('svg') ?? []], is = s => s.getAttribute('aria-label') || '';
    const liked = all.find(s => is(s) === 'Unlike' || s.querySelector('path[d^="M34.6 3.1"]')), svg = liked || all.find(s => is(s) === 'Like' || s.querySelector('path[d^="M16.792 3.904"]'));
    return svg && { liked: !!liked, press: () => svg.closest('[role=button], button')?.click() };
  }
  const signIn = () => { try { sessionStorage.setItem(store, 'signs in'); } catch { /* Then it opens at the home feed. */ } location.assign('/accounts/login/?next=%2Freels%2F'); };
  function browse(tools) {
    const own = [...document.querySelectorAll('a[href]')].find(a => /^\/[\w.]+\/$/.test(a.getAttribute('href')) && !a.closest('[vibecast-list]') && a.querySelector('img'))?.getAttribute('href');
    const to = (title, about, path) => ({ title, about, run: () => { tools.close(); location.assign(path); } });
    tools.openPanel('Instagram', [
      to('Reels', 'More reels for you', feed), ...signedIn()
        ? [to('Search and explore', 'Find people, topics and reels', '/explore/'), to('Following', 'Posts from accounts you follow', '/'), ...own ? [to('Profile', own.slice(1, -1), own), to('Saved', 'What you saved', own + 'saved/')] : []]
        : [to('Explore', 'What is popular right now', '/explore/'), { title: 'Sign in', about: 'For your own reels, likes and search', run: signIn }],
    ]);
  }
  /** The words of the reel, and who made it. */
  const about = tools => { const f = facts(); tools.openPanel('About', [f.who && `@${f.who}`, f.about].filter(Boolean).join('\n\n') || 'Nothing was written about this reel.'); };

  let shown = null; // The tools of the bar, once it was there.
  const screen = vibecastScreen({
    name: 'Instagram', accent: '#E1306C', sameDocument: true, ownBar: 'vibecast-none',
    isHome: () => false, // It has no rows. The reels are the first page.
    isFilm: path => !!codeOf(path),
    menu: [], logo: () => null, signedIn, account: { async who() { return {}; }, menu: [] }, rows() {}, preview: () => null, previewState() {},
    searchUrl: query => `https://www.instagram.com/explore/search/keyword/?q=${encodeURIComponent(query)}`,
    film, go,
    seek: {
      at: () => film()?.currentTime,
      length: () => { const v = film(); return v && Number.isFinite(v.duration) ? v.duration : NaN; },
      to(s) { const v = film(), over = v?.ended; if (!v || over && s > v.duration - .5) return; v.currentTime = s; if (over) v.play().catch(() => {}); },
    },
    filmUrl: () => location.origin + addressOf(codeOf(location.pathname)),
    blocked: () => !!question() || gone(),
    /** It is gone, or only for people who follow its maker. */
    refused: () => gone(),
    paused: () => { const v = film(); return !!v?.paused && !v.ended; },
    over: v => v.ended && goesOn(),
    /** Looking through reels is a place to come back to, as a list is in the other apps. */
    wanders: () => !meant,
    /** Reels that are only looked through in a party are not the party's. */
    apart: () => inParty() && !meant,
    offered: () => inParty() && !meant ? thisReel() : null,
    heard(what) { if (what.guest !== undefined) [guest, more, heardAt] = [what.guest, !!what.more, performance.now()]; },
    flip(by, tools) { shown = tools; flip(by, tools); },
    /** OK pauses. Among reels that nobody else sees it asks whether the party should. True when it did. */
    chose(tools) { shown = tools; if (!inParty() || meant) return false; choose(tools); return true; },
    about() { const f = facts(); return { title: f.title || 'Instagram reel', by: f.who ? `@${f.who}` : 'Instagram', image: f.image }; },
    buttons(tools) {
      shown = tools;
      const h = heart();
      return [
        ...inParty() && !meant ? [['queue', 'Play or queue', () => choose(tools)]] : [],
        signedIn() ? ['heart', () => heart()?.liked ? 'Unlike' : 'Like', () => { const now = heart(); if (!now) return; now.press(); setTimeout(() => tools.say(heart()?.liked ? 'Liked' : 'Like removed'), 250); }, h?.liked ? 'solid' : ''] : ['signin', 'Sign in', signIn],
        ['menu', 'Browse', () => browse(tools)], ['about', 'About', () => about(tools)],
      ];
    },
  });

  // ---- What the site shows instead ----

  let hinted = '';
  const hint = (what, words) => { if (hinted !== what) window.__vibecast?.hint(words); hinted = what; };
  function look() {
    if (!document.body) return;
    try { if (location.pathname === '/' && signedIn() && sessionStorage.getItem(store)) { sessionStorage.removeItem(store); location.replace(feed); return; } } catch { /* It stays at the home feed. */ }
    lay();
    const v = film();
    without = !codeOf(location.pathname) || v || document.readyState !== 'complete' ? 0 : without + 1;
    if (v) {
      hinted = '';
      if (list) lastAt = Math.round(list.scrollTop / innerHeight);
      // The site begins without sound, as browsers want it.
      if (v.muted && !v.paused) { const b = item().querySelector('svg[aria-label="Audio is muted"]')?.closest('[role=button], button'); if (b) b.click(); if (v.muted) v.muted = false; }
      behind();
    } else if (onReels() && question() && !signedIn()) {
      const first = hinted !== 'account';
      hint('account', 'Instagram shows only a few reels without an account. Sign in to see more.');
      const b = [...question().querySelectorAll('[role=button], button, a')].at(-1);
      if (b && (first || !question().contains(document.activeElement))) window.__vibecast?.choose(b);
    } else if (gone()) hint('gone', signedIn() ? 'Instagram doesn\'t show this reel. It may be private or removed.' : 'Instagram doesn\'t show this reel. It may be removed, or need an account.');
  }
  setInterval(look, 200);
  // What was looked through once is not the party's when somebody comes back to it, unless that is what they came for.
  addEventListener('vibecast', e => { if (e.detail === 'wake' && inParty() && !window.__vibecastTv?.small && performance.now() - told > 5000 && !codeKept()) meant = false; });
  addEventListener('vibecast', e => { if (e.detail === 'wake' && !meant) setTimeout(() => film()?.play().catch(() => {}), 300); });
  const codeKept = () => performance.now() < 8000; // The page itself was only just opened, for its address.
}
