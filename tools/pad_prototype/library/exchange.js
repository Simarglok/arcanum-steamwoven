/* The library, part 6: the screen on which things change hands (the game's PadExchangePage): the other side, the thing in focus, the own bag. Trade and search are this one screen with other words, as in the game.
   A scene gives what differs:
   layout(ui): 'bag' (their things as a list, yours in the cells), 'lists' (both as lists with names) or 'window' (one list at a time over the world);
   names(s): { title, partner, theirs, mine, nothing, noAll }; list(s): their items; right(s, item, mine): [words at the end of its row, a role]; why(s, item, mine): why it cannot go, short, or null; word(s, mine): what A does;
   foot(ui, s, item, mine, x, y, w): under the thing, gives back its height; answer(s, item, mine): [whether it can go, in a sentence, good]; act(run, s, item, mine); more(run, s, item, mine): entries; read(run, s, item): what A held does on a paper of theirs, take it and read it, null where nothing is read; all: [word, (run, s)] for Y; behind(ui, s): the world. */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures, things = PP.things, GRID = 1214, LIST = 510, PANEL = { x: 640, w: 540 }, FLY = 160, HIGH = PP.Bag.rows * M.cell, ROW = (HIGH + M.row.gap) / 11, WINDOW = { x: 96, y: 150, w: 720, h: 776 };      // ROW: eleven rows end level with the panel and the cells beside them
