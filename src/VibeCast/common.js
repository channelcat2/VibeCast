// What every service's living-room screen has: its logo above the home page, and at the left who is signed in, with a menu of its own
// for changing the profile, the settings and logging out. Used by tv.js and youtube.js.

/**
 * On a screen wider than 16:9 everything keeps that shape in the middle, and only pictures reach the sides. These are the space at each side
 * of it, and at each side of a film with the panel next to it, in page pixels. The looks below have the same numbers as --beside and --aside.
 */
const vibecastBeside = () => innerWidth / innerHeight > 1.8 ? Math.floor(innerWidth / 2 - innerHeight * 8 / 9) : 0;
const vibecastAside = side => innerWidth / innerHeight > 1.8 ? Math.max(0, Math.floor((innerWidth - innerHeight * 16 / 9 - side - 56) / 2)) : 0;
/** What Windows told of a turn of the wheel: 120 for each notch, more than none is down or to the right. How far a page scrolls by it depends on the settings of the PC. */
function vibecastTurned(e, tilted) {
  // The browser divides it by the zoom of the page and cuts it off, so a notch can come as 119.
  const zoom = outerHeight / innerHeight || 1, told = -((tilted ? e.wheelDeltaX : e.wheelDeltaY || e.wheelDeltaX) || 0) * zoom, notches = Math.round(told / 120) * 120;
  return Math.abs(told - notches) <= zoom + .5 && notches ? notches : told;
}
/**
 * Turns the wheel of a mouse, or the many small parts that a touchpad sends, into whole steps.
 * @returns (event) => { by: how many steps, less than none is up or left; across: sideways, with Shift or a wheel that is tilted }
 */
function vibecastWheel() {
  let left = 0, when = -1e9, sideways = false, downAt = -1e9;
  return e => {
    const now = performance.now(), tilted = Math.abs(e.deltaX) > Math.abs(e.deltaY), across = e.shiftKey || tilted;
    const told = vibecastTurned(e, tilted);
    // A finger that scrolls down on a touchpad also goes a little to the side.
    if (!across) downAt = now; else if (!e.shiftKey && now - downAt < 300) return { by: 0, across };
    if (now - when > 400 || across !== sideways || Math.sign(told) !== Math.sign(left)) left = 0;
    [when, sideways] = [now, across];
    left += told;
    const by = Math.trunc((left + 4 * Math.sign(left)) / 120); // A little is lost where the browser cuts off.
    left -= by * 120;
    return { by: Math.max(-4, Math.min(4, by)), across };
  };
}
/** Whether the mouse points at something, instead of what slid under it with the wheel: after a turn it has to go further than a hand on the wheel moves it. */
function vibecastPointing() {
  let from = null;
  return {
    turned: e => { from = { x: e.clientX, y: e.clientY }; },
    at: e => { if (from && Math.hypot(e.clientX - from.x, e.clientY - from.y) > 40) from = null; return !from; },
  };
}
/** Lets the sound of a film die away, and gives back what puts it as it was, once the film no longer runs. */
function vibecastFadeOut(film, ms) {
  const from = film.volume, muted = film.muted, since = performance.now();
  const fade = setInterval(() => {
    const rest = Math.max(0, 1 - (performance.now() - since) / ms);
    film.volume = from * rest * rest; // Even to the ear.
    if (!rest) { clearInterval(fade); film.muted = true; }
  }, 16);
  return () => { clearInterval(fade); film.volume = from; film.muted = muted; };
}
/** Where the film goes to make room for the panel, whatever the shape of the screen and the film. */
function vibecastFilmBeside(v, side) {
  const w = innerWidth, h = innerHeight, shape = v?.videoWidth / v?.videoHeight || 16 / 9, aside = vibecastAside(side), room = w - side - 2 * aside;
  const s = Math.min(1, (room - 56) / Math.min(w, h * shape));
  return { x: aside + room / 2 - s * w / 2, y: h / 2 - s * h / 2, s };
}
const vibecastWideLooks = `
  @media (min-aspect-ratio: 1801/1000) {
    :host { --beside: round(down, 50vw - 88.8889vh, 1px) }
    .rows { left: var(--beside); right: var(--beside); -webkit-mask: linear-gradient(270deg, transparent, #000 90px) }
    .stage { left: var(--beside); width: calc(100vw - 2 * var(--beside)) }
    .marks { left: var(--beside) }
    .cover .stage { box-shadow: 0 0 0 100vw #000 }
    .rail, .find, .hero, .logo { margin-left: var(--beside) }
    .rail::before { left: calc(-1 * var(--beside)); background: linear-gradient(90deg, #0b0d10 calc(100% - 230px), transparent) }
    .banner-on .shade { background: linear-gradient(90deg, #0b0d10e6 var(--beside), #0b0d1080 calc(var(--beside) + 57vh), transparent calc(var(--beside) + 110vh)), linear-gradient(0deg, #0b0d10 4%, #0b0d10cc 20%, transparent 48%), linear-gradient(180deg, #0b0d1099, transparent 16%) }
  }`;

/**
 * What a party needs of a player besides its place: whether it shows an advertisement, and to run a little faster or slower.
 * { film(), at(): in seconds, advert(): whether one is on, key(): which film it is }
 *
 * Some services put their advertisements into the stream of the film, so that the clock of the player runs on through them. They are not the same for
 * everybody, so what was seen of them is taken out of every place again. Those that have a clock of their own need nothing of that.
 */
