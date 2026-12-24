// Runs in every page and frame of a streaming service. Makes the site usable with arrows, OK and Back.
// It moves the browser's own focus and presses the site's own buttons. It does not touch how video is played.
(() => {
  if (window.__vibecast) return;
  const top = window === window.top;
  const send = (vibecast, more) => window.chrome?.webview?.postMessage({ vibecast, ...more });

  // ---- The mouse pointer ----

  // It is hidden from a key until the mouse moves. The app decides for all pages and windows, and knows whether the mouse really moved.
  let still = false;
  const unseen = new CSSStyleSheet();
  unseen.replaceSync('html[vibecast-still], html[vibecast-still] * { cursor: none !important }');
  function setStill(on) {
    still = on;
    if (!document.documentElement) { new MutationObserver((_, o) => { if (document.documentElement) { o.disconnect(); setStill(still); } }).observe(document, { childList: true }); return; }
    if (!document.adoptedStyleSheets.includes(unseen)) document.adoptedStyleSheets.push(unseen);
    document.documentElement.toggleAttribute('vibecast-still', on);
  }
  setStill(true); // Until the app answers.
  send('pointer');
  addEventListener('keydown', e => { if (e.isTrusted && !still && !e.ctrlKey && !e.altKey && !e.metaKey && e.key !== 'Shift' && e.key !== 'Control' && e.key !== 'Alt') send('pointer', { what: 'key' }); }, { capture: true, passive: true });
  addEventListener('pointerdown', e => { if (e.isTrusted && still) send('pointer', { what: 'click' }); }, { capture: true, passive: true });
  addEventListener('pointermove', e => { if (e.isTrusted && still) send('pointer', { what: 'move' }); }, { capture: true, passive: true });

  // The player's own buttons, for the services that have a page around the player.
  const fullscreenButton = '.ytp-fullscreen-button, [data-a-target="player-fullscreen-button"], [data-testid="fullscreen-button"], [data-testid="vilos-fullscreen_button"], '
    + 'button[aria-label="Full screen" i], button[aria-label="Fullscreen" i], button[aria-label="Enter full screen" i], button[aria-label="Enter fullscreen" i], .fullscreen-icon, [data-testid="player-ux-fullscreen-button"], [class*="atvwebplayersdk-fullscreen-button"]';
  const skipButton = '.ytp-skip-ad-button, .ytp-ad-skip-button-modern, [data-uia^="player-skip"], [data-uia^="next-episode-seamless"], [data-testid="skipButton"], [data-testid="skipIntroIcon"], '
    + '.skip__button, [data-testid="player-ux-skip-button"], [class*="atvwebplayersdk-skipelement-button"], .SkipButton, [aria-label^="Skip intro" i], [aria-label^="Skip recap" i], [aria-label^="Skip credits" i], button:not([aria-hidden="true"]):has([data-testid^="skip-"])';
  const watchPage = () =>
    /youtube\.com$/.test(location.hostname) ? location.pathname === '/watch' || location.pathname.startsWith('/live/')
    : /twitch\.tv$/.test(location.hostname) ? /^\/\w+\/clip\/[\w-]+\/?$/.test(location.pathname) || !!document.querySelector(fullscreenButton) && /^\/(videos\/\d+|[^/]+)\/?$/.test(location.pathname) && !/^\/(directory|search|settings)/.test(location.pathname)
    : /crunchyroll\.com$/.test(location.hostname) ? /\/watch\//.test(location.pathname)
    : /disneyplus\.com$/.test(location.hostname) ? /\/(video|play)\//.test(location.pathname)
    : /hulu\.com$/.test(location.hostname) ? /^\/watch\//.test(location.pathname)
    : /(hbo)?max\.com$/.test(location.hostname) ? /^\/video\/watch\//.test(location.pathname)
    : /primevideo\.com$/.test(location.hostname) ? (p => !!p && area(p) > innerWidth * innerHeight * 0.5)(document.querySelector('#dv-web-player')) // Always there, but only large while it plays.
    : apple ? /\/(show|movie|episode)\/[^/]+\/umc\./.test(location.pathname) && videos().some(v => area(v) > innerWidth * innerHeight * 0.5) // A player laid over the page of the title.
    : false;

  const selector = 'a[href], button, input:not([type=hidden]), select, textarea, summary, [contenteditable=true], [role=button], [role=link], [role=menuitem], [role=menuitemradio], [role=menuitemcheckbox], [role=tab], [role=option], [role=slider], [tabindex]:not([tabindex="-1"]), iframe';
  const textTypes = /^(text|search|email|password|tel|url|number|)$/;
  const isText = e => !!e && (e.tagName === 'TEXTAREA' || e.isContentEditable || (e.tagName === 'INPUT' && textTypes.test(e.getAttribute('type') || '')));

  // One choice for each video: these boxes hold a picture, a title, a channel and a menu that all belong together.
  const cards = /youtube\.com$/.test(location.hostname)
    ? 'ytd-rich-item-renderer, ytd-video-renderer, ytd-compact-video-renderer, ytd-grid-video-renderer, ytd-playlist-renderer, ytd-playlist-video-renderer, ytd-channel-renderer, ytd-ad-slot-renderer, ytm-shorts-lockup-view-model, yt-lockup-view-model'
    : /twitch\.tv$/.test(location.hostname) ? 'article' : null;
  function cardOf(e) {
    let card = null;
    for (let c = cards && e?.closest?.(cards); c; c = c.parentElement?.closest(cards)) card = c;
    return card;
  }

  // ---- Video ----

  // The page already covers the window, so when the browser refuses real full screen, the player can be laid over its page instead.
  let filled = null;
  const full = () => document.fullscreenElement || (filled?.isConnected && filled.matches(':popover-open') ? filled : null);
  const playerBox = () => document.querySelector('#movie_player, .video-player__container, [class*="video-player-wrapper"]') || mainVideo()?.parentElement;
  /** YouTube makes its whole page full screen. Pressed too early, the page does, but the player stays small in it. */
  const covered = () => !!full() && (full() !== document.documentElement || area(playerBox()) > innerWidth * innerHeight * 0.9);
  function fill() {
    const e = playerBox();
    if (!e || covered() || !watchPage() || window.__vibecastTv?.small) return;
    filled = e;
    e.dataset.vibecastStyle ??= e.getAttribute('style') || '';
    e.setAttribute('popover', 'manual');
    for (const [k, v] of Object.entries({ position: 'fixed', inset: '0', width: '100vw', height: '100vh', 'max-width': 'none', 'max-height': 'none', margin: '0', padding: '0', border: '0', background: '#000', overflow: 'hidden' })) e.style.setProperty(k, v, 'important');
    e.showPopover();
    document.documentElement.style.setProperty('overflow', 'hidden', 'important'); // No scroll bar beside the film.
    dispatchEvent(new Event('resize'));
  }
  function unfill() {
    const e = filled;
    filled = null;
    if (!e) return;
    if (e.matches(':popover-open')) e.hidePopover();
    e.removeAttribute('popover');
    e.setAttribute('style', e.dataset.vibecastStyle || '');
    delete e.dataset.vibecastStyle;
    document.documentElement.style.removeProperty('overflow');
    dispatchEvent(new Event('resize'));
  }
  if (top) document.addEventListener('fullscreenerror', fill);
  let left = -1e9; // When Back last left a film.
  const keep = () => { if (performance.now() - left > 1500) fill(); }; // More than once, because YouTube moves its player about as full screen ends.
  if (top) document.addEventListener('fullscreenchange', () => {
    if (document.fullscreenElement === document.documentElement && filled?.matches(':popover-open')) {
      // YouTube takes a moment to make its player large in there. Until then the player stays over its page.
      const e = filled;
      e.hidePopover();
      e.showPopover();
      dispatchEvent(new Event('resize'));
      setTimeout(() => { if (document.fullscreenElement && filled === e) unfill(); }, 700);
    } else if (document.fullscreenElement) unfill();
    // The YouTube screen has no page around a film to go back to, so the film keeps the window however full screen ended.
    else if (window.__vibecastWatch && performance.now() - left > 1500) for (const ms of [0, 100, 400, 1000]) setTimeout(keep, ms);
  });

  // Apple TV keeps its player inside web components. Their videos are looked for there too, but not its muted previews of titles.
  const apple = location.hostname === 'tv.apple.com';
  let hosts = [], hostsAt = -1e9;
  const videos = () => {
    if (!apple) return [...document.querySelectorAll('video')];
    if (performance.now() - hostsAt > 1000) { hosts = [...document.querySelectorAll('*')].filter(e => e.shadowRoot && e.localName !== 'amp-background-video'); hostsAt = performance.now(); }
    return [...document.querySelectorAll('video'), ...hosts.flatMap(h => [...h.shadowRoot.querySelectorAll('video')])].filter(v => !v.closest('amp-background-video'));
  };
  const area = e => { const r = e.getBoundingClientRect(); return Math.max(0, Math.min(r.right, innerWidth) - Math.max(r.left, 0)) * Math.max(0, Math.min(r.bottom, innerHeight) - Math.max(r.top, 0)); };
  const mainVideo = () => videos().filter(v => v.readyState > 0 || v.currentSrc).sort((a, b) => area(b) - area(a))[0];
  /** A video that fills the view, as opposed to a preview on a browsing page. */
  // These sites play a trailer across the top of a title's page. Only their real player is one.
  const trailers = /(^|\.)(disneyplus\.com|hulu\.com|(hbo)?max\.com|primevideo\.com|tv\.apple\.com)$/.test(location.hostname);
  const player = () => {
    if (trailers && !watchPage()) return null;
    const v = mainVideo();
    return v && (full() || area(v) > innerWidth * innerHeight * 0.7) && v.duration > 0 ? v : null;
  };

  // ---- Moving the focus ----

  let mine, mineAt = '', pressed = -1e9; // The choice the person made, and the page it was made on.
  const opened = new Map(); // The last choice on each page, to return to it after Back.
  // Not on every address change: sites also rewrite the address of the page you are on.
  window.navigation?.addEventListener('currententrychange', e => { if (e.navigationType !== 'replace') mineAt = ''; if (!watchPage()) asked = ''; }); // The same film may be opened again later.
  let remote = false, controlsUntil = 0, typed = false;
  let ring;

  function drawRing() {
    const e = deepActive();
    const show = remote && e && e !== document.body && e.tagName !== 'IFRAME' && (!player() || controlsOpen());
    if (!show) { if (ring?.matches(':popover-open')) { ring.hidePopover(); ring.style.display = 'none'; } return; }
    if (!ring?.isConnected) {
      ring = document.createElement('div');
      ring.setAttribute('popover', 'manual');
      ring.style.cssText = 'all:initial;position:fixed;margin:0;padding:0;border:5px solid #E5A00D;border-radius:14px;background:transparent;pointer-events:none;box-sizing:border-box;box-shadow:0 0 0 2px rgba(0,0,0,.7),0 0 26px rgba(229,160,13,.55);overflow:visible';
      document.documentElement.append(ring);
    }
    if (!ring.matches(':popover-open')) { ring.style.display = 'block'; ring.showPopover(); }
    const r = place(e);
    ring.style.left = r.left - 6 + 'px'; ring.style.top = r.top - 6 + 'px';
    ring.style.width = r.width + 12 + 'px'; ring.style.height = r.height + 12 + 'px';
  }
  let ringUntil = 0, ringOn = false;
  // Follows scrolling and animation for a moment after a key, then stops, so a playing film costs nothing.
  function follow(ms = 900) {
    ringUntil = performance.now() + ms;
    if (ringOn) return;
    ringOn = true;
    const step = () => { drawRing(); if (performance.now() < ringUntil) requestAnimationFrame(step); else ringOn = false; };
    requestAnimationFrame(step);
  }

  const deepActive = () => { let e = document.activeElement; while (e?.shadowRoot?.activeElement) e = e.shadowRoot.activeElement; return e; };

  /** A link can be a thin strip around a large picture. Use what the person sees. */
  function box(e) {
    const r = e.getBoundingClientRect();
    if (r.width > 8 && r.height > 8) return r;
    for (const c of e.children) { const k = c.getBoundingClientRect(); if (k.width > 8 && k.height > 8) return k; }
    return r;
  }

  /** Where a choice is on screen: the whole video box for anything in one. */
  function place(e) {
    const r = cardOf(e)?.getBoundingClientRect();
    return r && r.width > 8 && r.height > 8 ? r : box(e);
  }

  function roots(scope) {
    const found = [scope];
    for (const e of scope.querySelectorAll('*')) if (e.shadowRoot) found.push(...roots(e.shadowRoot));
    return found;
  }

  function scope() {
    if (full()) return full();
    const open = [...document.querySelectorAll('dialog:modal, [role=dialog][aria-modal=true], [aria-modal=true]')].filter(d => area(d) > 5000);
    return open.at(-1) || document;
  }

  function candidates() {
    const links = new Map(), inCard = new Map(), list = [];
    for (const root of roots(scope())) for (const e of root.querySelectorAll(selector)) {
      if (e.disabled || e.getAttribute('aria-disabled') === 'true' || (e.tagName === 'A' ? e.parentElement : e)?.closest('[inert], [aria-hidden=true]')) continue; // Picture links are often hidden from screen readers, because the title repeats them.
      const r = box(e);
      if (r.width < 9 || r.height < 9) continue;
      const x = (r.left + r.right) / 2, y = (r.top + r.bottom) / 2;
      // Sideways, only what is in view: rows have their own arrow buttons. Up and down, a little beyond.
      if (x < 0 || x > innerWidth || y < -innerHeight * 1.5 || y > innerHeight * 2.5) continue;
      if (!e.checkVisibility({ opacityProperty: e.tagName !== 'INPUT', visibilityProperty: true })) continue;
      if (e.tagName === 'IFRAME' && r.width * r.height < 40000) continue;
      const c = { e, r, size: r.width * r.height };
      const card = cardOf(e);
      if (card) {
        // The largest link opens the video. The small ones beside it only get in the way of the arrows.
        if (e.tagName !== 'A') continue;
        const other = inCard.get(card);
        if (other && other.size >= c.size) continue;
        if (other) list.splice(list.indexOf(other), 1);
        c.r = place(e);
        c.card = card;
        inCard.set(card, c);
        list.push(c);
        continue;
      }
      // Picture and title often link to the same page. Keep the larger one.
      const key = e.tagName === 'A' && !/#$/.test(e.href) ? e.href.split('&')[0] : null;
      const twin = key && links.get(key);
      if (twin && Math.abs(twin.r.top - r.top) < 700 && Math.abs(twin.r.left - r.left) < 400) {
        if (e === deepActive() || (c.size > twin.size && twin.e !== deepActive())) { list[list.indexOf(twin)] = c; links.set(key, c); }
        continue;
      }
      if (key) links.set(key, c);
      list.push(c);
    }
    // A box that only wraps another choice is not a choice of its own.
    return list.filter(c => c.card || c.e.tagName === 'A' || c.e.tagName === 'BUTTON' || !list.some(o => o !== c && c.e.contains(o.e) && o.size > c.size * 0.6));
  }

  const onTop = c => {
    // A bar fixed to the top can cover part of it, so one visible spot is enough.
    return [0.5, 0.85, 0.15].some(part => seen(c, c.r.top + (c.r.bottom - c.r.top) * part));
  };
  const seen = (c, y) => {
    const x = Math.min(innerWidth - 1, Math.max(0, (c.r.left + c.r.right) / 2));
    if (y < 0 || y >= innerHeight) return true; // Not in view yet.
    let hit = document.elementFromPoint(x, y);
    while (hit?.shadowRoot) { const inner = hit.shadowRoot.elementFromPoint(x, y); if (!inner || inner === hit) break; hit = inner; }
    if (!hit || (c.card || c.e).contains(hit) || hit.contains(c.e)) return true;
    const near = c.e.parentElement?.parentElement;
    return !!near && near !== document.body && near.contains(hit);
  };

  function move(dir) {
    const now = deepActive();
    const here = cardOf(now);
    const all = candidates().filter(c => c.e !== now && !(here && c.card === here));
    // Sites put the focus on some button of their own when a page opens. That is not where the person was.
    const chosen = now === mine || location.href === mineAt || isText(now);
    const inPlace = chosen && now && now !== document.body && now.isConnected ? place(now) : null;
    const visible = inPlace && inPlace.width > 0 && inPlace.bottom > -innerHeight && inPlace.top < innerHeight * 2;
    let from = inPlace;
    // Nothing chosen yet: take the last choice on this page, or the first thing in its main part.
    const start = () => {
      const main = document.querySelector('ytd-page-manager') || document.querySelector('main, [role=main]');
      const first = all.filter(c => c.r.top >= 0 && c.r.bottom <= innerHeight + 200 && onTop(c));
      const inside = first.filter(c => main?.contains(c.e));
      const before = all.find(c => c.e.href && c.e.href === opened.get(location.href));
      const byPlace = (a, b) => Math.round((a.r.top - b.r.top) / 40) || a.r.left - b.r.left;
      const pick = before || inside.filter(c => c.card && !c.card.matches('ytd-ad-slot-renderer') && !c.card.querySelector('ytd-ad-slot-renderer')).sort(byPlace)[0] || inside.filter(c => c.size > 12000).sort((a, b) => a.r.top - b.r.top || a.r.left - b.r.left)[0] || inside[0] || first[0];
      if (pick) focus(pick.e); else scrollPage(dir);
    };
    if (!visible) { start(); return; }
    const sideways = dir === 'ArrowLeft' || dir === 'ArrowRight', sign = dir === 'ArrowRight' || dir === 'ArrowDown' ? 1 : -1;
    const [lo, hi, side1, side2] = sideways ? ['left', 'right', 'top', 'bottom'] : ['top', 'bottom', 'left', 'right'];
    const scored = [];
    for (const c of all) {
      const ahead = sign > 0 ? c.r[lo] - from[hi] : from[lo] - c.r[hi];
      const centre = sign * ((c.r[lo] + c.r[hi]) - (from[lo] + from[hi])) / 2;
      if (centre <= 2 || ahead < -Math.min(c.r[hi] - c.r[lo], from[hi] - from[lo]) * 0.5) continue;
      const overlap = Math.min(c.r[side2], from[side2]) - Math.max(c.r[side1], from[side1]);
      if (sideways && overlap <= 0) continue; // Left and Right stay on the line.
      const off = overlap > 0 ? 0 : -overlap;
      const drift = Math.abs(c.r[side1] - from[side1]);
      scored.push({ c, score: Math.max(0, ahead) + off * 2 + drift * 0.2 });
    }
    scored.sort((a, b) => a.score - b.score);
    const best = scored.slice(0, 12).find(s => onTop(s.c));
    if (best) { focus(best.c.e, sideways); return; }
    if (!sideways) { scrollPage(dir); return; }
    // The side menu is often shorter than the page, so it need not be level with the choice.
    const menu = 'ytd-guide-renderer, ytd-mini-guide-renderer, nav, aside, [role=navigation]';
    if (now.closest(menu)) { if (dir === 'ArrowRight') start(); return; }
    const side = dir === 'ArrowLeft' && all.filter(c => c.e.closest(menu) && c.r.right <= from.left && c.r.top >= 0 && c.r.bottom <= innerHeight && onTop(c))
      .sort((a, b) => Math.abs(a.r.top - from.top) - Math.abs(b.r.top - from.top))[0];
    if (side) focus(side.e, true);
  }

  function scrollPage(dir) {
    const by = dir === 'ArrowDown' ? 0.6 : dir === 'ArrowUp' ? -0.6 : 0;
    if (!by) return;
    let e = deepActive();
    while (e && !(e.scrollHeight > e.clientHeight + 10 && /auto|scroll/.test(getComputedStyle(e).overflowY))) e = e.parentElement;
    (e || [...document.querySelectorAll('[data-simplebar] .simplebar-scroll-content, main, [role=main]')].find(s => s.scrollHeight > s.clientHeight + 10 && /auto|scroll/.test(getComputedStyle(s).overflowY)) || window)
      .scrollBy({ top: innerHeight * by, behavior: 'smooth' });
  }

  function focus(e, sideways) {
    if (!e.matches('a[href], button, input, select, textarea, summary, iframe, [tabindex], [contenteditable]')) e.tabIndex = 0;
    typed = false;
    [mine, mineAt] = [e, location.href];
    if (e.href) opened.set(location.href, e.href);
    e.focus({ preventScroll: true });
    // Sites show previews and hidden buttons on hover.
    const r = place(e), at = { bubbles: true, composed: true, clientX: (r.left + r.right) / 2, clientY: (r.top + r.bottom) / 2 };
    if (!sideways || r.top < 0 || r.bottom > innerHeight) (cardOf(e) || e).scrollIntoView({ block: 'center', inline: 'nearest', behavior: 'smooth' });
    if (controlsOpen()) { e.dispatchEvent(new MouseEvent('mousemove', at)); }
    follow();
  }

  // ---- The player's controls ----

  const controlsOpen = () => performance.now() < controlsUntil;
  let woke = -1e9;
  const wake = () => {
    if (!player()) return;
    woke = performance.now();
    send('wake'); // Players show their controls when the pointer moves over them.
  };
  function openControls() {
    const first = !controlsOpen();
    controlsUntil = performance.now() + 8000;
    wake();
    setTimeout(() => { if (!controlsOpen()) { deepActive()?.blur?.(); drawRing(); } }, 8100);
    return first;
  }
  /** Starts on the skip button, or else on the first button of the bottom row, once the controls have faded in. */
  function firstControl(tries = 12) {
    if (!controlsOpen()) return;
    const c = candidates().filter(c => c.r.top >= 0 && c.r.bottom <= innerHeight);
    const b = c.find(c => c.e.matches(skipButton))
      || c.filter(c => c.e.tagName === 'BUTTON' || c.e.getAttribute('role') === 'button').sort((a, b) => Math.round((b.r.bottom - a.r.bottom) / 30) || a.r.left - b.r.left)[0];
    if (b) focus(b.e); else if (tries > 0) setTimeout(firstControl, 80, tries - 1);
  }
  function closeControls() { controlsUntil = 0; deepActive()?.blur?.(); follow(200); }

  // ---- Keys ----

  const stop = e => { e.preventDefault(); e.stopImmediatePropagation(); };

  addEventListener('keydown', e => {
    if (!e.isTrusted || e.ctrlKey || e.altKey || e.metaKey) return;
    const active = deepActive(), text = isText(active), key = e.key;
    const arrow = key.startsWith('Arrow');
    if (key === 'BrowserBack' || key === 'GoBack' || (key === 'Backspace' && !text)) { stop(e); if (!e.repeat) api.back(); return; }
    if (text && !arrow && key !== 'Enter') { typed = true; return; }
    if (arrow || key === 'Enter') remote = true;

    const v = player();
    if (v && !text && isFixed() && /^([jkl0-9,.]|Home|End|Media.*)$/i.test(key)) { stop(e); if (!e.repeat) api.refuses(); return; } // Keys of the players themselves.
    if (v && !controlsOpen()) {
      if (key === 'ArrowUp' || key === 'ArrowDown') {
        stop(e);
        openControls();
        firstControl();
        return;
      }
      if (key === 'Enter' || (key === ' ' && !text)) {
        const skip = [...document.querySelectorAll(skipButton)].find(b => area(b) > 0);
        if (skip && key === 'Enter') { (skip.matches('button, a') ? skip : skip.querySelector('button, a') || skip).focus(); return; } // The key itself then presses it.
        stop(e);
        if (!e.repeat) { api.toggle(); wake(); }
        return;
      }
      // Left and Right are the site's own skip keys. Keep them away from a slider or button that still has the focus.
      if ((key === 'ArrowLeft' || key === 'ArrowRight') && api.refuses()) { stop(e); return; }
      if ((key === 'ArrowLeft' || key === 'ArrowRight') && active && active !== document.body && !active.contains(v)) active.blur();
      wake();
      return;
    }
    if (v) openControls();

    if (arrow) {
      const slider = active?.getAttribute?.('role') === 'slider' || (active?.tagName === 'INPUT' && active.type === 'range');
      if (slider && v && (key === 'ArrowLeft' || key === 'ArrowRight') && moves(active) && api.refuses()) { stop(e); return; }
      if ((slider || (text && (active.value || active.textContent))) && (key === 'ArrowLeft' || key === 'ArrowRight')) return;
      if (active?.tagName === 'SELECT' && active.matches(':open')) return;
      stop(e);
      move(key);
      return;
    }
    if (key === 'PageDown' || key === 'PageUp') { stop(e); scrollPage(key === 'PageDown' ? 'ArrowDown' : 'ArrowUp'); return; }
    if (key !== 'Enter') return;
    if (!active || active === document.body) { stop(e); move('ArrowDown'); return; }
    if (text) {
      // OK on a field opens the on-screen keyboard. Enter after typing on a real keyboard submits as usual.
      if (typed) { typed = false; tellEmail(active); return; }
      stop(e);
      if (!e.repeat) askKeyboard(active);
      return;
    }
    // Links and buttons react to Enter by themselves. Other things only to a click.
    if (!active.matches('a[href], button, input, select, summary')) { stop(e); if (!e.repeat) active.click(); }
    follow(1500);
  }, true);

  addEventListener('pointerdown', () => { pressed = performance.now(); }, { capture: true, passive: true });
  addEventListener('focusin', e => { if (performance.now() - pressed < 300) [mine, mineAt] = [e.target, location.href]; }, { capture: true, passive: true });
  addEventListener('pointermove', e => {
    if (!e.isTrusted || (!e.movementX && !e.movementY) || !remote || performance.now() - woke < 400) return;
    remote = false;
    drawRing();
  }, { capture: true, passive: true });
  for (const what of ['playing', 'focusout', 'fullscreenchange']) addEventListener(what, () => { if (remote) follow(); }, { capture: true, passive: true });
  addEventListener('scroll', () => { if (remote) follow(300); }, { capture: true, passive: true });

  // ---- Signing in ----

  const signInPage = () => top && (/^(sso\.crunchyroll|accounts\.google|auth\.(hbo)?max|auth\.hulu)\.com$/.test(location.hostname)
    || (/(^|\.)(netflix\.com|twitch\.tv)$/.test(location.hostname) && /\/login\b/i.test(location.pathname))
    || (/(^|\.)(disneyplus\.com|hulu\.com|(hbo)?max\.com)$/.test(location.hostname) && /\/(identity|login|sign-?in|enter-password|enter-email|welcome)\b/i.test(location.pathname))
    || (/(^|\.)amazon\.[a-z.]+$/.test(location.hostname) && /\/ap\/(signin|mfa|cvf)/.test(location.pathname)));
  /** What a field wants, so the on-screen keyboard can offer the right keys. */
  function kindOf(e) {
    if (!signInPage() || e?.tagName !== 'INPUT') return '';
    const about = `${e.name} ${e.id} ${e.autocomplete}`;
    return e.type === 'password' ? 'password' : /one-time|otp|code|pin\b/i.test(about) || e.inputMode === 'numeric' ? 'code' : e.type === 'email' || /mail|user|login|identifier/i.test(about) ? 'email' : '';
  }
  let asking = null; // The field the keyboard was opened for, until a key or a click reaches the page again.
  function askKeyboard(e) {
    const kind = kindOf(e);
    asking = kind ? e : null;
    send('keyboard', { kind, label: kind === 'email' && location.hostname === 'sso.crunchyroll.com' ? 'Your email. Crunchyroll sends a code to it.' : e.getAttribute('aria-label') || e.labels?.[0]?.textContent?.trim() || e.placeholder || '' });
  }
  for (const what of ['keydown', 'pointerdown']) addEventListener(what, () => { asking = null; }, true);
  /** The address is only passed on when it is sent, so the app can offer it on the next service. */
  const tellEmail = e => { if (kindOf(e) === 'email' && /^\S+@\S+\.\S+$/.test(e.value)) send('email', { label: e.value }); };
  const offered = new Set();
  /** Goes to the field that is waiting and opens the keyboard, once for each step. */
  function offerField() {
    if (!signInPage() || document.readyState !== 'complete' || document.hidden) return;
    // A cookie notice that arrives late takes the focus. What is typed belongs in the field.
    if (asking?.isConnected && !isText(deepActive())) focus(asking);
    // Netflix keeps a password field behind its button until it wants one, so the field must really be in front.
    const inFront = e => { const r = e.getBoundingClientRect(); return !!e.parentElement?.contains(document.elementFromPoint(r.x + r.width / 2, r.y + r.height / 2)); };
    const fields = [...document.querySelectorAll('input')].filter(e => kindOf(e) && !e.disabled && !e.value && area(e) > 900 && !e.closest('[aria-hidden=true], [inert]') && e.checkVisibility({ opacityProperty: true, visibilityProperty: true }) && inFront(e));
    const e = fields.find(f => f === deepActive()) || fields[0], step = e && location.pathname + kindOf(e);
    if (!e || offered.has(step)) return;
    offered.add(step);
    remote = true;
    focus(e);
    askKeyboard(e);
  }
  if (top) setInterval(offerField, 400);

  // ---- What the app may call ----

  // Somebody else decides about the party's film. VibeCast says so again and again while that is so, and a page that hears nothing any more is free.
  let fixedUntil = 0, keptUntil = 0;
  const isFixed = () => Date.now() < fixedUntil;
  // Media keys can reach the browser past every page. It asks the page's own handlers, or pauses the film without any.
  const session = navigator.mediaSession, handlers = {}, setHandler = session?.setActionHandler?.bind(session);
  const guarded = ['play', 'pause', 'stop', 'seekbackward', 'seekforward', 'seekto'];
  let guards = false;
  if (setHandler) session.setActionHandler = (what, how) => { if (guarded.includes(what)) { handlers[what] = how; if (guards) return; } setHandler(what, how); };
  function guard(on) {
    if (guards === on || !setHandler) return;
    guards = on;
    for (const what of guarded) setHandler(what, !on ? handlers[what] ?? null : more => {
      if (api.refuses()) return;
      if (handlers[what]) handlers[what](more); else if (what === 'play' || what === 'pause') api.toggle(what === 'play');
    });
  }

  let held = null, asked = '', lone = null;
  /** Lets a screen that lies over the page, such as the one for YouTube, answer first. */
  const taken = (what, more) => !dispatchEvent(Object.assign(new CustomEvent('vibecast', { cancelable: true, detail: what }), more));
  const api = {
    still(on) { setStill(!!on); inFrames('still', on); },
    /** Presses the button to skip the opening or an advert, if one is offered. */
    skip() { const b = [...document.querySelectorAll(skipButton)].find(b => area(b) > 0 && b.checkVisibility({ opacityProperty: true, visibilityProperty: true })); if (b && !(moves(b) && api.refuses())) b.click(); return !!b; },
    /** In somebody else's party only its host may be allowed to pause and to move in the film. */
    fixed(on) { fixedUntil = on ? Date.now() + 5000 : 0; guard(!!on); inFrames('fixed', on); },
    /** The host has locked the party, so its film is not left with Back. */
    kept(on) { keptUntil = on ? Date.now() + 5000 : 0; },
    /** True when the film stays for that. VibeCast then says so. */
    keeps() { if (!(Date.now() < keptUntil)) return false; send('kept'); return true; },
    /** True when the person here may not do that now. VibeCast then says so. */
    refuses() { if (!isFixed()) return false; send('barred'); return true; },
    /** @param sure It is the party that does it, or it was allowed already. */
    toggle(play, sure) {
      if (sure !== true && (taken('toggle', { play }) || api.refuses())) return;
      const v = player() || mainVideo();
      if (v) { if (play ?? v.paused) v.play().catch(() => {}); else v.pause(); }
      else inFrames('toggle', play);
    },
    /** A film fills the page, rather than being a part of it. */
    watching() { return !!player(); },
    pause() { if (taken('pause')) return; for (const v of videos()) if (!v.paused) v.pause(); inFrames('pause'); },
    /** Pauses for the app's menu, and remembers whether to go on afterwards. */
    hold() { if (taken('hold')) return; const v = player(); held = v && !v.paused ? v : null; held?.pause(); inFrames('hold'); },
    release() { if (taken('release')) return; held?.play().catch(() => {}); held = null; inFrames('release'); },
    /** Plays the film from its beginning, where a screen over the page knows how. */
    restart() { taken('restart'); },
    /** Puts the highlight on something the page offers first, such as Play on the page of a title. */
    choose(e) { if (!e?.isConnected) return; remote = true; focus(e); },
    /** A few words over the page, for a while. */
    hint(words) {
      if (!top || !document.documentElement) return;
      const box = document.createElement('vibecast-hint'), root = box.attachShadow({ mode: 'open' }), line = document.createElement('div'), looks = new CSSStyleSheet();
      looks.replaceSync(`
        :host { position: fixed; inset: auto auto 56px 50%; transform: translateX(-50%); margin: 0; padding: 0; border: 0; background: none; overflow: visible; pointer-events: none }
        div { padding: 16px 30px; border-radius: 32px; background: #14171cf5; color: #fff; font: 600 22px "Segoe UI Variable", "Segoe UI", sans-serif; box-shadow: 0 6px 30px #0009; white-space: nowrap; animation: come .3s }
        @keyframes come { from { opacity: 0; transform: translateY(14px) } }`);
      root.adoptedStyleSheets = [looks];
      line.textContent = words;
      root.append(line);
      box.setAttribute('popover', 'manual');
      document.documentElement.append(box);
      box.showPopover();
      setTimeout(() => box.remove(), 9000);
    },
    /** Text from the on-screen keyboard is complete. True when this has already sent it. */
    typed() {
      typed = true;
      asking = null;
      inFrames('typed');
      const e = deepActive();
      if (location.hostname !== 'sso.crunchyroll.com' || kindOf(e) !== 'email') return false;
      // A code by email saves typing a password with a remote.
      const code = [...document.querySelectorAll('button')].find(b => /one-time|code/i.test(b.textContent) && !b.disabled);
      if (!code) return false;
      tellEmail(e);
      code.click();
      return true;
    },
    /** Makes the next text take the place of what is in the field. */
    replace() { deepActive()?.select?.(); },
    /** Esc. What was typed in a field stays, and only the field is left. */
    escape() {
      const e = deepActive();
      if (typed && isText(e) && !window.__vibecastTv?.open) { typed = false; e.blur(); follow(200); return; }
      api.back();
    },
    back() {
      if (taken('back')) return;
      // The screen has nowhere left to go. What the browser visited before it, such as a sign-in page, is not a step back.
      if (window.__vibecastTv?.open || window.__vibecastTv?.covering) { send('start'); return; }
      if (controlsOpen()) { closeControls(); return; }
      const modal = scope();
      if (modal !== document && !full()) {
        const close = modal.querySelector('[aria-label*="close" i], [data-uia*="close"], [data-testid*="close" i]');
        if (close) { close.click(); return; }
      }
      if (player() && api.keeps()) return;
      const out = () => {
        left = performance.now();
        if (document.fullscreenElement) document.exitFullscreen().catch(() => {}); // Leaving the film leaves its page too, as on a TV.
        unfill();
        if (window.__vibecastDirect || !window.__vibecastTv?.leave()) send('back');
      };
      if (!window.__vibecastTv?.shrink?.(out)) out();
    },
    /** Lays the film over its page at once, without the browser's own full screen. */
    lay() { if (!full()) fill(); },
    /** For the small picture of a party, where the rest of the page is never drawn (see AppScripts.OnlyFilm): brings the film into sight. True while it is there to be seen. */
    only() {
      const v = watchPage() || (/netflix\.com$/.test(location.hostname) && /^\/watch\//.test(location.pathname)) ? mainVideo() : null;
      if (v !== lone) { lone?.style.removeProperty('visibility'); lone = v; }
      if (!v) return false;
      v.style.setProperty('visibility', 'visible', 'important');
      if (area(v) < innerWidth * innerHeight * 0.7) fill();
      return v.readyState > 1 && v.videoWidth > 0 && area(v) > innerWidth * innerHeight * 0.5;
    },
    fullscreen() {
      if (document.fullscreenElement) return; // A player that was laid over its page still goes there.
      // A page can hold a second, small player. Take the button that lies over the main video.
      const v = mainVideo()?.getBoundingClientRect();
      const over = b => { const r = b.getBoundingClientRect(); return r.width > 0 && v && r.left >= v.left - 5 && r.right <= v.right + 5 && r.top >= v.top - 5 && r.bottom <= v.bottom + 60; };
      const all = [...document.querySelectorAll(fullscreenButton)], b = all.find(over) || all[0];
      if (b) b.click();
      else (document.querySelector('iframe[src*="player"], iframe[src*="vilos"]') || mainVideo()?.parentElement)?.requestFullscreen?.().catch(() => {});
    },
  };
  Object.defineProperty(window, '__vibecast', { value: Object.freeze(api) });

  // Players in a frame of another site cannot be called directly.
  const words = ['toggle', 'pause', 'hold', 'release', 'typed', 'still', 'fixed'];
  function inFrames(what, arg) { for (const f of document.querySelectorAll('iframe')) f.contentWindow?.postMessage({ vibecastCall: what, arg }, '*'); }
  if (!top) addEventListener('message', e => {
    if (e.source === window.parent && words.includes(e.data?.vibecastCall)) api[e.data.vibecastCall](e.data.arg, true);
  });

  // The site's own buttons and a click on its film do nothing either while somebody else decides. What does not move the film stays, such as
  // subtitles and the button that ends an advert.
  const controls = 'button, a[href], input, select, [role=button], [role=slider], [role=menuitem], [role=menuitemradio], [role=option], [role=tab], [role=switch]';
  const labelOf = e => ['aria-label', 'title', 'data-uia', 'data-testid', 'id', 'class'].map(a => e.getAttribute(a) || '').join(' ');
  function moves(e) {
    const label = labelOf(e);
    if (e.matches('[role=slider], input[type=range]')) return !/volume|sound|mute/i.test(label);
    return /(^|[^a-z])(play|pause|playpause|resume|rewind|replay|restart|skip|seek|forward|backward)([^a-z]|$)/i.test(label.replace(/([a-z])([A-Z])/g, '$1 $2')) && !/(^|[^a-z])(ads?|advert\w*|next|episodes?|season|rate|speed|settings)([^a-z]|$)/i.test(label);
  }
  for (const what of ['pointerdown', 'mousedown', 'touchstart', 'pointerup', 'mouseup', 'touchend', 'click']) addEventListener(what, e => {
    if (!isFixed() || !e.isTrusted || e.button || !player()) return;
    const path = e.composedPath().filter(p => p instanceof Element);
    if (path.some(p => p.localName.startsWith('vibecast-'))) return; // VibeCast's own buttons know it themselves.
    const button = path.find(p => p.matches(controls)), film = player(), first = path[0];
    // Players only listen for the end of a click on the film itself.
    const onFilm = !button && /up$|end$|click/.test(what) && (first === film || getComputedStyle(first).cursor !== 'pointer' && document.elementsFromPoint(e.clientX, e.clientY).includes(film));
    if (!(button ? moves(button) : onFilm)) return;
    stop(e);
    if (what === 'click') api.refuses();
  }, true);

  // Opening a video fills the screen, once for each video, so leaving full screen on purpose is respected.
  if (top) addEventListener('playing', check, true);
  if (top) addEventListener('timeupdate', check, true);
  const idOf = () => location.pathname + (new URLSearchParams(location.search).get('v') || '');
  /** A page that is still starting ignores its own button, so this asks again, and in the end fills the window without it. */
  function askFull(id, tries = 3) {
    if (covered() || idOf() !== id || window.__vibecastTv?.small) return;
    if (!tries || full()) { fill(); return; }
    send('fullscreen');
    setTimeout(askFull, 500, id, tries - 1);
  }
  function check() {
    const id = idOf();
    if (window.__vibecastTv?.small) return;
    if (filled && !watchPage()) unfill();
    if (asked === id || !watchPage()) return;
    const v = mainVideo();
    if (!v || v.paused || !(v.currentTime > 0) || area(v) < 40000) return;
    asked = id;
    askFull(id);
  }
})();
