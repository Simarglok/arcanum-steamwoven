/* The scene `map`: the page Map with its two parts, the land and the town. Places, words, buttons and rules are the game's of today (PadLandMapPage, PadTownMapPage, PadMapView, PadMapNotes): points from a list or a cursor, a way of hours, notes of the player's own.
   New here: the map over the whole page, on which the cross goes from mark to mark (2), all of the map at once (LS), the hours to a place before it is chosen, and names written straight on the map (4). */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures, { T, maps, plain } = window.MapLand, clamp = (x, a, b) => Math.max(a, Math.min(b, x));
const POINT = 38, SPOT = 18, SIGN = 28, NAME = 22, CURSOR = 52;
const legs = (from, L) => L.reduce(([sum, at], p) => [sum + Math.max(Math.abs(p.x - at.x), Math.abs(p.y - at.y)) - 1, p], [0, from])[0], hours = (from, L) => Math.max(0, Math.round(legs(from, L))), say = n => n === 1 ? 'about 1 hour' : `about ${n} hours`;      // an hour for each sector of the longer side; the last step of a leg takes none
const here = s => s.on[s.part], map = s => maps[s.part], wide = ui => ui.style.page === '2';
const walks = s => s.part === 1 || s.where === 'road', townless = s => s.part === 1 && s.where === 'road';

// What the list has, and the marks of the map: one id for both.
function rows(s) {
  const m = map(s), q = here(s); if (townless(s)) return [];
  const near = p => q.points.findIndex(o => o.place === p.name); return [
    ...(s.part ? [{ id: 'here', label: 'Where you stand', x: q.hero.x, y: q.hero.y }] : []),
    ...m.places.map(p => ({ id: 'place ' + p.name, label: p.name, right: near(p) >= 0 ? 'on the way' : '', x: p.x, y: p.y, place: p })),
    ...q.notes.map(n => ({ id: 'note ' + n.id, label: n.text, right: n.mine ? 'your note' : 'note', role: 'good', x: n.x, y: n.y, note: n })),
    ...q.points.map((p, i) => ({ id: 'point ' + (i + 1), label: `Point ${i + 1}` + (p.place ? ': ' + p.place : ''), role: 'magick', x: p.x, y: p.y, point: i, note: q.notes.find(n => n.x === p.x && n.y === p.y) }))
  ];
}
const focused = (run, s) => s.cursor && run.focused === 'cursor' ? { id: 'cursor', ...s.cursor } : rows(s).find(r => 'mark ' + r.id === run.focused) || null;

// ---- the part of the picture that is seen. It glides: `to` is where it goes, `from` where it was.
const low = ui => 150 + 110 * (ui.size - 1), box = ui => wide(ui) ? { x: M.left, y: M.top, w: M.inner, h: 738 - low(ui) - 14 } : { x: 700, y: M.top, w: 1124, h: 738 };
const scaleOf = (ui, s, B) => { const m = map(s), all = Math.min(B.w / m.w, B.h / m.h); return wide(ui) && s.whole ? all : wide(ui) ? m.scale * .9 : m.scale; };
function aim(ui, s, B) {      // as far as it must, so the eye keeps its place
  const m = map(s), q = here(s), k = scaleOf(ui, s, B), w = B.w / k, h = B.h / k, fit = (v, size, seen) => size < seen ? (size - seen) / 2 : clamp(v, 0, size - seen), f = focused(ui.run, s), at = s.go || f || (!q.to && q.hero);
  const old = q.to, mid = old && old.k !== k ? { x: old.x + old.w / 2 - w / 2, y: old.y + old.h / 2 - h / 2 } : old; let x = mid ? mid.x : q.hero.x - w / 2, y = mid ? mid.y : q.hero.y - h / 2; const side = Math.min(140 / k, w / 3), head = Math.min(110 / k, h / 3);
  if (s.go) { x = s.go.x - w / 2; y = s.go.y - h / 2; } else if (at) { x = clamp(x, at.x - w + side, at.x - side); y = clamp(y, at.y - h + head, at.y - head); }
  const to = { x: fit(x, m.w, w), y: fit(y, m.h, h), w, h, k }, moved = !old || Math.abs(old.x - to.x) + Math.abs(old.y - to.y) > .5 || old.k !== k; if (moved) { const glides = old && (s.go ? !s.go.seen : !(s.cursor && old.k === k)); if (!s.go || !s.go.seen) q.from = glides ? now(ui, s) : null; q.to = to; if (s.go) s.go.seen = true; if (glides) ui.run.changed('view'); } return now(ui, s);
}
const now = (ui, s) => { const { from, to } = here(s), q = ui.since('view', T.glide); if (!from || q >= 1) return to; const mix = n => from[n] + (to[n] - from[n]) * q, k = mix('k'); return { x: mix('x'), y: mix('y'), k, w: to.w * to.k / k, h: to.h * to.k / k }; };

