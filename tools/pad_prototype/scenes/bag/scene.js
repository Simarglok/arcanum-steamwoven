/* The scene `bag`: the page Inventory. Places, buttons and words are the game's of today (PadBagPage, PadBagMovePage, PadPutPage); new here and not in the game yet: the list of names, dividing a pile, and the comparison by what changes. */
(() => {
'use strict';
const PP = window.PadPrototype, things = PP.things, M = PP.measures, C = M.cell, [W, H] = [PP.Bag.columns, PP.Bag.rows];
const T = {
  sets: {
    today: { name: 'As in the game', theme: 'wood', motion: 'full', view: '1', hand: '3', compare: '5' },
    names: { name: 'With names', theme: 'glass', motion: 'full', view: '2', hand: '4', compare: '6' }
  },
  view: { 1: { name: 'Body and cells', motion: { accent: 'the frame slides the last steps to the next thing' } }, 2: { name: 'Names and cells', motion: { accent: 'the same; the list goes along with the cells' } } },
  hand: { 3: { name: 'Framed in its cells', motion: { accent: 'the thing stands in the next cells at once' } }, 4: { name: 'Lifted', motion: { accent: 'the thing rises off the bag and glides to the next cells in 90 ms' }, rise: 12 } },
  compare: { 5: { name: 'Two columns', as: 'columns' }, 6: { name: 'What changes', as: 'change' } },
  cells: 730, panel: { x: 1364, y: M.top, w: 460, h: H * C }, left: { x: M.left, w: 610, list: 590, sums: 774 }, button: { y: 888, h: 58 },
  // The places of the original's window (its table 0x5CAC58, in cells of 32 pixels) in cells as large as those of the bag: [name, words, column, row, width, height]
  body: { columns: 10, rows: 6, foot: [3, 4, 3], places: [['head', 'Head', 4, 0, 2, 2], ['neck', 'Neck', 7, 1, 2, 1], ['weapon', 'Weapon', 0, 2, 3, 4], ['armour', 'Armour', 3, 2, 4, 5], ['shield', 'Shield', 7, 2, 3, 4], ['ring', 'Ring', 7, 0, 1, 1], ['hands', 'Hands', 1, 0, 2, 2], ['ring2', 'Second ring', 8, 0, 1, 1], ['feet', 'Feet', 4, 7, 2, 2]],
    worn: C / 32 / 4, empty: C / 114, sums: { y: M.top + 6 * C + 16, w: 167, h: 150 } },      // worn, empty: the units of a pixel of those pictures; foot: column, width and height of the cells under the armour
  loop: { length: 19000, parts: [[0, 'Through the bag'], [3200, 'A part of it'], [5200, 'Wearing'], [7000, 'Taking up and moving'], [9900, 'The menu of a pile'], [11300, 'Dividing it'], [13600, 'Putting in order'], [15000, 'On a button']], focus: { view: [[0, 5200]], hand: [[7000, 9600]], compare: [[300, 3200]] } }
};
const FILTERS = [['All', null], ['Arms', 'arms'], ['Clothes', 'clothes'], ['Potions, food', 'food'], ['Papers', 'papers'], ['Other', 'other']], names = s => s.view === '2';
const lit = (s, i) => !FILTERS[s.part] || !FILTERS[s.part][1] || things[i.thing].type === FILTERS[s.part][1], one = id => id ? id.slice(id.indexOf(' ') + 1) : null, BUTTONS = ['X', 'Y', 'RB', 'RT', 'X', 'Y', 'RB', 'RT', 'A', 'B'];
const SPOTS = [[0, 1], [1, 0], [0, 0], [2, 0], [0, 1], [1, 0], [0, 0], [2, 0], [1, 1], [2, 1]];      // column and row of each of the ten under the thumb
const nameOf = place => (place < 4 ? '' : 'LT and ') + BUTTONS[place];

// What the focus stands on: { item } in the bag or { item, slot } on the body.
const place = name => T.body.places.find(p => p[0] === name);
const at = (s, id) => !id ? null : /^(bag|name) /.test(id) ? (i => i && { item: i })(s.bag.find(one(id))) : id.startsWith('worn ') && s.worn[one(id)] ? { item: { id, thing: s.worn[one(id)], count: 1 }, slot: one(id) } : null;
const wear = (run, s, i, slot) => { const was = s.worn[slot], t = things[i.thing]; if (t.broken) { run.tell(`You cannot wear ${t.name}: it is broken`); return; } const from = run.place(); if (!was) s.bag.take(i.id); else if (!s.bag.swap(i.id, 1, was)) { run.tell(`${things[was].name} stays on: there is no room in your bag`); return; } s.worn[slot] = i.thing; const P = T.body.places.find(p => p[0] === slot); if (!names(s) && from) { s.fly = { thing: i.thing, from, to: body(P) }; run.changed('fly'); } run.tell(`You now wear ${t.name}${was ? `. ${things[was].name} is back in your bag` : ''}`); };
const body = ([, , a, b, w, h]) => ({ x: M.left + a * C + 1, y: M.top + b * C + 1, w: w * C - 2, h: h * C - 2 });
// What A does with it: [the word, what it does, whether A has to be held for it, because the thing is used up].
function main(run, s, q) { const act = q && first(run, s, q); return act ? [...act, !q.slot && PP.spent(q.item.thing)] : null; }
function first(run, s, q) {
  const t = things[q.item.thing], i = q.item;
  if (q.slot) return ['Take off', () => { if (!s.bag.add(i.thing)) { run.tell(`${t.name} stays on: there is no room in your bag`); return; } delete s.worn[q.slot]; run.tell('You took off ' + t.name); }];
  if (t.slots && t.slots.length === 1) return ['Wear', () => wear(run, s, i, t.slots[0])]; if (t.slots) return ['Wear', () => PP.more(run, s, 'On which hand?', t.slots.map(p => [T.body.places.find(b => b[0] === p)[1], s.worn[p] ? things[s.worn[p]].name : 'nothing there', () => wear(run, s, i, p)]))];
  if (t.use === 'Read') return ['Read', () => run.read(i.thing)]; if (t.use === 'Throw' || t.use === 'Use lockpicks') return [t.use, () => run.leave({ say: t.use === 'Throw' ? `Where do you throw ${t.name}?` : 'What do you want to open?' })]; return t.use ? ['Use', () => { s.bag.take(i.id, 1); run.tell(`You used ${t.name}${s.bag.find(i.id) ? '' : '. It is used up'}`); }] : null;
}
const lift = (run, s, i) => { s.lift = { id: i.id, thing: i.thing, count: i.count, x: i.x, y: i.y, back: names(s) && run.focused.startsWith('name') ? run.focused : 'bag ' + i.id, was: [i.x, i.y] }; run.focus('in hand', true); run.changed('lift'); };
const many = (run, s, i, word, act) => i.count > 1 ? PP.amount(run, s, { name: things[i.thing].name, max: i.count, word, act }) : act(1);
const sort = (run, s) => run.tell(s.bag.sort() ? 'Your bag is in order' : 'Your bag is in order already');
const drop = (run, s, q) => many(run, s, q.item, 'Drop', n => { if (q.slot) delete s.worn[q.slot]; else s.bag.take(q.item.id, n); run.tell(`You dropped ${n > 1 ? `${things[q.item.thing].name} (${n})` : things[q.item.thing].name}`); });
function put(run, s, q, opener) { const t = things[q.item.thing]; if (q.slot) { run.tell('What you wear cannot lie on a button. Take it off first.'); return; } if (t.stack) { run.tell('Gold and ammunition cannot lie on a button.'); return; } const kind = kindAt(s, q.item.thing), free = s.slots.findIndex(b => !b); s.put = { id: q.item.id, thing: q.item.thing, count: q.item.count, far: false, down: false, opener, at: run.now }; run.open('put', 'slot ' + (kind >= 0 ? kind : free >= 0 ? free : 0)); }
// The thing leaves the bag for its button, and what lay there comes back into the bag. A kind has one button only.
const kindAt = (s, thing) => s.slots.findIndex(b => b && b.thing === thing);
function lay(run, s, place) {
  const P = s.put, name = things[P.thing].name, kind = kindAt(s, P.thing), old = s.slots[place]; if (kind >= 0 && kind !== place) { run.tell(`One of its kind lies on ${nameOf(kind)} already. Empty that button first.`); return; }
  if (!old) s.bag.take(P.id); else if (!s.bag.swap(P.id, P.count, old.thing, old.count)) { run.tell(`${old.name} stays there: there is no room in your bag`); return; }
  s.slots[place] = PP.onSlot(P.thing, P.count); run.close(); run.tell(`${name} is on ${nameOf(place)}.`);
}
const empty = (run, s, place) => { const b = s.slots[place]; if (!b) return; if (!s.bag.add(b.thing, b.count)) { run.tell(`${b.name} stays there: there is no room in your bag`); return; } s.slots[place] = null; run.tell(`${b.name} is off ${nameOf(place)}.`); };
// All that can be done with a thing: X, or View held, which is the same button everywhere.
function more(run, s, q) {
  const here = !q.slot, act = main(run, s, q), pile = here && q.item.count > 1;
      PP.more(run, s, things[q.item.thing].name, [...(act ? [[act[0], '', act[1]]] : []), ...(here ? [['Move in the bag', 'as RS does', () => lift(run, s, q.item)]] : []), ...(pile ? [['Divide the pile', '', () => PP.amount(run, s, { name: 'Divide: ' + things[q.item.thing].name, max: q.item.count - 1, count: Math.floor(q.item.count / 2), word: 'Divide', act: n => { const i = s.bag.divide(q.item.id, n); if (i) { run.look(); run.focus('bag ' + i.id); run.tell(`${n} lie beside the others now`); } else run.tell('There is no room in your bag'); } })]] : []), ['Put on a button', 'as Y does', () => put(run, s, q, 'A')], ['Drop', '', () => drop(run, s, q)]]);
}
const turn = (run, s, by) => { const n = FILTERS.length + (names(s) ? 1 : 0); s.part = (s.part + by + n) % n; s.by = by; run.changed('part'); };

PP.page({
  id: 'bag', title: 'Inventory', tab: true, numbers: T, pictures: { shared: ['things', 'worn', 'places', 'sums'] },
  elements: [['view', 'The page'], ['hand', 'A thing in hand'], ['compare', 'Comparison']],
  steps: [[500, 'right'], [1000, 'down'], [1500, 'right'], [2000, 'down'], [2500, 'right'], [3200, 'RT'], [3900, 'RT'], [4400, 'up'], [4800, 'left'], [5400, 'A'], [6200, 'LT'], [6500, 'LT'], [6700, 'down'], [7000, 'RS'], [7300, 'down'], [7500, 'down'], [7700, 'down'], [7900, 'down'], [8100, 'down'], [8300, 'down'], [8500, 'down'], [8700, 'down'], [9300, 'A'], [9600, 'up'], [10000, 'X'], [10500, 'down'], [10800, 'down'], [11300, 'A'], [11900, 'right'], [12300, 'A'], [13700, 'LS', 700], [15000, 'Y'], [15700, 'right'], [16300, 'down'], [17000, 'A'], [18300, 'B']],
  first: 'bag rifle0',
  note: 'New against the game: the list of names (2), the lifted thing (4), the comparison by what changes (6), and dividing a pile inside the bag. What is used up is used by A held. View held is More, as it is everywhere.',
  begin: () => ({ view: '1', part: 0, by: 1, lift: null, put: { thing: 'salve', far: false, down: false }, slots: [PP.onSlot('salve', 4), null, PP.onSlot('pistol', 1), PP.onSlot('wine', 1), PP.onSlot('watch', 1), null, PP.onSlot('kerosene', 2), null, PP.onSlot('camera', 1), null], worn: { weapon: 'hammer', armour: 'suit', feet: 'boots', ring: 'ring' },
    bag: new PP.Bag([['rifle', 1, 0, 0], ['sword', 1, 9, 0], ['dagger', 1, 7, 0], ['salve', 6, 8, 0], ['fine-dagger', 1, 8, 1], ['leather', 1, 0, 1], ['helmet', 1, 3, 1], ['gold', 360, 5, 1], ['bullets', 48, 5, 2], ['red-potion', 2, 7, 2], ['arrows', 30, 8, 3], ['gem-ring', 1, 7, 3], ['shield', 1, 0, 3], ['newspaper', 1, 3, 3], ['lockpicks', 1, 5, 3], ['scroll', 2, 5, 4], ['bow', 1, 7, 4], ['note', 1, 3, 5], ['bread', 1, 0, 6], ['schematic', 1, 5, 6], ['bandages', 3, 3, 7], ['grenade', 3, 4, 7], ['blue-potion', 1, 0, 8], ['key', 1, 9, 8], ['gloves', 1, 1, 8], ['lantern', 1, 7, 9]]) }),

  draw(ui, s) {
    s.view = ui.style.view; if (!names(s) && s.part >= FILTERS.length) s.part = 0;
    ui.layer('page', () => {
      const run = ui.run, focus = ui.level.focus, onBody = names(s) && s.part === FILTERS.length, held = s.lift, q = held ? { item: held } : at(s, focus), here = q && !q.slot ? q.item.id : null, B = T.button, L = T.left; if (here && !held) s.last = here;
      ui.page(); ui.tabs('bag'); const count = f => s.bag.items.filter(i => !f || things[i.thing].type === f).length; ui.parts([...FILTERS.map(([n, f]) => `${n} ${count(f)}`), ...(names(s) ? [`Worn ${Object.keys(s.worn).length}`] : [])], s.part, i => { if (i !== s.part && !s.lift) { s.by = i > s.part ? 1 : -1; s.part = i; run.changed('part'); } });
      // While a thing is in hand nothing else is a place; what is dim is passed over, and a finger on it shows all again.
      const more = i => held ? { aside: true, press: () => {} } : lit(s, i) ? { marked: names(s) && focus !== 'bag ' + i.id && s.last === i.id } : { off: true, aside: true, press: () => { s.part = 0; run.focus('bag ' + i.id); } };
      if (names(s) && !onBody && s.last && s.bag.find(s.last) && !(focus || '').startsWith('name ')) ui.run.lists.name = { top: 0, ...ui.run.lists.name, chosen: 'name ' + s.last };      // the list goes along with the cells
      if (names(s) && !onBody) ui.slide('part', s.by, () => ui.list('name', L.x, M.top, L.list, 552, s.bag.items.filter(i => lit(s, i)).map(i => ui.thingRow(i, things[i.thing].broken ? 'broken' : '', { tell: 'danger', ...(held ? { aside: true, press: () => {} } : { field: 1 }), key: kindAt(s, i.thing) })), { empty: 'Nothing of this kind' }));
      else figure(ui, s, held);
      ui.fitted(B.y - L.sums - 6, () => ui.carried(s, L.x, L.sums, L.w));
      if (held) { const way = s.bag.inTheWay(held.thing, held.x, held.y, held.id); ui.plate(L.x, B.y, L.w, B.h, { off: !!way }); ui.text(way ? 'In the way: ' + things[way.thing].name : 'It fits here', L.x + L.w / 2, B.y + B.h / 2, { align: 'center', w: L.w - 24, role: way ? 'danger' : 'text' }); }
      else ui.row('sort', L.x, B.y, L.w, 'Put in order', { h: B.h, button: 'LS', right: 'hold', held: ui.held('LS'), field: 1 });
      ui.cells('bag', s.bag, T.cells, { more: i => ({ ...more(i), key: kindAt(s, i.thing) }), hidden: held && held.id }); if (held) hand(ui, s, held); ui.details(T.panel, q && q.item, { worn: q && !q.slot && things[q.item.thing].slots ? things[q.item.thing].slots.map(p => s.worn[p]).find(Boolean) : null, compare: T.compare[ui.style.compare].as, note: q && q.slot ? 'worn: ' + place(q.slot)[1].toLowerCase() : '', empty: (focus || '').startsWith('worn ') && !held ? [place(one(focus))[1], 'Nothing worn'] : null });
      const k = ui.since('fly', 160); if (s.fly && k < 1) { const { from: a, to: b, thing } = s.fly, m = p => a[p] + (b[p] - a[p]) * k; ui.picture(thing, m('x'), m('y'), m('w'), m('h')); }
      const act = main(run, s, q); if (run.is('page')) ui.prompts(held ? [['A', 'Put down', { off: !!s.bag.inTheWay(held.thing, held.x, held.y, held.id) }], ['B', 'Put back']] : [act && act[2] ? ['A', 'Hold: ' + act[0].toLowerCase(), { hold: true, held: ui.held('A'), lit: ui.nudged() }] : ['A', focus === 'sort' ? 'Put in order' : act ? act[0] : 'Use', { off: focus !== 'sort' && !act }], q && PP.readable(q.item.thing) ? ['View', 'Hold: more', { hold: true, held: ui.held('View') }] : ['X', 'More', { off: !q }], ['Y', 'To a button', { off: !q }], ...(here && kindAt(s, q.item.thing) >= 0 ? [['Y', 'Hold: free the button', { hold: true, held: ui.held('Y') }]] : []), ['B', 'Back'], ['RS', 'Move', { off: !here }]]);
    });
    ui.layer('put', () => {
      const P = s.put, t = things[P.thing], X = 64, W0 = 1792, h = ui.slotHeight(), top = 250 - 40 * (ui.size - 1), high = 232 + 2 * h + 14 + 28, kind = kindAt(s, P.thing), far = X + W0 - 24 - 840; ui.panel(X, top, W0, high);
      ui.whole('Put on a button: ' + t.name, 960, top + 48, W0 - 60, { size: M.title, heavy: true, align: 'center', role: 'title' }); ui.whole(kind >= 0 ? `One of its kind lies on ${nameOf(kind)} already, and a kind has one button only.` : 'The thing leaves the bag for its button. What lay there comes back into the bag.', 960, top + 102, W0 - 60, { align: 'center', role: 'quiet' });
      ui.text('Straight on the button', X + 24, top + 164, { size: 26, heavy: !P.far, role: P.far ? 'quiet' : 'text' }); ui.place('six', far, top + 138, 480, 52, { aside: true, button: 'LT' }); const g = ui.sign('LT', far, top + 164); ui.text(P.far ? P.down ? 'held: one of these' : 'one of these now' : 'and one of these', far + g + 12, top + 164, { size: 26, heavy: P.far, role: P.far ? 'text' : 'quiet' });
      s.slots.forEach((b, i) => { const [a, r] = SPOTS[i]; ui.slot('slot ' + i, (i < 4 ? X + 24 : far) + a * 282, top + 214 + r * (h + 20) + (a === 1 ? 14 : 0), BUTTONS[i], b, { h, marked: i === kind }); });
      ui.prompts(P.far ? [['LT', 'Back to the four']] : [['A', 'Put it here'], ['B', 'Back'], ['LT', 'Six more'], ['RS', 'Empty it', { off: !s.slots[+one(ui.level.focus)] }]]);
    });
    ui.boxes(s);
  },

  // In the cells and on the body from thing to thing by where they lie; a held direction stops between the two.
  next(places, from, dir, again, run) {
    const s = run.state; if (run.layers.length > 1) return PP.next(places, from, dir, again); const named = id => places.find(p => p.id === id) || null;
    if (names(s) && s.part < FILTERS.length) {
      const cells = places.filter(p => p.id.startsWith('bag ')), near = () => named('bag ' + s.last) || cells[0] || null;
      if (from.id.startsWith('name ') || from.id === 'sort') return dir === 'right' ? again ? null : near() : dir === 'left' ? null : from.id === 'sort' ? PP.next(places.filter(p => p.list || p === from), from, dir, again) : dir === 'down' && from === places.filter(p => p.list).pop() ? again ? null : named('sort') : PP.next(places.filter(p => p.list), from, dir, again);
      const to = PP.walk(cells)(from.id, dir); if (!to && dir === 'left' && !again && from.y + from.h / 2 > 776) return named('sort'); return to ? named(to) : dir === 'left' && !again ? named('name ' + one(from.id)) || named('sort') : null;
    }
    const to = named(PP.walk(places.map(({ id, x, y, w, h, field }) => ({ id, x, y, w, h, field: field || 0 })))(from.id, dir)); return to && again && (to.field || 0) !== (from.field || 0) ? null : to;
  },
  press(run, b, s) {
    s.armed = null;
    if (PP.boxes(run, b, s)) return true;
    if (run.is('put')) {
      // The button that opened it, pressed again at once, does nothing (PadStack.QuietAfterA); while the six are meant, only they and LT do anything (PadPutPage.Can).
      if (b === s.put.opener && run.now - s.put.at < 250) { s.put.at = run.now; return true; }
      const far = s.put.far, place = BUTTONS.findIndex((x, i) => x === b && i >= 4 === far); if (b === 'LT') { s.put.far = s.put.down = !far; return true; } if (far ? place >= 0 : place >= 0 && b !== 'A' && b !== 'B') { lay(run, s, place); return true; }
      if (far) return b === 'RS'; const i = +one(run.focused); if (b === 'A') { lay(run, s, i); return true; } if (b === 'RS') { empty(run, s, i); return true; } return false;
    }
    if (s.lift) {
      const l = s.lift, t = things[l.thing], by = { left: [-1, 0], right: [1, 0], up: [0, -1], down: [0, 1] }[b]; if (by) { const x = Math.max(0, Math.min(W - t.w, l.x + by[0])), y = Math.max(0, Math.min(H - t.h, l.y + by[1])); if (x !== l.x || y !== l.y) { l.from = [l.x, l.y]; l.x = x; l.y = y; run.changed('hand'); } return true; }
      const way = s.bag.inTheWay(l.thing, l.x, l.y, l.id); if (b === 'A' && way) run.tell('In the way: ' + things[way.thing].name); else if (b === 'A' || b === 'B' || b === 'RS') { const i = s.bag.find(l.id); s.lift = null; if (b === 'A') { [i.x, i.y] = [l.x, l.y]; if (l.x !== l.was[0] || l.y !== l.was[1]) run.tell('You moved ' + t.name); } run.look(); run.focus(l.back, true); } return true;
    }
    if (run.layers.length > 1) return false; const q = at(s, run.focused), here = q && !q.slot; if (b === 'LT' || b === 'RT') { turn(run, s, b === 'RT' ? 1 : -1); return true; }
    if (b === 'A') { if (run.focused === 'sort') sort(run, s); else { const act = main(run, s, q); if (act && act[2]) s.armed = 'A'; else if (act) act[1](); } return true; } if (b === 'Y') { if (q) PP.grip(run, s, 'Y', here ? kindAt(s, q.item.thing) : -1, () => put(run, s, q, 'Y'), () => empty(run, s, kindAt(s, q.item.thing))); return true; } if (b === 'RS') { if (here) lift(run, s, q.item); return true; }
    if (b === 'View' && q) { s.armed = 'View'; return true; } if (b === 'X') { if (q) more(run, s, q); return true; }
    return false;
  },
  long: (run, b, s) => PP.grips(b, s),
  hold(run, b, s) { if (PP.held(b, s)) return; if (b === 'LS' && run.is('page') && !s.lift) sort(run, s); if (s.armed !== b) return; s.armed = null; const q = at(s, run.focused); if (q && b === 'View') more(run, s, q); else if (q) main(run, s, q)[1](); },
  // LT let go after a while leads back to the four, a tap keeps the six.
  release(run, b, s, { held, here }) { if (PP.left(b, s, here)) return; if (s.armed === b && b !== 'LT') { s.armed = null; if (b === 'A') run.changed('nudge'); else run.leave(); return; } if (b === 'LT' && s.put.down) { s.put.down = false; if (held >= 300) s.put.far = false; } },
  // A finger on a cell brings the thing in hand there.
  touch(run, x, y, s) { const l = s.lift; if (!l) return; const a = Math.round((x - T.cells) / C - things[l.thing].w / 2), b = Math.round((y - M.top) / C - things[l.thing].h / 2); if (x < T.cells || x > T.cells + W * C || y < M.top || y > M.top + H * C) return; l.from = [l.x, l.y]; l.x = Math.max(0, Math.min(W - things[l.thing].w, a)); l.y = Math.max(0, Math.min(H - things[l.thing].h, b)); run.changed('hand'); }
});

// The body: cells as in the bag, what is worn at its own size in its place, a dim shape where nothing is, and the two sums of it beside the feet.
function figure(ui, s, held) {
  const B = T.body, [from, wide, high] = B.foot, S = B.sums; ui.paint(c => { c.globalAlpha *= .6; for (let b = 0; b < B.rows + high; b++) for (let a = 0; a < B.columns; a++) if (b < B.rows || a >= from && a < from + wide) ui.part('cell', M.left + a * C, M.top + b * C, C, C); });
  for (const P of B.places) { const b = body(P), worn = s.worn[P[0]]; ui.thing('worn ' + P[0], b.x, b.y, b.w, b.h, '', { picture: !worn ? 'places/' + P[0] : ui.art['worn/' + worn] ? 'worn/' + worn : 'things/' + worn, natural: worn ? B.worn : B.empty, faint: !worn, field: 1, aside: !!held, press: held ? () => {} : undefined }); }
  const arms = things[s.worn.weapon], armour = Object.values(s.worn).reduce((n, t) => n + ((things[t].stats || {}).armour || 0), 0), hit = arms && arms.stats && arms.stats.damage; for (const [x, word, v] of [[M.left, 'Damage', hit ? hit.join('\u2013') : '1\u20132'], [M.left + B.columns * C - S.w, 'Armour', armour]]) { ui.plate(x, S.y, S.w, S.h); ui.whole(word, x + S.w / 2, S.y + 42, S.w - 20, { role: 'quiet', align: 'center' }); ui.whole(String(v), x + S.w / 2, S.y + 98, S.w - 20, { size: 38, heavy: true, align: 'center' }); }
}
// The thing in hand over the cells, red where another one lies.
function hand(ui, s, l) {
  const b = PP.cellBox(T.cells, l), way = s.bag.inTheWay(l.thing, l.x, l.y, l.id), S = T.hand[ui.style.hand], id = 'in hand'; if (!S.rise) { ui.thing(id, b.x, b.y, b.w, b.h, '', { picture: 'things/' + l.thing, count: l.count, taken: !!way, over: true }); return; }
  const q = ui.since('hand', 90), up = ui.since('lift', 120) * S.rise, from = l.from || [l.x, l.y], dx = (from[0] - l.x) * C * (1 - q), dy = (from[1] - l.y) * C * (1 - q); ui.place(id, b.x, b.y, b.w, b.h, { over: true });
  ui.paint(c => { c.globalAlpha *= .34; c.fillStyle = ui.role(way ? 'danger' : 'accent'); c.fillRect(b.x, b.y, b.w, b.h); }); ui.part('edge', b.x, b.y, b.w, b.h); ui.paint(c => { c.shadowColor = 'rgba(0,0,0,.85)'; c.shadowBlur = 14; c.shadowOffsetX = up * 1.2; c.shadowOffsetY = up * 1.4; ui.picture(l.thing, b.x + dx - up * .4, b.y + dy - up, b.w + up * .5, b.h + up * .5); });
  if (l.count > 1) ui.text(l.count, b.x + b.w - 7 + dx, b.y + b.h - 14 + dy - up, { size: 20, heavy: true, align: 'right' });
}
})();
