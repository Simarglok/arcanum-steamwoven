/* The scene `logbook`: seven parts and the messages. Places, buttons, order, colours and words are the game's of today (PadLogbookPage, AreaLogbook); new here: the quests in groups that fold, their order and a filter, rows of two lines with their date, and an entry in large letters. All entries are made up. */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures;
const T = {
  sets: { chosen: { name: 'Chosen', rows: '1', entry: '4' } },      // the owner's choice, 2027-01-02, in both themes
  rows: { 1: { name: 'One line each', motion: { accent: 'the frame slides to the next line; a part slides in from its side' } }, 2: { name: 'Two lines, with the day', motion: { accent: 'the same' } } },
  entry: { 3: { name: 'On a plate' }, 4: { name: 'On paper' } },
  w: 800, panel: { x: 936, y: M.top, w: 888, h: 738 }, high: 116, pitch: 124,
  large: { x: 410, w: 1100, side: 60 }, heading: 60, inset: 28, filter: { x: 560, w: 800, row: 68 },
  loop: { length: 20000, parts: [[0, 'The quests in groups'], [3700, 'Folding a group'], [5300, 'The order'], [7700, 'The filter'], [10900, 'The other parts'], [17300, 'An entry in full']], focus: { rows: [[0, 3400]], entry: [[0, 3400]] } }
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
// The groups of the quests by what the game knows of one: its state. [key, name, states, a word on it]
const GROUPS = [['active', 'Active', ['reached', 'taken'], 'What you have taken on. What is achieved stands first: it only waits to be told.'], ['heard', 'Heard of', ['said'], 'You know of these. Nobody counts on you yet.'], ['done', 'Completed', ['done'], 'Done, and told to those who asked.'], ['failed', 'Failed', ['lost', 'other'], 'Botched, or done by someone else.']];
const ORDERS = [['newest', 'Newest first'], ['oldest', 'Oldest first'], ['name', 'By name']], SORTED = [0, 1, 7], QUESTS = 1, ID = s => 'part' + s.part, groupOf = e => GROUPS.findIndex(g => g[2].includes(e.kind));
// The time of the last change as a number; messages have none and stand newest first.
const when = e => { const d = e.date.match(/^March (\d+), 1885 (\d+):(\d+)([ap])m$/); return d ? +d[1] * 1440 + (d[2] % 12 + (d[4] === 'p' ? 12 : 0)) * 60 + +d[3] : -e.id; };
const sorted = (s, L) => { const o = s.looks.order[s.part]; return o === undefined ? L : [...L].sort((a, b) => o === 2 ? a.text.localeCompare(b.text) : o ? when(a) - when(b) : when(b) - when(a)); };
const fresh = () => ({ order: { 0: 0, 1: 0, 7: 0 }, off: [], folded: ['done', 'failed'], groups: true });      // how the player looks at the lists: orders, groups left out, groups folded, whether there are groups
let kept = null;      // the same, kept while one plays: the scene opens anew each time, the looks stay
/* What stands in the list: { e } an entry, { g, n } the heading of a group with its number, in the order of the screen. */
const shown = s => {
  const all = PARTS[s.part].entries; if (s.part !== QUESTS) return sorted(s, all).map(e => ({ e })); const O = s.looks, L = sorted(s, all.filter(e => !O.off.includes(GROUPS[groupOf(e)][0]))); if (!O.groups) return L.map(e => ({ e }));
  return GROUPS.flatMap((g, i) => { const mine = L.filter(e => groupOf(e) === i).sort((a, b) => g[2].indexOf(a.kind === 'reached' ? 'reached' : g[2][g[2].length - 1]) - g[2].indexOf(b.kind === 'reached' ? 'reached' : g[2][g[2].length - 1])); return mine.length ? [{ g: i, n: mine.length }, ...(O.folded.includes(g[0]) ? [] : mine.map(e => ({ e })))] : []; });
};
const idOf = q => q.e ? q.e.id : 'g' + q.g, left = s => PARTS[QUESTS].entries.filter(e => s.looks.off.includes(GROUPS[groupOf(e)][0])).length;
// What the focus of the page stands on. A quest whose group was folded or left out leads to the heading of its group, if that is there.
const standing = (s, id) => shown(s).find(q => ID(s) + ' ' + idOf(q) === id) || null;
function settle(run, s) { const L = run.layers[0]; if (run.live) kept = s.looks; if (standing(s, L.focus)) return; const e = PARTS[s.part].entries[+(L.focus || '').split(' ')[1]], g = e && shown(s).find(q => q.g === groupOf(e)); if (g) Object.assign(L, { focus: ID(s) + ' ' + idOf(g), from: null, since: -1e9 }); }

PP.page({
  id: 'logbook', title: 'Logbook', tab: true, numbers: T, elements: [['rows', 'The rows'], ['entry', 'The open entry']], first: 'part1 2',
  note: 'New against the game: the quests in groups that fold with A, their order on Y, a filter on X, an entry in large letters on A; two lines with the day (2), and paper (4).',
  steps: [[700, 'down'], [1300, 'down'], [1900, 'down'], [2500, 'down'], [3100, 'down'], [3800, 'A'], [4600, 'A'], [5400, 'Y'], [6200, 'Y'], [7000, 'Y'], [7800, 'X'], [8400, 'down'], [8900, 'A'], [9500, 'up'], [10300, 'B'], [11000, 'RT'], [11900, 'RT'], [12800, 'RT'], [13700, 'RT'], [14600, 'RT'], [15500, 'RT'], [16400, 'RT'], [17400, 'A'], [18900, 'B']],
  begin: () => ({ part: QUESTS, by: 1, looks: fresh(), met: false }),
  draw(ui, s) {
    if (ui.run.live && !s.met) { s.met = true; if (kept) s.looks = kept; }
    ui.layer('page', () => {
      const two = s.two = ui.style.rows === '2', L = shown(s), quests = s.part === QUESTS, grouped = quests && s.looks.groups; ui.page(); ui.tabs('logbook'); ui.parts(PARTS.map(p => p.name), s.part, i => { if (i !== s.part) PP.part(ui.run, s, i, i > s.part ? 1 : -1); });
      let at; ui.slide('part', s.by, () => { at = ui.list(ID(s), 96, M.top, T.w, 738, L.map(q => q.e ? { id: idOf(q), label: '', dx: grouped ? T.inset : 0, draw: b => (two ? pair : one)(ui, b, q.e) } : { id: idOf(q), label: '', h: T.heading, draw: b => heading(ui, b, q, s) }), { empty: quests && left(s) ? 'The filter leaves nothing' : 'Nothing yet', pitch: two ? T.pitch : 68 }); });
      const q = standing(s, ui.level.focus) || (at.chosen && standing(s, ID(s) + ' ' + at.chosen.id)) || L[0], e = q && q.e, paper = ui.style.entry === '4', P = T.panel, g = q && !e && GROUPS[q.g], tell = (x, y, w, on) => e ? entry(ui, e, x, y, w, on, quests) : g ? ui.lines(g[3], x, ui.lines(`${g[1]}, ${q.n}`, x, y, w, { size: 28, heavy: true, role: on ? 'ink' : 'title' }) + 10, w, { size: 28, role: on ? 'ink' : 'text' }) : y;
      if (paper) { const B = ui.journal(P.x, P.y, P.w, P.h, (s.part + 1) / (PARTS.length + 1)); if (q) ui.story(B, (x, y, w) => tell(x, y, w, true), { bare: true, side: 56, top: 44 }); } else if (q) ui.story(P, (x, y, w) => tell(x, y, w, false)); else ui.panel(P.x, P.y, P.w, P.h);
      const off = s.looks.off.length, order = s.looks.order[s.part]; if (ui.run.is('page')) ui.prompts([...(g ? [['A', s.looks.folded.includes(g[0]) ? 'Unfold' : 'Fold']] : two || quests ? [['A', 'Read it large', { off: !e }]] : []), ...(quests ? [['X', off ? `Filter: ${GROUPS.length - off} of ${GROUPS.length}` : 'Filter']] : []), ...(order !== undefined ? [['Y', 'Sort: ' + ORDERS[order][0]]] : []), ['B', 'Back']]);
    });
    ui.layer('filter', () => {
      const F = T.filter, z = ui.size, n = GROUPS.length, gone = left(s), low = 44 * z, h = 100 + (n + 1) * F.row + 22 + low + 16, y = Math.round((1000 - h) / 2), x = F.x + 40, w = F.w - 80; ui.panel(F.x, y, F.w, h); ui.whole('Which quests are shown', F.x + F.w / 2, y + 54, w, { size: M.title, heavy: true, align: 'center', role: 'title' });
      const tick = (id, at, on, name, count) => ui.row(id, x, at, w, '', { list: 'filter', draw: b => { const m = ui.art[ui.theme + '.mark'], d = m ? m.width / 2 - 6 : 28; ui.part(on ? 'mark.on' : 'mark', b.x + 18, b.y + (b.h - d) / 2, d, d); ui.text(name, b.x + 62, b.y + b.h / 2, { role: b.role, heavy: b.heavy, w: b.w - 180 }); ui.text(count === undefined ? on ? 'on' : 'off' : on ? count : `${count}, left out`, b.x + b.w - 18, b.y + b.h / 2, { role: b.role === 'onFocus' ? b.role : 'quiet', align: 'right' }); } });
      GROUPS.forEach((g, i) => tick('tick ' + g[0], y + 100 + i * F.row, !s.looks.off.includes(g[0]), g[1], PARTS[QUESTS].entries.filter(e => groupOf(e) === i).length)); ui.rule(x, y + 100 + n * F.row + 2, w); tick('tick groups', y + 100 + n * F.row + 14, s.looks.groups, 'In groups');
      ui.text(gone ? `${gone} ${gone === 1 ? 'quest is' : 'quests are'} not shown` : 'All quests are shown', F.x + F.w / 2, y + h - 16 - low / 2, { align: 'center', role: 'quiet', w }); ui.prompts([['A', 'Change'], ['B', 'Close']]);
    });
    ui.layer('large', () => {
      const e = s.large, Z = T.large; if (!e) return; const paper = ui.style.entry === '4', size = 34, w = Z.w - 2 * Z.side, L = ui.wrap(e.text, w, size), text = L.length * ui.line(size), h = (paper ? 190 : 246) + text, y = Math.max(40, Math.round(((paper ? 900 : 1000) - h) / 2)), mid = Z.x + Z.w / 2; if (paper) ui.paper(Z.x, y, Z.w, h); else ui.panel(Z.x, y, Z.w, h);
      ui.whole([e.date, e.say].filter(Boolean).join(', ') || PARTS[s.part].name, mid, y + 64, w, { size: 28, heavy: true, align: 'center', role: paper ? 'ink' : e.role === 'text' ? 'title' : e.role }); const end = ui.lines(e.text, mid - w / 2, y + 120, w, { size, role: paper ? 'ink' : 'text' }), at = paper ? y + h + 14 : end + 30; if (paper) ui.plate(810, at, 300, 72); ui.row('ok', 810, at, 300, 'Close', { h: 72, center: true, size: 26 }); ui.prompts([['A', 'Close'], ['B', 'Back']]);
    });
  },
  press(run, b, s) {
    if (run.is('large')) { if (b === 'A') run.close(); return b !== 'B'; }
    if (run.is('filter')) { if (b !== 'A') return !/^(B|up|down)$/.test(b); const k = run.focused.split(' ')[1], F = s.looks; s.looks = k === 'groups' ? { ...F, groups: !F.groups } : { ...F, off: F.off.includes(k) ? F.off.filter(q => q !== k) : [...F.off, k] }; settle(run, s); return true; }
    const n = PARTS.length, by = b === 'RT' ? 1 : -1; if (b === 'LT' || b === 'RT') { PP.part(run, s, (s.part + by + n) % n, by); return true; }
    const O = s.looks, turn = (L, k) => L.includes(k) ? L.filter(q => q !== k) : [...L, k], set = more => { s.looks = { ...O, ...more }; settle(run, s); };
    if (b === 'Y') { const o = O.order[s.part]; if (o !== undefined) { const to = (o + 1) % ORDERS.length; set({ order: { ...O.order, [s.part]: to } }); run.tell(ORDERS[to][1]); } return true; } if (b === 'X') { if (s.part === QUESTS) run.open('filter', 'tick active'); return true; }
    if (b !== 'A') return false; const q = standing(s, run.focused); if (q && !q.e) set({ folded: turn(O.folded, GROUPS[q.g][0]) }); else if (q && (s.two || s.part === QUESTS)) { s.large = q.e; run.open('large', 'ok'); } return true;
  }
});
const ink = (b, e) => b.role === 'onFocus' ? b.role : e.role;
// The heading of a group: a triangle that points down when the group is open, its name and its number.
function heading(ui, b, q, s) { const g = GROUPS[q.g], role = b.role === 'onFocus' ? b.role : 'title', x = b.x + 26, y = b.y + b.h / 2; ui.paint(c => { c.fillStyle = ui.role(role); c.translate(x, y); if (s.looks.folded.includes(g[0])) c.rotate(-Math.PI / 2); c.beginPath(); c.moveTo(-9, -6); c.lineTo(9, -6); c.lineTo(0, 8); c.fill(); }); ui.text(g[1], b.x + 48, y, { role, heavy: true }); ui.text(q.n, b.x + b.w - 18, y, { role: b.role === 'onFocus' ? b.role : 'quiet', heavy: b.heavy, align: 'right' }); }
function one(ui, b, e) { const r = e.say ? Math.min(ui.wide(e.say, 24, b.heavy), b.w * .4) : 0; ui.text(e.text, b.x + 18, b.y + b.h / 2, { role: ink(b, e), heavy: b.heavy, strike: e.struck, w: b.w - r - (r ? 60 : 36) }); if (e.say) ui.whole(e.say, b.x + b.w - 18, b.y + b.h / 2, r + 2, { align: 'right', role: ink(b, e), heavy: b.heavy }); }
// As many lines of the text as fit, and under them the day and the word.
function pair(ui, b, e) { const low = e.date || e.say ? ui.line(22) : 0, p = ui.line(), n = Math.max(1, Math.floor((b.h - 10 - low) / (p * .86))), L = ui.wrap(e.text, b.w - 40, 24, b.heavy), out = L.slice(0, n); if (L.length > n) out[n - 1] = ui.short(out[n - 1] + ' \u2026', b.w - 40, 24, b.heavy); const k = out.length, top = b.y + (b.h - k * p * .86 - low) / 2; out.forEach((l, i) => ui.text(l, b.x + 20, top + p * .86 * (i + .5), { role: ink(b, e), heavy: b.heavy, strike: e.struck })); const y = top + k * p * .86 + low / 2, r = e.say ? ui.wide(e.say, 22, true) : 0; if (e.say) ui.text(e.say, b.x + b.w - 20, y, { size: 22, heavy: true, align: 'right', role: ink(b, e) }); ui.whole(e.date, b.x + 20, y, b.w - r - 64, { size: 22, role: b.role === 'onFocus' ? b.role : 'quiet' }); }
// A quest that is over is struck through in the list, not here, where it is read.
function entry(ui, e, x, y, w, paper, quest) { const role = paper ? 'ink' : e.role, r = e.say ? ui.wide(e.say, 28, true) : 0, side = ui.wide(e.date, 28, true) + r + 30 <= w; if (e.date) { const end = ui.lines(e.date, x, y, w, { size: 28, heavy: true, role }); if (e.say && side) ui.text(e.say, x + w, y + ui.line(28) / 2, { size: 28, heavy: true, align: 'right', role }); y = end; } if (e.say && !(e.date && side)) y = ui.lines(e.say, x, y, w, { size: 28, heavy: true, role }); if (e.date || e.say) y += 10; return ui.lines(e.text, x, y, w, { size: 28, role, strike: e.struck && !quest }); }
})();