// ---- the map with its marks. What comes first has the first choice of room; a name that finds none is left out until the focus comes there.
function picture(ui, s) {
  const m = map(s), q = here(s), B = box(ui), V = aim(ui, s, B), run = ui.run, f = focused(run, s), on = (x, y) => [B.x + (x - V.x) * V.k, B.y + (y - V.y) * V.k], fits = (x, y, r) => x - r >= B.x && x + r <= B.x + B.w && y - r >= B.y && y + r <= B.y + B.h, big = wide(ui), c = ui.c;
  const clip = f2 => { if (!ui.dry) { c.save(); c.beginPath(); c.rect(B.x, B.y, B.w, B.h); c.clip(); } f2(); if (!ui.dry) c.restore(); };
  clip(() => {
    ui.paint(() => { c.fillStyle = '#000'; c.fillRect(B.x, B.y, B.w, B.h); const [x, y] = on(0, 0); c.imageSmoothingQuality = 'high'; c.drawImage(ui.art[m.art], x, y, m.w * V.k, m.h * V.k); if (m.dark) { const a = on(m.dark - 110, 0)[0], b = on(m.dark, 0)[0], g = c.createLinearGradient(a, 0, b, 0); g.addColorStop(0, 'rgba(0,0,0,0)'); g.addColorStop(1, '#000'); c.fillStyle = g; c.fillRect(a, B.y, B.x + B.w - a, B.h); } });
    const line = (L, done) => ui.paint(() => { c.lineJoin = c.lineCap = 'round'; for (const [col, w] of [['ground', 10], [done ? 'quiet' : 'accent', 5]]) { c.strokeStyle = ui.role(col); c.globalAlpha = done && col === 'ground' ? .5 : .95; c.lineWidth = w; c.beginPath(); L.forEach(p => c.lineTo(...on(p.x, p.y))); c.stroke(); } });
    if (s.go) { line([...s.go.past, s.go], true); line([s.go, ...q.points]); } else if (q.points.length) line([q.hero, ...q.points]);
  });
  const R = rows(s).filter(r => !(big && r.point === undefined && q.points.some(p => p.x === r.x && p.y === r.y))), at = id => f && f.id === id, marks = [], over = [], names = []; const mark = (r, x, y, d) => { const hit = Math.max(44, d), a = { over: true, list: big ? 'marks' : undefined, aside: !big || !!s.go }, seen = fits(x, y, d / 2); if (big || seen) ui.place((big ? 'mark ' : 'on the map ') + r.id, x - hit / 2, y - hit / 2, hit, hit, { ...a, hidden: !seen, press: big ? undefined : () => { s.cursor = null; run.focus('mark ' + r.id); act(run, s, 'A'); } }); return seen; };
  for (const r of [...R].sort((a, b) => (b.id === (f && f.id)) - (a.id === (f && f.id)))) {
    const [x, y] = on(r.x, r.y); if (r.id === 'here') { mark(r, x, y - 20, 44); continue; } const d = r.point !== undefined ? POINT : r.note ? SIGN : SPOT; if (!mark(r, x, y, d)) continue; if (r.point !== undefined) { over.push([r, x, y, d]); const name = q.points[r.point].place || r.note && r.note.text; if (big && name) names.push([{ ...r, label: name }, x, y, d]); } else { marks.push([r, x, y, d]); names.push([r, x, y, d]); }
  }
  const hero = s.go || q.hero, [hx, hy] = on(hero.x, hero.y), busy = [...over.map(([, x, y, d]) => [x - d / 2, y - d / 2, d, d]), [hx - 15, hy - 32, 30, 32]], way2 = [s.go || q.hero, ...q.points].flatMap((p, i, W) => i ? Array.from({ length: 40 }, (_, j) => { const [a, b] = on(W[i - 1].x + (p.x - W[i - 1].x) * j / 40, W[i - 1].y + (p.y - W[i - 1].y) * j / 40); return [a - 4, b - 4, 8, 8]; }) : []), taken = [], cross = (a, b) => a[0] < b[0] + b[2] && b[0] < a[0] + a[2] && a[1] < b[1] + b[3] && b[1] < a[1] + a[3], plates = [];
  for (const [r, x, y, d] of names) {
    const chosen = at(r.id), z = ui.size, own = r.point, pad = ui.style.names === '3' ? 14 : 4, line = ui.line(NAME) * .84, most = Math.min(420 * z, B.w / 2), L = chosen ? ui.wrap(r.label, most - 2 * pad, NAME, true) : [ui.short(r.label, most - 2 * pad, NAME)], w = Math.ceil(Math.max(...L.map(l => ui.wide(l, NAME, chosen)))) + 2 * pad, h = L.length * line + 8, by = Math.max(SPOT, d / 2 + 6);
    const spots = [[x + by, y - h / 2], [x - by - w, y - h / 2], ...[x - w / 2, clamp(x - by, B.x, B.x + B.w - w), clamp(x + by - w, B.x, B.x + B.w - w)].flatMap(a => [[a, y + d / 2 + 6], [a, y - d / 2 - 6 - h]])].map(([a, b]) => [a, b, w, h]).filter(b => b[0] >= B.x + 4 && b[0] + w <= B.x + B.w - 4 && b[1] >= B.y + 4 && b[1] + h <= B.y + B.h - 4 && !taken.some(o => cross(o, b)));
    const apart = (b, a, e) => Math.hypot(Math.max(b[0] - a, 0, a - b[0] - b[2]), Math.max(b[1] - e, 0, e - b[1] - b[3])), other = [...marks, ...over].filter(k => k[0] !== r && Math.hypot(k[1] - x, k[2] - y) > 4);      // a name that is nearer to another mark would be taken for that one's
    const open = spots.filter(b => !other.some(k => apart(b, k[1], k[2]) < apart(b, x, y) + 22) && ![...busy.filter((o, i) => i !== own), ...marks.filter(k => k[0] !== r).map(([, a, e, q2]) => [a - q2 / 2, e - q2 / 2, q2, q2])].some(o => cross(o, b))), free = open.find(b => !way2.some(o => cross(o, b))) || open[0] || (chosen ? spots[0] : null); if (free) { taken.push(free); plates.push([r, free, L, chosen, line, pad]); }
  }
  s.named = plates.map(([r, b, , chosen]) => ({ id: r.id, box: b, chosen })); s.marked = [...marks, ...over].map(([r, x, y]) => ({ id: r.id, x, y }));      // for the check
  clip(() => {
    for (const [r, x, y, d] of marks) ui.paint(() => { const here2 = at(r.id); c.shadowColor = '#000'; c.shadowBlur = 5; c.fillStyle = ui.role(here2 ? 'accent' : 'ground'); c.strokeStyle = ui.role(here2 ? 'bright' : 'frame'); c.lineWidth = 3; c.beginPath(); c.arc(x, y, d / 2, 0, 7); c.fill(); c.stroke(); if (r.note) { c.shadowBlur = 0; const z = ui.size; ui.size = 1; ui.text(r.note.mine ? '!' : '?', x, y, { size: NAME, heavy: true, align: 'center', role: here2 ? 'ink' : 'good' }); ui.size = z; } else if (!here2) { c.shadowBlur = 0; c.fillStyle = ui.role('text'); c.beginPath(); c.arc(x, y, 3, 0, 7); c.fill(); } });
    for (const [r, [x, y, w, h], L, chosen, line, pad] of plates) { if (ui.style.names === '3') ui.plate(x, y, w, h, { marked: chosen }); else ui.shade(x, y, w, h, m.edge); L.forEach((l, i) => ui.style.names === '3' ? ui.text(l, x + w / 2, y + 4 + line * (i + .5), { size: NAME, heavy: chosen, align: 'center', role: chosen ? 'bright' : 'text' }) : ui.inked(l, x + pad, y + 4 + line * (i + .5), { size: NAME, heavy: chosen || m.ink === 'ink', ink: m.ink, edge: m.edge })); }
    for (const [r, x, y, d] of over) ui.paint(() => { const here2 = at(r.id); c.shadowColor = '#000'; c.shadowBlur = 5; c.fillStyle = ui.role(here2 ? 'accent' : 'ground'); c.strokeStyle = ui.role('accent'); c.lineWidth = 2.5; c.beginPath(); c.arc(x, y, d / 2 - 2, 0, 7); c.fill(); c.stroke(); c.shadowBlur = 0; const z = ui.size; ui.size = 1; ui.text(r.point + 1, x, y, { size: NAME, heavy: true, align: 'center', role: here2 ? 'ink' : 'text' }); ui.size = z; });
    const stands = (x, y, k, role) => ui.paint(() => { c.shadowColor = '#000'; c.shadowBlur = 6; c.fillStyle = ui.role(role); c.strokeStyle = ui.role('ground'); c.lineWidth = 2; c.beginPath(); c.moveTo(x - 15 * k, y - 32 * k); c.lineTo(x + 15 * k, y - 32 * k); c.lineTo(x, y); c.closePath(); c.fill(); c.stroke(); });
    if (!s.go) for (const [a, b] of m.party || []) stands(...on(a, b), .7, 'quiet'); stands(hx, hy, 1, 'bright');
    // what the cross or the stick points at: brackets round a mark, a cross at a free place
    if (f && !s.go && (big || s.cursor)) { const [x, y] = on(f.x, f.y), free = f.id === 'cursor', d = (free ? CURSOR : f.point !== undefined ? 58 : 48) / 2 * (1 + .35 * (1 - ui.arrival())); ui.paint(() => { c.lineCap = 'round'; for (const [col, w] of [['ground', 7], ['bright', 3]]) { c.strokeStyle = ui.role(col); c.lineWidth = w; c.beginPath(); if (free) { c.arc(x, y, d * .62, 0, 7); for (const [a, b] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) { c.moveTo(x + a * d * .4, y + b * d * .4); c.lineTo(x + a * d, y + b * d); } } else for (const [a, b] of [[1, 1], [-1, 1], [1, -1], [-1, -1]]) { c.moveTo(x + a * d, y + b * d * .45); c.lineTo(x + a * d, y + b * d); c.lineTo(x + a * d * .45, y + b * d); } c.stroke(); } }); }
  });
  if (s.cursor) { const [x, y] = on(s.cursor.x, s.cursor.y); ui.place('cursor', clamp(x - 26, B.x, B.x + B.w - 52), clamp(y - 26, B.y, B.y + B.h - 52), 52, 52, { over: true, list: big ? 'marks' : undefined }); } if (s.go) ui.place('way', hx - 26, clamp(hy - 40, B.y, B.y + B.h - 52), 52, 52, { over: true });
  ui.dress('hover', B.x, B.y, B.w, B.h); if (run.is('page') && !s.go && walks(s)) s.touch = (a, b) => a >= B.x && a < B.x + B.w && b >= B.y && b < B.y + B.h ? onMap(m, { x: V.x + (a - B.x) / V.k, y: V.y + (b - B.y) / V.k }) : null; else s.touch = null;
}
const onMap = (m, p) => p.x >= 0 && p.x < m.w && p.y >= 0 && p.y < m.h ? p : null;      // beside a map that is seen whole lies nothing
function way(s) {      // how much of the way is planned, and what it takes
  const q = here(s), n = q.points.length; if (s.go) return ['On the way', say(hours(s.go, q.points)) + ' to go']; if (!walks(s)) return ['No journey starts from here', 'You can only look at the map'];
  return [`${n} of ${map(s).most} points`, !n ? 'No way chosen yet' : s.part ? 'You walk it yourself' : say(hours(q.hero, q.points))];
}
const from = s => here(s).points[here(s).points.length - 1] || here(s).hero;

