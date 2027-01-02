/* The scene `character`: the sheet of the hero and his points. Places, buttons, words and limits are the game's of today (PadCharacterPage, CharacterPointRules); new here: one subject at a time with the steps as bars, and what a point changes. The hero and his numbers are made up. */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures;
const T = {
  sets: {
    today: { name: 'As in the game', theme: 'wood', motion: 'full', view: '1', spend: '3' },
    steps: { name: 'One subject at a time', theme: 'glass', motion: 'full', view: '2', spend: '4' }
  },
  view: { 1: { name: 'All in columns', motion: { accent: 'the frame slides the last steps to the next line' } }, 2: { name: 'One subject, with steps', motion: { accent: 'the same; the subjects slide in from their side, a bought step fills in 160 ms' } } },
  spend: { 3: { name: 'In words' }, 4: { name: 'Before and after' } },
  columns: [[324, 276, 276, 324], [402, 403, 403]], gap: 8, row: 48, pitch: 50, heading: 36, panel: { x: 1344, y: M.top, w: 480, h: 738 },
  card: { x: 96, y: M.top, w: 384, h: 738 }, list: { x: 504, w: 700 }, open: { x: 1248, y: M.top, w: 576, h: 738 },
  loop: { length: 16000, parts: [[0, 'Down the lines'], [2200, 'Two points'], [4300, 'One comes back'], [5600, 'The other part'], [8600, 'A step there'], [10600, 'Leaving asks first'], [13700, 'Levelling by itself']], focus: { view: [[0, 2200]], spend: [[2600, 4200]] } }
};
const STATS = [['Strength', 'Damage of blows, what you can carry, and health.'], ['Constitution', 'Fatigue, healing and how fast poison leaves you.'], ['Dexterity', 'Speed in a fight, bows and blades, and nimble fingers.'], ['Beauty', 'The first impression you make.'], ['Intelligence', 'How many spells you keep up, and how far you get in the crafts.'], ['Willpower', 'The harder spells, and resistance to the spells of others.'], ['Perception', 'Firearms, and seeing traps.'], ['Charisma', 'How many follow you, and how well you persuade.']];
const GROUPS = ['Fighting', 'Thieving', 'Social', 'Technical'];
const SKILLS = [['Bow', 2, 'Hitting with bow and arrow.'], ['Dodge', 2, 'Stepping out of the way of a blow.'], ['Melee', 2, 'Hitting with blades, axes and clubs.'], ['Throwing', 2, 'Hitting with knives, flasks and stones.'], ['Backstab', 2, 'A blow from behind does more.'], ['Pick pocket', 2, 'Taking from people unseen, and planting on them.', 1], ['Prowling', 6, 'Walking unseen and unheard.', 1], ['Spot traps', 6, 'Seeing a trap before it sees you.'],
  ['Gambling', 4, 'Staking coins for the goods of a merchant.'], ['Haggling', 5, 'Better prices, and merchants buy more kinds of goods.'], ['Healing', 4, 'More health from bandages.', 1], ['Persuasion', 7, 'Opens more answers in talks and lets more companions follow you.'], ['Repair', 4, 'Mending things; less of them is lost each time.', 1], ['Firearms', 6, 'Hitting with rifles and pistols.'], ['Pick locks', 2, 'Opening what is locked, without the key.', 1], ['Disarm traps', 6, 'Making a trap harmless.', 1]];
