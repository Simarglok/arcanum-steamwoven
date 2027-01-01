/* The scene `menu`: what can be done with a target, as a panel of rows from the kit. The small example of a scene: docs/ui/console-interface/pad-prototype.md explains it part by part.
   The entries are made up. Units are those of 1920 x 1080. */
(() => {
'use strict';
const PP = window.PadPrototype;

// Every number of the scene. A style is a number with a name; the numbers go on through the whole scene, so a style is called by its number alone.
const T = {
  sets: {
    frame: { name: 'Frame', theme: 'wood', motion: 'full', focus: '1', rows: '3' },
    lamp: { name: 'Lamp', theme: 'glass', motion: 'calm', focus: '2', rows: '4' }
  },
  focus: {
    1: { name: 'Frame of the kit', motion: { change: 90, accent: 'the frame slides to the next row; the words change at once' }, slide: 0.35 },
    2: { name: 'Lamp beside the row', motion: { change: 110, accent: 'the lamp lights' }, lamp: [24, 36], left: 14, from: 0.4, tint: 0.14 }
  },
  rows: { 3: { name: 'Plates' }, 4: { name: 'Bare, with lines', line: 0.5 } },
  panel: { x: 700, y: 210, width: 520, pad: 28, head: 74, row: 60, gap: 10, text: 27, title: 31, textAt: 54 },
  cursor: { repeatFirst: 250, repeatNext: 110, stickPress: 0.5, stickRelease: 0.35 },
  loop: {       // the example: at which millisecond the focus goes to which row; parts are the names on the time line, focus the spans an element is shown in
    length: 6000, parts: [[0, 'The menu is open'], [1000, 'Down the rows'], [4000, 'Back to the first']],
    focus: { focus: [[1000, 5000]], rows: [[0, 6000]] }, steps: [[0, 0], [1000, 1], [1800, 2], [2600, 3], [4000, 0]]
  }
};
const entries = ['Talk', 'Attack', 'Pick the pocket', 'Look at'];

function paint(stage, art, choice, row, before, age, pressed) {
  const c = stage.getContext('2d'), M = T.panel, F = T.focus[choice.focus], R = T.rows[choice.rows], { theme } = choice, height = M.head + entries.length * (M.row + M.gap) + M.pad - M.gap;
  const q = choice.motion === 'full' ? Math.min(1, age / F.motion.change) : 1, top = i => M.y + M.head + i * (M.row + M.gap), x = M.x + M.pad, w = M.width - 2 * M.pad;
  c.setTransform(stage.width / 1920, 0, 0, stage.width / 1920, 0, 0); c.globalAlpha = 1; c.fillStyle = theme === 'glass' ? '#10181b' : '#241a12'; c.fillRect(0, 0, 1920, 1080);
  const text = (s, a, b, size, colour, weight) => { c.font = `${weight} ${size}px Book`; c.textBaseline = 'middle'; c.fillStyle = PP.colour(colour); c.fillText(s, a, b); };
  PP.stretch(c, art[theme + '.panel'], 'panel', M.x, M.y, M.width, height); text('Bandit', x, M.y + M.head / 2 + 4, M.title, 'gold', 700);
  entries.forEach((name, i) => {
    const y = top(i), here = i === row;
    if (choice.rows === '3') PP.stretch(c, art[theme + '.row'], 'row', x, y, w, M.row); else { c.globalAlpha = R.line; c.fillStyle = PP.colour('brass'); c.fillRect(x, y + M.row + M.gap / 2, w, 1.5); c.globalAlpha = 1; }
    if (here && choice.focus === '1') PP.stretch(c, art[theme + '.focus'], 'focus', x, y + (before - i) * (M.row + M.gap) * F.slide * (1 - q), w, M.row);
    if (choice.focus === '2') { const [a, b] = F.lamp; if (here) { c.globalAlpha = F.tint; c.fillStyle = PP.colour('gold'); c.fillRect(x, y, w, M.row); c.globalAlpha = 1; } c.drawImage(art[theme + '.lamp.off'], x + F.left, y + (M.row - b) / 2, a, b); if (here) { c.globalAlpha = F.from + (1 - F.from) * q; c.drawImage(art[theme + '.lamp'], x + F.left, y + (M.row - b) / 2, a, b); c.globalAlpha = 1; } }
    text(name, x + M.textAt, y + M.row / 2 + 1, M.text, here ? (choice.focus === '1' && theme === 'wood' ? 'onInk' : 'lit') : 'cream', here ? 700 : 500);
  });
  if (pressed) text(pressed, M.x, M.y + height + 50, M.text, 'dim', 500);
}

PP.add({
  id: 'menu', title: 'Menu of a target', numbers: T, view: { w: 1920, h: 1080 },
  elements: [['focus', 'Focus'], ['rows', 'Rows']],
  pictures: { kit: ['panel', 'row', 'focus', 'lamp', 'lamp.off'] },
  open(art) {
    const hand = { row: 0, before: 0, since: -1e9, pressed: '' };
    const go = (row, now) => { row = Math.max(0, Math.min(entries.length - 1, row)); if (row !== hand.row) Object.assign(hand, { before: hand.row, row, since: now, pressed: '' }); };
    const at = y => Math.floor((y - T.panel.y - T.panel.head) / (T.panel.row + T.panel.gap)), confirm = () => hand.pressed = 'Chosen: ' + entries[hand.row];
    return {
      inside: { hand },
      example(stage, t, choice) {          // the state at any moment, so the time line can be moved by hand
        const l = t % T.loop.length, i = T.loop.steps.findLastIndex(([a]) => a <= l), [since, row] = T.loop.steps[i]; paint(stage, art, choice, row, i ? T.loop.steps[i - 1][1] : row, l - since);
      },
      free: {
        repeat: T.cursor, help: 'Mouse, arrows or left stick: the row. <b>Enter / A</b> choose, <b>Esc / B</b> the first row, <b>F</b> full screen.',
        start() {}, update() {}, frame: (stage, now, choice) => paint(stage, art, choice, hand.row, hand.before, now - hand.since, hand.pressed),
        step: ([, dy], now) => go(hand.row + dy, now), point: (x, y, now) => { const i = at(y); if (x > T.panel.x && x < T.panel.x + T.panel.width && entries[i]) go(i, now); }, press(x, y, now) { this.point(x, y, now); confirm(); },
        actions: [{ keys: ['enter', ' '], pad: 0, run: confirm }, { keys: ['escape', 'backspace'], pad: 1, cancel: true, run: now => go(0, now) }]
      }
    };
  }
});
})();
