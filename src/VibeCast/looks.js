// The themes for the page of a series or film in Crunchyroll and Netflix. Nothing is made by hand for a title: its colours come out of its
// own artwork, what moves in it from its genres, and the rest from its logo and its large picture. tv.js puts the rows into them.

/** The hue, saturation and lightness of a colour. */
function vibecastHsl(r, g, b) {
  r /= 255; g /= 255; b /= 255;
  const x = Math.max(r, g, b), n = Math.min(r, g, b), l = (x + n) / 2, d = x - n;
  const h = !d ? 0 : x === r ? ((g - b) / d + 6) % 6 : x === g ? (b - r) / d + 2 : (r - g) / d + 4;
  return [h * 60, d ? d / (1 - Math.abs(2 * l - 1)) : 0, l];
}
/** The two colours that say most about some pixels: { h, s, h2 }. The second one is well away from the first. */
function vibecastColours(pixels) {
  const bins = Array.from({ length: 24 }, () => ({ w: 0, s: 0, x: 0, y: 0 }));
  for (let i = 0; i < pixels.length; i += 4) {
    const [h, s, l] = vibecastHsl(pixels[i], pixels[i + 1], pixels[i + 2]), v = s * (1 - Math.abs(2 * l - 1)), w = v * v * s;
    if (v < .15) continue; // Black, white and grey belong to every picture.
    const b = bins[Math.floor(h / 15) % 24], a = h * Math.PI / 180;
    b.w += w; b.s += s * w; b.x += Math.cos(a) * w; b.y += Math.sin(a) * w;
  }
  const all = bins.filter(b => b.w > 0).map(b => ({ w: b.w, h: (Math.atan2(b.y, b.x) * 180 / Math.PI + 360) % 360, s: b.s / b.w })).sort((a, b) => b.w - a.w);
  if (!all.length) return null;
  const far = (a, b) => { const d = Math.abs(a - b) % 360; return Math.min(d, 360 - d); }, first = all[0];
  return { h: first.h, s: first.s, h2: (all.find(b => far(b.h, first.h) > 75 && b.w > first.w * .04) || { h: (first.h + 180) % 360 }).h };
}
/** What moves behind a title, by its genres, the most telling one first. */
const vibecastMood = genres => [['nature', 'dust'], ['music', 'confetti'], ['sports', 'speed'], ['sci-fi', 'dust'], ['supernatural', 'embers'], ['horror', 'embers'], ['romance', 'petals'], ['fantasy', 'snow'], ['comedy', 'confetti'], ['action', 'embers'], ['drama', 'snow']]
  .find(([g]) => genres.includes(g))?.[1] || 'snow';

