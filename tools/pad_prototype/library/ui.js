/* The library, part 2: draws the elements of the interface from the kit, in the measures of the game (src/Arcanum.Presentation/Pad: PadPageFrame, PadList, PadPicture).
   Units are those of 1920 x 1080. An element with an id is a place the focus can stand on and a finger can press. A scene gets one `ui` for each frame. */
(() => {
'use strict';
const PP = window.PadPrototype, clamp = (x, a = 0, b = 1) => x < a ? a : x > b ? b : x, mix = (a, b, p) => a + (b - a) * p;
const ease = q => { q = clamp(q); return 1 - (1 - q) ** 3; };

const M = PP.measures = {
  width: 1920, height: 1080, left: 96, inner: 1728, top: 208, bottom: 946,
  tabs: { y: 54, height: 56, text: 24, sign: 68, gap: 6, divider: 9, dividerShort: 12 }, parts: { y: 130 },
  prompt: { y: 978, height: 48, text: 22, gap: 12 }, row: { height: 60, gap: 8, text: 24, pad: 18, seat: 10 }, scroll: { gap: 12, width: 8 }, sign: 40, title: 34, pitch: 1.45, cell: 61, inside: 7      // inside: as far from the edge of a cell begins what is free of its frame
};
// Milliseconds. Calm: one change of brightness, nothing moves. Off: nothing at all. What a button does never waits for any of it.
PP.motion = { focus: 90, open: 140, close: 90, tab: 120, calm: 60, slide: 18, hold: 450, long: 1000, nudge: 420 };
PP.veil = 0.62;       // how dark a layer makes what lies under it, as the plates of dark glass let it through

const styles = () => PP.kit.style;
let letters = 0;      // the height from the top of a tall letter to the bottom of a hanging one, in parts of the em: a size of the game counts that height
const probe = PP.canvas(1, 1).getContext('2d');
// The letters of a writing that lies on paper: PP.faces (library/paper.js) names them, and `heavy` may be such a name instead of true. grow: how much larger they are than those of the interface at the same size, so that small letters are as high. What a font lacks comes from that of the interface.
PP.faces = {};
const face = (size, heavy) => { const f = PP.faces[heavy], z = size / (letters || 1); return f ? `${f.weight || 400} ${(z * (f.grow || 1)).toFixed(2)}px '${f.font}', Book, Georgia, serif` : `${heavy ? 750 : 500} ${z.toFixed(2)}px Book, Georgia, serif`; };
const kerning = heavy => PP.faces[heavy] && PP.faces[heavy].kerning || 'auto';
const measured = new Map();
const width = (s, size, heavy) => { const k = size + (heavy === true ? 'h' : heavy ? heavy + '\n' : '') + s; let w = measured.get(k); if (w === undefined) { probe.font = face(size, heavy); probe.fontVariantNumeric = 'lining-nums'; probe.fontKerning = kerning(heavy); w = probe.measureText(s).width; if (measured.size > 20000) measured.clear(); measured.set(k, w); } return w; };
PP.fontReady = () => { probe.font = '500 200px Book, Georgia, serif'; const d = probe.measureText('d'), p = probe.measureText('p'); letters = (d.actualBoundingBoxAscent + p.actualBoundingBoxDescent) / 200; measured.clear(); };

/* Lays the pieces of a picture beside each other on whole pixels of the canvas, as the game does (PadPartPieces, PadCanvas): a and b are the cuts in the picture across and down, u and v where they come to lie, in units.
   Two soft edges that meet inside a pixel would let the ground shine through between them. */
const whole = (c, x, y) => { const m = c.getTransform(); return m.b || m.c ? null : { m, x: q => Math.round(q * m.a + m.e), y: q => Math.round(q * m.d + m.f) }; };
PP.lay = (c, i, a, b, u, v) => {
  const P = whole(c), last = L => L.length - 1, X = P ? u.map(P.x) : u, Y = P ? v.map(P.y) : v; if (P && X[last(X)] === X[0]) X[last(X)]++; if (P && Y[last(Y)] === Y[0]) Y[last(Y)]++; c.save(); if (P) c.setTransform(1, 0, 0, 1, 0, 0);
  for (let m = 0; m < last(a); m++) for (let n = 0; n < last(b); n++) if (a[m + 1] > a[m] && b[n + 1] > b[n] && X[m + 1] > X[m] && Y[n + 1] > Y[n]) c.drawImage(i, a[m], b[n], a[m + 1] - a[m], b[n + 1] - b[n], X[m], Y[n], X[m + 1] - X[m], Y[n + 1] - Y[n]);
  c.restore();
};
/* The thin frames of the kit are laid by geometry, on whole pixels: the ground of the part without its own line, and round it a line as many whole pixels wide as `line` units come to, alike on all sides, so every row, place and cell has the same one at every size of the window.
   A picture drawn larger by a broken number shows its lines now over two pixels, now over three. [line, the pixels of the picture its own line takes, colour, strength, the sides]; the colours are the part's own. */
const ALL = 'tblr', HAIR = {
  wood: { row: [1.5, 4, '#c79a5c', .43, ALL], grey: [1.5, 4, '#a88a62', .24, ALL], hollow: [1.5, 3, '#b08a55', .68, ALL], cell: [.75, 3, '#8d6a38', .8, ALL], thing: [1.5, 4, '#b88f4e', 1, ALL], edge: [1.5, 0, '#bd9451', 1, ALL] },
  glass: { row: [1.1, 4, '#9a7740', .85, 'b'], grey: [1.1, 4, '#8d7c5c', .45, 'b'], hollow: [1.5, 3, '#a5834e', .65, ALL], cell: [.75, 3, '#6a5430', .8, ALL], thing: [1.5, 3, '#ac8141', 1, ALL], edge: [1.5, 0, '#b88e4c', 1, ALL] }
};
const thick = (units, k) => Math.max(1, Math.round(units * k));
// Lines along the inside of a box given in pixels; the context has no transform of its own here.
const sides = (c, X, Y, R, B, t, which = ALL) => { const q = [which.includes('t') ? t : 0, which.includes('b') ? t : 0]; if (q[0]) c.fillRect(X, Y, R - X, t); if (q[1]) c.fillRect(X, B - t, R - X, t); for (const [s, a] of [['l', X], ['r', R - t]]) if (which.includes(s)) c.fillRect(a, Y + q[0], t, B - Y - q[0] - q[1]); };
// Keeps what is drawn next inside of a box, or outside of it, parted on whole pixels.
const within = (c, x, y, w, h, outside) => { const P = whole(c), m = P && P.m, a = P ? P.x(x) : x, b = P ? P.y(y) : y; if (P) c.setTransform(1, 0, 0, 1, 0, 0); c.beginPath(); c.rect(a, b, (P ? P.x(x + w) : x + w) - a, (P ? P.y(y + h) : y + h) - b); if (outside) c.rect(-1e5, -1e5, 2e5, 2e5); if (P) c.setTransform(m); c.clip(outside ? 'evenodd' : 'nonzero'); };

// The same picture with little of its colour: what cannot be had now. Made once for each.
const paled = new WeakMap(); PP.pale = i => { let k = paled.get(i); if (!k) { k = PP.canvas(i.width, i.height); const c = k.getContext('2d'); c.drawImage(i, 0, 0); c.globalCompositeOperation = 'saturation'; c.globalAlpha = .75; c.fillStyle = '#808080'; c.fillRect(0, 0, k.width, k.height); c.globalAlpha = 1; c.globalCompositeOperation = 'destination-in'; c.drawImage(i, 0, 0); paled.set(i, k); } return k; };

class Ui {
  // `c` null: nothing is drawn, only the places are gathered (for the focus, and for the example at any moment)
  constructor(c, art, choice, run, now) { this.dry = !c; this.c = c || probe; this.art = art; this.choice = choice; this.theme = choice.theme; this.run = run; this.now = now; this.places = []; this.alpha = 1; this.above = []; this.level = null; this.size = choice.text || 1; }
  get style() { return this.choice; }
  role(name) { return PP.colour(this.theme, name); }
  paint(f) { if (this.dry) return; this.c.save(); f(this.c); this.c.restore(); }

  // ---- parts of the kit
  part(name, x, y, w, h, tint) {
    if (this.dry) return; const P = PP.kit.parts[name], i = this.art[this.theme + '.' + name], c = this.c; if (!P || !i) throw new Error('The kit has no part ' + name);
    const o = P.out, k = 2; let pic = i; if (tint) pic = this.tinted(name, i, tint);
    x -= o; y -= o; w += 2 * o; h += 2 * o;
    const W = whole(c), hair = W && !tint && HAIR[this.theme][name]; if (hair) { this.hair(name, P, pic, hair, W, W.x(x), W.y(y), W.x(x + w), W.y(y + h)); return; } if (name === 'divider' && W) { this.scored(W, x + w / 2, y, h); return; }
    const all = [[0, i.width], [0, i.height]]; if (P.stretch === 'fixed') { PP.lay(c, pic, ...all, [x, x + i.width / k], [y, y + i.height / k]); return; }
    if (P.stretch === 'fit') { PP.lay(c, pic, ...all, [x, x + w], [y, y + h]); return; }
    if (P.stretch === 'tile') { c.save(); within(c, x, y, w, h); const wide = i.width / k, high = i.height / k; for (let n = 0; n * high < h; n++) for (let a = x - (n * .375 % 1) * wide; a < x + w; a += wide) PP.lay(c, pic, ...all, [a, a + wide], [y + n * high, y + (n + 1) * high]); c.restore(); return; }      // like bricks, each row moved along, as the game lays them (PadPartPieces)
    const cut = (Array.isArray(P.cut) ? P.cut : [P.cut, P.cut, P.cut, P.cut]).map(q => q + o), fitX = Math.min(1, w / (cut[0] + cut[2] || 1)), three = P.stretch === 'three';
    const a = [0, cut[0] * k, i.width - cut[2] * k, i.width], u = [x, x + cut[0] * fitX, x + w - cut[2] * fitX, x + w], fitY = three ? 1 : Math.min(1, h / (cut[1] + cut[3] || 1));
    const b = three ? [0, i.height] : [0, cut[1] * k, i.height - cut[3] * k, i.height], v = three ? [y, y + h] : [y, y + cut[1] * fitY, y + h - cut[3] * fitY, y + h];
    // On whole pixels a corner has the same size wherever the part stands, as in the game (PadPartPieces), so its moulding looks the same in every row.
    if (W) { const px = q => Math.round(q * W.m.a), X = W.x(x + o) - px(o), R = W.x(x + w - o) + px(o), Y = W.y(y + o) - px(o), B = three ? Y + px(h) : W.y(y + h - o) + px(o); let l = px(cut[0] * fitX), r = px(cut[2] * fitX), t = px(cut[1] * fitY), d = px(cut[3] * fitY); l = Math.min(l, R - X); r = Math.min(r, R - X - l); t = Math.min(t, B - Y); d = Math.min(d, B - Y - t); c.save(); c.setTransform(1, 0, 0, 1, 0, 0); PP.lay(c, pic, a, b, [X, X + l, R - r, R], three ? [Y, B] : [Y, Y + t, B - d, B]); c.restore(); return; }
    PP.lay(c, pic, a, b, u, v);
  }
  hair(name, P, i, [units, own, colour, force, which], W, X, Y, R, B) {
    const c = this.c, k = W.m.a, t = thick(units, k); if (R - X < 3 * t || B - Y < 3 * t) return; c.save(); c.setTransform(1, 0, 0, 1, 0, 0);
    if (own) { const at = s => which.includes(s), cut = P.stretch === 'fit' ? 0 : P.cut, one = (size, from, to, a, b) => { const s = a ? own : 0, e = size - (b ? own : 0), F = from + (a ? t : 0), T = to - (b ? t : 0), q = Math.min(Math.round(cut * k), (to - from) >> 1); return cut ? [[s, cut * 2, size - cut * 2, e], [F, from + q, to - q, T]] : [[s, e], [F, T]]; }, [a, u] = one(i.width, X, R, at('l'), at('r')), [b, v] = one(i.height, Y, B, at('t'), at('b')); PP.lay(c, i, a, b, u, v); }
    if (force < 1 && /^(hollow|cell)$/.test(name)) { c.fillStyle = '#080808'; sides(c, X, Y, R, B, t, which); }      // these let nothing through: what lies under them would make their lines uneven
    c.globalAlpha *= force; c.fillStyle = colour; sides(c, X, Y, R, B, t, which); c.restore();
  }
  // The line between two tabs: its ends run out, and in wood it is scored beside its light edge.
  scored(W, x, y, h) { this.paint(c => { const t = thick(1.2, W.m.a), X = W.x(x), Y = W.y(y), B = W.y(y + h), wood = this.theme === 'wood', line = (a, col) => { const g = c.createLinearGradient(0, Y, 0, B), q = Math.min(.5, 8 / h); g.addColorStop(0, col + '00'); g.addColorStop(q, col); g.addColorStop(1 - q, col); g.addColorStop(1, col + '00'); c.fillStyle = g; c.fillRect(a, Y, t, B - Y); }; c.setTransform(1, 0, 0, 1, 0, 0); if (wood) { const q = c.globalAlpha; c.globalAlpha = q * .7; line(X - t, '#050201'); c.globalAlpha = q; } c.globalAlpha *= .9; line(X, wood ? '#a9803f' : '#86683a'); }); }
  // A frame of our own on whole pixels, inside of its box.
  outline(x, y, w, h, role, units = 1.5) { this.paint(c => { const W = whole(c); if (!W) return; c.setTransform(1, 0, 0, 1, 0, 0); c.fillStyle = this.role(role); sides(c, W.x(x), W.y(y), W.x(x + w), W.y(y + h), thick(units, W.m.a)); }); }
  tinted(name, i, tint) {
    const id = this.theme + name + tint; let t = Ui.tints.get(id);
    if (!t) { Ui.tints.set(id, t = PP.canvas(i.width, i.height)); const x = t.getContext('2d'); x.drawImage(i, 0, 0); x.globalCompositeOperation = 'multiply'; x.fillStyle = tint; x.fillRect(0, 0, t.width, t.height); x.globalCompositeOperation = 'destination-in'; x.drawImage(i, 0, 0); } return t;
  }
  // A kind with its state as the game's style files name it: row, row.focus, row.grey, plate.marked ... A state the style lacks falls back to the plain kind.
  dress(kind, x, y, w, h, tint) { const L = styles()[kind] || styles()[kind.replace(/\.grey$/, '')] || styles()[kind.split('.')[0]]; if (!L) throw new Error('The style has no ' + kind); for (const q of L) { const { part, inset = 0 } = typeof q === 'string' ? { part: q } : q; this.part(part, x + inset, y + inset, w - 2 * inset, h - 2 * inset, tint); } }

  /* What lies over everything else of its layer, drawn when the rest is done: `rank` puts them in order. The frame of the focus and of what is marked reaches beyond its element; that part comes last, or a neighbour that is drawn later would cover it. */
  over(rank, f) { if (!this.dry) this.above.push({ rank, f, m: this.c.getTransform(), alpha: this.c.globalAlpha, size: this.size }); }
  raise() { const L = this.above; this.above = []; for (const q of L.sort((a, b) => a.rank - b.rank)) this.paint(c => { const z = this.size; this.size = q.size; c.setTransform(q.m); c.globalAlpha = q.alpha; q.f(c); this.size = z; }); }
  // box: the element; the frame may stand a little beside it while it slides.
  framed(box, rank, draw) { this.paint(c => { within(c, box.x, box.y, box.w, box.h); draw(); }); this.over(rank, c => { within(c, box.x, box.y, box.w, box.h, true); draw(); }); }

  // ---- words. Sizes are those of the game at 100 %; the page's choice of text makes them larger
  wide(s, size = M.row.text, heavy = false) { return width(String(s), size * this.size, heavy); }
  short(s, w, size, heavy) { s = String(s); if (this.wide(s, size, heavy) <= w) return s; while (s && this.wide(s.trimEnd() + '\u2026', size, heavy) > w) s = s.slice(0, -1); return s.trimEnd() + '\u2026'; }
  wrap(s, w, size = M.row.text, heavy = false) { const out = []; for (const p of String(s).split('\n')) { let line = ''; for (const word of p.split(' ')) { const more = line ? line + ' ' + word : word; if (line && this.wide(more, size, heavy) > w) { out.push(line); line = word; } else line = more; } out.push(line); } return out; }
  line(size = M.row.text) { return size * this.size * M.pitch; }      // how high one line of a text is
  // `y` is the middle of the line. align: left, center, right. w: the width it must keep to (cut with an ellipsis).
  text(s, x, y, { size = M.row.text, role = 'text', heavy = false, align = 'left', w = 0, strike = false } = {}) {
    if (w) s = this.short(s, w, size, heavy); if (PP.log) PP.log.push({ s: String(s), x: align === 'right' ? x - this.wide(s, size, heavy) : align === 'center' ? x - this.wide(s, size, heavy) / 2 : x, y, w: this.wide(s, size, heavy), size, role, face: PP.faces[heavy] ? heavy : '', layer: this.level && this.level.name }); if (this.dry) return; const c = this.c, z = size * this.size;
    c.font = face(z, heavy); c.fontVariantNumeric = 'lining-nums'; c.fontKerning = kerning(heavy); c.textAlign = align; c.textBaseline = 'alphabetic'; c.fillStyle = this.role(role); c.fillText(s, x, y + z * .33 / (letters || 1));
    if (strike) { const q = this.wide(s, size, heavy), a = align === 'right' ? x - q : align === 'center' ? x - q / 2 : x; c.fillRect(a, y, q, 2); }
  }
  // Lines under each other from the top `y`; gives back where the next thing can stand. most: how many lines are shown.
  lines(s, x, y, w, { size = M.row.text, most = 99, ...rest } = {}) { let L = this.wrap(s, w, size, rest.heavy); if (L.length > most) { L = L.slice(0, most); L[most - 1] = this.short(L[most - 1] + ' \u2026', w, size, rest.heavy); } const p = size * this.size * M.pitch; L.forEach((q, i) => this.text(q, x, y + p * (i + .5), { size, ...rest })); return y + p * L.length; }

  // ---- plates and grounds
  page() { this.part('page', 0, -60, M.width, M.height + 120); }
  // The world behind a menu or a talk: a simple ground, darker by `dark`.
  world(dark = 0) { this.paint(c => { c.drawImage(PP.world(), 0, -60, M.width, M.height + 120); if (dark) { c.globalAlpha = dark; c.fillStyle = '#000'; c.fillRect(0, -60, M.width, M.height + 120); } }); }
  panel(x, y, w, h, title) { this.dress(Math.min(w, h) < PP.kit.panelFrom ? 'plate' : 'panel', x, y, w, h); if (title) this.text(title, x + 30, y + 44, { size: M.title, heavy: true, role: 'title', w: w - 60 }); }
  plate(x, y, w, h, { off = false, marked = false } = {}) { this.dress('plate' + (marked ? '.marked' : off ? '.grey' : ''), x, y, w, h); }
  rule(x, y, w) { this.paint(c => { c.globalAlpha = .6; c.fillStyle = this.role('frame'); const W = whole(c); if (!W) { c.fillRect(x, y, w, 1.5); return; } c.setTransform(1, 0, 0, 1, 0, 0); c.fillRect(W.x(x), W.y(y), W.x(x + w) - W.x(x), thick(1.5, W.m.a)); }); }
  divider(x, y, h) { this.dress('divider', x, y, M.tabs.divider, h); }

  // ---- places. on: where the focus stands on this layer; top: whether the layer has the hand
  place(id, x, y, w, h, more = {}) { const L = this.level; this.places.push({ id, x, y, w, h, layer: L ? L.name : null, ...more }); return { on: !!L && L.focus === id, top: !!L && L.top }; }
  // How far the focus has come to this place: 1 is there. Calm and Off are there at once.
  arrival() { const L = this.level; return this.choice.motion === 'full' && L ? ease((this.now - L.since) / PP.motion.focus) : 1; }
  // The frame of the focus slides the last steps from the place it left.
  focusAt(x, y, w, h, kind) {
    const L = this.level, q = this.arrival(), from = q < 1 && L.from, near = from && Math.hypot(from.x - x, from.y - y) < 400 ? 1 - q : 0, s = PP.motion.slide, d = from ? Math.hypot(from.x - x, from.y - y) || 1 : 1;
    const draw = () => this.dress(kind, x + near * (from ? (from.x - x) / d * s : 0), y + near * (from ? (from.y - y) / d * s : 0), w, h);
    if (styles()[kind].some(q => PP.kit.parts[q.part || q].out)) this.framed({ x, y, w, h }, 1, draw); else draw();      // the band of an answer has nothing beyond its place
  }

  // ---- elements
  /* A row of a list or a menu. off: cannot be done now; marked: chosen while the focus is elsewhere; right: words at the right end; button: its sign at the left; held: 0 to 1, how long its button is held;
     draw(x, y, w, h): what stands in it instead of the words; press: what A or a finger does here, else the scene is asked. */
  row(id, x, y, w, label, { h = M.row.height, off = false, marked = false, right = '', button = '', held = 0, center = false, role, strike = false, size = M.row.text, draw = null, ...more } = {}) {
    const { on, top } = this.place(id, x, y, w, h, { off, ...more }), focus = on && top, grey = off ? '.grey' : '', p = M.row.pad;
    if (focus) { this.dress('row' + grey, x, y, w, h); this.focusAt(x, y, w, h, 'row.focus' + grey); } else if (on || marked) this.framed({ x, y, w, h }, 0, () => this.dress(on ? 'row.held' : 'row.marked', x, y, w, h)); else this.dress('row' + grey, x, y, w, h);
    if (held > 0) this.part('held', x, y, Math.max(30, w * clamp(held)), h);
    const ink = role || (focus ? off ? 'onDull' : 'onFocus' : off ? 'off' : 'text'), heavy = focus || marked, a = button ? x + 10 + this.sign(button, x + 10, y + h / 2, { off }) + 12 : x + p, r = right ? this.wide(right, size, heavy) + 24 : 0;
    if (draw) draw({ x, y, w, h, role: ink, heavy }); else this.text(label, center ? x + w / 2 : a, y + h / 2, { size, role: ink, heavy, strike, align: center ? 'center' : 'left', w: x + w - a - p - r });
    if (right) this.text(right, x + w - p, y + h / 2, { size, role: ink === 'off' ? 'quiet' : ink, heavy, align: 'right' }); return focus;
  }
  /* Where the picture or the sign at the head of a row stands: the same gap at the top, at the bottom and at the left, in whole pixels, and wholly inside of the inner line of the focus, which ends 6 units within the row; so it stays where it is when the focus comes and goes.
     b: the row; most: how high it may be at the most. Gives its box and `name`, where the words behind it begin; w: a picture that is wider than high. */
  seat({ x, y, h }, { most = 64, w = 0 } = {}) {
    const W = whole(this.c), gap = Math.max(M.row.seat, (h - most) / 2); if (!W) return { x: x + gap, y: y + gap, d: h - 2 * gap, name: x + gap + (w || h - 2 * gap) + 12 };
    const k = W.m.a, t = W.y(y), g = Math.round(gap * k), d = (W.y(y + h) - t - 2 * g) / k, X = (W.x(x) + g - W.m.e) / k; return { x: X, y: (t + g - W.m.f) / W.m.d, d, name: x + gap + (w || h - 2 * gap) + 12 };
  }
  /* Rows under each other in a box, as many as fit whole; the focus takes the list along. items: [{ id, label, ... }], the rest as for a row, and where it is not as the others: h its height, dx how far it is moved in. An empty list says `empty` in one row that takes the focus. */
  list(name, x, y, w, h, items, { empty = 'Nothing here', pitch = M.row.height + M.row.gap, ...rest } = {}) {
    if (!items.length) items = [{ id: 'nothing', label: empty, off: true }]; const rowH = pitch - M.row.gap, G = M.row.gap, high = items.map(q => (q.h || rowH) + G), from = high.reduce((a, q) => [...a, a[a.length - 1] + q], [0]), fits = t => { let n = t; while (n < items.length && from[n + 1] - from[t] <= h + G + .01) n++; return Math.max(1, n - t); }, ids = items.map(i => name + ' ' + i.id), L = this.level, K = this.run.lists, last = (t => { while (t > 0 && from[items.length] - from[t - 1] <= h + G + .01) t--; return t; })(items.length - 1);
    const now = L ? ids.indexOf(L.focus) : -1; let { top = 0, chosen = null } = K[name] || {}; if (now >= 0) chosen = ids[now]; const at = ids.indexOf(chosen); top = clamp(top, 0, last); if (at >= 0) { top = Math.min(top, at); while (top < at && at >= top + fits(top)) top++; } const shown = fits(top); K[name] = { top, chosen };
    items.forEach((q, i) => { const yy = y + from[i] - from[top], { id, label, dx = 0, ...more } = q; if (i >= top && i < top + shown) this.row(ids[i], x + dx, yy, w - dx, label, { h: rowH, marked: now < 0 && ids[i] === chosen, list: name, ...rest, ...more }); else this.place(ids[i], x + dx, yy, w - dx, q.h || rowH, { off: more.off, list: name, hidden: true, aside: more.aside, press: more.press }); });
    if (last) this.scroll(x + w + M.scroll.gap, y, from[top + shown] - from[top] - G, from[top] / from[items.length], (from[top + shown] - from[top]) / from[items.length]);
    return { top, shown, chosen: at >= 0 ? items[at] : null };
  }
  scroll(x, y, h, from, part) { this.dress('scroll', x, y, M.scroll.width, h); this.dress('scroll.thumb', x, y + h * from, M.scroll.width, Math.max(12, h * part)); }
  /* Names in one line with a button at each end; a thin line between two of them, none beside the chosen one. Fingers press them; the focus does not go there. press(i): what a finger on a name does. */
  strip(names, chosen, y, before, after, press, left = M.left, inner = M.inner) {      // left, inner: where it begins and how wide it is, when it stands in a panel
    const S = M.tabs, z = this.size, room = inner - 2 * S.sign, wide = n => this.wide(n, S.text, true) + 2 * M.row.pad, sum = L => L.reduce((a, n) => a + wide(n), S.gap * (L.length + 1)), mid = y + S.height / 2, sign = (b, at) => { this.place('button ' + b + ' ' + y, at, y, S.sign, S.height, { aside: true, button: b }); this.sign(b, at + (S.sign - this.signWidth(b)) / 2, mid); };
    // Names too long for the line get smaller, down to three quarters; then only those around the chosen one are shown, and dots where more follow.
    const least = Math.max(1, z * .75); while (this.size > least && sum(names) > room) this.size = Math.max(least, this.size - .02); let from = 0, to = names.length; const cut = sum(names) > room;
    if (cut) { from = Math.max(0, chosen); to = from + 1; for (let more = true; more;) { more = false; if (to < names.length && sum(names.slice(from, to + 1)) <= room - 60) { to++; more = true; } if (from > 0 && sum(names.slice(from - 1, to)) <= room - 60) { from--; more = true; } } }
    let x = left + S.sign + S.gap; const edge = cut ? 30 : 0, shown = names.slice(from, to), free = Math.max(0, room - 2 * edge - sum(shown)) / shown.length; sign(before, left); if (from > 0) this.text('\u2026', x + edge / 2, mid, { size: S.text, role: 'quiet', align: 'center' }); x += edge;
    shown.forEach((n, k) => { const i = from + k, w = Math.min(wide(n), room - 2 * edge - 2 * S.gap) + free, here = i === chosen; this.place('tab ' + y + ' ' + i, x, y, w, S.height, { aside: true, press: () => press && press(i) }); if (here) this.dress('tab', x, y, w, S.height); this.text(n, x + w / 2, mid, { size: S.text, heavy: here, role: here ? 'bright' : 'quiet', align: 'center', w: w - 8 });
      if (k < shown.length - 1 && !here && i + 1 !== chosen) this.divider(x + w + S.gap / 2 - S.divider / 2, y + S.dividerShort, S.height - 2 * S.dividerShort); x += w + S.gap; });
    if (to < names.length) this.text('\u2026', x + edge / 2, mid, { size: S.text, role: 'quiet', align: 'center' }); this.size = z; sign(after, left + inner - S.sign);
  }
  // The six pages of the interface on LB and RB. `id`: the scene that is open; the others open by themselves.
  tabs(id) { const P = PP.pages; this.strip(P.map(p => p.title), P.findIndex(p => p.scene === id), M.tabs.y, 'LB', 'RB', i => this.run.turn(i)); }
  // The parts of a page on LT and RT. The scene hears `LT` and `RT`; a finger on a name is press(i).
  parts(names, chosen, press) { this.strip(names, chosen, M.parts.y, 'LT', 'RT', press); }
  signWidth(b) { return /^(D|[ABXY]$|View$|Menu$)/.test(b) ? M.sign : Math.max(56, this.wide(b, M.prompt.text, true) + 20); }
  // The sign of a button: A B X Y LB RB LT RT LS RS View Menu, and D, Dup, Ddown, Dleft, Dright for the cross. Gives back its width.
  sign(b, x, middle, { off = false } = {}) {
    const w = this.signWidth(b), y = middle - M.sign / 2, grey = off ? '.grey' : ''; if (/^D/.test(b)) { this.dress('sign.pad' + (b.length > 1 ? '.' + b.slice(1) : '') + grey, x, y, M.sign, M.sign); return w; } this.dress('sign' + grey, x, y, w, M.sign);
    if (b === 'View' || b === 'Menu') this.paint(c => { const a = x + w / 2; c.strokeStyle = this.role(off ? 'off' : 'signText'); c.lineWidth = 3; c.beginPath(); if (b === 'Menu') for (const q of [-7, 0, 7]) { c.moveTo(a - 9, middle + q); c.lineTo(a + 9, middle + q); } else { c.rect(a - 10, middle - 8, 14, 11); c.moveTo(a - 4, middle + 8); c.lineTo(a + 10, middle + 8); c.lineTo(a + 10, middle - 3); } c.stroke(); });
    else { const z = this.size; this.size = 1; this.text(b, x + w / 2, middle, { size: M.prompt.text, heavy: true, role: off ? 'off' : 'signText', align: 'center' }); this.size = z; } return w;
  }
  /* The line of prompts at the lower right: [['A', 'Use'], ['X', 'Sort', { held: 0.4 }], ['B', 'Back', { off: true }]]. hold: the words are what the button does when it is held; lit: 0 to 1, how bright it is for a moment, when it was pressed short where it has to be held (ui.nudged()). A finger on one is its button. Words too long for the line get smaller, down to the size at 100 %. room: how wide the line may be. */
  prompts(list, room = M.inner) {
    const P = M.prompt, z = this.size, sum = () => list.map(([b, s]) => 4 + this.signWidth(b) + 8 + this.wide(s, P.text) + 16); let w = sum(); while (this.size > 1 && w.reduce((a, b) => a + b + P.gap, -P.gap) > room) { this.size = Math.max(1, this.size - .02); w = sum(); }
    let x = M.left + M.inner - w.reduce((a, b) => a + b + P.gap, -P.gap); const from = x;
    list.forEach(([b, s, { off = false, held = 0, hold = false, lit = 0 } = {}], i) => { this.place('prompt ' + b + (hold ? ' held' : ''), x, P.y, w[i], P.height, { aside: true, button: b, hold }); this.dress('prompt', x, P.y, w[i], P.height); if (lit > 0) this.paint(c => { c.globalAlpha *= lit; this.part('prompt.held', x, P.y, w[i], P.height); }); if (held > 0) this.part('prompt.held', x, P.y, Math.max(48, w[i] * clamp(held)), P.height); const q = this.sign(b, x + 4, P.y + P.height / 2, { off }); this.text(s, x + 4 + q + 8, P.y + P.height / 2, { size: P.text, role: off ? 'off' : 'text' }); x += w[i] + P.gap; });
    this.size = z; return from;
  }
  // What a page tells beside the prompts for a while: run.tell(text) or ui.run.tell. Called by the library after the drawing of a scene.
  notice(s, right) { const w = Math.min(this.wide(s, M.prompt.text) + 36, right - M.left - M.prompt.gap); if (w < 120) return; this.dress('notice', M.left, M.prompt.y, w, M.prompt.height); this.text(s, M.left + 18, M.prompt.y + M.prompt.height / 2, { size: M.prompt.text, w: w - 36 }); }
  // A lying bar: a bed and what fills it, 0 to 1. Health and fatigue have the rows of their own colours; any other role fills the bed of the kit.
  bar(x, y, w, part, role, h = 8) {
    const rows = PP.bars[role], q = w * clamp(part); if (!rows) { this.part('trough', x, y, w, h); if (q > 0) this.part('fill', x, y, q, h, this.role(role)); return; }
    this.paint(c => { const W = whole(c); if (W) { const t = thick(1, W.m.a), X = W.x(x), Y = W.y(y), R = W.x(x + w), B = Y + Math.max(2, Math.round(h * W.m.a)), E = X + Math.round((R - X) * clamp(part)), bands = (L, to) => L.forEach((col, i) => { c.fillStyle = col; const a = Y + Math.round((B - Y) * i / L.length); c.fillRect(X, a, to - X, B - a); }); c.setTransform(1, 0, 0, 1, 0, 0); c.save(); c.globalAlpha *= .7; c.fillStyle = this.role('frame'); sides(c, X - t, Y - t, R + t, B + t, t); c.restore(); bands(rows.trough, R); if (E > X) bands(rows.rows, E); return; }
      const lay = (L, n) => L.forEach((col, i) => { c.fillStyle = col; c.fillRect(x, y + h * i / L.length, n, h / L.length + .3); }); c.fillStyle = this.role('frame'); c.globalAlpha = .7; c.fillRect(x - 1, y - 1, w + 2, h + 2); c.globalAlpha = 1; lay(rows.trough, w); if (q > 0) lay(rows.rows, q); });
  }
  // A small lock: a place that is closed. h: its height, x and y its middle.
  lock(x, y, h = 30, role = 'quiet') { this.paint(c => { const w = h * .74, top = y - h / 2, body = top + h * .44; c.strokeStyle = c.fillStyle = this.role(role); c.lineWidth = h * .11; c.beginPath(); c.moveTo(x - w * .29, body); c.lineTo(x - w * .29, top + w * .29 + h * .06); c.arc(x, top + w * .29 + h * .06, w * .29, Math.PI, 0); c.lineTo(x + w * .29, body); c.stroke(); c.beginPath(); c.roundRect(x - w / 2, body, w, h * .56, h * .07); c.arc(x, body + h * .22, h * .075, 0, 7, true); c.rect(x - h * .035, body + h * .24, h * .07, h * .17); c.fill('evenodd'); }); }
  // A lamp that is on or off: a choice, a switch.
  lamp(x, y, on = true, w = 20, h = 30) { this.paint(c => c.drawImage(this.art[this.theme + (on ? '.lamp' : '.lamp.off')], x, y, w, h)); }
  // A point of a turn, round glass of the width d. state: left, plan (what will be taken), short (what it lacks), off (spent or not there).
  bead(x, y, state = 'left', d = 24) { this.paint(c => { const A = n => this.art[this.theme + '.bead.' + n], halo = A(state + '.halo'); c.drawImage(A(state), x, y, d, d); if (halo) { c.save(); c.globalCompositeOperation = 'lighter'; c.globalAlpha *= .5; c.drawImage(halo, x - d / 2, y - d / 2, 2 * d, 2 * d); c.restore(); } }); }
  /* A thing in its cells. name stands in for its picture; picture: one of the scene's pictures. taken: in hand over cells that are taken; head: what stays free above the picture; faint: the picture of what only could lie there; natural: the units of one pixel of the picture at its own size, which it does not exceed. */
  thing(id, x, y, w, h, name, { count = 0, off = false, marked = false, taken = false, picture = null, head = 0, faint = false, natural = Infinity, ...more } = {}) {
    const { on, top } = this.place(id, x, y, w, h, { off, ...more }), focus = on && top, grey = off || faint ? '.grey' : ''; this.dress('thing' + grey, x, y, w, h); if (!grey) this.well(x, y, w, h); if (taken) this.framed({ x, y, w, h }, 1, () => this.part('focus.taken', x, y, w, h)); else if (focus) this.focusAt(x, y, w, h, off ? 'row.focus.grey' : 'thing.focus'); else if (on || marked) this.framed({ x, y, w, h }, 0, () => this.dress('thing.marked', x, y, w, h));
    const i = picture && this.art[picture]; if (i) this.paint(c => { const k = Math.min(natural, (w - 8) / i.width, (h - 8 - head) / i.height); c.globalAlpha *= faint ? focus ? .9 : .6 : off ? .5 : 1; c.drawImage(off ? PP.pale(i) : i, x + (w - i.width * k) / 2, y + head + (h - head - i.height * k) / 2, i.width * k, i.height * k); }); else if (name) { const L = this.wrap(name, w - 12, 18).slice(0, Math.max(1, Math.floor(h / 24))); L.forEach((s, n) => this.text(s, x + w / 2, y + h / 2 + (n - (L.length - 1) / 2) * 22 * this.size, { size: 18, align: 'center', w: w - 8, heavy: focus, role: off ? 'off' : focus ? 'onFocus' : 'text' })); }
    if (count > 1) this.count(count, x, y, w, h, { off }); return focus;
  }
  // How many there are, at the lower right of a cell or a slot: inside the inner edge of the frame, also of that of the focus. It gets smaller where the cell is too narrow for it.
  count(n, x, y, w, h, { off = false } = {}) { const z = this.size, I = M.inside; while (this.size > .5 && this.wide(n, 20, true) + 10 > w - 2 * I) this.size -= .05; const q = this.wide(n, 20, true) + 10, high = 20 * this.size + 6; this.paint(c => { c.globalAlpha *= .78; c.fillStyle = this.role('well'); c.fillRect(x + w - I - q, y + h - I - high, q, high); }); this.text(n, x + w - I - 5, y + h - I - high / 2, { size: 20, heavy: true, align: 'right', role: off ? 'off' : 'text' }); this.size = z; }
  // The ground under what lies in cells, the same in both themes, on whole pixels inside of the line round it; lines: how strong the lines between the cells are.
  well(x, y, w, h, line = 1.5) { this.paint(c => { const P = whole(c), q = P ? thick(line, P.m.a) : line, a = P ? P.x(x) : x, b = P ? P.y(y) : y, r = P ? P.x(x + w) : x + w, d = P ? P.y(y + h) : y + h; if (P) c.setTransform(1, 0, 0, 1, 0, 0); c.fillStyle = this.role('well'); c.fillRect(a + q, b + q, r - a - 2 * q, d - b - 2 * q); }); }
  cell(x, y, side = M.cell, lines = 1) { this.paint(c => { c.globalAlpha *= lines; this.part('cell', x, y, side, side); }); this.well(x, y, side, side, HAIR.wood.cell[0]); }
  grid(x, y, columns, rows, side = M.cell) { for (let a = 0; a < columns; a++) for (let b = 0; b < rows; b++) this.cell(x + a * side, y + b * side, side); this.part('edge', x, y, columns * side, rows * side); }

  /* What belongs to one layer: a page, a menu over it, a question. It is drawn while the layer is open and fades for a moment after it was closed; only the uppermost takes the hand. p: 0 to 1, how far it is open. */
  layer(name, draw) {
    const L = this.run.layers, i = L.findIndex(l => l.name === name), left = this.run.left, gone = i < 0 && left && left.name === name ? left : null, mode = this.choice.motion, D = PP.motion; if (i < 0 && !gone) return;
    const q = i >= 0 ? (mode === 'off' ? 1 : clamp((this.now - L[i].opened) / (mode === 'calm' ? D.calm : D.open))) : mode === 'off' ? 0 : 1 - clamp((this.now - gone.closed) / (mode === 'calm' ? D.calm : D.close)); if (gone && q <= 0) return;
    const keep = this.level, places = this.places, above = this.above; this.above = []; this.level = { ...(i >= 0 ? L[i] : gone), top: i >= 0 && i === L.length - 1 }; if (gone) this.places = [];
    const p = mode === 'full' ? ease(q) : 1, seen = mode === 'off' ? 1 : mix(i >= 0 ? .5 : 0, 1, q);      // half there on the first frame, so it can be read at once
    if (i > 0 || gone) this.paint(c => { c.globalAlpha = PP.veil * q; c.fillStyle = '#000'; c.fillRect(0, -60, M.width, M.height + 120); });
    this.paint(c => { c.globalAlpha *= seen; if (p < 1 && i > 0) c.translate(0, (1 - p) * D.slide); draw(p); this.raise(); }); if (this.dry) draw(1); this.above = above; this.places = places; this.level = keep;
  }
  // 0 to 1 since the scene called run.changed(name), for its own short movements (a page turned, a thing laid down); 1 in Calm and Off.
  since(name, ms = PP.motion.tab) { const t = this.run.changes[name]; return t === undefined || this.choice.motion !== 'full' ? 1 : ease((this.now - t) / ms); }
  // Draws what came by a change (a part turned to) as it slides in from the side: by 1 from the right, by -1 from the left. Places stand where they will be, at once.
  slide(name, by, draw) { const q = this.since(name); if (this.dry || q >= 1) { draw(); return; } this.paint(c => { c.globalAlpha *= mix(.4, 1, q); c.translate((1 - q) * by * PP.motion.slide * 2, 0); draw(); }); }
  // One line that gets smaller, down to the size at 100 %, before it is cut: names that must be read whole.
  whole(s, x, y, w, more = {}) { const z = this.size; while (this.size > 1 && this.wide(s, more.size, more.heavy) > w) this.size = Math.max(1, this.size - .05); this.text(s, x, y, { ...more, w }); this.size = z; }
  // A name in a row (what `draw` of a row gets): smaller before it is cut, and in two lines where the focus is.
  full(s, b, w, role = b.role) {
    const z = this.size; this.size = 1; const L = b.heavy && this.wide(s, 24, true) > w ? this.wrap(s, w, 22, true).slice(0, 2) : null; if (L) L.forEach((l, i) => this.text(l, b.x + 18, b.y + b.h / 2 + (i - (L.length - 1) / 2) * 25, { size: 22, role, heavy: true, w })); this.size = z; if (!L) this.whole(s, b.x + 18, b.y + b.h / 2, w, { role, heavy: b.heavy });
  }
  // Draws in the largest size of the text, from the chosen one down to `least`, in which it is no higher than `h`. draw gives back its height; so does this.
  fitted(h, draw, least = 1) { const z = this.size, dry = this.dry, log = PP.log, places = this.places; this.dry = true; PP.log = null; this.places = []; while (draw() > h && this.size > least) this.size = Math.max(least, this.size - .05); this.dry = dry; PP.log = log; this.places = places; const used = draw(); this.size = z; return used; }
  // For a moment after run.changed('nudge'): a button that wants to be held was only pressed. Calm and Off light up evenly.
  nudged() { const t = this.run.changes.nudge, q = t === undefined ? 1 : (this.now - t) / PP.motion.nudge; return q >= 1 ? 0 : this.choice.motion === 'full' ? 1 - q * q : .8; }
  // 0 to 1 while the button is held down.
  held(button) { const t = this.run.down[button]; return t === undefined || this.run.home[button] !== this.run.top ? 0 : clamp((this.now - t) / this.run.long(button)); }
}
Ui.tints = new Map();
PP.Ui = Ui;

let world = null;
PP.world = () => {
  if (world) return world; world = PP.canvas(1920, 1200); const c = world.getContext('2d'); let seed = 7081; const r = () => (seed = seed * 16807 % 2147483647) / 2147483647; c.fillStyle = '#23261f'; c.fillRect(0, 0, 1920, 1200);
  for (let u = -4; u < 36; u++) for (let v = -16; v < 24; v++) { const x = (u + v) * 60, y = (u - v) * 30 + 300, l = 40 + r() * 9 | 0; c.fillStyle = `rgb(${l + 9},${l + 6},${l - 6})`; c.beginPath(); c.moveTo(x - 60, y); c.lineTo(x, y - 30); c.lineTo(x + 60, y); c.lineTo(x, y + 30); c.fill(); } return world;
};
})();