const isMine = id => !!id && id.startsWith('mine '), one = id => id ? id.slice(id.indexOf(' ') + 1) : null;
PP.exchange = K => {
  const at = (s, id) => isMine(id) ? s.bag.find(one(id)) : K.list(s).find(i => i.id === one(id)) || null, mode = run => K.layout(run.choice), paper = (i, mine) => !!K.read && !mine && !!i && PP.readable(i.thing);
  const toMine = (run, s) => { s.side = 'mine'; const i = s.bag.find(s.mine) || s.bag.items[0]; run.focus('mine ' + (i ? i.id : 'nothing')); }, toTheirs = (run, s) => { s.side = 'theirs'; const L = K.list(s), kept = run.lists.theirs && run.lists.theirs.chosen; run.focus(kept && L.some(i => 'theirs ' + i.id === kept) ? kept : 'theirs ' + (L[0] ? L[0].id : 'nothing')); };
  // The thing flies to the other side while the page shows already what came of it.
  function fly(run, s, item, to) { const p = run.place(), w = mode(run); if (!p) return; s.fly = { thing: item.thing, from: { x: p.x, y: p.y, w: isMine(p.id) && w === 'bag' ? p.w : 80, h: p.h }, to: to && w === 'bag' ? PP.cellBox(GRID, to) : w === 'window' ? { x: WINDOW.x + (isMine(p.id) ? 110 : 430), y: WINDOW.y + 24, w: 70, h: 50 } : { x: isMine(p.id) ? M.left : GRID, y: M.top, w: 80, h: 60 } }; run.changed('fly'); }

  function draw(ui, s) {
    const run = ui.run, L = ui.level, mode = K.layout(ui.style), N = K.names(s), window = mode === 'window', focus = L.focus, mine = isMine(focus) || !focus && s.side === 'mine', item = at(s, focus); if (mine && item) s.mine = item.id; s.side = mine ? 'mine' : 'theirs'; const list = K.list(s);
    if (window) K.behind(ui, s); else ui.page();
    const rows = (name, items, own) => items.map(i => { const why = K.why(s, i, own), [right, tell] = K.right(s, i, own); return ui.thingRow(i, right, { off: !!why, tell }); });
    // The two sides with LT and RT.
    const side = (x, w, y, b, own, name) => { const open = own === mine, sign = M.tabs.sign, a = b === 'LT' ? x + sign + 6 : x; ui.place('button ' + b, b === 'LT' ? x : x + w - sign, y, sign, 56, { aside: true, button: b }); ui.sign(b, (b === 'LT' ? x : x + w - sign) + (sign - ui.signWidth(b)) / 2, y + 28); ui.place('side ' + b, a, y, w - sign - 6, 56, { aside: true, press: () => open || (own ? toMine : toTheirs)(run, s) }); ui.dress(open ? 'tab' : 'row', a, y, w - sign - 6, 56); ui.whole(name, a + (w - sign - 6) / 2, y + 28, w - sign - 24, { size: 26, heavy: open, role: open ? 'bright' : 'quiet', align: 'center' }); };
    const foot = item ? (x, y, w) => { let h = K.foot ? K.foot(ui, s, item, mine, x, y, w) : 0; const [say, good] = K.answer(s, item, mine); if (say) h = ui.lines(say, x, y + h, w, { heavy: true, role: good ? 'text' : 'danger' }) - y + 6; return h + (window ? 0 : ui.carried(s, x, y + h, w, { most: ui.choice.text > 1 ? 1 : 2 })); } : (x, y, w) => ui.carried(s, x, y, w);
    const t = item && things[item.thing], worn = t && t.slots ? t.slots.map(q => s.worn[q]).find(Boolean) || null : null, panel = { worn: mine && !t ? null : worn, compare: K.compare ? K.compare(ui.style) : 'columns', foot, note: item && item.worn ? 'worn' : '' };
    if (window) {
      const W = WINDOW; ui.panel(W.x, W.y, W.w, W.h); side(W.x + 24, 356, W.y + 24, 'LT', false, N.partner); side(W.x + 390, 306, W.y + 24, 'RT', true, 'Your bag'); ui.text(mine ? N.mine : N.theirs, W.x + 30, W.y + 108, { role: 'quiet' });
      ui.slide('side', mine ? 1 : -1, () => ui.list(mine ? 'mine' : 'theirs', W.x + 24, W.y + 138, W.w - 72, W.h - 160, rows(mine ? 'mine' : 'theirs', mine ? s.bag.items : list, mine), { empty: mine ? 'Your bag is empty' : N.nothing })); ui.details({ x: W.x + W.w + 16, y: W.y, w: 520, h: W.h }, item, panel);
    } else {
      side(M.left, LIST, M.tabs.y, 'LT', false, N.partner); ui.text(N.title, PANEL.x + PANEL.w / 2, 82, { size: M.title, heavy: true, role: 'title', align: 'center', w: PANEL.w }); side(GRID, 610, M.tabs.y, 'RT', true, 'Your bag'); ui.text(N.theirs, M.left, 158, { role: 'quiet', w: LIST }); ui.text(N.mine, GRID, 158, { role: 'quiet', w: 610 });
      ui.list('theirs', M.left, M.top, LIST, HIGH, rows('theirs', list, false), { empty: N.nothing, pitch: ROW }); ui.details({ ...PANEL, y: M.top, h: HIGH }, item, panel);
      if (mode === 'lists') ui.list('mine', GRID, M.top, 590, HIGH, rows('mine', s.bag.items, true), { empty: 'Your bag is empty', pitch: ROW });
      else {
        ui.cells('mine', s.bag, GRID, { more: i => ({ off: !!K.why(s, i, true), marked: !mine && i.id === s.mine }) });
        const room = !mine && item && !K.why(s, item, false) && !t.stack && s.bag.room(item.thing); if (room) { const b = PP.cellBox(GRID, { thing: item.thing, x: room[0], y: room[1] }); ui.part('edge', b.x, b.y, b.w, b.h); ui.picture(item.thing, b.x + 4, b.y + 4, b.w - 8, b.h - 8, .32); }      // where it would lie
        if (!s.bag.items.length) ui.row('mine nothing', GRID, M.top, 610, 'Your bag is empty', { off: true });
      }
    }
    const q = ui.since('fly', FLY); if (s.fly && q < 1) { const { from: a, to: b, thing } = s.fly, m = k => a[k] + (b[k] - a[k]) * q; ui.picture(thing, m('x'), m('y'), m('w'), m('h'), 1 - q * .4); }
    if (run.is(L.name)) ui.prompts([['A', K.word(s, mine), { off: !item || !!K.why(s, item, mine) }], ...(paper(item, mine) ? [['A', `Hold: ${K.word(s, mine).toLowerCase()} and read`, { hold: true, held: ui.held('A'), off: !!K.why(s, item, mine) }], ['View', 'Hold: more', { hold: true, held: ui.held('View') }]] : [['X', 'More', { off: !item }]]), ...(K.all && !N.noAll ? [['Y', K.all[0], { off: !list.length }]] : []), ['B', 'Back']]);
  }

  const more = (run, s, item, mine) => PP.more(run, s, things[item.thing].name, [[K.word(s, mine), K.why(s, item, mine), () => K.act(run, s, item, mine), !!K.why(s, item, mine)], ...(paper(item, mine) ? [[K.word(s, mine) + ' and read', K.why(s, item, mine), () => K.read(run, s, item), !!K.why(s, item, mine)]] : []), ...K.more(run, s, item, mine), ...(mine ? [['Put your bag in order', '', () => run.tell(s.bag.sort() ? 'Your bag is in order' : 'Your bag is in order already')]] : [])]);
  const does = (run, s, item, mine, act) => { const why = K.why(s, item, mine); if (why) run.tell(K.answer(s, item, mine)[0]); else act(run, s, item, mine); };
  // A on a paper waits until it is let go, since held it reads. View held opens all that can be done, as everywhere.
  function hold(run, b, s) { const item = at(s, run.focused), mine = isMine(run.focused); if (run.layers.length > 1 || !item || s.armed !== b) return; s.armed = null; if (b === 'A') does(run, s, item, mine, K.read); else more(run, s, item, mine); }
  function release(run, b, s, { here }) { const item = at(s, run.focused); if (s.armed !== b) return; s.armed = null; if (b === 'A' && here && item && run.layers.length === 1) does(run, s, item, isMine(run.focused), K.act); }
  function press(run, b, s, again) {
    if (PP.boxes(run, b, s)) return true; if (run.layers.length > 1) return false; const id = run.focused, item = at(s, id), mine = isMine(id);
    if (b === 'LT' || b === 'RT') { const own = b === 'RT'; if (own !== mine) { run.changed('side'); (own ? toMine : toTheirs)(run, s); } return true; }
    if (mode(run) === 'window' && !again && (b === 'left' || b === 'right')) { const own = b === 'right'; if (own !== mine) { run.changed('side'); (own ? toMine : toTheirs)(run, s); } return true; }
    s.armed = null; if (b === 'A') { if (!item) return true; if (paper(item, mine)) s.armed = 'A'; else does(run, s, item, mine, K.act); return true; } if (b === 'View') { s.armed = item ? 'View' : null; return true; }
    if (b === 'X') { if (item) more(run, s, item, mine); return true; }
    if (b === 'Y') { if (K.all && !K.names(s).noAll && K.list(s).length) K.all[1](run, s); return true; }
    if (b === 'B' && K.back) { K.back(run, s); return true; } return false;
  }
  // From the list right into the own things and back; in the cells from thing to thing by where they lie. A held direction stops between the sides.
  function next(places, from, dir, again, run) {
    const s = run.state; if (run.layers.length > 1) return PP.next(places, from, dir, again); const mine = isMine(from.id), flat = mode(run) !== 'bag', named = id => places.find(p => p.id === id) || null, other = mine ? dir === 'left' : dir === 'right';
    if (mode(run) === 'window') return dir === 'left' || dir === 'right' ? null : PP.next(places, from, dir, again); const over = () => { if (again) return null; const kept = run.lists.theirs && run.lists.theirs.chosen; return mine ? named(kept) || places.find(p => p.id.startsWith('theirs ') && !p.hidden) : named('mine ' + s.mine) || places.find(p => isMine(p.id) && !p.hidden) || null; };
    if (mine && !flat) { const own = places.filter(p => isMine(p.id)), to = PP.walk(own)(from.id, dir); return to ? named(to) : other ? over() : null; } if (other) return over(); return dir === 'left' || dir === 'right' ? null : PP.next(places.filter(p => p.list === from.list), from, dir, again);
  }
  // A part of a pile, or the whole thing at once. done(n): what the scene does with them.
  const many = (run, s, item, each, word, done) => item.count > 1 ? PP.amount(run, s, { name: things[item.thing].name, max: item.count, each, word, act: done }) : done(1);
  return { draw, press, hold, release, next, fly, many, toMine, toTheirs };
};
})();
