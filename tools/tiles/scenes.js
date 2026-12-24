// The pictures of the apps on the home page. Each is drawn for this project, in the colours of the app, and shows what there is to see there.
// The mark and the name lie over the left half, so what matters is at the right. "front" lies over "back" and moves more.

SCENES.plex = () => { // A shelf of your own: posters in the light of a projector.
  const poster = (x, y, turn, w, art) => `<g transform="translate(${x} ${y}) rotate(${turn})"><rect x="${-w / 2 - 3}" y="${-w * .75 + 5}" width="${w + 6}" height="${w * 1.5 + 3}" rx="7" fill="#1a0b00" opacity=".55" filter="${blur(5)}"/>
    <svg x="${-w / 2}" y="${-w * .75}" width="${w}" height="${w * 1.5}" viewBox="0 0 80 120"><defs><clipPath id="c${x}"><rect width="80" height="120" rx="6"/></clipPath></defs><g clip-path="url(#c${x})">${art}</g><rect x=".6" y=".6" width="78.800" height="118.800" rx="5.500" fill="none" stroke="#fff" stroke-opacity=".28" stroke-width="1.200"/></svg></g>`;
  const night = `<rect width="80" height="120" fill="${lin(["#1b2350", "#b2557a", "#ffb36b"])}"/><circle cx="52" cy="58" r="15" fill="#ffe9b8"/><path d="M0 120V84L22 62 40 82 56 70 80 92V120Z" fill="#3a1f4a"/><path d="M0 120V100L30 88 80 106V120Z" fill="#1d1030"/>`;
  const space = `<rect width="80" height="120" fill="${lin(["#071c2c", "#0f5562"])}"/><circle cx="26" cy="36" r="18" fill="${lin(["#8de3d0", "#1c7f8a"], 0, 0, 1, 1)}"/><path d="M46 120C44 92 50 74 58 60 66 74 72 92 70 120Z" fill="#e8f4ee"/><path d="M52 74C54 68 56 64 58 60 60 64 62 68 64 74Z" fill="#ff7a4d"/><circle cx="58" cy="86" r="4.500" fill="#0f5562"/>`;
  const road = `<rect width="80" height="120" fill="${lin(["#ffd36b", "#f07b2c", "#8d2516"])}"/><circle cx="40" cy="52" r="20" fill="#fff3c9"/><path d="M0 70H80V120H0Z" fill="#4c130f"/><path d="M37 70H43L64 120H16Z" fill="#1f0807"/><path d="M39.600 74H40.400L41 82H39ZM38.600 88H41.400L42 100H38Z" fill="#ffd36b"/>`;
  return {
    back: all(lin(["#f2ab17", "#b86a06", "#4b2600"], 1, 0, .1, 1)) + `<g filter="${blur(5)}"><path d="M352 -30L-60 10 -60 120Z" fill="#fff0c0" opacity=".20"/><path d="M352 -30L-60 190 40 300Z" fill="#fff0c0" opacity=".16"/><path d="M352 -30L110 300 230 300Z" fill="#fff0c0" opacity=".18"/></g>` + glow(330, -10, 170, "#fff2c4", .75),
    front: poster(188, 120, -13, 70, space) + poster(284, 122, 13, 70, road) + poster(236, 110, 0, 82, night),
  };
};

SCENES.youtube = () => { // Videos, music and live, floating.
  const card = (x, y, w, turn, fill, inside, played) => `<g transform="translate(${x} ${y}) rotate(${turn}) scale(${w / 100})"><rect x="-50" y="-24" width="100" height="60" rx="8" fill="#2b0009" opacity=".55" filter="${blur(6)}"/><rect x="-50" y="-30" width="100" height="60" rx="8" fill="${fill}"/>${inside}
    <rect x="-42" y="21" width="84" height="3" rx="1.500" fill="#fff" opacity=".35"/><rect x="-42" y="21" width="${84 * played}" height="3" rx="1.500" fill="#fff"/><circle cx="${-42 + 84 * played}" cy="22.500" r="3.400" fill="#fff"/><rect x="-49.500" y="-29.500" width="99" height="59" rx="7.500" fill="none" stroke="#fff" stroke-opacity=".3"/></g>`;
  const rings = [40, 70, 104, 142, 184].map((r, i) => `<circle cx="246" cy="104" r="${r}" fill="none" stroke="#fff" stroke-width="1.400" opacity="${.3 - i * .05}"/>`).join("");
  return {
    back: all(lin(["#ff4257", "#c80b2b", "#4d0010"], 1, 0, .1, 1)) + glow(250, 90, 170, "#ff9a7a", .7) + rings,
    front: card(288, 46, 74, 9, lin(["#ffb15c", "#ec3f6b"], 0, 0, 1, 1), `<path d="M-9 8.500V-12L10 -16V4.500" fill="none" stroke="#fff" stroke-width="3.600" stroke-linejoin="round"/><circle cx="-13" cy="8.500" r="5" fill="#fff"/><circle cx="6" cy="4.500" r="5" fill="#fff"/>`, .7)
      + card(276, 172, 82, -7, lin(["#7a3bd1", "#e0407f"], 0, 0, 1, 1), `<circle cx="0" cy="-6" r="4.500" fill="#fff"/><path d="M-10 -16A14 14 0 0 0 -10 4M10 -16A14 14 0 0 1 10 4M-17 -22A23 23 0 0 0 -17 10M17 -22A23 23 0 0 1 17 10" fill="none" stroke="#fff" stroke-width="3" stroke-linecap="round"/>`, 1)
      + card(222, 108, 108, -3, lin(["#ff7a5c", "#e3173f", "#8d0a3d"], 0, 0, 1, 1), `<path d="M-9 -17.500V9.500L15 -4Z" fill="#fff" stroke="#fff" stroke-width="3" stroke-linejoin="round"/>`, .42),
  };
};

