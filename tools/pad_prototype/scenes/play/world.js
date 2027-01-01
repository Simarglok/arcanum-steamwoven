/* The scene `play`, part 1: its numbers, who stands in the world and where, and the world drawn. The ground and the figures are frames of the game (sources.json) or, without them, simple ones of our own. Places are those of the picture at 1920 x 1200. */
(() => {
'use strict';
const PP = window.PadPrototype;
const T = {
  sets: {
    today: { name: 'As in the game', theme: 'wood', motion: 'full', slots: '1', target: '3' },
    quiet: { name: 'More of the world', theme: 'glass', motion: 'full', slots: '2', target: '4' }
  },
  slots: { 1: { name: 'Names beside pictures' }, 2: { name: 'Pictures alone', motion: { accent: 'small while you walk; LT opens the large ones with their names' } } },
  target: { 3: { name: 'Over the target', motion: { accent: 'the plate goes along with him' } }, 4: { name: 'Always in one place', motion: { accent: 'the plate stays below, only its words change' } } },
  walk: 330, run: 620, reach: 300, base: 1.1, zooms: [1, 1.3], view: [150, 90], near: 120,      // units a second, from how far the nearest is chosen, the view
  right: 1824, low: 962, column: 282, tile: 96, tileStep: 112, last: 282,
  strip: { x: 72, y: 1043, step: 178.5, width: 169.5, height: 24, room: 18, lineX: 75, lineY: 1072, lineWidth: 1770 },
  loop: { length: 15000, parts: [[0, 'Walking'], [2600, 'The nearest one is named'], [4200, 'The next one'], [6000, 'A slot'], [7600, 'LT: six more'], [9800, 'All that can be done'], [12500, 'A goes there and does it']], focus: { slots: [[500, 7600]], target: [[2600, 6000]] } }
};
const PEOPLE = {
  chest: { name: 'Iron-bound Chest', x: 640, y: 800, w: 120, h: 84, act: 'Open', lines: [['Unlocked', '']], to: ['search', { kind: 'chest' }] },
  trader: { name: 'Mr. Pettibone', x: 1120, y: 560, w: 60, h: 148, act: 'Talk', lines: [['Level', '12'], ['Reaction', 'courteous']], to: ['trade'], living: true },
  body: { name: 'Dead Highwayman', x: 1400, y: 470, w: 150, h: 56, act: 'Search', lines: [['Dead', '']], to: ['search', { kind: 'body' }] }
};
// A place of the picture on the screen.
const place = (s, x, y) => { const k = T.base * s.zoom, [a, b] = view(s); return [960 + (x - 960) * k - a, 540 + (y - 600) * k - b, k]; };
// The view goes no farther than the picture of the ground reaches, also above and below on the small screen.
const view = s => { const k = T.base * s.zoom, room = [960 * k - 960, 600 * k - 600]; return s.view.map((v, i) => Math.max(-Math.min(T.view[i], room[i]), Math.min(T.view[i], room[i], v))); };

function draw(ui, s) {      // s.people: others than those of the play screen
  const people = s.people || PEOPLE, art = ui.art, figure = (c, name, x, y, k, w, h, foot) => c.drawImage(art['world/' + name], x - foot[0] * w * k, y - foot[1] * h * k, w * k, h * k);
  ui.paint(c => {
    const [x0, y0, k] = place(s, 0, 0); c.drawImage(art['world/ground'], x0, y0, 1920 * k, 1200 * k);
    const shade = (x, y, w, h) => { c.fillStyle = 'rgba(0,0,0,.34)'; c.beginPath(); c.ellipse(x, y, w, h, 0, 0, 7); c.fill(); }, all = [['hero', s.x, s.y], ...Object.entries(people).map(([id, p]) => [id, p.x, p.y])].sort((a, b) => a[2] - b[2]);
    for (const [id, px, py] of all) {
      const [x, y] = place(s, px, py); if (id === ui.level.focus) { c.strokeStyle = ui.role('accent'); c.lineWidth = 3; c.beginPath(); c.ellipse(x, y, people[id].w * .62 * k, people[id].w * .31 * k, 0, 0, 7); c.stroke(); }
      if (id === 'hero') { shade(x, y, 34 * k, 13 * k); c.save(); if (s.prowls) c.globalAlpha *= .55; if (s.left) { c.translate(2 * x, 0); c.scale(-1, 1); } figure(c, 'hero', x, y, k, 136, 134, [93 / 162, 151 / 160]); c.restore(); }
      else if (id === 'trader') { shade(x, y, 32 * k, 12 * k); figure(c, 'man', x, y, k, 56, 144, [.5, .965]); }
      else if (id === 'body') { shade(x, y - 8 * k, 78 * k, 22 * k); c.save(); c.translate(x, y - 12 * k); c.rotate(-1.35); c.filter = 'brightness(.62) saturate(.6)'; c.drawImage(art['world/man'], -24 * k, -68 * k, 50 * k, 134 * k); c.restore(); }
      else chest(c, x, y, k);
    }
  });
}
function chest(c, x, y, k) {      // our own drawing
  c.save(); c.translate(x, y); c.scale(k, k); c.fillStyle = 'rgba(0,0,0,.4)'; c.beginPath(); c.ellipse(4, -6, 66, 22, 0, 0, 7); c.fill(); const poly = (col, ...p) => { c.fillStyle = col; c.beginPath(); p.forEach(([a, b]) => c.lineTo(a, b)); c.fill(); };
  poly('#4a2f1c', [-52, -40], [14, -14], [14, 14], [-52, -12]); poly('#372213', [14, -14], [52, -34], [52, -6], [14, 14]); poly('#6a4528', [-52, -40], [-40, -62], [26, -36], [14, -14]); poly('#573820', [-40, -62], [2, -80], [62, -52], [26, -36]); poly('#452b18', [26, -36], [62, -52], [52, -34], [14, -14]);
  for (const q of [0, .42, .84]) { const a = -52 + 66 * q, b = -40 + 26 * q; poly('#8a7448', [a, b], [a + 9, b + 3.5], [a + 9, b + 31], [a, b + 28]); poly('#a58c58', [a, b], [a + 12, b - 22], [a + 21, b - 18.5], [a + 9, b + 3.5]); } poly('#c9ae72', [-24, -28], [-12, -23], [-12, -10], [-24, -15]); c.fillStyle = '#1c130b'; c.fillRect(-20, -22, 4, 7); c.restore();
}
window.PlayWorld = { T, people: PEOPLE, place, view, draw };
})();
