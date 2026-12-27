// Gives a service's subtitles the look chosen in VibeCast. The rules come from SubtitleStyle.cs. Only looks: words and places stay the player's own.
(() => {
  if (window.__vibecastSubtitles) return;
  const sheet = new CSSStyleSheet();
  const put = root => { if (!root.adoptedStyleSheets.includes(sheet)) root.adoptedStyleSheets = [...root.adoptedStyleSheets, sheet]; };
  let where = null; // The elements with the words, as a selector.
  /** size is null while the service keeps its own look. For YouTube, see below. */
  window.__vibecastSubtitles = (css, size, words) => { sheet.replaceSync(css); put(document); window.__vibecastSubtitles.size = size; if (words) where = words; };
  for (const when of ['DOMContentLoaded', 'load']) addEventListener(when, () => put(document)); // A page may have set sheets of its own meanwhile.

  // The lines that were on the screen are remembered here, on this page only, so that somebody can ask what was just said.
  if (window === window.top) {
    let film = '', lines = [], before = [];
    const now = () => { try { return window.__vibecastTv?.now?.() || window.__vibecastTv?.now?.(true) || null; } catch { return null; } }; // Its player may not be ready.
    const shown = () => {
      const found = where ? [...document.querySelectorAll(where)] : [], all = found.filter(e => !found.some(o => o !== e && o.contains(e))).map(e => e.innerText);
      for (const v of document.querySelectorAll('video')) for (const t of v.textTracks) if (t.mode === 'showing') for (const c of t.activeCues || []) all.push(c.text || '');
      return all.map(t => t.replace(/<[^>]*>/g, '').replace(/\s+/g, ' ').trim()).filter(Boolean);
    };
    setInterval(() => {
      if (document.hidden) return;
      const words = shown();
      if (words.join('\n') === before.join('\n')) return;
      const fresh = words.filter(w => !before.includes(w)), old = before;
      before = words;
      if (!fresh.length) return;
      const on = now();
      if (!on || on.busy) { before = []; return; }
      if (on.url !== film) { film = on.url; lines = []; }
      for (const w of fresh) {
        // Automatic subtitles write a line word by word.
        const grown = old.find(o => w.startsWith(o)), last = grown && lines.findLast(l => l[1] === grown);
        if (last) last[1] = w;
        else if (!lines.some(l => l[1] === w && Math.abs(l[0] - on.at / 1000) < 8)) lines.push([on.at / 1000, w]);
      }
      if (lines.length > 4000) lines.splice(0, lines.length - 4000);
    }, 400);
    // Since when the film in front is there, so that it is told apart from the next one, which its player asks about early.
    let known = '', since = 0;
    setInterval(() => { const on = !document.hidden && now(), key = on && `${on.url} ${on.title}`; if (key && key !== known) { known = key; since = Date.now(); } }, 1000);
    window.__vibecastSubtitles.since = () => since || null;
    /** What was said until now, as [seconds, words]. whole: from the beginning, and not only what was on the screen. */
    window.__vibecastSubtitles.said = () => {
      const all = window.__vibecastSaid?.(), on = now();
      return all ? { whole: true, lines: all } : { whole: false, lines: on && on.url === film ? lines.filter(l => l[0] * 1000 <= on.at + 1000).sort((a, b) => a[0] - b[0]) : [] };
    };
  }
  // YouTube's player lays its subtitles out by a size of its own, so that one is set. It answers only once a video has subtitles.
  if (window === window.top && location.hostname === 'www.youtube.com') {
    const sizes = window.__vibecastSubtitles.sizes = { small: ['Small', -1], normal: ['Normal', 0], large: ['Large', 1], larger: ['Very large', 2] };
    let done; // The player never tells its size, so what it was given is kept here, for each video.
    setInterval(() => {
      const player = document.querySelector('.ytp-caption-segment') && document.querySelector('#movie_player'), want = sizes[window.__vibecastSubtitles.size]?.[1];
      if (!player?.setOption || (want === undefined && !done)) return; // Its own look, and never touched.
      const now = want === undefined ? '' : want + ' ' + player.getVideoData?.()?.video_id;
      if (now === done) return;
      player.setOption('captions', 'fontSize', want ?? 0);
      done = now;
    }, 500);
  }
  // These players are made of web components, which the page's own rules don't reach.
  if (/^(tv\.apple|www\.disneyplus|www\.hulu)\.com$/.test(location.hostname)) {
    const attach = Element.prototype.attachShadow;
    Element.prototype.attachShadow = function (...how) { const root = attach.apply(this, how); put(root); return root; };
  }
})();
