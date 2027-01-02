/* The scene `spells`: the colleges, the spells and what is kept up. Places, buttons and words are the game's of today (PadSpellsPage); new here: all known spells in one list, and the places of the kept-up spells with their price. Names, numbers and texts are made up. */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures, C = PP.colleges;
const T = {
  sets: {
    today: { name: 'As in the game', theme: 'wood', motion: 'full', book: '1', kept: '3' },
    known: { name: 'What you can cast', theme: 'glass', motion: 'full', book: '2', kept: '4' }
  },
  book: { 1: { name: 'College by college', motion: { accent: 'the spells of the next college stand there at once' } }, 2: { name: 'All known spells', motion: { accent: 'the parts slide in from their side' } } },
  kept: { 3: { name: 'In a list' }, 4: { name: 'In their places', motion: { accent: 'a place that gets free fades in 120 ms' } } },
  today: { top: 134, college: { x: 96, w: 380 }, x: 512, w: 690, kept: 478, held: 692, panel: { x: 1244, y: 134, w: 580, h: 812 } },
  known: { x: 96, w: 800, list: 540, kept: 770, panel: { x: 936, y: M.top, w: 888, h: 738 } },
  places: 5, open: 3, points: 4, head: 44,
  loop: { length: 15000, parts: [[0, 'Through the spells'], [2600, 'Another college, the next part'], [5600, 'Keeping one no more'], [8600, 'On a button'], [12000, 'Casting']], focus: { book: [[0, 2600]], kept: [[0, 5000]] } }
};
// [cost, [cost of each time, seconds] or null, what it does, its text]; a spell without a row tells only its college
const SPELLS = {
  travel0: [5, null, [['Reach', '4 steps']], 'You are here, and then you are there. Nobody sees what lies between.'], earth0: [5, [1, 10], [['Speed', '\u22128']], 'The ground holds the feet of the target as wet clay does.'], earth1: [10, [2, 10], [['Armour', '+15']], 'Your skin becomes grey and hard. Blows slide off, and so does the rain.'],
  fire0: [2, [1, 20], [['Light around you', '6 steps']], 'A small flame walks beside you. It lights your way, and shows others where you are.'], fire1: [10, null, [['Fire damage', '6\u201318']], 'A tongue of flame goes from your hand to the one you point at. What he wears may burn with him, and a wooden door does not stand it long.'], fire2: [15, [3, 10], [['Fire damage, each 2 s', '4\u20139']], 'Flames rise from the ground in a line of five steps. They ask nobody on which side he is.'], fire3: [20, [4, 10], [['Fire damage, each 2 s', '6\u201314']], 'A ring of flames around the place you choose.'],
  force0: [5, null, [['Electrical damage', '3\u201310']], 'A short crack, and the smell of a storm.'], force1: [8, [1, 10], [['Harm taken from you', '10 of each']], 'Something stands between you and the blow. It gets thinner with each one.'], force2: [15, [3, 10], [['Armour', '+30']], 'A wall one cannot see, as long as you hold it.'], force3: [20, null, [['Electrical damage', '8\u201324'], ['Targets', '3']], 'Three bolts from one hand.'], shape0: [6, [1, 10], [['Strength', '+2']], 'The target grows, with all that it wears.'], healing0: [5, null, [['Healing', '5\u201315']], 'Wounds close, and the pain goes a little later.'], healing1: [8, null, [['Poison', '\u221240']], 'The poison leaves the one you touch.'],
  healing2: [15, null, [['Healing', '20\u201340']], 'Deep wounds close, and a broken limb holds again.'], calling0: [10, [2, 10], [['Brings', 'a large rat']], 'It comes out of a crack that was not there. It does what you say and eats what it finds.']
};
const ID = (c, r) => 5 * c + r, spell = n => { const c = Math.floor(n / 5), r = n % 5, [cost = [5, 10, 15, 20, 25][r], keep = null, does = [], text = `${C[c].text} What this spell does is told once you know the college better.`] = SPELLS[C[c].id + r] || []; return { n, c, r, name: C[c].spells[r], cost, keep, does, text, known: r < C[c].known, sign: 'signs/' + C[c].id }; };
const KNOWN = C.flatMap((col, c) => Array.from({ length: col.known }, (_, r) => ID(c, r))), HELD = { name: 'Ember Staff', charges: 12, most: 20, spells: [[ID(4, 1), true], [ID(4, 0), false]] };
const PARTS = s => [`Known ${KNOWN.length}`, `${HELD.name} ${HELD.spells.length}`, 'Colleges'], price = k => k.keep ? `${k.keep[0]} fatigue in ${k.keep[1]} seconds` : '';
// What the focus stands on: { kind: spell, kept, held or college, n }
const what = id => { const [kind, n] = (id || '').split(' '); return /^(spell|kept|held|college)$/.test(kind) && n !== 'nothing' ? { kind, n: +n } : null; };