SCENES.netflix = () => { // The curtain, just before it opens.
  const d = dice(5), folds = [];
  for (let x = L - 6; x < R;) { const w = d(27, 17); folds.push(`<rect x="${x}" y="${T}" width="${w + .5}" height="${B}" fill="${lin([[0, "#26000a"], [.32, "#a30a18"], [.5, "#e02330"], [.68, "#96081a"], [1, "#1d0007"]], 0, 0, 1, 0)}"/>`); x += w; }
  const seat = (x, y, w, c) => `<path d="M${x - w / 2} 240V${y + 12}Q${x - w / 2} ${y} ${x - w / 2 + 12} ${y}H${x + w / 2 - 12}Q${x + w / 2} ${y} ${x + w / 2} ${y + 12}V240Z" fill="${c}"/><path d="M${x - w / 2 + 3} ${y + 12}Q${x - w / 2 + 3} ${y + 2} ${x - w / 2 + 12} ${y + 2}H${x + w / 2 - 12}Q${x + w / 2 - 3} ${y + 2} ${x + w / 2 - 3} ${y + 12}" fill="none" stroke="#ff5a5a" stroke-opacity=".5" stroke-width="1.300"/>`;
  const head = (x, y) => `<circle cx="${x}" cy="${y}" r="9.500" fill="#120005"/><path d="M${x - 9} ${y - 3}A9.500 9.500 0 0 1 ${x + 9} ${y - 3}" fill="none" stroke="#ff7a6a" stroke-opacity=".6" stroke-width="1.300"/>`;
  let row = ""; for (let i = 0; i < 9; i++) row += seat(4 + i * 41, 184, 36, "#1c0208");
  return {
    back: folds.join("") + `<rect x="${L}" y="${T}" width="${R - L}" height="${B - T}" fill="${lin([[0, "#0c0003", .8], [.3, "#0c0003", .05], [.7, "#0c0003", .1], [1, "#0c0003", .85]])}"/>`
      + `<ellipse cx="240" cy="92" rx="130" ry="96" fill="${rad([[0, "#ff8a4a", .6], [.45, "#ff4a2a", .32], [1, "#ff2a1a", 0]])}"/>`,
    front: `<rect x="${L}" y="166" width="${R - L}" height="80" fill="${lin([[0, "#0c0003", 0], [.5, "#0c0003", .9], [1, "#0c0003", 1]])}"/>` + head(209, 180) + head(250, 177) + row,
  };
};

