// The last step of signing in with a phone: docs/login/login.js leads here with what the service gave, and the server checks it.
(async () => {
  'use strict';
  const got = new URLSearchParams(location.hash.slice(1));
  history.replaceState(null, '', location.pathname);
  const show = (title, text) => {
    const h = document.createElement('h1'), p = document.createElement('p');
    h.textContent = title;
    p.textContent = text;
    document.querySelector('main').replaceChildren(h, p);
  };
  try {
    const r = await fetch('/phone/api/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ id: got.get('id'), proof: got.get('proof') }) });
    if (r.ok) show('You’re signed in', 'Continue on your screen. You can close this page.');
    else show('Couldn’t sign in', (await r.json().catch(() => ({}))).error || 'Scan the code on your screen again.');
  } catch { show('Couldn’t sign in', 'The server isn’t responding. Check your connection, then scan the code again.'); }
})();
