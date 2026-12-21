// What the living-room screen shows for Apple TV: the rows of its own Apple TV page. Each title opens on Apple TV's own page of it, where
// the film plays in a player laid over that page.
if (window === window.top && location.hostname === 'tv.apple.com' && !window.__vibecastTv) {
  const area = v => { const r = v.getBoundingClientRect(); return Math.max(0, Math.min(r.right, innerWidth) - Math.max(r.left, 0)) * Math.max(0, Math.min(r.bottom, innerHeight) - Math.max(r.top, 0)); };
  // Its parts are partly web components, whose videos are inside their own shadow roots. The hosts are looked for at most once a second.
  let hosts = [], hostsAt = -1e9;
  const videos = () => {
    if (performance.now() - hostsAt > 1000) { hosts = [...document.querySelectorAll('*')].filter(e => e.shadowRoot); hostsAt = performance.now(); }
    return [...document.querySelectorAll('video'), ...hosts.flatMap(h => [...h.shadowRoot.querySelectorAll('video')])];
  };
  // The page of a title plays a muted preview across its top, in a background video. Only the real player is a film.
  const preview = v => v.getRootNode().host?.localName === 'amp-background-video' || !!v.closest('amp-background-video');
  const video = () => videos().filter(v => !preview(v) && (v.readyState > 0 || v.currentSrc) && area(v) > innerWidth * innerHeight * 0.5).sort((a, b) => area(b) - area(a))[0] || null;
  const titlePage = path => /^\/([a-z]{2}\/)?(show|movie|episode)\/[^/]+\/umc\.[\w.]+\/?$/i.test(path);
  const signInButton = () => [...document.querySelectorAll('header button, nav button, button')].find(b => /^\s*sign in\s*$/i.test(b.innerText) && b.getBoundingClientRect().width > 0);
  // Apple's sign-in is a window over its page, opened by a button, not an address. This address opens the page and presses that button.
  // The mark is after a #, because Apple's server drops what it does not know from the rest of the address as it sends it on.
  // The page is the site's own while it does, also after Apple has tidied the mark out of the address.
  const signInMark = 'vibecast-sign-in', signingIn = location.hash === '#' + signInMark;
  if (signingIn) {
    // Pressed before the page has woken up, the button does nothing, so it is pressed again until Apple's window is open.
    const open = () => !!document.querySelector('dialog[open] iframe');
    const press = (tries = 20) => { if (open()) return; signInButton()?.click(); if (tries > 0) setTimeout(press, 750, tries - 1); };
    addEventListener('load', () => press());
  }
  const mark = () => {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.setAttribute('viewBox', '0 5.5 24 13');
    const p = document.createElementNS('http://www.w3.org/2000/svg', 'path');
    p.setAttribute('fill', '#fff');
    p.setAttribute('d', 'M20.57 17.735h-1.815l-3.34-9.203h1.633l2.02 5.987c.075.231.273.9.586 2.012l.297-.997.33-1.006 2.094-6.004H24zm-5.344-.066a5.76 5.76 0 0 1-1.55.207c-1.23 0-1.84-.693-1.84-2.087V9.646h-1.063V8.532h1.121V7.081l1.476-.602v2.062h1.707v1.113H13.38v5.805c0 .446.074.75.214.932.14.182.396.264.75.264.207 0 .495-.041.883-.115zm-7.29-5.343c.017 1.764 1.55 2.358 1.567 2.366-.017.042-.248.842-.808 1.658-.487.71-.99 1.418-1.79 1.435-.783.016-1.03-.462-1.93-.462-.89 0-1.17.445-1.913.478-.758.025-1.344-.775-1.838-1.484-.998-1.451-1.765-4.098-.734-5.88.51-.89 1.426-1.451 2.416-1.46.75-.016 1.468.512 1.93.512.461 0 1.327-.627 2.234-.536.38.016 1.452.157 2.136 1.154-.058.033-1.278.743-1.27 2.219M6.468 7.988c.404-.495.685-1.18.61-1.864-.585.025-1.294.388-1.723.883-.38.437-.71 1.138-.619 1.806.652.05 1.328-.338 1.732-.825Z');
    svg.append(p);
    return svg;
  };
  vibecastShelfScreen({
    name: 'Apple TV', accent: '#8E8E99',
    // Its Apple TV page, and the home page of the whole TV app, which shows Up Next to someone signed in.
    home: path => /^\/([a-z]{2}\/?)?$|^\/([a-z]{2}\/)?(apple-tv|channel\/apple-tv\/tvs\.sbd\.4000)\/?$/i.test(path) && !signingIn,
    titles: /^\/([a-z]{2}\/)?(show|movie|episode)\/[^/]+\/umc\.[\w.]+\/?$/i,
    // The player opens over the page of the title, at the same address.
    film: path => titlePage(path) && !!video(),
    video,
    signedIn: () => !signInButton(),
    signInUrl: () => 'https://tv.apple.com/us/apple-tv#' + signInMark,
    search: q => '/us/search?term=' + encodeURIComponent(q),
    logo: mark,
    // Its cards of the top ten show a number and a genre as text, and the name only as a picture of it.
    titleOf: card => [...card.querySelectorAll('img[alt]')].map(i => i.alt.trim()).find(Boolean),
    // Its pictures can be asked for in any size. The size of its own cards is small on a TV.
    picture: url => url.replace(/\/(\d+)x(\d+)([^/]*)$/, (m, w, h, rest) => w >= 900 ? m : `/900x${Math.round(h * 900 / w)}${rest}`),
    clean: t => t.replace(/^(Watch|Play)\s+/i, ''),
    titleEnd: /^\u200e?Watch\s+|\s+-\s+(Show|Movie|Episode)?\s*-?\s*Apple TV$/gi,
    account: [],
    closePlayer() {
      const v = video();
      if (!v || !titlePage(location.pathname)) return false;
      const root = v.getRootNode(), near = [root, document];
      const close = near.flatMap(r => [...r.querySelectorAll('button[aria-label="Close" i], button[aria-label*="Close Player" i], button[aria-label^="Exit" i], button[aria-label="Back" i]')])
        .find(b => b.getBoundingClientRect().width > 0);
      if (!close) return false;
      if (document.fullscreenElement) document.exitFullscreen().catch(() => {});
      close.click();
      return true;
    },
  });
}
