'use strict';
// The page that a phone gets with the code of a party. All that others wrote or named is only ever put in as text.
(() => {
  const icons = {
    play: 'M7 4.5L19 12 7 19.5Z', pause: 'M8 5V19M16 5V19', next: 'M5 5L14 12 5 19ZM18.5 5V19', plus: 'M12 5V19M5 12H19', check: 'M5 12.5L10 17.5 19.5 7', trash: 'M4 7H20M9 7V4H15V7M6.5 7L7.5 20H16.5L17.5 7',
    leave: 'M14 4H5V20H14M10 12H21M17 8L21 12 17 16', settings: 'M4 7H13M18 7H20M15.5 4.7A2.3 2.3 0 1 0 15.5 9.3A2.3 2.3 0 1 0 15.5 4.7M4 17H6M11 17H20M8.5 14.7A2.3 2.3 0 1 0 8.5 19.3A2.3 2.3 0 1 0 8.5 14.7',
    crown: 'M4 8L8.5 12 12 6 15.5 12 20 8 18.5 18H5.5Z', phone: 'M7 3H17V21H7ZM11 18H13', screen: 'M3 5H21V16H3ZM9 20H15', mail: 'M3 5.5H21V18.5H3ZM3.5 6.5L12 13 20.5 6.5', search: 'M10.5 4A6.5 6.5 0 1 0 10.5 17A6.5 6.5 0 1 0 10.5 4M15.5 15.5L20.5 20.5',
    close: 'M6 6L18 18M18 6L6 18', send: 'M4 12L20 4 15 20 11.5 13ZM11.5 13L20 4', up: 'M12 20V4.5M5.5 11L12 4.5 18.5 11', grip: 'M5 9H19M5 15H19', pad: 'M7.5 7H16.5A5.5 5.5 0 0 1 21.6 14.4L21 16.6A2.4 2.4 0 0 1 17 17.6L15 15H9L7 17.6A2.4 2.4 0 0 1 3 16.6L2.4 14.4A5.5 5.5 0 0 1 7.5 7',
    mute: 'M4 9.5V14.5H8L13 19V5L8 9.5ZM17 9.500L21 14.500M21 9.500L17 14.500',
    good: 'M3.5 11H7.5V20.5H3.5ZM7.5 11.5L11.5 3.5C13.3 3.5 14.3 5 14 6.6L13.3 10H18.8C20.2 10 21.1 11.2 20.8 12.5L19.4 18.7C19.1 19.8 18.2 20.5 17.1 20.5H7.5', bad: 'M3.5 13H7.5V3.5H3.5ZM7.5 12.5L11.5 20.5C13.3 20.5 14.3 19 14 17.4L13.3 14H18.8C20.2 14 21.1 12.8 20.8 11.5L19.4 5.3C19.1 4.2 18.2 3.5 17.1 3.5H7.5',
    poll: 'M5 20V12M12 20V4M19 20V8.5', stop: 'M6 6H18V18H6Z', dots: 'M5 12H5.01M12 12H12.01M19 12H19.01',
    back: 'M4 5V10H9M4.5 10A8 8 0 1 1 4.1 14', forth: 'M20 5V10H15M19.5 10A8 8 0 1 0 19.9 14', person: 'M12 4A4 4 0 1 0 12 12A4 4 0 1 0 12 4M4 21C4 17 8 15 12 15S20 17 20 21',
  };
  const tones = ['E5A00D', 'F2643D', 'E0405E', 'E255A1', '9B5DE5', '5B6CF0', '2F9BE8', '17A9A5', '2FA866', '86A82B', '8A6A52', '66707F'];
  const faces = ['fox', 'cat', 'dog', 'bear', 'panda', 'rabbit', 'koala', 'raccoon', 'penguin', 'owl', 'frog', 'axolotl', 'octopus', 'dragon', 'unicorn', 'ghost', 'robot', 'alien', 'popcorn', 'pad', 'rocket', 'star', 'moon', 'crown'];
  const apps = { youtube: 'YouTube', plex: 'Plex', netflix: 'Netflix', crunchyroll: 'Crunchyroll', twitch: 'Twitch', disney: 'Disney+', hulu: 'Hulu', max: 'HBO Max', prime: 'Prime Video', appletv: 'Apple TV', instagram: 'Instagram', retro: 'Retro games' };
  const kept = 'vibecast-phone';
  const app = document.getElementById('app');

  function icon(name, solid) {
    const s = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    s.setAttribute('viewBox', '0 0 24 24');
    s.setAttribute('class', solid ? 'i solid' : 'i');
    s.setAttribute('aria-hidden', 'true');
    s.appendChild(document.createElementNS('http://www.w3.org/2000/svg', 'path')).setAttribute('d', icons[name]);
    return s;
  }
  /** el('button.wide', { onclick }, 'Text', other) */
  function el(what, set, ...inside) {
    const [tag, ...classes] = what.split('.');
    const e = document.createElement(tag);
    if (tag === 'button') e.type = 'button';
    e.className = classes.join(' ');
    for (const [k, v] of Object.entries(set || {})) if (k.startsWith('on')) e[k] = v; else if (v !== null && v !== undefined && v !== false) e.setAttribute(k, v);
    e.append(...inside.flat().filter(x => x !== null && x !== undefined && x !== false));
    return e;
  }
  function face(p, more) {
    const known = faces.includes(p.avatar) ? p.avatar : 'fox';
    const f = el('span.face', {}, el('img', { src: `/phone/file/avatars/${known}.webp`, alt: '' }), more ? el('i', {}, icon(more)) : null);
    f.style.setProperty('--tone', '#' + tones[Math.abs(p.colour || 0) % tones.length]);
    return f;
  }
  const time = s => { s = Math.max(0, Math.floor(s)); const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60; return (h ? h + ':' + String(m).padStart(2, '0') : m) + ':' + String(s % 60).padStart(2, '0'); };

  // ---- Talking to the server ----

  let token = null, now = null, said = [], tab = 'party', unread = 0, shift = 0;
  try { token = localStorage.getItem(kept); } catch { }
  function keep(t) { token = t; try { if (t) localStorage.setItem(kept, t); else localStorage.removeItem(kept); } catch { } }

  async function ask(what, body) {
    const wait = new AbortController(), late = setTimeout(() => wait.abort(), 15000);
    try {
      const r = await fetch('/phone/api/' + what, { method: 'POST', signal: wait.signal, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: 'Bearer ' + token } : {}) }, body: JSON.stringify(body || {}) });
      const answer = await r.json().catch(() => ({}));
      if (r.ok) return answer;
      if (r.status === 401 && now) { over(answer.error); return null; }
      note(answer.error || 'Something went wrong.');
      return { wrong: answer.error || 'Something went wrong.' };
    } catch { note("The server isn't responding."); return { wrong: "The server isn't responding." }; }
    finally { clearTimeout(late); }
  }
  const act = (what, more) => ask('do', { do: what, ...more });

  let line = null, heard = 0, tries = 0, again = 0;
  async function listen() {
    clearTimeout(again);
    line?.abort();
    const mine = line = new AbortController();
    heard = Date.now();
    try {
      const r = await fetch('/phone/api/live', { signal: mine.signal, headers: { Authorization: 'Bearer ' + token }, cache: 'no-store' });
      if (r.status === 401) { over((await r.json().catch(() => ({}))).error); return; }
      if (!r.ok) throw new Error();
      const read = r.body.getReader(), words = new TextDecoder();
      let rest = '';
      while (true) {
        const { done, value } = await read.read();
        if (done) break;
        heard = Date.now();
        rest += words.decode(value, { stream: true });
        const lines = rest.split('\n');
        rest = lines.pop();
        for (const l of lines) if (l && line === mine) take(JSON.parse(l));
      }
    } catch (e) { if (!(e instanceof TypeError && /fetch|network|load/i.test(e.message)) && e.name !== "AbortError") console.error(e); }
    if (line !== mine || !token) return;
    // It comes back by itself, and says so only when that takes long.
    if (++tries === 3) note('Reconnecting...');
    again = setTimeout(listen, Math.min(10000, 400 * 2 ** Math.min(tries, 5)));
  }
  // A phone that was asleep has lost its connection without noticing.
  const wake = () => { if (token && now && !document.hidden && Date.now() - heard > 4000) listen(); };
  document.addEventListener('visibilitychange', wake);
  addEventListener('online', wake);
  setInterval(() => { if (token && now && !document.hidden && Date.now() - heard > 30000) listen(); }, 5000);

  function take(m) {
    if (m.kind === 'bye') { over(m.why); return; }
    if (m.kind === 'messages') { said = m.messages; if (tab === 'chat') draw(); return; }
    if (m.kind === 'message') {
      if (said.some(s => s.id === m.message.id)) return;
      said.push(m.message);
      if (tab === 'chat') { chat(); return; }
      if (m.message.from !== now?.me) { unread++; bottom(); jump(m.message.from); note(`${name(m.message.from)}: ${m.message.text}`); }
      return;
    }
    if (m.kind === 'react') { if (!(m.from === now?.me && Date.now() - flew < 1500)) fly(m.what, head(m.from), false, m.to ? head(m.to) : null); jump(m.to || m.from); return; }
    if (m.kind === 'poke') {
      if (!(m.from === now?.me && Date.now() - flew < 1500)) fly(m.id, head(m.from), false, head(m.to));
      jump(m.to);
      if (m.to === now?.me) note(`${name(m.from)} ${m.did} you`);
      return;
    }
    if (m.kind !== 'state') return;
    tries = 0;
    shift = m.clock - Date.now();
    const was = now;
    now = m;
    if (!was) { shell(); return; }
    for (const p of now.polls) {
      const old = was.polls.find(o => o.id === p.id);
      if (!old && !p.ended && p.by !== 'You' && tab !== 'party') note(`${p.by} asks: ${p.question}`);
      if (old && old.right == null && p.right != null && p.votes.length) note(p.mine === p.right ? `You called it: ${p.options[p.right]}` : `The answer is ${p.options[p.right]}`);
    }
    if (!was.may.put && now.may.put && !now.may.sort) note("You can change what's playing now.");
    if (hushed(was) !== hushed(now)) note(hushed(now) ? `${name(now.host)} muted you` : `${name(now.host)} unmuted you`);
    if (dragging) return; // What is under the finger stays there.
    draw();
  }

  // ---- The page ----

  const who = id => now?.people.find(p => p.id === id);
  const hushed = s => !!s.muted?.includes(s.me);
  const name = id => id === now?.me ? 'You' : who(id)?.name || 'Someone';
  let top, main, bar, nav;

  function shell() {
    top = el('header.top');
    main = el('main');
    bar = el('div.bar');
    nav = el('nav', { role: 'tablist' });
    app.replaceChildren(top, main, bar, nav);
    go('party');
  }
  function go(to) {
    tab = to;
    if (to === 'chat') unread = 0;
    sort();
    bar.replaceChildren();
    tools();
    draw();
    if (to !== 'chat') main.scrollTop = 0;
  }
  function draw() {
    people();
    bottom();
    if (tab === 'party') party(); else if (tab === 'add') results(); else chat();
    if (tab === 'party' || tab === 'chat') emojis();
  }

  function people() {
    const along = top.querySelector('.people')?.scrollLeft || 0;
    const list = el('div.people', {}, now.people.map(p => {
      const mine = p.id === now.me;
      const w = el(mine ? 'div.who' : 'button.who', { 'data-id': p.id, 'aria-pressed': mine ? null : String(p.id === to), 'aria-label': mine ? null : `Send emojis only to ${p.name}`, onclick: mine ? null : () => aim(p.id === to ? null : p.id) }, face(p, p.id === now.host ? 'crown' : now.muted?.includes(p.id) ? 'mute' : p.phone ? 'phone' : null), el('b', {}, p.id === now.me ? 'You' : p.name));
      w.classList.toggle('me', p.id === now.me);
      w.classList.toggle('off', !p.online);
      w.classList.toggle('to', p.id === to);
      return w;
    }));
    top.replaceChildren(list, el('button.round', { 'aria-label': 'Party settings', onclick: more }, icon('settings')));
    list.scrollLeft = along;
  }
  function bottom() {
    nav.replaceChildren(...[['party', 'Party', 'screen'], ['add', 'YouTube', 'search'], ['chat', 'Messages', 'mail']].map(([id, text, i]) =>
      el('button', { role: 'tab', 'aria-selected': String(tab === id), onclick: () => go(id) }, icon(i), text, badge(id))));
  }

  function badge(id) {
    const n = id === 'chat' ? unread : id === 'party' && tab !== 'party' ? now.polls.filter(p => !p.ended && p.mine == null).length : 0;
    return n ? el('em', {}, n > 9 ? '9+' : String(n)) : null;
  }

  /** The picture of something, or the name of its app. */
  function shot(item, length) {
    const s = el('div.shot', {}, item.app === 'retro' ? icon('pad') : el('span', {}, apps[item.app] || ''));
    if (item.picture) {
      const p = el('img', { src: item.picture, alt: '', loading: 'lazy', referrerpolicy: 'no-referrer' });
      p.onerror = () => { if (p.src.includes('hq720')) p.src = p.src.replace('hq720', 'mqdefault'); else p.remove(); };
      s.append(p);
    }
    if (length) s.append(el('em', {}, time(length)));
    return s;
  }
  const place = () => { const n = now.now; return n.paused ? n.at : n.at + Math.max(0, Date.now() + shift - n.since); };

  function party() {
    const n = now.now, may = now.may, all = [];
    if (!n) all.push(el('section.now', {}, el('div.none', {}, el('h1', {}, 'Nothing is playing'), el('p.sub', {}, may.add ? 'Add a YouTube video for everyone.' : `${name(now.host)} picks what plays.`))));
    else {
      const game = n.item.app === 'retro';
      const keys = el('div.keys');
      const seek = by => () => act('sync', { id: n.item.id, at: Math.round(Math.max(0, place() + by)), on: now.now?.paused });
      if (may.pause) keys.append(
        el('button', { 'aria-label': 'Back 10 seconds', onclick: seek(-10000) }, icon('back'), '10'),
        el('button.main', { 'aria-label': n.paused ? 'Resume' : 'Pause', onclick: () => act('sync', { id: n.item.id, at: Math.round(place()), on: !n.paused }) }, icon(n.paused ? 'play' : 'pause', n.paused)),
        el('button', { 'aria-label': 'Forward 10 seconds', onclick: seek(10000) }, icon('forth'), '10'));
      if (may.put && now.queue.some(q => q.app !== 'retro')) keys.append(el('button', { 'aria-label': 'Next', onclick: () => act('next', { id: n.item.id }) }, icon('next')));
      all.push(el('section.now', {}, shot(n.item),
        el('div.words', {}, el('div.state', {}, el('span', {}, n.paused ? 'Paused' : 'Now playing'), game ? null : el('span#at', {}, time(place() / 1000))), el('h1', {}, n.item.title), el('p.sub', {}, apps[n.item.app] || '')),
        keys.childElementCount ? keys : el('p.only', {}, game ? `Hosted by ${n.item.by}` : `Only ${name(now.host)} can pause and skip.`)));
    }
    // Those that are open, and what became of the last two.
    all.push(...now.polls.filter(p => !p.ended).reverse().map(poll), ...now.polls.filter(p => p.ended).slice(-2).reverse().map(poll));
    if (!hushed(now)) all.push(el('button.wide.soft', { onclick: askPoll }, icon('poll'), 'Ask a poll'));
    all.push(el('h2', {}, 'Up next ', now.queue.length ? el('span', {}, String(now.queue.length)) : null));
    if (!now.queue.length) all.push(el('p.empty', {}, may.add ? 'The queue is empty.' : `Only ${name(now.host)} can add to the queue.`));
    const rows = el('div.rows');
    now.queue.forEach((q, i) => {
      const mine = may.sort || q.mine;
      const words = [el('b', {}, q.title), el('small', {}, q.by === 'You' ? 'Added by you' : `Added by ${q.by}`)];
      const thumb = (up, all) => el('button', { 'aria-label': `Thumbs ${up ? 'up' : 'down'} for ${q.title}${all.length ? `, from ${all.join(', ')}` : ''}`, 'aria-pressed': String(q.thumb === up), title: all.join(', '), onclick: () => act('vote', { id: q.id, at: q.thumb === up ? 0 : up ? 1 : -1 }) }, icon(up ? 'good' : 'bad'), all.length ? String(all.length) : null);
      const row = el('div.row', { 'data-id': q.id }, shot(q), el('div.words', {}, mine || may.put ? el('button.words', { onclick: () => queued(q.id) }, words) : words, el('div.thumbs', {}, thumb(true, q.up), thumb(false, q.down))));
      if (may.sort && now.queue.length > 1) { const g = el('button.round.grip', { 'aria-label': `Move ${q.title}` }, icon('grip')); g.onpointerdown = e => drag(e, row, i); row.append(g); }
      else if (mine) row.append(el('button.round', { 'aria-label': `Remove ${q.title}`, onclick: () => act('drop', { id: q.id }) }, icon('trash')));
      rows.append(row);
    });
    all.push(rows);
    if (may.add) all.push(el('button.wide.soft', { onclick: () => { go('add'); bar.querySelector('input')?.focus(); } }, icon('plus'), 'Add a YouTube video'));
    const at = main.scrollTop;
    main.replaceChildren(...all);
    main.scrollTop = at;
  }
  setInterval(() => { const t = document.getElementById('at'); if (t && now?.now) t.textContent = time(place() / 1000); }, 500);

  function queued(id) {
    const at = now.queue.findIndex(q => q.id === id), q = now.queue[at], may = now.may;
    if (!q) return;
    sheet(q.title, [
      may.put && q.app !== 'retro' && ['play', 'Play now', 'For everyone in the party', () => act('play', { id })],
      may.sort && at > 0 && ['up', 'Play next', null, () => act('first', { id })],
      (may.sort || q.mine) && ['trash', 'Remove from queue', null, () => act('drop', { id }), true],
    ]);
  }

  // ---- Polls ----

  function poll(p) {
    const most = Math.max(1, ...p.options.map((_, i) => p.votes.filter(v => v.option === i).length));
    const right = p.votes.filter(v => v.option === p.right).map(v => v.name);
    return el('section.poll', {},
      el('div.ask', {}, el('div', {}, el('small', {}, p.right != null ? 'The answer is in' : p.ended ? 'Poll ended' : p.by === 'You' ? 'Your poll' : `${p.by} asks`), el('h1', {}, p.question)),
        p.may ? el('button.round', { 'aria-label': `Options for ${p.question}`, onclick: () => about(p.id) }, icon('dots')) : null),
      p.options.map((o, i) => {
        const by = p.votes.filter(v => v.option === i).map(v => v.name), mine = p.mine === i, best = p.right != null ? p.right === i : p.ended && by.length === most;
        const bar = el('i.share');
        bar.style.width = `${p.votes.length ? by.length / p.votes.length * 100 : 0}%`;
        const b = el('button.option', { 'aria-pressed': String(mine), onclick: () => act('pollvote', { id: p.id, at: mine ? -1 : i }) }, bar, el('span', {}, o, by.length ? el('small', {}, by.join(', ')) : null), mine || p.right === i ? icon('check') : null, el('b', {}, by.length ? String(by.length) : ''));
        b.classList.toggle('best', best);
        if (p.ended) b.disabled = true;
        return b;
      }),
      p.right != null ? el('p.sub', {}, right.length ? `${right.join(', ')} called it!` : 'Nobody called it.') : null);
  }
  function about(id) {
    const p = now.polls.find(q => q.id === id);
    if (!p) return;
    sheet(p.question, [
      ...p.options.map((o, i) => ['check', p.right === i ? `${o} was right` : `${o} is right`, p.right === i ? 'Tap to remove the mark' : p.ended ? null : 'Ends the poll', () => act('pollright', { id, at: p.right === i ? -1 : i })]),
      !p.ended && ['stop', 'End poll', 'You can still mark the right answer later', () => act('pollend', { id })],
      ['trash', 'Remove poll', null, () => act('polldrop', { id }), true],
    ]);
  }
  function askPoll() {
    const field = (hint, label, most) => el('input', { type: 'text', placeholder: hint, 'aria-label': label, maxlength: most, autocomplete: 'off', enterkeyhint: 'next' });
    const question = field('Who gets voted off?', 'Question', 120), answers = el('div.answers');
    const add = () => { const n = answers.childElementCount + 1; if (n <= 8) answers.append(field(n === 1 ? 'Yes' : n === 2 ? 'No' : `Answer ${n}`, `Answer ${n}`, 40)); more.hidden = n >= 8; return answers.lastChild; };
    const more = el('button.wide.soft', { onclick: () => add().focus() }, icon('plus'), 'Add an answer');
    add(); add();
    const send = el('button.wide', {}, 'Ask everyone');
    send.type = 'submit';
    const form = el('form', { onsubmit: async e => {
      e.preventDefault();
      if (!question.value.trim()) { question.focus(); return; }
      const all = [...answers.children].map(a => a.value.trim()).filter(Boolean);
      if (all.length === 1) { note('Write another answer too.'); return; }
      send.disabled = true;
      const r = await act('poll', { text: question.value.trim(), options: all.length ? all : ['Yes', 'No'] });
      send.disabled = false;
      if (r && !r.wrong) { close(); main.scrollTop = 0; }
    } }, question, answers, more, send);
    const { box, close } = sheet('Ask a poll', []);
    box.classList.add('form');
    box.append(form);
    question.focus();
  }

  // ---- Moving something in the queue ----

  let dragging = false;
  function drag(e, row, from) {
    e.preventDefault();
    const rows = [...row.parentNode.children], high = row.offsetHeight, start = e.clientY, scrolled = main.scrollTop, grip = e.currentTarget;
    let to = from;
    grip.setPointerCapture(e.pointerId);
    dragging = true;
    row.classList.add('drag');
    row.parentNode.classList.add('moving');
    const move = m => {
      const box = main.getBoundingClientRect();
      if (m.clientY < box.top + 50) main.scrollTop -= 9; else if (m.clientY > box.bottom - 50) main.scrollTop += 9;
      const by = m.clientY - start + main.scrollTop - scrolled;
      row.style.transform = `translateY(${by}px)`;
      to = Math.max(0, Math.min(rows.length - 1, from + Math.round(by / high)));
      rows.forEach((r, i) => { if (r !== row) r.style.transform = i > from && i <= to ? `translateY(${-high}px)` : i < from && i >= to ? `translateY(${high}px)` : ''; });
    };
    const done = async m => {
      grip.onpointermove = grip.onpointerup = grip.onpointercancel = null;
      if (m.type === 'pointerup' && to !== from) {
        const id = row.dataset.id;
        const at = now.queue.findIndex(q => q.id === id);
        if (at >= 0) { now.queue.splice(to, 0, now.queue.splice(at, 1)[0]); act('move', { id, at: to }); }
      }
      dragging = false;
      draw();
    };
    grip.onpointermove = move;
    grip.onpointerup = grip.onpointercancel = done;
  }

  // ---- Finding a video ----

  let found = null, sought = '', seeking = false;
  function tools() {
    if (tab === 'add') {
      const box = el('input', { type: 'search', placeholder: 'Search or paste a link', 'aria-label': 'Search YouTube', enterkeyhint: 'search', autocomplete: 'off', maxlength: 300 });
      box.value = sought;
      bar.append(el('form', { onsubmit: e => { e.preventDefault(); box.blur(); seek(box.value); } }, box, el('button.round', { type: 'submit', 'aria-label': 'Search' }, icon('search'))));
      bar.querySelector('button').type = 'submit';
      box.onpaste = () => setTimeout(() => { if (/youtu\.?be/i.test(box.value)) { box.blur(); seek(box.value); } });
    }
    if (tab === 'chat') {
      const box = el('input', { type: 'text', placeholder: 'Message', 'aria-label': 'Message to the party', enterkeyhint: 'send', autocomplete: 'off', maxlength: 500 });
      const form = el('form', { onsubmit: async e => { e.preventDefault(); const text = box.value.trim(); if (!text) return; box.value = ''; const r = await ask('say', { text }); if (r?.wrong && !box.value) box.value = text; } }, box, el('button.round', { 'aria-label': 'Send' }, icon('send')));
      form.lastChild.type = 'submit';
      form.lastChild.onpointerdown = e => e.preventDefault(); // The keyboard stays up for the next one.
      bar.append(form);
    }
  }
  async function seek(words) {
    words = words.trim();
    if (!words) return;
    [sought, seeking] = [words, true];
    results();
    const r = await ask('find', { text: words });
    if (sought !== words) return;
    seeking = false;
    if (r?.videos) found = r.videos;
    if (tab === 'add') { results(); main.scrollTop = 0; }
  }
  function results() {
    const may = now.may;
    if (seeking) { main.replaceChildren(el('div.spin', { role: 'status', 'aria-label': 'Searching' })); return; }
    if (!may.add && !may.put) { main.replaceChildren(el('p.empty', {}, `Only ${name(now.host)} can add to the queue.`)); return; }
    if (!found) { main.replaceChildren(el('div.none', {}, el('h1', {}, 'Find a video'), el('p.sub', {}, 'Search YouTube, or paste a link you copied.'))); return; }
    if (!found.length) { main.replaceChildren(el('p.empty', {}, 'No videos found.')); return; }
    const at = main.scrollTop;
    main.replaceChildren(...found.map(v => {
      const item = { app: 'youtube', picture: v.picture }, in_ = now.queue.some(q => q.app === 'youtube' && q.key === v.key);
      const add = el('button.round.add', { 'aria-label': in_ ? 'In the queue' : `Add ${v.title} to the queue`, onclick: () => { if (!in_) { add.disabled = true; put('add', v).then(ok => { if (!ok) add.disabled = false; }); } } }, icon(in_ ? 'check' : 'plus'));
      add.classList.toggle('done', in_);
      return el('div.row', {}, shot(item, v.length), el('button.words', { onclick: () => chosen(v, in_) }, el('b', {}, v.title), el('small', {}, v.detail)), may.add ? add : null);
    }));
    main.scrollTop = at;
  }
  async function put(how, v) {
    const r = await act(how, { item: { id: '', app: 'youtube', key: v.key, title: v.title, by: '' } });
    if (r && !r.wrong) note(how === 'add' ? 'Added to the queue' : 'Playing for everyone');
    return r && !r.wrong;
  }
  function chosen(v, in_) {
    sheet(v.title, [
      now.may.put && ['play', 'Play now', 'For everyone in the party', () => put('play', v)],
      now.may.add && !in_ && ['plus', 'Add to queue', 'Plays after everything that is in the queue already', () => put('add', v)],
      in_ && ['check', 'Already in the queue', null, () => go('party')],
    ]);
  }

  // ---- Reactions and messages ----

  // Whom the emojis are for. Null for everybody.
  let to = null;
  function aim(id) { to = id; navigator.vibrate?.(8); people(); if (tab === 'add') go('party'); else emojis(); }

  let shown = '', flew = 0, sent = [], last = [];
  try { sent = JSON.parse(localStorage.getItem(kept + '-sent')) || []; } catch { }
  if (!Array.isArray(sent)) sent = [];
  // What was sent last has a line of its own. It keeps its order until the page is looked at anew, so nothing moves under a finger.
  const sort = () => { last = [...sent]; };
  sort();
  document.addEventListener('visibilitychange', () => { if (!document.hidden) { sort(); if (now && bar.querySelector('.emojis')) emojis(); } });
  function emojis() {
    if (to && !who(to)) { to = null; people(); }
    const all = [...to ? now.touches : [], ...now.emojis.filter(e => !to || e.art !== '1f52b')], some = last.map(t => all.find(e => e.text === t)).filter(Boolean).slice(0, 8);
    const is = [to && name(to), ...some, '|', ...all].map(e => e?.text || e).join();
    if (shown === is && bar.querySelector('.emojis')) return;
    shown = is;
    for (const old of bar.querySelectorAll('.emojis, .for')) old.remove();
    bar.prepend(...to ? [el('button.for', { 'aria-label': `Only for ${name(to)}. Send to everyone instead.`, onclick: () => aim(null) }, 'Only for ', el('b', {}, name(to)), icon('close'))] : [], ...some.length ? [strip(some, 'Recent reactions', '.last')] : [], strip(all, 'Reactions', ''));
  }
  function strip(all, name, kind) {
    return el('div.emojis' + kind, { 'aria-label': name }, all.map(e => el('button', { 'aria-label': e.name, onclick: b => {
      flew = Date.now();
      const r = b.currentTarget.getBoundingClientRect();
      fly(e.text, { x: r.x + r.width / 2, y: r.y }, true, to ? head(to) : null);
      navigator.vibrate?.(12);
      ask('react', to ? { text: e.text, to } : { text: e.text });
      sent = [e.text, ...sent.filter(o => o !== e.text)].slice(0, 12);
      try { localStorage.setItem(kept + '-sent', JSON.stringify(sent)); } catch { }
    } }, picture(e.art))));
  }
  const head = id => { const h = top?.querySelector(`[data-id="${CSS.escape(id)}"] .face`)?.getBoundingClientRect(); return h ? { x: h.x + h.width / 2, y: h.bottom } : { x: innerWidth / 2, y: 90 }; };
  function jump(id) { const h = top?.querySelector(`[data-id="${CSS.escape(id)}"] .face`); if (h) { h.classList.remove('jump'); void h.offsetWidth; h.classList.add('jump'); } }
  const picture = art => el('img', { src: `/phone/file/emoji/${art}.webp`, alt: '', loading: 'lazy', draggable: 'false' });
  /** From a place on the page, to somebody or just away. */
  function fly(what, from, up, there) {
    if (document.querySelectorAll('.fly').length > 14) return;
    const known = [...now?.emojis || [], ...now?.touches || []].find(e => e.text === what);
    if (!known) return;
    const f = el(there ? 'div.fly.over' : 'div.fly', { 'aria-hidden': 'true' }, picture(known.art));
    f.style.left = `${Math.max(4, Math.min(innerWidth - 50, from.x - 21))}px`;
    f.style.top = `${from.y - 20}px`;
    f.style.setProperty('--one', up ? '-60px' : '20px');
    f.style.setProperty('--far', up ? '-46vh' : '110px');
    if (there) { f.style.setProperty('--far', `${there.y - from.y - 24}px`); f.style.setProperty('--side', `${there.x - from.x}px`); }
    else f.style.setProperty('--side', `${Math.round(Math.random() * 60 - 30)}px`);
    f.onanimationend = () => f.remove();
    document.body.append(f);
  }
  function chat() {
    if (!said.length) { main.replaceChildren(el('p.empty', {}, 'No messages yet. What you write appears on everyone\'s screen.')); return; }
    let last = null;
    main.replaceChildren(...said.slice(-100).map(m => {
      const mine = m.from === now.me, first = m.from !== last;
      last = m.from;
      const s = el('div.said', {}, mine ? null : face(who(m.from) || { avatar: 'ghost', colour: 11 }), el('p', {}, !mine && first ? el('small', {}, name(m.from)) : null, m.text));
      s.classList.toggle('mine', mine);
      return s;
    }));
    main.scrollTop = main.scrollHeight;
  }

  // ---- Over it ----

  function sheet(title, lines) {
    const veil = el('div.veil'), box = el('div.sheet', { role: 'dialog', 'aria-modal': 'true', 'aria-label': title }, el('h1', {}, title));
    const close = () => { veil.remove(); box.remove(); removeEventListener('keydown', key); };
    const key = e => { if (e.key === 'Escape') close(); };
    addEventListener('keydown', key);
    veil.onclick = close;
    for (const l of lines.filter(Boolean)) {
      const [i, text, small, what, bad, on] = l;
      const b = el('button.line', { onclick: () => { if (on === undefined) close(); else { const to = b.getAttribute('aria-checked') !== 'true'; b.setAttribute('aria-checked', String(to)); what(to); return; } what(); } }, icon(i), el('span', {}, text, small ? el('small', {}, small) : null));
      if (bad) b.classList.add('bad');
      if (on !== undefined) { b.setAttribute('role', 'switch'); b.setAttribute('aria-checked', String(on)); b.append(el('i.switch')); }
      box.append(b);
    }
    document.body.append(veil, box);
    box.querySelector('button')?.focus({ preventScroll: true });
    return { box, close };
  }
  function more() {
    const r = now.rules, rule = what => on => act(what, { on });
    sheet(now.guest ? `You're here as ${who(now.me)?.name || 'a guest'}` : `This phone is ${who(now.me)?.name || 'yours'}`, [
      now.may.rules && ['pause', 'Everyone can pause', 'Includes resuming and skipping', rule('open'), false, r.open],
      now.may.rules && ['plus', 'Everyone can add to queue', null, rule('adds'), false, r.adds],
      now.may.rules && ['next', 'Everyone can switch videos', null, rule('switches'), false, r.switches],
      ['leave', 'Disconnect this phone', null, async () => { await ask('leave'); over('This phone is disconnected.'); }, true],
    ]);
  }
  let noted = 0;
  function note(text) {
    document.querySelector('.note')?.remove();
    const n = el('div.note', { role: 'status' }, text);
    n.onclick = () => n.remove();
    document.body.append(n);
    clearTimeout(noted);
    noted = setTimeout(() => n.remove(), 3200);
  }

  // ---- Coming in, and the end ----

  function door(...inside) { document.querySelectorAll('.veil, .sheet').forEach(e => e.remove()); app.replaceChildren(el('div.door', {}, inside)); }
  function over(why) {
    keep(null);
    line?.abort();
    [line, now, said, unread, found, sought] = [null, null, [], 0, null, ''];
    door(face({ avatar: 'moon', colour: 5 }), el('h1', {}, why || 'This phone is no longer connected.'), el('p', {}, 'To join again, open Party on the screen, choose Phones and scan the code.'));
    app.querySelector('.face').classList.add('big');
  }
  async function enter(code, as) {
    const r = await ask('join', { code, ...as });
    if (!r?.token) return r?.wrong;
    keep(r.token);
    door(el('div.spin'));
    now = null;
    listen();
  }
  async function start() {
    const code = decodeURIComponent(location.hash.slice(1));
    if (code) history.replaceState(null, '', location.pathname); // It stays in no history and in no picture of the screen.
    door(el('div.spin'));
    if (!code) { if (token) listen(); else over('Scan the code to join.'); return; }
    const to = await ask('look', { code });
    if (to?.wrong) { over(to.wrong); return; }
    if (to.already) { listen(); return; }
    if (!to.guest) {
      door(el('h1', {}, `Use this phone as ${to.name}?`), el('p', {}, 'It can do what you can do in the party. Only connect your own phone.'), el('button.wide', { onclick: async e => { e.currentTarget.disabled = true; const w = await enter(code); if (w) over(w); } }, 'Connect'));
      return;
    }
    let old = {};
    try { old = JSON.parse(localStorage.getItem(kept + '-me')) || {}; } catch { }
    const me = { avatar: faces.includes(old.avatar) ? old.avatar : faces[Math.floor(Math.random() * faces.length)], colour: old.colour ?? Math.floor(Math.random() * tones.length) };
    const box = el('input', { type: 'text', placeholder: 'Your name', 'aria-label': 'Your name', maxlength: 20, autocomplete: 'nickname', enterkeyhint: 'go' });
    box.value = old.name || '';
    const pick = el('div.pick', { role: 'radiogroup', 'aria-label': 'Your character' });
    const paint = () => pick.replaceChildren(...faces.map(f => {
      const b = el('button.face', { role: 'radio', 'aria-label': f, 'aria-checked': String(f === me.avatar), onclick: () => { me.avatar = f; paint(); } }, el('img', { src: `/phone/file/avatars/${f}.webp`, alt: '' }));
      if (f === me.avatar) b.style.setProperty('--tone', '#' + tones[me.colour]);
      return b;
    }));
    paint();
    const join = el('button.wide', {}, 'Join');
    join.type = 'submit';
    const form = el('form', { onsubmit: async e => {
      e.preventDefault();
      if (!box.value.trim()) { box.focus(); return; }
      join.disabled = true;
      const as = { name: box.value.trim(), ...me };
      try { localStorage.setItem(kept + '-me', JSON.stringify(as)); } catch { }
      await enter(code, as);
      join.disabled = false;
    } }, box, pick, join);
    form.style.cssText = 'flex-direction:column;align-items:stretch;gap:18px';
    door(el('h1', {}, `Join ${to.host ? to.host + "'s" : 'the'} party`), form);
  }
  addEventListener('hashchange', () => { if (location.hash.length > 1) location.reload(); });

  // The page is as high as what the keyboard leaves of it.
  const view = window.visualViewport;
  const fit = () => {
    if (!view) return;
    document.documentElement.style.setProperty('--high-app', `${view.height}px`);
    document.body.classList.toggle('typing', document.activeElement?.tagName === 'INPUT' && innerHeight > 300 && view.height < screen.height * 0.72);
    scrollTo(0, 0);
    if (tab === 'chat' && main) main.scrollTop = main.scrollHeight;
  };
  view?.addEventListener('resize', fit);
  addEventListener('focusin', () => setTimeout(fit, 50));
  addEventListener('focusout', () => setTimeout(fit, 50));
  fit();
  start();
})();