SCENES.crunchyroll = () => { // A big evening sun behind a mountain and a gate.
  const d = dice(21);
  const petal = (x, y, s, a, o) => `<path transform="translate(${x} ${y}) rotate(${a}) scale(${s})" d="M0 -5C4 -4 5 1 0 6 -5 1 -4 -4 0 -5Z" fill="#ffd3dc" opacity="${o}"/>`;
  let petals = ""; for (let i = 0; i < 26; i++) petals += petal(d(R, 130), d(190, 0), d(1.250, .5), d(360), d(.95, .5));
  const cloud = (x, y, w, o) => `<path d="M${x} ${y}h${w}a5 5 0 0 0 0 -10h${-w * .3}a5 5 0 0 0 0 -8h${-w * .35}a5 5 0 0 0 0 8h${-w * .2}a5 5 0 0 0 0 10Z" fill="#fff1da" opacity="${o}"/>`;
  return {
    back: all(lin(["#d8315f", "#ff7a1f", "#ffc163"])) + glow(240, 96, 170, "#fff0b0", .8) + `<circle cx="240" cy="92" r="58" fill="${lin(["#fffbe2", "#ffd76e"])}"/>`
      + cloud(276, 62, 56, .75) + cloud(150, 92, 50, .55) + cloud(262, 118, 70, .5)
      + `<path d="M60 240L146 160 190 122Q199 116 208 122L252 160 350 226V240Z" fill="${lin(["#b03a5c", "#7c1f4c"])}"/><path d="M190 122Q199 116 208 122L227 139 217 137 209 146 200 138 190 147 182 137 171 139Z" fill="#fff4ec"/>`
      + `<path d="${hills([196, 186, 198, 182, 194, 180, 192])}" fill="#7a1a3e"/>`,
    front: `<path d="${hills([216, 210, 214, 204, 198, 200, 196])}" fill="#3a0a26"/><g fill="#c3202c"><path d="M250 206V138h9V206ZM299 206V138h9V206Z"/><path d="M246 151h66v7H246ZM275 138h8v14h-8Z"/></g><path d="M234 124Q279 133 324 124L321 136Q279 142 237 136Z" fill="#3a0a26"/><path d="M239 136Q279 142 319 136V140Q279 146 239 140Z" fill="#e8413f"/>` + petals,
  };
};

SCENES.twitch = () => { // The chat of a live stream, rising in front of the lights of a stage.
  const bubble = (x, y, w, h, fill, inside, tail = 1) => `<g transform="translate(${x} ${y})"><rect x="${-w / 2 + 2}" y="${-h / 2 + 6}" width="${w}" height="${h}" rx="12" fill="#12003a" opacity=".5" filter="${blur(5)}"/><path d="M${-w / 2 + 11} ${-h / 2}H${w / 2 - 11}Q${w / 2} ${-h / 2} ${w / 2} ${-h / 2 + 11}V${h / 2 - 11}Q${w / 2} ${h / 2} ${w / 2 - 11} ${h / 2}H${tail > 0 ? -w / 2 + 28 : w / 2 - 14}L${tail > 0 ? -w / 2 + 14 : w / 2 - 28} ${h / 2 + 12}V${h / 2}H${-w / 2 + 11}Q${-w / 2} ${h / 2} ${-w / 2} ${h / 2 - 11}V${-h / 2 + 11}Q${-w / 2} ${-h / 2} ${-w / 2 + 11} ${-h / 2}Z" fill="${fill}"/>${inside}</g>`;
  const line = (x, y, w, c, o = 1) => `<rect x="${x}" y="${y}" width="${w}" height="6" rx="3" fill="${c}" opacity="${o}"/>`;
  const heart = (x, y, s, c) => `<path transform="translate(${x} ${y}) scale(${s})" d="M0 7C-9 1 -8 -7 -3.500 -7 -1.500 -7 0 -5.500 0 -4 0 -5.500 1.500 -7 3.500 -7 8 -7 9 1 0 7Z" fill="${c}"/>`;
  const beam = (x, a, c) => `<path d="M${x - 5} -20L${x - 46 + a} 240H${x + 46 + a}L${x + 5} -20Z" fill="${lin([[0, c, .6], [1, c, 0]])}"/>`;
  return {
    back: all(lin(["#a35bff", "#6a27d9", "#210a52"], 1, 0, .1, 1)) + `<g filter="${blur(4)}">${beam(140, 70, "#e6c8ff")}${beam(210, 20, "#8fd0ff")}${beam(280, -30, "#ffb0f0")}${beam(340, -70, "#e6c8ff")}</g>` + glow(260, 210, 130, "#ff8df0", .4),
    front: bubble(216, 60, 88, 44, "#fff", line(-32, -10, 30, "#ff5fa8") + line(4, -10, 26, "#b9a5e6") + line(-32, 5, 50, "#b9a5e6"))
      + bubble(284, 112, 72, 42, lin(["#ff7ac0", "#d23bd0"], 0, 0, 1, 1), heart(-16, 0, 1.350, "#fff") + heart(12, 0, 1.350, "#fff"), -1)
      + bubble(226, 164, 100, 48, lin(["#4e8dff", "#5a3bf0"], 0, 0, 1, 1), line(-38, -12, 24, "#aef4ff") + line(-8, -12, 44, "#fff", .85) + line(-38, 4, 60, "#fff", .85))
      + heart(300, 58, 1.200, "#ff9fd6") + heart(314, 34, .8, "#ffc4e8") + heart(302, 186, .9, "#c9b2ff") + star(166, 108, 7, "#fff", .9) + star(316, 160, 6, "#fff", .8),
  };
};

