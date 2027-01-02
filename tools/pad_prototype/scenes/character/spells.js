/* The character, part 2: the tab Spells. The colleges at the left, their spells with those not learned yet, what a spell does at the right, and the active ones below. Numbers and texts are made up. */
(() => {
'use strict';
const PP = window.PadPrototype, H = window.HeroSheet, M = PP.measures, C = PP.colleges, P = H.place;
const A = { h: 120, head: 40, tile: 80, gap: 8, places: 5 }, LOW = M.bottom - A.h, TURN = 4;      // the active spells at the foot; TURN: the points a spell takes in a turn
const spell = PP.spell;
const HELD = { thing: 'fine-dagger', name: 'Ember Dagger', charges: 12, most: 20, spells: [[21, true], [20, false]] };      // [the spell, whether it is cast from the dagger or acts by itself]
const has = (s, k) => k.r < s.v.college[k.c], fresh = (s, k) => has(s, k) && k.r >= s.kept.college[k.c], known = s => C.flatMap((_, c) => Array.from({ length: s.v.college[c] }, (_, r) => 5 * c + r)), needs = r => `level ${H.need.level[r + 1]}, Willpower ${H.need.will[r + 1]}`;
// What the focus stands on: a row at the left, a spell, one of the dagger, or an active one
const what = (s, id) => { const [kind, n] = (id || '').split(' '); if (kind === 'college') return { kind, at: /\d/.test(n) ? +n : n }; if (kind === 'spell') return { kind, k: spell(+n) }; if (kind === 'held' && HELD.spells[+n]) return { kind, k: spell(HELD.spells[+n][0]), acts: !HELD.spells[+n][1] }; const run = kind === 'active' && s.active.find(r => r.run === +n); return run ? { kind, k: spell(run.n), run } : { kind: 'none' }; };
const going = (s, q) => q.run || q.kind === 'spell' && s.active.find(r => r.n === q.k.n) || null;      // the active one that the focus means, here or in the list
const keyOf = q => q.kind === 'held' ? 'held ' + q.k.n : q.kind === 'spell' ? 'spell ' + q.k.n : null, lies = (s, key) => s.slots.findIndex(b => b && b.key === key);
// A spell in a row: as high as the line lets it be.
const icon = (ui, k, x, y, d, off, id) => ui.spell(k.n, x, y, d, { off, edge: H.edge(ui), lit: ui.level.focus === id });
// What a row says at its end.
const state = (s, k) => fresh(s, k) ? ['learned, not kept', 'taken'] : has(s, k) ? [[s.active.some(r => r.n === k.n) && 'active', `${k.cost} fatigue`].filter(Boolean).join(' \u00b7 '), 'quiet'] : k.r > s.v.college[k.c] ? [needs(k.r), 'off'] : (w => w ? [w, 'danger'] : ['Learn \u00b7 1 point', 'good'])(H.lacks(s, 'college', k.c));

function draw(ui, s) {
  const run = ui.run, q0 = what(s, run.layers[0].focus); if (q0.kind === 'college') s.college = q0.at; const at = s.college, q = what(s, ui.level.focus), L = P.left;
  H.head(ui, s); const top = M.top + P.head + 8, high = LOW - 12 - top;
  ui.list('college', L.x, top, L.w - 20, high, [H.choice(ui, 'all', 'All known', `${known(s).length}`, { here: at === 'all' }), H.choice(ui, 'held', HELD.name, `${HELD.spells.length}`, { picture: 'things/' + HELD.thing, here: at === 'held' }), ...C.map((c, i) => H.choice(ui, i, c.name, `${s.v.college[i]} of 5`, { picture: 'signs/' + c.id, here: at === i, dim: !s.v.college[i], bought: s.v.college[i] - s.kept.college[i] }))], { pitch: 59 });
  const box = [P.x, M.top, P.w, LOW - 12 - M.top]; if (at === 'held') ui.list('held', ...box, HELD.spells.map(([n, acts], i) => { const k = spell(n); return H.entry(ui, i, k.name, [acts ? '1 charge' : 'acts by itself', 'quiet'], { key: lies(s, 'held ' + n), picture: (x, y, d) => icon(ui, k, x, y, d, false, 'held ' + n), marked: false }); }));
  else ui.list('spell', ...box, (at === 'all' ? known(s) : Array.from({ length: 5 }, (_, r) => 5 * at + r)).map(n => { const k = spell(n), mine = has(s, k); return { ...H.entry(ui, n, k.name, state(s, k), { off: !mine, key: lies(s, 'spell ' + n), bought: fresh(s, k), picture: (x, y, d) => icon(ui, k, x, y, d, !mine, 'spell ' + n) }), marked: fresh(s, k) }; }), { empty: 'You know no spell yet' });
  active(ui, s, P.left.x, LOW, P.x + P.w - P.left.x); ui.story(P.panel, (x, y, w) => open(ui, s, q.kind === 'none' ? { kind: 'college', at } : q, x, y, w));
  if (!run.is('page')) return; const key = keyOf(q), on = key ? lies(s, key) : -1, mine = q.k && (q.kind === 'held' || has(s, q.k)), c = q.kind === 'spell' ? q.k.c : q.kind === 'college' && typeof at === 'number' ? at : -1, back = c >= 0 && H.holds(s, 'college', c) === null && (q.kind === 'college' || q.k.r === s.v.college[c] - 1);
  ui.prompts([q.kind === 'active' ? ['A', 'Hold: end the spell', { hold: true, held: ui.held('A'), lit: ui.nudged() }] : q.kind === 'college' ? ['A', 'To its spells'] : q.kind === 'spell' && !mine ? ['A', 'Learn \u00b7 1 point', { off: q.k.r > s.v.college[q.k.c] || !!H.lacks(s, 'college', q.k.c) }] : ['A', 'Cast', { off: !mine || q.acts }], ...(q.kind === 'spell' && going(s, q) ? [['A', 'Hold: end the spell', { hold: true, held: ui.held('A') }]] : []),
    ...(q.kind === 'active' ? [] : [['X', 'Take back', { off: !back }], ['Y', 'To a button', { off: !key || !mine }], ...(on >= 0 ? [['Y', 'Hold: free the button', { hold: true, held: ui.held('Y') }]] : [])]), ['B', 'Back']]);
}
// The active spells in their five places, each with what it costs to go on; their sum is what you lose in a minute.
function active(ui, s, x, y, w) {
  const open = H.room(H.now(s, 4)), sum = s.active.reduce((a, r) => { const k = spell(r.n).keep; return a + k[0] * 60 / k[1]; }, 0), one = (w - A.gap * (A.places - 1)) / A.places, seen = ui.since('active'); const z0 = ui.size; ui.size = Math.min(z0, 1.25); ui.whole(`Active spells: ${s.active.length} of ${open}`, x + 4, y + A.head / 2 - 5, w * .5, { heavy: true }); if (sum) ui.whole(`${sum} fatigue a minute`, x + w - 4, y + A.head / 2 - 5, w * .45, { align: 'right' }); ui.size = z0;
  for (let i = 0; i < A.places; i++) { const a = x + i * (one + A.gap), t = y + A.head, r = s.active[i], k = r && spell(r.n); if (!k) { ui.paint(c => { c.globalAlpha *= i === s.active.length ? .4 + .6 * seen : 1; ui.plate(a, t, one, A.tile, { off: true }); }); if (i < open) ui.whole('free', a + one / 2, t + A.tile / 2, one - 12, { align: 'center', role: 'quiet' }); else ui.lock(a + one / 2, t + A.tile / 2); continue; }
    ui.row('active ' + r.run, a, t, one, '', { h: A.tile, held: ui.level.focus === 'active ' + r.run ? ui.held('A') : 0, draw: b => { const z = ui.size, m = t + A.tile / 2, S = ui.seat(b, { most: 52 }), v = S.name - 2, room = a + one - v - 10, c = b.role === 'onFocus' ? b.role : null; icon(ui, k, S.x, S.y, S.d, false, 'active ' + r.run); ui.size = Math.min(z, 1.25); ui.whole(k.name, v, m - 18 * ui.size, room, { role: b.role, heavy: true }); ui.whole(`${k.keep[0]} each ${k.keep[1]} s`, v, m + 18 * ui.size, room, { size: 22, role: c || 'quiet' }); ui.size = z; } }); }
}
const list = (ui, s, i, x, y, w) => { for (let r = 0; r < 5; r++) { const k = spell(5 * i + r), [say, role] = fresh(s, k) ? ['not kept', 'taken'] : has(s, k) ? ['known', 'text'] : [needs(r), 'quiet'], p = ui.line(), z = ui.size, name = `${r + 1}. ${k.name}`; while (ui.size > 1 && ui.wide(name) + 16 + ui.wide(say) > w) ui.size = Math.max(1, ui.size - .05); const a = ui.wide(say) + 16; ui.whole(name, x, y + p / 2, w - a, { role: has(s, k) ? 'text' : 'quiet' }); ui.whole(say, x + w, y + p / 2, w, { align: 'right', role }); ui.size = z; y += p; } return y; };
function open(ui, s, q, x, y, w) {
  if (q.kind === 'college') {
    if (q.at === 'all') { const n = known(s).length; y = ui.heading('All known', `${n} spell${n === 1 ? '' : 's'} of ${s.v.college.filter(Boolean).length} colleges`, x, y, w); return ui.lines('Every spell you have learned, to cast it or to put it on a button. What you can still learn stands in its college.', x, y, w); }
    if (q.at === 'held') { y = ui.heading(HELD.name, 'You hold it', x, y, w, { sign: 'things/' + HELD.thing }); y = ui.facts(x, y, w, [['Left', `${HELD.charges} of ${HELD.most} charges`]]) + 12; return ui.lines('What the thing in your hand can do. It costs its charges and not your fatigue.', x, y, w); }
    const c = C[q.at], n = s.v.college[q.at], b = n - s.kept.college[q.at]; y = ui.heading(c.name, `College of magick, ${n} of 5 spells`, x, y, w, { sign: 'signs/' + c.id }); ui.steps(x + 4, y + 10, w - 8, 5, n - b, b); y = ui.lines(c.text, x, y + 32, w) + 12; y = list(ui, s, q.at, x, y, w) + 12; return price(ui, s, q.at, x, y, w);
  }
  const k = q.k, mine = q.kind !== 'spell' || has(s, k), next = !mine && k.r === s.v.college[k.c]; y = ui.heading(k.name, q.kind === 'held' ? HELD.name : q.run ? 'It is active now' : `${C[k.c].name}, spell ${k.r + 1} of 5`, x, y, w, { sign: (a, b) => ui.spell(k.n, a, b, 62, { edge: H.edge(ui) }) }); const on = lies(s, keyOf(q));
  const rows = [...k.does]; if (q.kind === 'held') rows.push(['Left', `${HELD.charges} of ${HELD.most} charges`]); else if (!q.run) rows.push(['Cost', `${k.cost} fatigue`]); if (k.keep && q.kind !== 'held') rows.push(['While it is active', `${k.keep[0]} fatigue each ${k.keep[1]} s`]); if (!q.run && !q.acts) rows.push(['In a turn', `${TURN} points`]);
  if (!mine) { const r = k.r + 1, will = H.now(s, 5); rows.push(['Level', `${H.need.level[r]}, you have ${H.level}`, H.level < H.need.level[r] ? 'danger' : 'text'], ['Willpower', `${H.need.will[r]}, you have ${will}`, will < H.need.will[r] ? 'danger' : 'text']); }
  y = ui.facts(x, y, w, rows); if (on >= 0) { const p = Math.max(ui.line(), 48); ui.text('On the button', x, y + p / 2, { role: 'quiet' }); ui.keys(on, x + w - ui.keysWide(on) + 4, y + p / 2); y += p; } y = ui.lines(k.text, x, y + 12, w) + 12; if (q.kind !== 'spell') return y;
  if (fresh(s, k)) return ui.lines('Learned with a point that is not kept yet', x, y, w, { role: 'taken', heavy: true }); return mine ? y : next ? price(ui, s, k.c, x, y, w) : ui.lines(`First comes ${C[k.c].spells[s.v.college[k.c]]}`, x, y, w, { role: 'danger' });
}
// What the next spell of a college costs, or what keeps it away; what holds the last one.
function price(ui, s, c, x, y, w) { const no = H.lacks(s, 'college', c), full = s.v.college[c] >= 5, h = H.holds(s, 'college', c); if (full) y = ui.lines('You know all of it', x, y, w, { heavy: true }); else { if (ui.style.spend === '4') y = ui.becomes(x, y, w, H.after(s, 'college', c)) + 4; else y = ui.lines('The next spell costs 1 point', x, y, w); y = ui.lines(no ? H.why(s, 'college', c) : `${C[c].spells[s.v.college[c]]} can be learned now`, x, y, w, { heavy: true, role: no ? 'danger' : 'good' }); } if (h) y = ui.lines('Held: ' + h, x, y, w, { role: 'danger' }); return y; }

const finish = (run, s, r) => { s.active = s.active.filter(q => q !== r); run.changed('active'); run.tell(`${spell(r.n).name} ends`); };
function cast(run, s, q) {
  if (q.acts) { run.tell(`${q.k.name} acts by itself as long as you hold the dagger`); return; } if (q.kind === 'spell' && q.k.keep && s.active.length >= H.room(H.now(s, 4))) { run.tell('You can keep no more spells active'); return; } const go = () => run.leave({ say: `${q.k.name}: whom do you point at?` }); if (q.kind === 'spell' && fresh(s, q.k)) H.first(run, s, q.k.name, go); else H.keep(run, s, go);
}
function press(run, b, s) {
  const q = what(s, run.focused), c = q.k ? q.k.c : q.at; if (b === 'A') s.end = null;
  if (b === 'A' && q.kind === 'college') { const to = run.places.find(p => p.layer === 'page' && /^(spell|held) /.test(p.id)); const kept = to && run.lists[to.list] && run.place(run.lists[to.list].chosen); if (to) run.focus((kept || to).id); return true; }
  if (b === 'A' && q.kind === 'active') { s.end = { run: q.run, tap: () => { run.changed('nudge'); run.tell('Hold A to end the spell'); } }; return true; } if (b === 'A' && q.kind === 'none') return true;
  if (b === 'A' && q.kind === 'spell' && !has(s, q.k)) { if (q.k.r > s.v.college[c]) run.tell(`First comes ${C[c].spells[s.v.college[c]]}`); else if (H.learn(run, s, 'college', c)) run.tell(`You learned ${q.k.name}`); return true; }
  if (b === 'A') { const again = going(s, q); if (again) { s.end = { run: again, tap: () => cast(run, s, q) }; return true; } cast(run, s, q); return true; }
  if (b === 'X') { if (q.kind === 'spell' && q.k.r < s.v.college[c] - 1 && fresh(s, q.k)) run.tell(`First ${C[c].spells[s.v.college[c] - 1]} has to go back`); else if (typeof c !== 'number' || q.kind === 'held' || q.kind === 'active' || q.kind === 'spell' && !fresh(s, q.k)) run.tell('Nothing here was bought just now'); else H.takeBack(run, s, 'college', c); return true; }
  if (b === 'Y') { const key = keyOf(q); if (!key || q.kind === 'spell' && !has(s, q.k)) return true; const on = lies(s, key), lay = () => PP.put(run, s, { key, name: q.k.name, note: q.kind === 'held' ? HELD.name : `${q.k.cost} fatigue`, spell: q.k.n }, 'Y'); PP.grip(run, s, 'Y', on, () => q.kind === 'spell' && fresh(s, q.k) ? H.first(run, s, q.k.name, lay) : lay(), () => { s.slots[on] = null; run.tell(`${q.k.name} is off ${PP.buttonName(on)}`); }); return true; }
  return false;
}
// A held ends an active spell, from its place and from the list; pressed short it casts the one in the list once more, and in its place only says so.
const hold = (run, b, s) => { const e = s.end; if (b !== 'A' || !e) return; s.end = null; finish(run, s, e.run); };
const release = (run, b, s, here) => { const e = s.end; if (b !== 'A' || !e) return; s.end = null; if (here) e.tap(); };
H.spells = { draw, press, hold, release, long: (run, b, s) => b === 'A' && s.end ? PP.motion.long : 0, next: (places, from, dir, again, run) => H.next(places, from, dir, again, run, 'college', ['spell', 'held'], 'active') };
})();
