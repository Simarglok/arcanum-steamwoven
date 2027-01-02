/* The scene `fight`: joins its numbers (marks.js), the example turn (turn.js) and the drawing (draw.js) to the page, and says what the hands can do. */
(() => {
'use strict';
const PP = window.PadPrototype, T = window.FIGHT_MARKS, S = window.FightScene, VIEW = window.FightView, X = T.experience;
const commands = [['move', 'Move & strike'], ['shoot', 'Shoot'], ['throw', 'Throw'], ['spell', 'Spell']];
const needs = { reach: 'move', way: 'move', target: 'move', area: 'throw', spell: 'spell', shot: 'shoot' };
const toCell = ([dx, dy]) => dx && dy ? [(dx + dy) / 2, (dx - dy) / 2] : [dx + dy, dx - dy];

PadPrototype.add({
  id: 'fight', title: 'Marks of a fight', numbers: T, view: VIEW, plain: window.fightPlain,
  situations: PP.active.situations,
  elements: [['reach', 'Reach'], ['way', 'Way'], ['target', 'Target'], ['area', 'Area'], ['spell', 'Spell on one'], ['shot', 'Line of fire'], ['order', 'Order of turns'], ['points', 'Points']],
  pictures: {
    shared: ['signs', 'spells'], own: ['wear', 'coals'],
    game: ['face-hero', 'face-virgil', 'ground', 'hero', 'man', 'wolf', ...S.front.map(([n]) => 'front-' + n)]
  },
  open(art) {
    const draw = new window.FightDraw(art), loop = new S.Loop(), hand = new S.Hand(); loop.tracks.id = 'loop'; hand.tracks.id = 'hand';
    const cell = (x, y) => {        // the cell under a place on the picture; a body is taller than its cell
      const s = hand.state; y += VIEW.top;
      for (const w of ['wolf', 'grey', 'bandit', 'scout']) { const [a, b] = S.pos(...s.cells[w]), q = S.kinds[S.people[w].kind].box; if (x > a + q[0] && x < a + q[2] && y > b + q[1] && y < b + q[3]) return s.cells[w]; }
      return S.at(x, y);
    };
    function command(c, now) {
      hand.command(c, now); if (c !== 'shoot' && c !== 'spell') return;
      const w = Object.keys(hand.state.cells).find(k => S.same(hand.state.cells[k], hand.state.cursor)); if (hand.free && (!w || S.people[w].side !== 'foe')) hand.foe(1, now);
    }
    // The active spells over health, from the library. While they are open every button is theirs; the cross down leads to them, held, and pressed it aims lower, as in the game.
    const at = choice => { const V = T.vitals, c = draw.corner(choice); return { x: V.x * 1.5, foot: (c.y - T.active.over) * 1.5, w: V.width * 1.5 }; }, over = mine => PP.active.over(art, { at, may: () => mine().turn === 'hero', down: now => hand.part(1, now) });
    const shown = over(() => loop.state), led = over(() => hand.state); let stood = 0;
    const spells = (stage, run, now, choice) => { if (run.choice !== choice) { run.choice = choice; if (!run.state) run.begin(now, choice); } run.now = now; const c = stage.getContext('2d'), ui = new PP.Ui(c, art, choice, run, now), k = stage.width / 1920; c.setTransform(k, 0, 0, k, 0, 0); run.page.draw(ui, run.state); ui.raise(); c.setTransform(1, 0, 0, 1, 0, 0); };
    const open = () => led.layers.length > 1, ways = { '0,1': 'down', '0,-1': 'up', '1,0': 'right', '-1,0': 'left' }, lead = (d, now, again) => led.press(ways[d.join()] || (d[0] > 0 ? 'right' : 'left'), now, again);
    const key = (b, q) => ({ ...q, run: now => { if (open()) led.press(b, now); else if (q.run) q.run(now); }, up: now => led.release(b, now) }), only = q => ({ ...q, run: now => { if (!open()) q.run(now); } }), finger = (x, y) => [x * 1.5, y * 1.5];
    return {
      inside: { draw, loop, hand, led },       // for the checks
      example(stage, t, choice) { if (!shown.state || shown.choice !== choice) shown.begin(Math.floor(t / T.loop.length) * T.loop.length, choice); else if (Math.floor(t / T.loop.length) !== stood) shown.state.spells.seen = Math.floor(t / T.loop.length) * T.loop.length; stood = Math.floor(t / T.loop.length); draw.spells = shown; shown.now = t; loop.seek(t); draw.frame(stage, t, loop.tracks, loop.state, choice); spells(stage, shown, t, choice); },
      free: {
        repeat: T.cursor,
        start: (now, choice) => { if (!hand.state) hand.start(now); if (!led.state) led.begin(now, choice); },
        update: now => { hand.update(now); led.update(now); if (open() && hand.state.turn !== 'hero') led.close(); },
        frame: (stage, now, choice) => { draw.spells = led; led.now = now; draw.frame(stage, now, hand.tracks, hand.state, choice); spells(stage, led, now, choice); },
        step: (d, now, again) => { if (open()) lead(d, now, again); else hand.step(toCell(d), now); },
        cross: (d, now, again) => { if (open() || d[1] > 0) lead(d, now, again); else if (!again) { if (d[0]) hand.foe(d[0], now); else hand.part(-1, now); } },
        rest: now => led.release('down', now), drop: () => led.drop(),
        place: () => hand.state.cursor, back: (place, now) => hand.point(place, now),
        point: (x, y, now) => { if (open()) led.point(...finger(x, y), now); else hand.point(cell(x, y), now); },
        press: (x, y, now) => { led.now = now; led.look(); if (open() || led.under(...finger(x, y))) { led.touch(...finger(x, y), now); return; } const c = cell(x, y); if (S.same(c, hand.state.cursor)) hand.confirm(now); else hand.point(c, now); },
        wheel: (by, now) => { if (!open()) hand.part(by, now); },
        picked: (element, now) => { const c = needs[element]; if (c && hand.free && hand.state.command !== c) command(c, now); },
        help: 'Mouse, arrows or left stick: cursor. The cross: next foe, part of the body. <b>Enter / A</b> confirm, <b>Esc / B</b> cancel, <b>Q E / LB RB</b> next foe, <b>W S / LT RT</b> part of the body, <b>1\u20134 / X</b> what you do, <b>T / Y</b> end the turn, <b>O</b>, the cross held down: the active spells, <b>G H</b> experience, <b>L</b> new level, <b>F</b> full screen.',
        actions: [
          ...commands.map(([c, button], i) => only({ button, keys: [i + 1 + ''], on: () => !!hand.state && hand.state.command === c, run: now => command(c, now) })),
          key('A', { keys: ['enter', ' '], pad: 0, run: now => hand.confirm(now) }),
          key('B', { keys: ['escape', 'backspace'], pad: 1, cancel: true, run: now => hand.cancel(now) }),
          key('X', { keys: ['x'], pad: 2, run: now => { const i = commands.findIndex(([c]) => c === hand.state.command); command(commands[(i + 1) % 4][0], now); } }),
          only({ keys: ['t'], pad: 3, run: now => hand.free && hand.end(now) }),
          only({ keys: ['q'], pad: 4, run: now => hand.foe(-1, now) }), only({ keys: ['e'], pad: 5, run: now => hand.foe(1, now) }),
          only({ keys: ['w'], pad: 6, run: now => hand.part(-1, now) }), only({ keys: ['s'], pad: 7, run: now => hand.part(1, now) }),
          { button: 'Active spells', title: 'The cross held down does the same (O)', keys: ['o'], run: now => { if (!open() && hand.state.turn === 'hero') { led.now = now; PP.active.open(led, led.state); led.look(); } } },
          { button: '+ Experience', title: 'A little experience: the line fills, then a lamp lights (G)', keys: ['g'], pad: 8, run: now => hand.gain(X.gain.press, now) },
          { button: '+ 3 lamps', title: 'An award for three lamps at once (H)', keys: ['h'], run: now => hand.gain(X.gain.big, now) },
          { button: 'New level', title: 'Enough for a new level (L)', keys: ['l'], pad: 9, run: now => hand.level(now) }
        ]
      }
    };
  }
});
})();
