/* The scene `menu`: what can be done with a target, over the world. The small example of a page; docs/ui/console-interface/pad-prototype.md goes through it. Names are made up. Units are those of 1920 x 1080. */
(() => {
'use strict';
const T = {
  sets: {
    frame: { name: 'Frame', theme: 'wood', motion: 'full', focus: '1', rows: '3' },
    lamp: { name: 'Lamp', theme: 'glass', motion: 'calm', focus: '2', rows: '4' }
  },
  // Each element of the look with its styles. Numbers go on through the whole scene, so a style is called by its number alone.
  focus: {
    1: { name: 'Frame alone', motion: { accent: 'the frame slides the last steps to the next row; the words change at once' } },
    2: { name: 'With a lamp', motion: { accent: 'the same, and the lamp of the row lights' }, lamp: [15, 22], at: 470 }
  },
  rows: { 3: { name: 'Side by side', width: 540, gap: 8 }, 4: { name: 'Close together', width: 540, gap: 0 } },
  panel: { x: 1160, y: 250, top: 92, edge: 24 },
  loop: { length: 7000, parts: [[0, 'The menu opens'], [1000, 'Down the rows'], [3000, 'A question'], [5000, 'Back to the menu']], focus: { focus: [[1000, 3000]], rows: [[0, 3000]] } }      // the spans in which an element is to be seen
};
const entries = [['talk', 'Talk'], ['attack', 'Attack'], ['pocket', 'Pick the pocket'], ['trade', 'Trade', 'He sells nothing'], ['look', 'Look at']];

PadPrototype.page({
  id: 'menu', title: 'Menu of a target', numbers: T, elements: [['focus', 'Focus'], ['rows', 'Rows']],
  steps: [[1000, 'down'], [1700, 'down'], [2400, 'up'], [3000, 'A'], [3900, 'left'], [4900, 'B'], [5600, 'B']],      // the example: which button at which millisecond
  begin: () => ({ said: '' }),
  draw(ui, s) {
    const P = T.panel, F = T.focus[ui.style.focus], R = T.rows[ui.style.rows], inner = R.width - 2 * P.edge; ui.world(.35);
    ui.layer('page', () => {
      ui.panel(P.x, P.y, R.width, P.top + entries.length * (60 + R.gap) - R.gap + P.edge, 'Bandit');
      entries.forEach(([id, name, why], i) => { const y = P.y + P.top + i * (60 + R.gap), here = ui.row(id, P.x + P.edge, y, inner, name, { off: !!why, right: why || '' }); if (F.lamp && !why) ui.lamp(P.x + F.at, y + (60 - F.lamp[1]) / 2, here ? 'on' : 'off', ...F.lamp); });
      if (ui.run.is('page')) ui.prompts([['A', 'Choose'], ['B', 'Back']]);
    });
    ui.layer('sure', () => {
      const say = 'He has done nothing to you. The people of the town will remember it.', high = ui.wrap(say, 740).length * ui.line(); ui.panel(560, 380, 800, 190 + high, 'Attack Bandit?'); const y = ui.lines(say, 590, 460, 740, { role: 'quiet' }) + 20;      // larger text makes the panel higher
      ui.row('yes', 590, y, 360, 'Attack', { center: true }); ui.row('no', 970, y, 360, 'Leave him', { center: true }); ui.prompts([['A', 'Choose'], ['B', 'Leave him']]);
    });
  },
  // true: done here. Anything else the library does: the focus moves, A presses the place, B closes the layer.
  press(run, button, s) {
    if (button !== 'A') return false; const at = run.focused;
    if (run.is('sure')) { run.close(); run.tell(at === 'yes' ? 'Attack!' : 'He is left alone'); } else if (at === 'attack') run.open('sure', 'no'); else if (at === 'trade') run.tell('He sells nothing'); else run.tell(entries.find(e => e[0] === at)[1]);
    return true;
  }
});
})();
