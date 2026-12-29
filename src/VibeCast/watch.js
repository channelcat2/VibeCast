// The screen over a playing YouTube film: a timeline, a row of round icon buttons, and a panel beside the film with its description,
// comments, chapters and what to watch next. YouTube's own player still plays. This only calls it, and adverts keep YouTube's own controls.
(() => {
  const tv = window.__vibecastTv;
  if (!tv || window.__vibecastWatch) return;
  const { el, set, text, find, read, post, icon, go, seenOf, marksOf, startOf, signedIn, signIn, askFor, goFrom } = tv.kit;

  const side = 580, accent = '#E5A00D'; // Page pixels. The app scales every page to 900 high.
  const player = () => document.querySelector('#movie_player'), film = () => player()?.querySelector('video');
  /** True while a film fills the screen and is ours to control. */
  function active() {
    const p = !tv.open && location.pathname === '/watch' && player();
    return !!p?.getProgressState && !p.classList.contains('ad-showing') && p.matches('.ytp-fullscreen, :popover-open');
  }
  /** Somebody chose this video over the one that plays, by its picture. */
  function choose(n, pic) {
    const b = pic.getBoundingClientRect(), go2 = () => { hide(); go(n.id, startOf(n), n.list); };
    if (!askFor(n, { x: b.left + b.width * .12, y: b.top + b.height * .62 }, go2)) go2();
  }
  const clock = s => {
    s = Math.max(0, Math.floor(s || 0));
    const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60, two = n => String(n).padStart(2, '0');
    return (h ? `${h}:${two(m)}` : m) + ':' + two(s % 60);
  };
  const clamp = (n, lo, hi) => Math.max(lo, Math.min(hi, n));

  // ---- Looks ----

  const sheet = new CSSStyleSheet();
  sheet.replaceSync(`
    :host { all: initial; position: fixed; inset: 0; width: 100vw; height: 100vh; max-width: none; max-height: none; margin: 0; padding: 0; border: 0; overflow: hidden; background: transparent; pointer-events: none;
      color: #f3f4f6; font: 20px/1.4 "Segoe UI Variable Display", "Segoe UI", Roboto, sans-serif; user-select: none; --ease: cubic-bezier(.2, .8, .2, 1) }
    :host(:not(:popover-open)) { display: none }
    * { box-sizing: border-box }
    :host-context([vibecast-still]), :host-context([vibecast-still]) * { cursor: none !important }
    svg { width: 26px; height: 26px; flex: none; fill: none; stroke: currentColor; stroke-width: 2; stroke-linecap: round; stroke-linejoin: round }
    .bar { position: absolute; left: 0; right: 0; bottom: 0; padding: 170px 64px 56px; background: linear-gradient(0deg, #000000f2, #000d 45%, #0008 68%, #0002 86%, transparent); opacity: 0; visibility: var(--vibecast-bar-seen, inherit); transform: translateY(24px); transition: opacity .2s, visibility .2s, transform .25s var(--ease) }
    .bar.in { opacity: var(--vibecast-bar, 1); transform: none } /* Not while the emojis are up. */
    .bar.in .line, .bar.in .button, .bar.deep .pick { pointer-events: auto }
    /* Below the buttons, a row of recommended videos. Down brings it up, as on Google TV; the rest of the bar rises with it. */
    .shelf { height: 0; opacity: 0; overflow: hidden; margin: 0 -64px; padding: 0 64px; transition: height .35s var(--ease), opacity .25s }
    .bar.deep .shelf { height: 336px; opacity: 1 }
    .heading { margin: 18px 0 10px; font-size: 22px; font-weight: 600; color: #c3c8d0 }
    .strip { position: relative; height: 270px; transition: transform .3s var(--ease) }
    .pick { position: absolute; top: 8px; width: 320px; cursor: pointer; transition: transform .25s var(--ease), opacity .2s; transform-origin: 50% 0 }
    .pick .thumb { width: 320px; height: 180px; border-radius: 14px; transition: box-shadow .2s }
    .pick b { display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; margin-top: 10px; font-size: 18px; font-weight: 600; line-height: 1.3; opacity: .7 }
    .pick.on { transform: scale(1.06) }
    .pick.on .thumb { box-shadow: 0 0 0 4px ${accent}, 0 14px 40px #000b }
    .pick.on b { opacity: 1 }
    .bar.deep .button.on { transform: none; background: #ffffff1f; color: inherit; box-shadow: none }
    .bar.deep .button .tip { opacity: 0 }
    .name { font-size: 30px; font-weight: 600; line-height: 1.25; white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
    .below { display: flex; align-items: baseline; gap: 40px }
    .chapter { flex: none; max-width: 55%; margin-left: auto; font-size: 21px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; transition: opacity .15s }
    .by { font-size: 20px; color: #c3c8d0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
    .line { position: relative; height: 44px; margin-top: 8px; cursor: pointer }
    .rest, .loaded, .done, .cut { position: absolute; top: 19px; height: 6px; border-radius: 3px }
    .rest { left: 0; right: 0; background: #ffffff38 }
    .loaded, .done { left: 0; width: 100%; transform-origin: 0 0; transform: scaleX(0) }
    .loaded { background: #ffffff40 }
    .done { background: #f03 }
    :is(.done, .knob, .spot) { will-change: transform }
    .cut { width: 4px; margin-left: -2px; border-radius: 0; background: #000 }
    .knob { position: absolute; left: 0; top: 12px; width: 20px; height: 20px; margin-left: -10px; border-radius: 50%; background: #fff; transition: box-shadow .15s }
    .bar.line-on .knob { box-shadow: 0 0 0 5px ${accent} }
    .spot { position: absolute; left: 0; bottom: 48px; width: 256px; margin-left: -128px; text-align: center; font-size: 22px; font-weight: 600; opacity: 0; transition: opacity .15s; text-shadow: 0 1px 6px #000 }
    .spot.in { opacity: 1 }
    .bar:has(.spot.in) :is(.name, .below) { opacity: 0 }
    .name, .below { transition: opacity .15s }
    .still { width: 256px; height: 144px; border-radius: 12px; margin-bottom: 6px; box-shadow: 0 0 0 3px #fff, 0 10px 40px #000c; background-color: #111 }
    .spot small { display: block; font-size: 17px; font-weight: 400; white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
    .under { display: flex; align-items: center; gap: 18px; height: 76px; margin-top: 8px }
    .time { margin-left: auto; font-size: 21px; font-variant-numeric: tabular-nums }
    .time.live::before { content: ""; display: inline-block; width: 12px; height: 12px; border-radius: 50%; margin-right: 10px; background: #f03 }
    /* Round icon buttons, most used first. The focused one grows, turns white and says its name beneath it. */
    .button { position: relative; flex: none; display: flex; align-items: center; justify-content: center; width: 60px; height: 60px; border-radius: 50%; background: #ffffff1f; cursor: pointer;
      transition: transform .2s cubic-bezier(.3, 1.5, .5, 1), background .15s, color .15s }
    .button.main { width: 72px; height: 72px }
    .button.main svg { width: 32px; height: 32px }
    .button.solid svg { fill: currentColor; stroke: none }
    .button.level { width: auto; padding: 0 20px 0 17px; border-radius: 30px; gap: 9px; font-size: 19px; font-weight: 600 }
    .button.level .value { min-width: 48px; text-align: center; white-space: nowrap; font-variant-numeric: tabular-nums }
    .button.gap { margin-left: 22px }
    .button.dots svg { stroke-width: 3.6 }
    .tip { position: absolute; left: 50%; top: calc(100% + 8px); transform: translateX(-50%) scale(.87); transform-origin: 50% 0; font-size: 18px; font-weight: 600; white-space: nowrap; color: #f3f4f6; opacity: 0; transition: opacity .15s; pointer-events: none; text-shadow: 0 1px 6px #000 }
    .button.on .tip { opacity: 1 }
    .button.lit svg { color: ${accent} }
    .button.lit.rate svg, .toast.lit svg { fill: currentColor }
    .button.off { opacity: .5 }
    .button.on { background: #f3f4f6; color: #111; opacity: 1; transform: scale(1.15); box-shadow: 0 6px 24px #000a }
    .button.on.lit svg { color: #b87900 }
    /* YouTube's "Jump ahead", at the right above the bar, or alone in the corner. White while OK presses it. */
    .jump { position: absolute; right: calc(64px + var(--beside, 0px)); bottom: 64px; display: flex; align-items: center; gap: 12px; height: 60px; padding: 0 28px 0 22px; border-radius: 30px; background: #14171ce6; font-size: 22px; font-weight: 600; cursor: pointer; opacity: 0; visibility: hidden;
      transition: opacity .2s, visibility .2s, bottom .3s var(--ease), background .15s, color .15s }
    .jump.in { opacity: 1; visibility: visible; pointer-events: auto }
    .jump.on { background: #f3f4f6; color: #111; box-shadow: 0 6px 24px #000a }
    .jump svg { fill: currentColor; stroke: none }
    .bar.in ~ .jump { bottom: 276px }
    .bar.in ~ .jump.high { bottom: 420px }
    .goal { position: absolute; left: 0; top: 16px; width: 12px; height: 12px; margin-left: -6px; border-radius: 50%; background: #fff; box-shadow: 0 0 0 3px #0009; opacity: 0; transition: opacity .2s }
    .goal.in { opacity: 1 }
    .panel { position: absolute; top: 0; right: 0; bottom: 0; width: ${side}px; background: #14171c; display: flex; flex-direction: column; transform: translateX(100%); transition: transform .35s var(--ease); pointer-events: auto }
    .panel.in { transform: none }
    .tabs { display: flex; gap: 8px; padding: 28px 28px 0 }
    .tab { display: flex; align-items: center; justify-content: center; gap: 12px; height: 54px; min-width: 62px; padding: 0 16px; border-radius: 27px; color: #aab1bc; font-weight: 600; white-space: nowrap; cursor: pointer }
    .tab span { display: none }
    .tab.on { background: #f3f4f6; color: #111; flex: 1 }
    .tab.on span { display: block }
    .body { position: relative; flex: 1; margin-top: 18px; overflow: hidden; -webkit-mask: linear-gradient(transparent, #000 14px, #000 calc(100% - 40px), transparent) }
    .list { position: absolute; left: 0; right: 0; top: 0; padding: 14px 24px 60px; will-change: transform }
    /* One frame for the whole list, which glides from choice to choice. In three pieces it only has to be moved and stretched, which costs the page nothing. */
    .frame { position: absolute; left: 24px; right: 24px; top: 0; height: 24px; opacity: 0; transition: opacity .15s; transform-origin: 0 0; will-change: transform; pointer-events: none; background: #262b34; border: 0 solid ${accent}; border-width: 0 3px }
    .frame.in { opacity: 1 }
    .frame.head { border-top-width: 3px; border-radius: 18px 18px 0 0 }
    .frame.foot { border-bottom-width: 3px; border-radius: 0 0 18px 18px }
    .frame.mid { height: 100px }
    .item { position: relative; padding: 14px 16px; border-radius: 16px; cursor: pointer }
    .item.text { cursor: default }
    .head { font-size: 27px; font-weight: 600; line-height: 1.25 }
    .facts { margin: 10px 0 18px; color: #aab1bc }
    .channel { display: flex; align-items: center; gap: 14px; margin-bottom: 20px; font-weight: 600 }
    .channel img { width: 52px; height: 52px; border-radius: 50% }
    .channel small { display: block; font-size: 17px; font-weight: 400; color: #aab1bc }
    .words { white-space: pre-wrap; overflow-wrap: anywhere; font-size: 21px; line-height: 1.5 }
    .comment { display: flex; gap: 16px; margin-bottom: 8px; padding: 16px 18px 15px 16px }
    .comment > * { opacity: .74; transition: opacity .2s }
    .comment.on > * { opacity: 1 }
    .face { position: relative; flex: none; width: 52px; height: 52px; border-radius: 50%; background: #2d333e; transition: transform .3s cubic-bezier(.3, 1.6, .5, 1), opacity .2s }
    .face img { width: 100%; height: 100%; border-radius: 50%; opacity: 0; transition: opacity .2s }
    .face img.in { opacity: 1 }
    .comment.on .face { transform: scale(1.08) }
    .comment .said { min-width: 0; flex: 1 }
    /* Replies hang on a line below the picture of whom they answer. */
    .reply { margin-left: 50px; padding-top: 12px; padding-bottom: 11px }
    .reply::before { content: ""; position: absolute; left: -10px; top: 0; bottom: -9px; width: 3px; background: #3a414d }
    .reply .face { width: 38px; height: 38px }
    .who { display: flex; align-items: center; gap: 9px; min-height: 26px; margin-bottom: 3px; font-size: 18px; color: #aab1bc; white-space: nowrap }
    .who b { color: #f3f4f6; font-weight: 600; overflow: hidden; text-overflow: ellipsis }
    .who span { flex: none }
    .who svg { width: 18px; height: 18px; margin-left: -3px; stroke-width: 2.6 }
    .who .maker { padding: 0 11px; border-radius: 13px; background: ${accent}; color: #14171c }
    .pin { display: flex; align-items: center; gap: 7px; margin-bottom: 4px; font-size: 16px; font-weight: 600; color: ${accent} }
    .pin svg { width: 17px; height: 17px }
    .comment .words { font-size: 22px; line-height: 1.42; display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: 6; overflow: hidden }
    .comment .words img { height: 1.25em; margin: 0 2px; vertical-align: -.25em }
    .comment.clipped:not(.whole) .words { -webkit-mask: linear-gradient(#000 calc(100% - 62px), #0005) }
    .comment.whole .words { display: block }
    .marks { display: flex; align-items: center; gap: 18px; margin-top: 9px; font-size: 18px; color: #c3c8d0 }
    .marks:not(:has(> :not(:empty))) { display: none }
    .marks span { display: flex; align-items: center; gap: 8px }
    .marks svg { width: 20px; height: 20px }
    .marks .heart { position: relative; width: 28px; height: 28px }
    .marks .heart img { width: 26px; height: 26px; border-radius: 50% }
    .marks .heart svg { position: absolute; right: -5px; bottom: -4px; width: 18px; height: 18px; fill: #ff3b5c; stroke: #14171c; stroke-width: 2.5 }
    .marks .act { gap: 7px; height: 34px; padding: 0 14px; border-radius: 17px; background: #ffffff14; color: ${accent}; font-weight: 600; transition: background .2s, color .2s }
    .marks .act:empty { display: none }
    .marks .act svg { width: 18px; height: 18px; stroke-width: 2.8; transition: transform .3s var(--ease) }
    .comment.on .act { background: ${accent}; color: #14171c }
    .comment.whole .act svg { transform: rotate(180deg) }
    .order { display: flex; align-items: center; margin-bottom: 10px; padding: 9px 9px 9px 18px; font-size: 20px }
    .order > span { flex: 1; color: #c3c8d0 }
    .orders { position: relative; display: grid; grid-auto-flow: column; grid-auto-columns: 1fr; border-radius: 21px; background: #ffffff14; font-size: 18px; font-weight: 600 }
    .orders div { position: relative; padding: 0 20px; line-height: 42px; text-align: center; color: #c3c8d0; transition: color .2s }
    .orders div.now { color: #14171c }
    .orders i { position: absolute; left: 0; top: 0; bottom: 0; width: 50%; border-radius: 21px; background: #f3f4f6; transition: transform .3s var(--ease) }
    .orders.second i { transform: translateX(100%) }
    /* Where comments will be. They breathe until those come. */
    .ghost { display: flex; gap: 16px; margin-bottom: 8px; padding: 16px; animation: breathe 1.1s ease-in-out infinite alternate }
    .ghost u { flex: none; width: 52px; height: 52px; border-radius: 50%; background: #2d333e }
    .ghost div { flex: 1 }
    .ghost p { height: 16px; margin: 6px 0 13px; border-radius: 8px; background: #2d333e }
    .ghost p:first-child { width: 38% }
    .ghost p:last-child { width: 72% }
    .ghost.reply u { width: 38px; height: 38px }
    @keyframes breathe { from { opacity: 1 } to { opacity: .45 } }
    .row { display: flex; align-items: center; gap: 16px }
    .row > span { flex: 1; min-width: 0 }
    .row em { font-style: normal; color: #aab1bc; white-space: nowrap }
    .row .tick { color: ${accent} }
    .row .when { font-variant-numeric: tabular-nums; color: ${accent}; font-weight: 600; min-width: 72px }
    .thumb { position: relative; flex: none; width: 208px; height: 117px; border-radius: 10px; overflow: hidden; background: #262b34 }
    .thumb img { width: 100%; height: 100%; object-fit: cover }
    .thumb i { position: absolute; right: 7px; bottom: 7px; padding: 0 7px; border-radius: 5px; background: #000c; font-size: 15px; font-style: normal; font-weight: 600 }
    .thumb u { position: absolute; left: 0; bottom: 0; height: 5px; background: #f03 }
    .thumb.done img { opacity: .4 }
    .thumb.done::before { content: ""; position: absolute; z-index: 1; right: 8px; top: 8px; width: 26px; height: 26px; border-radius: 50%; background: #f3f4f6 }
    .thumb.done::after { content: ""; position: absolute; z-index: 1; right: 18px; top: 13px; width: 5px; height: 11px; border: solid #111; border-width: 0 3px 3px 0; transform: rotate(45deg) }
    .next b, .next small { display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden }
    .next b { font-size: 19px; font-weight: 600; line-height: 1.3 }
    .next small { font-size: 16px; line-height: 1.35; color: #aab1bc; margin-top: 4px }
    .next .soon { color: ${accent}; font-size: 18px; font-weight: 600 }
    .title { padding: 4px 16px 10px; font-size: 18px; color: #aab1bc }
    .item.fact { padding: 9px 16px; font-size: 20px; line-height: 1.35; overflow-wrap: anywhere }
    .fact small { display: block; font-size: 16px; color: #aab1bc }
    /* After a film: its last picture stays, dimmed and out of focus, and what to watch next comes in large over it. */
    .end { position: absolute; inset: 0; opacity: 0; visibility: hidden; transition: opacity .4s, visibility .4s, --vc-accent .42s, --vc-lit .42s, --vc-low .42s, --vc-on .42s, --vc-halo .42s }
    .end.gone { display: none }
    .end.in { opacity: 1; visibility: visible; pointer-events: auto }
    .end::before { content: ""; position: absolute; inset: 0; background: linear-gradient(#0b0d10d9, #0b0d1099 34%, #0b0d10b3 70%, #0b0d10e6) }
    :host-context([vibecast-small]) .end { display: none }
    .end .top { position: absolute; left: 50%; top: 52px; width: ${3 * 420 + 2 * 28}px; margin-left: -${(3 * 420 + 2 * 28) / 2}px; display: flex; align-items: center; gap: 16px; transition: transform .45s var(--ease), opacity .3s }
    .end .was { flex: 1; min-width: 0; margin-right: 24px }
    .end .was b, .end .was small { display: block; white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
    .end .was b { font-size: 30px; font-weight: 600; line-height: 1.25 }
    .end .was small { font-size: 19px; color: #c3c8d0 }
    .choice { flex: none; display: flex; align-items: center; gap: 13px; height: 66px; padding: 0 30px 0 25px; border-radius: calc(33px * var(--vc-round)); background: #ffffff24; font-size: 22px; font-weight: 600; cursor: pointer; transition: transform .25s cubic-bezier(.3, 1.5, .5, 1), color .18s, box-shadow .18s }
    .choice::before { content: ""; position: absolute; inset: 0; z-index: -1; border-radius: inherit; background: linear-gradient(var(--vc-lit), var(--vc-low)); opacity: 0; transition: opacity .18s }
    .choice { position: relative; isolation: isolate }
    .choice.on::before { opacity: 1 }
    .choice.on { color: var(--vc-on); transform: scale(1.06); box-shadow: 0 0 34px color-mix(in srgb, var(--vc-halo) 45%, transparent), 0 8px 26px #000a }
    .choice svg { transition: transform .6s var(--ease) }
    .choice.replay.on svg { transform: rotate(-360deg) }
    .grid { position: absolute; left: 50%; top: 172px; bottom: 0; width: ${3 * 420 + 2 * 28 + 80}px; margin-left: -${(3 * 420 + 2 * 28 + 80) / 2}px; overflow: hidden; -webkit-mask: linear-gradient(transparent, #000 20px, #000 calc(100% - 46px), transparent) }
    .sheet { position: absolute; left: 40px; top: 24px; width: 100%; transition: transform .42s var(--ease) }
    .card { position: absolute; width: 420px; cursor: pointer }
    .card .pic::after { content: ""; position: absolute; inset: 0; background: #000; opacity: .24; transition: opacity .25s }
    .card.on .pic::after { opacity: 0 }
    .card b, .card small { transition: color .25s }
    .card:not(.on) b { color: #dfe2e7 }
    .card .pic { position: relative; width: 420px; height: 236.25px; border-radius: calc(18px * var(--vc-round)); overflow: hidden; background: #1c2027; box-shadow: 0 10px 30px #0008 }
    .card .pic img { position: absolute; width: 100%; height: 100%; object-fit: cover; opacity: 0; transition: opacity .35s, transform .5s var(--ease) }
    .card .pic img.in { opacity: 1 }
    .card.on .pic img { transform: scale(1.045) }
    .card .pic i { position: absolute; right: 11px; bottom: 12px; padding: 1px 9px; border-radius: 7px; background: #000c; font-size: 18px; font-style: normal; font-weight: 600 }
    .card .pic u { position: absolute; left: 0; bottom: 0; height: 6px; background: #f03 }
    .card.done .pic img { filter: brightness(.55) }
    .card b { display: -webkit-box; -webkit-line-clamp: 1; -webkit-box-orient: vertical; overflow: hidden; margin-top: 13px; font-size: 21px; font-weight: 600; line-height: 1.3 }
    .card small { display: block; margin-top: 1px; font-size: 17px; color: #c3c8d0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
    /* One ring for all cards, which glides from one to the next. */
    .ring { position: absolute; left: 0; top: 0; width: 420px; height: 236.25px; border-radius: calc(18px * var(--vc-round)); box-shadow: 0 0 0 4px var(--vc-accent), 0 0 40px color-mix(in srgb, var(--vc-halo) 45%, transparent); opacity: 0; transition: transform .32s var(--ease), opacity .2s; pointer-events: none; z-index: 1 }
    .ring.in { opacity: 1 }
    .count { position: absolute; left: 0; right: 0; bottom: 0; padding: 54px 18px 18px; background: linear-gradient(transparent, #000e); font-size: 22px; font-weight: 600; opacity: 0; transition: opacity .3s }
    .count.in { opacity: 1 }
    .count::after { content: ""; position: absolute; left: 0; bottom: 0; width: 100%; height: 6px; background: var(--vc-accent); transform-origin: 0 0; animation: fills var(--for) linear forwards }
    @keyframes fills { from { transform: scaleX(0) } }
    .end .none { position: absolute; left: 0; right: 80px; top: 220px; text-align: center; font-size: 24px; color: #c3c8d0 }
    .end.leaves .top { opacity: 0; transform: translateY(-26px) }
    .end.leaves .grid { opacity: 0; transform: translateY(26px) }
    .grid { transition: transform .45s var(--ease), opacity .3s }
    .grow { position: absolute; inset: 0; overflow: hidden; transform-origin: 0 0; background: #000; will-change: transform, clip-path }
    .grow img { position: absolute; left: 0; top: 50%; width: 100%; aspect-ratio: 16 / 9; translate: 0 -50%; object-fit: cover }
    .toast { position: absolute; left: 50%; top: 48px; transform: translate(-50%, -16px); display: flex; gap: 12px; align-items: center; padding: 14px 26px; border-radius: 30px; background: #14171cf0; font-size: 22px; font-weight: 600; opacity: 0; transition: opacity .2s, transform .25s var(--ease) }
    .toast.in { opacity: 1; transform: translate(-50%, 0) }
    ${vibecastWideWatch(side)}
  `);

  // The film moves aside for the panel, and subtitles move up for the bar. YouTube's own controls come back for adverts.
  const below = new CSSStyleSheet();
  const own = 'html[vibecast-watch] #movie_player:not(.ad-showing):is(.ytp-fullscreen, :popover-open)';
  below.replaceSync(`
    ${own} :is(.ytp-chrome-top, .ytp-chrome-bottom, .ytp-gradient-top, .ytp-gradient-bottom, .ytp-fullscreen-grid, .ytp-pause-overlay, .ytp-bezel-text-wrapper, .ytp-bezel, .ytp-seek-overlay, .ytp-ce-element, .ytp-cards-teaser, .ytp-cards-button, .ytp-tooltip, .ytp-iv-player-content, .html5-endscreen, .ytp-autonav-endscreen-countdown-overlay, .ytp-suggested-action, .ytp-overlays-container > * > :not(.ytp-paid-content-overlay)) { display: none !important }
    /* At the end YouTube slides the film up out of sight to bring up its own grid of videos, hidden above. The film stays, beside the panel. */
    ${own}:is(.ended-mode, .ytp-fullscreen-grid-active) .html5-main-video { top: 50vh !important; translate: 0 -50% }
    ${own} :is(.html5-video-container, .ytp-caption-window-container) { transform-origin: 0 0 !important; transition: transform .35s cubic-bezier(.2, .8, .2, 1), filter .7s, opacity .3s !important }
    html[vibecast-watch="end"] #movie_player:not(.ad-showing) .ytp-caption-window-container { opacity: 0 }
    /* An HDR picture would change its colors with that. It is only dimmed. */
    html[vibecast-watch="end"]:not([vibecast-hdr], [vibecast-small]) #movie_player:not(.ad-showing) .html5-video-container { filter: blur(16px) }
    /* Moving the subtitles makes them one layer, which needs its own place above the film. YouTube places them by the width of the whole player, so on a wider screen they get the 16:9 middle. */
    ${own} .ytp-caption-window-container { --in: max(0px, 50vw - 88.8889vh); z-index: 41 !important; left: var(--in) !important; width: calc(100vw - 2 * var(--in)) !important; transform-origin: calc(-1 * var(--in)) 0 !important }
    html[vibecast-watch="bar"] #movie_player:not(.ad-showing) .ytp-caption-window-container { transform: translateY(-290px) !important }
    html[vibecast-watch="bar"][vibecast-deep] #movie_player:not(.ad-showing) .ytp-caption-window-container { transform: translateY(-620px) !important }
    html[vibecast-watch="panel"] #movie_player:not(.ad-showing) :is(.html5-video-container, .ytp-caption-window-container) { transform: var(--vibecast-film) !important }
  `);
  document.adoptedStyleSheets.push(below);

  const host = document.createElement('vibecast-watch');
  host.setAttribute('popover', 'manual');
  const root = host.attachShadow({ mode: 'open' });
  root.adoptedStyleSheets = [sheet];
  const name = el('div', 'name'), by = el('div', 'by'), part = el('div', 'chapter'), loaded = el('div', 'loaded'), done = el('div', 'done'), cuts = el('div'), knob = el('div', 'knob');
  const still = el('div', 'still'), spotTime = el('div'), spotName = el('small'), spot = el('div', 'spot', still, spotTime, spotName), landing = el('div', 'goal'), time = el('div', 'time');
  const strip = el('div', 'strip'), shelf = el('div', 'shelf', el('div', 'heading', 'Recommended'), strip);
  const line = el('div', 'line', el('div', 'rest'), loaded, done, cuts, landing, knob, spot), under = el('div', 'under'), bar = el('div', 'bar', name, el('div', 'below', by, part), line, under, shelf);
  const tabs = el('div', 'tabs'), list = el('div', 'list'), body = el('div', 'body', list), panel = el('div', 'panel', tabs, body), toast = el('div', 'toast');
  const jumpName = el('span'), jumpButton = el('div', 'jump');
  const lastName = el('b'), lastBy = el('small'), top = el('div', 'top', el('div', 'was', lastName, lastBy)), ring = el('div', 'ring'), cards = el('div', 'sheet', ring), grid = el('div', 'grid', cards), end = el('div', 'end', top, grid);
  root.append(bar, jumpButton, panel, end, toast);

  const icons = {
    subtitles: 'M3 5h18v14H3zM7 12h4M14 12h3M7 15.5h7M17 15.5h.01',
    volume: 'M4 9v6h4l5 4V5L8 9zM16.500 9a4 4 0 0 1 0 6M19 6.500a8 8 0 0 1 0 11', silent: 'M4 9v6h4l5 4V5L8 9zM16.5 9.5l4.5 5M21 9.5l-4.5 5',
    about: 'M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M12 11v5.5M12 7.5v.01',
    comments: 'M4 4h16v12H11l-5 4.5V16H4zM8 8.5h8M8 11.8h5',
    chapters: 'M4 6h.01M8.5 6H20M4 12h.01M8.5 12H20M4 18h.01M8.5 18H20',
    next: 'M5 5l9 7l-9 7zM18.5 5v14', restart: 'M6 5v14M19 5.5l-9.5 6.5l9.5 6.5z', replay: 'M4 4v5.5h5.5M4.600 9.500a8.500 8.500 0 1 1-1 5',
    play: 'M8 4.5v15l12-7.5z', pause: 'M6.5 4.5h4v15h-4zM13.5 4.5h4v15h-4z',
    ahead: 'M4 5.5l8 6.5l-8 6.5zM12.5 5.5l8 6.5l-8 6.5z',
    more: 'M5 12h.01M12 12h.01M19 12h.01', details: 'M4 20v-6M10 20V9M16 20v-9M21 20V4',
    pin: 'M9 3.5h6l-.8 6.500l3.300 3.500h-11l3.300-3.500zM12 13.500v7', check: 'M5 12.500l4.500 4.500L19 7.500', down: 'M6 9.500l6 6l6-6',
    heart: 'M12 20.500C5 15.500 3 12 3 8.700C3 6 5 4 7.500 4C9.400 4 11 5 12 6.800C13 5 14.600 4 16.500 4C19 4 21 6 21 8.700C21 12 19 15.500 12 20.500z',
    settings: 'M4 7h9M18 7h2M15.5 4.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6M4 17h2M11 17h9M8.5 14.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 0 0 0-4.6',
    like: 'M7 11v9H4v-9zM7 11l4-8c2 0 2.500 1.500 2 3l-.5 3H19l1.500 2l-2 8l-1.500 1H7',
    dislike: 'M7 13V4H4v9zM7 13l4 8c2 0 2.500-1.500 2-3l-.5-3H19l1.500-2l-2-8l-1.500-1H7',
  };
  jumpButton.append(icon(icons.ahead), jumpName);
  const front = vibecastFront(() => mode === 'end' ? end : bar, '.button, .button.on .tip, .rest, .pick .thumb, .pick b, .heading, .card .pic, .card b, .card small', () => true);
  const names = { about: 'Description', comments: 'Comments', chapters: 'Chapters', next: 'Up next', settings: 'Settings', details: 'Details' };

  // ---- What YouTube knows about the film ----

  const watched = () => player()?.getVideoData?.()?.video_id || new URLSearchParams(location.search).get('v');
  const isLive = () => !!player()?.getVideoData?.()?.isLive;
  let current = null; // The film on screen: { id, load, info, views }

  function each(o, key, use) {
    if (!o || typeof o !== 'object') return;
    for (const k in o) if (k === key) use(o[k]); else each(o[k], key, use);
  }

  /** What the site's own page has loaded for this film already. Null when it holds it in another way, or that of another film. */
  function onPage(f) {
    const data = document.querySelector('ytd-watch-flexy')?.data, shown = data?.currentVideoEndpoint?.watchEndpoint?.videoId;
    if (shown !== f.id) return null;
    const list = read(data.contents?.twoColumnWatchNextResults?.secondaryResults || {}).items.filter(v => v.id !== f.id);
    return list.length > 2 ? list : null;
  }
  function info() {
    const f = current;
    return f.load ??= post('next', { videoId: f.id }).then(n => {
      const a = find(n.contents, 'videoPrimaryInfoRenderer'), b = find(n.contents, 'videoSecondaryInfoRenderer'), o = b?.owner?.videoOwnerRenderer;
      const likes = find(find(n.contents, 'likeButtonViewModel'), 'defaultButtonViewModel')?.buttonViewModel?.title;
      const chapters = [];
      for (const e of n.engagementPanels || []) {
        if (chapters.length) break;
        each(e, 'macroMarkersListItemRenderer', c => {
          const at = find(c.onTap, 'startTimeSeconds') ?? 0;
          if (!chapters.some(o => o.at === at)) chapters.push({ at, title: text(c.title) });
        });
      }
      let comments, said = '';
      each(n.contents, 'itemSectionRenderer', s => { if (s.sectionIdentifier === 'comment-item-section') comments = find(s, 'continuationCommand')?.token; });
      // How many comments, from the heading of YouTube's own comments panel, so the button can say it before they load.
      for (const e of n.engagementPanels || []) {
        const p = e.engagementPanelSectionListRenderer;
        if (p?.panelIdentifier === 'engagement-panel-comments-section' || p?.targetId === 'engagement-panel-comments-section') said = text(p.header?.engagementPanelTitleHeaderRenderer?.contextualInfo);
      }
      return f.info = {
        title: text(a?.title), views: text(a?.viewCount?.videoViewCountRenderer?.viewCount), date: text(a?.dateText), rated: /\d/.test(likes) ? likes : '', likes: /\d/.test(likes) ? likes + ' likes' : '',
        channel: text(o?.title), picture: o?.thumbnail?.thumbnails?.at(-1)?.url, subscribers: text(o?.subscriberCountText),
        words: b?.attributedDescription?.content || text(b?.description), chapters: chapters.length > 1 ? chapters.sort((x, y) => x.at - y.at) : [], jumps: jumpsOf(n), comments, said: /\d/.test(said) ? said : '',
        ...(r => ({ next: r.items.filter(v => v.id !== f.id), nextMore: r.more }))(read(n.contents?.twoColumnWatchNextResults?.secondaryResults || {})),
      };
    }).catch(e => { f.load = null; throw e; });
  }

  /** The parts that most people skip, and where they go on watching. YouTube tells them only to people with Premium. */
  function jumpsOf(n) {
    const all = find(n.playerOverlays, 'timelyActionsOverlayViewModel'), jumps = [];
    each(all, 'timelyActionViewModel', a => {
      const from = a.startTimeMilliseconds / 1000, until = a.endTimeMilliseconds / 1000, to = find(a.rendererContext, 'seekToVideoTimestampCommand')?.offsetFromVideoStartMilliseconds / 1000;
      if (from >= 0 && until > from && to > from) jumps.push({ from, until: Math.min(until, to), to, name: text(a.content?.buttonViewModel?.title) || 'Jump ahead', ms: +a.maxVisibleDurationMilliseconds || 8000 });
    });
    return jumps;
  }

  /** The words of a comment, with the little pictures that channels have of their own. The usual emojis are letters, and stay so. */
  function wordsOf(content) {
    const all = (content?.content || '').trimEnd(), parts = [], plain = t => t.replace(/:[a-z]+(-[a-z]+)+:/g, ''); // One without a picture arrives as its name.
    let at = 0;
    for (const r of content?.attachmentRuns || []) {
      const name = all.substr(r.startIndex, r.length), url = find(r.element, 'sources')?.at(-1)?.url;
      if (!(r.startIndex >= at) || !url || !(/^:.+:$/.test(name) || /^[\s\u25a1\ufffc]*$/.test(name))) continue;
      parts.push(plain(all.slice(at, r.startIndex)), Object.assign(el('img'), { src: url.replace(/=w\d+-h\d+/, '=w72-h72'), alt: '' }));
      at = r.startIndex + r.length;
    }
    return [...parts, plain(all.slice(at))].map((p, i) => i || typeof p !== 'string' ? p : p.trimStart()); // A name that is answered comes with spaces before it.
  }

  /** One page of comments or replies. */
  async function commentsOf(continuation) {
    const r = await post('next', { continuation }), known = new Map(), loved = new Set(), found = { items: [], more: null, orders: [], count: '' };
    for (const m of r.frameworkUpdates?.entityBatchUpdate?.mutations || []) {
      const c = m.payload?.commentEntityPayload, state = m.payload?.engagementToolbarStateEntityPayload;
      if (c) known.set(c.key, c);
      if (state?.heartState === 'TOOLBAR_HEART_STATE_HEARTED') loved.add(state.key);
    }
    const entries = (r.onResponseReceivedEndpoints || []).flatMap(e => (e.reloadContinuationItemsCommand || e.appendContinuationItemsAction)?.continuationItems || []);
    for (const e of entries) {
      if (e.continuationItemRenderer) { found.more = find(e, 'continuationCommand')?.token; continue; }
      if (e.commentsHeaderRenderer) {
        found.count = text(e.commentsHeaderRenderer.commentsCount) || text(e.commentsHeaderRenderer.countText);
        found.orders = (find(e, 'subMenuItems') || []).map(o => ({ name: o.title, on: o.selected, token: find(o, 'continuationCommand')?.token }));
        continue;
      }
      const c = known.get(find(e, 'commentKey'));
      if (!c) continue;
      found.items.push({
        // Some channels come without a name, but with their address.
        who: c.author?.displayName || find(c.author?.channelCommand, 'canonicalBaseUrl')?.replace(/^\/(user|c)?\/?/, '').replace(/^channel\/.*/, ''), maker: c.author?.isCreator, sure: c.author?.isVerified || c.author?.isArtist,
        picture: c.author?.avatarThumbnailUrl, when: c.properties?.publishedTime, words: wordsOf(c.properties?.content), heart: loved.has(c.properties?.toolbarStateKey), by: c.toolbar?.creatorThumbnailUrl,
        likes: c.toolbar?.likeCountNotliked?.trim(), replies: c.toolbar?.replyCount?.trim(), pinned: !!find(e, 'pinnedText'), answers: find(e.commentThreadRenderer?.replies, 'continuationCommand')?.token,
      });
    }
    return found;
  }

  // ---- Subtitles ----

  const captions = (what, ...more) => player()?.getOption?.('captions', what, ...more);
  function tracks() {
    const found = captions('tracklist', { includeAsr: true }) || [];
    return found.length ? found : (player()?.getPlayerResponse?.()?.captions?.playerCaptionsTracklistRenderer?.captionTracks || []).map(t => ({ languageCode: t.languageCode, kind: t.kind || '', displayName: text(t.name), vss_id: t.vssId, is_translateable: t.isTranslatable }));
  }
  const subtitled = () => tracks().length > 0 && !!player()?.isSubtitlesOn?.();
  const trackName = t => (t?.displayName || t?.languageName || '') + (t?.translationLanguage ? ` › ${t.translationLanguage.languageName}` : '');
  function toggleSubtitles() {
    if (!tracks().length) { say('This video has no subtitles'); return; }
    if (subtitled()) player().toggleSubtitles(); else player().toggleSubtitlesOn();
    if (mode !== 'bar') say(subtitled() ? 'Subtitles on' : 'Subtitles off');
    paint();
  }

  // ---- Like and dislike ----

  // YouTube's own buttons on the page below do the work, so the person's account and the page agree.
  const rater = id => document.querySelector(`ytd-watch-metadata ${id}-button-view-model button`);
  const rated = id => rater(id)?.getAttribute('aria-pressed') === 'true';
  let offered = -Infinity;
  async function rate(id) {
    if (!signedIn()) {
      if (performance.now() - offered < 6000) { signIn(); return; }
      offered = performance.now();
      say(`Sign in to ${id} videos. Choose it again to sign in.`, id, false, 6000);
      return;
    }
    const b = rater(id), was = rated(id), f = current;
    if (!b || b.disabled) { say(`YouTube does not offer ${id} for this video`, id); return; }
    b.click();
    for (let i = 0; i < 20 && rated(id) === was; i++) await new Promise(done => setTimeout(done, 100));
    if (f !== current) return;
    const now = rated(id);
    say(now === was ? 'YouTube did not accept that. Try again.' : id === 'like' ? now ? 'Liked' : 'Like removed' : now ? 'Disliked' : 'Dislike removed', id, now);
    paint();
  }

  let toastTimer;
  function say(words, picture = 'subtitles', lit = false, ms = 1800) {
    toast.replaceChildren(icon(icons[picture]), words);
    toast.classList.toggle('lit', lit);
    lift();
    toast.getBoundingClientRect();
    toast.classList.add('in');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => { toast.classList.remove('in'); lower(); }, ms);
  }

  // ---- What is on screen ----

  // '' is only the film. "line" shows the bar while the arrows still move through the film. "bar" moves among its buttons, "panel" is beside the film,
  // and "end" is what comes over it when it is over.
  let mode = '', pick = 0, until = 0, ticker = 0, lowering, lineFrom = -1; // "lineFrom": the button Up left for the timeline.
  // "deep" while the row of recommended videos is up, with "pickNext" the one chosen in it.
  let deep = false, pickNext = 0, picks = [], picksOf = null;
  const pickStep = 344;
  let pickMore = null, pickLoading = false; // "pickMore": where YouTube's next page of recommendations is.
  /** Fills the row with what YouTube recommends after this film, once per film. */
  function fillShelf() {
    const f = current;
    if (picksOf === f && picks.length) return;
    picksOf = f;
    picks = [];
    pickNext = 0;
    pickMore = null;
    strip.replaceChildren(el('div', 'heading', 'Loading…'));
    info().then(i => {
      if (current !== f) return;
      pickMore = i.nextMore;
      strip.replaceChildren();
      addPicks(i.next);
      if (!picks.length) strip.replaceChildren(el('div', 'heading', 'Nothing recommended.'));
      if (mode) paint();
    }, e => { console.warn('VibeCast', e); picksOf = null; if (current === f) strip.replaceChildren(el('div', 'heading', 'This did not load.')); });
  }
  function addPicks(list) {
    const key = n => n.list || n.id, known = new Set(picks.map(p => key(p.n)));
    for (const n of list) {
      if (known.has(key(n)) || (!n.list && n.id === current?.id)) continue; // No limit: the row goes on for as long as YouTube recommends more.
      known.add(key(n));
      const k = picks.length, pic = el('div', 'thumb', Object.assign(el('img'), { src: n.image || `https://i.ytimg.com/vi/${n.id}/mqdefault.jpg`, decoding: 'async', loading: 'lazy' }));
      if (n.length) pic.append(el('i', '', n.length));
      if (marksOf(n).done) pic.classList.add('done'); else if (seenOf(n)) { const u = el('u'); u.style.width = seenOf(n) + '%'; pic.append(u); }
      const e = el('div', 'pick', pic, el('b', '', n.title));
      e.style.left = k * pickStep + 'px';
      e.onclick = () => choose(n, pic);
      e.onpointermove = m => { if (m.movementX || m.movementY) { deep = true; pickNext = k; show('bar', 15000); morePicks(); } };
      picks.push({ n, e });
      strip.append(e);
    }
  }
  /** YouTube sends recommendations a page at a time. The next page comes while a few of this one are still ahead. */
  function morePicks() {
    const f = current;
    if (!pickMore || pickLoading || pickNext < picks.length - 6) return;
    pickLoading = true;
    post('next', { continuation: pickMore }).then(r => {
      if (current !== f) return;
      const page = read(r);
      pickMore = page.more !== pickMore ? page.more : null;
      addPicks(page.items);
      if (deep) paint();
    }, e => console.warn('VibeCast', e)).finally(() => { pickLoading = false; });
  }
  const buttons = [];
  /** A round icon button. Its name shows only beneath it while it is chosen. */
  function addButton(id, tip, run, cls = '', ...inside) {
    const label = el('div', 'tip', tip), e = el('div', 'button ' + cls, icon(icons[id]), ...inside, label), b = { id, e, label, run };
    e.onclick = run;
    e.onpointermove = m => { if (m.movementX || m.movementY) { deep = false; pick = shown().indexOf(b); show('bar', 4000); } };
    e.onpointerleave = () => { if (mode === 'bar') { pick = -1; paint(); } };
    buttons.push(b);
    under.append(e);
    return b;
  }
  // Most used first: play, the comments one press away, subtitles, settings. Then what belongs together stays side by side: back and on, like and dislike.
  addButton('play', 'Pause', togglePlay, 'main solid');
  addButton('comments', 'Comments', () => openPanel('comments'));
  addButton('subtitles', 'Subtitles', toggleSubtitles);
  addButton('settings', 'Quality, speed and subtitles', () => openPanel('settings'));
  const volumeValue = el('div', 'value'), tellVolume = more => window.chrome?.webview?.postMessage({ vibecast: 'volume', ...more });
  // VibeCast's own volume, which it tells itself. Turning it is VibeCast's work too, in a menu of its own.
  const volumeButton = addButton('volume', 'Volume', () => { const r = volumeButton.e.getBoundingClientRect(); tellVolume({ x: r.left / innerWidth, y: r.top / innerHeight }); }, 'level', volumeValue);
  volumeButton.e.onwheel = w => { w.preventDefault(); w.stopPropagation(); tellVolume({ way: w.deltaY < 0 ? 1 : -1 }); };
  addEventListener('vibecastvolume', () => { if (mode === 'bar') show('bar'); else if (mode) paint(); });
  addButton('restart', 'Start over', () => restart(), 'gap');
  addButton('next', 'Up next', () => openPanel('next'));
  addButton('like', 'Like', () => rate('like'), 'rate gap');
  addButton('dislike', 'Dislike', () => rate('dislike'), 'rate');
  addButton('more', 'Description and chapters', () => openPanel('about'), 'dots gap');
  addButton('details', 'Details', () => openPanel('details'));
  under.append(time);
  const has = id => id === 'volume' ? !!window.__vibecastVolume : id === 'restart' ? !isLive() : id !== 'chapters' || !!current?.info?.chapters.length;
  const shown = () => buttons.filter(b => has(b.id));

  /** Over the film only while there is something to show, so a playing film keeps the screen to itself. */
  function lift() {
    clearTimeout(lowering);
    if (!host.isConnected) document.documentElement.append(host);
    if (!host.matches(':popover-open')) host.showPopover();
  }
  // The player may fill the window only after something is shown here, and would then cover it.
  const again = () => { if (host.matches(':popover-open')) { host.hidePopover(); host.showPopover(); } };
  addEventListener('toggle', e => { if (e.target === player() && e.newState === 'open') again(); }, true);
  addEventListener('fullscreenchange', again, true);
  function lower() {
    clearTimeout(lowering);
    lowering = setTimeout(() => { if (!mode && !jumpButton.classList.contains('in') && !toast.classList.contains('in') && host.matches(':popover-open')) host.hidePopover(); }, 400);
  }

  function show(what, ms = 4000) {
    if (!active()) return;
    if (current?.id !== watched()) begin();
    until = performance.now() + ms;
    if (!mode) { lift(); host.getBoundingClientRect(); } // What comes next slides in from here.
    mode = what;
    ticker ||= setInterval(tick, 250);
    paint();
  }
  /** "stay" leaves an offered jump on the screen when only the time of the bar is over. */
  function hide(stay = false) {
    stopSoon();
    leaves = '';
    mode = '';
    if (!stay) skipped = -Infinity;
    deep = false;
    lineFrom = -1;
    if (dragging) goal = null;
    dragging = pointed = false;
    over = null;
    spot.classList.remove('in');
    paint();
    if (jumpOffered()) return; // The clock goes on for it.
    clearInterval(ticker);
    ticker = 0;
    lower();
  }
  function begin() {
    const f = current = { id: watched(), views: {} };
    cuts.replaceChildren();
    set(still, 'backgroundImage', '');
    info().then(() => { if (current === f) { drawCuts(); if (mode) paint(); } }, e => console.warn('VibeCast', e));
  }
  function drawCuts() {
    const length = player()?.getProgressState().duration;
    cuts.replaceChildren(...current.info.chapters.filter(c => c.at > 0 && c.at < length).map(c => { const e = el('div', 'cut'); e.style.left = c.at / length * 100 + '%'; return e; }));
  }

  function tick() {
    if (leaves === 'next') return; // The next film is on its way.
    if (!active() || current?.id !== watched()) { hide(); return; }
    if (mode === 'end') { if (soon) countDown(); return; }
    if (mode !== 'panel' && !dragging && performance.now() > until && !film()?.paused) { hide(true); return; } // Without the bar, this ends the jump that was still offered.
    paintTime();
    if (soon) countDown();
  }

  function paint() {
    const barOn = mode === 'line' || mode === 'bar';
    if (barOn && !bar.classList.contains('in')) snap = true; // It comes in with everything already in place.
    if (document.documentElement.getAttribute('vibecast-watch') !== (barOn ? 'bar' : mode)) document.documentElement.setAttribute('vibecast-watch', barOn ? 'bar' : mode);
    bar.classList.toggle('in', barOn);
    bar.classList.toggle('line-on', mode === 'line');
    if (mode !== 'bar') deep = false;
    bar.classList.toggle('deep', deep);
    document.documentElement.toggleAttribute('vibecast-deep', deep);
    if (deep) {
      picks.forEach((p, k) => p.e.classList.toggle('on', k === pickNext));
      set(strip, 'transform', `translateX(${-Math.max(0, pickNext - 1) * pickStep}px)`);
    }
    panel.classList.toggle('in', mode === 'panel');
    end.classList.toggle('in', mode === 'end');
    front();
    paintJump();
    if (!mode) return;
    const data = player()?.getVideoData?.() || {}, i = current?.info, here = shown(), on = subtitled(), any = tracks().length > 0, button = id => buttons.find(b => b.id === id);
    name.textContent = i?.title || data.title || '';
    by.textContent = [i?.channel || data.author, i?.views, i?.date, window.__vibecastSound?.()?.surround && '5.1 surround'].filter(Boolean).join(' · ');
    for (const b of buttons) {
      set(b.e, 'display', here.includes(b) ? '' : 'none');
      b.e.classList.toggle('on', mode === 'bar' && here[pick] === b);
    }
    const paused = !!film()?.paused && !window.__vibecast?.isBrief(), p = button('play'), d = icons[paused ? 'play' : 'pause'];
    if (p.e.firstChild.firstChild.getAttribute('d') !== d) p.e.firstChild.firstChild.setAttribute('d', d);
    p.label.textContent = paused ? 'Play' : 'Pause';
    volumeValue.textContent = window.__vibecastVolume || '';
    volumeButton.e.querySelector('path').setAttribute('d', icons[window.__vibecastVolume === 'Muted' ? 'silent' : 'volume']);
    const s = button('subtitles');
    s.label.textContent = !any ? 'No subtitles' : on ? 'Subtitles on' : 'Subtitles off';
    s.e.classList.toggle('lit', on);
    s.e.classList.toggle('off', !any);
    for (const b of buttons) if (b.id === 'like' || b.id === 'dislike') b.e.classList.toggle('lit', rated(b.id));
    button('like').label.textContent = i?.rated ? `Like · ${i.rated}` : 'Like';
    button('comments').label.textContent = i?.said ? `Comments · ${i.said}` : 'Comments';
    if (mode === 'bar' && i && !isLive()) comments(current).catch(e => console.warn('VibeCast', e));
    if (mode === 'panel') placeFilm();
    paintTime();
  }

  const chapterAt = at => current?.info?.chapters.findLast(c => c.at <= at)?.title;
  let lineWidth = 0, snap = true;
  const lineGlide = vibecastGlider([done, x => `scaleX(${x.toFixed(5)})`], [knob, x => `translateX(${(x * lineWidth).toFixed(2)}px)`]);
  const spotGlide = vibecastGlider([spot, x => `translateX(${clamp(x * lineWidth, 128, lineWidth - 128).toFixed(2)}px)`]);
  function paintTime() {
    const s = player()?.getProgressState?.();
    if (!s) return;
    const live = isLive(), from = s.seekableStart || 0, to = (live ? s.seekableEnd : s.duration) || 1, length = Math.max(1, to - from);
    const at = goal ?? s.current, share = clamp((at - from) / length, 0, 1), width = line.clientWidth;
    // Out of sight, resized or under the mouse, the line goes straight to its place. Otherwise it glides there, so it moves evenly.
    const jump = snap || dragging || width !== lineWidth;
    lineWidth = width;
    snap = false;
    if (jump) lineGlide.put(share); else if (goal === null) lineGlide.go(share, 250); else lineGlide.go(share);
    set(loaded, 'transform', `scaleX(${clamp((s.loaded - from) / length, 0, 1).toFixed(4)})`);
    const chapter = !live && chapterAt(at) || '';
    if (part.textContent !== chapter) part.textContent = chapter;
    time.classList.toggle('live', live);
    const words = !live ? `${clock(at)} / ${clock(to)}` : to - at < 15 ? 'Live' : `${clock(to - at)} behind live`;
    if (time.textContent !== words) time.textContent = words;
    paintJump();
  }

  // ---- YouTube's "Jump ahead" ----

  let skipped = -Infinity; // When somebody last skipped forward.
  /** The jump of the part that the film is in now. */
  function jumpHere() {
    const all = current?.id === watched() && !isLive() && current.info?.jumps;
    if (!all?.length) return;
    const at = goal ?? player().getProgressState().current;
    return all.find(j => at >= j.from && at < j.until);
  }
  /** The jump that OK makes: for a few seconds after skipping forward in such a part, unless one of the bar's buttons is chosen. */
  function jumpOffered() {
    if (deep || mode === 'panel' || mode === 'end' || (mode === 'bar' && pick >= 0) || !active()) return;
    const j = jumpHere();
    return j && performance.now() - skipped < j.ms ? j : undefined;
  }
  /** It also shows with the bar, for a mouse. */
  function paintJump() {
    const on = jumpOffered(), j = on || ((mode === 'line' || mode === 'bar') && !deep ? jumpHere() : undefined);
    jumpButton.classList.toggle('in', !!j);
    jumpButton.classList.toggle('on', !!on);
    landing.classList.toggle('in', !!j);
    if (!j) return;
    if (jumpName.textContent !== j.name) jumpName.textContent = j.name;
    const length = player().getProgressState().duration || 1;
    set(landing, 'left', clamp(j.to / length, 0, 1) * 100 + '%');
    jumpButton.classList.toggle('high', spot.classList.contains('in') && (goal ?? j.from) / length > .7); // Not over the picture above the knob.
  }
  function jump(j = jumpHere()) {
    if (!j || window.__vibecast?.refuses()) return;
    skipped = -Infinity;
    goal = null; // The film goes there at once, also in the middle of skipping.
    seekTo(j.to);
    say('Jumping ahead', 'ahead');
  }
  jumpButton.onclick = () => jump();

  /** The picture and chapter at a place on the timeline. */
  function paintSpot(at) {
    if (isLive()) return;
    const s = player().getProgressState();
    if (at === goal) spotGlide.join(lineGlide); else spotGlide.put(clamp(at / (s.duration || 1), 0, 1)); // With the knob, or right under the mouse.
    spotTime.textContent = clock(at);
    spotName.textContent = chapterAt(at) || '';
    // Each level is one size of small pictures, many to a sheet: width # height # how many # across # down # every so many ms # file # key.
    const [address, ...levels] = player().getPlayerResponse?.()?.storyboards?.playerStoryboardSpecRenderer?.spec?.split('|') || [];
    set(still, 'display', levels.length ? '' : 'none');
    if (levels.length) {
      const from = level => {
        const [, , count, cols, rows, every, file, key] = levels[level].split('#').map((v, i) => i < 6 ? +v : v);
        const n = clamp(Math.floor(every ? at * 1000 / every : at / s.duration * count), 0, count - 1), cell = n % (cols * rows);
        const sheet = i => `${address.replace('$L', level).replace('$N', file.replace('$M', i))}&sigh=${encodeURIComponent(key)}`;
        return {
          sheet, sheets: Math.ceil(count / (cols * rows)), image: `url("${sheet(Math.floor(n / (cols * rows)))}")`, size: `${cols * 100}% ${rows * 100}%`,
          place: `${cell % cols / Math.max(1, cols - 1) * 100}% ${Math.floor(cell / cols) / Math.max(1, rows - 1) * 100}%`,
        };
      };
      // Quick movement outruns the sharp pictures. The smallest ones lie beneath them, and are few enough to have them all.
      const sharp = from(levels.length - 1), layers = levels.length > 2 ? [sharp, from(1)] : [sharp];
      if (layers[1] && current) current.sheets ??= Array.from({ length: Math.min(30, layers[1].sheets) }, (_, i) => Object.assign(new Image(), { src: layers[1].sheet(i) }));
      set(still, 'backgroundImage', layers.map(l => l.image).join(', '));
      set(still, 'backgroundSize', layers.map(l => l.size).join(', '));
      set(still, 'backgroundPosition', layers.map(l => l.place).join(', '));
    }
    spot.classList.add('in');
  }

  // ---- Moving through the film ----

  let goal = null, sent = null, steps = 0, lastPress = 0, settle, dragging = false, pointed = false; // "pointed" while a mouse is on the timeline.
  /** A held key, or a remote's button pressed again soon, goes in larger steps the longer it goes on. */
  function seekBy(sign, repeat) {
    const now = performance.now(), gap = now - lastPress;
    lastPress = now;
    steps = repeat || gap < 450 ? steps + 1 : 0;
    skipped = sign > 0 ? now : -Infinity;
    seekTo((goal ?? player().getProgressState().current) + sign * (steps > 30 ? 60 : steps > 10 ? 30 : 10));
  }
  /** The first press acts at once. While more follow, only the timeline moves, and the film goes there at the end. */
  function seekTo(to) {
    const p = player(), s = p.getProgressState();
    if (!s.allowSeeking || window.__vibecast?.refuses()) { goal = null; return; }
    const first = goal === null;
    goal = clamp(to, s.seekableStart || 0, Math.max(0, (s.seekableEnd || s.duration) - 1));
    if (first) p.seekTo(sent = goal, true);
    clearTimeout(settle);
    settle = setTimeout(() => {
      if (goal !== sent) player()?.seekTo(goal, true);
      settle = setTimeout(() => { goal = null; if (!pointed) spot.classList.remove('in'); }, 500);
    }, 350);
    if (mode === 'bar') show('bar', 8000); else show('line'); // The buttons keep their choice while one of them moves the film.
    paintSpot(goal);
  }
  function chapter(sign) {
    const at = goal ?? player().getProgressState().current, all = current?.info?.chapters || [];
    if (!all.length) { seekTo(at + sign * 60); return; }
    const to = sign > 0 ? all.find(c => c.at > at + 1) : all.findLast(c => c.at < at - 4);
    if (to || sign < 0) seekTo(to?.at ?? 0);
  }
  /** Back to the very beginning, playing. Live videos have none. */
  function restart() {
    if (isLive()) return false;
    if (window.__vibecast?.refuses()) return true;
    seekTo(0);
    if (film()?.paused) player().playVideo();
    return true;
  }
  function togglePlay() {
    if (window.__vibecast?.refuses() || window.__vibecast?.pauses()) return;
    if (film()?.paused) player().playVideo(); else player().pauseVideo();
  }

  // ---- The panel ----

  let tab = 'about', items = [], chosen = 0, scroll = 0, over = null, view = null; // "over" is a list opened from the settings, "view" what a tab keeps.

  // Everything in the list moves alike: drawn to its place, fast at first and soft at the end. A new place while it still moves bends the movement, so
  // a held button makes one even glide. The browser plays it away from the page, so the film and a page that is busy do not disturb it.
  const pull = 15, lasts = 640;
  const drawn = `linear(${Array.from({ length: 33 }, (_, i) => { const t = pull * lasts * i / 32000; return i < 32 ? (1 - (1 + t) * Math.exp(-t)).toFixed(4) : 1; })})`;
  /** @param parts Pairs of an element and what gives its transform for the values. */
  function glides(...parts) {
    let from = [], speed = [], to = [], since = 0, running = [];
    const when = ms => to.map((goal, i) => {
      if (ms >= lasts) return [goal, 0];
      const t = Math.max(0, ms) / 1000, away = from[i] - goal, b = speed[i] + pull * away, fade = Math.exp(-pull * t);
      return [goal + (away + b * t) * fade, (b - pull * (away + b * t)) * fade];
    });
    function play() {
      const old = running, still = to.every((x, i) => x === from[i] && !speed[i]);
      const places = still ? [] : Array.from({ length: 33 }, (_, i) => when(i / 32 * lasts).map(v => v[0]));
      running = still ? [] : parts.map(([e, look]) => { const a = e.animate(places.map(p => ({ transform: look(p) })), { duration: lasts, fill: 'backwards' }); a.startTime = since; return a; });
      for (const [e, look] of parts) set(e, 'transform', look(to));
      for (const a of old) a.cancel();
    }
    function go(next, kick) {
      const now = performance.now(), at = when(now - since);
      if (!to.length) { put(next); return; }
      if (!kick && next.every((x, i) => x === to[i])) return;
      [from, speed, to, since] = [at.map(v => v[0]), at.map(v => v[1] + (kick || 0)), next, now];
      play();
    }
    function put(next) { [from, speed, to] = [next, next.map(() => 0), next]; play(); }
    return { go, put };
  }
  const frames = ['mid', 'head', 'foot'].map(c => el('div', 'frame ' + c));
  const listGlide = glides([list, ([y]) => `translateY(${y.toFixed(2)}px)`]);
  const frameGlide = glides([frames[0], ([y, h]) => `translateY(${(y + 23).toFixed(2)}px) scaleY(${(Math.max(0, h - 46) / 100).toFixed(5)})`], [frames[1], ([y]) => `translateY(${y.toFixed(2)}px)`], [frames[2], ([y, h]) => `translateY(${(y + h - 24).toFixed(2)}px)`]);

  for (const id in names) {
    const e = el('div', 'tab', icon(icons[id]), el('span', '', names[id]));
    e.dataset.id = id;
    e.onclick = () => openPanel(id);
    tabs.append(e);
  }

  /** Puts the film in the space beside the panel, whatever the shape of the screen. */
  function placeFilm() {
    const { x, y, s } = vibecastFilmBeside(film(), side);
    document.documentElement.style.setProperty('--vibecast-film', `translate(${Math.round(x)}px, ${Math.round(y)}px) scale(${s.toFixed(4)})`);
  }

  function openPanel(id) {
    const already = mode === 'panel';
    stopSoon();
    show('panel');
    if (mode !== 'panel') return;
    const all = Object.keys(names), way = already ? Math.sign(all.indexOf(id) - all.indexOf(tab)) : 0;
    tab = id;
    over = null;
    paintTabs();
    fill();
    if (way) body.animate([{ opacity: 0, transform: `translateX(${way * 36}px)` }, { opacity: 1, transform: 'none' }], { duration: 260, easing: 'cubic-bezier(.2, .8, .2, 1)' });
  }
  function paintTabs() {
    for (const t of tabs.children) { t.classList.toggle('on', t.dataset.id === tab); set(t, 'display', has(t.dataset.id) ? '' : 'none'); }
  }

  /** Draws the chosen tab. Each one stays as it was, with the place in it, for as long as the film does. */
  async function fill() {
    const f = current, id = tab;
    if (id === 'settings') { settings(); return; }
    if (id === 'details') { details(); return; }
    if (f.views[id]) { use(f.views[id]); return; }
    if (id === 'comments') use({ title: ghosts(6), items: [] }); else note('Loading…');
    const here = () => f === current && tab === id && mode === 'panel';
    try {
      const i = await info(), v = id === 'comments' ? await comments(f) : { items: [], chosen: 0, scroll: 0 };
      if (id === 'about') v.items.push(about(i));
      if (id === 'chapters') {
        for (const c of i.chapters) v.items.push(entry('row', () => { hide(); seekTo(c.at); }, el('div', 'when', clock(c.at)), el('span', '', c.title)));
        v.chosen = Math.max(0, i.chapters.findLastIndex(c => c.at <= player().getProgressState().current));
      }
      if (id === 'next') v.items = i.next.map(upNext);
      if (v.items.length) f.views[id] = v;
      if (!here()) return;
      paintTabs();
      if (v.items.length) use(v);
      else note(id !== 'comments' ? 'Nothing here.' : isLive() ? 'Live videos have no comments.' : 'Comments are turned off for this video.');
    } catch (e) {
      console.warn('VibeCast', e);
      if (here()) use({ items: [entry('row', fill, el('span', '', 'This did not load. Choose it to try again.'))] });
    }
  }
  const note = words => use({ title: el('div', 'title', words), items: [] });

  function entry(cls, run, ...inside) {
    const e = el('div', 'item ' + cls, ...inside), it = { e, run };
    e.onpointermove = m => { const i = m.movementX || m.movementY ? items.indexOf(it) : -1; if (i >= 0 && i !== chosen) { chosen = i; mark(); } };
    e.onclick = () => { const i = items.indexOf(it); if (i >= 0) { chosen = i; mark(); run?.(); } };
    return it;
  }

  /** What the list shows of a view: a title, each thing with what waits below it, and what comes at the end. */
  const drawnOf = v => [...frames, ...(v.title ? [v.title] : []), ...v.items.flatMap(i => i.wait ? [i.e, i.wait] : [i.e]), ...(v.tail ? [v.tail] : [])];
  /** Sizes are all read before anything is written, so the page is laid out only once. */
  function check(all) { for (const i of all) i.measure?.(); for (const i of all) i.tell?.(); }
  function use(v) {
    view = v;
    items = v.items;
    chosen = clamp(v.chosen || 0, 0, Math.max(0, items.length - 1));
    list.replaceChildren(...drawnOf(v));
    check(items);
    scroll = v.scroll || 0;
    if (chosen && !scroll && !v.steady) reveal(true, true); else mark(true);
    if (v.fresh) { v.fresh = false; arrive(items.slice(v.below || 0).map(i => i.e), 26); }
  }
  /** @param now Without a movement. */
  function mark(now) {
    items.forEach((i, n) => i.e.classList.toggle('on', n === chosen));
    scroll = clamp(scroll, 0, Math.max(0, list.offsetHeight - body.clientHeight));
    const e = items[chosen]?.e, framed = !!e && !e.classList.contains('text'), was = frames[0].classList.contains('in');
    listGlide[now ? 'put' : 'go']([-Math.round(scroll)]);
    for (const f of frames) f.classList.toggle('in', framed);
    if (framed) {
      const inset = e.offsetLeft - 24; // A reply stands further in.
      for (const f of frames) set(f, 'left', 24 + inset + 'px');
      frameGlide[now || !was ? 'put' : 'go']([e.offsetTop, e.offsetHeight]);
    }
    view.chosen = chosen;
    view.scroll = scroll;
  }
  /** Brings the choice into view with a bit of what is around it. Comments pass by a place that stays, so the eyes can rest there. */
  function reveal(down = true, now = false) {
    const e = items[chosen].e, high = body.clientHeight, edge = 90, from = e.offsetTop, to = from + e.offsetHeight;
    if (e.offsetHeight > high - 2 * edge) scroll = down ? from - 14 : to - high + 50;
    else if (view.steady) scroll = chosen ? Math.max(from - high * .24, to - high + edge) : 0;
    else if (to > scroll + high - edge) scroll = to - high + edge;
    else if (from < scroll + edge) scroll = chosen ? from - edge : 0;
    mark(now);
  }
  function move(sign, by = 1, held = false) {
    const e = items[chosen]?.e, high = body.clientHeight;
    if (!e) return;
    // After the wheel, it goes on from what is in sight.
    if (e.offsetTop + e.offsetHeight < scroll || e.offsetTop > scroll + high) {
      const seen = items.findIndex(i => i.e.offsetTop >= scroll + 14);
      if (seen >= 0) { chosen = seen; mark(true); return; }
    }
    // First the rest of something longer than the panel, then the next thing.
    const hidden = sign > 0 ? e.offsetTop + e.offsetHeight - (scroll + high - 50) : scroll + 14 - e.offsetTop;
    if (hidden > 4) { scroll += sign * Math.min(hidden, by > 1 ? high * .8 : 280); mark(); return; }
    const to = clamp(chosen + sign * by, 0, items.length - 1);
    if (to !== chosen) { chosen = to; reveal(sign > 0); }
    else if (!held && items.length > 1) listGlide.go([-Math.round(scroll)], sign * -420); // The end gives a little and comes back.
    if (sign > 0 && items.length - chosen < 8) view.extend?.();
  }
  const inSight = e => { const top = e.offsetTop - scroll; return top < body.clientHeight + 60 && top + e.offsetHeight > -60; };
  /** They come up one after the other, those in sight. */
  function arrive(all, by, from = 0) {
    all.filter(inSight).slice(0, 10).forEach((e, i) => e.animate([{ opacity: 0, transform: `translateY(${by}px)` }, { opacity: 1, transform: 'none' }], { duration: 420, delay: from + i * 34, easing: drawn, fill: 'backwards' }));
  }
  const slides = new WeakMap();
  /** Changes the list, and lets what was in sight glide from where it was to its new place. What went fades out where it stood. */
  function shift(change) {
    const top = list.getBoundingClientRect().top, was = new Map();
    for (const e of list.children) if (e.matches('.item, .title, .ghost') && inSight(e)) was.set(e, [e.getBoundingClientRect().top - top, e.offsetTop, e.offsetLeft, e.offsetWidth]);
    change();
    for (const [e, [at, y, x, width]] of was) {
      if (!e.isConnected) {
        const gone = e.cloneNode(true);
        gone.classList.add('gone');
        gone.classList.remove('item', 'on');
        gone.style.cssText = `position:absolute;margin:0;top:${y}px;left:${x}px;width:${width}px;pointer-events:none`;
        list.append(gone);
        gone.animate([{ opacity: 1 }, { opacity: 0 }], { duration: 130, fill: 'forwards' }).onfinish = () => gone.remove();
        continue;
      }
      slides.get(e)?.cancel();
      const by = at - e.offsetTop;
      if (Math.abs(by) > .5) slides.set(e, e.animate([{ transform: `translateY(${by}px)` }, { transform: 'none' }], { duration: lasts, easing: drawn }));
    }
    // What was out of sight and may come into it waits until the rest has made way.
    const high = body.clientHeight;
    for (const { e } of items) if (!was.has(e) && Math.abs(e.offsetTop - scroll) < 2 * high) e.animate([{ opacity: 0 }, { opacity: 1 }], { duration: 240, delay: 110, fill: 'backwards' });
  }

  function about(i) {
    const who = el('div', 'channel', ...(i.picture ? [Object.assign(el('img'), { src: i.picture })] : []), el('div', '', i.channel, el('small', '', i.subscribers)));
    return entry('text', null, el('div', 'head', i.title), el('div', 'facts', [i.views, i.date, i.likes].filter(Boolean).join(' · ')), who, el('div', 'words', i.words || 'This video has no description.'));
  }

  function upNext(n) {
    const pic = el('div', 'thumb', Object.assign(el('img'), { src: n.image || `https://i.ytimg.com/vi/${n.id}/mqdefault.jpg` }));
    if (n.length) pic.append(el('i', '', n.length));
    if (marksOf(n).done) pic.classList.add('done'); else if (seenOf(n)) { const u = el('u'); u.style.width = seenOf(n) + '%'; pic.append(u); }
    return entry('row next', () => choose({ ...n, list: null }, pic), pic, el('span', '', el('b', '', n.title), el('small', '', n.about)));
  }

  // ---- Comments ----

  /** Empty shapes where comments will be. */
  function ghosts(count, cls = '') {
    return el('div', cls && 'ghosts', ...Array.from({ length: count }, () => el('div', 'ghost ' + cls, el('u'), el('div', '', el('p'), el('p'), el('p')))));
  }
  /** The comments of a film, asked for once. That happens as soon as their button is in sight, so they are there when it is pressed. */
  function comments(f) {
    return f.comments ??= info().then(async i => {
      const v = { items: [], chosen: 0, scroll: 0, steady: true, fresh: true };
      if (i.comments) await firstComments(v, i.comments);
      return v;
    }).catch(e => { f.comments = null; throw e; });
  }
  async function firstComments(v, token) {
    const found = await commentsOf(token), orders = found.orders.slice(0, 2), kept = {}, count = found.count ? `${found.count} comments` : 'Comments';
    let now = Math.max(0, orders.findIndex(o => o.on)), more = found.more, turn = 0;
    const listed = page => page.items.map((c, n) => comment(v, c, null, n < 7));
    const tail = () => { v.tail = more ? ghosts(1) : null; };
    let top = [];
    if (orders.length === 2 && found.items.length) {
      const names = orders.map(o => el('div', '', o.name)), pill = el('div', 'orders', el('i'), ...names);
      const paintOrder = () => { pill.classList.toggle('second', now === 1); names.forEach((e, i) => e.classList.toggle('now', i === now)); };
      paintOrder();
      const order = entry('order', async () => {
        const mine = ++turn, was = now, draw = (fresh, moreNow) => {
          more = moreNow;
          tail();
          v.items = [order, ...fresh];
          v.title = null;
          v.chosen = v.scroll = 0;
          v.below = 1; // The switch itself stays.
          v.fresh = true;
          if (view === v) use(v);
        };
        if (v.items.length > 1) kept[now] = [v.items.slice(1), more];
        now = 1 - now;
        paintOrder();
        if (kept[now]) { draw(...kept[now]); return; }
        more = null;
        v.items = [order];
        v.tail = ghosts(5);
        if (view === v) { items = v.items; chosen = 0; scroll = 0; list.replaceChildren(...drawnOf(v)); mark(); }
        try {
          const page = await commentsOf(orders[now].token);
          if (mine === turn) draw(listed(page), page.more);
        } catch (e) {
          console.warn('VibeCast', e);
          if (mine !== turn) return;
          now = kept[was] ? was : 1 - was; // Back to those that are there.
          paintOrder();
          draw(...(kept[now] || [[], null]));
        }
      }, el('span', '', count), pill);
      top = [order];
    } else if (found.count) v.title = el('div', 'title', count);
    v.chosen = top.length;
    v.items = [...top, ...listed(found)];
    tail();
    /** The next page, shortly before the last comment is reached. */
    v.extend = async () => {
      if (!more) return;
      const token = more, mine = now;
      more = null;
      try {
        const next = await commentsOf(token);
        /** Somebody changed the order meanwhile. The rest goes to the comments that were put away. */
        const away = from => {
          if (mine === now) return false;
          kept[mine]?.[0].push(...next.items.slice(from).map(c => comment(v, c, null)));
          if (kept[mine]) kept[mine][1] = next.more;
          return true;
        };
        if (away(0)) return;
        // A few at a time: drawing twenty at once would hold up the movement, and the film.
        for (let i = 0; i < next.items.length; i += 2) {
          const added = next.items.slice(i, i + 2).map(c => comment(v, c, null));
          v.items.push(...added);
          if (view !== v) continue;
          v.tail?.before(...added.map(i => i.e));
          check(added);
          arrive(added.map(i => i.e), 0);
          await new Promise(done => setTimeout(done, 50));
          if (away(i + 2)) return;
        }
        more = next.more;
        const last = v.tail;
        tail();
        if (view === v) { if (v.tail) last?.replaceWith(v.tail); else last?.remove(); }
      } catch (e) { console.warn('VibeCast', e); if (mine === now) more = token; else if (kept[mine]) kept[mine][1] = token; }
    };
  }
  /** Draws comments again after some came or went in the middle. The choice stays with the one it was on. */
  function redraw(v, fallback) {
    if (view !== v) return;
    const now = items[chosen];
    shift(() => {
      items = v.items;
      list.replaceChildren(...drawnOf(v));
      check(items);
    });
    chosen = Math.max(0, items.indexOf(items.includes(now) ? now : fallback));
    mark();
  }

  /** @param parent The comment that this one answers, or null. @param soon It is among the first, so its picture is fetched ahead. */
  function comment(v, c, parent, soon) {
    const words = el('div', 'words', ...c.words), hint = el('span', 'act'), marks = el('div', 'marks'), face = el('div', 'face'), who = el('div', 'who');
    const picture = (box, src) => { const p = el('img'); p.decoding = 'async'; if (!soon) p.loading = 'lazy'; p.onload = () => p.classList.add('in'); p.src = src; box.prepend(p); };
    if (c.who || c.maker) who.append(el('b', c.maker ? 'maker' : '', c.who || current?.info?.channel || ''));
    if (c.sure && !c.maker) who.append(icon(icons.check));
    if (c.when) who.append(el('span', '', c.when));
    if (c.likes && c.likes !== '0') marks.append(el('span', '', icon(icons.like), c.likes));
    if (c.heart) {
      const heart = el('span', 'heart', icon(icons.heart)), by = c.by || current?.info?.picture;
      if (by) picture(heart, by);
      marks.append(heart);
    }
    marks.append(hint);
    if (c.picture) picture(face, c.picture);
    const count = c.answers && c.replies && c.replies !== '0' ? `${c.replies} ${c.replies === '1' ? 'reply' : 'replies'}` : '';
    let answers = null, whole = false, loading = false, long = null;
    /** OK shows all of the words and the replies. OK again puts them away. */
    const turn = async () => {
      if (loading || (!long && !count)) return;
      whole = !whole;
      if (!whole) {
        if (answers) v.items = v.items.filter(i => !answers.includes(i));
        put();
        return;
      }
      if (!count) { put(); return; }
      if (!answers) {
        // Empty shapes make room at once, and the replies take their place.
        loading = true;
        it.wait = ghosts(Math.min(3, parseInt(c.replies) || 1), 'reply');
        const room = it.wait;
        put();
        room.animate([{ opacity: 0 }, { opacity: 1 }], { duration: 200, delay: 160, fill: 'backwards' }); // Once the comments below have made way.
        try { answers = await replies(c.answers); } catch (e) { console.warn('VibeCast', e); }
        loading = false;
        it.wait = null;
        if (!answers) whole = false;
      }
      if (answers) v.items.splice(v.items.indexOf(it) + 1, 0, ...answers);
      put();
      if (answers && view === v) arrive(answers.map(i => i.e), -16);
    };
    function put() {
      const mine = view === v && items[chosen] === it;
      if (view === v) redraw(v, it); else it.e.classList.toggle('whole', whole);
      if (mine) reveal();
    }
    const it = entry('comment' + (parent ? ' reply' : ''), turn, face, el('div', 'said', ...(c.pinned ? [el('div', 'pin', icon(icons.pin), 'Pinned')] : []), who, words, marks));
    /** Puts the replies away from one of them, and goes back to what they answer. */
    if (parent) it.leave = parent; else it.leave = () => {
      if (!whole || !answers) return;
      chosen = items.indexOf(it);
      turn();
    };
    async function replies(token) {
      const found = await commentsOf(token);
      // YouTube sometimes begins with a single one.
      for (let i = 0; i < 2 && found.more && found.items.length < 5; i++) { const next = await commentsOf(found.more); found.items.push(...next.items); found.more = next.more; }
      const got = found.items.map(r => comment(v, r, it.leave, true));
      if (!found.more) return got;
      const label = el('span', '', 'Show more replies');
      let busy = false;
      const more = entry('reply row', async () => {
        if (busy) return;
        busy = true;
        label.textContent = 'Loading…';
        try {
          const next = await replies(found.more), at = v.items.indexOf(more);
          answers.splice(answers.indexOf(more), 1, ...next);
          if (at >= 0) { v.items.splice(at, 1, ...next); redraw(v, next[0]); if (view === v) { arrive(next.map(i => i.e), -16); reveal(); } }
        } catch (e) { console.warn('VibeCast', e); label.textContent = 'Show more replies'; }
        busy = false;
      }, label);
      more.leave = it.leave;
      return [...got, more];
    }
    /** Whether the words are longer than what is shown of them. That stays as it is. */
    it.measure = () => { long ??= words.scrollHeight > words.clientHeight + 2; };
    /** Says what OK does. */
    it.tell = () => {
      it.e.classList.toggle('clipped', long);
      it.e.classList.toggle('whole', whole);
      const says = whole ? (count ? 'Hide replies' : 'Show less') : [long && 'Read more', count].filter(Boolean).join(' · ');
      if (hint.dataset.says !== says) { hint.dataset.says = says; hint.replaceChildren(...(says ? [says, icon(icons.down)] : [])); }
    };
    return it;
  }

  // ---- Settings ----

  let quality = null; // The one chosen here, or null while YouTube chooses.
  const pair = (title, value, run) => entry('row', run, el('span', '', title), el('em', '', value + '  ›'));
  function choices(title, options) {
    const back = chosen;
    over = { back };
    use({
      title: el('div', 'title', title), chosen: Math.max(0, options.findIndex(o => o.on)),
      items: options.map(o => entry('row', () => {
        o.run();
        over = null;
        setTimeout(() => { if (mode === 'panel' && tab === 'settings' && !over) settings(back); }, 150); // The player answers a moment later.
      }, el('span', '', o.name), ...(o.on ? [el('em', 'tick', '✓')] : []))),
    });
  }
  const autoplay = () => document.querySelector('.ytp-autonav-toggle-button');
  const playsOn = () => autoplay()?.getAttribute('aria-checked') === 'true';
  /** What can be chosen about the video: { Subtitles, Speed, Quality }, each { now, options: [{ name, on, run }] }, without those it does not have. */
  function chooses() {
    const p = player(), sets = {}, track = captions('track'), all = tracks(), on = subtitled(), language = navigator.language.split('-')[0];
    if (all.length) {
      const options = [{ name: 'Off', on: !on, run: () => { if (subtitled()) p.toggleSubtitles(); } }];
      const choose = t => () => { if (!subtitled()) p.toggleSubtitlesOn(); p.setOption('captions', 'track', t); };
      for (const t of all) options.push({ name: trackName(t), on: on && !track?.translationLanguage && track?.languageCode === t.languageCode && (track.kind || '') === (t.kind || ''), run: choose(t) });
      const source = all.find(t => t.is_translateable);
      if (source && !all.some(t => t.languageCode?.split('-')[0] === language)) {
        const translationLanguage = { languageCode: language, languageName: new Intl.DisplayNames([language], { type: 'language' }).of(language) };
        options.push({ name: `${translationLanguage.languageName} (translated automatically)`, on: on && track?.translationLanguage?.languageCode === language, run: choose({ ...source, translationLanguage }) });
      }
      sets.Subtitles = { now: on ? trackName(track) || 'On' : 'Off', options };
    }
    const rate = p.getPlaybackRate?.() ?? 1, speed = r => r === 1 ? 'Normal' : r + '×', rates = p.getAvailablePlaybackRates?.() || [];
    if (rates.length) sets.Speed = { now: speed(rate), options: rates.map(r => ({ name: speed(r), on: r === rate, run: () => p.setPlaybackRate(r) })) };
    const qualities = (p.getAvailableQualityData?.() || []).filter(q => q.isPlayable), chosenOne = qualities.find(q => q.quality === quality), label = p.getPlaybackQualityLabel?.();
    if (qualities.length) sets.Quality = { now: chosenOne?.qualityLabel || (label ? `Auto (${label})` : 'Auto'), options: [
      { name: 'Auto', on: !chosenOne, run: () => { quality = null; p.setPlaybackQualityRange('auto', 'auto'); } },
      ...qualities.map(q => ({ name: q.qualityLabel, on: q === chosenOne, run: () => { quality = q.quality; p.setPlaybackQualityRange(q.quality, q.quality); } })),
    ] };
    return sets;
  }
  function settings(at = 0) {
    const p = player(), rows = [], sets = chooses(), row = name => { if (sets[name]) rows.push(pair(name, sets[name].now, () => choices(name, chooses()[name]?.options || []))); };
    if (sets.Subtitles) {
      row('Subtitles');
      const { size: shared, sizes: sharedSizes } = window.__vibecastSubtitles || {};
      // One size for every app, unless YouTube keeps a look of its own.
      if (shared) rows.push(pair('Subtitle size', sharedSizes[shared][0], () => choices('Subtitle size', Object.entries(sharedSizes).map(([id, [name]]) => ({ name, on: id === shared, run: () => window.chrome?.webview?.postMessage({ vibecast: 'subtitles', size: id }) })))));
      const size = captions('fontSize') ?? 0, sizes = [['Small', -1], ['Normal', 0], ['Large', 1], ['Larger', 2], ['Largest', 3]];
      if (!shared) rows.push(pair('Subtitle size', sizes.find(s => s[1] === size)?.[0] || 'Normal', () => choices('Subtitle size', sizes.map(([name, n]) => ({ name, on: n === size, run: () => p.setOption('captions', 'fontSize', n) })))));
    }
    row('Speed');
    row('Quality');
    if (autoplay()) rows.push(entry('row', () => { autoplay().click(); settings(chosen); }, el('span', '', 'Play the next video by itself'), el('em', '', playsOn() ? 'On' : 'Off')));
    use({ items: rows, chosen: at });
  }

  // ---- Details: what is really playing, read again every second while it is open ----

  let detailsTimer = 0, counted = null;
  function measured() {
    const p = player(), n = p?.getStatsForNerds?.() || {}, v = film(), q = v?.getVideoPlaybackQuality?.(), now = performance.now(), facts = [];
    const add = (k, x) => { if (x !== undefined && x !== null && x !== '') facts.push([k, String(x)]); };
    add('Quality', p?.getPlaybackQualityLabel?.());
    add('Picture', v?.videoWidth && `${v.videoWidth} × ${v.videoHeight}`);
    if (q) {
      const before = counted;
      counted = { v, now, frames: q.totalVideoFrames };
      if (before?.v === v && !v.paused && now - before.now > 500 && q.totalVideoFrames > before.frames) add('Frames per second', `about ${Math.round((q.totalVideoFrames - before.frames) * 1000 / (now - before.now))}`);
      add('Dropped frames', `${q.droppedVideoFrames.toLocaleString()} of ${q.totalVideoFrames.toLocaleString()}`);
    }
    add('Formats', n.codecs);
    const heard = window.__vibecastSound?.();
    if (heard) add('Sound', heard.surround ? '5.1 surround' : `Stereo${{ none: ' (this video has no 5.1)', failed: ' (5.1 could not be played)', decoder: ' (5.1 needs a Dolby decoder in Windows)', format: ' (YouTube offers its 5.1 only to other devices)',
      output: ' (your sound output or settings allow only stereo)', youtube: ' (YouTube chose stereo)' }[heard.why] || ''}`);
    add('Colour', n.color);
    add('Connection', n.bandwidth_kbps);
    add('Loaded ahead', n.buffer_health_seconds);
    add('Behind live', isLive() ? n.live_latency_secs : '');
    add('Protection', n.drm);
    add('Screen in HDR', matchMedia('(dynamic-range: high)').matches ? 'yes' : 'no');
    return facts;
  }
  function details() {
    clearInterval(detailsTimer);
    const draw = () => {
      if (mode !== 'panel' || tab !== 'details') { clearInterval(detailsTimer); detailsTimer = 0; return; }
      const keep = view?.details ? { chosen, scroll } : { chosen: 0, scroll: 0 };
      use({ details: true, items: measured().map(([k, x]) => entry('text fact', null, el('small', '', k), x)), ...keep });
    };
    draw();
    detailsTimer = setInterval(draw, 1000);
  }

  // ---- For the assistant ----

  // Where the player got the subtitles of a video. Only an address that it asked for itself is answered.
  const spoken = new Map();
  try {
    new PerformanceObserver(l => { for (const e of l.getEntries()) if (e.name.includes('/api/timedtext')) { const id = new URL(e.name).searchParams.get('v'); if (id) spoken.set(id, e.name); } }).observe({ type: 'resource', buffered: true });
  } catch (x) { console.warn('VibeCast', x); }
  /** What is said in all of the video, as [seconds, words], or null without subtitles. Off, they are turned on for a moment to get them. */
  async function script() {
    const id = watched(), p = player(), get = async () => {
      if (!spoken.has(id)) return null;
      const u = new URL(spoken.get(id));
      if (u.origin !== location.origin) return null;
      u.searchParams.set('fmt', 'json3');
      const r = await fetch(u), t = r.ok ? await r.text() : '';
      return t ? (JSON.parse(t).events || []).filter(e => e.segs).map(e => [e.tStartMs / 1000, e.segs.map(s => s.utf8 || '').join('').replace(/\s+/g, ' ').trim()]).filter(l => l[1]) : null;
    };
    if (!id || !p || isLive()) return null;
    if (!spoken.has(id) && tracks().length && !subtitled()) {
      const hide = new CSSStyleSheet();
      hide.replaceSync('.ytp-caption-window-container { opacity: 0 !important }');
      document.adoptedStyleSheets = [...document.adoptedStyleSheets, hide];
      p.toggleSubtitlesOn();
      try { for (let i = 0; i < 40 && !spoken.has(id); i++) await new Promise(r => setTimeout(r, 100)); } finally {
        if (watched() === id && subtitled()) p.toggleSubtitles();
        setTimeout(() => { document.adoptedStyleSheets = document.adoptedStyleSheets.filter(s => s !== hide); }, 300);
      }
    }
    return get();
  }
  const controls = () => ({ choices: Object.entries(chooses()).map(([name, c]) => ({ name, now: c.now, options: c.options.map(o => o.name) })), facts: measured().map(([name, value]) => ({ name, value })), chapters: current?.id === watched() ? current.info?.chapters || [] : [] });
  function chooseOption(name, option) { const o = chooses()[name]?.options.find(o => o.name === option); o?.run(); return !!o; }

  // ---- The end of a film ----

  const perRow = 3, cardStep = [448, 332];
  // Where the choice is: "line" at the top or "grid", and the place in it. "leaves" is 'replay' or 'next' while the page goes, and "soon" what plays by itself.
  let zone = 'grid', choice = 0, nexts = [], endOf = null, leaves = '', soon = null, endSince = 0;
  const endChoices = [];
  function addChoice(id, name, run, there = () => true) {
    const c = { e: el('div', 'choice ' + id, icon(icons[id]), name), run, there };
    c.e.onclick = () => { if (!leaves) run(); };
    c.e.onpointermove = m => { if ((m.movementX || m.movementY) && !leaves) { zone = 'line'; choice = tops().indexOf(c); stopSoon(); paintEnd(); } };
    endChoices.push(c);
    top.append(c.e);
  }
  const tops = () => endChoices.filter(c => c.there());
  addChoice('replay', 'Replay', () => replay(), () => !isLive());
  addChoice('comments', 'Comments', () => openPanel('comments'));

  /** The colors of VibeCast's own menus. They fade when the look changes, which they can only as named properties of the page. */
  const plainLook = { accent, lit: '#f7bc35', low: '#e29808', on: '#14110a', halo: '#ffc03a', round: 1 };
  for (const [name, initialValue] of Object.entries(plainLook)) try { CSS.registerProperty({ name: '--vc-' + name, syntax: name === 'round' ? '<number>' : '<color>', inherits: true, initialValue: String(initialValue) }); } catch { /* There already. */ }
  function dress() { for (const [name, value] of Object.entries({ ...plainLook, ...window.__vibecastLook })) end.style.setProperty('--vc-' + name, value); }
  addEventListener('vibecastlook', dress);
  dress();

  function ended() {
    const id = watched();
    if (window.__vibecastTv?.follows) {
      // The queue of a phone goes on, so neither YouTube's countdown nor the one here may. The end shows only when nothing came.
      document.querySelector('.ytp-autonav-endscreen-upnext-cancel-button')?.click();
      setTimeout(() => { if (film()?.ended && watched() === id) showEnd(true); }, 6000);
      return;
    }
    // In a playlist YouTube goes on at once, so nothing needs to come in between.
    if (new URLSearchParams(location.search).get('list')) setTimeout(() => { if (film()?.ended && watched() === id) showEnd(true); }, 900);
    else showEnd(true);
  }
  /** @param first The film has just ended. Otherwise somebody comes back from the comments, and nothing plays by itself. */
  function showEnd(first = false) {
    document.querySelector('.ytp-autonav-endscreen-upnext-cancel-button')?.click(); // The countdown here takes its place.
    const colors = player()?.getStatsForNerds?.()?.color || '';
    document.documentElement.toggleAttribute('vibecast-hdr', /2084|b67|hlg|pq/i.test(colors));
    end.classList.remove('leaves', 'gone');
    const seen = mode === 'end';
    show('end');
    if (mode !== 'end') return;
    over = null;
    leaves = '';
    const f = current, data = player()?.getVideoData?.() || {};
    lastName.textContent = f.info?.title || data.title || '';
    lastBy.textContent = f.info?.channel || data.author || '';
    for (const c of endChoices) set(c.e, 'display', c.there() ? '' : 'none');
    if (!seen) for (const [i, c] of tops().entries()) rise(c.e, 60 + i * 40);
    if (first) [zone, choice, endSince] = ['grid', 0, performance.now()];
    const begin = () => { if (first && nexts.length && playsOn() && film()?.ended) startSoon(); };
    if (endOf === f && nexts.length) { paintEnd(); begin(); return; }
    endOf = f;
    nexts = [];
    [zone, choice] = ['grid', 0];
    cards.replaceChildren(ring);
    paintEnd();
    const fillEnd = list => {
      if (current !== f) return;
      if (list.length) { nexts = list.map(endCard); cards.append(...nexts.map(n => n.e)); }
      else { cards.append(el('div', 'none', 'Nothing recommended.')); if (tops().length) zone = 'line'; }
      if (mode !== 'end') return;
      paintEnd();
      nexts.slice(0, 6).forEach((n, i) => rise(n.e, 90 + i * 45));
      begin();
    };
    const known = f.info?.next || onPage(f);
    if (known) fillEnd(known);
    else info().then(i => fillEnd(i.next), e => {
      console.warn('VibeCast', e);
      if (current !== f) return;
      endOf = null; // Asked again when the page comes back.
      cards.append(el('div', 'none', "Recommendations didn't load."));
      if (tops().length) zone = 'line';
      if (mode === 'end') paintEnd();
    });
  }
  const rise = (e, delay) => e.animate([{ opacity: 0, transform: 'translateY(34px) scale(.96)' }, { transform: 'none' }], { duration: 520, delay, easing: drawn, fill: 'backwards' });

  function endCard(n, k) {
    const img = Object.assign(el('img'), { decoding: 'async' }), pic = el('div', 'pic', img), e = el('div', 'card', pic, el('b', '', n.title), el('small', '', n.about));
    if (n.length) pic.append(el('i', '', n.length));
    const seen = seenOf(n);
    if (marksOf(n).done) e.classList.add('done'); else if (seen) { const u = el('u'); u.style.width = seen + '%'; pic.append(u); }
    e.style.transform = `translate(${k % perRow * cardStep[0]}px, ${Math.floor(k / perRow) * cardStep[1]}px)`;
    const card = { n, e, pic, img };
    e.onpointermove = m => { if ((m.movementX || m.movementY) && !leaves && (zone !== 'grid' || choice !== k)) { [zone, choice] = ['grid', k]; stopSoon(); paintEnd(false); } };
    e.onclick = () => { if (!leaves) pickCard(card); };
    return card;
  }
  /** The large picture of a card, or the one that came with the recommendation where there is none. YouTube then sends a tiny grey one. */
  function loadCard({ n, img }) {
    if (img.src) return;
    const spare = n.image || `https://i.ytimg.com/vi/${n.id}/mqdefault.jpg`;
    vibecastSteady(img, spare);
    const seen = img.onload;
    img.onload = () => { if (img.naturalWidth <= 120 && img.src !== spare && /\/hq720\.jpg$/.test(img.src)) img.src = spare; else seen(); };
    img.src = `https://i.ytimg.com/vi/${n.id}/hq720.jpg`;
  }
  let endRow = 0;
  /** @param moves Whether the rows may move. A mouse chooses what is under it, which must stay there. */
  function paintEnd(moves = true) {
    const row = Math.floor(choice / perRow), rows = Math.ceil(nexts.length / perRow);
    if (zone === 'line') endRow = moves ? 0 : endRow;
    else if (moves) endRow = clamp(row < endRow ? row : row > endRow + 1 ? row - 1 : endRow, 0, Math.max(0, rows - 2));
    set(cards, 'transform', `translateY(${-endRow * cardStep[1]}px)`);
    nexts.forEach((n, k) => {
      n.e.classList.toggle('on', zone === 'grid' && k === choice);
      if (Math.floor(k / perRow) < endRow + 3) loadCard(n);
    });
    tops().forEach((c, i) => c.e.classList.toggle('on', zone === 'line' && i === choice));
    const on = zone === 'grid' && !!nexts[choice];
    if (on) {
      if (!ring.classList.contains('in')) { ring.style.transition = 'opacity .2s'; ring.getBoundingClientRect(); }
      set(ring, 'transform', `translate(${choice % perRow * cardStep[0]}px, ${row * cardStep[1]}px)`);
      ring.getBoundingClientRect();
      ring.style.transition = '';
    }
    ring.classList.toggle('in', on);
    front();
  }

  function startSoon() {
    const count = el('div', 'count');
    count.style.setProperty('--for', '10s');
    nexts[0].pic.append(count);
    soon = { card: nexts[0], at: performance.now() + 10000, count };
    countDown();
    count.getBoundingClientRect();
    count.classList.add('in');
  }
  function countDown() {
    const left = Math.ceil((soon.at - performance.now()) / 1000);
    if (left <= 0) { const { card } = soon; stopSoon(); openNext(card); } else soon.count.textContent = `Plays in ${left}`;
  }
  function stopSoon() {
    if (!soon) return;
    const { count } = soon;
    soon = null;
    count.classList.remove('in');
    setTimeout(() => count.remove(), 300);
  }

  /** In a party it is asked first whether it plays now. */
  function pickCard(card) {
    stopSoon();
    const b = card.pic.getBoundingClientRect();
    if (!askFor(card.n, { x: b.left + b.width * .12, y: b.top + b.height * .62 }, () => openNext(card))) openNext(card);
  }
  /** The picture grows out of its card over everything, stays until the next film runs, and then dissolves into it. */
  function openNext({ n, pic, img }) {
    if (leaves === 'next') return;
    const from = startOf(n), f = current, plain = () => { hide(); go(n.id, from, n.list); };
    if (mode !== 'end' || tv.small || !img.naturalWidth || !pic.checkVisibility()) { plain(); return; }
    leaves = 'next';
    const w = innerWidth, h = innerHeight, b = pic.getBoundingClientRect(), s = Math.max(b.width / w, b.height / h), x = b.left + b.width / 2 - w * s / 2, y = b.top + b.height / 2 - h * s / 2;
    const cutX = Math.max(0, (w - b.width / s) / 2), cutY = Math.max(0, (h - b.height / s) / 2), image = Object.assign(el('img'), { src: img.currentSrc || img.src }), grow = el('div', 'grow', image);
    const how = { duration: 520, easing: 'cubic-bezier(.3, .7, .1, 1)', fill: 'both' };
    let done = false;
    const next = async () => {
      if (done) return;
      done = true;
      const here = current === f && location.pathname === '/watch' && watched() === f.id && !tv.open;
      const taken = here && await goFrom({ ...n, image: image.src }, from);
      end.classList.add('gone'); // Under the picture, which would become darker while it fades.
      hide();
      setTimeout(() => grow.remove(), taken ? 120 : 0);
      if (here && !taken) go(n.id, from, n.list);
    };
    image.decode().catch(() => {}).then(() => {
      if (leaves !== 'next') return; // Left meanwhile.
      root.append(grow);
      end.classList.add('leaves');
      image.animate([{ scale: b.width / (w * s) }, { scale: 1 }], how);
      const a = grow.animate([{ transform: `translate(${x}px, ${y}px) scale(${s})`, clipPath: `inset(${cutY}px ${cutX}px round ${parseFloat(getComputedStyle(pic).borderTopLeftRadius) / s}px)` }, { transform: 'none', clipPath: 'inset(0px 0px round 0px)' }], how);
      a.onfinish = next;
      setTimeout(next, 1100); // Also when the page is too busy to say so.
    });
  }

  /** From the start. What lies over the film goes at once, and its picture becomes clear when it runs again. */
  function replay() {
    if (isLive() || window.__vibecast?.refuses()) return;
    leavesForFilm();
    const p = player();
    p.seekTo(0, true);
    p.playVideo();
  }
  function leavesForFilm() {
    if (leaves) return;
    stopSoon();
    leaves = 'replay';
    end.classList.add('leaves');
    const f = current, since = performance.now(), wait = setInterval(() => {
      const v = film(), runs = v && !v.paused && !v.ended && !v.seeking && v.readyState > 2;
      if (leaves === 'replay' && current === f && !runs && performance.now() - since < 4000) return;
      clearInterval(wait);
      if (leaves !== 'replay') return;
      if (!runs && film()?.ended) { leaves = ''; end.classList.remove('leaves'); return; } // It did not start.
      hide();
    }, 50);
  }

  function endKey(k, repeat) {
    if (leaves) return;
    const x = k === 'ArrowLeft' ? -1 : k === 'ArrowRight' ? 1 : 0, y = k === 'ArrowUp' ? -1 : k === 'ArrowDown' ? 1 : k === 'PageUp' ? -2 : k === 'PageDown' ? 2 : 0;
    if (k === 'Enter') {
      if (repeat || performance.now() - endSince < 600) return; // Meant for the film, which ended just then.
      if (zone === 'line') tops()[choice]?.run(); else if (nexts[choice]) pickCard(nexts[choice]);
      return;
    }
    stopSoon();
    if (zone === 'line') {
      choice = clamp(choice + x, 0, tops().length - 1);
      if (y > 0 && nexts.length) [zone, choice] = ['grid', Math.min(perRow - 1, nexts.length - 1)]; // Below the buttons, which are at the right.
    } else {
      const col = choice % perRow, row = Math.floor(choice / perRow), last = Math.floor((nexts.length - 1) / perRow);
      if (x) choice = row * perRow + clamp(col + x, 0, Math.min(perRow - 1, nexts.length - 1 - row * perRow));
      else if (y < 0 && !row) { if (!repeat && tops().length) [zone, choice] = ['line', 0]; }
      else if (y) choice = Math.min(nexts.length - 1, clamp(row + y, 0, last) * perRow + col);
    }
    paintEnd();
  }
  const endWheel = vibecastWheel();
  end.addEventListener('wheel', e => {
    e.preventDefault();
    if (leaves) return;
    stopSoon();
    const { by, across } = endWheel(e);
    if (!by || across) return;
    const was = endRow;
    endRow = clamp(endRow + by, 0, Math.max(0, Math.ceil(nexts.length / perRow) - 2));
    if (was !== endRow) { zone = 'grid'; choice = Math.min(nexts.length - 1, endRow * perRow + choice % perRow); paintEnd(false); }
  }, { passive: false });

  // ---- Buttons and mouse ----

  function key(k, repeat) {
    const across = k === 'ArrowLeft' ? -1 : k === 'ArrowRight' ? 1 : 0, along = k === 'ArrowUp' ? -1 : k === 'ArrowDown' ? 1 : 0, page = k === 'PageUp' ? -1 : k === 'PageDown' ? 1 : 0;
    if (mode === 'end') { endKey(k, repeat); return; }
    if (mode === 'panel') {
      if (along) move(along, 1, repeat);
      if (page) move(page, 4, repeat);
      if (across && !repeat && !over) {
        const all = Object.keys(names).filter(has), to = all[all.indexOf(tab) + across];
        if (to) openPanel(to); else if (across < 0) hide();
      }
      if (k === 'Enter' && !repeat) { const i = items[chosen]; if (i?.run) i.run(); else togglePlay(); }
      return;
    }
    if (page) { if (!repeat) chapter(-page); return; } // Channel up goes forward.
    if (mode === 'bar' && deep) {
      // The row of recommended videos: Left and Right move along it, OK plays one, Up goes back to the buttons.
      if (k === 'Enter') { const p = picks[pickNext]; if (!repeat && p) choose(p.n, p.e.firstChild); return; }
      if (along < 0) { deep = false; if (pick < 0) pick = 0; }
      pickNext = clamp(pickNext + across, 0, Math.max(0, picks.length - 1));
      morePicks();
      show('bar', deep ? 15000 : 8000);
      return;
    }
    if (mode === 'bar') {
      if (k === 'Enter') {
        if (repeat) return;
        const b = shown()[pick];
        if (b) b.run(); else if (jumpOffered()) jump(); else togglePlay();
        if (mode === 'bar') show('bar', 8000);
        return;
      }
      if (along < 0) { if (!repeat) { lineFrom = pick; show('line', 8000); } return; } // Up from the buttons goes to the timeline; Up again puts the bar away.
      if (along > 0) { if (!repeat) { deep = true; fillShelf(); } show('bar', 15000); return; }
      pick = clamp(pick + across, 0, shown().length - 1);
      show('bar', 8000);
      return;
    }
    if (across) seekBy(across, repeat);
    else if (k === 'Enter') { if (repeat) return; if (jumpOffered()) jump(); else togglePlay(); }
    else if (along > 0) { pick = mode === 'line' && lineFrom >= 0 ? lineFrom : 0; lineFrom = -1; show('bar', 8000); } // Back to the button Up left.
    else if (along < 0 && mode === 'line') { if (!repeat) hide(); }
    else show('line');
  }

  addEventListener('keydown', e => {
    if (e.ctrlKey || e.altKey || e.metaKey || !active()) return;
    if (/^(Arrow(Up|Down|Left|Right)|Page(Up|Down)|Enter)$/.test(e.key)) key(e.key, e.repeat);
    else if (e.key === ' ') { if (!e.repeat) togglePlay(); }
    else if (e.key.toLowerCase() === 'c') { if (!e.repeat) toggleSubtitles(); }
    else return;
    e.preventDefault();
    e.stopImmediatePropagation();
  }, true);

  addEventListener('vibecast', e => { if (e.detail === 'restart' && !e.defaultPrevented && active() && restart()) e.preventDefault(); });
  // Back leaves a list, then the panel or the bar, then the film.
  addEventListener('vibecast', e => {
    if (e.detail !== 'back' || e.defaultPrevented || !active() || (!mode && !jumpOffered())) return;
    if (over) { settings(over.back); over = null; e.preventDefault(); return; }
    // From a reply, Back first leads to the comment it answers.
    if (mode === 'panel' && items[chosen]?.e.classList.contains('reply') && items[chosen].leave) { items[chosen].leave(); e.preventDefault(); return; }
    if (mode === 'panel' && film()?.ended && endOf === current) { showEnd(); e.preventDefault(); return; } // Back to where the comments were opened.
    if (leaves === 'next') { e.preventDefault(); return; } // It is a moment away.
    const last = film()?.ended || (mode === 'line' && film()?.paused);
    hide();
    if (!last) e.preventDefault();
  });

  const placeOf = e => {
    const r = line.getBoundingClientRect(), s = player().getProgressState(), from = s.seekableStart || 0;
    return from + clamp((e.clientX - r.left) / r.width, 0, 1) * ((s.seekableEnd || s.duration) - from);
  };
  addEventListener('pointermove', e => {
    if (!e.isTrusted || (!e.movementX && !e.movementY) || mode === 'panel' || mode === 'end' || !active()) return;
    if (mode !== 'bar') pick = -1; // A mouse shows the buttons without choosing one.
    pointed = dragging || e.composedPath().includes(line);
    show('bar', pointed ? 10000 : 3000);
    if (dragging) { goal = placeOf(e); paintTime(); }
    if (pointed) paintSpot(placeOf(e)); else if (goal === null) spot.classList.remove('in');
  }, { capture: true, passive: true });
  // Pressed, the timeline follows the mouse wherever it goes. The film follows when it is let go.
  line.onpointerdown = e => {
    if (e.button || !active() || !player().getProgressState().allowSeeking || window.__vibecast?.refuses()) return;
    e.preventDefault();
    line.setPointerCapture(e.pointerId);
    clearTimeout(settle);
    dragging = pointed = true;
    goal = placeOf(e);
    show('bar', 10000);
    paintSpot(goal);
  };
  line.onpointerup = e => {
    if (!dragging) return;
    dragging = false;
    goal = null;
    if (placeOf(e) > player().getProgressState().current) skipped = performance.now();
    pointed = e.clientY >= line.getBoundingClientRect().top && e.clientY <= line.getBoundingClientRect().bottom;
    seekTo(placeOf(e));
  };
  line.onlostpointercapture = () => { if (dragging) { dragging = pointed = false; goal = null; spot.classList.remove('in'); paintTime(); } };
  body.addEventListener('wheel', e => {
    e.preventDefault();
    scroll += e.deltaY;
    mark();
    if (scroll > list.offsetHeight - body.clientHeight * 2) view.extend?.();
  }, { passive: false });

  // Media buttons and clicks reach the player by themselves. The bar follows what it does.
  const main = e => e.target === film() && e.target.currentTime > 0 && active();
  addEventListener('pause', e => { if (!main(e)) return; skipped = -Infinity; if (!e.target.ended && mode !== 'panel' && mode !== 'end' && mode !== 'bar' && goal === null) show('line'); else if (mode) paint(); }, true);
  addEventListener('play', e => { if (!main(e)) return; if (mode === 'end') leavesForFilm(); else if (mode === 'line') show('line', 1500); else if (mode) paint(); }, true);
  addEventListener('ended', e => { if (main(e)) ended(); }, true);
  addEventListener('resize', () => { if (mode === 'panel') placeFilm(); });

  Object.defineProperty(window, '__vibecastWatch', { value: Object.freeze({
    controls, choose: chooseOption, script,
    chosen: () => mode === 'end' ? zone === 'grid' && !leaves ? nexts[choice]?.n : null : mode === 'bar' && deep ? picks[pickNext]?.n : null,
    describe: () => JSON.stringify({ end: mode === 'end' ? { zone, choice, title: zone === 'grid' ? nexts[choice]?.n.title : tops()[choice]?.e.textContent, count: nexts.length, row: endRow, leaves, soon: soon?.count.textContent } : null, active: active(), mode, jump: !jumpButton.classList.contains('in') ? '' : jumpName.textContent + (jumpButton.classList.contains('on') ? ', chosen' : ''), deep, pickNext, picks: picks.length, recommended: picks[pickNext]?.n.title, button: shown()[pick]?.id, tab, over: !!over, chosen, items: items.length, scroll: Math.round(scroll), text: items[chosen]?.e.innerText.slice(0, 160), subtitles: subtitled(), liked: rated('like'), disliked: rated('dislike'), toast: toast.classList.contains('in') ? toast.textContent : '', track: trackName(captions('track')), tracks: tracks().length, goal, at: player()?.getProgressState?.().current, paused: film()?.paused, chapter: part.textContent, title: name.textContent, soon: !!soon }),
  }) });
  if (document.documentElement) paint();
  else new MutationObserver((_, o) => { if (document.documentElement) { o.disconnect(); paint(); } }).observe(document, { childList: true });
})();
