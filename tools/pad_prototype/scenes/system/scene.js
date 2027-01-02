/* The scene `system`: the menu in play with the options, the saves, its questions and a name to type. Lines, pages, values and buttons are the game's of today, and the order but for the quick save, which is first here (AreaMainMenu, AreaOptionTable, AreaSaveList, PadMenuPages); the game still draws the original's windows there, so 1, 3 and 5 are that handling in the look of the kit.
   New here: what a line leads to beside the menu (2), all values in sight with a word on what an option does (4), the saves as pictures (6), names that are ready to take (8). All saves are made up. */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures, clamp = (x, a, b) => Math.max(a, Math.min(b, x));
const T = {
  sets: { chosen: { name: 'Chosen', menu: '2', options: '4', saves: '5', names: '8' } },      // the owner's choice, 2027-01-02, in both themes
  menu: { 1: { name: 'The lines alone', motion: { accent: 'the menu comes up in 140 ms, the frame slides to the next line' } }, 2: { name: 'With what a line leads to', motion: { accent: 'the same' } } },
  options: { 3: { name: 'One value between two arrows', motion: { accent: 'a page comes in from its side; the value changes at once' } }, 4: { name: 'All values in sight, and what the option does', motion: { accent: 'the same' } } },
  saves: { 5: { name: 'A list, the chosen one beside it' }, 6: { name: 'Pictures with their names' } },
  names: { 7: { name: 'The letters' }, 8: { name: 'The letters, and names that are ready' } },
  menuWide: 560, longest: 80,      // letters of a name
  loop: { length: 21000, parts: [[0, 'The menu'], [2600, 'The options'], [8000, 'The saves'], [11400, 'A name'], [15600, 'A question'], [18400, 'Back']], focus: { menu: [[300, 2500]], options: [[2700, 7800]], saves: [[8100, 11200]], names: [[11600, 15000]] } }
};
// The quick save comes first (owner, 2027-01-02): Menu, then A, and the game is saved. With `tells` a line has a panel beside the menu (2); the others say enough by their name.
const TELLS = ['quick', 'save', 'load'], FIRST = 'menu quick';
const MENU = [['quick', 'Quick Save', 'Saves at once, in one step.'], ['save', 'Save Game', 'A new save, or over an old one.'], ['load', 'Load Game', 'What was not saved is lost.'], ['options', 'Options', 'The game, the picture, the sound, the controls.'], ['quit', 'Quit', 'To the main menu. What was not saved is lost.'], ['continue', 'Continue', 'Back to the world, where the time stands still.']];
// The options of the game, page by page: name, values (a number: a slider up to it), the value at the beginning, what it does; the key in PP.options of one that another scene follows
const OFF = ['Off', 'On'], O = (name, values, at, say, key) => ({ name, values, at, say, key }), PAGES = [
  ['Game', [O('Difficulty', ['Easy', 'Moderate', 'Hard'], 1, 'How hard foes strike and how much they bear.'), O('Violence Filter', OFF, 0, 'Less blood.'), O('Default Combat Mode', ['Real Time', 'Turn Based', 'Fast Turn Based'], 0, 'How a fight begins. It can be changed in the fight.'), O('Auto Attack', OFF, 1, 'The hero goes on striking until the foe is down.'), O('Auto Switch Weapons', OFF, 0, 'Takes the next weapon when one breaks or has no shots left.'), O('Always Run', OFF, 0, 'He runs without the stick at its end.'), O('Follower Skills', OFF, 1, 'A companion who is better at it picks the lock for you.'), O('Rules', ['Steamwoven', 'Original'], 0, 'Steamwoven mends what was broken in the original; Original keeps it as it was.')]],
  ['Video', [O('Brightness', 9, 0, 'Of the whole picture.'), O('Text Duration', 10, 6, 'How long words stay over a head.'), O('Floats', ['Never', 'Minimal', 'Verbose'], 1, 'What rises over a head in a fight.'), O('Float Speed', 10, 2, 'How fast it rises.'), O('Combat Taunts', OFF, 1, 'What fighters call to each other.')]],
  ['Sound', [O('Effects', 10, 5, 'Steps, blows and doors.'), O('Voice', 10, 5, 'What people say aloud.'), O('Music', 10, 5, 'The string quartet.'), O('Evidence Log', ['Off', 'On', 'Task 1', 'Task 2', 'Task 3', 'Task 4', 'Task 5', 'Task 6', 'Task 7', 'Task 8'], 0, 'Writes down what the pad does, for a test.')]],
  ['Controls', [O('Controls', ['Pad Interface', 'Original Windows'], 0, 'What a pad in the hand plays with.'), O('Prompt style', ['Auto', 'Xbox', 'PlayStation', 'Nintendo', 'Steam Deck'], 0, 'The signs of the buttons.'), O('Pad Pause', OFF, 1, 'The world stands still under a page.', 'pause'), O('Pad Holds', ['Hold', 'Toggle'], 0, 'LT held, or pressed once to open and once to close.'), O('Left Deadzone', 10, 5, 'How far the left stick leans before it counts.'), O('Left Speed', 10, 5, 'How fast it answers.'), O('Right Deadzone', 10, 5, 'How far the right stick leans before it counts.'), O('Right Speed', 10, 5, 'How fast it answers.')]],
  ['Gamepad', [O('Pad Text', ['100 %', '125 %', '150 %'], 0, 'The size of all words of this interface.'), O('Pad Margin', ['Screen', 'Television'], 0, 'Keeps the edge free, where a television hides it.'), O('Walk and Run', ['By tilt', 'By switch'], 0, 'He runs when the stick is at its end, or after it was pressed.'), O('Answers Wait', ['Off', '1/4 second', '1/2 second'], 1, 'For so long after a new line no answer is taken.'), O('Answers', ['The words alone', 'With what they lead to'], 0, 'Whether beside an answer stands what it leads to, his goods or the end of the talk, and what you asked already is quieter.', 'answers'), O('Near Slots', ['Always', 'In a fight'], 0, 'When the four slots are on the screen.'), O('Empty Slots', ['Briefly', 'Always', 'Never'], 0, 'How long a slot or a place for an active spell with nothing in it is seen.', 'empty'), O('Stick Walks', ['8 directions', 'Any angle'], 0, 'The eight ways of the original, or wherever the stick points.'), O('Theme', ['Brass and Wood', 'Dark Glass', 'Auto (Wood)'], 0, 'The look of these pages.')]]
];
const save = (name, level, place, game, real, spot, auto = false) => ({ name, level, place, game, real, spot, auto }), SAVES = [
  save('Auto', 6, 'Shrouded Hills', '05.03.1885 14:10', '2027-01-02 01:12', [640, 300, .2], true), save('Before the man at the inn', 6, 'Shrouded Hills', '05.03.1885 13:40', '2027-01-02 00:50', [980, 640, 0]), save('The bridge, all talked down and nobody hurt, with the long way round still open', 5, 'Shrouded Hills', '04.03.1885 18:22', '2027-01-01 23:31', [300, 820, .3]), save('The bridge', 5, 'Shrouded Hills', '04.03.1885 17:58', '2027-01-01 23:02', [1300, 420, .1]), save('New Save 0007', 4, 'Shrouded Hills Mine', '04.03.1885 11:20', '2027-01-01 21:45', [1500, 800, .45]),
  save('Virgil came along', 2, 'Crash Site', '03.03.1885 09:05', '2026-12-31 22:10', [760, 760, 0]), save('The cave under the wreck', 2, 'Crash Site Cave', '03.03.1885 08:31', '2026-12-31 21:40', [200, 500, .5]), save('The wreck', 1, 'Crash Site', '03.03.1885 07:45', '2026-12-31 21:05', [1120, 300, 0])];
