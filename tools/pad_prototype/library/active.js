/* The library, part 8: spells. What each spell is (`PP.spell`, its picture `Ui.spellSign`), and the row of the active ones over the world with the layer in which they are ended: `PP.active`.
   The play screen and the fight show the same row from here. In the game: MaintainBarRules (places and their number), SpellCostRules.MaintainCost (cost and period), StopMaintainedSpell (ending one). Names, costs and texts are made up. */
(() => {
'use strict';
const PP = window.PadPrototype, U = PP.Ui.prototype, M = PP.measures, C = PP.colleges, clamp = x => Math.max(0, Math.min(1, x));

// ---- the spells
// [cost, [cost of each time, seconds] or null, what it does, its text]; a spell without a row tells its college
const SPELLS = {
  travel0: [5, null, [['Reach', '4 steps']], 'You are here, and then you are there. Nobody sees what lies between.'], travel1: [10, null, [['Reach', 'a door in sight']], 'The door stands open, and you have not touched it.'], earth0: [5, [1, 10], [['Speed', '\u22128']], 'The ground holds the feet of the target as wet clay does.'], earth1: [10, [2, 10], [['Armour', '+15']], 'Your skin becomes grey and hard. Blows slide off, and so does the rain.'], earth2: [15, null, [['Length', '5 steps']], 'Sand stands up and stays. Nobody walks through it, and no arrow either.'],
  fire0: [2, [1, 20], [['Light around you', '6 steps']], 'A small flame walks beside you. It lights your way, and shows others where you are.'], fire1: [10, null, [['Fire damage', '6\u201318']], 'A tongue of flame goes from your hand to the one you point at. What he wears may burn with him, and a wooden door does not stand it long.'], fire2: [15, [3, 10], [['Fire damage, each 2 s', '4\u20139']], 'Flames rise from the ground in a line of five steps. They ask nobody on which side he is.'], fire3: [20, [4, 10], [['Fire damage, each 2 s', '6\u201314']], 'A ring of flames around the place you choose.'],
  force0: [5, null, [['Electrical damage', '3\u201310']], 'A short crack, and the smell of a storm.'], force1: [8, [1, 10], [['Harm taken from you', '10 of each']], 'Something stands between you and the blow. It gets thinner with each one.'], force2: [15, [3, 10], [['Armour', '+30']], 'A wall one cannot see, as long as you hold it.'], force3: [20, null, [['Electrical damage', '8\u201324'], ['Targets', '3']], 'Three bolts from one hand.'], shape0: [6, [1, 10], [['Strength', '+2']], 'The target grows, with all that it wears.'], shape1: [10, [2, 10], [['Strength', '\u22123']], 'The target becomes small, and so do its blows.'], healing0: [5, null, [['Healing', '5\u201315']], 'Wounds close, and the pain goes a little later.'], healing1: [8, null, [['Poison', '\u221240']], 'The poison leaves the one you touch.'],
  healing2: [15, null, [['Healing', '20\u201340']], 'Deep wounds close, and a broken limb holds again.'], calling0: [10, [2, 10], [['Brings', 'a large rat']], 'It comes out of a crack that was not there. It does what you say and eats what it finds.'], calling1: [12, [2, 10], [['Brings', 'a hound']], 'It knows whom you mean before you point at him.']
};
PP.spell = n => { const c = Math.floor(n / 5), r = n % 5, [cost = [5, 10, 15, 20, 25][r], keep = null, does = [], text = C[c].text] = SPELLS[C[c].id + r] || []; return { n, c, r, name: C[c].spells[r], cost, keep, does, text, sign: 'signs/' + C[c].id }; };
// The sign of the college with one to five strokes for the rank, as the pictures of the original have them.
U.spellSign = function (k, x, y, d, { off = false } = {}) { this.image(k.sign, x, y, d, d, { off }); this.paint(c => { const g = d / 44; c.globalAlpha *= off ? .5 : 1; for (let i = 0; i <= k.r; i++) { c.fillStyle = this.role('ground'); c.fillRect(x + d - 4 * g, y + d - (7 + i * 8) * g, 12 * g, 6 * g); c.fillStyle = this.role('text'); c.fillRect(x + d - 3 * g, y + d - (6 + i * 8) * g, 10 * g, 3.5 * g); } }); };

/* ---- the active spells. What they are lies in the state of the scene: s.spells = PP.active.begin(situation, now) and s.fatigue; the scene asks press, hold, release and long here first and draws `ui.actives` in its page and `ui.activeLayer` after it.
   stands, fades: how long an empty place is seen with the option Empty Slots at Briefly, the times of the game's PadEmptySlotsClock; low: with less than so many seconds of fatigue left the row warns; beat: of its slow pulse. */
const T = { places: 5, width: 280, side: 48, over: 8, stands: 3000, fades: 500, low: 30, beat: 1800, plate: 440 };
const rate = s => s.spells.list.reduce((a, r) => { const [cost, each] = PP.spell(r.n).keep; return a + cost * 60 / each; }, 0), left = s => rate(s) ? s.fatigue * 60 / rate(s) : Infinity, low = s => left(s) < T.low;
const time = q => q >= 90 ? `${Math.round(q / 60)} min` : `${Math.max(1, q < 10 ? Math.round(q) : Math.round(q / 5) * 5)} s`;
// [the name, intelligence, fatigue, the spells]: what the game brings about. Without a spell that can be kept up there is no row.
const SITUATIONS = { two: ['Two spells active', 12, 31, [16, 20]], full: ['All places used', 20, 31, [16, 20, 31, 45, 15]], low: ['Fatigue nearly gone', 12, 5, [16, 20]], none: ['No spell active', 12, 31, []], plain: ['A hero without magick', 12, 31, null] };
const A = PP.active = {
  numbers: T, rate, left, low, time,
  situations: Object.fromEntries(Object.entries(SITUATIONS).map(([k, [name]]) => [k, name])),
  room: intelligence => Math.min(T.places, Math.floor(intelligence / 4)),      // MaintainBarRules.OpenSlots
  begin(situation, now = 0) { const [, mind, fatigue, list] = SITUATIONS[situation] || SITUATIONS.two; return { fatigue, spells: { situation, room: list ? A.room(mind) : 0, list: (list || []).map((n, i) => ({ run: i + 1, n, paid: 0 })), seen: now, asked: false, end: null } }; },
  // Another situation was chosen on the page: the spells and the fatigue are those of it.
  follow(s, situation, now) { if (s.spells.situation !== situation) Object.assign(s, A.begin(situation, now)); },
  pulse: (motion, now) => motion === 'full' ? .7 + .3 * Math.cos(now / T.beat * 2 * Math.PI) : 1,
  cost: s => `\u2212${Math.round(rate(s))} a minute`,
  // The time goes on. Every spell takes its cost when its period is over, and ends when the fatigue does not reach.
  tick(run, s, ms) {
    const over = run.is('active'); if (run.layers.length > (over ? 2 : 1) || over && PP.options.pause) return;
    for (const r of [...s.spells.list]) { const k = PP.spell(r.n); r.paid += ms; if (r.paid < k.keep[1] * 1000) continue; r.paid -= k.keep[1] * 1000; if (s.fatigue < k.keep[0]) { end(run, s, [r]); run.tell(`You are too tired to keep up ${k.name}`); } else s.fatigue -= k.keep[0]; }
  },
  open(run, s, to) { const a = s.spells; if (!a.room) return false; if (!a.list.length) { Object.assign(a, { seen: run.now, asked: true }); run.tell('No spell is active'); return true; } run.open('active', 'active ' + (to || a.list[0].run)); return true; },
  press(run, b, s) { if (!run.is('active')) return false; if (b === 'left' || b === 'right') return false; if (b === 'B') run.close(); else if (b === 'A' || b === 'X') s.spells.end = b; return true; },
  long: (run, b) => run.is('active') && (b === 'A' || b === 'X') ? PP.motion.long : 0,
  hold(run, b, s) { const a = s.spells; if (!run.is('active') || a.end !== b) return false; a.end = null; const r = a.list.find(q => 'active ' + q.run === run.focused), L = b === 'X' ? [...a.list] : r ? [r] : []; if (L.length) { end(run, s, L); run.tell(L.length > 1 ? 'All spells end' : `${PP.spell(L[0].n).name} ends`); } return true; },
  release(run, b, s, { here }) { const a = s.spells; if (!a.end || a.end !== b) return false; a.end = null; if (here) { run.changed('nudge'); run.tell(b === 'X' ? 'Hold X to end them all' : 'Hold A to end the spell'); } return true; }
};
function end(run, s, L) { const a = s.spells; a.list = a.list.filter(r => !L.includes(r)); a.seen = run.now; if (!a.list.length && run.is('active')) run.close(); }

// How much of an empty place is seen: 0 to 1.
const empty = (ui, a) => { const o = PP.options.empty; if (o === 1) return 1; if (o === 2 && !a.asked) return 0; const q = clamp((a.seen + T.stands + T.fades - ui.now) / T.fades); return ui.choice.motion === 'full' ? q : q > 0 ? 1 : 0; };
// The height the row takes over health now, with the space below it. It goes with the empty places when there is nothing else in it.
U.activeHigh = function (s, w = T.width * this.size) { const a = s.spells; if (!a.room) return 0; const q = a.list.length || this.run.is('active') ? 1 : empty(this, a); return q * (side(this, w) + T.over); };
const side = (ui, w) => Math.min(w / T.width * T.side, 56 * ui.size), pulse = ui => A.pulse(ui.choice.motion, ui.now);
// What is kept up costs so much: words for the side of the fatigue's number, orange when it will not last.
U.activeCost = function (s, x, y, { align = 'left', size = 22, w = 0 } = {}) { if (!s.spells.list.length) return; const warns = low(s); this.paint(c => { if (warns) c.globalAlpha *= pulse(this); this.text(A.cost(s), x, y, { size, align, w, role: warns ? 'line' : 'quiet', heavy: warns }); }); if (this.dry) this.text(A.cost(s), x, y, { size, align, w }); };

/* One place: the picture of its spell in a frame, or a hollow. held: how far the button that ends it is held.
   A.look says which picture a place has: a round sign of the college, with the rank as strokes on the lower edge, or a square picture, which has the strokes in itself; the place, its frame, the focus and the hold take the same form. `draw` is the one function that lays the picture, for the row and for the plate. */
const LOOKS = { round: { part: .84, rank: true, draw: (ui, k, x, y, d) => ui.image(k.sign, x, y, d, d) }, square: { part: .9, rank: false, draw: (ui, k, x, y, d) => ui.image(k.sign, x, y, d, d) } };
A.looks = LOOKS; A.look = 'round';
function seat(ui, x, y, d, k, { focus = false, warns = false, held = 0 } = {}) {
  const L = LOOKS[A.look], X = x + d / 2, Y = y + d / 2, r = d / 2 - 1.5, form = (c, q) => { c.beginPath(); if (A.look === 'round') c.arc(X, Y, q, -Math.PI / 2, Math.PI * 1.5); else { c.moveTo(X, Y - q); for (const [a, b] of [[q, -q], [q, q], [-q, q], [-q, -q]]) c.lineTo(X + a, Y + b); c.closePath(); } }, round = q => A.look === 'round' ? 2 * Math.PI * q : 8 * q;
  const line = (q, role, w, alpha = 1, part = 1) => ui.paint(c => { c.globalAlpha *= alpha; c.strokeStyle = ui.role(role); c.lineWidth = w; if (part < 1) c.setLineDash([round(q) * part, round(q)]); form(c, q); c.stroke(); });
  ui.paint(c => { if (!k) c.globalAlpha *= .85; c.fillStyle = ui.role('well'); form(c, r); c.fill(); });
  if (k) { const n = (d - 3) * L.part; L.draw(ui, k, X - n / 2, Y - n / 2, n); } else ui.paint(c => { form(c, r); c.clip(); c.strokeStyle = '#000'; c.lineWidth = 5; c.translate(0, 2); form(c, r); c.stroke(); });      // a shadow at its upper edge: it is hollow
  if (k && warns) line(r, 'line', 3.5, pulse(ui)); else line(r, 'frame', k ? 2 : 1.5, k ? 1 : .8);
  if (k && L.rank) ui.paint(c => { const g = d / 48, n = k.r + 1, w = 6 * g, high = 12 * g, all = n * w + 4 * g, a = X - all / 2, b = y + d - high * .75; c.fillStyle = ui.role('well'); c.strokeStyle = ui.role('frame'); c.lineWidth = 1; c.beginPath(); c.roundRect(a, b, all, high, 3 * g); c.fill(); c.stroke(); c.fillStyle = ui.role('text'); for (let i = 0; i < n; i++) c.fillRect(a + 3.5 * g + i * w, b + 2.5 * g, 3 * g, high - 5 * g); });      // its rank: one to five strokes
  if (focus) { ui.paint(c => { c.shadowColor = ui.role('accent'); c.shadowBlur = 10 * c.getTransform().a; c.strokeStyle = ui.role('accent'); c.lineWidth = 4; form(c, r + 3.5); c.stroke(); }); if (held > 0) line(r + 3.5, 'bright', 7, 1, held); }
}
/* The row: x its left edge, foot its lower one, w as wide as health below it. In the page the places are for a finger; in the layer `active` the focus stands on them. Beside it the button that leads there, and with less motion the words of the warning. */
U.actives = function (s, x, foot, w = T.width * this.size) {
  const a = s.spells, on = this.level.name === 'active', q = on ? 1 : empty(this, a), d = side(this, w), step = (w - d) / (T.places - 1), y = foot - d, warns = low(s); if (!a.room || !a.list.length && !q) return; a.at = { x, foot, w };
  for (let i = 0; i < a.room; i++) { const r = a.list[i], X = x + i * step, k = r && PP.spell(r.n); if (!k) { if (q > 0) this.paint(c => { c.globalAlpha *= q; seat(this, X, y, d, null); }); continue; }
    const { on: here } = on ? this.place('active ' + r.run, X, y, d, d, { list: 'active' }) : this.place('spell ' + r.run, X, y, d, d, { aside: true, press: () => A.open(this.run, s, r.run) }); seat(this, X, y, d, k, { focus: on && here, warns, held: on ? this.held('X') || (here ? this.held('A') : 0) : 0 }); }
  if (on || !a.list.length || !this.run.is('page') || this.may === false) return; let u = x + (Math.max(a.room, 1) - 1) * step + d + 12; const h = Math.min(d, 48), m = foot - d / 2;
  const say = 'Hold: active spells', wide = this.signWidth('Ddown') + this.wide(say, 22) + 30; this.place('active spells', u, m - h / 2, wide, h, { aside: true, button: 'down', hold: true }); this.plate(u, m - h / 2, wide, h); if (this.held('down') > 0) this.part('held', u, m - h / 2, Math.max(30, wide * this.held('down')), h); this.sign('Ddown', u + 8, m); this.text(say, u + 16 + this.signWidth('Ddown'), m, { size: 22 }); u += wide + 6;
  if (warns && this.choice.motion !== 'full') { const t = 'fatigue for ' + time(left(s)), z = this.wide(t, 22, true) + 28; this.plate(u, m - h / 2, z, h); this.text(t, u + z / 2, m, { size: 22, heavy: true, align: 'center', role: 'line' }); }
};
// The layer over the world: the row with the focus, and beside it the plate of the spell in it, so that nothing of what stands over the row is covered.
U.activeLayer = function (s) {
  this.layer('active', p => {
    const a = s.spells, at = a.at, r = a.list.find(q => 'active ' + q.run === this.level.focus) || a.list[0]; if (!at || !r) return; this.paint(c => { c.translate(0, -(1 - p) * PP.motion.slide * (this.choice.motion === 'full' ? 1 : 0)); this.actives(s, at.x, at.foot, at.w); }); if (this.dry) this.actives(s, at.x, at.foot, at.w);
    const k = PP.spell(r.n), W = Math.min(T.plate * this.size, 620), x = at.x + at.w + 22, n = a.list.length, rows = [...k.does, ['Costs', `${k.keep[0]} fatigue each ${k.keep[1]} s`], ...(n > 1 ? [[n === 2 ? 'Both together' : `All ${n} together`, `${Math.round(rate(s))} a minute`]] : []), ['Your fatigue lasts', time(left(s)), low(s) ? 'line' : 'text']];
    const draw = y => { const d = 46; (LOOKS[A.look].rank ? this.spellSign(k, x + 20, y, d) : LOOKS[A.look].draw(this, k, x + 20, y, d)); this.whole(k.name, x + 82, y + d / 2, W - 102, { heavy: true, role: 'title' }); return this.facts(x + 20, y + d + 8, W - 40, rows, { size: 22 }); };
    const dry = this.dry, log = PP.log; this.dry = true; PP.log = null; const H = draw(0) + 30; this.dry = dry; PP.log = log; const y = at.foot - H; this.plate(x, y, W, H); draw(y + 16);
    this.prompts([['A', 'Hold: end the spell', { hold: true, held: this.held('A'), lit: this.nudged() }], ['X', 'Hold: end all', { hold: true, held: this.held('X') }], ['B', 'Back']]);
  });
};

/* The same row for a scene that is no page and has units of its own, as the fight: a going of this small page lies over its picture. at(choice): { x, foot, w } in units of 1920 x 1080; down: what the cross down does there when it is let go at once; may: whether it can be opened now. */
A.over = (art, { at, down = () => {}, may = () => true }) => {
  const page = {
    id: 'active', cross: ['down'], begin: run => A.begin(run.choice && run.choice.situation, run.now),
    draw(ui, s) { A.follow(s, ui.style.situation || 'two', ui.now); ui.layer('page', () => { ui.place('world', 0, -60, 1, 1, { hidden: true }); const { x, foot, w } = at(ui.choice); ui.may = may(); ui.actives(s, x, foot, w); }); ui.activeLayer(s); },
    press: (run, b, s) => A.press(run, b, s) || run.layers.length === 1, long: A.long,
    hold(run, b, s) { if (!A.hold(run, b, s) && b === 'down' && may()) A.open(run, s); },
    release(run, b, s, { was, here }) { if (!A.release(run, b, s, { here }) && b === 'down' && here && !was) down(run.now); }
  }, run = new PP.Run(page, art, true);
  return run;
};
})();