PP.page({
  id: 'map', title: 'Map', tab: true, numbers: T, pictures: { game: ['land', 'town'] }, plain, elements: [['page', 'The page'], ['names', 'Names']], situations: { road: 'On the road', town: 'In a town' }, formerly: { 5: 'road', 6: 'town' },
  note: 'New against the game: the map over the whole page, the cross from mark to mark, all of it at once on LS, the hours to a place before it is chosen (2), names on the map without a plate (4).',
  steps: [[700, 'down'], [1300, 'down'], [1900, 'down'], [2500, 'A'], [3100, 'down'], [3700, 'down'], [4300, 'A'], [4800, 'X'], [5300, { left: [.8, -.7] }, 700], [6300, 'A'], [7400, 'RS'], [8000, 'A'], [8400, 'B'], [9000, 'Y'], [12600, 'RT'], [13500, 'down'], [14300, 'down']],
  begin: () => ({ part: 0, where: null, cursor: null, back: null, go: null, whole: false, on: maps.map(m => ({ hero: { x: m.hero[0], y: m.hero[1] }, points: [], notes: m.notes.map(n => ({ ...n })), to: null, from: null })) }),
  draw(ui, s) {
    if (s.where !== ui.style.situation) { const first = s.where === null; s.where = ui.style.situation; if (!s.go) { s.part = s.where === 'town' ? 1 : 0; s.cursor = null; } if (!first) s.on.forEach(q => q.to = null); }
    ui.layer('page', () => {
      const run = ui.run, big = wide(ui), m = map(s), q = here(s); ui.page(); ui.tabs('map'); ui.parts(maps.map(p => p.title), s.part, i => { if (i !== s.part) turn(run, s, i); });
      const none = townless(s), W = { x: 96, w: 540, h: 110 + 62 * (ui.size - 1) }, R = rows(s), nearest = s.part ? 'here' : 'place Black Root';
      if (!ui.level.focus && !s.go) { const L = run.top; L.focus = 'mark ' + nearest; ui.level.focus = L.focus; } if (s.cursor && ui.level.focus !== 'cursor') s.cursor = null;
      if (none) { ui.list('mark', 96, M.top, 540, 120, [], { empty: 'There is no map of a town here' }); const B = { x: 700, y: M.top, w: 1124, h: 738 }; ui.panel(B.x, B.y, B.w, B.h); ui.lines('You are on the road. The map of a town is there when you stand in one.', B.x + 180, B.y + 330, B.w - 360, { size: 28, align: 'left', role: 'quiet' }); }
      else ui.slide('part', s.by || 1, () => {
        picture(ui, s);
        if (!big) { ui.list('mark', W.x, M.top, W.w, 738 - W.h - 18, R.map(r => ({ id: r.id, label: r.label, aside: !!s.cursor || !!s.go, draw: b => { const w = r.right ? ui.wide(r.right, 24, b.heavy) + 24 : 0, ink = b.role === 'onFocus' ? b.role : r.role || b.role; ui.full(r.label, b, b.w - w - 36, ink); if (w) ui.text(r.right, b.x + b.w - 18, b.y + b.h / 2, { role: b.role === 'onFocus' ? b.role : 'quiet', align: 'right', heavy: b.heavy }); } })));
          const [a, b] = way(s), y = M.top + 738 - W.h; ui.plate(W.x, y, W.w, W.h); ui.whole(a, W.x + 18, y + W.h * .32, W.w - 36, { size: 26 }); ui.whole(b, W.x + 18, y + W.h * .7, W.w - 36, { role: 'quiet' }); }
        else card(ui, s, focused(run, s));
      });
      if (s.go) for (const p of ui.places) p.press = undefined;      // on the way only B does something, for a finger too
      if (!run.is('page')) return; const f = focused(run, s), pts = q.points.length, go = s.part ? 'Walk there' : 'Travel', over = s.cursor && under(s, s.cursor); if (s.go) { ui.prompts([['B', 'Stop here']]); return; } if (none) { ui.prompts([['B', 'Back']]); return; }
      const note = big || f && (f.note || over) ? 'Note' : 'Write a note', set = f && f.point !== undefined ? 'Take back' : 'Set a point', can = walks(s) || f && f.point !== undefined;
      ui.prompts(big ? [['A', set, { off: !can }], ...(f && f.point !== undefined ? [] : [['X', pts ? `Take back ${chosen(s) + 1}` : 'Take back', { off: !pts }]]), ['Y', go, { off: !pts }], ['LS', s.whole ? 'Nearer' : 'Whole map'], ['RS', note], ['B', 'Back']]
        : s.cursor ? [['A', 'Set a point', { off: !walks(s) }], ['X', pts ? `Take back point ${chosen(s) + 1}` : 'Take back', { off: !pts }], ['Y', go, { off: !pts }], ['RS', note], ['B', 'To the list']]
          : [['A', set, { off: !can }], ['X', s.part || !walks(s) ? 'Cursor' : 'Free point'], ['Y', go, { off: !pts }], ['RS', 'Note', { off: !(f && f.note) }], ['B', 'Back']]);
    });
    ui.boxes(s); ui.typing(s);
  },
  // Over the whole page the cross goes from mark to mark, to what lies most in its direction.
  next(places, at, dir, again, run) { if (!at || at.list !== 'marks') return PP.next(places, at, dir, again); const [dx, dy] = { left: [-1, 0], right: [1, 0], up: [0, -1], down: [0, 1] }[dir]; let best = null, low2 = Infinity; for (const p of places) { if (p.id === at.id || p.id === 'cursor') continue; const x = p.x + p.w / 2 - at.x - at.w / 2, y = p.y + p.h / 2 - at.y - at.h / 2, ahead = x * dx + y * dy, side = Math.abs(x * dy) + Math.abs(y * dx), score = Math.hypot(ahead, side) * (1 + 2 * (side / (ahead + .01)) ** 2); if (ahead > 2 && side < ahead * 3 && score < low2) { low2 = score; best = p; } } return best; },
  press(run, b, s, again) {
    if (PP.typed(run, b, s) || PP.boxes(run, b, s)) return true; if (run.layers.length > 1) return false; const big = run.choice.page === '2';
    if (s.go) { if (b === 'B') { stop(run, s, false); return true; } return true; }
    if (b === 'LT' || b === 'RT') { turn(run, s, 1 - s.part); return true; } if (/^(LB|RB|View|Menu)$/.test(b)) return false; if (townless(s)) return b !== 'B';
    const step = { left: [-1, 0], right: [1, 0], up: [0, -1], down: [0, 1] }[b]; if (step) { if (!s.cursor || big) return false; shift(run, s, step[0] * T.step, step[1] * T.step); return true; }
    if (b === 'B') { if (!s.cursor || big) return false; s.cursor = null; run.focus(s.back || 'mark here', true); return true; } if (b === 'LS') { if (big) s.whole = !s.whole; return true; }
    if (b === 'X' && !big && !s.cursor) { const f = focused(run, s) || here(s).hero; s.back = run.focused; s.cursor = { x: f.x, y: f.y }; run.focus('cursor', true); return true; }
    act(run, s, b); return true;
  },
  hold: (run, b, s) => PP.typedHeld(run, b, s),
  touch(run, x, y, s) { const p = run.is('page') && s.touch && s.touch(x, y); if (p) add(run, s, p); },
  sticks(run, { left }, ms, s) {
    if (s.go) { ride(run, s, ms); run.look(); return true; } if (!run.is('page') || townless(s)) return false; const big = run.choice.page === '2', lean = Math.min(1, Math.hypot(...left));
    if (lean <= T.still) { if (big && s.cursor && s.moved) { const r = at2(s, s.cursor); s.moved = false; if (r) { s.cursor = null; run.focus('mark ' + r.id); run.look(); } } return !!s.cursor; } if (!big && !s.cursor) return false;
    if (!s.cursor) { const f = focused(run, s) || here(s).hero; s.cursor = { x: f.x, y: f.y }; run.focus('cursor', true); } const v = T.speed * ms / 1000 * (lean - T.still) / (1 - T.still) / lean; s.moved = true; shift(run, s, left[0] * v, left[1] * v); run.look(); return true;
  }
});
const shift = (run, s, x, y) => { const m = map(s), k = here(s).to.k; s.cursor = { x: clamp(s.cursor.x + x / k, 1, m.w - 1), y: clamp(s.cursor.y + y / k, 0, m.h - 1) }; }, at2 = (s, p, r = 24) => { const k = here(s).to.k; return rows(s).filter(q => q.id !== 'here' && Math.hypot(q.x - p.x, q.y - p.y) * k < r).sort((a, b) => Math.hypot(a.x - p.x, a.y - p.y) - Math.hypot(b.x - p.x, b.y - p.y))[0] || null; }, under = (s, p) => { const r = at2(s, p, 20); return r && r.note || null; };
// A point under the cursor, the last of them first, else the last one: also where a place lies under the point.
const chosen = s => { const L = here(s).points, r = POINT / 2 / here(s).to.k, i = s.cursor ? L.findLastIndex(p => Math.abs(p.x - s.cursor.x) <= r && Math.abs(p.y - s.cursor.y) <= r) : -1; return i < 0 ? L.length - 1 : i; };
function turn(run, s, to) { s.by = to > s.part ? 1 : -1; s.part = to; s.cursor = null; s.whole = false; run.top.focus = null; run.top.from = null; run.changed('part'); }
function add(run, s, p) { const q = here(s), m = map(s); if (!walks(s)) { run.tell('No journey starts from here'); return; } if (q.points.length >= m.most) { run.tell(`No more than ${m.most} points`); return; } if (p.place && p.place.far) { run.tell('No way leads there'); return; } const last = from(s); if (Math.hypot(last.x - p.x, last.y - p.y) < 2) { run.tell(q.points.length ? 'A point stands here already' : 'You stand here'); return; } q.points.push({ x: Math.round(p.x), y: Math.round(p.y), place: p.place ? p.place.name : null }); run.changed('point'); }
function act(run, s, b) {
  const q = here(s), f = focused(run, s); if (!f) return;
  if (b === 'A') { if (f.point !== undefined) q.points.splice(f.point, 1); else add(run, s, f); }
  else if (b === 'X') { if (q.points.length) q.points.splice(run.choice.page === '2' && f.point !== undefined ? f.point : chosen(s), 1); }
  else if (b === 'Y') { if (!q.points.length) return; if (s.part) { run.leave({ say: `You walk to point ${q.points.length}` }); return; } s.back = run.focused; s.cursor = null; s.go = { ...q.hero, past: [{ ...q.hero }], done: 0 }; run.focus('way', true); }
  else if (b === 'RS') note(run, s, f);
}
function note(run, s, f) {
  const q = here(s), n = f.note || s.cursor && under(s, f); if (n && !n.mine) { run.tell('This note is not yours'); return; } if (!n && run.choice.page === '1' && !s.cursor) return;
  const write = old => PP.type(run, s, { title: 'Note on the map', most: 49, text: old ? old.text : '', act: text => { if (old) { if (text) old.text = text; else q.notes.splice(q.notes.indexOf(old), 1); } else if (text) q.notes.push({ id: 100 + (s.made = (s.made || 0) + 1), x: f.x, y: f.y, text, mine: true }); } });
  if (n) PP.more(run, s, 'The note', [['Change the text', '', () => write(n)], ['Remove the note', '', () => { q.notes.splice(q.notes.indexOf(n), 1); }]]); else write(null);
}
// The party goes an hour for each sector; the points it has passed leave the way.
function ride(run, s, ms) { const q = here(s), g = s.go; let left = T.hours * ms / 1000; while (left > 0 && q.points.length) { const p = q.points[0], d = Math.max(Math.abs(p.x - g.x), Math.abs(p.y - g.y)); if (d <= left) { left -= d; g.past.push({ ...p }); g.x = p.x; g.y = p.y; q.points.shift(); g.last = p; } else { g.x += (p.x - g.x) * left / d; g.y += (p.y - g.y) * left / d; g.done += left; left = 0; } } if (!q.points.length) stop(run, s, true); }
const closest = s => { const h = here(s).hero; return rows(s).filter(r => r.place || r.note).reduce((a, b) => Math.hypot(b.x - h.x, b.y - h.y) < Math.hypot(a.x - h.x, a.y - h.y) ? b : a).id; };
function stop(run, s, end) { const q = here(s), g = s.go; q.hero = { x: g.x, y: g.y }; s.go = null; const to = end && g.last && g.last.place; run.focus(to ? 'mark place ' + to : s.back && s.back !== 'cursor' && !/point/.test(s.back) ? s.back : 'mark ' + closest(s), true); run.tell(to ? `You have reached ${to}` : end ? 'You are there' : 'You stop here'); }
// Under the map: what is pointed at, and the way.
function card(ui, s, f) {
  const h = low(ui), y = M.top + 738 - h, q = here(s), w = 1160, x = M.left; ui.plate(x, y, w, h); ui.plate(x + w + 14, y, M.inner - w - 14, h); const [a, b] = way(s), X = x + w + 36, W = M.inner - w - 58; ui.whole(a, X, y + h * .32, W, { size: 26 }); ui.whole(b, X, y + h * .68, W, { role: 'quiet' });
  const next = s.go && q.points[0]; const title = next ? 'To ' + (next.place || 'a free place') : !f ? 'On the way' : f.id === 'cursor' ? 'A free place' : f.id === 'here' ? 'Where you stand' : f.label, n = f && walks(s) && !s.part && !(f.place && f.place.far) && f.point === undefined ? hours(from(s), [f]) : 0, right = next && q.points.length > 1 ? say(hours(s.go, [next])) : n > 0 ? `${n} hour${n === 1 ? '' : 's'} from ${q.points.length ? 'point ' + q.points.length : 'here'}` : '', r = right ? ui.wide(right, 24) + 30 : 0;
  ui.fitted(h - 24, () => { let e = y + 14; ui.text(title, x + 22, e + ui.line(28) / 2, { size: 28, heavy: true, role: 'title', w: w - 44 - r }); if (right) ui.text(right, x + w - 22, e + ui.line(28) / 2, { align: 'right', role: 'quiet' }); e += ui.line(28); const t = next ? (q.points.length === 1 ? 'The last point of your way' : `Then ${q.points[1].place || 'a free place'}` + (q.points.length > 2 ? `, and ${q.points.length - 2} more` : '')) : !f ? '' : f.place ? f.place.say + (f.place.far ? ' No way leads there.' : '') : f.note ? (f.note.mine ? 'Your note' : 'A note of the town') : f.point !== undefined ? 'A point of your way' : f.id === 'cursor' ? 'The cross leads back to the marks' : ''; return ui.lines(t, x + 22, e, w - 44, { role: 'quiet', most: 2 }) - y - 10; });
}
})();