function vibecastInStep({ film, at, advert = () => false, key = () => location.pathname }) {
  let put = [], on = null, last, of = '', timer = 0, heard = -1e9, paced = null, rate = 1, refused = false, over = 0;
  const anew = () => { if (of !== key()) [put, on, last, of, refused] = [[], null, undefined, key(), false]; };
  function look() {
    anew();
    const now = at(), is = !!advert();
    if (is && !on) { on = { from: last ?? now, since: performance.now() }; pace(0); }
    else if (!is && on) {
      const long = now - on.from, took = (performance.now() - on.since) / 1000;
      // Its clock ran on by about as long as that took, and not to somewhere else.
      if (long > 1 && long < took + 3 && !put.some(p => on.from < p.until && now > p.from)) { put.push({ from: on.from, until: now }); put.sort((a, b) => a.from - b.from); }
      on = null;
    }
    if (!is) last = now;
    if (performance.now() - heard > 5000) { clearInterval(timer); timer = 0; }
    return is;
  }
  /** Runs faster by so many thousandths. It is said again and again while that is wanted. */
  function pace(by) {
    clearTimeout(over);
    const v = film();
    if (paced && paced.playbackRate === rate) paced.playbackRate = 1;
    paced = null;
    if (!v || !by || on || refused || v.playbackRate !== 1) return;
    [paced, rate] = [v, 1 + by / 1000];
    v.playbackRate = rate;
    rate = v.playbackRate;
    over = setTimeout(pace, 2500, 0);
  }
  return {
    pace,
    /** To be asked with every look of the party. */
    advert() { heard = performance.now(); timer ||= setInterval(look, 100); return look(); },
    /** The player took the speed back, or somebody has chosen one of their own. */
    paces() { anew(); const v = film(); if (paced && paced === v && v.playbackRate !== rate) { refused = true; paced = null; } return !!v && !on && !refused && (v.playbackRate === 1 || paced === v); },
    /** The place in the film for one of the player, and the other way round. */
    inFilm: t => put.reduce((s, p) => t > p.from ? s - (Math.min(t, p.until) - p.from) : s, on ? on.from : t),
    inStream: t => put.reduce((s, p) => s >= p.from ? s + p.until - p.from : s, t),
    adverts: () => put.reduce((s, p) => s + p.until - p.from, 0),
  };
}

/**
 * In a party, VibeCast asks whether something plays now or goes into the queue, before the page does anything.
 * @returns ask(film, at, go): false when there is nobody to ask, and otherwise go runs once it shall play. At is the place of the small menu, in page pixels.
 */
function vibecastAsker(send) {
  let turn = 0, waits = null;
  window.__vibecastAnswer = (n, play) => {
    if (n !== turn || !waits) return;
    const go = waits;
    waits = null;
    if (play) go();
  };
  return (film, at, go) => {
    if (!window.__vibecastInParty || !window.chrome?.webview) return false;
    waits = go;
    send('ask', { ...film, seek: true, turn: ++turn, x: at.x / innerWidth, y: at.y / innerHeight });
    return true;
  };
}

/** The length of a film and how much of it was watched, over the preview that covers its card. They go while it grows into the film. */
const vibecastMarkLooks = (width, height) => `
  .marks { position: absolute; left: 0; top: 0; width: ${width}px; height: ${height}px; border-radius: 16px; overflow: hidden; pointer-events: none; opacity: 0; transition: opacity .2s }
  .stage.on:not(.moving) + .marks { opacity: 1; transition: none } /* At once, as those of the card are being covered. */
  .cover .marks { display: none }`;
/** How far somebody is with a title: a line and the time left on one that was begun, a check on a darker picture for one that was watched, and which comes next. */
const vibecastSeenLooks = accent => `
  .seen { position: absolute; left: 0; bottom: 0; height: 7px; background: ${accent} }
  .seen::after { content: ""; position: absolute; left: 100%; top: 0; width: 100vw; height: 100%; background: #ffffff59 }
  .tick { position: absolute; right: 14px; top: 14px; width: 44px; height: 44px; border-radius: 50%; background: #f3f4f6; box-shadow: 0 2px 10px #0009 }
  .tick::after { content: ""; position: absolute; left: 16px; top: 9px; width: 9px; height: 18px; border: solid #111; border-width: 0 4px 4px 0; transform: rotate(45deg) }
  .next { position: absolute; left: 14px; top: 14px; padding: 4px 14px; border-radius: 8px; background: #f3f4f6; color: #111; font-size: 24px; font-weight: 700; box-shadow: 0 2px 10px #0009 }
  .card.done:not(.on) .pic img.in { opacity: .4 }
  .state { color: #f3f4f6; font-weight: 600 }
  h2[data-count]::after { content: attr(data-count); margin-left: 18px; font-size: 19px; font-weight: 500; color: #aab1bc }`;
const vibecastLeft = seconds => { const m = Math.max(1, Math.round(seconds / 60)); return (m < 60 ? `${m} min` : `${Math.floor(m / 60)} h${m % 60 ? ` ${m % 60} min` : ''}`) + ' left'; };
/**
 * What a title says about it, from where it was left and how long it is, both in seconds: { seen: percent, left: seconds } or { done: true }.
 * @param done The service's own word for it, if it has one. Otherwise the credits count as the end.
 */
function vibecastProgress(at, length, done) {
  const share = at > 0 && length > 0 ? at / length * 100 : 0;
  return done || (done === undefined && share >= 95) ? { done: true } : share > 1 ? { seen: Math.min(100, share), left: Math.max(0, length - at) } : {};
}
/**
 * The ratings of a title, each a small picture of who gave it and the number: a single one at the end of the line with the name on a card, from whom the
 * settings say, only while that card is selected, and all of them in the line of facts on a page. Never over a picture. The pictures come from RatingIcon.cs.
 */