/** Draws one moment of it. The small soft lights are drawn once and then only copied, so that a 4K screen has little to do. */
function vibecastScene(canvas, mood, { h, h2 }) {
  const g = canvas.getContext('2d'), W = canvas.width, H = canvas.height, k = H / 900;
  let seed = 7;
  const rnd = () => (seed = seed * 16807 % 2147483647) / 2147483647, mod = (a, b) => ((a % b) + b) % b;
  const all = Array.from({ length: { embers: 140, snow: 120, dust: 110, petals: 55, confetti: 80, speed: 60 }[mood] }, () => ({ x: rnd(), y: rnd(), z: .25 + rnd() ** 2 * .75, p: rnd() * 6.283, v: .5 + rnd() }));
  const light = (...stops) => {
    const c = document.createElement('canvas'), n = c.width = c.height = 64, d = c.getContext('2d'), f = d.createRadialGradient(32, 32, 0, 32, 32, 32);
    stops.forEach(([at, colour]) => f.addColorStop(at, colour));
    d.fillStyle = f;
    d.fillRect(0, 0, n, n);
    return c;
  };
  const warm = h < 60 || h > 330 ? h : 18; // Embers glow, whatever the colour of the title.
  const spark = mood === 'embers' ? light([0, `hsl(${warm} 100% 78%)`], [.18, `hsl(${warm} 100% 60%)`], [.4, `hsl(${warm} 100% 50% / .25)`], [1, `hsl(${warm} 100% 50% / 0)`])
    : light([0, `hsl(${h} 80% 95%)`], [.55, `hsl(${h} 80% 88% / .65)`], [1, `hsl(${h} 80% 88% / 0)`]);
  // Fainter at the left, where the words are.
  const veil = x => Math.max(.35, Math.min(1, x / W * 2.6 - .3));
  const dot = (x, y, r, a) => { g.globalAlpha = Math.max(0, a) * veil(x); g.drawImage(spark, x - r, y - r, r * 2, r * 2); };
  return t => {
    g.globalCompositeOperation = 'source-over';
    g.globalAlpha = 1;
    g.clearRect(0, 0, W, H);
    if (mood !== 'confetti' && mood !== 'petals') g.globalCompositeOperation = 'lighter';
    for (const q of all) {
      if (mood === 'embers') {
        const y = mod(q.y - t * .05 * q.v * (.5 + q.z), 1.1) * H - 40;
        dot(q.x * W + Math.sin(t * .7 * q.v + q.p) * 40 * q.z, y, (4 + q.z * 12) * k, (.5 + .4 * Math.sin(t * 3 * q.v + q.p)) * Math.min(1, y / 300));
      } else if (mood === 'dust') {
        dot(mod(q.x + t * .006 * q.v, 1) * W, mod(q.y - t * .008 * q.z, 1) * H + Math.sin(t * .4 + q.p) * 14, (1.5 + q.z ** 3 * 6) * k, .2 + .4 * Math.abs(Math.sin(t * .6 * q.v + q.p)));
      } else if (mood === 'snow') {
        dot(mod(q.x + t * .008 * q.z, 1.05) * W * 1.02 - 20 + Math.sin(t * .5 * q.v + q.p) * 26, mod(q.y + t * .025 * q.v * (.4 + q.z), 1.1) * H * 1.06 - 40, (1.4 + q.z ** 3 * 13) * k, q.z > .8 ? .18 : .75);
      } else if (mood === 'speed') {
        const long = (160 + q.z * 520) * k, x = W * 1.06 - mod(q.x + t * (.5 + q.z * .9), 1.4) * W * 1.44, y = q.y * H - (x - W / 2) * .12, f = g.createLinearGradient(x, 0, x + long, 0);
        f.addColorStop(0, `hsl(${h} 100% 88% / ${.1 + q.z * .32})`);
        f.addColorStop(1, `hsl(${h} 100% 70% / 0)`);
        g.globalAlpha = veil(x + long / 2);
        g.strokeStyle = f;
        g.lineWidth = (1 + q.z * 4) * k;
        g.beginPath(); g.moveTo(x, y); g.lineTo(x + long, y - long * .12); g.stroke();
      } else {
        const petal = mood === 'petals', x = petal ? mod(q.x + t * .02 * q.v, 1.1) * W * 1.06 - 60 + Math.sin(t * .8 * q.v + q.p) * 40 : q.x * W + Math.sin(t * q.v + q.p) * 30, r = (petal ? 7 + q.z * 11 : 6 + q.z * 9) * k;
        g.save();
        g.globalAlpha = veil(x) * (petal ? .4 + q.z * .4 : .7);
        g.translate(x, mod(q.y + t * (petal ? .03 : .035) * q.v, 1.1) * H * 1.06 - 40);
        g.rotate(q.p + t * q.v * (petal ? .5 : .8));
        g.beginPath();
        if (petal) {
          g.scale(1, .45 + .4 * Math.abs(Math.sin(t * q.v + q.p)));
          g.fillStyle = `hsl(${338 + q.v * 10} 75% ${78 + q.z * 8}%)`;
          g.moveTo(0, -r); g.bezierCurveTo(r, -r * .6, r * .8, r * .7, 0, r); g.bezierCurveTo(-r * .8, r * .7, -r, -r * .6, 0, -r);
        } else {
          g.scale(1, Math.cos(t * 2 * q.v + q.p));
          g.fillStyle = `hsl(${[h, h2, 350, 45][Math.floor(q.p * 9) % 4]} 65% 68%)`;
          if (q.p > 3.4) for (let i = 0; i < 10; i++) g.lineTo(Math.sin(i * .628) * (i % 2 ? r * .4 : r), -Math.cos(i * .628) * (i % 2 ? r * .4 : r)); else g.rect(-r / 2, -r / 3, r, r * .66);
        }
        g.fill();
        g.restore();
      }
    }
  };
}

/** The lines of a manga page that run towards what matters. Drawn once. */
function vibecastRays(canvas) {
  const g = canvas.getContext('2d'), W = canvas.width;
  let seed = 5;
  const rnd = () => (seed = seed * 16807 % 2147483647) / 2147483647, x = W * .7, y = 250;
  g.fillStyle = '#111';
  for (let i = 0; i < 230; i++) {
    const a = rnd() * 6.283, d = 420 + rnd() * 200, w = .002 + rnd() * .008;
    g.beginPath();
    g.moveTo(x + Math.cos(a) * d, y + Math.sin(a) * d * .62);
    for (const b of [a - w, a + w]) g.lineTo(x + Math.cos(b) * W * 1.2, y + Math.sin(b) * W * 1.2);
    g.fill();
  }
  g.clearRect(0, 0, vibecastBeside() + 104, canvas.height); // The icons of the menu are there.
}

/**
 * Where the panels of a manga page are, by how far each is from the main one: [x, y, width, height, shape].
 * @param before How many episodes come before the main one, and "after" how many follow.
 */
