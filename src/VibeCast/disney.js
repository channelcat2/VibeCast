// What the living-room screen shows for Disney+: the rows of its own home page for this profile. Each title opens on Disney+'s own page of it.
if (window === window.top && location.hostname === 'www.disneyplus.com' && !window.__vibecastTv) {
  // The clock of its video begins anew with every jump. That of the film is with the player, which says it a few times a second.
  const own = () => document.querySelector('disney-web-player')?.mediaPlayer, info = () => own()?.timeline?.info;
  let said, heard = 0;
  const at = () => {
    const ms = info()?.playheadPositionMs, v = [...document.querySelectorAll('disney-web-player video')].find(v => v.getBoundingClientRect().width > 0);
    if (!Number.isFinite(ms)) return undefined;
    if (ms !== said) [said, heard] = [ms, performance.now()];
    return (ms + (v && !v.paused && !v.seeking && v.readyState > 2 ? Math.min(300, performance.now() - heard) : 0)) / 1000;
  };
  vibecastShelfScreen({
    reach: { at, length: () => { const i = info(); return i?.hasEnd && i.programDurationMs > 0 ? i.programDurationMs / 1000 : NaN; }, to: s => own()?.seek?.(Math.round(s * 1000)) },
    name: 'Disney+', accent: '#1A73E8',
    home: path => /^\/([a-z]{2}(-[a-z]{2})?\/)?home\/?$/i.test(path),
    titles: /\/(browse\/entity-[\w-]+|(movies|series)\/[^/]+\/[\w-]+|video\/[\w-]+|play\/[\w-]+)\/?$/i,
    film: path => /\/(video|play)\/[\w-]+/i.test(path),
    signInUrl: 'https://www.disneyplus.com/login',
    search: q => '/search?q=' + encodeURIComponent(q),
    logo: () => document.querySelector('a[href*="/home"] svg, [data-testid*="logo" i] svg, svg[aria-label*="Disney" i]'),
    clean: t => t.replace(/^(Select|Watch|Play)\s+/i, ''),
    account: [
      ['profiles', 'Change profile', 'M12 4a4 4 0 1 0 0 8a4 4 0 0 0 0-8M4 21c0-4 4-6 8-6s8 2 8 6', '/select-profile'],
      ['watchlist', 'Watchlist', 'M6 4h12v16l-6-4.5L6 20z', '/watchlist'],
      ['settings', 'Account', 'M4 7h9M18 7h2M15.5 4.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6M4 17h2M11 17h9M8.5 14.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6', '/account'],
    ],
  });
}