const vibecastRatedLooks = `
  .rates { display: inline-flex; align-items: center; gap: .85em; font-weight: 700; line-height: 1; white-space: nowrap; color: #fff; font-variant-numeric: tabular-nums }
  .rates i { display: inline-flex; align-items: center; gap: .32em; font-style: normal }
  .rates svg { width: 1.3em; height: 1.3em; overflow: visible; stroke: none }
  .rates em { font-style: normal }
  .rates small { margin-left: .06em; font-size: .72em; font-weight: 600; opacity: .8 }
  .rated { position: absolute; right: 2px; top: 0; height: 32px; font-size: 21px; opacity: 0; visibility: hidden; transition: opacity .14s, visibility .14s }
  .card.on .rated { opacity: 1; visibility: visible; transition: opacity .28s .08s, visibility 0s }
  @starting-style { .card.on .rated { opacity: 0 } } /* One that is only found while its title is selected fades in too. */
  .card.on.rateable .title { padding-right: 4.2em } /* Also before the rating is known, so that nothing moves when it comes. */
  .rateless .card.on.rateable .title { padding-right: 0 }
  .look-manga .card.on.rateable .title { padding-right: 0 }
  .look-manga .rated { display: none }
  .look-manga .card.on .rated { display: inline-flex; position: static; flex: none; height: auto; align-self: center; font-size: 15px; color: #111 }
  .facts .rates { margin-right: 1.1em; font-size: 1.35em; vertical-align: -.3em }
  :is(.look-poster, .look-manga) .facts .rates { height: 1.75em; padding: 0 .7em 0 .5em; border-radius: 1em; background: #0b0d10 } /* The line of facts is bright there. */
  .facts .rates:has(+ :empty) { margin-right: 0 }
  .hero .top { display: flex; align-items: center; gap: 28px }
  .hero .top b { min-width: 0 }
  .hero .top .rates { order: 1; flex: none; font-size: 25px }
  .rateless .rates, .rateless .card.on .rated { display: none }`;
/** @param scores Who rates, how, and the name of the picture, such as ['IMDb', '8.4', 'star', 'imdb']. The last is the source as the settings call it. */
function vibecastRates(scores, cls = 'rates') {
  const box = document.createElement('div');
  box.className = cls;
  box.append(...scores.map(([who, how, drawn]) => {
    const one = document.createElement('i'), svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg'), number = how.replace(/%$/, '');
    one.setAttribute('role', 'img');
    one.setAttribute('aria-label', `${who} ${how}`);
    svg.setAttribute('viewBox', '0 0 24 24');
    for (const [d, fill, line, width] of vibecastRatingIcons[drawn] || vibecastRatingIcons.star) {
      const p = document.createElementNS('http://www.w3.org/2000/svg', 'path');
      p.setAttribute('d', d);
      p.style.fill = fill ? '#' + fill : 'none';
      if (line) { p.style.stroke = '#' + line; p.style.strokeWidth = width; }
      svg.append(p);
    }
    const value = document.createElement('em');
    value.textContent = number;
    if (number !== how) { const sign = document.createElement('small'); sign.textContent = '%'; value.append(sign); }
    one.append(svg, value);
    return one;
  }));
  return box;
}
/** The one that was chosen in the settings, and never that of somebody else instead. */
const vibecastRateChosen = scores => scores.filter(s => s[3] === window.__vibecastRatings).slice(0, 1);
function vibecastShowRated(card, scores) {
  const some = vibecastRateChosen(scores);
  card.querySelector('.rated')?.remove();
  if (some.length) card.querySelector('.words > .title').after(vibecastRates(some, 'rates rated'));
}
/** Draws that on a card, also on one that had something else before. */
function vibecastShowSeen(card, v) {
  const part = (box, cls, on) => {
    let e = box.querySelector(`:scope > .${cls}`);
    if (!on) { e?.remove(); return null; }
    if (!e) { e = document.createElement(cls === 'state' ? 'span' : 'div'); e.className = cls; box.prepend(e); if (cls !== 'state') box.append(e); }
    return e;
  };
  const pic = card.querySelector('.pic'), about = card.querySelector('.about'), begun = !v.done && v.seen > 0;
  card.classList.toggle('done', !!v.done);
  const line = part(pic, 'seen', begun);
  if (line) line.style.width = v.seen + '%';
  part(pic, 'tick', v.done);
  const next = part(pic, 'next', v.next && !v.done);
  if (next) next.textContent = begun ? 'Continue' : 'Up next';
  const words = v.done ? 'Watched' : begun && v.left ? vibecastLeft(v.left) : '', state = part(about, 'state', words);
  if (state) state.textContent = words + (v.about ? ' · ' : '');
}
/** Puts the marks of a card where the preview is, or takes them away when there is no card. */
function vibecastMarks(marks, card, x, y) {
  marks.replaceChildren(...card ? [...card.querySelectorAll('.seen, .length, .tick, .next')].map(e => e.cloneNode(true)) : []);
  marks.classList.toggle('live', !!card && card.classList.contains('live'));
  if (card) marks.style.transform = `translate(${x}px, ${y}px)`;
}
const vibecastWideWatch = side => `
  @media (min-aspect-ratio: 1801/1000) {
    :host { --beside: round(down, 50vw - 88.8889vh, 1px); --aside: max(0px, round(down, 50vw - 88.8889vh - ${(side + 56) / 2}px, 1px)) }
    .bar { padding-left: calc(64px + var(--beside)); padding-right: calc(64px + var(--beside)) }
    .panel { right: var(--aside); transition: transform .35s var(--ease), opacity .2s }
    .panel:not(.in) { opacity: 0; pointer-events: none }
    .shelf { -webkit-mask: linear-gradient(270deg, transparent, #000 64px) }
  }`;

/**
 * Tells the app where the buttons over a film are, so that the characters of a party, which sit in front of the page, let them through.
 * @param holder What holds them, with the class "in" while it is there, or what gives that.
 * @param parts A selector for what is seen before the characters.
 * @param all Whether these are all the buttons there are. A site's own can't be found.
 * @returns To be called whenever something of it changes.
 */
