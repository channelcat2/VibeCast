// What the living-room screen shows for Crunchyroll: its catalogue as rows, with a description of the highlighted series, and its seasons.
if (window === window.top && location.hostname === 'www.crunchyroll.com' && !window.__vibecastTv) {
  // The page signs itself in to its own catalogue. This listens for that answer, and repeats the same request when it has run out.
  let pass = null, again = null, arrived;
  const first = new Promise(r => arrived = r);
  const isToken = url => new URL(url, location.href).pathname === '/auth/v1/token';
  const realFetch = window.fetch;
  // The site does not end its stream when the page of a film goes away, and then counts it as watched for minutes. A few films later it says
  // "Stream Limit Reached". This ends it, with the request that the site has for that.
  let stream = null;
  addEventListener('pagehide', () => {
    if (!stream || !pass) return;
    realFetch(`/playback/v1/token/${stream.film}/${stream.token}`, { method: 'DELETE', keepalive: true, headers: { authorization: 'Bearer ' + pass.token } }).catch(() => {});
    stream = null;
  });
  function keepPass(t) {
    if (!t?.access_token) return;
    const before = pass?.profile;
    pass = { token: t.access_token, account: t.account_id, profile: t.profile_id, until: Date.now() + (t.expires_in - 30) * 1000 };
    arrived();
    // Another profile has other rows. The site first needs a moment to note the change.
    if (before && pass.profile && before !== pass.profile) setTimeout(() => location.replace('/discover'), 1000);
  }
  window.fetch = function (what, options) {
    const answer = realFetch.apply(this, arguments);
    try {
      if (isToken(what?.url || what)) {
        const copy = what instanceof Request ? null : [what, options];
        answer.then(r => r.clone().json()).then(t => { if (copy) again = copy; keepPass(t); }).catch(() => {});
      }
      const film = new URL(what?.url || what, location.href).pathname.match(/^\/playback\/v\d+\/(\w+)\/web\/\w+\/play$/)?.[1];
      if (film) answer.then(r => r.ok ? r.clone().json() : null).then(t => { if (t?.token) stream = { film, token: t.token }; }).catch(() => {});
    } catch { /* Not an address. The page finds out by itself. */ }
    return answer;
  };
  const { open: realOpen, send: realSend, setRequestHeader: realHeader } = XMLHttpRequest.prototype, asked = new WeakMap();
  XMLHttpRequest.prototype.open = function (method, url) {
    try { if (isToken(url)) asked.set(this, { method, url: String(url), headers: {} }); } catch { /* As above. */ }
    return realOpen.apply(this, arguments);
  };
  XMLHttpRequest.prototype.setRequestHeader = function (k, v) {
    const a = asked.get(this);
    if (a) a.headers[k] = v;
    return realHeader.apply(this, arguments);
  };
  XMLHttpRequest.prototype.send = function (data) {
    const a = asked.get(this);
    if (a) this.addEventListener('load', () => {
      try { keepPass(this.responseType === 'json' ? this.response : JSON.parse(this.responseText)); again = [a.url, { method: a.method, headers: a.headers, body: data }]; } catch { /* Refused. */ }
    });
    return realSend.apply(this, arguments);
  };

  async function ready() {
    if (!pass) await Promise.race([first, new Promise((_, no) => setTimeout(no, 12000, new Error('Crunchyroll did not start')))]);
    if (Date.now() > pass.until && again) keepPass(await (await realFetch(...again)).json());
    return { authorization: 'Bearer ' + pass.token };
  }
  async function ask(path, query = {}) {
    const headers = await ready();
    const r = await realFetch(`/content/v2/${path.replace('{account}', pass.account)}?${new URLSearchParams({ locale: navigator.language || 'en-US', ...query })}`, { headers });
    if (!r.ok) throw new Error(`Crunchyroll answered ${r.status}`);
    return r.json();
  }
  /** The profile in use, with its picture. An account can have several. */
  async function who() {
    const headers = await ready(), get = async path => { const r = await window.fetch('/accounts/v1/me/' + path, { headers }); return r.ok ? r.json() : null; };
    const all = (await get('multiprofile'))?.profiles || [];
    const p = all.find(p => p.is_selected) || all.find(p => p.profile_id === pass.profile) || await get('profile');
    const card = p => ({ id: p?.profile_id, name: p?.profile_name || p?.username, picture: p?.avatar && 'https://static.crunchyroll.com/assets/avatar/170x170/' + encodeURIComponent(p.avatar) });
    return { ...card(p), all: all.map(o => ({ ...card(o), on: o === p })) };
  }
  /** Changes the profile through the site's own question "Who's going on an adventure?", which has no address of its own. */
  async function change({ id, name }) {
    const until = async (what, ms) => { for (const end = Date.now() + ms; Date.now() < end; await new Promise(r => setTimeout(r, 100))) { const found = what(); if (found) return found; } throw new Error('Crunchyroll did not change the profile'); };
    const button = () => [...document.querySelectorAll('[data-t="profile-button"]')].find(b => b.querySelector('[data-t="profile-name"]')?.textContent.trim() === name);
    if (!button()) (await until(() => document.querySelector('[data-t="switch-profile-link"]'), 5000)).click();
    (await until(button, 5000)).click();
    await until(() => pass?.profile === id, 8000);
  }

  const picture = (o, width, ...kinds) => { for (const k of kinds) { const all = o.images?.[k]?.[0]; if (all) return (all.find(i => i.width >= width) || all.at(-1)).source; } };
  function series(o) {
    const m = o.series_metadata || o.movie_listing_metadata || {}, stars = o.rating?.average;
    const title = o.title, words = o.description || m.extended_description || '';
    return {
      id: o.id, title, words, image: picture(o, 600, 'poster_wide', 'thumbnail'), wide: picture(o, 1600, 'poster_wide', 'thumbnail'),
      about: [stars && `★ ${stars}`, m.series_launch_year, m.season_count && `${m.season_count} ${m.season_count === 1 ? 'season' : 'seasons'}`, m.maturity_ratings?.[0], m.tenant_categories?.slice(0, 2).join(', ')].filter(Boolean).join(' · '),
      ...(o.type === 'series' ? { enter: 'series', arg: { id: o.id, title, words } } : { url: '/watch/' + o.id }),
    };
  }
  function episode(o, named = true, more = {}) {
    const m = o.episode_metadata || o, n = m.episode || m.episode_number, minutes = Math.round(m.duration_ms / 60000);
    const about = [named && m.series_title, named && m.season_number && n ? `S${m.season_number} E${n}` : n && `Episode ${n}`].filter(Boolean).join(' · ');
    return { id: o.id, title: o.title, words: o.description || '', about, image: picture(o, 600, 'thumbnail'), wide: picture(o, 1600, 'thumbnail'), length: minutes ? `${minutes} min` : '', url: '/watch/' + o.id, ...more };
  }
  const any = (o, more) => !o ? null : o.type === 'episode' || o.episode_metadata ? episode(o, true, more) : o.type === 'series' || o.type === 'movie_listing' ? { ...series(o), ...more } : null;

  async function list(query, start = 0) {
    const n = 30, a = await ask('discover/browse', { n, start, ...query });
    // Every dub is an episode of its own. One of them is enough here.
    const known = new Set(), once = o => { const m = o.episode_metadata, k = m ? `${m.series_id} ${m.season_number} ${m.episode}` : o.id; return !known.has(k) && known.add(k); };
    return { items: (a.data || []).filter(once).map(o => any(o)), more: a.data?.length === n ? () => list(query, start + n) : null };
  }
  /** Lists that hold where the person stopped, beside the episode itself. */
  const mine = async (path, query) => ({
    items: ((await ask(path, query)).data || []).map(d => {
      const seen = d.panel?.episode_metadata?.duration_ms ? d.playhead * 100000 / d.panel.episode_metadata.duration_ms : 0;
      return any(d.panel, seen > 2 && !d.fully_watched ? { seen: Math.min(100, seen) } : {});
    }),
  });
  const going = () => mine('discover/{account}/history', { n: 20 }), watchlist = () => mine('discover/{account}/watchlist', { n: 100, order: 'desc' });

  const genres = [['Action', 'action'], ['Fantasy', 'fantasy'], ['Comedy', 'comedy'], ['Romance', 'romance'], ['Adventure', 'adventure'], ['Drama', 'drama'], ['Sci-fi', 'sci-fi'], ['Slice of life', 'slice of life'], ['Sports', 'sports'], ['Supernatural', 'supernatural'], ['Thriller', 'thriller']];
  const film = () => [...document.querySelectorAll('video')].find(v => v.readyState > 0) || null;
  const watched = () => location.pathname.match(/\/watch\/(\w+)/)?.[1];
  let known = null; // The episode on screen.
  async function now() {
    if (known?.id !== watched()) known = (await ask('cms/objects/' + watched())).data?.[0] || null;
    return known;
  }
  if (watched()) now().catch(() => {}); // Ready before the buttons are asked for.

  // The first licence request after the browser starts takes Windows seconds, which is most of the wait for a film. So Windows gets ready
  // while the person is still choosing, with a request that is never sent anywhere. Its name is the one that Crunchyroll's player asks for first.
  let warm = null; // Kept, because Windows stops the part that does this when nobody needs it.
  async function warmUp() {
    if (warm || !navigator.requestMediaKeySystemAccess) return;
    warm = {};
    try {
      const key = btoa(String.fromCharCode(...crypto.getRandomValues(new Uint8Array(16))));
      const words = `<WRMHEADER xmlns="http://schemas.microsoft.com/DRM/2007/03/PlayReadyHeader" version="4.0.0.0"><DATA><PROTECTINFO><KEYLEN>16</KEYLEN><ALGID>AESCTR</ALGID></PROTECTINFO><KID>${key}</KID></DATA></WRMHEADER>`;
      // A "pssh" box for PlayReady, holding one record with those words in UTF-16.
      const size = words.length * 2, box = new DataView(new ArrayBuffer(42 + size));
      box.setUint32(0, 42 + size);
      box.setUint32(4, 0x70737368);
      [0x9a04f079, 0x98404286, 0xab92e65b, 0xe0885f95].forEach((n, i) => box.setUint32(12 + i * 4, n));
      box.setUint32(28, 10 + size);
      box.setUint32(32, 10 + size, true);
      box.setUint16(36, 1, true);
      box.setUint16(38, 1, true);
      box.setUint16(40, size, true);
      [...words].forEach((c, i) => box.setUint16(42 + i * 2, c.charCodeAt(0), true));
      const access = await navigator.requestMediaKeySystemAccess('com.microsoft.playready', [{ initDataTypes: ['cenc'], audioCapabilities: [{ contentType: 'audio/mp4; codecs="mp4a.40.2"' }], videoCapabilities: [{ contentType: 'video/mp4; codecs="avc1.640028"' }] }]);
      warm.keys = await access.createMediaKeys();
      warm.session = warm.keys.createSession();
      await warm.session.generateRequest('cenc', box.buffer);
      warm.ready = true;
    } catch (e) { console.warn('VibeCast', e); } // Then a film starts as slowly as before.
  }

  async function about({ openPanel }) {
    openPanel('About', 'Loading…');
    try {
      const o = await now(), e = o && episode(o);
      openPanel(o?.title || 'About', e ? [e.about, o.description, o.episode_metadata?.maturity_ratings?.length && 'Rated ' + o.episode_metadata.maturity_ratings.join(', ')].filter(Boolean).join('\n\n') : 'Nothing is known about this one.');
    } catch (e) { console.warn('VibeCast', e); openPanel('About', 'This did not load.'); }
  }
  async function episodes({ openPanel }) {
    openPanel('Episodes', 'Loading…');
    try {
      const m = (await now())?.episode_metadata, all = m ? (await ask(`cms/seasons/${m.season_id}/episodes`)).data : [];
      openPanel(m?.season_title || 'Episodes', all.map(o => ({ title: o.title, about: `Episode ${o.episode || o.episode_number}`, on: o.id === watched(), run: () => { location.href = '/watch/' + o.id; } })));
    } catch (e) { console.warn('VibeCast', e); openPanel('Episodes', 'This did not load.'); }
  }

  vibecastScreen({
    name: 'Crunchyroll', accent: '#FF5E00', described: true,
    isHome: path => /^\/([a-z]{2}(-[a-z0-9]+)?\/)?(discover\/?)?$/i.test(path),
    menu: [['watchlist', 'Watchlist', 'M6 4h12v16l-6-4.5L6 20z', true], ['simulcast', 'This season', 'M4 5v5h5M4.5 10a8 8 0 1 1-.4 4M12 8v5l3 2'], ['genres', 'Genres', 'M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z']],
    logo: () => document.querySelector('.erc-logo svg'),
    signedIn: () => !!pass?.account,
    // Crunchyroll's own pages do these things, so its PIN questions and confirmations still apply.
    account: { who, change, menu: [
      ['history', 'Watch history', 'M4 5v5h5M4.500 10a8 8 0 1 1-.4 4M12 8v5l3 2', '/history'],
      ['settings', 'Settings', 'M4 7h9M18 7h2M15.500 4.700a2.300 2.300 0 1 0 0 4.600a2.300 2.300 0 0 0 0-4.600M4 17h2M11 17h9M8.500 14.700a2.300 2.300 0 1 0 0 4.600a2.300 2.300 0 0 0 0-4.600', '/account/preferences'],
      ['membership', 'Membership', 'M3 6h18v12H3zM3 10h18M7 14.500h4', '/account/membership'],
      ['logout', 'Log out', 'M14 4H5v16h9M10 12h11M17 8l4 4l-4 4', 'https://sso.crunchyroll.com/logout'],
    ] },
    signInUrl: 'https://www.crunchyroll.com/login',
    mustSignIn: () => !!pass && !pass.account, // Nothing plays without an account.
    rows(screen, arg, { add, addRows }) {
      const popular = more => list({ type: 'series', sort_by: 'popularity', ...more });
      warmUp();
      if (screen === 'home') {
        add('Continue watching', async () => { await ask('discover/categories'); return pass.account ? going() : { items: [] }; });
        add('Suggested for you', async () => { await ready(); return pass.account ? { items: ((await ask('discover/{account}/recommendations', { n: 50 })).data || []).map(o => any(o)) } : { items: [] }; });
        add('My watchlist', async () => { await ready(); return pass.account ? watchlist() : { items: [] }; });
        add('New episodes', () => list({ type: 'episode', sort_by: 'newly_added' }));
        add('Popular', () => popular());
        add('This season', () => popular({ is_simulcast: true }));
        add('New on Crunchyroll', () => list({ type: 'series', sort_by: 'newly_added' }));
        // The collections that Crunchyroll puts on its own home page for this profile.
        const feed = ready().then(() => ask(pass.account ? 'discover/{account}/home_feed' : 'discover/home_feed', { n: 50 })).then(a => (a.data || []).filter(d => d.resource_type === 'curated_collection' && d.ids?.length));
        feed.catch(() => {});
        for (let i = 0; i < 10; i++) add(`#${i + 1}`, async () => { const c = (await feed)[i]; return c ? { name: c.title, items: ((await ask('cms/objects/' + c.ids.join(','))).data || []).map(o => any(o)) } : { items: [] }; });
        for (const [name, id] of genres.slice(0, 6)) add(name, () => popular({ categories: id }));
      }
      if (screen === 'watchlist') addRows(watchlist(), 'My watchlist', 'More', 'And more');
      if (screen === 'simulcast') addRows(popular({ is_simulcast: true }), 'This season', 'More', 'And more');
      if (screen === 'genres') for (const [name, id] of genres) add(name, () => popular({ categories: id }));
      if (screen === 'series') {
        // The seasons are only known after asking, so each row waits for the same answer.
        const seasons = ask(`cms/series/${arg.id}/seasons`).then(a => a.data || []);
        seasons.catch(() => {});
        for (let i = 0; i < 40; i++) add(`Season ${i + 1}`, async () => {
          const s = (await seasons)[i];
          return s ? { name: s.title, items: ((await ask(`cms/seasons/${s.id}/episodes`)).data || []).map(o => episode(o, false)) } : { items: [] };
        });
      }
      if (screen === 'search') {
        const found = ask('discover/search', { q: arg.query, n: 30, type: 'series,movie_listing,episode' });
        found.catch(() => {});
        for (const [name, type] of [['Series', 'series'], ['Films', 'movie_listing'], ['Episodes', 'episode']]) add(name, async () => ({ items: ((await found).data?.find(d => d.type === type)?.items || []).map(o => any(o)) }));
      }
    },
    go: url => location.assign(url),
    film,
    /** The page asks for a sign-in or a subscription instead of playing, or says why it can't, such as too many streams at once. */
    isFilm: path => /\/watch\//.test(path),
    restart() { const v = film(); if (v) v.currentTime = 0; },
    blocked: () => /\/(login|register|premium)/.test(location.pathname) || !!document.querySelector('[data-testid="error-overlay"]') || (document.readyState === 'complete' && !document.querySelector('video') && !!document.querySelector('[data-t="upsell-btn"], [data-t="player-upsell"], [class*="upsell-overlay"]')),
    about: () => { const e = known?.id === watched() && episode(known); now().catch(() => {}); return { title: e ? e.title : document.title.replace(/ - Watch on Crunchyroll$/, ''), by: e ? e.about : '' }; },
    buttons: tools => [['episodes', 'Episodes', () => episodes(tools)], ['about', 'Description', () => about(tools)]],
  });
}
