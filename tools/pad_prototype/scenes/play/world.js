/* The scene `play`, part 1: its numbers, and who stands in the world and where. The world is drawn by library/ground.js; places are those of its picture at 1920 x 1200. */
(() => {
'use strict';
const T = {
  sets: {
    today: { name: 'As in the game', theme: 'wood', motion: 'full', slots: '1', target: '3' },
    quiet: { name: 'More of the world', theme: 'glass', motion: 'full', slots: '2', target: '4' }
  },
  slots: { 1: { name: 'Names beside pictures' }, 2: { name: 'Pictures alone', motion: { accent: 'small while you walk; LT opens the large ones with their names' } } },
  target: { 3: { name: 'Over the target', motion: { accent: 'the plate goes along with him' } }, 4: { name: 'Always in one place', motion: { accent: 'the plate stays below, only its words change' } } },
  given: { ms: 9000, x: 960, y: 54, from: 54, to: 940, step: 24, space: 14 },      // the plate of a paper just received: how long it stays, its first place, where it may stand, how far from everything
  walk: 330, run: 620, reach: 300, zooms: [1, 1.3], near: 120,      // units a second, from how far the nearest is chosen
  right: 1824, low: 962, column: 282, tile: 96, tileStep: 112, last: 282,
  strip: { x: 72, y: 1043, step: 178.5, width: 169.5, height: 24, room: 18, lineX: 75, lineY: 1072, lineWidth: 1770 },
  loop: { length: 26000, parts: [[0, 'Walking'], [2600, 'The nearest one is named'], [4200, 'The next one'], [6000, 'A slot'], [7600, 'LT: six more'], [9800, 'All that can be done'], [12500, 'A goes there and does it'], [15000, 'A held on a paper takes and reads it'], [18800, 'A paper is handed over']], focus: { slots: [[500, 7600]], target: [[2600, 6000]] } }
};
const PEOPLE = {
  chest: { name: 'Iron-bound Chest', x: 640, y: 800, w: 120, h: 84, act: 'Open', lines: [['Unlocked', '']], to: ['search', { kind: 'chest' }] },
  trader: { name: 'Mr. Pettibone', x: 1120, y: 560, w: 60, h: 148, act: 'Talk', lines: [['Level', '12'], ['Reaction', 'courteous']], to: ['talk'], living: true },
  letter: { name: 'Letter to a Friend', x: 900, y: 610, w: 44, h: 34, act: 'Take', lines: [['Paper', '1 stone']], paper: 'note' },
  body: { name: 'Dead Highwayman', x: 1400, y: 470, w: 150, h: 56, act: 'Search', lines: [['Dead', '']], to: ['search', { kind: 'body' }] }
};
window.PlayWorld = { T, people: PEOPLE };
})();
