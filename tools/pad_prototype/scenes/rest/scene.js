/* The scene `rest`: how long to rest or to wait. Places, buttons, lengths and words are the game's of today (PadRestPage, AreaRestRules); new here: the clock of a day with the hours that go by, and the rest with its clock in place of the dark. The hero and the day are made up. */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures;
const T = {
  sets: {
    today: { name: 'As in the game', theme: 'wood', motion: 'full', choice: '1', passing: '3', where: '5' },
    clock: { name: 'With a clock', theme: 'glass', motion: 'full', choice: '2', passing: '4', where: '6' }
  },
  choice: { 1: { name: 'Eight lines', motion: { accent: 'the frame slides to the next line' } }, 2: { name: 'A clock and plates', motion: { accent: 'the same, and the arc of the hours follows in 160 ms' } } },
  passing: { 3: { name: 'In the dark', motion: { accent: 'the hours are counted, nothing else' } }, 4: { name: 'The clock runs', motion: { accent: 'the hand goes round, an hour in 260 ms; in Calm and Off it steps' } } },
  where: { 5: { name: 'On the ground' }, 6: { name: 'In a bed' }, 7: { name: 'In a town, only waiting' } },
  hour: 260, panel: { x: 836, y: 198, w: 988 }, dial: { x: 400, y: 550, r: 270 },
  loop: { length: 12000, parts: [[0, 'Choosing'], [2600, 'Eight hours'], [6400, 'Four hours'], [8500, 'B stops it'], [10400, 'The way back']], focus: { choice: [[0, 2400]], passing: [[2900, 4300]], where: [[0, 2400]] } }
};
const LENGTHS = [['1 hour', 1], ['2 hours', 2], ['4 hours', 4], ['8 hours', 8], ['24 hours', 24], ['Until morning, 7:00', 'morning'], ['Until evening, 20:00', 'evening'], ['Until healed', 'healed']], MAX = { health: 30, fatigue: 36 };
const hours = (s, code) => code === 'morning' || code === 'evening' ? ((code === 'morning' ? 7 : 20) - Math.floor(s.time) % 24 + 23) % 24 + 1 : code === 'healed' ? null : code;
const clock = t => { const day = 5 + Math.floor(t / 24), h = Math.floor(t) % 24, m = Math.round(t % 1 * 60); return `March ${day}, 1885 ${h % 12 || 12}:${String(m).padStart(2, '0')}${h < 12 ? 'am' : 'pm'}`; }, short = t => clock(t).split(' ').pop();
const note = where => ({ 5: 'You rest on the ground.', 6: 'In a bed wounds and fatigue heal twice as fast as on the ground.', 7: 'Here you can only wait. That heals no wounds of yours or your companions.' })[where];

