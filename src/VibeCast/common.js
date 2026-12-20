// What every service's living-room screen has: its logo above the home page, and at the left who is signed in, with a menu of its own
// for changing the profile, the settings and logging out. Used by tv.js and youtube.js.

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
