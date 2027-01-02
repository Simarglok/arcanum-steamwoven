/* The scene `play`: the world with its HUD and the ten slots. The left stick walks, the nearest one is named and A does what the plate says: it leads to the scenes trade and search; View opens the bag. What each button does is the game's of today (PadWorldPage, PadSlotsPage). */
(() => {
'use strict';
const PP = window.PadPrototype, { T, people } = window.PlayWorld, { place, draw } = PP.ground, Hud = window.PlayHud, M = PP.measures, ids = Object.keys(people);
const far = (s, id) => Math.hypot(people[id].x - s.x, (people[id].y - s.y) * 1.6), nearest = s => ids.filter(id => far(s, id) < T.reach).sort((a, b) => far(s, a) - far(s, b))[0] || null, other = (run, scene, title) => { if (!run.go(scene)) run.tell(run.live ? title + ' has no scene yet' : 'To ' + title); };
const message = (s, text) => { s.messages = [...s.messages.filter(m => m !== text), text].slice(-3); };
function reach(run, s, id) { const p = people[id]; if (s.fights && p.living) { run.tell('The fight has a scene of its own: Marks of a fight'); return; } if (!run.go(...p.to)) run.tell(`${p.act}: ${p.name}`); }
// A walks up first when the target is not near; the stick or B stops him.
const goTo = (run, s, id) => { if (far(s, id) <= T.near) reach(run, s, id); else s.goal = id; };
const ASKS = { grenade: 'where do you throw it?', scroll: 'on what?', lockpicks: 'what do you want to open?' };
function use(run, s, i) {
  const b = s.slots[i]; if (!b) { run.tell('Empty. Fill it in the bag or on the page of spells with Y.'); return; } if (b.off) { run.tell(`${b.name}: ${b.note}`); return; }
  if (b.note === 'to wear') { run.tell(`You now wear ${b.name}`); return; } if (!b.count) { run.tell(`${b.name}: on whom?`); return; }
  const t = PP.things[b.thing]; if (ASKS[b.thing]) { run.tell(`${t.name}: ${ASKS[b.thing]}`); return; }      // spent only when the target is chosen
  b.count--; b.note = b.count + ' left'; if (!b.count) s.slots[i] = null; if (b.thing === 'salve') s.health = Math.min(30, s.health + 4); if (b.thing === 'blue-potion') s.fatigue = 36; run.changed('slot'); run.tell(`You used ${b.name}`);
}
function menu(run, s, id) {
  const p = people[id], go = to => () => { if (!run.go(...to)) run.tell('To ' + to[0]); }; PP.more(run, s, p.name, p.living ? [[p.act, '', go(p.to)], ['Trade', '', go(['trade'])], ['Attack', '', () => run.tell('The fight has a scene of its own: Marks of a fight')], ['Pick the pocket', '', go(['search', { kind: 'pocket' }])], ['Look closely', '', () => message(s, 'A merchant in a good coat. He counts his coins twice.')]] : [[p.act, '', go(p.to)], ['Look closely', '', () => message(s, id === 'chest' ? 'The lock has been forced. The lid is not quite shut.' : 'He has been dead for a day at most.')], ['Without walking up', 'out of reach', () => {}, true]]);
}

PP.page({
  id: 'play', title: 'Play screen', tells: true, numbers: T, pictures: { shared: ['things', 'world'] },
  elements: [['slots', 'Slots'], ['target', 'The target']],
  leans: 'left',
  steps: [[200, { left: [.9, -.45] }, 800], [4200, 'right'], [5000, 'right'], [6000, 'X'], [7600, 'LT', 1900], [9800, 'A', 700], [10800, 'down'], [11300, 'down'], [12000, 'B'], [12500, 'A']],
  note: 'New against the game: slots as pictures alone (2), the target\u2019s plate in one place (4).',
  help: 'Left stick or <b>I J K L</b>: walk. Arrows: <b>left right</b> the next target. <b>Enter A</b>, held: all that can be done; <b>Esc B</b> drops the target, <b>V View</b> the bag, <b>X T E S</b> slots, <b>W LT</b> six more, <b>Q LB</b> combat, <b>Z</b> prowl, <b>R</b> zoom, <b>F</b> full screen.',
  begin: () => ({ x: 800, y: 740, left: false, zoom: 1, view: [0, 0], health: 22, fatigue: 31, slots: PP.slots(), six: false, keeps: false, goal: null, dropped: null, messages: ['Somewhere behind the rocks a shutter falls closed.'] }),
  enter(run, word, s) { Object.assign(s, { six: false, goal: null }); while (run.layers.length > 1) run.layers.pop(); if (word && word.say) run.tell(word.say); },

  draw(ui, s) {
    ui.layer('page', () => {
      const focus = ui.level.focus, chosen = people[focus] ? focus : null; draw(ui, s, people); const [x, y, k] = place(s, s.x, s.y); ui.place('ground', x - 30, y - 130 * k, 60, 130 * k, { over: true, aside: !!chosen });
      for (const id of ids) { const p = people[id], [a, b] = place(s, p.x, p.y), w = Math.max(48, p.w * k), h = Math.max(48, p.h * k), seen = a > M.left && a < T.right && b > 60 && b < M.bottom; ui.place(id, a - w / 2, b - h, w, h, { over: true, hidden: !seen, aside: !seen && id !== chosen }); }
      Hud.signs(ui, s); Hud.values(ui, s); Hud.strip(ui, s); if (chosen && !s.six && ui.run.is('page')) Hud.target(ui, s, chosen); Hud.slots(ui, s); if (!ui.run.is('page') || s.six) return;
      ui.prompts([...(chosen ? [['A', 'Hold: more', { held: ui.held('A') }], ['B', s.goal ? 'Stop' : 'Drop target']] : [['Dright', 'Next']]), ['LB', s.fights ? 'End combat' : 'Combat'], ['Dup', 'Nearby'], ['Ddown', 'Companions']], M.inner - 280 * ui.size - 24);
    });
    ui.boxes(s);
  },
  // Left and right go through the targets as they stand on the screen.
  next(places, from, dir, again, run) { if (run.layers.length > 1) return PP.next(places, from, dir, again); if (dir === 'up' || dir === 'down') return null; const L = places.filter(p => people[p.id]).sort((a, b) => a.x - b.x), i = L.findIndex(p => p.id === from.id); return L.length ? i < 0 ? dir === 'right' ? L.find(p => p.x > from.x) || L[0] : [...L].reverse().find(p => p.x < from.x) || L[L.length - 1] : L[(i + (dir === 'right' ? 1 : L.length - 1)) % L.length] : null; },

  press(run, b, s, again) {
    if (PP.boxes(run, b, s)) return true; if (run.layers.length > 1) return false; const id = people[run.focused] ? run.focused : null;
    if (b === 'LT') { if (s.six) { s.six = false; s.shut = true; } else Object.assign(s, { six: true, keeps: false, used: false, shut: false }); return true; }
    if (b === 'up' || b === 'down') { s.six = false; if (!again && !(b === 'up' && run.go('nearby', {}))) other(run, 'companions', b === 'up' ? 'Nearby' : 'Companions'); return true; }
    if (s.six) { const at = b === 'left' ? 0 : b === 'right' ? 5 : Hud.BUTTONS.indexOf(b, 4); if (at >= 0 && !again) { if (b === 'left') use(run, s, 0); else if (b === 'right') run.tell('Scroll of Unlocking: on what?'); else use(run, s, at); s.used = true; if (s.keeps) s.six = false; return true; } }
    const slot = Hud.BUTTONS.indexOf(b); if (slot >= 0 && slot < 4) { use(run, s, slot); return true; }
    if (b === 'A') { s.armed = !!id; return true; } if (b === 'B') { if (s.goal) s.goal = null; else if (id) { s.dropped = id; run.focus('ground'); } return true; }
    if (b === 'left' || b === 'right') { s.goal = null; s.dropped = null; return false; } if (b === 'LB') { s.fights = !s.fights; return true; } if (b === 'LS') { s.prowls = !s.prowls; return true; }
    if (b === 'RS') { s.zoom = T.zooms[(T.zooms.indexOf(s.zoom) + 1) % T.zooms.length]; return true; } if (b === 'View') { other(run, 'bag', 'Inventory'); return true; } if (b === 'Menu') { other(run, 'system', 'The menu'); return true; } return true;
  },
  // A acts when it is let go, since held it opens all that can be done. LT let go after a while closes the six, a tap keeps them for one use.
  hold(run, b, s) { const id = run.focused; if (b === 'A' && s.armed && people[id] && run.is('page')) { s.armed = false; menu(run, s, id); } },
  release(run, b, s, { held }) { if (b === 'A' && s.armed) { s.armed = false; if (people[run.focused] && run.is('page')) goTo(run, s, run.focused); } if (b === 'LT' && s.six && !s.shut) { if (held >= 300 || s.used) s.six = false; else s.keeps = true; } },

  sticks(run, { left, right }, ms, s) {
    if (run.layers.length > 1) return false; const lean = Math.hypot(...left), q = ms / 1000; let moved = false; const step = (dx, dy, speed) => { s.x = Math.max(330, Math.min(1500, s.x + dx * speed * q)); s.y = Math.max(380, Math.min(960, s.y + dy * speed * q * .62)); if (Math.abs(dx) > .1) s.left = dx < 0; moved = true; };
    if (lean > .2) { s.goal = null; step(left[0] / lean, left[1] / lean, s.prowls ? T.walk * .6 : lean > .95 ? T.run : T.walk); }
    else if (s.goal) { const p = people[s.goal], dx = p.x - s.x, dy = (p.y + 24 - s.y) / .62, d = Math.hypot(dx, dy); if (far(s, s.goal) <= T.near || d < 8) { const id = s.goal; s.goal = null; reach(run, s, id); run.look(); } else step(dx / d, dy / d, T.run); }
    if (Math.hypot(...right) > .2) { s.view = PP.ground.view({ ...s, view: s.view.map((v, i) => v + right[i] * 700 * q) }); moved = true; } else if (moved) s.view = s.view.map(v => v * Math.pow(.02, q));
    if (moved && lean > .2) { const id = nearest(s); if (id !== s.dropped) s.dropped = null; const to = id && id !== s.dropped ? id : null; if (to && run.focused !== to) run.focus(to); else if (!to && people[run.focused] && far(s, run.focused) > T.reach * 1.25) run.focus('ground'); } if (moved) run.look(); return lean > .2;
  }
});
})();
