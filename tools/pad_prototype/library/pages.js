/* The library, part 3: a page of the interface as a scene. The scene says what its state is, what it draws and what a button does; focus, layers, holding, touch, the repeat of a held direction and the example are done here.
   The example is the same page with pressed buttons: `steps` are played from the beginning up to the moment that is shown, so the time line can be moved by hand. */
(() => {
'use strict';
const PP = window.PadPrototype, DIRS = { up: [0, -1], down: [0, 1], left: [-1, 0], right: [1, 0] }, TICK = 20, BUTTONS = ['A', 'B', 'X', 'Y', 'LB', 'RB', 'LT', 'RT', 'View', 'Menu', 'LS', 'RS'];
// Options of the game that a scene follows, by the key their line has in the scene `system`: the number of the value. They last while the page is open.
PP.options = { answers: 0, empty: 0, pause: 1, spell: '9' };      // spell: how one spell is drawn, by the number of the style in the scene `character`

// The pages on LB and RB and the scene each opens. A page without its scene yet says so.
PP.pages = [['Inventory', 'bag'], ['Character', 'character'], ['Logbook', 'logbook'], ['Map', 'map'], ['Rest', 'rest'], ['Fate', 'fate']].map(([title, scene]) => ({ title, scene }));

/* The place a direction goes to, by the rule of the game (src/Arcanum.Presentation/Pad/PadFocus.cs): the nearest one whose middle lies ahead; a gap to the side counts three times.
   When nothing lies ahead, a list in one line goes round to its other end, a grid does not, and neither does a direction that is held (`again`).
   A row that is scrolled away is reached only from its own list. Null when there is none. */
const AHEAD = 4, OVERLAP = 8;
PP.next = (places, from, dir, again = false) => {
  const along = p => dir === 'up' ? [-p.y - p.h, -p.y, p.x, p.x + p.w] : dir === 'down' ? [p.y, p.y + p.h, p.x, p.x + p.w] : dir === 'left' ? [-p.x - p.w, -p.x, p.y, p.y + p.h] : [p.x, p.x + p.w, p.y, p.y + p.h];      // near, far, and the two edges across
  const A = along(from), mine = p => p.list !== undefined && p.list === from.list; let best = null, low = Infinity;
  for (const p of places) {
    if (p.id === from.id || p.hidden && !mine(p)) continue; const B = along(p), ahead = B[0] - A[1]; if (B[0] + B[1] - A[0] - A[1] <= 2 * AHEAD || ahead < -OVERLAP) continue;
    const score = Math.max(0, ahead) + Math.max(0, B[2] - A[3], A[2] - B[3]) * 3 + Math.abs(B[2] + B[3] - A[2] - A[3]) / 2 * .35; if (score < low) { low = score; best = p; }
  }
  if (best || again) return best; const line = places.filter(mine).map(p => [p, along(p)]).sort((a, b) => a[1][0] - b[1][0]);
  return line.length < 2 || line.some(([, B], i) => i && B[0] < line[i - 1][1][1] - OVERLAP) || line[0][0].id === from.id ? null : line[0][0];
};

// One going of a page: its state and what the library keeps beside it. The example has one, the free hand another.
const AIMED = ['A', 'X', 'Y', 'View'];
class Run {
  constructor(page, art, live) { Object.assign(this, { page, art, live }); this.clear(0); }
  clear(now) { Object.assign(this, { now, state: null, lists: {}, changes: {}, down: {}, done: {}, home: {}, aim: {}, layers: [], left: null, said: null, places: [], choice: null }); }
  begin(now, choice) { this.clear(now); this.choice = choice; this.state = this.page.begin(this); this.layers = [{ name: this.page.layer || 'page', focus: null, since: -1e9, opened: now, from: null }]; this.look(); if (this.page.first) { this.focus(this.page.first, true); this.look(); } }
  get top() { return this.layers[this.layers.length - 1]; }
  get focused() { return this.top.focus; }

  // What a scene calls from press, release, hold and sticks:
  focus(id, quiet) { const L = this.top, old = this.places.find(p => p.layer === L.name && p.id === L.focus); if (L.focus === id) return; L.focus = id; L.from = quiet || !old ? null : old; L.since = quiet ? -1e9 : this.now; }
  open(name, first = null) { this.left = null; this.layers.push({ name, focus: first, since: -1e9, opened: this.now, from: null }); }
  close() { if (this.layers.length > 1) { const L = this.layers.pop(); this.left = { ...L, closed: this.now }; } else this.leave(); }
  is(name) { return this.top.name === name; }
  changed(name) { this.changes[name] = this.now; }
  tell(text) { this.said = { text, until: this.now + 5000 }; }
  leave(word) { if (!this.live || !this.go('play', word)) this.tell(word && word.say || 'Back to the world'); }
  // Opens the sheet of a paper. Who reads on comes back to this going of the page as it stands: its state, its layer and its focus. say: what the sheet tells first. In the example nothing opens; it is told.
  read(thing, say = '') { const name = PP.things[thing].name; this.look(); if (!this.go('reading', { thing, say, back: this })) this.tell(say ? `${say}, and you read it` : `You read ${name}`); }
  // Takes up where the other going of the same page was left.
  resume(old, now) { Object.assign(this, { now, state: old.state, lists: old.lists, changes: {}, down: {}, done: {}, home: {}, left: null, said: null, places: old.places, layers: [{ ...old.layers[0], since: -1e9, from: null }] }); }
  // To another scene, with a word for its enter(run, word, state). false: there is none yet, or this is the example.
  go(scene, word) { return this.live && PP.visit(scene, undefined, word); }
  turn(i) { const p = PP.pages[i]; if (p.scene === this.page.id) return; if (!this.live) this.tell('To ' + p.title); else if (!PP.visit(p.scene)) this.tell(p.title + ' has no scene yet'); }

  // Draws nothing and learns where everything stands now; a focus whose place is gone goes to the nearest one.
  look() {
    const old = this.places, ui = new PP.Ui(null, this.art, this.choice, this, this.now); this.page.draw(ui, this.state); this.places = ui.places; const L = this.top, here = this.standing();
    if (here.length && !here.some(p => p.id === L.focus)) { const was = old.find(p => p.layer === L.name && p.id === L.focus); let to = here[0]; if (was) { const far = p => Math.hypot(p.x - was.x, p.y - was.y) + (p.list === was.list && p.field === was.field ? 0 : 4000); to = here.reduce((a, b) => far(b) < far(a) ? b : a); } L.focus = to.id; L.from = null; L.since = -1e9; const again = new PP.Ui(null, this.art, this.choice, this, this.now); this.page.draw(again, this.state); this.places = again.places; }
    // A, X, Y and View held act on what has the focus: once it goes elsewhere, or what had it is gone, the hold is off and letting go does nothing either, not even when the focus comes back.
    for (const b of AIMED) if (this.down[b] !== undefined && this.home[b]) { if (!(b in this.aim)) this.aim[b] = L.focus; else if (this.aim[b] !== L.focus && !this.done[b]) this.home[b] = null; }
  }
  standing() { return this.places.filter(p => p.layer === this.top.name && !p.aside); }
  place(id = this.focused) { return this.places.find(p => p.layer === this.top.name && p.id === id) || null; }

  // again: a direction that is held and repeats. One that the page names in `cross` is a button like the others while only the page is open: it has a hold and a release, and does not repeat.
  press(b, now, again = false) {
    this.now = now; if (again && this.down[b] !== undefined) return; if (!DIRS[b] || !again && this.page.cross && this.page.cross.includes(b) && this.layers.length === 1) { this.down[b] = now; this.done[b] = false; this.home[b] = this.top; delete this.aim[b]; }
    const at = this.place(), did = this.page.press && this.page.press(this, b, this.state, again);
    if (!did) { if (DIRS[b]) { const to = at && (this.page.next || PP.next)(this.standing(), at, b, again, this); if (to) this.focus(to.id); } else if (b === 'A') { if (at && at.press && !at.off) at.press(); } else if (b === 'B') this.close(); else if (this.page.tab && this.layers.length === 1) { const n = PP.pages.length, i = PP.pages.findIndex(p => p.scene === this.page.id); if (b === 'LB') this.turn((i + n - 1) % n); else if (b === 'RB') this.turn((i + 1) % n); else if (b === 'View') this.leave(); } }
    this.look();
  }
  // How long a button has to be held here: the scene may ask for more where something is lost by it.
  long(b) { return this.page.long && this.page.long(this, b, this.state) || PP.motion.hold; }
  // A button that was not pressed here, or was dropped, is not let go here either.
  release(b, now) { this.now = now; if (this.down[b] === undefined) return; const held = now - this.down[b], was = this.done[b], here = this.home[b] === this.top; delete this.down[b]; delete this.done[b]; delete this.home[b]; if (this.page.release) { this.page.release(this, b, this.state, { held, was, here }); this.look(); } }
  // The page lost the hand: what is held is forgotten, without its hold and without its release. Only LT, which shifts the buttons as long as it is held, is let go as after a hold: else A and B would stay shifted.
  drop() { const LT = this.down.LT, was = this.done.LT; this.down = {}; this.done = {}; this.home = {}; if (LT !== undefined && this.page.release) { this.page.release(this, 'LT', this.state, { held: Math.max(this.long('LT'), this.now - LT), was }); this.look(); } }
  update(now, sticks, ms) {
    this.now = now; let own = false;
    for (const b in this.home) if (this.home[b] !== this.top) this.home[b] = null;      // another layer came or went: what was held then is no hold any more, not even back there
    for (const b in this.down) if (!this.done[b] && this.home[b] === this.top && now - this.down[b] >= this.long(b)) { this.done[b] = true; if (this.page.hold) { this.page.hold(this, b, this.state); this.look(); } }
    if (sticks && this.page.sticks) { own = !!this.page.sticks(this, sticks, ms, this.state); if (own || sticks.right[0] || sticks.right[1]) this.look(); } if (this.said && now > this.said.until) this.said = null; return own;
  }
  // A finger or the mouse. Gives back whether something lies there.
  under(x, y) { return [...this.places].reverse().find(p => p.layer === this.top.name && !p.hidden && x >= p.x && x < p.x + p.w && y >= p.y && y < p.y + p.h) || null; }
  point(x, y, now) { this.now = now; this.look(); const p = this.under(x, y); if (p && !p.aside && p.id !== this.focused) { this.focus(p.id); this.look(); } return p; }
  touch(x, y, now) { const p = this.point(x, y, now); if (!p) { if (this.page.touch) { this.page.touch(this, x, y, this.state); this.look(); } return; } if (p.button) { if (/^D./.test(p.button)) p.button = p.button.slice(1); this.press(p.button, now); if (p.hold && this.home[p.button] === this.top && this.page.hold) { this.done[p.button] = true; this.page.hold(this, p.button, this.state); this.look(); } this.release(p.button, now); } else if (p.aside) { if (p.press) p.press(); this.look(); } else { this.press('A', now); this.release('A', now); } }

  paint(stage, now, choice) {
    this.now = now; if (this.choice !== choice) { const other = JSON.stringify(this.choice) !== JSON.stringify(choice); this.choice = choice; if (other) this.look(); }
    const c = stage.getContext('2d'), k = stage.width / 1920, tall = stage.height / k; c.setTransform(1, 0, 0, 1, 0, 0); c.globalAlpha = 1; c.fillStyle = '#000'; c.fillRect(0, 0, stage.width, stage.height); c.setTransform(k, 0, 0, k, 0, (tall - 1080) / 2 * k);
    const ui = new PP.Ui(c, this.art, choice, this, now); this.page.draw(ui, this.state); ui.raise();
    if (this.said && !this.page.tells) { const P = ui.places.filter(p => p.id.startsWith('prompt ')); ui.notice(this.said.text, P.length ? Math.min(...P.map(p => p.x)) : 1824); } return ui;
  }
}

/* The example: [ms, what] with what a button or a direction; [ms, 'X', 600] holds it for so long; [ms, { left: [x, y], right: [x, y] }, 500] leans the sticks. */
class Example {
  constructor(page, art) { this.page = page; this.run = new Run(page, art, false); this.key = null; }
  events() { const E = []; for (const [t, what, long = 60] of this.page.steps || []) if (typeof what === 'string') { E.push([t, 'press', what]); if (!DIRS[what] || this.page.cross && this.page.cross.includes(what)) E.push([t + long, 'release', what]); } else E.push([t, 'lean', what], [t + long, 'lean', null]); return E.sort((a, b) => a[0] - b[0]); }
  seek(t, choice) {
    const L = this.page.numbers.loop.length, round = Math.floor(t / L), start = round * L, key = JSON.stringify({ ...choice, theme: '' }) + round;
    if (key !== this.key || t < this.at) { this.key = key; this.list = this.events(); this.i = 0; this.at = start; this.lean = null; this.run.begin(start, choice); }
    while (this.at < t) {      // small equal steps, so a moment looks the same however it was reached
      const to = Math.min(t, this.at + TICK - (this.at - start) % TICK), whole = (to - start) % TICK === 0;
      while (this.i < this.list.length && start + this.list[this.i][0] <= to) { const [when, what, b] = this.list[this.i++]; if (what === 'lean') this.lean = b; else this.run[what](b, start + when); }
      if (whole) this.run.update(to, { left: [0, 0], right: [0, 0], ...this.lean }, TICK); this.at = to;
    }
  }
  frame(stage, t, choice) { this.seek(t, choice); this.run.paint(stage, t, choice); }
}

PP.Run = Run;      // for a scene that is no page but shows something of the library over its own picture, as the fight does
/* page: { id, title, numbers, elements, steps, begin(), draw(ui, state), press(run, button, state), ... }; tells: it shows run.said itself; leans: 'left': the keys I J K L walk instead of moving the view; note: a line above the list, what here is new against the game; see docs/ui/console-interface/pad-prototype.md. */
PP.page = page => PP.add({
  ...page, view: page.view || { w: 1920, h: 1080 }, sizes: true,
  open(art) {
    const example = new Example(page, art), run = new Run(page, art, true), keys = { A: ['enter', ' '], B: ['escape', 'backspace'], X: ['x'], Y: ['t'], LB: ['q'], RB: ['e'], LT: ['w'], RT: ['s'], View: ['v', 'tab'], Menu: ['m'], LS: ['z'], RS: ['r'] };
    return {
      inside: { run, example },
      example: (stage, t, choice) => example.frame(stage, t, choice),
      free: {
        repeat: PP.repeat, help: page.help || 'Mouse, arrows or left stick: the focus; I J K L or right stick. <b>Enter A</b>, <b>Esc B</b>, <b>X</b>, <b>T Y</b>, <b>Q E LB RB</b>, <b>W S LT RT</b>, <b>V View</b>, <b>M Menu</b>, <b>Z R</b> the sticks pressed, <b>F</b> full screen.',
        start: (now, choice, word) => { if (!run.state) run.begin(now, choice); else if (run.layers.length === 1) run.top.opened = now; if (word && word.resume) { run.resume(word.resume, now); run.choice = choice; run.look(); } else if (page.enter && word !== undefined) { run.now = now; page.enter(run, word, run.state); run.look(); } },      // a page that is opened again opens anew; word: what the scene before said to it
        update: (now, sticks, ms) => run.update(now, sticks, ms),
        frame: (stage, now, choice) => run.paint(stage, now, choice),
        step: ([dx, dy], now, again) => { const b = dy ? (dy > 0 ? 'down' : 'up') : dx > 0 ? 'right' : 'left'; for (const d in DIRS) if (d !== b) run.release(d, now); run.press(b, now, again); }, rest: now => { for (const d in DIRS) run.release(d, now); }, drop: () => run.drop(),
        point: (x, y, now) => run.point(x, y, now), press: (x, y, now) => run.touch(x, y, now),
        actions: BUTTONS.map((b, i) => ({ keys: keys[b], pad: i, cancel: b === 'B', run: now => run.press(b, now), up: now => run.release(b, now) }))
      }
    };
  }
});
PP.repeat = { repeatFirst: 250, repeatNext: 110, stickPress: 0.5, stickRelease: 0.35 };
})();
