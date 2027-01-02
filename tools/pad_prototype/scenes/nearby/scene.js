/* The scene `nearby`: the names of all that is near (D-pad up on the play screen) and the menu of a target (A held, or X at a name). Up to six names stand at their things; more, or names that find no room, are a list with filters, and it stays one until it is closed (PadNamesPage). The menu says what A does, what else can be done, and why something cannot (PadTargetMenuPage).
   New here: always the list, with marks in the world, which makes room beside it (2); groups in place of filters (4); a menu of only what can be done (6). */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures, { T, ALL, KINDS, act, entries } = window.NearbyPlace, clamp = (x, a, b) => Math.max(a, Math.min(b, x)), ORDER = ['person', 'chest', 'thing'], WORD = { person: 'People', chest: 'Doors, chests', thing: 'Things' };
const far = (s, p) => Math.hypot(p.x - s.x, (p.y - s.y) * 1.6), steps = (s, p) => Math.max(1, Math.round(far(s, p) / T.step)), count = (n, w) => `${n} ${w}${n === 1 ? '' : 's'}`;
const near = s => ALL.filter(p => far(s, p) < T.reach && !s.gone.includes(p.id)).sort((a, b) => far(s, a) - far(s, b)), about = (s, p) => (p.dead ? 'dead, ' : p.friend ? 'companion, ' : '') + count(steps(s, p), 'step');
const grouped = ui => ui.style.list === '4', shown = (ui, s) => { const L = near(s); return grouped(ui) ? [...L].sort((a, b) => ORDER.indexOf(a.kind) - ORDER.indexOf(b.kind)) : s.kind ? L.filter(p => p.kind === KINDS[s.kind][1]) : L; }, of = run => ALL.find(p => !run.state.gone.includes(p.id) && (run.focused === 'near ' + p.id || run.focused === 'name ' + p.id));