PP.page({
  id: 'spells', title: 'Spells', tab: true, numbers: T, pictures: { shared: ['things', 'signs'] }, elements: [['book', 'The spells'], ['kept', 'Kept up']], first: 'spell 20',
  note: 'New against the game: all known spells in one list, in three parts (2), and the places of what is kept up with the fatigue of a minute (4).',
  steps: [[500, 'down'], [1000, 'down'], [1700, 'up'], [2600, 'left'], [3000, 'down'], [3300, 'down'], [3700, 'RT'], [4300, 'LT'], [4800, 'right'], [5200, 'down'], [5600, 'down'], [5900, 'down'], [6200, 'down'], [6500, 'down'], [6800, 'down'], [7100, 'down'], [7600, 'A'], [8300, 'up'], [8600, 'up'], [8900, 'Y'], [9700, 'right'], [10500, 'A'], [12200, 'A']],
  begin: () => ({ book: '1', part: 0, by: 1, college: 4, kept: [{ run: 1, n: ID(4, 0) }, { run: 2, n: ID(3, 1) }] }),
  draw(ui, s) {
    const V = ui.style.book; if (s.book !== V) { s.book = V; s.part = 0; s.foci = null; } const L = ui.run.layers[0], q0 = what(L.focus); if (V === '1' && q0 && q0.kind === 'college') s.college = q0.n; if (V === '1' && q0 && q0.kind === 'spell') s.college = Math.floor(q0.n / 5);
    ui.layer('page', () => {
      const run = ui.run, q = what(ui.level.focus), G = V === '1' ? T.today : T.known; ui.page(); ui.tabs('spells');
      const row = (n, more = {}) => { const k = spell(n), up = s.kept.some(r => r.n === n); return spellRow(ui, n, k.name, k.known ? [up && 'kept up', `${k.cost} fatigue`].filter(Boolean).join(' \u00b7 ') : 'not learned', { off: !k.known, sign: k.sign, rank: k.r, ...more }); };
      if (V === '1') {
        ui.list('college', G.college.x, G.top, G.college.w - 20, M.bottom - G.top, C.map((c, i) => ({ id: i, label: '', marked: i === s.college, draw: b => { ui.image('signs/' + c.id, b.x + 10, b.y + 8, 44, 44, { alpha: c.known ? 1 : .45 }); const r = c.known ? `${c.known} of 5` : ''; ui.whole(c.name, b.x + 64, b.y + b.h / 2, b.w - 90 - ui.wide(r, 24, b.heavy), { role: b.role === 'onFocus' ? b.role : c.known ? 'text' : 'off', heavy: b.heavy }); ui.text(r, b.x + b.w - 14, b.y + b.h / 2, { role: b.role === 'onFocus' ? b.role : 'quiet', align: 'right' }); } })));
        ui.list('spell', G.x, G.top, G.w, 332, Array.from({ length: 5 }, (_, r) => row(ID(s.college, r), { marked: false }))); held(ui, s, G.x, G.held, G.w);
      } else {
        ui.parts(PARTS(s), s.part, i => { if (i !== s.part) PP.part(run, s, i, i > s.part ? 1 : -1); });
        ui.slide('part', s.by, () => { if (s.part === 0) ui.list('spell', G.x, M.top, G.w, G.list, KNOWN.map(n => row(n))); else if (s.part === 1) held(ui, s, G.x, M.top, G.w, G.list);
          else ui.list('college', G.x, M.top, G.w, G.list, C.map((c, i) => ({ id: i, label: '', draw: b => { const m = b.y + b.h / 2; ui.image('signs/' + c.id, b.x + 12, b.y + 8, 44, 44, { alpha: c.known ? 1 : .45 }); ui.whole(c.name, b.x + 72, m, 300, { role: b.role === 'onFocus' ? b.role : c.known ? 'text' : 'off', heavy: b.heavy }); ui.steps(b.x + 390, m, 250, 5, c.known, 0, { bed: b.role === 'onFocus' }); ui.whole(`${c.known} of 5`, b.x + b.w - 16, m, 120, { align: 'right', role: b.role === 'onFocus' ? b.role : 'quiet', heavy: b.heavy }); } }))); });
      }
      kept(ui, s, V === '1' ? G.x : G.x, G.kept, G.w); ui.story(G.panel, (x, y, w) => open(ui, s, q, x, y, w));
      const k = q && q.kind === 'spell' && spell(q.n), h = q && q.kind === 'held' && HELD.spells[q.n], act = !q ? ['Cast', true] : q.kind === 'kept' ? ['End it'] : q.kind === 'college' ? [V === '1' ? 'To its spells' : 'Learn on the page Character'] : ['Cast', !(k && k.known || h && h[1])];
      if (run.is('page')) ui.prompts([['A', act[0], { off: act[1] }], ['Y', 'To a button', { off: !(k && k.known || h) }], ['B', 'Back']]);
    });
    ui.putBox(s);
  },
  // Left leads to the college, right back to its spells; up and down stay on their side (the focus on a college would choose it).
  next(places, from, dir, again, run) {
    if (run.layers.length > 1) return PP.next(places, from, dir, again);
    // The last row of the long list leads down to what is kept up, also when it was scrolled there.
    if (run.state.book === '2') { const own = places.filter(p => p.list && p.list === from.list && p.list !== 'kept'), low = places.filter(p => p.id.startsWith('kept ')); return dir === 'down' && from === own[own.length - 1] && low.length ? again ? null : low[0] : PP.next(places, from, dir, again); }
    // Above the first spell and under the last one of the staff there is nothing more; the lists do not go round.
    const college = p => p.id.startsWith('college '), find = id => places.find(p => p.id === id) || null;
    if (college(from)) return dir === 'right' ? find('spell ' + ID(run.state.college, 0)) : dir === 'left' ? null : PP.next(places.filter(college), from, dir, again); if (dir === 'up' && from.id === 'spell ' + ID(run.state.college, 0) || dir === 'down' && from.id === 'held ' + (HELD.spells.length - 1)) return null; return dir === 'left' ? find('college ' + run.state.college) || PP.next(places.filter(p => !college(p)), from, dir, again) : PP.next(places.filter(p => !college(p) || dir === 'right'), from, dir, again);
  },
  release: PP.putLeft,
  press(run, b, s) {
    if (PP.putting(run, b, s)) return true; if (run.layers.length > 1) return false; const q = what(run.focused), k = q && (q.kind === 'spell' ? spell(q.n) : q.kind === 'held' ? spell(HELD.spells[q.n][0]) : null);
    if (s.book === '2' && (b === 'LT' || b === 'RT')) { const n = 3, by = b === 'RT' ? 1 : -1; PP.part(run, s, (s.part + by + n) % n, by); return true; }
    if (b === 'Y') { if (k && (q.kind === 'held' || k.known)) PP.put(run, s, { key: `${q.kind} ${k.n}`, name: k.name, note: q.kind === 'held' ? HELD.name : `${k.cost} fatigue`, sign: k.sign }, b); return true; } if (b !== 'A') return false; if (!q) return true;
    if (q.kind === 'college') { if (s.book === '1') run.focus('spell ' + ID(q.n, 0)); else if (!run.go('character', { college: q.n })) run.tell('To the page Character, ' + C[q.n].name); }
    else if (q.kind === 'kept') { const r = s.kept.find(r => r.run === q.n); s.kept = s.kept.filter(o => o !== r); run.changed('kept'); run.tell(`${spell(r.n).name} ends`); }
    else if (q.kind === 'held' && !HELD.spells[q.n][1]) run.tell(`${k.name} acts by itself as long as you hold the staff`); else if (q.kind === 'spell' && !k.known) run.tell('You have not learned it');
    else if (k.keep && s.kept.length >= T.open) run.tell('You can keep up no more spells'); else run.leave({ say: `${k.name}: whom do you point at?` }); return true;
  }
});
const spellRow = (ui, id, name, right, { off = false, sign, rank, ...more } = {}) => ({ id, label: '', off, ...more, draw: b => { const m = b.y + b.h / 2; icon(ui, sign, rank, b.x + 10, b.y + 8, 44, off); const r = Math.min(ui.wide(right), b.w * .48); ui.whole(name, b.x + 66, m, b.w - 66 - r - 34, { role: b.role, heavy: b.heavy }); ui.whole(right, b.x + b.w - 14, m, r + 2, { role: b.role === 'onFocus' ? b.role : off ? 'off' : 'quiet', align: 'right' }); } });
// The sign of the college with one to five strokes for the rank, as the pictures of the original have them.
const icon = (ui, sign, rank, x, y, d, off) => { ui.image(sign, x, y, d, d, { alpha: off ? .4 : 1 }); ui.paint(c => { const g = d / 44; c.globalAlpha *= off ? .5 : 1; for (let i = 0; i <= rank; i++) { c.fillStyle = ui.role('ground'); c.fillRect(x + d - 4 * g, y + d - (7 + i * 8) * g, 12 * g, 6 * g); c.fillStyle = ui.role('text'); c.fillRect(x + d - 3 * g, y + d - (6 + i * 8) * g, 10 * g, 3.5 * g); } }); };

