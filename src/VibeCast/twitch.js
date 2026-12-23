// What the living-room screen shows for Twitch: who is live, by category, with a silent preview, and the chat beside a stream.
if (window === window.top && location.hostname === 'www.twitch.tv' && !window.__vibecastTv) {
  const cookie = name => document.cookie.split('; ').find(c => c.startsWith(name + '='))?.slice(name.length + 1);
  const count = n => n >= 1e6 ? (n / 1e6).toFixed(1) + 'M' : n >= 1e3 ? (n / 1e3).toFixed(1) + 'K' : String(n ?? 0);

  /** Asks Twitch the way its own page does, as the person who is signed in there. */
  async function ask(query, variables = {}) {
    const token = cookie('auth-token');
    const r = await fetch('https://gql.twitch.tv/gql', {
      method: 'POST', headers: { 'Client-ID': 'kimne78kx3ncx6brgo4mv6wki5h1ko', ...(token && { Authorization: 'OAuth ' + token }) }, body: JSON.stringify({ query, variables }),
    });
    const a = await r.json();
    if (!a.data) throw new Error(a.errors?.[0]?.message || `Twitch answered ${r.status}`);
    return a.data;
  }
  const stream = 'id title viewersCount previewImageURL(width: 1280, height: 720) game { name } broadcaster { login displayName }';
  const live = s => s?.broadcaster && ({
    id: s.broadcaster.login, title: s.title || s.broadcaster.displayName, about: [s.broadcaster.displayName, s.game?.name, `${count(s.viewersCount)} viewers`].filter(Boolean).join(' · '),
    image: s.previewImageURL, length: 'LIVE', live: true, url: '/' + s.broadcaster.login,
  });
  const category = g => g && ({ id: g.name, title: g.name, about: `${count(g.viewersCount)} viewers`, image: g.boxArtURL, tall: true, enter: 'category', arg: { name: g.name, title: g.name } });
  /** A list of streams or categories, with a way to get the next page of it. */
  async function page(query, pick, make, variables = {}) {
    const c = pick(await ask(query, variables)), edges = c?.edges || [], after = edges.at(-1)?.cursor;
    return { items: edges.map(e => make(e.node)).filter(Boolean), more: after && edges.length > 9 ? () => page(query, pick, make, { ...variables, after }) : null };
  }
  const streams = () => page(`query($after: Cursor) { streams(first: 30, after: $after) { edges { cursor node { ${stream} } } } }`, d => d.streams, live);
  const games = () => page('query($after: Cursor) { games(first: 30, after: $after) { edges { cursor node { name viewersCount boxArtURL(width: 600, height: 800) } } } }', d => d.games, category);
  const inGame = name => page(`query($name: String!, $after: Cursor) { game(name: $name) { streams(first: 30, after: $after) { edges { cursor node { ${stream} } } } } }`, d => d.game?.streams, live, { name });
  const asked = () => page(`query($after: Cursor) { currentUser { followedLiveUsers(first: 30, after: $after) { edges { cursor node { stream { ${stream} } } } } } }`, d => d.currentUser?.followedLiveUsers, u => live(u.stream));
  /** Twitch does not always answer that. Then the list at the side of its own page has the channels, those that are live first. */
  async function listed() {
    const cards = () => [...document.querySelectorAll('a[data-test-selector="followed-channel"]')], until = async f => { for (let i = 0; i < 60 && !f(); i++) await new Promise(r => setTimeout(r, 100)); };
    await until(() => cards().length);
    for (let i = 0; ; i++) {
      const logins = cards().map(a => a.getAttribute('href').split('/')[1]);
      if (!logins.length) return { items: [] };
      const items = ((await ask(`query($logins: [String!]!) { users(logins: $logins) { stream { ${stream} } } }`, { logins: logins.slice(0, 100) })).users || []).map(u => live(u?.stream)).filter(Boolean);
      // It only lists a few at first. While all of them are live there may be more.
      const more = items.length === logins.length && i < 5 && [...document.querySelectorAll('[data-a-target="side-nav-show-more-button"]')].find(b => cards()[0].compareDocumentPosition(b) & 4);
      if (!more) return { items };
      more.click();
      await new Promise(r => setTimeout(r, 400));
      if (cards().length <= logins.length) return { items };
    }
  }
  const following = () => asked().then(found => found.items.length ? found : listed(), listed);
  const clock = s => [Math.floor(s / 3600), Math.floor(s / 60) % 60, s % 60].map((n, i) => i ? String(n).padStart(2, '0') : n).join(':').replace(/^0:0?/, '');
  /** Channels by name. One that is not live leads to its videos. */
  async function channels(query) {
    const found = (await ask(`query($query: String!) { searchUsers(userQuery: $query, first: 30) { edges { node { login displayName profileImageURL(width: 300) followers { totalCount } stream { ${stream} } } } } }`, { query })).searchUsers?.edges || [];
    const all = found.map(e => e.node).filter(Boolean);
    return { items: [...all.map(u => live(u.stream)).filter(Boolean), ...all.filter(u => !u.stream).map(u => ({
      id: u.login, title: u.displayName, about: `Offline · ${count(u.followers?.totalCount)} followers`, image: u.profileImageURL, tall: true, enter: 'channel', arg: { id: u.login, title: u.displayName },
    }))] };
  }
  async function found(query) {
    const all = (await ask('query($query: String!) { searchCategories(query: $query, first: 30) { edges { node { name viewersCount boxArtURL(width: 600, height: 800) } } } }', { query })).searchCategories?.edges || [];
    return { items: all.map(e => e.node).filter(g => g?.viewersCount).sort((a, b) => b.viewersCount - a.viewersCount).map(category) };
  }
  const videos = login => page('query($login: String!, $after: Cursor) { user(login: $login) { videos(first: 30, after: $after, sort: TIME) { edges { cursor node { id title lengthSeconds publishedAt previewThumbnailURL(width: 640, height: 360) game { name } self { viewingHistory { position } } } } } } }', d => d.user?.videos, v => v && ({
    id: v.id, title: v.title, about: [v.game?.name, new Date(v.publishedAt).toLocaleDateString('en-US', { month: 'short', day: 'numeric' })].filter(Boolean).join(' · '), image: v.previewThumbnailURL, length: clock(v.lengthSeconds), ...vibecastProgress(v.self?.viewingHistory?.position, v.lengthSeconds), url: '/videos/' + v.id,
  }), { login });

  const login = () => location.pathname.split('/')[1];
  const words = target => document.querySelector(`[data-a-target="${target}"]`)?.innerText.trim() || '';
  const film = () => [...document.querySelectorAll('.video-player video')].find(v => v.readyState > 0) || null;

  /** Opens the player's own settings menu, finds something in it, and closes it again. */
  async function settings(use) {
    const wait = async f => { for (let i = 0; i < 40; i++) { const r = f(); if (r) return r; await new Promise(r => setTimeout(r, 50)); } };
    const menu = () => document.querySelector('[data-a-target="player-settings-menu"]'), button = document.querySelector('[data-a-target="player-settings-button"]');
    if (!button) return null;
    if (!menu()) button.click();
    try { return await wait(menu) && await use(wait, menu); } finally { if (menu()) button.click(); }
  }

  async function subtitles({ say, close }) {
    close();
    const done = await settings((_, menu) => {
      const item = [...menu().querySelectorAll('button, [role^=menuitem], label')].find(b => /closed captions/i.test(b.innerText));
      if (!item || item.disabled || /not available for this/i.test(menu().innerText)) return null; // The menu offers the choice either way.
      item.click();
      return true;
    });
    say(done ? 'Subtitles switched' : 'This stream has no subtitles');
  }
  const quality = ({ openPanel, close }) => settings(async (wait, menu) => {
    menu().querySelector('[data-a-target="player-settings-menu-item-quality"]')?.click();
    const all = () => [...document.querySelectorAll('[data-a-target="player-settings-submenu-quality-option"]')];
    if (!await wait(() => all().length)) return;
    openPanel('Picture quality', all().map((o, i) => ({
      title: o.innerText.replace(/\s+/g, ' ').trim(), on: o.querySelector('input')?.checked,
      run: () => { close(); settings(async (wait, menu) => { menu().querySelector('[data-a-target="player-settings-menu-item-quality"]')?.click(); await wait(() => all().length); all()[i]?.querySelector('input')?.click(); }); },
    })));
  });

  /** The chat of the page itself, drawn larger. It is only followed while the panel is open. */
  function chat({ el, openPanel }) {
    const source = document.querySelector('.chat-scrollable-area__message-container'), box = el('div');
    const draw = line => {
      const who = line.querySelector('.chat-author__display-name'), message = line.querySelector('[data-a-target="chat-line-message-body"]'), b = el('b', '', who?.textContent || '');
      if (!who || !message) return;
      b.style.color = who.style.color || '#c9b3ff';
      const e = el('div', 'line', b, ': ');
      const walk = document.createTreeWalker(message, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT);
      for (let n = walk.nextNode(); n; n = walk.nextNode()) {
        if (n.nodeType === 3) e.append(n.data);
        else if (n.tagName === 'IMG') { const i = el('img'); i.src = n.currentSrc || n.src; i.alt = n.alt; e.append(i); }
      }
      box.append(e);
      while (box.childElementCount > 40) box.firstChild.remove();
    };
    const each = n => { if (n.nodeType === 1) for (const l of n.matches('.chat-line__message') ? [n] : n.querySelectorAll('.chat-line__message')) draw(l); };
    if (source) each(source);
    const watch = new MutationObserver(all => { for (const m of all) m.addedNodes.forEach(each); });
    if (source) watch.observe(source, { childList: true });
    openPanel('Chat', source ? box : 'There is no chat here.', { chat: !!source, leave: () => watch.disconnect() });
  }

  async function about({ openPanel }) {
    openPanel('About', 'Loading…');
    const title = words('stream-title');
    try {
      const u = (await ask('query($login: String!) { user(login: $login) { displayName description followers { totalCount } stream { title viewersCount createdAt game { name } } } }', { login: login() })).user;
      const s = u?.stream, since = s && Math.round((Date.now() - new Date(s.createdAt)) / 60000);
      openPanel(u?.displayName || 'About', [s?.title || title, s && [s.game?.name, `${count(s.viewersCount)} viewers`, `live for ${Math.floor(since / 60)} h ${since % 60} min`].filter(Boolean).join(' · '),
        u?.description, u && `${count(u.followers?.totalCount)} followers`].filter(Boolean).join('\n\n'));
    } catch (e) { console.warn('VibeCast', e); openPanel('About', title || 'Couldn\'t load this.'); }
  }

  /** Twitch has no address for this, so it is chosen in the menu of its own page. */
  async function logOut() {
    const last = () => document.querySelector('[data-a-target="logout-dropdown-button"]');
    if (!last()) document.querySelector('[data-a-target="user-menu-toggle"]')?.click();
    for (let i = 0; i < 60 && !last(); i++) await new Promise(r => setTimeout(r, 50));
    last()?.click();
  }

  vibecastScreen({
    name: 'Twitch', accent: '#9146FF', sameDocument: true,
    isHome: path => path === '/',
    renews: true,
    stays: true,
    isFilm: path => /^\/(videos\/\d+|[^/]+)(\/home)?\/?$/.test(path) && !/^\/(directory|search|settings|subscriptions|drops|wallet|inventory|login|signup|logout|following|friends|messages|prime|turbo|store|jobs|downloads|privacy|products|bits|p|u|popout|moderator)(\/|$)/i.test(path),
    blocked: () => !!document.querySelector('[data-a-target*="content-classification-gate"], [data-a-target*="mature-accept"]'), // It asks first whether to show this.
    menu: [['following', 'Following', 'M12 20C5 15 3 12 3 8.500A4.500 4.500 0 0 1 12 7a4.500 4.500 0 0 1 9 1.500C21 12 19 15 12 20z', true], ['categories', 'Categories', 'M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z']],
    logo: () => document.querySelector('[data-a-target="home-link"] svg'),
    signedIn: () => !!cookie('auth-token'),
    account: {
      async who() { const u = (await ask('{ currentUser { displayName profileImageURL(width: 150) } }')).currentUser; return { name: u?.displayName, picture: u?.profileImageURL }; },
      menu: [
        ['subscriptions', 'Subscriptions', 'M12 4l2.5 5.2l5.5.8l-4 4l1 5.7l-5-2.7l-5 2.7l1-5.7l-4-4l5.5-.8z', '/subscriptions'],
        ['settings', 'Settings', 'M4 7h9M18 7h2M15.5 4.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6M4 17h2M11 17h9M8.5 14.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6', '/settings/profile'],
        ['logout', 'Log out', 'M14 4H5v16h9M10 12h11M17 8l4 4l-4 4', logOut],
      ],
    },
    signInUrl: 'https://www.twitch.tv/login',
    rows(screen, arg, { add, addRows }) {
      if (screen === 'home') {
        if (cookie('auth-token')) add('Following', following);
        add('Live now', streams);
        const top = games();
        top.catch(() => {});
        add('Categories', () => top);
        for (let i = 0; i < 8; i++) add(`Popular ${i + 1}`, async () => { const g = (await top).items[i]; return g ? { name: g.title, ...await inGame(g.id) } : { items: [] }; });
      }
      if (screen === 'search') { add('Channels', () => channels(arg.query)); add('Categories', () => found(arg.query)); }
      if (screen === 'channel') add('Videos', () => videos(arg.id));
      if (screen === 'following') addRows(following(), 'Following', 'More', 'And more');
      if (screen === 'categories') addRows(games(), 'Categories', 'More categories', 'And more');
      if (screen === 'category') addRows(inGame(arg.name), 'Most watched', 'More streams', 'And more');
    },
    preview: v => v.live && `https://player.twitch.tv/?channel=${encodeURIComponent(v.id)}&parent=www.twitch.tv&muted=true&autoplay=true&controls=false`,
    previewState(e) {
      if (e.origin !== 'https://player.twitch.tv' || e.data?.namespace !== 'twitch-embed') return;
      return e.data.eventName === 'playing' ? 'playing' : /^(offline|ended)$/.test(e.data.eventName) ? 'stopped' : undefined;
    },
    /** Lets Twitch change the page itself, so the preview keeps running until the stream does. */
    go(url) {
      history.pushState({}, '', url);
      dispatchEvent(new PopStateEvent('popstate', { state: {} }));
    },
    film,
    live: () => !/^\/videos\//.test(location.pathname), // Only past broadcasts can be skipped through.
    about: () => ({ title: words('stream-title') || document.title, by: [document.querySelector('h1.tw-title')?.innerText || login(), words('stream-game-link'), words('animated-channel-viewers-count') && words('animated-channel-viewers-count') + ' viewers'].filter(Boolean).join(' · ') }),
    buttons: tools => [['subtitles', 'Subtitles', () => subtitles(tools)], ['chat', 'Chat', () => chat(tools)], ['settings', 'Quality', () => quality(tools)], ['about', 'About', () => about(tools)]],
  });
}
