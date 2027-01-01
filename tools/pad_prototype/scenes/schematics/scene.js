/* The scene `schematics`: what can be built, from two parts. Places, buttons and words are the game's of today (PadSchematicsPage); new here: the sheet as a drawing with its two parts, and a list that says what is missing. The sheets are made up; the drawings and things are the game's, brought by the command. */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures, things = PP.things;
const T = {
  sets: {
    today: { name: 'As in the game', theme: 'wood', motion: 'full', list: '1', sheet: '3' },
    drawn: { name: 'With the drawing', theme: 'glass', motion: 'full', list: '2', sheet: '4' }
  },
  list: { 1: { name: 'Each with its state', motion: { accent: 'the frame slides the last steps to the next sheet' } }, 2: { name: 'What is missing', motion: { accent: 'the same' } } },
  sheet: { 3: { name: 'In words' }, 4: { name: 'As a drawing', motion: { accent: 'after building the two parts go into the thing in 260 ms' } } },
  w: 800, panel: { x: 936, y: M.top, w: 888, h: 738 },
  loop: { length: 13000, parts: [[0, 'What can be built'], [1800, 'Building one'], [4200, 'All of one craft'], [7600, 'Why not'], [10000, 'The way back']], focus: { list: [[4600, 7400]], sheet: [[0, 1800]] } }
};
const NAMES = ['Herbs', 'Chemistry', 'Electricity', 'Explosives', 'Guns', 'Machines', 'Smithing', 'Cures'], DEGREE = [1, 0, 2, 0, 3, 1, 0, 0];
// name, craft, degree it needs, the two parts, what comes out and how many, learned or found, the drawing, its text
const SHEETS = [['Carbon Lamp', 2, 2, 'charges', 'steel', 'lantern', 1, 'learned', 'lamp', 'A thread of carbon in a glass without air. It burns until the cell is empty, and it does not mind the wind.'], ['Soothing Paste', 0, 1, 'pouch', 'wine', 'salve', 2, 'learned', 'paste', 'Crush the leaves, warm the wine, and do not ask what the white ones are.'], ['Travel Pistol', 4, 1, 'pistol', 'steel', 'pistol', 1, 'learned', 'pistol', 'The same pistol with a better lock and a shorter temper.'],
  ['Spring Knife', 5, 1, 'dagger', 'spring', 'fine-dagger', 1, 'learned', 'knife', 'A spring throws the blade a little further than the arm can reach.'], ['Lamp Oil', 1, 1, 'wine', 'kerosene', 'kerosene', 4, 'found', 'oil', 'It is mostly patience. Keep it away from the lamp until it is done.'], ['Charged Cell', 2, 1, 'steel', 'wine', 'charges', 10, 'learned', 'cell', 'Two plates in a sour bath. Every engine in the land runs on something like it.'], ['Restorative Box', 0, 1, 'pouch', 'rope', 'blue-potion', 1, 'found', 'box', 'For a long night, or for the morning after one.'],
  ['Hushed Pistol', 4, 3, 'pistol', 'gears', 'pistol', 1, 'learned', 'hushed', 'A can over the barrel takes the voice of the shot and leaves the rest.'], ['Six-shot Revolver', 4, 4, 'steel', 'gears', 'pistol', 1, 'found', 'revolver', 'Six chambers turn behind one barrel. The sixth one is for the man who counted to five.'], ['Smoke Flask', 3, 1, 'kerosene', 'rope', 'grenade', 1, 'found', 'smoke', 'Light the rope, throw the flask, close your eyes. In this order.'], ['Vial of Bad Dreams', 1, 2, 'wine', 'pouch', 'red-potion', 1, 'found', 'vial', 'The label is part of the recipe.'], ['Double Axe of Light Steel', 6, 3, 'steel', 'hammer', 'sword', 1, 'found', 'axe', 'Two edges and half of the weight.']]
  .map(([name, craft, need, a, b, gives, n, from, drawing, text], id) => ({ id, name, craft, need, parts: [a, b], gives, n, from, drawing, text }));