const CRAFTS = [['Herbs', 'Salves and tonics from what grows at the roadside.', 'Soothing Paste|Restorative Box|Night Drops|Sleeping Draught|Strong Tonic|Clear Head|The Long Breath'], ['Chemistry', 'Oils, acids and smoke.', 'Lamp Oil|Vial of Bad Dreams|Acid|Fire Water|Gas|Stun Flask|Quiet Death'], ['Electricity', 'Cells, lamps and blows that crackle.', 'Charged Cell|Carbon Lamp|Ring of Sparks|Coil|Healing Coat|Staff of Shocks|Great Coil'], ['Explosives', 'Things that are thrown once.', 'Smoke Flask|Fire Flask|Grenade|Flash|Charge|Great Charge|Mine'],
  ['Guns', 'Pistols and rifles better than those one can buy.', 'Travel Pistol|Bullets|Hushed Pistol|Six-shot Revolver|Folding Rifle|Looking-glass Rifle|The Elephant Gun'], ['Machines', 'Springs, gears and things that walk.', 'Spring Knife|Trap|Eye Glass|Spider|Lock Opener|Clock Man|Iron Friend'], ['Smithing', 'Blades and plates of good steel.', 'Steel|Light Mail|Double Axe|Gauntlets|Fine Plate|Balanced Sword|The Great Plate'], ['Cures', 'Against poison, weakness and worse.', 'Clean Cloth|Antidote|Strong Arm|Sharp Eye|Quick Hand|Bright Mind|Everything at Once']];
const COLLEGES = PP.colleges;
const BEAUTY = [-65, -52, -42, -33, -25, -18, -12, -7, -3, 0, 3, 7, 12, 18, 25, 33, 42, 52, 65], signed = n => (n > 0 ? '+' : n < 0 ? '\u2212' : '') + Math.abs(n), blow = x => { const b = x < 10 ? Math.trunc((x - 10) / 2) : x - 10; return x >= 20 ? 2 * b : b; };
// What follows from the attributes, as the original reckons it (CharacterStatRules.DerivedBase): name, the attribute, the value of it, what it says
const DERIVED = [['Carry weight', 0, x => `${500 * x}`, 'What you can carry before it slows you down.'], ['Damage bonus', 0, x => signed(blow(x)), 'Added to the damage of your blows.'], ['Armour bonus', 2, x => signed(x - 10), 'What your dexterity adds to your armour.'], ['Speed', 2, x => `${x >= 20 ? x + 5 : x}`, 'The points you have in a turn.'], ['Healing', 1, x => `${Math.floor((x + 1) / 3)}`, 'How many wounds close in an hour of rest.'], ['Against poison', 1, x => `${x}`, 'How fast poison leaves you.'], ['Reaction', 3, x => signed(x >= 20 ? 10 * x - 100 : BEAUTY[x - 1]), 'What strangers think of you before you speak.'], ['Companions', 7, x => `${Math.floor(x / 4)}`, 'How many can follow you.']];
const RESIST = [['Damage', 12], ['Fire', 5], ['Electricity', 0], ['Poison', 25], ['Magick', 0]], ABOUT = [['Experience', '8 420', 'What you have learned on the way.'], ['To the next level', '1 580', 'So much more and you get a point.'], ['Alignment', '+14', 'What your deeds say about you.'], ['Aptitude', '12 magick', 'To which side you lean. Magick and machines do not like each other.']];
const SCHEMES = ['None, I choose myself', 'Fighter', 'Gunsmith', 'Healer', 'Thief', 'Mage of fire'];
const NEED = { skill: [0, 6, 9, 12, 15, 18], craft: [0, 5, 8, 11, 13, 15, 17, 19], will: [0, 6, 9, 12, 15, 18], level: [0, 1, 1, 5, 10, 15] }, CAPS = [0, 6, 9, 12, 15, 18], LEVEL = 6, MOD = { 0: 2, 3: -1 };      // what the original asks for a step; MOD: what things and blessings do to an attribute
const MOST = { stat: 20, pool: 99, skill: 5, craft: 7, college: 5 };
const now = (s, i, v = s.v) => v.stat[i] + (MOD[i] || 0), copy = v => JSON.parse(JSON.stringify(v)), spent = s => s.kept.points - s.v.points, parse = id => { const [kind, i] = (id || '').split(' ').slice(-2); return [kind, +i]; };

