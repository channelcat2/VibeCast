// The last step of signing in with a phone: docs/login/login.js leads here with what the service gave, and the server checks it.
(async () => {
  'use strict';
  const got = new URLSearchParams(location.hash.slice(1));
  history.replaceState(null, '', location.pathname);
  const show = (title, text, number) => {
    const h = document.createElement('h1'), p = document.createElement('p');
    h.textContent = title;
    p.textContent = text;
    const all = [h, p];
    if (number) {
      const big = document.createElement('div');
      big.className = 'number';
      big.textContent = number;
      all.push(big);
    }
    document.querySelector('main').replaceChildren(...all);
  };
  try {
    const r = await fetch('/phone/api/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ id: got.get('id'), proof: got.get('proof') }) });
    const said = await r.json().catch(() => ({}));
    if (r.ok) show('Choose this number on your screen', 'That finishes signing in. Don’t tell it to anybody else.', said.number);
    else show('Couldn’t sign in', said.error || 'Scan the code on your screen again.');
  } catch { show('Couldn’t sign in', 'The server isn’t responding. Check your connection, then scan the code again.'); }
})();