function vibecastFront(holder, parts, all) {
  let last = '', timer = 0, until = 0;
  const share = n => Math.round(n * 1e4) / 1e4;
  function look() {
    timer = 0;
    const bar = typeof holder === 'function' ? holder() : holder, on = bar.classList.contains('in'), shapes = [];
    if (on) for (const e of bar.querySelectorAll(parts)) {
      const r = e.getBoundingClientRect(), look = getComputedStyle(e), round = look.borderTopLeftRadius;
      if (!r.width || !r.height || r.left > innerWidth * .6 || r.bottom < innerHeight * .7 || look.opacity < .5 || !e.checkVisibility({ opacityProperty: true })) continue;
      shapes.push(share(r.left / innerWidth), share(r.top / innerHeight), share(r.width / innerWidth), share(r.height / innerHeight), share((round.endsWith('%') ? r.height / 2 : parseFloat(round) || 0) / innerHeight));
      if (shapes.length >= 160) break;
    }
    const said = JSON.stringify([on, all(), shapes]);
    if (said !== last) { last = said; window.chrome?.webview?.postMessage({ vibecast: 'front', on, all: all(), shapes }); }
    if (performance.now() < until) timer = setTimeout(look, 40); // They still move.
  }
  return () => { until = performance.now() + 450; if (!timer) look(); };
}

/**
 * What moves along a timeline: the knob, the coloured line and the picture above them. A new place while they still move bends the movement
 * they are in, so held and repeated buttons make one even glide, however uneven the presses come. The browser plays each movement away
 * from the page, so it goes on while the page is busy fetching the film.
 * @param parts Pairs of an element and what gives its transform for a share of the line, 0 to 1.
 */
function vibecastGlider(...parts) {
  const pull = 16, lasts = 700; // How firmly it is drawn to its place, per second, and when it is there, in milliseconds.
  let from = 0, speed = 0, to = 0, since = 0, even = 0, running = []; // "even" is the length of a movement at one speed, or 0 for a drawn one.
  /** The place and the speed so many milliseconds after the movement began. */
  function when(ms) {
    if (even) return ms < even ? [from + (to - from) * ms / even, (to - from) / even * 1000] : [to, 0];
    if (ms >= lasts) return [to, 0];
    const t = Math.max(0, ms) / 1000, away = from - to, b = speed + pull * away, fade = Math.exp(-pull * t);
    return [to + (away + b * t) * fade, (b - pull * (away + b * t)) * fade];
  }
  function play() {
    const long = even || lasts, count = even ? 1 : 35, old = running;
    const places = from === to && !speed ? null : Array.from({ length: count + 1 }, (_, i) => Math.max(0, Math.min(1, when(i / count * long)[0])));
    running = !places ? [] : parts.map(([e, look]) => {
      const a = e.animate(places.map(p => ({ transform: look(p) })), { duration: long, fill: 'backwards' });
      a.startTime = since;
      return a;
    });
    for (const [e, look] of parts) { const end = look(to); if (e.style.transform !== end) e.style.transform = end; }
    for (const a of old) a.cancel();
  }
  return {
    /** Straight there. */
    put(share) { from = to = share; speed = even = 0; play(); },
    /** There from wherever it is by now. With a length it goes at one speed, as a playing film does. */
    go(share, ms = 0) {
      if (share === to && !ms && !even) return;
      const now = performance.now();
      [from, speed] = when(now - since);
      [to, since, even] = [share, now, ms];
      play();
    },
    /** The same movement as another one is in. */
    join(other) { [from, speed, to, since, even] = other.now(); play(); },
    now: () => [from, speed, to, since, even],
  };
}

const vibecastCommonLooks = left => `
  .logo { position: absolute; left: ${left}px; top: 34px; height: 36px; display: flex; align-items: center; gap: 14px; font-size: 30px; font-weight: 700; opacity: 0; transition: opacity .3s; pointer-events: none; filter: drop-shadow(0 2px 8px #0008) }
  .logo.in { opacity: 1 }
  .logo :is(svg, img) { height: 100%; width: auto; flex: none; stroke: none; overflow: visible }
  .away .logo, .cover .logo { opacity: 0 }
  .item small { display: block; font-size: 14px; font-weight: 400; line-height: 1.2; opacity: .7; overflow: hidden; text-overflow: ellipsis }
  .item img { width: 42px; height: 42px; margin: 0 -8px; border-radius: 50%; flex: none; object-fit: cover }
  .item b { margin-left: auto; font-size: 20px }
  .me { position: relative; width: 102px; margin: -6px 0 4px -22px; padding: 0 6px; box-sizing: border-box; text-align: center; font-size: 15px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; transition: opacity .2s }
  .rail.on .me { opacity: 0 }`;

/** The site's own logo, copied from its page. The copy is kept, so that it is there at once the next time. Until then the name stands in. */
function vibecastLogo({ el, name, find }) {
  const box = el('div', 'logo', name), store = 'vibecast-logo', looks = ['fill', 'stroke', 'opacity', 'fill-opacity', 'stop-color'];
  const read = e => ({
    tag: e.localName,
    attrs: Object.fromEntries([...e.attributes].filter(a => !/^(on|class|style|data-|aria-)/.test(a.name)).map(a => [a.name, a.value])),
    style: Object.fromEntries(looks.map(k => [k, getComputedStyle(e).getPropertyValue(k)])),
    kids: [...e.children].filter(c => c instanceof SVGElement && !/^(script|foreignObject|style|title)$/.test(c.localName)).map(read),
  });
  const build = o => {
    const e = document.createElementNS('http://www.w3.org/2000/svg', o.tag);
    for (const k in o.attrs) e.setAttribute(k, o.attrs[k]);
    for (const k in o.style) e.style.setProperty(k, o.style[k]);
    e.append(...o.kids.map(build));
    return e;
  };
  function draw(o) {
    if (o.image) { const i = el('img'); i.src = o.image; box.replaceChildren(i); return; }
    const mark = build(o.svg), size = o.svg.attrs.viewBox?.split(/[ ,]+/).map(Number), shape = size?.[3] ? size[2] / size[3] : 1;
    mark.removeAttribute('width');
    mark.removeAttribute('height');
    mark.style.width = 36 * shape + 'px';
    // A mark without the name in it gets the name beside it.
    box.replaceChildren(mark, ...(shape < 1.6 ? [name] : []));
  }
  let kept = '';
  try { kept = localStorage.getItem(store) || ''; if (kept) draw(JSON.parse(kept)); } catch { /* Copied again below. */ }
  let tries = 0;
  const look = setInterval(() => {
    const e = find?.();
    if (!e && ++tries < 120) return;
    clearInterval(look);
    if (!e) return;
    try {
      const now = JSON.stringify(e instanceof SVGElement ? { svg: read(e) } : { image: e.currentSrc || e.src });
      if (now === kept || now.length > 60000) return;
      draw(JSON.parse(now));
      localStorage.setItem(store, now);
    } catch (x) { console.warn('VibeCast', x); }
  }, 500);
  return box;
}