// Why a value cannot stand as it is: null when it can.
function wrong(s, v, kind, i) {
  const n = v[kind][i]; if (kind === 'skill') return now(s, SKILLS[i][1], v) < NEED.skill[n] ? `needs ${STATS[SKILLS[i][1]][0]} ${NEED.skill[n]}` : null; if (kind === 'craft') return now(s, 4, v) < NEED.craft[n] ? `needs Intelligence ${NEED.craft[n]}` : null;
  if (kind === 'college') return LEVEL < NEED.level[n] ? `needs level ${NEED.level[n]}` : now(s, 5, v) < NEED.will[n] ? `needs Willpower ${NEED.will[n]}` : null; return null;
}
const points = kind => kind in MOST;
function why(s, kind, i) { if (!points(kind)) return 'It follows from the others'; if (s.v[kind][i] >= MOST[kind]) return 'This is the most there is'; const v = copy(s.v); v[kind][i]++; const w = wrong(s, v, kind, i); return w ? 'The next step ' + w : s.v.points < 1 ? 'You have no points left' : null; }
// What holds a step that was bought now: something that was bought on top of it.
function holds(s, kind, i) { if (!points(kind) || s.v[kind][i] <= s.kept[kind][i]) return ''; const v = copy(s.v); v[kind][i]--; if (kind === 'stat') for (const [k, names] of [['skill', SKILLS], ['craft', CRAFTS], ['college', COLLEGES]]) for (let q = 0; q < names.length; q++) if (wrong(s, v, k, q)) return `${names[q][0] || names[q].name} ${wrong(s, v, k, q)}`; return null; }
const change = (run, s, kind, i, by) => { s.v[kind][i] += by; s.v.points -= by; s.last = kind + ' ' + i; run.changed('step'); };

// What the line says of itself: name, value, title, what it does, its steps.
function line(s, kind, i) {
  const n = points(kind) ? s.v[kind][i] : 0, b = points(kind) ? n - s.kept[kind][i] : 0;
  if (kind === 'pool') return { name: ['Health', 'Fatigue'][i], value: i ? `31/${30 + n}` : `22/${27 + n}`, under: `${n} bought`, text: ['What you can lose before you fall.', 'What blows and spells cost you before you faint.'][i], b };
  if (kind === 'stat') { const m = MOD[i] || 0; return { name: STATS[i][0], value: m ? `${n + m} (${n})` : `${n}`, under: m ? `${n + m} now; ${n} without effects` : 'Attribute', text: STATS[i][1], role: m > 0 ? 'good' : m < 0 ? 'danger' : null, b }; }
  if (kind === 'skill') return { name: SKILLS[i][0], value: `${4 * n}`, under: `${GROUPS[i >> 2]}, level ${4 * n} of 20${i === 2 ? ', apprentice' : ''}, by ${STATS[SKILLS[i][1]][0]}`, text: SKILLS[i][2], b, n, steps: 5 };
  if (kind === 'craft') return { name: CRAFTS[i][0], value: `${n} of 7`, under: `Craft, degree ${n} of 7`, text: CRAFTS[i][1], b, n, steps: 7, sign: 'signs/' + PP.crafts[i], list: CRAFTS[i][2].split('|'), ask: q => `Intelligence ${NEED.craft[q]}` };
  if (kind === 'college') { const C = COLLEGES[i]; return { name: C.name, value: `${n} of 5`, under: `College, ${n} of 5 spells`, text: C.text, b, n, steps: 5, sign: 'signs/' + C.id, list: C.spells, ask: q => `level ${NEED.level[q]}, Willpower ${NEED.will[q]}` }; }
  if (kind === 'about') return { name: ABOUT[i][0], value: ABOUT[i][1], text: ABOUT[i][2] }; if (kind === 'derived') return { name: DERIVED[i][0], value: DERIVED[i][2](now(s, DERIVED[i][1])), text: DERIVED[i][3] }; return { name: RESIST[i][0], value: RESIST[i][1] + ' %', text: `So much of this harm does not reach you. ${RESIST[i][0]} is one of five kinds.` };
}
// What one step more would change, in rows of now and then.
function after(s, kind, i) {
  const v = copy(s.v), n = v[kind][i]; v[kind][i]++; const a = kind === 'stat' ? now(s, i) : n, rows = []; if (kind === 'pool') return [[['Health', 'Fatigue'][i], `${(i ? 30 : 27) + n}`, `${(i ? 30 : 27) + n + 1}`]]; if (kind === 'skill') return [['Level', `${4 * n}`, `${4 * n + 4}`]]; if (kind !== 'stat') return [[kind === 'craft' ? 'Degree' : 'Spells', `${n}`, `${n + 1}`]];
  const most = (L, x) => L.filter(q => q <= x).length - 1, by = (word, f) => { if (f(a) !== f(a + 1)) rows.push([word, `${f(a)}`, `${f(a + 1)}`]); }; rows.push([STATS[i][0], `${a}`, `${a + 1}`]); for (const [name, stat, f] of DERIVED) if (stat === i) by(name, f); if (i === 4) { by('Spells kept up at most', x => Math.min(5, Math.floor(x / 4))); by('Degree of a craft at most', x => most(NEED.craft, x)); } if (i === 5) by('Spells of a college at most', x => Math.min(most(NEED.will, x), most(NEED.level, LEVEL))); if (SKILLS.some(k => k[1] === i)) by('Its skills up to level', x => 4 * most(CAPS, x)); return rows;
}
const PARTS = { 1: ['Attributes and skills', 'Crafts and colleges'], 2: ['Attributes', 'Skills', 'Crafts', 'Colleges', 'Numbers'] };
const at = (n, kind, from = 0) => Array.from({ length: n }, (_, i) => [kind, i + from]);
const COLUMNS = [[[0, 'Attributes', [...at(2, 'pool'), ...at(8, 'stat'), ...at(4, 'about')]], [1, GROUPS[0], at(4, 'skill')], [1, GROUPS[1], at(4, 'skill', 4)], [2, GROUPS[2], at(4, 'skill', 8)], [2, GROUPS[3], at(4, 'skill', 12)], [3, 'What follows', at(8, 'derived')], [3, 'Resistance', at(5, 'resist')]], [[0, 'Crafts', at(8, 'craft')], [1, 'Colleges of magick', at(8, 'college')], [2, 'Colleges of magick', at(8, 'college', 8)]]];
const SUBJECTS = [[...at(2, 'pool'), ...at(8, 'stat')], at(16, 'skill'), at(8, 'craft'), at(16, 'college'), [...at(4, 'about'), ...at(8, 'derived'), ...at(5, 'resist')]];
const named = (s, kind, i) => `${s.view === '2' ? 'subject ' : ''}${kind} ${i}`, first = (s, p = s.part) => s.view === '2' ? named(s, ...SUBJECTS[p][0]) : COLUMNS[p][0][2][0].join(' '), move = (run, s, to, by) => PP.part(run, s, to, by, first(s, to));