SCENES.disney = () => { // A wish on a shooting star, over lanterns that rise from the hills.
  const lantern = (x, y, s) => glow(x, y, 26 * s, "#ffc46b", .55) + `<g transform="translate(${x} ${y}) scale(${s})"><path d="M-7 -9H7L9 5Q0 9 -9 5Z" fill="${lin(["#ffdf9a", "#ff9a3d"])}"/><path d="M-9 5Q0 9 9 5L8 8Q0 11.500 -8 8Z" fill="#c85a1e"/></g>`;
  return {
    back: all(lin(["#050f3d", "#123a9c", "#2f7fd8", "#7fd0f0"])) + stars(11, 90, L, R, T, 130) + glow(262, 58, 110, "#8fc2ff", .5)
      + `<path d="M120 150Q176 40 290 52" fill="none" stroke="${lin([[0, "#fff", 0], [.6, "#bfe4ff", .6], [1, "#fff", 1]], 0, 0, 1, 0)}" stroke-width="3.500" stroke-linecap="round"/><path d="M120 150Q176 40 290 52" fill="none" stroke="${lin([[0, "#fff", 0], [1, "#9fd4ff", .55]], 0, 0, 1, 0)}" stroke-width="11" stroke-linecap="round" filter="${blur(4)}"/>`
      + glow(290, 52, 46, "#fff", .85) + star(290, 52, 19) + star(236, 34, 5, "#fff", .9) + star(326, 96, 5, "#fff", .8) + star(206, 96, 4, "#fff", .7)
      + `<path d="${hills([176, 160, 172, 150, 166, 148, 160])}" fill="#2c63b8"/><path d="${hills([190, 184, 176, 184, 168, 178, 172])}" fill="#1c4496"/>`,
    front: `<path d="${hills([212, 204, 208, 196, 202, 190, 200])}" fill="#081a55"/>` + lantern(244, 122, 1.250) + lantern(300, 146, .95) + lantern(198, 156, .85) + lantern(326, 116, .6) + lantern(268, 172, .65) + lantern(222, 184, .45),
  };
};

SCENES.hulu = () => { // Northern lights over a lake.
  const pines = (seed, y, h0, h1, c, x0 = L, x1 = R) => { const d = dice(seed); let s = ""; for (let x = x0; x < x1; x += d(11, 5)) { const h = d(h1, h0), w = h * .36; s += `<path d="M${x} ${y - h}L${x + w * .55} ${y - h * .55}H${x + w * .3}L${x + w} ${y}H${x - w}L${x - w * .3} ${y - h * .55}H${x - w * .55}Z" fill="${c}"/>`; } return s; };
  const ribbon = (p, h, c, o) => { let s = ""; for (let i = 0; i < 70; i++) { const t = i / 69, x = L + (R - L) * t, y = p(t); s += `<rect x="${x}" y="${y - h(t)}" width="6.400" height="${h(t)}" fill="${lin([[0, c, 0], [.55, c, o * .45], [.93, c, o], [1, c, 0]])}"/>`; } return `<g filter="${blur(2.6)}">${s}</g>`; };
  const lights = ribbon(t => 132 - 34 * Math.sin(t * 5 + .4), t => 90 + 30 * Math.sin(t * 9), "#5dffa9", .95) + ribbon(t => 96 + 26 * Math.sin(t * 6 + 2), t => 74 + 20 * Math.cos(t * 12), "#35e0d0", .7) + ribbon(t => 74 - 18 * Math.sin(t * 7), t => 70, "#b48cff", .35);
  return {
    back: all(lin(["#02160f", "#04402b", "#0b7a4b", "#0a3d2c"])) + stars(3, 80, L, R, T, 110) + lights + `<path d="M${L} 160L40 138 84 152 132 128 176 148 222 118 262 142 304 122 ${R} 146V170H${L}Z" fill="#05382a"/>`
      + `<rect x="${L}" y="166" width="${R - L}" height="70" fill="${lin(["#2fcf8b", "#0a5a40", "#02251a"])}"/>` + Array.from({ length: 15 }, (_, i) => `<rect x="${150 + (i * 53) % 150}" y="${170 + i * 3.200}" width="${30 + (i * 37) % 60}" height="1.300" rx=".6" fill="#c6ffe2" opacity="${.5 - i * .025}"/>`).join(""),
    front: pines(8, 170, 14, 30, "#03251a", 250, R) + pines(4, 169, 10, 22, "#03251a", L, 120) + `<path d="${hills([204, 208, 214, 218, 214, 206, 196])}" fill="#011710"/>` + pines(15, 214, 26, 46, "#011710", 276, R) + pines(16, 212, 22, 40, "#011710", L, 60),
  };
};