/**
 * Several VibeCast profiles can share one sign-in, and each is somebody else inside the service. This remembers who, and brings that profile back
 * when another person used the service last. Null when nobody shares: the app only says who watches (__vibecastWatcher) where a sign-in is shared.
 * "by" is the VibeCast profile the service was left with, and "of" has each one's profile in the service.
 */
const vibecastWatcher = (() => {
  const me = window.__vibecastWatcher, key = 'vibecast-watchers', first = 'main';
  if (!me || window !== window.top) return null;
  const read = () => { try { return { of: {}, ...JSON.parse(localStorage.getItem(key)) }; } catch { return { of: {} }; } };
  const write = change => { try { const all = read(); change(all); localStorage.setItem(key, JSON.stringify(all)); } catch { /* They are asked again. */ } };
  // For as long as this page's tab lives. Another person gets a new one.
  const flag = (name, value) => { try { if (value === undefined) return sessionStorage.getItem('vibecast-watcher-' + name); if (value === null) sessionStorage.removeItem('vibecast-watcher-' + name); else sessionStorage.setItem('vibecast-watcher-' + name, value); } catch { return null; } };
  const w = {
    name: me.name,
    /** Somebody else used the service last, so its profile is theirs. Before there were profiles in VibeCast that was the first one. */
    get other() { return (read().by || first) !== me.id; },
    /** Their profile here, once it is known. */
    get mine() { return read().of[me.id]; },
    /** They are this one, and the service has changed to it. */
    keep(p) {
      if (w.other || w.mine?.id !== p?.id) write(all => { all.by = me.id; if (p?.id) all.of[me.id] = { id: p.id, name: p.name }; });
      const after = flag('after');
      if (after) { flag('after', null); location.href = after; }
    },
    /** They want to be this one, which the service still has to change to. */
    choose(p) { write(all => { all.by = 'nobody'; all.of[me.id] = { id: p.id, name: p.name }; }); flag('tried', '1'); },
    /** A film was opened from outside. When the service is still somebody else's, the profile comes first, and the film after it. */
    detour(isFilm, home) {
      if (!w.other || flag('asked') || !isFilm(location.pathname)) return false;
      flag('after', location.href);
      location.replace(home);
      return true;
    },
    /** Nobody is signed in, so there is nothing to change. */
    through() { const after = flag('after'); if (after) { flag('asked', 'page'); flag('after', null); location.href = after; } },
    /**
     * Makes sure that the profile in use is theirs.
     * @param all Every profile of the service, the one in use with "on".
     * @param change Goes to a profile. @param ask Lets them choose, on a page of the service, or in a list when it gives back 'list'.
     */
    settle(all, change, ask) {
      const on = all.find(p => p.on), asked = flag('asked');
      if (!w.other || asked === 'page') { if (on || !all.length) w.keep(on); return; }
      if (!read().by && on && me.id !== first) write(o => { o.of[first] ||= { id: on.id, name: on.name }; }); // It was the first one's until now.
      const same = (a, b) => !!a && a.trim().toLowerCase() === b?.trim().toLowerCase();
      const mine = w.mine, p = mine ? all.find(p => p.id === mine.id) || all.find(p => same(p.name, mine.name)) : all.find(p => same(p.name, me.name));
      if (p?.on || all.length === 1) { w.keep(p || on); return; }
      if (p && !flag('tried')) { flag('tried', '1'); change(p); return; }
      if (asked) return;
      flag('asked', 'page');
      if (ask() === 'list') flag('asked', 'list');
    },
  };
  return w;
})();

/**
 * The first line of the side menu says whose it is, and opens a menu of its own in the same place. "account" has who(), which answers
 * { name, picture, all: [{ id, name, picture, on }] }, change(person), and a menu of [id, name, icon, address or function].
 */
