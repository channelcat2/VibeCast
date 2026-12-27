// Draws a service's own subtitle files over its film, so that they can be turned on, off or into another kind at any moment without the player
// loading its film again. Reads WebVTT, which gets the look chosen in VibeCast, and ASS, which keeps the look and the places its makers gave it.
/**
 * film() is the playing video, or null. clock(video) is the time that its files go by, below 0 while something plays that they are not about. Gives back { show(files), raise(on), describe() }.
 */
function vibecastCaptions({ film, clock = v => v.currentTime }) {
  // ---- Reading ----

  const seconds = t => t.trim().split(':').reduce((sum, p) => sum * 60 + parseFloat(p.replace(',', '.')), 0);

  function readVtt(words) {
    const cues = [];
    for (const block of words.replace(/^\uFEFF/, '').replace(/\r\n?/g, '\n').split(/\n{2,}/)) {
      const lines = block.split('\n'), i = lines.findIndex(l => l.includes('-->'));
      if (i < 0) continue;
      const [from, rest] = lines[i].split('-->'), [to, ...how] = rest.trim().split(/\s+/), text = lines.slice(i + 1).join('\n').trim();
      if (!text) continue;
      const line = parseFloat(how.find(h => h.startsWith('line:'))?.slice(5));
      cues.push({ plain: true, from: seconds(from), to: seconds(to), text, top: line >= 0 && line < 50 && /line:[\d.]+%/.test(rest) });
    }
    return { cues };
  }

  const colour = c => { const n = parseInt(String(c).replace(/[&Hh]/g, ''), 16) || 0; return { r: n & 255, g: n >> 8 & 255, b: n >> 16 & 255, a: 1 - (n >>> 24 & 255) / 255 }; };
  const css = (c, alpha = c.a) => `rgba(${c.r}, ${c.g}, ${c.b}, ${alpha.toFixed(3)})`;

  function readAss(words) {
    const file = { width: 640, height: 360, wrap: 0, styles: {}, cues: [] };
    let part = '', order = [];
    for (const line of words.replace(/^\uFEFF/, '').split(/\r?\n/)) {
      if (line[0] === '[') { part = line.trim().toLowerCase(); order = []; continue; }
      const cut = line.indexOf(':');
      if (cut < 0 || line[0] === ';') continue;
      const key = line.slice(0, cut).trim(), value = line.slice(cut + 1).trim();
      if (key === 'PlayResX') file.width = +value || 640;
      else if (key === 'PlayResY') file.height = +value || 360;
      else if (key === 'WrapStyle') file.wrap = +value || 0;
      else if (key === 'Format') order = value.split(',').map(s => s.trim().toLowerCase());
      else if (key === 'Style') {
        const v = value.split(','), s = Object.fromEntries(order.map((k, i) => [k, v[i]?.trim()])), on = x => !!+x;
        file.styles[s.name.replace(/^\*/, '')] = {
          font: s.fontname.replace(/^@/, ''), size: +s.fontsize || 20, fill: colour(s.primarycolour), edge: colour(s.outlinecolour), dark: colour(s.backcolour),
          bold: on(s.bold), italic: on(s.italic), under: on(s.underline), strike: on(s.strikeout), sx: (+s.scalex || 100) / 100, sy: (+s.scaley || 100) / 100, gap: +s.spacing || 0, turn: +s.angle || 0,
          boxed: +s.borderstyle === 3, border: +s.outline || 0, shadow: +s.shadow || 0, at: +s.alignment || 2, left: +s.marginl || 0, right: +s.marginr || 0, below: +s.marginv || 0,
        };
      } else if (key === 'Dialogue' && /events/.test(part)) {
        // The words come last and can have commas of their own.
        const v = value.split(','), n = order.length || 10, e = Object.fromEntries(order.map((k, i) => [k, i < n - 1 ? v[i]?.trim() : v.slice(n - 1).join(',')]));
        if (e.text) file.cues.push({ from: seconds(e.start), to: seconds(e.end), layer: +e.layer || 0, style: e.style.replace(/^\*/, ''), left: +e.marginl, right: +e.marginr, below: +e.marginv, text: e.text });
      }
    }
    return file;
  }

  /** What the marks in curly brackets say: runs of words, each with its looks, and what holds for the whole line. */
  function runs(file, cue) {
    const base = file.styles[cue.style] || file.styles.Default || Object.values(file.styles)[0] || { font: 'Arial', size: 20, fill: colour('0'), edge: colour('0'), dark: colour('0'), sx: 1, sy: 1, gap: 0, turn: 0, border: 2, shadow: 0, at: 2, left: 10, right: 10, below: 10 };
    const whole = { at: base.at, wrap: file.wrap, turn: base.turn }, all = [];
    let now = { ...base, blur: 0, slant: 0, draw: 0 };
    const tag = (name, v) => {
      const n = parseFloat(v), list = () => v.replace(/[()]/g, '').split(',').map(Number), alpha = k => { now[k] = { ...now[k], a: 1 - (parseInt(v.replace(/[&Hh]/g, ''), 16) || 0) / 255 }; };
      const tint = k => { now[k] = v ? { ...colour(v), a: now[k].a } : base[k]; };
      switch (name) {
        case 'b': now.bold = v === '' ? base.bold : n === 1 || n >= 600; break;
        case 'i': now.italic = v === '' ? base.italic : n === 1; break;
        case 'u': now.under = n === 1; break;
        case 's': now.strike = n === 1; break;
        case 'fn': now.font = v || base.font; break;
        case 'fs': now.size = n > 0 ? /^[+-]/.test(v) ? now.size * (1 + n / 10) : n : base.size; break;
        case 'fscx': now.sx = n >= 0 ? n / 100 : base.sx; break;
        case 'fscy': now.sy = n >= 0 ? n / 100 : base.sy; break;
        case 'fsp': now.gap = n || 0; break;
        case 'fr': case 'frz': whole.turn = Number.isFinite(n) ? n : base.turn; break;
        case 'frx': whole.tilt = n; break;
        case 'fry': whole.yaw = n; break;
        case 'fax': now.slant = n || 0; break;
        case 'c': case '1c': tint('fill'); break;
        case '3c': tint('edge'); break;
        case '4c': tint('dark'); break;
        case 'alpha': alpha('fill'); alpha('edge'); alpha('dark'); break;
        case '1a': alpha('fill'); break;
        case '3a': alpha('edge'); break;
        case '4a': alpha('dark'); break;
        case 'bord': now.border = Number.isFinite(n) ? n : base.border; break;
        case 'shad': now.shadow = Number.isFinite(n) ? n : base.shadow; break;
        case 'be': case 'blur': now.blur = n || 0; break;
        case 'an': if (n >= 1 && n <= 9) whole.at = n; break;
        case 'a': whole.at = { 1: 1, 2: 2, 3: 3, 5: 7, 6: 8, 7: 9, 9: 4, 10: 5, 11: 6 }[n] || base.at; break;
        case 'q': whole.wrap = n; break;
        case 'p': now.draw = n || 0; break;
        case 'r': now = { ...(file.styles[v] || base), blur: 0, slant: 0, draw: 0 }; break;
        case 'pos': whole.move ??= [...list(), ...list()].slice(0, 4); break;
        case 'move': whole.move ??= list(); break;
        case 'org': whole.around ??= list(); break;
        case 'fad': { const [a, b] = list(); whole.fade ??= { from: 0, on: 1, to: 0, times: [0, a, null, b] }; break; }
        case 'fade': { const l = list(); if (l.length === 7) whole.fade ??= { from: 1 - l[0] / 255, on: 1 - l[1] / 255, to: 1 - l[2] / 255, times: l.slice(3) }; break; }
        case 'clip': case 'iclip': whole.clip = { out: name === 'iclip', shape: v.replace(/[()]/g, '') }; break;
      }
    };
    for (const piece of cue.text.replace(/ *(\\[Nn]) */g, '$1').split(/(\{[^}]*\})/)) {
      if (piece[0] === '{' && piece.endsWith('}')) {
        // What changes in the course of a line (\t) is left out, so the line stays as it starts. Only words that come up that way are there at once.
        const marks = piece.slice(1, -1).replace(/\\t\(((?:[^()]|\([^()]*\))*)\)/g, (_, inner) => inner.match(/\\(?:alpha|[1-4]a)&?H?0+&?/gi)?.join('') || '');
        for (const m of marks.matchAll(/\\(fscx|fscy|fsp|frx|fry|frz|fax|fay|fade|fad|fn|fs|fr|alpha|[1-4][ac]|xbord|ybord|bord|xshad|yshad|shad|be|blur|an|pos|move|org|iclip|clip|kf|ko|pbo|[abcikKpqrsu])(\([^)]*\)|[^\\]*)/g)) tag(m[1], m[2].trim());
      } else if (piece) all.push({ ...now, text: piece });
    }
    return { whole, all };
  }

  /** A drawing, as a path of SVG with the box around it. */
  function drawing(words, scale) {
    const p = [], xs = [], ys = [];
    let how = '', left = [];
    const n = { m: 2, n: 2, l: 2, b: 6 };
    for (const w of words.trim().split(/\s+/)) {
      if (/^[a-z]$/i.test(w)) { how = w.toLowerCase(); left = []; continue; }
      left.push(parseFloat(w) / 2 ** (scale - 1));
      if (left.length !== n[how]) continue;
      p.push((how === 'b' ? 'C' : how === 'l' ? 'L' : p.length ? 'Z M' : 'M') + left.join(' '));
      left.forEach((v, i) => (i % 2 ? ys : xs).push(v));
      left = [];
    }
    if (!xs.length) return null;
    const x = Math.min(...xs), y = Math.min(...ys);
    return { path: p.join(' ') + ' Z', x, y, width: Math.max(...xs) - x, height: Math.max(...ys) - y };
  }

  // ---- Drawing ----

  const el = (cls, ...inside) => { const e = document.createElement('div'); e.className = cls; e.append(...inside); return e; };
  const sheet = new CSSStyleSheet();
  sheet.replaceSync(`
    .vibecast-captions { position: absolute; left: 0; top: 0; overflow: hidden; pointer-events: none; z-index: 1; font-kerning: normal; text-align: center }
    .vibecast-captions * { box-sizing: border-box }
    .vibecast-captions .vc-low { position: absolute; inset: 0; transition: transform .25s cubic-bezier(.2, .8, .2, 1) }
    .vibecast-captions .vc-line { position: absolute; width: max-content; white-space: pre-wrap; text-wrap: balance; margin: 0; padding: 0 }
    .vibecast-captions .vc-line span { paint-order: stroke fill; -webkit-box-decoration-break: clone; box-decoration-break: clone }
    .vibecast-captions .vc-cut { position: absolute; inset: 0 }
    .vibecast-caption-box { position: absolute; left: 8%; right: 8%; bottom: 6.5%; font: 600 1em/1.34 "Segoe UI", sans-serif; color: #fff }
    .vibecast-caption-box.top { top: 6.5%; bottom: auto }
    .vibecast-caption { padding: 0 .3em; white-space: pre-line; text-shadow: 0 0 .12em #000, 0 .06em .16em #000 }
    html[vibecast-side] .vibecast-captions { transform-origin: 0 0; transform: var(--vibecast-captions, none) }
  `);

  // A size in a file is the height of a line, which differs from the size that the browser means by it for each font.
  const heights = new Map(), pen = document.createElement('canvas').getContext('2d');
  function lineOf(font) {
    if (!heights.has(font)) { pen.font = `100px "${font}", Arial`; const m = pen.measureText('x'); heights.set(font, (m.fontBoundingBoxAscent + m.fontBoundingBoxDescent) / 100 || 1.15); }
    return heights.get(font);
  }

  let box = null, low = null, files = [], shownAt = NaN, size = '', unit = 1, timer = 0, frame = 0, lifted = 0, asked = 0, due = NaN, looked = 0, late = 0; // The moment of the film that the next line is waited for, when it was looked at last, and by how many seconds the worst line was missed.
  const on = new Map(); // The lines on screen, each with what was drawn for it.

  function drawPlain(cue) {
    const words = el('vibecast-caption'), holder = el('vibecast-caption-box' + (cue.top ? ' top' : ''), words);
    // Only slanted and bold words are kept from the marks in the file.
    for (const piece of cue.text.replace(/<(?!\/?[ib]\b)[^>]*>/g, '').split(/(<\/?[ib][^>]*>)/)) {
      if (/^</.test(piece)) { const k = piece.match(/[ib]/)[0]; words.dataset[k] = piece[1] === '/' ? '' : '1'; continue; }
      if (!piece) continue;
      const s = document.createElement('span');
      s.textContent = piece.replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&nbsp;/g, '\u00a0').replace(/&(lrm|rlm);/g, '').replace(/&amp;/g, '&');
      if (words.dataset.i) s.style.fontStyle = 'italic';
      if (words.dataset.b) s.style.fontWeight = '800';
      words.append(s);
    }
    holder.style.fontSize = 0.05 * box.clientHeight + 'px';
    return { root: holder, line: holder, low: !cue.top, plain: true };
  }

  function drawStyled(file, cue) {
    const { whole, all } = runs(file, cue), u = unit = box.clientHeight / file.height, line = el('vc-line'), first = all[0];
    if (!first) return null;
    const across = (whole.at - 1) % 3, up = Math.floor((whole.at - 1) / 3); // 0 left, 1 middle, 2 right; and 0 below, 1 middle, 2 above.
    const base = file.styles[cue.style] || first, left = (cue.left || base.left || 0) * u, right = (cue.right || base.right || 0) * u, below = (cue.below || base.below || 0) * u;
    const wide = file.width * u, high = file.height * u;
    let seen = false;
    for (const r of all) {
      if (r.draw) {
        const d = drawing(r.text, r.draw);
        if (!d) continue;
        const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg'), path = document.createElementNS('http://www.w3.org/2000/svg', 'path');
        svg.setAttribute('viewBox', `${d.x} ${d.y} ${d.width || 1} ${d.height || 1}`);
        svg.setAttribute('preserveAspectRatio', 'none');
        svg.style.cssText = `display: inline-block; vertical-align: top; overflow: visible; width: ${d.width * r.sx * u}px; height: ${d.height * r.sy * u}px`;
        path.setAttribute('d', d.path);
        path.setAttribute('fill', css(r.fill));
        if (r.border) { path.setAttribute('stroke', css(r.edge)); path.setAttribute('stroke-width', r.border * 2); path.style.paintOrder = 'stroke'; }
        svg.append(path);
        line.append(svg);
        seen = true;
        continue;
      }
      const s = document.createElement('span'), px = r.size * r.sy * u;
      s.textContent = r.text.replace(/\\N/g, '\n').replace(/\\n/g, whole.wrap === 2 ? '\n' : ' ').replace(/\\h/g, '\u00a0');
      s.style.cssText = `font-size: ${px / lineOf(r.font)}px; line-height: ${px}px; color: ${css(r.fill)}; font-weight: ${r.bold ? 700 : 400}; font-style: ${r.italic ? 'italic' : 'normal'}; letter-spacing: ${r.gap * u}px`;
      s.style.fontFamily = `"${r.font.replace(/["\\]/g, '')}", Arial, sans-serif`;
      if (r.under || r.strike) s.style.textDecoration = [r.under && 'underline', r.strike && 'line-through'].filter(Boolean).join(' ');
      if (r.boxed) { s.style.background = css(r.edge); s.style.padding = `${r.border * u}px`; } else if (r.border) s.style.webkitTextStroke = `${r.border * 2 * u}px ${css(r.edge)}`;
      line.append(s);
      seen ||= !!s.textContent.trim();
    }
    if (!seen) return null;
    line.style.textAlign = ['left', 'center', 'right'][across];
    line.style.maxWidth = Math.max(40, wide - left - right) + 'px';
    if (whole.wrap === 2) line.style.whiteSpace = 'pre'; else if (whole.wrap === 1) line.style.textWrap = 'wrap';
    line.style.zIndex = cue.layer;
    const effects = [];
    if (first.shadow && !first.boxed) effects.push(`drop-shadow(${first.shadow * u}px ${first.shadow * u}px 0 ${css(first.dark, first.dark.a * (first.draw || first.fill.a || first.edge.a))})`);
    if (first.blur && !first.border) effects.push(`blur(${first.blur * u * .5}px)`);
    if (effects.length) line.style.filter = effects.join(' ');
    // Letters made wider or narrower than they are high, and everything that leans.
    const how = [];
    if (whole.turn) how.push(`rotate(${-whole.turn}deg)`);
    if (whole.tilt || whole.yaw) how.push(`perspective(${312 * u}px) rotateX(${whole.tilt || 0}deg) rotateY(${-(whole.yaw || 0)}deg)`);
    if (first.slant) how.push(`matrix(1, 0, ${first.slant}, 1, 0, 0)`);
    if (!first.draw && first.sx !== first.sy && first.sy) how.push(`scaleX(${first.sx / first.sy})`);
    let root = line;
    if (whole.clip) {
      const n = whole.clip.shape.split(',').map(Number), outer = `M0 0H${wide}V${high}H0Z `;
      let path;
      if (n.length === 4 && n.every(Number.isFinite)) path = `M${n[0] * u} ${n[1] * u}H${n[2] * u}V${n[3] * u}H${n[0] * u}Z`;
      else {
        const [, scale, shape] = whole.clip.shape.match(/^(?:\s*(\d+)\s*,)?(.*)$/s), d = drawing(shape, +scale || 1);
        path = d?.path.replace(/-?[\d.]+(e-?\d+)?/g, x => (x * u).toFixed(2));
      }
      if (path) { root = el('vc-cut', line); root.style.clipPath = `path(evenodd, "${whole.clip.out ? outer : ''}${path}")`; root.style.zIndex = cue.layer; }
    }
    return { root, line, whole, across, up, left, right, below, how: how.join(' '), wide, high, u, low: !up && !whole.move && !whole.clip };
  }

  /** Puts a new line in its place. Lines without a place of their own make room for those that are there already. */
  function put(d) {
    (d.low ? low : box).append(d.root);
    const { line } = d;
    if (d.plain) {
      const others = [...on.values()].filter(o => o?.plain && o !== d && o.low === d.low);
      if (others.length) line.style[d.low ? 'bottom' : 'top'] = Math.max(...others.map(o => (d.low ? box.clientHeight - o.line.offsetTop : o.line.offsetTop + o.line.offsetHeight))) + 'px';
      return;
    }
    const w = line.offsetWidth, h = line.offsetHeight, by = [0, .5, 1][d.across], from = [1, .5, 0][d.up];
    line.style.transformOrigin = `${by * 100}% ${from * 100}%`;
    if (d.whole.move) {
      const [x, y] = d.whole.move;
      d.place = (x, y) => { line.style.left = x * d.u - w * by + 'px'; line.style.top = y * d.u - h * from + 'px'; };
      d.place(x, y);
      if (d.whole.around) line.style.transformOrigin = `${(d.whole.around[0] - x) * d.u + w * by}px ${(d.whole.around[1] - y) * d.u + h * from}px`;
    } else {
      const x = d.across === 0 ? d.left : d.across === 2 ? d.wide - d.right - w : d.left + (d.wide - d.left - d.right - w) / 2;
      let y = d.up === 0 ? d.high - d.below - h : d.up === 2 ? d.below : (d.high - h) / 2;
      const others = [...on.values()].filter(o => o?.spot && o !== d && o.up === d.up && o.root.style.zIndex === d.root.style.zIndex).map(o => o.spot).sort((a, b) => d.up === 2 ? a.y - b.y : b.y - a.y);
      for (const o of others) if (x < o.x + o.w && o.x < x + w && y < o.y + o.h - 1 && o.y < y + h - 1) y = d.up === 2 ? o.y + o.h : o.y - h;
      d.spot = { x, y, w, h };
      line.style.left = x + 'px';
      line.style.top = y + 'px';
    }
    if (d.how) line.style.transform = d.how;
  }

  function clear() { for (const d of on.values()) d?.root.remove(); on.clear(); }

  /** The box lies exactly over the picture, without the black bars that a player adds. */
  function fit(v) {
    if (!box?.isConnected || box.parentElement !== v.parentElement) {
      if (!document.adoptedStyleSheets.includes(sheet)) document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
      box?.remove();
      box = el('vibecast-captions', low = el('vc-low'));
      v.after(box);
      low.style.transform = lifted ? `translateY(${-lifted}px)` : '';
      clear();
      size = '';
    }
    const w = v.offsetWidth, h = v.offsetHeight, shape = v.videoWidth / v.videoHeight || 16 / 9, now = [w, h, shape, v.offsetLeft, v.offsetTop].join();
    if (now === size) return;
    size = now;
    const width = Math.min(w, h * shape), height = width / shape, x = v.offsetLeft + (w - width) / 2, y = v.offsetTop + (h - height) / 2;
    Object.assign(box.style, { left: x + 'px', top: y + 'px', width: width + 'px', height: height + 'px' });
    // Beside the panel it moves with the film, whose own corner is elsewhere.
    box.style.setProperty('--vibecast-captions', `translate(${-x}px, ${-y}px) var(--vibecast-film) translate(${x}px, ${y}px)`);
    clear();
  }

  /** What belongs on screen at this moment of the film. */
  function draw(at) {
    const v = film();
    if (!v || !files.length) { if (on.size) clear(); return; }
    fit(v);
    shownAt = at;
    const wanted = new Set();
    for (const f of files) for (const c of f.cues) if (c.from <= at && at < c.to) wanted.add(c);
    for (const [c, d] of on) if (!wanted.has(c)) { d?.root.remove(); on.delete(c); }
    for (const c of wanted) if (!on.has(c)) {
      let d = null;
      try { d = c.plain ? drawPlain(c) : drawStyled(files.find(f => f.cues.includes(c)), c); } catch (e) { console.warn('VibeCast', e); }
      on.set(c, d);
      if (d) put(d);
    }
    for (const [c, d] of on) {
      if (!d?.whole) continue;
      const ms = (at - c.from) * 1000, long = (c.to - c.from) * 1000, { fade: f, move: m } = d.whole;
      if (f) {
        const [a, b, e, g] = f.times[2] === null ? [0, f.times[1], long - f.times[3], long] : f.times;
        d.root.style.opacity = ms < a ? f.from : ms < b ? f.from + (f.on - f.from) * (ms - a) / (b - a) : ms < e ? f.on : ms < g ? f.on + (f.to - f.on) * (ms - e) / (g - e) : f.to;
      }
      if (m && (m[0] !== m[2] || m[1] !== m[3])) {
        const [a, b] = m.length > 5 && m[5] > 0 ? [m[4], m[5]] : [0, long], share = Math.max(0, Math.min(1, (ms - a) / (b - a || 1)));
        d.place(m[0] + (m[2] - m[0]) * share, m[1] + (m[3] - m[1]) * share);
      }
    }
  }

  /**
   * Draws now, and again when the next line comes or goes. While one fades or moves that is at every picture of the screen, otherwise nothing
   * runs in between. The clock is the film's own, because the browser does not report the pictures of every protected film.
   */
  function follow() {
    clearTimeout(timer);
    cancelAnimationFrame(frame);
    const v = film();
    if (!v || !files.length) { due = NaN; if (on.size) clear(); return; }
    const at = clock(v);
    // A film that is further on than the time since the last look jumped. Its lines did not come late.
    const now = performance.now(), ran = (now - looked) / 1000 * (v.playbackRate || 1);
    looked = now;
    if (at >= due && !v.seeking) late = Math.max(late, Math.min(at - due, ran));
    due = NaN;
    // A line that cannot be drawn never stops the ones after it.
    try { draw(at); } catch (e) { console.warn('VibeCast', e); }
    if (v.paused || v.seeking || v.readyState < 3) return; // An event says when it goes on.
    let next = Infinity;
    for (const f of files) for (const c of f.cues) { if (c.from > at && c.from < next) next = c.from; if (c.to > at && c.to < next) next = c.to; }
    due = next;
    if ([...on.values()].some(d => d?.whole?.fade || d?.whole?.move?.some((n, i, m) => i < 2 && n !== m[i + 2]))) frame = requestAnimationFrame(follow);
    timer = setTimeout(follow, Math.min(at < 0 ? 200 : 1000, Math.max(4, (next - at) * 1000 / (v.playbackRate || 1) + 2)));
  }
  for (const what of ['playing', 'seeked', 'loadeddata', 'pause', 'ratechange', 'waiting']) document.addEventListener(what, e => { if (e.target.tagName === 'VIDEO' && files.length) { due = NaN; follow(); } }, true);
  document.addEventListener('emptied', e => { if (e.target.tagName === 'VIDEO') clear(); }, true);
  addEventListener('resize', () => { if (files.length) requestAnimationFrame(() => { size = ''; follow(); }); });

  const known = new Map(); // Files already read, by address.
  const read = ({ url, format }) => {
    if (!known.has(url)) {
      const got = fetch(url).then(r => { if (!r.ok) throw new Error(`Subtitles answered ${r.status}`); return r.text(); }).then(t => format === 'ass' || /^\uFEFF?\[Script Info\]/i.test(t) ? readAss(t) : readVtt(t));
      got.catch(() => known.delete(url)); // Asked for again next time.
      known.set(url, got);
    }
    return known.get(url);
  };
  const wordsOf = cues => cues.filter(c => !/\\p[1-9]/.test(c.text)).sort((a, b) => a.from - b.from).map(c => [c.from, c.text.replace(/\{[^}]*\}/g, '').replace(/\\[Nnh]/g, ' ')]);
  return {
    /** All that is said in these files, without showing them, as [seconds, words]. */
    async read(wanted) { return wordsOf((await Promise.all(wanted.map(read))).flatMap(f => f.cues)); },
    /** Gets files ready without showing them. */
    prepare(wanted) { for (const w of wanted) read(w).catch(() => {}); },
    /** Shows these files, [{ url, format }], from now on, in place of the ones before. None of them clears the picture. */
    async show(wanted) {
      const n = ++asked, found = await Promise.all(wanted.map(read));
      if (n !== asked) return;
      files = found;
      due = NaN;
      late = 0;
      clear();
      follow();
    },
    /** Moves lines at the bottom out of the way of what is shown there, by so many page pixels. */
    raise(by) { lifted = by; if (low) low.style.transform = by ? `translateY(${-by}px)` : ''; },
    /** The film changed in a way that it does not tell by itself. */
    refresh: follow,
    /** For the log: how many lines there are, from when to when in seconds, and how late the latest came since this was last asked. */
    timing() { const worst = late; late = 0; return { files: files.map(f => `${f.cues.length} lines ${Math.round(f.cues.reduce((m, c) => Math.min(m, c.from), Infinity))}-${Math.round(f.cues.reduce((m, c) => Math.max(m, c.to), 0))}`), late: worst }; },
    /** What was said until this moment, as [seconds, words], without what is drawn or only fades in. */
    until: at => wordsOf(files.flatMap(f => f.cues).filter(c => c.from <= at)),
    /** The same for all of it. */
    all() { return this.until(Infinity); },
    describe: () => ({ files: files.map(f => f.cues.length), at: shownAt, lines: [...on.values()].filter(Boolean).map(d => d.line.textContent), lifted }),
  };
}