const HERO = 'Edda Marrow', PLACE = 'Shrouded Hills', CLOCK = '05.03.1885 14:10';

function shot(ui, v, x, y, w, h) { ui.paint(c => { const i = ui.art['world/ground'], k = i.width / 1920, [a, b, dark] = v.spot, W = 620, H = W * h / w; c.drawImage(i, clamp(a - W / 2, 0, 1920 - W) * k, clamp(b - H / 2, 0, 1200 - H) * k, W * k, H * k, x, y, w, h); const s = h / H; c.save(); c.beginPath(); c.rect(x, y, w, h); c.clip(); c.drawImage(ui.art['world/hero'], x + w / 2 - 78 * s, y + h * .62 - 100 * s, 136 * s, 134 * s); c.restore(); if (dark) { c.globalAlpha *= dark; c.fillStyle = '#000'; c.fillRect(x, y, w, h); } }); ui.dress('hover', x, y, w, h); }
const facts = v => [['Hero', `${HERO}, level ${v.level}`], ['Where', v.place], ['Time of the game', v.game], ['Saved', v.real]];

// ---- the four views. s.at: menu, options, save, load
function menu(ui, s) {
  const two = ui.style.menu === '2', L = MENU.filter(([id]) => s.from !== 'talk' || /options|quit|continue/.test(id)), h = 92 + L.length * 68 - 8 + 32 + 24 * (ui.size - 1), w = T.menuWide, x = two ? 96 : (M.width - w) / 2, y = two ? 190 : Math.round((1000 - h) / 2); const H2 = Math.max(h, 530 + 240 * (ui.size - 1)); ui.panel(x, y, w, two ? H2 : h); ui.whole(s.from === 'talk' ? 'Menu, in a talk' : 'Menu', two ? x + 30 : 960, y + 50, w - 60, { size: M.title, heavy: true, role: 'title', align: two ? 'left' : 'center' });
  L.forEach(([id, label], i) => ui.row('menu ' + id, x + 30, y + 92 + 24 * (ui.size - 1) + i * 68, w - 60, label, { center: !two, size: 26, list: 'menu' })); if (!two) return;
  const id = (ui.level.focus || 'menu ' + L[0][0]).slice(5), now = L.some(q => q[0] === id) && TELLS.includes(id) ? id : null, B = { x: x + w + 40, y, w: M.left + M.inner - x - w - 40, h: H2 };      // as high as the menu, whatever it tells
  // The panel comes and goes as the parts of a page do; the one that goes still tells what it told.
  if (s.side !== now && !(s.side && now)) { if (s.side !== undefined) ui.run.changed('side'); s.gone = s.side; } s.side = now; const q = ui.since('side'), what = now || q < 1 && s.gone; if (!what) return; const e = MENU.find(k => k[0] === what), v = s.saves[0];
  const draw = () => ui.story(B, (a, b, W) => { b = ui.heading(e[1], e[2], a, b, W); const H = 190 / (1 + .5 * (ui.size - 1)); if (!v) return ui.lines('There is no save yet.', a, b, W); shot(ui, v, a, b + 6, H * 1.78, H); let e2 = b + 6; const side = a + H * 1.78 + 26, wide = W - H * 1.78 - 26; e2 = ui.lines('The last save', side, e2, wide, { role: 'quiet' }); e2 = ui.lines(v.name, side, e2, wide, { size: 28, heavy: true, most: 3 }); return ui.facts(a, Math.max(b + 6 + H, e2) + 16, W, facts(v)); });
  if (now) ui.slide('side', 1, draw); else ui.paint(c => { c.globalAlpha *= 1 - q; draw(); });
}
function options(ui, s) {
  const four = ui.style.options === '4', [, L] = PAGES[s.page]; ui.strip(PAGES.map(p => p[0]), s.page, 96, 'LB', 'RB', i => page(ui.run, s, i)); ui.text('Options', 960, 52, { size: M.title, heavy: true, role: 'title', align: 'center' });
  const w = four ? 1180 : 1180, x = four ? 96 : 370, h = 60, y = 184; ui.slide('page', s.by, () => {
    L.forEach((o, i) => {
      const v = s.values[s.page][i], slider = typeof o.values === 'number', say = slider ? `${v} of ${o.values}` : o.values[v], yy = y + i * 72;
      ui.row('option ' + i, x, yy, w, o.name, { list: 'options', draw: b => {
        const m = b.y + h / 2, right = b.x + b.w - 18, on = b.role === 'onFocus', quiet = on ? b.role : 'quiet', name = ui.wide(o.name, 24, true); ui.text(o.name, b.x + 18, m, { role: b.role, heavy: b.heavy });
        const arrow = (a, by, can) => { ui.paint(c => { c.globalAlpha *= can ? 1 : .3; c.fillStyle = ui.role(b.role); c.beginPath(); c.moveTo(a + by * 8, m); c.lineTo(a - by * 5, m - 10); c.lineTo(a - by * 5, m + 10); c.fill(); }); }, bar = (a, q) => ui.paint(c => { c.fillStyle = ui.role('ground'); c.fillRect(a - 2, m - 8, q + 4, 16); c.fillStyle = ui.role('frame'); c.fillRect(a, m - 6, q, 12); c.fillStyle = ui.role('ground'); c.fillRect(a + 1, m - 5, q - 2, 10); c.fillStyle = ui.role('text'); c.fillRect(a + 1, m - 5, (q - 2) * v / o.values, 10); });
        const all = four && !slider && o.values.reduce((n, q) => n + ui.wide(q, 24, true) + 40, 0); if (four && !slider && all < b.w - name - 60) { let a = right + 20; for (let j = o.values.length - 1; j >= 0; j--) { const q = ui.wide(o.values[j], 24, true) + 40, chosen = j === v; a -= q; if (chosen) { if (on) ui.paint(c => { c.globalAlpha *= .86; c.fillStyle = ui.role('ground'); c.fillRect(a + 3, b.y + 9, q - 6, h - 18); }); else ui.dress('tab', a + 3, b.y + 8, q - 6, h - 16); } ui.text(o.values[j], a + q / 2, m, { align: 'center', heavy: chosen, role: chosen ? 'bright' : quiet }); } return; }
        const W = 420 + 110 * (ui.size - 1), left = right - W; if (on) { arrow(left + 8, -1, !slider || v > 0); arrow(right - 8, 1, !slider || v < o.values); } if (slider) { const q = ui.wide('10 of 10', 24, true) + 20; bar(left + 34, W - 68 - q); ui.text(say, right - 32, m, { align: 'right', role: b.role, heavy: b.heavy }); } else ui.text(say, left + W / 2, m, { align: 'center', role: b.role, heavy: b.heavy });
      } });
    });
    if (four) { const i = +(ui.level.focus || 'option 0').split(' ')[1], o = L[i]; if (o) ui.story({ x: 1310, y, w: 514, h: 250 + 240 * (ui.size - 1) }, (a, b, W) => { b = ui.heading(o.name, '', a, b, W); return ui.lines(o.say, a, b, W, { role: 'quiet' }); }); }
  });
  ui.row('done', x, 872, 300, 'Done', { h: 64, center: true, size: 26 });
}
const listed = s => s.at === 'save' ? [null, ...s.saves] : s.saves, titled = v => v ? (v.auto ? '[auto] ' : '') + (v.auto ? 'The last step' : v.name) : 'New save';
function saves(ui, s) {
  const L = listed(s), six = ui.style.saves === '6', word = s.at === 'save' ? 'Save Game' : 'Load Game'; ui.text(word, 96, 84, { size: M.title, heavy: true, role: 'title' }); ui.text(`${s.saves.length} saves`, 1824, 84, { align: 'right', role: 'quiet' });
  // A picture has room for one line of the name; the whole one of the chosen save stands above them.
  const seen = six && L.find(v => v && 'saves ' + v.id === ui.level.focus); if (seen && ui.wide(titled(seen), 24, true) > 524) ui.whole(titled(seen), 960, 84, 1180, { align: 'center', heavy: true });
  if (!six) {
    const at = ui.list('saves', 96, 140, 800, 800, L.map((v, i) => ({ id: v ? v.id : 'new', label: titled(v), right: v ? '' : s.typed ? '' : 'a name for it: Y', ...(v || !s.typed ? {} : { label: s.typed }) })), { empty: 'There is no save yet' }), id = (ui.level.focus || '').slice(6), v = L.find(q => q && String(q.id) === id) || (id === 'new' ? null : at.chosen && L.find(q => q && q.id === at.chosen.id)); const B = { x: 936, y: 140, w: 888, h: 800 };
    ui.story(B, (x, y, w) => { const H = 400 - 260 * (ui.size - 1); if (!v) { y = ui.heading('New save', s.typed || `Without a name it is called New Save ${String(s.next).padStart(4, '0')}`, x, y, w); return s.at === 'save' ? ui.facts(x, y, w, [['Hero', `${HERO}, level 6`], ['Where', PLACE], ['Time of the game', CLOCK]]) : y; } shot(ui, v, x + (w - H * 1.78) / 2, y, H * 1.78, H); y = ui.lines(titled(v), x, y + H + 18, w, { size: 28, heavy: true, most: 2, role: 'title' }) + 6; return ui.facts(x, y, w, facts(v)); }); return;
  }
  // three beside each other, two rows in sight; the focus takes them along
  const W = 560, H = 392, G = 24, ids = L.map(v => 'saves ' + (v ? v.id : 'new')), here = ids.indexOf(ui.level.focus), rows = Math.ceil(L.length / 3); if (here >= 0) s.row = clamp(s.row, Math.floor(here / 3) - 1, Math.floor(here / 3)); s.row = clamp(s.row, 0, Math.max(0, rows - 2)); if (!L.length) { ui.list('saves', 96, 140, 800, 60, [], { empty: 'There is no save yet' }); return; }
  L.forEach((v, i) => { const x = 96 + i % 3 * (W + G), y = 140 + (Math.floor(i / 3) - s.row) * (H + G - 6), seen = y >= 140 && y < 900; if (!seen) { ui.place(ids[i], x, y, W, H, { hidden: true, list: 'saves' }); return; } ui.row(ids[i], x, y, W, '', { h: H, list: 'saves', draw: b => {
    const low = 2 * ui.line(24) * .86 + 16, high = H - low - 14, dim = b.role === 'onFocus' ? b.role : 'quiet'; if (v) shot(ui, v, x + 14, y + 14, W - 28, high); else { ui.dress('hover', x + 14, y + 14, W - 28, high); ui.paint(c => { c.fillStyle = ui.role(b.role); const a = x + W / 2, m = y + 14 + high / 2; c.fillRect(a - 30, m - 3, 60, 6); c.fillRect(a - 3, m - 30, 6, 60); }); }
    const t = y + 14 + high + 6, p = ui.line(24) * .86; ui.text(v ? titled(v) : s.typed || 'New save', x + 18, t + p / 2, { role: b.role, heavy: true, w: W - 36 }); ui.whole(v ? `level ${v.level}, ${v.place}, ${v.real}` : `level 6, ${PLACE}`, x + 18, t + p * 1.5, W - 36, { size: 22, role: dim }); } }); });
  if (rows > 2) ui.scroll(96 + 3 * W + 2 * G + 8, 140, 2 * H + G - 6, s.row / rows, 2 / rows);
}

