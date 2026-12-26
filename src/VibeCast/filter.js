// A filter for the video of a website, such as an old picture tube. It is only in a page while one is chosen: without it nothing here runs, and the video is
// drawn as ever. The browser draws the video in a process of its own, where VibeCast can't step in as it does for films. So a canvas lies exactly over the video,
// gets each of its pictures, and draws it with the steps that VibeCast works out for the size it has. What lies over the video stays over it.
// A protected video can't be read, and nothing tries to: it stays as it is, and VibeCast hears that.
(() => {
  if (window !== window.top || window.__vibecastFilter) return;
  const say = m => window.chrome?.webview?.postMessage({ vibecast: 'filter', ...m });
  const whole = `#version 300 es
    uniform highp float Flip;
    out highp vec2 v_Uv;
    void main() { vec2 p = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2); v_Uv = Flip > 0. ? vec2(p.x, 1. - p.y) : p; gl_Position = vec4(p * 2. - 1., 0, 1); }`;
  // An HDR video comes as it is stored, in colours that a canvas doesn't have. This turns it into ordinary ones, in the way the browser does it for a screen without HDR.
  const calm = `#version 300 es
    precision highp float;
    uniform sampler2D Src_at;
    uniform bool Hlg;
    in vec2 v_Uv;
    out vec4 o;
    void main() {
      vec3 c = texture(Src_at, v_Uv).rgb;
      if (Hlg) {
        c = mix(c * c / 3., (exp((c - .55991073) / .17883277) + .28466892) / 12., step(.5, c));
        c *= 1000. * pow(max(dot(c, vec3(.2627, .678, .0593)), 1e-6), .2);
      } else {
        vec3 p = pow(c, vec3(1. / 78.84375));
        c = 10000. * pow(max(p - .8359375, 0.) / (18.8515625 - 18.6875 * p), vec3(1. / .1593017578125));
      }
      c /= 203.;
      float top = max(c.r, max(c.g, c.b));
      const float brightest = 1000. / 203.;
      c *= (1. + top / (brightest * brightest)) / (1. + top);
      c = clamp(mat3(1.660491, -.12455, -.018151, -.587641, 1.1329, -.100579, -.07285, -.008349, 1.11873) * c, 0., 1.);
      o = vec4(mix(12.92 * c, 1.055 * pow(c, vec3(1. / 2.4)) - .055, step(.0031308, c)), 1);
    }`;
  // While the video is drawn smaller, as on its way into the corner, fine lines would turn into wide stripes. So they melt together first, as far as they will be anyway.
  const melt = `#version 300 es
    precision highp float;
    uniform sampler2D Src_at;
    uniform float Level;
    in vec2 v_Uv;
    out vec4 o;
    void main() { o = vec4(textureLod(Src_at, v_Uv, Level).rgb, 1); }`;
  const most = 16384;
  let on = true, film = null, canvas = null, gl = null, parallel = null, programs = new Map(), vertex = null;
  let plan = null, coming = null, source = null, black = null, asked = '', number = 0, turn = 0, looking = 0, frame = 0, wrong = null, lost = 0;
  const which = window.__vibecastWhich ?? (() => null);
  let clock = null, asking = null, took = [], between = [], told = 0, before = -1, slow = 0, cost = 0;
  let hdr = '', ordinary = null, checked = 0, due = false, large = null, scale = 1, of = null;

  /** The video that fills the page. Small ones, such as previews in a list, stay as they are. */
  function find() {
    const all = location.hostname.endsWith('youtube.com') ? [document.querySelector('#movie_player video')] : [...document.querySelectorAll('video')];
    return all.filter(v => v?.videoWidth > 0 && v.offsetHeight >= innerHeight * .55).sort((a, b) => b.offsetWidth * b.offsetHeight - a.offsetWidth * a.offsetHeight)[0] ?? null;
  }

  function fail(why, always) {
    if (wrong === why) return;
    wrong = why;
    hide();
    say({ failed: why, always: !!always });
  }

  // ---- The canvas over the video ----

  const same = ['transform', 'transform-origin', 'clip-path', 'opacity', 'visibility', 'z-index', 'border-radius', 'translate', 'scale', 'rotate'];
  let seen = false, put = {};
  const set = (name, value) => { if (put[name] !== value) canvas.style.setProperty(name, put[name] = value, 'important'); };
  function hide() { seen = false; if (canvas) set('display', 'none'); }
  /** Keeps it where the video is, also while that moves. */
  function follow() {
    if (!canvas || !film) return;
    if (canvas.previousElementSibling !== film) film.after(canvas);
    const its = getComputedStyle(film), over = film.matches(':popover-open');
    if (its.display === 'none' || !film.offsetWidth) { set('display', 'none'); return; }
    set('position', its.position === 'fixed' ? 'fixed' : 'absolute');
    for (const [name, value] of [['left', film.offsetLeft], ['top', film.offsetTop], ['width', film.offsetWidth], ['height', film.offsetHeight]]) set(name, value + 'px');
    for (const name of same) set(name, its.getPropertyValue(name));
    set('display', seen ? 'block' : 'none');
    const now = Math.min(1, film.getBoundingClientRect().width / film.offsetWidth) || 1;
    if (Math.abs(now - scale) > .01) { scale = now; due = seen; }
    if (over !== canvas.matches(':popover-open')) {
      if (over) { canvas.popover = 'manual'; canvas.showPopover(); } else { canvas.hidePopover(); canvas.removeAttribute('popover'); }
    }
  }

  /** What VibeCast has to know to work out the steps: the pixels of the canvas, and where in them which part of the video goes. */
  function measure() {
    const dpr = devicePixelRatio, w = Math.min(most, Math.round(film.offsetWidth * dpr)), h = Math.min(most, Math.round(film.offsetHeight * dpr));
    const vw = film.videoWidth, vh = film.videoHeight, fit = getComputedStyle(film).objectFit;
    let to = [0, 0, w, h], from = [0, 0, vw, vh];
    if (fit === 'cover') {
      const s = Math.max(w / vw, h / vh);
      from = [(vw - w / s) / 2, (vh - h / s) / 2, w / s, h / s];
    } else if (fit !== 'fill') {
      const s = Math.min(w / vw, h / vh), pw = Math.round(vw * s), ph = Math.round(vh * s);
      to = [Math.floor((w - pw) / 2), Math.floor((h - ph) / 2), pw, ph];
    }
    return { size: [w, h], video: [vw, vh], from, to };
  }
  function ask(again) {
    if (!film?.videoWidth || !film.offsetWidth) return;
    const m = measure(), key = JSON.stringify(m);
    if (!again && key === asked) return;
    asked = key;
    say({ ...m, of, turn: ++turn, slow });
  }
  /** Each video has a filter of its own. The one of the video before must not stay on this one. */
  function known() {
    const now = which(), same = now?.video === of?.video;
    if (same && now?.series === of?.series) return;
    of = now;
    if (!same) { rest(); slow = 0; }
    asked = '';
  }
  function rest() { drop(plan); drop(coming); plan = coming = null; hide(); }

  // ---- WebGL ----

  function start() {
    canvas = document.createElement('canvas');
    canvas.className = 'vibecast-filter';
    put = {};
    for (const [name, value] of Object.entries({ all: 'initial', 'pointer-events': 'none', margin: '0', padding: '0', border: '0', 'max-width': 'none', 'max-height': 'none', 'min-width': '0', 'min-height': '0', right: 'auto', bottom: 'auto', background: '#000', display: 'none' })) set(name, value);
    gl = canvas.getContext('webgl2', { alpha: false, antialias: false, depth: false, stencil: false, powerPreference: 'high-performance' });
    if (!gl || !gl.getExtension('EXT_color_buffer_float') || !gl.getExtension('OES_texture_float_linear')) { gl = null; fail('no graphics', true); return false; }
    parallel = gl.getExtension('KHR_parallel_shader_compile');
    clock = gl.getExtension('EXT_disjoint_timer_query_webgl2');
    asking = null;
    programs = new Map();
    vertex = null;
    source = texture();
    ordinary = large = null;
    black = texture();
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, 1, 1, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array([0, 0, 0, 255]));
    const mine = canvas;
    canvas.addEventListener('webglcontextlost', e => {
      if (canvas !== mine) return;
      e.preventDefault();
      canvas.remove();
      canvas = gl = plan = coming = ordinary = large = null;
      asked = '';
      if (++lost > 3) fail('graphics lost');
    });
    return true;
  }
  function texture() {
    const t = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, t);
    for (const [name, value] of [[gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]]) gl.texParameteri(gl.TEXTURE_2D, name, value);
    return t;
  }
  function program(text) {
    let p = programs.get(text);
    if (p) return p;
    const shader = (kind, code) => { const s = gl.createShader(kind); gl.shaderSource(s, code); gl.compileShader(s); return s; };
    vertex ??= shader(gl.VERTEX_SHADER, whole);
    const fragment = shader(gl.FRAGMENT_SHADER, text), it = gl.createProgram();
    gl.attachShader(it, vertex);
    gl.attachShader(it, fragment);
    gl.linkProgram(it);
    programs.set(text, p = { it, fragment, ready: false });
    return p;
  }
  /** Compiling takes a moment, in which the picture from before goes on. True once it is done. */
  function ready(p) {
    if (p.ready) return true;
    if (parallel && !gl.getProgramParameter(p.it, parallel.COMPLETION_STATUS_KHR)) return false;
    if (!gl.getProgramParameter(p.it, gl.LINK_STATUS)) throw new Error(gl.isContextLost() ? 'lost' : `shader: ${gl.getProgramInfoLog(p.it)} ${gl.getShaderInfoLog(p.fragment)}`);
    gl.useProgram(p.it);
    for (const [unit, names] of ['Src', 'A', 'B', 'A1', 'A2', 'A3', 'B1', 'B2', 'B3'].entries()) for (const n of [names + '_at', names + '_of']) gl.uniform1i(gl.getUniformLocation(p.it, n), unit);
    p.flip = gl.getUniformLocation(p.it, 'Flip');
    const block = gl.getUniformBlockIndex(p.it, 'Frame');
    if (block !== gl.INVALID_INDEX) gl.uniformBlockBinding(p.it, block, 0);
    return p.ready = true;
  }
  function drop(p) {
    if (!p || !gl) return;
    for (const l of p.made ?? []) { for (const t of l.textures) gl.deleteTexture(t); gl.deleteFramebuffer(l.frame); }
    for (const steps of p.turns) for (const s of steps) if (s.buffer) gl.deleteBuffer(s.buffer);
  }
  /** The steps that were asked for. */
  function use(p) {
    if (!on || p.turn !== turn || !canvas && !start() || !gl) return; // Or something newer was asked for meanwhile.
    for (const steps of p.turns) for (const s of steps) s.program = program(p.shaders[s.shader]);
    if (coming !== plan) drop(coming);
    coming = p;
    prepare();
  }
  function prepare() {
    const p = coming;
    if (!p || p.turns.some(steps => steps.some(s => !ready(s.program)))) return;
    coming = null;
    p.made = p.layers.map(l => {
      const f = gl.createFramebuffer(), textures = [];
      gl.bindFramebuffer(gl.FRAMEBUFFER, f);
      for (let i = 0; i < (l.sheets || 1); i++) {
        const t = texture();
        gl.texStorage2D(gl.TEXTURE_2D, 1, l.full ? gl.RGBA32F : gl.RGBA16F, l.width, l.height);
        gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0 + i, gl.TEXTURE_2D, t, 0);
        textures.push(t);
      }
      gl.drawBuffers(textures.map((_, i) => gl.COLOR_ATTACHMENT0 + i));
      gl.clearColor(0, 0, 0, 0);
      gl.clear(gl.COLOR_BUFFER_BIT);
      return { textures, frame: f };
    });
    for (const steps of p.turns) for (const s of steps) {
      s.buffer = gl.createBuffer();
      gl.bindBuffer(gl.UNIFORM_BUFFER, s.buffer);
      gl.bufferData(gl.UNIFORM_BUFFER, Uint8Array.from(atob(s.constants), c => c.charCodeAt(0)), gl.DYNAMIC_DRAW);
    }
    drop(plan);
    plan = p;
    [canvas.width, canvas.height] = p.size;
    draw();
  }

  /** Whether it is an HDR video, and of which kind. Asked again now and then, as the same player goes on with other videos. */
  function kind() {
    if (number < checked) return;
    checked = number + 30;
    try { const f = new VideoFrame(film); hdr = f.colorSpace.transfer; f.close(); }
    catch { hdr = ''; }
    if (hdr !== 'pq' && hdr !== 'hlg') hdr = '';
  }
  /** The picture in ordinary colours. */
  function calmed() {
    if (!hdr) return source;
    const p = program(calm), w = film.videoWidth, h = film.videoHeight;
    if (!ready(p)) return null;
    if (ordinary?.w !== w || ordinary.h !== h) {
      if (ordinary) { gl.deleteTexture(ordinary.texture); gl.deleteFramebuffer(ordinary.frame); }
      ordinary = { w, h, texture: texture(), frame: gl.createFramebuffer() };
      gl.texStorage2D(gl.TEXTURE_2D, 1, gl.RGBA8, w, h);
      gl.bindFramebuffer(gl.FRAMEBUFFER, ordinary.frame);
      gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, ordinary.texture, 0);
      gl.bindTexture(gl.TEXTURE_2D, source);
    }
    gl.bindFramebuffer(gl.FRAMEBUFFER, ordinary.frame);
    gl.viewport(0, 0, w, h);
    gl.useProgram(p.it);
    gl.uniform1f(p.flip, 0);
    gl.uniform1i(gl.getUniformLocation(p.it, 'Hlg'), hdr === 'hlg' ? 1 : 0);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    return ordinary.texture;
  }

  /** Where the whole picture goes first when it is seen smaller than it is, or null. */
  function larger(w, h) {
    if (scale > .95) {
      if (large && scale === 1) { gl.deleteTexture(large.texture); gl.deleteFramebuffer(large.frame); large = null; }
      return null;
    }
    const p = program(melt);
    if (!ready(p)) { due = true; return null; }
    if (large?.w !== w || large.h !== h) {
      if (large) { gl.deleteTexture(large.texture); gl.deleteFramebuffer(large.frame); }
      gl.activeTexture(gl.TEXTURE0);
      large = { w, h, program: p, texture: texture(), frame: gl.createFramebuffer() };
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
      gl.texStorage2D(gl.TEXTURE_2D, Math.floor(Math.log2(Math.max(w, h))) + 1, gl.RGBA8, w, h);
      gl.bindFramebuffer(gl.FRAMEBUFFER, large.frame);
      gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, large.texture, 0);
    }
    return large;
  }

  const time = new Float32Array(1), count = new Uint32Array(1);
  /** The picture that the video shows now. */
  function draw() {
    if (!on || !plan || !film || film.readyState < 2 || gl.isContextLost()) return;
    if (film.mediaKeys) { fail('protected'); return; }
    gl.activeTexture(gl.TEXTURE0);
    gl.bindTexture(gl.TEXTURE_2D, source);
    try { gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, film); }
    catch (x) { fail(x.name === 'SecurityError' ? 'protected' : x.name); return; }
    kind();
    const picture = calmed();
    due = !picture; // Still being compiled. A paused video has no next picture that would ask again.
    if (due) return;
    time[0] = performance.now() / 1000 % 3600;
    count[0] = ++number;
    const [w, h] = plan.size, first = larger(w, h), timed = measured();
    for (const s of plan.turns[number % plan.turns.length]) {
      const to = plan.made[s.to], l = plan.layers[s.to], a = plan.made[s.a]?.textures, b = plan.made[s.b]?.textures;
      gl.bindFramebuffer(gl.FRAMEBUFFER, to?.frame ?? first?.frame ?? null);
      let [x, y, pw, ph] = [0, 0, l?.width ?? w, l?.height ?? h];
      if (!to && s.part) {
        gl.clearColor(0, 0, 0, 1);
        gl.clear(gl.COLOR_BUFFER_BIT);
        x = Math.max(0, Math.floor(s.part[0]));
        y = Math.max(0, Math.floor(s.part[1]));
        pw = Math.min(w, Math.ceil(s.part[0] + s.part[2])) - x;
        ph = Math.min(h, Math.ceil(s.part[1] + s.part[3])) - y;
        if (!first) y = h - y - ph;
      }
      gl.viewport(x, y, pw, ph);
      gl.useProgram(s.program.it);
      gl.uniform1f(s.program.flip, to || first ? 0 : h);
      for (const [unit, t] of [s.source === -1 ? picture : black, a?.[0] ?? black, b?.[0] ?? black, ...[1, 2, 3].map(i => a?.[i]), ...[1, 2, 3].map(i => b?.[i])].entries()) {
        if (!t) continue;
        gl.activeTexture(gl.TEXTURE0 + unit);
        gl.bindTexture(gl.TEXTURE_2D, t);
      }
      gl.bindBufferBase(gl.UNIFORM_BUFFER, 0, s.buffer);
      gl.bufferSubData(gl.UNIFORM_BUFFER, plan.timeAt, time);
      gl.bufferSubData(gl.UNIFORM_BUFFER, plan.numberAt, count);
      gl.drawArrays(gl.TRIANGLES, 0, 3);
    }
    if (first) {
      gl.activeTexture(gl.TEXTURE0);
      gl.bindTexture(gl.TEXTURE_2D, first.texture);
      gl.generateMipmap(gl.TEXTURE_2D);
      gl.bindFramebuffer(gl.FRAMEBUFFER, null);
      gl.viewport(0, 0, w, h);
      gl.useProgram(first.program.it);
      gl.uniform1f(first.program.flip, h);
      gl.uniform1f(gl.getUniformLocation(first.program.it, 'Level'), Math.log2(1 / scale));
      gl.drawArrays(gl.TRIANGLES, 0, 3);
    }
    if (timed) gl.endQuery(clock.TIME_ELAPSED_EXT);
    if (!seen) { seen = true; follow(); say({ works: true }); }
  }

  /** How long the graphics card takes, for one picture at a time. A filter that is too slow for the video is asked for again, and does with less if it can. */
  function measured() {
    if (!clock) return false;
    if (asking) {
      if (!gl.getQueryParameter(asking, gl.QUERY_RESULT_AVAILABLE)) return false;
      if (!gl.getParameter(clock.GPU_DISJOINT_EXT) && asking.plan === plan) took.push(gl.getQueryParameter(asking, gl.QUERY_RESULT) / 1e6);
      gl.deleteQuery(asking);
      asking = null;
      if (took.length >= 24 && between.length >= 24) {
        const middle = v => v.sort((a, b) => a - b)[v.length >> 1];
        cost = middle(took);
        if (slow < 3 && cost > Math.min(middle(between) * .5, 16)) { slow++; ask(true); }
        took = [];
        between = [];
      }
    }
    asking = gl.createQuery();
    asking.plan = plan;
    gl.beginQuery(clock.TIME_ELAPSED_EXT, asking);
    return true;
  }

  // ---- Which video, and when ----

  function each(v) {
    frame = v.requestVideoFrameCallback((_, m) => {
      if (film !== v || !on) return;
      each(v);
      const gap = (m.mediaTime - before) * 1000 / (v.playbackRate || 1) / Math.max(1, m.presentedFrames - told);
      if (gap > 0 && gap < 200) between.push(gap);
      [before, told] = [m.mediaTime, m.presentedFrames];
      draw(); });
  }
  const gone = e => { if (e.target === film) { hide(); wrong = null; checked = 0; look.last = -1e9; if (slow) { slow = 0; asked = ''; } } }; // Another video in the same player. Its first picture brings the canvas back.
  function take(v) {
    if (film) { film.cancelVideoFrameCallback(frame); film.removeEventListener('emptied', gone); }
    hide();
    canvas?.remove();
    film = v;
    asked = '';
    wrong = null;
    checked = slow = 0;
    [took, between] = [[], []];
    if (!v) return;
    v.addEventListener('emptied', gone);
    each(v);
  }
  function look() {
    if (!on) return;
    looking = requestAnimationFrame(look);
    try {
      if (!film?.isConnected || !film.videoWidth || performance.now() - (look.last ?? -1e9) > 250) {
        look.last = performance.now();
        const v = find();
        if (v !== film) take(v);
        if (v) known();
      }
      if (!film || wrong) return;
      if (film.mediaKeys) { fail('protected'); return; }
      follow();
      ask();
      prepare();
      if (due) draw();
    } catch (x) { fail(String(x.message || x).slice(0, 200)); }
  }
  look();

  window.__vibecastFilter = {
    use(p) { try { use(p); } catch (x) { fail(String(x.message || x).slice(0, 200)); } },
    /** Another filter, preset or setting. */
    again() { wrong = null; slow = 0; ask(true); },
    /** This filter has nothing for a website, so the video is seen as it is. */
    rest,
    off() {
      on = false;
      cancelAnimationFrame(looking);
      take(null);
      gl?.getExtension('WEBGL_lose_context')?.loseContext(); // Its memory goes at once.
      canvas = gl = null;
      delete window.__vibecastFilter;
    },
    state: () => ({ film: !!film, seen, wrong, hdr, number, slow, cost, of, size: canvas && [canvas.width, canvas.height], steps: plan?.turns[0].map(s => s.shader), context: gl }),
  };
})();
