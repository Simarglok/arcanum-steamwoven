/* The scene `character`: the page Character with its four tabs. Attributes and Skills have the hero beside them; Spells and Schematics are learned and used in one place. One set of points for all of it, asked about once, when the page is left. */
(() => {
'use strict';
const PP = window.PadPrototype, H = window.HeroSheet, M = PP.measures, P = H.place;
const T = {
  sets: { chosen: { name: 'Chosen', spend: '4', value: '5', sheet: '8', spell: '9', edge: '12' } },      // the owner's choice, 2027-01-02, in both themes
  spend: { 3: { name: 'In words' }, 4: { name: 'Before and after' } },
  value: { 5: { name: 'A glass tube', motion: { accent: 'a bought step fills in 160 ms' } }, 6: { name: 'Bars', motion: { accent: 'the same' } } },
  sheet: { 7: { name: 'In words' }, 8: { name: 'As a drawing', motion: { accent: 'after building the two parts go into the thing in 260 ms' } } },
  spell: { 9: { name: 'The game\u2019s square picture' }, 10: { name: 'Round sign with its rank' } },
  edge: { 11: { name: 'None' }, 12: { name: 'Shade' }, 13: { name: 'Own colour' }, 14: { name: 'Brass, faint' }, 15: { name: 'Lifted' } },
  loop: { length: 30000, parts: [[0, 'Two points on an attribute'], [2600, 'The skills'], [5000, 'The colleges of magick'], [7600, 'A spell is learned'], [9600, 'And taken back'], [10800, 'An active one is ended'], [14200, 'The crafts'], [17000, 'Building'], [19000, 'A degree is learned'], [22600, 'What follows from the attributes'], [24600, 'Leaving asks once']], focus: { spend: [[300, 2500]], value: [[2700, 4900]], sheet: [[17000, 22500]], spell: [[6900, 10500]], edge: [[2700, 10500]] } }
};
const TABS = ['Attributes', 'Skills', 'Spells', 'Schematics'], A = H.attributes;
const parse = id => { const [kind, i] = (id || '').split(' ').slice(-2); return [kind, +i]; }, own = s => s.part === 2 ? H.spells : s.part === 3 ? H.sheets : null;
const first = p => ({ 2: 'college all', 3: 'craft ready' })[p] || (p === 1 ? 'skill 0' : 'line stat 0'); let last = 0;      // the tab the page was left on
const go = (run, s, to, by) => { PP.part(run, s, to, by, first(to)); s.grip = s.end = null; if (run.live) last = to; };

// What a line says of itself: name, value, title, what it does, its steps.
function line(s, kind, i) {
  const n = H.points(kind) ? s.v[kind][i] : 0, b = H.points(kind) ? n - s.kept[kind][i] : 0;
  if (kind === 'pool') { const P_ = H.pool(s, i); return { name: H.pools[i], value: P_.words, part: P_.now / P_.most, under: `${n} bought`, text: ['What you can lose before you fall.', 'What blows and spells cost you before you faint.'][i] + ` A point here brings 4, of ${H.stats[H.feeds[i][0]][0]} 2, of Willpower 1.`, b }; }
  if (kind === 'stat') { const m = H.mod[i] || 0; return { name: H.stats[i][0], value: m ? `${n + m} (${n})` : `${n}`, under: m ? `${n + m} now; ${n} without effects` : 'Attribute', text: H.stats[i][1], role: m > 0 ? 'good' : m < 0 ? 'danger' : null, b }; }
  if (kind === 'skill') return { name: H.skills[i][0], value: `${4 * n}`, under: `${H.groups[i >> 2]}, level ${4 * n} of 20${i === 2 ? ', apprentice' : ''}, by ${H.stats[H.skills[i][1]][0]}`, text: H.skills[i][2], b, n };
  if (kind === 'about') return { name: H.about[i][0], value: H.about[i][1], text: H.about[i][2] }; if (kind === 'derived') return { name: H.derived[i][0], value: H.derived[i][2](H.now(s, H.derived[i][1])), under: 'It follows from ' + H.stats[H.derived[i][1]][0], text: H.derived[i][3] }; return { name: H.resist[i][0], value: H.resist[i][1] + ' %', under: 'Resistance', text: A.kinds[i] };
}
const onKey = (s, i) => s.slots.findIndex(b => b && b.key === 'skill ' + i), button = i => H.skills[i][3];

PP.page({
  id: 'character', title: 'Character', tab: true, numbers: T, pictures: { shared: ['things', 'signs', 'faces', 'skills', 'aptitude', 'spells', 'drawings'] }, situations: Object.fromEntries(Object.entries(H.situations).map(([k, [name]]) => [k, name])), elements: [['spend', 'A point'], ['value', 'A skill'], ['sheet', 'A schematic'], ['spell', 'A spell'], ['edge', 'Edge of a picture']], former: [['spend', 'value', 'sheet'], ['spend', 'value', 'sheet', 'spell']],
  note: 'New against the game: Spells and Schematics are tabs of this page, learned and used in one place; the portrait and the instruments of the sheet; what a point changes, before and after (4).',
  steps: [[400, 'down'], [800, 'down'], [1700, 'A'], [2700, 'RT'], [3300, 'down'], [3700, 'down'], [4100, 'right'], [5000, 'RT'], [5500, 'down'], [5800, 'down'], [6100, 'down'], [6400, 'down'], [6700, 'down'], [7300, 'right'], [7700, 'down'], [7900, 'down'], [8600, 'A'], [9800, 'X'], [10800, 'down'], [11050, 'down'], [11300, 'down'], [12000, 'A', 1200], [14200, 'RT'], [14900, 'down'], [15200, 'down'], [15500, 'down'], [16200, 'up'], [16400, 'up'], [16600, 'up'], [16800, 'right'], [17600, 'A'], [19000, 'left'], [19300, 'down'], [19600, 'down'], [19900, 'right'], [21000, 'A'], [22600, 'RT'], [23000, 'down'], [23400, 'down'], [23800, 'down'], [24700, 'B'], [26200, 'down'], [27000, 'down'], [28000, 'up'], [28600, 'A']],
  begin: run => { const at = run && run.choice && run.choice.situation, v = H.begin(at); return { situation: at, part: run && run.live ? last : 0, by: 1, v, kept: H.copy(v), scheme: 0, back: null, college: 4, craft: 'ready', active: [{ run: 1, n: 20 }, { run: 2, n: 16 }], slots: PP.slots(), bag: H.sheets.bag(), built: null }; },
  // word: { tab: 'Spells' } or { college: 4 }: another scene leads to a tab, or to one college
  enter(run, w, s) { const to = w && (w.college !== undefined ? 2 : TABS.indexOf(w.tab)); if (!(to >= 0)) return; go(run, s, to, 1); run.look(); if (w.college !== undefined) run.focus('college ' + w.college, true); },

  draw(ui, s) {
    PP.options.spell = ui.style.spell;
    if (s.situation !== ui.style.situation) { s.situation = ui.style.situation; s.v = H.begin(s.situation); s.kept = H.copy(s.v); s.grip = s.end = null; while (ui.run.layers.length > 1) ui.run.close(); }      // a question that is open was about other points
    ui.layer('page', () => {
      const run = ui.run; ui.page(); ui.strip(PP.pages.map(p => p.title), 1, M.tabs.y, 'LB', 'RB', i => H.keep(run, s, () => run.turn(i))); ui.parts(TABS, s.part, i => { if (i !== s.part) go(run, s, i, i > s.part ? 1 : -1); });
      const O = own(s); if (O) { ui.slide('part', s.by, () => O.draw(ui, s)); return; }
      H.head(ui, s); if (s.back && s.back !== ui.level.focus) s.back = null; const [kind, i] = parse((ui.level.focus || '').includes(' ') && /^(line|skill) /.test(ui.level.focus) ? ui.level.focus : first(s.part)), q = line(s, kind, i);
      ui.slide('part', s.by, () => s.part === 1 ? skills(ui, s) : A.draw(ui, s, line)); hero(ui, s); ui.story(P.panel, (x, y, w) => { y = ui.heading(q.name, q.under, x, y, w, { sign: kind === 'skill' ? (a, b) => H.skillSign(ui, i, a, b, 62) : kind === 'stat' ? (a, b) => ui.letters(i, a + 31, b + 31, 42) : kind === 'pool' ? ui.theme + ['.mark.heart', '.mark.cross'][i] : null }); y = ui.lines(q.text, x, y, w) + 14; if (kind === 'about' && i === 2) { ui.dial(x + w / 2 - 150, y + 10, 300, H.hero.alignment, q.value); return y + 320; } if (kind === 'about' && i === 3) return y + 20 + ui.scale(x, y + 10, w, H.hero.aptitude); if (kind === 'stat') y = A.stat(ui, s, i, x, y, w); else if (!H.points(kind)) return A.about(ui, s, kind, i, x, y, w); return price(ui, s, kind, i, q, x, y, w); });
      if (!run.is('page')) return; const less = H.holds(s, kind, i) === null, use = !less && kind === 'skill' && button(i) && s.back !== ui.level.focus, lies = use ? onKey(s, i) : -1;
      if (!H.points(kind)) { ui.prompts([['Y', 'Schemes'], ['B', 'Back']]); return; }
      ui.prompts([['A', 'Add a point', { off: !!H.why(s, kind, i) }], ['X', use ? 'To a button' : 'Take back', { off: !less && !use }], ...(lies >= 0 ? [['X', 'Hold: free the button', { hold: true, held: ui.held('X') }]] : []), ['Y', 'Schemes'], ['B', 'Back']]);
    });
    ui.layer('keep', () => { const n = H.spent(s), x = 510, w = 900, say = 'After this page nothing can be taken back.', high = ui.wrap(say, w - 80).length * ui.line(), h = 96 + high + 20 + 3 * 68 + 24, y = Math.round((1080 - h) / 2); ui.panel(x, y, w, h); ui.whole(n === 1 ? 'Keep the point you spent?' : `Keep the ${n} points you spent?`, 960, y + 52, w - 80, { size: M.title, heavy: true, align: 'center', role: 'title' }); ui.lines(say, x + 40, y + 92, w - 80, { role: 'quiet' });
      [['keep', 'Keep'], ['stay', 'Stay here'], ['undo', 'Take back']].forEach(([id, t], k) => ui.row(id, x + 40, y + 112 + high + k * 68, w - 80, t, { list: 'keep' })); ui.prompts([['A', 'Choose'], ['B', 'Stay here']]); });
    ui.putBox(s); ui.boxes(s);
  },
  next: (places, from, dir, again, run) => { const O = run.layers.length === 1 && own(run.state); return O ? O.next(places, from, dir, again, run) : PP.next(places, from, dir, again); },
  long: (run, b, s) => PP.grips(b, s) || H.spells.long(run, b, s),
  hold(run, b, s) { if (!PP.held(b, s)) H.spells.hold(run, b, s); },
  release(run, b, s, more) { if (!PP.left(b, s, more.here)) H.spells.release(run, b, s, more.here); PP.putLeft(run, b, s, more); },
  press(run, b, s) {
    if (PP.boxes(run, b, s) || PP.putting(run, b, s)) return true; if (run.is('keep')) { if (b !== 'A') return false; const to = run.focused; run.close(); if (to === 'stay') return true; if (to === 'undo') s.v = H.copy(s.kept); else s.kept = H.copy(s.v); s.go(); return true; } if (run.layers.length > 1) return false;
    if (b === 'LT' || b === 'RT') { const n = TABS.length, by = b === 'RT' ? 1 : -1; go(run, s, (s.part + by + n) % n, by); return true; } const n = PP.pages.length; if (b === 'LB' || b === 'RB') { H.keep(run, s, () => run.turn((1 + (b === 'RB' ? 1 : n - 1)) % n)); return true; } if (b === 'B' || b === 'View') { H.keep(run, s, () => run.leave()); return true; }
    const O = own(s); if (O) return O.press(run, b, s); const [kind, i] = parse(run.focused); if ('AX'.includes(b) && !H.points(kind)) return true;
    if (b === 'A') { H.learn(run, s, kind, i); return true; }
    if (b === 'X') { if (H.holds(s, kind, i) === null) { H.takeBack(run, s, kind, i); s.back = run.focused; } else if (kind === 'skill' && button(i) && s.back !== run.focused) { const on = onKey(s, i); PP.grip(run, s, 'X', on, () => PP.put(run, s, { key: 'skill ' + i, name: H.skills[i][0], note: 'skill', sign: 'skills/' + H.skills[i][4] }, 'X'), () => { s.slots[on] = null; run.tell(`${H.skills[i][0]} is off ${PP.buttonName(on)}`); }); } else H.takeBack(run, s, kind, i); return true; }
    if (b === 'Y') { PP.more(run, s, 'Levelling by itself', H.schemes.map((n, k) => [n, k === s.scheme ? 'chosen' : '', () => { s.scheme = k; run.tell(k ? 'Points of later levels go by the scheme ' + n : 'You spend your points yourself'); }])); run.focus('more ' + s.scheme, true); return true; } return false;
  }
});

// Who he is: under the points, beside Attributes and Skills; health and fatigue stand in the middle of Attributes alone, where points are spent on them. On Attributes his lines can be reached, and the panel explains them.
function hero(ui, s) {
  const h = H.hero, IN = PP.instruments, L = P.left, top = M.top + P.head + 8, X = H.about, line = (i, x, y, w, high, draw) => s.part === 0 ? A.small(ui, 'line about ' + i, x - 6, y, w + 12, high, draw) : draw(null); ui.story({ x: L.x, y: top, w: L.w, h: M.bottom - top }, (x, y, w) => {
    const a = 124, z = Math.min(ui.size, 1.25), row = 36 * z, tx = x + a + 16, p = ui.line(); ui.dress('thing', x, y, a, a); ui.image('faces/face-hero', x + 5, y + 5, a - 10, a - 10); ui.whole(`Level ${H.level}`, tx, y + 20, w - a - 16, { size: 28, heavy: true }); ui.whole(h.race, tx, y + 20 + row, w - a - 16, { role: 'quiet' }); ui.whole(h.age, tx, y + 20 + 2 * row, w - a - 16, { role: 'quiet' }); y = ui.lines(h.name, x, y + a + 4, w, { size: 30, heavy: true, role: 'title' }) + 10;
    line(0, x, y, w, p + 22, c => { ui.text('Experience', x, y + 2 + p / 2, { role: c || 'quiet' }); ui.whole(X[0][1], x + w, y + 2 + p / 2, w - ui.wide('Experience') - 12, { align: 'right', heavy: true, role: c || 'text' }); if (c) ui.paint(q => { q.globalAlpha *= .85; q.fillStyle = ui.role('ground'); q.fillRect(x - 3, y + p, w + 6, 15); }); ui.bar(x, y + p + 3, w, X[1][3], 'text', 9); }); y += p + 28;
    line(2, x, y, w, p + 12, c => { ui.text('Alignment', x, y + 6 + p / 2, { role: c || 'quiet' }); ui.whole(h.alignment > 0 ? 'rather good' : 'rather evil', x + w, y + 6 + p / 2, w - ui.wide('Alignment') - 12, { heavy: true, align: 'right', role: c || 'text' }); }); y += p + 16; ui.dial(x + (w - IN.dial) / 2, y, IN.dial, h.alignment, X[2][1]); y += IN.dial + 2;
    line(3, x, y, w, p + 12, c => { ui.text('Aptitude', x, y + 6 + p / 2, { role: c || 'quiet' }); ui.text(X[3][1], x + w, y + 6 + p / 2, { heavy: true, align: 'right', role: c || 'text' }); }); y += p + 16; return y + ui.scale(x + (w - IN.scale) / 2, y, IN.scale, h.aptitude);
  }, { top: 20 });
}
// The skills in their four groups, all sixteen to be seen: the name with its number over its value.
function skills(ui, s) {
  const gap = 12, one = (P.w - gap) / 2, head = 46, h = 74, pitch = 79, high = M.bottom - M.top - head - 3 * pitch - h;      // the last row ends level with the panels
  H.groups.forEach((g, n) => { const x = P.x + (n % 2) * (one + gap), y = M.top + (n >> 1) * high; ui.own(['group.fight', 'group.thief', 'group.social', 'group.tech'][n], x + 2, y + 1, 42); ui.whole(g, x + 50, y + head / 2, one - 60, { role: 'quiet' });
    for (let k = 0; k < 4; k++) { const i = 4 * n + k, q = line(s, 'skill', i), t = y + head + k * pitch, id = 'skill ' + i; ui.row(id, x, t, one, '', { h, marked: q.b > 0, draw: b => { const c = b.role === 'onFocus' ? b.role : null, on = onKey(s, i), z = ui.size, S = ui.seat(b, { most: 46 }), a = S.name, r = ui.wide(q.value, 24, true), kw = on < 0 ? 0 : ui.keysWide(on, .7); ui.size = Math.min(z, 1.3); ui.whole(q.name, a, t + 25, x + one - 12 - a - r - kw - 12, { role: c || 'text', heavy: b.heavy }); if (kw) ui.keys(on, x + one - 14 - r - kw - 4, t + 25, .7); ui.whole(q.value, x + one - 14, t + 25, r + 4, { align: 'right', role: c || (q.b > 0 ? 'taken' : 'text'), heavy: true }); ui.size = z;
      H.skillSign(ui, i, S.x, S.y, S.d, !!c);
      if (ui.style.value === '5') ui.tube(a, t + 54, x + one - 14 - a, 5, q.n - q.b, q.b, { fresh: s.last === id ? ui.since('step', 160) : 1 }); else ui.steps(a, t + 54, x + one - 14 - a, 5, q.n - q.b, q.b, { fresh: s.last === id ? ui.since('step', 160) : 1, bed: !!c }); } }); } });
}
function price(ui, s, kind, i, q, x, y, w) {
  if (!H.points(kind)) return y; const no = H.why(s, kind, i), full = s.v[kind][i] >= H.most[kind], h = H.holds(s, kind, i);
  if (kind === 'stat') { if (!no) y = ui.lines('A point raises it by one', x, y, w); } else if (!full && ui.style.spend === '4') { y = ui.lines('With one point more', x, y, w, { heavy: true }) + 2; y = ui.becomes(x, y, w, H.after(s, kind, i)) + 6; } else if (!full) y = ui.lines('The next step costs 1 point', x, y, w); if (q.b > 0) y = ui.lines(`+${q.b} now${h ? '' : ', can be taken back'}`, x, y, w, { role: 'taken', heavy: true }); if (no) y = ui.lines(no, x, y, w, { role: 'danger' }); if (h) y = ui.lines('Held: ' + h, x, y, w, { role: 'danger' }); return y;
}
})();
