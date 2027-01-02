/* The library, part 7: the piece of the world several scenes stand on: its ground, the hero and the three who can be met there. The ground and the figures are frames of the game (sources.json) or, without them, simple ones of our own.
   Places are those of the picture at 1920 x 1200. A scene that draws it says pictures: { shared: ['world'] }. */
(() => {
'use strict';
const PP = window.PadPrototype, BASE = 1.1, MOST = [150, 90];      // how large the picture is drawn at the zoom 1, how far the right stick moves the view
// A place of the picture on the screen.
const place = (s, x, y) => { const k = BASE * s.zoom, [a, b] = view(s); return [960 + (x - 960) * k - a, 540 + (y - 600) * k - b, k]; };
// The view goes no farther than the picture of the ground reaches, also above and below on the small screen.
const view = s => { const k = BASE * s.zoom, room = [960 * k - 960, 600 * k - 600]; return s.view.map((v, i) => Math.max(-Math.min(MOST[i], room[i]), Math.min(MOST[i], room[i], v))); };

// s: { x, y, left, prowls } of the hero, zoom, view. people: { chest | trader | body: { x, y, w } }, any of the three, and papers with `paper`; w is the width of the ring under the one in focus.
function draw(ui, s, people) {
  const art = ui.art, figure = (c, name, x, y, k, w, h, foot) => c.drawImage(art['world/' + name], x - foot[0] * w * k, y - foot[1] * h * k, w * k, h * k);
  ui.paint(c => {
    const [x0, y0, k] = place(s, 0, 0); c.drawImage(art['world/ground'], x0, y0, 1920 * k, 1200 * k);
    const shade = (x, y, w, h) => { c.fillStyle = 'rgba(0,0,0,.34)'; c.beginPath(); c.ellipse(x, y, w, h, 0, 0, 7); c.fill(); }, all = [['hero', s.x, s.y], ...Object.entries(people).map(([id, p]) => [id, p.x, p.y])].sort((a, b) => a[2] - b[2]);
    for (const [id, px, py] of all) {
      const [x, y] = place(s, px, py); if (id === ui.level.focus) { c.strokeStyle = ui.role('accent'); c.lineWidth = 3; c.beginPath(); c.ellipse(x, y, people[id].w * .62 * k, people[id].w * .31 * k, 0, 0, 7); c.stroke(); }
      if (id === 'hero') { shade(x, y, 34 * k, 13 * k); c.save(); if (s.prowls) c.globalAlpha *= .55; if (s.left) { c.translate(2 * x, 0); c.scale(-1, 1); } figure(c, 'hero', x, y, k, 136, 134, [93 / 162, 151 / 160]); c.restore(); }
      else if (id === 'trader') { shade(x, y, 32 * k, 12 * k); figure(c, 'man', x, y, k, 56, 144, [.5, .965]); }
      else if (id === 'body') { shade(x, y - 8 * k, 78 * k, 22 * k); c.save(); c.translate(x, y - 12 * k); c.rotate(-1.35); c.filter = 'brightness(.62) saturate(.6)'; c.drawImage(art['world/man'], -24 * k, -68 * k, 50 * k, 134 * k); c.restore(); }
      else if (people[id].paper) paper(c, x, y, k); else chest(c, x, y, k);
    }
  });
}
function paper(c, x, y, k) {      // our own drawing
  c.save(); c.translate(x, y); c.scale(k, k); const sheet = (col, ...p) => { c.fillStyle = col; c.beginPath(); p.forEach(([a, b]) => c.lineTo(a, b)); c.fill(); }; sheet('rgba(0,0,0,.4)', [-18, -5], [4, -15], [25, -4], [2, 8]); sheet('#d9cba6', [-20, -8], [2, -19], [22, -8], [0, 4]); sheet('#f0e6c8', [-20, -8], [2, -19], [6, -16], [-15, -5]);
  c.strokeStyle = '#6b5a3c'; c.lineWidth = 1.2; c.beginPath(); for (const q of [0, 1, 2]) { c.moveTo(-9 + q * 5, -7 + q * 2.6); c.lineTo(5 + q * 5, -14 + q * 2.6); } c.stroke(); c.restore();
}
function chest(c, x, y, k) {      // our own drawing
  c.save(); c.translate(x, y); c.scale(k, k); c.fillStyle = 'rgba(0,0,0,.4)'; c.beginPath(); c.ellipse(4, -6, 66, 22, 0, 0, 7); c.fill(); const poly = (col, ...p) => { c.fillStyle = col; c.beginPath(); p.forEach(([a, b]) => c.lineTo(a, b)); c.fill(); };
  poly('#4a2f1c', [-52, -40], [14, -14], [14, 14], [-52, -12]); poly('#372213', [14, -14], [52, -34], [52, -6], [14, 14]); poly('#6a4528', [-52, -40], [-40, -62], [26, -36], [14, -14]); poly('#573820', [-40, -62], [2, -80], [62, -52], [26, -36]); poly('#452b18', [26, -36], [62, -52], [52, -34], [14, -14]);
  for (const q of [0, .42, .84]) { const a = -52 + 66 * q, b = -40 + 26 * q; poly('#8a7448', [a, b], [a + 9, b + 3.5], [a + 9, b + 31], [a, b + 28]); poly('#a58c58', [a, b], [a + 12, b - 22], [a + 21, b - 18.5], [a + 9, b + 3.5]); } poly('#c9ae72', [-24, -28], [-12, -23], [-12, -10], [-24, -15]); c.fillStyle = '#1c130b'; c.fillRect(-20, -22, 4, 7); c.restore();
}
PP.ground = { place, view, draw };
})();
