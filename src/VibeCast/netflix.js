// What the living-room screen shows for Netflix: its own rows for this profile, with descriptions, seasons, My List and search.
if (window === window.top && location.hostname === 'www.netflix.com' && !window.__vibecastTv) {
  // A title of VibeCast's home page whose own page is wanted, see WebPlace.Page. Netflix's own script never gets to see that.
  const leads = location.pathname === '/browse' && new URLSearchParams(location.search).get('vibecast'), given = new URLSearchParams(location.hash.slice(1));
  if (leads) history.replaceState(null, '', '/browse');
  const opensAt = (leads === 'series' || leads === 'film') && +given.get('id') ? { screen: leads, arg: { id: +given.get('id'), title: given.get('title') || '', words: '', wide: given.get('image') || undefined, begun: true, unsure: true } } : null;
  vibecastWatcher?.detour(path => path.startsWith('/watch/'), '/browse');
  // Netflix names its questions by a number that changes with every version of the site. The page itself shows how it asks:
  // its requests are noted here, and the numbers of the questions it has not asked yet are read from its own script.
  const wanted = ['FetchMoreSections', 'SearchPageQueryResults', 'MiniModalQuery', 'VideoDetailsModalSimilars', 'PreviewModalEpisodeSelector', 'PreviewModalEpisodeSelectorSeasonEpisodes'];
  const store = 'vibecast-netflix', asked = {};
  let known = {}, manner, arrived;
  try { known = JSON.parse(localStorage.getItem(store)) || {}; } catch { /* Read again below. */ }
  const first = new Promise(r => arrived = r), late = (ms, what) => new Promise((_, no) => setTimeout(no, ms, new Error(what)));
  const realFetch = window.fetch, remember = () => { try { localStorage.setItem(store, JSON.stringify(known)); } catch { /* It is read again next time. */ } };
  window.fetch = function (what, options) {
    try {
      if (typeof options?.body === 'string' && new URL(what?.url || what, location.href).pathname === '/graphql') {
        const q = JSON.parse(options.body);
        if (q.operationName && q.extensions?.persistedQuery) {
          asked[q.operationName] = q;
          const fresh = !manner;
          manner = { headers: Object.fromEntries(new Headers(options.headers)), version: q.extensions.persistedQuery.version };
          // Kept, so that the next time this screen can ask at once, seconds before the page does. Nothing about the person is in it.
          if (fresh) { known.manner = manner; remember(); }
          arrived();
        }
      }
    } catch { /* Not one of those. */ }
    return realFetch.apply(this, arguments);
  };

  let reading;
  async function numberOf(name) {
    if (asked[name]) return asked[name].extensions.persistedQuery.id;
    const src = [...document.scripts].map(s => s.src).find(s => /akiraClient/.test(s));
    if (known.src !== src || !known.ids?.[name]) await (reading ??= (async () => {
      const text = await (await realFetch(src)).text(), ids = {};
      for (const n of wanted) ids[n] = text.match(new RegExp(`\\b${n}Document=\\{__meta__:\\{q:"([\\w-]+)"`))?.[1];
      known = { ...known, src, ids };
      remember();
    })());
    if (!known.ids[name]) throw new Error(`Netflix has no ${name} any more`);
    return known.ids[name];
  }
  let renewed = false, quiet = 0, refusals = 0;
  async function ask(name, variables) {
    const kept = !manner && known.manner;
    try {
      if (!manner && !kept) await Promise.race([first, late(12000, 'Netflix did not start')]);
      return await askAs(kept || manner, name, variables);
    } catch (e) {
      // What was kept may belong to an older version of the site, whose script has the same address as the new one. It is read again, once.
      if ((!kept && renewed) || Date.now() < quiet) throw e;
      if (!manner) await Promise.race([first, late(12000, 'Netflix did not start')]);
      if (!renewed) { renewed = true; reading = null; known = { manner }; }
      return askAs(manner, name, variables);
    }
  }
  /** Refused, or not reached at all. When that goes on, nothing more is asked for a while, instead of one row after the other. */
  function refused(at) {
    if (at !== 429 && ++refusals <= 2) return;
    quiet = Date.now() + 120000;
    try { localStorage.setItem('vibecast-refused', Date.now()); } catch { /* Then only this page knows. */ }
  }
  async function askAs(manner, name, variables) {
    if (Date.now() < quiet) throw new Error('Netflix wants a pause');
    const id = await numberOf(name);
    const r = await realFetch('/graphql', {
      method: 'POST',
      headers: { ...manner.headers, 'x-netflix.context.operation-name': name, 'x-netflix.request.id': crypto.randomUUID().replaceAll('-', '') },
      body: JSON.stringify({ operationName: name, variables, extensions: { persistedQuery: { id, version: manner.version } } }),
    }).catch(e => { refused(0); throw e; });
    if (r.status === 429 || r.status === 403) refused(r.status); else refusals = 0;
    if (!r.ok) throw new Error(`Netflix answered ${r.status}`);
    const a = await r.json();
    if (!a.data) throw new Error(a.errors?.[0]?.message || 'Netflix had no answer');
    return a.data;
  }

  const send = (vibecast, more) => window.chrome?.webview?.postMessage({ vibecast, ...more });
  const place = (id, title, detail, image, at, length) => ({ id: String(id), title, detail: detail || '', image, at: at || 0, length: length || 0 });

  /** Which episode, written as the home page writes those of Plex. */
  const which = (season, number, title) => [season && `S${season}`, `E${number}`, title !== `Episode ${number}` && title].filter(Boolean).join(' · ');

  // ---- Pages ----

  /** What a page of the site holds. Netflix writes it into the page, as one table in which the parts refer to each other. */
  async function table(path) {
    if (path === '/browse' && location.pathname === path) {
      for (let i = 0; i < 200 && document.readyState === 'loading' && !window.netflix?.reactContext?.models?.graphql?.data; i++) await new Promise(r => setTimeout(r, 50));
      const here = window.netflix?.reactContext?.models?.graphql?.data;
      if (here && Object.values(here).some(o => /Page$/.test(o?.__typename) && part(o, 'sections'))) return here;
    }
    const html = await (await realFetch(path)).text(), found = html.match(/reactContext\.models\.graphql\s*=\s*JSON\.parse\('((?:[^'\\]|\\[\s\S])*)'\)/);
    if (!found) throw new Error('Netflix wrote this page in another way');
    const plain = { n: '\n', r: '\r', t: '\t', b: '\b', f: '\f', v: '\v' };
    return JSON.parse(found[1].replace(/\\(?:x([\da-f]{2})|u([\da-f]{4})|([\s\S]))/gi, (_, x, u, c) => x || u ? String.fromCharCode(parseInt(x || u, 16)) : plain[c] ?? c)).data;
  }
  const part = (o, name) => { for (const k in o) if (k === name || k.startsWith(name + '(')) return o[k]; };
  function section(s, at = o => o) {
    const list = [];
    for (const e of s.entities?.edges || []) {
      const t = at(e.node), v = at(t?.unifiedEntity);
      if (v?.videoId && /^(Movie|Show|Episode|Supplemental)$/.test(v.__typename)) list.push({ id: v.videoId, title: t.displayString, kind: v.__typename });
    }
    const going = /ContinueWatching/.test(at(s.entities?.edges?.[0]?.node)?.__typename);
    // Netflix marks only the first of the two. The other is known by its name.
    return { id: s.id, name: s.displayString, going, seen: going || /^(watch (it )?again|recently watched)\b/i.test(s.displayString || ''), list, total: s.entities?.totalCount || 0 };
  }

  /** A page as rows that are fetched when they are needed. */
  function page(path, going = true) {
    let p, growing;
    const start = table(path).then(d => {
      const at = o => o?.__ref ? d[o.__ref] : o;
      const top = Object.values(d).find(o => /Page$/.test(o?.__typename) && part(o, 'sections')) || Object.values(d.ROOT_QUERY || {}).map(at).find(o => part(o, 'sections'));
      if (!top) throw new Error('Netflix has no rows here');
      const all = part(top, 'sections');
      p = { id: top.id, rows: all.edges.map(e => section(at(e.node), at)), next: all.pageInfo?.hasNextPage ? all.pageInfo.endCursor : null };
    });
    start.catch(() => {}); // Each row reports it when its turn comes.
    async function more(after, rows, each) {
      const like = await sectionsQuestion(), d = await ask('FetchMoreSections', { ...like, pageId: p.id, sectionsAfterCursor: after, sectionCount: rows, carouselPageSize: each });
      return Object.values(d).find(o => o?.sections).sections;
    }
    const grow = () => growing ??= more(p.next, 8, 40).then(s => { p.rows.push(...s.edges.map(e => section(e.node))); p.next = s.pageInfo?.hasNextPage && s.edges.length ? s.pageInfo.endCursor : null; }).finally(() => growing = null);
    let longer;
    // What is half-watched goes to the home page of VibeCast too, whether or not this screen gets to that row.
    if (path === '/browse' && going) start.then(async () => {
      const s = p.rows.find(s => s.going);
      if (s) send('places', { list: (await films(s.list.slice(0, 12), true)).map(v => ({ ...place(v.id, v.title, v.now, v.wide || v.image, v.at, v.long), series: v.from?.kind === 'Show' })) });
    }).catch(e => console.warn('VibeCast', e));
    return {
      async row(i) {
        await start;
        while (i >= p.rows.length && p.next) await grow();
        const s = p.rows[i];
        if (!s?.list.length || (s.going && !going)) return { items: [] };
        const rest = s.list.length < s.total && s.id;
        // The page brings the beginning of its first rows. What follows comes for all of them at once.
        const items = async list => { const found = await films(list, s.going); return s.seen ? found.map(v => ({ ...v, rate: null })) : found; }; // What was watched needs no rating.
        return { name: s.name, items: await items(s.list), more: rest ? async () => {
          const all = await (longer ??= more(null, 8, 60)), same = all.edges.map(e => section(e.node)).find(o => o.id === s.id);
          return { items: same ? await items(same.list.slice(s.list.length)) : [] };
        } : null };
      },
    };
  }
  /** Rows of results, asked for as the site's own search page does. */
  async function search(term) {
    const films = { base: { canHandleEntityKinds: ['MOVIE', 'SHOW', 'EPISODE', 'SEASON', 'SUPPLEMENTAL', 'SPORT_EVENT'] } };
    const room = (names, most) => ({ base: { capabilitiesByEntityTreatment: Object.fromEntries(names.map(n => [n, films])), maxTotalEntities: most } });
    const options = { pageCapabilities: { base: { canHandlePlayingCloudGames: false, capabilitiesBySection: {
      pinotCarousel: { base: { capabilitiesBySectionTreatment: { pinotEmpty: {}, pinotStandard: room(['pinotStandardBoxshot', 'pinotRankedBoxshot', 'pinotContinueWatching'], 150) } } },
      pinotGallery: { base: { capabilitiesBySectionTreatment: { pinotStandard: room(['pinotStandardBoxshot'], 300) } } },
    }, maxTotalSections: 24 }, canHandleComplexSectionId: true, canSupportPreLaunchGames: false }, session: { id: crypto.randomUUID() } };
    const sizes = Object.fromEntries(Object.entries(await sectionsQuestion()).filter(([k]) => /^imageParams/.test(k)));
    const d = await ask('SearchPageQueryResults', { ...sizes, enableTheming: false, includeSearchDestinationCards: false, fetchHighResCards: false, channelsCardV2Enabled: false, loceEnabled: true, includeEntryPointSectionBackground: false,
      carouselPageSize: 40, carouselAfterCursor: null, carouselVersion: null, pageSize: 48, options, searchTerm: term, endCursor: null, eddEnabled: false });
    const rows = (Object.values(d).find(o => o?.sections)?.sections.edges || []).map(e => section(e.node)).filter(s => s.list.length);
    // One long list fills the screen better as several rows.
    return rows.flatMap(s => ['', 'More results', 'And more', 'Even more'].map((name, i) => ({ name: name || s.name, list: s.list.slice(i * 12, i < 3 ? i * 12 + 12 : undefined) })).filter(r => r.list.length));
  }
  /** How the site asks for more rows, with all its picture sizes. It does so once its page is scrolled, which happens out of sight. */
  async function sectionsQuestion() {
    try { asked.FetchMoreSections ??= JSON.parse(localStorage.getItem(store + '-rows')); } catch { /* Seen again below. */ }
    for (let i = 0; i < 60 && !asked.FetchMoreSections; i++) { scrollTo(0, document.documentElement.scrollHeight); await new Promise(r => setTimeout(r, 150)); }
    scrollTo(0, 0); // Where the clip of the banner is.
    if (!asked.FetchMoreSections) throw new Error('Netflix did not ask for more rows');
    const q = asked.FetchMoreSections;
    // Its number belongs to this version of the site, so only the rest is kept.
    try { localStorage.setItem(store + '-rows', JSON.stringify({ variables: q.variables })); } catch { /* As above. */ }
    if (!q.extensions) delete asked.FetchMoreSections;
    return q.variables;
  }

  // ---- Films and series ----

  const minutes = s => { const m = Math.round(s / 60); return m >= 60 ? `${Math.floor(m / 60)} h ${m % 60} min` : `${m} min`; };
  const badge = { VIDEO_DOLBY_VISION: 'Dolby Vision', AUDIO_DOLBY_ATMOS: 'Atmos' };
  /**
   * Netflix keeps where somebody stopped, not whether that was the end, and goes on to the next episode as the credits begin. Those take
   * longer in some series, which counts once a later episode was begun.
   */
  function progress(b, long, later = false) {
    const left = long - b?.position, credits = Math.min(later ? 270 : 150, long * .35);
    return vibecastProgress(b?.position, long, b?.position > 0 && (left <= credits || left <= long * .08));
  }
  /** What tells a title apart from others of its name, to find its ratings. The year of a series is that of its newest season. */
  const rating = (title, series, year, seconds, seasons = '') => ({
    title, series, year: year || 0, minutes: Math.round((seconds || 0) / 60), seasons: +seasons.match(/^(\d+) (?:Season|Part|Volume|Collection|Chapter|Book)/)?.[1] || (/Limited|Episode/.test(seasons) ? 1 : 0),
    episodes: +seasons.match(/^(\d+) Episodes?/)?.[1] || 0,
  });
  // Netflix asks separately for the personal recommendation and the usual title messages.
  function tagline(v) {
    const liked = v.mostLikedMessages?.find(m => m?.typedClassification === 'MOST_LIKED' && m.tagline?.trim());
    return liked?.tagline.trim() || v.taglineMessages?.find(m => m?.tagline?.trim())?.tagline.trim() || '';
  }
  const description = (note, words) => [note, words].filter(Boolean).join(' · ');
  async function films(list, going = false) {
    const ids = [...new Set(list.map(v => v.id))];
    const soft = p => p.catch(e => { console.warn('VibeCast', e); return []; });
    const [looks, details] = await Promise.all([
      soft(ask('MiniModalQuery', { ...(asked.MiniModalQuery?.variables || miniModal), artworkContext: {}, unifiedEntityIds: ids.map(i => 'Video:' + i) }).then(d => d.unifiedEntities)),
      soft(ask('VideoDetailsModalSimilars', { enableEntityCapabilityStates: false, provideCanonicalEntityView: true, artworkContext: {}, ids: ids.map(String), isKids: false, opaqueImageFormat: 'WEBP' }).then(d => d.entities)),
    ]);
    const find = (all, id) => all.find(o => o?.videoId === id) || {};
    return ids.map(id => {
      const a = find(looks, id), b = find(details, id), show = (a.__typename || b.__typename) === 'Show', title = a.title || b.title || list.find(v => v.id === id).title;
      const words = b.contextualSynopsis?.text || '', note = tagline(a), text = description(note, words);
      const now = a.currentEpisode || b.currentEpisode, long = a.runtimeSec || a.displayRuntimeSec || b.displayRuntimeSec;
      if (!title || a.isPlayable === false) return null;
      const wide = a.storyArt?.url || a.boxartHighRes?.url || b.boxart?.url, kind = a.__typename || b.__typename || list.find(v => v.id === id).kind;
      return {
        id: String(id), title, words, tagline: note, rate: rating(title, show, a.latestYear || b.latestYear, show ? now?.runtimeSec || now?.displayRuntimeSec : long, b.numSeasonsLabel || a.numSeasonsLabel), image: a.boxartHighRes?.url || a.boxart?.url || b.boxart?.url, wide,
        about: [a.latestYear || b.latestYear, show ? b.numSeasonsLabel : long && minutes(long), (a.contentAdvisory || b.contentAdvisory)?.certificationValue, ...(a.playbackBadges || b.playbackBadges || []).map(x => badge[x]).filter(Boolean)].filter(Boolean).join(' · '),
        at: (show ? now : a.bookmark ? a : b)?.bookmark?.position, long: show ? now?.runtimeSec || now?.displayRuntimeSec : long, now: show && now?.number ? which(now.parentSeason?.number, now.number, now.title) : '',
        ...show ? going ? progress(now?.bookmark, now?.runtimeSec || now?.displayRuntimeSec) : {} : progress(a.bookmark || b.bookmark, long), current: show && now ? { ...b.currentEpisode, ...a.currentEpisode, parentSeason: { ...b.currentEpisode?.parentSeason, ...a.currentEpisode?.parentSeason } } : null,
        from: /^(Movie|Show|Episode)$/.test(kind) ? { kind, now: show && now?.videoId || id, arg: { id, title, words: text, wide, begun: true } } : null, // For the page about it.
        // What was begun goes on at once. Other series show their episodes first.
        ...(show && !going ? { enter: 'series', arg: { id, title, words: text, wide, begun: !!now?.bookmark?.position, now: now?.videoId } } : { url: '/watch/' + (show && now?.videoId || id) }), // The episode and not the series, so that a party has the same one everywhere.
      };
    }).filter(Boolean);
  }
  const miniModal = {
    enableEntityCapabilityStates: false, provideCanonicalEntityView: false, loceEnabled: true, includeUnlockButton: false, minimizeUnlockButtonEvidence: true, includeTitleVariants: false, opaqueImageFormat: 'WEBP', transparentImageFormat: 'WEBP',
    videoMerchEnabled: true, fetchPromoVideoOverride: false, hasPromoVideoOverride: false, promoVideoId: 0, videoMerchContext: 'BROWSE', isLiveEpisodic: false, includeCroppedLogo: false, textEvidenceUiContext: 'BOB',
  };
  const seasonsOf = async id => ((await ask('PreviewModalEpisodeSelector', { showId: id, seasonCount: 60 })).videos?.[0]?.seasons?.edges || []).map(e => e.node);
  const episodesOf = async id => ((await ask('PreviewModalEpisodeSelectorSeasonEpisodes', { enableEntityCapabilityStates: false, provideCanonicalEntityView: true, includeEntitlementLock: true, seasonId: id, count: 100, opaqueImageFormat: 'WEBP', artworkContext: {} })).videos?.[0]?.episodes?.edges || []).map(e => e.node);
  const begun = b => b?.position > 60;
  const episode = (o, i, all) => ({
    id: String(o.videoId), title: o.title, words: o.contextualSynopsis?.text || '', about: `Episode ${o.number}`, number: o.number, image: o.artwork?.url, wide: o.artwork?.url,
    length: o.runtimeSec ? minutes(o.runtimeSec) : '', ...progress(o.bookmark, o.runtimeSec, all.slice(i + 1).some(e => begun(e.bookmark))), url: '/watch/' + o.videoId,
  });
  /** Where the episode that Netflix would go on with is among the rows of its series, or null when that was never begun. */
  async function nextOf(id, seasons) {
    const [all, now] = await Promise.all([seasons, films([{ id: +id }]).then(f => f[0]?.current)]), mine = now?.parentSeason?.videoId;
    if (!now?.videoId) return null;
    const known = all.findIndex(s => s.videoId === mine), order = known >= 0 ? [known] : all.map((s, i) => i).slice(0, 12);
    for (const i of order) {
      const at = (await episodesOf(all[i].videoId)).findIndex(e => e.videoId === now.videoId);
      if (at >= 0) return i || at || now.bookmark?.position > 0 ? { key: `#${i + 1}`, id: String(now.videoId) } : null;
    }
    return null;
  }

  /**
   * What the theme of a title is made of, from the page about it that Netflix shows to everybody. That one has its logo and its large picture,
   * and is asked for without saying who asks.
   */
  const publicPage = (() => {
    let known = null;
    return id => {
      if (known?.id !== id) known = { id, page: realFetch('/title/' + id, { credentials: 'omit' }).then(async r => { if (!r.ok) throw new Error(`Netflix answered ${r.status}`); return new DOMParser().parseFromString(await r.text(), 'text/html'); }) };
      return known.page;
    };
  })();
  async function looks(_, { id, wide }) {
    const d = await publicPage(id).catch(e => { console.warn('VibeCast', e); return null; }), images = [...d?.querySelectorAll('[data-uia="hero"] img') || []].map(i => i.src);
    const words = (d?.querySelector('[data-uia="more-details"]')?.textContent.split('Genres')[1] || '').split('This show is')[0];
    const facts = [...d?.querySelector('[data-uia="metadata"]')?.querySelectorAll('li, span') || []].filter(e => !e.children.length).map(e => e.textContent.replace(/[\u2068\u2069]/g, '').trim()).filter(t => t && t.length < 22 && !/:$/.test(t));
    const kinds = { horror: /Horror/, romance: /Romantic|Romance/, music: /Music|Kids/, nature: /Nature/, 'sci-fi': /Sci-Fi/, sports: /Sports/, fantasy: /Fantasy|Anime/, comedy: /Comed/, action: /Action|Thriller|Crime/ };
    const hero = images[0] || wide;
    return { hero, logo: images[2], facts: [...new Set(facts)].slice(0, 4), genres: Object.keys(kinds).filter(k => kinds[k].test(words)), colours: [hero && hero + (hero.includes('?') ? '&' : '?') + 'vc=1'] }; // The copy already in the cache came without leave to read it.
  }

  // ---- Over a playing film ----

  const watched = () => +(location.pathname.match(/\/watch\/(\d+)/)?.[1] || 0);
  /**
   * The number of the film its player really has. The address can be ahead of it: led from one film to the next, the player keeps the first.
   * One that gets the next episode ready has both, and then the address is right.
   */
  function playing() {
    const here = watched();
    try {
      const all = window.netflix.appContext.state.playerApp.getAPI().videoPlayer;
      const has = all.getAllPlayerSessionIds().filter(i => i.startsWith('watch')).map(i => +all.getVideoPlayerBySessionId(i)?.getMovieId?.()).filter(Boolean);
      return !has.length || has.includes(here) ? here : has.at(-1);
    } catch { return here; }
  }
  function player() {
    try {
      const all = window.netflix.appContext.state.playerApp.getAPI().videoPlayer, id = all.getAllPlayerSessionIds().filter(i => i.startsWith('watch')).at(-1);
      return id ? all.getVideoPlayerBySessionId(id) : null;
    } catch { return null; }
  }
  // Netflix's player keeps a small picture of every few seconds of the film, as JPEG bytes, for its own timeline.
  const frames = new Map();
  /** The picture nearest a place in the film, or null while the player has not loaded those yet. */
  function picture(seconds) {
    const p = player(), f = p?.getTrickPlayFrame?.(Math.round(seconds * 1000));
    if (!f?.image?.length) return null;
    const key = `${p.getMovieId?.()}:${f.time}`;
    let url = frames.get(key);
    if (!url) {
      frames.set(key, url = URL.createObjectURL(new Blob([f.image], { type: 'image/jpeg' })));
      // The oldest go. One already on the screen stays there.
      for (const [k, u] of frames) { if (frames.size <= 80) break; frames.delete(k); URL.revokeObjectURL(u); }
    }
    return { url, width: f.width * (f.pixelAspectWidth || 1) / (f.pixelAspectHeight || 1), height: f.height };
  }
  /** Everything about a film, or about the series of an episode, with all its episodes. The number of the series itself works too. */
  const metadata = id => realFetch(`/nq/website/memberapi/release/metadata?movieid=${id}`).then(r => { if (!r.ok) throw new Error(`Netflix answered ${r.status}`); return r.json(); });
  /** The page of this screen for that, with the episode of this number in focus. */
  function pageFor(v, id) {
    const season = v.seasons?.find(s => s.episodes.some(e => e.episodeId === id || e.id === id)), key = season && `#${v.seasons.indexOf(season) + 1}`;
    return {
      screen: v.seasons?.length ? 'series' : 'film', arg: { id: v.id || id, title: v.title, words: description(tagline(v), v.synopsis), wide: (v.storyart || v.artwork || v.boxart)?.[0]?.url, begun: true },
      place: season ? { key, places: { [key]: String(id) } } : {},
    };
  }
  /** The page about a title of a row. A series is known already, so it is not waited for long where its episode is. */
  async function pageOf({ kind, now, arg }) {
    if (kind === 'Movie') return { screen: 'film', arg, place: {} };
    const whole = metadata(now).then(a => pageFor(a.video, now));
    if (kind === 'Episode') return whole;
    const found = await Promise.race([whole, late(3000, 'Netflix took too long')]).catch(e => { console.warn('VibeCast', e); return null; });
    return { screen: 'series', arg, place: found?.place || {} };
  }
  let facts = null, loading = null;
  /** Title, description and episodes, as Netflix's player gets them. */
  async function now() {
    const id = player()?.getMovieId?.() || watched();
    if (facts?.id !== id) {
      if (loading?.id !== id) loading = { id, answer: metadata(id) };
      facts = { id, video: (await loading.answer).video };
    }
    const v = facts.video, season = v?.seasons?.find(s => s.episodes.some(e => e.episodeId === id || e.id === id));
    return { id, video: v, season, episode: season?.episodes.find(e => e.episodeId === id || e.id === id) };
  }
  if (watched()) now().catch(() => {}); // Ready before the buttons are asked for.
  /** Tells the home page where the film is. A series goes by its own number, which Netflix goes on with at the right episode. */
  async function tell() {
    const p = watched() && player(), at = p?.getCurrentTime?.() / 1000, long = p?.getDuration?.() / 1000, id = p?.getMovieId?.();
    if (!(at > 20) || !(long > 0)) return;
    const f = await now().catch(() => null);
    if (f?.id !== id || !f.video) return;
    const v = f.video, e = v.seasons?.flatMap(s => s.episodes).find(e => (e.episodeId || e.id) === id), art = (e?.stills || v.storyart || v.artwork || v.boxart)?.[0]?.url;
    send('place', { ...place(v.id || id, v.title, e ? which(v.seasons.find(s => s.episodes.includes(e)).seq, e.seq, e.title) : '', art, at, long), series: !!v.seasons?.length, done: !e && long - at < Math.min(300, long * .05) });
  }
  // ---- What was watched, for VibeCast's suggestions on this PC ----

  const seenPart = 50;
  let toldSeen = false;
  /** A part of the list on Netflix's own page "Viewing activity", for the profile that is used. */
  async function activity(guid, at) {
    const call = new URLSearchParams({ method: 'call', callPath: JSON.stringify(['aui', 'viewingActivity', at, seenPart]), falcor_server: '0.1.0' });
    const r = await realFetch(`/api/aui/pathEvaluator/web/%5E2.0.0?${call}`, {
      method: 'POST', credentials: 'include', body: new URLSearchParams({ param: JSON.stringify({ guid }) }),
      headers: { 'x-netflix.uiversion': window.netflix?.reactContext?.models?.serverDefs?.data?.BUILD_IDENTIFIER || '', 'x-netflix.request.routing': JSON.stringify({ path: '/nq/aui/endpoint/^1.0.0-web/pathEvaluator', control_tag: 'auinqweb' }) },
    });
    if (!r.ok) throw new Error(`Netflix answered ${r.status}`);
    const a = (await r.json())?.jsonGraph?.aui?.viewingActivity?.value;
    if (!Array.isArray(a?.viewedItems)) throw new Error('Netflix gave no list');
    return a;
  }
  /** What was watched, also on other devices, as one entry for each series in a part of the list. */
  async function tellSeen() {
    const whose = used(), when = v => v.date > 1e11 ? v.date : v.date * 1000;
    if (toldSeen || !whose || gate()) return;
    toldSeen = true;
    await vibecastSeenGently({
      // A film that is on has started well before anything else is asked for.
      whose, when, stop: () => document.hidden || !!watched() && !(document.querySelector('video')?.currentTime > 30), note: what => send('note', { what }),
      async load(at) {
        if (Date.now() - localStorage.getItem('vibecast-refused') < 2 * 86400000) throw new Error('Netflix refused something else');
        const a = await activity(whose, at);
        return { items: a.viewedItems, total: a.vhSize, end: a.vhSize > 0 && (at + 1) * seenPart >= a.vhSize };
      },
      tell(items) {
        const found = new Map(); // The latest first.
        for (const v of items) {
          const series = v.series != null, id = String((series ? v.series : v.movieID) || ''), full = v.seriesTitle || '', at = Math.floor(when(v) / 1000), title = String((series && full) || v.title || '');
          if (!id || !title || found.has(id)) continue;
          found.set(id, { id, title, series, last: series && full && v.title?.startsWith(full) ? v.title.slice(full.length).replace(/^[:\s]+/, '') : series ? v.title : undefined, ...(at > 0 ? { when: at } : {}) });
        }
        send('seen', { list: [...found.values()] });
      },
    });
  }
  setInterval(() => { if (!toldSeen && !document.hidden) tellSeen(); }, 6000); // After the rows, which matter more, and once it is known who watches.

  setInterval(() => { if (document.querySelector('video')?.paused === false) tell(); }, 15000);
  document.addEventListener('pause', tell, true);
  document.addEventListener('playing', () => now().catch(() => {}), true); // So that a pause can be told at once.
  const numbered = e => e.title === `Episode ${e.seq}` ? e.title : `Episode ${e.seq}: ${e.title}`;
  function choice(title, list, chosen, choose, none) {
    return ({ openPanel, say }) => {
      const p = player(), all = p?.[list]?.() || [], on = p?.[chosen]?.()?.trackId;
      const kind = t => t.isForcedNarrative ? null : [t.displayName, /CLOSED|ASSISTIVE/.test(t.rawTrackType + t.trackType) && list !== 'getAudioTrackList' ? 'with sounds described' : '', t.surroundFormatLabel && t.surroundFormatLabel !== '2.0' ? t.surroundFormatLabel : ''];
      const entries = all.map(t => ({ t, words: kind(t) })).filter(e => e.words).map(({ t, words: [name, ...more] }) => ({
        title: name, about: more.filter(Boolean).join(' · '), on: t.trackId === on, run: () => { p[choose](t); say(`${title}: ${name}`); choice(title, list, chosen, choose, none)({ openPanel, say }); },
      }));
      openPanel(title, entries.length ? entries : none);
    };
  }
  const subtitles = choice('Subtitles', 'getTimedTextTrackList', 'getTimedTextTrack', 'setTimedTextTrack', 'There are no subtitles here.');
  const sound = choice('Audio', 'getAudioTrackList', 'getAudioTrack', 'setAudioTrack', 'There is only one audio track.');
  /** The files of subtitles that the player knows of, by the ids of their tracks. Where they are changes, what they look like doesn't. */
  function textFiles() {
    const files = new Map(), seen = new WeakSet();
    try {
      const app = window.netflix.appContext.state.playerApp, id = app.getAPI().videoPlayer.getAllPlayerSessionIds().filter(i => i.startsWith('watch')).at(-1);
      const next = [[app.getState?.()?.videoPlayer?.cadmiumPlayerRepository?.playersById?.[id], 0]];
      while (next.length && next.length < 200000) {
        const [o, deep] = next.pop();
        if (!o || typeof o !== 'object' || deep > 20 || seen.has(o) || o instanceof ArrayBuffer || ArrayBuffer.isView(o) || o instanceof Node) continue;
        seen.add(o);
        try { if (o.type === 'timedtext' && typeof o.trackId === 'string' && typeof o.urls?.[0]?.url === 'string' && !files.has(o.trackId)) files.set(o.trackId, o.urls[0].url); } catch { /* Not to be asked. */ }
        for (const key of Object.keys(o)) { let v; try { v = o[key]; } catch { continue; } if (v && typeof v === 'object') next.push([v, deep + 1]); }
      }
    } catch (x) { console.warn('VibeCast', x); }
    return files;
  }
  /**
   * For the assistant: where all subtitles of this film are, also while they are off: { url }. The player only learns that for a language that is
   * chosen. So one is, for a moment and out of sight, and then what was chosen before. Null when there is no player or nothing to choose.
   */
  window.__vibecastQuiet = async () => {
    const p = player(), before = p?.getTimedTextTrack?.(), wait = ms => new Promise(r => setTimeout(r, ms));
    const all = (p?.getTimedTextTrackList?.() || []).filter(t => t.bcp47 && !t.isNoneTrack && !t.isForcedNarrative && !t.isImageBased);
    if (!all.length || !before) return null;
    const short = l => (l || '').split('-')[0].toLowerCase(), heard = p.getAudioTrack?.()?.bcp47;
    // What is heard is what counts, with its sounds. Then the language of the person.
    const said = [heard, navigator.language, 'en'].map(l => all.filter(t => short(t.bcp47) === short(l)).sort((a, b) => /CLOSED|ASSISTIVE/.test(b.rawTrackType) - /CLOSED|ASSISTIVE/.test(a.rawTrackType))[0]).find(Boolean) || all[0];
    const wanted = all.find(t => t.trackId === before.trackId) || said;
    let url = textFiles().get(wanted.trackId);
    if (url || wanted.trackId === before.trackId) return { url };
    const hide = new CSSStyleSheet();
    hide.replaceSync('.player-timedtext, .image-based-timed-text { opacity: 0 !important }');
    document.adoptedStyleSheets = [...document.adoptedStyleSheets, hide];
    try {
      await p.setTimedTextTrack(wanted);
      for (let i = 0; i < 40 && !url && p === player(); i++) { await wait(150); url = textFiles().get(wanted.trackId); }
    } finally {
      // Unless somebody chose another one meanwhile.
      if (p.getTimedTextTrack?.()?.trackId === wanted.trackId) await p.setTimedTextTrack(before);
      await wait(300);
      document.adoptedStyleSheets = document.adoptedStyleSheets.filter(s => s !== hide);
    }
    return { url };
  };
  async function about({ openPanel }) {
    openPanel('About', 'Loading…');
    try {
      const { video: v, season, episode: e } = await now();
      openPanel(v.title, [e && [season.longName || season.title, numbered(e)].filter(n => n && n !== v.title).join(' · '), e?.synopsis || v.synopsis, [e?.year || v.year, v.rating].filter(Boolean).join(' · ')].filter(Boolean).join('\n\n'));
    } catch (x) { console.warn('VibeCast', x); openPanel('About', 'Couldn\'t load this.'); }
  }
  /** What is on, once Netflix has told: a "show" or a "film". */
  const kind = () => { const v = facts?.id === (player()?.getMovieId?.() || watched()) && facts.video; return v ? v.seasons?.length ? 'show' : 'film' : ''; };
  /** Leaves the film for the page about it, or about its series with this episode in focus. */
  async function toPage({ leaveTo, say }) {
    try {
      const { id, video } = await now(), { screen, arg, place } = pageFor(video, id);
      leaveTo(screen, arg, place);
    } catch (x) { console.warn('VibeCast', x); say('Couldn\'t load this.'); }
  }

  // ---- What Netflix really sends ----

  /** A page of text that Netflix's own player shows on Ctrl+Alt+Shift and a letter. It is read out of sight, and left alone when somebody has it open. */
  async function overlay(letter, name, ready) {
    const box = () => document.querySelector(`.${name} textarea`);
    const press = () => {
      for (const type of ['keydown', 'keyup']) {
        const e = new KeyboardEvent(type, { key: letter, code: 'Key' + letter, ctrlKey: true, altKey: true, shiftKey: true, bubbles: true, cancelable: true });
        for (const n of ['keyCode', 'which']) Object.defineProperty(e, n, { get: () => letter.charCodeAt(0) });
        document.dispatchEvent(e);
      }
    };
    if (box()) return box().value;
    const hide = document.createElement('style');
    hide.textContent = `.${name} { visibility: hidden !important }`;
    document.head.append(hide);
    try {
      press();
      for (let i = 0; i < 30 && box() && !ready.test(box().value); i++) await new Promise(r => setTimeout(r, 100));
      const text = box()?.value || '';
      if (box()) press();
      return text;
    } finally { setTimeout(() => hide.remove(), 300); }
  }
  const statistics = () => overlay('D', 'player-info', /Playing bitrate/);
  /** What Netflix itself finds missing for 4K and HDR on this PC. */
  async function wants() {
    const text = await overlay('U', 'player-capability', /HDR Requirements/).catch(() => ''), from = text.indexOf('4K Requirements');
    return from < 0 ? {} : Object.fromEntries(text.slice(from).split('\n').map(l => l.match(/^([^:]+): *(.+)$/)).filter(m => m && !/Requirements/.test(m[1])).map(m => ['Netflix check, ' + m[1], m[2].trim()]));
  }
  /** Whether this PC may decode protected films in its graphics chip, which Netflix asks for above 1080p. */
  const hardware = async () => {
    for (const [system, robustness] of [['com.microsoft.playready.recommendation.3000', ''], ['com.microsoft.playready.recommendation', '3000'], ['com.microsoft.playready', '3000']]) {
      try {
        await navigator.requestMediaKeySystemAccess(system, [{ initDataTypes: ['cenc'], videoCapabilities: [{ contentType: 'video/mp4; codecs="hvc1.2.4.L153.B0"', robustness }] }]);
        return `yes (${system.replace('com.microsoft.', '')}${robustness && ' ' + robustness})`;
      } catch { /* The next one. */ }
    }
    return 'no';
  };
  async function quality() {
    const text = await statistics(), v = document.querySelector('[data-uia="player"] video, .watch-video video') || document.querySelector('video');
    if (!text) return null;
    const line = n => text.match(new RegExp(`^${n}: *(.*)$`, 'm'))?.[1].trim() || '', codec = t => t.match(/codecs=(.*)$/)?.[1].trim() || t;
    const link = await Promise.race([v?.mediaKeys?.getStatusForPolicy?.({ minHdcpVersion: '2.2' }).catch(e => e.name) ?? 'unknown', new Promise(r => setTimeout(r, 3000, 'no answer'))]);
    return {
      Picture: v ? `${v.videoWidth} × ${v.videoHeight}` : '', 'Picture format': codec(line('Video Track')), HDR: line('HDR support'),
      'Bit rate, sound / picture': line('Playing bitrate \\(a/v\\)'), 'Sound format': codec(line('Audio Track')), Channels: line('Audio Track').match(/Channels: ([^,]*)/)?.[1] || '',
      Protection: line('KeySystem').replace(/^com\./, ''), 'Hardware protection': await hardware(), 'HDCP 2.2 on the screen': link === 'usable' ? 'yes' : `no (${link})`,
      'Screen in HDR': matchMedia('(dynamic-range: high)').matches ? 'yes' : 'no', 'Dropped frames': `${line('Total Dropped Frames')} of ${line('Total Frames')}`, Connection: line('Throughput'), ...await wants(),
    };
  }
  const note = q => q && send('quality', { label: Object.entries(q).map(([k, v]) => `${k}: ${v}`).join('\n') });
  // Written down once for each film, when its quality has had time to rise, so that a problem can be looked into later.
  let noted, played = 0;
  setInterval(() => {
    const v = watched() && document.querySelector('video');
    if (!v || v.paused || noted === watched()) { if (!v) played = 0; return; }
    if ((played += 5) < 60) return;
    (noted = watched(), played = 0);
    quality().then(note).catch(x => console.warn('VibeCast', x));
  }, 5000);

  // ---- The screen ----

  // "Who's watching?" can take the place of the home page, at the same address. It must stay in sight, unless the profile is being picked
  // here: then this screen stays in front of it, with the rows of that profile, which Netflix has put into the page already.
  let gated = false, picking = false;
  const asksFirst = () => gated && !(picking && (!last() || !used() || last() === used()));
  const gate = () => !!document.querySelector('.profiles-gate-container, .list-profiles, [data-uia="profile-choices-page"], [data-uia^="profile-gate"]');
  const browse = (path, add, going) => { const p = page(path, going); for (let i = 0; i < 40; i++) add(`#${i + 1}`, () => p.row(i)); };

  /** The title at the top of Netflix's own page. */
  async function banner() {
    const d = await table('/browse'), id = +(JSON.stringify(Object.values(d).filter(o => o?.__typename === 'PinotSingleItemSection')).match(/Billboard[^"]*?Video:(\d+)/)?.[1] || 0);
    const v = id && (await films([{ id }]))[0];
    if (!v) return { items: [] };
    return { id: v.id, rate: v.rate, title: v.title, about: v.about, words: description(v.tagline, v.words), image: v.wide, items: [
      { id: 'play', icon: 'play', title: 'Play', image: v.image, wide: v.wide, url: '/watch/' + (v.current?.videoId || id) }, ...v.enter ? [{ id: 'more', icon: 'episodes', title: 'Episodes', enter: v.enter, arg: v.arg }] : [],
    ] };
  }

  const router = () => window.netflix?.appContext?.state?.history;
  const tv = vibecastScreen({
    looks,
    rates: async ({ id }) => (await films([{ id: +id }]))[0]?.rate,
    name: 'Netflix', accent: '#E50914', described: true,
    isHome: path => /^\/browse\/?$/.test(path) && !asksFirst(),
    menu: [['list', 'My List', 'M12 5v14M5 12h14'], ['shows', 'Series', 'M3 7h18v12H3zM8 3l4 4l4-4'], ['movies', 'Films', 'M4 4h16v16H4zM8 4v16M16 4v16M4 9h4M4 15h4M16 9h4M16 15h4']],
    logo: () => document.querySelector('[data-uia="navigation+logo"] :is(img, svg)'),
    // The clip at the top of Netflix's own page. Only that film of the page is let through, over the whole screen.
    banner: {
      film: () => document.querySelector('[data-uia="billboard"] video'),
      mark: () => document.querySelector('[data-uia="billboard-logo"]')?.src,
      looks: `
        html[vibecast-banner] [data-uia="billboard"], html[vibecast-banner] [data-uia="billboard"] * { overflow: visible !important; transform: none !important; filter: none !important; contain: none !important; will-change: auto !important }
        html[vibecast-banner] [data-uia="billboard"] video { visibility: visible !important; position: fixed !important; inset: 0 !important; width: 100vw !important; height: 100vh !important; max-width: none !important; max-height: none !important; object-fit: cover !important }`,
    },
    signedIn: () => true, // Without a sign-in, Netflix goes to its sign-in page by itself.
    signInUrl: 'https://www.netflix.com/login',
    account: {
      async who() {
        const d = await table('/browse'), at = o => o?.__ref ? d[o.__ref] : o, p = at(d.ROOT_QUERY?.currentProfile);
        const card = o => ({ id: o.guid, name: o.name, picture: part(at(o.icon), 'image')?.url, on: o === p });
        return { ...p && card(p), all: (d.ROOT_QUERY?.account?.profiles || at(d.ROOT_QUERY?.account)?.profiles || []).map(at).filter(Boolean).map(card) };
      },
      // Netflix changes it on its own page "Who's watching?", which also asks for a PIN when there is one.
      change({ id }) { sessionStorage.setItem('vibecast-profile', id); location.href = '/ProfilesGate'; },
      ask() { location.href = '/ProfilesGate'; },
      asking: () => gate(),
      menu: [
        ['settings', 'Profile settings', 'M4 7h9M18 7h2M15.500 4.700a2.300 2.300 0 1 0 0 4.600a2.300 2.300 0 0 0 0-4.600M4 17h2M11 17h9M8.500 14.700a2.300 2.300 0 1 0 0 4.600a2.300 2.300 0 0 0 0-4.600', '/account/profiles'],
        ['membership', 'Account', 'M3 6h18v12H3zM3 10h18M7 14.500h4', '/account'],
        ['logout', 'Log out', 'M14 4H5v16h9M10 12h11M17 8l4 4l-4 4', '/SignOut'],
      ],
    },
    renews: true,
    opensAt,
    pageOf: (v, { screen, arg }) => v.from && !(/^(series|film)$/.test(screen) && arg?.id === v.from.arg.id) ? { name: v.from.kind === 'Movie' ? 'film' : 'series', there: () => pageOf(v.from) } : null,
    rows(screen, arg, { add, addSeasons, addBanner, startAt, learn }) {
      // VibeCast's home page knows little about it, and what it kept may be the number of an episode.
      if (arg?.unsure) metadata(arg.id).then(({ video }) => { const { screen, arg: a } = pageFor(video, arg.id); learn(screen, { ...a, wide: arg.wide || a.wide, unsure: false }); }).catch(e => console.warn('VibeCast', e));
      if (screen === 'home') { addBanner(banner); browse('/browse', add); }
      if (screen === 'list') browse('/browse/my-list', add, false);
      if (screen === 'shows') browse('/browse/genre/83', add);
      if (screen === 'movies') browse('/browse/genre/34399', add);
      if (screen === 'search') {
        const found = search(arg.query);
        found.catch(() => {});
        for (let i = 0; i < 8; i++) add(`Results ${i + 1}`, async () => { const s = (await found)[i]; return s ? { name: s.name || 'Results', items: await films(s.list) } : { items: [] }; });
      }
      const seasons = screen === 'series' && seasonsOf(arg.id);
      if (seasons) { seasons.catch(() => {}); startAt(() => nextOf(arg.id, seasons)); }
      if (screen === 'series' || screen === 'film') add('Watch', () => ({ items: [{ id: 'go', title: arg.begun ? 'Continue' : 'Play', about: arg.begun ? 'Resume where you left off' : 'Play from the beginning', image: arg.wide, wide: arg.wide, url: '/watch/' + (arg.now || arg.id) }] }));
      if (screen === 'film') add('More like this', async () => {
        const d = await publicPage(arg.id), ids = [...d.querySelectorAll('[data-uia="more-like-this"] [data-uia^="titleId-"]')].map(e => ({ id: +e.dataset.uia.slice(8) })).filter(v => v.id);
        return { items: ids.length ? await films(ids) : [] };
      });
      if (screen === 'series') {
        addSeasons(seasons, i => `#${i + 1}`, async s => ({ name: s.title, counted: true, items: (await episodesOf(s.videoId)).map(episode) }));
      }
    },
    // Netflix's own router opens the player in the same page, as its own tiles do. Back then returns to this screen as it was, at once.
    // From one film to another it only changes the address and the first one plays on, so that takes a page of its own.
    get sameDocument() { return !watched() && !!router()?.pushState; },
    go(url) {
      try { if (this.sameDocument) { router().pushState(url, {}); return; } } catch (e) { console.warn('VibeCast', e); }
      location.assign(url);
    },
    film: () => watched() ? document.querySelector('[data-uia="player"] video, .watch-video video') : null,
    isFilm: path => /^\/watch\//.test(path),
    filmUrl: () => `${location.origin}/watch/${playing()}`,
    blocked: () => !!document.querySelector('[data-uia*="error"], [data-uia*="maturity"], [data-uia*="interstitial"], [data-uia*="pin-"], [data-uia="interrupt-autoplay"]'),
    // Everything its player lays over the film to control it, also the sign after a key and what it says during a long pause. Skip buttons,
    // the next episode, adverts, age ratings, messages and questions are beside these, and stay.
    ownBar: '.watch-video--back-container, .watch-video--flag-container, .watch-video--bottom-controls-container, [data-uia="controls-standard"], .watch-video--seamless-back, .watch-video--evidence-overlay-container, [data-uia^="watch-video-notification-"]',
    able: () => { const p = player(); return !!(p?.isPaused && p.play && p.pause && p.seek); },
    offers: () => !!document.querySelector('.SeamlessControls--container'), // The next episode, where this bar would lie over its button.
    advert: () => [...document.querySelectorAll('[data-uia="ads-info-container"], [data-uia="ads-info-time"], [data-uia="ads-info-text"]')].some(e => e.checkVisibility({ opacityProperty: true })),
    // Netflix's own player moves the film. Setting the time of its video directly stops it with an error.
    seek: { at: () => player()?.getCurrentTime?.() / 1000, length: () => player()?.getDuration?.() / 1000, to: s => player()?.seek?.(Math.round(s * 1000)), picture },
    about() {
      now().catch(() => {});
      const id = player()?.getMovieId?.() || watched(), v = facts?.id === id && facts.video;
      const s = v && v.seasons?.find(s => s.episodes.some(e => (e.episodeId || e.id) === id)), e = s && s.episodes.find(e => (e.episodeId || e.id) === id);
      return { title: v ? v.title : '', by: e ? [v.seasons.length > 1 && s.longName, numbered(e)].filter(Boolean).join(' · ') : '' };
    },
    buttons: tools => [['subtitles', 'Subtitles', () => subtitles(tools)], ['audio', 'Audio', () => sound(tools)], ['page', () => ({ show: 'Go to series', film: 'Go to film' })[kind()] || 'Go to title', () => toPage(tools)], ['about', 'Description', () => about(tools)]],
    // Its own player plays and pauses, so that it keeps track of what it is doing.
    toggle() { const p = player(); if (!p?.isPaused) window.__vibecast?.toggle(undefined, true); else if (p.isPaused()) p.play(); else p.pause(); },
    paused: () => player()?.isPaused?.(),
    async details() { const q = await quality(); note(q); return q || { Netflix: 'Its statistics are not available at the moment.' }; },
  });
  // A profile chosen in the side menu is picked here. One with a PIN then asks for it.
  let picked;
  const tileOf = id => id && document.querySelector(`[data-uia="profile-selector+tile-${CSS.escape(id)}"]`);
  const asksPin = () => !!document.querySelector('input[type=password], input[type=tel], input[maxlength="1"], [data-uia*="pin-entry"]');
  /**
   * Clicks the tile of a profile until the question is gone. The tiles are there long before Netflix's script has woken them up, and until then
   * a click does nothing. Calls back with false when it stays, as when that profile is gone or asks for a PIN.
   */
  const pick = (id, ms, done) => {
    const began = Date.now(), here = location.pathname;
    let clicked = 0, since = 0;
    const look = setInterval(() => {
      const now = Date.now(), tile = tileOf(typeof id === 'function' ? id() : id), over = clicked && (!gate() || location.pathname !== here);
      if (over || asksPin() || now - began > ms) { clearInterval(look); done?.(!!over); return; }
      if (!tile) return;
      since ||= now;
      const awake = Object.keys(tile).some(k => k.startsWith('__react'));
      if ((awake || now - since > 4000) && now - clicked > 2500) { clicked = now; tile.click(); }
    }, 100);
  };
  const wish = sessionStorage.getItem('vibecast-profile');
  sessionStorage.removeItem('vibecast-profile');
  if (wish) pick(wish, 15000);
  // The profile watched last time. "Who's watching?" goes straight on to it once each time Netflix opens;
  // a profile is changed from the side menu, which shows the page as it is.
  const lastKey = 'vibecast-netflix-last-profile';
  // With several people of VibeCast on this sign-in, it is the one of whoever watches now, and they are asked once.
  const last = () => { if (vibecastWatcher?.mine || vibecastWatcher?.other) return vibecastWatcher.mine?.id; try { return localStorage.getItem(lastKey); } catch { return null; } };
  const keep = id => {
    if (!id || vibecastWatcher?.other && id !== vibecastWatcher.mine?.id) return; // The profile of somebody else is still on, which is changed first.
    vibecastWatcher?.keep({ id });
    try { if (id !== localStorage.getItem(lastKey)) localStorage.setItem(lastKey, id); } catch { /* Kept next time. */ }
  };
  let skipped = !!wish;
  const used = () => { const d = window.netflix?.reactContext?.models?.graphql?.data; return d?.[d.ROOT_QUERY?.currentProfile?.__ref]?.guid; };
  addEventListener('click', e => { picked = e.target.closest?.('[data-uia^="profile-selector+tile-"]')?.dataset.uia.slice(22) || picked; if (picked && vibecastWatcher?.other) vibecastWatcher.choose({ id: picked }); }, true);
  setInterval(() => {
    if (!/^\/browse\/?$/.test(location.pathname)) return;
    if (gate() !== gated) {
      gated = !gated;
      // Netflix only changes the page, which still holds the rows of the profile before.
      if (!gated && picked && used() && picked !== used()) { keep(picked); tv.forget(); location.reload(); return; }
      if (gated && !skipped && vibecastWatcher?.other && !last()) { skipped = true; tv.check(); return; } // They choose who they are here.
      if (gated && !skipped) {
        skipped = picking = true;
        pick(() => last() || used(), 15000, found => { picking = false; tv.check(); if (!found) tileOf(used())?.focus(); });
        tv.check();
        return;
      }
      tv.check();
      // The profile that was used last is already chosen, so that one press is enough.
      if (gated && used()) tileOf(used())?.focus();
    } else if (!gated) keep(picked || used());
  }, 300);
}
