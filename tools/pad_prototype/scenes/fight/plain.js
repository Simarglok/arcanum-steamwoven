/* The scene `fight` without the game's pictures: a simple ground, figures, trees and faces of our own, drawn here from numbers.
   Same names, sizes and feet as the pictures they stand in for, so every mark lies where it lies with them. */
(() => {
'use strict';
const T = window.FIGHT_MARKS, S = window.FightScene, { canvas } = window.PadPrototype, W = T.cell.width / 2, H = T.cell.height / 2;
const made = (w, h, k, f) => { const c = canvas(w * k, h * k), x = c.getContext('2d'); x.scale(k, k); x.lineCap = x.lineJoin = 'round'; f(x); return c; };
const blob = (x, col, ...ovals) => { x.fillStyle = col; for (const [a, b, rx, ry] of ovals) { x.beginPath(); x.ellipse(a, b, rx, ry, 0, 0, 7); x.fill(); } };
const limb = (x, col, w, ...p) => { x.strokeStyle = col; x.lineWidth = w; x.beginPath(); p.forEach(([a, b], i) => i ? x.lineTo(a, b) : x.moveTo(a, b)); x.stroke(); };
const chance = seed => () => (seed = (seed * 16807) % 2147483647) / 2147483647;

function ground(x) {
  const r = chance(7081); x.fillStyle = '#23261f'; x.fillRect(0, 0, 1280, 800);
  for (const k of S.ground) { const [a, b] = S.pos(...S.cellOf(k)), l = 44 + Math.round(r() * 7); x.fillStyle = `rgb(${l + 10},${l + 6},${l - 7})`; x.strokeStyle = '#2b2a22'; x.lineWidth = 1; x.beginPath(); x.moveTo(a - W, b); x.lineTo(a, b - H); x.lineTo(a + W, b); x.lineTo(a, b + H); x.closePath(); x.fill(); x.stroke(); }
}
function person(x, foot, top, coat, dark, skin) {       // foot: where he stands; top: the top of the head
  const [a, b] = foot, h = b - top, at = q => b - h * q;
  limb(x, dark, h * .1, [a - h * .07, at(.45)], [a - h * .1, at(.03)]); limb(x, dark, h * .1, [a + h * .07, at(.45)], [a + h * .09, at(.03)]);
  limb(x, coat, h * .2, [a, at(.5)], [a, at(.74)]); limb(x, coat, h * .075, [a - h * .1, at(.78)], [a - h * .15, at(.48)]); limb(x, coat, h * .075, [a + h * .1, at(.78)], [a + h * .15, at(.5)]);
  blob(x, skin, [a, at(.92), h * .065, h * .08]); blob(x, dark, [a, at(.97), h * .075, h * .035]);
}
function wolf(x) { limb(x, '#77736a', 4, [13, 20], [11, 31]); limb(x, '#77736a', 4, [30, 20], [32, 31]); limb(x, '#8d897f', 10, [13, 17], [30, 16]); limb(x, '#8d897f', 3, [9, 16], [4, 23]); blob(x, '#a29d91', [34, 11, 6, 5], [39, 13, 4, 2.5]); limb(x, '#77736a', 2, [32, 6], [33, 3]); }
function face(coat, skin) { return made(160, 160, 1, x => { x.fillStyle = '#1b1512'; x.fillRect(0, 0, 160, 160); limb(x, coat, 70, [55, 160], [105, 160]); blob(x, skin, [80, 72, 32, 41]); blob(x, '#3a2617', [80, 40, 35, 20]); blob(x, '#1b1512', [68, 72, 4, 3], [92, 72, 4, 3]); }); }
function bush(w, h, seed) { return made(w, h, 1, x => { const r = chance(seed); for (let i = 0; i < 26; i++) { const a = r() * Math.PI, q = Math.sqrt(r()), g = 58 + Math.round(r() * 34); blob(x, `rgb(${g - 22},${g},${g - 34})`, [w / 2 + Math.cos(a) * q * w * .36, h * .86 - Math.sin(a) * q * h * .66, w * .13, h * .12]); } }); }
function tree(w, h, x0, y0, line, crown) {             // line: the trunk on the screen, as what stops a shot
  const p = line.map(([a, b]) => [a - x0, b - y0]), r = chance(w);
  return made(w, h, 1, x => { limb(x, '#4a3826', 11, ...p); limb(x, '#63503a', 4, ...p.map(([a, b]) => [a - 2, b])); for (let i = 0; i < 60; i++) { const a = r() * 6.3, q = Math.sqrt(r()), g = 60 + Math.round(r() * 30); blob(x, `rgb(${g - 20},${g},${g - 32})`, [crown[0] + Math.cos(a) * q * crown[2], crown[1] + Math.sin(a) * q * crown[3], 15, 9]); } });
}

window.fightPlain = () => {
  const K = S.kinds, man = (k, ...rest) => made(...K[k].size, K[k].density, x => person(x, K[k].foot, ...rest)), sizes = { bush: [127, 87], bush2: [82, 55], bush3: [62, 57], bush4: [68, 61], bush5: [70, 57], bush6: [63, 98], bush7: [65, 49], bush8: [108, 130] };
  return {
    ground: made(1280, 800, 1, ground), hero: man('hero', 6, '#7c5a3a', '#2f2a2a', '#c79a78'), man: man('man', 8, '#4f6a45', '#2c2a24', '#bd9070'), wolf: made(...K.beast.size, K.beast.density, wolf),
    'face-hero': face('#7c5a3a', '#c79a78'), 'face-virgil': face('#4f6a45', '#bd9070'),
    'front-palm': tree(223, 244, 612, 150, [[690, 250], [703, 392]], [90, 60, 78, 46]), 'front-tree': tree(253, 251, 812, 78, [[957, 190], [955, 325]], [126, 78, 108, 62]),
    ...Object.fromEntries(Object.entries(sizes).map(([n, [w, h]], i) => ['front-' + n, bush(w, h, 11 + i)]))
  };
};
})();