const lacks = (s, q) => q.parts.filter((p, i) => (s.bag[p] || 0) < (q.parts.indexOf(p) < i ? 2 : 1)), low = q => DEGREE[q.craft] < q.need, state = (s, q) => low(q) ? 'skill too low' : lacks(s, q).length ? 'part missing' : 'can be built', can = (s, q) => state(s, q) === 'can be built';
const PARTS = ['Can be built', ...NAMES], rows = s => SHEETS.filter(q => s.part ? q.craft === s.part - 1 : can(s, q)), at = (s, id) => { const n = (id || '').split(' ')[1]; return n === 'nothing' || n === undefined ? null : SHEETS[+n]; }, few = (s, q) => lacks(s, q).map(p => things[p].name).join(' and ');
const turn = (run, s, to, by) => { s.part = to; s.by = by; run.changed('part'); };

PP.page({
  id: 'schematics', title: 'Schematics', tab: true, numbers: T, pictures: { shared: ['things', 'signs', 'drawings'] }, elements: [['list', 'The list'], ['sheet', 'The sheet']],
  note: 'New against the game: the missing part by its name in the list (2), and the sheet with its drawing and its two parts (4).',
  steps: [[600, 'down'], [1200, 'up'], [1900, 'A'], [3300, 'down'], [4200, 'RT'], [4700, 'RT'], [5200, 'RT'], [5700, 'RT'], [6200, 'RT'], [6600, 'down'], [7600, 'A'], [8600, 'down'], [9300, 'A'], [10200, 'LT'], [10700, 'LT'], [11900, 'B']],
  begin: () => ({ part: 0, by: 1, bag: { charges: 2, steel: 2, pouch: 1, wine: 2, pistol: 1, dagger: 1, rope: 1, lantern: 1, hammer: 1 }, built: null }),
  draw(ui, s) {
    ui.layer('page', () => {
      const run = ui.run, two = ui.style.list === '2'; ui.page(); ui.tabs('schematics'); ui.parts(PARTS, s.part, i => { if (i !== s.part) turn(run, s, i, i > s.part ? 1 : -1); }); let L = rows(s); if (two && s.part) L = [...L].sort((a, b) => low(a) - low(b) || lacks(s, a).length - lacks(s, b).length || a.id - b.id);
      let shown; ui.slide('part', s.by, () => { shown = ui.list('sheet' + s.part, 96, M.top, T.w, 738, L.map(q => { const ok = can(s, q), say = two ? low(q) ? `${NAMES[q.craft]} ${DEGREE[q.craft]}, needs ${q.need}` : ok ? q.n > 1 ? `gives ${q.n}` : 'ready' : `no ${few(s, q)}` : `${q.from}, ${state(s, q)}`;
        return { id: q.id, label: '', off: !ok, draw: b => { const m = b.y + b.h / 2; if (two && !s.part) ui.image('signs/' + PP.crafts[q.craft], b.x + 10, b.y + 8, 44, 44); else ui.picture(q.gives, b.x + 10, b.y + 6, 48, b.h - 12, ok ? 1 : .4); const r = Math.min(ui.wide(say), b.w * .47); ui.whole(q.name, b.x + 72, m, b.w - 72 - r - 36, { role: b.role, heavy: b.heavy }); ui.whole(say, b.x + b.w - 14, m, r + 2, { align: 'right', role: b.role === 'onFocus' ? b.role : two ? ok ? 'good' : 'danger' : ok ? 'text' : 'off' }); } }; }), { empty: s.part ? 'No schematic of this craft' : 'Nothing can be built now' }); });
      const q = at(s, ui.level.focus) || (L.length ? L[0] : null); if (q) ui.story(T.panel, (x, y, w, low) => (ui.style.sheet === '3' ? words : drawing)(ui, s, q, x, y, w, low)); else ui.panel(T.panel.x, T.panel.y, T.panel.w, T.panel.h);
      if (run.is('page')) ui.prompts([['A', q && !can(s, q) ? 'Why not' : 'Build it', { off: !q }], ['B', 'Back']]);
    });
  },
  press(run, b, s) {
    if (b === 'LT' || b === 'RT') { const n = PARTS.length, by = b === 'RT' ? 1 : -1; turn(run, s, (s.part + by + n) % n, by); return true; } if (b !== 'A') return false; const q = at(s, run.focused); if (!q) return true;
    if (low(q)) run.tell(`Your skill in ${NAMES[q.craft]} is too low`); else if (lacks(s, q).length) run.tell('You have no ' + few(s, q)); else { for (const p of q.parts) s.bag[p]--; s.bag[q.gives] = (s.bag[q.gives] || 0) + q.n; s.built = q.id; run.changed('built'); run.tell(`You built ${things[q.gives].name}${q.n > 1 ? ` (${q.n})` : ''}`); } return true;
  }
});