SCENES.max = () => { // A city at night that keeps its lights on.
  const city = (seed, base, h0, h1, w0, w1, wall, lamp, lit, gap = 0) => { const d = dice(seed); let s = "";
    for (let x = L; x < R;) { const w = Math.round(d(w1, w0)), h = d(h1, h0) * (x > 130 ? 1.15 : .8), y = base - h, k = d(); s += `<rect x="${x}" y="${y}" width="${w}" height="${h + 60}" fill="${wall}"/>`;
      if (k > .72) s += `<path d="M${x + w / 2 - 1} ${y}V${y - 18}h2V${y}Z" fill="${wall}"/><circle cx="${x + w / 2}" cy="${y - 18}" r="1.500" fill="#ff6a8a"/>`; else if (k > .5) s += `<path d="M${x} ${y}L${x + w / 2} ${y - 12}L${x + w} ${y}Z" fill="${wall}"/>`; else if (k > .3) s += `<rect x="${x + 4}" y="${y - 6}" width="${w - 8}" height="7" fill="${wall}"/>`;
      if (lit) for (let r = y + 6; r < B; r += 7) for (let c = x + 4; c < x + w - 5; c += 6) if (d() < lit) s += `<rect x="${c}" y="${r}" width="3" height="3.800" rx=".5" fill="${d() < .2 ? "#ff9ad8" : lamp}" opacity="${d(1, .45)}"/>`;
      x += w + gap; } return s; };
  return {
    back: all(lin(["#13063f", "#4a1fb8", "#a24be0", "#ff8fc0"])) + stars(9, 70, L, R, T, 90) + glow(248, 80, 150, "#d9b0ff", .6) + `<circle cx="248" cy="76" r="44" fill="${lin(["#fff8ff", "#e2b8ff"])}"/><circle cx="234" cy="66" r="8" fill="#cfa2f5" opacity=".45"/><circle cx="262" cy="90" r="11" fill="#cfa2f5" opacity=".4"/><circle cx="264" cy="60" r="4.500" fill="#cfa2f5" opacity=".4"/>`
      + city(4, 226, 56, 112, 18, 32, "#7436c9", "", 0) + city(12, 230, 40, 100, 20, 36, "#3f1a92", "#ffd98a", .16),
    front: city(31, 236, 32, 84, 28, 46, "#140638", "#ffd27a", .42, 3),
  };
};

SCENES.prime = () => { // Out at sea, with the sun low.
  const wave = (y, a, n, c, o = 1) => { let p = `M${L} ${B + 20}V${y}`; const s = (R - L) / n; for (let i = 0; i < n; i++) p += `q${s / 4} ${-a} ${s / 2} 0t${s / 2} 0`; return `<path d="${p}V${B + 20}Z" fill="${c}" opacity="${o}"/>`; };
  const cloud = (x, y, s, o) => `<g transform="translate(${x} ${y}) scale(${s})" fill="#fff" opacity="${o}"><path d="M-40 10Q-42 -2 -28 -3 -24 -17 -8 -14 2 -26 16 -14 30 -16 31 -3 44 -2 42 10Z"/></g>`;
  return {
    back: all(lin(["#063a8a", "#1a84ec", "#7fd0ff", "#e8f7ff"], 0, 0, 0, .75)) + glow(210, 134, 150, "#fff6d8", .95) + `<circle cx="210" cy="132" r="25" fill="#fffbe8"/>` + cloud(302, 58, .9, .8) + cloud(154, 40, .6, .45) + cloud(250, 26, .45, .4)
      + `<rect x="${L}" y="142" width="${R - L}" height="100" fill="${lin(["#3aa6f4", "#0a56b4", "#02224f"])}"/>` + Array.from({ length: 18 }, (_, i) => `<rect x="${210 - 7 - i * 1.700 + (i * 29) % 13 - 6}" y="${144 + i * 3.400}" width="${14 + i * 3.400}" height="1.700" rx=".8" fill="#fff8dc" opacity="${.95 - i * .04}"/>`).join(""),
    front: wave(172, 6, 5, "#0d63c4", .75) + `<g transform="translate(274 176) rotate(-5)"><path d="M-34 0H36Q30 17 16 18H-18Q-30 14 -34 0Z" fill="#08254f"/><path d="M-34 0H36L35 4H-32Z" fill="#ff9d4d"/><rect x="-1.500" y="-88" width="3" height="90" rx="1.500" fill="#08254f"/><path d="M4 -86Q42 -46 36 -8H4Z" fill="${lin(["#fff", "#cfe6fb"], 0, 0, 1, 0)}"/><path d="M-5 -76Q-32 -38 -30 -8H-5Z" fill="${lin(["#ffb968", "#ff7d3c"], 0, 0, 1, 1)}"/></g>` + wave(190, 7, 4, "#06408c") + wave(208, 6, 5, "#032a63"),
  };
};

