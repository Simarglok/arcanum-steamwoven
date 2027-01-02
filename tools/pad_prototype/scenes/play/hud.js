/* The scene `play`, part 2: what stands over the world, at the places of the game (PadHud, PadSlots, PadTargetPlate): values and companions below at the left, messages above them at the top, the clock and what holds now at the right above, the slots under the thumb, the way to the next level along the edge. */
(() => {
'use strict';
const PP = window.PadPrototype, { T, people } = window.PlayWorld, { place } = PP.ground, M = PP.measures, LEFT = M.left, clamp = (x, a, b) => Math.max(a, Math.min(b, x));
const BUTTONS = ['X', 'Y', 'RB', 'RT', 'X', 'Y', 'RB', 'RT', 'A', 'B'], SPOTS = [[0, 1], [1, 0], [0, 0], [2, 0], [0, 1], [1, 0], [0, 0], [2, 0], [1, 1], [2, 1]];

// A plate as wide as its words; gives back its width. from: its left edge, or its right edge with right: true
function label(ui, s, x, y, h, { size = 22, right = false, heavy = false, role = 'text' } = {}) { const w = Math.ceil(ui.wide(s, size, heavy)) + 32; if (right) x -= w; ui.plate(x, y, w, h); ui.text(s, x + w / 2, y + h / 2, { size, heavy, align: 'center', role }); return w; }

function values(ui, s) {
  const z = ui.size, add = 22 * (z - 1), W = 280 * z, H = 40 + add; let y = 1026 - H; const vital = (word, now, most, role) => { ui.plate(LEFT, y, W, H); ui.text(word, LEFT + 12, y + 15 + add / 2, { size: 22 }); ui.text(`${now} of ${most}`, LEFT + W - 12, y + 15 + add / 2, { size: 22, align: 'right' }); ui.bar(LEFT + 12, y + 29 + add, W - 24, now / most, role, 7); y -= H + 8; };
  vital('Fatigue', s.fatigue, PP.hero.fatigue.most, 'fatigue'); vital('Health', s.health, PP.hero.health.most, 'health'); let right = LEFT + W;
  if (s.spells.list.length) { const q = ui.wide(PP.active.cost(s), 22, true) + 28; ui.plate(right + 6, 1026 - H, q, H); ui.activeCost(s, right + 6 + q / 2, 1026 - H / 2, { align: 'center' }); right += 6 + q; }      // what the active spells cost, beside the number they take it from
  y += H; ui.actives(s, LEFT, y); y -= ui.activeHigh(s); const plate = Math.max(40, 22 * z + 14); y += 8 - 6 - plate; label(ui, 'Gold 360', LEFT, y, plate);
  const w = 104 * z, h = 88 + 2 * add, t = y - 6 - h, mid = LEFT + w / 2; ui.plate(LEFT, t, w, h); ui.text('Virgil', mid, t + 17 + add / 2, { size: 22, align: 'center', w: w - 10 }); ui.text('18/34', mid, t + 45 + add * 1.5, { size: 22, align: 'center' }); ui.bar(LEFT + 8, t + 62 + 2 * add, w - 16, 18 / 34, 'health', 9); ui.bar(LEFT + 8, t + 75 + 2 * add, w - 16, .8, 'fatigue', 6); return { top: t, right };      // where the companions begin, and how far what stands beside the prompts reaches
}
function signs(ui, s) {
  const z = ui.size, R = T.right, plate = Math.max(40, 22 * z + 14), head = Math.max(48, 24 * z + 16); let y = 54; const w = label(ui, '15:00, day \u00b7 1/1/1885', R, y, head, { size: 24, right: true }); label(ui, 'Fate 2', R - w - 6, y, head, { size: 24, right: true }); y += head + 6;
  const now = [s.fights && 'Combat', s.prowls && 'Prowling'].filter(Boolean); if (now.length) { let x = R; for (const n of now) x -= label(ui, n, x, y, plate, { right: true }) + 6; y += plate + 6; } label(ui, 'New: bag, map', R, y, plate, { right: true });
  let top = 54; for (const m of [...s.messages, ...(ui.run.said ? [ui.run.said.text] : [])].slice(s.six ? -1 : -3)) { const width = Math.min(470 * z, 700), lines = ui.wrap(m, width - 32, 24).length, high = lines * ui.line(24) + 16; ui.plate(LEFT, top, width, high); ui.lines(m, LEFT + 16, top + 8, width - 32, { size: 24 }); top += high + 6; }
}
function slots(ui, s, top) {      // top: where the companions begin; what LT shows at the left stands over them
  const small = ui.style.slots === '2', far = s.six, h = small ? T.tile : ui.slotHeight(), gap = small ? 44 : 20, step = small ? T.tileStep : T.column, w = small ? T.tile : 276, drop = 14, x0 = T.right - 2 * step - w, y0 = T.low - 2 * h - gap - drop, from = far ? 4 : 0, to = far ? 10 : 4;
  for (let i = from; i < to; i++) { const [a, r] = SPOTS[i], b = s.slots[i]; ui.slot(null, x0 + a * step, y0 + r * (h + gap) + (a === 1 ? drop : 0), BUTTONS[i], b, { h, w, small, far }); }
  const say = far ? s.keeps ? 'Again closes' : 'Open while held' : small ? '' : 'Six more', q = say ? Math.ceil(ui.wide(say, 22)) + 20 : 0, wide = ui.signWidth('LT') + 16 + q, tx = small && !far ? x0 + step * 2 + (w - wide) / 2 : x0, ty = small ? far ? y0 - 104 : y0 + h + gap + drop + 20 : y0 - 62; ui.place('six', tx, ty, wide, 48, { aside: true, button: 'LT' }); ui.plate(tx, ty, wide, 48); ui.sign('LT', tx + 8, ty + 24); if (say) ui.text(say, tx + 8 + ui.signWidth('LT') + 12, ty + 24, { size: 22 });
  if (!far) return; const y = Math.min(560, 720 - h - (ui.size - 1) * 200, top - 8 - 48 - 12 - h), over = small ? 44 : 0, next = small ? step : T.last, again = (thing, name) => ({ thing, name, note: 'once more', count: (s.slots.find(b => b && b.thing === thing) || {}).count }), last = [['Dleft', again('salve', 'Healing Salve'), 0], ['Dright', again('scroll', 'Scroll of Unlocking'), 1]];
  for (const [b, slot, a] of last) { const x = LEFT + a * next; ui.place('last ' + b, x, y, w, h, { aside: true, button: b.slice(1) }); drawLast(ui, x, y, h, b, slot, small); }
  for (const [b, word, at] of [['Dup', 'Nearby', y - 60 - over], ['Ddown', 'Companions', y + h + 12]]) { const wide = 64 + ui.wide(word, 22) + 8, x = Math.max(LEFT, LEFT + (next + w - wide) / 2); ui.place('way ' + b, x, at, wide, 48, { aside: true, button: b.slice(1) }); ui.plate(x, at, wide, 48); ui.sign(b, x + 6, at + 24); ui.text(word, x + 54, at + 24, { size: 22 }); }
}
function drawLast(ui, x, y, h, b, slot, small) { const keep = ui.places; ui.places = []; ui.slot(null, x, y, b, slot, { h, small }); ui.places = keep; }

// The name, what A does, and the lines the game tells of it. Over the target, or in its one place below.
function target(ui, s, id) {      // gives back where it stands
  const p = people[id], word = s.fights && p.living ? 'Attack' : p.act, size = 24, [px, py, k] = place(s, p.x, p.y), z = ui.size, row = Math.max(48, 24 * z + 16), pitch = 34 * z;
  const reads = p.paper ? 'Hold: take and read' : '', more = reads ? 48 : 0, act = ui.signWidth('A') + 24 + ui.wide(word, 22), name = ui.wide(p.name, size, true) + 32, inner = Math.max(...p.lines.map(([a, b]) => ui.wide(a, 22) + (b ? ui.wide(b, 22) + 24 : 0)), reads ? ui.signWidth('A') + 10 + ui.wide(reads, 22) : 0) + 28; let W = Math.max(name + act + 8, inner), H = row + 8 + p.lines.length * pitch + 12 + more, x, y, top;
  if (ui.style.target === '4') { const left = LEFT + 280 * z + 20, room = T.right - 2 * T.column - 276 - 20 - left; W = Math.min(room, Math.max(W, 420)); x = ui.style.slots === '2' ? 960 - W / 2 : left + (room - W) / 2; if (x < left) x = left; H = row + p.lines.length * pitch + 22 + more; top = y = (ui.activeHigh(s) ? 1026 - 2 * (40 + 22 * (z - 1)) - 8 - ui.activeHigh(s) - 8 : T.low) - H; ui.plate(x, y, W, H); ui.text(p.name, x + 16, y + 8 + row / 2, { size, heavy: true, w: W - act - 32 }); ui.sign('A', x + W - act, y + 8 + row / 2); ui.text(word, x + W - 14, y + 8 + row / 2, { size: 22, align: 'right' }); ui.rule(x + 14, y + row + 8, W - 28); y += row + 10; }
  else { x = clamp(px - W / 2, LEFT, T.right - W); y = py - p.h * k - 22 - H; y = Math.max(60, y); if (y < 60 + 4 * (22 * z + 20)) x = Math.max(LEFT + Math.min(470 * z, 700) + 8, Math.min(x, T.right - 400 * z - W - 8)); top = y;      // beside the clock and the messages, not over them
     const head = x + (W - name - act - 8) / 2; ui.plate(head, y, name, row); ui.text(p.name, head + name / 2, y + row / 2, { size, heavy: true, align: 'center' }); ui.plate(head + name + 8, y, act, row); ui.sign('A', head + name + 14, y + row / 2); ui.text(word, head + name + act - 4, y + row / 2, { size: 22, align: 'right' }); x += (W - inner) / 2; W = inner; y += row + 8; ui.plate(x, y, W, p.lines.length * pitch + 12 + more); y += 6; }
  p.lines.forEach(([a, b], i) => { ui.text(a, x + 14, y + pitch * (i + .5), { size: 22, role: 'quiet' }); if (b) ui.text(b, x + W - 14, y + pitch * (i + .5), { size: 22, align: 'right' }); });
  if (reads) { const m = y + pitch * p.lines.length + more / 2 - 2; if (ui.held('A') > 0) ui.part('held', x + 6, m - 23, Math.max(30, (W - 12) * ui.held('A')), 46); ui.sign('A', x + 10, m); ui.text(reads, x + 10 + ui.signWidth('A') + 10, m, { size: 22 }); }
}
/* A paper that came in a talk or from a script: its name and the button that reads it, for a while. It looks for a free place beside everything in `taken`, [x, y, w, h] each, the nearest to its own; it stays where it is as long as that is free, and is not shown while there is none. */
function given(ui, s, taken) {
  const G = T.given, now = ui.run.now, z = ui.size; if (!s.given || now >= s.given.until) return; const name = PP.things[s.given.thing].name, say = 'Hold: read', W = Math.ceil(Math.max(ui.wide(name, 24, true), ui.wide('You received a paper', 22), ui.signWidth('Menu') + 10 + ui.wide(say, 22))) + 32, H = Math.round(70 * z) + 58, clear = (x, y, space) => x >= M.left && x + W <= T.right && y >= G.from && y + H <= G.to && taken.every(([a, b, w, h]) => x + W + space <= a || a + w + space <= x || y + H + space <= b || b + h + space <= y);
  let at = s.given.at; if (!at || !clear(...at, 2)) { at = null; let low = Infinity; for (let y = G.from; y + H <= G.to; y += G.step) for (let x = G.x - W / 2 - 40 * G.step; x + W <= T.right; x += G.step) { const d = Math.hypot(x + W / 2 - G.x, (y - G.y) * 1.5); if (d < low && clear(x, y, G.space)) { low = d; at = [x, y]; } } s.given.at = at; } if (!at) return;
  const [x, y] = at, left = s.given.until - now, old = G.ms - left, q = ui.choice.motion === 'off' ? 1 : Math.min(1, old / PP.motion.open + .5, left / PP.motion.close); ui.place('given', x, y, W, H, { aside: true, button: 'Menu', hold: true });
  const c = ui.c; if (!ui.dry) { c.save(); c.globalAlpha *= q; } ui.plate(x, y, W, H); if (ui.held('Menu') > 0) ui.part('held', x, y, Math.max(30, W * ui.held('Menu')), H); ui.text('You received a paper', x + 16, y + 8 + 16 * z, { size: 22, role: 'quiet' }); ui.text(name, x + 16, y + 10 + 48 * z, { size: 24, heavy: true }); ui.sign('Menu', x + 14, y + H - 28); ui.text(say, x + 14 + ui.signWidth('Menu') + 10, y + H - 28, { size: 22 }); if (!ui.dry) c.restore();
}
// Ten lamps and the thin line below them, as the marks of a fight have them; here they only stand.
function strip(ui, s) {
  const S = T.strip, lit = 4, line = .62; ui.paint(c => {
    for (let i = 0; i < 10; i++) { const x = S.x + i * S.step; c.drawImage(ui.art[ui.theme + '.tube.off'], x, S.y, S.width, S.height); if (i >= lit) continue; const q = ui.choice.motion === 'full' ? 1 - .05 * (1 + Math.sin(ui.now / 90 + i * 2.1)) * (Math.sin(ui.now / 1700 + i) > .7 ? 1 : .25) : 1; c.save(); c.globalAlpha *= q; c.drawImage(ui.art[ui.theme + '.tube'], x, S.y, S.width, S.height); c.globalCompositeOperation = 'lighter'; c.globalAlpha *= .6; c.drawImage(ui.art[ui.theme + '.tube.halo'], x - S.room, S.y - S.room, S.width + 2 * S.room, S.height + 2 * S.room); c.restore(); }
    c.fillStyle = ui.role('ground'); c.fillRect(S.lineX, S.lineY - 4, S.lineWidth, 7); c.fillStyle = ui.role('line'); c.fillRect(S.lineX, S.lineY - 2, S.lineWidth * line, 3.4);
  });
}
window.PlayHud = { values, signs, slots, target, given, strip, BUTTONS };
})();
