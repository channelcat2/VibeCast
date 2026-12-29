// The screen for YouTube, laid over the website: rows of large pictures, a preview of the highlighted one,
// and a zoom to full screen when it is opened. The website underneath still plays every film, so quality, adverts and history are its own.
(() => {
  /** Tells for each picture of a film where in the film it is, and when it is on the screen, in seconds on a clock that all pages share. */
  const pictures = (film, tell) => {
    const next = (_, about) => { if (tell(about.mediaTime - (performance.timeOrigin + about.expectedDisplayTime) / 1000) !== false) film.requestVideoFrameCallback(next); };
    film.requestVideoFrameCallback(next);
  };
  if (location.hostname === 'www.youtube-nocookie.com' && location.pathname.startsWith('/embed/') && window !== window.top) {
    // Inside the preview: says exactly where it is, so that the film can take over on the same picture.
    const site = 'https://www.youtube.com', known = new WeakSet();
    addEventListener('playing', e => {
      if (e.target.tagName !== 'VIDEO' || known.has(e.target)) return;
      known.add(e.target);
      let n = 0;
      pictures(e.target, ahead => { if (n++ % 4 === 0) window.top.postMessage({ vibecastAhead: ahead, high: e.target.videoHeight }, site); });
    }, true);
    // Nothing but its picture while the film opens, as the film itself begins without titles.
    const plain = new CSSStyleSheet();
    plain.replaceSync('.html5-video-player > :not(.html5-video-container) { opacity: 0 !important; transition: opacity .2s !important }');
    addEventListener('message', e => { if (e.origin === site && 'vibecastPlain' in (e.data ?? {})) document.adoptedStyleSheets = e.data.vibecastPlain ? [...document.adoptedStyleSheets, plain] : document.adoptedStyleSheets.filter(s => s !== plain); });
  }
  if (window !== window.top || location.hostname !== 'www.youtube.com' || window.__vibecastTv) return;
  vibecastWatcher?.detour(path => /^\/(watch|shorts)\b/.test(path), '/');
  /** Into web.log, without anything about what is watched. */
  const trouble = what => send('trouble', { what }), note = what => send('note', { what });
  const send = (vibecast, more) => window.chrome?.webview?.postMessage({ vibecast, ...more });

  // Rows under the recommendations: the heading, what is searched for, and YouTube's code for "uploaded this month".
  const month = 'EgQIBBAB';
  const topics = [
    ['Music', 'official music video'], ['New trailers', 'official trailer', month], ['Gaming', 'gaming', month], ['Nature in 4K', 'nature 4k hdr'],
    ['Science', 'science documentary'], ['Comedy', 'stand up comedy'], ['Technology', 'technology review', month], ['Cooking', 'cooking recipe'],
  ];

  // Sizes in page pixels. The app scales every page to 900 high.
  const big = 560, small = 352, gap = 22, left = 132, head = 50;
  const high = w => w * 9 / 16, step = small + gap, extra = big - small;
  const rowHeight = open => head + high(open ? big : small) + 92;

  const el = (tag, cls, ...inside) => {
    const e = document.createElement(tag);
    if (cls) e.className = cls;
    e.append(...inside);
    return e;
  };
  // Only real changes, so the browser has nothing to do for the rest.
  const set = (e, what, value) => { if (e.style[what] !== value) e.style[what] = value; };

  // ---- What YouTube offers ----

  const text = t => t?.simpleText ?? t?.content ?? t?.runs?.map(r => r.text).join('') ?? '';
  function find(o, key) {
    if (!o || typeof o !== 'object') return;
    if (o[key] !== undefined) return o[key];
    for (const k in o) { const r = find(o[k], key); if (r !== undefined) return r; }
  }

  function fromLockup(v) {
    const m = v.metadata?.lockupMetadataViewModel;
    if (v.contentType === 'LOCKUP_CONTENT_TYPE_PLAYLIST' && m) return fromMix(v, m);
    if (v.contentType !== 'LOCKUP_CONTENT_TYPE_VIDEO' || !m) return;
    const lines = (m.metadata?.contentMetadataViewModel?.metadataRows || []).map(r => (r.metadataParts || []).map(p => text(p.text)).filter(Boolean)).filter(r => r.length);
    const length = find(v.contentImage, 'thumbnailBadgeViewModel')?.text || '';
    return {
      id: v.contentId, title: text(m.title), about: lines.flat().join(' · '), image: v.contentImage?.thumbnailViewModel?.image?.sources?.at(-1)?.url,
      length, live: !!length && !/\d/.test(length), seen: find(v.contentImage, 'startPercent') || 0,
    };
  }
  /** A mix or playlist that YouTube recommends: it opens at its first video and plays on from there, as on the site. */
  function fromMix(v, m) {
    const w = find(v.rendererContext?.commandContext, 'watchEndpoint') || find(v.itemPlayback, 'watchEndpoint');
    if (!w?.videoId || !w.playlistId) return;
    const lines = (m.metadata?.contentMetadataViewModel?.metadataRows || []).map(r => (r.metadataParts || []).map(p => text(p.text)).filter(Boolean)).filter(r => r.length);
    return {
      id: w.videoId, list: w.playlistId, title: text(m.title), about: lines.flat().join(' · '), image: find(v.contentImage, 'thumbnailViewModel')?.image?.sources?.at(-1)?.url,
      length: find(v.contentImage, 'thumbnailBadgeViewModel')?.text || 'Mix', live: false, seen: 0,
    };
  }
  /** What tells two entries apart: a mix starts at a video that may also be recommended alone. */
  const keyOf = v => v.list || v.id;
  function fromRenderer(v) {
    if (!v.videoId || v.upcomingEventData) return;
    const live = JSON.stringify(v.badges || '').includes('LIVE_NOW');
    return {
      id: v.videoId, title: text(v.title), about: [v.longBylineText || v.shortBylineText, v.shortViewCountText || v.viewCountText || v.videoInfo, v.publishedTimeText].map(text).filter(Boolean).join(' · '),
      image: v.thumbnail?.thumbnails?.at(-1)?.url, length: live ? 'LIVE' : text(v.lengthText), live, seen: find(v.thumbnailOverlays, 'percentDurationWatched') || 0,
    };
  }
  /** What asks for the next part of a long list. Newer lists keep it one step further in. */
  function tokenOf(v) {
    const c = find(v, 'continuationCommand');
    return c?.token || find(c, 'continuationCommand')?.token;
  }
  /** Every ordinary video in an answer, in order. Adverts and Shorts are left out. */
  function read(data) {
    const items = [], known = new Set();
    let more;
    (function walk(o) {
      if (!o || typeof o !== 'object') return;
      for (const k in o) {
        if (/^(adSlotRenderer|reelShelfRenderer|topbar|responseContext|frameworkUpdates)$/.test(k)) continue;
        const v = o[k];
        if (/^continuationItem(Renderer|ViewModel)$/.test(k)) { more = tokenOf(v) || more; continue; }
        const video = k === 'lockupViewModel' ? fromLockup(v) : /^(video|gridVideo|compactVideo|playlistVideo)Renderer$/.test(k) ? fromRenderer(v) : null;
        if (!video) walk(v);
        else if (video.id && video.title && !known.has(keyOf(video))) { known.add(keyOf(video)); items.push(video); }
      }
    })(data);
    return { items, more };
  }

  const config = k => window.ytcfg?.get?.(k);
  const signedIn = () => !!config('LOGGED_IN');
  /** A page of the site, as it arrives for the person who is signed in. */
  async function page(path) { return read(await raw(path)); }
  async function raw(path) {
    const found = (await (await fetch(path)).text()).match(/var ytInitialData = (\{.*?\});<\/script>/s);
    return found ? JSON.parse(found[1]) : {};
  }

  /** The person's own channel and playlists. Watch later and Liked videos have rows of their own, so they are left out here. */
  async function library() {
    const [you, lists] = await Promise.all([raw('/feed/you'), raw('/feed/playlists')]), playlists = [];
    (function walk(o) {
      if (!o || typeof o !== 'object') return;
      for (const k in o) {
        const v = o[k];
        if (k === 'lockupViewModel' && v.contentType === 'LOCKUP_CONTENT_TYPE_PLAYLIST') {
          const name = text(v.metadata?.lockupMetadataViewModel?.title);
          if (name && !/^(WL|LL)$/.test(v.contentId) && !playlists.some(p => p.id === v.contentId)) playlists.push({ id: v.contentId, name });
        } else walk(v);
      }
    })(lists);
    // The page's heading links to the channel, when there is one.
    const channel = find(find(you, 'pageHeaderViewModel'), 'browseId');
    return { channel: /^UC[\w-]{22}$/.test(channel) ? channel : null, playlists };
  }
  /** How the site itself says who asks, so that the person's own lists, such as Liked videos, go on past their first part. */
  async function signature() {
    const key = document.cookie.match(/(?:^|; )(?:SAPISID|__Secure-3PAPISID)=([^;]+)/)?.[1];
    if (!signedIn() || !key) return {};
    const now = Math.floor(Date.now() / 1000), hash = await crypto.subtle.digest('SHA-1', new TextEncoder().encode(`${now} ${key} ${location.origin}`));
    const page = config('DELEGATED_SESSION_ID'); // A channel of its own under the Google account.
    return {
      authorization: `SAPISIDHASH ${now}_${[...new Uint8Array(hash)].map(b => b.toString(16).padStart(2, '0')).join('')}`,
      'x-goog-authuser': String(config('SESSION_INDEX') ?? 0), 'x-origin': location.origin, ...(page && { 'x-goog-pageid': page }),
    };
  }
  async function post(what, body) {
    const r = await fetch(`/youtubei/v1/${what}?prettyPrint=false`, {
      method: 'POST', headers: { 'content-type': 'application/json', ...await signature() }, body: JSON.stringify({ context: config('INNERTUBE_CONTEXT'), ...body }),
    });
    if (!r.ok) throw new Error(`YouTube answered ${r.status}`);
    return r.json();
  }
  const ask = async body => ({ ...read(await post('search', body)), via: 'search' });
  const search = (query, params = 'EgIQAQ==') => ask({ query, params });

  // ---- Where each film was left ----

  // Kept on this PC, because YouTube itself only remembers for people who are signed in, and tells this screen late.
  const shelf = 'vibecast-places', most = 400;
  let places = {}, noted = 0, notedId = '';
  const readPlaces = () => { try { places = JSON.parse(localStorage.getItem(shelf)) || {}; } catch { places = {}; } };
  readPlaces();
  addEventListener('storage', e => { if (e.key === shelf) readPlaces(); });

  /** Notes how far the film on this page has played. Adverts and live films have no place to go back to. */
  function remember() {
    const p = document.querySelector('#movie_player'), film = p?.querySelector('video'), id = location.pathname === '/watch' && new URLSearchParams(location.search).get('v');
    if (!id || !(film?.readyState > 1) || film.seeking || p.classList.contains('ad-showing')) return;
    const about = p.getPlayerResponse?.()?.videoDetails, length = +about?.lengthSeconds;
    if (about?.videoId !== id || about.isLive || !length || Math.abs(film.duration - length) > 5) return;
    noted = performance.now();
    places[id] = [Math.floor(film.currentTime), length, Date.now()];
    const ids = Object.keys(places);
    if (ids.length > most) for (const old of ids.sort((a, b) => places[a][2] - places[b][2]).slice(0, ids.length - most)) delete places[old];
    try { localStorage.setItem(shelf, JSON.stringify(places)); } catch (e) { console.warn('VibeCast', e); }
    if (performance.now() - told < 15000 && !film.paused && toldId === id) return;
    [told, toldId] = [performance.now(), id];
    tell(id, about.title, about.author);
  }
  /** Tells VibeCast's home page what can go on. */
  let told = -1e9, toldId = '';
  function tell(id, title, detail, quiet = false) {
    const [at, length, when] = places[id], done = !startOf({ id });
    if (at < 20 && !done) return;
    window.chrome?.webview?.postMessage({ vibecast: 'place', id, title, detail, image: `https://i.ytimg.com/vi/${id}/hq720.jpg`, at, length, when: Math.floor(when / 1000), done, quiet });
  }
  /** Once: what was left half-watched before the home page could show it. Only its place is known, so YouTube is asked for its name. */
  async function tellOld() {
    if (localStorage.getItem('vibecast-told')) return;
    localStorage.setItem('vibecast-told', '1');
    const old = Object.keys(places).filter(id => startOf({ id }) >= 20).sort((a, b) => places[b][2] - places[a][2]).slice(0, 12);
    for (const id of old) try {
      const r = await fetch(`/oembed?format=json&url=${encodeURIComponent('https://www.youtube.com/watch?v=' + id)}`);
      if (r.ok) { const v = await r.json(); tell(id, v.title, v.author_name, true); }
    } catch (e) { console.warn('VibeCast', e); }
  }
  if (window.chrome?.webview) setTimeout(tellOld, 4000);
  document.addEventListener('timeupdate', e => {
    if (!e.target.closest?.('#movie_player')) return;
    const id = location.search;
    if (id !== notedId) { notedId = id; noted = performance.now(); } // A film that only just opened may not have reached its place yet.
    if (performance.now() - noted > 3000) remember();
  }, true);
  for (const what of ['pause', 'ended']) document.addEventListener(what, e => { if (e.target.closest?.('#movie_player') && location.search === notedId) remember(); }, true);
  addEventListener('pagehide', () => { if (location.search === notedId) remember(); });

  /** How much of a film has been watched, in percent. */
  const seenOf = v => places[v.id] ? Math.min(100, places[v.id][0] / places[v.id][1] * 100) : v.seen;
  const secondsOf = v => v.length.split(':').reduce((sum, n) => sum * 60 + +n, 0);
  /** The same as a card shows it: how much, how long it still takes, or that it was watched to its end. */
  function marksOf(v) {
    if (v.live || v.list) return {};
    const [at, length] = places[v.id] || [secondsOf(v) * v.seen / 100, secondsOf(v)];
    const p = vibecastProgress(at, length, at > 0 && length > 0 && !startOf(v) && at > length / 2);
    if (!places[v.id] && p.seen <= 10) delete p.left; // YouTube says 10 percent for anything below it.
    return p;
  }
  /** Where a half-watched film goes on. One that was watched to its end starts over. */
  function startOf(v) {
    if (v.live || v.list) return 0; // A mix starts at its beginning.
    if (places[v.id]) { const [at, length] = places[v.id]; return length - at > Math.min(30, length * .05) ? at : 0; }
    if (!v.seen || v.seen > 95) return 0;
    return Math.floor(secondsOf(v) * v.seen / 100) || 0;
  }

  // ---- The list a film was opened from ----

  // Kept on this PC too, because the site sometimes loads as a whole while a film is open: when one is slow to start, when its page stops
  // working, or when VibeCast opens a title itself. YouTube then has other recommendations, without the film that was just on.
  const listed = 'vibecast-list', filming = 'vibecast-list-film', fresh = when => Date.now() - when < 1200000;
  function keepList(list) { try { localStorage.setItem(listed, JSON.stringify(list)); } catch (e) { localStorage.removeItem(listed); console.warn('VibeCast', e); } }
  function keptList() { try { return JSON.parse(localStorage.getItem(listed)); } catch { return null; } }
  /** A film opens, so the list is wanted again after it. */
  const filmOpens = () => { try { localStorage.setItem(filming, Date.now()); } catch (e) { console.warn('VibeCast', e); } };
  /** A film's page that loaded as a whole. Its list may have been in sight just before, or before the film that this one replaces. */
  function filmLoaded() { if (!fresh(+localStorage.getItem(filming))) { if (fresh(keptList()?.when)) filmOpens(); else localStorage.removeItem(filming); } }
  /** Now and then during a film, however long it is. Not after the page has slept for long: then new recommendations are welcome. True when it still counts. */
  function filmGoesOn() { const when = +localStorage.getItem(filming); if (fresh(when) && Date.now() - when > 20000) filmOpens(); return fresh(when); }
  /** The list to go on with in a page that loaded as a whole: after a film, or when it was in sight a moment ago, for YouTube also loads anew by itself
   *  while somebody looks at it. Null after longer, or for somebody else. */
  function listAfterFilm(who, film = false) {
    const list = keptList(), back = fresh(+localStorage.getItem(filming)) || fresh(list?.when);
    if (!film) localStorage.removeItem(filming);
    return back && list?.who === who && list.screens?.length ? list : null;
  }

  // ---- The screen ----

  const sheet = new CSSStyleSheet();
  sheet.replaceSync(`
    :host { all: initial; position: fixed; inset: 0; width: 100vw; height: 100vh; max-width: none; max-height: none; margin: 0; padding: 0; border: 0; overflow: hidden;
      background: #0b0d10; color: #f3f4f6; font: 20px/1.3 "Segoe UI Variable Display", "Segoe UI", Roboto, sans-serif; user-select: none; --ease: cubic-bezier(.2, .8, .2, 1) }
    :host(:not(:popover-open)) { display: none }
    * { box-sizing: border-box }
    .still, .still * { cursor: none !important }
    :host-context([vibecast-still]), :host-context([vibecast-still]) * { cursor: none !important }
    .all { position: absolute; inset: 0; overflow: hidden }
    .glow { position: absolute; inset: -60px; opacity: 0; transition: opacity .7s; background-size: cover; background-position: center; filter: blur(50px) saturate(1.3) }
    .glow.on { opacity: .34 }
    .shade { position: absolute; inset: 0; background: linear-gradient(90deg, #0b0d10 4%, #0b0d1066 45%, #0b0d1022), linear-gradient(0deg, #0b0d10 6%, transparent 60%) }
    .rows { position: absolute; inset: 0; transition: opacity .3s, transform .45s var(--ease) }
    .row { position: absolute; left: 0; top: 0; width: 100%; transition: transform .38s var(--ease), opacity .3s }
    h2 { margin: 0 0 0 ${left}px; height: ${head}px; font-size: 25px; font-weight: 600; opacity: .6; transition: opacity .3s }
    .row.on h2 { opacity: 1 }
    .track { position: absolute; left: ${left}px; top: ${head}px; transition: transform .38s var(--ease) }
    .card { position: absolute; left: 0; top: 0; width: ${small}px; transition: transform .38s var(--ease), opacity .25s; cursor: pointer }
    .pic { position: absolute; width: ${big}px; height: ${high(big)}px; transform: scale(${small / big}); transform-origin: 0 0; transition: transform .38s var(--ease), box-shadow .2s; border-radius: 16px; overflow: hidden; background: #1c2027 }
    .pic img { position: absolute; width: 100%; height: 100%; object-fit: cover; opacity: 0; transition: opacity .35s }
    .pic img.in { opacity: 1 }
    .length { position: absolute; right: 12px; bottom: 14px; padding: 2px 9px; border-radius: 7px; background: #000c; font-size: 22px; font-weight: 600 }
    .live .length { background: #d8121f }
    ${vibecastSeenLooks('#ff0033')}
    .words { position: absolute; width: ${small}px; top: ${high(small) + 10}px; transition: transform .38s var(--ease); opacity: .75 }
    .title { font-size: 19px; font-weight: 600; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden }
    .about { font-size: 16px; color: #aab1bc; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; margin-top: 2px }
    .card.on { z-index: 1 }
    .card.on .pic { transform: none; box-shadow: 0 0 0 4px #E5A00D, 0 18px 50px #000b }
    .card.on .words { width: ${big}px; transform: translateY(${high(big) - high(small) + 4}px); opacity: 1 }
    .card.on .title { font-size: 24px; -webkit-line-clamp: 1 }
    .card.on .about { font-size: 18px }
    .blank .pic { animation: wait 1.2s infinite alternate }
    @keyframes wait { to { opacity: .45 } }
    .note { position: absolute; left: ${left}px; top: 60px; font-size: 21px; color: #aab1bc }
    .rail { position: absolute; left: 0; top: 0; bottom: 0; width: 300px; padding: 0 22px; display: flex; flex-direction: column; justify-content: center; gap: 8px; pointer-events: none; transition: opacity .3s }
    .rail::before { content: ""; position: absolute; inset: 0 -160px 0 0; background: linear-gradient(90deg, #0b0d10 50%, transparent); opacity: 0; transition: opacity .25s }
    .rail.on::before { opacity: 1 }
    .item { position: relative; pointer-events: auto; display: flex; align-items: center; gap: 20px; width: 58px; height: 58px; padding: 0 16px; border-radius: 29px; overflow: hidden; white-space: nowrap; cursor: pointer; color: #aab1bc; font-weight: 600 }
    .rail.on .item { width: 256px }
    .item.here { color: #fff }
    .item.on { color: #111 }
    .item::before { content: ""; position: absolute; left: 0; top: 19px; width: 4px; height: 20px; border-radius: 2px; background: #FF1F3D; transform: scaleY(0); transition: transform .3s var(--ease) }
    .item.here:not(.on)::before { transform: none }
    .item svg, .item img { transition: transform .25s cubic-bezier(.3, 1.6, .5, 1) }
    .item.on svg, .item.on img { transform: scale(1.14) }
    .item span { transform: translateX(-14px) }
    .rail.on .item span { transform: none }
    .glide { position: absolute; left: 22px; top: 0; width: 58px; height: 58px; border-radius: 29px; background: linear-gradient(#fff, #dfe2e7); box-shadow: 0 8px 30px #000a; opacity: 0; transition: transform .26s var(--ease), width .3s var(--ease), opacity .18s }
    .rail.on .glide { width: 256px; opacity: 1 }
    .brand { position: absolute; left: 38px; top: 44px; display: flex; align-items: center; gap: 14px; font-size: 25px; font-weight: 700; white-space: nowrap; opacity: 0; transform: translateX(-20px); transition: opacity .25s, transform .35s var(--ease) }
    .brand i { width: 12px; height: 12px; border-radius: 50%; background: #FF1F3D; box-shadow: 0 0 18px 3px #FF1F3D }
    .rail.on .brand { opacity: 1; transform: none }
    .item svg { width: 26px; height: 26px; flex: none; fill: none; stroke: currentColor; stroke-width: 2; stroke-linecap: round; stroke-linejoin: round }
    ${vibecastCommonLooks(left)}
    .item span { min-width: 0; overflow: hidden; text-overflow: ellipsis }
    .item span { opacity: 0; transition: opacity .2s, transform .35s var(--ease); transition-delay: var(--wait, 0s) }
    .rail:not(.on) .item span { transition-delay: 0s }
    .rail.on .item span { opacity: 1 }
    .find { position: absolute; left: ${left}px; top: 24px; display: none; transition: opacity .3s }
    .find.in { display: block }
    .find input { all: unset; box-sizing: border-box; width: 760px; height: 60px; padding: 0 28px; border-radius: 30px; background: #1c2027; box-shadow: 0 0 0 2px #39404b; font-size: 24px; user-select: text }
    .find input:focus { box-shadow: 0 0 0 4px #E5A00D }
    .find input::placeholder { color: #8a929e }
    ${vibecastLateLooks}
    :host(.cover) { background: transparent }
    .cover > :not(.stage, .late) { display: none }
    .stage { position: absolute; left: 0; top: 0; width: 100vw; height: 100vh; transform-origin: 0 0; overflow: hidden; background: #000; opacity: 0; pointer-events: none; transition: opacity .2s }
    .stage.on { opacity: 1; will-change: transform } /* Drawn at its full size already while it is small. */
    /* Only what the compositor moves by itself, so that a busy page costs no frames. Not quite opaque, or the browser gives the preview a new surface of its own for every size it passes through. */
    .stage.moving { opacity: .999; transition: transform .55s cubic-bezier(.3, .7, .1, 1) }
    .stage.ringed { box-shadow: 0 0 0 var(--ring) #E5A00D }
    /* The ring grows along with the picture. */
    .away .card.on .pic { box-shadow: none; transition: none }
    .stage img, .stage iframe { position: absolute; inset: 0; width: 100%; height: 100%; border: 0; object-fit: cover }
    .stage iframe { opacity: 0; transition: opacity .3s }
    .stage.film iframe { opacity: 1 }
    .away .rows { opacity: 0 }
    .away .rail, .away .find, .away .glow { opacity: 0 }
    ${vibecastMarkLooks(big, high(big))}
    ${vibecastWideLooks}
  `);

  const below = new CSSStyleSheet();
  // No scroll bar of the page below. Out of sight, that page is not drawn either, which took time from the zoom of a film.
  below.replaceSync(`html[vibecast-over] { overflow: hidden !important }
    html:is([vibecast-over], :has(#movie_player:popover-open)) ytd-app { visibility: hidden }
    html #movie_player { visibility: visible }`);
  document.adoptedStyleSheets.push(below);

  const host = document.createElement('vibecast-youtube');
  host.setAttribute('popover', 'manual');
  const root = host.attachShadow({ mode: 'open' });
  root.adoptedStyleSheets = [sheet];
  const glows = [el('div', 'glow'), el('div', 'glow')], rowsBox = el('div', 'rows'), glide = el('div', 'glide'), rail = el('div', 'rail', glide, el('div', 'brand', el('i'), 'YouTube')), finder = el('div', 'find'), input = el('input');
  const logo = vibecastLogo({ el, name: 'YouTube', find: () => document.querySelector('ytd-topbar-logo-renderer svg[viewBox]') });
  const poster = el('img'), stage = el('div', 'stage', poster), marks = el('div', 'marks'), all = el('div', 'all', ...glows, el('div', 'shade'), rowsBox, logo, finder, rail, stage, marks);
  stage.inert = true;
  input.placeholder = 'Search YouTube';
  input.spellcheck = false;
  finder.append(input);
  const lateWhat = el('b'), lateDo = el('span'), late = el('div', 'late', lateWhat, lateDo);
  all.append(late);
  root.append(all);

  const icon = d => {
    const [s, p] = ['svg', 'path'].map(t => document.createElementNS('http://www.w3.org/2000/svg', t));
    s.setAttribute('viewBox', '0 0 24 24');
    p.setAttribute('d', d);
    s.append(p);
    return s;
  };
  const menu = [
    ['search', 'Search', 'M11 4a7 7 0 1 0 0 14a7 7 0 0 0 0-14M16 16l5 5'],
    ['home', 'Home', 'M4 11l8-7l8 7v9h-5v-6h-6v6H4z'],
    ['subs', 'Subscriptions', 'M4 9h16v11H4zM6 5.5h12M8 2.5h8M10.5 12v5l4-2.5z'],
    ['history', 'History', 'M4 5v5h5M4.5 10a8 8 0 1 1-.4 4M12 8v5l3 2'],
    ['library', 'Library', 'M5 4v16M9.5 4v16M14 5l5 14.5M3 20h18'],
    ['signin', 'Sign in', 'M12 4a4 4 0 1 0 0 8a4 4 0 0 0 0-8M4 21c0-4 4-6 8-6s8 2 8 6'],
    ['menu', 'VibeCast menu', 'M4 6h16M4 12h16M4 18h16'],
  ].map(([id, name, d]) => ({ id, e: el('div', 'item', icon(d), el('span', '', name)) }));
  function connect(m) {
    m.e.onclick = () => { railAt = shown().indexOf(m); choose(); };
    m.e.onpointermove = e => { if (moved(e) && (zone !== 'rail' || shown()[railAt] !== m)) { zone = 'rail'; railAt = shown().indexOf(m); paint(true); } };
  }
  /** Every account and channel that is signed in here, as YouTube's own "Switch account" lists them. */
  async function who() {
    const a = JSON.parse((await (await fetch('/getAccountSwitcherEndpoint')).text()).replace(/^\)\]\}'/, '')), all = [];
    (function walk(o) {
      if (!o || typeof o !== 'object') return;
      const i = o.accountItem, to = i && find(i.serviceEndpoint, 'signinUrl');
      if (to?.startsWith('/signin') && !i.isDisabled) all.push({ id: to, name: text(i.accountName), picture: i.accountPhoto?.thumbnails?.at(-1)?.url, on: !!i.isSelected });
      for (const k in o) walk(o[k]);
    })(a.data);
    return { ...all.find(p => p.on), all };
  }
  const account = vibecastAccount({
    el, icon, rail, connect, signedIn, keep() {}, hide: () => hide(), face: 'M12 4a4 4 0 1 0 0 8a4 4 0 0 0 0-8M4 21c0-4 4-6 8-6s8 2 8 6',
    repaint(line) { if (line !== undefined) railAt = line; paint(mouse); },
    enter() { zone = 'rail'; }, service: 'YouTube',
    account: { anonymous: true, who, change: p => { location.href = p.id; }, menu: [
      ['settings', 'Settings', 'M4 7h9M18 7h2M15.5 4.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6M4 17h2M11 17h9M8.5 14.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6', '/account'],
      ['logout', 'Log out', 'M14 4H5v16h9M10 12h11M17 8l4 4l-4 4', '/logout'],
    ] },
  });
  const shown = () => account.inside ? account.shown() : signedIn() ? [account.first, ...menu.filter(m => m.id !== 'signin')] : menu.filter(m => !/^(subs|history|library)$/.test(m.id));
  for (const m of [account.first, ...menu, ...account.lines]) { rail.append(m.e); connect(m); }

  // Where the person is. "top" is the row at the top of the screen, which a mouse can leave without scrolling.
  let rows = [], at = 0, top = 0, zone = 'rows', screen = '', railAt = 0, query = '';
  let hurry = null, soon = ''; // While a film goes back to its card: what ends that at once, and the button that waits until its page is gone.
  const stuck = () => busy && !hurry;
  let open = false, busy = false, mouse = false, home = null, kept = null, mine = null;
  const row = () => rows[at], item = () => row()?.items[row().index];
  const wheel = vibecastWheel(), pointing = vibecastPointing();
  const moved = e => e.isTrusted && !stuck() && (e.movementX || e.movementY) && pointing.at(e);

  function addRow(name, load) {
    const r = { load, items: [], cards: [], index: 0, offset: 0, y: 0, track: el('div', 'track'), state: 'new', name, list: rows };
    r.box = el('div', 'row', el('h2', '', name), r.track);
    for (let i = 0; i < 5; i++) { const c = el('div', 'card blank', el('div', 'pic')); c.style.transform = `translateX(${i * step}px)`; r.track.append(c); }
    rows.push(r);
    rowsBox.append(r.box);
  }

  function fill(r, found) {
    if (r.state !== 'ready') { r.track.replaceChildren(); r.state = 'ready'; r.known = new Set(); }
    r.more = found.more !== r.asked ? found.more : null; // The same page again would go on forever.
    r.via = found.via || r.via;
    for (const v of found.items) {
      if (r.known.has(keyOf(v))) continue;
      r.known.add(keyOf(v));
      const i = r.items.length, img = el('img'), pic = el('div', 'pic', img);
      img.decoding = 'async';
      vibecastSteady(img, `https://i.ytimg.com/vi/${v.id}/hqdefault.jpg`, trouble);
      if (v.length) pic.append(el('div', 'length', v.length));
      const card = el('div', 'card' + (v.live ? ' live' : ''), pic, el('div', 'words', el('div', 'title', v.title), el('div', 'about', v.about)));
      vibecastShowSeen(card, { ...v, ...unmarked, ...marksOf(v) });
      const here = () => { zone = 'rows'; at = rows.indexOf(r); r.index = i; paint(true); };
      card.onpointermove = e => { if (moved(e) && (row() !== r || r.index !== i || zone !== 'rows')) here(); };
      card.onclick = () => { if (!stuck()) { here(); if (hurry) hurry('Enter'); else play(); } };
      r.items.push(v);
      r.cards.push({ card, img });
      r.track.append(card);
    }
  }

  const unmarked = { seen: 0, left: 0, done: false };
  /** The marks follow what was just watched. */
  function showSeen() {
    for (const r of rows) r.cards.forEach((c, i) => { const v = r.items[i]; if (places[v.id]) vibecastShowSeen(c.card, { ...v, ...unmarked, ...marksOf(v) }); });
  }

  let site = false; // Nothing could be loaded here, so YouTube's own page is in sight.
  const nothing = vibecastNothing({ el, name: 'YouTube', site: () => { site = true; hide(); }, anew(first) { if (first) location.reload(); else show(screen); } });
  async function need(r) {
    if (r?.state !== 'new') return;
    r.state = 'loading';
    const list = r.list;
    let found = { items: [] };
    try { found = await r.load(); } catch (e) { list.failed = true; console.warn('VibeCast', e); }
    const i = list.indexOf(r), shows = list === rows;
    if (found.items.length) { fill(r, found); if (shows && screen === 'home') nothing.loaded(); }
    else if (list.length > 1) {
      // An empty row goes away, and the choice stays where it was.
      list.splice(i, 1);
      r.box.remove();
      if (!shows) return;
      if (at > i || at >= rows.length) at = Math.max(0, at - 1);
      top = Math.min(top, at);
    } else {
      r.state = 'empty';
      r.track.replaceChildren();
      if (shows && open && !busy && (list.failed || screen === 'home')) nothing.say(r, screen === 'home');
      else r.box.append(el('div', 'note', screen === 'search' ? 'Nothing found.' : 'Nothing here yet.'));
    }
    if (shows) paint(mouse);
  }
  /** More of a long list, shortly before its last film is reached, for as long as YouTube has more. Search results come from search,
   *  the rest from the site's pages. A page with nothing new in it, such as one of only Shorts, is followed by the next at once. */
  async function extend(r, tries = 0) {
    if (!r?.more || r.index < r.items.length - 12) return;
    const continuation = r.asked = r.more, had = r.items.length;
    r.more = null;
    r.asking = continuation;
    try {
      fill(r, r.via === 'search' ? await ask({ continuation }) : read(await post('browse', { continuation })));
      r.asking = null;
      if (r.list === rows) paint(mouse);
      if (r.items.length === had && tries < 3) extend(r, tries + 1);
    } catch (e) { console.warn('VibeCast', e); r.more = continuation; r.asked = r.asking = null; } // Tried again on the next move.
  }

  /** Puts everything where it belongs. The browser animates what changed, without further work for this script. */
  function paint(byMouse = false) {
    mouse = byMouse;
    const choosing = zone === 'rows' && !!item(), base = screen === 'search' ? 112 : screen === 'home' ? 104 : 80;
    if (!mouse) top = at;
    else if (base + (at - top) * rowHeight(false) + rowHeight(true) > innerHeight + 60) top = at - 1;
    let y = (top > 0 ? 80 : base) - top * rowHeight(false);
    logo.classList.toggle('in', screen === 'home' && top === 0 && zone !== 'rail');
    rows.forEach((r, i) => { place(r, y, i); y += rowHeight(i === at && choosing); });
    finder.classList.toggle('in', screen === 'search');
    if (zone !== 'rail') account.inside = false;
    const here = shown();
    account.paint(here[railAt]);
    for (const m of [...menu, ...account.shown()]) {
      set(m.e, 'display', here.includes(m) ? '' : 'none');
      m.e.classList.toggle('on', zone === 'rail' && here[railAt] === m);
      m.e.classList.toggle('here', m.id === screen);
    }
    // One light glides to the chosen line, and the names come in one after the other.
    here.forEach((m, i) => m.e.style.setProperty('--wait', i * 22 + 'ms'));
    if (zone === 'rail' && here[railAt]) {
      if (!rail.classList.contains('on')) { glide.style.transition = 'opacity .18s, width .3s'; } else set(glide, 'transition', '');
      set(glide, 'transform', `translateY(${here[railAt].e.offsetTop}px)`);
    }
    rail.classList.toggle('on', zone === 'rail');
    if (zone === 'input') input.focus(); else input.blur();
    for (let i = top; i < top + 4; i++) need(rows[i]);
    extend(row());
    focused();
  }

  function place(r, y, i) {
    const on = i === at && zone === 'rows';
    r.y = y;
    set(r.box, 'transform', `translateY(${y}px)`);
    set(r.box, 'opacity', i < top ? '0' : '1');
    set(r.box, 'visibility', i < top - 1 || i > top + 3 ? 'hidden' : 'visible');
    r.box.classList.toggle('on', on);
    if (i === at) {
      // Buttons keep the choice at the left. The picture under a mouse must not slide away from it.
      const x = r.offset + r.index * step, room = innerWidth - 2 * vibecastBeside() - left - 24;
      if (!mouse) r.offset = -r.index * step;
      else if (x + big > room) r.offset += room - x - big;
      else if (x < 0) r.offset -= x;
    }
    set(r.track, 'transform', `translateX(${r.offset}px)`);
    const near = i >= top - 1 && i < top + 4;
    r.cards.forEach(({ card, img }, n) => {
      set(card, 'transform', `translateX(${n * step + (on && n > r.index ? extra : 0)}px)`);
      card.classList.toggle('on', on && n === r.index);
      const gone = n * step + r.offset < -10; // The side menu is there.
      set(card, 'opacity', gone ? '0' : '1');
      set(card, 'pointerEvents', gone ? 'none' : '');
      if (near && !img.src && Math.abs(n - r.index) < 9) img.src = r.items[n].image || `https://i.ytimg.com/vi/${r.items[n].id}/hqdefault.jpg`;
    });
  }

  /** One long list as several rows, so that more of it is in view. The last row takes the rest. */
  function addRows(load, ...names) {
    let loading; // Once for all of them, when the first one comes into view. Each row reports it when that fails.
    names.forEach((name, i) => addRow(name, () => (loading ??= load()).then(f => i < names.length - 1 ? { items: f.items.slice(i * 10, i * 10 + 10) } : { items: f.items.slice(i * 10), more: f.more })));
  }

  let unwanted = false; // The person asked for new titles, so this list is not kept.
  const person = () => String(config('DATASYNC_ID') || signedIn());
  const pack = (screen, { rows, at, top }, more) => ({ screen, at, top, ...more, rows: rows.map(r => ({ name: r.name, index: r.index, offset: r.offset, more: r.more || r.asking, via: r.via, items: r.items })) });
  /** Keeps what is on screen, and the home page behind it, for a page that loads anew. */
  function saveList(when = Date.now()) {
    if (!screen || unwanted || rows[0]?.again) return; // Nothing worth keeping.
    const screens = [pack(screen, { rows, at, top }, { query, mouse, mine })];
    if (screen !== 'home' && kept && fresh(kept.when)) screens.unshift(pack('home', kept, { when: kept.when }));
    keepList({ who: person(), when, screens });
  }
  /** Gives the rows of a new page what they had. Those that had not loaded yet do so when they come into view. */
  function refill(old) {
    const left = [...old.rows];
    rows.splice(0, rows.length, ...rows.filter(r => {
      const i = left.findIndex(o => o.name === r.name);
      if (i < 0) { r.box.remove(); return false; } // It was empty.
      const [o] = left.splice(i, 1);
      if (o.items.length) { fill(r, o); r.index = Math.min(o.index, o.items.length - 1); r.offset = o.offset; }
      return true;
    }));
    at = Math.max(0, Math.min(old.at, rows.length - 1));
    top = Math.min(old.top, at);
  }

  function clear(name) {
    if (screen === 'home') kept = { rows, at, top, when: Date.now() };
    screen = name;
    rows = [];
    at = top = 0;
    zone = 'rows';
    rowsBox.replaceChildren();
  }

  /** @param old The same screen as it was kept before the page loaded anew. */
  function show(name, old) {
    const again = name === 'home' && screen !== 'home' && kept && Date.now() - kept.when < 1200000;
    clear(name);
    if (again) {
      // Home is as it was left, without loading it again.
      ({ rows, at, top } = kept);
      rowsBox.append(...rows.map(r => r.box));
    } else if (name === 'home') {
      const start = home;
      home = null;
      // YouTube's own home feed for this account, which goes on for as long as the person keeps moving right.
      addRow('Recommended', async () => start || page('/'));
      if (signedIn()) {
        addRow('Continue watching', () => page('/feed/history').then(f => ({ items: f.items.filter(v => v.seen > 3 && v.seen < 92).slice(0, 20) })));
        addRow('Subscriptions', () => page('/feed/subscriptions'));
        addRow('Liked videos', () => page('/playlist?list=LL'));
      }
      for (const [title, words, kind] of topics) addRow(title, () => search(words, kind));
    }
    if (name === 'subs') addRows(() => page('/feed/subscriptions'), 'Subscriptions', 'Earlier', 'Before that', 'Older');
    if (name === 'history') addRows(() => page('/feed/history'), 'History', 'Earlier', 'Before that', 'Older');
    if (name === 'library') {
      const known = old?.mine, asked = known ? Promise.resolve(known) : library();
      asked.catch(e => console.warn('VibeCast', e));
      mine = known;
      addRow('Watch later', () => page('/playlist?list=WL'));
      addRow('Liked videos', () => page('/playlist?list=LL'));
      // A channel's uploads are a playlist of their own, which starts with UU in place of UC.
      addRow('Your videos', () => asked.then(m => m.channel ? page(`/playlist?list=UU${m.channel.slice(2)}`) : { items: [] }));
      // Then a row for each playlist, which loads when it comes into view.
      const lists = m => { for (const p of m.playlists.slice(0, 10)) addRow(p.name, () => page(`/playlist?list=${encodeURIComponent(p.id)}`)); };
      if (known) lists(known);
      else {
        const list = rows;
        asked.then(m => {
          if (rows !== list) return; // Left meanwhile.
          mine = m;
          lists(m);
          paint(mouse);
        }, () => {});
      }
    }
    if (name === 'search') {
      if (query) addRows(() => search(query), `Results for “${query}”`, 'More results', 'And more');
      else zone = 'input';
    }
    if (old) refill(old);
    paint(old?.mouse);
  }

  /** YouTube's own link, which comes back to the page it was on. */
  function signIn() {
    location.href = document.querySelector('a[href*="ServiceLogin"]')?.href || 'https://accounts.google.com/ServiceLogin?service=youtube&continue=https%3A%2F%2Fwww.youtube.com%2F';
  }
  function choose() {
    const m = shown()[railAt], what = m?.id;
    if (account.press(m)) return;
    if (what === 'signin') signIn();
    else if (what === 'menu') send('menu');
    else if (what === 'search') { query = input.value = ''; show('search'); askForText(); }
    else if (what) show(what);
  }
  addEventListener('resize', () => { if (open && zone === 'rail') paint(mouse); }); // The lines are around the middle of the screen.
  const askForText = () => send('keyboard', { label: 'Search YouTube' });

  // ---- The preview ----

  const previewSite = 'https://vibecast-preview.example';
  let frame, ready = false, wanted = null, playing = false, seconds = 0, heard = 0, state = -1, loaded = '', timer, held = false, last, lit = 0, fading, sound = '';
  const command = (func, ...args) => { if (ready) frame.contentWindow?.postMessage({ func, args }, previewSite); };

  /** Lays the stage over the chosen card, or over everything. It is always drawn at full size, so a zoom is only a transform. */
  /** @param framed It keeps the ring and round corners of its card for now. */
  function stageAt(full, framed = false) {
    const r = row(), s = big / (innerWidth - 2 * vibecastBeside());
    set(stage, 'transform', full || !r ? 'none' : `translate(${left + r.offset + r.index * step}px, ${r.y + head}px) scale(${s}, ${high(big) / innerHeight})`);
    if (full || !r) vibecastMarks(marks); else vibecastMarks(marks, r.cards[r.index]?.card, left + r.offset + r.index * step, r.y + head);
    if (framed) return;
    set(stage, 'borderRadius', full ? '0px' : 16 / s + 'px');
    stage.style.setProperty('--ring', full ? '0px' : 4 / s + 'px');
  }

  function focused() {
    const v = open && zone === 'rows' && item() || null;
    if (v === last) { if (v && playing && !busy) stageAt(false); return; }
    last = v;
    stopPreview();
    if (v) timer = setTimeout(() => preview(v), 600);
  }
  /** The sound comes up with the picture, not before it, and gently while moving past many films. */
  function soundOn() {
    if (tiny) return; // The party's film in the corner is what is heard.
    let level = 0;
    command('setVolume', 0);
    command('unMute');
    clearInterval(fading);
    fading = setInterval(() => { command('setVolume', level += 10); if (level >= 100) clearInterval(fading); }, 60);
  }
  function soundOff() { clearInterval(fading); command('mute'); }
  /** Where the preview is at this moment. It only says so now and then. */
  const previewAt = () => seconds + (state === 1 ? Math.min(2, (performance.now() - heard) / 1000) : 0);
  function stopPreview() {
    clearTimeout(timer);
    soundOff();
    stage.classList.remove('on', 'film', 'moving', 'ringed');
    if (wanted) command('pauseVideo');
    wanted = null;
    playing = false;
    seconds = 0;
    ahead = [];
    plainPreview(false);
  }
  function preview(v) {
    lit ^= 1;
    glows[lit].style.backgroundImage = `url("https://i.ytimg.com/vi/${v.id}/mqdefault.jpg")`;
    glows.forEach((g, i) => g.classList.toggle('on', i === lit));
    poster.src = v.image || '';
    if (held) return;
    wanted = v.id;
    if (ready) { command('loadVideoById', v.id, startOf(v)); return; }
    frame?.remove();
    frame = el('iframe');
    frame.allow = 'autoplay; encrypted-media';
    frame.src = `${previewSite}/preview.html?v=${v.id}&t=${startOf(v)}`;
    stage.append(frame);
  }
  // How far the preview is ahead of the clock, from its last few pictures, and how large its picture is.
  let ahead = [], previewHigh = 0;
  const middle = list => list.toSorted((a, b) => a - b)[list.length >> 1];
  const plainPreview = on => { try { frame?.contentWindow?.frames[0]?.postMessage({ vibecastPlain: on }, 'https://www.youtube-nocookie.com'); } catch { /* It is not there yet. */ } };
  addEventListener('message', e => {
    if (e.origin !== 'https://www.youtube-nocookie.com' || typeof e.data?.vibecastAhead !== 'number' || !frame || e.source !== frame.contentWindow?.frames[0]) return;
    e.stopImmediatePropagation();
    if (Math.abs(e.data.vibecastAhead - (ahead.at(-1) ?? 0)) > .2) ahead = []; // It jumped, or waited for data.
    ahead = [...ahead.slice(-6), e.data.vibecastAhead];
    previewHigh = e.data.high;
  }, true);
  addEventListener('message', e => {
    if (!frame || e.source !== frame.contentWindow || e.origin !== previewSite) return;
    e.stopImmediatePropagation();
    let m;
    try { m = JSON.parse(e.data.vibecastPreview); } catch { return; }
    if (m.event === 'onReady') { ready = true; if (!wanted) command('pauseVideo'); }
    if (typeof m.info === 'object' && m.info) {
      loaded = m.info.videoData?.video_id || loaded;
      state = m.info.playerState ?? state;
      if (m.info.currentTime !== undefined) { seconds = m.info.currentTime; heard = performance.now(); }
      if (m.info.volume !== undefined) sound = m.info.muted ? 'off' : m.info.volume;
    }
    if (m.event === 'onError' || (state === 0 && playing)) {
      // Some films may not be shown outside YouTube's own page. Their picture stays.
      playing = false;
      stage.classList.remove('film');
      if (!busy) stage.classList.remove('on');
    } else if (wanted && state === 1 && loaded === wanted && seconds > 0 && !playing) {
      playing = true;
      if (!busy) { stage.classList.remove('moving'); stageAt(false); }
      stage.classList.add('on', 'film');
      soundOn();
    }
  }, true);

  // ---- Opening a film, and coming back ----

  /** Opens a film's page, without loading the whole site again. */
  const watchUrl = (id, from, list) => `/watch?v=${id}${list ? `&list=${encodeURIComponent(list)}` : ''}${from ? `&t=${from}s` : ''}`;
  /** @param told The party knows of it already, or it comes from there. */
  function go(id, from, list, told = false) {
    if (!told) chosen({ id, title: goal?.id === id ? goal.title : '' }, from);
    const url = watchUrl(id, from, list), app = document.querySelector('ytd-app');
    if (app?.fire) app.fire('yt-navigate', { endpoint: {
      commandMetadata: { webCommandMetadata: { url, webPageType: 'WEB_PAGE_TYPE_WATCH', rootVe: 3832 } },
      watchEndpoint: { videoId: id, ...(list && { playlistId: list }), ...(from && { startTimeSeconds: from }) },
    } });
    else location.assign(url);
  }
  /** For a party: what was chosen here, before it runs, so that the others can open it at the same time. */
  function chosen(v, from) {
    if (v.id?.length === 11) send('chosen', { url: new URL(watchUrl(v.id), location.href).href, title: v.title || '', image: `https://i.ytimg.com/vi/${v.id}/hq720.jpg`, at: Math.round((from || 0) * 1000), seek: true });
  }
  /** After several films in a row, goes back to the page they started from. False when that is simply the page before. */
  function leave() {
    if (!open) remember();
    if (location.pathname !== '/watch') return false;
    toList();
    return true;
  }
  /** Leaves a film's page. The list is there already, also behind a film whose page loaded as a whole, so YouTube only changes its page below it: going back
   *  in the history would then load everything anew, with nothing in sight meanwhile. */
  function toList() {
    const app = document.querySelector('ytd-app'), film = location.href;
    if (!screen || !rows.length || !app?.fire || vibecastStart(isFilm)?.sameDocument) { vibecastWayBack(isFilm, '/'); return; }
    app.fire('yt-navigate', { endpoint: { commandMetadata: { webCommandMetadata: { url: '/', webPageType: 'WEB_PAGE_TYPE_BROWSE', rootVe: 3854 } }, browseEndpoint: { browseId: 'FEwhat_to_watch' } } });
    setTimeout(() => { if (location.href === film && (returning || !covering)) vibecastWayBack(isFilm, '/'); }, 1500); // It did not go.
  }
  const isFilm = path => path === '/watch';

  // What is being opened, and how that goes. The page underneath stays out of sight also when a film does not start.
  let goal = null, covering = false, failed = false, returning = false, waiting;
  const opening = 'vibecast-opening';
  // The film that is silent while its preview is still heard. YouTube keeps the same video element for the next film, so whatever ends the waiting has to
  // give it its sound back. Otherwise that film stays silent, and each one after it takes the silence for what was wanted.
  let silent = null;
  function silence(film) {
    if (silent?.film !== film) { unsilence(); silent = { film, was: film.muted }; }
    if (!film.muted) film.muted = true; // The player turns its sound on by itself when it starts.
  }
  function unsilence() { if (silent) silent.film.muted = silent.was; silent = null; }
  function stopWaiting() { clearInterval(waiting); unsilence(); }
  function sayLate(what = '', does = '') { if (what) [lateWhat.textContent, lateDo.textContent] = [what, does]; late.classList.toggle('in', !!what); }
  /** Opens the film anew, with a fresh page. */
  async function again() {
    stopWaiting();
    failed = false;
    sayLate('Loading…');
    const { url, image, tries } = goal;
    if (!await vibecastReachable(url)) { if (busy && !returning) fail("YouTube can't be reached"); return; }
    if (!busy || returning) return; // Left meanwhile.
    try { sessionStorage.setItem(opening, JSON.stringify({ image, tries: tries + 1, when: Date.now(), direct: !!window.__vibecastDirect })); } catch { /* It opens without its picture. */ }
    location.assign(url);
  }
  function fail(what, does = 'Press OK to try again or Back to return.') {
    stopWaiting();
    failed = true;
    sayLate(what, does);
    rising?.();
    if (host.matches(':popover-open')) host.hidePopover();
    host.showPopover(); // Over a player that fills the screen by now.
    // It may only have been slow.
    let was;
    waiting = setInterval(() => { const film = document.querySelector('#movie_player video'), now = isFilm(location.pathname) && film && !film.paused && film.readyState > 2 ? film.currentTime : undefined; if (was !== undefined && now > was) hide(); was = now; }, 250);
  }
  /** Too late for the film to start by itself: once more with a fresh page, and then it is said. True when it is being dealt with. */
  function tooLate(past) {
    const there = isFilm(location.pathname), p = document.querySelector('#movie_player'), answer = there && p?.getPlayerResponse?.();
    if (there && document.querySelector('ytd-consent-bump-v2-lightbox')) { hide(); return true; }
    const { status, reason } = answer?.videoDetails?.videoId === new URLSearchParams(location.search).get('v') || !answer?.videoDetails ? answer?.playabilityStatus || {} : {};
    if (past > 2500 && status && status !== 'OK') fail(reason || 'YouTube does not play this');
    else if (past > 12000 || (!there && past > 4000)) { if (goal.tries) fail('Couldn\'t start playback'); else again(); }
    else { if (past > (playing ? 8000 : 3000)) sayLate('Loading…'); return false; }
    return true;
  }
  /** On a film's page that loads as a whole: keeps it out of sight until the film moves. */
  function cover() {
    if (!isFilm(location.pathname) || !document.documentElement) return;
    let o;
    try { o = JSON.parse(sessionStorage.getItem(opening)); sessionStorage.removeItem(opening); } catch { /* Without a picture. */ }
    if (!o || Date.now() - o.when > 15000) o = {};
    if (o.direct) window.__vibecastDirect = true;
    filmLoaded();
    goal = { url: location.pathname + location.search, image: o.image, tries: o.tries || 0 };
    coverAll();
  }
  /** The picture of what is being opened, over everything. */
  function coverAll() {
    if (!host.isConnected) document.documentElement.append(host);
    if (!host.matches(':popover-open')) host.showPopover();
    document.documentElement.setAttribute('vibecast-over', '');
    open = busy = covering = true;
    all.classList.add('cover');
    if (!goal.image || poster.getAttribute('src') !== goal.image) poster.src = goal.image || '';
    stage.classList.add('on');
    set(stage, 'transform', 'none');
    set(stage, 'borderRadius', '0px');
    untilItFills();
  }
  /** Waits until the film runs and fills the window. Its picture then dissolves. */
  function untilItFills() {
    stopWaiting();
    began = performance.now();
    let was, fills = 0;
    waiting = setInterval(() => {
      if (!busy) { hide(); return; }
      const p0 = document.querySelector('#movie_player'), film = p0?.querySelector('video'), past = performance.now() - began;
      const mine = !goal.id || new URLSearchParams(location.search).get('v') === goal.id && p0?.getVideoData?.()?.video_id === goal.id, there = isFilm(location.pathname) && mine && film?.readyState > 2;
      if (there && film.paused && past > 1500) film.play().catch(() => {});
      const runs = there && !film.paused && was !== undefined && film.currentTime > was;
      was = there ? film.currentTime : undefined;
      // Its player says that it is full screen before it is, so what counts is how large it is, for a few times in a row.
      const p = runs && film.closest('#movie_player').getBoundingClientRect();
      if (p) fills = p.width > innerWidth * .97 && p.height > innerHeight * .97 && film.getBoundingClientRect().height > innerHeight * .4 ? fills + 1 : 0;
      if (fills > 5) hide(true);
      else if (runs && past > 6000) { window.__vibecast?.lay(); if (past > 8000) hide(); }
      else if (!runs) tooLate(past);
    }, 50);
  }
  /**
   * The party goes on to another film: its picture comes at once, and the player that is there already loads it. Another one that is still on its way is
   * given up. False when that is not possible now, and the film has to be opened with a page of its own.
   */
  function goOn({ url, image, title }) {
    const at = new URL(url), id = at.searchParams.get('v'), from = parseInt(at.searchParams.get('t')) || 0;
    if (tiny && tiny.is !== 'out') { if (!id || !document.querySelector('ytd-app')?.fire) return false; go(id, from, null, true); return true; }
    if (!id || hurry || returning || failed || !document.querySelector('ytd-app')?.fire || (busy && !goal)) return false;
    rising?.();
    document.querySelector('#movie_player')?.pauseVideo?.();
    stopWaiting();
    clearTimeout(timer);
    sayLate();
    stopPreview();
    all.classList.remove('away');
    if (screen && open && !covering) saveList();
    opened = null;
    openCovered({ id, title, image }, from, true);
    return true;
  }
  function openCovered({ id, title, image, list }, from, told) {
    filmOpens();
    goal = { id, title, url: watchUrl(id, from, list), image, tries: 0 };
    coverAll();
    go(id, from, list, told);
    untilItFills();
  }
  /**
   * After the picture of the next film has grown over the one that is on: this screen takes it over until that film runs. The card in the list that everything
   * began with stays the one to go back to. False when the film has to be opened without that.
   */
  async function goFrom(v, from) {
    const can = () => !busy && !open && !tiny && !hurry && !!document.querySelector('ytd-app')?.fire && isFilm(location.pathname);
    if (!can()) return false;
    poster.src = v.image || '';
    await Promise.race([poster.decode().catch(() => {}), new Promise(r => setTimeout(r, 400))]); // Without a black moment in between.
    if (!can()) return false;
    rising?.();
    stopWaiting();
    clearTimeout(timer);
    sayLate();
    all.classList.remove('away');
    stage.style.transition = 'none'; // It fades in otherwise, and the last film would shine through.
    openCovered(v, from, false);
    stage.getBoundingClientRect();
    stage.style.transition = '';
    return true;
  }
  /** Leaves a film that does not start for this screen, which shows itself again when its page is there. */
  function goHome() {
    document.querySelector('#movie_player')?.pauseVideo?.(); // It may have begun by now, and is not to be heard while its page goes.
    stopWaiting();
    failed = false;
    sayLate();
    if (!isFilm(location.pathname)) { settle(); return; }
    returning = busy = true;
    toList();
  }
  function settle() {
    stopWaiting();
    open = busy = covering = failed = returning = false;
    all.classList.remove('away', 'cover');
    sayLate();
    stopPreview();
    last = undefined;
    begin();
  }

  // YouTube dissolves from page to page, and the browser draws that over everything, so its page would be seen while a film opens.
  if (document.startViewTransition) document.startViewTransition = change => {
    const done = (async () => { await (typeof change === 'function' ? change : change?.update)?.(); })();
    return { updateCallbackDone: done, ready: done, finished: done, types: new Set(change?.types), skipTransition() { } };
  };

  // Full screen puts the player over everything. While a film opens this screen stays above it, and also while its picture dissolves.
  const above = () => { if ((busy && (opened || covering) && !returning || rising) && host.matches(':popover-open')) { host.hidePopover(); host.showPopover(); } };
  for (const what of ['fullscreenchange', 'resize']) addEventListener(what, above);

  let began = 0, opened = null, impatient = false, swap = null; // How the last film took over from its preview, for describe.
  const askParty = vibecastAsker(send);
  /** The same for a video anywhere on YouTube, also over a playing film. False when nobody is asked. */
  const askFor = (v, spot, then) => v.id?.length === 11 && askParty({ url: new URL(watchUrl(v.id), location.href).href, title: v.title || '', image: `https://i.ytimg.com/vi/${v.id}/hq720.jpg` }, spot, then);
  /** Plays what somebody was asked about, from its card. The pointer may have gone over other cards since, and the rows may have been loaded anew or be others. */
  function playNow(v, r) {
    if (!open || busy) return;
    const place = l => l.items.findIndex(o => o === v || (v.id && o?.id === v.id)), line = [r, ...rows].find(l => rows.includes(l) && place(l) >= 0);
    if (line && (zone !== 'rows' || row() !== line || line.index !== place(line))) { zone = 'rows'; at = rows.indexOf(line); line.index = place(line); paint(true); }
    play(true, line ? item() : v);
  }
  /** How far a film is ahead of the clock, from its last pictures. A film that is slowed down shows few pictures and moves on against the clock between
   *  them, so its speed is counted in. Without that it looked like a jump each time, nothing was ever known, and the film stayed slow and fell seconds behind. */
  function vibecastPace() {
    let seen = [], slip = 0, speed = 1, since = 0;
    const moved = now => slip + (speed - 1) * (now - since) / 1000;
    return {
      goes(rate, now) { [slip, since, speed] = [moved(now), now, rate]; },
      saw(ahead, now) {
        const a = ahead - moved(now);
        if (Math.abs(a - (seen.at(-1) ?? a)) > .2) seen = []; // It jumped, or waited for data.
        seen = [...seen.slice(-4), a];
      },
      forget() { seen = []; },
      known: () => seen.length > 2,
      ahead: now => seen.toSorted((a, b) => a - b)[seen.length >> 1] + moved(now),
    };
  }
  /** How fast a film runs that is this many seconds behind its preview. Never so slow that its pictures come too seldom to go by. */
  const catchUp = behind => Math.abs(behind) < .012 ? 1 : Math.max(.4, Math.min(2, 1 + behind * 4));
  /** Writes into the log how a film took over from its preview, and whether it went back by itself in the seconds after that. */
  function tellTakeover(film, id, ad) {
    const { same, after, behind, jumps } = swap, from = film.currentTime, began = performance.now(), sound = /(ec|ac)-3|opus|mp4a/.exec(film.closest('#movie_player')?.getStatsForNerds?.()?.codecs || '')?.[0];
    let was = from, back = '';
    const look = setInterval(() => {
      const now = film.currentTime, past = performance.now() - began, here = film.isConnected && location.pathname === '/watch' && new URLSearchParams(location.search).get('v') === id && !open;
      if (here && !ad && !back && now < was - .15) back = `, WENT BACK ${(was - now).toFixed(1)} s after ${(past / 1000).toFixed(1)} s`;
      was = now;
      if (here && past < 6000) return;
      clearInterval(look);
      send('note', { what: `video after ${(after / 1000).toFixed(1)} s, ${ad ? 'with an advert' : same ? 'in step with its preview' : Number.isFinite(behind) ? `${behind} ms behind its preview` : 'without a preview to follow'}, at ${from.toFixed(1)} s, ${jumps} jumps, sound ${sound || 'unknown'}${back}` });
    }, 100);
  }
  // Plays the chosen film.
  /**
   * @param sure Nobody needs to be asked any more whether it plays now.
   * @param which What to play, also when it has no card any more. Otherwise it is the chosen card.
   */
  function play(sure, which) {
    if (!which && zone === 'rows' && !busy && row()?.again) { row().again(); return; }
    const v = which || zone === 'rows' && item();
    if (!v || busy) return;
    if (tiny && document.querySelector('#movie_player')?.getVideoData?.()?.video_id === v.id) { send('small', { back: true }); return; }
    const r = row();
    if (sure !== true && askFor(v, { x: left + r.offset + r.index * step + big * .12 + vibecastBeside(), y: r.y + head + high(big) * .62 }, () => playNow(v, r))) return;
    dropSmall();
    clearTimeout(timer);
    if (!playing || wanted !== v.id) { stopPreview(); poster.src = v.image || ''; stageAt(zone !== 'rows' || item() !== v); } // Without a card, the picture is there at full size.
    busy = true;
    opened = v;
    began = performance.now();
    impatient = false;
    plainPreview(true);
    const from = playing && !v.live ? Math.ceil(previewAt()) : startOf(v);
    saveList();
    filmOpens();
    goal = { id: v.id, title: v.title, url: watchUrl(v.id, from, v.list), image: v.image, tries: 0 };
    chosen(v, from); // Its page comes only later.
    stage.classList.add('on', 'ringed');
    stage.getBoundingClientRect(); // The zoom starts from the card, with its ring.
    stage.classList.add('moving');
    all.classList.add('away', 'still');
    stageAt(true, true);
    setTimeout(() => { if (busy) stageAt(true); }, 280); // In one step, just before its edges reach those of the screen.
    // Building the next page keeps the browser and the graphics card busy, which the zoom would show. A preview plays on, with its sound, so nobody waits
    // for the page and it comes after the zoom. Without one it comes at once, as soon as the zoom has got going.
    const later = playing && !v.live ? 480 : 0;
    requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(() => {
      if (!busy) return;
      const now = later && playing ? Math.ceil(previewAt()) : from;
      goal.url = watchUrl(v.id, now, v.list);
      go(v.id, now, v.list, true);
    }, later)));
    // The preview goes on while the player loads. The film starts behind it, muted, and is brought onto the very same picture: with a jump when it is far off, and
    // then by running a little faster or slower. When both are in step and everything around the film has come to rest, one melts into the other.
    let was, lead = .2, tries = 0, film, pace = vibecastPace(), steady = 0, settled = 0, laid = '', grown = 0, since = 0, first = 0, tick = began, calm = began, jumped = 0;
    const run = speed => { if (Math.abs(film.playbackRate - speed) > .01) { film.playbackRate = speed; pace.goes(speed, performance.now()); } };
    const reveal = same => {
      stopWaiting();
      if (film) { const behind = middle(ahead) - pace.ahead(performance.now()); run(rate); performance.mark('vc-swap'); swap = { same: !!same, after: Math.round(performance.now() - began), ran: Math.round(performance.now() - first), behind: Math.round(behind * 1000), jumps: tries, high: film.videoHeight, previewHigh, full: !!document.fullscreenElement }; }
      const ad = !!film?.closest('.ad-showing');
      hide(busy, same);
      if (film && !v.live) tellTakeover(film, v.id, ad);
    };
    let rate = 1;
    stopWaiting();
    waiting = setInterval(() => {
      const now = performance.now(), past = now - began, video = document.querySelector('#movie_player video');
      if (now - tick > 45) calm = now; // The page was busy just now.
      tick = now;
      if (video && video !== film) {
        film = video;
        rate = film.playbackRate;
        const mine = film, its = pace = vibecastPace();
        its.goes(rate, now);
        pictures(mine, a => { if (film !== mine || !busy) return false; its.saw(a, performance.now()); });
      }
      const there = location.pathname === '/watch' && new URLSearchParams(location.search).get('v') === v.id && film && !film.paused && film.readyState > 2;
      const runs = there && was !== undefined && film.currentTime > was && film.currentTime < was + 1;
      was = there ? film.currentTime : undefined;
      if (there && playing) silence(film);
      const p = film?.closest('#movie_player');
      if (runs && busy && past > 380) window.__vibecast?.lay(); // The browser's full screen takes longer to come.
      const fills = p?.matches('.ytp-fullscreen, :popover-open');
      if (!busy) { reveal(); return; }
      if (!runs) { if (tooLate(past)) unsilence(); return; }
      first ||= now;
      if (past < 440 || (!fills && past < 4000)) return;
      // The player is put into its place over the page or in the browser's full screen, which must not be seen.
      const place = [!!document.fullscreenElement, p.matches(':popover-open'), p.matches('.ytp-fullscreen'), film.clientWidth, film.clientHeight].join();
      if (place !== laid) [laid, settled] = [place, now];
      const rests = now - calm > 200 && now - settled > 250;
      const behind = pace.known() && ahead.length > 2 ? middle(ahead) - pace.ahead(now) : NaN; // Not known yet.
      // Taking over now would jump by so much. A film that is still getting there has a little longer.
      if (!playing || impatient || now - first > (Math.abs(behind) > .1 ? 6000 : 4000)) { reveal(); return; }
      if (v.live || p.classList.contains('ad-showing')) { if (rests || now - first > 1200) reveal(); return; } // Nothing to be in step with.
      if (now - jumped < 120 || isNaN(behind)) return;
      if (Math.abs(behind) > .9 && tries < 4) {
        if (tries++) lead = Math.max(0, Math.min(1.5, lead + behind));
        jumped = now;
        pace.forget();
        run(rate);
        p.seekTo(previewAt() + lead, true);
        was = undefined;
        return;
      }
      if (film.videoHeight !== grown) [grown, since] = [film.videoHeight, now];
      const speed = rate * catchUp(behind);
      run(speed);
      if (speed !== rate) steady = 0; else steady ||= now;
      // It may begin with a coarser picture than the preview, which gets better soon.
      const sharp = grown >= previewHigh || now - since > 900;
      if (steady && now - steady > 120 && rests && sharp) reveal(true);
    }, 16); // Often, for right after a film starts its page keeps the browser busy for a third of a second.
  }

  // ---- Small, while a party watches it ----

  // Where the small picture of the party belongs, in parts of the window, as VibeCast says it again and again while the film may go there.
  let corner = null;
  /** The film that is small: 'in' on its way there, 'on', and 'out' on its way back. "alone" when nothing of this page is shown around it. */
  let tiny = null;
  const glideMs = 450, glides = `${glideMs}ms cubic-bezier(.3, .7, .1, 1)`, toward = `transform ${glides}, clip-path ${glides}`;
  const around = new CSSStyleSheet();
  around.replaceSync(`html[vibecast-small] #movie_player > :not(.html5-video-container, .ytp-caption-window-container) { display: none !important }
    #movie_player::backdrop { background: transparent } html[vibecast-small=alone] #movie_player::backdrop { background: #0b0d10 }`);
  const dress = styles => { for (const k in styles) tiny.p.style.setProperty(k, styles[k], 'important'); };
  function atCorner() {
    const w = innerWidth, h = innerHeight, fw = Math.min(w, h * 16 / 9), fh = fw * 9 / 16, x = (w - fw) / 2, y = (h - fh) / 2, s = corner.w * w / fw;
    return { transform: `translate(${corner.x * w - s * x}px, ${corner.y * h - s * y}px) scale(${s})`, 'clip-path': `inset(${y}px ${x}px)` };
  }
  /** The border goes along with it. */
  function border(moves) {
    const w = innerWidth, h = innerHeight, fw = Math.min(w, h * 16 / 9), fh = fw * 9 / 16;
    vibecastBorder.toCorner(corner, { x: (w - fw) / 2, y: (h - fh) / 2, width: fw, height: fh }, moves && glides, glideMs);
  }
  /** VibeCast shows only the corner of this page from now on, with something else around it. */
  function alone() {
    if (!tiny) return;
    tiny.alone = true;
    stopPreview();
    document.documentElement.setAttribute('vibecast-small', 'alone');
    if (host.matches(':popover-open')) host.hidePopover();
  }
  /** The film goes into the corner and plays on there. Around it is this screen, or nothing when VibeCast shows something else. False when it can't. */
  function toCorner(elsewhere = false) {
    const p = document.querySelector('#movie_player'), film = p?.querySelector('video');
    if (tiny) { if (elsewhere) alone(); return true; }
    if (busy || open || !corner || Date.now() - corner.when > 4000 || !(film?.readyState > 1) || location.pathname !== '/watch' || !p.matches('.ytp-fullscreen, :popover-open')) return false;
    remember();
    rising?.();
    showSeen();
    if (!document.adoptedStyleSheets.includes(around)) document.adoptedStyleSheets.push(around);
    tiny = { p, film, style: p.getAttribute('style'), popover: p.getAttribute('popover'), alone: elsewhere || !screen || !!window.__vibecastDirect, is: 'in' };
    opened = null;
    open = true;
    last = undefined;
    document.documentElement.setAttribute('vibecast-small', tiny.alone ? 'alone' : '');
    if (!tiny.alone) {
      stopPreview();
      all.classList.remove('away', 'cover');
      all.classList.add('still');
      host.showPopover();
      document.documentElement.setAttribute('vibecast-over', '');
      focused();
    }
    if (p.matches(':popover-open')) p.hidePopover();
    p.setAttribute('popover', 'manual');
    dress({ position: 'fixed', inset: '0', width: '100vw', height: '100vh', 'max-width': 'none', 'max-height': 'none', margin: '0', padding: '0', border: '0', overflow: 'hidden', background: '#000',
      'transform-origin': '0 0', transform: 'none', 'clip-path': 'inset(0px 0px)', transition: 'none', 'will-change': 'transform' });
    p.showPopover();
    p.getBoundingClientRect();
    border(true);
    dress({ transition: toward, ...atCorner() });
    const mine = tiny;
    setTimeout(() => { if (tiny !== mine || mine.is !== 'in') return; mine.is = 'on'; send('small', { alone: mine.alone }); }, glideMs + 20);
    return true;
  }
  /** The player is as it was before it became small. */
  function unSmall() {
    const { p, film, style, popover } = tiny;
    tiny = null;
    vibecastBorder.drop();
    film.muted = false;
    if (p.matches(':popover-open')) p.hidePopover();
    if (popover === null) p.removeAttribute('popover'); else p.setAttribute('popover', popover);
    if (style === null) p.removeAttribute('style'); else p.setAttribute('style', style);
    document.documentElement.removeAttribute('vibecast-small');
  }
  /** The small film is over here, for another one opens or the party has gone. */
  function dropSmall() {
    if (!tiny) return;
    document.querySelector('#movie_player')?.pauseVideo?.();
    unSmall();
    send('small', { gone: true });
  }
  /** Back from the corner to the whole window. */
  function grow() {
    if (!tiny) return false;
    tiny.is = 'out';
    clearTimeout(timer);
    stopPreview();
    all.classList.add('still');
    tiny.p.getBoundingClientRect();
    vibecastBorder.toWhole(glides, glideMs);
    dress({ transition: toward, transform: 'none', 'clip-path': 'inset(0px 0px)' });
    const mine = tiny;
    setTimeout(() => {
      if (tiny !== mine) return;
      unSmall();
      hide();
      window.__vibecast?.lay();
    }, glideMs + 20);
    return true;
  }

  let rising = null; // Ends the dissolve of the picture over the film.
  /** @param parts The film runs already, so its picture dissolves over it, and a preview melts into it.
   *  @param same The preview shows the same picture as the film at this moment. */
  function hide(parts = false, same = false) {
    rising?.();
    const melts = parts === true && host.matches(':popover-open') && stage.classList.contains('film') && playing;
    const up = parts === true && host.matches(':popover-open') && !stage.classList.contains('film') && poster.naturalWidth > 0;
    stopWaiting();
    open = busy = covering = failed = returning = false;
    sayLate();
    last = undefined;
    if (!up && !melts && host.matches(':popover-open')) host.hidePopover();
    if (!melts) stopPreview(); else soundOff();
    document.documentElement.removeAttribute('vibecast-over');
    all.classList.remove('away', 'cover');
    if (melts) rising = melt(same ? 160 : 450);
    if (up) rising = vibecastPart(host, all, stage, () => { rising = null; if (host.matches(':popover-open')) host.hidePopover(); });
  }

  /** The preview goes over into the film below it. Both play on. Gives back what ends that early. */
  function melt(ms) {
    let over = false;
    for (const e of [host, all]) e.classList.add('cover');
    host.style.pointerEvents = 'none';
    const away = stage.animate([{ opacity: .999 }, { opacity: 0 }], { duration: ms, fill: 'forwards' });
    const end = () => {
      if (over) return;
      over = true;
      rising = null;
      if (host.matches(':popover-open')) host.hidePopover();
      stopPreview();
      for (const e of [host, all]) e.classList.remove('cover');
      host.style.pointerEvents = '';
      away.cancel();
    };
    away.onfinish = end;
    setTimeout(end, ms + 400); // Also when the page is too busy to say so.
    return end;
  }

  /** Takes a film's sound down to nothing. Gives back what puts its volume back, for when it is paused or gone. */
  const fadeOut = vibecastFadeOut;

  /**
   * Shrinks the playing film into its card, still moving while its sound fades, and then calls what leaves its page.
   * Without a card to go back to only the sound fades first. False when the page should simply be left.
   */
  function shrink(done) {
    const p = document.querySelector('#movie_player'), film = p?.querySelector('video');
    if (busy && !open) return true; // Already leaving. A second press would go one page too far.
    if (toCorner()) return true;
    if (open || busy || !(film?.readyState > 1) || location.pathname !== '/watch') return false;
    if (!opened || item() !== opened || !p.matches('.ytp-fullscreen, :popover-open')) {
      if (film.paused) return false;
      busy = true;
      const back = fadeOut(film, 300);
      setTimeout(() => { film.pause(); back(); busy = false; done(); }, 320);
      return true;
    }
    remember();
    rising?.();
    showSeen();
    const v = opened, loud = fadeOut(film, 600), before = p.getAttribute('style'), was = p.getAttribute('popover'), w = innerWidth, h = innerHeight;
    opened = null;
    busy = open = true;
    last = v;
    stopPreview();
    all.classList.add('away', 'still');
    host.showPopover();
    document.documentElement.setAttribute('vibecast-over', '');
    // The player itself goes over this screen. Its page stays full screen until the end, because leaving that rebuilds the player.
    if (p.matches(':popover-open')) p.hidePopover();
    p.setAttribute('popover', 'manual');
    const put = styles => { for (const k in styles) p.style.setProperty(k, styles[k], 'important'); };
    // A wide screen has empty sides around the film, which are cut away.
    const fw = Math.min(w, h * 16 / 9), fh = fw * 9 / 16, x = (w - fw) / 2, y = (h - fh) / 2, s = big / fw, r = row();
    put({ position: 'fixed', inset: '0', width: '100vw', height: '100vh', 'max-width': 'none', 'max-height': 'none', margin: '0', padding: '0', border: '0', overflow: 'hidden', background: '#000',
      'transform-origin': '0 0', transform: 'none', 'clip-path': 'inset(0px 0px round 0px)', transition: 'none' });
    // The card's own picture waits above the film, entirely dissolved.
    const lid = v.image && poster.src === v.image && poster.naturalWidth > 0 ? el('div') : null;
    if (lid) {
      lid.setAttribute('style', `position: absolute; left: ${x}px; top: ${y}px; width: ${fw}px; height: ${fh}px; z-index: 2147483647`);
      p.append(lid);
    }
    p.showPopover();
    p.getBoundingClientRect();
    all.getBoundingClientRect();
    all.classList.remove('away');
    put({ transition: `transform .55s cubic-bezier(.3, .7, .1, 1), clip-path .55s cubic-bezier(.3, .7, .1, 1), opacity ${lid ? '.12s 1.24s' : '.3s .55s'}`,
      transform: `translate(${vibecastBeside() + left + r.offset + r.index * step - s * x}px, ${r.y + head - s * y}px) scale(${s})`, 'clip-path': `inset(${y}px ${x}px round ${16 / s}px)`, opacity: '0' });
    // It has landed. Its last picture stands still while the card's own one comes in over it, from the edges to the middle.
    const landed = lid && setTimeout(() => {
      film.pause();
      vibecastDissolve(poster, lid, false, 650);
    }, 600);
    let gone = false;
    const end = () => {
      if (gone) return;
      gone = true;
      film.pause();
      loud();
      lid?.remove();
      p.hidePopover();
      if (was === null) p.removeAttribute('popover'); else p.setAttribute('popover', was);
      if (before === null) p.removeAttribute('style'); else p.setAttribute('style', before);
      // Leaving the page keeps the browser busy for a moment, so a movement that has just begun gets its time first.
      setTimeout(() => {
        done();
        const since = performance.now(), wait = setInterval(() => {
          if (location.pathname === '/watch' && performance.now() - since < 3000) return;
          clearInterval(wait);
          const next = soon;
          busy = false;
          hurry = null;
          soon = '';
          last = undefined;
          if (!open) return;
          focused();
          if (next === 'Enter') key(next);
          else if (next && !back()) send('start');
        }, 50);
      }, hurried ? 260 : 0);
    };
    setTimeout(end, lid ? 1370 : 820);
    let hurried = false;
    // Any button: the film makes way, wherever it is, and the button does what it is for.
    hurry = then => {
      if (then) soon = then;
      if (hurried || gone) return;
      hurried = true;
      clearTimeout(landed);
      put({ opacity: '1' });
      p.getBoundingClientRect();
      put({ transition: 'transform .55s cubic-bezier(.3, .7, .1, 1), clip-path .55s cubic-bezier(.3, .7, .1, 1), opacity .12s', opacity: '0' });
      setTimeout(end, 130);
    };
    return true;
  }

  function appear() {
    if (open || site || vibecastAsksPerson() || /^\/(watch|shorts|live|signin|account|embed)/.test(location.pathname)) return;
    rising?.();
    if (!host.isConnected) document.documentElement.append(host);
    document.activeElement?.blur?.();
    host.showPopover();
    document.documentElement.setAttribute('vibecast-over', '');
    open = true;
    if (!screen) return;
    localStorage.removeItem(filming); // Back in the same page, with its list.
    setTimeout(() => { if (open && !busy) saveList(); }, 1000); // YouTube may still load its page anew below it.
    showSeen();
    if (opened && item() === opened) {
      // The film shrinks back into its card.
      const v = last = opened;
      poster.src = v.image || '';
      stage.classList.remove('moving', 'film');
      stageAt(true);
      stage.classList.add('on');
      all.classList.add('away');
      stage.getBoundingClientRect();
      stage.classList.add('moving');
      all.classList.remove('away');
      stageAt(false);
      timer = setTimeout(() => { if (last === v && !busy) { last = undefined; focused(); } }, 600);
    } else paint();
    opened = null;
  }

  // ---- Buttons and mouse ----

  /** Goes one step back within this screen. False when there is nowhere left. */
  function back() {
    if (covering || (busy && goal && performance.now() - began > 1500 && (failed || playing || late.classList.contains('in')))) {
      if (window.__vibecastDirect) return false; // To VibeCast's home page.
      if (!returning) goHome();
      return true;
    }
    if (hurry) { hurry('Back'); return true; }
    if (busy || tiny?.alone || tiny?.is === 'out') return true;
    if (zone === 'rail' && account.inside) { account.inside = false; railAt = 0; }
    else if (zone === 'rows' && row()?.index > 0) row().index = 0;
    else if (zone === 'rows' && at > 0) at = 0;
    else if (screen !== 'home') { show('home'); return true; }
    else return false;
    paint();
    return true;
  }

  function toRail() { zone = 'rail'; railAt = Math.max(0, shown().findIndex(m => m.id === screen)); }

  function key(k) {
    if (failed && k === 'Enter') { again(); return; }
    if (tiny?.alone || tiny?.is === 'out') return;
    if (stuck()) { impatient = true; return; }
    if (hurry) { hurry(k === 'Enter' ? k : ''); if (k === 'Enter') return; }
    all.classList.add('still');
    const r = row(), down = k === 'ArrowDown' || k === 'PageDown', up = k === 'ArrowUp' || k === 'PageUp';
    if (zone === 'rail') {
      if (k === 'Enter') { choose(); return; }
      if (up) railAt = Math.max(0, railAt - 1);
      if (down) railAt = Math.min(shown().length - 1, railAt + 1);
      if (k === 'ArrowRight') zone = rows.length ? 'rows' : 'input';
    } else if (zone === 'input') {
      const words = input.value.trim();
      if (k === 'Enter') { if (words && words !== query) { query = words; show('search'); } else askForText(); return; }
      if (down && rows.length) zone = 'rows';
      if (k === 'ArrowLeft') toRail();
    } else {
      if (k === 'Enter') { play(); return; }
      if (k === 'ArrowRight' && r) r.index = Math.max(0, Math.min(r.items.length - 1, r.index + 1));
      if (k === 'ArrowLeft') { if (r?.index > 0) r.index--; else toRail(); }
      if (down) at = Math.max(0, Math.min(rows.length - 1, at + 1));
      if (up) { if (at > 0) at--; else if (screen === 'search') zone = 'input'; }
    }
    paint();
  }

  // This script is added before the one for other pages, so it sees each button first.
  addEventListener('keydown', e => {
    if (!open) return;
    e.stopImmediatePropagation();
    const typing = root.activeElement === input, goBack = /^(Backspace|BrowserBack|GoBack)$/.test(e.key);
    if (typing && ((e.key === 'Backspace' && input.value) || (e.key === 'ArrowLeft' && input.selectionStart > 0) || (e.key === 'ArrowRight' && input.selectionEnd < input.value.length))) return;
    if (goBack) { e.preventDefault(); if (!e.repeat && !back()) send('start'); }
    else if (/^(Arrow(Up|Down|Left|Right)|Page(Up|Down)|Enter)$/.test(e.key)) { e.preventDefault(); if (e.key !== 'Enter' || !e.repeat) key(e.key); }
    else if (!typing && e.key.length === 1 && e.key !== ' ' && !e.ctrlKey && !e.altKey && !e.metaKey && !busy) {
      // Typing anywhere starts a search. The letter itself lands in the field, which has the focus by then.
      query = input.value = '';
      show('search');
    }
  }, true);
  for (const what of ['keyup', 'keypress']) addEventListener(what, e => { if (open) e.stopImmediatePropagation(); }, true);

  let idle;
  host.addEventListener('pointermove', e => {
    if (!moved(e)) return;
    all.classList.remove('still');
    clearTimeout(idle);
    idle = setTimeout(() => all.classList.add('still'), 3000);
    if (zone === 'rail' && e.clientX > 330 + vibecastBeside()) { zone = 'rows'; paint(true); }
  });
  input.onpointerdown = () => { zone = 'input'; paint(true); };
  host.addEventListener('wheel', e => {
    e.preventDefault();
    if (stuck()) return;
    pointing.turned(e);
    const { by, across } = wheel(e);
    if (!by) return;
    hurry?.();
    all.classList.remove('still');
    zone = 'rows';
    if (across) { const r = row(); if (r) r.index = Math.max(0, Math.min(r.items.length - 1, r.index + by)); }
    else at = Math.max(0, Math.min(rows.length - 1, at + by));
    paint();
  }, { passive: false });

  // What the app asks of the page comes here first while this screen is open.
  addEventListener('vibecast', e => {
    const what = e.detail;
    if (!open) { if (what === 'wake' && !busy) { if (site && !nothing.lately()) location.reload(); else begin(); } return; } // Should the website ever have been left in sight.
    if (what === 'back' && !back()) return;
    e.preventDefault();
    if (what === 'hold' || what === 'pause') { held = true; if (!busy) { last = undefined; stopPreview(); } }
    if (what === 'release' || what === 'wake') { held = false; if (!busy) focused(); }
    if (what === 'toggle') { if (failed) again(); else play(); }
  });

  // ---- Start ----

  const spoken = 'vibecast-search';
  const inStep = vibecastInStep({ film: () => document.querySelector('#movie_player video'), at: () => 0, key: () => location.search });
  // While phones cast to this screen, the app asks every second. It hears at once when something happens to the film, and says whether the queue of a phone goes on after it.
  let castUntil = 0, castMore = false;
  const casts = () => performance.now() < castUntil;
  for (const what of ['play', 'pause', 'seeked', 'ended', 'playing']) document.addEventListener(what, e => { if (casts() && e.target.closest?.('#movie_player')) send('cast'); }, true);
  Object.defineProperty(window, '__vibecastTv', { value: Object.freeze({
    get open() { return open; },
    get covering() { return covering; },
    /** It said that the video can't play, which somebody has to see. */
    get stuck() { return failed; },
    /** A film is in front or on its way, and not the list. */
    get atFilm() { return !returning && !tiny && (covering || (busy && !!opened) || (!open && isFilm(location.pathname))); },
    leave,
    /** Somebody loads the page again to see new titles. */
    forget() { if (open && !busy) { unwanted = true; localStorage.removeItem(listed); localStorage.removeItem(filming); } },
    shrink,
    goOn,
    get small() { return !!tiny; },
    toCorner,
    grow,
    dropSmall,
    alone,
    framed: vibecastBorder.set,
    /** For words that were spoken. Says whether it is done, or will be once the first page is open. */
    search(words) {
      if (open && !busy) { query = input.value = words; show('search'); return 'done'; }
      try { sessionStorage.setItem(spoken, words); } catch { return ''; }
      return 'home';
    },
    /** For watching together: the film that is on and where it is, in milliseconds, or null without one. */
    /** @param inCorner The one in the corner is meant. @param to Where the corner is, or null when the film should not go there. */
    now(inCorner = false, to) {
      if (to !== undefined) { corner = to && { ...to, when: Date.now() }; if (corner && tiny && tiny.is !== 'out') { border(tiny.is !== 'on'); dress({ transition: tiny.is === 'on' ? 'none' : toward, ...atCorner() }); } }
      const there = !!tiny && tiny.is !== 'out';
      if (there !== inCorner) return null;
      const p = document.querySelector('#movie_player'), v = p?.querySelector('video'), about = p?.getVideoData?.();
      if (!v || (open && !tiny) || location.pathname !== '/watch' || !about?.video_id) return null;
      const state = p.getPlayerState(), live = !!about.isLive;
      return { url: new URL(watchUrl(about.video_id), location.href).href, title: about.title || '', by: about.author || '', image: `https://i.ytimg.com/vi/${about.video_id}/hq720.jpg`, at: Math.round(p.getCurrentTime() * 1000), length: live ? 0 : Math.round(p.getDuration() * 1000),
        paused: v.paused, ad: p.classList.contains('ad-showing'), paces: !p.classList.contains('ad-showing') && inStep.paces(), busy: p.classList.contains('ad-showing') || v.seeking || state === 3 || state === -1, goes: v.seeking && !p.classList.contains('ad-showing'), ended: state === 0, seek: !live };
    },
    /** For the phones that cast to this screen: the film that is on. @param more Another one follows it, from the queue of a phone. */
    cast(more) { [castUntil, castMore] = [performance.now() + 5000, more]; return this.now(); },
    get follows() { return casts() && castMore; },
    put(paused, ms) {
      const p = document.querySelector('#movie_player');
      if (!p?.seekTo || p.classList.contains('ad-showing')) return;
      inStep.pace(0);
      if (ms != null && Math.abs(p.getCurrentTime() * 1000 - ms) > 250) p.seekTo(ms / 1000, true);
      if (paused) p.pauseVideo(); else p.playVideo();
    },
    pace: by => { if (!document.querySelector('#movie_player')?.classList.contains('ad-showing')) inStep.pace(by); },
    controls: () => window.__vibecastWatch?.controls() ?? null,
    choose: (name, option) => window.__vibecastWatch?.choose(name, option) ?? false,
    script: () => window.__vibecastWatch?.script() ?? null,
    /** What is highlighted, here or in the row under a playing film, to put it into a queue. */
    chosen() { const v = open ? !busy && item() : window.__vibecastWatch?.chosen?.(); return v?.id?.length === 11 ? { url: new URL(watchUrl(v.id), location.href).href, title: v.title || '', image: `https://i.ytimg.com/vi/${v.id}/hq720.jpg` } : null; },
    kit: { el, set, text, find, read, post, icon, go, seenOf, marksOf, startOf, signedIn, signIn, askFor, goFrom }, // For watch.js, the screen over a playing film.
    describe: () => JSON.stringify({ swap, open, site, screen, zone, at, top, index: row()?.index, rows: rows.map(r => `${r.name}:${r.items.length}`), title: item()?.title, wanted, playing, seconds, previewAt: previewAt(), sound, busy, state, covering, late: late.classList.contains('in') ? late.innerText : '' }),
  }) });
  function begin() {
    appear();
    if (!open || screen) return;
    const start = () => {
      if (screen) return;
      home = location.pathname === '/' && window.ytInitialData ? read(window.ytInitialData) : null;
      let words = '';
      try { words = sessionStorage.getItem(spoken) || ''; sessionStorage.removeItem(spoken); } catch { /* Starts at home. */ }
      const list = listAfterFilm(person(), isFilm(location.pathname));
      const how = performance.getEntriesByType('navigation')[0]?.type || 'navigate';
      if (words) { query = input.value = words; show('search'); }
      else if (list) {
        for (const old of list.screens) {
          query = input.value = old.query || '';
          show(old.screen, old);
        }
        // Behind a film it has the card that the film goes back to.
        if (covering && goal && !opened && item()?.id === new URLSearchParams(location.search).get('v')) { opened = item(); goal.image ||= opened.image; poster.src ||= opened.image || ''; }
        note(`the page loaded anew (${how}), the list was kept`);
      } else {
        if (keptList()) note(`the page loaded anew (${how}), with a new list: the last one is ${Math.round((Date.now() - keptList().when) / 60000)} minutes old${keptList().who === person() ? '' : ', of another account'}`);
        show('home');
      }
    };
    if (document.readyState !== 'loading') { start(); return; }
    addEventListener('DOMContentLoaded', start, { once: true });
    // A kept list needs nothing of the page but whose it is, which is known long before the page is complete.
    if (sessionStorage.getItem(spoken)) return;
    const early = setInterval(() => {
      if (screen || document.readyState !== 'loading') clearInterval(early);
      else if (config('INNERTUBE_CONTEXT') && config('LOGGED_IN') !== undefined && keptList()?.who === person()) { clearInterval(early); start(); }
    }, 30);
  }
  if (document.documentElement) { cover(); begin(); }
  else new MutationObserver((_, o) => { if (document.documentElement) { o.disconnect(); cover(); begin(); } }).observe(document, { childList: true });
  // Whatever led here, the website is not left in sight: this screen comes back over its pages, and a film fills the window again.
  let bare = 0, inSight = Date.now();
  addEventListener('pagehide', () => { if (open && !busy && !isFilm(location.pathname)) saveList(inSight); }); // VibeCast may be opening a film itself.
  setInterval(() => {
    if (isFilm(location.pathname)) { if (filmGoesOn() && kept && fresh(kept.when)) kept.when = Date.now(); } // The home page behind a search doesn't age during a film either.
    else if (open) inSight = Date.now();
    if (open && !busy && vibecastAsksPerson()) hide();
    const seen = !open && !busy;
    if (seen) begin();
    bare = seen && isFilm(location.pathname) && document.querySelector('#movie_player video')?.readyState > 2 && !document.querySelector('ytd-consent-bump-v2-lightbox') ? bare + 1 : 0;
    if (bare > 1) window.__vibecast?.lay(); // Not at once, for it may just be leaving.
  }, 1000);
  for (const what of ['yt-navigate-finish', 'popstate']) addEventListener(what, () => setTimeout(() => { if (returning && !isFilm(location.pathname)) settle(); else if (!open && !busy) begin(); }), true);
})();