PP.page({
  id: 'system', title: 'Menu, options, saves', numbers: T, pictures: { shared: ['world'] }, elements: [['menu', 'The menu'], ['options', 'Options'], ['saves', 'Saves'], ['names', 'Typing a name']], first: FIRST,
  note: 'New against the game, which shows the original\u2019s windows here: what a line leads to (2), all values in sight and what an option does (4), the saves as pictures (6), names that are ready (8).',
  steps: [[500, 'down'], [1000, 'down'], [1700, 'down'], [2600, 'A'], [3400, 'down'], [3900, 'right'], [4500, 'down'], [5000, 'right'], [5700, 'RB'], [6300, 'right'], [7000, 'RB'], [7500, 'B'], [7700, 'up'], [7800, 'up'], [8000, 'A'], [9000, 'down'], [9300, 'left'], [9700, 'down'], [10300, 'up'], [10700, 'up'], [11000, 'up'], [11200, 'left'], [11400, 'Y'], [12300, 'A'], [12700, 'right'], [13100, 'A'], [13500, 'down'], [13900, 'A'], [14900, 'RT'], [15600, 'A'], [16200, 'X'], [17400, 'B'], [18400, 'B'], [19300, 'up'], [20000, 'up']],
  begin: () => { let n = 0; return { at: 'menu', by: 1, page: 0, row: 0, from: null, word: null, typed: '', next: 8, values: PAGES.map(([, L]) => L.map(o => o.key ? PP.options[o.key] : o.at)), saves: SAVES.map(v => ({ ...v, id: ++n })) }; },
  enter(run, word, s) { if (word && word.from) { s.from = word.from; s.word = word; run.top.focus = s.from === 'talk' ? 'menu options' : FIRST; } },
  draw(ui, s) {
    ui.layer('page', () => {
      ui.ground([930, 690, 1.2], s.at === 'menu' ? .55 : .8); if (s.at !== 'menu') ui.page(); ({ menu, options, save: saves, load: saves })[s.at](ui, s); if (!ui.run.is('page')) return; const id = ui.level.focus || '', v = picked(ui.run, s);
      ui.prompts(s.at === 'menu' ? [['A', 'Choose'], ['B', s.from === 'talk' ? 'Back to the talk' : 'Back']] : s.at === 'options' ? [...(id === 'done' ? [['A', 'Choose']] : [['D', 'Change'], ['A', 'Next value']]), ['B', 'Back']] : [['A', s.at === 'save' ? 'Save' : 'Load', { off: v === undefined }], ['X', 'Delete', { off: !v }], ...(s.at === 'save' ? [['Y', 'Type a name', { off: v !== null }]] : []), ['B', 'Back']]);
    });
    ui.boxes(s); ui.typing(s);
  },
  next(places, from, dir, again, run) { const s = run.state; if (s.at !== 'save' && s.at !== 'load' || run.choice.saves !== '6' || run.layers.length > 1) return PP.next(places, from, dir, again); const L = listed(s).map(v => 'saves ' + (v ? v.id : 'new')), i = L.indexOf(from.id), to = { left: i - 1, right: i + 1, up: i - 3, down: i + 3 }[dir], id = L[dir === 'down' && to >= L.length && Math.floor(i / 3) < Math.floor((L.length - 1) / 3) ? L.length - 1 : to]; return places.find(p => p.id === id) || null; },
  press(run, b, s, again) {
    if (PP.typed(run, b, s) || PP.boxes(run, b, s)) return true; if (run.layers.length > 1) return false; if (b === 'Menu' || b === 'View') { back(run, s); return true; }
    if (b === 'B') { if (s.at === 'menu') back(run, s); else home(run, s); return true; } if (/^(up|down)$/.test(b)) return false; const id = run.focused || '';
    if (s.at === 'menu') { if (b === 'A') choose(run, s, id.slice(5)); return true; }
    if (s.at === 'options') { if (b === 'LB' || b === 'RB') { page(run, s, (s.page + (b === 'RB' ? 1 : PAGES.length - 1)) % PAGES.length, b === 'RB' ? 1 : -1); return true; } if (id === 'done') { if (b === 'A') back(run, s); return true; } const by = b === 'left' ? -1 : b === 'right' || b === 'A' ? 1 : 0; if (by) change(run, s, +id.split(' ')[1], by, again); return true; }
    const v = picked(run, s); if (b === 'left' || b === 'right') return false; if (v === undefined) return true;
    if (b === 'A') { if (s.at === 'load') away(run, s, `You are back at: ${titled(v)}`); else if (!v) { write(run, s, s.typed); } else PP.ask(run, s, { title: 'Save', text: `Overwrite "${short(titled(v))}"?`, yes: 'Overwrite', no: 'Keep it', act: () => { Object.assign(v, { level: 6, place: PLACE, game: CLOCK, real: '2027-01-02 01:20', spot: [930, 690, 0] }); away(run, s, 'Game saved'); } }); }
    else if (b === 'X' && v) PP.ask(run, s, { title: 'Delete', text: `Delete "${short(titled(v))}"?`, yes: 'Delete', no: 'Keep it', act: () => { if (!v.auto) s.saves = s.saves.filter(q => q !== v); } });
    else if (b === 'Y' && v === null) PP.type(run, s, { title: 'Name of the save', most: T.longest, done: 'Save', text: s.typed, ready: run.choice.names === '8' ? [PLACE, 'Before the inn', `${PLACE}, day 3`] : [], act: text => { s.typed = text; write(run, s, text); } }); return true;
  },
  hold: (run, b, s) => PP.typedHeld(run, b, s)
});
const short = q => q.length <= 36 ? q : q.slice(0, 33).trimEnd() + '...';      // as the game's question quotes a name
const picked = (run, s) => { if (s.at !== 'save' && s.at !== 'load') return undefined; const id = (run.layers[0].focus || '').slice(6); return id === 'new' ? null : s.saves.find(v => String(v.id) === id); };
const to = (run, s, at, focus) => { s.at = at; s.row = 0; run.top.focus = focus; run.top.from = null; run.lists = {}; run.top.opened = run.now; };
const home = (run, s) => to(run, s, 'menu', 'menu ' + s.at), page = (run, s, i, by) => { s.by = by || (i > s.page ? 1 : -1); s.page = i; run.top.focus = 'option 0'; run.top.from = null; run.changed('page'); };
const back = (run, s, say) => { const talk = s.from === 'talk'; if (run.live) { s.from = null; to(run, s, 'menu', FIRST); } if (talk && run.go('talk', s.word)) return; run.leave(say ? { say } : undefined); }, away = (run, s, say) => { s.from = null; to(run, s, 'menu', FIRST); run.leave({ say }); };
function change(run, s, i, by, again) { const o = PAGES[s.page][1][i], v = s.values[s.page][i], slider = typeof o.values === 'number'; if (again && !slider) return; s.values[s.page][i] = slider ? clamp(v + by, 0, o.values) : (v + by + o.values.length) % o.values.length; if (o.key && run.live) PP.options[o.key] = s.values[s.page][i]; }
function write(run, s, text) { const name = text || `New Save ${String(s.next++).padStart(4, '0')}`; s.saves.splice(1, 0, { ...save(name, 6, PLACE, CLOCK, '2027-01-02 01:20', [930, 690, 0]), id: 100 + s.next + s.saves.length }); s.typed = ''; away(run, s, `Saved: ${name}`); }
function choose(run, s, id) {
  if (id === 'save' || id === 'load') to(run, s, id, 'saves ' + (s.saves[0] ? s.saves[0].id : 'new')); else if (id === 'options') to(run, s, 'options', 'option 0'); else if (id === 'quick') away(run, s, 'Game saved'); else if (id === 'continue') back(run, s);
  else if (id === 'quit') PP.ask(run, s, { title: 'Quit', text: 'Do you want to leave the game? What was not saved is lost.', yes: 'Quit', no: 'Go on', act: () => run.tell('To the main menu') });
}
})();