// The list always with its marks (2): it opens at the side where it hides nobody, and the world goes so far aside that all who are near stand beside it. Both stay while it is open.
function room(ui, s) {
  const w = broad(ui), L = [...near(s), s], a = Math.min(...L.map(p => p.x)), b = Math.max(...L.map(p => p.x)), edge = 960 / T.zoom, mid = (a + b) / 2 + (960 - (1824 - w) / 2) / T.zoom, left = 960 + (b + 45 - Math.min(mid, 1920 - edge)) * T.zoom > 1804 - w;
  return { left, mid: left ? (a + b) / 2 - (960 - (1824 - w) / 2) / T.zoom : mid };
}
const show = (run, s, open) => { s.q0 = s.q || 0; s.open = open; if (open) s.room = null; run.changed('open'); };      // from where the world stands now, also in the middle of a move
function draw(ui, s) {      // the world; gives back where each stands on the screen
  const two = ui.style.names === '2'; if (two && s.open && !s.room) s.room = room(ui, s); const q = s.q = two ? (s.q0 || 0) + ((s.open ? 1 : 0) - (s.q0 || 0)) * ui.since('open', 220) : 0, mid = s.x + (s.room ? q * (s.room.mid - s.x) : 0), at = ui.ground([mid, s.y - 40, T.zoom]), k = T.zoom, boxes = {}, now = (ui.run.top.name !== 'page' && s.target) || (s.open && of(ui.run)) || null; s.at = at;
  for (const p of [...ALL.filter(q => !s.gone.includes(q.id)), { id: 'hero', x: s.x, y: s.y, looks: 'hero', left: s.left }].sort((a, b) => a.y - b.y)) boxes[p.id] = ui.figure(p.looks, at[0] + p.x * k, at[1] + p.y * k, k * (p.looks === 'hero' || p.looks === 'man' ? .86 : .8), { left: p.left, tint: p.tint, ring: now === p });
  return boxes;
}
// Names over their things; one that would cover another goes farther up. Null when that does not part them.
function places(ui, L, boxes, keep) {
  const out = [], high = T.plate + 24 * (ui.size - 1); for (const p of L) { const b = boxes[p.id], w = Math.min(620 * ui.size, Math.ceil(ui.wide(p.name, 24, true)) + 38), x = clamp(b.x + b.w / 2 - w / 2, 96, 1824 - w), from = clamp(b.y - 12 - high, 40, 900); let y = from; for (;;) { const hit = [...keep, ...out].filter(o => x - T.space < o.x + o.w && o.x < x + w + T.space && y - T.space < o.y + o.h && o.y < y + high + T.space); if (!hit.length) break; y = Math.min(...hit.map(o => o.y)) - T.space - high - 1; if (y < 40 || from - y > 260) return null; } out.push({ x, y, w, h: high }); } return out;
}
const broad = ui => Math.min(1000, (grouped(ui) ? 790 : 704) * ui.size);      // the list: with groups it has their names at the left
const line = ui => { const w = Math.min(900, 700 * ui.size); return { x: 1824 - w, y: 894, w, h: 60 }; };
function names(ui, s, boxes) {
  const L = near(s); s.listed = s.listed || ui.style.names === '2' || L.length > T.most; if (!s.listed) {
    const P = line(ui), B = places(ui, L, boxes, [P]); if (B) {
      if (!L.length) { ui.row('nothing', P.x, P.y, P.w, 'Nothing is near', { center: true, off: true }); return; } L.forEach((p, i) => ui.row('name ' + p.id, B[i].x, B[i].y, B[i].w, p.name, { h: B[i].h, center: true, draw: b => { if (b.role !== 'onFocus') ui.plate(b.x, b.y, b.w, b.h); ui.text(p.name, b.x + b.w / 2, b.y + b.h / 2, { role: b.role, heavy: b.heavy, align: 'center', w: b.w - 20 }); } }));
      const i = L.findIndex(p => 'name ' + p.id === ui.level.focus); if (i < 0) return; ui.plate(P.x, P.y, P.w, P.h); let a = P.x + 20, b = P.x + P.w - 20; if (L.length > 1) for (const [q, x] of [['LB', P.x + 12], ['RB', P.x + P.w - 12 - ui.signWidth('RB')]]) { ui.place('button ' + q, x - 6, P.y + 4, ui.signWidth(q) + 12, 52, { aside: true, button: q }); ui.sign(q, x, P.y + 30); } if (L.length > 1) { a += 64; b -= 64; } const say = (L.length > 1 ? `${i + 1} of ${L.length}, ` : '') + about(s, L[i]), r = ui.wide(say, 24) + 24;
      ui.whole(L[i].name, a, P.y + 30, b - a - r, { heavy: true }); ui.text(say, b, P.y + 30, { align: 'right', role: 'quiet' }); return;
    } s.listed = true;
  }
  const w = broad(ui), side = ui.style.names === '2' && s.room && s.room.left, x = side ? 96 : 1824 - w, y = 96, [from, till] = side ? [x + w + 20, 1880] : [40, x - 20], g = grouped(ui), all = shown(ui, s), now = of(ui.run), gutter = g ? 148 * ui.size : 0;
  if (ui.style.names === '2') for (const p of L) if (p !== now) { const b = boxes[p.id], a = b.x + b.w / 2, t = b.y - 16; if (a > from && a < till) ui.paint(c => { c.shadowColor = '#000'; c.shadowBlur = 4; c.fillStyle = ui.role('text'); c.strokeStyle = ui.role('ground'); c.lineWidth = 3; c.beginPath(); c.moveTo(a, t - 9); c.lineTo(a + 9, t); c.lineTo(a, t + 9); c.lineTo(a - 9, t); c.closePath(); c.stroke(); c.fill(); }); }
  ui.panel(x, y, w, 850); ui.text('Nearby', x + 26, y + 44, { size: M.title, heavy: true, role: 'title' }); ui.text(count(L.length, 'thing'), x + w - 26, y + 44, { align: 'right', role: 'quiet' }); let top = y + 84;
  if (!g) { ui.strip(KINDS.map(k => k[0]), s.kind, top, 'LB', 'RB', i => { s.kind = i; }, x + 14, w - 28); top += 72; } const h = y + 850 - 16 - top, at = top; ui.list('near', x + 16 + gutter, top, w - 48 - gutter, h, all.map(p => ({ id: p.id, label: p.name, draw: b => { const say = about(s, p), r = ui.wide(say, 22); ui.full(p.name, b, b.w - r - 54); ui.text(say, b.x + b.w - 18, b.y + b.h / 2, { size: 22, align: 'right', role: b.role === 'onFocus' ? b.role : 'quiet' }); } })), { empty: 'Nothing of this kind is near' });
  if (g && all.length) { const first = ui.run.lists.near ? ui.run.lists.near.top : 0, n = Math.floor((h + 8) / 68); all.forEach((p, i) => { if (i < first || i >= first + n || i > first && all[i - 1].kind === p.kind) return; const yy = at + (i - first) * 68; ui.lines(WORD[p.kind], x + 22, yy + 30 - ui.line(22) / 2, gutter - 14, { size: 22, role: 'quiet', most: 2 }); if (i > first) ui.rule(x + 22, yy - 4, gutter - 20); }); }
  if (now && ui.style.names === '2') { const b = boxes[now.id], W = Math.ceil(ui.wide(now.name, 24, true)) + 36, X = clamp(b.x + b.w / 2 - W / 2, from, till - W); if (X >= from) { ui.plate(X, Math.max(40, b.y - 60 * ui.size), W, 44 * ui.size, { marked: true }); ui.text(now.name, X + W / 2, Math.max(40, b.y - 60 * ui.size) + 22 * ui.size, { heavy: true, align: 'center', role: 'bright' }); } }
}
// The menu beside its target, or what the game tells of it when one looks closely.
function menu(ui, s) {
  const p = s.target, b = s.boxes[p.id]; if (!b) return; const z = ui.size, all = entries(p, steps(s, p)), less = ui.style.menu === '6', E = less ? all.filter(e => !e.off) : all, no = less ? all.filter(e => e.off) : [], W = Math.min(840, Math.max(500 * z, ...all.map(e => ui.wide(e.label, 24, true) + ui.wide(e.right, 24, true) + 76)) + 40), low = no.map(e => `${e.label}: ${e.right}.`).join(' ');
  const text = no.length ? ui.wrap(low, W - 52, 22).length * ui.line(22) + 20 : 0, h = 84 + 34 * (z - 1) + (s.look ? p.lines.length * (ui.line() + 10) + 20 + (p.say ? 60 : 0) : E.length * 68 - 8 + text + 20), right = b.x + b.w + 40 + W < 1840, x = right ? b.x + b.w + 40 : Math.max(80, b.x - 40 - W), y = clamp(b.y + b.h / 2 - h / 2, 40, 950 - h);
  ui.figure(p.looks, s.at[0] + p.x * T.zoom, s.at[1] + p.y * T.zoom, T.zoom * (p.looks === 'man' ? .86 : .8), { tint: p.tint, ring: true }); ui.panel(x, y, W, h); ui.whole(p.name, x + 24, y + 40 + 17 * (z - 1), W - 48, { size: M.title, heavy: true, role: 'title' }); let at = y + 78 + 34 * (z - 1);
  if (s.look) { ui.facts(x + 24, at, W - 48, p.lines.map(([a, v]) => [a, v || ' '])); ui.place('told', x + 10, y + 10, W - 20, 50, { over: true }); return; } E.forEach((e, i) => ui.row('entry ' + e.id, x + 20, at + i * 68, W - 40, e.label, { right: e.right, off: e.off, list: 'entries' })); at += E.length * 68; if (no.length) { ui.rule(x + 24, at + 6, W - 48); ui.lines(low, x + 26, at + 14, W - 52, { size: 22, role: 'quiet' }); }
}