function keep(run, s, go) { if (spent(s) < 1) { go(); return; } s.go = go; run.open('keep', 'keep'); }
const word = n => `${n} point${n === 1 ? '' : 's'}`;

PP.page({
  id: 'character', title: 'Character', tab: true, numbers: T, pictures: { shared: ['things', 'signs', 'faces'] }, elements: [['view', 'The page'], ['spend', 'A point']], first: 'pool 0',
  note: 'New against the game: one subject at a time with the steps as bars (2), and what a point changes, before and after (4).',
  steps: [[400, 'down'], [800, 'down'], [1200, 'down'], [1600, 'down'], [2300, 'A'], [3300, 'A'], [4300, 'X'], [5600, 'RT'], [6600, 'down'], [7000, 'down'], [7400, 'down'], [8700, 'A'], [10600, 'B'], [11600, 'down'], [12200, 'B'], [12700, 'RT'], [13800, 'Y'], [14500, 'down'], [15400, 'B']],
  begin: () => { const v = { points: 3, pool: [3, 6], stat: [9, 9, 12, 8, 12, 12, 9, 10], skill: [0, 2, 3, 1, 0, 1, 2, 0, 0, 1, 1, 2, 1, 2, 2, 1], craft: [1, 0, 2, 0, 3, 1, 0, 0], college: COLLEGES.map(c => c.known) }; return { view: '1', part: 0, by: 1, v, kept: copy(v), scheme: 0, back: null }; },
  enter(run, w, s) { if (w && w.college !== undefined) s.want = 'college ' + w.college; },

  draw(ui, s) {
    const V = ui.style.view; if (s.view !== V || s.want) { const page = ui.run.layers[0], [kind, i] = parse(s.want || page.focus), L = V === '2' ? SUBJECTS : COLUMNS.map(p => p.flatMap(c => c[2])), to = L.findIndex(p => p.some(q => q[0] === kind && q[1] === i)); if (s.view !== V) s.foci = null; s.view = V; s.want = null; s.part = Math.max(0, to); page.focus = to < 0 ? first(s) : named(s, kind, i); }
    ui.layer('page', () => {
      const run = ui.run, turn = i => keep(run, s, () => run.turn(i)); ui.page(); ui.strip(PP.pages.map(p => p.title), 1, M.tabs.y, 'LB', 'RB', turn); ui.parts(PARTS[V], s.part, i => { if (i === s.part) return; move(run, s, i, i > s.part ? 1 : -1); });
      if (s.back && s.back !== ui.level.focus) s.back = null; const [kind, i] = parse(ui.level.focus && ui.level.focus.includes(' ') ? ui.level.focus : first(s)); (V === '2' ? subjects : columns)(ui, s); const q = line(s, kind, i), more = !why(s, kind, i), less = holds(s, kind, i) === null, use = !less && kind === 'skill' && SKILLS[i][3] && s.back !== ui.level.focus;
      if (run.is('page')) ui.prompts([['A', 'Add a point', { off: !more }], ['X', use ? 'To a button' : 'Take back', { off: !less && !use }], ['Y', 'Schemes'], ['B', 'Back']]);
      ui.story(V === '2' ? T.open : T.panel, (x, y, w) => { if (V === '1') { y = ui.heading('Silas Marrow', `Level ${LEVEL}, human, man, 31 years`, x, y, w); y = ui.lines(word(s.v.points) + ' to spend', x, y, w, { size: 28, heavy: true }) + 16; } return open(ui, s, kind, i, q, x, y, w); }, { foot: V === '1' ? (x, y, w) => ui.style.spend === '3' ? facts(ui, s, kind, i, q, x, y, w) : plan(ui, s, kind, i, x, y, w) : null });
    });
    ui.layer('keep', () => { const n = spent(s), x = 510, w = 900, say = 'After this page nothing can be taken back.', high = ui.wrap(say, w - 80).length * ui.line(), h = 96 + high + 20 + 3 * 68 + 24, y = Math.round((1080 - h) / 2); ui.panel(x, y, w, h); ui.whole(n === 1 ? 'Keep the point you spent?' : `Keep the ${n} points you spent?`, 960, y + 52, w - 80, { size: M.title, heavy: true, align: 'center', role: 'title' }); ui.lines(say, x + 40, y + 92, w - 80, { role: 'quiet' });
      [['keep', 'Keep'], ['stay', 'Stay here'], ['undo', 'Take back']].forEach(([id, t], k) => ui.row(id, x + 40, y + 112 + high + k * 68, w - 80, t, { list: 'keep' })); ui.prompts([['A', 'Choose'], ['B', 'Stay here']]); });
    ui.putBox(s); ui.boxes(s);
  },
  release: PP.putLeft,
  press(run, b, s) {
    if (PP.boxes(run, b, s) || PP.putting(run, b, s)) return true; if (run.is('keep')) { if (b !== 'A') return false; const to = run.focused; run.close(); if (to === 'stay') return true; if (to === 'undo') s.v = copy(s.kept); else s.kept = copy(s.v); s.go(); return true; } if (run.layers.length > 1) return false;
    const [kind, i] = parse(run.focused); if (b === 'LT' || b === 'RT') { const n = PARTS[s.view].length, by = b === 'RT' ? 1 : -1; move(run, s, (s.part + by + n) % n, by); return true; }
    if (b === 'A') { const w = why(s, kind, i); if (w) run.tell(w); else change(run, s, kind, i, 1); return true; }
    if (b === 'X') { const h = holds(s, kind, i); if (h === null) { change(run, s, kind, i, -1); s.back = run.focused; } else if (h) run.tell(`It cannot be taken back now: ${h}`); else if (kind === 'skill' && SKILLS[i][3] && s.back !== run.focused) PP.put(run, s, { key: 'skill ' + i, name: SKILLS[i][0], note: 'skill', thing: ['', '', '', '', '', 'pouch', 'boots', '', '', '', 'bandages', '', 'gears', '', 'lockpicks', 'spring'][i] }, b); return true; }
    if (b === 'Y') { PP.more(run, s, 'Levelling by itself', SCHEMES.map((n, k) => [n, k === s.scheme ? 'chosen' : '', () => { s.scheme = k; run.tell(k ? 'Points of later levels go by the scheme ' + n : 'You spend your points yourself'); }])); run.focus('more ' + s.scheme, true); return true; }
    const n = PP.pages.length; if (b === 'LB' || b === 'RB') { keep(run, s, () => run.turn((1 + (b === 'RB' ? 1 : n - 1)) % n)); return true; } if (b === 'B' || b === 'View') { keep(run, s, () => run.leave()); return true; } return false;
  }
});

