/* The character, part 4: the tab Attributes, laid as the original's window is. The eight attributes by their two letters, health and fatigue under them, what follows from them, and how much harm does not reach him. */
(() => {
'use strict';
const PP = window.PadPrototype, H = window.HeroSheet, M = PP.measures, P = H.place, GAP = 12, ONE = (P.w - GAP) / 2;
// How high each part is: n at the usual size of the text, m at 150 %. All of it stands on one page, so nothing scrolls.
const tall = (ui, n, m) => n + (m - n) * Math.min(1, (ui.size - 1) * 2), focused = s => (s || '').startsWith('line ') ? s.split(' ')[1] : null;
const derived = (s, i, v) => H.derived[i][2](H.now(s, H.derived[i][1], v)), plus = (s, i) => { const v = H.copy(s.v); v.stat[i]++; return v; };
// The light on what follows from the attribute in focus.
const light = (ui, x, y, w, h) => ui.paint(c => { c.globalAlpha *= .13; c.fillStyle = ui.role('text'); c.fillRect(x, y, w, h); });
// A small line: nothing but its words until the focus stands on it. draw gets the colour it has to take then, or null.
function small(ui, id, x, y, w, h, draw, { lit = false } = {}) {
  const { on, top } = ui.place(id, x, y, w, h), focus = on && top; if (focus) { ui.dress('row', x, y, w, h); ui.focusAt(x, y, w, h, 'row.focus'); } else if (on) ui.framed({ x, y, w, h }, 0, () => ui.dress('row.held', x, y, w, h)); else if (lit) light(ui, x, y + 2, w, h - 4);
  draw(focus ? 'onFocus' : null);
}
function head(ui, words, x, y, w, h) { const a = ui.wide(words, 20) + 14; ui.text(words, x + 2, y + h / 2 - 3, { size: 20, role: 'quiet' }); ui.rule(x + a, y + h / 2 - 3, w - a); }
// now, an arrow, and then: what one point more would bring, in the orange of a point that is not kept
function plan(ui, x, y, now, then) { ui.text(then, x, y, { align: 'right', heavy: true, role: 'taken' }); const b = x - ui.wide(then, 24, true) - 26; ui.paint(c => { c.fillStyle = ui.role('taken'); c.beginPath(); c.moveTo(b + 4, y - 6); c.lineTo(b + 15, y); c.lineTo(b + 4, y + 6); c.fill(); }); ui.text(now, b - 4, y, { align: 'right', role: 'text' }); return x - b + 4 + ui.wide(now, 24); }

function draw(ui, s, line) {
  const X = [P.x, P.x + ONE + GAP], k = focused(ui.level.focus) === 'stat' ? +ui.level.focus.split(' ')[2] : -1, free = k >= 0 && H.why(s, 'stat', k) === null && ui.style.spend === '4', then = free && plus(s, k); 
  // From the upper edge of the panels beside it to their lower one: the heights of the groups, and the room between them shared evenly.
  const ROW = { h: 62, pitch: 68 }, LIFE = 64, h1 = tall(ui, 36, 40), p = tall(ui, 46, 48), h2 = tall(ui, 36, 38), h = tall(ui, 92, 100), gap = (M.bottom - M.top - 3 * ROW.pitch - ROW.h - LIFE - h1 - 4 * p - h2 - h) / 4; let y = M.top;
  const row = (kind, i, x, h, sign, lit = false, next = null) => { const q = line(s, kind, i), id = `line ${kind} ${i}`, up = q.part === undefined ? 0 : 7; ui.row(id, x, y, ONE, '', { h, marked: q.b > 0, draw: b => { if (lit) light(ui, b.x, b.y, b.w, b.h); const m = b.y + b.h / 2 - up, c = b.role === 'onFocus' ? b.role : null, r = ui.wide(q.value, 24, true), more = q.b > 0 ? `+${q.b}` : '', e = more ? ui.wide(more, 24, true) + 16 : 0; const a = sign(b, m, c); if (next) { const z = ui.size; while (ui.size > 1 && ui.wide(q.name, 24, true) + 36 + ui.wide(next, 24, true) + ui.wide(q.value, 24) > ONE - a - 30) ui.size = Math.max(1, ui.size - .05); ui.text(q.name, x + a, m, { heavy: true }); plan(ui, x + ONE - 16, m, q.value, next); ui.size = z; ui.bar(x + a, b.y + b.h - 16, ONE - a - 16, q.part, ['health', 'fatigue'][i], 9); return; } const room = ONE - a - 16 - r - 14; ui.whole(q.name, x + a, m, room - (room - e > ui.wide(q.name, 24, true) / ui.size ? e : 0), { role: c || 'text', heavy: b.heavy || lit }); if (more && room - e > ui.wide(q.name, 24, true) / ui.size) ui.text(more, x + ONE - 16 - r - 14, m, { align: 'right', role: c || 'taken', heavy: true }); ui.whole(q.value, x + ONE - 16, m, r + 2, { align: 'right', role: c || (q.b > 0 ? 'taken' : q.role || 'text'), heavy: true }); if (up) ui.bar(x + a, b.y + b.h - 16, ONE - a - 16, q.part, ['health', 'fatigue'][i], 9); } }); };
  const top = y; for (let i = 0; i < 8; i++) { y = top + (i % 4) * ROW.pitch; row('stat', i, X[i >> 2], ROW.h, (b, m, c) => { ui.letters(i, b.x + 40, m, 31, c || 'silver'); return 78; }); } y = top + 3 * ROW.pitch + ROW.h + gap; ui.rule(P.x, y, P.w); y += gap;
  for (const i of [0, 1]) row('pool', i, X[i], LIFE, b => { const S = ui.seat(b); ui.own(['mark.heart', 'mark.cross'][i], S.x, S.y, S.d); return S.name - b.x; }, H.feeds[i].includes(k), then && H.feeds[i].includes(k) ? H.pool(s, i, then).words : null); y += LIFE + gap;
  const low = y + h1; head(ui, 'What follows from them', P.x, y, P.w, h1);
  H.derived.forEach(([name, stat], i) => { const x = X[i >> 2], t = low + (i % 4) * p, lit = stat === k, now = derived(s, i), next = then ? derived(s, i, then) : now, b = now !== derived(s, i, s.kept);
    small(ui, `line derived ${i}`, x, t, ONE, p, c => { const m = t + p / 2, z = ui.size, a = x + 14, e = x + ONE - 16, wide = () => ui.wide(name, 24, lit) + 20 + (lit && next !== now ? ui.wide(next, 24, true) + 36 + ui.wide(now, 24) : ui.wide(now, 24, true)); while (ui.size > 1 && wide() > ONE - 30) ui.size = Math.max(1, ui.size - .05); ui.text(name, a, m, { role: c || (lit ? 'text' : 'quiet'), heavy: lit || !!c }); if (lit && next !== now) plan(ui, e, m, now, next); else ui.text(now, e, m, { align: 'right', heavy: true, role: c || (b ? 'taken' : 'text') }); ui.size = z; if (!c && i % 4 < 3) ui.rule(x, t + p, ONE); }, { lit }); });
  const f = (P.w - 4 * GAP) / 5; y = M.bottom - h; head(ui, 'Resistance', P.x, y - h2, P.w, h2);
  H.resist.forEach(([name, n], i) => { const x = P.x + i * (f + GAP); ui.row(`line resist ${i}`, x, y, f, '', { h, draw: b => { const c = b.role === 'onFocus' ? b.role : null; ui.whole(name, x + f / 2, y + h * .3, f - 14, { size: 21, align: 'center', role: c || 'quiet', heavy: !!c }); ui.whole(`${n} %`, x + f / 2, y + h * .7, f - 14, { size: 26, align: 'center', role: c || (n ? 'text' : 'off'), heavy: true }); } }); });
}

// What the panel says of an attribute: the numbers it moves stand beside it already, so here is what leans on it and what it opens.
const last = (L, x) => L.filter(q => q <= x).length - 1;
function stat(ui, s, i, x, y, w) {
  const a = H.now(s, i), name = H.stats[i][0], free = H.why(s, 'stat', i) === null && ui.style.spend === '4', G = [], mine = H.skills.filter(k => k[1] === i).map(k => k[0]);
  const gate = (word, L, top, k = 1) => { const n = Math.min(last(L, a), top); G.push([word, `${k * n}`, n < Math.min(L.length - 1, top) ? L[n + 1] : 0, `${k * (n + 1)}`]); };
  if (mine.length) { y = ui.lines('Skills that lean on it', x, y, w, { heavy: true }); y = ui.lines(mine.join(', '), x, y, w, { role: 'quiet' }) + 10; gate('They go to level', H.need.skill, 9, 4); } if (i === 4) { gate('Crafts go to degree', H.need.craft, 9); const n = H.room(a); G.push(['Active spells at most', `${n}`, n < 5 ? 4 * n + 4 : 0, `${n + 1}`]); } if (i === 5) gate('Spells of a college at most', H.need.will, last(H.need.level, H.level));
  for (const [word, now, need, next] of G) { const soon = free && need === a + 1; y = soon ? ui.becomes(x, y, w, [[word, now, next]]) : ui.facts(x, y, w, [[word, now]]); if (need && !soon) y = ui.lines(`${next} from ${name} ${need}`, x, y, w, { role: 'quiet' }) + 4; }
  // What can be learned next, and waits for this attribute alone.
  const wait = [...(i === 4 ? H.crafts.map((c, n) => [H.need.craft[s.v.craft[n] + 1], c[2][s.v.craft[n]]]) : []), ...(i === 5 ? PP.colleges.map((c, n) => [H.need.level[s.v.college[n] + 1] > H.level ? 0 : H.need.will[s.v.college[n] + 1], c.spells[s.v.college[n]]]) : []), ...H.skills.flatMap((k, n) => k[1] === i && s.v.skill[n] < 5 ? [[H.need.skill[s.v.skill[n] + 1], `${k[0]} ${4 * s.v.skill[n] + 4}`]] : [])].filter(([n, t]) => n > a && t), need = Math.min(...wait.map(q => q[0]));
  if (wait.length) { const L = wait.filter(q => q[0] === need).map(q => q[1]); y = ui.lines(`${name} ${need} opens`, x, y + 8, w, { heavy: true }); y = ui.lines(L.slice(0, 4).join(', ') + (L.length > 4 ? ` and ${L.length - 4} more` : ''), x, y, w, { role: need === a + 1 && free ? 'taken' : 'quiet' }) + 4; }
  if (!mine.length) y = ui.lines('No skill leans on it, and it opens nothing by itself.', x, y, w, { role: 'quiet' }) + 4; return y + 6;
}
const KINDS = ['Blows, arrows and bullets.', 'Spells that do harm by themselves.', 'Flames and heat.', 'What is in a bite, a blade or a cup.', 'Sparks and lightning.'];
function about(ui, s, kind, i, x, y, w) {
  const M_ = H.mod;
  if (kind === 'derived') { const [, k] = H.derived[i], name = H.stats[k][0], m = M_[k] || 0, v = H.copy(s.v); v.stat[k] -= m; return ui.facts(x, y, w, [['Comes from', `${name} ${s.v.stat[k]}`], ['By itself', derived(s, i, v)], ['Things and spells', m ? `${name} ${m > 0 ? '+' : '\u2212'}${Math.abs(m)}` : 'add nothing', m > 0 ? 'good' : m < 0 ? 'danger' : 'text'], ['Now', derived(s, i)]]); }
  if (kind === 'resist') { const [, n, wear, more] = H.resist[i]; y = ui.lines('So much of this harm does not reach you.', x, y, w) + 10; return ui.facts(x, y, w, [['What you wear', `${wear} %`], ['Spells and potions', `${more} %`], ['Now', `${n} %`]]); } if (i === 0) return ui.facts(x, y, w, [['To the next level', H.about[1][1]]]); return y;
}
H.attributes = { draw, stat, about, small, kinds: KINDS };
})();
