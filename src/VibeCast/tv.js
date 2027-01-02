// The living-room screen shared by the streaming services: rows of large pictures, a preview of the highlighted one, a zoom to full
// screen when it is opened, and a bar and side panel over what is playing. Each service has a file of its own that says what is in it.
// The website underneath still does all the playing. YouTube has its own version of this, in youtube.js and watch.js, which looks and works the same over a film.
function vibecastScreen(service) {
  const send = (vibecast, more) => window.chrome?.webview?.postMessage({ vibecast, ...more });
  // How to move through a film. Most sites' players follow their video when its time is set, so that is the way unless a service
  // brings its own (Netflix stops with an error otherwise), or says seek: false. Live streams have no length, so their own keys stay.
  const player = service.seek === false ? null : service.seek || (service.film && {
    at: () => service.film()?.currentTime,
    length: () => { const v = service.film(); return v && !service.live?.() && Number.isFinite(v.duration) ? v.duration : NaN; },
    to: s => { const v = service.film(); if (v) v.currentTime = s; },
  }) || null;
  // For services with begins(): what is known of a film before it plays, and what was pressed by then. { title, by, length, at, moved, paused, press, hidden, unasked, given, way, film }.
  // With "way" its page is not there yet, and this is still the one before.
  // "at" is where it will start, not known at first. It counts instead of the player until the film moves, which then gets what is wanted.
  let load = null;
  /** A film was opened and its player is not there yet, but the bar over it already is. From the first press on, before its page is even asked for. */
  function starting() { return !!load && busy && !returning && !leaving && !failed; }
  const ahead = () => starting() && !load.given ? load : null;
  const seeker = player && {
    ...player,
    at: () => { const l = ahead(); return l ? l.at : player.at(); },
    length: () => { const l = ahead(); return !l ? player.length() : l.at === undefined ? NaN : l.length || NaN; },
    to: s => { const l = ahead(); if (l) { l.at = s; l.moved = true; } else player.to(s); },
  };
  const canSeek = () => !!seeker && seeker.length() > 0;
  // A party also moves in films where the service's own keys do that otherwise. Without a seeker of its own, a service may say how: { at(), length(), to(s) }.
  const reach = service.reach || seeker, inStep = vibecastInStep({ film: () => service.film?.(), at: () => reach?.at() || 0, advert: service.advert, key: () => service.filmUrl?.() || location.pathname });
  const mayReach = () => !!reach && reach.length() > 0;

  // Sizes in page pixels. The app scales every page to 900 high.
  const big = 560, small = 352, gap = 22, peek = 128, left = 132, head = 50, side = 580, gold = '#E5A00D';
  const high = w => w * 9 / 16, step = small + gap, extra = big - small, under = service.described ? 142 : 92, bannerHigh = 560;
  const rowHeight = open => head + high(open ? big : small) + (open ? under : 92);
  // On the page of a title its theme says how large everything is, see looks.js. "S" has the sizes that count now.
  const plain = { big, small, step, extra };
  let S = plain;
  const sizeOf = r => r?.tall ? tall : S;
  // Games come with the upright picture of their box, so a row of them has sizes of its own.
  const tall = { big: 240, small: 168, step: 168 + gap, extra: 72 }, highOf = r => r?.tall ? tall.big * 4 / 3 : high(S.big);
  const heightOf = (r, open) => r?.banner ? bannerHigh : r?.tall ? head + (themes?.layout ? highOf(r) + S.under : (open ? highOf(r) : tall.small * 4 / 3) + 92) : themes?.layout ? head + high(S.big) + S.under : rowHeight(open);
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
    menu: 'M4 6h16M4 12h16M4 18h16', queue: 'M4 6h11M4 12h7M4 18h7M17 11v8M13 15h8',
    search: 'M11 4a7 7 0 1 0 0 14a7 7 0 0 0 0-14M16 16l5 5', home: 'M4 11l8-7l8 7v9h-5v-6h-6v6H4z', list: 'M6 4h12v16l-6-4.5L6 20z',
    signin: 'M12 4a4 4 0 1 0 0 8a4 4 0 0 0 0-8M4 21c0-4 4-6 8-6s8 2 8 6', heart: 'M12 20C5 15 3 12 3 8.500A4.500 4.500 0 0 1 12 7a4.500 4.500 0 0 1 9 1.500C21 12 19 15 12 20z',
    grid: 'M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z', subtitles: 'M3 5h18v14H3zM7 12h4M14 12h3M7 15.5h7M17 15.5h.01',
    about: 'M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M12 11v5.5M12 7.5v.01', chat: 'M4 4h16v12H11l-5 4.5V16H4zM8 8.5h8M8 11.8h5', episodes: 'M4 6h.01M8.5 6H20M4 12h.01M8.5 12H20M4 18h.01M8.5 18H20',
    play: 'M7 4l13 8l-13 8z', restart: 'M6 5v14M19 5.5l-9.5 6.5l9.5 6.5z', next: 'M5 5l9 7l-9 7zM18.5 5v14', resume: 'M8 4.5v15l12-7.5z', pause: 'M6.5 4.5h4v15h-4zM13.5 4.5h4v15h-4z',
    page: 'M14 4H5v16h9M10 12h11M17 8l4 4l-4 4', quality: 'M4 20v-6M10 20V9M16 20v-9M21 20V4',
    audio: 'M4 10v4M8 6.5v11M12 9v6M16 4.5v15M20 10v4', volume: 'M4 9v6h4l5 4V5L8 9zM16.500 9a4 4 0 0 1 0 6M19 6.500a8 8 0 0 1 0 11', silent: 'M4 9v6h4l5 4V5L8 9zM16.5 9.5l4.5 5M21 9.5l-4.5 5',
    settings: 'M4 7h9M18 7h2M15.5 4.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6M4 17h2M11 17h9M8.5 14.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6',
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
    :host(:is(.cover, .clear)) { background: transparent }
    .backdrop { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover; opacity: 0; transition: opacity .6s; pointer-events: none }
    .banner-on .backdrop.in { opacity: 1 }
    .banner-on :is(.backdrop.behind, .glow) { opacity: 0 }
    .banner-on .shade { background: linear-gradient(90deg, #0b0d10e6, #0b0d1080 32%, transparent 62%), linear-gradient(0deg, #0b0d10 4%, #0b0d10cc 20%, transparent 48%), linear-gradient(180deg, #0b0d1099, transparent 16%) }
    .banner { position: absolute; left: ${left}px; top: 0; width: 720px; height: ${bannerHigh}px; padding-bottom: 44px; display: flex; flex-direction: column; justify-content: flex-end; align-items: flex-start }
    .banner .name { font-size: 54px; font-weight: 700; line-height: 1.1 }
    .banner .mark { max-width: 480px; max-height: 190px; object-fit: contain; object-position: left bottom }
    .banner .facts { margin-top: 16px; font-size: 19px; font-weight: 600 }
    .banner .story { margin-top: 10px; font-size: 20px; line-height: 1.4; color: #dde0e5; display: -webkit-box; -webkit-line-clamp: 3; -webkit-box-orient: vertical; overflow: hidden }
    .banner .does { display: flex; gap: 16px; margin-top: 22px }
    .banner .does div { display: flex; align-items: center; gap: 12px; height: 58px; padding: 0 26px; border-radius: 29px; background: #3a3f48cc; font-weight: 600; cursor: pointer; transition: transform .25s var(--ease), background .2s }
    .banner .does .on { background: #f3f4f6; color: #111; transform: scale(1.06); box-shadow: 0 0 0 4px ${gold} }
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
    /* What an episode list is seen through. It fades where the list goes on, so the next cards look cut off and not like the last ones. */
    .lane { position: absolute; left: 0; right: 0; top: -40px; height: 640px; pointer-events: none }
    .lane .track { top: ${head + 40}px; pointer-events: auto }
    .lane:is(.before, .after) { --l: #000; --r: #000; -webkit-mask: linear-gradient(90deg, var(--l) ${left - 24}px, #000 ${left + 44}px, #000 calc(100% - 90px), var(--r)) }
    .lane.before { --l: transparent }
    .lane.after { --r: #0008 }
    .row.tab .lane { opacity: 0 }
    .row.tab .track { pointer-events: none }
    .season .card.gone .words { opacity: 0 }
    :is(.season, .themed .row) { pointer-events: none } /* The headings beside each other lie in rows as wide as the screen. */
    :is(.season, .themed .row) h2 { pointer-events: auto }
    .season h2, .row.tab h2 { cursor: pointer }
    h2[data-at]::after { content: attr(data-at); margin-left: 18px; font-size: 21px; font-weight: 600 }
    h2[data-at][data-seen]::after { content: attr(data-at) "  \\b7  " attr(data-seen) }
    h2[data-way]::before { content: ""; display: inline-block; width: 9px; height: 9px; margin: 0 12px 3px 3px; border: solid; border-width: 2px 2px 0 0; transform: rotate(45deg) }
    h2[data-way=up]::before { margin-bottom: -2px; transform: rotate(-45deg) }
    h2[data-way=down]::before { margin-bottom: 6px; transform: rotate(135deg) }
    h2[data-way=left]::before { transform: rotate(-135deg) }
    .row h2[data-way], .row.tab h2 { font-size: 21px; opacity: .5 }
    :is(.row h2[data-way], .row.tab h2):hover { opacity: 1 }
    .still :is(.row h2[data-way], .row.tab h2):hover { opacity: .5 }
    .card { position: absolute; left: 0; top: 0; width: ${small}px; transition: transform .38s var(--ease), opacity .25s; cursor: pointer }
    .pic { position: absolute; width: ${big}px; height: ${high(big)}px; transform: scale(${small / big}); transform-origin: 0 0; transition: transform .38s var(--ease), box-shadow .2s; border-radius: 16px; overflow: hidden; background: #1c2027 }
    .pic img { position: absolute; width: 100%; height: 100%; object-fit: cover; opacity: 0; transition: opacity .35s }
    .pic img.in { opacity: 1 }
    .pic img.behind { filter: blur(24px) brightness(.55); transform: scale(1.15) }
    .pic img.tall { object-fit: contain }
    .length { position: absolute; right: 12px; bottom: 14px; padding: 2px 9px; border-radius: 7px; background: #000c; font-size: 22px; font-weight: 600 }
    .live .length { background: #d8121f }
    ${vibecastSeenLooks(service.accent)}
    ${service.rates ? vibecastRatedLooks : ''}
    .words { position: absolute; width: ${small}px; top: ${high(small) + 10}px; transition: transform .38s var(--ease); opacity: .75 }
    .title { font-size: 19px; font-weight: 600; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden }
    .about { font-size: 16px; color: #aab1bc; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; margin-top: 2px }
    .more { display: none; font-size: 17px; line-height: 1.35; color: #c3c8d0; margin-top: 5px; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden }
    .more .tagline { display: block; color: #83e6ae; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
    .card.on { z-index: 1 }
    .card.on .pic { transform: none; box-shadow: 0 0 0 4px ${gold}, 0 18px 50px #000b }
    .card.on .words { width: ${big}px; transform: translateY(${high(big) - high(small) + 4}px); opacity: 1 }
    .card.on .title { font-size: 24px; -webkit-line-clamp: 1 }
    .card.on .about { font-size: 18px }
    ${service.described ? '' : ':where(.themed) '}.card.on .more { display: -webkit-box }
    .face { position: absolute; left: 0; top: 3px; width: 42px; height: 42px; border-radius: 50%; object-fit: cover; background: #1c2027 }
    .words.faced { padding-left: 54px }
    .row.tall .card { width: ${tall.small}px }
    .row.tall .pic { width: ${tall.big}px; height: ${tall.big * 4 / 3}px; transform: scale(${tall.small / tall.big}) }
    .row.tall .words { width: ${tall.small}px; top: ${tall.small * 4 / 3 + 10}px }
    .row.tall .card.on .pic { transform: none }
    .row.tall .card.on .words { width: ${tall.big + 130}px; transform: translateY(${tall.extra * 4 / 3 + 4}px) }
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
    ${vibecastCommonLooks(left)}
    ${vibecastLateLooks}
    .find { position: absolute; left: ${left}px; top: 24px; display: none; transition: opacity .3s }
    .find.in { display: block }
    .find input { all: unset; box-sizing: border-box; width: 760px; height: 60px; padding: 0 28px; border-radius: 30px; background: #1c2027; box-shadow: 0 0 0 2px #39404b; font-size: 24px; user-select: text }
    .find input:focus { box-shadow: 0 0 0 4px ${gold} }
    .find input::placeholder { color: #8a929e }
    .stage { position: absolute; left: 0; top: 0; width: 100vw; height: 100vh; transform-origin: 0 0; overflow: hidden; background: #000; opacity: 0; pointer-events: none; transition: opacity .2s }
    .stage.cut:not(.on), .stage.cut:not(.on) + .marks { transition: none } /* The card below has the same picture and moves away at once, so a fading one would stay behind as a ghost. */
    .stage.on { opacity: 1; will-change: transform } /* Drawn at its full size already while it is small. */
    /* Only what the compositor moves by itself, so that a busy page costs no frames. Not quite opaque, or the browser gives the preview a new surface of its own for every size it passes through. */
    .stage.moving { opacity: .999; transition: transform .55s cubic-bezier(.3, .7, .1, 1) }
    .stage.ringed { box-shadow: 0 0 0 var(--ring) ${gold} }
    /* The ring grows along with the picture. */
    .away .card.on .pic { box-shadow: none; transition: none }
    .stage img, .stage iframe { position: absolute; inset: 0; width: 100%; height: 100%; border: 0; object-fit: cover }
    .stage iframe { opacity: 0; transition: opacity .3s }
    .stage.film iframe { opacity: 1 }
    .stage.drift img { animation: drift 14s ease-in-out 4 alternate } /* Ends where it began, after a minute, so a page left alone comes to rest. */
    @keyframes drift { to { transform: scale(1.09) } }
    .away .rows { opacity: 0 }
    .away :is(.rail, .find, .glow, .hero) { opacity: 0 }
    /* Back from a film: the new page begins with the very picture that the page of the film ended with. */
    .same :is(.rows, .row, .card, .pic, .pic img, .words, h2, .stage, .rail, .item, .item span, .logo, .hero) { transition: none !important }
    .cover :is(.rows, .rail, .find, .glow, .hero, .shade) { display: none }
    ${vibecastMarkLooks(big, high(big))}
    ${service.looks ? vibecastThemeLooks(left) : ''}
    ${vibecastWideLooks}
  `);

  const below = new CSSStyleSheet();
  below.replaceSync(`
    html[vibecast-over] { overflow: hidden !important }
    html[vibecast-banner], html[vibecast-banner] body { background: #000 !important }
    html[vibecast-banner] body * { visibility: hidden !important }
    ${service.banner?.looks || ''}
    html { scrollbar-width: none !important }
    html[vibecast-side] video { transform-origin: 0 0 !important; transition: transform .35s cubic-bezier(.2, .8, .2, 1) !important; transform: var(--vibecast-film) !important }
  `);
  document.adoptedStyleSheets.push(below);

  const host = document.createElement('vibecast-tv');
  host.setAttribute('popover', 'manual');
  const root = host.attachShadow({ mode: 'open' });
  root.adoptedStyleSheets = [sheet];
  const glows = [el('div', 'glow'), el('div', 'glow')], rowsBox = el('div', 'rows'), glide = el('div', 'glide'), rail = el('div', 'rail', glide, el('div', 'brand', el('i'), service.name)), finder = el('div', 'find'), input = el('input');
  const heroName = el('b'), heroWords = el('span'), heroTop = el('div', 'top', heroName), hero = el('div', 'hero', heroTop, heroWords);
  const logo = vibecastLogo({ el, name: service.name, find: service.logo }), backdrop = el('img', 'backdrop');
  const poster = el('img'), stage = el('div', 'stage', poster), marks = el('div', 'marks');
  const all = el('div', 'all', backdrop, ...glows, el('div', 'shade'), hero, rowsBox, logo, finder, rail, stage, marks);
  stage.inert = true;
  input.placeholder = `Search ${service.name}`;
  input.spellcheck = false;
  finder.append(input);
  root.append(all);
  const themes = service.looks ? vibecastTitleThemes({ el, all, before: hero, left, accent: service.accent, runs: () => open && !busy && !held && !document.hidden }) : null;

  // ---- Where the person is ----

  // "trail" is the way back through the screens. It outlives the page, because some services load a new one for each film.
  const store = 'vibecast-tv';
  let saved = {};
  try { saved = JSON.parse(sessionStorage.getItem(store)) || {}; } catch { /* Starts fresh. */ }
  // The film of this page went on in the corner, with its browser. The one that comes after it begins where that was.
  try {
    const left = JSON.parse(localStorage.getItem(store + '-left'));
    if (left && !sessionStorage.getItem(store) && Date.now() - left.when < 7200000 && left.who === window.__vibecastWatcher?.id) saved = left.saved;
    if (left) localStorage.removeItem(store + '-left');
  } catch { /* Starts at home. */ }
  // VibeCast's home page asked for the page of a title. Back leads there again.
  if (service.opensAt) { saved = { trail: [{ out: true }], now: { ...service.opensAt, arrived: true } }; send('stay'); }
  let rows = [], at = 0, top = 0, zone = 'rows', screen = '', arg = null, railAt = 0, trail = [];
  let arrived = false; // From a film to a card in the middle of its page, and not moved since. Back then leaves that page at once.
  let open = false, busy = false, covering = false, mouse = false;
  let stale = false; // The theme was changed while a film was in front of this screen.
  let landing = null; // Lets go of a film that is on its way into its card.
  let leaving = false; // This screen is in front already, but the page below is still that of the film which was closed.
  // Why the site's own page is in sight on the first page: 'asks', when it has a question first, or 'empty', when nothing could be loaded here.
  let site = '';
  const row = () => rows[at], item = () => row()?.items[row().index];
  const wheel = vibecastWheel(), pointing = vibecastPointing();
  const moved = e => e.isTrusted && !busy && (e.movementX || e.movementY) && pointing.at(e);
  const place = () => ({ screen, arg, at, arrived, key: row()?.key, places: Object.fromEntries(rows.filter(r => r.index || r.want).map(r => [r.key, r.index || r.want])) });
  const keep = more => { saved = { trail, now: place(), ...more }; try { sessionStorage.setItem(store, JSON.stringify(saved)); } catch { /* Only the way back is lost. */ } };

  const menu = [['search', 'Search', icons.search], ['home', 'Home', icons.home], ...service.menu, ['signin', 'Sign in', icons.signin], ['menu', 'VibeCast menu', icons.menu]]
    .map(([id, name, d]) => ({ id, name, e: el('div', 'item', icon(d), el('span', '', name)) }));
  function connect(m) {
    m.e.onclick = () => { railAt = shown().indexOf(m); choose(); };
    m.e.onpointermove = e => { if (moved(e) && (zone !== 'rail' || shown()[railAt] !== m)) { zone = 'rail'; railAt = shown().indexOf(m); paint(true); } };
  }
  let profile; // Whose it is, as the service said.
  const account = vibecastAccount({
    el, icon, rail, connect, account: service.account && { ...service.account, who: async () => profile = saved.kept?.profile || await service.account.who() }, face: icons.signin, signedIn: () => service.signedIn(), hide: () => { site = 'asks'; hide(); },
    enter() { zone = 'rail'; }, service: service.name,
    repaint(line) { if (line !== undefined) railAt = line; paint(mouse); },
    keep: afresh => keep(afresh ? { trail: [], now: null } : undefined),
  });
  const own = new Set(service.menu.filter(m => m[3]).map(m => m[0])); // Only for someone who is signed in.
  const shown = () => account.inside ? account.shown() : service.signedIn() ? [account.first, ...menu.filter(m => m.id !== 'signin')] : menu.filter(m => !own.has(m.id));
  for (const m of [account.first, ...menu, ...account.lines]) { rail.append(m.e); connect(m); }

  // ---- Rows ----

  /**
   * A name such as #3 only stands for the place, until the row says what it is called.
   * @param index The card to begin at, by its number in the row or, as a text, by its id.
   */
  /** @param upright It holds games, whose pictures are upright. */
  function addRow(name, load, index = 0, upright = false) {
    const r = { load, guide, items: [], cards: [], index: 0, want: index, offset: 0, y: 0, track: el('div', 'track'), state: 'new', key: name, title: el('h2', '', name[0] === '#' ? '' : name), list: rows, tall: upright };
    r.lane = el('div', 'lane', r.track);
    r.box = el('div', upright ? 'row tall' : 'row', r.title, r.lane);
    for (let i = 0; i < (upright ? 8 : 5); i++) { const c = el('div', 'card blank', el('div', 'pic')); c.style.transform = `translateX(${i * sizeOf(r).step}px)`; r.track.append(c); }
    r.title.onclick = () => { if (busy || !(themes?.layout || r.season) || row() === r) return; zone = 'rows'; at = rows.indexOf(r); arrived = false; if (guide) guide.left = true; paint(); };
    rows.push(r);
    rowsBox.append(r.box);
    return r;
  }
  /**
   * The seasons of a series, a row for each. How many there are is only known once they were asked for.
   * @param seasons Promise of the seasons, each with its title. @param key Names the row of the season with this number, from 0. @param load Gives the row of one.
   */
  function addSeasons(seasons, key, load) {
    seasons.catch(() => {}); // Each row reports it when its turn comes.
    const mine = Array.from({ length: 40 }, (_, i) => add(key(i), async () => { const s = (await seasons)[i]; return s ? load(s) : { items: [] }; }));
    for (const r of mine) { r.season = true; r.box.classList.add('season'); }
    seasons.then(all => {
      mine.forEach((r, i) => {
        if (all[i]) { r.named = true; if (r.state !== 'ready') r.title.textContent = all[i].title; }
        else if (r.state === 'new' && r.list.includes(r)) { r.list.splice(r.list.indexOf(r), 1); r.box.remove(); } // One that is loading goes by itself.
      });
      if (!mine.some(r => rows.includes(r))) return;
      at = clamp(at, 0, rows.length - 1);
      top = Math.min(top, at);
      paint(mouse);
    }, () => {});
  }

  /** One title over the whole width, with buttons. Its film is the page's own, which shows through behind it. */
  function addBannerRow(load) {
    const r = { banner: true, load, items: [], cards: [], buttons: [], index: 0, want: places['#banner'] || 0, offset: 0, y: 0, track: el('div'), state: 'new', key: '#banner', title: el('div'), list: rows };
    r.box = el('div', 'row', r.track);
    rows.push(r);
    rowsBox.append(r.box);
  }
  function fillBanner(r, v) {
    r.state = 'ready';
    r.items = v.items;
    r.index = Math.min(r.want, v.items.length - 1);
    r.name = el('div', 'name', v.title);
    r.title.textContent = v.title;
    backdrop.onload = () => backdrop.classList.add('in');
    backdrop.src = v.image || '';
    r.buttons = v.items.map((o, i) => {
      const b = el('div', '', icon(icons[o.icon]), o.title), here = () => { zone = 'rows'; at = rows.indexOf(r); r.index = i; paint(true); };
      b.onpointermove = e => { if (moved(e) && (row() !== r || r.index !== i || zone !== 'rows')) here(); };
      b.onclick = () => { if (!busy) { here(); play(); } };
      return b;
    });
    const facts = el('div', 'facts', v.about || '');
    if (v.rate) r.rate = { id: v.id, ...v.rate, show: scores => rateLine(facts, vibecastRateChosen(scores)) };
    r.track.replaceChildren(el('div', 'banner', r.name, facts, el('div', 'story', v.words || ''), el('div', 'does', ...r.buttons)));
  }

  function fill(r, found) {
    if (r.banner) { fillBanner(r, found); return; }
    if (r.state !== 'ready') { r.track.replaceChildren(); r.state = 'ready'; }
    if (found.name) r.title.textContent = found.name;
    r.more = found.more;
    r.counted = found.counted;
    if (found.count) r.title.dataset.count = found.count;
    for (const v of found.items) {
      if (!v || r.items.some(o => o.id === v.id)) continue;
      const img = el('img', v.tall ? 'tall' : ''), pic = el('div', 'pic'), imgs = v.tall && !r.tall ? [el('img', 'behind'), img] : [img];
      for (const m of imgs) { m.decoding = 'async'; m.onload = () => m.classList.add('in'); }
      pic.append(...imgs);
      if (v.length) pic.append(el('div', 'length', v.length));
      const card = el('div', 'card' + (v.live ? ' live' : '') + (v.rate && service.rates ? ' rateable' : ''), pic, el('div', 'words', el('div', 'title', v.title), el('div', 'about', v.about || ''), el('div', 'more', v.words || '')));
      if (v.tagline) card.querySelector('.more').prepend(el('div', 'tagline', v.tagline));
      if (v.face) { const f = el('img', 'face'), w = card.querySelector('.words'); f.decoding = 'async'; f.src = v.face; w.classList.add('faced'); w.prepend(f); }
      if (v.number) card.append(el('div', 'number', String(v.number)));
      if (v.length) card.querySelector('.about').dataset.length = v.length;
      vibecastShowSeen(card, v);
      if (scores.has(v.id)) vibecastShowRated(card, scores.get(v.id));
      let fetched = false; // The one that peeks in at the left only comes into view with a click.
      const place = () => r.items.indexOf(v), here = () => { zone = 'rows'; at = rows.indexOf(r); r.index = place(); paint(true); };
      card.onpointermove = e => { if (moved(e) && !card.classList.contains('gone') && (row() !== r || r.index !== place() || zone !== 'rows')) here(); };
      card.onclick = () => {
        if (fetched) { fetched = false; return; }
        if (!busy && !holding.over()) { here(); play(); }
      };
      card.onpointerdown = e => {
        fetched = !busy && !e.button && card.classList.contains('gone');
        if (fetched) { here(); paint(); } else if (!busy && !e.button) { here(); holding.start({ x: e.clientX, y: e.clientY }); }
      };
      card.oncontextmenu = e => { e.preventDefault(); if (!busy && !holding.over()) { here(); titleMenu({ x: e.clientX, y: e.clientY }); } };
      r.items.push(v);
      r.cards.push({ card, imgs });
      r.track.append(card);
    }
    if (r.want) { r.index = typeof r.want === 'string' ? Math.max(0, r.items.findIndex(o => o.id === r.want)) : Math.min(r.want, Math.max(0, r.items.length - 1)); r.want = 0; }
    count(r);
  }
  /** How many of a season were watched, beside its name. */
  function count(r) {
    if (!r.counted) return;
    const n = r.items.filter(v => v.done).length;
    if (n) r.title.dataset.count = n === r.items.length ? 'All watched' : `${n} of ${n && r.items.length} watched`; else delete r.title.dataset.count;
  }

  // On the page of a series: which episode comes next, as the service says. { ask, when, answer: promise of { key: the row, id } or null }
  let guide = null;
  function askGuide(g) { g.when = Date.now(); g.answer = g.ask().catch(e => { console.warn('VibeCast', e); return null; }); }
  /** Marks that episode in a row. Without an answer in good time the row comes without it. */
  async function markNext(r, found) {
    const to = r.guide && await Promise.race([r.guide.answer, new Promise(done => setTimeout(done, 3000, null))]);
    if (to?.key === r.key) found.items = found.items.map(v => v?.id === to.id ? { ...v, next: true } : v);
    return found;
  }

  /** What the rows hold, for the page that comes next: this screen can then be there at once, as it was. */
  const contents = () => ({ screen, id: arg?.id ?? arg?.query, profile, mouse, top, rows: rows.map(r => ({ key: r.key, offset: r.offset, name: r.title.textContent, count: r.title.dataset.count, items: r.state === 'ready' && !r.banner ? (r.season ? r.items : r.items.slice(0, Math.max(24, r.index + 12))) : null })) });
  function putBack(kept) {
    const known = new Map(kept.rows.map(r => [r.key, r]));
    for (const r of rows) if (!known.has(r.key)) r.box.remove(); // It had turned out empty.
    rows = rows.filter(r => known.has(r.key));
    for (const r of rows) {
      const k = known.get(r.key);
      r.list = rows;
      if (k.items?.length) { fill(r, k); r.kept = r.placed = true; r.offset = k.offset || 0; }
    }
  }
  /** Asks again for a row that was put back. Only what is different changes, and the choice stays on the same title. */
  async function renew(r) {
    r.kept = false;
    let found;
    if (r.guide && Date.now() - r.guide.when > 5000) askGuide(r.guide);
    try { found = await markNext(r, await r.load()); } catch (e) { console.warn('VibeCast', e); return; }
    if (!found.items.some(Boolean)) return;
    const chosen = r.items[r.index], old = new Map(r.items.map((v, i) => [v.id, { v, c: r.cards[i] }])), first = found.items.filter(Boolean);
    const all = r.index < first.length || first.some(v => v.id === chosen?.id) ? first : [...first, ...r.items]; // It was further along than the first part of the row.
    r.items = [];
    r.cards = [];
    for (const v of all) {
      const o = old.get(v.id);
      if (!o) { fill(r, { items: [v] }); continue; }
      if (r.items.includes(o.v)) continue;
      old.delete(v.id);
      for (const k of ['seen', 'left', 'done', 'next']) delete o.v[k];
      r.items.push(Object.assign(o.v, v));
      vibecastShowSeen(o.c.card, o.v);
      r.cards.push(o.c);
    }
    for (const { c } of old.values()) c.card.remove();
    r.more = found.more;
    r.counted = found.counted;
    count(r);
    const i = r.items.indexOf(chosen);
    r.index = i >= 0 ? i : clamp(r.index, 0, r.items.length - 1);
    if (r.list === rows) paint(mouse);
  }

  const nothing = vibecastNothing({ el, name: service.name, site: () => { site = 'empty'; hide(); }, anew() { keep({ now: { screen, arg } }); location.reload(); } });
  let told = false;
  async function need(r) {
    if (r?.kept && !leaving) renew(r);
    if (r?.state !== 'new') return;
    r.state = 'loading';
    const list = r.list;
    let found = { items: [] }, failed = false;
    try { found = await markNext(r, await r.load()); } catch (e) { failed = list.failed = true; console.warn('VibeCast', e); }
    const i = list.indexOf(r), shows = list === rows;
    if (found.items.length) {
      fill(r, found);
      if (shows && screen === 'home') nothing.loaded();
      if (open && shows && !told) { told = true; send('layout'); } // It can be shown, whatever the page underneath still loads.
    } else if (list.length > 1) {
      // An empty row goes away, and the choice stays where it was.
      list.splice(i, 1);
      r.box.remove();
      if (!shows) return;
      if (at > i || at >= rows.length) at = Math.max(0, at - 1);
      top = Math.min(top, at);
    } else {
      r.state = 'empty';
      r.track.replaceChildren();
      if (shows && open && (list.failed || screen === 'home')) nothing.say(r, screen === 'home');
      else r.box.append(el('div', 'note', screen === 'search' ? 'Nothing found.' : 'Nothing here yet.'));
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
    const choosing = zone === 'rows' && !!item(), from = screen === 'search' ? 112 : screen === 'home' ? (rows[0]?.banner ? 80 : 104) : !heroName.textContent ? 80 : heroWords.textContent ? 232 : 124;
    const span = (a, b) => rows.slice(a, b).reduce((sum, r) => sum + heightOf(r, false), 0);
    const L = themes?.layout;
    if (!mouse || L) top = at;
    else if (from + span(top, at) + heightOf(row(), true) > innerHeight + 60) top = at - 1;
    // Below the first row, the heading makes room for the pictures.
    let y = (top > 0 ? 80 : from) - span(0, top);
    logo.classList.toggle('in', screen === 'home' && top === 0 && zone !== 'rail');
    hero.classList.toggle('in', !!heroName.textContent && top === 0);
    tellSeasons(L);
    if (L) placeSeasons(L); else rows.forEach((r, i) => { r.box.classList.toggle('tab', r.above); placeRow(r, r.above ? 38 : y, i); y += heightOf(r, i === at && choosing); });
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
    rate();
  }

  // ---- Ratings, which VibeCast finds for services that say what tells a title apart ----

  const scores = new Map(); // By the id of the title. An empty list is one that nobody has rated.
  let rateTimer, about = null; // The title that this page is about: { arg, rate }.
  const rateLine = (e, list) => {
    const old = e.querySelector(':scope > .rates'), key = JSON.stringify(list);
    if (old && old.key === key) return;
    old?.remove();
    if (list.length) { const box = vibecastRates(list); box.key = key; e.prepend(box); e.style.display = ''; }
  };
  const rates = () => !!service.rates && !!window.__vibecastRatings;
  let rater = window.__vibecastRatings;
  /** The setting may have changed. All ratings of a title come together, so another source needs no asking. */
  function reRate() {
    const now = window.__vibecastRatings;
    if (now && now !== rater) { rater = now; for (const [id, list] of [...scores]) rated(id, list); }
    rate();
  }
  function ratePage() {
    const list = (screen === 'series' || screen === 'film') && scores.get(String(arg?.id)) || [];
    for (const e of [heroTop, ...themes ? [themes.facts] : []]) rateLine(e, list);
  }
  /** Asks for what is in sight, once nobody has moved for a moment. */
  function rate() {
    if (!service.rates) return;
    all.classList.toggle('rateless', !rates());
    ratePage();
    clearTimeout(rateTimer);
    if (rates()) rateTimer = setTimeout(rateNow, 300, 20000);
  }
  /** @param again When to ask once more for what has had no answer by then, such as while Plex wanted a pause. */
  function rateNow(again) {
    if (!open || busy || !rates()) return;
    if ((screen === 'series' || screen === 'film') && arg?.id && about?.arg !== arg) {
      const mine = about = { arg };
      if (!scores.has(String(arg.id))) Promise.resolve(service.rates(arg)).then(r => { if (about === mine && r) { mine.rate = { id: String(arg.id), ...r }; rate(); } }).catch(e => console.warn('VibeCast', e));
    }
    const near = rows.slice(top, top + 3).flatMap(r => {
      if (r.rate) return [r.rate];
      const from = S.list || S.panels ? Math.max(0, r.index - 1) : Math.max(0, Math.floor(-r.offset / sizeOf(r).step));
      return r.items.slice(from, from + 6).filter(v => v.rate).map(v => ({ id: v.id, ...v.rate }));
    });
    const chosen = item(), first = [...about?.arg === arg && about.rate ? [about.rate] : [], ...near.filter(t => t.id === chosen?.id), ...near];
    const list = first.filter((t, i) => !scores.has(t.id) && first.findIndex(o => o.id === t.id) === i).slice(0, 24).map(({ show, ...t }) => t);
    if (!list.length) return;
    send('rate', { list });
    if (again < 1e6) rateTimer = setTimeout(rateNow, again, again * 2);
  }
  /** VibeCast has found the ratings of a title. */
  function rated(id, list) {
    scores.set(id, list);
    for (const r of rows) {
      if (r.rate?.id === id) r.rate.show(list);
      r.items.forEach((v, i) => {
        if (v.id !== id || !v.rate) return;
        vibecastShowRated(r.cards[i].card, list);
      });
    }
    ratePage();
  }

  /** What the headings say on the page of a title: which episode of how many is chosen, and which seasons are before and after it. */
  function tellSeasons(L) {
    const page = !!L || rows.some(r => r.season);
    const say = (r, what, words) => { if (!words) delete r.title.dataset[what]; else if (r.title.dataset[what] !== words) r.title.dataset[what] = words; };
    rows.forEach((r, i) => {
      if (r.banner) return;
      const near = page && !!r.title.textContent && Math.abs(i - at) === 1, v = i === at && r.season && r.items[r.index], done = v && r.items.filter(o => o.done).length;
      r.above = near && i === top - 1;
      say(r, 'at', v && (!v.number || +v.number === r.index + 1 ? `Episode ${r.index + 1} of ${r.items.length}` : `${r.index + 1} of ${r.items.length}`)); // Some seasons go on counting where the one before ended.
      say(r, 'seen', v && done && (done === r.items.length ? 'All watched' : `${done} watched`));
      say(r, 'way', near && (L?.list ? i < at ? 'left' : 'right' : i < at ? 'up' : 'down'));
    });
  }
  /** On a page with a theme only the chosen season is there. The one before stands above its name and the next one below it, or all beside it. */
  function placeSeasons(L) {
    let x = 0;
    rows.forEach((r, i) => {
      const after = i > at, tab = r.above || (!!L.tabs && after);
      r.box.classList.toggle('aside', i !== at);
      r.box.classList.toggle('tab', tab);
      placeRow(r, i < at ? L.first - (r.above ? L.tabs ? 0 : 42 : 60) : L.first + (tab ? 0 : (i - at) * heightOf(r)), i, after && tab ? x : 0);
      set(r.title, 'transform', i === at && L.tabs && x ? `translateX(${x}px)` : '');
      if (!L.tabs || i < at && !r.above) return;
      if (after && i > at + 3) { set(r.box, 'opacity', '0'); return; }
      const wide = r.title.offsetWidth, fits = !after || x + wide < (L.list ? 860 : 1300), known = r.state === 'ready' || r.named;
      if (after) set(r.box, 'opacity', fits && known ? '1' : '0');
      x += fits ? wide + 44 : 1e4;
    });
    themes.at(item(), guide?.left);
  }
  const nextSeason = r => r.season && r.index === r.items.length - 1 && !!(rows[at + 1]?.season && (rows[at + 1].named || rows[at + 1].state === 'ready'));
  /** The first episode of the season after this one. */
  function toNextSeason() { const r = rows[++at]; r.index = r.want = 0; }
  /** Where the picture of the chosen card is, in the rows. */
  function cardAt(r) {
    const { big, step } = sizeOf(r), c = r.spot || { x: r.offset + r.index * step, y: 0, w: big, h: highOf(r) };
    return { ...c, x: left + c.x, y: r.y + head + c.y };
  }
  /** The cards of a theme that has them below each other. */
  function placeList(r, on) {
    const { line, more } = S, room = innerHeight - S.first - head;
    if (r.from === undefined || !mouse) r.from = Math.max(0, r.index - 2);
    else r.from = clamp(r.from, Math.max(0, r.index - 4), r.index);
    r.cards.forEach(({ card }, n) => {
      const y = (n - r.from) * line + (on && n > r.index ? more : 0), gone = y < 0 || y > room;
      set(card, 'transform', `translateY(${y}px)`);
      hideCard(card, gone);
      if (!gone && y === 0 && r.from > 0 && n !== r.index) set(card, 'pointerEvents', 'none'); // Half faded. Under a mouse the list would run away from it.
    });
    r.lane.classList.toggle('before', r.season && r.from > 0);
    r.lane.classList.toggle('after', r.season && (r.items.length - r.from) * line + more > room);
    r.spot = { x: 60, y: (r.index - r.from) * line + 12, w: S.big, h: high(S.big) };
  }
  /** The cards of a theme that has them as panels of a page. Under a mouse the page stays as it is. */
  function placePanels(r) {
    const last = r.items.length - 1, page = () => vibecastPanels(Math.min(3, r.main), last - r.main);
    if (r.main === undefined || !mouse || !page()[r.index - r.main]) r.main = r.index;
    const all = page();
    r.cards.forEach(({ card }, n) => {
      const p = all[n - r.main];
      hideCard(card, !p);
      if (!p) return;
      const [x, y, w, h, clip] = p;
      set(card, 'transform', `translate(${x}px, ${y}px)`);
      for (const [k, v] of [['--w', w + 'px'], ['--hi', h + 'px'], ['--clip', clip]]) if (card.style.getPropertyValue(k) !== v) card.style.setProperty(k, v);
      const v = r.items[n], short = v.short ? v.short : v.done ? 'Watched' : v.seen && v.left ? vibecastLeft(v.left) : v.length || (v.about?.length < 22 ? v.about : '');
      const about = card.querySelector('.about');
      if (about.dataset.short !== short) about.dataset.short = short;
    });
    const [x, y, w, h] = all[r.index - r.main] || all[0];
    r.spot = { x: x + 5, y: y + 5, w: w - 10, h: h - 10 };
  }
  function hideCard(card, gone) { set(card, 'opacity', gone ? '0' : '1'); set(card, 'pointerEvents', gone ? 'none' : ''); }

  /** How much is left free for the episode before the chosen one. The last one at the right must show enough to look cut off too, and not only its edge. */
  function peekOf(big, step) {
    const seen = (innerWidth - 2 * vibecastBeside() - left - peek - big - gap) % step, short = 70 - seen;
    return short <= 0 ? peek : short <= 40 ? peek - short : peek + seen + gap + 50;
  }

  function placeRow(r, y, i, x0 = 0) {
    const on = i === at && zone === 'rows', { big, step, extra } = sizeOf(r);
    r.y = y;
    set(r.box, 'transform', x0 ? `translate(${x0}px, ${y}px)` : `translateY(${y}px)`);
    set(r.box, 'opacity', i < top && !r.above ? '0' : '1');
    set(r.box, 'visibility', i < top - 1 || i > top + 3 ? 'hidden' : 'visible');
    r.box.classList.toggle('on', on);
    if (r.banner) { r.buttons.forEach((b, n) => b.classList.toggle('on', on && n === r.index)); return; }
    r.spot = null;
    if (S.list || S.panels) {
      if (S.list) placeList(r, on); else placePanels(r);
      r.cards.forEach(({ card, imgs }, n) => {
        card.classList.toggle('on', on && n === r.index);
        if (i >= top - 1 && i < top + 2 && r.items[n].image && Math.abs(n - r.index) < 9) for (const m of imgs) if (!m.src) m.src = r.items[n].image;
      });
      return;
    }
    if (i === at || !r.placed) {
      // Buttons keep the choice at the left. The picture under a mouse must not slide away from it.
      // Part of the episode before stays in sight.
      const x = r.offset + r.index * step, room = innerWidth - 2 * vibecastBeside() - left - 24, from = r.season && r.index > 0 ? peekOf(big, step) : 0;
      if (!mouse || !r.placed) r.offset = from - r.index * step;
      else if (x + big > room) r.offset += room - x - big;
      else if (x < from / 2) r.offset += from - x;
      r.placed = r.items.length > 0;
    }
    set(r.track, 'transform', `translateX(${r.offset}px)`);
    const near = i >= top - 1 && i < top + 4, seasoned = !!r.season && r.items.length > 0;
    r.lane.classList.toggle('before', seasoned && r.offset < -10);
    r.lane.classList.toggle('after', seasoned && left + r.offset + (r.items.length - 1) * step + big > innerWidth - 2 * vibecastBeside());
    r.cards.forEach(({ card, imgs }, n) => {
      set(card, 'transform', `translateX(${n * step + (on && n > r.index ? extra : 0)}px)`);
      card.classList.toggle('on', on && n === r.index);
      const x = n * step + r.offset, cut = x < -10;
      hideCard(card, cut && !(seasoned && x > -step)); // The side menu is there.
      if (cut) set(card, 'pointerEvents', seasoned && i === at && x > -step ? 'auto' : 'none');
      card.classList.toggle('gone', cut);
      if (near && r.items[n].image && Math.abs(n - r.index) < 9) for (const m of imgs) if (!m.src) m.src = r.items[n].image;
    });
  }

  /** One long list as several rows, so that more of it is in view. The last row takes the rest. */
  function addRows(loading, ...names) {
    loading.catch(() => {}); // Each row reports it when its turn comes.
    names.forEach((name, i) => add(name, () => loading.then(f => i < names.length - 1 ? { items: f.items.slice(i * 10, i * 10 + 10) } : { items: f.items.slice(i * 10), more: f.more })));
  }
  let places = {};
  const add = (name, load, upright) => addRow(name, load, places[name] || 0, upright);
  const isThemed = name => name === 'series' || name === 'film' || !!service.themed?.(name);

  function show(name, what = null, back = null) {
    screen = name;
    arg = what;
    rows = [];
    places = back?.places || {};
    arrived = !!back?.arrived;
    at = top = 0;
    zone = 'rows';
    rowsBox.replaceChildren();
    themes?.open(isThemed(name) ? service.browse === name ? { id: name, browse: true } : what : null, v => service.looks(name, v || what));
    S = themes?.layout ? { ...themes.layout, step: themes.layout.small + gap, extra: themes.layout.big - themes.layout.small } : plain;
    heroName.textContent = what?.title || '';
    heroWords.textContent = what?.words || '';
    if (name === 'search' && !what?.query) zone = 'input';
    else if (name === 'search') { input.value = what.query; heroName.textContent = ''; }
    guide = null;
    // Called before the rows are added: the page then opens at the episode that comes next, unless it goes back to another place.
    const startAt = ask => {
      const g = guide = { ask };
      askGuide(g);
      if (!back?.key) g.answer.then(to => {
        const i = to && guide === g && !g.left ? rows.findIndex(r => r.key === to.key) : -1;
        if (i < 0 || zone !== 'rows' || at || rows.some(r => r.state === 'ready')) return; // Somebody has moved, or it came too late.
        rows[i].want = to.id;
        at = i;
        paint();
        keep();
      });
    };
    // What was found out about the title since. It may belong on another page than this one, such as that of its series.
    const learn = (to, found) => {
      if (arg !== what || screen !== name || !open || busy) return;
      if (to !== name || String(found.id) !== String(what.id)) { show(to, found, { arrived }); return; }
      Object.assign(what, found);
      heroName.textContent = what.title || '';
      heroWords.textContent = what.words || '';
      keep();
    };
    if (zone !== 'input') service.rows(name, what, { add, addRows, addSeasons, addBanner: addBannerRow, startAt, learn });
    const kept = back?.kept;
    if (kept?.screen === name && kept.id === (what?.id ?? what?.query)) putBack(kept);
    // Rows that turned out empty were gone by then, so the name counts before the number.
    at = rows.findIndex(r => r.key === back?.key);
    if (at < 0) at = clamp(back?.at || 0, 0, Math.max(0, rows.length - 1));
    if (kept) top = clamp(kept.top || 0, 0, at);
    paint(!!kept?.mouse); // A mouse can have chosen a card anywhere on the screen, and that is where it still is.
    keep();
  }
  /** Opens a screen that Back leaves again. */
  function enter(name, what) { trail.push(place()); show(name, what); }

  function choose() {
    const m = shown()[railAt], what = m?.id;
    if (account.press(m)) return;
    if (what === 'signin') location.href = service.signInUrl;
    else if (what === 'menu') send('menu');
    else if (what === 'search') { input.value = ''; trail = []; show('search'); askForText(); }
    else if (what) { trail = []; show(what); }
  }
  const askForText = () => send('keyboard', { label: `Search ${service.name}` });

  // ---- The menu of a title, for those that lead somewhere else than to their film ----

  let asked = null;
  /** Where a small menu about the chosen title comes up. */
  const menuSpot = () => { const b = row().buttons?.[row().index]?.getBoundingClientRect(), c = !b && cardAt(row()); return b ? { x: b.left + b.width * .3, y: b.bottom + 8 } : { x: c.x + c.w * .12 + vibecastBeside(), y: c.y + c.h * .62 }; };
  /** Has VibeCast show it. @param at Where the pointer is, or nothing to have it at the card. False for a title without one. */
  function titleMenu(at) {
    const v = open && !busy && zone === 'rows' && item(), page = v && v.url && service.pageOf?.(v, { screen, arg });
    if (!page) return false;
    const { x, y } = at || menuSpot();
    asked = { v, there: page.there() }; // Asked for already while the menu is read.
    asked.there.catch(() => {});
    send('title', { title: v.title || '', page: page.name, begun: !!v.seen, url: new URL(v.url, location.href).href, image: v.wide || v.image, x: x / innerWidth, y: y / innerHeight });
    return true;
  }
  /** What was chosen in it: "play", or "page" for the page of its series or film. */
  async function chose(what) {
    const { v, there } = asked || {};
    asked = null;
    if (!v || !open || busy) return;
    if (what === 'play') { playNow(v, row()); return; }
    if (item() !== v) return;
    try {
      const slow = setTimeout(say, 400, 'Loading…');
      const { screen = 'series', arg, place: to } = await there.finally(() => clearTimeout(slow));
      if (!open || busy || item() !== v) return;
      trail.push(place());
      show(screen, arg, { ...to, arrived: true });
    } catch (e) { console.warn('VibeCast', e); say('Couldn\'t load this.'); }
  }
  // Holding OK or the mouse button brings the menu. A title that has one therefore opens as the button is let go.
  const holding = (() => {
    let timer = 0, from = null, done = 0;
    const stop = () => { clearTimeout(timer); timer = 0; from = null; };
    addEventListener('pointermove', e => { if (from && Math.hypot(e.clientX - from.x, e.clientY - from.y) > 12) stop(); }, { capture: true, passive: true });
    for (const what of ['pointerup', 'pointercancel', 'blur']) addEventListener(what, e => { if (what !== 'blur' || e.target === window) stop(); }, true);
    host.addEventListener('dragstart', e => e.preventDefault()); // Else a hand that trembles would drag the picture.
    return {
      /** False when the title has no menu, so there is nothing to wait for. */
      start(at) {
        stop();
        if (!item()?.url || !service.pageOf?.(item(), { screen, arg })) return false;
        from = at || null;
        timer = setTimeout(() => { stop(); if (titleMenu(at)) done = performance.now(); }, 500);
        return true;
      },
      get on() { return !!timer; },
      stop,
      /** The menu has just come, so letting go of the mouse is no click. */
      over: () => performance.now() - done < 1500 && (done = 0, true),
    };
  })();

  // ---- The preview ----

  let frame, wanted = null, playing = false, timer, held = false, last, lit = 0;

  /** Lays the stage over the chosen card, or over everything. It is always drawn at full size, so a zoom is only a transform. */
  /** @param framed It keeps the ring and round corners of its card for now. */
  function stageAt(full, framed = false) {
    const r = row();
    full ||= !r || r.banner;
    const c = full ? { w: big } : cardAt(r), s = c.w / (innerWidth - 2 * vibecastBeside());
    set(stage, 'transform', full ? 'none' : `translate(${c.x}px, ${c.y}px) scale(${s}, ${c.h / innerHeight})`);
    if (full) vibecastMarks(marks); else { vibecastMarks(marks, r.cards[r.index]?.card, c.x, c.y); set(marks, 'width', c.w + 'px'); set(marks, 'height', c.h + 'px'); }
    if (framed) return;
    set(stage, 'borderRadius', full || /poster|manga/.test(themes?.theme) ? '0px' : 16 / s + 'px');
    stage.style.setProperty('--ring', full ? '0px' : 4 / s + 'px');
  }
  // The film behind the banner runs while the banner is on the screen, and at no other time.
  // Its sound is only heard while its own buttons are chosen. A mouse keeps it in sight over the rows below, so there it plays silently.
  let bannerOn = false, bannerTimer, hushed = null;
  function bannerCheck() {
    const b = service.banner, r = rows[0], v = b?.film(), show = !!b && open && !busy && screen === 'home' && top === 0 && !!r?.banner && r.state === 'ready', runs = show && !held;
    const quiet = open && !busy && !(runs && zone === 'rows' && at === 0);
    if (hushed && (hushed !== v || !quiet)) { hushed.muted = false; hushed = null; }
    if (v && quiet && !v.muted) { v.muted = true; hushed = v; }
    if (show !== bannerOn) {
      bannerOn = show;
      all.classList.toggle('banner-on', show);
      clearInterval(bannerTimer);
      if (show) { scrollTo(0, 0); bannerTimer = setInterval(bannerCheck, 400); }
    }
    const mark = show && !r.marked && b.mark();
    if (mark) { r.marked = true; const i = el('img', 'mark'); i.onload = () => r.name.replaceWith(i); i.src = mark; }
    if (runs && v?.paused && !v.ended && v.readyState > 1) v.play().catch(() => {});
    else if (!runs && v && !v.paused && open && !busy) v.pause();
    const seen = show && !!v && !v.ended && v.readyState > 1 && v.currentTime > 0;
    backdrop.classList.toggle('behind', seen);
    host.classList.toggle('clear', seen);
    document.documentElement.toggleAttribute('vibecast-banner', seen);
  }
  function focused() {
    bannerCheck();
    themes?.wake();
    const v = open && zone === 'rows' && item() || null;
    if (v === last) { if (v && playing && !busy) stageAt(false); return; }
    last = v;
    stopPreview();
    if (v && !row().banner) timer = setTimeout(() => preview(v), 600);
  }
  function stopPreview() {
    clearTimeout(timer);
    landing?.(true);
    if (stage.classList.contains('on')) stage.classList.toggle('cut', stage.classList.contains('drift'));
    stage.classList.remove('on', 'film', 'moving', 'ringed', 'drift');
    frame?.remove();
    frame = wanted = null;
    playing = false;
  }
  /** The large picture of a title, once it can be drawn. Until then the stage would show black, or the title before. */
  async function large(v) {
    const i = new Image();
    i.src = v.wide;
    await i.decode();
    return i.src;
  }
  function preview(v) {
    lit ^= 1;
    glows[lit].style.backgroundImage = v.image ? `url("${v.image}")` : '';
    glows.forEach((g, i) => g.classList.toggle('on', i === lit));
    if (held || S.still) return;
    wanted = v;
    const src = service.preview?.(v);
    if (src) {
      poster.src = v.wide || v.image || '';
      frame = el('iframe');
      frame.allow = 'autoplay; encrypted-media';
      frame.src = src;
      stage.append(frame);
    } else if (v.wide) {
      // Nothing to play before it is opened, so the picture itself moves a little.
      large(v).then(async src => {
        if (wanted !== v || busy) return;
        poster.src = src;
        await poster.decode();
        if (wanted !== v || busy) return;
        playing = true;
        stageAt(false);
        stage.classList.add('on', 'drift');
      }).catch(() => {}); // The card keeps its own picture.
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
  // For services that stay behind this screen also while a film does not start. What is being opened, and how that goes.
  let goal = null, began = 0, failed = false, returning = false;
  const lateWhat = el('b'), lateDo = el('span'), late = el('div', 'late', lateWhat, lateDo);
  all.append(late);
  function sayLate(what = '', does = '') { if (what) [lateWhat.textContent, lateDo.textContent] = [what, does]; late.classList.toggle('in', !!what); }
  /** Opens the film anew, with a fresh page. */
  async function again() {
    clearInterval(waiting);
    failed = false;
    sayLate('Loading…');
    const { url, image, tries } = goal;
    if (!await vibecastReachable(url)) { if (busy && !returning) fail(`${service.name} can't be reached`); return; }
    if (!busy || returning) return; // Left meanwhile.
    Object.assign(saved, { opening: { url, image, when: Date.now(), tries: tries + 1, direct: !!window.__vibecastDirect } });
    try { sessionStorage.setItem(store, JSON.stringify(saved)); } catch { /* It opens without its picture. */ }
    location.assign(url);
  }
  function fail(what) {
    clearInterval(waiting);
    failed = true;
    sayLate(what, 'Press OK to try again or Back to return.');
    if (host.matches(':popover-open')) host.hidePopover();
    raise(); // Over a player that fills the screen by now.
    // It may only have been slow.
    let was;
    waiting = setInterval(() => { const film = service.film(), now = film && !film.paused && film.readyState > 2 ? film.currentTime : undefined; if (was !== undefined && now > was) hide(); was = now; }, 250);
  }
  /**
   * Leaves a film for this screen, which shows itself again when its page is there.
   * @param anew With a fresh page, which starts where "saved" says.
   */
  function goHome(anew = false) {
    clearInterval(waiting);
    failed = false;
    sayLate();
    if (service.isHome(location.pathname)) { settle(); return; }
    returning = busy = true;
    if (anew) location.assign('/');
    if ((anew || !vibecastWayBack(service.isFilm, '/')) && !isOver()) { raise(); covering = true; host.classList.add('cover'); all.classList.add('cover'); poster.src = ''; stage.classList.add('on'); stageAt(true); }
  }
  /**
   * Leaves a film for a screen about it. Back leads on to where the film was started, which can be VibeCast's own home page.
   * @param back Where to begin: the "key" of a row, and in "places" the card of each row.
   */
  function leaveTo(name, what, back) {
    if (isOver() && !starting()) return;
    leaveFilm();
    back = { ...back, arrived: true };
    const same = p => p?.screen === name && String(p.arg?.id) === String(what.id);
    opened = null;
    if (screen) {
      if (!same({ screen, arg })) trail.push(place());
      show(name, what, back);
      goHome();
      return;
    }
    // The film has a page of its own, which never showed this screen.
    const direct = !!window.__vibecastDirect, from = saved.now?.screen ? saved.now : { screen: 'home' };
    if (direct) { send('stay'); window.__vibecastDirect = false; }
    saved = { trail: direct ? [{ out: true }] : [...saved.trail || [], ...same(from) ? [] : [from]], now: { screen: name, arg: what, ...back } };
    try { sessionStorage.setItem(store, JSON.stringify(saved)); } catch { /* It leads to the first page. */ }
    if (service.closes) crossTo(name, what, back); else goHome(true);
  }
  /**
   * From a film with a page of its own to a screen about it. The film's last picture stays until that screen is drawn, still on the page of the film, and then
   * blends into it. The page that belongs to the screen loads after that, and begins with the same picture.
   */
  async function crossTo(name, what, back) {
    clearInterval(waiting);
    load = null;
    const films = [...document.querySelectorAll('video')], lets = films.map(f => vibecastFadeOut(f, 150));
    setTimeout(() => films.forEach((f, i) => { f.pause(); lets[i](); }), 170);
    host.style.opacity = '0';
    raise();
    leaving = open = busy = true;
    all.classList.remove('away', 'cover');
    host.classList.remove('cover');
    all.classList.add('still', 'same');
    trail = saved.trail || [];
    show(name, what, back);
    const slow = setTimeout(say, 500, 'Loading…');
    const end = performance.now() + 3000; // Slower than that, it fills up in sight.
    while (!isDrawn() && performance.now() < end) await new Promise(r => setTimeout(r, 30));
    await Promise.race([Promise.all(pictures().map(i => i.decode().catch(() => {}))), new Promise(r => setTimeout(r, 400))]);
    clearTimeout(slow);
    document.documentElement.setAttribute('vibecast-over', '');
    const blend = host.animate([{ opacity: 0 }, { opacity: 1 }], { duration: 350, easing: 'ease-in-out' });
    host.style.opacity = '';
    busy = false;
    last = undefined;
    focused();
    await Promise.race([blend.finished.catch(() => {}), new Promise(r => setTimeout(r, 600))]);
    all.classList.remove('same');
    if (leaving) location.assign('/'); // Unless another film was opened meanwhile.
  }
  /** The pictures of the chosen row, as far as they are asked for. */
  const pictures = () => (row()?.cards || []).flatMap(c => c.imgs).filter(i => i.src);
  /** Whether all that is in sight has come, or never will. */
  const isDrawn = () => !['new', 'loading'].includes(row()?.state) && pictures().every(i => i.complete) && themes?.dressed !== false;
  /** Back on the page of this screen, however that came about. */
  function settle() {
    clearInterval(waiting);
    open = busy = covering = failed = returning = false;
    host.classList.remove('cover');
    all.classList.remove('away', 'cover');
    sayLate();
    stopPreview();
    last = undefined;
    appear();
  }
  const ask = vibecastAsker(send);
  /** Plays what somebody was asked about, from its card. The pointer may have gone over other cards since, and the rows may have been loaded anew or be others. */
  function playNow(v, r) {
    if (!open || busy) return;
    const place = l => l.items.findIndex(o => o === v || (v.id && o?.id === v.id && o.url === v.url)), line = [r, ...rows].find(l => rows.includes(l) && place(l) >= 0);
    if (line && (zone !== 'rows' || row() !== line || line.index !== place(line))) { zone = 'rows'; at = rows.indexOf(line); line.index = place(line); paint(true); }
    play(true, line ? item() : v);
  }
  /**
   * @param sure Nobody needs to be asked any more whether it plays now.
   * @param which What to play, also when it has no card any more. Otherwise it is the chosen card.
   */
  function play(sure, which) {
    if (!which && zone === 'rows' && !busy && row()?.again) { row().again(); return; }
    const v = which || zone === 'rows' && item();
    if (!v || busy) return;
    if (v.enter) { enter(v.enter, v.arg); return; }
    if (!v.url) return;
    if (service.mustSignIn?.()) { keep(); location.href = service.signInUrl; return; } // It comes back to this screen.
    const r = row();
    if (sure !== true && ask({ url: new URL(v.url, location.href).href, title: v.title || '', image: v.wide || v.image }, menuSpot(), () => playNow(v, r))) return;
    clearTimeout(timer);
    if (!playing || wanted !== v) {
      stopPreview();
      poster.src = v.image || v.wide || ''; // The card shows it already.
      if (v.wide && v.wide !== v.image) large(v).then(src => { if (busy && opened === v && !returning) poster.src = src; }).catch(() => {});
      stageAt(zone !== 'rows' || item() !== v); // Without a card, the picture is there at full size.
    }
    opened = v;
    goal = { url: v.url, image: v.wide || v.image, tries: 0 };
    keep({ opening: { url: v.url, image: v.wide || v.image, when: Date.now() }, kept: service.closes && contents() });
    const trip = load = service.begins ? { ...v.start, way: true } : null; // Another one, or none, once this was given up.
    const from = leaving ? location.pathname : null;
    if (leaving) window.stop(); // The page of this screen may be on its way already. It would come first, and this film never.
    leaving = false;
    send('chosen', { url: new URL(v.url, location.href).href, title: v.title || '', image: v.wide || v.image, at: 0, seek: true }); // For a party, so that the others can open it at the same time.
    busy = true;
    stage.classList.add('on', 'ringed');
    stage.getBoundingClientRect(); // The zoom starts from the card, with its ring.
    stage.classList.add('moving');
    all.classList.add('away', 'still');
    stageAt(true, true);
    setTimeout(() => { if (busy) stageAt(true); }, 280); // In one step, just before its edges reach those of the screen.
    service.banner?.film()?.pause();
    // Building the next page keeps the browser busy for a moment, so let the zoom get going first.
    requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(() => { if (load === trip) service.go(v.url); }, service.sameDocument ? 0 : service.leadIn ?? 420)));
    untilItPlays(service.sameDocument ? 560 : 1e9, from);
    if (trip) setTimeout(() => { if (load === trip && starting() && !mode && !load.hidden) { showWatch('line'); load.unasked = true; } }, 280); // As the picture has nearly arrived.
  }
  /** Back while the film is only on its way: the picture returns to its card, and nothing is opened. */
  function giveUp() {
    const v = opened;
    clearInterval(waiting);
    leaveFilm();
    service.gaveUp?.();
    busy = false;
    load = opened = goal = null;
    sayLate();
    keep();
    last = v;
    all.classList.remove('away');
    stageAt(false);
    timer = setTimeout(() => { if (last === v && !busy && !leaving) { last = undefined; focused(); } }, 600);
  }
  /** What was pressed so far goes along to the page of the film. */
  function carry() {
    if (target !== null && ahead()) load.at = target;
    saved.opening = { ...saved.opening, load, mode, pick };
    try { sessionStorage.setItem(store, JSON.stringify(saved)); } catch { /* It starts as usual. */ }
  }
  addEventListener('pagehide', () => { if (saved.opening && starting()) carry(); });
  /** Another version of the film takes the place of one that does not play yet, with everything as it is. False once it plays. */
  function swap(url) {
    const l = ahead();
    if (!l || service.isHome(location.pathname)) return false;
    l.rests = false;
    l.moved = l.at !== undefined; // It has a place of its own in the account.
    saved.opening = { url, image: goal.image, when: Date.now(), direct: !!window.__vibecastDirect };
    carry();
    location.replace(url);
    return true;
  }
  /** The film moves: it goes where it is wanted, or stops. Everything pressed from here on is for the player. */
  addEventListener('playing', e => {
    if (!load || load.given || service.isHome(location.pathname)) return;
    if (load.rests) { e.target.pause(); return; } // Something of the website underneath.
    if (starting() && load.way) { e.target.pause(); return; } // The film before, which nobody waits for any more.
    if (e.target !== service.film()) return;
    const { at, moved, paused } = load;
    load.given = true;
    if (moved || paused) service.begins({ at, paused: !!paused });
  }, true);
  // Some services give up a film that is paused for long: the stream ends, and the page goes on to one of the website by itself. That page is not let in.
  // The film rests instead, with its picture and its place, and Play loads it again from there. Nothing of the service's stream is kept meanwhile.
  const ready = new Image();
  let seen = null, clicked = -1e9; // The film as it was last: { path, at, length, paused, since, ended }.
  function look() {
    const v = !starting() && !isOver() && service.isFilm(location.pathname) && !service.holding?.() && service.film();
    if (!v || v.readyState < 2) return;
    const paused = !!isPaused(), path = location.pathname, at = timeline.at(), length = timeline.length();
    if (paused && !seen?.paused) ready.src = service.about().image || ''; // Here already when it is needed.
    seen = { path, at, length, paused, ended: v.ended || at > length - 1, since: paused && seen?.paused && seen.path === path ? seen.since : Date.now() };
  }
  /** Lies under this screen until another page comes, so the website is not seen on the way out either. */
  function veil(image) {
    const e = el('div');
    e.id = 'vibecast-veil';
    e.style.cssText = 'position: fixed; inset: 0; z-index: 2147483647; background: #000 center / cover no-repeat';
    if (image) e.style.backgroundImage = `url(${JSON.stringify(image)})`;
    document.documentElement.append(e);
  }
  /** Lays the picture of the paused film over whatever its page shows now. False when no film was paused here. */
  function rest() {
    if (load?.rests) return true;
    if (!seen?.paused || seen.ended || seen.path !== location.pathname || isOver()) return false;
    const { title, by, image } = service.about();
    clearInterval(waiting);
    clearTimeout(timer);
    stopPreview();
    veil(image);
    goal = { url: location.pathname + location.search, image, tries: 0 };
    load = { title, by, at: seen.at, length: seen.length, paused: true, moved: true, rests: true };
    raise();
    open = false;
    busy = covering = true;
    for (const e of [host, all]) e.classList.add('cover');
    all.classList.remove('away');
    poster.src = image || '';
    stageAt(true);
    stage.classList.add('on');
    leaveFilm();
    if (glass.matches(':popover-open')) glass.hidePopover(); // It was open for the pause, and has to come in front of the picture again.
    showWatch('line');
    return true;
  }
  if (service.rests) {
    setInterval(look, 1000);
    for (const what of ['pause', 'seeked']) addEventListener(what, look, true);
    addEventListener('pointerdown', e => { if (e.isTrusted) clicked = performance.now(); }, true);
    window.navigation?.addEventListener('navigate', e => {
      const to = new URL(e.destination.url), from = location.pathname;
      if (!service.isFilm(from) || to.origin !== location.origin || to.pathname === from || service.isFilm(to.pathname) || leaving || returning || open || tiny || (busy && !load?.rests)) return;
      const mins = seen?.paused ? Math.round((Date.now() - seen.since) / 60000) : 0;
      if (!load?.rests) window.chrome?.webview?.postMessage({ vibecast: 'note', what: `the website leaves the video by itself, ${!seen ? 'before it played' : seen.ended ? 'at its end' : seen.paused ? `paused for ${mins} min` : 'while it played'}` });
      if (service.isHome(to.pathname) && !seen?.paused && !load?.rests || !e.cancelable || performance.now() - clicked < 1000) return;
      if (rest()) e.preventDefault();
      else if (seen?.ended && seen.path === from && service.toPage) {
        e.preventDefault();
        veil(service.about().image);
        service.toPage(tools).then(() => { if (!leaving) goHome(true); });
      }
    });
  }
  // The film that ran as the page was led on to another one. A site can change its address and let that one play on.
  let former = null;
  for (const what of ['emptied', 'loadstart']) addEventListener(what, e => { if (e.target === former?.v) former = null; }, true);
  const lingers = () => !!former && service.film() === former.v;
  function leads(path) { const v = service.film(); former = v && path !== location.pathname ? { v, url: lingers() ? former.url : location.href } : null; }
  /**
   * The party goes on to another film: its picture comes at once, and the service opens it as from its own rows. One that is still on its way is given up.
   * False when that is not possible now, and the film has to be opened with a page of its own.
   */
  function goOn({ url, image, title, start }) {
    const there = new URL(url), path = there.pathname + there.search, from = location.pathname;
    if (tiny && tiny.is !== 'out') { if (!service.sameDocument || there.origin !== location.origin) return false; leads(there.pathname); service.go(path); return true; } // It stays in the corner.
    if (returning || failed || !service.go || there.origin !== location.origin || service.mustSignIn?.() || service.blocked?.()) return false;
    clearInterval(waiting);
    clearTimeout(timer);
    const button = mode === 'bar' ? pick : -1;
    leaveFilm();
    load = null;
    sayLate();
    stopPreview();
    service.film()?.pause();
    opened = null;
    goal = { url: path, image, tries: 0 };
    if (screen && open) saved = { trail, now: place() };
    Object.assign(saved, { opening: { url: path, image, when: Date.now(), direct: !!window.__vibecastDirect } });
    try { sessionStorage.setItem(store, JSON.stringify(saved)); } catch { /* It opens without its picture. */ }
    raise();
    open = false;
    busy = covering = true;
    host.classList.add('cover');
    all.classList.remove('away');
    all.classList.add('cover');
    poster.src = image || '';
    stageAt(true);
    const mine = goal;
    Promise.race([poster.decode().catch(() => {}), new Promise(r => setTimeout(r, 1000))]).then(() => { if (busy && goal === mine) stage.classList.add('on'); }); // Until then the last picture of the film stays, not black.
    load = service.begins ? { title, ...start, way: true } : null;
    leads(there.pathname);
    service.go(path);
    untilItPlays(0, from === there.pathname ? null : from);
    if (load) {
      showWatch(button < 0 ? 'line' : 'bar');
      if (button >= 0) { pick = Math.min(button, buttons.length - 1); paintWatch(); } // The same button can be pressed again.
      load.unasked = true;
    }
    return true;
  }
  // In somebody else's party only the host goes on to another film. VibeCast says so again and again while that is so, and the film's next page
  // has to know it before it is told.
  const guestKey = 'vibecast-guest';
  function beGuest(on) { try { if (on) sessionStorage.setItem(guestKey, Date.now() + 5000); else sessionStorage.removeItem(guestKey); } catch { /* Then it is only not said. */ } }
  const isGuest = () => { try { return Number(sessionStorage.getItem(guestKey)) > Date.now(); } catch { return false; } };
  /** From a film straight on to another one, such as the next episode. Where the first was started stays the way back. */
  function goTo(v, sure) {
    const url = new URL(v.url, location.href).href, image = v.wide || v.image;
    if (sure !== true && isGuest()) {
      // Only the host changes what is on, but anyone may put it into the queue.
      if (!ask({ url, title: v.title || '', image }, { x: innerWidth * .4, y: innerHeight * .5 }, () => goTo(v, true))) say('Only the host can change the episode');
      return;
    }
    send('chosen', { url, title: v.title || '', image, at: 0, seek: true }); // For a party, as in play().
    if (!goOn({ url, image, title: v.title, start: v.start })) location.assign(url);
  }
  /** The zoomed picture stays until the real player moves, or it is clear that the page wants something else first. */
  /** @param before The page of another film, which is still there for a moment. */
  function untilItPlays(least, before = null) {
    began = performance.now();
    let was;
    failed = false;
    clearInterval(waiting);
    waiting = setInterval(() => {
      const there = !service.isHome(location.pathname) && location.pathname !== before, film = there && !lingers() && service.film(), past = performance.now() - began;
      const rests = !!load?.given && !!film?.paused && !!isPaused(); // It was paused before it played.
      if (film?.paused && !rests && film.readyState > 2 && past > 1500) film.play().catch(() => {});
      const runs = film && film.readyState > 2 && !(load && service.holding?.()) && (rests ? !film.seeking : !film.paused && was !== undefined && film.currentTime > was);
      was = film ? film.currentTime : undefined;
      if (!busy || (runs && past > least)) hide(busy);
      else if (there && past > 1200 && (service.blocked?.() || service.covers && vibecastAsksPerson())) { hide(); if (service.stays) window.__vibecast?.lay(); }
      else if (service.covers && there && goal && !lingers()) {
        // A slow start is no reason to show the website. Only when a second try fails too does it come into sight, for it may ask something that is not known here.
        if (past > 45000) { if (goal.tries) hide(); else fail('Couldn\'t start playback'); }
        else if (past > 3000) sayLate(mode ? '' : 'Loading…');
      }
      else if (!service.stays && !(lingers() && goal)) { if (past > 12000) { if (there) hide(); else settle(); } }
      else if (past > 12000 || (!there && past > 4000)) { if (goal.tries) fail('Couldn\'t start playback'); else again(); }
      else if (past > 3000) sayLate(mode ? '' : 'Loading…'); // The bar says so itself.
    }, 50);
  }

  let rising = null; // Ends the dissolve of the picture over the film.
  /** @param parts The film runs already, so its picture dissolves over it. A preview of the same film just makes way. */
  function hide(parts = false) {
    rising?.();
    const up = parts === true && host.matches(':popover-open') && !stage.classList.contains('film') && poster.naturalWidth > 0;
    clearInterval(waiting);
    if (starting() && mode) until = Math.max(until, performance.now() + 2500); // The bar stays for a moment, over the film.
    open = busy = covering = failed = returning = leaving = false;
    pressed();
    sayLate();
    last = undefined;
    if (!up && host.matches(':popover-open')) host.hidePopover();
    stopPreview();
    document.documentElement.removeAttribute('vibecast-over');
    host.classList.remove('cover');
    all.classList.remove('away', 'cover');
    bannerCheck();
    if (up) rising = vibecastPart(host, all, stage, () => { rising = null; if (host.matches(':popover-open')) host.hidePopover(); });
  }
  // Full screen puts the player over everything. While its film starts this screen stays above it, and also while its picture dissolves.
  const above = () => { if ((leaving || busy && !returning && !service.isHome(location.pathname) && service.film() || rising) && host.matches(':popover-open')) { host.hidePopover(); host.showPopover(); if (glass.matches(':popover-open')) { glass.hidePopover(); glass.showPopover(); } } };
  for (const what of ['fullscreenchange', 'resize']) addEventListener(what, above);
  function raise() {
    rising?.();
    if (!host.isConnected) document.documentElement.append(host);
    if (!host.matches(':popover-open')) host.showPopover();
  }

  /** The picture of the film shrinks from the whole screen into its card. */
  function shrinkTo(v) {
    last = v;
    poster.src = v.wide || v.image || '';
    stage.classList.remove('moving', 'film', 'drift');
    stageAt(true);
    stage.classList.add('on');
    all.classList.add('away');
    stage.getBoundingClientRect();
    stage.classList.add('moving');
    all.classList.remove('away');
    stageAt(false);
    timer = setTimeout(() => { if (last === v && !busy && !leaving) { last = undefined; focused(); } }, 600);
  }
  /**
   * The film itself shrinks from the whole screen into the chosen card, over this screen and still running while its sound dies away. There it makes way
   * for the picture of the card. It is moved as it is, never copied, for a protected one would come out black. False when it can't be moved.
   */
  function land(film, v) {
    const r = zone === 'rows' && row();
    if (!r || r.banner || item() !== v || !(film?.readyState > 1) || !film.isConnected || film.getRootNode() !== document || !film.showPopover || document.fullscreenElement === film) return false;
    const at = film.getBoundingClientRect();
    if (at.width * at.height < innerWidth * innerHeight * .5) return false;
    // Only the film, without the empty sides that it can have on this screen.
    const shape = film.videoWidth / film.videoHeight || 16 / 9, w = Math.min(at.width, at.height * shape), h = w / shape, x = at.x + (at.width - w) / 2, y = at.y + (at.height - h) / 2;
    const c = cardAt(r), s = Math.max(c.w / w, c.h / h), cx = (w - c.w / s) / 2, cy = (h - c.h / s) / 2, round = /poster|manga/.test(themes?.theme) ? 0 : 16 / s;
    const before = film.getAttribute('style'), was = film.getAttribute('popover');
    const put = styles => { for (const k in styles) film.style.setProperty(k, styles[k], 'important'); };
    let loud, timers = [];
    const end = quick => {
      if (!landing) return;
      landing = null;
      timers.forEach(clearTimeout);
      const gone = () => {
        film.pause();
        loud();
        if (film.matches(':popover-open')) film.hidePopover();
        if (was === null) film.removeAttribute('popover'); else film.setAttribute('popover', was);
        if (before === null) film.removeAttribute('style'); else film.setAttribute('style', before);
      };
      if (quick !== true) { gone(); return; }
      put({ transition: 'opacity .1s', opacity: '0' });
      setTimeout(gone, 110);
    };
    film.setAttribute('popover', 'manual');
    put({ position: 'fixed', inset: 'auto', left: x + 'px', top: y + 'px', width: w + 'px', height: h + 'px', 'max-width': 'none', 'max-height': 'none', 'min-width': '0', 'min-height': '0', margin: '0', padding: '0', border: '0',
      background: '#000', 'object-fit': 'contain', 'transform-origin': '0 0', transform: 'none', 'clip-path': 'inset(0px 0px round 0px)', opacity: '1', visibility: 'visible', 'pointer-events': 'none', transition: 'none' });
    try { film.showPopover(); }
    catch { loud = () => {}; landing = end; end(); return false; }
    loud = vibecastFadeOut(film, 500);
    landing = end;
    film.getBoundingClientRect();
    const moves = '.55s cubic-bezier(.3, .7, .1, 1)';
    put({ transition: `transform ${moves}, clip-path ${moves}, opacity .35s ease-in-out .55s`, opacity: '0',
      transform: `translate(${vibecastBeside() + c.x - s * cx - x}px, ${c.y - s * cy - y}px) scale(${s})`, 'clip-path': `inset(${cy}px ${cx}px round ${round}px)` });
    timers = [setTimeout(() => film.pause(), 560), setTimeout(end, 920)];
    return true;
  }
  /** The screen as it is while a film shrinks into that card. Nothing else is laid over the card, which shows its own picture. */
  function awaits(v) {
    last = v;
    all.classList.remove('away');
    timer = setTimeout(() => { if (last === v && !busy && !leaving) { last = undefined; focused(); } }, 1000);
  }
  /**
   * Closes a film that has a page of its own. Its picture comes over it and shrinks into its card, on this screen as it was, still on the page of the film.
   * The page it was started from loads after that, unseen, and begins with the same picture. False when it is not known what the screen looked like.
   */
  function closeFilm() {
    const { kept, now } = saved, r = service.closes && !window.__vibecastDirect && now && kept?.rows.find(r => r.key === now.key);
    if (!r?.items?.length) return false;
    clearInterval(waiting);
    leaveFilm();
    const film = load?.rests ? null : service.film(); // At rest there is only the website's page below, perhaps with a film of its own.
    load = null;
    raise();
    leaving = open = busy = covering = true;
    all.classList.add('still', 'same');
    for (const e of [host, all]) e.classList.add('cover');
    trail = saved.trail || [];
    show(now.screen, now.arg, { ...now, kept });
    const v = item();
    clearTimeout(timer);
    last = v;
    stageAt(true);
    poster.src = v.wide || v.image || '';
    stage.getBoundingClientRect();
    all.classList.remove('same');
    if (land(film, v)) {
      stage.classList.remove('on', 'film', 'moving');
      for (const e of [host, all]) e.classList.remove('cover');
      document.documentElement.setAttribute('vibecast-over', '');
      busy = covering = false;
      awaits(v);
      setTimeout(leavePage, 960);
      return true;
    }
    // It can't be moved. Then the picture comes in over the film, which runs until it can't be seen any more.
    const comes = new Promise(r => setTimeout(r, 220));
    Promise.race([poster.decode().catch(() => {}), new Promise(r => setTimeout(r, 400))]).then(() => { stage.classList.add('on'); return new Promise(r => setTimeout(r, 200)); }).then(() => comes).then(() => {
      for (const f of document.querySelectorAll('video')) f.pause();
      for (const e of [host, all]) e.classList.remove('cover');
      document.documentElement.setAttribute('vibecast-over', '');
      busy = covering = false;
      shrinkTo(v);
      setTimeout(leavePage, 640);
    });
    return true;
  }
  function leavePage() {
    if (!leaving) return; // Another film was opened meanwhile.
    const before = window.navigation?.entries().slice(0, navigation.currentEntry.index).findLast(e => e.url && !service.isFilm(new URL(e.url).pathname));
    if (before && service.isHome(new URL(before.url).pathname)) vibecastWayBack(service.isFilm, '/', () => leaving); else location.assign('/');
  }
  /** The film was started from this screen, in the same page. It shrinks into its card, and the page goes back unseen after that. */
  function comeBack() {
    const v = opened;
    if (!v || !screen || busy || isOver() || !service.isFilm(location.pathname)) return false;
    const film = service.film();
    if (!(film?.readyState > 1)) return false;
    leaveFilm();
    raise();
    all.classList.remove('away', 'cover');
    host.classList.remove('cover');
    if (!land(film, v)) { host.hidePopover(); return false; }
    leaving = open = true;
    opened = null;
    document.documentElement.setAttribute('vibecast-over', '');
    awaits(v);
    setTimeout(() => { if (leaving) vibecastWayBack(service.isFilm, '/'); }, 960);
    return true;
  }
  // With the choice as it is by then, because the buttons already work.
  addEventListener('pagehide', () => { if (leaving) keep({ kept: contents(), landed: Date.now() }); });

  /** On the page of a film that was just opened: goes on showing its picture while the player starts. */
  function cover() {
    const o = saved.opening && Date.now() - saved.opening.when < 8000 ? saved.opening : null;
    // One that VibeCast's own home page opened comes without "opening". Its website is not shown either.
    if (service.isHome(location.pathname) || !(o || ((service.stays || service.covers) && service.isFilm(location.pathname)))) return;
    saved.opening = null;
    goal = { url: location.pathname + location.search, image: o?.image, tries: o?.tries || 0 };
    if (o?.direct) window.__vibecastDirect = true;
    raise();
    busy = covering = true;
    host.classList.add('cover');
    all.classList.add('cover');
    poster.src = o?.image || '';
    stage.classList.add('on');
    stageAt(true);
    load = service.begins ? { ...o?.load, way: false } : null;
    untilItPlays(0);
    if (!load) return;
    if (load.hidden) return; // It was put away on the way here.
    if (o?.mode) bar.style.transition = 'none'; // It was there already, on the page before.
    const unasked = !o?.mode || load.unasked;
    showWatch(o?.mode === 'bar' ? 'bar' : 'line');
    load.unasked = unasked;
    if (mode === 'bar') { pick = clamp(o.pick, -1, buttons.length - 1); paintWatch(); }
    requestAnimationFrame(() => requestAnimationFrame(() => { bar.style.transition = ''; }));
  }
  /** What the page of the film has found out about it. What somebody has chosen meanwhile stays. */
  function learned({ at, ...facts }) {
    if (!load || load.way) return;
    const other = facts.film !== undefined && facts.film !== load.film;
    Object.assign(load, facts);
    if (mode && other) { const on = buttons[pick]?.id; build(); pick = on ? Math.max(0, buttons.findIndex(b => b.id === on)) : -1; paintWatch(); } // A film has other buttons than an episode.
    if (!load.moved && !load.given && at !== undefined) load.at = at;
    if (mode) tell();
  }

  /** The page has followed this screen back. Everything stays as it is, for somebody may have gone on here already. */
  function landed() {
    leaving = false;
    for (const v of document.querySelectorAll('video')) if (v !== service.banner?.film()) v.pause();
    if (!landing) { last = undefined; focused(); }
    renewSoon();
  }
  function renewSoon() {
    if (service.renews) setTimeout(list => {
      if (!open || busy || rows !== list) return;
      for (const r of rows) if (r.state === 'ready' && !r.banner) r.kept = true;
      for (let i = top; i < top + 4; i++) need(rows[i]);
    }, 1500, rows);
  }

  function appear() {
    if (open || site || vibecastAsksPerson() || !service.isHome(location.pathname)) return;
    leaveFilm();
    raise();
    document.activeElement?.blur?.();
    document.documentElement.setAttribute('vibecast-over', '');
    open = true;
    for (const v of document.querySelectorAll('video')) if (v !== service.banner?.film()) v.pause();
    if (stale && screen) rethemed();
    if (!screen) {
      trail = saved.trail || [];
      const now = saved.now?.screen ? saved.now : { screen: 'home' }, kept = Date.now() - saved.landed < 15000 && saved.kept;
      if (kept) all.classList.add('same');
      show(now.screen, now.arg, kept ? { ...now, kept } : now);
      if (kept) {
        if (!told) { told = true; send('layout'); }
        const v = zone === 'rows' && item();
        if (v) { clearTimeout(timer); last = v; preview(v); }
        setTimeout(() => all.classList.remove('same'), 500);
      }
    } else {
      if (opened && item() === opened) shrinkTo(opened); else paint();
      // What was just watched shows on its card, once the service has noted it.
      renewSoon();
    }
    opened = null;
  }
  // What the page below starts by itself stays quiet while this screen covers it.
  addEventListener('playing', e => { if (open && !busy && e.target.tagName === 'VIDEO') { if (e.target === service.banner?.film()) bannerCheck(); else e.target.pause(); } }, true);

  // ---- Small, while a party watches it ----

  // Where the small picture of the party belongs, in parts of the window, as VibeCast says it again and again while the film may go there.
  let corner = null, tiny = null;
  const smallMs = 450, glides = `${smallMs}ms cubic-bezier(.3, .7, .1, 1)`, lone = new CSSStyleSheet();
  lone.replaceSync(`html[vibecast-small], html[vibecast-small] body { background: #0b0d10 !important } html[vibecast-small] body * { visibility: hidden !important }
    html[vibecast-small] ::backdrop { background: #0b0d10 !important }
    html[vibecast-small] video[vibecast-small] { visibility: visible !important; transform-origin: 0 0 !important; will-change: transform; transition: transform ${glides} !important; transform: var(--vibecast-small) !important }`);
  /** Moves the film into the corner, from wherever its player has it. */
  function toPlace() {
    vibecastBorder.toCorner(corner, tiny.r, glides, smallMs);
    const { r, shift } = tiny, w = innerWidth, h = innerHeight, cw = corner.w * w, ch = corner.h * h, s = Math.min(cw / r.width, ch / r.height);
    document.documentElement.style.setProperty('--vibecast-small', `translate(${corner.x * w + (cw - r.width * s) / 2 - r.x + shift.x}px, ${corner.y * h + (ch - r.height * s) / 2 - r.y + shift.y}px) scale(${s * shift.s})`);
  }
  /** The film goes into the corner and plays on there, with nothing around it. VibeCast then shows only that part of the page. False when it can't. */
  function toCorner() {
    const v = service.film();
    if (tiny) return true;
    if (busy || isOver() || !corner || Date.now() - corner.when > 4000 || !(v?.readyState > 1 || (v?.readyState > 0 && v.currentTime > 0)) || v.getRootNode() !== document || service.isHome(location.pathname)) return false;
    leaveFilm();
    rising?.();
    document.documentElement.removeAttribute('vibecast-side');
    if (!document.adoptedStyleSheets.includes(lone)) document.adoptedStyleSheets.push(lone);
    const m = new DOMMatrix(getComputedStyle(v).transform), r = v.getBoundingClientRect();
    if (r.width * r.height < innerWidth * innerHeight * .5) return false;
    tiny = { v, r: { x: r.x, y: r.y, width: r.width, height: r.height }, shift: { x: m.e, y: m.f, s: m.a || 1 }, is: 'in' };
    v.setAttribute('vibecast-small', '');
    document.documentElement.style.setProperty('--vibecast-small', getComputedStyle(v).transform);
    document.documentElement.setAttribute('vibecast-small', '');
    v.getBoundingClientRect();
    toPlace();
    const mine = tiny;
    setTimeout(() => {
      if (tiny !== mine || mine.is !== 'in') return;
      mine.is = 'on';
      try { if (saved.now?.screen) localStorage.setItem(store + '-left', JSON.stringify({ when: Date.now(), who: window.__vibecastWatcher?.id, saved: { ...saved, opening: null } })); } catch { /* The next one starts at home. */ }
      send('small', { alone: true });
    }, smallMs + 20);
    return true;
  }
  function unSmall() {
    tiny.v.removeAttribute('vibecast-small');
    tiny = null;
    vibecastBorder.drop();
    document.documentElement.removeAttribute('vibecast-small');
  }
  /** Back from the corner to the whole window. */
  function grow() {
    if (!tiny) return false;
    tiny.is = 'out';
    const { shift } = tiny, mine = tiny;
    vibecastBorder.toWhole(glides, smallMs);
    document.documentElement.style.setProperty('--vibecast-small', `translate(${shift.x}px, ${shift.y}px) scale(${shift.s})`);
    setTimeout(() => { if (tiny === mine) unSmall(); }, smallMs + 20);
    return true;
  }
  function dropSmall() { if (tiny) { tiny.v.pause(); unSmall(); send('small', { gone: true }); } }

  // ---- Buttons and mouse while browsing ----

  /** Another theme was chosen, here or while this screen was away. The page stays where it was. */
  function rethemed() {
    if (!themes || !isThemed(screen) || themes.theme === themes.wanted(service.browse === screen)) return;
    if (!open || busy) { stale = true; return; }
    stale = false;
    const kept = contents();
    stopPreview();
    last = undefined;
    show(screen, arg, { ...place(), kept });
  }
  /** Goes one step back within this screen. False when there is nowhere left. */
  function back() {
    if ((service.stays && (covering || (busy && performance.now() - began > 1500))) || (service.covers && covering)) {
      if (window.__vibecastDirect) return false; // To VibeCast's home page.
      if (!returning) goHome();
      return true;
    }
    if (tiny) return true;
    if (covering) { hide(); return false; }
    if (busy) return true;
    if (zone === 'rail' && account.inside) { account.inside = false; railAt = 0; }
    else if (zone === 'rows' && !arrived && row()?.index > 0) row().index = 0;
    else if (zone === 'rows' && !arrived && at > 0) at = 0;
    else if (trail.at(-1)?.out) { trail = []; show('home'); return false; } // The film was started on VibeCast's home page.
    else if (trail.length) { const t = trail.pop(); show(t.screen, t.arg, t); return true; }
    else if (screen !== 'home') { show('home'); return true; }
    else return false;
    paint();
    return true;
  }
  function toRail() { zone = 'rail'; const list = shown(), find = id => list.findIndex(m => m.id === id); railAt = find(trail[0]?.screen || screen); if (railAt < 0) railAt = find('home'); }

  /** With the episodes below each other, Up and Down go through them and on into the season before or after. Left and Right change the season. */
  function alongList(k, r) {
    const end = r.items.length - 1, by = k === 'ArrowUp' ? -1 : k === 'ArrowDown' ? 1 : 0;
    if (by && r.index + by >= 0 && r.index + by <= end) r.index += by;
    else if (k === 'ArrowLeft' && at === 0) toRail();
    else {
      const to = clamp(at + (by || (k === 'ArrowLeft' ? -1 : 1)), 0, rows.length - 1);
      if (to === at) return;
      at = to;
      if (by) row().index = by > 0 ? 0 : Math.max(0, row().items.length - 1);
    }
  }

  /** @param held The button is still down since the last time. */
  function key(k, held = false) {
    if (tiny) return;
    if (failed && k === 'Enter') { again(); return; }
    if (busy) return;
    all.classList.add('still');
    if (guide) guide.left = true;
    if (k !== 'Enter') arrived = false;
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
      if (S.list && r && k.startsWith('Arrow')) { alongList(k, r); paint(); return; }
      if (k === 'ArrowRight' && r) { if (nextSeason(r)) { if (!held) toNextSeason(); } else r.index = clamp(r.index + 1, 0, Math.max(0, r.items.length - 1)); }
      if (k === 'ArrowLeft') { if (r?.index > 0) r.index--; else toRail(); }
      if (down) at = clamp(at + 1, 0, Math.max(0, rows.length - 1));
      if (up) { if (at > 0) at--; else if (screen === 'search') zone = 'input'; }
    }
    paint();
  }

  const arrows = /^(Arrow(Up|Down|Left|Right)|Page(Up|Down)|Enter)$/, goBack = /^(Backspace|BrowserBack|GoBack)$/;
  const isOver = () => open || covering || !!tiny;
  // This script is added before the one for other pages, so it sees each button first.
  addEventListener('keydown', e => {
    if (starting()) {
      if (goBack.test(e.key)) return; // It comes back as what the app asks, below.
      if (watchKey(e)) e.preventDefault();
      e.stopImmediatePropagation();
      return;
    }
    if (!isOver()) { if (watchKey(e)) { e.preventDefault(); e.stopImmediatePropagation(); } return; }
    e.stopImmediatePropagation();
    const typing = root.activeElement === input;
    if (typing && ((e.key === 'Backspace' && input.value) || (e.key === 'ArrowLeft' && input.selectionStart > 0) || (e.key === 'ArrowRight' && input.selectionEnd < input.value.length))) return;
    if (goBack.test(e.key)) { e.preventDefault(); if (!e.repeat && !back()) send('start'); }
    else if (arrows.test(e.key)) { e.preventDefault(); if (e.key !== 'Enter' && holding.on) { holding.stop(); key('Enter'); } else if (e.key !== 'Enter' || (!e.repeat && !(zone === 'rows' && !busy && holding.start()))) key(e.key, e.repeat); }
    else if (!typing && e.key.length === 1 && e.key !== ' ' && !e.ctrlKey && !e.altKey && !e.metaKey && !busy) {
      // Typing anywhere starts a search. The letter itself lands in the field, which has the focus by then.
      input.value = '';
      trail = [];
      show('search');
    }
  }, true);
  for (const what of ['keyup', 'keypress']) addEventListener(what, e => { if (!isOver()) return; e.stopImmediatePropagation(); if (what === 'keyup' && e.key === 'Enter' && holding.on) { holding.stop(); key('Enter'); } }, true);

  addEventListener('resize', () => { if (open && zone === 'rail') paint(mouse); }); // The lines are around the middle of the screen.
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
    if (busy) return;
    pointing.turned(e);
    const { by, across } = wheel(e);
    if (!by) return;
    all.classList.remove('still');
    arrived = false;
    zone = 'rows';
    if (S.list && row()) {
      for (let i = Math.abs(by); i > 0; i--) if (!across || by > 0 || at > 0) alongList('Arrow' + (across ? by < 0 ? 'Left' : 'Right' : by < 0 ? 'Up' : 'Down'), row());
    } else if (across) { const r = row(); if (r) r.index = clamp(r.index + by, 0, Math.max(0, r.items.length - 1)); }
    else at = clamp(at + by, 0, Math.max(0, rows.length - 1));
    paint();
  }, { passive: false });

  // ---- Over a playing film: a timeline, a row of round buttons, and a panel beside it ----
  // The same layout, keys and buttons as YouTube's in watch.js: Up shows the timeline, Down the buttons, Left and Right move through the film.

  const watchSheet = new CSSStyleSheet();
  watchSheet.replaceSync(base + `
    :host { background: transparent; pointer-events: none }
    .bar { position: absolute; left: 0; right: 0; bottom: 0; padding: 170px 64px 56px; background: linear-gradient(0deg, #000000f2, #000d 45%, #0008 68%, #0002 86%, transparent); opacity: 0; visibility: var(--vibecast-bar-seen, inherit); transform: translateY(24px); transition: opacity .2s, visibility .2s, transform .25s var(--ease) }
    .bar.in { opacity: var(--vibecast-bar, 1); transform: none } /* Not while the emojis are up. */
    .bar.in .button { pointer-events: auto }
    .name { font-size: 30px; font-weight: 600; line-height: 1.25; white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
    .by { font-size: 20px; color: #c3c8d0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
    .name, .by { transition: opacity .15s }
    .bar:has(.spot.in) :is(.name, .by) { opacity: 0 }
    .timeline { position: relative; height: 44px; margin-top: 8px }
    .bar.in.own .timeline { pointer-events: auto; cursor: pointer }
    .timeline.none { visibility: hidden }
    .rest, .done { position: absolute; top: 19px; height: 6px; border-radius: 3px }
    .rest { left: 0; right: 0; background: #ffffff38 }
    .done { left: 0; width: 100%; transform-origin: 0 0; transform: scaleX(0); background: ${service.accent || gold} }
    :is(.done, .knob, .spot) { will-change: transform }
    .knob { position: absolute; left: 0; top: 12px; width: 20px; height: 20px; margin-left: -10px; border-radius: 50%; background: #fff; transition: box-shadow .15s }
    .bar.line-on .knob { box-shadow: 0 0 0 5px ${gold} }
    .spot { position: absolute; left: 0; bottom: 48px; width: 320px; margin-left: -160px; text-align: center; font-size: 22px; font-weight: 600; font-variant-numeric: tabular-nums; opacity: 0; transition: opacity .15s; text-shadow: 0 1px 6px #000 }
    .spot.in { opacity: 1 }
    .still { width: 320px; aspect-ratio: 16 / 9; margin-bottom: 8px; border-radius: 12px; overflow: hidden; background: #111; box-shadow: 0 0 0 3px #fff, 0 10px 40px #000c }
    .still img { display: block; width: 100%; height: 100% }
    .spot:not(.pictured) .still { display: none }
    .under { display: flex; align-items: center; gap: 18px; height: 76px; margin-top: 8px }
    .time { margin-left: auto; font-size: 21px; font-variant-numeric: tabular-nums; white-space: nowrap }
    .time small { margin-right: 16px; font-size: 20px; color: #c3c8d0 }
    .time.waits::before { content: ""; display: inline-block; width: 18px; height: 18px; margin: 0 14px -2px 0; box-sizing: border-box; border: 3px solid #ffffff40; border-top-color: #fff; border-radius: 50%; animation: turn .9s linear infinite }
    @keyframes turn { to { transform: rotate(360deg) } }
    .button.waits:not(.on) { opacity: .4 }
    .button.waits.on { background: #aab1bc }
    .time.live::before { content: ""; display: inline-block; width: 12px; height: 12px; border-radius: 50%; margin-right: 10px; background: #f03 }
    /* Round icon buttons. The chosen one grows, turns white and says its name beneath it. */
    .button { position: relative; flex: none; display: flex; align-items: center; justify-content: center; width: 60px; height: 60px; border-radius: 50%; background: #ffffff1f; cursor: pointer;
      transition: transform .2s cubic-bezier(.3, 1.5, .5, 1), background .15s, color .15s }
    .button.main { width: 72px; height: 72px }
    .button.main svg { width: 32px; height: 32px }
    .button.solid svg { fill: currentColor; stroke: none }
    .button.level { width: auto; padding: 0 20px 0 17px; border-radius: 30px; gap: 9px; font-size: 19px; font-weight: 600 }
    .button.level .value { min-width: 48px; text-align: center; white-space: nowrap; font-variant-numeric: tabular-nums }
    .tip { position: absolute; left: 50%; top: calc(100% + 8px); transform: translateX(-50%) scale(.87); transform-origin: 50% 0; font-size: 18px; font-weight: 600; white-space: nowrap; color: #f3f4f6; opacity: 0; transition: opacity .15s; pointer-events: none; text-shadow: 0 1px 6px #000 }
    .button.on .tip { opacity: 1 }
    .button.on { background: #f3f4f6; color: #111; transform: scale(1.15); box-shadow: 0 6px 24px #000a }
    .panel { position: absolute; top: 0; right: 0; bottom: 0; width: ${side}px; background: #14171c; transform: translateX(100%); transition: transform .35s var(--ease); display: flex; flex-direction: column; pointer-events: auto }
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
    .fact { padding: 9px 16px; overflow-wrap: anywhere; font-size: 20px; line-height: 1.35 }
    .fact small { display: block; font-size: 16px; color: #aab1bc }
    .line { padding: 5px 12px; font-size: 19px; line-height: 1.4; overflow-wrap: anywhere }
    .line img { height: 28px; vertical-align: middle }
    .line b { font-weight: 700 }
    .toast { position: absolute; left: 50%; top: 48px; transform: translate(-50%, -16px); padding: 14px 26px; border-radius: 30px; background: #14171cf0; font-size: 22px; font-weight: 600; opacity: 0; transition: opacity .2s, transform .25s var(--ease) }
    .toast.in { opacity: 1; transform: translate(-50%, 0) }
    /* What the service offers at this place, such as Skip intro: at the right above the bar, or alone in the corner. White while OK presses it. */
    .offer { position: absolute; right: calc(64px + var(--beside, 0px)); bottom: 64px; display: flex; align-items: center; gap: 12px; height: 60px; padding: 0 28px 0 22px; border-radius: 30px; background: #14171ce6; font-size: 22px; font-weight: 600; cursor: pointer; opacity: 0; visibility: hidden;
      transition: opacity .2s, visibility .2s, bottom .3s var(--ease), background .15s, color .15s }
    .offer.in { opacity: var(--vibecast-bar, 1); visibility: var(--vibecast-bar-seen, visible); pointer-events: auto }
    .offer.on { background: #f3f4f6; color: #111; box-shadow: 0 6px 24px #000a }
    .offer svg { fill: currentColor; stroke: none }
    .bar.in ~ .offer { bottom: 310px }
    .bar.in ~ .offer.high { bottom: 450px } /* Not over the picture or the time above the knob. */
    ${vibecastWideWatch(side)}
  `);
  const glass = document.createElement('vibecast-watch');
  glass.setAttribute('popover', 'manual');
  const pane = glass.attachShadow({ mode: 'open' });
  pane.adoptedStyleSheets = [watchSheet];
  const name = el('div', 'name'), by = el('div', 'by'), done = el('div', 'done'), knob = el('div', 'knob'), still = el('div', 'still'), spotTime = el('div'), spot = el('div', 'spot', still, spotTime);
  const line = el('div', 'timeline', el('div', 'rest'), done, knob, spot), time = el('div', 'time'), underBar = el('div', 'under'), bar = el('div', 'bar', name, by, line, underBar);
  const panelName = el('div', 'name2'), list = el('div', 'list'), body = el('div', 'body', list), panel = el('div', 'panel', panelName, body), toast = el('div', 'toast');
  const offerName = el('span'), offerButton = el('div', 'offer', icon('M4 5.5l8 6.5l-8 6.5zM12.5 5.5l8 6.5l-8 6.5z'), offerName);
  pane.append(bar, offerButton, panel, toast);

  // The player's own controls, which this bar takes the place of. They are put out of sight at the end of this script, before the page has any,
  // so they stay when something here fails. "ours" is false while they are needed after all.
  let ours = !!service.ownBar, unable = 0;
  const unseen = new CSSStyleSheet();
  if (ours) unseen.replaceSync(`:is(${service.ownBar}) { opacity: 0 !important; pointer-events: none !important }`);
  bar.classList.toggle('own', ours);
  const front = vibecastFront(bar, '.button, .button.on .tip, .rest', () => ours);
  function takeOver(on) {
    if (ours === on) return;
    if (!on) { console.warn('VibeCast', `${service.name}'s own controls are needed`); leaveFilm(); }
    ours = on;
    unseen.disabled = !on;
    bar.classList.toggle('own', on);
  }
  /** A film that plays without this bar being able to control it, as after a change of the site, gets its own controls back. */
  function ableCheck() {
    if (!service.isFilm(location.pathname)) { unable = 0; takeOver(true); return; }
    if (isOver() || ![...document.querySelectorAll('video')].some(v => !v.paused && v.readyState > 2 && v.currentTime > 0)) return;
    if (service.film() && service.able()) { unable = 0; takeOver(true); } else if (++unable >= 5) takeOver(false);
  }

  // '' is only the film. "line" shows the bar while Left and Right move through the film, "bar" moves among its buttons, "panel" is beside the film.
  let mode = '', pick = 0, until = 0, ticker = 0, buttons = [], entries = [], chosen = 0, scroll = 0, leavePanel, toastTimer, lowering, shift = [0, 0], lineFrom = -1;
  // Where the film is, also for services whose players are not moved from here: the line then only shows the place.
  const timeline = reach || (service.film && {
    at: () => service.film()?.currentTime,
    length: () => { const v = service.film(); return v && !service.live?.() && Number.isFinite(v.duration) ? v.duration : NaN; },
  });
  const isPaused = () => ahead() ? !!load.paused : service.paused?.() ?? !!service.film()?.paused;
  /** The page asks for something else first, instead of playing. On this screen's own page there is nothing of that yet. */
  const barred = () => !(starting() && (open || load.way || load.rests)) && !!service.blocked?.();
  const filmOn = () => {
    if (starting()) return true;
    const v = !isOver() && !service.isHome(location.pathname) && service.film();
    if (!isOver() && service.holding?.()) return v || true; // Another version of the film takes its place, and the bar stays meanwhile.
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
    lowering = setTimeout(() => { if (!mode && !offered && !toast.classList.contains('in') && glass.matches(':popover-open')) glass.hidePopover(); }, 400);
  }
  function say(words) {
    toast.textContent = words;
    lift();
    toast.classList.add('in');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => { toast.classList.remove('in'); lower(); }, 2200);
  }
  const looksPaused = () => !!isPaused() && !window.__vibecast?.isBrief();
  /** @param sure It is the party that does it. */
  function togglePlay(sure) {
    if (sure !== true && window.__vibecast?.refuses()) return;
    if (sure !== true && window.__vibecast?.pauses()) { if (mode) tell(); return; }
    const l = ahead();
    if (l?.rests) { l.paused = false; swap(goal.url); return; }
    if (l) { l.paused = !l.paused; if (mode) tell(); return; }
    if (service.toggle) service.toggle(); else window.__vibecast?.toggle(undefined, true);
    setTimeout(() => { if (mode) tell(); }, 150);
  }

  // ---- What the service offers at this place of the film, such as Skip intro: OK alone does it, without the bar ----

  let offered = null, offerRests = 0;
  const offerNow = () => {
    if (!ours || !service.offer || starting() || service.holding?.() || mode === 'panel' || dragging || tiny || performance.now() < offerRests || barred() || !filmOn() || !canSeek()) return null;
    return service.offer(target ?? (seeker.at() || 0), seeker.length(), tools);
  };
  /** While the film is paused OK is for going on, and a button of the bar that is chosen comes first. */
  const offerChosen = () => !!offered && !(mode === 'bar' && pick >= 0) && (!isPaused() || !!service.film()?.ended);
  function paintOffer() {
    const o = offerNow(), was = offered;
    // The site's own buttons for the same make way only while it is known here where they belong.
    document.documentElement.toggleAttribute('vibecast-offers', ours && !!service.offersKnown?.());
    offered = o;
    if (o) {
      if (offerName.textContent !== o.label) offerName.textContent = o.label;
      if (!was || !glass.matches(':popover-open')) lift();
    }
    offerButton.classList.toggle('in', !!o);
    offerButton.classList.toggle('on', offerChosen());
    offerButton.classList.toggle('high', !!o && spot.classList.contains('in') && (target ?? 0) / seeker.length() > .7);
    if (!o && was) lower();
  }
  function takeOffer() {
    const o = offered;
    if (!o) return;
    if (o.to !== undefined) {
      if (window.__vibecast?.refuses()) return;
      if (mode) leaveFilm();
      seeker.to(o.to);
    } else o.run();
    offerRests = performance.now() + (o.to !== undefined ? 1500 : 4000); // Until the film is there.
    paintOffer();
  }
  offerButton.onclick = takeOffer;
  if (service.offer) {
    setInterval(paintOffer, 250);
    // What becomes full screen, or is laid over the page instead, lies in front of all that was there before.
    const again = () => { if (offered && glass.matches(':popover-open')) { glass.hidePopover(); lift(); } };
    document.addEventListener('fullscreenchange', again);
    document.addEventListener('toggle', e => { const v = service.film(); if (e.newState === 'open' && e.target !== glass && v && e.target.contains?.(v)) again(); }, true);
  }

  /** A button that can't do anything before the film is there. It looks so, and one that is pressed does its work as soon as it can. */
  const waits = id => starting() && (load.way || id === 'quality' || (id === 'restart' && !canSeek()) || !!service.waits?.(id));
  function press(b) {
    if (!b) return;
    if (!waits(b.id)) { b.run(); return; }
    load.press = b.id;
    say('Loading…');
  }
  function pressed() {
    if (!load?.press || waits(load.press)) return;
    if (!buttons.length) build();
    const b = buttons.find(b => b.id === load.press);
    load.press = null;
    b?.run();
  }

  /** The buttons, most used first and in the same order for every service: play, the service's own, start over, its page, description, details. */
  function build() {
    const late = b => b[0] === 'page' || b[0] === 'about', own = service.buttons(tools).filter(b => !service.ownBar || ours || late(b)), about = own.filter(late); // The others need the player.
    const all = [['resume', () => looksPaused() ? 'Play' : 'Pause', togglePlay, 'main solid'], ...own.filter(b => !late(b))];
    if (window.__vibecastVolume) all.push(['volume', 'Volume', () => openVolume(buttons.find(b => b.id === 'volume').e), 'level']);
    if (canSeek() || service.restart || starting()) all.push(['restart', 'Start over', startOver]);
    all.push(...about, ['quality', 'Details', () => details()]);
    buttons = all.map(([id, label, run, cls = '']) => {
      // A label can be a function, for a button that says what is on now, such as the language.
      const tip = el('div', 'tip', typeof label === 'function' ? label() : label), b = { id, label, run, tip, e: el('div', 'button ' + cls, icon(icons[id]), tip) };
      b.e.onclick = () => { pick = buttons.indexOf(b); showWatch('bar'); press(b); };
      if (id === 'volume') { tip.before(el('div', 'value')); b.e.onwheel = w => { w.preventDefault(); w.stopPropagation(); showWatch('bar'); send('volume', { way: w.deltaY < 0 ? 1 : -1 }); }; paintVolume(b); }
      b.e.onpointermove = m => { if (ours && (m.movementX || m.movementY)) { pick = buttons.indexOf(b); showWatch('bar', 4000); } };
      return b;
    });
    underBar.replaceChildren(...buttons.map(b => b.e), time);
  }
  /** VibeCast's own volume, which it tells itself. Turning it is VibeCast's work too, in a menu of its own. */
  function paintVolume(b) {
    const v = window.__vibecastVolume || '';
    b.e.querySelector('.value').textContent = v;
    b.e.querySelector('path').setAttribute('d', icons[v === 'Muted' ? 'silent' : 'volume']);
  }
  const openVolume = e => { const r = e.getBoundingClientRect(); send('volume', { x: r.left / innerWidth, y: r.top / innerHeight }); };
  addEventListener('vibecastvolume', () => {
    const b = buttons.find(b => b.id === 'volume');
    if (b && window.__vibecastVolume) { paintVolume(b); if (mode === 'bar') showWatch('bar'); }
    else if (mode && !!b !== !!window.__vibecastVolume) { const on = buttons[pick]?.id; build(); pick = on ? Math.max(0, buttons.findIndex(b => b.id === on)) : -1; paintWatch(); }
  });
  /** What is on now: the title, the labels that change, and the place in the film. */
  function tell() {
    const a = starting() && (load.title || load.way) ? load : service.about();
    if (name.textContent !== (a.title || '')) name.textContent = a.title || ''; // Some of it arrives later.
    if (by.textContent !== (a.by || '')) by.textContent = a.by || '';
    for (const b of buttons) if (typeof b.label === 'function') { const w = b.label(); if (b.tip.textContent !== w) b.tip.textContent = w; }
    for (const b of buttons) b.e.classList.toggle('waits', waits(b.id));
    const p = buttons.find(b => b.id === 'resume')?.e.firstChild.firstChild, d = icons[looksPaused() ? 'resume' : 'pause'];
    if (p && p.getAttribute('d') !== d) p.setAttribute('d', d);
    paintTime();
  }
  function showWatch(what, ms = 8000) {
    if (what !== 'panel' && mode === 'panel') { leavePanel?.(); leavePanel = null; entries = []; }
    if (!mode) { build(); pick = clamp(pick, -1, buttons.length - 1); lift(); }
    until = performance.now() + ms;
    if (starting()) load.hidden = false;
    mode = what;
    ticker ||= setInterval(tick, 250);
    paintWatch();
  }
  function tick() {
    if (!filmOn() || barred()) { leaveFilm(); return; }
    if (starting()) { until = Math.max(until, performance.now() + 2500); pressed(); }
    if (mode !== 'panel' && target === null && !dragging && performance.now() > until && !isPaused()) { leaveFilm(); return; }
    if (mode === 'line' || mode === 'bar') tell();
  }
  function leaveFilm() {
    leavePanel?.();
    leavePanel = null;
    entries = [];
    if (!mode) return;
    if (load) load.unasked = false;
    if (starting()) load.hidden = true;
    mode = '';
    lineFrom = -1;
    if (dragging) target = null;
    dragging = pointed = false;
    clearInterval(ticker);
    ticker = 0;
    spot.classList.remove('in');
    paintWatch();
    lower();
  }
  function paintWatch() {
    const barOn = mode === 'line' || mode === 'bar';
    if (barOn && !bar.classList.contains('in')) snap = true; // It comes in with everything already in place.
    bar.classList.toggle('in', barOn);
    bar.classList.toggle('line-on', mode === 'line');
    panel.classList.toggle('in', mode === 'panel');
    service.bar?.(barOn ? 310 : 0);
    buttons.forEach((b, i) => b.e.classList.toggle('on', mode === 'bar' && i === pick));
    front();
    if (offered) paintOffer();
    if (barOn) tell();
    const v = service.film();
    if (mode === 'panel' && v) {
      // The film moves into the space beside the panel, whatever the shape of the screen.
      const { x, y, s } = vibecastFilmBeside(v, side);
      // Some players place their film with a transform of their own, which this one has to contain.
      if (!document.documentElement.hasAttribute('vibecast-side')) { const m = new DOMMatrix(getComputedStyle(v).transform); shift = [m.e, m.f]; }
      document.documentElement.style.setProperty('--vibecast-film', `translate(${Math.round(x + shift[0])}px, ${Math.round(y + shift[1])}px) scale(${s.toFixed(4)})`);
      document.documentElement.setAttribute('vibecast-side', '');
    } else document.documentElement.removeAttribute('vibecast-side');
  }
  /** Opens the panel. Entries are things to choose: { title, about, on, run }. Anything else is shown as it is. */
  function openPanel(title, what, { chat = false, leave } = {}) {
    if (mode !== 'panel') showWatch('panel');
    leavePanel?.();
    leavePanel = leave;
    panelName.textContent = title;
    panel.classList.toggle('chat', chat);
    entries = Array.isArray(what) ? what : [];
    chosen = Math.max(0, entries.findIndex(e => e.on));
    scroll = 0;
    if (entries.length) {
      list.replaceChildren(...entries.map(e => e.e = el('div', 'entry', el('span', '', e.title, ...(e.about ? [el('small', '', e.about)] : [])), ...(e.on ? [el('em', '', '✓')] : []))));
      entries.forEach((e, i) => { e.e.onclick = () => { chosen = i; markEntry(); e.run?.(); }; });
    } else list.replaceChildren(typeof what === 'string' ? el('div', 'text', what) : Array.isArray(what) ? el('div', 'text', 'Nothing here.') : what);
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
  const tools = { el, say, openPanel, leaveTo, goTo, swap, close: leaveFilm, /** What is known of a film that does not play yet, or null. */ facts: () => starting() ? load : null };

  // ---- Details: what is really playing, for every service ----

  let counted = null;
  /** What the page's own video says, read again every second while the panel is open. */
  function measured() {
    const v = service.film(), facts = {};
    if (!v) return facts;
    if (v.videoWidth) facts.Picture = `${v.videoWidth} × ${v.videoHeight}`;
    const q = v.getVideoPlaybackQuality?.(), now = performance.now();
    if (q) {
      const before = counted;
      counted = { v, now, frames: q.totalVideoFrames };
      if (before?.v === v && !v.paused && now - before.now > 500 && q.totalVideoFrames > before.frames) facts['Frames per second'] = `about ${Math.round((q.totalVideoFrames - before.frames) * 1000 / (now - before.now))}`;
      facts['Dropped frames'] = `${q.droppedVideoFrames.toLocaleString()} of ${q.totalVideoFrames.toLocaleString()}`;
    }
    for (let i = 0; i < v.buffered.length; i++) if (v.buffered.start(i) <= v.currentTime + 1 && v.buffered.end(i) >= v.currentTime) facts['Loaded ahead'] = `${Math.round(v.buffered.end(i) - v.currentTime)} s`;
    facts['Screen in HDR'] = matchMedia('(dynamic-range: high)').matches ? 'yes' : 'no';
    return facts;
  }
  /** For the assistant: what can be chosen, and what the details say. A service with choices() gives { name: [{ title, on, run }] }. */
  async function controls() {
    const read = f => Promise.resolve().then(f).catch(x => { console.warn('VibeCast', x); return null; });
    const all = await read(() => service.choices?.()) || {}, own = await read(() => service.details?.()) || {};
    return {
      choices: Object.entries(all).filter(([, o]) => o?.length).map(([name, o]) => ({ name, now: o.find(x => x.on)?.title || '', options: o.map(x => x.title) })),
      facts: Object.entries({ ...own, ...measured() }).filter(e => e[1]).map(([name, v]) => ({ name, value: String(v) })), chapters: [],
    };
  }
  async function chooseOption(name, option) { return await (await service.choices?.())?.[name]?.find(o => o.title === option)?.run() === true; }
  async function details() {
    let own = {}, open = true, timer;
    const paint = () => {
      if (!open) return;
      const all = { ...own, ...measured() }, rows = Object.entries(all).filter(e => e[1]);
      list.replaceChildren(...rows.map(([k, v]) => el('div', 'fact', el('small', '', k), String(v))));
      markEntry();
    };
    openPanel('Details', 'Loading…', { leave: () => { open = false; clearInterval(timer); } });
    timer = setInterval(paint, 1000);
    paint();
    try { own = await service.details?.() || {}; } catch (x) { console.warn('VibeCast', x); }
    paint();
  }

  // ---- Moving through the film, for services that can be asked to (seeker: at(), length() and to(), in seconds) ----

  // A site's own Left and Right fetch the picture again at every press, so holding one crawls. Here the first press goes at once,
  // the ones that follow quickly only move the timeline, in larger steps the longer they go on, and the film goes there once at the end.
  // "pointed" while a mouse is on the timeline.
  let dragging = false, pointed = false, target = null, sentTo = null, seekSteps = 0, lastPress = 0, seekSettle, snap = true, lineWidth = 0;
  const lineGlide = vibecastGlider([done, x => `scaleX(${x.toFixed(5)})`], [knob, x => `translateX(${(x * lineWidth).toFixed(2)}px)`]);
  const spotGlide = vibecastGlider([spot, x => `translateX(${clamp(x * lineWidth, 160, lineWidth - 160).toFixed(2)}px)`]);
  const clock = s => {
    s = Math.max(0, Math.round(s || 0));
    const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60, two = n => String(n).padStart(2, '0');
    return (h ? `${h}:${two(m)}` : m) + ':' + two(s % 60);
  };
  function seekBy(sign) {
    const s = seeker, long = s.length(), now = performance.now(), gap = now - lastPress;
    if (!(long > 0) || window.__vibecast?.refuses()) return;
    seekSteps = gap < 450 ? seekSteps + 1 : 0;
    lastPress = now;
    seekTo((target ?? (s.at() || 0)) + sign * (seekSteps > 24 ? 60 : seekSteps > 8 ? 30 : 10));
  }
  function seekTo(to) {
    const long = seeker.length(), first = target === null;
    target = clamp(to, 0, Math.max(0, long - 3));
    if (first || ahead()) seeker.to(sentTo = target);
    clearTimeout(seekSettle);
    seekSettle = setTimeout(() => {
      if (target !== sentTo) seeker.to(sentTo = target);
      seekSettle = setTimeout(() => { target = null; if (!pointed) spot.classList.remove('in'); if (mode) tell(); }, 700);
    }, 350);
    // The buttons keep their choice while one of them moves the film.
    if (mode === 'bar') showWatch('bar'); else showWatch('line', mode === 'line' ? 8000 : 4000);
    paintSpot(target);
  }
  function paintTime() {
    const long = timeline?.length() || 0, now = timeline?.at() || 0, at = target ?? now, live = !!service.live?.();
    line.classList.toggle('none', !(long > 0));
    if (long > 0) {
      const share = clamp(at / long, 0, 1), width = line.clientWidth, jump = snap || dragging || width !== lineWidth;
      lineWidth = width;
      snap = false;
      if (jump) lineGlide.put(share); else if (target === null) lineGlide.go(share, 250); else lineGlide.go(share);
    }
    const ahead = target !== null ? Math.round(target - now) : 0, words = live ? 'Live' : long > 0 ? `${clock(at)} / ${clock(long)}` : starting() ? 'Loading…' : '';
    const jump = Math.abs(ahead) >= 5 ? `${ahead > 0 ? '+' : '−'}${clock(Math.abs(ahead))}` : '';
    time.classList.toggle('live', live);
    time.classList.toggle('waits', starting() && !load.rests);
    if (time.dataset.words !== words + jump) { time.dataset.words = words + jump; time.replaceChildren(...(jump ? [el('small', '', jump)] : []), words); }
  }
  /** The place and the film's own small picture of it, above the line. */
  function paintSpot(at) {
    const long = timeline?.length() || 0;
    if (!(long > 0)) return;
    if (at === target) spotGlide.join(lineGlide); else spotGlide.put(clamp(at / long, 0, 1)); // With the knob, or right under the mouse.
    spotTime.textContent = clock(at);
    paintPicture(at);
    spot.classList.add('in');
  }
  // Until the next picture is ready the previous one stays, so it never flashes empty.
  let pictureShown = 0, pictureAsked = 0;
  function paintPicture(at) {
    const p = seeker?.picture?.(at);
    if (!p || p.url === still.dataset.url) return;
    const n = ++pictureAsked, img = new Image();
    img.src = p.url;
    img.decode().then(() => {
      if (n < pictureShown) return;
      pictureShown = n;
      still.dataset.url = p.url;
      if (p.width && p.height) set(still, 'aspectRatio', `${p.width} / ${p.height}`);
      still.replaceChildren(img);
      spot.classList.add('pictured');
    }, () => {});
  }
  /** Back to the very beginning, playing. The timeline shows where that is. */
  function startOver() {
    if (window.__vibecast?.refuses()) return;
    if (canSeek()) {
      seekTo(0);
      clearTimeout(seekSettle);
      seekSettle = setTimeout(() => { target = null; spot.classList.remove('in'); if (mode) tell(); }, 1000);
    } else {
      service.restart();
      say('Start over');
    }
    if (isPaused()) togglePlay();
  }
  if (service.ownBar) {
    // The player's own controls never show, so a mouse, a click on the film and the media buttons all bring this bar instead.
    const placeOf = e => { const r = line.getBoundingClientRect(); return clamp((e.clientX - r.left) / r.width, 0, 1) * seeker.length(); };
    addEventListener('pointermove', e => {
      if (!ours || !e.isTrusted || (!e.movementX && !e.movementY) || mode === 'panel' || !filmOn() || barred() || (!mode && service.offers?.())) return;
      if (load) load.unasked = false;
      const path = e.composedPath();
      if (mode !== 'bar' || !path.some(p => p.classList?.contains('button'))) pick = -1; // It shows the buttons without choosing one.
      pointed = dragging || (path.includes(line) && canSeek());
      if (dragging) target = placeOf(e);
      if (!path.some(p => p.classList?.contains('button'))) showWatch('bar', pointed ? 10000 : 3000);
      if (pointed) paintSpot(placeOf(e)); else if (target === null) spot.classList.remove('in');
    }, { capture: true, passive: true });
    line.onpointerdown = e => {
      if (e.button || !canSeek() || window.__vibecast?.refuses()) return;
      e.preventDefault();
      line.setPointerCapture(e.pointerId);
      clearTimeout(seekSettle);
      dragging = pointed = true;
      target = placeOf(e);
      showWatch('bar', 10000);
      paintSpot(target);
    };
    line.onpointerup = e => { if (!dragging) return; dragging = false; target = null; seekTo(placeOf(e)); };
    line.onlostpointercapture = () => { if (dragging) { dragging = pointed = false; target = null; spot.classList.remove('in'); tell(); } };
    body.addEventListener('wheel', e => { e.preventDefault(); scroll = clamp(scroll + e.deltaY, 0, Math.max(0, list.offsetHeight - body.clientHeight)); set(list, 'transform', `translateY(${-Math.round(scroll)}px)`); }, { passive: false });
    const main = e => ours && target === null && !service.holding?.() && e.target === service.film() && e.target.currentTime > 0 && !!filmOn();
    // A player can stop its film for a moment by itself, to load. Whether it was paused, it may only know a little later.
    const stopped = e => { if (!main(e) || e.target.ended || !isPaused() || service.blocked?.()) return false; if (mode === '') showWatch('line'); else tell(); return true; };
    addEventListener('pause', e => { if (!stopped(e)) setTimeout(() => { if (e.target.paused) stopped(e); }, 150); }, true);
    addEventListener('play', e => { if (main(e)) { if (mode === 'line') showWatch('line', 1500); else if (mode) tell(); } }, true);
  }

  /** Somebody writes in a field of the site. */
  const writes = e => { const to = e.composedPath()[0]; return !!to?.isContentEditable || !!to?.matches?.('textarea, input:not([type=button], [type=checkbox], [type=radio], [type=range], [type=submit])'); };
  /** True when the key was for the bar or the panel. Everything else stays with the player. */
  function watchKey(e) {
    if (!e.isTrusted || e.ctrlKey || e.altKey || e.metaKey || !(arrows.test(e.key) || ((ours || mode) && e.key === ' ')) || (service.ownBar && !ours && !mode)) return false;
    if (e.key === ' ' && writes(e)) return false;
    if (load) load.unasked = false;
    const along = e.key === 'ArrowUp' ? -1 : e.key === 'ArrowDown' ? 1 : 0, across = e.key === 'ArrowLeft' ? -1 : e.key === 'ArrowRight' ? 1 : 0;
    if (mode === 'panel') {
      if (e.key === ' ') { if (!e.repeat) togglePlay(); }
      else if (e.key === 'Enter') { if (!e.repeat) { const c = entries[chosen]; if (c) c.run?.(); else togglePlay(); } }
      else if (across) { if (!e.repeat) showWatch('bar'); }
      else if (entries.length) { chosen = clamp(chosen + along, 0, entries.length - 1); markEntry(); }
      else if (along) { scroll += along * 260; markEntry(); }
      return true;
    }
    if (!filmOn() || barred()) { leaveFilm(); return false; }
    // Where a film follows the next, as with reels, Up and Down go through them, and Left and Right are for the buttons.
    if (service.flip) {
      const way = along || (e.key === 'PageUp' ? -1 : e.key === 'PageDown' ? 1 : 0);
      if (way) { leaveFilm(); service.flip(way, tools); return true; }
      if (across && mode !== 'bar') { if (!e.repeat) { pick = 0; showWatch('bar'); } return true; }
      if (e.key === 'Enter' && !(mode === 'bar' && pick >= 0) && !e.repeat && service.chose?.(tools)) return true;
    }
    if (e.key === ' ' || (ours && (e.key === 'Enter' && !(mode === 'bar' && pick >= 0)))) { // OK is for a skip button that is offered, unless one of the bar's own is chosen.
      if (e.repeat) return true;
      if (e.key === 'Enter' && offerChosen()) takeOffer();
      else if (!(e.key === 'Enter' && !starting() && window.__vibecast?.skip())) togglePlay();
      return true;
    }
    if (mode === 'bar') {
      if (e.key === 'Enter') { if (!e.repeat) { showWatch('bar'); press(buttons[pick]); } }
      else if (along < 0) { if (!e.repeat) { lineFrom = pick; showWatch('line'); } } // Up from the buttons goes to the timeline.
      else if (along > 0 && pick < 0) { pick = 0; showWatch('bar'); } // A mouse brought the bar.
      else if (along > 0) { if (!e.repeat) leaveFilm(); }
      else { pick = clamp(Math.max(pick, across > 0 ? -1 : 0) + across, 0, buttons.length - 1); showWatch('bar'); }
      return true;
    }
    if (across) { if (!canSeek()) { if (mode) window.__vibecast?.refuses(); return !!mode; } seekBy(across); return true; }
    if (mode === 'line') {
      if (e.key === 'Enter') { if (!e.repeat) togglePlay(); showWatch('line'); }
      else if (along < 0) { if (!e.repeat) leaveFilm(); } // Up again puts the bar away.
      else if (along > 0) { pick = lineFrom >= 0 ? lineFrom : 0; lineFrom = -1; showWatch('bar'); } // Back to the button Up left.
      return true;
    }
    if (along < 0) { showWatch('line'); return true; }
    if (along > 0) { pick = 0; showWatch('bar'); return true; }
    return false; // OK pauses, as the player's own key.
  }

  // ---- What the app asks of the page comes here first ----

  addEventListener('vibecast', e => {
    const what = e.detail;
    if (starting()) {
      if (what === 'toggle') { if (typeof e.play !== 'boolean' || e.play === !!isPaused()) togglePlay(); e.preventDefault(); return; }
      if (what === 'restart') { if (canSeek()) startOver(); e.preventDefault(); return; }
      if (what === 'back') {
        if (mode === 'panel') showWatch('bar');
        else if (open) giveUp();
        else if (window.__vibecast?.keeps?.()) { /* It goes on loading. */ }
        else if (load.way && service.gaveUp?.(), !closeFilm()) {
          load = null;
          if (!service.covers || !window.__vibecastDirect) { hide(); return; }
          // VibeCast's home page comes next. Until it is there the picture stays, and not the website.
          clearInterval(waiting);
          busy = covering = false;
          setTimeout(() => { if (!busy && !open) hide(); }, 1500);
          return;
        }
        e.preventDefault();
        return;
      }
    }
    if (!isOver()) {
      if (what === 'wake') { if (site === 'asks') site = ''; if (site === 'empty' && !nothing.lately()) location.reload(); else check(); }
      if (what === 'back' && site === 'asks' && service.isHome(location.pathname)) { site = ''; check(); e.preventDefault(); return; } // The question was not answered.
      if (what === 'restart' && (canSeek() || service.restart) && filmOn() && !service.blocked?.()) { startOver(); e.preventDefault(); }
      if (what === 'back' && mode && !load?.unasked) { // A bar that came by itself, as the film was opened, is not a step of its own.
        if (mode === 'panel') showWatch('bar'); else leaveFilm();
        e.preventDefault();
      }
      return;
    }
    if (what === 'back' && !back()) return;
    e.preventDefault();
    if (what === 'hold' || what === 'pause') { held = true; if (!busy) { last = undefined; stopPreview(); bannerCheck(); } }
    if (what === 'release' || what === 'wake') { held = false; if (!busy) focused(); }
    if (what === 'toggle') { if (failed) again(); else play(); }
  });

  // ---- Start ----

  Object.defineProperty(window, '__vibecastTv', { value: Object.freeze({
    get open() { return open; },
    get covering() { return covering; },
    /** The site's own controls were wanted, as this bar can't control its player, and it has none. So that no press is lost, this bar comes after all. */
    standIn() { if (service.ownBar && !ours && !mode && filmOn() && !barred()) { pick = 0; showWatch('bar'); } },
    /** The page shows something of its own that somebody has to see, and no film will come. */
    get stuck() { return !!site || !!service.refused?.() || (!!service.covers && failed); },
    /** The film is still on its way, and only its picture would be seen. */
    get loads() { return !!service.covers && covering && busy && !failed && !returning && !leaving; },
    /** A film is in front or on its way, and not this screen. */
    get atFilm() { return !returning && !leaving && !tiny && (covering || (busy && !!opened) || (!open && !!service.isFilm?.(location.pathname) && !service.wanders?.())); },
    /** False when the browser's own way back is right. */
    leave() {
      const isFilm = service.isFilm;
      if (isOver() || !isFilm?.(location.pathname)) return false;
      if (closeFilm() || comeBack()) return true;
      const before = window.navigation?.entries()[navigation.currentEntry.index - 1]?.url;
      if (!service.stays && !(before && isFilm(new URL(before).pathname))) return false;
      if (service.closes && !window.__vibecastDirect && !screen) { leaveFilm(); const now = saved.now?.screen ? saved.now : { screen: 'home' }; crossTo(now.screen, now.arg, now); return true; }
      goHome();
      return true;
    },
    /** For words that were spoken. Says whether it is done, or will be once the first page is open. */
    search(query) {
      if (service.searchUrl) { keep(); location.href = service.searchUrl(query); return 'done'; }
      if (open && !covering && !busy) { trail = []; show('search', { query }); return 'done'; }
      keep({ trail: [], now: { screen: 'search', arg: { query } } });
      return 'home';
    },
    /** For watching together: the film that is on and where it is, in milliseconds, or null without one. */
    /** @param inCorner The one in the corner is meant. @param to Where the corner is, or null when the film should not go there. @param guest Somebody else is the host of the party that watches it. @param more Its queue goes on with another one. */
    now(inCorner = false, to, guest, more) {
      if (guest !== undefined) beGuest(guest);
      service.heard?.({ guest, more });
      if (to !== undefined) { corner = to && { ...to, when: Date.now() }; if (corner && tiny && tiny.is !== 'out') toPlace(); }
      if ((!!tiny && tiny.is !== 'out') !== inCorner) return null;
      if (load?.rests && busy) return { url: location.href, title: load.title || '', by: load.by || '', image: goal.image, at: Math.round(load.at * 1000), length: load.length > 0 ? Math.round(load.length * 1000) : 0, paused: true, busy: false, goes: false, ended: false, seek: true };
      const v = service.film();
      if (inCorner && v && v !== tiny.v) { tiny.v.removeAttribute('vibecast-small'); (tiny.v = v).setAttribute('vibecast-small', ''); } // The next film can come with a player of its own.
      if (!v || open || service.isHome(location.pathname) || service.refused?.() || service.apart?.()) return null;
      const ad = !starting() && inStep.advert(), length = (timeline?.length() || 0) - inStep.adverts();
      const about = service.about?.();
      return { url: lingers() ? former.url : service.filmUrl?.() || location.href, title: about?.title || '', by: about?.by || '', image: about?.image, at: Math.round(inStep.inFilm(timeline?.at() || 0) * 1000), length: length > 0 ? Math.round(length * 1000) : 0,
        paused: !!isPaused(), ad, paces: !starting() && inStep.paces(), busy: starting() || ad || v.readyState < 3 || v.seeking || !!service.holding?.(), goes: v.seeking && !service.holding?.(), ended: service.over ? service.over(v) : v.ended, seek: mayReach() };
    },
    /** @param ms Nothing when it stays where it is. */
    put(paused, ms) {
      if (!starting() && inStep.advert()) return;
      inStep.pace(0);
      if (ms != null && mayReach() && Math.abs(inStep.inFilm(reach.at()) * 1000 - ms) > 250) reach.to(inStep.inStream(ms / 1000));
      if (!!isPaused() !== paused) togglePlay(true);
    },
    pace: by => { if (!starting()) inStep.pace(by); },
    controls,
    choose: chooseOption,
    goOn,
    get small() { return !!tiny; },
    /** The Menu button, or OK held on a remote. False when the highlighted title has no menu of its own. */
    menu: () => titleMenu(),
    chose,
    rethemed,
    rated,
    ratings: reRate,
    toCorner,
    grow,
    dropSmall,
    alone() { },
    framed: vibecastBorder.set,
    shrink: toCorner,
    /** What is highlighted on this screen, to put it into a queue. */
    chosen() { if (service.offered) return tiny ? null : service.offered(); const o = open && !busy && screen !== 'search' ? item() : null; return o?.url ? { url: new URL(o.url, location.href).href, title: o.title || '', image: o.image } : null; },
    describe: () => JSON.stringify({ open, leaving, covering, busy, site, late: late.classList.contains('in') ? late.innerText : '', screen, theme: themes?.theme, zone, at, top, index: row()?.index, trail: trail.length, rows: rows.map(r => `${r.title.textContent}:${r.items.length}`), title: item()?.title, playing, banner: bannerOn && { seen: host.classList.contains('clear'), at: service.banner.film()?.currentTime, paused: service.banner.film()?.paused },
      account: account.inside && account.shown().map(m => (m.person?.on ? '*' : '') + m.name),
      load: starting() ? { ...load, waits: buttons.filter(b => waits(b.id)).map(b => b.id) } : null, buttons: buttons.map(b => b.id), labels: buttons.map(b => b.e.textContent), offer: !offered ? '' : offered.label + (offerChosen() ? ', chosen' : ''), clock: time.textContent, name: name.textContent, mode, button: buttons[pick]?.e.textContent, chosen, entries: entries.length, panel: mode === 'panel' ? list.innerText.slice(0, 200) : '' }),
  }) });
  if (ours) document.adoptedStyleSheets.push(unseen);
  if (service.able) {
    setInterval(ableCheck, 1000);
    window.navigation?.addEventListener('currententrychange', () => { unable = 0; takeOver(true); }); // Another film gets a new try from its first moment.
  }
  const begin = () => { if (!document.documentElement) return false; cover(); appear(); return true; };
  if (!begin()) new MutationObserver((_, o) => { if (begin()) o.disconnect(); }).observe(document, { childList: true });
  const check = () => setTimeout(() => { if (service.isHome(location.pathname)) { if (leaving && open && !busy) landed(); else if (returning) settle(); else if (!busy) appear(); } else if (open && !busy && !leaving) hide(); });
  window.navigation?.addEventListener('currententrychange', check);
  setInterval(() => { if (open && !busy && vibecastAsksPerson()) hide(); else if (!isOver()) check(); }, 1000); // Whatever led here, the website is not left in sight.
  for (const what of ['popstate', 'pageshow']) addEventListener(what, e => { if (e.persisted) { leaving = false; hide(); } check(); });
  return { check, learned, rest, /** One question at a time, also for what the service offers itself. */ ask, forget: () => keep({ trail: [], now: null }), /** The rows are read anew when it shows itself again. */ afresh() { screen = ''; } };
}