SCENES.appletv = () => { // Dawn on another world.
  return {
    back: all(lin(["#050608", "#12141b", "#23262f"], .2, 0, 1, 1)) + stars(17, 130, L, R, T, B) + glow(292, 32, 150, "#8fa9d8", .4)
      + `<g transform="rotate(-24 280 40)"><ellipse cx="280" cy="40" rx="190" ry="26" fill="${rad([[0, "#aab8d8", .5], [.5, "#6d7ba6", .22], [1, "#6d7ba6", 0]])}"/></g>`,
    front: `<circle cx="222" cy="262" r="174" fill="${rad([[.9, "#dfeaff", .55], [.945, "#9fc0ff", .22], [1, "#9fc0ff", 0]], .5, .5, .5)}" transform="translate(222 262) scale(1.060) translate(-222 -262)"/>`
      + `<circle cx="222" cy="262" r="166" fill="${lin(["#5b606d", "#20232b", "#07080b"], .75, 0, .4, .5)}"/><circle cx="222" cy="262" r="165" fill="none" stroke="${lin([[0, "#fff", 0], [.35, "#e9f1ff", .7], [.68, "#fff", 1], [.9, "#e9f1ff", .5], [1, "#fff", 0]], 0, 0, 1, 0)}" stroke-width="2.600"/>`
      + glow(270, 103, 62, "#fff", .95) + `<circle cx="270" cy="103" r="8" fill="#fff"/><rect x="190" y="102" width="160" height="2" rx="1" fill="${lin([[0, "#fff", 0], [.5, "#fff", .9], [1, "#fff", 0]], 0, 0, 1, 0)}"/>`
      + `<circle cx="318" cy="46" r="12" fill="${lin(["#dfe4ee", "#4b505c"], .1, 1, .9, 0)}"/>`,
  };
};

// Two plugins without an app of their own. Their pictures are only on the page that suggests plugins at the first start, beside copies of
// retro, steam and xbox, which are drawn in the repositories of those plugins.

