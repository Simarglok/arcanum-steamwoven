/* The scene `fight`: joins its numbers (marks.js), the example turn (turn.js) and the drawing (draw.js) to the page, and says what the hands can do. */
(() => {
'use strict';
const T = window.FIGHT_MARKS, S = window.FightScene, VIEW = window.FightView, X = T.experience;
const commands = [['move', 'Move & strike'], ['shoot', 'Shoot'], ['throw', 'Throw'], ['spell', 'Spell']];
const needs = { reach: 'move', way: 'move', target: 'move', area: 'throw', spell: 'spell', shot: 'shoot' };
const toCell = ([dx, dy]) => dx && dy ? [(dx + dy) / 2, (dx - dy) / 2] : [dx + dy, dx - dy];

PadPrototype.add({
  id: 'fight', title: 'Marks of a fight', numbers: T, view: VIEW, plain: window.fightPlain,
  elements: [['reach', 'Reach'], ['way', 'Way'], ['target', 'Target'], ['area', 'Area'], ['spell', 'Spell on one'], ['shot', 'Line of fire'], ['order', 'Order of turns'], ['points', 'Points']],
  pictures: {
    kit: ['plate', 'sign', ...PadPrototype.proposed.filter(n => n !== 'lamp')], own: ['wear', 'coals'],
    game: ['face-hero', 'face-virgil', 'ground', 'hero', 'man', 'wolf', ...S.front.map(([n]) => 'front-' + n)]
  },
  open(art) {
    const draw = new window.FightDraw(art), loop = new S.Loop(), hand = new S.Hand(); loop.tracks.id = 'loop'; hand.tracks.id = 'hand';
    const at = (x, y) => {        // the cell under a place on the picture; a body is taller than its cell
      const s = hand.state; y += VIEW.top;
      for (const w of ['wolf', 'grey', 'bandit', 'scout']) { const [a, b] = S.pos(...s.cells[w]), q = S.kinds[S.people[w].kind].box; if (x > a + q[0] && x < a + q[2] && y > b + q[1] && y < b + q[3]) return s.cells[w]; }
      return S.at(x, y);
    };
    function command(c, now) {
      hand.command(c, now); if (c !== 'shoot' && c !== 'spell') return;
      const w = Object.keys(hand.state.cells).find(k => S.same(hand.state.cells[k], hand.state.cursor)); if (hand.free && (!w || S.people[w].side !== 'foe')) hand.foe(1, now);
    }
    return {
      inside: { draw, loop, hand },       // for the checks
      example(stage, t, choice) { loop.seek(t); draw.frame(stage, t, loop.tracks, loop.state, choice); },
      free: {
        repeat: T.cursor,
        start: now => { if (!hand.state) hand.start(now); },
        update: now => hand.update(now),
        frame: (stage, now, choice) => draw.frame(stage, now, hand.tracks, hand.state, choice),
        step: (d, now) => hand.step(toCell(d), now),
        place: () => hand.state.cursor, back: (place, now) => hand.point(place, now),
        point: (x, y, now) => hand.point(at(x, y), now),
        press: (x, y, now) => { const c = at(x, y); if (S.same(c, hand.state.cursor)) hand.confirm(now); else hand.point(c, now); },
        wheel: (by, now) => hand.part(by, now),
        picked: (element, now) => { const c = needs[element]; if (c && hand.free && hand.state.command !== c) command(c, now); },
        help: 'Mouse, arrows or left stick: cursor. <b>Enter / A</b> confirm, <b>Esc / B</b> cancel, <b>Q E / LB RB</b> next foe, <b>W S / LT RT</b> part of the body, <b>1\u20134 / X</b> what you do, <b>T / Y</b> end the turn, <b>G H</b> experience, <b>L</b> new level, <b>F</b> full screen.',
        actions: [
          ...commands.map(([c, button], i) => ({ button, keys: [i + 1 + ''], on: () => !!hand.state && hand.state.command === c, run: now => command(c, now) })),
          { keys: ['enter', ' '], pad: 0, run: now => hand.confirm(now) },
          { keys: ['escape', 'backspace'], pad: 1, cancel: true, run: now => hand.cancel(now) },
          { keys: ['x'], pad: 2, run: now => { const i = commands.findIndex(([c]) => c === hand.state.command); command(commands[(i + 1) % 4][0], now); } },
          { keys: ['t'], pad: 3, run: now => hand.free && hand.end(now) },
          { keys: ['q'], pad: 4, run: now => hand.foe(-1, now) }, { keys: ['e'], pad: 5, run: now => hand.foe(1, now) },
          { keys: ['w'], pad: 6, run: now => hand.part(-1, now) }, { keys: ['s'], pad: 7, run: now => hand.part(1, now) },
          { button: '+ Experience', title: 'A little experience: the line fills, then a lamp lights (G)', keys: ['g'], pad: 8, run: now => hand.gain(X.gain.press, now) },
          { button: '+ 3 lamps', title: 'An award for three lamps at once (H)', keys: ['h'], run: now => hand.gain(X.gain.big, now) },
          { button: 'New level', title: 'Enough for a new level (L)', keys: ['l'], pad: 9, run: now => hand.level(now) }
        ]
      }
    };
  }
});
})();
