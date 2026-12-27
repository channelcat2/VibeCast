// What the living-room screen shows for Crunchyroll: its catalogue as rows, with a description of the highlighted series, and its seasons.
if (window === window.top && location.hostname === 'www.crunchyroll.com' && !window.__vibecastTv) {
  // A title that VibeCast was led to, see OfferLink. What comes after the # is never sent, and outlives being sent on by the site.
  const given = new URLSearchParams(location.hash.slice(1)), led = given.get('vibecast') === 'title' && /^\w{2,16}$/.test(given.get('id') || '');
  if (led) history.replaceState(null, '', location.pathname);
  const opensAt = led ? { screen: 'series', arg: { id: 'link', link: given.get('id'), title: given.get('title') || '', words: '' } } : null;
  vibecastWatcher?.detour(path => path.includes('/watch/'), '/');
  // The page signs itself in to its own catalogue. This listens for that answer, and repeats the same request when it has run out.
  let pass = null, again = null, arrived;
  // Back from a film, the screen is there before the page has signed in anew, so it goes on with the sign-in of the page before it.
  try { if (Date.now() - JSON.parse(sessionStorage.getItem('vibecast-tv'))?.landed < 15000) pass = JSON.parse(sessionStorage.getItem('vibecast-pass')); } catch { /* The page brings one. */ }
  const first = new Promise(r => arrived = r);
  const isToken = url => new URL(url, location.href).pathname === '/auth/v1/token';
  const realFetch = window.fetch;
  // The site does not end its stream when the page of a film goes away, and then counts it as watched for minutes. A few films later it says
  // "Stream Limit Reached". This ends it, with the request that the site has for that.
  let stream = null;
  addEventListener('pagehide', () => {
    if (!stream) return;
    endStream(stream.film, stream.token);
    stream = null;
  });
  function endStream(film, token, auth = pass && { authorization: 'Bearer ' + pass.token }) {
    if (auth) realFetch(`/playback/v1/token/${film}/${token}`, { method: 'DELETE', keepalive: true, headers: auth }).catch(() => {});
  }
  function keepPass(t) {
    if (!t?.access_token) return;
    const before = pass?.profile;
    pass = { token: t.access_token, account: t.account_id, profile: t.profile_id, until: Date.now() + (t.expires_in - 30) * 1000 };
    try { sessionStorage.setItem('vibecast-pass', JSON.stringify(pass)); } catch { /* The next film starts as slowly as before. */ }
    arrived();
    // Another profile has other rows. The site first needs a moment to note the change.
    if (before && pass.profile && before !== pass.profile) setTimeout(() => location.replace('/discover'), 1000);
  }
  // ---- Crunchyroll refuses to play ----
  // Its own message is the same "Not available, try again" for very different reasons. The answer itself says which one it is.
  const isLimit = r => r.status === 420 || r.status === 429; // Asking again at once would only count as one more.
  const reasons = {
    streams: ['Too many streams on this account', 'This Crunchyroll account is playing on as many devices as its plan allows. Stop one of them, then try again. In a party, each person can also sign in with their own account.'],
    often: ['Too many requests to Crunchyroll', 'Crunchyroll refuses to play more videos for now. Wait about 10 minutes, then try again. Each attempt before that can make the wait longer.'],
    account: ['Crunchyroll won\'t play this here', 'It refuses this episode for this account. The account may need a subscription, or the episode may not be available in this region or for this profile.'],
    trouble: ['Crunchyroll has a problem', 'Its server didn\'t answer correctly. Try again in a moment.'],
  };
  let refused = null; // { id, why, box } while the episode on this page can't play.
  async function refuse(id, r) {
    const words = await r.clone().text().catch(() => ''), code = words.match(/"(?:error|code|type)"\s*:\s*"([\w.:-]{1,60})"/)?.[1] || '';
    const why = /stream/i.test(code) || r.status === 420 ? 'streams' : r.status === 429 ? 'often' : r.status >= 500 ? 'trouble' : 'account';
    if (id !== watched()) return;
    window.chrome?.webview?.postMessage({ vibecast: 'trouble', what: `refused to play: ${r.status} ${code}`.trim() });
    window.chrome?.webview?.postMessage({ vibecast: 'refused', url: location.href, why });
    accept();
    const box = document.createElement('div'), root = box.attachShadow({ mode: 'open' }), add = (kind, text) => root.appendChild(Object.assign(document.createElement(kind), { textContent: text }));
    const looks = new CSSStyleSheet();
    looks.replaceSync(`:host { position: fixed; inset: 0; width: 100vw; height: 100vh; max-width: none; max-height: none; margin: 0; padding: 0 12vw; box-sizing: border-box; border: 0; background: #0b0d10; color: #fff; font-family: 'Segoe UI Variable Display', 'Segoe UI', sans-serif; text-align: center }
      :host(:popover-open) { display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 22px }
      h2 { margin: 0; font-size: 40px; font-weight: 650 } p { margin: 0; max-width: 900px; font-size: 24px; line-height: 1.45; color: #c3c8d0 }
      button { margin-top: 14px; padding: 14px 34px; border: 0; border-radius: 30px; background: #fff; color: #0b0d10; font: inherit; font-size: 24px; font-weight: 600 } small { font-size: 18px; color: #8a929e }`);
    root.adoptedStyleSheets = [looks];
    box.id = 'vibecast-refused';
    box.popover = 'manual';
    add('h2', reasons[why][0]);
    add('p', reasons[why][1]);
    add('button', 'Try again').onclick = retry;
    add('small', 'Press Back to return.');
    document.documentElement.append(box);
    box.showPopover();
    refused = { id, why, box };
  }
  /** It plays after all, or another episode is on. */
  function accept() { refused?.box.remove(); refused = null; }
  /** The page starts anew, which asks for the stream once. */
  function retry() {
    if (!refused || refused.again) return;
    refused.again = true;
    refused.box.shadowRoot.querySelector('button').textContent = 'Loading…';
    location.reload();
  }
  const isRefused = () => { if (refused && refused.id !== watched()) accept(); return !!refused; };
  // The website's own buttons lie underneath, so nothing reaches them. Back does what it always does.
  addEventListener('keydown', e => {
    if (!isRefused() || !['Enter', ' ', 'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight'].includes(e.key)) return;
    e.preventDefault();
    e.stopImmediatePropagation();
    if (e.key === 'Enter' && !e.repeat) retry();
  }, true);
  // Whatever else its player says, such as about copy protection, is noted once for each film.
  let noted = null;
  if (/\/watch\//.test(location.pathname)) setInterval(() => {
    const said = !isRefused() && noted !== watched() && document.querySelector('[data-testid="error-overlay"]')?.innerText?.replace(/\s+/g, ' ').trim();
    if (said) { noted = watched(); window.chrome?.webview?.postMessage({ vibecast: 'trouble', what: 'the player says: ' + said.slice(0, 200) }); }
    if (said) tv.rest(); // After a long pause it can also say that the stream has ended. Play then loads it again.
  }, 2000);

  // The page of a film asks for its stream half a second after it starts loading, and only then for the list of the stream's pieces.
  // Here both are asked for as soon as the page starts, with the sign-in of the page before it, and handed over when the page asks.
  const early = new Map(), lists = new Map(); // Addresses, with the answer to each.
  const plays = new Map(); // The same for every film that this page asked about.
  let played = null, listed = null; // What the page itself was told about its stream, and which list of pieces it then chose.
  /** The kinds of subtitles that come as files of their own, by language. */
  function filesOf(a) {
    const signs = { ...a?.subtitles }, words = { ...a?.captions };
    // Newer answers name them with the part of the stream that they belong to.
    for (const t of partsOf(a).find(p => p.type === 'main')?.textTracks || []) {
      const to = t.role === 'subtitle' ? signs : words;
      if (t.format === 'external' && t.externalTextUrl && !to[t.language]?.url) to[t.language] = { url: t.externalTextUrl, format: /\.ass\b/.test(t.externalTextUrl) ? 'ass' : 'vtt' };
    }
    return { signs, words };
  }
  // Crunchyroll puts parts of its own, such as its logo, into the stream before an episode or into it. The video's clock runs through those too,
  // while the subtitles, the places in the account and the length of the episode know nothing of them. Everything here goes by the episode.
  const partsOf = a => (Array.isArray(a?.stitchedElements) ? a.stitchedElements : []).filter(p => p && p.end > p.start).sort((x, y) => x.start - y.start);
  const partsNow = () => partsOf(plays.get(watched()) || played);
  /** The time in the episode at this time of the video. */
  const inEpisode = (t, parts = partsNow()) => !parts.length ? t : parts.reduce((sum, p) => p.track ? sum + Math.max(0, Math.min(t, p.end) - p.start) : sum, 0);
  /** The time of the video for this one of the episode, after what was put in before it. */
  const inStream = (t, parts = partsNow()) => parts.reduce((at, p) => !p.track && at >= p.start ? at + p.end - p.start : at, t);
  const lengthOf = v => v.duration - partsNow().reduce((sum, p) => p.track ? sum : sum + p.end - p.start, 0);
  const timeOf = v => inEpisode(v.currentTime);
  /**
   * The player would load the whole film again for every change of subtitles, because most are drawn into a picture of their own. Here
   * it is told of the picture without any, and the files are drawn over it here. False when some exist only within a picture.
   */
  const drawnOf = a => [...Object.keys(a.hardSubs || {}), ...partsOf(a).flatMap(p => p.textTracks || []).filter(t => /^burned.in$/.test(t.format)).map(t => t.language)];
  const ownSubtitles = a => { const f = filesOf(a); return !!a?.url && !a.burnedInLocale && drawnOf(a).every(l => l === 'none' || f.signs[l]?.url || f.words[l]?.url); };
  const bare = r => !r.ok ? r : r.clone().json().then(a => ownSubtitles(a) ? new Response(JSON.stringify({ ...a, hardSubs: {}, subtitles: {}, captions: {}, ...(Array.isArray(a.stitchedElements) ? { stitchedElements: a.stitchedElements.map(p => p && { ...p, textTracks: [] }) } : {}) }), { status: r.status, headers: { 'content-type': 'application/json' } }) : r, () => r);
  const listOf = a => ownSubtitles(a) ? a.url : a.hardSubs?.[localStorage.getItem('vibecast-hardsub')]?.url || a.url;

  // Copy protection costs the player most of a second, often more: Windows makes its part ready, then the first request for a licence
  // takes it half a second more. Both start here as the page does, and the player gets them when it asks.
  const makeKeys = window.MediaKeySystemAccess?.prototype.createMediaKeys;
  const shape = a => { const c = a.getConfiguration(); return JSON.stringify([a.keySystem, c.distinctiveIdentifier, c.persistentState, c.sessionTypes, [...new Set([...c.audioCapabilities, ...c.videoCapabilities].map(x => x.robustness))].sort()]); };
  let keys = null; // Promise of { access, keys, warm }, until the player takes them.
  function earlyKeys() {
    if (!makeKeys || keys) return;
    let wanted;
    try { wanted = JSON.parse(localStorage.getItem('vibecast-drm')); } catch { /* As the player does it. */ }
    if (wanted?.system) {
      keys = navigator.requestMediaKeySystemAccess(wanted.system, [wanted.config]).then(async access => ({ access, keys: await makeKeys.call(access) }));
      keys.catch(() => { keys = null; });
    }
  }
  if (/\/watch\//.test(location.pathname)) earlyKeys();
  /** The first licence request on new keys takes the time, so one is made, with the episode's own header, and dropped. */
  function warmKeys(header) {
    return keys?.then(k => {
      if (k.warm) return k.warm;
      const s = k.keys.createSession();
      return k.warm = s.generateRequest('cenc', header).then(() => s.close()).catch(() => {});
    }).catch(() => {});
  }
  if (makeKeys) MediaKeySystemAccess.prototype.createMediaKeys = async function () {
    try { localStorage.setItem('vibecast-drm', JSON.stringify({ system: this.keySystem, config: this.getConfiguration() })); } catch { /* Not early next time. */ }
    // Whichever asks first waits for Windows, so these are waited for, unless Windows got stuck making them.
    const late = ms => new Promise(r => setTimeout(r, ms, null));
    const k = keys && await Promise.race([keys.catch(() => null), late(8000)]);
    keys = null;
    if (k && shape(k.access) === shape(this) && await Promise.race([(k.warm || Promise.resolve()).then(() => true), late(8000)])) return k.keys;
    return makeKeys.apply(this, arguments);
  };
  /** The PlayReady header in a list of pieces, as the "pssh" box that the player hands over. */
  function header(list) {
    const b64 = list.match(/<ContentProtection[^>]*9a04f079-9840-4286-ab92-e65be0885f95[^>]*>[\s\S]*?<cenc:pssh[^>]*>([^<]+)<\/cenc:pssh>/i)?.[1];
    try { return b64 && Uint8Array.from(atob(b64.trim()), c => c.charCodeAt(0)).buffer; } catch { return null; }
  }
  (function begin() {
    const id = location.pathname.match(/\/watch\/(\w+)/)?.[1];
    let before, tab, play, given;
    try {
      before = JSON.parse(sessionStorage.getItem('vibecast-pass')); tab = JSON.parse(sessionStorage.getItem('cx-tab-id')); play = localStorage.getItem('vibecast-play');
      given = JSON.parse(sessionStorage.getItem('vibecast-stream'));
      sessionStorage.removeItem('vibecast-stream');
    } catch { return; }
    if (!id || !before?.token || before.until < Date.now() + 15000 || !tab || !play) return;
    const url = new URL(play.replace('{id}', id), location.href).href, auth = { authorization: 'Bearer ' + before.token };
    // Asked for already on the way here, by prepare().
    if (given?.url !== url || Date.now() - given.when > 15000) given = null;
    const answer = given ? Promise.resolve(new Response(given.body, { status: given.status || 200, headers: { 'content-type': 'application/json' } })) : realFetch(url, { headers: { ...auth, 'x-cr-tab-id': tab } });
    ahead(id, url, auth, answer, given);
  })();
  /** Hands an answer that was asked for early to the page, and gets the list of pieces and the copy protection ready. Done when both are. */
  function ahead(id, url, auth, answer, given) {
    early.set(url, answer);
    return answer.then(r => r.ok ? r.clone().json() : null).then(a => {
      if (!a?.token) return;
      // The page's own film: its subtitles can be chosen already, and its stream ends with the page, also when its player never asks for it.
      if (id === watched() && !played) { pass ||= JSON.parse(sessionStorage.getItem('vibecast-pass')); stream = { film: id, token: a.token }; played = { ...a, film: id }; showSubtitles(); }
      // A stream that the page never takes would count as watched for minutes.
      setTimeout(() => { if (early.delete(url)) { endStream(id, a.token, auth); if (stream?.token === a.token) stream = null; } }, 20000);
      // The list with the subtitles drawn into the picture, or the one without, as the player chose last time.
      const chosen = listOf(a), list = {};
      if (!chosen) return;
      lists.set(new URL(chosen, location.href).href, list);
      return (given?.list && given.chosen === chosen ? Promise.resolve(given.list) : realFetch(chosen, { headers: auth }).then(r => r.ok ? r.text() : null)).then(x => {
        const h = x && header(x);
        const warm = h && warmKeys(h);
        // Handed over as a file of its own, which works because every piece in it has its full address.
        if (x && /<BaseURL>https:/.test(x) && !/<BaseURL>(?!https:)/.test(x)) list.file = URL.createObjectURL(new Blob([x], { type: 'application/dash+xml' }));
        return warm;
      }).catch(() => {});
    }).catch(() => {});
  }
  /**
   * On the way to a film: asks for its stream and the list of its pieces here, while the picture zooms, and leaves them for its page.
   * That page can then make the copy protection ready as soon as it starts, which is what takes longest.
   */
  async function prepare(id) {
    let tab, play;
    try { tab = JSON.parse(sessionStorage.getItem('cx-tab-id')); play = localStorage.getItem('vibecast-play'); } catch { return; }
    if (!id || !tab || !play || !pass?.token || pass.until < Date.now() + 15000) return;
    const url = new URL(play.replace('{id}', id), location.href).href, auth = { authorization: 'Bearer ' + pass.token };
    const r = await realFetch(url, { headers: { ...auth, 'x-cr-tab-id': tab } });
    if (isLimit(r)) { // Its page gets this answer, instead of asking twice more.
      try { sessionStorage.setItem('vibecast-stream', JSON.stringify({ url, body: await r.text(), status: r.status, when: Date.now() })); } catch { /* It asks for itself. */ }
      return;
    }
    const body = r.ok ? await r.text() : null, a = body && JSON.parse(body);
    if (!a?.token) return;
    const keep = more => { try { sessionStorage.setItem('vibecast-stream', JSON.stringify({ url, body, when: Date.now(), ...more })); } catch { /* Its page asks again. */ } };
    keep(); // The stream is the page's to end, even if the list is late.
    const chosen = listOf(a);
    const list = chosen && await realFetch(chosen, { headers: auth }).then(r => r.ok ? r.text() : null).catch(() => null);
    if (list) keep({ chosen, list });
    return { id, token: a.token };
  }
  let coming = null, away = false; // What it answers: { id, token }. And whether the page of the film was asked for.
  /** The film was not wanted after all, so the stream that was asked for ends. */
  function gaveUp() {
    if (away) window.stop();
    away = false;
    coming?.then(s => {
      if (!s) return;
      endStream(s.id, s.token);
      try { if (JSON.parse(JSON.parse(sessionStorage.getItem('vibecast-stream')).body).token === s.token) sessionStorage.removeItem('vibecast-stream'); } catch { /* Another film has its own there by now. */ }
    });
    coming = null;
  }
  /** Remembers which list of pieces the player takes, so that the next film can ask for the same one early. */
  function learn() {
    const kind = !ownSubtitles(played) && drawnIn();
    if (kind) try { localStorage.setItem('vibecast-hardsub', kind); } catch { /* Then the one without. */ }
  }
  /** The language of the subtitles drawn into the picture that plays, "none" without, or null when not known. */
  function drawnIn() {
    if (!played || !listed) return null;
    const same = u => u && new URL(u, location.href).href === listed;
    return Object.entries(played.hardSubs || {}).find(([, h]) => same(h.url))?.[0] || (same(played.url) ? 'none' : null);
  }

  window.fetch = function (what, options) {
    let answer;
    try {
      const href = new URL(what?.url || what, location.href).href;
      if (early.has(href) && typeof what === 'string' && !/^(post|put|delete)$/i.test(options?.method || '')) {
        const args = arguments;
        answer = early.get(href).then(r => r.ok || isLimit(r) ? r : realFetch.apply(this, args));
        early.delete(href);
      }
    } catch { /* Asked for as usual. */ }
    answer ||= realFetch.apply(this, arguments);
    try {
      if (isToken(what?.url || what)) {
        const copy = what instanceof Request ? null : [what, options];
        answer.then(r => r.clone().json()).then(t => { if (copy) again = copy; keepPass(t); }).catch(() => {});
      }
      const u = new URL(what?.url || what, location.href), film = u.pathname.match(/^\/playback\/v\d+\/(\w+)\/web\/\w+\/play$/)?.[1];
      if (film) {
        try { localStorage.setItem('vibecast-play', u.origin + u.pathname.replace(`/${film}/`, '/{id}/') + u.search); } catch { /* As above. */ }
        answer.then(r => { if (!r.ok) refuse(film, r); return r.ok ? r.clone().json() : null; }).then(t => { if (t?.token) { if (film === watched()) accept(); stream = { film, token: t.token }; const now = watched(), other = film !== now && plays.has(now) && !held && !changing; plays.set(film, { ...t, film }); if (!other) { played = plays.get(film); learn(); showSubtitles(); } } }).catch(() => {});
        return answer.then(bare);
      }
    } catch { /* Not an address. The page finds out by itself. */ }
    return answer;
  };
  const { open: realOpen, send: realSend, setRequestHeader: realHeader } = XMLHttpRequest.prototype, asked = new WeakMap();
  XMLHttpRequest.prototype.open = function (method, url) {
    const args = [...arguments];
    try {
      if (isToken(url)) asked.set(this, { method, url: String(url), headers: {} });
      const href = new URL(url, location.href).href;
      if (/^\/playback\/v\d+\/manifest\//.test(new URL(href).pathname)) {
        listed = href;
        learn();
        const list = lists.get(href);
        if (list?.file && /^get$/i.test(method)) { args[1] = list.file; lists.delete(href); }
      }
    } catch { /* As above. */ }
    return realOpen.apply(this, args);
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

  let starting = null; // Waited for once, not anew by each row.
  async function ready() {
    if (!pass || (Date.now() > pass.until && !again)) await (starting ??= Promise.race([first, new Promise((_, no) => setTimeout(no, 12000, new Error('Crunchyroll did not start')))]));
    if (Date.now() > pass.until && again) await renew();
    return { authorization: 'Bearer ' + pass.token };
  }
  let renewing = null;
  /** Asks for a new sign-in the way the page did, once at a time. */
  function renew() {
    const [url, how] = again; // With an end of its own: the page may have given up its own request since.
    return renewing ||= realFetch(url, { ...how, signal: AbortSignal.timeout(10000) }).then(r => r.json()).then(keepPass).finally(() => { renewing = null; });
  }
  async function ask(path, query = {}) {
    const get = async () => {
      const headers = await ready();
      return realFetch(`/content/v2/${path.replace('{account}', pass.account)}?${new URLSearchParams({ locale: navigator.language || 'en-US', ...query })}`, { headers, signal: AbortSignal.timeout(15000) });
    };
    // A connection that was lost while a film played only shows with the next request, so that one gets a second try.
    const r = await get().catch(async e => { if (!(e instanceof TypeError)) throw e; await new Promise(r => setTimeout(r, 300)); return get(); });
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
  // ---- Language: Japanese or English, and subtitles on or off ----
  // Every dub is an episode of its own. The language last heard in a series is kept for it, and the one last chosen with the button for
  // series not yet watched. Subtitles are kept for each language, so that Japanese can have them and English not.
  // An English dub has two kinds: the words that are spoken, and only what is written in the picture. Both count as subtitles in English.
  const store = 'vibecast-crunchyroll-language';
  const prefs = (() => { try { return JSON.parse(localStorage.getItem(store)) || {}; } catch { return {}; } })();
  prefs.series ||= {};
  prefs.subtitles ||= {};
  prefs.kinds ||= {}; // For each language heard: "words", "signs" or "none".
  const save = () => { try { localStorage.setItem(store, JSON.stringify(prefs)); } catch { /* Forgotten next time. */ } };
  const tongue = l => ({ 'ja-JP': 'Japanese', 'en-US': 'English' })[l] || (l ? new Intl.DisplayNames(['en'], { type: 'language' }).of(l) : '');
  /** The episode in the language wanted for its series, if there is one. Pictures on the series' own page open what they say. */
  function version(o, exact) {
    const m = o.episode_metadata || o, want = !exact && (prefs.series[m.series_id] || prefs.audio), v = want && m.versions?.find(v => v.audio_locale === want);
    return v?.guid || o.id;
  }
  /** Crunchyroll's player takes its subtitles from the profile: "none", or a language. */
  let subtitles;
  async function readSubtitles() {
    const r = await realFetch('/accounts/v1/me/profile', { headers: await ready() });
    if (r.ok) subtitles = (await r.json()).preferred_content_subtitle_language || null;
    if (subtitles && subtitles !== 'none' && subtitles !== prefs.language) { prefs.language = subtitles; save(); } // For when they are off there, and on here.
    return subtitles;
  }
  /** Chooses in the player's own menu of languages, out of sight. Gives back what use() does, or null without a menu. */
  async function inMenu(use) {
    const button = () => document.querySelector('[data-testid="track-selection-button"]'), menu = () => document.querySelector('[data-testid="audio-text-track-menu"]');
    if (!button()) return null;
    if (!document.getElementById('vibecast-quiet')) document.head.append(Object.assign(document.createElement('style'), { id: 'vibecast-quiet', textContent: 'html[vibecast-picking] [role=menu]:has([data-testid="audio-text-track-menu"]) { opacity: 0 !important }' }));
    document.documentElement.setAttribute('vibecast-picking', '');
    try {
      if (!menu()) button().click();
      for (let i = 0; i < 40 && !menu(); i++) await new Promise(r => setTimeout(r, 25));
      // The audio first, then the subtitles.
      return menu() ? use(...[...menu().querySelectorAll('[role=menu]')].map(s => [...s.querySelectorAll('[role=menuitemradio]')])) : null;
    } finally {
      await new Promise(r => setTimeout(r, 60));
      if (menu()) button()?.click();
      // The player's own buttons came up with the click. They go as they do when the pointer leaves.
      document.activeElement?.blur?.();
      for (const kind of ['mouseout', 'mouseleave']) document.querySelector('[data-testid="player-controls-root"]')?.dispatchEvent(new MouseEvent(kind, { bubbles: kind === 'mouseout' }));
      setTimeout(() => document.documentElement.removeAttribute('vibecast-picking'), 300);
    }
  }
  // While another language loads, the picture is dark and the timeline stays where it was: { id, at, length, paused }.
  let held = null, curtain = null, lifting;
  function hold(id, v) {
    held = { id, at: v ? timeOf(v) : 0, length: v ? lengthOf(v) : NaN, paused: !!v?.paused };
    curtain ||= Object.assign(document.createElement('div'), { id: 'vibecast-curtain' });
    curtain.style.cssText = 'position: absolute; inset: 0; background: #000; opacity: 0; transition: opacity .16s; pointer-events: none; z-index: 2';
    v?.parentElement?.append(curtain);
    curtain.getBoundingClientRect();
    curtain.style.opacity = '1';
    clearTimeout(lifting);
    lifting = setTimeout(release, 15000); // Whatever went wrong, the film is not kept in the dark.
  }
  function release() {
    clearTimeout(lifting);
    held = changing = null;
    captions.refresh();
    if (!curtain) return;
    const c = curtain;
    c.style.opacity = '0';
    setTimeout(() => { if (!held) c.remove(); }, 300);
  }
  /** The page's own player, or null. */
  function ownPlayer() {
    try {
      const root = document.querySelector('[data-testid="player-controls-root"]');
      let part = root?.[Object.keys(root).find(k => k.startsWith('__reactFiber'))];
      for (let i = 0; part && i < 30; part = part.return, i++)
        for (let c = part.dependencies?.firstContext; c; c = c.next) {
          const own = Object.values(c.memoizedValue?.viewModelContainer ?? {}).find(m => typeof m?._player?.seek === 'function')?._player;
          if (own) return own;
        }
    } catch { /* The page is built differently now. */ }
    return null;
  }
  /** Goes to a place in the episode. A far jump goes through the page's own player: it loads that part at once, where the video alone has it load all that lies between. */
  function go(v, s) {
    const parts = partsNow(), to = inStream(s, parts);
    if (Math.abs(to - v.currentTime) > 15) {
      // Its own timeline has some of those parts and leaves others out.
      try { const own = ownPlayer(); if (own) { own.seek(inEpisode(to, parts.map(p => ({ ...p, track: p.timeline })))); return; } } catch { /* The video itself, then. */ }
    }
    v.currentTime = to;
  }
  /** The other version plays. It starts some seconds early, so it first goes to the right place, still in the dark. */
  async function arrive(v) {
    const h = held;
    if (h.starts && h.paused) v.pause(); // It was paused before it began, so it is not heard either.
    // The player also goes to its own place once more, so this looks until the film really runs from here.
    for (let still = 0, sent = 0, end = performance.now() + 5000; still < 3 && performance.now() < end && held === h; await new Promise(r => setTimeout(r, 25))) {
      const off = timeOf(v) - h.at;
      if (off < -0.4 || off > 1.5) { still = 0; if (!v.seeking && performance.now() - sent > 400) { sent = performance.now(); go(v, h.at); } } else if (!v.seeking && v.readyState > 2) still++;
    }
    if (held !== h) return;
    if (h.paused) v.pause(); else if (h.starts && v.paused) v.play().catch(() => {});
    release();
  }

  let changing = null; // The language being changed to, until it plays.
  /** Changes to the other version of this episode, at the same place. This one plays on until the other is ready to take over. */
  async function speak(to, { say, swap }) {
    const o = await now(), m = o?.episode_metadata, v = m?.versions?.find(v => v.audio_locale === to);
    if (!v) { say(`This episode has no ${tongue(to)} version`); return; }
    if (swap?.('/watch/' + v.guid)) return; // This one does not play yet.
    changing = to;
    await Promise.race([getReady(v.guid).catch(() => {}), new Promise(r => setTimeout(r, 3000))]);
    const f = film();
    hold(v.guid, f);
    await new Promise(r => setTimeout(r, 160));
    if (f && !f.ended) held.at = timeOf(f);
    try { sessionStorage.setItem('vibecast-at', JSON.stringify({ id: v.guid, at: held.at, when: Date.now() })); } catch { /* It starts where the account says. */ }
    const chosen = await inMenu(audio => { const item = audio?.find(i => i.getAttribute('aria-label') === tongue(to)); item?.click(); return !!item; });
    if (!chosen) location.assign('/watch/' + v.guid);
  }
  /** Asks for the stream, the list of its pieces and the copy protection of another version, as at the start of a film. */
  async function getReady(id) {
    const tab = JSON.parse(sessionStorage.getItem('cx-tab-id')), play = localStorage.getItem('vibecast-play');
    if (!tab || !play) return;
    const url = new URL(play.replace('{id}', id), location.href).href, auth = await ready();
    earlyKeys();
    await ahead(id, url, auth, realFetch(url, { headers: { ...auth, 'x-cr-tab-id': tab } }));
  }
  async function changeAudio(tools) {
    if (changing) return;
    try {
      const m = (await now())?.episode_metadata, to = m?.audio_locale === 'ja-JP' ? 'en-US' : 'ja-JP';
      if (!m) { tools.say('The language can\'t be changed right now'); return; }
      if (m.versions?.some(v => v.audio_locale === to)) { prefs.series[m.series_id] = prefs.audio = to; save(); }
      tools.say(`Changing to ${tongue(to)}`);
      await speak(to, tools);
    } catch (e) { console.warn('VibeCast', e); tools.say('Couldn\'t change the language'); release(); }
  }

  // ---- Subtitles drawn here ----

  const captions = vibecastCaptions({ film: () => held ? null : film(), clock: v => partsNow().some(p => !p.track && v.currentTime >= p.start && v.currentTime < p.end) ? -1 : timeOf(v) });
  // For questions about the episode, also while its subtitles are off. Those of the words are ready since it began. Null while there are none.
  let quiet = { of: null, lines: [] };
  async function readQuietly() {
    const a = played, has = kindsOf(a), wanted = has.words || has.signs;
    if (quiet.of !== a) quiet = { of: a, lines: [], wait: wanted ? captions.read(wanted).catch(e => { console.warn('VibeCast', e); return []; }) : [] };
    const mine = quiet;
    mine.lines = await mine.wait || [];
    return mine.lines;
  }
  const words = () => kindNow() === 'words' && ownSubtitles(played);
  window.__vibecastSaid = () => {
    const v = film(), at = v && !held ? timeOf(v) : -1;
    if (at < 0) return null;
    if (!words()) readQuietly();
    const lines = words() ? captions.until(at) : quiet.of === played ? quiet.lines.filter(l => l[0] <= at) : [];
    return lines.length ? lines : null;
  };
  // All of the episode, to find a scene in it.
  window.__vibecastScript = async () => !film() || held ? [] : words() ? captions.all() : readQuietly();
  /** What this film has, in the language of the profile: { words, signs }, each a list of files, or null. */
  function kindsOf(a) {
    const { signs, words } = filesOf(a), own = subtitles && !/^(none|on)$/.test(subtitles) ? subtitles : prefs.language || navigator.language || 'en-US';
    const has = l => signs[l]?.url || words[l]?.url, all = [...Object.keys(signs), ...Object.keys(words)].filter(has);
    const l = [own, all.find(x => x.split('-')[0] === own.split('-')[0]), 'en-US', all[0]].find(x => x && has(x));
    if (!l) return { words: null, signs: null };
    const file = f => f?.url ? [f] : [];
    // A dub in the same language has its words in the captions. Its "subtitles" are only what is written in the picture.
    if (a.audioLocale?.split('-')[0] === l.split('-')[0]) return { words: words[l]?.url ? [...file(signs[l]), words[l]] : null, signs: signs[l]?.url ? [signs[l]] : null };
    return { words: signs[l]?.url ? [signs[l]] : file(words[l]), signs: null };
  }
  /** The kind wanted for the language heard. Without a choice here yet, what was chosen before, and then what the profile says. */
  function kindNow(a = played) {
    const has = kindsOf(a), before = prefs.subtitles[a?.audioLocale] || subtitles, want = prefs.kinds[a?.audioLocale] || (before === 'none' ? 'none' : 'words');
    return has[want] ? want : want === 'words' && has.signs ? 'signs' : 'none';
  }
  /** The film moves for the first time, but was moved or paused before that. */
  function begins({ at, paused }) {
    const v = film();
    if (held || !v) return;
    held = { id: watched(), at: at ?? timeOf(v), length: lengthOf(v), paused, arrived: true, starts: true };
    clearTimeout(lifting);
    lifting = setTimeout(release, 15000);
    arrive(v);
  }
  const kindWords = () => { const has = kindsOf(played); return !has.words && !has.signs ? 'No subtitles' : { words: 'Subtitles on', signs: has.words ? 'Signs only' : 'Subtitles for signs', none: 'Subtitles off' }[kindNow()]; };
  async function showSubtitles() {
    const a = played;
    if (!ownSubtitles(a)) { captions.show([]).catch(() => {}); return; }
    if (subtitles === undefined) await Promise.race([readSubtitles().catch(() => {}), new Promise(r => setTimeout(r, 3000))]);
    if (a !== played) return;
    const has = kindsOf(a);
    captions.prepare([...has.words || [], ...has.signs || []]); // So that a change shows at once.
    await captions.show(has[kindNow(a)] || []).catch(e => console.warn('VibeCast', e));
  }
  // The page can ask about another film than the one it plays, such as the next one. The lines always belong to the one that plays, also
  // when it was asked about before the page changed to it.
  document.addEventListener('playing', e => {
    const id = watched(), mine = id && plays.get(id);
    if (e.target.tagName !== 'VIDEO' || !mine || held || changing || played?.film === id) return;
    played = mine;
    learn();
    showSubtitles();
  }, true);
  /** A line for web.log about the timing of the lines, without what is watched. */
  const note = (what, about = 'subtitles: ') => window.chrome?.webview?.postMessage({ vibecast: 'note', what: (about + what).slice(0, 300) });
  let toNote = 0;
  /** Some seconds after the film starts or jumps: whether its clock, that of the page's player and the lines agree. */
  function noteSoon() {
    clearTimeout(toNote);
    toNote = setTimeout(async () => {
      const v = film(), a = played;
      if (!v || held || v.paused || !ownSubtitles(a)) return;
      const from = v.currentTime, began = performance.now();
      await new Promise(r => setTimeout(r, 5000));
      if (film() !== v || held || v.paused || v.seeking) return;
      const now = v.currentTime, ran = (performance.now() - began) / 1000, own = await Promise.resolve(ownPlayer()?.getCurrentTime?.()).catch(() => null), t = captions.timing();
      note(`${kindNow(a)}, heard ${a.audioLocale}, ${t.files.join(' and ') || 'none'}; film ${now.toFixed(2)} of ${v.duration.toFixed(2)}, episode ${timeOf(v).toFixed(2)}, parts ${partsNow().map(p => `${p.type} ${p.start}-${p.end}`).join(' ') || 'none'}, player ${Number.isFinite(own) ? own.toFixed(2) : '?'}, ${(now - from).toFixed(2)} s in ${ran.toFixed(2)} s at ${v.playbackRate}x, latest line ${t.late.toFixed(2)} s late${document.hidden ? ', page hidden' : ''}`);
    }, 5000);
  }
  for (const what of ['playing', 'seeked']) document.addEventListener(what, e => { if (e.target.tagName === 'VIDEO' && watched()) noteSoon(); }, true);
  async function nextKind({ say }) {
    const has = kindsOf(played), all = ['words', 'signs', 'none'].filter(k => k === 'none' || has[k]);
    if (all.length < 2) { say('This episode has no subtitles'); return; }
    const to = all[(all.indexOf(kindNow()) + 1) % all.length];
    prefs.kinds[played.audioLocale] = to;
    save();
    try { await captions.show(has[to] || []); } catch (e) { console.warn('VibeCast', e); say('Couldn\'t load the subtitles'); return; }
    say({ words: 'Subtitles on', signs: has.words ? 'Only signs and titles' : 'This version only has subtitles for signs and titles', none: 'Subtitles off' }[to]);
  }

  async function changeSubtitles(tools) {
    if (ownSubtitles(played)) { if (!held) await nextKind(tools); return; }
    const { say } = tools;
    try {
      const audio = (await now())?.episode_metadata?.audio_locale;
      const done = await inMenu((_, all = []) => {
        const none = all.find(i => i.getAttribute('aria-label') === 'None') || all.at(-1), on = all.find(i => i.getAttribute('aria-checked') === 'true');
        if (on && on !== none) { none.click(); return 'off'; }
        const pick = all.find(i => i !== none && !/\[CC\]/.test(i.getAttribute('aria-label'))) || all.find(i => i !== none);
        pick?.click();
        return pick ? 'on' : 'missing';
      });
      if (!done) { say('Subtitles can\'t be changed right now'); return; }
      if (done === 'missing') { say('This episode has no subtitles'); return; }
      say(done === 'on' ? 'Subtitles on' : 'Subtitles off');
      subtitles = done === 'on' ? 'on' : 'none';
      // The player keeps the choice in the profile. It is kept here too, for the next time this language is chosen.
      setTimeout(async () => { const s = await readSubtitles().catch(() => null); if (audio && s) { prefs.subtitles[audio] = s; save(); } }, 1500);
    } catch (e) { console.warn('VibeCast', e); say('Couldn\'t change the subtitles'); }
  }
  const audioWords = () => { const l = known && known.id === watched() && known.episode_metadata?.audio_locale; return changing ? `${tongue(changing)}…` : l ? tongue(l) : 'Audio'; };
  // The player can draw subtitles into the picture even when the profile asks for none, as it does for a dub.
  const subtitleWords = () => { if (ownSubtitles(played)) return kindWords(); const d = drawnIn(); return d && d !== 'none' ? 'Subtitles on' : subtitles == null ? 'Subtitles' : subtitles === 'none' ? 'Subtitles off' : 'Subtitles on'; };

  function episode(o, named = true, more = {}, exact = false) {
    const m = o.episode_metadata || o, n = m.episode || m.episode_number, minutes = Math.round(m.duration_ms / 60000);
    const line = named => [named && m.series_title, named && m.season_number && n ? `S${m.season_number} E${n}` : n && `Episode ${n}`].filter(Boolean).join(' · '), about = line(named), opens = version(o, exact);
    return { start: { title: o.title, by: line(true), length: m.duration_ms / 1000 || 0, film: isFilm(o), at: places.get(opens) }, id: o.id, title: o.title, words: o.description || '', about, number: n || '', image: picture(o, 600, 'thumbnail'), wide: picture(o, 1600, 'thumbnail'), length: minutes ? `${minutes} min` : '', url: '/watch/' + opens, ...(m.series_id ? { from: { id: o.id, series_id: m.series_id, series_title: m.series_title, season_id: m.season_id, film: isFilm(o) } } : {}), ...more };
  }
  const any = (o, more) => !o ? null : o.type === 'episode' || o.episode_metadata ? episode(o, true, more) : o.type === 'series' || o.type === 'movie_listing' ? { ...series(o), ...more } : null;

  // Where each episode starts when it is opened, in seconds, as far as Crunchyroll has said. One that was watched starts over.
  const places = new Map(), startOf = h => !h || h.fully_watched ? 0 : h.playhead || 0;
  // Crunchyroll only counts an episode as watched at its very end. The closing song and what follows it take up to two and a half minutes.
  const markOf = (at, length, whole) => vibecastProgress(at, length, !!whole || at > length * .85 && length - at <= 150);
  /**
   * How far the person is with each of these episodes, as something to ask for one of them. Every dub has a place of its own, so those in
   * the languages that may have been heard count too. Nothing is told to Crunchyroll by this.
   */
  async function marksOf(all) {
    const facts = o => o.episode_metadata || o, spoken = new Set(['ja-JP', 'en-US', prefs.audio, ...Object.values(prefs.series)]);
    const kinds = o => [o.id, ...(facts(o).versions || []).filter(v => v.guid !== o.id && spoken.has(v.audio_locale)).map(v => v.guid)];
    const ids = [...new Set(all.filter(o => o && facts(o).duration_ms).flatMap(kinds))], heads = new Map();
    await ready();
    if (pass.account) await Promise.all(Array.from({ length: Math.ceil(ids.length / 100) }, async (_, i) => {
      const part = ids.slice(i * 100, i * 100 + 100);
      for (const h of (await ask('{account}/playheads', { content_ids: part.join(',') })).data || []) heads.set(h.content_id, h);
      for (const id of part) places.set(id, startOf(heads.get(id)));
    })).catch(e => console.warn('VibeCast', e)); // Then they come without.
    return o => {
      const mine = heads.size && o ? kinds(o).map(id => heads.get(id)).filter(Boolean) : [];
      const last = mine.sort((a, b) => String(b.last_modified).localeCompare(String(a.last_modified)))[0];
      return last ? markOf(last.playhead, facts(o).duration_ms / 1000, mine.some(h => h.fully_watched)) : {};
    };
  }
  const markedList = async all => { const marks = await marksOf(all); return all.map(o => any(o, marks(o))); };

  async function list(query, start = 0) {
    const n = 30, a = await ask('discover/browse', { n, start, ...query });
    // Every dub is an episode of its own. One of them is enough here.
    const known = new Set(), once = o => { const m = o.episode_metadata, k = m ? `${m.series_id} ${m.season_number} ${m.episode}` : o.id; return !known.has(k) && known.add(k); };
    return { items: await markedList((a.data || []).filter(once)), more: a.data?.length === n ? () => list(query, start + n) : null };
  }
  /** Lists that hold where the person stopped, beside the episode itself. */
  const mine = async (path, query, also) => {
    const all = (await ask(path, query)).data || [];
    also?.(all);
    return {
      items: all.map(d => {
        if (d.panel) places.set(d.panel.id, startOf(d));
        return any(d.panel, markOf(d.playhead, d.panel?.episode_metadata?.duration_ms / 1000, d.fully_watched));
      }),
    };
  };
  const going = () => mine('discover/{account}/history', { n: 20 }, tellAll), watchlist = () => mine('discover/{account}/watchlist', { n: 100, order: 'desc' });

  // ---- What was watched, for VibeCast's suggestions on this PC ----

  let toldSeen = false;
  /** Crunchyroll's list of what was watched, episode by episode, as one entry for each series in a part of it. */
  async function tellSeen() {
    if (toldSeen) return;
    toldSeen = true;
    try { await ready(); } catch (e) { console.warn('VibeCast', e); return; }
    const whose = pass.profile || pass.account;
    if (!pass.account || !whose) return;
    await vibecastSeenGently({
      whose, when: h => Date.parse(h.date_played) || 0, stop: () => document.hidden, note: what => note(what, ''),
      load: async at => { const a = await ask('{account}/watch-history', { page_size: 100, page: at + 1 }), all = a.data || []; return { items: all, total: a.total, end: all.length < 100 }; },
      async tell(items) {
        const found = new Map(); // By series, the latest first.
        for (const h of items) {
          const o = h.panel, m = o?.episode_metadata, id = m?.series_id, when = Date.parse(h.date_played) / 1000;
          if (id && m.series_title && !found.has(id)) found.set(id, { id, title: m.series_title, series: !isFilm(o), last: isFilm(o) ? undefined : [m.season_number && m.episode ? `S${m.season_number} · E${m.episode}` : '', o.title].filter(Boolean).join(' · '), ...(when > 0 ? { when: Math.floor(when) } : {}) });
        }
        const list = [...found.values()];
        if (!list.length) return;
        // The year only helps to tell titles apart, so it is left out when it does not come.
        const some = (await ask('cms/objects/' + list.slice(0, 50).map(s => s.id).join(',')).catch(() => null))?.data || [];
        for (const o of some) { const y = o.series_metadata?.series_launch_year, s = found.get(o.id); if (s && y > 0) s.year = y; }
        window.chrome?.webview?.postMessage({ vibecast: 'seen', list });
      },
    });
  }

  setTimeout(() => { if (watched()) tellSeen(); }, 60000); // A film that is on has started well before.

  const genres = [['Action', 'action'], ['Fantasy', 'fantasy'], ['Comedy', 'comedy'], ['Romance', 'romance'], ['Adventure', 'adventure'], ['Drama', 'drama'], ['Sci-fi', 'sci-fi'], ['Slice of life', 'slice of life'], ['Sports', 'sports'], ['Supernatural', 'supernatural'], ['Thriller', 'thriller']];
  // ---- What goes on, for the home page of VibeCast ----

  const post = (vibecast, more) => window.chrome?.webview?.postMessage({ vibecast, ...more }), lastTold = 'vibecast-told';
  /** An episode or film as that page keeps it. Begun, it is the very version that was begun, because each dub has a place of its own. */
  const kept = (o, at) => {
    const m = o.episode_metadata || o, e = episode(o, false);
    return { id: at > 0 ? o.id : e.url.split('/').pop(), of: m.series_id, title: m.series_title || o.title, detail: isFilm(o) ? '' : [m.season_number && m.episode ? `S${m.season_number} · E${m.episode}` : e.about, o.title].filter(Boolean).join(' · '), image: e.wide || e.image, at: at || 0, length: m.duration_ms / 1000 || 0, series: !isFilm(o) };
  };
  /** The same, or the next episode when this one is over. Null when nothing comes after it. */
  async function goingOn(o, at, whole) {
    const m = o.episode_metadata;
    if (!markOf(at, m.duration_ms / 1000, whole).done) return kept(o, at);
    if (isFilm(o)) return null;
    const next = await after(o.id, m);
    return next && kept({ ...next, episode_metadata: { series_title: m.series_title, ...(next.episode_metadata || next) } }, 0);
  }
  /** Crunchyroll's own list, which also knows what was watched elsewhere. */
  async function tellAll(all) {
    try {
      const found = await Promise.all(all.filter(d => d.panel?.episode_metadata).slice(0, 12).map(d => goingOn(d.panel, d.playhead || 0, d.fully_watched).catch(() => null)));
      // It learns late of what was on just now, so that comes from here.
      let last = null;
      try { last = JSON.parse(sessionStorage.getItem(lastTold)); } catch { /* Nothing was on. */ }
      const fresh = last?.of && last.account === pass?.profile && Date.now() - last.when < 120000 ? last : null, seen = new Set();
      const list = [fresh?.place, ...found.filter(p => p?.of !== fresh?.of)].filter(p => p && !seen.has(p.of || p.id) && seen.add(p.of || p.id)).slice(0, 12);
      post('places', { list });
      post('note', { what: `continue watching: ${all.length} from Crunchyroll, ${list.length} for the home page` });
    } catch (e) { console.warn('VibeCast', e); }
  }
  /** Where the film on this page is. */
  async function tell() {
    const v = film(), id = watched(), at = v && timeOf(v), long = v && lengthOf(v);
    if (!v || !id || held || changing || !(at > 20) || !(long > 0)) return;
    const o = await now().catch(() => null), m = o?.episode_metadata;
    if (!m || o.id !== id || watched() !== id) return;
    const over = !!markOf(at, m.duration_ms / 1000 || long, v.ended).done, next = over ? await goingOn(o, at, true).catch(() => null) : null;
    const place = over ? next : kept(o, at);
    try { sessionStorage.setItem(lastTold, JSON.stringify({ of: m.series_id, account: pass?.profile, when: Date.now(), place })); } catch { /* The list tells it later. */ }
    post('place', place || { ...kept(o, at), done: true });
  }
  setInterval(() => { if (film()?.paused === false) tell(); }, 15000);
  for (const what of ['pause', 'ended']) document.addEventListener(what, e => { if (e.target.tagName === 'VIDEO') tell(); }, true);
  // Whoever opens a film from the home page never comes by the list, so it is asked for here once the film plays.
  let askedList = false;
  document.addEventListener('playing', async e => {
    if (askedList || e.target.tagName !== 'VIDEO' || !watched()) return;
    askedList = true;
    now().catch(() => {}); // So that a pause can be told at once.
    await new Promise(r => setTimeout(r, 3000));
    try { await ready(); if (pass.account) await going(); } catch (x) { console.warn('VibeCast', x); }
  }, true);

  const film = () => { const all = [...document.querySelectorAll('video')]; return all.find(v => v.readyState > 0) || (held && all[0]) || null; };
  const watched = () => location.pathname.match(/\/watch\/(\w+)/)?.[1];
  let known = null; // The episode on screen.
  async function now() {
    if (known?.id !== watched()) known = (await ask('cms/objects/' + watched())).data?.[0] || null;
    return known;
  }
  if (watched()) { now().catch(() => {}); readSubtitles().catch(() => {}); } // Ready before the buttons are asked for.

  /** What the bar says of the film before it plays: its name, how long it is and where it will start. */
  async function facts() {
    const id = watched();
    const [o, a] = await Promise.all([now(), ready().then(() => ask('{account}/playheads', { content_ids: id }))]);
    if (!o?.episode_metadata || watched() !== id) return;
    const { title, by, length, film } = episode(o).start;
    tv.learned({ title, by, length, film, at: startOf(a.data?.find(h => h.content_id === id)) });
  }

  // Each new episode on this page: a version changed to goes on where the other one was, and one that the site opened by itself, such as
  // the next episode, is changed to the language of the series if it has another.
  let heard = null, versions = [], opened = watched();
  document.addEventListener('playing', async e => {
    const id = watched();
    if (e.target.tagName !== 'VIDEO' || !id) return;
    if (held?.id === id && !held.arrived) { held.arrived = true; arrive(e.target); }
    if (id === heard) return;
    const same = versions.includes(id); // Another version of the episode before it, so somebody chose it.
    heard = id;
    versions = [];
    try {
      const at = JSON.parse(sessionStorage.getItem('vibecast-at'));
      if (at?.id === id) { sessionStorage.removeItem('vibecast-at'); if (!held && Date.now() - at.when < 30000 && Math.abs(timeOf(e.target) - at.at) > 1) e.target.currentTime = inStream(at.at); }
      const m = (await now())?.episode_metadata;
      if (!m || watched() !== id) return;
      versions = (m.versions || []).map(v => v.guid);
      if (changing === m.audio_locale && !held) changing = null;
      const want = prefs.series[m.series_id];
      if (id !== opened && !same && want && want !== m.audio_locale && !changing && m.versions?.some(v => v.audio_locale === want)) { speak(want, { say: () => {} }).catch(x => { console.warn('VibeCast', x); release(); }); return; }
      prefs.series[m.series_id] = m.audio_locale;
      save();
    } catch (x) { console.warn('VibeCast', x); }
  }, true);

  // The first licence request after the browser starts takes Windows seconds, which is most of the wait for a film. So Windows gets ready
  // while the person is still choosing, with a request that is never sent anywhere. Its header is one the player could ask for.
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
      // The same kind of protection as the player used last time, which can differ between PCs.
      let wanted;
      try { wanted = JSON.parse(localStorage.getItem('vibecast-drm')); } catch { /* The usual one. */ }
      const access = await navigator.requestMediaKeySystemAccess(wanted?.system || 'com.microsoft.playready', [wanted?.config || { initDataTypes: ['cenc'], audioCapabilities: [{ contentType: 'audio/mp4; codecs="mp4a.40.2"' }], videoCapabilities: [{ contentType: 'video/mp4; codecs="avc1.640028"' }] }])
        .catch(() => navigator.requestMediaKeySystemAccess('com.microsoft.playready', [{ initDataTypes: ['cenc'], audioCapabilities: [{ contentType: 'audio/mp4; codecs="mp4a.40.2"' }], videoCapabilities: [{ contentType: 'video/mp4; codecs="avc1.640028"' }] }]));
      warm.keys = await makeKeys.call(access);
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
    } catch (e) { console.warn('VibeCast', e); openPanel('About', 'Couldn\'t load this.'); }
  }
  /** Crunchyroll lists a film as a series of its own name, with a single episode that has no number. */
  function isFilm(o) { const m = o.episode_metadata; return !!m && !m.episode && !!o.title?.startsWith(m.series_title); }
  const kind = () => !known || known.id !== watched() || !known.episode_metadata ? '' : isFilm(known) ? 'film' : 'show';
  /** The same before its page is there, from what the screen knew of it. */
  const kindOf = ({ facts }) => kind() || (facts() && 'film' in facts() ? facts().film ? 'film' : 'show' : '');
  const within = (ms, what) => Promise.race([what, new Promise((_, no) => setTimeout(no, ms, new Error('Crunchyroll took too long')))]);
  let pressed = false;
  /** What a button does that has to ask Crunchyroll first. It says so when that takes a moment, and a second press does not start it twice. */
  async function asking(say, does) {
    if (pressed) return;
    pressed = true;
    const slow = setTimeout(say, 400, 'Loading…');
    try { await does(); } catch (e) { console.warn('VibeCast', e); clearTimeout(slow); say('Couldn\'t reach Crunchyroll. Try again.'); } finally { clearTimeout(slow); pressed = false; }
  }
  /** Leaves the film for the page of its series, at this episode. */
  const toPage = ({ leaveTo, say }) => asking(say, async () => {
    const id = watched(), m = (await within(6000, now()))?.episode_metadata;
    if (!m) throw new Error('Crunchyroll names no series for this');
    // The series is known already. Where the episode is on its page is only nice to have, so that is not waited for long.
    const { arg, place } = await seriesSoon(id, m);
    if (watched()) leaveTo('series', arg, watched() === id ? place : {}); // It may have gone on to the next episode meanwhile.
  });
  const seriesSoon = (id, m) => within(3000, seriesOf(id, m)).catch(e => { console.warn('VibeCast', e); return { arg: { id: m.series_id, title: m.series_title, words: '' }, place: {} }; });
  /** Goes on to the next episode, also from the last one of a season to the first of the next. */
  const toNext = ({ say, goTo }) => asking(say, async () => {
    const id = watched(), m = (await within(6000, now()))?.episode_metadata;
    if (!m) throw new Error('Crunchyroll names no series for this');
    const next = await within(8000, after(id, m));
    if (watched() !== id) return; // It went on by itself.
    if (next) goTo(episode(next)); else say('This is the last episode');
  });

  // ---- Skip intro and Next episode, offered at their place in the film ----

  // Crunchyroll keeps where the opening and the credits are in a small file for each episode, in seconds of the episode. Its own button
  // for them is only there for some seconds, and none leads to the next episode.
  const siteSkips = new CSSStyleSheet();
  siteSkips.replaceSync('html[vibecast-offers] :is([data-testid="skipButton"], [data-testid="skipIntroIcon"], [data-testid="player-controls-root"] button:has([data-testid^="skip-"])) { opacity: 0 !important; pointer-events: none !important }');
  document.adoptedStyleSheets.push(siteSkips);
  let marks = null; // { id, intro, recap, credits, preview, known, next, asked }
  const skipFile = async id => { const r = await window.fetch(`https://static.crunchyroll.com/skip-events/production/${id}.json`); return r.ok ? r.json() : null; };
  function marksNow() {
    const id = watched();
    if (!id) return marks = null;
    if (marks?.id === id) return marks;
    const mine = marks = { id };
    skipFile(id).then(f => {
      for (const k of ['recap', 'intro', 'credits', 'preview']) { const p = f?.[k]; if (p && p.end > p.start && p.start >= 0) { mine[k] = { from: p.start, to: p.end }; mine.known = true; } }
      note(['recap', 'intro', 'credits', 'preview'].map(k => mine[k] ? `${k} ${mine[k].from}-${mine[k].to}` : '').filter(Boolean).join(', ') || 'nothing is known', 'skips: ');
    }).catch(e => console.warn('VibeCast', e)); // Many episodes have none. The end is offered all the same.
    return mine;
  }
  /** The episode after this one, asked for shortly before it is offered. Undefined until that is known, null after the last one. */
  function nextSoon(mine) {
    if (mine.asked) return;
    mine.asked = true;
    (async () => {
      const o = await now(), m = o?.episode_metadata;
      if (o?.id !== mine.id || !m) throw new Error('Crunchyroll says nothing about this episode');
      mine.next = isFilm(o) ? null : await after(mine.id, m);
    })().catch(e => { console.warn('VibeCast', e); setTimeout(() => { mine.asked = false; }, 10000); });
  }
  function offer(at, long, tools) {
    const mine = marksNow();
    if (!mine) return null;
    for (const k of ['recap', 'intro']) { const p = mine[k]; if (p && at >= p.from && at < p.to - 1) return { label: 'Skip ' + k, to: Math.min(p.to, long - 1) }; }
    const c = mine.credits && mine.credits.from > long / 2 ? mine.credits : null; // Now and then they are at the start instead.
    if (at > (c?.from ?? long) - 90 || at > long - 120) nextSoon(mine);
    // What follows the credits is a scene when it is long, and that is left alone until its end.
    const scene = c && long - c.to > 45 && !(mine.preview && mine.preview.from - c.to < 15);
    if (!(at >= long - 20 || (c && at >= c.from && !(scene && at >= c.to)))) return null;
    if (mine.next) return { label: 'Next episode', run: () => tools.goTo(episode(mine.next)) };
    return scene && at < c.to - 1 && mine.next === null ? { label: 'Skip credits', to: c.to } : null;
  }

  async function after(id, m) {
    const { seasons, i, all, e } = await findIn(id, m) || {};
    if (!e) throw new Error('Crunchyroll does not list this episode');
    return all[all.indexOf(e) + 1] || (seasons[i + 1] && (await episodesOf(seasons[i + 1].id))[0]) || null;
  }
  /** The page of the series that an episode belongs to, and where the episode is on it. */
  async function seriesOf(id, m) {
    const [show, place] = await Promise.all([
      ask('cms/objects/' + m.series_id).then(a => a.data?.[0]).catch(() => null),
      placeOf(id, m).catch(e => { console.warn('VibeCast', e); return {}; }), // Then the page starts at its first season.
    ]);
    return { arg: { id: m.series_id, title: show?.title || m.series_title, words: show ? series(show).words : '' }, place };
  }
  /** The page of whatever has this id: a series, or the one an episode or a film belongs to. Null when Crunchyroll has nothing like that. */
  async function titleOf(id) {
    await ready();
    const o = (await ask('cms/objects/' + id)).data?.[0], m = o?.episode_metadata;
    if (o?.id !== id) return null;
    if (m?.series_id) return (await seriesSoon(id, m)).arg;
    return o?.type === 'series' ? { id: o.id, title: o.title, words: series(o).words } : null;
  }
  /** Where an episode is on the page of its series. Another dub of it, or of its season, can be the one that is listed there. */
  async function placeOf(id, m) {
    const { key, id: listed } = await spotOf(id, m) || {};
    return key ? { key, places: listed ? { [key]: listed } : {} } : {};
  }
  async function spotOf(id, m) {
    const found = await findIn(id, m);
    return found && { key: `Season ${found.i + 1}`, id: found.e?.id };
  }
  /** The season and the listed episode that belong to this one, among all of them. Null for a season that is not listed. */
  async function findIn(id, m) {
    const listed = (o, id) => o.id === id || o.versions?.some(v => v.guid === id);
    const seasons = await seasonsOf(m.series_id);
    let i = seasons.findIndex(s => s.id === m.season_id);
    if (i < 0) i = seasons.findIndex(s => listed(s, m.season_id));
    if (i < 0) return null;
    const all = await episodesOf(seasons[i].id), e = all.find(o => o.id === id) || all.find(o => listed(o, id));
    return { seasons, i, all, e };
  }
  // Asked for by the rows and by what looks for a place in them, so each answer serves both.
  const lately = new Map();
  function once(path) {
    const known = lately.get(path);
    if (known && Date.now() - known.when < 60000) return known.answer;
    const answer = ask(path).then(a => a.data || []);
    answer.catch(() => lately.delete(path));
    lately.set(path, { answer, when: Date.now() });
    return answer;
  }
  const seasonsOf = id => once(`cms/series/${id}/seasons`), episodesOf = id => once(`cms/seasons/${id}/episodes`);
  /** The episode to go on with, or null for a series that was never begun or is finished. */
  async function nextOf(id) {
    await ready();
    const n = pass.account && (await ask('discover/up_next/' + id)).data?.[0], m = n?.panel?.episode_metadata;
    return m && !n.never_watched && !n.fully_watched ? spotOf(n.panel.id, { series_id: id, ...m }) : null;
  }

  /** What the theme of a series is made of. The pictures for its colours are on this site itself, because a page can't read those of the other one. */
  async function looks(_, { id }) {
    const [o, kinds] = await Promise.all([ask('cms/objects/' + id).then(a => a.data[0]), ask('discover/categories', { guid: id }).then(a => a.data || [], () => [])]);
    // Some of the large pictures have empty bars at their edges, which the picture server can cut off.
    const art = (kind, width, first = '') => o.images_localized?.[kind]?.url?.replace('{:param}', `${first}fit=contain,format=auto,quality=85,width=${width}`);
    return { hero: art('hero_background', 1920, 'trim=border,') || picture(o, 1600, 'poster_wide'), logo: art('ultra_logo', 900), facts: series(o).about.split(' · '), genres: kinds.map(c => c.id), colours: [picture(o, 600, 'poster_wide'), picture(o, 240, 'poster_tall')] };
  }

  const tv = vibecastScreen({
    looks: (_, v) => v.link ? new Promise(() => {}) : looks(_, v),
    opensAt,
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
    rows(screen, arg, { add, addRows, addSeasons, startAt, learn }) {
      const popular = more => list({ type: 'series', sort_by: 'popularity', ...more });
      warmUp();
      if (subtitles === undefined) ready().then(readSubtitles).catch(() => {});
      if (screen === 'home') {
        setTimeout(tellSeen, 5000); // After the rows, which matter more.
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
        for (let i = 0; i < 10; i++) add(`#${i + 1}`, async () => { const c = (await feed)[i]; return c ? { name: c.title, items: await markedList((await ask('cms/objects/' + c.ids.join(','))).data || []) } : { items: [] }; });
        for (const [name, id] of genres.slice(0, 6)) add(name, () => popular({ categories: id }));
      }
      if (screen === 'watchlist') addRows(watchlist(), 'My watchlist', 'More', 'And more');
      if (screen === 'simulcast') addRows(popular({ is_simulcast: true }), 'This season', 'More', 'And more');
      if (screen === 'genres') for (const [name, id] of genres) add(name, () => popular({ categories: id }));
      if (screen === 'series' && arg.link) {
        // A link names a series, or one episode in any language. A title that isn't found here is looked for by its name.
        addSeasons(new Promise(() => {}), i => `Season ${i + 1}`, () => ({ items: [] }));
        within(10000, titleOf(arg.link)).catch(e => { console.warn('VibeCast', e); return null; }).then(a => a ? learn('series', a) : learn(arg.title ? 'search' : 'home', arg.title ? { query: arg.title } : {}));
      } else if (screen === 'series') {
        // The seasons are only known after asking, so each row waits for the same answer.
        const seasons = seasonsOf(arg.id);
        seasons.catch(() => {});
        startAt(() => nextOf(arg.id));
        addSeasons(seasons, i => `Season ${i + 1}`, async s => {
          const all = await episodesOf(s.id), marks = await marksOf(all);
          return { name: s.title, counted: true, items: all.map(o => episode(o, false, marks(o), true)) };
        });
      }
      if (screen === 'search') {
        const found = ask('discover/search', { q: arg.query, n: 30, type: 'series,movie_listing,episode' });
        found.catch(() => {});
        for (const [name, type] of [['Series', 'series'], ['Films', 'movie_listing'], ['Episodes', 'episode']]) add(name, async () => ({ items: await markedList((await found).data?.find(d => d.type === type)?.items || []) }));
      }
    },
    /** Where a title leads besides its film. An episode on the page of its own series leads nowhere else. */
    pageOf: (v, { screen, arg }) => v.from && !(screen === 'series' && arg?.id === v.from.series_id) ? { name: v.from.film ? 'film' : 'series', there: () => seriesSoon(v.from.id, v.from) } : null,
    closes: true, // Every film has a page of its own, so closing one loads the first page anew.
    covers: true, // Its page is there seconds before its player, so it stays covered until the film moves.
    leadIn: 0, // go() waits for the zoom itself, while it asks for the stream. The picture stays while the player starts.
    async go(url) {
      // The film's page asks for its stream early only with a sign-in that still holds, which runs out after five minutes on this screen.
      const fresh = pass && again && pass.until < Date.now() + 20000 && renew().catch(() => {});
      const wait = ms => new Promise(r => setTimeout(r, ms));
      const signedIn = Promise.race([fresh, wait(400)]), mine = coming = signedIn.then(() => prepare(url.match(/\/watch\/(\w+)/)?.[1])).catch(() => {});
      // The zoom gets going first. Waiting for the stream here costs nothing: the film's page would wait for the same answers.
      await Promise.all([wait(250), signedIn.then(() => Promise.race([mine, wait(1500)]))]);
      if (coming !== mine) return; // Back was pressed.
      away = true;
      location.assign(url);
    },
    film,
    // Its player's own buttons and line stay out of sight, so there is one look, whatever brought them up. Skip buttons and messages stay.
    ownBar: '[data-testid="top-controls-autohide"], [data-testid="bottom-controls-autohide"], [data-testid="top-gradient-background"]',
    bar: up => captions.raise(up),
    seek: {
      at: () => { const v = !held && film(); return held ? held.at : v ? timeOf(v) : undefined; },
      length: () => { const v = film(); return held ? held.length : v && Number.isFinite(v.duration) ? lengthOf(v) : NaN; },
      to: s => { if (held) held.at = s; else { const v = film(); if (v) go(v, s); } },
    },
    // Its logo is a part of the stream too, and is over in a moment.
    advert: () => { const v = !held && film(); return !!v && partsNow().some(p => !p.track && p.end - p.start > 12 && v.currentTime >= p.start && v.currentTime < p.end); },
    begins, gaveUp, offer, offersKnown: () => !!marks?.known && marks.id === watched(),
    /** Its player gives up a long pause, and its page then leaves for the one of the series. It does the latter after a last episode too. */
    rests: true, toPage,
    /** Subtitles need the answer about the stream, and those that only the player can change need the player. The rest needs the episode's facts. */
    waits: id => !watched() || (id === 'subtitles' ? !ownSubtitles(played) : /^(next|audio|page|about)$/.test(id) && known?.id !== watched()),
    holding: () => !!held,
    paused: () => held ? held.paused : !!film()?.paused,
    toggle() { if (held) held.paused = !held.paused; else window.__vibecast?.toggle(undefined, true); },
    /** The page asks for a sign-in or a subscription instead of playing, or says why it can't, such as too many streams at once. */
    isFilm: path => /\/watch\//.test(path),
    refused: isRefused,
    blocked: () => isRefused() || /\/(login|register|premium)/.test(location.pathname) || !!document.querySelector('[data-testid="error-overlay"]') || (document.readyState === 'complete' && !document.querySelector('video') && !!document.querySelector('[data-t="upsell-btn"], [data-t="player-upsell"], [class*="upsell-overlay"]')),
    about: () => { const e = known && known.id === watched() && episode(known); now().catch(() => {}); return { title: e ? e.title : document.title.replace(/ - Watch on Crunchyroll$/, ''), by: e ? e.about : '', image: e ? e.wide || e.image : undefined }; },
    buttons: tools => [...kindOf(tools) === 'film' ? [] : [['next', 'Next episode', () => toNext(tools)]], ['subtitles', subtitleWords, () => changeSubtitles(tools)], ['audio', audioWords, () => changeAudio(tools)], ['page', () => ({ show: 'Go to series', film: 'Go to film' })[kindOf(tools)] || 'Go to title', () => toPage(tools)], ['about', 'Description', () => about(tools)]],
  });
  if (watched()) facts().catch(e => console.warn('VibeCast', e));
}