SCENES.instagram = () => { // Reels, one above the other, on their way up.
  const reel = (x, y, w, turn, art, o = 1) => `<g transform="translate(${x} ${y}) rotate(${turn})" opacity="${o}"><rect x="${-w / 2 + 2}" y="${-w * .86 + 7}" width="${w}" height="${w * 1.76}" rx="${w * .13}" fill="#2a0030" opacity=".55" filter="${blur(6)}"/><svg x="${-w / 2}" y="${-w * .88}" width="${w}" height="${w * 1.76}" viewBox="0 0 90 158"><defs><clipPath id="r${x}"><rect width="90" height="158" rx="12"/></clipPath></defs><g clip-path="url(#r${x})">${art}</g><rect x=".75" y=".75" width="88.500" height="156.500" rx="11.300" fill="none" stroke="#fff" stroke-opacity=".4" stroke-width="1.500"/></svg></g>`;
  const heart = (x, y, s, c, o = 1) => `<path transform="translate(${x} ${y}) scale(${s})" d="M0 7C-9 1 -8 -7 -3.500 -7 -1.500 -7 0 -5.500 0 -4 0 -5.500 1.500 -7 3.500 -7 8 -7 9 1 0 7Z" fill="${c}" opacity="${o}"/>`;
  const side = `${heart(78, 96, .85, "#fff")}<circle cx="78" cy="114" r="4.500" fill="none" stroke="#fff" stroke-width="2"/><path d="M74 128L82 125 79 133Z" fill="#fff"/><circle cx="14" cy="137" r="5" fill="#fff" opacity=".9"/><rect x="23" y="134.500" width="34" height="5" rx="2.500" fill="#fff" opacity=".8"/>`;
  const wave = `<rect width="90" height="158" fill="${lin(["#ffd9a0", "#ff8f8a", "#4b7bd8"])}"/><circle cx="45" cy="50" r="17" fill="#fff4d2"/><path d="M0 92C20 78 32 104 52 90S80 84 90 92V158H0Z" fill="#2f6fd0"/><path d="M0 112C18 100 34 122 54 110S82 104 90 112V158H0Z" fill="#17428f"/><path d="M34 98L56 92 60 96 38 103Z" fill="#fff"/><path d="M47 94L45 78 51 78 52 92Z" fill="#17203f"/><circle cx="48" cy="74" r="4" fill="#17203f"/><path d="M46 81L34 86M50 81L62 84" stroke="#17203f" stroke-width="2.600" stroke-linecap="round"/>`;
  const dance = `<rect width="90" height="158" fill="${lin(["#5b2bd6", "#d42a9a"])}"/><circle cx="45" cy="70" r="40" fill="#ff9be0" opacity=".3"/><path d="M45 60V92M45 92L32 122M45 92L62 116L56 132M45 68L24 52M45 68L66 48" stroke="#fff" stroke-width="7" stroke-linecap="round" stroke-linejoin="round" fill="none"/><circle cx="45" cy="46" r="9" fill="#fff"/>`;
  const cake = `<rect width="90" height="158" fill="${lin(["#ffe3a6", "#ff9a4d"])}"/><path d="M20 84H70V118Q45 126 20 118Z" fill="#fff6ea"/><path d="M20 84Q45 74 70 84Q70 96 64 92 60 102 54 93 48 104 42 94 36 102 31 92 24 98 20 84Z" fill="#e0457b"/><rect x="43" y="58" width="4.500" height="21" rx="2" fill="#7a4fe0"/><path d="M45 44Q51 53 45 57 39 53 45 44Z" fill="#fff3b0"/>`;
  return {
    back: all(lin(["#7a2be0", "#e1306c", "#f9a03f"], 1, 0, .1, 1)) + glow(250, 110, 170, "#ffd0a0", .55) + `<g opacity=".16" fill="none" stroke="#fff" stroke-width="1.500"><rect x="150" y="-46" width="180" height="310" rx="40"/><rect x="122" y="-80" width="236" height="380" rx="56"/></g>`,
    front: reel(180, 132, 62, -9, dance) + reel(300, 134, 62, 9, cake) + reel(240, 108, 92, 0, wave + side) + heart(196, 36, 1.300, "#fff", .95) + heart(306, 46, 1.700, "#fff") + heart(322, 22, .9, "#ffd0e2"),
  };
};

SCENES.filters = () => { // An evening in the mountains, on an old television.
  const bars = ["#ffd166", "#ff9f5a", "#ff6b81", "#c74bc9", "#6a4be0", "#3aa0f0"].map((c, i) => `<path d="M${L} ${40 + i * 15}C90 ${40 + i * 15} 120 ${150 + i * 15} 360 ${128 + i * 15}" fill="none" stroke="${c}" stroke-width="15" opacity=".5"/>`).join("");
  let lines = ""; for (let y = 58; y < 146; y += 3.2) lines += `<rect x="170" y="${y}" width="112" height="1.300" fill="#1a0526" opacity=".34"/>`;
  return {
    back: all(lin(["#7a2a8c", "#c23a78", "#3a0f3f"], 1, 0, .1, 1)) + `<g filter="${blur(1.200)}">${bars}</g>` + glow(236, 100, 150, "#ffb070", .65),
    front: `<path d="M222 40L196 2M234 40L268 -2" stroke="#f3e3d3" stroke-width="2.600" stroke-linecap="round"/><circle cx="196" cy="2" r="3.500" fill="#f3e3d3"/><circle cx="268" cy="-2" r="3.500" fill="#f3e3d3"/>
      <rect x="152" y="48" width="184" height="128" rx="18" fill="#14020f" opacity=".6" filter="${blur(8)}"/><path d="M178 160L168 188M304 160L314 188" stroke="#3b1a22" stroke-width="8" stroke-linecap="round"/>
      <rect x="150" y="38" width="184" height="128" rx="18" fill="${lin(["#a7603c", "#6d3427", "#43201f"])}"/><rect x="151" y="39" width="182" height="126" rx="17" fill="none" stroke="#ffd9a8" stroke-opacity=".45" stroke-width="1.300"/>
      <rect x="160" y="48" width="132" height="108" rx="24" fill="#1c0d14"/>
      <defs><clipPath id="tube"><path d="M176 57Q226 51 276 57Q286 58 287 70Q290 102 287 134Q286 146 276 147Q226 153 176 147Q166 146 165 134Q162 102 165 70Q166 58 176 57Z"/></clipPath></defs>
      <g clip-path="url(#tube)"><rect x="160" y="48" width="132" height="108" fill="${lin(["#3a2a8c", "#e0508a", "#ffb35c", "#ffe6a0"])}"/><circle cx="244" cy="98" r="17" fill="#fff4cf"/><path d="M150 160V118L182 86 206 112 226 96 262 126 300 104V160Z" fill="#5a1f6a"/><path d="M182 86L190 95 184 93 179 98 174 94Z" fill="#ffe3d0"/><path d="M150 160V134Q190 118 228 134T300 128V160Z" fill="#2b0d42"/>${lines.replaceAll('x="170"', 'x="160"').replaceAll('width="112"', 'width="132"')}
      <path d="M160 48H226Q188 84 176 156H160Z" fill="#fff" opacity=".13"/></g>
      <circle cx="313" cy="68" r="10" fill="${lin(["#f6dfc0", "#a57a58"])}"/><rect x="312" y="59" width="2" height="9" rx="1" fill="#43201f"/><circle cx="313" cy="95" r="7.500" fill="${lin(["#f6dfc0", "#a57a58"])}"/>` + [116, 123, 130, 137, 144].map(y => `<rect x="303" y="${y}" width="20" height="2.600" rx="1.300" fill="#2a1214"/>`).join(""),
  };
};