PP.page({
  id: 'nearby', near, title: 'Nearby, and the menu of a target', numbers: T, pictures: { shared: ['world'] }, elements: [['names', 'What is near'], ['list', 'The list'], ['menu', 'The menu of a target']], leans: 'left',
  note: 'New against the game: always the list, with marks in the world (2), groups in place of filters (4), a menu of only what can be done (6). A held on a paper takes and reads it; View held is More, as it is everywhere.',
  steps: [[200, 'up'], [900, 'RB'], [1600, 'RB'], [2300, 'LB'], [3200, 'X'], [4000, 'down'], [5600, 'A'], [6800, 'B'], [7050, 'B'], [7300, 'B'], [7500, { left: [1, -.3] }, 1900], [9700, 'up'], [10400, 'down'], [11000, 'down'], [11600, 'down'], [12600, 'RB'], [13400, 'RB'], [14200, 'RB'], [15000, 'X'], [16000, 'down'], [16600, 'down'], [17800, 'B'], [18300, 'B']],
  help: '<b>Up</b>: what is near; then arrows, <b>Q E LB RB</b> the next, <b>Enter A</b> does it, <b>X</b> all that can be done, <b>Esc B</b> back. Without the names: <b>I J K L</b> or the left stick walk.',
  begin: () => ({ x: 800, y: 760, left: false, open: false, listed: false, kind: 0, target: null, look: false, gone: [], armed: null, boxes: {}, at: null }),
  enter(run, word, s) { s.listed = false; show(run, s, true); const n = near(s)[0]; if (n) run.top.focus = null; },
  draw(ui, s) {
    ui.layer('page', () => {
      const run = ui.run, boxes = s.boxes = draw(ui, s), b = boxes.hero; if (!s.open) ui.place('world', b.x, b.y, Math.max(48, b.w), b.h, { over: true }); else names(ui, s, boxes); if (!run.is('page')) return; const p = of(run);
      ui.prompts(!s.open ? [['Dup', 'Nearby'], ['B', 'Back']] : [['A', p ? act(p) : 'Act', { off: !p }], ...(p && p.paper ? [['A', `Hold: ${act(p).toLowerCase()} and read`, { hold: true, held: ui.held('A') }], ['View', 'Hold: more', { hold: true, held: ui.held('View') }]] : [['X', 'More', { off: !p }]]), ...(s.listed && grouped(ui) ? [['RB', 'Next group']] : []), ['B', 'Back']]);
    });
    ui.layer('target', () => { if (!s.target) return; menu(ui, s); if (!ui.run.is('target')) return; const id = (ui.level.focus || '').slice(6), e = entries(s.target, steps(s, s.target)).find(q => q.id === id); ui.prompts(s.look ? [['B', 'Back']] : [['A', 'Choose', { off: !e || e.off }], ['B', 'Back']]); });
    ui.boxes(s);
  },
  press(run, b, s, again) {
    if (PP.boxes(run, b, s)) return true; if (run.is('target')) { if (b === 'B') { if (s.look) { s.look = false; run.top.focus = 'entry look'; } else run.close(); return true; } if (b === 'A') { choose(run, s); return true; } return !/^(up|down|left|right)$/.test(b); } if (run.layers.length > 1) return false;
    if (!s.open) { if (b === 'up' && !again) { Object.assign(s, { listed: false, kind: 0 }); show(run, s, true); run.top.focus = null; run.top.from = null; } else if (b === 'B' || b === 'View') return false; return true; }
    if (b === 'B') { show(run, s, false); return true; } const L = near(s), i = L.findIndex(q => q === of(run)), p = L[i];
    if (b === 'LB' || b === 'RB') { const by = b === 'RB' ? 1 : -1; if (!s.listed) { if (L.length) run.focus('name ' + L[(i + by + L.length) % L.length].id); } else if (run.choice.list === '4') { const have = ORDER.filter(k => L.some(q => q.kind === k)), at = have.indexOf(p && p.kind), to = have[(at + by + have.length) % have.length]; run.focus('near ' + L.find(q => q.kind === to).id); } else { s.kind = (s.kind + by + KINDS.length) % KINDS.length; run.changed('kind'); } return true; }
    s.armed = null; if (b === 'A') { if (p && p.paper) s.armed = 'A'; else if (p) does(run, s, p, 'act'); return true; } if (b === 'View') { s.armed = p ? 'View' : null; return true; } if (b === 'X') { if (p) more(run, s, p); return true; } return !/^(up|down|left|right)$/.test(b);
  },
  // A on a paper acts when it is let go, since held it reads. View held opens all that can be done, as X does here, and as it does everywhere.
  hold(run, b, s) { const p = of(run); if (s.armed !== b || !run.is('page') || !p) return; s.armed = null; if (b === 'A') does(run, s, p, 'read'); else more(run, s, p); },
  release(run, b, s, { here }) { const p = of(run); if (s.armed !== b) return; s.armed = null; if (b === 'A' && here && p && run.is('page')) does(run, s, p, 'act'); },
  // Down and up go through the list; among the names every direction leads to the nearest one that way, and round at the end.
  next(places2, from, dir, again, run) { return PP.next(places2, from, dir, again) || (/^name/.test(from.id) && !again ? (L => { const i = L.findIndex(p => p.id === from.id), by = dir === 'right' || dir === 'down' ? 1 : -1; return L.length > 1 ? L[(i + by + L.length) % L.length] : null; })([...places2].sort((a, b) => a.x - b.x || a.y - b.y)) : null); },
  sticks(run, { left }, ms, s) { const lean = Math.hypot(...left); if (s.open || !run.is('page') || lean < .2) return false; const q = ms / 1000 * T.walk / lean; s.x = clamp(s.x + left[0] * q, 560, 1400); s.y = clamp(s.y + left[1] * q * .62, 560, 900); if (Math.abs(left[0]) > .1) s.left = left[0] < 0; run.look(); return true; }
});
const more = (run, s, p) => { Object.assign(s, { target: p, look: false }); run.open('target', 'entry act'); };
function choose(run, s) { if (s.look) return; const id = run.focused.slice(6), e = entries(s.target, steps(s, s.target)).find(q => q.id === id); if (!e) return; if (e.off) { run.tell(`${e.label}: ${e.right}`); return; } if (id === 'look') { s.look = true; return; } if (id === 'attack' && s.target.kind === 'person') { PP.ask(run, s, { title: `Attack ${s.target.name}?`, text: 'This one is no foe of yours. Whoever sees it will remember.', yes: 'Attack', no: 'Go on', act: () => { run.close(); does(run, s, s.target, 'attack'); } }); return; } run.close(); does(run, s, s.target, id); }
// What A does goes the way of the play screen: to a page where one stands, else a word says it.
function does(run, s, p, what) {
  // A paper that cannot be taken is not opened either, and the reason is told. One that is read leaves the names as they are, so closing it leads back to them.
  if (p.full && (what === 'act' || what === 'read')) { run.tell(p.full); return; } if (what === 'read') { s.gone = [...s.gone, p.id]; run.read(p.paper, `${p.name} is in your bag`); return; }
  const go = what === 'act' ? p.to && [p.to, p.word] : what === 'pocket' ? ['search', { kind: 'pocket' }] : null; if (go && run.go(...go)) return; show(run, s, false);
  if (what === 'act' && p.kind === 'thing' && !p.lever || what === 'pull') { if (what === 'act') s.gone = [...s.gone, p.id]; run.tell(what === 'act' ? `${p.name} is in your bag` : `${p.name} lies at your feet`); return; }
  run.tell(what === 'act' && p.lock !== undefined ? 'It is locked' : { act: `${act(p)}: ${p.name}`, orders: `An order for ${p.name}`, lock: 'Virgil works on the lock', lockself: 'You work on the lock', trap: 'You work on the trap', attack: p.kind === 'person' ? 'The fight has a scene of its own: Marks of a fight' : 'You strike at it', fromhere: `${act(p)}: ${p.name}`, pocket: `Your hand is in the pocket of ${p.name}` }[what]);
}
})();
