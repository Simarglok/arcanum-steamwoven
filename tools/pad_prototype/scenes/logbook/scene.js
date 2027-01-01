/* The scene `logbook`: seven parts and the messages. Places, buttons, order, colours and words are the game's of today (PadLogbookPage, AreaLogbook); new here: rows of two lines with their date, hiding the quests that are done, and an entry in large letters. All entries are made up. */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures;
const T = {
  sets: {
    today: { name: 'As in the game', theme: 'wood', motion: 'full', rows: '1', entry: '3' },
    two: { name: 'Two lines', theme: 'glass', motion: 'full', rows: '2', entry: '3' }
  },
  rows: { 1: { name: 'One line each', motion: { accent: 'the frame slides to the next line; a part slides in from its side' } }, 2: { name: 'Two lines, with reading and hiding', motion: { accent: 'the same' } } },
  entry: { 3: { name: 'On a plate' }, 4: { name: 'On paper' } },
  w: 800, panel: { x: 936, y: M.top, w: 888, h: 738 }, high: 116, pitch: 124,
  loop: { length: 14000, parts: [[0, 'The quests'], [3600, 'Only what is open'], [5600, 'The other parts'], [11000, 'An entry in full']], focus: { rows: [[0, 3400]], entry: [[0, 3400]] } }
};
// state: what the colour tells, in a word. said: heard of; open: taken or reached; done, lost: struck through
const Q = { said: ['mentioned', 'text'], taken: ['accepted', 'magick'], reached: ['achieved', 'magick'], done: ['completed', 'good', true], other: ['completed by someone else', 'danger', true], lost: ['botched', 'danger', true] }, K = { blessing: ['blessing', 'magick'], curse: ['curse', 'danger'], healed: ['healed', 'quiet', true] };
const PARTS = [
  ['Rumours and notes', [['March 5, 1885 2:40pm', 'The grey ship anchors after midnight and is gone by dawn. Nobody at the customs house writes it down.'], ['March 5, 1885 11:05am', 'Children say that somebody lives in the drains below the quay. They leave bread there, and it is taken.'], ['March 4, 1885 6:20pm', 'A woman at the fish market buys old keys. She pays well and does not ask which door.'], ['March 3, 1885 9:12am', 'The keeper of Lock Nine is dead. The lock still works, twice a day, at the right time.', 'healed', 'settled']]],
  ['Quests', [['March 5, 1885 3:14pm', 'Find the clerk who signed for the crate. He was last seen with a red umbrella near the rope works, and he owes money to three people there.', 'taken'], ['March 5, 1885 1:02pm', 'The harbour master has lost a crate and will not say what was in it.', 'said'], ['March 5, 1885 10:30am', 'Tell the widow that her boat was found.', 'reached'], ['March 4, 1885 8:45pm', 'Carry the lamp up to the lighthouse before the fog comes in.', 'done'], ['March 4, 1885 5:10pm', 'Mend the pump in the lower yard.', 'other'], ['March 4, 1885 2:00pm', 'Keep the letter dry until it is in the hands of the abbot, and do not read it, whatever the ferryman says about it.', 'lost'], ['March 4, 1885 11:20am', 'Bring twenty paces of good rope to Nan Tolley at the fish market. She says the last rope was neither.', 'taken'], ['March 3, 1885 7:30pm', 'Three toughs take a toll from every boat at the quay. The fishwives would like to see them gone, and would pay for it in eels.', 'taken'], ['March 3, 1885 4:15pm', 'Look into the ledger of the customs house. The third column is the one that counts.', 'said'], ['March 3, 1885 12:00am', 'Win back the watch of Wim Sadler.', 'done'], ['March 2, 1885 6:50pm', 'Ask at Sedge Abbey who lit the chapel window.', 'taken'], ['March 2, 1885 9:05am', 'Leave the house of your cousins before they count the spoons.', 'done']]],
  ['Reputations', [['March 5, 1885 8:00am', 'Friend of the Fishwives. They sell to you first and tell you who came before you.'], ['March 2, 1885 9:30pm', 'The One Who Counted the Spoons. Your cousins tell it at every table.']]],
  ['Blessings and curses', [['March 4, 1885 3:33am', 'Salt in the Blood. Poison leaves you faster, and you are always thirsty.', 'blessing'], ['March 3, 1885 11:59pm', 'The Ferryman\u2019s Word. Nobody who deals with you will believe the first price.', 'curse']]],
  ['Kills and injuries', [['', 'Kills in all: 14'], ['', 'The strongest: a grey boar, level 9'], ['', 'The weakest: a rat, level 1'], ['March 4, 1885 2:10pm', 'Left arm broken by the grey boar.', 'healed'], ['March 5, 1885 9:40am', 'A scar over the right eye, by Hook Sarn. Beauty 1 less.']]],
  ['Background', [['', 'Raised by the lock keeper. You hear a lock before you see it: a little better with locks, a little worse with people.']]],
  ['Keys', [['March 5, 1885 7:15am', 'Key to the room above the tavern. Paid until the end of the week.'], ['March 3, 1885 4:40pm', 'Key with a blue thread. It fits nothing you have tried.']]],
  ['Messages', [['', 'You feel the blessing of the sea: Salt in the Blood.', 'blessing'], ['', 'Game saved.'], ['', 'You are missing a part: Gears.'], ['', 'The word of the ferryman lies on you.', 'curse'], ['', 'Welcome to level 6.']]]
].map(([name, L], p) => ({ name, entries: L.map(([date, text, kind, word], i) => { const q = p === 1 ? Q[kind] : K[kind] || ['', 'text']; return { id: i, date, text, kind, say: word || q[0], role: q[1], struck: !!q[2] }; }) }));
const open = (s, e) => !s.hide || !s.two || s.part !== 1 || !e.struck, shown = s => PARTS[s.part].entries.filter(e => open(s, e));
const turn = (run, s, to, by) => { s.part = to; s.by = by; run.changed('part'); };