PP.page({
  id: 'rest', title: 'Rest', tab: true, numbers: T, elements: [['choice', 'The choice'], ['passing', 'While it passes'], ['where', 'Where you are']], first: 'length 3',
  note: 'New against the game: the clock with the hour each length ends (2), and the clock that runs, with health and fatigue (4). 5 to 7 are no looks but the three places of the game.',
  steps: [[700, 'down'], [1500, 'up'], [2700, 'A'], [6400, 'left'], [7000, 'up'], [7800, 'A'], [8500, 'B'], [10600, 'B']],
  begin: () => ({ time: 15 + 14 / 60, health: 22, fatigue: 31, where: '5', rest: null, span: [0, 8] }),
  enter(run, w, s) { s.rest = null; },
  draw(ui, s) {
    s.where = ui.style.where; const wait = s.where === '7', verb = wait ? 'wait' : 'rest', L = LENGTHS.slice(0, wait ? 7 : 8), V = ui.style.choice;
    ui.layer('page', () => {
      const run = ui.run, i = Math.min(L.length - 1, +(ui.level.focus || 'length 3').split(' ')[1] || 0), n = hours(s, L[i][1]); ui.page(); ui.tabs('rest'); ui.whole(`How long do you want to ${verb}?`, V === '1' ? 96 : 760, 150, 1060, { size: M.title, heavy: true, role: 'title' });
      if (V === '1') { ui.list('length', 96, 198, 700, 740, L.map(([label], k) => ({ id: k, label }))); ui.story({ ...T.panel, h: 250 + 300 * (ui.size - 1) }, (x, y, w) => { y = ui.facts(x, y, w, [['Now', clock(s.time)], ['At the end', n === null ? 'when your wounds are healed' : clock(s.time + n)]], { size: 28 }); return ui.lines(note(s.where), x, y + 16, w, { size: 28 }); }); }
      else {
        if (s.at !== i) { if (s.at !== undefined) { s.span = [n0(s, L, s.at), n === null ? 0 : n]; run.changed('span'); } s.at = i; } const q = ui.since('span', 160), D = T.dial, far = s.span[0] + ((n || 0) - s.span[0]) * q; dial(ui, D.x, D.y, D.r, s.time, far); ui.whole(short(s.time), D.x, D.y - 64, 220, { size: 30, heavy: true, align: 'center' }); ui.whole(n === null ? 'until healed' : n === 1 ? '1 hour' : `${n} hours`, D.x, D.y + 66, 220, { align: 'center', role: 'quiet' });
        ui.text(clock(s.time).split(' 1885')[0].replace(',', ''), D.x, D.y + D.r + 62, { align: 'center', role: 'quiet' });
        L.forEach(([label, code], k) => { const a = 760 + k % 4 * 268, t = 198 + (k >> 2) * 176, h = hours(s, code); ui.row('length ' + k, a, t, 260, '', { h: 166, draw: b => { const two = label.split(', '); let y = b.y + 18; const z = ui.size; while (ui.size > 1 && ui.wrap(two[0], 232, 26, true).length * ui.line(26) + ui.line(22) > 134) ui.size = Math.max(1, ui.size - .05); y = ui.lines(two[0], a + 14, y, 232, { size: 26, heavy: true, role: b.role }); ui.lines(h === null ? 'hour unknown' : short(s.time + h) + (Math.floor((s.time + h) / 24) ? ', next day' : ''), a + 14, y + 2, 234, { size: 22, role: b.role === 'onFocus' ? b.role : 'quiet' }); ui.size = z; } }); });
        ui.story({ x: 760, y: 566, w: 1064, h: 250 + 260 * (ui.size - 1) }, (x, y, w) => { y = ui.facts(x, y, w, [['At the end', n === null ? 'when your wounds are healed' : clock(s.time + n)]]); y = ui.lines(note(s.where), x, y + 10, w) + 14; return bars(ui, s, x, y, w); });
      }
      if (run.is('page')) ui.prompts([['A', wait ? 'Wait' : 'Rest'], ['B', 'Back']]);
    });
    ui.layer('passing', () => {
      const R = s.rest || s.over; if (!R) return; const all = R.goal, say = all === null ? `${R.done} hour${R.done === 1 ? '' : 's'}` : `${R.done} of ${all} hour${all === 1 ? '' : 's'}`, big = ui.style.passing === '4';
      ui.paint(c => { c.globalAlpha *= big ? .84 : .9; c.fillStyle = '#000'; c.fillRect(0, -60, M.width, M.height + 120); }); const y = big ? 420 : 470; if (big) { const step = ui.choice.motion === 'full' ? Math.min(1, R.ms / T.hour) : 0, t = s.time + (s.rest ? step : 0); dial(ui, 960, y, 250, t, all === null ? 0 : Math.max(0, all - R.done - (s.rest ? step : 0))); ui.whole(short(s.time), 960, y - 60, 200, { size: 30, heavy: true, align: 'center' }); ui.whole(say, 960, y + 62, 220, { align: 'center', role: 'quiet' }); bars(ui, s, 660, y + 296, 600); }
      else { ui.text(wait ? 'You wait' : 'You rest', 960, y - 40, { size: M.title, heavy: true, align: 'center', role: 'title' }); ui.text(say, 960, y + 20, { size: 28, align: 'center' }); ui.text(clock(s.time), 960, y + 74, { align: 'center', role: 'quiet' }); }
      ui.row('stop', 810, big ? 874 : 640, 300, 'Stop', { h: 72, center: true, size: 26 }); ui.prompts([['B', 'Stop']]);
    });
  },
  press(run, b, s) {
    if (run.is('passing')) { if (b === 'A' || b === 'B') stop(run, s, false); return true; }
    if (b === 'A') { const code = LENGTHS[+run.focused.split(' ')[1]][1]; if (code === 'healed' && s.health >= MAX.health) { run.tell('You have no wounds'); return true; } s.rest = { goal: hours(s, code), done: 0, ms: 0 }; run.open('passing', 'stop'); return true; } return false;
  },
  // The hours go by with the time of the page, not with its frames.
  sticks(run, lean, ms, s) {
    const R = s.rest; if (!R) return false; R.ms += ms; if (R.ms < T.hour) return true; R.ms -= T.hour; R.done++; s.time++; const k = { 5: 3, 6: 6, 7: 0 }[s.where]; s.health = Math.min(MAX.health, s.health + k); s.fatigue = Math.min(MAX.fatigue, s.fatigue + 3 * k);      // the healing of the hero of the page Character for each hour, three times as much fatigue (LifeRules.RestHeal)
    if (R.goal === null ? s.health >= MAX.health : R.done >= R.goal) stop(run, s, true); run.look(); return true;
  }
});
const n0 = (s, L, i) => hours(s, L[Math.min(i, L.length - 1)][1]) || 0;
function stop(run, s, end) { const n = s.rest.done, word = s.where === '7' ? 'waited' : 'rested', h = `${n} hour${n === 1 ? '' : 's'}`; s.over = s.rest; s.rest = null; run.close(); run.tell(end ? `You ${word} ${h}` : n ? `You stopped after ${h}` : 'You got up again'); }
function bars(ui, s, x, y, w) { const one = (w - 40) / 2, p = ui.line(); [['Health', s.health, MAX.health, 'health'], ['Fatigue', s.fatigue, MAX.fatigue, 'fatigue']].forEach(([n, v, m, role], i) => { const a = x + i * (one + 40); ui.text(n, a, y + p / 2, { role: 'quiet' }); ui.text(`${v}/${m}`, a + one, y + p / 2, { align: 'right', heavy: true }); ui.bar(a, y + p + 2, one, v / m, role, 10); }); return y + p + 16; }
/* A day of 24 hours, midnight below and noon above: the night is dark, the hand shows the hour, the arc what will pass; more than a day goes round once. */
function dial(ui, x, y, r, t, far) {
  ui.paint(c => {
    const a = h => (h / 24 + .25) * 2 * Math.PI, ring = (from, to, rad, wide, style, alpha = 1) => { c.globalAlpha = alpha * base; c.strokeStyle = style; c.lineWidth = wide; c.beginPath(); c.arc(x, y, rad, from, to); c.stroke(); }, base = c.globalAlpha;
    c.fillStyle = ui.role('ground'); c.globalAlpha = .8 * base; c.beginPath(); c.arc(x, y, r + 14, 0, 7); c.fill(); ring(0, 7, r + 14, 5, ui.role('frame')); ring(a(7), a(20), r - 20, 42, ui.role('text'), .2); ring(a(20), a(31), r - 20, 42, '#000', .42); ring(0, 7, r - 42, 1.5, ui.role('frame'), .8);
    if (far > 0) ring(a(t), a(t + Math.min(24, far)), r - 20, 26, ui.role('accent'), .72); c.globalAlpha = base; c.strokeStyle = ui.role('frame'); for (let h = 0; h < 24; h++) { const q = a(h), l = h % 6 ? 10 : 22; c.lineWidth = h % 6 ? 2 : 4; c.beginPath(); c.moveTo(x + (r + 8) * Math.cos(q), y + (r + 8) * Math.sin(q)); c.lineTo(x + (r + 8 - l) * Math.cos(q), y + (r + 8 - l) * Math.sin(q)); c.stroke(); }
    const q = a(t); c.strokeStyle = ui.role('bright'); c.lineWidth = 6; c.lineCap = 'round'; c.shadowColor = '#000'; c.shadowBlur = 8; c.beginPath(); c.moveTo(x + (r - 96) * Math.cos(q), y + (r - 96) * Math.sin(q)); c.lineTo(x + (r - 2) * Math.cos(q), y + (r - 2) * Math.sin(q)); c.stroke();
  });
  for (const [h, say] of [[0, 'midnight'], [6, '6am'], [12, 'noon'], [18, '6pm']]) { const q = (h / 24 + .25) * 2 * Math.PI, d = r - 72 - (h % 12 ? 14 : 0); ui.text(say, x + d * Math.cos(q), y + d * Math.sin(q), { size: 22, align: 'center', role: 'quiet' }); }
}
})();
