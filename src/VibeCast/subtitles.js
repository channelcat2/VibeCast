// Gives a service's subtitles the look chosen in VibeCast. The rules come from SubtitleStyle.cs. Only looks: words and places stay the player's own.
(() => {
  if (window.__vibecastSubtitles) return;
  const sheet = new CSSStyleSheet();
  const put = root => { if (!root.adoptedStyleSheets.includes(sheet)) root.adoptedStyleSheets = [...root.adoptedStyleSheets, sheet]; };
  /** size is null while the service keeps its own look. For YouTube, see below. */
  window.__vibecastSubtitles = (css, size) => { sheet.replaceSync(css); put(document); window.__vibecastSubtitles.size = size; };
  for (const when of ['DOMContentLoaded', 'load']) addEventListener(when, () => put(document)); // A page may have set sheets of its own meanwhile.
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
