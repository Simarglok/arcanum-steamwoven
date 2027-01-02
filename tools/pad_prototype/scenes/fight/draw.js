/* Draws a snapshot of the fight (turn.js) in the chosen styles at a moment. It decides no rule and owns no number: those are in marks.js.
   Order: ground, marks of the ground, bodies and leaves by their foot, marks above them, plates, edges of the screen. */
(() => {
'use strict';
const T = window.FIGHT_MARKS, S = window.FightScene, { pos, key, cellOf } = S;
const VIEW = { w: 1280, h: 720, top: 40 };                     // the part of the 1280 x 800 frame a 16:9 screen shows
const clamp = x => x < 0 ? 0 : x > 1 ? 1 : x, mix = (a, b, p) => a + (b - a) * p, TAU = Math.PI * 2;
function bezier([x1, y1, x2, y2]) {
  const f = (a, b, t) => 3 * a * t * (1 - t) ** 2 + 3 * b * t * t * (1 - t) + t ** 3, table = [];
  for (let i = 0; i <= 64; i++) table.push([f(x1, x2, i / 64), f(y1, y2, i / 64)]);
  return x => { if (x <= 0) return 0; if (x >= 1) return 1; let i = 1; while (table[i][0] < x) i++; const [a, b] = table[i - 1], [c, d] = table[i]; return b + (d - b) * (x - a) / (c - a || 1); };
}
const ease = Object.fromEntries(Object.entries(T.motion.easing).map(([k, v]) => [k, bezier(v)]));
const canvas = (w, h) => { const c = document.createElement('canvas'); c.width = Math.max(1, Math.round(w)); c.height = Math.max(1, Math.round(h)); return c; };
const P = new Map(), path = d => { let p = P.get(d); if (!p) P.set(d, p = new Path2D(d)); return p; };
const rgba = (hex, a) => { const n = parseInt(hex.slice(1), 16); return `rgba(${n >> 16},${n >> 8 & 255},${n & 255},${a})`; };
const num = s => parseInt(s, 10), finish = s => /[abc]$/.test(s) ? s.slice(-1) : null;

class Draw {
  constructor(art) { this.art = art; this.size = 0; this.cache = new Map(); this.log = null; this.groundRuns = 0; }
  fit(w) {
    if (this.size === w) return;
    this.size = w; this.k = w / VIEW.w; const h = Math.round(w * VIEW.h / VIEW.w);
    this.G = canvas(w, h); this.L = canvas(w, h); this.B = canvas(w / 4, h / 4); this.X = canvas(w, h);
    this.wear = canvas(w, h); const c = this.wear.getContext('2d'), u = T.finishes.b.wear.units; this.world(c);
    for (let x = 0; x < VIEW.w; x += u) for (let y = 0; y < 800; y += u) c.drawImage(this.art.wear, x, y, u, u);
    this.cache.clear(); this.lastSign = null;
  }
  world(c, k = this.k) { c.setTransform(k, 0, 0, k, 0, -VIEW.top * k); }
  col(c) { return c[0] === '#' ? c : this.th[c]; }

  // ---- small tools; every one leaves the context as it was
  group(c, a, f) { if (a <= 0) return; c.save(); c.globalAlpha *= a; f(); c.restore(); }
  at(c, x, y, f, sx = 1, sy = sx, turn = 0) { c.save(); c.translate(x, y); if (turn) c.rotate(turn); c.scale(sx, sy); f(); c.restore(); }
  fill(c, p, col, a = 1) { c.save(); c.globalAlpha *= a; c.fillStyle = this.col(col); c.fill(typeof p === 'string' ? path(p) : p, 'evenodd'); c.restore(); }
  stroke(c, p, col, w, a = 1, dash, start = 0) {
    c.save(); c.globalAlpha *= a; c.strokeStyle = this.col(col); c.lineWidth = w; c.lineCap = c.lineJoin = 'round';
    if (dash) { c.setLineDash(dash); c.lineDashOffset = start; } c.stroke(typeof p === 'string' ? path(p) : p); c.restore();
  }
  unpaid(c, p, U) { this.stroke(c, p, 'ink', U.width + U.shadow, U.shadowOpacity, U.dash); this.stroke(c, p, U.colour, U.width, 1, U.dash); }      // the part of a way the points do not reach
  line(c, x, y, u, v, col, w, a = 1, dash) { const p = new Path2D(); p.moveTo(x, y); p.lineTo(u, v); this.stroke(c, p, col, w, a, dash); }
  oval(c, x, y, rx, ry, col, a = 1, w = 0, dash) { const p = new Path2D(); p.ellipse(x, y, rx, ry, 0, 0, TAU); w ? this.stroke(c, p, col, w, a, dash) : this.fill(c, p, col, a); }
  fog(c, x, y, rx, ry, col, a) {
    if (a <= 0) return; col = this.col(col); c.save(); c.globalAlpha *= a; c.translate(x, y); c.scale(rx, ry);
    const g = c.createRadialGradient(0, 0, 0, 0, 0, 1); g.addColorStop(0, col); g.addColorStop(1, rgba(col, 0)); c.fillStyle = g; c.fillRect(-1, -1, 2, 2); c.restore();
  }
  text(c, s, x, y, n, col, weight = 600, align = 'left') {
    c.font = `${weight} ${n}px Book`; c.textAlign = align; c.textBaseline = 'middle'; c.fillStyle = this.col(col); c.fillText(s, x, y);
    if (this.log) this.log.push(s);
  }
  wide(c, s, n, weight = 600) { c.font = `${weight} ${n}px Book`; return c.measureText(s).width; }
  rhomb(x, y, k) { const w = T.cell.width / 2 * k, h = T.cell.height / 2 * k; const p = new Path2D(); p.moveTo(x - w, y); p.lineTo(x, y - h); p.lineTo(x + w, y); p.lineTo(x, y + h); p.closePath(); return p; }
  rhombs(list, k = 1) { const p = new Path2D(); for (const [u, v] of list) p.addPath(this.rhomb(...pos(u, v), k)); return p; }

  // ---- motion: how far the accents of a line are
  phase(l, def) {
    const k = this.tr.line[l], m = this.motion, M = T.motion, d = def.motion, t = this.t, e = ease[d.easing];
    if (m === 'off') return { in: 1, on: 1, change: 1, a: 1, out: 0, idle: null, track: k };
    if (m === 'calm') return { in: 1, on: 1, change: 1, a: mix(M.calm.from, 1, clamp((t - k.tEnter) / M.calm.enter)), out: 1 - clamp((t - k.tExit) / M.calm.exit), idle: null, track: k };
    const raw = clamp((t - k.tEnter) / d.enter), c = clamp((t - k.tChange) / d.change); let idle = null;
    if (def.idle && raw === 1) { const q = (t - k.tEnter - d.enter) % def.idle.every; if (q < def.idle.run) idle = q / def.idle.run; }
    return { in: raw, on: e(raw), change: e(c), a: 1, out: 1 - clamp((t - k.tExit) / d.exit), idle, track: k };
  }
  // the content to draw: what is open, or what fades after the mode was closed
  open(l, def) {
    const k = this.tr.line[l], p = this.phase(l, def);
    if (k.now) return [k.now, p, p.a];
    if (k.gone && p.out > 0) return [k.gone, { ...p, in: 1, on: 1, change: 1, idle: null, leaving: true }, p.out];
    return null;
  }

  // ---- the finishes of the older styles
  sit(f, shade, mark) {
    const F = T.finishes[f], g = this.g;
    if (shade) {
      const b = this.B.getContext('2d'); b.setTransform(1, 0, 0, 1, 0, 0); b.clearRect(0, 0, this.B.width, this.B.height); this.world(b, this.k / 4); shade(b);
      g.save(); g.setTransform(1, 0, 0, 1, 0, 0); g.globalAlpha *= F.shadow; g.imageSmoothingQuality = 'high'; g.drawImage(this.B, 0, 0, this.size, this.G.height); g.restore();
    }
    const l = this.L.getContext('2d'); l.setTransform(1, 0, 0, 1, 0, 0); l.globalCompositeOperation = 'source-over'; l.clearRect(0, 0, this.size, this.L.height); this.world(l); mark(l);
    if (F.wear) { l.setTransform(1, 0, 0, 1, 0, 0); l.globalCompositeOperation = 'destination-in'; l.drawImage(this.wear, 0, 0); l.globalCompositeOperation = 'source-over'; }
    g.save(); g.setTransform(1, 0, 0, 1, 0, 0); const a = g.globalAlpha;
    if (F.overlay) { g.globalCompositeOperation = 'overlay'; for (let i = 0; i < F.overlay; i++) g.drawImage(this.L, 0, 0); g.globalCompositeOperation = 'source-over'; }
    g.globalAlpha = a * F.mark; g.drawImage(this.L, 0, 0); g.restore();
  }
  blend(mode, a, f) { const g = this.g; g.save(); g.globalCompositeOperation = mode; g.globalAlpha *= a; f(g); g.restore(); }

  // ---- edges of a set of cells. Sides: 0 upper right, 1 lower right, 2 lower left, 3 upper left
  edges(set) {
    const out = [];
    for (const k of set) { const [u, v] = cellOf(k); [[-1, 0], [0, 1], [1, 0], [0, -1]].forEach(([a, b], i) => { if (!set.has((u + a) + ',' + (v + b))) out.push([u, v, i]); }); }
    return out;
  }
  // (u-1,v) lies up-left, (u,v+1) up-right, (u+1,v) down-right, (u,v-1) down-left
  edgePath(list) {
    const p = new Path2D(), w = T.cell.width / 2, h = T.cell.height / 2;
    for (const [u, v, i] of list) { const [x, y] = pos(u, v), e = [[x - w, y, x, y - h], [x, y - h, x + w, y], [x, y + h, x + w, y], [x - w, y, x, y + h]][i]; p.moveTo(e[0], e[1]); p.lineTo(e[2], e[3]); }
    return p;
  }
  eachEdge(c, list, f) { for (const [u, v, i] of list) { const [x, y] = pos(u, v), s = [[-1, -1], [1, -1], [1, 1], [-1, 1]][i]; c.save(); c.translate(x, y); c.scale(s[0], s[1]); f(u, v, i); c.restore(); } }

  // ======================================================== the reach
  quiet(style) {            // the cells where the reach steps back, and whether it does
    const q = T.quarrels, s = this.snap, n = num(style), set = new Set();
    if (s.way && (q.reachUnderWay[n] || []).includes(num(this.st.way))) for (const c of s.way.cells) set.add(key(c));
    if (s.area && (q.reachUnderArea[n] || []).includes(num(this.st.area))) for (const c of s.area.cells) set.add(key(c));
    return set;
  }
  reach() {
    const st = this.st.reach, n = num(st), D = T.reach[n], o = this.open('reach', D); if (!o) return;
    const [r, p, alpha] = o, g = this.g, f = finish(st) || 'a', th = this.th, from = T.motion.accentFrom, low = this.quiet(st), rest = T.quarrels.rest;
    const isNew = p.change < 1 && p.track.before ? (k, set) => !p.track.before[set].has(k) : () => false, fresh = p.change < 1 && p.track.before;
    const loud = set => [...set].filter(k => !low.has(k)).map(cellOf), soft = set => [...set].filter(k => low.has(k)).map(cellOf);
    const both = (set, a, draw) => { const A = loud(set), B = soft(set); if (A.length) this.group(g, a, () => draw(A)); if (B.length) this.group(g, a * rest, () => draw(B)); };
    this.group(g, alpha, () => {
      if (n === 1) {
        const all = this.edges(r.all), near = this.edges(r.near), c = f === 'c';
        both(r.all, D.allFill, l => this.fill(g, this.rhombs(l), D.fill));
        if (f === 'b') this.blend(D.nearBlendWorn, 1, () => both(r.near, D.nearFillWorn, l => this.fill(g, this.rhombs(l), D.fill))); else both(r.near, D.nearFill, l => this.fill(g, this.rhombs(l), D.fill));
        const E = this.edgePath(all), N = this.edgePath(near.filter(e => r.all.has(key([e[0] + [-1, 0, 1, 0][e[2]], e[1] + [0, 1, 0, -1][e[2]]])))), up = mix(from, 1, p.on);
        this.sit(f, b => this.stroke(b, E, D.borderShadow, th.line + D.borderShadowExtra), l => this.group(l, up, () => {
          this.stroke(l, E, D.border, Math.max(D.leastWidth, c ? th.line * D.brokenWidth : th.line), 1, c ? D.brokenDash : null, D.brokenDashStart);
          this.stroke(l, N, D.inner, D.innerWidth, c ? 1 : D.innerOpacity, c ? D.innerDashBroken : D.innerDash);
          if (fresh) this.stroke(l, this.edgePath(all.filter(e => isNew(key(e), 'all'))), 'lit', th.line + D.changeExtra, 1 - p.change);
        }));
      }
      if (n === 2) {
        const list = [...r.all].filter(k => k !== key(r.hero)).map(k => ({ k, near: r.near.has(k), at: pos(...cellOf(k)), a: low.has(k) ? rest : 1 })), c = f === 'c', far = Math.max(...list.map(i => r.steps.get(i.k)), 1);
        this.sit(f, c ? null : b => list.forEach(i => this.oval(b, ...i.at, i.near ? D.near.shadow : D.far.shadow, (i.near ? D.near.shadow : D.far.shadow) * D.flat, 'shade', i.a)), l => list.forEach(i => {
          const q = i.near ? D.near : D.far, [x, y] = i.at; let shine = p.in < 1 ? 1 - Math.min(1, Math.abs(p.in * (1 + D.glint.width) - r.steps.get(i.k) / far) / D.glint.width) : 0;
          if (isNew(i.k, 'all')) shine = 1 - p.change;
          for (const [col, a] of [[q.colour, i.a], [D.glint.colour, i.a * shine]]) if (a > 0)
            if (c && i.near) { this.line(l, x - D.brokenNear.armX, y, x + D.brokenNear.armX, y, col, D.brokenNear.width, a); this.line(l, x, y - D.brokenNear.armY, x, y + D.brokenNear.armY, col, D.brokenNear.width, a); }
            else this.oval(l, x, y, c ? D.brokenFar.radius : q.radius, (c ? D.brokenFar.radius : q.radius) * D.flat, col, a);
        }));
      }
      if (n === 21) {
        const light = th.lightGround * (this.snap.target && num(this.st.target) === 28 && !this.snap.target.quiet ? T.quarrels.lightUnderDarkroom : 1), N = D.near, F = D.far, [hx, hy] = pos(...r.hero);
        const farSet = new Set([...r.all].filter(k => !r.near.has(k)));
        const lamp = (l, a) => { g.save(); g.clip(this.rhombs(l)); g.globalCompositeOperation = N.blend; g.globalAlpha *= light * a; g.fillStyle = th[N.light]; g.fillRect(0, 0, 1280, 800); g.restore();
          g.save(); g.clip(this.rhombs(l)); for (const c of l) this.fog(g, ...pos(...c), N.warmthX, N.warmthY, N.warmth, N.warmthOpacity * a); g.restore(); };
        if (r.near.size) {
          both(r.near, 1, l => lamp(l, p.on < 1 ? D.openFrom : 1));
          if (p.on < 1) { g.save(); const q = new Path2D(); q.ellipse(hx, hy, D.openRadius * p.on, D.openRadius / 2 * p.on, 0, 0, TAU); g.clip(q); both(r.near, 1, l => lamp(l, 1 - D.openFrom)); g.restore(); }
        }
        if (farSet.size) both(farSet, 1, l => {
          g.save(); g.clip(this.rhombs(l)); g.globalAlpha *= mix(D.farFrom, 1, p.on); g.save(); g.globalAlpha *= F.darkOpacity; g.fillStyle = F.dark; g.fillRect(0, 0, 1280, 800); g.restore();
          const q = new Path2D(); for (let y = 0; y < 800; y += F.lineStep) { q.moveTo(0, y); q.lineTo(1280, y); } this.stroke(g, q, F.line, F.lineWidth, F.lineOpacity); g.restore();
        });
        if (fresh) { const l = [...r.all].filter(k => isNew(k, 'all') || (r.near.has(k) && isNew(k, 'near'))).map(cellOf); if (l.length) this.fill(g, this.rhombs(l), 'lit', D.changeLight * (1 - p.change)); }
        if (low.size) { const e = this.edges(r.all).filter(q => this.snap.area && low.has(q[0] + ',' + q[1])); this.stroke(g, this.edgePath(e), D.quietEdge.colour, D.quietEdge.width, D.quietEdge.opacity); }
      }
      if (n === 22) {
        const O = D.outer, N = D.near, out = this.edges(r.all), near = this.edges(r.near), wood = this.theme;
        this.eachEdge(g, out, () => { this.stroke(g, O.shape, O.shadow, O.shadowWidth, O.shadowOpacity); this.stroke(g, O.shape, O[wood], O.width, O.opacity); });
        const grown = mix(N.growFrom, 1, p.on), struck = new Set(this.snap.area ? this.snap.area.cells.map(key) : []);
        this.eachEdge(g, near, (u, v, i) => {
          const edge = !r.all.has(key([u + [-1, 0, 1, 0][i], v + [0, 1, 0, -1][i]])), inArea = struck.has(u + ',' + v), a = inArea ? T.quarrels.areaTeeth : low.has(u + ',' + v) && !edge ? rest : 1, teeth = this.snap.way ? N.teethOpacity : 1;
          this.group(g, a, () => {
            this.stroke(g, grown < 1 ? N.line : N.shape, N.shadow, N.shadowWidth, N.shadowOpacity); this.stroke(g, N.line, N.colour, N.width, grown < 1 ? N.opacity : 0);
            // the teeth grow away from the edge, which runs from 0,20 to 40,0
            g.save(); if (grown < 1) { g.transform(1, 0, 0, 1, 0, 0); g.globalAlpha *= grown; }
            this.stroke(g, N.shape, N.colour, N.width, N.opacity * teeth); this.fill(g, N.teeth, N.teethColour, teeth); g.restore(); if (teeth < 1 && grown === 1) this.stroke(g, N.line, N.colour, N.width, N.opacity);
            if (fresh && !p.track.before.near.has(u + ',' + v)) this.fill(g, N.teeth, T.motion.flash, 1 - p.change);
          });
        });
      }
    });
  }

  // ======================================================== the way
  walk(pts, step, first) {
    const out = []; let need = first;
    for (let i = 1; i < pts.length; i++) { const dx = pts[i][0] - pts[i - 1][0], dy = pts[i][1] - pts[i - 1][1], L = Math.hypot(dx, dy); let s = need; while (s <= L) { out.push([pts[i - 1][0] + dx * s / L, pts[i - 1][1] + dy * s / L, dx / L, dy / L, i]); s += step; } need = s - L; }
    return out;
  }
  smooth(p) { const q = new Path2D(); q.moveTo(...p[0]); for (let i = 1; i < p.length - 1; i++) q.quadraticCurveTo(...p[i], (p[i][0] + p[i + 1][0]) / 2, (p[i][1] + p[i + 1][1]) / 2); q.lineTo(...p[p.length - 1]); return q; }
  long(p) { let L = 0; for (let i = 1; i < p.length; i++) L += Math.hypot(p[i][0] - p[i - 1][0], p[i][1] - p[i - 1][1]); return L; }
  poly(p) { const q = new Path2D(); p.forEach((a, i) => i ? q.lineTo(...a) : q.moveTo(...a)); return q; }
  stop(c, x, y, small) {
    const D = T.way.stop, s = small ? D.scale : D.scaleShort;
    this.at(c, x, y, () => { this.stroke(c, D.shape, D.shadow, D.shadowWidth, D.shadowOpacity); this.fill(c, D.shape, D.colour); for (const [w, col] of [[D.bead + 1, D.shadow], [D.bead, D.beadColour]]) { const q = new Path2D(); q.moveTo(0, D.beadAt - w / 2); q.lineTo(w, D.beadAt); q.lineTo(0, D.beadAt + w / 2); q.lineTo(-w, D.beadAt); this.fill(c, q, col); } }, s);
  }
  way() {
    const st = this.st.way, n = num(st), D = T.way[n], o = this.open('way', D); if (!o) return;
    const [w, p, alpha] = o, g = this.g, f = finish(st) || 'a', th = this.th, c = f === 'c', all = w.cells.map(q => pos(...q)), paid = all.slice(0, w.paid + 1), un = all.slice(w.paid), end = paid[paid.length - 1], from = T.motion.accentFrom;
    const lit = p.change < 1 ? 1 - p.change : 0, run = p.in < 1 ? p.in : null, U = D.unpaid, R = T.way.request;
    this.group(g, alpha, () => {
      if (n === 1) {
        const d = this.smooth(paid), stud = c ? D.studBroken : D.stud, studs = paid.slice(1, -2).map((a, i) => [(a[0] + paid[i + 2][0]) / 2, (a[1] + paid[i + 2][1]) / 2]), K = D.disc, L = this.long(paid);
        this.sit(f, b => { this.stroke(b, d, 'shade', D.shadowWidth); this.oval(b, ...end, K.shadow, K.shadow * D.flat, 'shade'); }, l => {
          this.stroke(l, d, 'gold', c ? th.line : th.line + D.widthExtra, 1, c ? D.brokenDash : null); for (const s of studs) this.oval(l, ...s, stud, stud * D.flat, 'gold');
          this.oval(l, ...end, K.rx, K.ry, 'gold', 1, K.width, c ? K.brokenDash : null); this.oval(l, ...end, K.bead, K.bead * D.flat, 'gold');
          if (un.length > 1) this.unpaid(l, this.poly(un), U);
        });
        if (run !== null) this.stroke(g, d, D.glint.colour, D.glint.width, D.glint.opacity, [D.glint.length, 9999], -(L + D.glint.length) * run + D.glint.length);
        if (lit) this.oval(g, ...end, K.bead * K.changeScale, K.bead * K.changeScale * D.flat, D.glint.colour, lit);
      }
      if (n === 3) {
        const feet = this.walk(paid, D.step, D.first), rest = un.length > 1 ? this.walk(un, D.step, U.first) : [], K = T.way[1].disc;
        const foot = (l, [x, y, dx, dy], i, draw, big = 1) => { const s = (i % 2 ? 1 : -1) * D.aside; this.at(l, x - dy * s, y + dx * s * D.asideFlat, draw, D.scaleX * big, D.scaleY * big, Math.atan2(dy, dx)); };
        this.sit(f, b => { feet.forEach((q, i) => foot(b, q, i, () => { this.fill(b, D.sole, 'shade'); this.stroke(b, D.sole, 'shade', D.shadowWidth); })); this.oval(b, ...end, D.discShadow, D.discShadow * D.flat, 'shade', D.discShadowOpacity); }, l => {
          feet.forEach((q, i) => {
            const press = run === null ? 1 : clamp(run * feet.length - i), last = i >= feet.length - 2;
            this.group(l, mix(from, 1, press), () => foot(l, q, i, () => c ? this.stroke(l, D.sole, 'gold', D.brokenWidth) : this.fill(l, D.sole, 'gold'), mix(D.pressFrom, 1, press)));
            if (lit && last) foot(l, q, i, () => this.fill(l, D.sole, 'lit', lit));
          });
          this.oval(l, ...end, K.rx, K.ry, 'gold', 1, K.width, c ? K.brokenDash : null); this.oval(l, ...end, K.bead, K.bead * D.flat, 'gold');
          rest.forEach((q, i) => foot(l, q, i, () => this.unpaid(l, D.sole, U)));
        });
      }
      if (n === 5) {
        const A = paid.slice(1);
        this.sit(f, b => A.forEach(q => this.fill(b, this.rhomb(...q, D.shadowSize), 'shade')), l => {
          A.forEach((q, i) => { const last = i === A.length - 1, r = this.rhomb(...q, last ? D.lastSize : D.size), up = mix(from, 1, p.on);
            if (!c) this.fill(l, r, 'gold', last ? D.lastFill : D.fill); this.stroke(l, r, 'gold', last ? D.lastWidth : D.width, up, c ? D.brokenDash : null); if (last && lit) this.stroke(l, r, 'lit', D.lastWidth + D.changeExtra, lit); });
          un.slice(1).forEach(q => this.unpaid(l, this.rhomb(...q, U.size), U));
        });
      }
      if (n === 6) {
        const d = this.smooth(paid), K = D.cross, [x, y] = end, X = new Path2D(`M${x - K.x} ${y - K.y}L${x + K.x} ${y + K.y}M${x + K.x} ${y - K.y}L${x - K.x} ${y + K.y}`), L = this.long(paid);
        this.sit(f, b => { this.stroke(b, d, 'shade', D.shadowWidth); this.stroke(b, X, 'shade', K.shadowWidth); }, l => {
          this.group(l, mix(from, 1, p.on), () => { this.stroke(l, d, 'gold', c ? D.brokenWidth : D.width, 1, c ? D.brokenDash : D.dash); this.stroke(l, X, 'gold', c ? K.brokenWidth : K.width); });
          if (lit) { this.stroke(l, X, 'lit', K.width, lit); if (paid.length > 1) this.line(l, ...[0, 1].map(i => (paid[paid.length - 2][i] + end[i]) / 2), ...end, 'lit', c ? D.brokenWidth : D.width, lit); }
          if (un.length > 1) this.unpaid(l, this.poly(un), U);
        });
      }
      if (n === 23) {
        const live = Object.entries(this.snap.cells).filter(([q]) => q !== 'hero').map(([, q]) => q), E = this.echo(), before = p.track.before ? new Set(p.track.before.cells.map(key)) : null, list = [];
        for (let i = D.every; i < w.paid; i += D.every) if (!live.some(q => Math.max(Math.abs(q[0] - w.cells[i][0]), Math.abs(q[1] - w.cells[i][1])) <= D.keepFromLiving)) list.push(i);
        if (w.paid) list.push(w.paid);
        list.forEach((i, m) => {
          const end = list.length === 1 || i === w.paid, a = end ? Math.min(D.lastOpacity, w.before && !w.short && i === w.cells.length - 1 ? T.quarrels.echoBesideTarget : 1) : mix(D.firstOpacity, D.lastOpacity, i / w.paid), up = run !== null ? mix(from, 1, clamp(run * list.length - m)) : lit && !(before && before.has(key(w.cells[i]))) ? mix(from, 1, p.change) : 1;
          this.sprite(g, E.body, S.kinds.hero, ...all[i], a * up);
        });
        if (w.short) this.sprite(g, E.hollow, S.kinds.hero, ...all[all.length - 1], 1);
        if (w.paid) this.stop(g, ...end, !w.short);
      }
      if (n === 24) {
        const ticks = []; let s = 0;
        for (let i = 1; i < all.length; i++) {
          const [x, y] = all[i - 1], [u, v] = all[i], m = Math.round(Math.hypot(u - x, v - y) / D.every), turn = Math.atan2((v - y) * 2, u - x);
          for (let j = 0; j < m; j++) ticks.push({ x: x + (u - x) * (j + .5) / m, y: y + (v - y) * (j + .5) / m, turn, full: j === m - 1, paid: i <= w.paid, i, s: s += D.every });
        }
        const L = ticks.filter(q => q.paid).length * D.every, G = D.glint;
        for (const q of ticks) this.at(g, q.x, q.y, () => {
          const h = q.full ? D.pointTick : D.tick; this.line(g, 0, -h, 0, h, 'ink', D.shadowWidth, D.shadowOpacity);
          this.line(g, 0, -h, 0, h, q.paid ? (q.full ? D.pointColour : D.colour) : U.colour, q.full ? D.pointWidth : D.width, q.paid ? D.opacity : U.opacity);
          let shine = run !== null && q.paid ? 1 - Math.abs(run * (L + G.length) - G.length / 2 - q.s) / G.length : 0; if (lit && q.full && q.i === w.paid) shine = lit;
          if (shine > 0) this.line(g, 0, -h, 0, h, G.colour, D.pointWidth, G.opacity * shine);
        }, 1, D.flat, q.turn);
        if (w.short && w.paid) { const a = ticks.filter(q => q.i === w.paid)[0]; this.at(g, ...end, () => { const B = D.bar; this.line(g, 0, -B.half, 0, B.half, 'ink', B.shadowWidth); this.line(g, 0, -B.half + 1, 0, B.half - 1, B.colour, B.width); this.line(g, B.glintAside, -B.half + B.glintShorter, B.glintAside, B.half - B.glintShorter, B.glint, B.glintWidth); }, 1, D.flat, a ? a.turn : 0); }
        else if (w.paid) this.stop(g, ...end, true);
      }
      if (w.short) { const r = this.rhomb(...all[all.length - 1], R.size / 40); this.stroke(g, r, R.shadow, R.shadowWidth); this.stroke(g, r, R.colour, R.width, R.opacity); }
    });
  }
  wayAbove(c) {
    const o = this.open('way', T.way[num(this.st.way)]); if (!o || o[1].leaving) return; const w = o[0], D = T.way[5];
    if (num(this.st.way) === 5) w.cells.slice(1, w.paid + 1).forEach((q, i) => {
      const [x, y] = pos(...q), last = i === w.paid - 1, n = last ? D.lastNumber : D.number; c.save(); c.font = `700 ${n}px Book`; c.textAlign = 'center'; c.textBaseline = 'middle'; c.lineJoin = 'round';
      c.strokeStyle = this.th.shade; c.lineWidth = D.numberShadow; c.globalAlpha = D.numberShadowOpacity; c.strokeText(i + 1, x, y + D.numberDown); c.globalAlpha = D.numberOpacity; c.fillStyle = this.th.gold; c.fillText(i + 1, x, y + D.numberDown); c.restore();
    });
  }

  // ======================================================== bodies and what is made from their own pictures
  sprite(c, img, kind, x, y, a = 1, flip = false) {
    const pad = img.pad || 0, [w, h] = kind.size, s = kind.scale;
    c.save(); c.globalAlpha *= a; c.translate(x, y); c.scale(flip ? -s : s, s); c.drawImage(img, -kind.foot[0] - pad, -kind.foot[1] - pad, w + 2 * pad, h + 2 * pad); c.restore();
  }
  // a picture of the same size with a margin; all from the alpha of the sprite
  made(name, kind, pad, f) {
    const id = name + kind.picture + this.theme; let c = this.cache.get(id); if (c) return c;
    const d = kind.density, img = this.art[kind.picture]; c = canvas((kind.size[0] + 2 * pad) * d, (kind.size[1] + 2 * pad) * d); c.pad = pad;
    const x = c.getContext('2d'), put = (dx = 0, dy = 0) => x.drawImage(img, (pad + dx) * d, (pad + dy) * d); f(x, put, d, c); this.cache.set(id, c); return c;
  }
  tint(x, c, col) { x.save(); x.setTransform(1, 0, 0, 1, 0, 0); x.globalCompositeOperation = 'source-in'; x.fillStyle = col; x.fillRect(0, 0, c.width, c.height); x.restore(); }
  silhouette(kind, col) { return this.made('solid' + col, kind, 0, (x, put, d, c) => { put(); this.tint(x, c, this.col(col)); }); }
  rim(kind, width, col) {      // only the outline, outside of the body
    return this.made('rim' + width + col, kind, 4, (x, put, d, c) => { const w = width / kind.scale; for (let i = 0; i < 16; i++) put(w * Math.cos(i * TAU / 16), w * Math.sin(i * TAU / 16)); this.tint(x, c, this.col(col)); x.globalCompositeOperation = 'destination-out'; put(); });
  }
  echo() {
    const D = T.way[23], kind = S.kinds.hero;
    const body = this.made('echo', kind, 4, (x, put, d, c) => {
      put(); x.globalCompositeOperation = 'source-in'; const g = x.createLinearGradient(0, 4 * d, 0, c.height - 4 * d); g.addColorStop(0, this.col(D.top)); g.addColorStop(D.middleAt, this.col(D.middle)); g.addColorStop(1, this.col(D.bottom)); x.globalAlpha = D.body; x.fillStyle = g; x.fillRect(0, 0, c.width, c.height);
      x.globalCompositeOperation = 'source-atop'; x.globalAlpha = D.sprite; put(); x.globalAlpha = D.hatch.opacity; x.fillStyle = this.col(D.hatch.colour); const s = D.hatch.step / kind.scale * d; for (let y = 0; y < c.height; y += s) x.fillRect(0, y, c.width, D.hatch.width / kind.scale * d);
      x.globalCompositeOperation = 'source-over'; x.globalAlpha = D.outline.opacity; x.drawImage(this.rim(kind, D.outline.width, D.outline.colour), 0, 0);
    });
    const hollow = this.made('hollow', kind, 4, x => { x.globalAlpha = D.hollow.opacity; x.drawImage(this.rim(kind, D.hollow.width, D.hollow.colour), 0, 0); });
    return { body, hollow };
  }
  burnt(kind) {
    const D = T.target[26];
    return this.made('burnt', kind, 4, (x, put, d, c) => {
      const s = d / kind.scale; x.globalAlpha = 1; put(); this.tint(x, c, D.burn); x.globalCompositeOperation = 'source-atop'; x.fillStyle = this.col(D.edge); x.globalAlpha = D.hatch.opacity; for (let i = 0; i < c.width; i += D.hatch.step * s) x.fillRect(i, 0, D.hatch.width * s, c.height);
      x.globalCompositeOperation = 'source-over'; x.globalAlpha = 1; x.drawImage(this.rim(kind, D.edgeWidth, D.edge), 0, 0);
      x.globalCompositeOperation = 'destination-out'; const fx = (kind.foot[0] + 4) * d, fy = (kind.foot[1] + 4) * d, C = kind === S.kinds.beast ? D.clearFootBeast : D.clearFoot, g = x.createRadialGradient(0, 0, C.from, 0, 0, 1); g.addColorStop(0, '#000'); g.addColorStop(1, 'rgba(0,0,0,0)'); x.translate(fx, fy); x.scale(C.rx * s, C.ry * s); x.fillStyle = g; x.fillRect(-1, -1, 2, 2);
    });
  }
  body(who) { return this.bodies.find(b => b.who === who && b.alpha === 1) || this.bodies.find(b => b.who === who); }
  targetOn(n) { // strength of the target's style now: whole for a blow, less under another action
    if (num(this.st.target) !== n) return null; const o = this.open('target', T.target[n]); if (!o) return null;
    const [q, p, a] = o, s = q.quiet === 'action' ? T.target.underAction[n] : q.quiet === 'area' ? T.target.underArea[n] : 1; return s ? { q, p, a: a * s, b: this.body(q.who), beast: S.people[q.who].kind === 'beast' } : null;
  }
  ownShadow() {
    const g = this.g, o = this.targetOn(26);
    if (o) {
      const D = T.target[26], k = S.kinds[o.b.kind], m = o.beast ? D.beast : D.man, len = mix(D.lengthFrom, 1, o.p.on), glow = o.p.change < 1 ? 1 - o.p.change : 0;
      g.save(); g.translate(o.b.x, o.b.y); g.transform(1, 0, m.lean * len * (o.q.mirror ? -1 : 1), m.flat * len, 0, 0); this.sprite(g, this.burnt(k), k, 0, 0, o.a, o.b.flip); if (glow) this.sprite(g, this.rim(k, D.edgeWidth, T.motion.glow), k, 0, 0, o.a * glow, o.b.flip); g.restore();
    }
  }
  darkGround() { const o = this.targetOn(28); if (o) this.darkness(this.g, o, 1); }
  darkness(c, o, part) {
    const D = T.target[28], m = o.beast ? D.beast : D.man, y = o.b.y - m.up, up = o.a * part * mix(D.darkFrom, 1, Math.min(o.p.on, o.p.change));
    this.fog(c, o.b.x, y, m.rx, m.ry, D.dark, D.outer * up); this.fog(c, o.b.x, y, m.innerX, m.innerY, D.innerColour, D.inner * up);
  }
  // the parts of leaves and trunks that stand before a body are cut out of whatever is laid on it
  seen(b, f) {
    const c = this.X.getContext('2d'), k = S.kinds[b.kind], r = 110 * this.k, sx = Math.max(0, Math.round(b.x * this.k - r)), sy = Math.max(0, Math.round((b.y - 50 - VIEW.top) * this.k - r)), w = Math.ceil(2 * r);
    c.setTransform(1, 0, 0, 1, 0, 0); c.globalCompositeOperation = 'source-over'; c.globalAlpha = 1; c.clearRect(sx, sy, w, w); this.world(c); f(c, k);
    c.globalCompositeOperation = 'destination-out'; for (const [n, x, y, foot] of S.front) if (foot > b.y) c.drawImage(this.art['front-' + n], x, y);
    c.globalCompositeOperation = 'source-over'; return [this.X, sx, sy, w, w, sx / this.k, sy / this.k + VIEW.top, w / this.k, w / this.k];
  }
  foil(o) {
    const D = T.target[25], k = S.kinds[o.b.kind], d = 3;
    const run = o.p.in < 1 ? o.p.in : o.p.change < 1 && !o.p.leaving ? o.p.change : null, H = D.hatch, id = 'foil' + k.picture + this.theme;
    const paint = (c, gleam) => {
      const x = c.getContext('2d'), w = c.width, h = c.height, s = d; x.setTransform(1, 0, 0, 1, 0, 0); x.clearRect(0, 0, w, h); x.globalCompositeOperation = 'source-over'; x.globalAlpha = 1; x.drawImage(this.art[k.picture], 0, 0, w, h); x.globalCompositeOperation = 'source-in';
      x.fillStyle = rgba(this.col(D.wash), 1); x.globalAlpha = D.washOpacity; x.fillRect(0, 0, w, h);          // from here only inside the outline
      const over = f => { const t = canvas(w, h), y = t.getContext('2d'); f(y); y.globalCompositeOperation = 'destination-in'; y.globalAlpha = 1; y.setTransform(1, 0, 0, 1, 0, 0); y.drawImage(this.art[k.picture], 0, 0, w, h); x.globalCompositeOperation = 'source-over'; x.globalAlpha = 1; x.drawImage(t, 0, 0); };
      over(y => { const g = y.createLinearGradient(w / 2 - h / 2 * .7, h / 2 - h / 2 * .7, w / 2 + h / 2 * .7, h / 2 + h / 2 * .7), col = this.col(D.sheen.colour); for (const [a, b] of D.sheen.stops) g.addColorStop(a, rgba(col, b * (k === S.kinds.beast ? D.sheen.beast : 1))); y.fillStyle = g; y.fillRect(0, 0, w, h);
        y.strokeStyle = this.col(H.colour); y.globalAlpha = H.opacity; y.lineWidth = H.width * s; y.beginPath(); for (let i = -h; i < w; i += H.step * s) { y.moveTo(i, h); y.lineTo(i + h, 0); } y.stroke(); });
    };
    let still = this.cache.get(id); if (!still) { still = canvas(k.size[0] * k.scale * d, k.size[1] * k.scale * d); paint(still); this.cache.set(id, still); }
    return (c) => { this.sprite(c, still, k, o.b.x, o.b.y, o.a, o.b.flip);
      if (run !== null) {
        let t = this.cache.get('gleam' + id); if (!t) this.cache.set('gleam' + id, t = canvas(still.width, still.height)); const y = t.getContext('2d'), w = t.width, h = t.height, q = mix(-D.gleam.width, 1 + D.gleam.width, run); y.globalCompositeOperation = 'source-over'; y.clearRect(0, 0, w, h);
        const g = y.createLinearGradient(w / 2 - h / 2, 0, w / 2 + h / 2, h), e = D.gleam.width / 2; g.addColorStop(0, rgba(D.gleam.colour, 0)); g.addColorStop(clamp(q - e), rgba(D.gleam.colour, 0)); if (q > 0 && q < 1) g.addColorStop(q, rgba(D.gleam.colour, D.gleam.opacity)); g.addColorStop(clamp(q + e), rgba(D.gleam.colour, 0)); g.addColorStop(1, rgba(D.gleam.colour, 0));
        y.fillStyle = g; y.fillRect(0, 0, w, h); y.globalCompositeOperation = 'destination-in'; y.drawImage(this.art[k.picture], 0, 0, w, h); this.sprite(c, t, k, o.b.x, o.b.y, o.a, o.b.flip);
      } };
  }
  standing(c) {
    const foil = this.targetOn(25), shine = foil && this.foil(foil), sp = num(this.st.spell) === 33 ? this.open('spell', T.spell[33]) : null;
    const list = [...this.bodies.map(b => [b.y, () => {
      const k = S.kinds[b.kind], big = b.kind === 'beast' ? .55 : 1; this.fog(c, b.x, b.y, 30 * big, 9 * big, '#060404', .8 * b.alpha); this.sprite(c, this.art[k.picture], k, b.x, b.y, b.alpha, b.flip);
      if (shine && foil.b === b) shine(c);
      if (sp && sp[0].who === b.who) { const q = sp[0].friend ? T.spell.friend : T.spell.foe; this.sprite(c, this.silhouette(k, q.colour), k, b.x, b.y, sp[2] * (sp[0].friend ? T.spell[33].tintFriend : T.spell[33].tintFoe), b.flip); }
    }]), ...S.front.map(([n, x, y, foot]) => [foot, () => c.drawImage(this.art['front-' + n], x, y)])].sort((a, b) => a[0] - b[0]);
    for (const [, f] of list) f();
    const dark = this.targetOn(28);
    if (dark) {        // leaves and marks keep a part of the darkness, the creature comes up in its own colours
      const D = T.target[28]; this.darkness(c, dark, D.overMarks); this.brighten(c, dark.b, D.brighter * dark.a * mix(D.darkFrom, 1, Math.min(dark.p.on, dark.p.change)));
    }
    const tin = this.targetOn(27); if (tin) this.brighten(c, tin.b, T.target[27].brighter * tin.a);
    else if (num(this.st.target) === 27 && this.snap.spell && this.snap.spell.friend && this.snap.spell.who !== 'hero') this.brighten(c, this.body(this.snap.spell.who), T.target[27].brighter);
  }

  brighten(c, b, a) {      // the body's own picture added to itself: a part of 1 makes it that much lighter
    const k = S.kinds[b.kind], put = (x, q) => this.sprite(x, this.art[k.picture], k, b.x, b.y, q, b.flip);
    c.drawImage(...this.seen(b, x => { put(x, 1); x.globalCompositeOperation = 'lighter'; put(x, a); }));
  }

  // ======================================================== the area
  flight(a, D) {
    const [hx, hy] = pos(...a.hero), [x, y] = pos(...a.middle), F = T.area.flight.from, sx = hx + (x >= hx ? F.right : F.left), sy = hy - F.up, q = [(sx + x) / 2, Math.min(sy, y) - D.arc.lift + (Math.abs(x - sx) < T.area.flight.steep ? T.area.flight.steepLess : 0)];
    q[1] = Math.max(q[1], T.area.flight.highest); const p = new Path2D(); p.moveTo(sx, sy); p.quadraticCurveTo(...q, x, y);
    return { p, at: t => [(1 - t) ** 2 * sx + 2 * t * (1 - t) * q[0] + t * t * x, (1 - t) ** 2 * sy + 2 * t * (1 - t) * q[1] + t * t * y] };
  }
  area() {
    const st = this.st.area, n = num(st), D = T.area[n], o = this.open('area', D); if (!o) return;
    const [a, p, alpha] = o, g = this.g, f = finish(st) || 'a', set = new Set(a.cells.map(key)), E = this.edges(set), all = this.edgePath(E), th = this.th, from = T.motion.accentFrom, [mx, my] = pos(...a.middle);
    const before = p.change < 1 && p.track.before ? new Set(p.track.before.cells.map(key)) : null, news = before && E.filter(e => !before.has(e[0] + ',' + e[1]));
    this.group(g, alpha, () => {
      if (n === 1) {
        const c = f === 'c', R = this.rhombs(a.cells); f === 'b' ? this.blend(D.blendWorn, D.fillWorn, () => this.fill(g, R, D.colour)) : this.fill(g, R, D.colour, D.fill);
        const W = Math.max(th.line, D.leastWidth); this.sit(f, b => this.stroke(b, all, 'shade', W + D.shadowExtra), l => { this.group(l, mix(from, 1, p.on), () => { this.stroke(l, all, D.colour, c ? W * D.brokenWidth : W, 1, c ? D.brokenDash : null, D.brokenDashStart); if (!c) this.stroke(l, R, D.colour, D.innerWidth, D.innerOpacity); }); if (news) this.stroke(l, this.edgePath(news), T.motion.glow, W + D.changeExtra, 1 - p.change); });
        
      }
      if (n === 30) {
        this.fill(g, this.rhombs(a.cells), D.fill, D.fillOpacity);
        for (const q of a.cells) { const [x, y] = pos(...q), r = this.rhomb(x, y, D.size / 40); g.save(); g.clip(r); this.stroke(g, r, D.burn, D.burnWidth, D.burnOpacity); this.stroke(g, r, D.rim, D.rimWidth, D.rimOpacity); g.restore(); this.at(g, x, y, () => g.drawImage(this.art.coals, -40, -20, 80, 40), q[0] & 1 ? -1 : 1, q[1] & 1 ? -1 : 1); }
        this.stroke(g, all, D.edgeDark, D.edgeDarkWidth, D.edgeDarkOpacity); this.stroke(g, all, D.edge, D.edgeWidth, D.edgeOpacity);
        const M = D.middle, hot = 1 - Math.min(p.on, p.change); this.fog(g, mx, my, M.glowX * (1 + M.flashGlow * hot), M.glowY * (1 + M.flashGlow * hot), 'red', M.glowOpacity);
      }
      if (n === 31) {
        const k = D.size / 40, W = 40 * k, H = 20 * k;
        for (const q of a.cells) {
          const [x, y] = pos(...q), t = Math.atan2((my - y) * 2, mx - x), v = [[0, -H], [W, 0], [0, H], [-W, 0]], c = [x === mx && y === my ? 0 : Math.cos(t) * D.turn[0], x === mx && y === my ? 0 : Math.sin(t) * D.turn[1]];
          const far = Math.hypot(x - mx, (y - my) * 2) / D.glintReach, shine = p.in < 1 ? clamp(1 - Math.abs(p.in * (1 + 1 / D.glintSharp) - far) * D.glintSharp) : p.change < 1 ? 1 - p.change : 0;
          this.at(g, x, y, () => {
            D.facets.forEach(([col, op], i) => { const r = new Path2D(); r.moveTo(...v[i]); r.lineTo(...v[(i + 1) % 4]); r.lineTo(...c); r.closePath(); this.fill(g, r, col, op); if (shine > 0 && (i === 0 || i === 3)) this.fill(g, r, 'lit', D.glint * shine * (before && before.has(key(q)) ? D.glintOld : 1)); });
            this.stroke(g, this.rhomb(0, 0, k), D.seam, D.seamWidth, D.seamOpacity); this.line(g, -W, 0, 0, H, ...D.lowLeft); this.line(g, 0, H, W, 0, ...D.lowRight);
          });
        }
        this.stroke(g, all, D.edge, D.edgeWidth, D.edgeOpacity); const M = D.middle; this.fog(g, mx, my, M.glowX, M.glowY, 'red', M.glowOpacity);
      }
    });
  }
  areaAbove(c) {
    const n = num(this.st.area), D = T.area[n], o = this.open('area', D); if (!o) return; const [a, p, alpha] = o, A = D.arc, F = this.flight(a, D), W = T.area.warning, M = D.middle, [mx, my] = pos(...a.middle);
    this.group(c, alpha, () => {
      // the sign of the middle stands above the leaves: it is the cursor
      if (n === 1) { this.stroke(c, this.rhomb(mx, my, M.size), 'shade', M.width + M.shadowExtra, M.shadowOpacity); this.stroke(c, this.rhomb(mx, my, M.size), M.colour, M.width, M.opacity); }
      if (n === 30) { const hot = 1 - Math.min(p.on, p.change); this.at(c, mx, my, () => { this.stroke(c, M.shape, M.dark, M.darkWidth); this.fill(c, M.shape, M.colour); if (hot) this.fill(c, M.shape, T.motion.flash, hot); this.oval(c, 0, 0, M.bead, M.bead, 'cream'); }, M.scale * mix(1, M.flashScale, hot)); }
      if (n === 31) this.at(c, mx, my, () => { this.stroke(c, M.body, 'ink', M.shadowWidth); this.fill(c, M.body, 'red'); this.fill(c, M.light, 'lit'); this.fill(c, M.low, M.lowColour); if (p.in < 1 || p.change < 1) this.fill(c, M.body, T.motion.flash, M.flash * (1 - Math.min(p.in, p.change))); });
      this.stroke(c, F.p, 'ink', A.shadowWidth, A.shadowOpacity, A.dash); this.stroke(c, F.p, A.colour, A.width, A.opacity, A.dash);
      if (p.idle !== null) {
        if (n === 1) { const q = F.at(p.idle); this.oval(c, ...q, D.dot.radius + D.dot.rim, D.dot.radius + D.dot.rim, 'ink', D.dot.rimOpacity); this.oval(c, ...q, D.dot.radius, D.dot.radius, D.dot.colour); }
        if (n === 30) { const q = F.at(p.idle), s = D.spark; this.fog(c, ...q, s.glow, s.glow, 'red', s.glowOpacity); this.at(c, ...q, () => { this.stroke(c, D.middle.shape, D.middle.dark, D.middle.darkWidth); this.fill(c, D.middle.shape, s.colour); }, s.scale); }
        if (n === 31) D.shard.sizes.forEach((s, i) => { const t = p.idle * (1 + 2 * D.shard.apart) - (2 - i) * D.shard.apart; if (t > 0 && t < 1) this.fill(c, this.rhomb(...F.at(t), s / 20), D.shard.colour); });
      }
    });
    if (p.leaving) return;
    for (const who of a.own) { const b = this.body(who); this.sign(c, b.x, b.y + S.kinds[b.kind].box[1] - W.above, D.sign); }
  }
  sign(c, x, y, kind, s = 1, glow = true) {
    const W = T.area.warning; if (glow) this.fog(c, x, y, W.glowRadius, W.glowRadius, W.glow, W.glowOpacity);
    this.at(c, x, y, () => { if (kind === 'shield') { this.stroke(c, W.shield, W.shieldDark, W.outline); this.fill(c, W.shield, W.shieldFill); this.stroke(c, W.shield, 'red', W.shieldRim); this.fill(c, W.crack, W.crackColour); } else { this.stroke(c, W.triangle, 'ink', W.outline); this.fill(c, W.triangle, W.triangleColour); this.line(c, 0, -5, 0, 2, W.signDark, W.strokeWidth); this.oval(c, 0, 6, W.dot, W.dot, W.signDark); } }, s * (kind === 'shield' ? W.shieldScale : 1));
  }

  // ======================================================== a spell on one creature
  hand(from, b, F) { const [x, y] = pos(...from); return [x + (b.x >= x ? F.right : F.left), y - F.up]; }
  spell(c) {
    const n = num(this.st.spell), D = T.spell[n], o = this.open('spell', D); if (!o) return;
    const [s, p, alpha] = o, b = this.body(s.who), K = s.friend ? T.spell.friend : T.spell.foe, k = S.kinds[b.kind], from = T.motion.accentFrom, lit = p.change < 1 ? 1 - p.change : 0;
    const mark = (x, y, size, a = 1) => this.at(c, x, y, () => this.group(c, a, () => { this.stroke(c, K.sign, 'ink', T.spell.signShadow); this.fill(c, K.sign, K.signColour); }), size);
    this.group(c, alpha, () => {
      if (n === 32) this.at(c, b.x, b.y, () => {
        const Q = s.friend ? D.friend : D.foe, open = mix(D.unfoldFrom, 1, p.on), dash = open < 1 ? [Q.frondLength * open, 999] : null;
        for (const d of [-1, 1]) { c.save(); c.scale(d, 1); this.stroke(c, Q.frond, 'ink', D.shadowWidth, D.shadowOpacity, dash); this.stroke(c, Q.frond, K.colour, D.width, 1, dash); this.stroke(c, Q.leaf, 'lit', D.leafWidth, D.leafOpacity); if (lit) this.stroke(c, Q.frond, T.motion.flash, D.width, lit); c.restore(); }
        this.fog(c, 0, D.glowAt, D.glowX, D.glowY, K.colour, D.glowOpacity); mark(0, D.signAt, D.signScale);
      });
      if (n === 33) {
        const self = s.who === 'hero', [hx, hy] = this.hand(s.from, b, T.shot.from), half = k.box[2], tall = -k.box[1], side = b.x >= hx ? -1 : 1, B = D.thread;
        if (!self) {
          const tx = b.x + side * (half + D.endAside), ty = b.y - tall * (s.friend ? D.endFriend : D.endFoe), q = new Path2D(); q.moveTo(hx, hy); if (s.friend) q.bezierCurveTo(mix(hx, tx, D.friendBend[0]), hy, mix(hx, tx, D.friendBend[1]), ty, tx, ty); else q.quadraticCurveTo((hx + tx) / 2, Math.min(hy, ty) - D.foeLift, tx, ty);
          const L = Math.hypot(tx - hx, ty - hy) * 1.08; this.stroke(c, q, 'ink', B.shadowWidth, B.shadowOpacity); this.stroke(c, q, K.colour, B.width, B.opacity); this.stroke(c, q, B.beadColour, B.beadWidth, B.beadOpacity, B.beads);
          const run = p.in < 1 ? p.in : p.idle, Wv = D.wave; if (run !== null) this.stroke(c, q, Wv.colour, Wv.width, Wv.opacity, [Wv.length, 9999], -(L + Wv.length) * run + Wv.length);
        }
        D.dust.forEach(([x, y], i) => this.oval(c, b.x + x * half, b.y - y * tall, D.dustRadius, D.dustRadius, i % 3 ? 'lit' : K.colour, D.dustOpacity));
        for (const [x, y, z] of s.friend ? D.signs : D.signsFoe) { const X = b.x + x * half, Y = b.y - y * tall; this.fog(c, X, Y, D.glow * (1 + D.changeGlow * lit), D.glow * (1 + D.changeGlow * lit), K.colour, D.glowOpacity); mark(X, Y, z * (1 + D.changeSign * lit)); }
      }
    });
  }

  // ======================================================== the line of fire
  shotLine(s) {
    const b = this.body(s.who), [a, y0] = this.hand(s.from, b, T.shot.from), E = T.shot.to[b.kind === 'beast' ? 'beast' : 'man'], side = b.x >= a ? -1 : 1, x = b.x + side * E[0], y = b.y - E[1], turn = Math.atan2(y - y0, x - a), L = Math.hypot(x - a, y - y0);
    let f = s.block ? s.block.part : 1; if (s.block && s.block.line) { const [[x1, y1], [x2, y2]] = s.block.line, dx = x - a, dy = y - y0, ex = x2 - x1, ey = y2 - y1, det = dx * ey - dy * ex; if (Math.abs(det) > 1) { const q = ((x1 - a) * ey - (y1 - y0) * ex) / det; if (q > .05 && q < .97) f = q; } }
    return { a, y0, x, y, side, turn, L, f };
  }
  shot(c) {
    const n = num(this.st.shot), D = T.shot[n], o = this.open('shot', D); if (!o) return;
    const [s, p, alpha] = o, { a, y0, x, y, side, turn, L, f } = this.shotLine(s);
    const ex = a + (x - a) * f, ey = y0 + (y - y0) * f, hot = Math.max(1 - p.on, p.change < 1 ? 1 - p.change : 0), close = s.block && L * (1 - f) < T.shot.shortRest, z = close ? T.shot.shortBlockScale : 1;
    this.group(c, alpha, () => {
      if (n === 34) {
        this.line(c, a, y0, ex, ey, 'ink', D.shadowWidth, D.shadowOpacity); this.line(c, a, y0, ex, ey, D.colour, D.width, D.opacity);
        if (s.block) {
          const R = D.rest; this.line(c, ex, ey, x, y, 'ink', D.shadowWidth, R.shadowOpacity, R.dash); this.line(c, ex, ey, x, y, R.colour, R.width, 1, R.dash);
          this.fog(c, ex, ey, D.glowRadius * z, D.glowRadius * z, D.glow, D.glowOpacity); this.at(c, ex, ey, () => { this.stroke(c, D.spark, 'ink', D.sparkShadow); this.fill(c, D.spark, D.sparkColour); if (hot) this.fill(c, D.spark, T.motion.glow, hot); }, z * mix(1, close ? T.shot.shortFlashScale : D.flashScale, hot));
          this.at(c, ex, ey, () => { const C = D.chips; for (let i = 0; i < C.count; i++) this.line(c, C.from[0] + i * C.stepFrom[0], C.from[1] + i * C.stepFrom[1], C.to[0] + i * C.stepTo[0], C.to[1] + i * C.stepTo[1], C.colour, C.width, C.opacity); }, (side < 0 ? 1 : -1) * z, z);
        } else this.at(c, ex, ey, () => { this.stroke(c, D.head, 'ink', D.headShadow); this.fill(c, D.head, D.headColour); if (hot) this.fill(c, D.head, T.motion.flash, hot); }, 1 + D.headFlash * hot, 1 + D.headFlash * hot, turn);
      } else {
        const m = Math.max(2, Math.round(L / D.every));
        for (let j = 0; j < m; j++) {
          const t = (j + .3) / m, u = a + (x - a) * t, v = y0 + (y - y0) * t; if (s.block && Math.abs(t - f) * L < D.clearOfLock) continue;
          this.at(c, u, v, () => { if (s.block && t > f) { const R = D.rest; this.line(c, -R.half, 0, R.half, 0, R.dark, R.darkWidth); this.line(c, -R.half, 0, R.half, 0, R.colour, R.width, R.opacity); } else { this.stroke(c, D.round, 'ink', D.roundShadow); this.fill(c, D.round, D.roundColour); this.line(c, ...D.roundLightLine, D.roundLight, D.roundLightWidth, D.roundLightOpacity); if (hot && !s.block && j === m - 1) this.fill(c, D.round, T.motion.flash, hot); } }, 1, 1, turn);
        }
        if (s.block) { this.fog(c, ex, ey, D.glowRadius * z, D.glowRadius * z, D.glow, D.glowOpacity); const gap = (1 - p.on) * D.openBy; this.at(c, ex, ey, () => { for (const [q, d] of [[D.left, -1], [D.right, 1]]) { c.save(); c.translate(d * gap, 0); this.stroke(c, q, 'ink', D.shadowWidth); this.fill(c, q, D.colour); if (p.change < 1) this.fill(c, q, 'lit', D.changeGlint * (1 - p.change)); c.restore(); } this.line(c, 0, -D.slitHalf, 0, D.slitHalf, 'ink', D.slit); }, z); }
      }
    });
  }

  // ======================================================== plates
  plate(c, x, y, w, h) {
    const i = this.art[this.theme + '.plate'], Q = T.plate, cut = Q.corner, z = Q.out, d = Q.cornerDrawn, l = [0, cut, i.width - cut, i.width], m = [0, cut, i.height - cut, i.height], a = [x - z, x - z + d, x + w + z - d, x + w + z], b = [y - z, y - z + d, y + h + z - d, y + h + z];
    window.PadPrototype.lay(c, i, l, m, a, b);
  }
  // the picture of a fighter in a square
  face(c, x, y, n, who, light = 1) {
    const D = T.faces, man = S.people[who], k = S.kinds[man.kind]; c.save(); c.beginPath(); c.rect(x, y, n, n); c.clip(); c.fillStyle = this.theme === 'glass' ? D.groundGlass : D.ground; c.fillRect(x, y, n, n);
    if (man.face) c.drawImage(this.art[man.face], x, y, n, n);
    else {
      const [a, b, side] = D.cut[man.kind], z = n / side, q = { ...k, scale: z }, fx = x + (k.foot[0] - a) * z, fy = y + (k.foot[1] - b) * z, at = man.flip ? 2 * x + n - fx : fx;
      this.fog(c, x + n / 2, y + n / 2, n * .72, n * .72, D.light, D.lightOpacity); this.sprite(c, this.silhouette(k, D.back), q, at, fy, D.backOpacity, man.flip); this.sprite(c, this.art[k.picture], q, at, fy, D.sprite, man.flip); c.globalCompositeOperation = 'lighter'; this.sprite(c, this.art[k.picture], q, at, fy, D.brighter, man.flip); c.globalCompositeOperation = 'source-over';
    }
    if (light < 1) { c.globalAlpha = 1 - light; c.fillStyle = '#000000'; c.fillRect(x, y, n, n); } c.restore();
    c.save(); c.strokeStyle = this.col(D.frame); c.lineWidth = D.frameWidth; c.strokeRect(x, y, n, n); c.restore();
  }
  key(c, x, y, s) { c.drawImage(this.art[this.theme + '.sign'], x - 17, y - 13, 34, 26); this.text(c, s, x, y + 1, s.length > 1 ? 13 : 16, 'signText', 800, 'center'); }
  boxes(way) {       // `way`: only what the plate of that way must leave free; what a plate must not cover, in units of the ground
    const top = VIEW.top, l = [...this.edgeBoxes.map(([x, y, w, h]) => [x, y + top, w, h, 6]), ...this.bodies.map(b => { const q = S.kinds[b.kind].box; return [b.x + q[0], b.y + q[1], q[2] - q[0], q[3] - q[1], b.kind === 'beast' ? 5 : 3]; })];
    const w = way || this.snap.way; if (w) { const e = pos(...w.cells[w.paid]); l.push([e[0] - 26, e[1] - 14, 52, 28, 3]); for (const q of w.cells) { const [x, y] = pos(...q); l.push([x - 12, y - 8, 24, 16, 1]); } if (w.short) { const z = pos(...w.cells[w.cells.length - 1]); l.push([z[0] - 24, z[1] - 12, 48, 24, 3]); } }
    if (way) return l; const shot = this.snap.shot; if (shot) { const { a, y0, x, y, f } = this.shotLine(shot), n = T.plate.shotSteps; for (let i = 0; i <= n; i++) { const q = f + (1 - f) * i / n, [w, h] = T.plate.shotBox; if (shot.block) l.push([a + (x - a) * q - w / 2, y0 + (y - y0) * q - h / 2, w, h, T.plate.shotWeight]); } }
    const o = this.targetOn(26); if (o) { const m = o.beast ? T.target[26].beast : T.target[26].man, t = -S.kinds[o.b.kind].box[1]; l.push([o.b.x - (o.q.mirror ? 0 : m.lean * t + 8), o.b.y, m.lean * t + 8, -m.flat * t + 6, T.plate.shadowWeight]); }
    return l;
  }
  place(list, taken) {
    let best = null, score = Infinity;
    for (const q of list) {
      const [x, y, w, h, bias = 0] = q; let s = bias; const out = Math.max(0, 14 - x) + Math.max(0, x + w - 1266) + Math.max(0, VIEW.top + 12 - y) + Math.max(0, y + h - VIEW.top - 708); s += out * 60;
      for (const [a, b, c, d, weight] of taken) { const u = Math.min(x + w + 4, a + c) - Math.max(x - 4, a), v = Math.min(y + h + 4, b + d) - Math.max(y - 4, b); if (u > 0 && v > 0) s += u * v * weight; }
      if (s < score) { score = s; best = q; }
    }
    best.score = score; taken.push([best[0] - 4, best[1] - 4, best[2] + 8, best[3] + 8, 8]); return best;
  }
  // The places for a plate at a cell of a way, the best first.
  wayPlate(w, i, say = w.short ? `${w.paid} AP  \u00b7  Stop` : w.cost + ' AP') {
    const [x, y] = pos(...w.cells[i]), h = T.plate.price, n = this.wide(this.X.getContext('2d'), say, 18, 680) + 26;
    return { say, list: [[x + 34, y + 2], [x - 34 - n, y + 2], [x - n / 2, y + 22], [x + 34, y - 36], [x - 34 - n, y - 36], [x - n / 2, y - 54]].map(([a, b], j) => [a, b, n, h, j * 20, j]) };
  }
  // On which side of the last paid cell the plate stands: it stays there, whatever is asked for, until something is in its way. Counted from the moves since the way was opened, as for an area.
  waySide() {
    const k = this.tr.line.way, id = this.st.order + this.st.points, M = this.wayAt; let side = -1;
    if (M && M.k === k && M.t === k.tEnter && M.id === id && M.n <= k.moves.length) side = M.at; else this.wayAt = { k, t: k.tEnter, id, n: 0, at: -1 };
    for (let i = this.wayAt.n; i < k.moves.length; i++) {
      const w = k.moves[i], q = this.wayPlate(w, w.short ? w.paid : w.cells.length - 1).list, old = side >= 0 && this.place([q[side]], this.boxes(w)); if (!old || old.score - old[4] > T.plate.keepSide) side = this.place(q, this.boxes(w))[5];
    }
    this.wayAt.n = k.moves.length; return this.wayAt.at = side;
  }
  // The plate of an area stays on its side of the middle until something is in its way. Counted from the moves since the area was opened, so a moment looks the same however it was reached.
  keepSide(w, h, taken) {
    const k = this.tr.line.area, list = ([u, v]) => { const [x, y] = pos(u, v); return [[x + 90, y + 62], [x - 90 - w, y + 62], [x - w / 2, y + 92], [x + 130, y - 30], [x - 130 - w, y - 30], [x + 110, y - 120], [x - 110 - w, y - 120]].map(([a, b], i) => [a, b, w, h, i * 40, i]); };
    let side = -1, last; const id = this.st.order + this.st.points; if (this.side && this.side.k === k && this.side.t === k.tEnter && this.side.id === id && this.side.n <= k.moves.length) side = this.side.at; else this.side = { k, t: k.tEnter, id, n: 0 };
    for (let i = this.side.n || 0; i < k.moves.length || !last; i++) { const q = list(k.moves[Math.min(i, k.moves.length - 1)]), old = side >= 0 && this.place([q[side]], [...taken]); last = old && old.score - old[4] <= 0 ? old : this.place(q, [...taken]); side = last[5]; }
    this.side.n = k.moves.length; this.side.at = side; taken.push([last[0] - 4, last[1] - 4, w + 8, h + 8, 8]); return last;
  }
  around(x, y, box, w, h, gap = T.plate.gap, away = 1) {      // right, left, above, below of a body; first the side away from the hero
    const mid = y + (box[1] + box[3]) / 2, R = x + box[2] + gap, L = x + box[0] - gap - w, top = y + box[1] - gap - h, low = y + box[3] + gap, r = [[R, mid - h / 2], [R, top + h * .6], [R, low - h * .6]], l = [[L, mid - h / 2], [L, top + h * .6], [L, low - h * .6]], v = [[x - w / 2, top], [x - w / 2, low], [x + 10, top], [x - w - 10, top], [x + 10, low], [x - w - 10, low]];
    return [...(away > 0 ? [...r, ...l] : [...l, ...r]), ...v].map(([a, b], i) => [a, b, w, h, i * 30]);
  }
  sword(c, x, y, turn, s) {
    const B = T.target[29].blade, M = B[this.theme]; this.at(c, x, y, () => {
      this.stroke(c, B.edge, M.dark, 3); this.fill(c, B.edge, M.steel); this.fill(c, B.upper, M.light); this.line(c, B.groove[0], 0, B.groove[1], 0, M.groove, 1); this.line(c, 45, 0, 61, 0, M.gripDark, 7); this.line(c, 45, 0, 61, 0, M.grip, 3.6); for (let j = 50; j <= 58; j += 3) this.line(c, j, -2, j - 2, 2, M.wire, 1.6);
      this.stroke(c, B.guard, M.guardDark, 3); this.fill(c, B.guard, M.guard); this.oval(c, 61, 0, 3, 3, M.pommel); this.oval(c, 60, -1, 1.6, 1.6, M.shine); this.oval(c, 45, 0, 3, 3, B.stoneDark); this.oval(c, 45, -.5, 2, 2, B.stone);
    }, s, s, turn);
  }
  portrait(c, x, y, who, p) {
    const D = T.target[27], k = S.kinds[S.people[who].kind], b = k.box, w = (b[2] - b[0]) / k.scale, h = (b[3] - b[1]) / k.scale, s = Math.min(D.picture.boxWidth / w, D.picture.boxHeight / h), dev = mix(D.developFrom, 1, p.on), glow = p.change < 1 ? 1 - p.change : 0;
    this.fog(c, x, y, D.lightX, D.lightY, D.light, D.lightOpacity * (1 + D.changeLight * glow)); const q = { ...k, scale: s }, fx = x - (b[0] + b[2]) / 2 / k.scale * s, fy = y - (b[1] + b[3]) / 2 / k.scale * s, flip = S.people[who].flip;
    this.sprite(c, this.silhouette(k, D.back), q, flip ? 2 * x - fx : fx, fy, D.backOpacity, flip); this.sprite(c, this.art[k.picture], q, flip ? 2 * x - fx : fx, fy, D.sprite, flip); if (dev < 1) this.sprite(c, this.silhouette(k, 'ink'), q, flip ? 2 * x - fx : fx, fy, 1 - dev, flip);
  }
  head(c, x, y, w, name, right, col) { const Q = T.plate; this.text(c, name, x + Q.pad, y + Q.nameAt, Q.name, 'cream', 560); if (right) this.text(c, right, x + w - Q.pad, y + Q.nameAt, Q.name, col, 700, 'right'); this.line(c, x + Q.pad, y + Q.ruleAt, x + w - Q.pad, y + Q.ruleAt, Q.rule, 1, Q.ruleOpacity); }
  act(c, x, y, w, word, right, col = 'cream', can = true) { this.group(c, can ? 1 : .45, () => this.key(c, x + T.plate.keyAt, y + T.plate.actAt, 'A')); this.text(c, word, x + T.plate.wordAt, y + T.plate.actAt, T.plate.line, 'cream', 700); if (right) this.text(c, right, x + w - T.plate.pad, y + T.plate.actAt, T.plate.chance, col, 750, 'right'); }
  plates(c) {
    const s = this.snap, W = T.words, Q = T.plate, taken = this.boxes(), st = num(this.st.target), pic = T.target[27].picture.width, hx = pos(...s.cells.hero)[0];
    if (s.target && !s.target.quiet) {
      const o = this.open('target', T.target[st]), q = s.target, b = this.body(q.who), man = S.people[q.who], beast = man.kind === 'beast', box = S.kinds[b.kind].box, photo = st === 27, bad = q.lone ? 'No way there' : q.short ? q.short + ' AP short' : null;
      const name = Math.ceil(this.wide(c, man.name, Q.name, 560)), w = Math.max(Q.target[0], name + 26, bad ? this.wide(c, bad, Q.line, 620) + 30 : 0) + (photo ? pic : 0), h = Q.target[1], away = b.x >= hx ? 1 : -1; let at;
      if (st === 29) {
        const D = T.target[29], tip = D.tip[beast ? 'beast' : 'man'], len = D.length * D.scale, side = d => { const ex = b.x + d * (tip[0] + len * Math.cos(D.angle)), ey = b.y + tip[1] - len * Math.sin(D.angle); return [d > 0 ? ex + D.plateGap : ex - D.plateGap - w, ey - h / 2 - 4, w, h, 0]; };
        const R = side(1), L = side(-1); at = this.place(away > 0 ? [R, [...L.slice(0, 4), 60]] : [L, [...R.slice(0, 4), 60]], taken);
        if (at.score > 2600) { taken.pop(); at = this.place(this.around(b.x, b.y, box, w + 52, h, Q.gap, away), taken); at.inside = true; }
        else { const d = at === R || at[0] > b.x ? 1 : -1, back = (1 - o[1].on) * D.enterBy + (o[1].change < 1 ? (1 - o[1].change) * D.changeBy : 0), turn = d > 0 ? -D.angle : Math.PI + D.angle; this.sword(c, b.x + d * tip[0] + Math.cos(turn) * back, b.y + tip[1] + Math.sin(turn) * back, turn, D.scale); }
      } else at = this.place(this.around(b.x, b.y, box, w, h, st === 26 && s.target.mirror ? Q.gapShadow : Q.gap, away), taken);
      const [x, y, pw] = at, in_ = at.inside ? 52 : photo ? pic : 0; this.plate(c, x, y, pw, h);
      if (photo) { this.portrait(c, x + 27, y + h / 2, q.who, o[1]); this.line(c, x + pic + 2, y + 8, x + pic + 2, y + h - 8, 'brass', 1); } if (at.inside) this.sword(c, x + 9, y + h / 2 + 8, -.35, T.target[29].inPlate.scale);
      this.head(c, x + in_, y, pw - in_, man.name); if (bad) this.text(c, bad, x + in_ + 13, y + 46, Q.line, W.short, 640); else this.act(c, x + in_, y, pw - in_, q.part, q.chance + '%');
    }
    const one = (who, w, h, draw) => { const b = this.body(who), photo = st === 27 && T.target.portraitInAction && who !== 'hero', full = w + (photo ? pic : 0), far = b.x >= hx ? 1 : -1, wide = num(this.st.spell) === 32 && s.spell ? 62 - S.kinds[b.kind].box[2] : st === 26 && s.target && s.target.mirror && s.target.who === who ? Q.gapShadow : Q.gap, [x, y] = this.place(this.around(b.x, b.y, S.kinds[b.kind].box, full, h, wide, far), taken); this.plate(c, x, y, full, h); if (photo) { this.portrait(c, x + 27, y + h / 2, who, this.phase(s.spell ? 'spell' : 'shot', T.target[27])); this.line(c, x + pic + 2, y + 8, x + pic + 2, y + h - 8, 'brass', 1); } draw(x + (photo ? pic : 0), y); };
    if (s.spell) { const q = s.spell, [w, h] = Q.spell; one(q.who, w, h, (x, y) => { this.head(c, x, y, w, S.people[q.who].name, q.friend ? (q.who === 'hero' ? 'Self' : 'Ally') : 'Foe', q.friend ? W.heal : W.harm); if (q.enough) this.act(c, x, y, w, q.friend ? 'Heal' : 'Harm', q.cost + ' AP'); else this.text(c, 'Too few points', x + 13, y + 46, Q.line, W.short, 640); }); }
    if (s.shot) { const q = s.shot, [w, h] = Q.shot; one(q.who, w, h, (x, y) => { this.head(c, x, y, w, S.people[q.who].name, q.block ? 'Blocked' : 'Clear', q.block ? W.blocked : W.clear); if (q.block || !q.enough) this.text(c, q.block ? q.block.what : 'Too few points', x + 13, y + 46, Q.line, q.block ? 'cream' : W.short, 640); else this.act(c, x, y, w, 'Shoot', q.chance + '%'); }); }
    if (s.area) {
      const a = s.area, [w, h] = Q.area, [mx, my] = pos(...a.middle), me = a.own.includes('hero'), n = a.own.length, risk = n ? (n === 1 ? (me ? 'You are in danger' : '1 ally in danger') : me ? `You and ${n - 1} ${n === 2 ? 'ally' : 'allies'} in danger` : n + ' allies in danger') : null;
      const word = risk || (a.foes.length ? (a.foes.length === 1 ? '1 foe caught' : a.foes.length + ' foes caught') : 'Nobody in it'), full = Math.max(w, this.wide(c, word, Q.line, 700) + 62);
      const [x, y] = this.keepSide(full, h, taken); this.plate(c, x, y, full, h);
      if (risk) this.sign(c, x + 25, y + 17, T.area[num(this.st.area)].sign, T.area.warning.inPlate, false); this.text(c, word, x + (risk ? 45 : 13), y + 17, Q.name + .8, risk ? W.danger : 'cream', risk ? 710 : 560); this.line(c, x + 13, y + 31, x + full - 13, y + 31, 'brass', 1, .8);
      if (a.enough) this.act(c, x, y, full, 'Throw', a.cost + ' AP'); else this.text(c, 'Too few points', x + 13, y + 46, Q.line, W.short, 640);
    }
    if (s.way) {
      const w = s.way, z = this.wayPlate(w, w.short ? w.paid : w.cells.length - 1), show = (at, str, col) => { this.plate(c, at[0], at[1], at[2], Q.price); this.text(c, str, at[0] + at[2] / 2, at[1] + Q.price / 2 + .5, 18, col, 680, 'center'); };
      const own = z.list[this.waySide()], first = this.place([own], [...taken]), stop = first.score - own[4] <= Q.keepSide ? first : this.place(z.list, [...taken]), pad = Q.priceGap - 4;
      if (w.paid) { taken.push([stop[0] - pad, stop[1] - pad, stop[2] + 2 * pad, Q.price + 2 * pad, 8]); show(stop, z.say, 'cream'); }
      if (w.short) { const say = `${w.cost} AP  \u00b7  ${w.short} short`, [x, y] = pos(...w.cells[w.cells.length - 1]), q = this.wayPlate(w, w.cells.length - 1, say), n = q.list[0][2], low = stop[1] + Q.price + Q.priceGap, high = stop[1] - Q.price - Q.priceGap;
        show(this.place([...q.list, ...(w.paid ? [[x + 34, low, n, Q.price, 10], [x - n / 2, low, n, Q.price, 30], [x + 34, high, n, Q.price, 50], [x - 34 - n, high, n, Q.price, 60], [x - n / 2, high, n, Q.price, 70]] : [])], taken), say, W.short); }
    }
    if (s.note) { const [x, y] = pos(...s.note.at), n = this.wide(c, s.note.text, 17, 600) + 26; this.stroke(c, this.rhomb(x, y, .6), 'ink', 3.4); this.stroke(c, this.rhomb(x, y, .6), 'dim', 1.6, .9, [4, 5]); const at = this.place([[x + 34, y + 2, n, 32], [x - 34 - n, y + 2, n, 32, 20], [x - n / 2, y + 22, n, 32, 40]], taken); this.plate(c, at[0], at[1], n, 32); this.text(c, s.note.text, at[0] + n / 2, at[1] + 16.5, 17, 'cream', 600, 'center'); }
  }

  // ======================================================== the edges of the screen
  order(c, dry) {
    const n = num(this.st.order), D = T.order[n], k = this.tr.line.order.now, p = this.phase('order', D), moved = p.change < 1 && this.motion === 'full' ? 1 - p.change : 0, mine = k.who[0] === 'hero';
    const lamp = this.motion === 'full' ? Math.min(p.on, p.change) : 1;
    const few = (finish(this.st.order) || D.usual) === 'b', Q = D.picture, Z = D.small, glow = this.motion === 'full' ? mix(T.faces.litFrom, 1, lamp) : 1;
    if (n === 36) {
      const names = k.names.map((q, i) => i || !mine ? q : 'Your turn'), wide = (q, i) => Math.ceil(this.wide(c, q, D.text, i ? 560 : 750));
      const w = names.map((q, i) => i ? D.pad + Z.number + (few ? 4 : Z.size + Z.gap) + wide(q, i) + D.pad : Q.at + Q.size + Q.gap + wide(q, i) + D.pad), more = k.more ? '+' + k.more : '', last = more ? Math.ceil(this.wide(c, more, D.text, 560)) + 2 * D.pad + D.gap : 0, sum = w.reduce((a, b) => a + b, 0) + D.gap * (w.length - 1) + last; let x = Math.round(640 - sum / 2);
      this.edgeBoxes.push([x - 6, D.y - 4, w[0] + 12, D.firstHeight + 8], [x + w[0], D.y - 4, sum - w[0] + 6, D.height + 8]); if (dry) return;
      names.forEach((q, i) => {
        this.plate(c, x + moved * D.slide, D.y, w[i], i ? D.height : D.firstHeight);
        if (!i) {
          const a = x + Q.at + Q.size + Q.gap; this.face(c, x + Q.at, D.y + Q.at, Q.size, k.who[0], glow);
          this.line(c, a, D.y + D.lineAt, x + w[0] - D.pad, D.y + D.lineAt, 'gold', D.line, mix(D.lineFrom, 1, lamp)); this.text(c, q, a, D.y + D.firstTextAt, D.text, 'gold', 750);
        } else {
          this.text(c, i + 1 + '', x + D.pad, D.y + D.textAt, D.text, 'dim', 560); const a = x + D.pad + Z.number; if (!few) this.face(c, a, D.y + Z.at, Z.size, k.who[i]); this.text(c, q, a + (few ? 4 : Z.size + Z.gap), D.y + D.textAt, D.text, 'cream', 560);
        }
        x += w[i] + D.gap;
      });
      if (more) { this.plate(c, x + moved * D.slide, D.y, last - D.gap, D.height); this.text(c, more, x + D.pad, D.y + D.textAt, D.text, 'dim', 560); }
    } else {
      this.edgeBoxes.push([D.x - 6, D.y - 6, D.width + 12, D.height + 12]); if (dry) return; const y = D.y, r = D.x + D.width - 14;
      this.plate(c, D.x, y + moved * D.rise, D.width, D.height); this.group(c, D.lightOpacity * mix(D.lightFrom, 1, lamp), () => { c.fillStyle = this.col(D.light); c.fillRect(D.x + 5, y + 5 + moved * D.rise, D.width - 10, D.rule - 7); });
      this.face(c, D.x + Q.at, y + Q.at, Q.size, k.who[0], glow); this.text(c, mine ? 'You' : k.names[0], D.x + Q.at + Q.size + Q.gap, y + D.rows[0] - D.nameUp, D.firstText, 'gold', 760); this.text(c, 'Now', D.x + Q.at + Q.size + Q.gap, y + D.rows[0] + D.nowDown, D.text - 1, 'cream', 600); if (k.more) this.text(c, '+' + k.more, r, y + D.rows[0] + D.nowDown, D.text - 1, 'dim', 600, 'right');
      this.line(c, D.x + 12, y + D.rule, D.x + D.width - 12, y + D.rule, 'brass', 1);
      [1, 2, 3].forEach(i => { this.text(c, i === 1 ? 'Next' : i + 1 + '', D.x + 14, y + D.rows[i], D.text - 1, 'dim', 600); if (!few) this.face(c, r - Z.size, y + D.rows[i] - Z.size / 2, Z.size, k.who[i]); this.text(c, k.names[i], r - (few ? 0 : Z.size + Z.gap), y + D.rows[i], D.text, 'cream', 600, 'right'); });
    }
  }
  // The lamps that run while another one acts: three of twenty, seven apart, and as even over fewer.
  running(all) { const O = T.points.others, i = this.motion === 'full' ? Math.floor(this.t / O.step) % all : 0, apart = Math.max(1, Math.round(O.apart * all / O.lamps)); return [i, (i + apart) % all, (i - apart + all) % all]; }
  // The numbers of the points in their variant, and where the lower left corner stands in a size of the text: health over fatigue, the points at their right and as high as both; the foot stays, larger text makes all three higher.
  pointsNow() { const P = T.points, n = num(this.st.points); if (n !== 38) return P[n]; const one = P[38][finish(this.st.points) || P[38].usual]; return { ...P[38], ...one, ...(this.st.text > 1 ? one.large : {}) }; }
  corner(st = this.st) { const V = T.vitals, z = st.text || 1, grow = (z - 1) * V.text, high = V.height + grow, all = 2 * high + V.gap, y = V.y + 2 * V.height + V.gap - all; return { z, grow, high, all, y, x: V.x + V.width + V.beside }; }
  points(c, dry) {
    const n = num(this.st.points), P = T.points, D = this.pointsNow(), V = T.vitals, K0 = this.corner(), { x, y: top, z: size } = K0; this.edgeBoxes.push([V.x - 6, top - 6, V.width + 12, K0.all + 12]); const o = this.open('points', D); this.edgeBoxes.push([x - 6, top - 6, D.width + 12, K0.all + 12]); if (dry || !o) return;
    const y = n === 38 ? top : top + (K0.all - D.inner) / 2;      // the window of 39 stands in the middle of its plate
    const [k, p, alpha] = o, was = p.track.before, before = was && !was.other ? was : null, fade = p.change < 1 ? 1 - p.change : 0, W = T.words;
    const sum = k.other ? k.other + ' ' + P.others.word : k.items.length ? k.items.map(i => i.join('  ')).join('   ') : 'Action points', rest = k.other ? '' : k.missing ? k.missing + ' AP short' : k.left + ' AP left', restCol = k.missing ? W.short : 'cream';
    this.group(c, alpha, () => {
      this.plate(c, x, top, D.width, K0.all);
      if (n === 38) {
        const N = D.pictures, own = (finish(this.st.points) || P[38].usual) === 'b', all = own ? Math.min(k.other ? k.most : Math.max(k.most, k.have + k.missing), P.most) : P.most, run = k.other ? this.running(all) : [];
        const grow = K0.all - 2 * V.height - V.gap, room = D.width - 30 - (rest ? 14 : 0), fits = Math.min(size, room / (this.wide(c, sum, D.text, 600) + (rest ? this.wide(c, rest, D.rest, 740) : 0))), at0 = y + D.textAt + grow * .3;
        this.text(c, sum, x + 15, at0, D.text * fits, 'cream', 600); if (rest) this.text(c, rest, x + D.width - 15, at0, D.rest * fits, restCol, 740, 'right'); if (this.fits) this.fits.push(fits / size);
        const gaps = Math.ceil(all / D.group) - 1, long = (all - 1) * D.step + D.lamp + gaps * D.groupGap, z = Math.min(1, (D.width - 2 * D.margin) / (long + 2 * D.end)), d = D.lamp * z, left = x + (D.width - long * z) / 2, my = y + D.lampsAt + grow * .75, at = j => left + (j * D.step + Math.floor(j / D.group) * D.groupGap) * z;
        const pic = (q, X, w, h) => c.drawImage(this.art[this.theme + '.' + q], X, my - h / 2, w, h), lamp = (q, j) => pic(q, at(j), d, d), halo = (q, j, a) => { c.save(); c.globalCompositeOperation = 'lighter'; c.globalAlpha *= a; pic(q, at(j) - d / 2, 2 * d, 2 * d); c.restore(); };
        pic(N.rod, left, long * z, d); for (const side of [1, -1]) { c.save(); c.translate(x + D.width / 2, 0); c.scale(side, 1); pic(N.end, -long * z / 2 - D.end * z, D.end * z, D.end * z); c.restore(); }
        for (let j = 1; j < all; j++) { const wide = j % D.group === 0, w = d * (wide ? .5 : .25); pic(wide ? N.cross : N.joint, (at(j - 1) + d + at(j) - w) / 2, w, d); }
        const on = mix(D.glowFrom, 1, p.on), lit = (j, a) => { this.group(c, a, () => lamp(N.left, j)); halo(N.leftHalo, j, D.leftHaloOpacity * a); };
        for (let j = 0; j < all; j++) {
          const full = k.other ? run.includes(j) : j < k.left, will = !k.other && !full && j < k.have, short = !k.other && j >= k.have && j < k.have + k.missing; lamp(N.off, j);
          if (short) { this.group(c, on, () => lamp(N.missing, j)); halo(N.missingHalo, j, D.missingHaloOpacity * on); } else if (full) lit(j, on);
          else { if (will) lamp(N.planned, j); if (fade && before && j < before.left) lit(j, fade); }
        }
      } else if (k.other) {
        this.text(c, sum, x + D.width / 2, y + 22, 18, 'cream', 600, 'center'); const K = D.tick, at = j => K.margin + j * K.step + K.groupGap * Math.floor(j / K.group), run = this.running(P.others.lamps);
        for (let j = 0; j < P.others.lamps; j++) { c.fillStyle = run.includes(j) ? P.colours.left : K.off; c.fillRect(x + at(j), y + K.at, K.width, K.height); }
      } else {
        const [wx, wy, ww, wh] = D.window, X = x + wx, Y = y + wy, light = k.missing ? P.colours.missing : P.colours.left, out = !k.missing && !k.left; this.text(c, k.have + '', x + 30, y + 30, D.number, 'cream', 700, 'center'); this.line(c, x + 52, y + 10, x + 52, y + 50, 'brass', 1);
        const two = k.items.length > 1; if (k.items.length) k.items.forEach((i, j) => { const say = `\u2212${i[1]} ${i[0].toLowerCase()}`, size = two ? 16.5 : 19, b = y + (two ? 18 + 23 * j : 28); this.text(c, say, x + 66, b, size, 'cream', 580); this.line(c, x + 67, b + size * .62, x + 65 + this.wide(c, say, size, 580), b + size * .62, P.colours.planned, D.underline * .75); }); else this.text(c, 'points', x + 66, y + 30, 18, 'dim', 560);
        this.group(c, D.windowOpacity, () => { c.fillStyle = D.windowDark; c.fillRect(X, Y, ww, wh); }); const g = mix(D.lightFrom, 1, p.on);
        if (fade) { c.save(); c.beginPath(); c.rect(X, Y, ww, wh); c.clip(); const q = Y + wh * (1 - fade), gr = c.createLinearGradient(0, q - 16, 0, q + 16); gr.addColorStop(0, rgba(light, 0)); gr.addColorStop(.5, rgba(light, D.gleamOpacity)); gr.addColorStop(1, rgba(light, 0)); c.fillStyle = gr; c.fillRect(X, q - 16, ww, 32); c.restore(); }
        this.line(c, X + 2, Y, X + ww - 2, Y, '#050504', 2); for (let j = 0; j < 5; j++) for (const q of [7, ww - 10]) this.line(c, X + q, Y + 15 + 4 * j, X + q + 3, Y + 15 + 4 * j, 'brass', 1.2); this.line(c, X - 1, y + 8, X - 1, y + 52, 'brass', 1);
        this.group(c, g, () => { if (out) this.line(c, X + 4, Y + wh - 1, X + ww - 4, Y + wh - 1, D.tick.off, D.underline); else this.fog(c, X + ww / 2, Y + wh, ww / 2, 9, light, .45); out ? 0 : k.missing ? this.line(c, X + 4, Y + wh - 1, X + ww - 4, Y + wh - 1, light, D.underline, 1, [5, 6]) : this.line(c, X + 4, Y + wh - 1, X + ww - 4, Y + wh - 1, light, D.underline); this.text(c, k.missing ? k.missing + ' short' : k.left + ' AP', X + ww / 2, y + 29, k.missing ? D.short : D.rest, restCol, 740, 'center'); });
      }
    });
  }
  // Where the row of the active spells begins: the top of all that stands in the lower left corner. spells: its going, set by scene.js.
  rowTop() { const top = this.corner().y, s = this.spells && this.spells.state; return s ? top - Math.max(0, this.rowHigh(s)) : top; }
  rowHigh(s) { const ui = new PadPrototype.Ui(null, this.art, this.st, this.spells, this.spells.now); ui.level = { name: 'page' }; const h = ui.activeHigh(s, T.vitals.width * 1.5) / 1.5; return h ? h : 0; }
  // Health and fatigue: a plate for each, the name, a small number, the bar.
  vitals(c) {
    const V = T.vitals, B = V.bar, { z, grow, high, y: top } = this.corner(), s = this.spells && this.spells.state; this.edgeBoxes.push([V.x - 6, this.rowTop() - 4, V.width + 12, top - this.rowTop() + 4]); [V.health, s ? { ...V.fatigue, now: s.fatigue } : V.fatigue].forEach((q, i) => {
      const y = top + i * (high + V.gap), X = V.x + B.side, w = V.width - 2 * B.side, Y = y + B.at + grow, mid = y + V.textAt + grow / 2, fill = (l, n) => { const g = c.createLinearGradient(0, Y, 0, Y + B.height); l.forEach((s, j) => g.addColorStop(j / (l.length - 1), s)); c.fillStyle = g; c.fillRect(X, Y, n, B.height); };
      this.plate(c, V.x, y, V.width, high); this.text(c, q.name, V.x + V.pad, mid, V.text * z, 'cream', 600); this.text(c, `${q.now} of ${q.full}`, V.x + V.width - V.pad, mid, V.number * z, 'cream', 560, 'right');
      if (i && s && s.spells.list.length) { const A = PadPrototype.active, a = V.x + V.pad + this.wide(c, q.name, V.text * z, 600), b = V.x + V.width - V.pad - this.wide(c, `${q.now} of ${q.full}`, V.number * z, 560), low = A.low(s), say = A.cost(s), size = Math.min(V.number * z, V.number * z * (b - a - 12) / this.wide(c, say, V.number * z, 620)); this.group(c, low ? A.pulse(this.motion, this.t) : 1, () => this.text(c, say, (a + b) / 2, mid, size, low ? PadPrototype.colour(this.theme, 'line') : 'dim', 620, 'center')); }      // what the active spells cost
      c.save(); fill(q.trough, w); fill(q.rows, w * clamp(q.now / q.full)); c.globalAlpha *= B.edgeOpacity; c.strokeStyle = this.col(B.edge); c.lineWidth = B.edgeWidth; c.strokeRect(X - .5, Y - .5, w + 1, B.height + 1); c.restore();
    });
  }
  edge(c) {
    const s = this.snap; this.vitals(c);
    const K = T.clock, when = [K.day, K.time, K.date].join(K.between), n = Math.ceil(this.wide(c, when, K.text, 600)) + 2 * K.pad; this.plate(c, K.right - n, K.y, n, K.height); this.text(c, when, K.right - n / 2, K.y + K.height / 2 + .5, K.text, 'cream', 600, 'center'); this.edgeBoxes.push([K.right - n - 6, K.y - 6, n + 12, K.height + 12]);
    const row = s.order.who[0] !== 'hero' || this.spells && this.spells.layers.length > 1 ? [] : [...(s.word ? [['A', s.word, s.can]] : []), ['B', 'Cancel', s.command !== 'none'], ['RB', 'Next foe', true], ['Y', 'End turn', true]]; const size = 17 * (this.st.text || 1); let w = row.map(q => Math.ceil(this.wide(c, q[1], size)) + 56), a = 1240 - w.reduce((p, q) => p + q + 5, -5);
    this.edgeBoxes.push([a - 4, 652, 1244 - a, 46]); row.forEach(([k, q, can], i) => { this.plate(c, a, 655, w[i], 36); this.group(c, can ? 1 : .45, () => { this.key(c, a + 24, 673, k); this.text(c, q, a + 46, 673.5, size, 'cream', 600); }); a += w[i] + 5; });
    this.strip(c);
  }
  // How bright a burning lamp is, about 1, and how a new one blinks before it catches. Times in milliseconds.
  flicker(i) {
    const F = T.experience.flicker, [a, b, m, n] = F.turns, t = this.t % F.loop; let q = 0; for (let k = 0; k < 5; k++) q += Math.sin(TAU * (t * (a + b * k + m * i % n) / F.loop % 1) + i * 1.9 + k * 2.3);
    const s = (t + i * F.apart + 10700) % F.dipEvery - F.dipEvery / 2; return 1 + F.tremble * q - F.dip * Math.exp(-s * s / (F.dipWidth * F.dipWidth));
  }
  struck(ms) {
    const K = T.experience.strike; if (ms === undefined || ms >= K.time) return 1; if (ms < 0) return 0; let q = 0; for (const [at, dies, bright] of K.blinks) if (ms >= at) q = Math.max(q, bright * Math.exp((at - ms) / dies));
    if (ms > K.catches) { const w = (ms - K.catches) / (K.time - K.catches); q = Math.max(q, 1 - (1 - w) ** 4 + K.over * Math.sin(Math.PI * w) * (1 - w)); } return q * K.power + Math.min(ms / 120, 1) * (1 - K.power);
  }
  strip(c) {
    const D = T.experience, N = D.line, U = D.current, G = D.pictures, full = this.motion === 'full', q = S.strip(this.xp, this.t, full), L = S.hash, art = n => this.art[this.theme + '.' + n], pic = (n, i, r = 0) => c.drawImage(art(n), D.x + i * D.step - r, D.y - r, D.width + 2 * r, D.height + 2 * r);
    const add = f => { c.save(); c.globalCompositeOperation = 'lighter'; f(); c.restore(); }, soft = (x, y, rx, ry, col, a) => this.fog(c, x, y, rx, ry, col, a), bit = (x, y, a) => { c.globalAlpha = clamp(a); c.fillStyle = U.sparkColour; c.fillRect(x - U.sparkSize / 2, y - U.sparkSize / 2, U.sparkSize, U.sparkSize); };
    for (let i = 0; i < D.lamps; i++) { pic(G.off, i); if (i >= q.lamps) continue; const b = full ? this.struck(q.struck[i]) * this.flicker(i) : 1; this.group(c, Math.min(b, 1), () => pic(G.lit, i)); add(() => { c.globalAlpha = Math.min(1, D.haloOpacity * b); pic(G.halo, i, G.room); if (b > 1) { c.globalAlpha = (b - 1) * D.over; pic(G.lit, i); } }); }
    const end = N.x + N.width * q.line / 100, y = N.y; this.line(c, N.x, y, N.x + N.width, y, N.edge, N.grooveWidth + 2 * N.edgeWidth, N.edgeOpacity); this.line(c, N.x, y, N.x + N.width, y, N.groove, N.grooveWidth);
    if (q.line > 0) { for (const [col, w, off] of N.rows) { c.fillStyle = col; c.fillRect(N.x, y + off - w / 2, end - N.x, w); } }
    if (full) add(() => {
      if (q.line > 0) {
        const g = q.grows ? 1 : 0, way = end - N.x + 2 * U.room; c.save(); c.beginPath(); c.rect(N.x, y - 12, end - N.x, 24); c.clip(); c.globalAlpha = U.rest + U.growing * g; c.fillStyle = N.glow; c.fillRect(N.x, y - U.glowHeight / 2, end - N.x, U.glowHeight); c.globalAlpha = 1;
        for (const half of [0, .5]) { const x = N.x - U.room + (this.t / U.every + half) % 1 * way; soft(x, y, U.reach * 1.6, U.glowHeight, N.glow, U.glowOpacity); soft(x, y, U.reach * 1.6, 2.2, U.core, U.coreOpacity); } c.restore();
        const r = g ? U.tipGrows : U.tipRadius; soft(end, y, r, r * .6, U.tip, g ? U.tipGrowsOpacity : U.tipOpacity + U.tipBeat * Math.sin(TAU * (this.t / U.tipEvery % 1)));
        if (g) for (let i = 0; i < U.sparks; i++) { const life = this.t / U.sparkTime + i / U.sparks, n = Math.floor(life), a = life - n; bit(end - 3 - U.sparkFar * a * L(n, i), Math.min(y + 4, y + (L(n, i + 9) - .8) * 16 * a + 7 * a * a), 1 - a); }
      }
      const K = D.spark, ms = q.sinceEnd, x = N.x + N.width; if (ms < K.time) soft(x, y, K.radius, K.radius / 2, U.tip, K.opacity * (1 - ms / K.time));
      if (ms < K.flies) for (let i = 0; i < K.sparks; i++) { const a = mix(-3, .1, L(i, 3)), far = mix(K.far[0], K.far[1], L(i, 5)) * (1 - Math.exp(-ms / 200)), s = ms / 1000; bit(x + far * Math.cos(a), y + far * Math.sin(a) * .8 + K.falls * s * s, 1 - ms / K.flies); }
    });
    // The note of a new level stands over the two bars, and over the cell that is pointed at when that one lies there.
    const M = D.levelNote, say = [], left = ms => this.motion === 'off' ? 1 : clamp((M.time - ms) / M.fade); let a = 0;
    if (q.sinceLevel < M.time) { say.push(`${M.word}:  ${q.level}`); a = left(q.sinceLevel); } if (q.sum && q.sinceSum < M.time) { say.push(`${M.award}  +${q.sum * D.gain.worth}`); a = Math.max(a, left(q.sinceSum)); }
    if (a) { const text = say.join(M.between), w = Math.ceil(this.wide(c, text, 18, 740)) + 28; const [px, py] = pos(...this.snap.cursor), rw = T.cell.width / 2, top = py - VIEW.top - T.cell.height / 2, low = this.rowTop() - M.over - M.height, y = px - rw < M.x + w + 6 && px + rw > M.x - 6 && top < low + M.height + 6 && top + T.cell.height > low - 6 ? top - M.over - M.height : low; this.group(c, a, () => { this.plate(c, M.x, y, w, M.height); this.text(c, text, M.x + w / 2, y + M.height / 2 + .5, 18, 'cream', 740, 'center'); }); this.edgeBoxes.push([M.x - 6, y - 6, w + 12, M.height + 12]); }
  }

  // ======================================================== a frame
  frame(out, t, tracks, state, st) {
    this.fit(out.width); this.t = t; this.tr = tracks; this.snap = tracks.snap; this.st = st; this.theme = st.theme; this.th = T.themes[st.theme]; this.motion = st.motion; this.bodies = S.bodies(state, t); this.xp = state.xp;
    // the ground with its marks is kept until something on it changes
    const moving = ['reach', 'way', 'target', 'area'].map(l => { const k = tracks.line[l], D = T[l][num(st[l])]; if (!k.now && !k.gone) return ''; const p = this.phase(l, D); return [p.in, p.a, p.change, k.gone ? p.out : 1].map(x => x.toFixed(3)).join(); }).join('|');
    const o = this.tr.line.target.now || this.tr.line.target.gone, b = o && this.body(o.who), sign = [tracks.id, tracks.rev, JSON.stringify(st), moving, b ? b.x + ',' + b.y : ''].join('#');
    if (sign !== this.lastSign) {
      this.lastSign = sign; this.groundRuns++; const g = this.g = this.G.getContext('2d'); g.setTransform(1, 0, 0, 1, 0, 0); g.globalAlpha = 1; g.globalCompositeOperation = 'source-over'; this.world(g); g.drawImage(this.art.ground, 0, 0, 1280, 800);
      this.darkGround(); this.reach(); this.area(); this.ownShadow(); this.way();
    }
    const c = out.getContext('2d', { alpha: false }); c.setTransform(1, 0, 0, 1, 0, 0); c.globalAlpha = 1; c.drawImage(this.G, 0, 0);
    this.world(c); this.standing(c); this.wayAbove(c); this.spell(c); this.shot(c); this.areaAbove(c);
    this.edgeBoxes = []; c.save(); c.setTransform(this.k, 0, 0, this.k, 0, 0); this.edge(c); this.order(c); this.points(c); c.restore();
    this.plates(c);
  }
}
window.FightDraw = Draw; window.FightView = VIEW;
})();
