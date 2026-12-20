// The living-room screen shared by the streaming services: rows of large pictures, a preview of the highlighted one, a zoom to full
// screen when it is opened, and a bar and side panel over what is playing. Each service has a file of its own that says what is in it.
// The website underneath still does all the playing. YouTube has its own version of this, in youtube.js and watch.js.
function vibecastScreen(service) {
  const send = (vibecast, more) => window.chrome?.webview?.postMessage({ vibecast, ...more });

  // Sizes in page pixels. The app scales every page to 900 high.
  const big = 560, small = 352, gap = 22, left = 132, head = 50, side = 480, gold = '#E5A00D';
  const high = w => w * 9 / 16, step = small + gap, extra = big - small, under = service.described ? 142 : 92;
  const rowHeight = open => head + high(open ? big : small) + (open ? under : 92);
  const clamp = (n, lo, hi) => Math.max(lo, Math.min(hi, n));

  const el = (tag, cls, ...inside) => {
    const e = document.createElement(tag);
    if (cls) e.className = cls;
    e.append(...inside);
    return e;
  };
  // Only real changes, so the browser has nothing to do for the rest.
  const set = (e, what, value) => { if (e.style[what] !== value) e.style[what] = value; };
  const icon = d => {
    const [s, p] = ['svg', 'path'].map(t => document.createElementNS('http://www.w3.org/2000/svg', t));
    s.setAttribute('viewBox', '0 0 24 24');
    p.setAttribute('d', d);
    s.append(p);
    return s;
  };
  const icons = {
    search: 'M11 4a7 7 0 1 0 0 14a7 7 0 0 0 0-14M16 16l5 5', home: 'M4 11l8-7l8 7v9h-5v-6h-6v6H4z', list: 'M6 4h12v16l-6-4.5L6 20z',
    signin: 'M12 4a4 4 0 1 0 0 8a4 4 0 0 0 0-8M4 21c0-4 4-6 8-6s8 2 8 6', site: 'M3 5h18v14H3zM3 9h18M6 7h.01', heart: 'M12 20C5 15 3 12 3 8.500A4.500 4.500 0 0 1 12 7a4.500 4.500 0 0 1 9 1.500C21 12 19 15 12 20z',
    grid: 'M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z', subtitles: 'M3 5h18v14H3zM7 12h4M14 12h3M7 15.5h7M17 15.5h.01',
    about: 'M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M12 11v5.5M12 7.5v.01', chat: 'M4 4h16v12H11l-5 4.5V16H4zM8 8.5h8M8 11.8h5', episodes: 'M4 6h.01M8.5 6H20M4 12h.01M8.5 12H20M4 18h.01M8.5 18H20',
    audio: 'M4 9v6h4l5 4V5L8 9zM16.500 9a4 4 0 0 1 0 6M19 6.500a8 8 0 0 1 0 11',
    settings: 'M4 7h9M18 7h2M15.5 4.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6M4 17h2M11 17h9M8.5 14.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6', controls: 'M3 5h18v14H3zM10 9l5 3l-5 3z',
  };

  // ---- Looks ----

  const base = `
    :host { all: initial; position: fixed; inset: 0; width: 100vw; height: 100vh; max-width: none; max-height: none; margin: 0; padding: 0; border: 0; overflow: hidden;
      color: #f3f4f6; font: 20px/1.3 "Segoe UI Variable Display", "Segoe UI", Roboto, sans-serif; user-select: none; --ease: cubic-bezier(.2, .8, .2, 1) }
    :host(:not(:popover-open)) { display: none }
    * { box-sizing: border-box }
    :host-context([vibecast-still]), :host-context([vibecast-still]) * { cursor: none !important }
    svg { width: 26px; height: 26px; flex: none; fill: none; stroke: currentColor; stroke-width: 2; stroke-linecap: round; stroke-linejoin: round }`;
  const sheet = new CSSStyleSheet();
  sheet.replaceSync(base + `
    :host { background: #0b0d10 }
    :host(.cover) { background: transparent }
    .still, .still * { cursor: none !important }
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
    .pic img.behind { filter: blur(24px) brightness(.55); transform: scale(1.15) }
    .pic img.tall { object-fit: contain }
    .length { position: absolute; right: 12px; bottom: 14px; padding: 2px 9px; border-radius: 7px; background: #000c; font-size: 22px; font-weight: 600 }
    .live .length { background: #d8121f }
    .seen { position: absolute; left: 0; bottom: 0; height: 7px; background: ${service.accent} }
    .words { position: absolute; width: ${small}px; top: ${high(small) + 10}px; transition: transform .38s var(--ease); opacity: .75 }
    .title { font-size: 19px; font-weight: 600; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden }
    .about { font-size: 16px; color: #aab1bc; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; margin-top: 2px }
    .more { display: none; font-size: 17px; line-height: 1.35; color: #c3c8d0; margin-top: 5px; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden }
    .card.on { z-index: 1 }
    .card.on .pic { transform: none; box-shadow: 0 0 0 4px ${gold}, 0 18px 50px #000b }
    .card.on .words { width: ${big}px; transform: translateY(${high(big) - high(small) + 4}px); opacity: 1 }
    .card.on .title { font-size: 24px; -webkit-line-clamp: 1 }
    .card.on .about { font-size: 18px }
    .card.on .more { display: -webkit-box }
    .blank .pic { animation: wait 1.2s infinite alternate }
    @keyframes wait { to { opacity: .45 } }
    .note { position: absolute; left: ${left}px; top: 60px; font-size: 21px; color: #aab1bc }
    .hero { position: absolute; left: ${left}px; top: 44px; width: 900px; opacity: 0; transition: opacity .3s; pointer-events: none }
    .hero.in { opacity: 1 }
    .hero b { display: block; font-size: 40px; font-weight: 700; line-height: 1.2; white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
    .hero span { display: -webkit-box; -webkit-line-clamp: 3; -webkit-box-orient: vertical; overflow: hidden; margin-top: 8px; font-size: 19px; line-height: 1.4; color: #c3c8d0 }
    .rail { position: absolute; left: 0; top: 0; bottom: 0; width: 300px; padding: 0 22px; display: flex; flex-direction: column; justify-content: center; gap: 8px; pointer-events: none; transition: opacity .3s }
    .rail::before { content: ""; position: absolute; inset: 0 -160px 0 0; background: linear-gradient(90deg, #0b0d10 50%, transparent); opacity: 0; transition: opacity .25s }
    .rail.on::before { opacity: 1 }
    .item { position: relative; pointer-events: auto; display: flex; align-items: center; gap: 20px; width: 58px; height: 58px; padding: 0 16px; border-radius: 29px; overflow: hidden; white-space: nowrap; cursor: pointer; color: #aab1bc; font-weight: 600 }
    .rail.on .item { width: 256px }
    .item.here { color: #fff }
    .item.on { color: #111 }
    .item::before { content: ""; position: absolute; left: 0; top: 19px; width: 4px; height: 20px; border-radius: 2px; background: ${service.accent}; transform: scaleY(0); transition: transform .3s var(--ease) }
    .item.here:not(.on)::before { transform: none }
    .item svg, .item img { transition: transform .25s cubic-bezier(.3, 1.6, .5, 1) }
    .item.on svg, .item.on img { transform: scale(1.14) }
    .item span { transform: translateX(-14px) }
    .rail.on .item span { transform: none }
    .glide { position: absolute; left: 22px; top: 0; width: 58px; height: 58px; border-radius: 29px; background: linear-gradient(#fff, #dfe2e7); box-shadow: 0 8px 30px #000a; opacity: 0; transition: transform .26s var(--ease), width .3s var(--ease), opacity .18s }
    .rail.on .glide { width: 256px; opacity: 1 }
    .brand { position: absolute; left: 38px; top: 44px; display: flex; align-items: center; gap: 14px; font-size: 25px; font-weight: 700; white-space: nowrap; opacity: 0; transform: translateX(-20px); transition: opacity .25s, transform .35s var(--ease) }
    .brand i { width: 12px; height: 12px; border-radius: 50%; background: ${service.accent}; box-shadow: 0 0 18px 3px ${service.accent} }
    .rail.on .brand { opacity: 1; transform: none }
    .item span { opacity: 0; transition: opacity .2s, transform .35s var(--ease); transition-delay: var(--wait, 0s) }
    .rail:not(.on) .item span { transition-delay: 0s }
    .rail.on .item span { opacity: 1 }
    .item span { min-width: 0; overflow: hidden; text-overflow: ellipsis }
    .item small { display: block; font-size: 14px; font-weight: 400; line-height: 1.2; opacity: .7 }
    .item img { width: 42px; height: 42px; margin: 0 -8px; border-radius: 50%; flex: none; object-fit: cover }
    .me { position: relative; width: 102px; margin: -6px 0 4px -22px; padding: 0 6px; box-sizing: border-box; text-align: center; font-size: 15px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; transition: opacity .2s }
    .rail.on .me { opacity: 0 }
    .item b { margin-left: auto; font-size: 20px }
    .find { position: absolute; left: ${left}px; top: 24px; display: none; transition: opacity .3s }
    .find.in { display: block }
    .find input { all: unset; box-sizing: border-box; width: 760px; height: 60px; padding: 0 28px; border-radius: 30px; background: #1c2027; box-shadow: 0 0 0 2px #39404b; font-size: 24px; user-select: text }
    .find input:focus { box-shadow: 0 0 0 4px ${gold} }
    .find input::placeholder { color: #8a929e }
    .stage { position: absolute; left: 0; top: 0; width: 100vw; height: 100vh; transform-origin: 0 0; overflow: hidden; background: #000; opacity: 0; pointer-events: none; transition: opacity .2s }
    .stage.on { opacity: 1 }
    .stage.moving { transition: transform .55s cubic-bezier(.3, .7, .1, 1), border-radius .55s, opacity .2s }
    .stage img, .stage iframe { position: absolute; inset: 0; width: 100%; height: 100%; border: 0; object-fit: cover }
    .stage iframe { opacity: 0; transition: opacity .3s }
    .stage.film iframe { opacity: 1 }
    .stage.drift img { animation: drift 14s ease-in-out 4 alternate } /* Ends where it began, after a minute, so a page left alone comes to rest. */
    @keyframes drift { to { transform: scale(1.09) } }
    .away .rows { opacity: 0; transform: scale(1.06) }
    .away :is(.rail, .find, .glow, .hero) { opacity: 0 }
    .cover :is(.rows, .rail, .find, .glow, .hero, .shade) { display: none }
  `);

  const below = new CSSStyleSheet();
  below.replaceSync(`
    html[vibecast-over] { overflow: hidden !important }
    html[vibecast-simple] { scrollbar-width: none !important }
    html[vibecast-side] video { transform-origin: 0 0 !important; transition: transform .35s cubic-bezier(.2, .8, .2, 1) !important; transform: var(--vibecast-film) !important }
  `);
  document.adoptedStyleSheets.push(below);

  const host = document.createElement('vibecast-tv');
  host.setAttribute('popover', 'manual');
  const root = host.attachShadow({ mode: 'open' });
  root.adoptedStyleSheets = [sheet];
  const glows = [el('div', 'glow'), el('div', 'glow')], rowsBox = el('div', 'rows'), glide = el('div', 'glide'), rail = el('div', 'rail', glide, el('div', 'brand', el('i'), service.name)), finder = el('div', 'find'), input = el('input');
  const heroName = el('b'), heroWords = el('span'), hero = el('div', 'hero', heroName, heroWords);
  const poster = el('img'), stage = el('div', 'stage', poster), all = el('div', 'all', ...glows, el('div', 'shade'), hero, rowsBox, finder, rail, stage);
  stage.inert = true;
  input.placeholder = `Search ${service.name}`;
  input.spellcheck = false;
  finder.append(input);
  root.append(all);

  // ---- Where the person is ----

  // "trail" is the way back through the screens. It outlives the page, because some services load a new one for each film.
  const store = 'vibecast-tv';
  let saved = {};
  try { saved = JSON.parse(sessionStorage.getItem(store)) || {}; } catch { /* Starts fresh. */ }
  let rows = [], at = 0, top = 0, zone = 'rows', screen = '', arg = null, railAt = 0, trail = [];
  let open = false, busy = false, covering = false, mouse = false, enabled = window.__vibecastSimple !== false;
  const row = () => rows[at], item = () => row()?.items[row().index];
  const moved = e => e.isTrusted && !busy && (e.movementX || e.movementY);
  const place = () => ({ screen, arg, at, key: row()?.key, places: Object.fromEntries(rows.filter(r => r.index > 0).map(r => [r.key, r.index])) });
  const keep = more => { saved = { trail, now: place(), ...more }; try { sessionStorage.setItem(store, JSON.stringify(saved)); } catch { /* Only the way back is lost. */ } };

  // With an account, the first item says whose it is, and opens a menu of its own in the same place.
  const account = service.account;
  const menu = [...account ? [['account', 'Account', icons.signin]] : [], ['search', 'Search', icons.search], ['home', 'Home', icons.home], ...service.menu, ['signin', 'Sign in', icons.signin], ['site', 'Full website', icons.site], ...account?.menu || []]
    .map(([id, name, d, , url]) => ({ id, name, url, e: el('div', 'item', icon(d), el('span', '', name)) }));
  let inAccount = false, sure = false, asked = false;
  const own = new Set(['account', ...service.menu.filter(m => m[3]).map(m => m[0])]); // Only for someone who is signed in.
  const shown = () => inAccount ? menu.filter(m => m.url || m.person || m.id === 'account') : menu.filter(m => !m.url && !m.person && (service.signedIn() ? m.id !== 'signin' : !own.has(m.id)));
  async function whoIsIt() {
    if (asked || !account || !service.signedIn()) return;
    asked = true;
    try {
      const { name, picture, all = [] } = await account.who();
      const look = (e, p) => { if (p) { const i = el('img'); i.onload = () => e.firstChild.replaceWith(i); i.src = p; } };
      look(menu[0].e, picture);
      if (name) { menu[0].e.lastChild.replaceChildren(name, el('small', '', 'Profile and account')); menu[0].e.after(el('div', 'me', name)); }
      // Every profile of the account, with a mark at the one in use.
      const people = all.length < 2 ? [] : all.map(p => ({ id: 'person', person: p, name: p.name, e: el('div', 'item', icon(icons.signin), el('span', '', p.name, el('small', '', p.on ? 'Watching now' : 'Switch to this profile')), ...(p.on ? [el('b', '', '✓')] : [])) }));
      for (const m of people) { look(m.e, m.person.picture); connect(m); }
      const next = menu.find(m => m.url)?.e;
      for (const m of people) rail.insertBefore(m.e, next || null);
      menu.splice(1, 0, ...people);
      if (people.length) paint(mouse);
    } catch (e) { console.warn('VibeCast', e); }
  }
  function connect(m) {
    m.e.onclick = () => { railAt = shown().indexOf(m); choose(); };
    m.e.onpointermove = e => { if (moved(e) && (zone !== 'rail' || shown()[railAt] !== m)) { zone = 'rail'; railAt = shown().indexOf(m); paint(true); } };
  }
  for (const m of menu) { rail.append(m.e); connect(m); }

  // ---- Rows ----

  /** A name such as #3 only stands for the place, until the row says what it is called. */
  function addRow(name, load, index = 0) {
    const r = { load, items: [], cards: [], index: 0, want: index, offset: 0, y: 0, track: el('div', 'track'), state: 'new', key: name, title: el('h2', '', name[0] === '#' ? '' : name), list: rows };
    r.box = el('div', 'row', r.title, r.track);
    for (let i = 0; i < 5; i++) { const c = el('div', 'card blank', el('div', 'pic')); c.style.transform = `translateX(${i * step}px)`; r.track.append(c); }
    rows.push(r);
    rowsBox.append(r.box);
  }

  function fill(r, found) {
    if (r.state !== 'ready') { r.track.replaceChildren(); r.state = 'ready'; }
    if (found.name) r.title.textContent = found.name;
    r.more = found.more;
    for (const v of found.items) {
      if (!v || r.items.some(o => o.id === v.id)) continue;
      const i = r.items.length, img = el('img', v.tall ? 'tall' : ''), pic = el('div', 'pic'), imgs = v.tall ? [el('img', 'behind'), img] : [img];
      for (const m of imgs) { m.decoding = 'async'; m.onload = () => m.classList.add('in'); }
      pic.append(...imgs);
      if (v.seen) { const s = el('div', 'seen'); s.style.width = v.seen + '%'; pic.append(s); }
      if (v.length) pic.append(el('div', 'length', v.length));
      const card = el('div', 'card' + (v.live ? ' live' : ''), pic, el('div', 'words', el('div', 'title', v.title), el('div', 'about', v.about || ''), el('div', 'more', v.words || '')));
      const here = () => { zone = 'rows'; at = rows.indexOf(r); r.index = i; paint(true); };
      card.onpointermove = e => { if (moved(e) && (row() !== r || r.index !== i || zone !== 'rows')) here(); };
      card.onclick = () => { if (!busy) { here(); play(); } };
      r.items.push(v);
      r.cards.push({ card, imgs });
      r.track.append(card);
    }
    if (r.want) { r.index = Math.min(r.want, Math.max(0, r.items.length - 1)); r.want = 0; }
  }

  async function need(r) {
    if (r?.state !== 'new') return;
    r.state = 'loading';
    const list = r.list;
    let found = { items: [] }, failed = false;
    try { found = await r.load(); } catch (e) { failed = true; console.warn('VibeCast', e); }
    const i = list.indexOf(r), shows = list === rows;
    if (found.items.length) fill(r, found);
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
      r.box.append(el('div', 'note', failed ? `${service.name} did not answer. Choose Home in the menu at the left to try again.` : screen === 'search' ? 'Nothing found.' : 'Nothing here yet.'));
    }
    if (shows) paint(mouse);
  }
  /** More results, shortly before the last one is reached. */
  async function extend(r) {
    if (typeof r?.more !== 'function' || r.index < r.items.length - 6) return;
    const more = r.more;
    r.more = null;
    try { const found = await more(); fill(r, found); if (r.list === rows) paint(mouse); } catch (e) { console.warn('VibeCast', e); }
  }

  /** Puts everything where it belongs. The browser animates what changed, without further work for this script. */
  function paint(byMouse = false) {
    mouse = byMouse;
    const choosing = zone === 'rows' && !!item(), from = screen === 'search' ? 112 : !heroName.textContent ? 80 : heroWords.textContent ? 232 : 124;
    if (!mouse) top = at;
    else if (from + (at - top) * rowHeight(false) + rowHeight(true) > innerHeight + 60) top = at - 1;
    // Below the first row, the heading makes room for the pictures.
    let y = (top > 0 ? 80 : from) - top * rowHeight(false);
    hero.classList.toggle('in', !!heroName.textContent && top === 0);
    rows.forEach((r, i) => { placeRow(r, y, i); y += rowHeight(i === at && choosing); });
    finder.classList.toggle('in', screen === 'search');
    if (zone !== 'rail') inAccount = false;
    whoIsIt();
    const here = shown();
    if (here[railAt]?.id !== 'logout' || !inAccount) sure = false;
    for (const m of menu) {
      if (m.id === 'logout') m.e.lastChild.textContent = sure ? 'Sure? Log out' : m.name;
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

  function placeRow(r, y, i) {
    const on = i === at && zone === 'rows';
    r.y = y;
    set(r.box, 'transform', `translateY(${y}px)`);
    set(r.box, 'opacity', i < top ? '0' : '1');
    set(r.box, 'visibility', i < top - 1 || i > top + 3 ? 'hidden' : 'visible');
    r.box.classList.toggle('on', on);
    if (i === at || !r.placed) {
      // Buttons keep the choice at the left. The picture under a mouse must not slide away from it.
      const x = r.offset + r.index * step, room = innerWidth - left - 24;
      if (!mouse) r.offset = -r.index * step;
      else if (x + big > room) r.offset += room - x - big;
      else if (x < 0) r.offset -= x;
      r.placed = r.items.length > 0;
    }
    set(r.track, 'transform', `translateX(${r.offset}px)`);
    const near = i >= top - 1 && i < top + 4;
    r.cards.forEach(({ card, imgs }, n) => {
      set(card, 'transform', `translateX(${n * step + (on && n > r.index ? extra : 0)}px)`);
      card.classList.toggle('on', on && n === r.index);
      const gone = n * step + r.offset < -10; // The side menu is there.
      set(card, 'opacity', gone ? '0' : '1');
      set(card, 'pointerEvents', gone ? 'none' : '');
      if (near && r.items[n].image && Math.abs(n - r.index) < 9) for (const m of imgs) if (!m.src) m.src = r.items[n].image;
    });
  }

  /** One long list as several rows, so that more of it is in view. The last row takes the rest. */
  function addRows(loading, ...names) {
    loading.catch(() => {}); // Each row reports it when its turn comes.
    names.forEach((name, i) => add(name, () => loading.then(f => i < names.length - 1 ? { items: f.items.slice(i * 10, i * 10 + 10) } : { items: f.items.slice(i * 10), more: f.more })));
  }
  let places = {};
  const add = (name, load) => addRow(name, load, places[name] || 0);

  function show(name, what = null, back = null) {
    screen = name;
    arg = what;
    rows = [];
    places = back?.places || {};
    at = top = 0;
    zone = 'rows';
    rowsBox.replaceChildren();
    heroName.textContent = what?.title || '';
    heroWords.textContent = what?.words || '';
    if (name === 'search' && !what?.query) zone = 'input';
    else if (name === 'search') { input.value = what.query; heroName.textContent = ''; }
    if (zone !== 'input') service.rows(name, what, { add, addRows });
    // Rows that turned out empty were gone by then, so the name counts before the number.
    at = rows.findIndex(r => r.key === back?.key);
    if (at < 0) at = clamp(back?.at || 0, 0, Math.max(0, rows.length - 1));
    paint();
    keep();
  }
  /** Opens a screen that Back leaves again. */
  function enter(name, what) { trail.push(place()); show(name, what); }

  function choose() {
    const m = shown()[railAt], what = m?.id;
    if (what === 'account') { inAccount = !inAccount; railAt = inAccount ? 1 : 0; paint(); }
    else if (what === 'person') {
      if (m.person.on) { inAccount = false; railAt = 0; paint(); return; }
      m.e.querySelector('small').textContent = 'Changing…';
      keep({ trail: [], now: null });
      // When the site has a question first, such as a PIN, it gets the screen.
      account.change(m.person).catch(e => { console.warn('VibeCast', e); hide(); });
    }
    else if (what === 'logout' && !sure) { sure = true; paint(); }
    else if (m?.url) { keep(); location.href = m.url; }
    else if (what === 'signin') location.href = service.signInUrl;
    else if (what === 'site') send('site');
    else if (what === 'search') { input.value = ''; trail = []; show('search'); askForText(); }
    else if (what) { trail = []; show(what); }
  }
  const askForText = () => send('keyboard', { label: `Search ${service.name}` });

  // ---- The preview ----

  let frame, wanted = null, playing = false, timer, held = false, last, lit = 0;

  /** Lays the stage over the chosen card, or over everything. It is always drawn at full size, so a zoom is only a transform. */
  function stageAt(full) {
    const r = row(), s = big / innerWidth;
    set(stage, 'transform', full || !r ? 'none' : `translate(${left + r.offset + r.index * step}px, ${r.y + head}px) scale(${s}, ${high(big) / innerHeight})`);
    set(stage, 'borderRadius', full ? '0px' : 16 / s + 'px');
  }
  function focused() {
    const v = open && zone === 'rows' && item() || null;
    if (v === last) { if (v && playing && !busy) stageAt(false); return; }
    last = v;
    stopPreview();
    if (v) timer = setTimeout(() => preview(v), 600);
  }
  function stopPreview() {
    clearTimeout(timer);
    stage.classList.remove('on', 'film', 'moving', 'drift');
    frame?.remove();
    frame = wanted = null;
    playing = false;
  }
  function preview(v) {
    lit ^= 1;
    glows[lit].style.backgroundImage = v.image ? `url("${v.image}")` : '';
    glows.forEach((g, i) => g.classList.toggle('on', i === lit));
    if (held) return;
    poster.src = v.wide || v.image || '';
    wanted = v;
    const src = service.preview?.(v);
    if (src) {
      frame = el('iframe');
      frame.allow = 'autoplay; encrypted-media';
      frame.src = src;
      stage.append(frame);
    } else if (v.wide) {
      // Nothing to play before it is opened, so the picture itself moves a little.
      playing = true;
      stageAt(false);
      stage.classList.add('on', 'drift');
    }
  }
  addEventListener('message', e => {
    if (!frame || e.source !== frame.contentWindow) return;
    e.stopImmediatePropagation();
    const state = service.previewState?.(e);
    if (state === 'playing' && !playing) {
      playing = true;
      if (!busy) { stage.classList.remove('moving'); stageAt(false); }
      stage.classList.add('on', 'film');
    } else if (state === 'stopped' && playing && !busy) stopPreview();
  }, true);

  // ---- Opening a film, and coming back ----

  let opened = null, waiting;
  function play() {
    const v = zone === 'rows' && item();
    if (!v || busy) return;
    if (v.enter) { enter(v.enter, v.arg); return; }
    if (!v.url) return;
    if (service.mustSignIn?.()) { keep(); location.href = service.signInUrl; return; } // It comes back to this screen.
    clearTimeout(timer);
    if (!playing || wanted !== v) { stopPreview(); poster.src = v.wide || v.image || ''; stageAt(false); }
    opened = v;
    keep({ opening: { url: v.url, image: v.wide || v.image, when: Date.now() } });
    busy = true;
    stage.classList.add('on');
    stage.getBoundingClientRect(); // The zoom starts from the card.
    stage.classList.add('moving');
    all.classList.add('away', 'still');
    stageAt(true);
    // Building the next page keeps the browser busy for a moment, so let the zoom get going first.
    requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(() => service.go(v.url), service.sameDocument ? 0 : 420)));
    untilItPlays(service.sameDocument ? 560 : 1e9);
  }
  /** The zoomed picture stays until the real player moves, or it is clear that the page wants something else first. */
  function untilItPlays(least) {
    const began = performance.now();
    let was;
    clearInterval(waiting);
    waiting = setInterval(() => {
      const there = !service.isHome(location.pathname), film = there && service.film(), past = performance.now() - began;
      if (film?.paused && film.readyState > 2 && past > 1500) film.play().catch(() => {});
      const runs = film && !film.paused && film.readyState > 2 && was !== undefined && film.currentTime > was;
      was = film ? film.currentTime : undefined;
      if ((runs && past > least) || (there && past > 1200 && service.blocked?.()) || past > 12000 || !busy) hide();
    }, 50);
  }

  function hide() {
    clearInterval(waiting);
    open = busy = covering = false;
    last = undefined;
    if (host.matches(':popover-open')) host.hidePopover();
    stopPreview();
    document.documentElement.removeAttribute('vibecast-over');
    host.classList.remove('cover');
    all.classList.remove('away', 'cover');
  }
  function raise() {
    if (!host.isConnected) document.documentElement.append(host);
    if (!host.matches(':popover-open')) host.showPopover();
  }

  /** On the page of a film that was just opened: goes on showing its picture while the player starts. */
  function cover() {
    const o = saved.opening;
    if (!o || Date.now() - o.when > 8000 || service.isHome(location.pathname)) return;
    saved.opening = null;
    raise();
    busy = covering = true;
    host.classList.add('cover');
    all.classList.add('cover');
    poster.src = o.image || '';
    stage.classList.add('on');
    stageAt(true);
    untilItPlays(0);
  }

  function appear() {
    if (open || !enabled || !service.isHome(location.pathname)) return;
    leaveFilm();
    raise();
    document.activeElement?.blur?.();
    document.documentElement.setAttribute('vibecast-over', '');
    open = true;
    for (const v of document.querySelectorAll('video')) v.pause();
    if (!screen) {
      trail = saved.trail || [];
      const now = saved.now?.screen ? saved.now : { screen: 'home' };
      show(now.screen, now.arg, now);
    } else if (opened && item() === opened) {
      // The film shrinks back into its card.
      const v = last = opened;
      poster.src = v.wide || v.image || '';
      stage.classList.remove('moving', 'film', 'drift');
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
  // What the page below starts by itself stays quiet while this screen covers it.
  addEventListener('playing', e => { if (open && !busy && e.target.tagName === 'VIDEO') e.target.pause(); }, true);

  // ---- Buttons and mouse while browsing ----

  /** Goes one step back within this screen. False when there is nowhere left. */
  function back() {
    if (covering) { hide(); return false; }
    if (busy) return true;
    if (zone === 'rail' && inAccount) { inAccount = false; railAt = 0; }
    else if (zone === 'rows' && row()?.index > 0) row().index = 0;
    else if (zone === 'rows' && at > 0) at = 0;
    else if (trail.length) { const t = trail.pop(); show(t.screen, t.arg, t); return true; }
    else if (screen !== 'home') { show('home'); return true; }
    else return false;
    paint();
    return true;
  }
  function toRail() { zone = 'rail'; const list = shown(), find = id => list.findIndex(m => m.id === id); railAt = find(trail[0]?.screen || screen); if (railAt < 0) railAt = find('home'); }

  function key(k) {
    if (busy) return;
    all.classList.add('still');
    const r = row(), down = k === 'ArrowDown' || k === 'PageDown', up = k === 'ArrowUp' || k === 'PageUp';
    if (zone === 'rail') {
      if (k === 'Enter') { choose(); return; }
      if (up) railAt = Math.max(0, railAt - 1);
      if (down) railAt = Math.min(shown().length - 1, railAt + 1);
      if (k === 'ArrowRight') zone = rows.length ? 'rows' : 'input';
    } else if (zone === 'input') {
      const query = input.value.trim();
      if (k === 'Enter') {
        if (!query || query === arg?.query) askForText();
        else if (service.searchUrl) { keep(); location.href = service.searchUrl(query); }
        else show('search', { query });
        return;
      }
      if (down && rows.length) zone = 'rows';
      if (k === 'ArrowLeft') toRail();
    } else {
      if (k === 'Enter') { play(); return; }
      if (k === 'ArrowRight' && r) r.index = clamp(r.index + 1, 0, Math.max(0, r.items.length - 1));
      if (k === 'ArrowLeft') { if (r?.index > 0) r.index--; else toRail(); }
      if (down) at = clamp(at + 1, 0, Math.max(0, rows.length - 1));
      if (up) { if (at > 0) at--; else if (screen === 'search') zone = 'input'; }
    }
    paint();
  }

  const arrows = /^(Arrow(Up|Down|Left|Right)|Page(Up|Down)|Enter)$/, goBack = /^(Backspace|BrowserBack|GoBack)$/;
  const isOver = () => open || covering;
  // This script is added before the one for other pages, so it sees each button first.
  addEventListener('keydown', e => {
    if (!isOver()) { if (watchKey(e)) { e.preventDefault(); e.stopImmediatePropagation(); } return; }
    e.stopImmediatePropagation();
    const typing = root.activeElement === input;
    if (typing && ((e.key === 'Backspace' && input.value) || (e.key === 'ArrowLeft' && input.selectionStart > 0) || (e.key === 'ArrowRight' && input.selectionEnd < input.value.length))) return;
    if (goBack.test(e.key)) { e.preventDefault(); if (!e.repeat && !back()) send('back'); }
    else if (arrows.test(e.key)) { e.preventDefault(); if (e.key !== 'Enter' || !e.repeat) key(e.key); }
    else if (!typing && e.key.length === 1 && e.key !== ' ' && !e.ctrlKey && !e.altKey && !e.metaKey && !busy) {
      // Typing anywhere starts a search. The letter itself lands in the field, which has the focus by then.
      input.value = '';
      trail = [];
      show('search');
    }
  }, true);
  for (const what of ['keyup', 'keypress']) addEventListener(what, e => { if (isOver()) e.stopImmediatePropagation(); }, true);

  addEventListener('resize', () => { if (open && zone === 'rail') paint(mouse); }); // The lines are around the middle of the screen.
  let idle, wheeled = 0;
  host.addEventListener('pointermove', e => {
    if (!moved(e)) return;
    all.classList.remove('still');
    clearTimeout(idle);
    idle = setTimeout(() => all.classList.add('still'), 3000);
    if (zone === 'rail' && e.clientX > 330) { zone = 'rows'; paint(true); }
  });
  input.onpointerdown = () => { zone = 'input'; paint(true); };
  host.addEventListener('wheel', e => {
    e.preventDefault();
    if (performance.now() - wheeled < 160 || busy) return;
    wheeled = performance.now();
    zone = 'rows';
    const by = e.deltaY || e.deltaX;
    if (e.shiftKey || Math.abs(e.deltaX) > Math.abs(e.deltaY)) { const r = row(); if (r) r.index = clamp(r.index + Math.sign(by), 0, Math.max(0, r.items.length - 1)); }
    else at = clamp(at + Math.sign(by), 0, Math.max(0, rows.length - 1));
    paint();
  }, { passive: false });

  // ---- Over a playing film: one bar of buttons, and a panel beside it ----

  const watchSheet = new CSSStyleSheet();
  watchSheet.replaceSync(base + `
    :host { background: transparent; pointer-events: none }
    .bar { position: absolute; left: 0; right: 0; bottom: 0; padding: 170px 64px 44px; background: linear-gradient(0deg, #000e, #000b 35%, #0007 60%, #0002 82%, transparent); opacity: 0; transform: translateY(24px); transition: opacity .2s, transform .25s var(--ease) }
    .bar.in { opacity: 1; transform: none }
    .name { font-size: 30px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
    .by { color: #c3c8d0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
    .under { display: flex; gap: 12px; margin-top: 18px }
    .button { display: flex; align-items: center; gap: 12px; height: 56px; padding: 0 22px; border-radius: 28px; background: #ffffff1f; font-weight: 600; white-space: nowrap }
    .button.on { background: #f3f4f6; color: #111 }
    .panel { position: absolute; top: 0; right: 0; bottom: 0; width: ${side}px; background: #14171c; transform: translateX(100%); transition: transform .35s var(--ease); display: flex; flex-direction: column }
    .panel.in { transform: none }
    .name2 { padding: 30px 28px 12px; font-size: 27px; font-weight: 600 }
    .body { position: relative; flex: 1; overflow: hidden }
    .list { position: absolute; left: 0; right: 0; top: 0; padding: 8px 20px 40px; transition: transform .28s var(--ease) }
    .chat .list { top: auto; bottom: 0; padding-bottom: 28px; transition: none }
    .entry { padding: 13px 16px; border-radius: 14px; display: flex; gap: 14px; align-items: center }
    .entry.on { background: #262b34; box-shadow: inset 0 0 0 3px ${gold} }
    .entry span { flex: 1; min-width: 0 }
    .entry small { display: block; font-size: 16px; color: #aab1bc }
    .entry em { font-style: normal; color: ${gold} }
    .text { padding: 8px 16px; white-space: pre-wrap; overflow-wrap: anywhere; font-size: 21px; line-height: 1.5; color: #dfe2e7 }
    .line { padding: 5px 12px; font-size: 19px; line-height: 1.4; overflow-wrap: anywhere }
    .line img { height: 28px; vertical-align: middle }
    .line b { font-weight: 700 }
    .toast { position: absolute; left: 50%; top: 48px; transform: translate(-50%, -16px); padding: 14px 26px; border-radius: 30px; background: #14171cf0; font-size: 22px; font-weight: 600; opacity: 0; transition: opacity .2s, transform .25s var(--ease) }
    .toast.in { opacity: 1; transform: translate(-50%, 0) }
  `);
  const glass = document.createElement('vibecast-watch');
  glass.setAttribute('popover', 'manual');
  const pane = glass.attachShadow({ mode: 'open' });
  pane.adoptedStyleSheets = [watchSheet];
  const name = el('div', 'name'), by = el('div', 'by'), underBar = el('div', 'under'), bar = el('div', 'bar', name, by, underBar);
  const panelName = el('div', 'name2'), list = el('div', 'list'), body = el('div', 'body', list), panel = el('div', 'panel', panelName, body), toast = el('div', 'toast');
  pane.append(bar, panel, toast);

  let mode = '', pick = 0, until = 0, ticker, buttons = [], entries = [], chosen = 0, scroll = 0, leavePanel, toastTimer, lowering, site = 0, shift = [0, 0];
  const filmOn = () => {
    const v = enabled && !isOver() && !service.isHome(location.pathname) && service.film();
    if (!v) return null;
    const r = v.getBoundingClientRect();
    return mode === 'panel' || r.width * r.height > innerWidth * innerHeight * .7 ? v : null;
  };
  function lift() {
    clearTimeout(lowering);
    if (!glass.isConnected) document.documentElement.append(glass);
    if (!glass.matches(':popover-open')) glass.showPopover();
    glass.getBoundingClientRect(); // What comes next slides in from here.
  }
  function lower() {
    clearTimeout(lowering);
    lowering = setTimeout(() => { if (!mode && !toast.classList.contains('in') && glass.matches(':popover-open')) glass.hidePopover(); }, 400);
  }
  function say(words) {
    toast.textContent = words;
    lift();
    toast.classList.add('in');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => { toast.classList.remove('in'); lower(); }, 2200);
  }
  function leaveFilm() {
    leavePanel?.();
    leavePanel = null;
    entries = [];
    if (!mode) return;
    mode = '';
    clearInterval(ticker);
    paintWatch();
    lower();
  }
  function openBar() {
    if (mode === 'panel') { leavePanel?.(); leavePanel = null; entries = []; }
    buttons = [...service.buttons(tools), ['controls', "Player's own buttons", () => { leaveFilm(); site = performance.now() + 500; window.__vibecast?.controls(); }]]
      .map(([i, label, run]) => ({ run, e: el('div', 'button', icon(icons[i]), label) }));
    underBar.replaceChildren(...buttons.map(b => b.e));
    const tell = () => { const a = service.about(); if (name.textContent !== (a.title || '')) name.textContent = a.title || ''; if (by.textContent !== (a.by || '')) by.textContent = a.by || ''; }; // Some of it arrives later.
    tell();
    pick = 0;
    until = performance.now() + 8000;
    lift();
    mode = 'bar';
    clearInterval(ticker);
    ticker = setInterval(() => { if (mode === 'bar') tell(); if (!filmOn() || (mode === 'bar' && performance.now() > until)) leaveFilm(); }, 300);
    paintWatch();
  }
  function paintWatch() {
    bar.classList.toggle('in', mode === 'bar');
    panel.classList.toggle('in', mode === 'panel');
    buttons.forEach((b, i) => b.e.classList.toggle('on', i === pick));
    const v = service.film();
    if (mode === 'panel' && v) {
      // The film moves into the space beside the panel, whatever the shape of the screen.
      const w = innerWidth, h = innerHeight, shape = v.videoWidth / v.videoHeight || 16 / 9, room = w - side, s = Math.min(1, room / Math.min(w, h * shape));
      // Some players place their film with a transform of their own, which this one has to contain.
      if (!document.documentElement.hasAttribute('vibecast-side')) { const m = new DOMMatrix(getComputedStyle(v).transform); shift = [m.e, m.f]; }
      document.documentElement.style.setProperty('--vibecast-film', `translate(${Math.round(room / 2 - s * w / 2 + shift[0])}px, ${Math.round(h / 2 - s * h / 2 + shift[1])}px) scale(${s.toFixed(4)})`);
      document.documentElement.setAttribute('vibecast-side', '');
    } else document.documentElement.removeAttribute('vibecast-side');
  }
  /** Opens the panel. Entries are things to choose: { title, about, on, run }. Anything else is shown as it is. */
  function openPanel(title, what, { chat = false, leave } = {}) {
    leavePanel?.();
    leavePanel = leave;
    mode = 'panel';
    panelName.textContent = title;
    panel.classList.toggle('chat', chat);
    entries = Array.isArray(what) ? what : [];
    chosen = Math.max(0, entries.findIndex(e => e.on));
    scroll = 0;
    if (entries.length) list.replaceChildren(...entries.map(e => e.e = el('div', 'entry', el('span', '', e.title, ...(e.about ? [el('small', '', e.about)] : [])), ...(e.on ? [el('em', '', '✓')] : []))));
    else list.replaceChildren(typeof what === 'string' ? el('div', 'text', what) : Array.isArray(what) ? el('div', 'text', 'Nothing here.') : what);
    paintWatch();
    markEntry();
  }
  function markEntry() {
    entries.forEach((e, i) => e.e.classList.toggle('on', i === chosen));
    const e = entries[chosen]?.e, high = body.clientHeight;
    if (e) { if (e.offsetTop + e.offsetHeight > scroll + high - 60) scroll = e.offsetTop + e.offsetHeight - high + 60; else if (e.offsetTop < scroll + 60) scroll = e.offsetTop - 60; }
    if (panel.classList.contains('chat')) { set(list, 'transform', 'none'); return; }
    scroll = clamp(scroll, 0, Math.max(0, list.offsetHeight - high));
    set(list, 'transform', `translateY(${-Math.round(scroll)}px)`);
  }
  const tools = { el, say, openPanel, close: leaveFilm };

  /** True when the button was for the bar or the panel. Everything else stays with the player. */
  function watchKey(e) {
    if (!e.isTrusted || e.ctrlKey || e.altKey || e.metaKey || !arrows.test(e.key) || performance.now() < site) return false;
    const along = e.key === 'ArrowUp' ? -1 : e.key === 'ArrowDown' ? 1 : 0, across = e.key === 'ArrowLeft' ? -1 : e.key === 'ArrowRight' ? 1 : 0;
    if (!mode) {
      if (!along || !filmOn() || window.__vibecast?.controlsOpen?.()) return false;
      openBar();
      return true;
    }
    if (mode === 'bar') {
      until = performance.now() + 8000;
      if (e.key === 'Enter') { if (!e.repeat) buttons[pick]?.run(); }
      else if (along) { if (along > 0) leaveFilm(); }
      else pick = clamp(pick + across, 0, buttons.length - 1);
      if (mode === 'bar') paintWatch();
      return true;
    }
    if (e.key === 'Enter') { if (!e.repeat) { const c = entries[chosen]; if (c) c.run?.(); else window.__vibecast?.toggle(); } }
    else if (across) { if (!e.repeat) openBar(); }
    else if (entries.length) { chosen = clamp(chosen + along, 0, entries.length - 1); markEntry(); }
    else { scroll += along * 260; markEntry(); }
    return true;
  }

  // ---- What the app asks of the page comes here first ----

  addEventListener('vibecast', e => {
    const what = e.detail;
    if (!isOver()) {
      if (what === 'back' && mode) { if (mode === 'panel') openBar(); else leaveFilm(); e.preventDefault(); }
      return;
    }
    if (what === 'back' && !back()) return;
    e.preventDefault();
    if (what === 'hold' || what === 'pause') { held = true; if (!busy) { last = undefined; stopPreview(); } }
    if (what === 'release' || what === 'wake') { held = false; if (!busy) focused(); }
    if (what === 'toggle') play();
  });

  // ---- Start ----

  Object.defineProperty(window, '__vibecastTv', { value: Object.freeze({
    enable(on) { enabled = on; document.documentElement.toggleAttribute('vibecast-simple', on); if (on) appear(); else { leaveFilm(); hide(); } },
    leave: () => false,
    /** For words that were spoken. Says whether it is done, or will be once the first page is open. */
    search(query) {
      if (!enabled) return '';
      if (service.searchUrl) { keep(); location.href = service.searchUrl(query); return 'done'; }
      if (open && !covering && !busy) { trail = []; show('search', { query }); return 'done'; }
      keep({ trail: [], now: { screen: 'search', arg: { query } } });
      return 'home';
    },
    describe: () => JSON.stringify({ open, covering, busy, screen, zone, at, top, index: row()?.index, trail: trail.length, rows: rows.map(r => `${r.title.textContent}:${r.items.length}`), title: item()?.title, playing,
      mode, button: buttons[pick]?.e.textContent, chosen, entries: entries.length, panel: mode === 'panel' ? list.innerText.slice(0, 200) : '' }),
  }) });
  const begin = () => { if (!document.documentElement) return false; document.documentElement.toggleAttribute('vibecast-simple', enabled); if (enabled) cover(); appear(); return true; };
  if (!begin()) new MutationObserver((_, o) => { if (begin()) o.disconnect(); }).observe(document, { childList: true });
  const check = () => setTimeout(() => { if (service.isHome(location.pathname)) { if (!busy) appear(); } else if (open && !busy) hide(); });
  window.navigation?.addEventListener('currententrychange', check);
  for (const what of ['popstate', 'pageshow']) addEventListener(what, e => { if (e.persisted) hide(); check(); });
  return { check, forget: () => keep({ trail: [], now: null }) };
}