function vibecastAccount({ el, icon, face, rail, account, signedIn, connect, repaint, keep, hide, enter, service }) {
  const line = (id, name, mark, does) => ({ id, name, does, e: el('div', 'item', mark, el('span', '', name)) });
  const first = line('account', 'Account', icon(face)), lines = account.menu.map(([id, name, d, does]) => line(id, name, icon(d), does));
  let people = [], asked = false, sure = false;
  const a = {
    first, lines, inside: false,
    shown: () => [first, ...people, ...lines],
    paint(chosen) {
      load();
      if (chosen?.id !== 'logout' || !a.inside) sure = false;
      for (const m of lines) if (m.id === 'logout') m.e.lastChild.textContent = sure ? 'Confirm log out' : m.name;
    },
    /** True when the line was one of these. */
    press(m) {
      if (m === first) { a.inside = !a.inside; repaint(a.inside ? 1 : 0); }
      else if (m?.person?.on) { vibecastWatcher?.keep(m.person); a.inside = false; repaint(0); }
      else if (m?.person) {
        m.e.querySelector('small').textContent = 'Switching…';
        keep(true);
        vibecastWatcher?.choose(m.person);
        // When it does not work from here, the site itself gets the screen.
        Promise.resolve().then(() => account.change(m.person)).catch(e => { console.warn('VibeCast', e); hide(); });
      } else if (m?.id === 'logout' && !sure) { sure = true; repaint(); }
      else if (m?.does) { keep(); if (typeof m.does === 'function') m.does(); else location.href = m.does; }
      else return false;
      return true;
    },
  };
  async function load() {
    if (asked) return;
    if (!signedIn()) { if (account.anonymous) vibecastWatcher?.through(); return; }
    asked = true;
    try {
      const { name, picture, all = [] } = await account.who();
      const look = (e, p) => { if (p) { const i = el('img'); i.onload = () => e.firstChild.replaceWith(i); i.src = p; } };
      look(first.e, picture);
      if (name) { first.e.lastChild.replaceChildren(name, el('small', '', 'Profile and account')); first.e.after(el('div', 'me', name)); }
      // Every profile, with a mark at the one in use.
      if (all.length > 1) {
        people = all.map(p => ({
          id: 'person', person: p, name: p.name,
          e: el('div', 'item', icon(face), el('span', '', p.name, el('small', '', p.on ? 'Watching now' : 'Switch to this profile')), ...(p.on ? [el('b', '', '✓')] : [])),
        }));
        for (const m of people) { look(m.e, m.person.picture); connect(m); rail.insertBefore(m.e, lines[0]?.e || null); }
        repaint();
      }
      settle(all);
    } catch (e) { console.warn('VibeCast', e); }
  }
  /** Several people of VibeCast may share this sign-in. */
  function settle(all) {
    const page = account.menu.find(([id]) => id === 'profiles')?.[3]; // Where the service asks who is watching, when it can't be done from here.
    if (!vibecastWatcher || !all.length && !page || account.asking?.()) return; // Its own question is there already.
    vibecastWatcher.settle(all, p => { keep(true); Promise.resolve().then(() => account.change(p)).catch(e => { console.warn('VibeCast', e); hide(); }); }, () => {
      if (account.ask || !people.length) { keep(true); if (account.ask) account.ask(); else location.href = page; return 'page'; }
      enter();
      a.inside = true;
      repaint(1);
      window.__vibecast?.hint?.(`Choose the ${service} profile for ${vibecastWatcher.name}`);
      return 'list';
    });
  }
  return a;
}

/** What is said over the picture of a film that takes long to start. */
const vibecastLateLooks = `
  .late { position: absolute; left: 0; right: 0; bottom: 84px; display: flex; flex-direction: column; align-items: center; gap: 8px; text-align: center; opacity: 0; transition: opacity .4s; pointer-events: none }
  .late.in { opacity: 1 }
  .late b { max-width: 1000px; padding: 12px 28px; border-radius: 30px; background: #0b0d10e0; font-size: 26px; font-weight: 600 }
  .late span { padding: 8px 22px; border-radius: 24px; background: #0b0d10e0; font-size: 20px; color: #c3c8d0 }
  .late span:empty { display: none }`;

/**
 * A picture that fails to load is asked for again, a few times and ever later, and from the second time on at "spare". It would stay empty otherwise.
 * @param say Hears once when it has failed for good.
 */
function vibecastSteady(img, spare, say) {
  let tries = 0;
  img.onload = () => img.classList.add('in');
  img.onerror = () => {
    if (tries === 5) { say?.('a picture could not be loaded'); return; }
    const src = tries && spare ? spare : img.src;
    setTimeout(() => { img.removeAttribute('src'); img.src = src; }, 700 * 2 ** tries++);
  };
}

/** The page of the service, and not of a film, that comes last before this one in the history. */
function vibecastStart(isFilm) {
  const at = window.navigation?.currentEntry?.index ?? 0;
  return at > 0 ? navigation.entries().slice(0, at).findLast(e => e.url && !isFilm(new URL(e.url).pathname)) : undefined;
}

/**
 * Leaves a film for the page it was started from, past any other films in between, such as the next episode or the channel a raid led to.
 * The browser's own Back would stop at those, and passes over pages that were opened without a click.
 * "still" says whether it is wanted any more. Gives back whether the page itself stays, so that nothing has to cover its loading.
 */
function vibecastWayBack(isFilm, home, still = () => true) {
  const here = window.navigation?.currentEntry?.key, start = vibecastStart(isFilm);
  if (!start) { location.assign(home); return false; }
  const { committed, finished } = navigation.traverseTo(start.key);
  for (const p of [committed, finished]) p?.catch(() => {});
  setTimeout(() => { if (still() && isFilm(location.pathname) && navigation.currentEntry?.key === here) location.assign(home); }, 2500); // It did not go. Another film may be open by now.
  return start.sameDocument;
}

/** Whether the service can be reached. Loading a page without that would end on an error page of the browser. */
const vibecastReachable = async url => { try { await fetch(url, { cache: 'no-store', signal: AbortSignal.timeout(8000) }); return true; } catch { return false; } };

/** The site first wants to know that nobody but a person is there, which only its own page can ask. */
const vibecastAsksPerson = () => !!window._cf_chl_opt || !!document.querySelector('#challenge-form, #challenge-running, #px-captcha, iframe[src*="captcha-delivery.com"]');

/**
 * What a screen says when nothing could be loaded, and what OK does then: "anew" loads it again. When the first screen stays empty after that too,
 * the service has probably changed its site, and "site" brings the site's own page into sight, because nothing else would be left to use.
 */
function vibecastNothing({ el, name, site, anew }) {
  const key = 'vibecast-tried', close = 'Press OK to try again.';
  const lately = () => { try { return Date.now() - sessionStorage.getItem(key) < 600000; } catch { return false; } };
  return {
    lately,
    /** The first screen has something again. */
    loaded() { try { sessionStorage.removeItem(key); } catch { /* It was never kept. */ } },
    /** @param first It is the first screen, without which the service can't be used here. */
    say(r, first) {
      // Without a connection to the service nothing here helps, so VibeCast's own screen says what is wrong, and loads the page again.
      if (first) vibecastReachable(location.href).then(ok => { if (!ok) window.chrome?.webview?.postMessage({ vibecast: 'empty' }); });
      if (first && lately()) { site(); window.__vibecast?.hint?.(`VibeCast couldn't load ${name}. This is the ${name} website.`); return; }
      const note = el('div', 'note', `Couldn't load ${name}. ${close}`);
      let asking = false;
      r.again = async () => {
        if (asking) return;
        asking = true;
        note.textContent = 'Loading…';
        if (!await vibecastReachable(location.href)) { asking = false; note.textContent = `${name} can't be reached. ${close}`; return; }
        try { if (first) sessionStorage.setItem(key, Date.now()); } catch { /* It says the same again. */ }
        anew(first);
      };
      note.onclick = r.again;
      const heading = r.box.querySelector('h2');
      if (heading) heading.textContent = ''; // It named what is not there.
      r.box.append(note);
    },
  };
}

