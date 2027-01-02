/* The library, part 5: what the scenes with things share: the cells of a bag, the panel of a thing with the comparison, a slot, and the three boxes over a page: the menu of a thing, a question, how many of a pile.
   Measures are those of the game (PadBagPage, PadThingPanel, PadSlots, PadShortListPage, PadQuestionPage, PadAmountPage). */
(() => {
'use strict';
const PP = window.PadPrototype, U = PP.Ui.prototype, M = PP.measures, things = PP.things, C = M.cell, clamp = (x, a, b) => Math.max(a, Math.min(b, x));
const art = t => 'things/' + t, title = i => things[i.thing].name + (i.count > 1 ? ', ' + i.count : '');
PP.titleOf = title;

// ---- the cells of a bag from the left edge x; each item is a place `<name> <id>`. more(item): what else its place or its look has; hidden: one that is in hand
PP.cellBox = (x, i, top = M.top) => ({ x: x + i.x * C + 1, y: top + i.y * C + 1, w: things[i.thing].w * C - 2, h: things[i.thing].h * C - 2 });
U.cells = function (name, bag, x, { more = () => ({}), hidden = null } = {}) {
  this.grid(x, M.top, PP.Bag.columns, PP.Bag.rows);
  for (const i of bag.items) { if (i.id === hidden) continue; const b = PP.cellBox(x, i); this.thing(name + ' ' + i.id, b.x, b.y, b.w, b.h, things[i.thing].name, { picture: art(i.thing), count: i.count, field: 0, ...more(i) }); const key = more(i).key; if (key >= 0) { const k = Math.min(.62, (b.w - 16) / this.keysWide(key)); this.over(2, () => this.keys(key, b.x + 8, b.y + 8 + M.sign * k / 2, k)); } }
};
// off: it cannot be had or used now: half as strong, with little colour, and a soft light edge, so that a dark thing is still seen on the dark ground.
U.picture = function (thing, x, y, w, h, alpha = 1, off = false) { let i = this.art && this.art[art(thing)]; if (!i) return; if (off && !this.dry) { i = PP.pale(i); alpha = .5; } const k = Math.min(w / i.width, h / i.height); this.paint(c => { c.globalAlpha *= alpha; if (off) { c.shadowColor = '#d8c8a8'; c.shadowBlur = 3 * c.getTransform().a; } c.drawImage(i, x + (w - i.width * k) / 2, y + (h - i.height * k) / 2, i.width * k, i.height * k); }); };
// A row of a list with the picture of a thing before its name. right: words at the end, in the colour `tell`, when they are no plain number.
U.thingRow = function (i, right = '', { tell = null, off = false, key = -1, ...more } = {}) {
  const t = things[i.thing], size = M.row.text; return { id: i.id, label: '', off, ...more, draw: ({ x, y, w, h, role, heavy }) => { const own = role === 'text', e = right ? this.wide(right, size, heavy) + 20 : 0, r = e + (key < 0 ? 0 : this.keysWide(key, .8) + 6); if (r > e) this.keys(key, x + w - 14 - r + 6, y + h / 2, .8); const S = this.seat({ x, y, h }, { w: 64 }); this.picture(i.thing, S.x, S.y, 64, S.d, 1, off); this.text(title(i), S.name, y + h / 2, { size, heavy, role: own && t.broken ? 'danger' : own && t.magick ? 'magick' : role, w: x + w - S.name - 14 - r }); if (right) this.text(right, x + w - 14, y + h / 2, { size, heavy, align: 'right', role: own && tell ? tell : role === 'off' ? 'quiet' : role }); } };
};

// ---- the panel of a thing
const mean = v => (v[0] + v[1]) / 2, range = v => v[0] + '\u2013' + v[1];
// What the game writes, line by line.
const lines = t => { const s = t.stats || {}; return [...(s.damage ? [`D:${range(s.damage)}` + (s.fatigue[1] ? `  FT:${range(s.fatigue)}` : '')] : []), ...(s.armour !== undefined ? ['Armour: ' + s.armour] : []), ...(s.speed ? ['Speed: ' + s.speed] : []), ...(t.say ? [t.say] : []), `Weight: ${t.weight} stone`, ...(s.condition ? [`Condition: ${s.condition.join('/')}`] : [])]; };
// The same as rows with what changes against the worn one: [word, value, how much better (+) or worse (-), the change in words]
const rows = (t, o) => {
  const s = t.stats || {}, q = o && o.stats || {}, out = [], add = (word, value, now, was, sense = 1) => { const d = was === undefined ? 0 : now - was; out.push([word, value, d * sense, d ? (d > 0 ? '+' : '\u2212') + Math.abs(d) : '']); };
  if (s.damage) { add('Damage', range(s.damage), mean(s.damage), q.damage && mean(q.damage)); if (s.fatigue[1] || q.fatigue && q.fatigue[1]) add('Fatigue damage', range(s.fatigue), mean(s.fatigue), q.fatigue && mean(q.fatigue)); } if (s.armour !== undefined) add('Armour', s.armour, s.armour, q.armour); if (s.speed) add('Speed', s.speed, s.speed, q.speed); add('Weight', t.weight + ' stone', t.weight, o ? o.weight : undefined, -1); if (s.condition) add('Condition', s.condition.join(' of '), 0); return out;
};
// Up: the number grows. Its colour says whether that is good.
U.arrow = function (x, y, up, role) { this.paint(c => { const k = up ? -1 : 1; c.fillStyle = this.role(role); c.beginPath(); c.moveTo(x - 7, y - 5 * k); c.lineTo(x + 7, y - 5 * k); c.lineTo(x, y + 6 * k); c.fill(); }); };
/* box: where its plate stands. worn: the name of what is worn where it would go, or null; compare: 'columns', as the game has it, or 'change'. foot(x, y, w): what stands at the lower edge, gives back its height.
   The picture gives way first when there is no room, then the text gets smaller. bare: without the plate of its own; empty: [a name, a line] when there is no thing. */
U.details = function (box, item, { worn = null, compare = 'columns', foot = null, bare = false, note = '', empty = null } = {}) {
  if (!bare) this.panel(box.x, box.y, box.w, box.h); const x = box.x + 24, w = box.w - 48, y0 = box.y + 14, high = box.h - 30, t = item && things[item.thing], o = worn && things[worn], size = M.row.text, count = (s, at) => { const log = PP.log, dry = this.dry; PP.log = null; this.dry = true; const h = s(x, at, w) || 0; PP.log = log; this.dry = dry; return h; };
  const draw = picture => {
    let y = y0; if (t) {
      const col = (w - 20) / 2, say = (L, a, from, b) => { for (const l of L) from = this.lines(l, a, from, b); return from; };
      y = this.lines(title(item), x, y, w, { size: M.title, heavy: true, role: t.magick ? 'magick' : 'title', most: 2 }) + 2; y = this.lines([t.kind, t.magick && 'magickal', t.broken && 'broken', note].filter(Boolean).join(', '), x, y, w, { role: t.broken ? 'danger' : 'quiet' }) + 8;
      if (picture) { this.dress('thing', x, y, w, picture); this.well(x, y, w, picture); this.picture(item.thing, x + 12, y + 8, w - 24, picture - 16); y += picture + 12; }
      if (compare === 'columns' && o) { const from = Math.max(this.lines('This one', x, y, col, { heavy: true }), this.lines('Worn: ' + o.name, x + col + 20, y, col, { heavy: true })) + 4; y = Math.max(say(lines(t), x, from, col), say(lines(o), x + col + 20, from, col)); }
      else if (compare === 'change') {
        if (t.say) y = this.lines(t.say, x, y, w) + 4; const p = this.line() + 2, R = rows(t, o), r = o ? Math.max(...R.map(q => this.wide(q[3], size, true))) + 34 : 0; for (const [word, value, by, change] of R) { const m = y + p / 2; this.text(word, x, m, { role: 'quiet' }); this.text(value, x + w - r, m, { align: 'right', heavy: true }); if (change) { this.arrow(x + w - r + 18, m, change[0] === '+', by > 0 ? 'good' : 'danger'); this.text(change, x + w, m, { align: 'right', heavy: true, role: by > 0 ? 'good' : 'danger' }); } this.rule(x, y + p, w); y += p + 3; }
        if (o) y = this.lines('Against ' + o.name + ', which you wear', x, y + 4, w, { size: 22, role: 'quiet' });
      } else y = say(lines(t), x, y, w);
    }
    else if (empty) { y = this.lines(empty[0], x, y, w, { size: M.title, heavy: true, role: 'title', most: 2 }) + 2; y = this.lines(empty[1], x, y, w, { role: 'quiet' }); }
    if (foot) { const h = count(foot, 0); foot(x, box.y + box.h - 28 - h, w); y += h + 22; } return y - y0;
  };
  const fits = p => { const log = PP.log, dry = this.dry; PP.log = null; this.dry = true; const h = draw(p); PP.log = log; this.dry = dry; return h <= high; }, picture = [150, 96, 60].find(fits) || 0; this.fitted(high, () => draw(picture), .9);
};
/* The sums as the original has them: a sign and its number in a small field, in its order; a kind of which there is none is dim. Gold has room for seven digits, the others for four. Where a line is too narrow for that, charges and fuel stand in a second one. Gives back the height. */
const SUMS = [['gold', 7], ['arrows', 4], ['bullets', 4], ['charges', 4], ['fuel', 4]], SUM = { size: 22, icon: 38, gap: 8, beside: 4, edge: 14 }, TIGHT = { size: 22, icon: 30, gap: 5, beside: 3, edge: 8 };
U.sums = function (s, x, y, w, tall = 0) {      // tall: one line of fields as high as this, its words smaller where it is too narrow
  const z = this.size; if (tall) { const S = { size: 24, icon: 40, gap: 6, beside: 3, edge: 10 }, digits = n => this.wide('0'.repeat(n), S.size, true) + S.edge, room = () => SUMS.reduce((a, [, n]) => a + S.icon + S.beside + digits(n), 4 * S.gap); while (room() > w && this.size > .9) this.size -= .02; const more = Math.max(0, w - room()) / 5; let a = x; for (const [id, n] of SUMS) { const q = digits(n) + more; this.sum(s, id, a, y, S, q, tall); a += S.icon + S.beside + q + S.gap; } this.size = z; return tall; }
  const high = Math.round(28 * z) + 8, digits = (n, S) => this.wide('0'.repeat(n), S.size, true) + S.edge, room = (L, S) => L.reduce((a, [, n]) => a + S.icon + S.beside + digits(n, S), (L.length - 1) * S.gap), S = room(SUMS, SUM) <= w ? SUM : room(SUMS, TIGHT) <= w ? TIGHT : SUM, icon = S.icon, lines = room(SUMS, S) <= w ? [SUMS] : [SUMS.slice(0, 3), SUMS.slice(3)]; let at = y;
  for (const L of lines) { const more = Math.max(0, Math.min(40, (w - room(L, S)) / L.length)), step = lines.length > 1 && L.length < 3 ? 0 : more; let a = x; for (const [id, n] of L) { const q = digits(n, S) + step; this.sum(s, id, a, at, S, q, high); a += icon + S.beside + q + S.gap; } at += high + 6; }
  return at - y - 6;
};
U.sum = function (s, id, a, at, S, q, high) { const have = s.bag.count(id), i = this.art && this.art['sums/' + id], icon = S.icon, b = a + icon + S.beside; if (i) this.paint(c => { const k = Math.min(icon / i.width, high / i.height); c.globalAlpha *= have ? 1 : .45; c.drawImage(i, a + (icon - i.width * k) / 2, at + (high - i.height * k) / 2, i.width * k, i.height * k); }); this.dress('thing', b, at, q, high); this.text(have, b + q - S.edge / 2, at + high / 2, { size: S.size, heavy: true, align: 'right', role: have ? 'text' : 'off', w: q - S.edge + 1 }); };
// The load and the speed in two fields as high as `tall`.
U.load = function (s, x, y, w, tall) {
  const z = this.size, load = `Weight ${s.bag.weight} of 900 stone, ${s.bag.weight > 900 ? 'lightly' : 'not'} encumbered`, speed = 'Speed 8', wide = q => this.wide(q, 24) + 28; while (wide(load) + 8 + wide(speed) > w && this.size > .9) this.size -= .02; const r = Math.ceil(wide(speed)), l = w - 8 - r; for (const [say, a, q] of [[load, x, l], [speed, x + l + 8, r]]) { this.dress('thing', a, y, q, tall); this.text(say, a + 14, y + tall / 2, { size: 24, w: q - 26 }); } this.size = z;
};
// The sums, and under them the load and the speed in one line. most: 1 for the sums alone.
U.carried = function (s, x, y, w, { most = 2 } = {}) {
  let h = this.sums(s, x, y, w); if (most < 2) return h; const load = `Weight ${s.bag.weight} of 900 stone, ${s.bag.weight > 900 ? 'lightly' : 'not'} encumbered`, speed = 'Speed 8', z = this.size; while (this.size > 1 && this.wide(load, 22) + this.wide(speed, 22) + 20 > w) this.size = Math.max(1, this.size - .02);
  const m = y + h + 10 + 14 * this.size, r = this.wide(speed, 22); this.text(load, x, m, { size: 22, role: 'quiet', w: w - r - 12 }); this.text(speed, x + w, m, { size: 22, role: 'quiet', align: 'right' }); h += 10 + 28 * this.size; this.size = z; return h;
};

/* ---- a slot: the picture with the sign of its button, the name over a note. A finger on it is the button. slot: { thing, name, note, off } or null for an empty one; small: the picture alone.
   id: null where it is only to be seen or pressed by its button; else a place the focus can stand on. */
U.slotHeight = function () { return Math.ceil(24 + 3 * 22 * this.size * 1.32); };
U.slot = function (id, x, y, button, slot, { w = 276, h = this.slotHeight(), small = false, empty = 'Empty', marked = false, held = 0, far = false } = {}) {
  const off = !slot || slot.off; if (small) w = h; const { on, top } = id ? this.place(id, x, y, w, h) : this.place('slot ' + button + (far ? ' far' : ''), x, y, w, h, { aside: true, button }), focus = on && top;
  this.plate(x, y, w, h, { off }); if (marked) this.framed({ x, y, w, h }, 0, () => this.part('held', x, y, w, h)); if (focus) this.focusAt(x, y, w, h, 'thing.focus'); if (held > 0) this.part('held', x, y, Math.max(30, w * held), h); const side = small ? h : Math.min(h, 100), mid = y + h / 2;
  if (slot && slot.thing) this.picture(slot.thing, x + 14, y + (small ? 16 : (h - side) / 2 + 14), side - 24, side - 28, 1, slot.off); else if (slot && (slot.sign || slot.spell !== undefined)) { const d = side - (small ? 28 : 32), a = x + (small ? 14 : 18), b = y + (small ? 16 : (h - side) / 2 + 20); if (slot.sign) this.image(slot.sign, a, b, d, d); else this.spell(slot.spell, a, b, d, { off: slot.off }); } const mark = () => this.sign(button, small ? x + (w - this.signWidth(button)) / 2 : x - 4, small ? y - 20 : y + 16, { off }); if (focus || marked) this.over(2, mark); else mark(); const a = x + side + 2, room = w - side - 10;
  if (small) { if (slot && slot.count) this.count(slot.count, x, y, w, h); return focus; }
  const z = this.size, say = slot ? slot.name : empty; while (this.size > 1 && (this.wrap(say, room, 22).length > 2 || say.split(' ').some(q => this.wide(q, 22) > room))) this.size = Math.max(1, this.size - .05);      // a long name gets smaller before it is cut
  const pitch = 22 * this.size * 1.32, name = this.wrap(say, room, 22).slice(0, 2), note = slot ? slot.note : '', n = name.length + (note ? 1 : 0), ink = focus ? 'onFocus' : off ? 'off' : 'text'; name.forEach((l, i) => this.text(l, a, mid + (i - (n - 1) / 2) * pitch, { size: 22, role: ink, w: room })); if (note) this.text(note, a, mid + (n - 1) / 2 * pitch, { size: 22, role: focus ? 'onFocus' : off ? 'off' : 'quiet', w: room }); this.size = z; return focus;
};
// What lies on the ten buttons at the beginning, in the order of the keys 1 to 0, and the two last actions.
// A thing of the bag as it lies on a button.
PP.onSlot = (thing, count) => ({ thing, name: things[thing].name, note: things[thing].slots ? 'to wear' : count + ' left', count });
PP.slots = () => [{ thing: 'salve', name: 'Healing Salve', note: '6 left', count: 6 }, { thing: 'scroll', name: 'Scroll of Unlocking', note: '2 left', count: 2 }, { thing: 'sword', name: 'Broadsword', note: 'to wear' }, null, { thing: 'fine-dagger', name: 'Dagger of the Quiet Hand', note: 'to wear' }, { thing: 'blue-potion', name: 'Fatigue Restorer', note: '1 left', count: 1 }, { thing: 'grenade', name: 'Explosive Grenade', note: '3 left', count: 3 }, { thing: 'lockpicks', name: 'Lockpicks', note: '1 left', count: 1 }, null, { thing: 'bow', name: 'Short Bow', note: 'no arrows', off: true }];

/* ---- the boxes over a page. A scene draws them with ui.boxes(s) after its page and asks PP.boxes(run, button, s) first in its press. What they show lies in the state: s.more, s.ask, s.amount.
   PP.more(run, s, title, [[name, detail, act, off]]), PP.ask(run, s, { title, text, yes, no, act, safe }), PP.amount(run, s, { name, max, each, word, act(n) }) open them. */
PP.more = (run, s, name, entries) => { s.more = { name, entries: entries.map(([label, right, act, off], i) => ({ id: i, label, right: right || '', act, off: !!off })) }; delete run.lists.more; run.open('more', 'more 0'); };
PP.ask = (run, s, ask) => { s.ask = ask; run.open('ask', ask.safe === false ? 'yes' : 'no'); };      // the harmless answer has the focus unless nothing can be lost
PP.amount = (run, s, a) => { s.amount = { count: a.max, ...a }; run.open('amount', 'count'); };
U.boxes = function (s) {
  this.layer('more', () => { const E = s.more.entries, n = Math.min(9, E.length), h = 100 + n * 68 - 8 + 32, x = 510, y = Math.round((1080 - h) / 2); this.panel(x, y, 900, h); this.whole(s.more.name, 960, y + 54, 820, { size: M.title, heavy: true, align: 'center', role: 'title' }); this.list('more', x + 40, y + 100, 820, n * 68 - 8, E); this.prompts([['A', 'Choose'], ['B', 'Back']]); });
  this.layer('ask', () => { const q = s.ask, size = 26, W = 1000, high = q.text.split('\n').reduce((n, l) => n + this.wrap(l, W - 100, size).length, 0) * this.line(size), h = 92 + high + 24 + 80 + 32, x = 460, y = Math.round((1080 - h) / 2); this.panel(x, y, W, h); this.whole(q.title, 960, y + 52, W - 100, { size: M.title, heavy: true, align: 'center', role: 'title' });
    let at = y + 92; for (const l of this.wrap(q.text, W - 100, size)) { this.text(l, 960, at + this.line(size) / 2, { size, align: 'center' }); at += this.line(size); } this.row('yes', x + 50, at + 24, 442, q.yes, { h: 80, center: true, size }); this.row('no', x + 508, at + 24, 442, q.no, { h: 80, center: true, size }); this.prompts([['A', 'Choose'], ['B', q.no]]); });
  this.layer('amount', () => {
    const q = s.amount, W = 860, x = 530, z = this.size, h = 340 + 60 * (z - 1), y = Math.round(500 - h / 2), row = y + 92 + 20 * (z - 1); this.panel(x, y, W, h); this.whole(q.name, 960, y + 48, W - 80, { size: M.title, heavy: true, align: 'center', role: 'title' });
    const step = (b, a, t, w, high, say) => { this.place('step ' + b, a, t, w, high, { aside: true, button: b.slice(1) }); this.plate(a, t, w, high); const all = 50 + this.wide(say, 24, true); this.sign(b, a + (w - all) / 2, t + high / 2); this.text(say, a + (w - all) / 2 + 50, t + high / 2, { size: 24, heavy: true }); };
    step('Dleft', x + 40, row, 150, 90, '\u22121'); this.row('count', 810, row, 300, String(q.count), { h: 90, center: true, size: 34 }); step('Dright', x + W - 190, row, 150, 90, '+1');
    this.text(`of ${q.max}` + (q.each ? `, ${q.each} each: ${q.each * q.count} coins` : ''), 960, row + 104 + 20 * z, { size: 26, align: 'center', w: W - 60 }); const low = row + 158 + 34 * (z - 1); step('Ddown', 770, low, 150, 56, '\u221210'); step('Dup', 1000, low, 150, 56, '+10'); this.prompts([['A', q.word || 'Accept'], ['Y', 'All', { off: q.count >= q.max }], ['B', 'Cancel']]);
  });
};
PP.boxes = (run, b, s) => {
  if (run.is('more')) { if (b !== 'A') return b !== 'B' && !/^(up|down|left|right)$/.test(b); const e = s.more.entries[+run.focused.split(' ')[1]]; if (!e || e.off) { if (e) run.tell(e.right); return true; } run.close(); e.act(); return true; }
  if (run.is('ask')) { if (b !== 'A') return b !== 'B' && !/^(left|right)$/.test(b); const yes = run.focused === 'yes'; run.close(); if (yes) s.ask.act(); return true; }
  if (!run.is('amount')) return false; const q = s.amount, by = { left: -1, right: 1, up: 10, down: -10 }[b]; if (by) { q.count = clamp(q.count + by, 0, q.max); return true; } if (b === 'Y') q.count = q.max; else if (b === 'A') { run.close(); if (q.count) q.act(q.count); } return b !== 'B';
};
})();
