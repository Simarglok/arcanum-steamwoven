/* The scene `fight`, the example turn: the ground, who stands where, what a turn costs. It stands in for the game: the drawing (draw.js) gets only the snapshot made here.
   Chances, prices and the ground are made up for the example. */
(() => {
'use strict';
const T = window.FIGHT_MARKS, W = T.cell.width / 2, H = T.cell.height / 2;
const pos = (u, v) => [640 + (u + v) * W, 400 + (u - v) * H], key = c => c[0] + ',' + c[1], cellOf = k => k.split(',').map(Number);
const at = (x, y) => { const a = (x - 640) / W, b = (y - 400) / H; return [Math.round((a + b) / 2), Math.round((a - b) / 2)]; };

const ground = new Set();
for (const [u, from, to] of [[-5, 5, 8], [-4, 6, 8], [-3, 6, 9], [-2, -12, -11], [-2, 6, 9], [-1, -13, -11], [-1, 5, 9], [0, -13, 13], [1, -13, 14], [2, -11, 13], [3, 4, 11]])
  for (let v = from; v <= to; v++) ground.add(u + ',' + v);
ground.delete('1,1'); ground.delete('2,6');      // the two trunks

// Health, fatigue and the points stand along the foot. In the game the view would move; here the cursor does not go to cells nearer to them than way.request.clearOfEdge.
{ const R = T.way.request, V = T.vitals, far = R.clearOfEdge, right = V.x + V.width + V.beside + T.points[38].a.width, top = V.y + 40; for (const k of [...ground]) { const [x, y] = pos(...cellOf(k)); if (x - R.size < right + far && y + R.size / 2 > top - far || x - R.size < V.x + V.width + far && y + R.size / 2 > top - far - T.active.over - T.active.height) ground.delete(k); } }      // 40: what a 16:9 screen cuts off at the top

// What stops a shot: where it stands on the ground, and the line of the trunk on the screen.
const trunks = [{ cell: [0.6, 1.0], radius: 0.66, line: [[690, 250], [703, 392]] }, { cell: [2.06, 5.81], radius: 0.5, line: [[957, 190], [955, 325]] }];

// Pictures have 2 pixels a unit of their source (the wolf 4); `foot` is in those source units.
const kinds = {
  hero: { picture: 'hero', density: 2, size: [162, 160], foot: [93, 151], scale: 0.56, box: [-22, -84, 22, 2] },
  man: { picture: 'man', density: 2, size: [66, 170], foot: [31, 156], scale: 0.59, box: [-15, -90, 16, 3] },
  beast: { picture: 'wolf', density: 4, size: [44, 42], foot: [21, 32], scale: 1, box: [-17, -27, 19, 5] }
};
const people = {
  hero: { name: 'You', kind: 'hero', side: 'hero', face: 'face-hero' },
  bandit: { name: 'Bandit', kind: 'man', side: 'foe', strike: { Head: 45, Arms: 58, Torso: 76, Legs: 52 }, shoot: 68 },
  scout: { name: 'Virgil', kind: 'man', side: 'friend', flip: true, face: 'face-virgil' },
  wolf: { name: 'Ailing Wolf', kind: 'beast', side: 'foe', strike: { Head: 57, Torso: 83, Legs: 61 }, shoot: 71 },
  grey: { name: 'Grey Wolf', kind: 'beast', side: 'foe', flip: true, strike: { Head: 51, Torso: 78, Legs: 55 }, shoot: 59 }
};
const turns = ['hero', 'wolf', 'bandit', 'scout', 'grey'], shownTurns = T.order.shown, price = { strike: 2, shoot: 3, spell: 3, throw: 4 }, most = 7;
const around = [[1, 0], [-1, 0], [0, 1], [0, -1], [1, 1], [-1, -1], [1, -1], [-1, 1]];
const same = (a, b) => a && b && a[0] === b[0] && a[1] === b[1];

function distances(from, taken) {
  const d = new Map([[key(from), 0]]), q = [from];
  for (let i = 0; i < q.length; i++) for (const [a, b] of around) {
    const n = [q[i][0] + a, q[i][1] + b], k = key(n);
    if (ground.has(k) && !taken.has(k) && !d.has(k)) { d.set(k, d.get(key(q[i])) + 1); q.push(n); }
  }
  return d;
}
// The shortest way that keeps nearest to the straight line.
function wayTo(d, from, to) {
  if (!d.has(key(to))) return null;
  const line = ([u, v]) => Math.abs((to[0] - from[0]) * (v - from[1]) - (to[1] - from[1]) * (u - from[0]));
  const way = [to]; let c = to;
  while (d.get(key(c)) > 0) {
    let best = null, score = Infinity;
    for (const [a, b] of around) { const n = [c[0] + a, c[1] + b]; if (d.get(key(n)) === d.get(key(c)) - 1) { const s = line(n); if (s < score) { score = s; best = n; } } }
    way.unshift(c = best);
  }
  return way;
}
function sight(from, to) {        // the first thing in the way: the part of the line before it
  const du = to[0] - from[0], dv = to[1] - from[1], L = du * du + dv * dv; let found = null;
  if (!L) return null;
  for (const t of trunks) {
    const f = ((t.cell[0] - from[0]) * du + (t.cell[1] - from[1]) * dv) / L;
    if (f > 0.05 && f < 0.95 && Math.hypot(from[0] + du * f - t.cell[0], from[1] + dv * f - t.cell[1]) < t.radius && (!found || f < found.part)) found = { part: f, what: 'Tree in the way', line: t.line };
  }
  const n = Math.ceil(Math.sqrt(L) * 6);
  for (let i = 1; i < n; i++) {
    const f = i / n, c = [Math.round(from[0] + du * f), Math.round(from[1] + dv * f)], k = key(c);
    if (!ground.has(k) && k !== '1,1' && k !== '2,6') { if (!found || f < found.part) found = { part: f, what: 'Rock in the way' }; break; }
  }
  return found;
}

// A trunk close at the left of a low creature would cover its second shadow.
const crowded = c => { const [x, y] = pos(...c); return trunks.some(t => { const d = x - t.line[1][0], h = t.line[1][1] - y; return d > 0 && d < 50 && Math.abs(h) < 45; }); };

// Experience: how many lamps burn and how far the line is, at a progress in thousandths.
const X = T.experience;
function parts(progress) { const q = Math.floor(progress * X.parts / 10), lamps = Math.min(X.lamps, Math.floor(q / 100)); return { lamps, line: Math.min(100, q - lamps * 100) }; }
// The runs of the line for an award. Every full line lights one lamp; the eleventh of a level brings the new level. `all` counts the parts from level 0.
function runs(xp) {
  const to = parts(xp.progress), run = (a, b) => X.shortRun + (X.longRun - X.shortRun) * Math.abs(b - a) / 100, r = { all: xp.from.level * X.parts + xp.from.lamps, line: xp.from.line, to: to.line, first: 0, each: X.extraRun, many: false }, end = xp.level * X.parts + to.lamps;
  r.full = end - r.all; r.last = run(r.full ? 0 : r.line, r.to); if (r.full) r.first = run(r.line, 100);
  if (r.full > 1) {
    r.last = Math.min(r.last, X.shortRun); const room = X.batchLimit - (r.full - 1) * r.each - r.last;
    if (room >= r.each) r.first = Math.min(r.first, room);
    else { r.many = true; r.won = r.full - 1; r.all = end - 1; r.line = 0; r.full = 1; r.first = X.batchLimit - r.last; }
  }
  return r;
}
// What the strip shows at a moment. The award itself counts at once; only the drawing takes time.
function strip(xp, t, moves) {
  const age = t - xp.t, none = Infinity, to = parts(xp.progress), up = xp.level > xp.from.level, R = runs(xp), soft = q => { q = Math.max(0, Math.min(1, q)); return q * q * (3 - 2 * q); };
  const r = { lamps: to.lamps, line: to.line, level: xp.level, sinceEnd: none, sinceLevel: up ? age : none, struck: [], grows: false, sum: R.many ? xp.sum : 0, sinceSum: age };
  if (!moves) return r;
  const at = n => R.first + (n - 1) * R.each, done = R.full && age >= R.first ? Math.min(R.full, 1 + Math.floor((age - R.first) / R.each)) : 0, all = R.all + done;
  r.lamps = all % X.parts; r.level = Math.floor(all / X.parts); r.sinceLevel = none; if (done) r.sinceEnd = age - at(done);
  for (let n = 1; n <= done; n++) { const i = (R.all + n) % X.parts; if (!i) { r.sinceLevel = age - at(n); r.struck = []; } else r.struck[i - 1] = age - at(n); }
  if (R.many) { for (let n = 0; n < R.won; n++) { const i = (R.all - n) % X.parts; if (!i) break; r.struck[i - 1] = age; } if (up && r.sinceLevel === none) r.sinceLevel = age; }
  const from = done ? 0 : R.line, goal = done < R.full ? 100 : R.to, time = done < R.full ? (done ? R.each : R.first) : R.last, q = (age - (done ? at(done) : 0)) / time;
  r.line = from + (goal - from) * soft(q); r.grows = q < 1; return r;
}
function gain(xp, by, t) {
  const from = strip(xp, t, true); let level = xp.level, progress = xp.progress + by; while (progress >= 1000) { progress -= 1000; level++; }
  return { t, level, progress, from, sum: (from.grows ? xp.sum : 0) + by };
}

const begin = () => ({ turn: 'hero', points: most, command: 'none', cursor: [0, 0], part: 'Torso', cells: { ...T.loop.start }, walk: null, home: null, xp: { t: -1e9, ...X.begin, sum: 0, from: { ...parts(X.begin.progress), level: X.begin.level } } });
function patch(s, p, t) {
  const n = { ...s, ...p };
  if (p.walk) { n.cells = { ...s.cells, [p.walk.who]: p.walk.path[p.walk.path.length - 1] }; n.walk = { ...p.walk, t }; }
  if (p.gain) { n.xp = gain(s.xp, p.gain, t); delete n.gain; }
  if (p.home) n.home = { t, time: p.home, from: s.cells };
  return n;
}
const whoAt = (s, c) => Object.keys(s.cells).find(w => same(s.cells[w], c)) || null;

// The picture of the fight: everything a mark shows, nothing of how it looks.
function snapshot(s) {
  const first = turns.indexOf(s.turn), order = turns.slice(0, shownTurns).map((_, i) => turns[(first + i) % turns.length]);
  const snap = { cells: s.cells, cursor: s.cursor, command: s.command, order: { key: s.turn, who: order, names: order.map(w => people[w].name), more: turns.length - order.length }, points: null, reach: null, way: null, target: null, area: null, spell: null, shot: null, note: null, can: false, word: '' };
  if (s.turn !== 'hero') { snap.points = { key: 'other', other: people[s.turn].name, most }; return snap; }
  const hero = s.cells.hero, taken = new Set(Object.entries(s.cells).filter(([w]) => w !== 'hero').map(([, c]) => key(c)));
  // What the turn has, what the step or blow takes, and what is missing when the plan costs more than there is. `sum`: what is paid in the end; a plan that is too dear shows its whole cost in `items`.
  const spend = (items, plan = items) => { const add = l => l.reduce((a, i) => a + i[1], 0), cost = add(plan), missing = Math.max(0, cost - s.points); snap.points = { key: s.points + ':' + plan.join(), most, have: s.points, items: plan, sum: add(items), missing, left: Math.max(0, s.points - cost) }; };
  spend([]);
  if (s.command === 'none') return snap;
  const who = whoAt(s, s.cursor), body = who && people[who];
  if (s.command === 'move' || s.command === 'throw') {
    const d = distances(hero, taken), all = [...d.keys()].filter(k => d.get(k) <= s.points), near = all.filter(k => d.get(k) <= s.points - price.strike);
    snap.reach = { key: key(hero) + ':' + s.points + ':' + [...taken].join(';'), all: new Set(all), near: new Set(near), steps: d, hero };
    if (s.command === 'move' && who !== 'hero') {
      let to = s.cursor;
      if (body) to = around.map(([a, b]) => [s.cursor[0] + a, s.cursor[1] + b]).filter(c => d.has(key(c))).sort((p, q) => d.get(key(p)) - d.get(key(q)) || Math.hypot(...pos(...p).map((x, i) => x - pos(...hero)[i])) - Math.hypot(...pos(...q).map((x, i) => x - pos(...hero)[i])))[0];
      const cells = to && wayTo(d, hero, to), steps = cells ? cells.length - 1 : 0;
      if (cells && steps) {
        const paid = Math.min(steps, s.points);
        snap.way = { key: cells.map(key).join(' ') + ':' + paid, cells, paid, cost: steps, short: steps - paid, before: body && body.side === 'foe' ? who : null };
      }
      if (body && body.side === 'foe') {
        const parts = Object.keys(body.strike), part = parts.includes(s.part) ? s.part : 'Torso', sum = steps + price.strike, short = Math.max(0, sum - s.points);
        snap.target = { key: who + ':' + part, who, part, mirror: body.kind === 'beast' && crowded(s.cursor), chance: body.strike[part], short, lone: !cells };
        spend(steps ? [['Move', Math.min(steps, s.points)], ...(short ? [] : [['Strike', price.strike]])] : [['Strike', price.strike]], [...(steps ? [['Move', steps]] : []), ['Strike', price.strike]]);
        snap.word = steps ? 'Move & strike' : 'Strike'; snap.can = !!cells && !short;
      } else if (body) snap.note = { at: s.cursor, text: body.name, who };
      else if (cells) { spend([['Move', snap.way.paid]], [['Move', snap.way.cost]]); snap.word = snap.way.short ? 'Go nearer' : 'Walk here'; snap.can = snap.way.paid > 0; }
      else snap.note = { at: s.cursor, text: 'No way there' };
    }
    if (s.command === 'throw') {
      const [u, v] = s.cursor, cells = [];
      for (let a = -3; a <= 3; a++) for (let b = -3; b <= 3; b++) if (Math.hypot(a, b) <= T.area.radius) cells.push([u + a, v + b]);
      const inside = new Set(cells.map(key)), caught = Object.keys(s.cells).filter(w => inside.has(key(s.cells[w])));
      const own = caught.filter(w => people[w].side !== 'foe'), foes = caught.filter(w => people[w].side === 'foe'), enough = s.points >= price.throw;
      snap.area = { key: key(s.cursor), middle: s.cursor, cells, own, foes, hero, cost: price.throw, enough };
      if (body && body.side === 'foe') snap.target = { key: who, who, quiet: 'area', mirror: body.kind === 'beast' && crowded(s.cursor) };
      spend(enough ? [['Throw', price.throw]] : [], [['Throw', price.throw]]); snap.word = 'Throw'; snap.can = enough;
    }
  } else {
    const enough = s.points >= price[s.command];
    if (!(s.command === 'shoot' && body && sight(hero, s.cursor))) { const plan = [[s.command === 'spell' ? 'Spell' : 'Shot', price[s.command]]]; spend(enough ? plan : [], plan); }
    if (s.command === 'spell' && body) {
      const friend = body.side !== 'foe';
      snap.spell = { key: who, who, friend, from: hero, cost: price.spell, enough }; snap.word = friend ? 'Heal' : 'Harm'; snap.can = enough;
      if (!friend) snap.target = { key: who, who, quiet: 'action', mirror: body.kind === 'beast' && crowded(s.cursor) };
    } else if (s.command === 'shoot' && body && body.side === 'foe') {
      const block = sight(hero, s.cursor);
      snap.shot = { key: who + ':' + key(hero), who, from: hero, block, chance: body.shoot, enough }; snap.word = 'Shoot'; snap.can = enough && !block;
      if (!block) snap.target = { key: who, who, quiet: 'action', mirror: body.kind === 'beast' && crowded(s.cursor) };
    } else { snap.note = { at: s.cursor, text: s.command === 'spell' ? 'Nobody here' : body ? body.name : 'No foe here', who }; spend([]); }
  }
  return snap;
}

// Where the bodies are at a moment: walking ones between two cells, the return to the beginning as a short dissolve.
function bodies(s, t) {
  const list = [];
  for (const who of Object.keys(s.cells)) {
    let [x, y] = pos(...s.cells[who]), alpha = 1;
    if (s.walk && s.walk.who === who) {
      const p = s.walk.path, f = Math.max(0, (t - s.walk.t) / s.walk.each);
      if (f < p.length - 1) { const i = Math.floor(f), a = pos(...p[i]), b = pos(...p[i + 1]); x = a[0] + (b[0] - a[0]) * (f - i); y = a[1] + (b[1] - a[1]) * (f - i); }
    }
    if (s.home) {
      const q = Math.min(1, (t - s.home.t) / s.home.time), home = pos(...T.loop.start[who]);
      if (home[0] !== x || home[1] !== y) { alpha = 1 - q; list.push({ who, ...people[who], x: home[0], y: home[1], alpha: q }); }
    }
    list.push({ who, ...people[who], x, y, alpha });
  }
  return list;
}

/* Since when each mark is open, and since when it shows what it shows. The same for the loop and for the free hand.
   A line: { now, tEnter, tChange, before, gone, tExit }. */
const lines = ['reach', 'way', 'target', 'area', 'spell', 'shot', 'order', 'points'];
class Tracks {
  constructor() { this.clear(); }
  clear() { this.line = {}; for (const l of lines) this.line[l] = { now: null, before: null, gone: null, moves: [], tEnter: -1e9, tChange: -1e9, tLast: -1e9, tExit: -1e9 }; this.snap = null; this.rev = ++Tracks.count; }
  feed(snap, t) {
    this.snap = snap; this.rev = ++Tracks.count;
    const opens = lines.some(l => snap[l] && !this.line[l].now && !snap[l].quiet);
    for (const l of lines) {
      const k = this.line[l], now = snap[l];
      k.gone = null;                                             // whatever comes next cuts what was fading
      if (now && !k.now) { k.tEnter = t; k.tChange = k.tLast = -1e9; k.before = null; }
      else if (!now && k.now) { if (!opens) { k.gone = k.now; k.tExit = t; } }
      else if (now && now.key !== k.now.key) {
        if (t - k.tLast >= T.motion.restartGap) { k.tChange = t; k.before = k.now; }
        k.tLast = t;
      }
      if (l === 'area') k.moves = !now ? [] : k.now ? (now.key === k.now.key ? k.moves : [...k.moves, now.middle]) : [now.middle];
      if (l === 'way') k.moves = !now ? [] : k.now ? (now.key === k.now.key ? k.moves : [...k.moves, now]) : [now];
      k.now = now;
    }
  }
}

// The loop: state and tracks at any moment, also when it is moved by hand.
class Loop {
  constructor() { this.tracks = new Tracks(); this.reset(0); }
  reset(round) { this.round = round; this.i = 0; this.state = begin(); this.at = round * T.loop.length; }
  seek(t) {
    const L = T.loop.length, round = Math.floor(t / L);
    if (t < this.at || round > this.round + 1) { this.tracks.clear(); this.reset(Math.max(-1, round - 1)); }
    for (;;) {
      const s = T.loop.steps[this.i], when = s && this.round * L + s[0];
      if (!s) { if (this.round >= round) break; this.reset(this.round + 1); continue; }
      if (when > t) break;
      this.state = patch(this.state, s[1], when); this.i++;
      this.tracks.feed(snapshot(this.state), when);
    }
    this.at = t;
  }
}

// The free hand: the same example, led by mouse, keys or pad.
class Hand {
  constructor() { this.tracks = new Tracks(); this.queue = []; this.state = null; }
  start(t) { this.tracks.clear(); this.queue = []; this.state = patch(begin(), { command: 'move' }, t); this.tell(t); }
  tell(t) { this.tracks.feed(snapshot(this.state), t); }
  set(p, t) { this.state = patch(this.state, p, t); this.tell(t); }
  later(t, p) { this.queue.push([t, p]); }
  update(t) { while (this.queue.length && this.queue[0][0] <= t) { const [when, p] = this.queue.shift(); this.set(typeof p === 'function' ? p(this.state) : p, when); } }
  get free() { return !this.queue.length && this.state.turn === 'hero'; }
  point(c, t) {
    if (!this.free || same(c, this.state.cursor)) return false;
    if (!ground.has(key(c)) && !whoAt(this.state, c)) return false;
    this.set({ cursor: c }, t); return true;
  }
  step([a, b], t) {
    if (!this.free) return false;
    const [u, v] = this.state.cursor;
    for (let n = 1; n <= 3; n++) if (this.point([u + a * n, v + b * n], t)) return true;      // over a trunk or a narrow rock
    // along an edge: the nearest step beside the one asked for
    const ring = [[1, 0], [1, 1], [0, 1], [-1, 1], [-1, 0], [-1, -1], [0, -1], [1, -1]], i = ring.findIndex(r => r[0] === a && r[1] === b);
    return [1, 7].some(k => { const r = ring[(i + k) % 8]; return this.point([u + r[0], v + r[1]], t); });
  }
  foe(by, t) {
    if (!this.free) return;
    const s = this.state, list = Object.keys(s.cells).filter(w => s.command === 'spell' ? w !== 'hero' : people[w].side === 'foe');
    const i = list.indexOf(whoAt(s, s.cursor)); this.set({ cursor: s.cells[list[i < 0 ? 0 : (i + by + list.length) % list.length]] }, t);
  }
  part(by, t) {
    const k = this.tracks.snap.target; if (!this.free || !k || !k.part) return;
    const list = Object.keys(people[k.who].strike); this.set({ part: list[(list.indexOf(k.part) + by + list.length) % list.length] }, t);
  }
  command(c, t) { if (this.free && this.state.command !== c) this.set({ command: c }, t); }
  cancel(t) { if (!this.free) return; const s = this.state; this.set(s.command !== 'move' ? { command: 'move', cursor: s.cells.hero } : { cursor: s.cells.hero }, t); }
  confirm(t) {
    const s = this.state, k = this.tracks.snap; if (!this.free || !k.can) return false;
    const after = s.points - k.points.sum, c = s.command, rest = p => ({ command: after > 0 ? c : 'none', cursor: p.cells.hero });
    let end = t;
    if (k.way && k.way.paid) {
      const path = k.way.cells.slice(0, k.way.paid + 1), each = 110;
      this.set({ command: 'none', points: s.points - k.way.paid, walk: { who: 'hero', path, each } }, t); end = t + each * (path.length - 1);
      if (k.target && !k.target.short) { this.later(end + 120, { points: after, gain: X.gain.blow }); end += 300; }
    } else { this.set({ command: 'none', points: after, ...(k.target || (k.area && k.area.foes.length) ? { gain: X.gain.blow } : {}) }, t); end = t + 320; }
    this.later(end, p => ({ command: after > 0 ? 'move' : 'none', cursor: p.cells.hero }));
    if (after <= 0) this.end(end + 350);
    return true;
  }
  gain(by, t) { this.set({ gain: by }, t); }
  level(t) { this.gain(1000 - this.state.xp.progress + 20, t); }
  end(t) {
    if (this.state.turn !== 'hero') return;
    this.later(t, { turn: 'wolf', command: 'none' });
    this.later(t + 300, s => {                       // the wolf comes one or two cells nearer
      const taken = new Set(Object.entries(s.cells).filter(([w]) => w !== 'wolf' && w !== 'hero').map(([, c]) => key(c))), d = distances(s.cells.wolf, taken), way = wayTo(d, s.cells.wolf, s.cells.hero);
      const path = way ? way.slice(0, Math.max(1, Math.min(3, way.length - 1))) : [s.cells.wolf];
      return path.length > 1 ? { walk: { who: 'wolf', path, each: 150 } } : {};
    });
    this.later(t + 900, { turn: 'bandit' }); this.later(t + 1300, { turn: 'scout' });
    this.later(t + 1700, { turn: 'grey' });
    this.later(t + 2100, s => ({ turn: 'hero', points: most, command: 'move', cursor: s.cells.hero }));
  }
}

Tracks.count = 0;
const hash = (x, y) => { const q = Math.sin(x * 12.9898 + y * 78.233) * 43758.5453; return q - Math.floor(q); };   // the same spark at the same moment
window.FightScene = { hash, pos, at, key, cellOf, same, ground, kinds, people, lines, snapshot, bodies, strip, Loop, Hand, Tracks,
  front: [['palm', 612, 150, 393], ['bush', 612, 360, 432], ['bush2', 625, 446, 478], ['bush3', 509, 469, 514], ['bush4', 262, 526, 574], ['bush5', 804, 295, 344], ['bush6', 876, 266, 356], ['tree', 812, 78, 322], ['bush7', 1056, 146, 196], ['bush8', 40, 561, 664]] };
})();