/**
 * A picture that dissolves from the middle out, or comes back from the edges in to the middle, laid over the same picture in a box.
 * It is a row of drawn pictures, each with a larger soft hole than the one before, and each goes over into the next. That is only a change of opacity,
 * which the browser does away from the page, so it stays smooth while a film's page keeps itself busy.
 * @param away It goes. Otherwise it comes.
 * @returns the layer with the pictures, and the movement of the last one.
 */
function vibecastDissolve(image, box, away, ms) {
  const steps = 14, wide = box.clientWidth, high = box.clientHeight, scale = Math.min(devicePixelRatio, 1920 / wide), w = Math.round(wide * scale), h = Math.round(high * scale);
  const layer = document.createElement('div');
  layer.setAttribute('style', `position: absolute; inset: 0; isolation: isolate; transform: ${getComputedStyle(image).transform}`);
  const fill = Math.max(w / image.naturalWidth, h / image.naturalHeight), iw = image.naturalWidth * fill, ih = image.naturalHeight * fill;
  let last;
  // Where a hole is, how large it is at first and at last, and how soft. The smaller ones keep the edge from being a plain circle.
  const holes = [[.5, .5, -.26, 1.26, .25], [.35, .43, -.42, .8, .2], [.64, .58, -.36, .8, .2], [.57, .32, -.5, .7, .18], [.43, .69, -.46, .7, .18]];
  for (let k = 0; k <= steps; k++) {
    const e = document.createElement('canvas'), c = e.getContext('2d');
    [e.width, e.height] = [w, h];
    e.setAttribute('style', `position: absolute; inset: 0; width: 100%; height: 100%; mix-blend-mode: plus-lighter; will-change: opacity; opacity: 0`);
    if (k < steps) c.drawImage(image, (w - iw) / 2, (h - ih) / 2, iw, ih);
    c.globalCompositeOperation = 'destination-out';
    if (k && k < steps) for (const [x, y, from, to, soft] of holes) {
      const size = from + (to - from) * k / steps, far = 2, g = c.createRadialGradient(0, 0, 0, 0, 0, far);
      for (const [part, clear] of [[-1, 1], [-.6, .9], [0, .5], [.6, .1], [1, 0]]) g.addColorStop(Math.max(0, Math.min(1, (size + part * soft) / far)), `rgb(0 0 0 / ${clear})`);
      if (size + soft <= 0) continue;
      c.setTransform(Math.max(x, 1 - x) * w * Math.SQRT2, 0, 0, Math.max(y, 1 - y) * h * Math.SQRT2, x * w, y * h);
      c.fillStyle = g;
      c.fillRect(-4, -4, 8, 8);
    }
    layer.append(e);
    const at = [k - 1, k, k + 1].filter(n => n >= 0 && n <= steps), frames = at.map(n => ({ offset: n / steps, opacity: n === k ? 1 : 0 }));
    if (at[0] > 0) frames.unshift({ offset: 0, opacity: 0 });
    if (at.at(-1) < steps) frames.push({ offset: 1, opacity: 0 });
    last = e.animate(frames, { duration: ms, easing: 'cubic-bezier(.4, 0, .6, 1)', fill: 'both', direction: away ? 'normal' : 'reverse' });
  }
  box.append(layer);
  return { layer, last };
}

/**
 * The border of the small picture that a party watches, with who is there below it. VibeCast draws it, and this page moves its picture together with the film,
 * so both are one. In the corner VibeCast's own border lies over it.
 */
const vibecastBorder = (() => {
  let key = '', picture = null, tall = 1, line = 0, box = null, at = null;
  const looks = new CSSStyleSheet();
  looks.replaceSync('#vibecast-border::backdrop { display: none !important }');
  const dress = styles => { for (const k in styles) box.style.setProperty(k, styles[k], 'important'); };
  const draw = () => { if (box && picture) { [box.width, box.height] = [picture.width, picture.height]; box.getContext('2d').drawImage(picture, 0, 0); } };
  /** Around the film in the corner, or around the whole film, just out of sight. */
  const where = whole => {
    const { c, r } = at, s = Math.min(c.w / r.width, c.h / r.height), [w, h] = whole ? [c.w / s, c.h / s] : [c.w, c.h], k = w / (c.w * (1 - 2 * line)), out = whole ? line * c.w * k : 0;
    return whole ? `translate(${r.x + (r.width - w) / 2 - out}px, ${r.y + (r.height - h) / 2 - out}px) scale(${k})` : `translate(${c.x}px, ${c.y}px) scale(1)`;
  };
  const drop = () => { box?.remove(); box = null; };
  return {
    /** Without a picture it only says whether it has this one. @param high Its height and @param edge its line, in parts of the width and of the film's height. */
    set(name, data, high, edge) {
      if (!data) return key === name;
      [key, tall, line] = [name, high, edge];
      createImageBitmap(new Blob([Uint8Array.from(atob(data), c => c.charCodeAt(0))])).then(p => { if (key === name) { picture = p; draw(); } }, () => {});
      return true;
    },
    /** @param corner The film's place there, and @param r the one it has now, both in page pixels. @param move How a transform goes, or nothing when it is there at once. */
    toCorner(corner, r, move, ms) {
      const c = { x: corner.x * innerWidth, y: corner.y * innerHeight, w: corner.w * innerWidth, h: corner.h * innerHeight }, comes = !box;
      at = { c, r };
      if (comes) {
        if (!document.adoptedStyleSheets.includes(looks)) document.adoptedStyleSheets.push(looks);
        box = document.createElement('canvas');
        box.id = 'vibecast-border';
        box.setAttribute('popover', 'manual');
        dress({ position: 'fixed', inset: 'auto', left: '0', top: '0', margin: '0', padding: '0', border: '0', 'max-width': 'none', 'max-height': 'none', background: 'none', visibility: 'visible', display: 'block',
          'pointer-events': 'none', 'transform-origin': '0 0', 'will-change': 'transform, opacity', opacity: '0', transition: 'none' });
        draw();
        document.documentElement.append(box);
        box.showPopover();
      }
      dress({ width: `${c.w}px`, height: `${c.h * tall}px` });
      if (comes) { dress({ transform: where(true) }); box.getBoundingClientRect(); }
      dress({ transition: move ? `transform ${move}, opacity ${ms / 3}ms linear` : 'none', transform: where(false), opacity: '1' });
    },
    toWhole(move, ms) {
      if (!box) return;
      if (box.matches(':popover-open')) box.hidePopover(); // In front of everything again.
      box.showPopover();
      box.getBoundingClientRect();
      dress({ transition: `transform ${move}, opacity ${ms}ms linear`, transform: where(true), opacity: '0' });
    },
    drop,
  };
})();