SCENES.reelhound = () => { // A reel of film on its way down to the shelf.
  const reel = (x, y, r) => { let holes = ""; for (let i = 0; i < 5; i++) { const a = (i * 72 - 72) * Math.PI / 180; holes += `<circle cx="${x + Math.cos(a) * r * .56}" cy="${y + Math.sin(a) * r * .56}" r="${r * .22}" fill="#063842"/><circle cx="${x + Math.cos(a) * r * .56}" cy="${y + Math.sin(a) * r * .56}" r="${r * .22}" fill="none" stroke="#fff" stroke-opacity=".4"/>`; }
    return `<circle cx="${x + 3}" cy="${y + 8}" r="${r}" fill="#001c22" opacity=".6" filter="${blur(7)}"/><circle cx="${x}" cy="${y}" r="${r}" fill="${lin(["#f4fffb", "#a9ded8", "#5fa9ab"], .2, 0, .8, 1)}"/><circle cx="${x}" cy="${y}" r="${r - 1}" fill="none" stroke="#fff" stroke-opacity=".8" stroke-width="1.600"/><circle cx="${x}" cy="${y}" r="${r * .86}" fill="none" stroke="#2f7f86" stroke-opacity=".5" stroke-width="1.200"/>${holes}<circle cx="${x}" cy="${y}" r="${r * .13}" fill="#063842"/>`; };
  let strip = ""; for (let i = 0; i < 9; i++) strip += `<rect x="${304.500}" y="${84 + i * 16}" width="21" height="11" rx="2" fill="${["#ffd36b", "#ff8a5c", "#7fe0d0", "#6aa8ff"][i % 4]}"/><rect x="298.500" y="${85 + i * 16}" width="3" height="4" rx="1" fill="#c9f2ec"/><rect x="298.500" y="${93 + i * 16}" width="3" height="4" rx="1" fill="#c9f2ec"/><rect x="328.500" y="${85 + i * 16}" width="3" height="4" rx="1" fill="#c9f2ec"/><rect x="328.500" y="${93 + i * 16}" width="3" height="4" rx="1" fill="#c9f2ec"/>`;
  const streaks = [[176, 30, 60], [196, 8, 34], [286, 10, 40], [160, 104, 40], [222, 176, 22]].map(([x, y, h]) => `<rect x="${x}" y="${y}" width="3" height="${h}" rx="1.500" fill="${lin([[0, "#d8fff6", 0], [1, "#d8fff6", .75]])}"/>`).join("");
  return {
    back: all(lin(["#25c2b0", "#0f7f8c", "#052c3a"], 1, 0, .1, 1)) + glow(244, 70, 160, "#c9fff0", .55) + [60, 92, 128, 168].map((r, i) => `<circle cx="244" cy="92" r="${r}" fill="none" stroke="#fff" stroke-width="1.300" opacity="${.24 - i * .05}"/>`).join("") + streaks,
    front: `<path d="M295 70H334V240H295Z" fill="#04222b"/>${strip}` + reel(244, 86, 62)
      + `<path d="M176 178H282" stroke="#04222b" stroke-width="0"/><g transform="translate(212 178)"><circle r="25" fill="#001c22" opacity=".5" filter="${blur(5)}"/><circle r="23" fill="${lin(["#ffe08a", "#f0a11c"])}"/><path d="M0 -11V7M-8 0L0 8.500 8 0" fill="none" stroke="#3a2200" stroke-width="4.200" stroke-linecap="round" stroke-linejoin="round"/></g>`,
  };
};
