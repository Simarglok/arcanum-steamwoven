/* The scene `fate`: twelve kinds of fate for a point each. Places, buttons, words and the question are the game's of today (PadFatePage, FateRules); new here: the kinds as plates with a lamp, and the points as lamps. The names of the kinds are ours. */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures;
const T = {
  sets: {
    today: { name: 'As in the game', theme: 'wood', motion: 'full', kinds: '1', points: '3' },
    plates: { name: 'Plates with lamps', theme: 'glass', motion: 'full', kinds: '2', points: '4' }
  },
  kinds: { 1: { name: 'Twelve lines', motion: { accent: 'the frame slides to the next line' } }, 2: { name: 'Plates with lamps', motion: { accent: 'the round lamp of a called fate lights up in 200 ms' } } },
  points: { 3: { name: 'A number' }, 4: { name: 'A lamp for each, dark when given away' } },
  plate: { x: 96, y: 134, w: 266, h: 262, gap: 12 }, panel: { 1: { x: 836, y: 134, w: 988, h: 812 }, 2: { x: 1240, y: 134, w: 584, h: 812 } }, lamp: 48, beads: 12,
  loop: { length: 12000, parts: [[0, 'Calling one'], [3200, 'Another one'], [5600, 'Taking it back'], [7200, 'Healing asks first'], [10000, 'The way back']], focus: { kinds: [[0, 3000]], points: [[0, 3000]] } }
};
const KINDS = [['Heal completely', 'Your wounds, your fatigue and the poison in you are gone at once. This cannot be taken back.'], ['A friendly welcome', 'The next one you talk to who does not like you well becomes friendly as the talk begins.'], ['A critical hit', 'Your next attack hits, and it is a critical hit.'], ['A critical miss for a foe', 'The next attack against you is a critical miss.'], ['Save against magick', 'The next spell cast on you that can be resisted is a little weaker. Where the spell has a saving throw, it is still rolled.'], ['A spell at full power', 'Your next spell works as if your magickal aptitude were 100.'],
  ['Luck in gambling', 'Your next throw in gambling is a critical success.'], ['A healing hand', 'Your next use of the healing skill is a critical success.'], ['A perfect theft', 'Your next attempt at a pocket is a critical success.'], ['A perfect repair', 'Your next repair is a critical success.'], ['Any lock', 'Your next attempt at a lock is a critical success.'], ['Any trap', 'Your next attempt to disarm a trap is a critical success.']];
const acts = (s, i) => s.called.includes(i) || s.points > 0;

PP.page({
  id: 'fate', title: 'Fate', tab: true, numbers: T, elements: [['kinds', 'The kinds'], ['points', 'The points']],
  note: 'New against the game: plates with a lamp (2), and a lamp for each point, also for those that wait (4).',
  steps: [[500, 'down'], [1000, 'down'], [1600, 'A'], [3200, 'down'], [3700, 'down'], [4300, 'A'], [5600, 'A'], [6600, 'up'], [6900, 'up'], [7100, 'up'], [7300, 'up'], [7800, 'A'], [9200, 'B'], [10400, 'B']],
  begin: () => ({ points: 3, called: [5], last: null }),
  draw(ui, s) {
    ui.layer('page', () => {
      const V = ui.style.kinds, i = +(ui.level.focus || 'fate 0').split(' ')[1] || 0, P = T.plate; ui.page(); ui.tabs('fate');
      if (V === '1') ui.list('fate', 96, 134, 700, 812, KINDS.map(([name], k) => ({ id: k, label: name, off: !acts(s, k), right: s.called.includes(k) ? 'waits' : k ? '' : 'at once', ...(s.called.includes(k) ? { role: i === k ? undefined : 'magick' } : {}) })), { pitch: 67.5 });
      else KINDS.forEach(([name], k) => { const x = P.x + k % 4 * (P.w + P.gap), y = P.y + (k >> 2) * (P.h + P.gap), on = s.called.includes(k); ui.row('fate ' + k, x, y, P.w, '', { h: P.h, off: !acts(s, k), draw: b => { const q = s.last === k ? ui.since('call', 200) : 1, d = T.lamp, a = x + (P.w - d) / 2; ui.bead(a, y + 42, 'off', d); if (on) ui.paint(c => { c.globalAlpha *= q; ui.bead(a, y + 42, 'left', d); });
        const z = ui.size, L = () => ui.wrap(name, P.w - 24, 24, b.heavy); while (ui.size > 1 && (L().length > 3 || L().some(l => ui.wide(l, 24, b.heavy) > P.w - 24))) ui.size = Math.max(1, ui.size - .05); const p = 24 * ui.size * 1.25; L().forEach((l, n) => ui.text(l, x + P.w / 2, y + 112 + p * (n + .5), { align: 'center', role: b.role, heavy: b.heavy })); ui.size = z; const say = on ? 'waits' : k ? '' : 'at once'; if (say) ui.whole(say, x + P.w / 2, y + P.h - 32, P.w - 20, { align: 'center', size: 22, role: b.role === 'onFocus' ? b.role : on ? 'magick' : 'quiet' }); } }); });
      ui.story(T.panel[V], (x, y, w) => {
        y = ui.heading(KINDS[i][0], '', x, y, w); y = ui.lines(KINDS[i][1], x, y, w, { size: 28 }) + 20; const size = V === '1' ? 28 : 24, on = s.called.includes(i);
        if (ui.style.points === '3') y = ui.facts(x, y, w, [['Fate points left', `${s.points}`]], { size }); else { const n = s.points + s.called.length, d = 34; y = ui.lines(`Fate points left: ${s.points}`, x, y, w, { size, heavy: true }) + 6; for (let k = 0; k < Math.min(n, T.beads); k++) ui.bead(x + k % 12 * (d + 8), y, k < s.points ? 'left' : 'off', d); y = ui.lines(s.called.length ? `${s.called.length} given to what waits` : 'None is given away', x, y + d + 8, w, { role: 'quiet' }) + 14; }
        y = ui.facts(x, y, w, [['This one', on ? 'waits for its moment' : s.points === 0 ? 'needs a fate point' : i ? 'not called' : 'acts at once', on ? 'magick' : s.points ? 'text' : 'danger']], { size }) + 14;
        return ui.lines('Waiting: ' + (s.called.length ? [...s.called].sort((a, b) => a - b).map(k => KINDS[k][0]).join(', ') : 'nothing'), x, y, w, { size });
      });
      if (ui.run.is('page')) ui.prompts([['A', s.called.includes(i) ? 'Take back' : i ? 'Call' : 'Heal', { off: !acts(s, i) }], ['B', 'Back']]);
    });
    ui.boxes(s);
  },
  press(run, b, s) {
    if (PP.boxes(run, b, s)) return true; if (b !== 'A') return false; const i = +run.focused.split(' ')[1], on = s.called.includes(i); if (!acts(s, i)) { run.tell('You have no fate points left'); return true; }
    if (!i) PP.ask(run, s, { title: 'Heal now?', text: 'It costs one fate point, acts at once and cannot be taken back.', yes: 'Heal', no: 'Not now', act: () => { s.points--; run.tell('You are whole again'); } });
    else { s.called = on ? s.called.filter(k => k !== i) : [...s.called, i]; s.points += on ? 1 : -1; s.last = i; run.changed('call'); run.tell(on ? `${KINDS[i][0]} is taken back` : `${KINDS[i][0]} waits for its moment`); } return true;
  }
});
})();