/** The film runs under a still picture that fills the screen, which dissolves from the middle out. Gives back what ends that early. */
function vibecastPart(host, all, stage, done) {
  let over = false;
  for (const e of [host, all]) e.classList.add('cover');
  stage.classList.add('on');
  stage.style.borderRadius = '0px';
  host.style.pointerEvents = 'none';
  const image = stage.querySelector('img'), { layer, last } = vibecastDissolve(image, stage, true, 900);
  image.style.visibility = 'hidden';
  stage.style.background = 'transparent';
  const end = () => {
    if (over) return;
    over = true;
    done();
    stage.classList.remove('on');
    for (const e of [host, all]) e.classList.remove('cover');
    host.style.pointerEvents = image.style.visibility = stage.style.background = '';
    layer.remove();
  };
  last.onfinish = end;
  setTimeout(end, 1300); // Also when the page is too busy to say so.
  return end;
}
/**
 * Reads what was watched in a service, for the suggestions of VibeCast. The first time that is all of it, the latest first, one part every 20 seconds while
 * the service is open. How far it is, VibeCast keeps with the history itself, so it goes on there and never reads anything twice. Afterwards only what is
 * new is asked for, at most every six hours. After an error, a refusal or a slow answer the service is left alone, longer each time.
 * @param load Gets a part, 0 being the latest: { items, end, total }, with end for the last one and total for the number of all items, if known.
 * @param when The time of an item, in milliseconds. @param tell Gives the items of a part to VibeCast. @param stop Whether it has to wait just now.
 */
async function vibecastSeenGently({ whose, load, when, tell, stop, note }) {
  const store = 'vibecast-seen', hour = 3600000, pace = 20000, most = 200, sleep = ms => new Promise(r => setTimeout(r, ms));
  const post = m => window.chrome?.webview?.postMessage(m);
  let all = {};
  try { all = JSON.parse(localStorage.getItem(store)) || {}; } catch { /* VibeCast knows better anyway. */ }
  // Older versions kept in the page how far they were. VibeCast takes that over.
  const was = await new Promise(r => { window.__vibecastSeenAt = r; post({ vibecast: 'seenat', whose, old: all[whose] || null }); setTimeout(r, 5000, null); });
  if (!was) return; // Without an answer it would begin anew each time.
  if (all[whose]) { delete all[whose]; try { localStorage.setItem(store, JSON.stringify(all)); } catch { /* It is only looked at when VibeCast knows nothing. */ } }
  const reading = () => was.next > 0;
  if (Date.now() < was.rest || (!reading() && Date.now() - was.tried < 6 * hour)) return;
  const keep = more => post({ vibecast: 'seenkeep', whose, place: Object.assign(was, more) });
  let parts = 0, read = 0;
  const get = async at => {
    if (Date.now() - was.asked < pace) await sleep(pace);
    while (stop()) await sleep(5000);
    const asked = Date.now();
    keep({ asked });
    const part = await Promise.race([load(at), new Promise((_, no) => setTimeout(no, 10000, new Error('no answer in time')))]);
    parts++;
    read += part.items.length;
    if (part.items.length) await tell(part.items);
    part.slow = Date.now() - asked > 4000;
    return part;
  };
  const reaches = (part, time) => part.end || !part.items.length || when(part.items.at(-1)) <= time;
  const slow = part => { if (part.slow) throw new Error('slow'); };
  try {
    if (Date.now() - was.tried >= 6 * hour) {
      const part = await get(0), newest = part.items.length ? when(part.items[0]) : 0, now = { tried: Date.now(), last: Math.max(newest, was.last), total: part.total || was.total };
      // What lies between this and what was known before comes part by part. When that was under way already, it only begins again at the top if there is a gap.
      if (!reaches(part, was.last)) Object.assign(now, { next: 1, until: reading() ? was.until : was.last, read: part.items.length });
      keep(now);
      slow(part);
    }
    while (reading()) {
      const part = await get(was.next), done = reaches(part, was.until) || was.next + 1 >= most;
      keep({ next: done ? 0 : was.next + 1, read: was.read + part.items.length, total: part.total || was.total });
      slow(part);
    }
    if (was.fails) keep({ fails: 0 });
    note(`watched: ${read} read in ${parts} ${parts === 1 ? 'part' : 'parts'}`);
  } catch (e) {
    console.warn('VibeCast', e);
    // Refused it rests for two days at least, otherwise for six hours, and longer each time.
    const refused = /\b(403|429)\b|refused/.test(e?.message);
    keep({ fails: was.fails + 1, rest: Date.now() + Math.min(30 * 24, (refused ? 48 : 6) * 3 ** was.fails) * hour });
    note(`watched: ${String(e?.message || e).slice(0, 80)}, ${read} read in ${parts} ${parts === 1 ? 'part' : 'parts'}`);
  }
}
