/* The library, part 13: paper. A loose sheet, a page of a journal, an open book of two pages, and a page that turns over. The pieces are those of the kit (paper, paper.cut, book.*); how they come into the game stands in docs/ui/console-interface/pad-prototype.md. */
(() => {
'use strict';
const PP = window.PadPrototype, U = PP.Ui.prototype, clamp = (x, a = 0, b = 1) => x < a ? a : x > b ? b : x, mix = (a, b, p) => a + (b - a) * p;
/* rim: how far the cover reaches beyond the pages. slot: the place of the stack of page edges at each side, of which the cover shows what is free. stack: the least and the most of it.
   turn: milliseconds of a page, of one that has to make room for the next, and of Calm; away: how high the eye is above the book; bend: how far the outer edge runs ahead of the spine, in half turns; strip: units of the page that are laid as one flat piece; cast: how far a page that stands throws its shade, in parts of its height; most: pages in the air at once. Of loose sheets: corner, how much of one bends where it is taken; margin: what is kept round it for its shadow. */
// The letters of the writings, the free fonts nearest to the original's (its font in brackets; how they were chosen: docs/ui/console-interface/writing-fonts.md). lead: how much further the lines stand apart. The hand goes without its kerning, which puts a full stop under the letter before it.
Object.assign(PP.faces, {
  book: { font: 'Writing Book', grow: 1.06 }, title: { font: 'Writing Title', grow: 1.32 }, hand: { font: 'Writing Hand', grow: 1.22, lead: 1.03, kerning: 'none' },                             // 37, 171, 497
  news: { font: 'Writing News', weight: 540, grow: 1.04 }, headline: { font: 'Writing Headline' }, narrow: { font: 'Writing Narrow', grow: 1.2 },                            // 481 to 483, 490, 485 and 492
  masthead: { font: 'Writing Masthead' }, oldhead: { font: 'Writing Old Masthead', grow: 1.16 }, wire: { font: 'Writing Wire', grow: 1.15 }, office: { font: 'Writing Office', weight: 900 },      // 484, 815, 480, 479
  stone: { font: 'Writing News', weight: 540, grow: 1.12 }                                                                                                                  // 28
});
const B = PP.book = { rim: 15, slot: 46, stack: [13, 42], gutter: 26, turn: { ms: 600, hurry: 170, swing: 130, calm: 120 }, away: 5200, bend: .56, strip: 8, cast: .55, shade: .42, most: 3, kept: 12, corner: 150, margin: 26 };

// ---- what lies still
U.grain = function (x, y, w, h) { this.part('paper', x, y, w, h); };
U.paper = function (x, y, w, h) { this.grain(x, y, w, h); this.part('paper.cut', x, y, w, h); };      // a loose sheet with its cut edges and its shadow
// A page of a book from the spine to its open side. side: left or right, where it lies in the open book.
U.leaf = function (x, y, w, h, side) { this.grain(x, y, w, h); this.part('book.light.' + side, x, y, w, h); this.paint(c => { c.globalAlpha *= .5; c.fillStyle = '#fff'; c.fillRect(x, y, w, 1); c.globalAlpha *= .6; c.fillRect(side === 'left' ? x : x + w - 1, y, 1, h); }); };
U.cover = function (x, y, w, h) { this.part('book.cloth', x, y, w, h); this.part('book.rim', x, y, w, h); };
// n units of page edges beside a page, from its open side `x` outwards; its shade on the cover.
U.stack = function (x, y, h, n, side) { const a = side === 'left' ? x - n : x; this.paint(c => { const d = side === 'left' ? -1 : 1, q = c.createLinearGradient(x + d * n, 0, x + d * (n + 9), 0); q.addColorStop(0, 'rgba(0,0,0,.55)'); q.addColorStop(1, 'rgba(0,0,0,0)'); c.fillStyle = q; c.fillRect(d < 0 ? a - 9 : x + n, y + 2, 9, h); }); this.part('book.stack.' + side, a, y, n, h); this.paint(c => { const q = c.createLinearGradient(x, 0, x + (side === 'left' ? -5 : 7), 0); q.addColorStop(0, 'rgba(0,0,0,.5)'); q.addColorStop(1, 'rgba(0,0,0,0)'); c.fillStyle = q; c.fillRect(a, y, n, h); }); };
const thick = part => mix(...B.stack, clamp(part));
/* The cover and the stacks of an open book in the box; part: how much of it lies at the left, 0 to 1. Gives back the places of both pages. */
U.open = function (x, y, w, h, part) {
  const top = y + B.rim, high = h - 2 * B.rim, side = B.rim + B.slot, wide = w / 2 - side, mid = x + w / 2; this.cover(x, y, w, h); for (const a of [y + 3, y + h - 15]) this.part('book.band', mid - 48, a, 96, 12);
  this.stack(x + side, top, high, thick(part), 'left'); this.stack(x + w - side, top, high, thick(1 - part), 'right'); return { left: { x: x + side, y: top, w: wide, h: high }, right: { x: mid, y: top, w: wide, h: high }, mid };
};
/* A loose sheet by its edges. rough: how far nicks reach in, a number for each side from the top, as in CSS; saw: the teeth a newspaper is cut with; fold: how high the round fold at the foot is; under: the edges of the sheets inside that show at the right; lean: how far the lower right corner stands out. */
const SHEETS = PP.sheets = { note: { seed: 489, rough: [5, 6, 5, 6], lean: 9 }, newspaper: { seed: 487, rough: [0, 1, 0, 1], saw: 6, fold: .13, under: 3 }, old: { seed: 817, rough: [22, 2, 0, 3], fold: .13, under: 3, old: true }, telegram: { seed: 491, rough: [1, 1, 1, 1], creases: [.378, .8] } };
// The outline of such a sheet, as a path. The same numbers give the same edge.
function outline(K, x, y, w, h) {
  let seed = K.seed * 7919; const r = () => (seed = seed * 48271 % 2147483647) / 2147483647, P = [], [top, right, foot, left] = K.rough, lean = K.lean || 0;
  const side = (n, far, at) => { let slow = 0; for (let i = 0; i <= n; i++) { slow = slow * .82 + (r() - .5) * far * .5; const nick = far > 2 && r() < .05 ? far * (.5 + r()) : 0; at(i / n, Math.max(0, slow * .5 + far * .12 + nick)); } };
  // A torn side: a few far bites with soft flanks, and the fibres of the tear on them.
  const torn = (n, far, at) => { const bites = Array.from({ length: 9 }, (_, i) => [(i + .2 + r() * .6) / 9, .012 + r() * .04, (.25 + r() * .75) * far]); let slow = 0; for (let i = 0; i <= n; i++) { const q = i / n; slow = slow * .7 + (r() - .5) * 2.4; at(q, Math.max(0, 3 + slow + bites.reduce((a, [m, wide, deep]) => Math.max(a, deep * Math.exp(-(((q - m) / wide) ** 4))), 0))); } };
  if (K.saw) for (let a = 0; a < w; a += K.saw) P.push([x + a, y + 3], [x + a + K.saw / 2, y]); else (top > 20 ? torn : side)(w / (top > 20 ? 4 : 12) | 0, top, (q, d) => P.push([x + q * w, y + d]));
  side(h / 12 | 0, right, (q, d) => P.push([x + w - d + lean * q * q, y + q * h])); side(w / 12 | 0, foot, (q, d) => P.push([x + w - q * w + lean * (1 - q) ** 4, y + h - d])); side(h / 12 | 0, left, (q, d) => P.push([x + d, y + h - q * h]));
  const path = new Path2D(); P.forEach(([a, b], i) => i ? path.lineTo(a, b) : path.moveTo(a, b)); path.closePath(); return path;
}
// A loose sheet of a kind with nothing on it: its shadow, its paper, the light on its edges, folds and the marks of its years.
U.sheet = function (kind, x, y, w, h) {
  const K = SHEETS[kind], path = this.dry ? null : outline(K, x, y, w, h); if (this.dry) return;
  this.paint(c => { const k = c.getTransform().a; for (let i = K.under || 0; i >= 0; i--) { c.save(); c.shadowColor = i ? 'rgba(0,0,0,.5)' : 'rgba(0,0,0,.6)'; c.shadowBlur = (i ? 5 : 18) * k; c.shadowOffsetX = (i ? 1 : 3) * k; c.shadowOffsetY = (i ? 1 : 6) * k; if (i) { c.fillStyle = ['#b9b0a0', '#a59c8c', '#8f8778'][i - 1]; c.fillRect(x + w - 12, y + 5 + i * 3, 12 + i * 4, h - 9 - i * 5); } else { c.fillStyle = '#b9b0a0'; c.fill(path); } c.restore(); } });
  this.paint(c => {
    c.clip(path); this.grain(x - 2, y - 2, w + 4 + (K.lean || 0), h + 4); if (K.old) this.part('paper.old', x, y, w, h); const band = (a, b, d, e, L) => { const g = c.createLinearGradient(a, b, d, e); L.forEach(([q, v]) => g.addColorStop(q, v)); c.fillStyle = g; c.fillRect(x - 2, y - 2, w + 14, h + 4); };
    if (K.fold) { const f = y + h * (1 - K.fold); band(0, f, 0, y + h, [[0, 'rgba(10,8,6,0)'], [.45, 'rgba(10,8,6,.13)'], [.8, 'rgba(10,8,6,.42)'], [1, 'rgba(10,8,6,.72)']]); band(x + w * .965, 0, x + w, 0, [[0, 'rgba(10,8,6,0)'], [1, 'rgba(10,8,6,.20)']]); }
    for (const q of K.creases || []) { const a = y + h * q; c.fillStyle = 'rgba(40,26,10,.045)'; c.fillRect(x, a - 8, w, 8); c.fillStyle = 'rgba(255,250,238,.16)'; c.fillRect(x, a + 1, w, 9); c.fillStyle = 'rgba(40,26,10,.06)'; c.fillRect(x, a - 1.5, w, 1.5); c.fillStyle = 'rgba(255,250,238,.7)'; c.fillRect(x, a + .2, w, 1.6); }
    c.lineJoin = 'round'; for (const [wide, v] of [[44, .035], [26, .05], [12, .08], [4, .18]]) { c.strokeStyle = `rgba(60,38,12,${v})`; c.lineWidth = wide; c.stroke(path); } c.translate(1.2, 1.4); c.strokeStyle = 'rgba(255,250,238,.5)'; c.lineWidth = 1.6; c.stroke(path);
  });
};
// A plaque of dark stone with its carved borders. Letters on it have the role `text`.
U.plaque = function (x, y, w, h) { this.part('stone', x, y, w, h); this.part('stone.rim', x, y, w, h); for (const a of [x + 34, x + w - 98]) this.part('stone.band', a, y + 34, 64, h - 68); };

/* One page of a journal: the right one, with the last of the left one going into the spine. part: how much of the book lies before it. Gives back where its words may stand. */
U.journal = function (x, y, w, h, part = .5) {
  const top = y + B.rim, high = h - 2 * B.rim, n = thick(1 - part), far = B.rim + B.slot, from = x + B.gutter, wide = w - B.gutter - far; this.cover(x, y, w, h); this.stack(x + w - far, top, high, n, 'right');
  this.paint(c => { c.beginPath(); c.rect(x, top, B.gutter, high); c.clip(); this.leaf(from - wide, top, wide, high, 'left'); }); this.leaf(from, top, wide, high, 'right'); return { x: from, y: top, w: wide, h: high };
};

// ---- a page that turns over
/* A turn is { at, ms, from, to, lean, way, page }: how far over the page is (0 lies at the right, 1 at the left) runs from `from` to `to`; `lean` is where its outer edge runs ahead to, 1 to the left and -1 to the right, and comes from `way` before.
   All of it follows from the time, so the example shows the same moment however it was reached. `page`: the page at the right that is lifted; its back is the next one at the left. */
const over = (t, now) => { const q = clamp((now - t.at) / t.ms); return mix(t.from, t.to, t.from === 0 || t.from === 1 ? .3 * q + .7 * q * q * (3 - 2 * q) : 1 - (1 - q) ** 1.7); };
const lean = (t, now) => mix(t.way, t.lean, clamp((now - t.at) / B.turn.swing));
const turning = (L, now) => (L || []).filter(t => now < t.at + t.ms);
/* Turns on (by 1) or back (by -1) from `page`, the number of the page that is lifted when it goes on. Gives back the turns in the air. The one that is in the air already falls quickly and the next begins at once; the same page turned the other way goes back from where it is. */
PP.turn = (L, page, by, now) => {
  L = turning(L, now); const mine = by > 0 ? page : page - 1, old = L.find(t => t.page === mine), to = by > 0 ? 1 : 0;
  const rest = L.filter(t => t !== old).map(t => { const q = over(t, now), ms = B.turn.hurry * Math.max(.35, Math.abs(t.to - q)); return t.at + t.ms - now <= ms ? t : { ...t, at: now, ms, from: q, way: lean(t, now) }; });
  const q = old ? over(old, now) : 1 - to; rest.push({ page: mine, at: now, ms: old ? Math.max(200, B.turn.ms * Math.abs(to - q)) : B.turn.ms, from: q, to, way: old ? lean(old, now) : by, lean: by }); return rest.slice(-B.most);
};
/* How the page lies at a moment: [x, z] of the edges of its strips, x from the spine to the right, z up. Seen along the spine it is a curve whose slope goes from 0 (flat at the right) to half a turn (flat at the left); the outer edge is ahead of the spine, so the paper bends. */
PP.bent = (m, ahead, w) => {
  const n = Math.ceil(w / B.strip), d = w / n, P = [[0, 0, 0]], spread = B.bend * Math.sin(Math.PI * m) * ahead; let x = 0, z = 0;
  for (let i = 0; i < n; i++) { const a = Math.PI * clamp(m + spread * ((i + .5) / n - .5)); x += Math.cos(a) * d; z += Math.sin(a) * d; P.push([x, z, a]); } return P;
};
/* A page as a picture in the pixels of the canvas, drawn once. draw() lays it where it will stand, in the units of the screen. */
const kept = new Map(); let made = 0;      // made: how many were drawn in all
U.pictured = function (key, box, draw) {
  const m = this.c.getTransform(), k = Math.hypot(m.a, m.b) || 1, id = [this.theme, this.size, k.toFixed(4), Object.values(box).join(), key].join('|'); let p = kept.get(id); if (p) { kept.delete(id); kept.set(id, p); return p; }
  p = PP.canvas(box.w * k, box.h * k); const c = this.c, log = PP.log; this.c = p.getContext('2d'); PP.log = null; this.c.setTransform(p.width / box.w, 0, 0, p.height / box.h, -box.x * p.width / box.w, -box.y * p.height / box.h); draw(); this.c = c; PP.log = log; kept.set(id, p); made++; while (kept.size > B.kept) kept.delete(kept.keys().next().value); return p;
};
PP.forget = () => kept.clear();
// The shade a page in the air throws: on the page at the right as far as the light from the left carries it, on the left one only close under it.
function shaded(ui, P, mid, y, w, h) {
  const top = P.reduce((a, [x, z]) => Math.max(a, z), 0), far = clamp(P.reduce((a, [x, z]) => Math.max(a, x + z * B.cast), 0), 0, w), low = P.reduce((a, [x]) => Math.min(a, x), 0), force = B.shade * clamp(top / 140); if (force <= 0) return;
  ui.paint(c => {
    if (far > 1) { const q = c.createLinearGradient(mid, 0, mid + far, 0); q.addColorStop(0, `rgba(12,7,2,${force})`); q.addColorStop(.55, `rgba(12,7,2,${force * .8})`); q.addColorStop(1, 'rgba(12,7,2,0)'); c.fillStyle = q; c.fillRect(mid, y, far, h); }
    if (low < -1) { const end = Math.min(w, -low + 30 + top * .12), q = c.createLinearGradient(mid, 0, mid - end, 0), edge = clamp(-low / end); q.addColorStop(0, `rgba(12,7,2,${force})`); q.addColorStop(edge * .98, `rgba(12,7,2,${force})`); q.addColorStop(1, 'rgba(12,7,2,0)'); c.fillStyle = q; c.fillRect(mid - end, y, end, h); }
  });
}
// The bent page itself, strip by strip from the spine outwards, which is also from below to above.
function bent(ui, P, mid, y, w, h, front, back) {
  ui.paint(c => {
    const m = c.getTransform(), n = P.length - 1, eye = y + h / 2, X = P.map(([x, z]) => Math.round((mid + x * B.away / (B.away - z)) * m.a + m.e));
    c.setTransform(1, 0, 0, 1, 0, 0);
    for (let i = 0; i < n; i++) {
      const a = P[i + 1][2], z = (P[i][1] + P[i + 1][1]) / 2, f = B.away / (B.away - z), up = Math.cos(a) >= 0, l = Math.min(X[i], X[i + 1]), r = Math.max(X[i], X[i + 1]); if (r <= l) continue; const t = (eye + (y - eye) * f) * m.d + m.f, d = h * f * m.d, pic = up ? front : back, s = pic.width / n;
      c.drawImage(pic, up ? i * s : pic.width - (i + 1) * s, 0, s, pic.height, l, t, r - l, d);
      const k = ((up ? 1 : -1) * (.46 * Math.sin(a) + .89 * Math.cos(a))) / .89 - 1, v = k > 0 ? k * .55 : k * .62; if (Math.abs(v) > .012) { c.fillStyle = v > 0 ? `rgba(255,255,255,${Math.min(.3, v)})` : `rgba(14,8,2,${Math.min(.68, -v)})`; c.fillRect(l, t, r - l, d); }
    }
  });
}
const lay = (ui, pic, b) => ui.paint(c => PP.lay(c, pic, [0, pic.width], [0, pic.height], [b.x, b.x + b.w], [b.y, b.y + b.h]));
/* What is the same for a book and for loose sheets: the words that count now are those of the page that is turned to (drawn dry: they are read and logged), and the turns in the air, the first page first. swift: how far the fade of Calm has come. */
function going(ui, page, turns, say) {
  const now = ui.now, mode = ui.choice.motion, L = mode === 'full' ? turning(turns, now).sort((a, b) => a.page - b.page) : [], last = turns && turns[turns.length - 1], dry = ui.dry; ui.dry = true; say(); ui.dry = dry;
  return { now, mode, L, old: last ? last.to ? page - 1 : page + 1 : page, swift: mode === 'calm' && last ? clamp((now - last.at) / B.turn.calm) : 1, under: L.length ? L[0].page : page, upper: L.length ? L[L.length - 1].page + 1 : page };
}
// The neighbours are made ready while nothing moves, one a frame.
const ahead = (G, count, list, ready) => { if (G.mode === 'full' && !G.L.length) for (const [p, side] of list) if (p >= 0 && p < count) { const n = made; ready(p, side); if (made !== n) break; } };
/* An open book with its pages and with those in the air. page: the number of the open pair; count: of all pairs; face(page, side, box): draws the words of a page. Gives back the boxes of both pages. */
U.turned = function (x, y, w, h, { page, count, turns, face, key }) {
  const part = turning(this.choice.motion === 'full' && turns, this.now).reduce((a, t) => a + (t.to ? over(t, this.now) - 1 : over(t, this.now)), page), O = this.open(x, y, w, h, count > 1 ? part / (count - 1) : .5), G = going(this, page, turns, () => { face(page, 'left', O.left); face(page, 'right', O.right); }); if (this.dry) return O;
  const ready = (p, side) => this.pictured(`${key} ${p} ${side}`, O[side], () => { this.leaf(O[side].x, O[side].y, O[side].w, O[side].h, side); if (p >= 0 && p < count) face(p, side, O[side]); }), rest = (p, side) => lay(this, ready(p, side), O[side]);
  rest(G.under, 'left'); rest(G.upper, 'right'); if (G.swift < 1) this.paint(c => { c.globalAlpha *= 1 - G.swift; rest(G.old, 'left'); rest(G.old, 'right'); });
  if (G.L.length) {
    const all = G.L.map(t => ({ t, P: PP.bent(over(t, G.now), lean(t, G.now), O.right.w) })); for (const q of all) shaded(this, q.P, O.mid, O.right.y, O.right.w, O.right.h);
    // At the right the page that was lifted first lies above, at the left the one that came last.
    const half = (right, list) => this.paint(c => { c.beginPath(); c.rect(right ? O.mid : O.mid - 2400, -400, 2400, 2000); c.clip(); for (const { t, P } of list) bent(this, P, O.mid, O.right.y, O.right.w, O.right.h, ready(t.page, 'right'), ready(t.page + 1, 'left')); });
    half(true, [...all].reverse()); half(false, all);
  }
  ahead(G, count, [[page + 1, 'left'], [page + 1, 'right'], [page - 1, 'right'], [page - 1, 'left']], ready); return O;
};
/* Loose sheets of a kind, one on the other. To turn one the uppermost is taken at its lower corner, which bends, drawn off to the right and put under the others; back the same way. bare(box): what is printed on every sheet; face(page, box): the words. still: nothing lies under it and nothing moves, as a plaque; its words fade. */
U.piled = function (x, y, w, h, { page, count, turns, face, key, draw, still = false }) {
  const box = { x, y, w, h }, G = going(this, page, turns, () => face(page, box)); if (this.dry) return; const M = B.margin, O = { x: x - M, y: y - M, w: w + 2 * M, h: h + 2 * M }, ready = p => this.pictured(`${key} ${p}`, O, () => { draw(box); if (p >= 0 && p < count) face(p, box); }), put = p => lay(this, ready(p), O);
  if (still) { const t = turns && turns[turns.length - 1], q = this.choice.motion === 'off' || !t ? 1 : clamp((G.now - t.at) / B.turn.calm); put(page); if (q < 1) this.paint(c => { c.globalAlpha *= 1 - q; put(G.old); }); ahead(G, count, [[page + 1], [page - 1]], ready); return; }
  const last = Math.max(page, G.upper) >= count - 1; if (count > 1 && !last) this.paint(c => { c.translate(x + w / 2, y + h / 2); c.rotate(.006); c.translate(-x - w / 2 + 3, -y - h / 2 + 3); put(-1); });      // the next one shows a little
  const gone = G.L.map(t => { const m = over(t, G.now), s = Math.sin(Math.PI * m); return { t, m, far: s * (w + 2 * M) * 1.02, turn: s * .05, bend: B.corner * clamp(s * 3) * clamp(1.6 - s * 1.4) }; }), fly = q => this.paint(c => { c.translate(x + w / 2 + q.far, y + h / 2); c.rotate(q.turn); c.translate(-x - w / 2, -y - h / 2); curled(this, ready(q.t.page), O, box, q.bend); });
  gone.filter(q => q.m >= .5).forEach(fly); put(G.upper); if (G.swift < 1) this.paint(c => { c.globalAlpha *= 1 - G.swift; put(G.old); }); gone.filter(q => q.m < .5).reverse().forEach(fly); ahead(G, count, [[page + 1], [page - 1]], ready);
};
// A sheet whose lower right corner is bent over by b units: the sheet without it, and the corner folded back, seen from behind.
function curled(ui, pic, O, { x, y, w, h }, b) {
  if (b < 2) { lay(ui, pic, O); return; } const r = x + w, f = y + h, p = [r - b, f], q = [r, f - b * 1.3], n = [1.3, 1], L = Math.hypot(...n), e = b * 1.3 / L, tip = [r - 2 * e * n[0] / L, f - 2 * e * n[1] / L];
  ui.paint(c => { c.beginPath(); c.moveTo(O.x, O.y); c.lineTo(O.x + O.w, O.y); c.lineTo(O.x + O.w, q[1]); c.lineTo(...q); c.lineTo(...p); c.lineTo(p[0], O.y + O.h); c.lineTo(O.x, O.y + O.h); c.clip(); c.drawImage(pic, O.x, O.y, O.w, O.h); });
  ui.paint(c => { const k = c.getTransform().a; c.beginPath(); c.moveTo(...p); c.quadraticCurveTo((p[0] + tip[0]) / 2 - b * .05, (p[1] + tip[1]) / 2 + b * .06, ...tip); c.quadraticCurveTo((q[0] + tip[0]) / 2 - b * .05, (q[1] + tip[1]) / 2 - b * .02, ...q); c.closePath(); c.save(); c.shadowColor = 'rgba(0,0,0,.5)'; c.shadowBlur = 16 * k; c.shadowOffsetX = -3 * k; c.shadowOffsetY = 2 * k; c.fillStyle = '#b9b0a0'; c.fill(); c.restore(); c.clip(); ui.grain(tip[0] - 4, tip[1] - 4, b * 2, b * 2);
    const m = [(p[0] + q[0]) / 2, (p[1] + q[1]) / 2], g = c.createLinearGradient(...m, ...tip); g.addColorStop(0, 'rgba(20,12,4,.55)'); g.addColorStop(.35, 'rgba(255,250,238,.35)'); g.addColorStop(.6, 'rgba(20,12,4,.05)'); g.addColorStop(1, 'rgba(20,12,4,.28)'); c.fillStyle = g; c.fillRect(tip[0] - 4, tip[1] - 4, b * 2, b * 2); });
}
})();