function vibecastPanels(before, after) {
  const straight = 'polygon(0 0, 100% 0, 97% 100%, 0 100%)', full = 'polygon(0 0, 100% 0, 100% 100%, 0 100%)', main = 'polygon(0 0, 100% 0, 95% 100%, 2% 100%)', p = {};
  if (!before) {
    p[0] = [0, 0, after ? 640 : 1000, 378, 'polygon(0 0, 100% 0, 95% 100%, 0 100%)'];
    Object.assign(p, { 1: [650, 0, 392, 184, straight], 2: [1042, 0, 404, 184, full], 3: [624, 194, 412, 184, straight], 4: [1036, 194, 410, 184, full] });
    return p;
  }
  const x = before > 2 ? 604 : 422;
  if (before === 1) p[-1] = [0, 0, 420, 378, straight];
  if (before === 2) Object.assign(p, { [-2]: [0, 0, 420, 182, straight], [-1]: [0, 194, 420, 184, full] });
  if (before > 2) Object.assign(p, { [-3]: [0, 0, 300, 182, 'polygon(0 0, 100% 0, 92% 100%, 0 100%)'], [-2]: [292, 0, 300, 182, 'polygon(8% 0, 100% 0, 96% 100%, 0 100%)'], [-1]: [0, 194, 592, 184, 'polygon(0 0, 98% 0, 100% 100%, 0 100%)'] });
  const end = after ? before > 2 ? 520 : 650 : 1446 - x;
  p[0] = [x, 0, end, 378, after ? main : 'polygon(0 0, 100% 0, 100% 100%, 1% 100%)'];
  const next = x + end - 4;
  p[1] = after === 1 ? [next, 0, 1446 - next, 378, 'polygon(2% 0, 100% 0, 100% 100%, 0 100%)'] : [next, 0, 1446 - next, 182, 'polygon(2.5% 0, 100% 0, 100% 100%, 0 92%)'];
  p[2] = [next - 16, 180, 1462 - next, 198, 'polygon(3% 0, 100% 8%, 100% 100%, 0 100%)'];
  return p;
}

/**
 * The themes, by the name that is kept in the settings. "first" is where the heading of the season is, and "big" and "small" are the widths of a card.
 * tabs: the seasons that follow stand beside that heading, not below. list: the episodes are below each other. panels: they fill a page.
 */
const vibecastThemes = {
  scene: { big: 400, small: 270, first: 456, under: 131 },
  poster: { big: 400, small: 270, first: 456, under: 131 },
  manga: { big: 520, small: 300, first: 452, under: 0, tabs: true, panels: true, still: true },
  list: { big: 270, small: 124, first: 222, under: 0, tabs: true, list: true, line: 86, more: 98 },
};

/** The page to browse games: the chosen one is shown large above its row, whatever the theme. It has no theme of its own to choose. */
const vibecastBrowse = { big: 400, small: 270, first: 436, under: 26 };

