// Google, Discord and Apple send the browser here after somebody signed in for a VibeCast server. This page keeps nothing and sends nothing anywhere
// but to where the person started: VibeCast on this PC, or from a phone the server whose code they scanned. See src/VibeCast.Core/Logins.cs.
(() => {
  'use strict';
  const byPhone = document.body.hasAttribute('data-phone');
  const main = document.querySelector('main');
  const got = new URLSearchParams([location.search.slice(1), location.hash.slice(1)].filter(Boolean).join('&'));
  history.replaceState(null, '', location.pathname); // What it holds is good for a few minutes, and nobody needs it in the history.

  const show = (title, text, ...more) => {
    const h = document.createElement('h1'), p = document.createElement('p');
    h.textContent = title;
    p.textContent = text;
    main.replaceChildren(h, p, ...more);
  };
  const button = (text, act, go) => {
    const b = document.createElement('button');
    b.textContent = text;
    b.className = go ? 'go' : '';
    b.onclick = act;
    return b;
  };

  const state = got.get('state') || '', proof = got.get('id_token') || got.get('code') || '', wrong = got.get('error');
  if (!state) return show('Nothing to do here', 'This page opens by itself when you sign in to a VibeCast server.');
  const invalid = () => show('This sign-in isn’t valid', 'Go back to VibeCast and start again.');

  if (!byPhone) {
    const [, port, signs] = /^(\d{4,5})\.([\w-]{20,64})$/.exec(state) || [];
    if (!(port >= 1024 && port <= 65535)) return invalid();
    // Only ever this very PC.
    location.replace(`http://127.0.0.1:${port}/?state=${encodeURIComponent(signs)}&${proof && !wrong ? 'proof=' + encodeURIComponent(proof) : 'error=1'}`);
    return;
  }

  const [, id, number, server] = /^([0-9a-f]{32})\.(\d{2})\.((?:[a-z0-9.-]{1,253}|\[[0-9a-f:]{2,45}\]):\d{1,5})$/i.exec(state) || [];
  if (!server) return invalid();
  if (wrong || !proof) return show('You aren’t signed in', 'Scan the code on your screen again to try once more.');
  // Only what was made for a phone may leave this device. See Logins.Bound.
  if (got.get('id_token')) {
    try {
      const said = JSON.parse(atob(proof.split('.')[1].replace(/-/g, '+').replace(/_/g, '/')));
      if (typeof said.nonce !== 'string' || !said.nonce.startsWith('p.')) return invalid();
    } catch { return invalid(); }
  }
  const big = document.createElement('div');
  big.className = 'number';
  big.textContent = number;
  show('Does your screen show this number?', `This connects your account to the VibeCast server at ${server}. Only continue if you just scanned the code on your own screen. If someone sent you a link, choose Cancel.`, big,
    button('Yes, continue', () => location.replace(`https://${server}/phone/login#id=${id}&proof=${encodeURIComponent(proof)}`), true),
    button('Cancel', () => show('Canceled', 'Nothing was connected. You can close this page.')));
})();
