// What the living-room screen shows for Hulu: the rows of its own home page for this profile. Each title opens on Hulu's own page of it.
if (window === window.top && location.hostname === 'www.hulu.com' && !window.__vibecastTv) {
  vibecastShelfScreen({
    // They are a part of the film's own stream.
    advert: () => [...document.querySelectorAll('.AdUnitView__adBar, .AdUnitView__adBarContainer, .Timeline__playhead--ad')].some(e => e.checkVisibility({ opacityProperty: true })),
    name: 'Hulu', accent: '#1CE783',
    home: path => /^\/(hub\/home)?\/?$/.test(path),
    titles: /^\/(series|movie|watch)\/[\w-]+\/?$/i,
    film: path => /^\/watch\//.test(path),
    signInUrl: 'https://www.hulu.com/login',
    search: q => '/search?q=' + encodeURIComponent(q),
    logo: () => document.querySelector('a[href="/hub/home"] svg, a[aria-label*="Hulu" i] svg, [class*="Logo"] svg'),
    clean: t => t.replace(/^(Watch|Play|Go to)\s+/i, '').replace(/\s*-\s*(series|movie|details).*$/i, ''),
    account: [
      ['profiles', 'Change profile', 'M12 4a4 4 0 1 0 0 8a4 4 0 0 0 0-8M4 21c0-4 4-6 8-6s8 2 8 6', '/profiles'],
      ['mystuff', 'My Stuff', 'M6 4h12v16l-6-4.5L6 20z', '/hub/my-stuff'],
      ['settings', 'Account', 'M4 7h9M18 7h2M15.5 4.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6M4 17h2M11 17h9M8.5 14.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6', 'https://secure.hulu.com/account'],
      ['logout', 'Log out', 'M14 4H5v16h9M10 12h11M17 8l4 4l-4 4', '/logout'],
    ],
  });
}