// Everything in columns, as the game has it.
function columns(ui, s) {
  const W = T.columns[s.part], top = W.map(() => M.top), L = ui.level; for (const [c, heading, rows] of COLUMNS[s.part]) { const x = 96 + W.slice(0, c).reduce((a, w) => a + w + T.gap, 0), w = W[c]; ui.whole(heading, x + 4, top[c] + T.heading / 2, w - 8, { role: 'quiet' }); top[c] += T.heading;
    for (const [kind, i] of rows) { const q = line(s, kind, i), id = kind + ' ' + i, off = points(kind) && !!why(s, kind, i) && !q.b && s.v.points > 0; ui.row(id, x, top[c], w, '', { h: T.row, marked: q.b > 0, list: 'column ' + c, draw: b => { const r = ui.wide(q.value, 24, b.heavy); ui.whole(q.b > 0 ? `${q.name} +${q.b}` : q.name, x + 14, b.y + b.h / 2, w - r - 40, { role: b.role === 'onFocus' ? b.role : 'text', heavy: b.heavy }); ui.text(q.value, x + w - 14, b.y + b.h / 2, { role: b.role === 'onFocus' ? b.role : q.role || (off && kind !== 'pool' ? 'quiet' : 'text'), heavy: b.heavy, align: 'right' }); } }); top[c] += T.pitch; } }
  if (s.part === 1) { const [kind, i] = parse(L.focus), q = line(s, points(kind) && MOST[kind] < 9 && kind !== 'skill' ? kind : 'craft', i || 0), y = Math.max(...top) + 8; ui.story({ x: 96, y, w: 1224, h: M.bottom - y }, (x, t, w) => steps(ui, s, q, x, t, w), { top: 16 }); }
}
const steps = (ui, s, q, x, y, w) => { const p = ui.line(); q.list.forEach((name, k) => { const have = k < q.n, mine = have && k >= q.n - q.b, say = mine ? 'bought now' : have ? 'known' : q.ask(k + 1), r = ui.wide(say) + 20; ui.text(`${k + 1}. ${name}`, x, y + p * (k + .5), { heavy: mine, role: have ? 'text' : 'quiet', w: w - r }); ui.text(say, x + w, y + p * (k + .5), { align: 'right', heavy: mine, role: have ? 'text' : 'quiet' }); }); return y + p * q.list.length; };

