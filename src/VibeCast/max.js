// What the living-room screen shows for HBO Max: the rows of its own home page for this profile. Each title opens on HBO Max's own page of it.
if (window === window.top && /^play\.(hbo)?max\.com$/.test(location.hostname) && !window.__vibecastTv) {
  vibecastShelfScreen({
    name: 'HBO Max', accent: '#5B2BE0',
    home: path => /^\/(home)?\/?$/.test(path),
    titles: /^\/(show|movie|mini-series|standalone|special|feature|video\/watch\/[\w-]+)\/[\w-]+\/?$/i,
    film: path => /^\/video\/watch\//.test(path),
    signInUrl: 'https://play.hbomax.com/',
    search: q => '/search?q=' + encodeURIComponent(q),
    logo: () => document.querySelector('a[href="/"] svg, a[aria-label*="Max" i] svg, [data-testid*="logo" i] svg'),
    clean: t => t.replace(/^(Watch|Play|Go to)\s+/i, ''),
    account: [
      ['profiles', 'Change profile', 'M12 4a4 4 0 1 0 0 8a4 4 0 0 0 0-8M4 21c0-4 4-6 8-6s8 2 8 6', '/profile/select'],
      ['mystuff', 'My Stuff', 'M6 4h12v16l-6-4.5L6 20z', '/my-stuff'],
      ['settings', 'Settings', 'M4 7h9M18 7h2M15.5 4.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6M4 17h2M11 17h9M8.5 14.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6', '/settings'],
    ],
  });
}
