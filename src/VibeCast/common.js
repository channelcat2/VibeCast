// What every service's living-room screen has: its logo above the home page, and at the left who is signed in, with a menu of its own
// for changing the profile, the settings and logging out. Used by tv.js and youtube.js.

/**
 * On a screen wider than 16:9 everything keeps that shape in the middle, and only pictures reach the sides. These are the space at each side
 * of it, and at each side of a film with the panel next to it, in page pixels. The looks below have the same numbers as --beside and --aside.
 */
const vibecastBeside = () => innerWidth / innerHeight > 1.8 ? Math.floor(innerWidth / 2 - innerHeight * 8 / 9) : 0;
const vibecastAside = side => innerWidth / innerHeight > 1.8 ? Math.max(0, Math.floor((innerWidth - innerHeight * 16 / 9 - side - 56) / 2)) : 0;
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
    .cover .stage { box-shadow: 0 0 0 100vw #000 }
    .rail, .find, .hero, .logo { margin-left: var(--beside) }
    .rail::before { left: calc(-1 * var(--beside)); background: linear-gradient(90deg, #0b0d10 calc(100% - 230px), transparent) }
    .banner-on .shade { background: linear-gradient(90deg, #0b0d10e6 var(--beside), #0b0d1080 calc(var(--beside) + 57vh), transparent calc(var(--beside) + 110vh)), linear-gradient(0deg, #0b0d10 4%, #0b0d10cc 20%, transparent 48%), linear-gradient(180deg, #0b0d1099, transparent 16%) }
  }`;
const vibecastWideWatch = side => `
  @media (min-aspect-ratio: 1801/1000) {
    :host { --beside: round(down, 50vw - 88.8889vh, 1px); --aside: max(0px, round(down, 50vw - 88.8889vh - ${(side + 56) / 2}px, 1px)) }
    .bar { padding-left: calc(64px + var(--beside)); padding-right: calc(64px + var(--beside)) }
    .panel { right: var(--aside); transition: transform .35s var(--ease), opacity .2s }
    .panel:not(.in) { opacity: 0; pointer-events: none }
    .shelf { -webkit-mask: linear-gradient(270deg, transparent, #000 64px) }
  }`;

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
 * The first line of the side menu says whose it is, and opens a menu of its own in the same place. "account" has who(), which answers
 * { name, picture, all: [{ id, name, picture, on }] }, change(person), and a menu of [id, name, icon, address or function].
 */
function vibecastAccount({ el, icon, face, rail, account, signedIn, connect, repaint, keep, hide }) {
  const line = (id, name, mark, does) => ({ id, name, does, e: el('div', 'item', mark, el('span', '', name)) });
  const first = line('account', 'Account', icon(face)), lines = account.menu.map(([id, name, d, does]) => line(id, name, icon(d), does));
  let people = [], asked = false, sure = false;
  const a = {
    first, lines, inside: false,
    shown: () => [first, ...people, ...lines],
    paint(chosen) {
      load();
      if (chosen?.id !== 'logout' || !a.inside) sure = false;
      for (const m of lines) if (m.id === 'logout') m.e.lastChild.textContent = sure ? 'Sure? Log out' : m.name;
    },
    /** True when the line was one of these. */
    press(m) {
      if (m === first) { a.inside = !a.inside; repaint(a.inside ? 1 : 0); }
      else if (m?.person?.on) { a.inside = false; repaint(0); }
      else if (m?.person) {
        m.e.querySelector('small').textContent = 'Changing…';
        keep(true);
        // When it does not work from here, the site itself gets the screen.
        Promise.resolve().then(() => account.change(m.person)).catch(e => { console.warn('VibeCast', e); hide(); });
      } else if (m?.id === 'logout' && !sure) { sure = true; repaint(); }
      else if (m?.does) { keep(); if (typeof m.does === 'function') m.does(); else location.href = m.does; }
      else return false;
      return true;
    },
  };
  async function load() {
    if (asked || !signedIn()) return;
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
    } catch (e) { console.warn('VibeCast', e); }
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
 * Leaves a film for the page it was started from, past any other films in between, such as the next episode or the channel a raid led to.
 * The browser's own Back would stop at those, and passes over pages that were opened without a click.
 * Gives back whether the page itself stays, so that nothing has to cover its loading.
 */
function vibecastWayBack(isFilm, home) {
  const at = window.navigation?.currentEntry?.index ?? 0;
  const start = at > 0 && navigation.entries().slice(0, at).findLast(e => e.url && !isFilm(new URL(e.url).pathname));
  if (!start) { location.assign(home); return false; }
  const { committed, finished } = navigation.traverseTo(start.key);
  for (const p of [committed, finished]) p?.catch(() => {});
  setTimeout(() => { if (isFilm(location.pathname)) location.assign(home); }, 2500); // It did not go.
  return start.sameDocument;
}

/** Whether the service can be reached. Loading a page without that would end on an error page of the browser. */
const vibecastReachable = async url => { try { await fetch(url, { cache: 'no-store', signal: AbortSignal.timeout(8000) }); return true; } catch { return false; } };

/** The picture over a film that has begun goes up like the curtain of a theatre. Gives back what ends that early. */
function vibecastCurtain(host, all, stage, done) {
  let over = false;
  for (const e of [host, all]) e.classList.add('cover');
  stage.classList.add('on');
  stage.style.borderRadius = '0px';
  host.style.pointerEvents = 'none';
  const up = stage.animate([{ transform: 'translateY(0)' }, { transform: 'translateY(-100%)' }], { duration: 540, easing: 'cubic-bezier(.65, 0, .35, 1)', fill: 'forwards' });
  const end = () => {
    if (over) return;
    over = true;
    done();
    stage.classList.remove('on');
    for (const e of [host, all]) e.classList.remove('cover');
    host.style.pointerEvents = '';
    up.cancel();
  };
  up.onfinish = end;
  setTimeout(end, 800); // Also when the page is too busy to say so.
  return end;
}
