// YouTube in 5.1. YouTube offers its own player Dolby Digital with six channels, for videos that were uploaded with them, but in a browser that player
// never takes it. It asks whether 99 channels would work, Edge says yes to any number, and so it trusts none of these answers. With a true answer it goes on
// to ask about Dolby, and takes 5.1 by itself where Edge can decode it. Nothing is said to work here that does not.
(() => {
  if (window !== window.top || window.__vibecastSpeakers || !window.MediaSource) return;
  const dolby = /codecs="?(ec-3|ac-3)/, most = 8, ask = MediaSource.isTypeSupported, patience = 5000;
  if (!['ec-3', 'ac-3'].some(c => ask.call(MediaSource, `audio/mp4; codecs="${c}"`))) return;
  // Once it went wrong, this window stays with stereo.
  const failed = 'vibecast-surround-failed', kept = () => { try { return !!sessionStorage.getItem(failed); } catch { return false; } };
  if (kept()) return;
  let given = false;
  /** Nobody is to sit there without sound: the page loads once more, with YouTube's stereo, and goes on where it was. */
  function stereo(why) {
    if (given) return;
    try { sessionStorage.setItem(failed, '1'); } catch { return; } // It would come back to the same place for ever.
    if (!kept()) return;
    given = true;
    console.warn('VibeCast', `5.1 did not play, so it goes on in stereo: ${why}`);
    if (location.pathname !== '/watch') return;
    const u = new URL(location.href), at = Math.floor(document.querySelector('#movie_player video')?.currentTime || 0);
    if (at > 0 && !document.querySelector('#movie_player.ad-showing')) u.searchParams.set('t', `${at}s`);
    location.replace(u);
  }
  MediaSource.isTypeSupported = function (type) {
    // Only with a sound output that can play it, for otherwise the stereo that YouTube made is the better one.
    return !(window.__vibecastSurround && +/channels=(\d+)/.exec(type)?.[1] > most) && ask.call(this, type);
  };

  // Edge looks at the speakers only when a sound begins, and mixes it down for good when Windows is set to stereo then. So the first piece of a sound
  // in 5.1 waits until VibeCast has set Windows to surround. That takes a moment only for the first such video.
  const waiting = new Map();
  let turn = 0;
  const say = m => window.chrome?.webview?.postMessage({ vibecast: 'surround', ...m });
  function speakers() {
    const n = ++turn;
    return new Promise(done => {
      waiting.set(n, done);
      setTimeout(done, patience); // The sound plays in any case.
      say({ on: true, turn: n });
    }).finally(() => waiting.delete(n));
  }
  window.__vibecastSpeakers = n => waiting.get(n)?.();

  const six = new WeakSet(), { addSourceBuffer } = MediaSource.prototype, { appendBuffer, abort, changeType } = SourceBuffer.prototype;
  const updating = Object.getOwnPropertyDescriptor(SourceBuffer.prototype, 'updating').get, held = new WeakMap();
  let sound = false;
  function hold(buffer) {
    const h = { data: null };
    held.set(buffer, h);
    six.add(buffer);
    sound = true;
    speakers().then(() => {
      if (held.get(buffer) !== h) return;
      held.delete(buffer);
      if (!h.data) return;
      try { appendBuffer.call(buffer, h.data); }
      catch (x) { console.warn('VibeCast', 'the sound in 5.1 did not go on:', x); buffer.dispatchEvent(new Event('error')); buffer.dispatchEvent(new Event('updateend')); }
    });
  }
  MediaSource.prototype.addSourceBuffer = function (type) {
    if (!dolby.test(type)) return addSourceBuffer.call(this, type);
    let buffer;
    try { buffer = addSourceBuffer.call(this, type); } catch (x) { stereo(x.name); throw x; }
    hold(buffer);
    return buffer;
  };
  SourceBuffer.prototype.changeType = function (type) {
    changeType.call(this, type);
    if (dolby.test(type)) { if (!six.has(this)) hold(this); } else six.delete(this);
  };
  SourceBuffer.prototype.appendBuffer = function (data) {
    const h = held.get(this);
    if (!h) return appendBuffer.call(this, data);
    if (h.data) throw new DOMException('Still adding the piece before.', 'InvalidStateError'); // As Edge itself says it.
    h.data = ArrayBuffer.isView(data) ? data.slice() : data.slice(0);
  };
  SourceBuffer.prototype.abort = function () {
    const h = held.get(this);
    if (h) h.data = null;
    return abort.call(this);
  };
  Object.defineProperty(SourceBuffer.prototype, 'updating', { configurable: true, enumerable: true, get() { return !!held.get(this)?.data || updating.call(this); } });

  const mine = v => sound && location.pathname === '/watch' && v?.matches?.('#movie_player video') && dolby.test(`codecs=${/(ec|ac)-3/.exec(v.closest('#movie_player').getStatsForNerds?.()?.codecs || '')?.[0]}`);
  document.addEventListener('error', e => { const x = e.target?.error; if (x && (x.code === 3 || x.code === 4) && mine(e.target)) stereo(`error ${x.code}`); }, true);
  // The picture can go on without its sound. While it plays, Edge counts what it has decoded.
  let last = null, silent = 0;
  document.addEventListener('timeupdate', e => {
    const v = e.target, count = v.webkitAudioDecodedByteCount;
    if (given || count === undefined || !mine(v)) { last = null; return; }
    const went = last?.v === v ? v.currentTime - last.at : 0;
    silent = last?.v !== v || count !== last.count || v.seeking ? 0 : went > 0 && went < 1.5 ? silent + went : silent;
    last = { v, count, at: v.currentTime };
    if (silent > 3) stereo('nothing was decoded');
  }, true);

  // Back from the home page, where Windows was set back meanwhile.
  document.addEventListener('playing', e => { if (sound && e.target.closest?.('#movie_player') && location.pathname === '/watch') say({ on: true, turn: 0 }); }, true);
  // Nothing that plays needs it any more.
  document.addEventListener('yt-navigate-finish', () => { if (sound && location.pathname !== '/watch') { sound = false; say({ on: false }); } });
})();