function kept(ui, s, x, y, w) {
  const all = s.kept.reduce((a, r) => { const k = spell(r.n).keep; return a + k[0] * 60 / k[1]; }, 0); ui.whole(`Kept up now: ${s.kept.length} of ${T.open}`, x + 4, y + T.head / 2, w * .5, { role: 'quiet' }); if (ui.style.kept === '4' && all) ui.whole(`${all} fatigue a minute`, x + w - 4, y + T.head / 2, w * .45, { align: 'right' });
  if (ui.style.kept === '3') { ui.list('kept', x, y + T.head, w, 128, s.kept.map(r => { const k = spell(r.n); return spellRow(ui, r.run, k.name, '', { sign: k.sign, rank: k.r, marked: false }); }), { empty: 'None' }); return; }
  const one = (w - 8 * (T.places - 1)) / T.places, h = 132, fresh = ui.since('kept');
  for (let i = 0; i < T.places; i++) { const a = x + i * (one + 8), t = y + T.head, r = s.kept[i], k = r && spell(r.n); if (k) ui.row('kept ' + r.run, a, t, one, '', { h, draw: b => { icon(ui, k.sign, k.r, a + one / 2 - 24, t + 10, 48); const z = ui.size, L = () => ui.wrap(k.name, one - 10, 22, b.heavy); while (ui.size > 1 && (L().length > 2 || L().some(l => ui.wide(l, 22, b.heavy) > one - 10))) ui.size = Math.max(1, ui.size - .05); const P = 22 * ui.size * 1.15, N = L().slice(0, 2); N.forEach((l, n) => ui.text(l, a + one / 2, t + 95 + (n - (N.length - 1) / 2) * P, { size: 22, align: 'center', role: b.role, heavy: b.heavy, w: one - 8 })); ui.size = z; } });
    else { ui.paint(c => { c.globalAlpha *= i === s.kept.length ? .4 + .6 * fresh : 1; ui.plate(a, t, one, h, { off: i >= T.open }); }); ui.whole(i < T.open ? 'free' : 'closed', a + one / 2, t + h / 2, one - 12, { align: 'center', role: i < T.open ? 'quiet' : 'off', size: 22 }); } }
}
function held(ui, s, x, y, w, h = 128) { ui.whole(HELD.name, x + 4, y + T.head / 2, w * .5, { role: 'quiet' }); ui.whole(`${HELD.charges} of ${HELD.most} charges`, x + w - 4, y + T.head / 2, w * .45, { align: 'right', role: 'quiet' }); ui.list('held', x, y + T.head, w, h, HELD.spells.map(([n, acts], i) => { const k = spell(n); return spellRow(ui, i, k.name, acts ? '1 charge' : 'acts by itself', { sign: k.sign, rank: k.r, off: !acts, marked: false }); })); }
function open(ui, s, q, x, y, w) {
  if (!q) return y; if (q.kind === 'college') { const c = C[q.n]; y = ui.heading(c.name, c.known ? `${c.known} of 5 spells learned` : 'No spell of it is learned', x, y, w, { sign: 'signs/' + c.id }); y = ui.lines(c.text, x, y, w) + 12; if (s.book === '1') return y; return ui.facts(x, y, w, c.spells.map((n, r) => [`${r + 1}. ${n}`, r < c.known ? 'known' : `level ${[1, 1, 5, 10, 15][r]}, Willpower ${[6, 9, 12, 15, 18][r]}`])); }
  const own = q.kind === 'held' && HELD.spells[q.n], run = q.kind === 'kept' && s.kept.find(r => r.run === q.n); if (q.kind === 'kept' && !run) return y; const k = spell(own ? own[0] : run ? run.n : q.n);
  y = ui.heading(k.name, own ? HELD.name : run ? 'You keep it up now' : `${C[k.c].name}, spell ${k.r + 1} of 5`, x, y, w, { sign: k.sign });
  const rows = []; if (!own && !run && !k.known) rows.push(['Not learned', 'learn it on the page Character', 'danger'], ['Level', `${[1, 1, 5, 10, 15][k.r]}`], ['Willpower', `${[6, 9, 12, 15, 18][k.r]}`]); rows.push(...k.does); if (own) rows.push(['Left', `${HELD.charges} of ${HELD.most} charges`]); else if (!run) rows.push(['Cost', `${k.cost} fatigue`]); if (k.keep && !own) rows.push(['While kept up', price(k)]); if (!run && (own ? own[1] : k.known)) rows.push(['In a turn', `${T.points} points`]);
  y = ui.facts(x, y, w, rows) + 14; return ui.lines(k.text, x, y, w);
}
})();
