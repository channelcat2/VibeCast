(() => {
const IDS = { chainsaw: 'GVDHX8QNW', frieren: 'GG5H5XQX4', spy: 'G4PH0WXVJ', haikyu: 'GY8VM8MWY', camp: 'GRWEW95KR', gate: 'GYWE7W5GY' };
const NF = { stranger: 80057281, bridgerton: 80232398, kpop: 81498621, planet: 80049832 };
const pass = JSON.parse(sessionStorage.getItem('vibecast-pass')) || {}, h = { authorization: 'Bearer ' + pass.token };
const get = async p => (await (await fetch(`/content/v2/${p}?locale=en-US`, { headers: h })).json()).data;
const shows = window.__shows = {};
const art = (o, k, w) => o.images_localized?.[k]?.url.replace('{:param}', `${k === 'hero_background' ? 'trim=border,' : ''}fit=contain,format=auto,quality=85,width=${w}`);
const pic = (o, k, w) => { const all = o.images?.[k]?.[0] || []; return (all.find(i => i.width >= w) || all.at(-1))?.source; };

// ---- Colours out of the artwork ----
const toHsl = (r, g, b) => { r /= 255; g /= 255; b /= 255; const x = Math.max(r, g, b), n = Math.min(r, g, b), l = (x + n) / 2, d = x - n, s = d ? d / (1 - Math.abs(2 * l - 1)) : 0; let H = 0; if (d) H = x === r ? ((g - b) / d + 6) % 6 : x === g ? (b - r) / d + 2 : (r - g) / d + 4; return [H * 60, s, l]; };
async function palette(...srcs) {
  const both = await Promise.all(srcs.map(async src => { const i = new Image(); i.crossOrigin = 'anonymous'; i.src = src + (/nflxso/.test(src) ? '&vc=1' : ''); await i.decode(); return i; }));
  const c = document.createElement('canvas'); c.width = 96; c.height = 108; const g = c.getContext('2d', { willReadFrequently: true }); both.forEach((i, n) => g.drawImage(i, 0, n * 54, 96, 54));
  const d = g.getImageData(0, 0, 96, 108).data, bins = Array.from({ length: 24 }, () => ({ w: 0, s: 0, l: 0, x: 0, y: 0 })); let grey = 0, light = 0, n = 0;
  for (let k = 0; k < d.length; k += 4) { const [H, s, l] = toHsl(d[k], d[k + 1], d[k + 2]); light += l; n++; const v = s * (1 - Math.abs(2 * l - 1)), w = v * v * s; if (v < .15) { grey++; continue; } const b = bins[Math.floor(H / 15) % 24]; b.w += w; b.s += s * w; b.l += l * w; b.x += Math.cos(H * Math.PI / 180) * w; b.y += Math.sin(H * Math.PI / 180) * w; }
  const all = bins.filter(b => b.w > 0).map(b => ({ w: b.w, h: (Math.atan2(b.y, b.x) * 180 / Math.PI + 360) % 360, s: b.s / b.w, l: b.l / b.w })).sort((a, b) => b.w - a.w);
  const far = (a, b) => { const d = Math.abs(a - b) % 360; return Math.min(d, 360 - d); };
  const first = all[0] || { h: 20, s: .1, l: .5 }, second = all.find(b => far(b.h, first.h) > 75 && b.w > first.w * .04) || { ...first, h: (first.h + 180) % 360 };
  return { first, second, grey: grey / n, light: light / n, all: all.slice(0, 5) };
}
// The kind of scene comes from the genres, most telling first.
const moodOf = c => [['nature', 'dust'], ['music', 'confetti'], ['sports', 'speed'], ['sci-fi', 'dust'], ['supernatural', 'embers'], ['horror', 'embers'], ['romance', 'petals'], ['fantasy', 'snow'], ['comedy', 'confetti'], ['action', 'embers'], ['drama', 'snow']].find(([g]) => c.includes(g))?.[1] || 'snow';
async function netflix(key) {
  const d = new DOMParser().parseFromString(await (await fetch('/title/' + NF[key])).text(), 'text/html'), ld = JSON.parse(d.querySelector('script[type="application/ld+json"]').textContent), film = ld['@type'] === 'Movie';
  const hero = [...d.querySelectorAll('[data-uia="hero"] img')].map(i => i.src), kinds = d.querySelector('[data-uia="more-details"]').textContent.split('Genres')[1].split('This show is')[0], meta = [...d.querySelector('[data-uia="metadata"]').querySelectorAll('li, span')].filter(e => !e.children.length).map(e => e.textContent.replace(/[\u2068\u2069]/g, '').trim()).filter(t => t && t.length < 22 && !/:$/.test(t));
  const thumb = (src, title, description, min, n) => ({ images: { thumbnail: [[{ width: 9999, source: src }]] }, title, description, duration_ms: min * 60000, episode: n });
  const eps = film ? [thumb(hero[0], 'Play', 'Play from the beginning', 0, ''), ...[...d.querySelectorAll('[data-uia="more-like-this"] [data-uia^="titleId-"]')].map(e => thumb(e.querySelector('span')?.getAttribute('style').match(/url\((.*?)\)/)?.[1], e.textContent, '', 0, ''))]
    : [...d.querySelectorAll('[data-uia="episode-card"]')].map(e => { const [, n, t] = e.querySelector('[data-uia="episode-title"]').textContent.match(/^(\d+)\. (.*)/), m = e.querySelector('span').textContent.match(/(?:(\d+)h)?\s*(?:(\d+)m)?/); return thumb(e.querySelector('img').src, t, e.querySelector('div > p:not([data-uia])')?.textContent, +(m[1] || 0) * 60 + +(m[2] || 0), n); });
  const cats = Object.entries({ horror: /Horror/, romance: /Romantic/, music: /Music|Kids/, nature: /Nature/, 'sci-fi': /Sci-Fi/ }).filter(([, x]) => x.test(kinds)).map(([k]) => k);
  return shows[key] = { key, title: ld.name, words: ld.description, eps, film, now: film ? 0 : 3, season: film ? 'Watch' : 'Season 1', cats, mood: moodOf(cats), colours: await palette(hero[0]), facts: [...new Set(meta)].slice(0, 4), hero: hero[0], logo: hero[2] };
}
async function load(key) {
  if (shows[key]) return shows[key];
  if (NF[key]) return netflix(key);
  const id = IDS[key], [[o], seasons, cats] = await Promise.all([get('cms/objects/' + id), get(`cms/series/${id}/seasons`), get0(id)]);
  const eps = await get(`cms/seasons/${seasons[0].id}/episodes`), m = o.series_metadata;
  return shows[key] = { key, o, title: o.title, words: o.description, eps, season: seasons[0].title, cats, mood: moodOf(cats), colours: await palette(pic(o, 'poster_wide', 600), pic(o, 'poster_tall', 240)),
    facts: ['★ ' + o.rating?.average, m.series_launch_year, m.season_count + (m.season_count === 1 ? ' season' : ' seasons'), m.maturity_ratings?.[0], m.tenant_categories?.slice(0, 2).join(', ')].filter(Boolean),
    hero: art(o, 'hero_background', 1920), wide: art(o, 'ultra_wide', 2200), tall: art(o, 'ultra_tall', 1000), logo: art(o, 'ultra_logo', 900) };
}
const get0 = async id => (await (await fetch(`/content/v2/discover/categories?guid=${id}&locale=en-US`, { headers: h })).json()).data.map(c => c.id);

const el = (tag, cls, ...x) => { const e = document.createElement(tag); if (cls) e.className = cls; e.append(...x); return e; };
const img = (src, cls) => { const i = el('img', cls); i.src = src || ''; return i; };
const hsl = (h, s, l, a = 1) => `hsl(${h.toFixed(0)} ${(s * 100).toFixed(0)}% ${(l * 100).toFixed(0)}% / ${a})`;

const RAIL = ['M11 4a7 7 0 1 0 0 14a7 7 0 0 0 0-14M16 16l5 5', 'M4 11l8-7l8 7v9h-5v-6h-6v6H4z', 'M6 4h12v16l-6-4.5L6 20z', 'M4 5v5h5M4.5 10a8 8 0 1 1-.4 4M12 8v5l3 2', 'M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z', 'M4 6h16M4 12h16M4 18h16'];
const CSS = `
* { box-sizing: border-box; margin: 0 }
.page { position: absolute; left: 0; top: 0; width: 1600px; height: 900px; transform-origin: 0 0; overflow: hidden; color: #f3f4f6; font: 20px/1.3 "Segoe UI Variable Display", "Segoe UI", sans-serif; background: #0b0d10 }
.page > * { position: absolute }
.rail { left: 38px; top: 0; bottom: 0; display: flex; flex-direction: column; justify-content: center; gap: 40px; color: var(--railc, #d5d9e0); z-index: 9 }
.rail svg { width: 26px; height: 26px; fill: none; stroke: currentColor; stroke-width: 2; stroke-linecap: round; stroke-linejoin: round }
.logo { object-fit: contain; object-position: left bottom }
.facts { font-weight: 600; font-size: 19px }
.story { display: -webkit-box; -webkit-line-clamp: 3; -webkit-box-orient: vertical; overflow: hidden; line-height: 1.42; font-size: 20px }
.head { font-size: 25px; font-weight: 600 } .head i { font-style: normal; font-size: 19px; font-weight: 500; opacity: .75; margin-left: 18px }
.track { left: 132px } .card { position: absolute; top: 0 }
.shot { position: relative; overflow: hidden; background: #1c2027 } .shot > img { width: 100%; height: 100%; object-fit: cover; display: block }
.done:not(.on) .shot > img { opacity: .5 }
.len { position: absolute; right: 10px; bottom: 12px; padding: 1px 8px; border-radius: 6px; background: #000c; font-size: 16px; font-weight: 600 }
.bar { position: absolute; left: 0; bottom: 0; height: 6px; width: 100%; background: #ffffff59 } .bar::before { content: ""; position: absolute; left: 0; top: 0; bottom: 0; width: 42%; background: var(--a) }
.tick { position: absolute; right: 10px; top: 10px; width: 32px; height: 32px; border-radius: 50%; background: #f3f4f6; box-shadow: 0 2px 10px #0009 }
.tick::after { content: ""; position: absolute; left: 11.5px; top: 6px; width: 7px; height: 14px; border: solid #111; border-width: 0 3px 3px 0; transform: rotate(45deg) }
.next { position: absolute; left: 12px; top: 12px; padding: 3px 12px; border-radius: 7px; background: #f3f4f6; color: #111; font-size: 18px; font-weight: 700 }
.t { font-weight: 600; font-size: 19px; margin-top: 10px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis } .on .t { font-size: 24px }
.a { font-size: 16px; opacity: .8; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; margin-top: 2px } .on .a { font-size: 18px } .a b { font-weight: 600; opacity: 1 }
.w { font-size: 17px; line-height: 1.35; opacity: .85; margin-top: 5px; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden }
canvas { -webkit-mask: linear-gradient(90deg, #0006 25%, #000 50%); inset: 0; width: 1600px; height: 900px; pointer-events: none }
`;
let NOW = 3, FILM = false;
function card(e, i, w, on, o = {}) {
  const done = i < NOW, next = i === NOW && !FILM, s = el('div', 'shot', img(pic(e, 'thumbnail', on ? 1200 : 640)));
  s.style.cssText = `width:${w}px;height:${w * 9 / 16}px`;
  if (e.duration_ms) s.append(el('div', 'len', Math.round(e.duration_ms / 60000) + ' min'));
  if (done) s.append(el('div', 'tick')); if (next) s.append(el('div', 'bar'), el('div', 'next', 'Continue'));
  const about = el('div', 'a'); const st = done ? 'Watched' : next ? '14 min left' : ''; if (st) about.append(el('b', '', st), ' · '); about.append(FILM ? (i ? 'More like this' : e.description) : 'Episode ' + e.episode);
  const c = el('div', 'card' + (done ? ' done' : '') + (on ? ' on' : ''), s, el('div', 't', e.title), about); c.style.width = w + 'px';
  if (on && o.words !== false) c.append(el('div', 'w', e.description)); return c;
}
/** The usual row, with the chosen card large and the one before it still in sight. */
function row(s, y, o = {}) {
  const { small = 250, big = 480, gap = 22, at = NOW, from = Math.max(0, at - 1), n = 6, lift = 0 } = o, box = el('div', 'track'); box.style.top = y + 'px'; let x = 0;
  for (let i = from; i < Math.min(s.eps.length, from + n); i++) { const on = i === at, w = on ? big : small, c = card(s.eps[i], i, w, on, o); c.style.left = x + 'px'; if (!on) c.style.top = lift + 'px'; box.append(c); x += w + gap; }
  return box;
}
const head = (s, y) => { const e = el('div', 'head', s.season, el('i', '', FILM ? '' : `${NOW} of ${s.eps.length} watched`)); e.style.cssText = `left:132px;top:${y}px`; return e; };
const rail = () => { const r = el('div', 'rail'); r.innerHTML = RAIL.map(d => `<svg viewBox="0 0 24 24"><path d="${d}"/></svg>`).join(''); return r; };

// ---- Scenes: small things that move, by mood ----
function scene(canvas, mood, c, t0, still) {
  const g = canvas.getContext('2d'); canvas.width = 1600; canvas.height = 900; let seed = 7; const rnd = () => (seed = seed * 16807 % 2147483647) / 2147483647;
  const P = Array.from({ length: { embers: 150, snow: 130, dust: 120, petals: 60, confetti: 90, speed: 70, signal: 60 }[mood] }, () => ({ x: rnd(), y: rnd(), z: .25 + rnd() ** 2 * .75, p: rnd() * 6.283, v: .5 + rnd() }));
  const A = c.first.h, B = c.second.h, mod = (a, b) => ((a % b) + b) % b;
  return t => { g.clearRect(0, 0, 1600, 900); g.globalCompositeOperation = mood === 'confetti' || mood === 'petals' ? 'source-over' : 'lighter';
    for (const q of P) {
      if (mood === 'embers') { const y = mod(q.y - t * .05 * q.v * (.5 + q.z), 1.1) * 900 - 40, x = q.x * 1600 + Math.sin(t * .7 * q.v + q.p) * 40 * q.z, r = 1 + q.z * 3.2, a = (.45 + .4 * Math.sin(t * 3 * q.v + q.p)) * Math.min(1, y / 300); g.fillStyle = `hsl(${A < 60 || A > 330 ? A : 18} 100% 60% / ${Math.max(0, a)})`; g.shadowColor = `hsl(${A < 60 || A > 330 ? A : 18} 100% 50%)`; g.shadowBlur = 14 * q.z; g.beginPath(); g.ellipse(x, y, r, r * 1.6, Math.sin(t + q.p) * .6, 0, 7); g.fill(); }
      else if (mood === 'dust') { const x = mod(q.x + t * .006 * q.v, 1) * 1600, y = mod(q.y - t * .008 * q.z, 1) * 900 + Math.sin(t * .4 + q.p) * 14, r = 1 + q.z ** 3 * 5; g.fillStyle = `hsl(${A} 80% 82% / ${.2 + .35 * Math.abs(Math.sin(t * .6 * q.v + q.p))})`; g.beginPath(); g.arc(x, y, r, 0, 7); g.fill(); }
      else if (mood === 'petals') { const y = mod(q.y + t * .03 * q.v, 1.1) * 960 - 40, x = mod(q.x + t * .02 * q.v, 1.1) * 1700 - 60 + Math.sin(t * .8 * q.v + q.p) * 40, r = 7 + q.z * 11; g.save(); g.translate(x, y); g.rotate(q.p + t * .5 * q.v); g.scale(1, .45 + .4 * Math.abs(Math.sin(t * q.v + q.p))); g.fillStyle = `hsl(${338 + q.v * 10} 75% ${78 + q.z * 8}% / ${.4 + q.z * .4})`; g.beginPath(); g.moveTo(0, -r); g.bezierCurveTo(r, -r * .6, r * .8, r * .7, 0, r); g.bezierCurveTo(-r * .8, r * .7, -r, -r * .6, 0, -r); g.fill(); g.restore(); }
      else if (mood === 'snow') { const y = mod(q.y + t * .025 * q.v * (.4 + q.z), 1.1) * 960 - 40, x = mod(q.x + t * .008 * q.z, 1.05) * 1640 - 20 + Math.sin(t * .5 * q.v + q.p) * 26, r = 1.2 + q.z ** 3 * 13, a = q.z > .8 ? .18 : .7; const f = g.createRadialGradient(x, y, 0, x, y, r); f.addColorStop(0, `hsl(${A} 80% 95% / ${a})`); f.addColorStop(.55, `hsl(${A} 80% 90% / ${a * .7})`); f.addColorStop(1, `hsl(${A} 80% 88% / 0)`); g.fillStyle = f; g.fillRect(x - r, y - r, r * 2, r * 2); }
      else if (mood === 'confetti') { const y = mod(q.y + t * .035 * q.v, 1.1) * 960 - 40, x = q.x * 1600 + Math.sin(t * q.v + q.p) * 30, w = 6 + q.z * 9; g.save(); g.translate(x, y); g.rotate(q.p + t * q.v * .8); g.scale(1, Math.cos(t * 2 * q.v + q.p)); g.fillStyle = `hsl(${[A, B, 350, 45][Math.floor(q.p * 9) % 4]} 65% 68% / .7)`; if (q.p > 3.4) { g.beginPath(); for (let k = 0; k < 10; k++) { const R = k % 2 ? w * .4 : w; g.lineTo(Math.sin(k * .628) * R, -Math.cos(k * .628) * R); } g.fill(); } else g.fillRect(-w / 2, -w / 3, w, w * .66); g.restore(); }
      else if (mood === 'speed') { const L = 160 + q.z * 520, x = 1700 - mod(q.x + t * (.5 + q.z * .9), 1.4) * 2300, y = q.y * 900 + (x - 800) * -.12; const f = g.createLinearGradient(x, 0, x + L, 0); f.addColorStop(0, `hsl(${A} 100% 88% / ${.1 + q.z * .32})`); f.addColorStop(1, `hsl(${A} 100% 70% / 0)`); g.strokeStyle = f; g.lineWidth = 1 + q.z * 4; g.beginPath(); g.moveTo(x, y); g.lineTo(x + L, y - L * .12); g.stroke(); }
    } };
}

const LOOKS = {
  art(p, s, c) {
    p.append(Object.assign(img(s.hero, 'bg')), el('div', 'veil'), Object.assign(img(s.logo, 'logo')), el('div', 'facts', s.facts.join('  ·  ')), el('div', 'story', s.words), head(s, 512), row(s, 556, { small: 270, big: 400, lift: 0, words: false }));
    return `.bg { left: 0; top: 0; width: 1600px; max-height: 900px; object-fit: cover; -webkit-mask: linear-gradient(#000 80%, transparent) } .veil { inset: 0; background: linear-gradient(90deg, ${hsl(c.h, c.ds, .07, .94)} 8%, ${hsl(c.h, c.ds, .08, .72)} 34%, transparent 62%), linear-gradient(0deg, ${hsl(c.h, c.ds, .06)} 12%, ${hsl(c.h, c.ds, .07, .82)} 40%, transparent 66%) }
      .logo { left: 132px; top: 62px; width: 520px; height: 210px } .facts { left: 132px; top: 296px; color: ${hsl(c.h, .8, .8)} } .story { left: 132px; top: 332px; width: 660px }
      .shot { border-radius: 14px } .on .shot { box-shadow: 0 0 0 4px var(--a), 0 18px 60px ${hsl(c.h, .9, .4, .5)} }`;
  },
  scene(p, s, c, t) {
    const cv = el('canvas'); LOOKS.art(p, s, c); p.querySelector('.veil').after(cv); const draw = scene(cv, s.mood, s.colours, t); draw(t); p.draw = draw;
    return LOOKS.art(el('div'), s, c) + `.bg { transform: scale(${1.04 + .02 * Math.sin(t * .35)}) translate(${Math.sin(t * .28) * 14}px, ${Math.cos(t * .22) * 8}px) } .logo { filter: drop-shadow(0 0 ${22 + 8 * Math.sin(t)}px ${hsl(c.h, .9, .55, .75)}) }`;
  },
  poster(p, s, c) {
    p.append(el('div', 'shape'), el('div', 'cut', img(s.hero)), el('div', 'line'), el('div', 'num', String(s.eps[NOW].episode)), Object.assign(img(s.logo, 'logo')), el('div', 'facts', s.facts.join('  ·  ')), el('div', 'story', s.words), head(s, 512), row(s, 556, { small: 270, big: 400, words: false, lift: 0 }));
    const H = c.h, dark = hsl(H, Math.max(.45, c.ds), .16), mid = hsl(H, Math.min(.85, c.s + .1), .3);
    return `.page { background: ${dark} } .shape { left: -100px; top: 0; width: 1100px; height: 900px; background: ${mid}; clip-path: polygon(0 0, 100% 0, 62% 100%, 0 100%) }
      .cut { right: 0; top: 0; width: 980px; height: 540px; clip-path: polygon(23% 0, 100% 0, 100% 100%, 0 100%); overflow: hidden } .cut img { position: absolute; right: 0; top: 0; width: 100%; height: 100%; object-fit: cover; object-position: 82% 50% }
      .line { right: 0; top: 0; width: 1010px; height: 540px; background: ${hsl(c.h2, .7, .62)}; clip-path: polygon(22.3% 0, 25.2% 0, 3% 100%, 0 100%) }
      .num { right: 30px; bottom: -120px; font: 900 520px/1 "Segoe UI Black", "Segoe UI"; color: transparent; -webkit-text-stroke: 4px ${hsl(H, .7, .55, .35)} }
      .logo { left: 132px; top: 56px; width: 480px; height: 200px } .facts { left: 132px; top: 284px; padding: 6px 14px; background: ${hsl(c.h2, .7, .62)}; color: #111 } .story { left: 132px; top: 338px; width: 500px; font-size: 19px }
      .head { text-transform: uppercase; letter-spacing: .04em; font-weight: 800 } .shot { border-radius: 0 } .on .shot { box-shadow: 0 0 0 5px #fff, 12px 12px 0 5px ${hsl(c.h2, .7, .62)} } .on .t { margin-top: 26px } .page { --a: ${hsl(c.h2, .7, .62)} }`;
  },
  manga(p, s, c) {
    const lines = el('canvas'); lines.width = 1600; lines.height = 900; const g = lines.getContext('2d'); let k = 5; const r = () => (k = k * 16807 % 2147483647) / 2147483647;
    for (let i = 0; i < 230; i++) { const a = r() * 6.283, d = 420 + r() * 200, w = .002 + r() * .008; g.fillStyle = '#111'; g.beginPath(); g.moveTo(1130 + Math.cos(a) * d, 250 + Math.sin(a) * d * .62); g.lineTo(1130 + Math.cos(a - w) * 1900, 250 + Math.sin(a - w) * 1900); g.lineTo(1130 + Math.cos(a + w) * 1900, 250 + Math.sin(a + w) * 1900); g.fill(); }
    const panel = (i, x, y, w, h, clip) => { const e = s.eps[i], on = i === NOW, done = i < NOW, q = el('div', 'panel' + (on ? ' on' : '') + (done ? ' done' : ''), el('div', 'ink')); const sh = el('div', 'pic', img(pic(e, 'thumbnail', on ? 1200 : 640))); q.append(sh, el('div', 'n', String(e.episode)));
      if (done) q.append(el('div', 'tick')); if (on && !FILM) q.append(el('div', 'next', 'Continue')); q.append(el('div', 'cap', el('b', '', e.title), el('span', '', (done ? 'Watched' : FILM ? (on ? 'from the beginning' : '') : on ? '14 min left' : Math.round(e.duration_ms / 60000) + ' min')))); if (on && !FILM) q.append(el('div', 'bar')); q.style.cssText = `left:${x}px;top:${y}px;width:${w}px;height:${h}px;--clip:${clip}`; return q; };
    const top = el('div', 'top', lines, img(s.hero, 'bg'), el('div', 'dots'));
    p.append(top, el('div', 'plate', img(s.logo, 'logo')), el('div', 'say', el('div', 'facts', s.facts.join('  ·  ')), el('div', 'story', s.words)), head(s, 452),
      ...FILM ? [panel(0, 118, 498, 640, 378, 'polygon(0 0, 100% 0, 95% 100%, 0 100%)'), panel(1, 754, 498, 400, 184, 'polygon(0 0, 100% 0, 97% 100%, 0 100%)'), panel(2, 1160, 498, 418, 184, 'polygon(0 0, 100% 0, 100% 100%, 0 100%)'), panel(3, 732, 692, 420, 184, 'polygon(0 0, 100% 0, 97% 100%, 0 100%)'), panel(4, 1158, 692, 420, 184, 'polygon(0 0, 100% 0, 100% 100%, 0 100%)')] : [
      panel(0, 118, 498, 300, 178, 'polygon(0 0, 100% 0, 92% 100%, 0 100%)'), panel(1, 410, 498, 300, 178, 'polygon(8% 0, 100% 0, 96% 100%, 0 100%)'), panel(2, 118, 692, 592, 184, 'polygon(0 0, 98% 0, 100% 100%, 0 100%)'),
      panel(3, 722, 498, 520, 378, 'polygon(0 0, 100% 0, 94% 100%, 2% 100%)'), panel(4, 1238, 498, 340, 178, 'polygon(2.500% 0, 100% 0, 100% 100%, 0 92%)'), panel(5, 1222, 678, 356, 198, 'polygon(3% 0, 100% 8%, 100% 100%, 0 100%)')]);
    return `.page { background: #f4f1ea; color: #111; --railc: #111; --a: ${hsl(c.h, Math.max(.75, c.s), .5)} } .top { left: 0; top: 0; width: 1600px; height: 440px; overflow: hidden; border-bottom: 6px solid #111 } .top > * { position: absolute; left: 0; top: 0 }
      .top .bg { left: 480px; top: 0; width: 1120px; height: 434px; object-fit: cover; object-position: 75% 30%; filter: grayscale(1) contrast(1.35); -webkit-mask: linear-gradient(90deg, transparent, #000 38%) } .dots { inset: 0; background: ${hsl(c.h, Math.max(.75, c.s), .55)}; mix-blend-mode: multiply; -webkit-mask: linear-gradient(100deg, transparent 42%, #000 95%) }
      .plate { left: 118px; top: 34px; width: 470px; height: 176px; background: #111; padding: 22px 28px; transform: skewX(-5deg) } .plate .logo { width: 100%; height: 100%; object-position: center; transform: skewX(5deg) }
      .say { left: 118px; top: 230px; width: 560px; background: #fff; border: 4px solid #111; border-radius: 26px; padding: 16px 24px } .say .story { font-size: 18px; margin-top: 6px } .head { font-weight: 800 }
      .panel { position: absolute } .ink { position: absolute; inset: 0; background: #111; clip-path: var(--clip) } .pic { position: absolute; inset: 5px; clip-path: var(--clip); overflow: hidden; background: #fff } .pic img { width: 100%; height: 100%; object-fit: cover; filter: grayscale(1) contrast(1.25) } .on .pic img { filter: none } .on .ink { inset: -7px; background: var(--a) } .done .pic img { opacity: .45 }
      .n { position: absolute; left: 18px; bottom: 40px; font: 900 54px/1 "Segoe UI Black"; color: #fff; -webkit-text-stroke: 7px #111; paint-order: stroke fill } .on .n { font-size: 90px } .panel .tick { right: 34px } .panel .next { left: 24px } .panel .bar { left: 14px; right: 36px; width: auto; bottom: 5px }
      .cap { position: absolute; left: 14px; bottom: 12px; max-width: 84%; background: #fff; border: 3px solid #111; padding: 2px 10px; font-size: 16px; display: flex; gap: 10px } .cap b { white-space: nowrap; overflow: hidden; text-overflow: ellipsis } .cap span { white-space: nowrap; font-weight: 600; color: #444 } .on .cap { font-size: 21px }`;
  },
  split(p, s, c) {
    const list = el('div', 'list'); s.eps.slice(Math.max(0, NOW - 2), NOW + 5).forEach((e, j) => { const i = Math.max(0, NOW - 2) + j, on = i === NOW, r = el('div', 'line' + (on ? ' on' : '') + (i < NOW ? ' done' : ''), el('div', 'n', String(e.episode))); const sh = el('div', 'shot', img(pic(e, 'thumbnail', 640))); if (i < NOW) sh.append(el('div', 'tick')); if (on && !FILM) sh.append(el('div', 'bar'));
      const x = el('div', 'x', el('div', 't', e.title), el('div', 'a', el('b', '', i < NOW ? 'Watched' : FILM ? (on ? '' : 'More like this') : on ? 'Continue · 14 min left' : Math.round(e.duration_ms / 60000) + ' min'))); if (on) x.append(el('div', 'w', e.description)); r.append(sh, x); list.append(r); });
    p.append(img(s.hero, 'bg'), el('div', 'veil'), Object.assign(img(s.logo, 'logo')), el('div', 'facts', s.facts.join('  ·  ')), head(s, 226), list);
    return `.bg { left: 560px; top: 0; width: 1040px; height: 900px; object-fit: cover; object-position: 78% 50% } .veil { inset: 0; background: linear-gradient(90deg, ${hsl(c.h, c.ds, .09)} 46%, ${hsl(c.h, c.ds, .09, .82)} 58%, transparent 80%) }
      .logo { left: 132px; top: 36px; width: 400px; height: 130px } .facts { left: 132px; top: 180px; color: ${hsl(c.h, .8, .8)} } .head { top: 226px }
      .list { left: 116px; top: 272px; width: 860px } .line { display: flex; align-items: center; gap: 20px; padding: 7px 16px; border-radius: 14px } .line .n { width: 44px; text-align: center; font-size: 26px; font-weight: 700; color: ${hsl(c.h, .7, .72)} } .line .shot { width: 124px; height: 70px; border-radius: 8px; flex: none } .line .x { min-width: 0 } .line .t { margin-top: 0 } .line .tick { transform: scale(.75); right: 4px; top: 4px }
      .line.on { background: linear-gradient(90deg, ${hsl(c.h, .6, .3)}, ${hsl(c.h, .6, .2, .5)}); box-shadow: 0 0 0 4px var(--a); padding: 14px 16px; margin: 8px 0 } .line.on .shot { width: 270px; height: 152px } .line.on .n { font-size: 44px; color: #fff }`;
  },
};
window.__mock = async (key, look, t = 0, o = {}) => {
  window.__ok = 0; const s = await load(key); NOW = s.now ?? 3; FILM = !!s.film; const q = s.colours.first, c = { h: q.h, s: q.s, h2: s.colours.second.h, ds: Math.min(.6, q.s) };
  let host = window.__mhost; if (!host) { host = window.__mhost = document.createElement('div'); host.setAttribute('popover', 'manual'); host.style.cssText = 'position:fixed;inset:0;width:100vw;height:100vh;max-width:none;max-height:none;margin:0;padding:0;border:0;background:#000;overflow:hidden'; host.attachShadow({ mode: 'open' }); document.documentElement.append(host); host.showPopover(); }
  const p = el('div', 'page'), st = el('style'), k = Math.min(innerWidth / 1600, innerHeight / 900); const css = LOOKS[look](p, s, c, t); p.append(rail());
  p.t = tt => { p.draw?.(tt); const b = p.querySelector('.bg'); if (b) b.style.transform = `scale(${1.05 + .03 * Math.sin(tt * 6.2832 / 6)}) translate(${Math.sin(tt * 6.2832 / 6) * 16}px, 0)`; };
  if (o.into) { const w = el('div'); w.attachShadow({ mode: 'open' }); w.style.cssText = `position:absolute;overflow:hidden;left:${o.x * k * 800}px;top:${o.y * k * 450}px;width:${k * 800}px;height:${k * 450}px`; st.textContent = CSS + `.page { --a: ${hsl(c.h, Math.max(.75, c.s), .58)} }` + css; p.style.transform = `scale(${k / 2})`; w.shadowRoot.append(st, p); host.shadowRoot.append(w); await Promise.all([...p.querySelectorAll('img')].map(i => i.decode().catch(() => {}))); return p; }
  st.textContent = CSS + `.page { --a: ${hsl(c.h, Math.max(.75, c.s), .58)} }` + css; p.style.transform = `scale(${k})`; host.shadowRoot.replaceChildren(st, p);
  await Promise.all([...p.querySelectorAll('img')].map(i => i.decode().catch(() => {}))); await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r))); window.__ok = 1;
};
window.__grid = async (keys, look) => { window.__ok = 0; if (window.__mhost) window.__mhost.shadowRoot.replaceChildren(); window.__all = []; for (let i = 0; i < 4; i++) window.__all.push(await window.__mock(keys[i], look, 0, { into: 1, x: i % 2, y: i >> 1 })); window.__ok = 1; };
window.__at = t => { for (const p of window.__all) p.t(t); };
window.__ready = 1; return JSON.stringify(Object.keys(LOOKS));
})()
