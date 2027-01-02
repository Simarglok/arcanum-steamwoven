/* The library, part 8: the world under a page that leaves it in sight (nearby, talk): the ground with the two figures of the game, some things drawn here, and a soft ground under words that stand in the world. Places are those of the ground at 1920 x 1200. */
(() => {
'use strict';
const PP = window.PadPrototype, U = PP.Ui.prototype;
// view: [x, y, scale], the place of the ground in the middle of the screen and how large it is; never beyond the edge of the ground. dark: 0 to 1.
U.ground = function ([x, y, k], dark = 0) { const a = Math.max(960 / k, Math.min(1920 - 960 / k, x)), b = Math.max(600 / k, Math.min(1200 - 600 / k, y)), at = [960 - a * k, 540 - b * k, k]; this.paint(c => { c.drawImage(this.art['world/ground'], at[0], at[1], 1920 * k, 1200 * k); if (dark) { c.globalAlpha *= dark; c.fillStyle = '#000'; c.fillRect(0, -60, 1920, 1200); } }); return at; };
const poly = (c, col, ...p) => { c.fillStyle = col; c.beginPath(); p.forEach(([a, b]) => c.lineTo(a, b)); c.fill(); };
// How wide and high each looks, in units of the ground.
PP.figures = { hero: [70, 134], man: [56, 144], body: [150, 56], chest: [116, 80], door: [92, 150], note: [44, 26], lever: [34, 62], barrel: [56, 74] };
/* Somebody or something with the feet at x, y of the screen. left: looks the other way; tint: a colour over the clothes, so that two do not look alike. */
U.figure = function (kind, x, y, k, { left = false, tint = null, ring = false } = {}) {
  const [w, h] = PP.figures[kind];
  this.paint(c => {
    if (ring) { c.strokeStyle = this.role('accent'); c.lineWidth = 3; c.beginPath(); c.ellipse(x, y - 4 * k, w * .66 * k, w * .33 * k, 0, 0, 7); c.stroke(); }
    c.fillStyle = 'rgba(0,0,0,.36)'; c.beginPath(); c.ellipse(x, y - 3 * k, w * .5 * k, w * .19 * k, 0, 0, 7); c.fill(); c.translate(x, y); c.scale(left ? -k : k, k); if (tint) c.filter = tint; const I = n => this.art['world/' + n];
    if (kind === 'hero') c.drawImage(I('hero'), -78, -126, 136, 134); else if (kind === 'man') c.drawImage(I('man'), -28, -139, 56, 144);
    else if (kind === 'body') { c.translate(0, -12); c.rotate(-1.35); c.filter = 'brightness(.62) saturate(.6)'; c.drawImage(I('man'), -24, -68, 50, 134); }
    else if (kind === 'chest') { poly(c, '#4a2f1c', [-52, -40], [14, -14], [14, 14], [-52, -12]); poly(c, '#372213', [14, -14], [52, -34], [52, -6], [14, 14]); poly(c, '#6a4528', [-52, -40], [-40, -62], [26, -36], [14, -14]); poly(c, '#573820', [-40, -62], [2, -80], [62, -52], [26, -36]); poly(c, '#c9ae72', [-24, -28], [-12, -23], [-12, -10], [-24, -15]); }
    else if (kind === 'door') { poly(c, '#57534c', [-46, 6], [-46, -128], [30, -150], [46, -142], [46, -8], [-30, 14]); poly(c, '#3a2314', [-32, 2], [-32, -112], [30, -130], [30, -14]); c.strokeStyle = '#1d110a'; c.lineWidth = 3; for (const q of [-12, 9]) { c.beginPath(); c.moveTo(q, -3 - q * .25); c.lineTo(q, -118 - q * .3); c.stroke(); } c.fillStyle = '#c9ae72'; c.beginPath(); c.arc(22, -66, 5, 0, 7); c.fill(); }
    else if (kind === 'note') { poly(c, '#cdbb95', [-20, -10], [2, -22], [20, -12], [-2, 2]); c.strokeStyle = '#6b5836'; c.lineWidth = 1.5; for (const q of [0, 5, 10]) { c.beginPath(); c.moveTo(-13 + q, -9 - q * .1 + q * .5); c.lineTo(3 + q, -18 + q * .5); c.stroke(); } }
    else if (kind === 'lever') { poly(c, '#4b4a46', [-16, 0], [-12, -16], [12, -16], [16, 0]); c.strokeStyle = '#8b6a35'; c.lineWidth = 6; c.beginPath(); c.moveTo(0, -14); c.lineTo(12, -54); c.stroke(); c.fillStyle = '#a03a24'; c.beginPath(); c.arc(12, -56, 7, 0, 7); c.fill(); }
    else { c.fillStyle = '#4a3019'; c.beginPath(); c.ellipse(0, -6, 23, 9, 0, 0, 7); c.fill(); c.fillRect(-25, -62, 50, 56); c.fillStyle = '#6a4826'; c.beginPath(); c.ellipse(0, -62, 25, 10, 0, 0, 7); c.fill(); c.strokeStyle = '#8a7448'; c.lineWidth = 4; for (const q of [-48, -20]) { c.beginPath(); c.ellipse(0, q, 26, 9, 0, 0, Math.PI); c.stroke(); } }
  });
  return { x: x - w * k / 2, y: y - h * k, w: w * k, h: h * k };
};
// A soft shade of the picture's own ground under words, without an edge: what is drawn there no longer runs through them.
U.shade = function (x, y, w, h, role = 'ground') { this.paint(c => { c.globalAlpha *= .72; c.fillStyle = c.shadowColor = this.role(role); c.shadowBlur = 10; c.beginPath(); c.roundRect(x, y + 2, w, h - 4, 8); c.fill(); }); };
// Words that lie straight on a picture: a dark or light edge keeps them apart from it. ink, edge: roles.
U.inked = function (s, x, y, { ink = 'text', edge = 'ground', ...more } = {}) { if (this.dry) { this.text(s, x, y, { role: ink, ...more }); return; } const log = PP.log; this.paint(c => { c.shadowColor = this.role(edge); c.shadowBlur = 7; for (let i = 0; i < 4; i++) { this.text(s, x, y, { role: ink, ...more }); PP.log = null; } }); PP.log = log; };
})();