// One subject: who he is at the left, its lines with their steps, and what is open at the right.
function subjects(ui, s) {
  const C = T.card, L = T.list; ui.story(C, (x, y, w) => { const a = 150; ui.dress('thing', x, y, a, a); ui.image('faces/face-hero', x + 5, y + 5, a - 10, a - 10); ui.whole(`Level ${LEVEL}`, x + a + 18, y + 26, w - a - 18, { size: 28, heavy: true }); ui.whole('Human, man', x + a + 18, y + 26 + 38 * Math.min(ui.size, 1.2), w - a - 18, { role: 'quiet' }); ui.whole('31 years', x + a + 18, y + 26 + 76 * Math.min(ui.size, 1.2), w - a - 18, { role: 'quiet' }); y = ui.lines('Silas Marrow', x, y + a + 10, w, { size: M.title, heavy: true, role: 'title' }) + 8;
    const all = s.v.points + spent(s); y = ui.lines(word(s.v.points) + ' to spend', x, y, w, { size: 28, heavy: true }) + 4; for (let k = 0; k < Math.min(10, all); k++) ui.bead(x + k * 32, y, k < s.v.points ? 'left' : 'plan', 26); y += 40; if (spent(s)) y = ui.lines(word(spent(s)) + ' spent, not kept yet', x, y, w, { role: 'quiet' }); y += 12;
    for (const [n, a1, b, role] of [['Health', 22, 27 + s.v.pool[0], 'health'], ['Fatigue', 31, 30 + s.v.pool[1], 'fatigue']]) { const p = ui.line(); ui.text(n, x, y + p / 2, { role: 'quiet' }); ui.text(`${a1}/${b}`, x + w, y + p / 2, { align: 'right', heavy: true }); ui.bar(x, y + p, w, a1 / b, role, 10); y += p + 20; }
    return ui.facts(x, y + 6, w, [['To level 7', '1 580']]); });
  ui.slide('part', s.by, () => ui.list('subject', L.x, M.top, L.w, 738, SUBJECTS[s.part].map(([kind, i]) => { const q = line(s, kind, i), focus = ui.level.focus === `subject ${kind} ${i}`; return { id: `${kind} ${i}`, label: '', marked: q.b > 0, draw: b => { const m = b.y + b.h / 2, c = b.role === 'onFocus' ? b.role : null, a = q.sign ? 54 : 0, g = q.steps ? (q.steps === 7 ? 236 : 200) : 0, z = q.steps ? 96 : 150; if (q.sign) ui.image(q.sign, b.x + 12, b.y + 8, 44, 44); ui.whole(q.name, b.x + 18 + a, m, b.w - a - g - z * Math.min(1.2, ui.size) - 50, { role: c || 'text', heavy: b.heavy });
    if (g) ui.steps(b.x + b.w - g - z * Math.min(1.2, ui.size) - 6, m, g, q.steps, q.n - q.b, q.b, { bed: focus, next: focus && ui.style.spend === '4' && !why(s, kind, i), fresh: s.last === `${kind} ${i}` ? ui.since('step', 160) : 1 }); ui.whole((q.b > 0 && !g ? `+${q.b}   ` : '') + q.value, b.x + b.w - 16, m, z * 1.2, { align: 'right', role: c || q.role || 'text', heavy: true }); } }; })));
}
// What is open: what it does, then what it has and costs, in words or as before and after.
function open(ui, s, kind, i, q, x, y, w) {
  y = ui.heading(q.name, q.under, x, y, w, { sign: q.sign }); y = ui.lines(q.text, x, y, w) + 12; if (s.view === '1') return y; if (q.list) y = steps(ui, s, q, x, y, w) + 12; return ui.style.spend === '3' ? facts(ui, s, kind, i, q, x, y, w) : plan(ui, s, kind, i, x, y, w);
}
function facts(ui, s, kind, i, q, x, y, w) { if (!points(kind)) return y; const no = why(s, kind, i), h = holds(s, kind, i), rest = [s.v[kind][i] < MOST[kind] && 'The next step costs 1 point', q.b > 0 && `+${q.b} now, can be taken back`].filter(Boolean); for (const r of rest) y = ui.lines(r, x, y, w); if (no) y = ui.lines(no, x, y, w, { role: 'danger' }); if (h) y = ui.lines('Held: ' + h, x, y, w, { role: 'danger' }); return y; }
function plan(ui, s, kind, i, x, y, w) { if (!points(kind)) return y; const no = why(s, kind, i), full = s.v[kind][i] >= MOST[kind]; if (!full) { y = ui.lines('With one point more', x, y, w, { heavy: true }) + 2; y = ui.becomes(x, y, w, after(s, kind, i)); } if (no) y = ui.lines(no, x, y + 6, w, { role: 'danger' }); const h = holds(s, kind, i); if (h) y = ui.lines('Held: ' + h, x, y, w, { role: 'danger' }); return y; }
})();