const vibecastThemeLooks = left => {
  const c = (h, s, l, a = 1) => `hsl(var(--${h}) ${s} ${l} / ${a})`, deep = (l, a) => c('h', 'var(--deep)', l, a);
  return `
  .themed { --a: ${c('h', 'var(--strong)', '58%')}; --b: ${c('h2', '70%', '62%')} }
  .themed :is(.glow, .shade, .hero) { display: none }
  .scenery { position: absolute; inset: 0; overflow: hidden; opacity: 0; transition: opacity .45s; pointer-events: none }
  .scenery.in { opacity: 1 }
  .scenery > *, .scenery .frame > * { position: absolute }
  .scenery .frame { inset: 0; left: var(--beside, 0px) }
  .plate { position: absolute; left: var(--beside, 0px); top: 0; width: 1px; height: 1px; pointer-events: none; transition: opacity .3s }
  .plate > *, .plate .mark { position: absolute }
  .plate .mark { left: ${left}px; object-fit: contain; object-position: left bottom; opacity: 0; transition: opacity .35s }
  .plate .mark.in { opacity: 1 }
  .plate .called { left: ${left}px; display: flex; align-items: flex-end; font-size: 50px; font-weight: 700; line-height: 1.08; opacity: 0; transition: opacity .3s }
  .plate .called.in { opacity: 1 }
  .plate .called span { padding-bottom: .16em; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden }
  .plate .facts { left: ${left}px; font-size: 19px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
  .plate .story { left: ${left}px; font-size: 20px; line-height: 1.42; display: -webkit-box; -webkit-line-clamp: 3; -webkit-box-orient: vertical; overflow: hidden }
  .away :is(.scenery, .plate) { opacity: 0 }
  .cover :is(.scenery, .plate), .all:not(.themed) .plate { display: none }
  .themed.cover { background: transparent !important } /* A film can begin under it, on the same page. */
  .same :is(.scenery, .plate, .plate *) { transition: none !important }
  .themed h2 { width: max-content; max-width: 1240px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
  .themed .row.aside .track { pointer-events: none }
  .themed .row.aside h2 { cursor: pointer }
  .themed .row.aside h2[data-count]::after { content: none }
  .themed .row.tab h2 { max-width: 420px }
  .themed h2 { transition: opacity .3s, transform .38s var(--ease) }
  .themed .seen { background: var(--a) }
  .themed .card.on .pic { box-shadow: 0 0 0 4px var(--a), 0 18px 50px #000b }
  .themed .stage.ringed { box-shadow: 0 0 0 var(--ring) var(--a) }
  .themed .number { display: none }

  :is(.look-scene, .look-poster) .card { width: 270px }
  :is(.look-scene, .look-poster) .pic { width: 400px; height: 225px; transform: scale(.675) }
  :is(.look-scene, .look-poster) .words { width: 270px; top: 162px }
  :is(.look-scene, .look-poster) .card.on .pic { transform: none }
  :is(.look-scene, .look-poster) .card.on .words { width: 400px; transform: translateY(73px) }
  .look-scene, .look-list { background: ${deep('6%')} }
  .look-scene .bg { inset: 0; width: 100%; height: 100%; object-fit: cover; object-position: 50% 20%; animation: sway 36s ease-in-out infinite alternate }
  @keyframes sway { from { transform: scale(1.03) translate(-.7%, 0) } 50% { transform: scale(1.06) translate(0, .5%) } to { transform: scale(1.03) translate(.7%, -.3%) } }
  .resting .bg { animation-play-state: paused !important }
  .look-scene .veil { inset: 0; background: linear-gradient(90deg, ${deep('7%', .94)} calc(var(--beside, 0px) + 128px), ${deep('8%', .74)} calc(var(--beside, 0px) + 560px), transparent calc(var(--beside, 0px) + 1000px)), linear-gradient(0deg, ${deep('6%')} 12%, ${deep('7%', .84)} 40%, transparent 68%) }
  .scenery canvas { left: 0; top: 0; width: 100%; height: 100% }
  .look-scene .plate .mark { top: 44px; width: 520px; height: 196px; filter: drop-shadow(0 0 24px ${c('h', '90%', '55%', .6)}) }
  .look-scene .plate .called { top: 44px; width: 700px; height: 196px }
  .look-scene .plate .facts { top: 262px; width: 900px; color: ${c('h', '80%', '82%')} }
  .look-scene .plate .story { top: 298px; width: 680px }
  .look-scene .card.on .pic { box-shadow: 0 0 0 4px var(--a), 0 18px 60px ${c('h', '90%', '40%', .5)} }

  /* A game in Twitch: its box beside its name, and a wall of what is live in it right now. */
  .live .facts::before { content: "LIVE"; display: inline-block; margin-right: 14px; padding: 1px 9px; border-radius: 6px; background: #d8121f; color: #fff; font-size: 16px; line-height: 1.4; font-weight: 700 }
  .plate .art { opacity: 0; transition: opacity .35s }
  .look-scene .plate .art { left: ${left}px; top: 72px; width: 252px; height: 336px; object-fit: cover; border-radius: 16px; box-shadow: 0 0 0 1px #ffffff26, 0 20px 70px ${c('h', '90%', '35%', .7)} }
  .look-scene .plate .art.in { opacity: 1 }
  .plate:not(.game) .art, .themed:not(.look-scene) .art { display: none }
  .look-scene .game :is(.called, .facts, .story) { left: ${left + 288}px }
  .look-scene .game .called { top: 62px; width: 640px; height: 146px; font-size: 56px }
  .look-scene .game .facts { top: 224px; width: 780px }
  .look-scene .game .story { top: 266px; width: 640px; -webkit-line-clamp: 4 }
  .wall { right: -120px; top: -260px; width: 1330px; height: 1150px; display: flex; gap: 18px; transform: rotate(-8deg) }
  .wall div { flex: 1; display: flex; flex-direction: column; gap: 18px; animation: climb 70s linear infinite alternate; will-change: transform }
  .wall div:nth-child(2) { animation-direction: alternate-reverse }
  .wall img { width: 100%; aspect-ratio: 16 / 9; object-fit: cover; border-radius: 12px; background: ${deep('14%')} }
  @keyframes climb { from { transform: translateY(0) } to { transform: translateY(-270px) } }
  .resting .wall div { animation-play-state: paused }
  .walled .veil { background: linear-gradient(90deg, ${deep('7%', .97)} calc(var(--beside, 0px) + 420px), ${deep('8%', .8)} calc(var(--beside, 0px) + 860px), transparent calc(var(--beside, 0px) + 1240px)), linear-gradient(0deg, ${deep('6%')} 22%, ${deep('7%', .8)} 43%, transparent 60%) !important }

  .look-browse { background: ${deep('7%')}; transition: background .5s }
  .look-browse .show { right: 0; top: 0; width: calc(100% - var(--beside, 0px) - 560px); height: 585px; overflow: hidden; -webkit-mask: linear-gradient(90deg, transparent, #000 46%), linear-gradient(0deg, transparent, #000 46%); -webkit-mask-composite: source-in; mask-composite: intersect }
  .look-browse .show img { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover; opacity: 0; transition: opacity .9s }
  .look-browse .show img.in { opacity: 1 }
  .look-browse .tone { inset: 0; background: radial-gradient(120% 90% at 78% 0, ${c('h', '70%', '34%', .28)}, transparent 70%) }
  .look-browse .who { right: 48px; top: 40px; display: flex; align-items: center; gap: 12px; max-width: 520px; padding: 6px 18px 6px 6px; border-radius: 30px; background: #000a; font-size: 18px; font-weight: 600; white-space: nowrap }
  .look-browse .who img { width: 40px; height: 40px; border-radius: 50% }
  .look-browse .frame { right: var(--beside, 0px) }
  .look-browse .plate .called { top: 44px; width: 760px; height: 134px; font-size: 56px }
  .look-browse .plate .facts { top: 196px; width: 820px; color: ${c('h', '80%', '84%')} }
  .look-browse .plate .story { top: 240px; width: 660px; -webkit-line-clamp: 4 }
  .look-browse .row.tall .card.on .words { opacity: 0 }

  .look-poster { background: ${c('h', 'max(45%, var(--deep))', '16%')} }
  .look-poster .frame::before { content: ""; position: absolute; left: calc(-1 * var(--beside, 0px)); top: 0; width: var(--beside, 0px); height: 900px; background: ${c('h', 'min(85%, var(--strong))', '29%')} }
  .look-poster .shape { left: -100px; top: 0; width: 1100px; height: 900px; background: ${c('h', 'min(85%, var(--strong))', '29%')}; clip-path: polygon(0 0, 100% 0, 62% 100%, 0 100%) }
  .look-poster .pane { right: 0; top: 0; width: 980px; height: 500px; clip-path: polygon(23% 0, 100% 0, 100% 100%, 0 100%); overflow: hidden }
  .look-poster .bg { width: 100%; height: 100%; object-fit: cover; object-position: 82% 30% }
  .look-poster .slash { right: 0; top: 0; width: 1010px; height: 500px; background: var(--b); clip-path: polygon(22.3% 0, 25.2% 0, 3% 100%, 0 100%) }
  .look-poster .large { right: 30px; bottom: -120px; font: 900 520px/1 "Segoe UI Black", "Segoe UI", sans-serif; color: transparent; -webkit-text-stroke: 4px ${c('h', '70%', '55%', .35)} }
  .look-poster .plate .mark { top: 40px; width: 480px; height: 192px }
  .look-poster .plate .called { top: 40px; width: 560px; height: 192px }
  .look-poster .plate .facts { top: 250px; max-width: 620px; padding: 5px 14px; background: var(--b); color: #111 }
  .look-poster .plate .story { top: 302px; width: 520px; font-size: 19px }
  .look-poster h2 { text-transform: uppercase; letter-spacing: .04em; font-weight: 800 }
  .look-poster .row:not(.aside) h2 { opacity: 1 }
  .look-poster .pic, .look-poster .marks { border-radius: 0 }
  .look-poster .card.on .pic { box-shadow: 0 0 0 5px #fff, 12px 12px 0 5px var(--b) }
  .look-poster .card.on .words { padding-top: 16px }
  .look-poster .card.on .more { -webkit-line-clamp: 1 }
  .look-poster .seen { background: var(--b) }

  .look-manga { background: #f4f1ea; color: #111; --a: ${c('h', 'var(--strong)', '50%')} }
  .look-manga .top { left: 0; right: 0; top: 0; height: 440px; overflow: hidden; border-bottom: 6px solid #111 }
  .look-manga .top > * { position: absolute; left: 0; top: 0 }
  .look-manga .top canvas { width: 100%; height: 900px }
  .look-manga .top .bg { left: calc(var(--beside, 0px) + 480px); width: calc(100% - var(--beside, 0px) - 480px); height: 434px; object-fit: cover; object-position: 75% 25%; filter: grayscale(1) contrast(1.35); -webkit-mask: linear-gradient(90deg, transparent, #000 38%) }
  .look-manga .tint { inset: 0; background: ${c('h', 'var(--strong)', '55%')}; mix-blend-mode: multiply; -webkit-mask: linear-gradient(100deg, transparent 42%, #000 95%) }
  .look-manga .plate .board { left: ${left}px; top: 34px; width: 470px; height: 176px; background: #111; transform: skewX(-5deg) }
  .look-manga .plate :is(.mark, .called) { left: ${left + 28}px; top: 54px; width: 414px; height: 136px; object-position: center; color: #fff }
  .look-manga .plate .called { align-items: center; font-size: 38px }
  .look-manga .plate .say { left: ${left}px; top: 230px; width: 560px; background: #fff; border: 4px solid #111; border-radius: 26px; padding: 14px 24px }
  .look-manga .plate .say > * { position: static }
  .look-manga .plate .story { font-size: 18px; margin-top: 6px }
  .look-manga .rail:not(.on) :is(.item, .me) { color: #111 }
  .look-manga :is(.rail.on, .length) { color: #f3f4f6 }
  .look-manga .item.on { color: #111 }
  .look-manga h2 { font-weight: 800 }
  .look-manga h2::after, .look-manga .note { color: #444 }
  .look-manga .blank { display: none }
  .look-manga .card { width: var(--w); height: var(--hi) }
  .look-manga .card::before { content: ""; position: absolute; inset: 0; background: #111; clip-path: var(--clip) }
  .look-manga .card.on::before { inset: -7px; background: var(--a) }
  .look-manga .pic, .look-manga .card.on .pic { left: 5px; top: 5px; width: calc(var(--w) - 10px); height: calc(var(--hi) - 10px); transform: none; border-radius: 0; box-shadow: none; background: #fff; clip-path: var(--clip) }
  .look-manga .pic img { filter: grayscale(1) contrast(1.25) }
  .look-manga .card.on .pic img { filter: none }
  .look-manga .pic .length { display: none }
  .look-manga :is(.tick, .next) { transform: scale(.75); transform-origin: 100% 0 }
  .look-manga .tick { right: 34px }
  .look-manga .next { left: 30px; transform-origin: 0 0 }
  .look-manga .card.on .next { transform: none }
  .look-manga .number { display: block; position: absolute; left: 18px; bottom: 52px; font: 900 54px/1 "Segoe UI Black", "Segoe UI", sans-serif; color: #fff; -webkit-text-stroke: 7px #111; paint-order: stroke fill }
  .look-manga .card.on .number { font-size: 90px; bottom: 68px }
  .look-manga .words, .look-manga .card.on .words { left: 14px; top: auto; bottom: 14px; width: auto; max-width: 84%; transform: none; opacity: 1; display: flex; align-items: baseline; gap: 10px; background: #fff; border: 3px solid #111; padding: 2px 10px }
  .look-manga .title, .look-manga .card.on .title { display: block; white-space: nowrap; text-overflow: ellipsis; font-size: 16px }
  .look-manga .card.on .title { font-size: 21px }
  .look-manga .about, .look-manga .card.on .about { flex: none; font-size: 15px; font-weight: 600; color: #444; margin: 0; max-width: 60% }
  .look-manga .about[data-short] { font-size: 0 !important; max-width: none !important }
  .look-manga .about[data-short]::after { content: attr(data-short); font-size: 15px }
  .look-manga .state, .look-manga .face { display: none }
  .look-manga .card .more { display: none }

  .look-list .bg { right: 0; top: 0; width: calc(100% - var(--beside, 0px) - 560px); height: 100%; object-fit: cover; object-position: 78% 50% }
  .look-list .veil { inset: 0; background: linear-gradient(90deg, ${deep('9%')} calc(var(--beside, 0px) + 730px), ${deep('9%', .82)} calc(var(--beside, 0px) + 930px), transparent calc(var(--beside, 0px) + 1280px)) }
  .look-list .plate .mark { top: 36px; width: 400px; height: 124px }
  .look-list .plate .called { top: 36px; width: 760px; height: 124px; font-size: 42px }
  .plate .called.long span { -webkit-line-clamp: 3 }
  .plate .called.long { font-size: 36px !important }
  .look-manga .plate .called.long { font-size: 28px !important }
  .look-list .plate .called.long { font-size: 32px !important }
  .look-list .plate .facts { top: 176px; width: 800px; color: ${c('h', '80%', '82%')} }
  .look-list .plate .story { display: none }
  .look-list .blank { display: none }
  .look-list .lane { height: 718px }
  .look-list .lane:is(.before, .after) { -webkit-mask: linear-gradient(var(--l) 90px, #000 160px, #000 calc(100% - 110px), var(--r)) }
  .look-list .track { left: ${left - 16}px }
  .look-list .card { width: 860px; height: 84px; border-radius: 14px }
  .look-list .card.on { height: 176px; background: linear-gradient(90deg, ${c('h', '60%', '30%')}, ${c('h', '60%', '20%', .5)}); box-shadow: 0 0 0 4px var(--a) }
  .look-list .number { display: block; position: absolute; left: 10px; top: 25px; width: 56px; text-align: center; font-size: 26px; font-weight: 700; color: ${c('h', '70%', '74%')} }
  .look-list .card.on .number { top: 60px; font-size: 42px; color: #fff }
  .look-list .pic { left: 76px; top: 7px; width: 270px; height: 151.9px; transform: scale(.4593); transition: none }
  .look-list .card.on .pic { top: 12px; transform: none; box-shadow: none }
  .look-list .pic .length { display: none }
  .look-list .next { font-size: 18px }
  .look-list .words, .look-list .card.on .words { left: 220px; top: 16px; width: 620px; transform: none; transition: none }
  .look-list .card.on .words { left: 366px; width: 474px }
  .look-list .title { -webkit-line-clamp: 1 }
  .look-list .about[data-length]::after { content: " · " attr(data-length) }
  .look-list .about[data-length]:empty::after { content: attr(data-length) }`;
};