const held = (s, q, p) => lacks(s, q).includes(p) ? 'missing' : `in the bag: ${s.bag[p]}`, skill = q => [`Skill in ${NAMES[q.craft]}`, `${DEGREE[q.craft]}, needs ${q.need}`, low(q) ? 'danger' : 'text'];
const verdict = (ui, s, q, x, y, w) => ui.lines(can(s, q) ? 'Can be built' : low(q) ? 'Your skill is too low for it' : 'You have no ' + few(s, q), x, y, w, { heavy: true, role: can(s, q) ? 'good' : 'danger' });
function words(ui, s, q, x, y, w) {
  y = ui.heading(q.name, `${NAMES[q.craft]}, ${q.from}`, x, y, w); y = ui.lines(q.text, x, y, w) + 14; for (const [p, say, bad] of [...q.parts.map(p => [p, held(s, q, p), lacks(s, q).includes(p)]), [q.gives, q.n > 1 ? `comes out, ${q.n} of them` : 'comes out', false]]) { const h = Math.max(60, ui.line() + 12); ui.picture(p, x, y + 4, 52, h - 8, bad ? .45 : 1); ui.whole(things[p].name, x + 70, y + h / 2, w * .5, { heavy: true }); ui.whole(say, x + w, y + h / 2, w * .4, { align: 'right', role: bad ? 'danger' : 'quiet' }); ui.rule(x, y + h, w); y += h + 4; }
  y = ui.facts(x, y + 10, w, [skill(q), ['Who builds it', 'You']]) + 10; return verdict(ui, s, q, x, y, w);
}
// The drawing on its paper, under it the two parts and what comes out.
function drawing(ui, s, q, x, y, w, low0) {
  const z = ui.size, tile = 168 + 34 * z, foot = 2 * ui.line() + 30, top = y, h = Math.max(150, 752 - tile - foot - 2 * ui.line() - 40); ui.paper(x, y, w, h); ui.image('drawings/' + q.drawing, x + w - h * 1.3 - 20, y + 12, h * 1.3, h - 24, { mix: 'multiply' }); ui.image('signs/' + PP.crafts[q.craft], x + 20, y + 18, 56, 56);
  const end = ui.lines(q.name, x + 20, y + 84, w - h * 1.3 - 60, { size: M.title, heavy: true, role: 'ink' }); ui.lines(`${NAMES[q.craft]}, ${q.from}`, x + 20, end + 2, w - h * 1.3 - 60, { role: 'ink' }); y = ui.lines(q.text, x, y + h + 10, w, { role: 'quiet', most: 3 }) + 8;
  const one = (w - 2 * 52) / 3, k = s.built === q.id ? ui.since('built', 260) : 1, cell = (p, i, say, bad) => { const a = x + i * (one + 52), t = y; ui.dress(bad ? 'thing.grey' : 'thing', a, t, one, 104); ui.picture(p, a + 14, t + 10, one - 28, 84, bad ? .35 : 1); ui.whole(things[p].name, a + one / 2, t + 104 + ui.line() * .55, one + 30, { align: 'center', heavy: true }); ui.whole(say, a + one / 2, t + 104 + ui.line() * 1.45, one + 30, { align: 'center', role: bad ? 'danger' : 'quiet' }); };
  cell(q.parts[0], 0, held(s, q, q.parts[0]), lacks(s, q).includes(q.parts[0])); cell(q.parts[1], 1, held(s, q, q.parts[1]), lacks(s, q).includes(q.parts[1])); cell(q.gives, 2, q.n > 1 ? `gives ${q.n}` : 'comes out', false); if (k < 1) for (let i = 0; i < 2; i++) { const a = x + i * (one + 52), b = x + 2 * (one + 52); ui.picture(q.parts[i], a + (b - a) * k + 14, y + 10, one - 28, 84, 1 - k * .6); }
  for (const [i, t] of [[0, '+'], [1, '=']]) ui.text(t, x + (i + 1) * one + i * 52 + 26, y + 50, { size: 38, heavy: true, align: 'center', role: 'quiet' }); y += 104 + 2 * ui.line() + 10; y = ui.facts(x, y, w, [skill(q)], { rule: false }); return verdict(ui, s, q, x, y, w);
}
})();