PP.page({
  id: 'logbook', title: 'Logbook', tab: true, numbers: T, elements: [['rows', 'The rows'], ['entry', 'The open entry']], first: 'part1 0',
  note: 'New against the game: two lines with the day, an entry in large letters on A, hiding what is done on X (2), and paper (4).',
  steps: [[700, 'down'], [1300, 'down'], [1900, 'down'], [2500, 'down'], [3700, 'X'], [4700, 'X'], [5700, 'RT'], [6500, 'RT'], [7300, 'RT'], [8100, 'RT'], [8900, 'RT'], [9700, 'RT'], [10500, 'RT'], [11300, 'A'], [12700, 'B']],
  begin: () => ({ part: 1, by: 1, hide: false }),
  draw(ui, s) {
    ui.layer('page', () => {
      const two = s.two = ui.style.rows === '2', L = shown(s); ui.page(); ui.tabs('logbook'); ui.parts(PARTS.map(p => p.name), s.part, i => { if (i !== s.part) turn(ui.run, s, i, i > s.part ? 1 : -1); });
      let at; ui.slide('part', s.by, () => { at = ui.list('part' + s.part, 96, M.top, T.w, 738, L.map(e => ({ id: e.id, label: e.text, right: two ? '' : e.say, strike: e.struck, ...(two ? { draw: b => pair(ui, b, e) } : { draw: b => one(ui, b, e) }), ...(two ? {} : { right: '' }) })), { empty: 'Nothing yet', pitch: two ? T.pitch : 68 }); });
      const id = (ui.level.focus || '').split(' ')[1], e = L.find(q => String(q.id) === id) || (at.chosen && L.find(q => q.id === at.chosen.id)) || L[0], paper = ui.style.entry === '4', P = T.panel;
      if (e && paper) { ui.paper(P.x, P.y, P.w, P.h); ui.story(P, (x, y, w) => entry(ui, e, x, y, w, true), { bare: true, side: 48, top: 40 }); } else if (e) ui.story(P, (x, y, w) => entry(ui, e, x, y, w, false)); else ui.panel(P.x, P.y, P.w, P.h);
      if (ui.run.is('page')) ui.prompts([...(two ? [['A', 'Read it large', { off: !e }]] : []), ...(two && s.part === 1 ? [['X', s.hide ? 'Show all' : 'Hide what is done']] : []), ['B', 'Back']]);
    });
    ui.layer('large', () => { const e = s.large; if (!e) return; const size = 34, w = 1100, L = ui.wrap(e.text, w - 120, size), h = 246 + L.length * ui.line(size), y = Math.max(40, Math.round((1000 - h) / 2)); ui.panel(410, y, w, h); ui.whole([e.date, e.say].filter(Boolean).join(', ') || PARTS[s.part].name, 960, y + 64, w - 120, { size: 28, heavy: true, align: 'center', role: e.role === 'text' ? 'title' : e.role }); const end = ui.lines(e.text, 470, y + 120, w - 120, { size }); ui.row('ok', 810, end + 30, 300, 'Close', { h: 72, center: true, size: 26 }); ui.prompts([['A', 'Close'], ['B', 'Back']]); });
  },
  press(run, b, s) {
    if (run.is('large')) { if (b === 'A') run.close(); return b !== 'B'; } const n = PARTS.length, by = b === 'RT' ? 1 : -1; if (b === 'LT' || b === 'RT') { turn(run, s, (s.part + by + n) % n, by); return true; }
    if (!s.two) return b === 'A'; if (b === 'X') { if (s.part === 1) { s.hide = !s.hide; run.tell(s.hide ? 'Only what is open' : 'All quests'); } return true; } if (b === 'A') { const e = PARTS[s.part].entries[+run.focused.split(' ')[1]]; if (e) { s.large = e; run.open('large', 'ok'); } return true; } return false;
  }
});
const ink = (b, e) => b.role === 'onFocus' ? b.role : e.role;
function one(ui, b, e) { const r = e.say ? Math.min(ui.wide(e.say, 24, b.heavy), b.w * .4) : 0; ui.text(e.text, b.x + 18, b.y + b.h / 2, { role: ink(b, e), heavy: b.heavy, strike: e.struck, w: b.w - r - (r ? 60 : 36) }); if (e.say) ui.whole(e.say, b.x + b.w - 18, b.y + b.h / 2, r + 2, { align: 'right', role: ink(b, e), heavy: b.heavy }); }
// As many lines of the text as fit, and under them the day and the word.
function pair(ui, b, e) { const low = e.date || e.say ? ui.line(22) : 0, p = ui.line(), n = Math.max(1, Math.floor((b.h - 10 - low) / (p * .86))), L = ui.wrap(e.text, b.w - 40, 24, b.heavy), out = L.slice(0, n); if (L.length > n) out[n - 1] = ui.short(out[n - 1] + ' \u2026', b.w - 40, 24, b.heavy); const k = out.length, top = b.y + (b.h - k * p * .86 - low) / 2; out.forEach((l, i) => ui.text(l, b.x + 20, top + p * .86 * (i + .5), { role: ink(b, e), heavy: b.heavy, strike: e.struck })); const y = top + k * p * .86 + low / 2, r = e.say ? ui.wide(e.say, 22, true) : 0; if (e.say) ui.text(e.say, b.x + b.w - 20, y, { size: 22, heavy: true, align: 'right', role: ink(b, e) }); ui.whole(e.date, b.x + 20, y, b.w - r - 64, { size: 22, role: b.role === 'onFocus' ? b.role : 'quiet' }); }
function entry(ui, e, x, y, w, paper) { const role = paper ? 'ink' : e.role, r = e.say ? ui.wide(e.say, 28, true) : 0, side = ui.wide(e.date, 28, true) + r + 30 <= w; if (e.date) { const end = ui.lines(e.date, x, y, w, { size: 28, heavy: true, role }); if (e.say && side) ui.text(e.say, x + w, y + ui.line(28) / 2, { size: 28, heavy: true, align: 'right', role }); y = end; } if (e.say && !(e.date && side)) y = ui.lines(e.say, x, y, w, { size: 28, heavy: true, role }); if (e.date || e.say) y += 10; return ui.lines(e.text, x, y, w, { size: 28, role, strike: e.struck }); }
})();