/**
 * What stands behind and above the rows on the page of one title.
 * @param runs Whether it may move now.
 */
function vibecastTitleThemes({ el, all, before, left, accent, runs }) {
  const store = 'vibecast-looks', scenery = [el('div', 'scenery'), el('div', 'scenery')];
  const mark = el('img', 'mark'), named = el('span'), called = el('div', 'called', named), factWords = el('span'), facts = el('div', 'facts', factWords), story = el('div', 'story'), art = el('img', 'art'), plate = el('div', 'plate');
  before.before(...scenery, plate);
  let featured = null, soon = 0, cycle = 0, asks = null;
  let dressed = true; // Everything of the theme is there, or never will be.
  let layout = null, theme = '', key = '', turn = 0, words = '', large = null, draw = null, frame = 0, woken = 0, time = 0, last = 0, lit = 0;
  const chosen = () => { const t = window.__vibecastTitleTheme || 'scene'; return vibecastThemes[t] ? t : null; };
  const base = (() => { const n = parseInt(accent.slice(1), 16), [h, s] = vibecastHsl(n >> 16, n >> 8 & 255, n & 255); return { h, s, h2: (h + 180) % 360 }; })();

  /** The colours of some pictures. Those of the service, when they can't be read. */
  async function coloursOf(list) {
    const pictures = (await Promise.all((list || []).filter(Boolean).map(async src => {
      const i = new Image();
      i.crossOrigin = 'anonymous';
      i.src = src;
      try { await i.decode(); return i; } catch { return null; }
    }))).filter(Boolean);
    if (!pictures.length) return null;
    const c = document.createElement('canvas'), g = c.getContext('2d', { willReadFrequently: true });
    [c.width, c.height] = [96, 54 * pictures.length];
    pictures.forEach((i, n) => g.drawImage(i, 0, n * 54, 96, 54));
    return vibecastColours(g.getImageData(0, 0, c.width, c.height).data);
  }
  /** What is known about a title, kept for a while: the page after a film looks at once as the one before it. */
  async function about(id, ask, live) {
    let kept = [];
    try { kept = JSON.parse(sessionStorage.getItem(store)) || []; } catch { /* Asked for. */ }
    const known = !live && kept.find(k => k.id === id); // Who is live changes all the time.
    if (known) return known;
    const found = await ask(), it = { id, hero: found.hero, logo: found.logo, wall: found.wall, art: found.art, words: found.words, facts: (found.facts || []).filter(Boolean).map(String), mood: vibecastMood(found.genres || []), colours: await coloursOf(found.colours) };
    if (!live) try { sessionStorage.setItem(store, JSON.stringify([it, ...kept.filter(k => k.id !== id)].slice(0, 30))); } catch { /* Asked for again. */ }
    return it;
  }
  const paint = ({ h, s, h2 }) => { for (const [k, v] of Object.entries({ '--h': h.toFixed(0), '--h2': h2.toFixed(0), '--deep': (Math.min(.6, s) * 100).toFixed(0) + '%', '--strong': (Math.max(.75, s) * 100).toFixed(0) + '%' })) all.style.setProperty(k, v); };
  const canvas = () => { const c = el('canvas'); [c.width, c.height] = [Math.round(900 * innerWidth / innerHeight) || 1600, 900]; return c; };

  function rest() { cancelAnimationFrame(frame); frame = 0; all.classList.add('resting'); }
  function step(now) {
    // It comes to rest by itself when nobody has pressed anything for a while, and whenever something is in front of it.
    if (!layout || !runs() || now - woken > 180000) { rest(); return; }
    frame = requestAnimationFrame(step);
    if (now - last < 15) return; // 60 a second are enough on a faster screen.
    time += Math.min(50, now - last) / 1000;
    last = now;
    draw?.(time);
  }
  function wake() {
    woken = performance.now();
    if (!layout || frame || !runs()) return;
    all.classList.remove('resting');
    frame = requestAnimationFrame(step);
  }

  const faded = i => { i.decoding = 'async'; i.onload = () => i.classList.add('in'); return i; };
  /** Three slanted columns of small pictures that slowly pass each other. */
  function wallOf(pictures) {
    const wall = el('div', 'wall'), each = 7;
    for (let n = 0; n < 3; n++) wall.append(el('div', '', ...Array.from({ length: each }, (_, i) => { const e = el('img'); e.decoding = 'async'; e.src = pictures[(n * 5 + i) % pictures.length]; e.onerror = () => { e.style.visibility = 'hidden'; }; return e; })));
    return wall;
  }
  /** The game that is chosen while browsing: its words at once, and what is live in it as soon as nobody moves on. */
  function feature(v, ask) {
    if (!v || v === featured) return;
    featured = v;
    const mine = ++turn, tell = it => { story.textContent = it.words || ''; factWords.textContent = (it.facts || []).filter(Boolean).join('  ·  '); };
    named.textContent = v.title || '';
    called.classList.toggle('long', named.textContent.length > 36);
    called.classList.add('in');
    tell(v.arg || {});
    clearTimeout(soon);
    soon = setTimeout(async () => {
      try {
        const it = await ask(v.arg), colours = await coloursOf(it.colours);
        if (mine !== turn) return;
        tell(it);
        const streams = it.streams || [], show = el('div', 'show'), who = el('div', 'who');
        let n = 0;
        const next = async () => {
          const s = streams[n++ % streams.length], i = el('img');
          i.src = s.image;
          try { await i.decode(); } catch { return; }
          if (mine !== turn) return;
          const face = el('img');
          face.src = s.face || '';
          who.replaceChildren(...s.face ? [face] : [], el('span', '', s.about));
          show.append(i);
          i.getBoundingClientRect();
          i.classList.add('in');
          setTimeout(() => { while (show.firstChild !== i && i.isConnected) show.firstChild.remove(); }, 1000);
        };
        if (streams.length) await next();
        if (mine !== turn) return;
        paint(colours || base);
        const box = scenery[lit ^= 1], old = scenery[lit ^ 1];
        box.replaceChildren(show, el('div', 'tone'), el('div', 'frame', ...streams.length ? [who] : []));
        box.classList.add('in');
        old.classList.remove('in');
        clearInterval(cycle);
        if (streams.length > 1) cycle = setInterval(() => { if (runs() && performance.now() - woken < 180000) next(); }, 5000);
      } catch (e) { console.warn('VibeCast', e); }
    }, 180);
  }

  /** Puts the picture and all that belongs to it behind the rows, and then brings it in. */
  async function dress(it, mine) {
    paint(it.colours || base);
    factWords.textContent = it.facts.join('  ·  ');
    if (theme === 'manga' || theme === 'poster') facts.style.display = it.facts.length || facts.querySelector('.rates') ? '' : 'none';
    const bg = el('img', 'bg'), box = scenery[lit ^= 1], old = scenery[lit ^ 1];
    let paints = null;
    if (it.words && !words) story.textContent = words = it.words;
    const walled = theme === 'scene' && it.wall?.length > 2;
    box.classList.toggle('walled', walled);
    if (theme === 'scene') { const c = canvas(); paints = vibecastScene(c, it.mood, it.colours || base); box.replaceChildren(walled ? wallOf(it.wall) : bg, el('div', 'veil'), c); }
    if (theme === 'list') box.replaceChildren(bg, el('div', 'veil'));
    if (theme === 'poster') { large = el('div', 'large', large?.textContent || ''); box.replaceChildren(el('div', 'frame', el('div', 'shape'), el('div', 'pane', bg), el('div', 'slash'), large)); }
    if (theme === 'manga') { const c = canvas(); vibecastRays(c); box.replaceChildren(el('div', 'top', c, bg, el('div', 'tint'))); }
    const logo = it.logo ? (mark.src = it.logo, mark.decode().then(() => true, () => false)) : Promise.resolve(false);
    logo.then(there => { if (mine !== turn) return; mark.classList.toggle('in', there); called.classList.toggle('in', !there); });
    if (it.hero && !walled) { bg.src = it.hero; await bg.decode().catch(() => bg.remove()); }
    if (mine !== turn) return;
    draw = paints;
    draw?.(time);
    box.classList.add('in');
    old.classList.remove('in');
    setTimeout(() => { if (scenery[lit] === box) old.replaceChildren(); }, 500);
    wake();
    await logo;
  }

  return {
    /** The layout of the theme that is on, or null while the page has none. */
    get layout() { return layout; },
    get theme() { return theme; },
    get dressed() { return dressed; },
    /** Its line of facts, before which the ratings stand. */
    facts,
    /** Which theme is wanted now, so that a page can see that it has another. */
    wanted: browse => chosen() ? browse ? 'browse' : chosen() : '',
    /**
     * The page of a title comes, or with null one that has no theme.
     * @param what Its { id, title, words }. @param ask Gives { hero, logo, facts, genres, colours: pictures to take them from }.
     */
    open(what, ask) {
      const to = what && ask ? this.wanted(what.browse) : null, now = to ? `${to} ${what.id}` : '';
      if (now === key) return;
      const mine = ++turn;
      featured = null;
      clearTimeout(soon);
      clearInterval(cycle);
      asks = ask;
      dressed = !to || !!what.browse;
      if (theme) all.classList.remove('themed', 'look-' + theme);
      [key, theme, layout, draw, large] = [now, to || '', to ? vibecastThemes[to] || vibecastBrowse : null, null, null];
      rest();
      mark.classList.remove('in');
      called.classList.remove('in');
      for (const s of scenery) { s.classList.remove('in'); s.replaceChildren(); }
      if (!layout) { mark.removeAttribute('src'); return; }
      all.classList.add('themed', 'look-' + theme);
      paint(base);
      plate.classList.toggle('live', !!(what.live || what.browse));
      plate.classList.toggle('game', !!what.live);
      art.classList.remove('in');
      if (what.live && theme === 'scene') faded(art).src = what.art; else art.removeAttribute('src');
      named.textContent = what.title || ''; called.classList.toggle('long', named.textContent.length > 36);
      story.textContent = words = what.words || '';
      factWords.textContent = (what.live && what.facts || []).filter(Boolean).join('  ·  ');
      if (theme === 'manga') plate.replaceChildren(el('div', 'board'), mark, called, el('div', 'say', facts, story)); else plate.replaceChildren(art, mark, called, facts, story);
      if (what.browse) return;
      if (what.live) called.classList.add('in'); // Games come without a logo.
      // Its name only when the logo is late, so that it does not flash up before it.
      const late = setTimeout(() => { if (mine === turn && !mark.classList.contains('in')) called.classList.add('in'); }, 900);
      about(String(what.id), ask, what.live).then(it => { if (mine === turn) return dress(it, mine); }).catch(e => { console.warn('VibeCast', e); if (mine === turn) { clearTimeout(late); called.classList.add('in'); } }).finally(() => { if (mine === turn) dressed = true; });
    },
    /** Which episode is highlighted. @param told Somebody has moved, so a page without room for it on the card says what it is about. */
    at(v, told) {
      if (theme === 'browse') { feature(v, asks); return; }
      if (large && v) large.textContent = v.number || '';
      if (theme !== 'manga') return;
      const say = told && v?.words || words;
      if (story.textContent !== say) story.textContent = say;
    },
    wake,
  };
}
