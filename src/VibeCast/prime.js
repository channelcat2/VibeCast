// What the living-room screen shows for Prime Video: the rows of its own home page. Each title opens on Prime Video's own page of it, where
// the film plays in a player laid over that page.
if (window === window.top && location.hostname === 'www.primevideo.com' && !window.__vibecastTv) {
  // The player is always in the page, out of sight until a film plays in it. A trailer at the top of a title's page has a player of its own.
  const player = () => document.querySelector('#dv-web-player');
  const playing = () => { const p = player(); return !!p && p.getBoundingClientRect().width > innerWidth * 0.5 && !!p.querySelector('video'); };
  vibecastShelfScreen({
    advert: () => [...document.querySelectorAll('#dv-web-player :is(.atvwebplayersdk-ad-timer, .atvwebplayersdk-ad-timer-remaining-time, .atvwebplayersdk-adtimeindicator-text)')].some(e => e.checkVisibility({ opacityProperty: true })),
    name: 'Prime Video', accent: '#1A98FF',
    home: path => /^\/((region\/\w+|-\/\w+)\/)?(storefront(\/home)?)?\/?$/i.test(path),
    titles: /\/detail\/\w+/i,
    // The player opens over the page of the title, at the same address.
    film: path => /\/detail\//.test(path) && playing(),
    signedIn: () => !document.querySelector('a[href*="auth-redirect?signin"]'),
    signInUrl: () => document.querySelector('a[href*="auth-redirect?signin"]')?.href || 'https://www.primevideo.com/auth-redirect?signin=1',
    search: q => '/search?phrase=' + encodeURIComponent(q),
    logo: () => document.querySelector('nav a[href$="/storefront"] img, nav a[href$="/storefront"] svg'),
    // Its pictures come in the size of its own cards. A larger one of the same picture is sharp on a TV.
    picture: url => url.replace(/_SX\d+_/, '_SX1280_'),
    clean: t => t.replace(/^Watch\s+(.*?)\s+on\s+.*$/i, '$1'),
    titleEnd: /^(Watch|Prime Video:)\s*|\s*\|\s*Prime Video$/gi,
    account: [
      ['watchlist', 'Watchlist', 'M6 4h12v16l-6-4.5L6 20z', '/mystuff/watchlist'],
      ['settings', 'Account and settings', 'M4 7h9M18 7h2M15.5 4.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6M4 17h2M11 17h9M8.5 14.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6', '/settings'],
    ],
    closePlayer() {
      if (!playing()) return false;
      const close = player().querySelector('[class*="atvwebplayersdk-close"] button, button[class*="atvwebplayersdk-close"], button[aria-label="Close" i], button[aria-label*="Close Player" i]');
      if (!close) return false;
      if (document.fullscreenElement) document.exitFullscreen().catch(() => {});
      close.click();
      return true;
    },
  });
}
