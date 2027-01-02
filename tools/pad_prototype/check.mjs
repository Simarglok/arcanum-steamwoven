// The checks of the prototype of the gamepad's interface, in headless Chrome without a package and without the game's art:
//   node tools/pad_prototype/check.mjs [--only kit,library,styles,first,plates,pages,things,sheets,ways,choice,hands]
//   node tools/pad_prototype/check.mjs --only styles,pages --scene rest,fate     styles and pages of these scenes alone
//   node tools/pad_prototype/check.mjs --pictures FOLDER [--at MS,MS] [--art] [LINE ...]     pictures of choices at moments of the example; never into git
//   node tools/pad_prototype/check.mjs --pace [--art] [LINE ...]                             frames a second over one whole example
import { spawn } from 'node:child_process';
import { mkdirSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { launch } from './browser.mjs';

const here = dirname(fileURLToPath(import.meta.url)), given = process.argv.slice(2);
const flag = name => { const i = given.indexOf(name); if (i < 0) return false; given.splice(i, 1); return true; };
const value = name => { const i = given.indexOf(name); return i < 0 ? null : given.splice(i, 2)[1]; };
const art = flag('--art'), pace = flag('--pace'), folder = value('--pictures'), at = value('--at'), only = value('--only')?.split(','), one = value('--scene')?.split(',');
// All of it: three browsers side by side, each with its own part.
if (!folder && !pace && !only) {
  const parts = ['kit,library,styles,pages', 'first,plates,choice,things', 'hands,sheets,ways'].map(part => new Promise(done => { let said = ''; const run = spawn(process.execPath, [fileURLToPath(import.meta.url), '--only', part, ...(art ? ['--art'] : [])]); for (const s of [run.stdout, run.stderr]) s.on('data', d => said += d); run.on('close', code => done([code, said])); }));
  const all = await Promise.all(parts), bad = all.filter(([code]) => code !== 0).length;
  for (const [, said] of all) process.stdout.write(said.replace(/^PAD PROTOTYPE PASS\n/m, ''));
  console.log(bad ? `PAD PROTOTYPE FAIL in ${bad} of ${all.length} parts` : 'PAD PROTOTYPE PASS'); process.exit(bad ? 1 : 0);
}
const LEAST_SEEN = 0.7;          // of the pixels of a mark at rest, on the first frame after a move
const MOST_OLD = 50;             // of a thousand pixels of a mark: how many more lie outside of it after a move than when it opens (the accent alone), so what is left of the old place; 19 on a Mac, 29 on GitHub's Linux

const url = (line = '') => pathToFileURL(join(here, 'index.html')).href + (art ? '' : '?plain') + line;
// Reading pixels needs the flag: without it a page opened as a file may draw its pictures but not read them back.
const page = await launch({ flags: ['--allow-file-access-from-files'], ready: 'window.ready || document.querySelector("#bad")?.hidden === false' });
const faults = [], fault = s => { faults.push(s); console.log('  FAULT ' + s); };
const open = async (line = '') => { await page.run('setTimeout(() => location.href = "about:blank"), 0');      // asked for, not done at once: the answer would be lost with the page
  await page.until('location.href === "about:blank"'); await page.open(url(line)); if (!(await page.run('!!window.ready'))) throw new Error(await page.run('document.querySelector("#bad").textContent')); };
const want = name => !only || only.includes(name), mine = ids => one ? ids.filter(id => one.includes(id)) : ids;

// ---- every picture of the game is named for the script that brings it, every part of the kit and every colour can be had
async function kit() {
  const real = JSON.parse(readFileSync(join(here, '../../assets/pad-kit/parts.json'))), source = JSON.parse(readFileSync(join(here, 'sources.json')));
  const mine = await page.run('({ game: Object.fromEntries([...PadPrototype.scenes.filter(s => s.pictures?.game).map(s => [s.id, s.pictures.game]), ...Object.entries(PadPrototype.shared).map(([g, s]) => [g, s.names])]), corner: window.FIGHT_MARKS.plate.corner, roles: Object.keys(PadPrototype.roles).flatMap(r => ["wood", "glass"].filter(t => !/^#/.test(PadPrototype.themes[t][PadPrototype.roles[r]])).map(t => t + " " + r)) })');
  if (mine.corner !== real.plate.cut * 2) fault(`the plates of the fight cut ${mine.corner} pixels, the kit ${real.plate.cut * 2}`); for (const r of mine.roles) fault('no colour for the role ' + r);
  for (const id of new Set([...Object.keys(mine.game), ...Object.keys(source)])) if ([...(mine.game[id] ?? [])].sort().join() !== [...(source[id]?.names ?? [])].sort().join()) fault(`the pictures of ${id} are not those of sources.json`);
  return `${Object.keys(real).length} parts, ${Object.keys(mine.game).length} groups of pictures of the game`;
}

// ---- every style of every element, with its finishes and variants, in both themes and every motion, over the whole example
async function styles() {
  const ids = mine(await page.run('PadPrototype.scenes.map(s => s.id)')), said = [];
  for (const id of ids) {
    await open(`#${id}:`);
    const r = await page.run(`(() => {
      const P = proto, T = P.T, bad = [], c = document.createElement('canvas'); c.width = 640; c.height = 360; const x = c.getContext('2d', { willReadFrequently: true });
      if (P.scene.id !== ${JSON.stringify(id)}) bad.push('the page opens ' + P.scene.id);
      const sum = () => { const d = x.getImageData(0, 0, 640, 360).data; let h = 0; for (let i = 0; i < d.length; i += 4) h = (h * 31 + d[i] * 65536 + d[i + 1] * 256 + d[i + 2]) | 0; return h; };
      let n = 0; const base = P.st;
      for (const [l] of P.scene.elements) {
        const all = P.styles[l].flatMap(k => T[l][k].finishes ? ['a', 'b', 'c'].map(f => k + f) : T[l][k].variants ? [k + 'a', k + 'b'] : [k]);
        for (const theme of ['wood', 'glass']) {
          const seen = new Map(), [from, to] = T.loop.focus[l][0], moment = Math.min(to - 1, from + 900);
          for (const s of all) for (const motion of ['full', 'calm', 'off']) try {
            const st = { ...base, theme, motion, [l]: s }; for (const t of [0, from + 30, moment, to - 1, T.loop.length - 1]) { P.view.example(c, T.loop.length + t, st); n++; }
            P.view.example(c, T.loop.length + moment, st);
            if (motion === 'off') { const h = sum(), same = seen.get(h); if (same) bad.push(l + ' ' + s + ' looks as ' + same + ' in ' + theme); seen.set(h, s); }
          } catch (e) { bad.push(l + ' ' + s + ' ' + theme + ' ' + motion + ': ' + e.message); }
        }
      } return { n, bad };
    })()`);
    r.bad.forEach(fault); said.push(`${id}: ${r.n} pictures`);
  }
  return said.join(', ');
}

// ---- the first frame after a move, against the same picture at rest; and its words
async function first() {
  await open();
  const r = await page.run(`(() => {
    // without the strip of experience at the foot: its lamps tremble with the time and are no mark
    const P = proto, S = FightScene, T = P.T, D = P.draw, out = {}, w = 960, h = 540, c = document.createElement('canvas'); c.width = w; c.height = h; const x = c.getContext('2d', { alpha: false, willReadFrequently: true }); P.setMode('hand'); P.still(0);
    const shot = () => x.getImageData(0, 0, w, h * .95 | 0).data, H = new S.Hand(); H.tracks.id = 'test';
    const base = { theme: 'wood', reach: '21', way: '24', target: '29', area: '31', spell: '32', shot: '34', order: '36', points: '38' };
    const moves = { way: ['move', [[1, -3], [1, -5], [2, -6], [0, -12], [2, 3], [1, 7]]], reach: ['move', [[1, -3], [2, 3]]], target: ['move', [[0, -6], [0, 2]]], area: ['throw', [[1, -3], [0, 4], [1, 5]]], spell: ['spell', [[0, 2], [3, 6], [0, -6]]], shot: ['shoot', [[0, 2], [0, -6], [0, 6]]] };
    for (const [l, [cmd, cells]] of Object.entries(moves)) for (const s of P.styles[l]) for (const kind of ['enter', 'change']) {
      let seen = 1, old = 0;
      for (const cell of cells) for (const motion of ['full', 'calm']) {
        const st = { ...base, [l]: T[l][s].finishes ? s + 'a' : s, motion: 'off' }; let t = 1000; H.start(t); if (cmd !== 'move') H.command(cmd, t);
        if (kind === 'change') { const other = cells.find(q => !S.same(q, cell)); H.point(other, t); t += 1000; D.frame(c, t, H.tracks, H.state, { ...st, motion }); }
        t += 1000; if (l === 'reach' && kind === 'enter') H.start(t); else H.point(cell, t);
        for (const q of S.lines) if (q !== l) Object.assign(H.tracks.line[q], { tEnter: -1e9, tChange: -1e9 });
        D.frame(c, t, H.tracks, H.state, { ...st, motion }); const now = shot(); D.frame(c, t, H.tracks, H.state, st); const rest = shot();
        const keep = H.tracks.line[l].now, aimed = l === 'spell' || l === 'shot'; H.tracks.line[l].now = null; if (aimed) H.tracks.line.target.now = null; H.tracks.snap = { ...H.tracks.snap, [l]: null, ...(aimed ? { target: null } : {}) }; H.tracks.rev = -Math.random(); D.frame(c, t, H.tracks, H.state, st); const none = shot(); H.tracks.line[l].now = keep;
        let marks = 0, there = 0, gone = 0; const d = (a, b, i) => Math.abs(a[i] - b[i]) + Math.abs(a[i + 1] - b[i + 1]) + Math.abs(a[i + 2] - b[i + 2]);
        for (let i = 0; i < now.length; i += 4) { const m = d(rest, none, i); if (m > 60) { marks++; if (d(now, none, i) > m * .3) there++; } else if (m < 4 && d(now, none, i) > 60) gone++; }
        if (marks) { seen = Math.min(seen, there / marks); old = Math.max(old, 1000 * gone / marks); }
      }
      out[l + ' ' + s + ' ' + kind] = [seen, old];
    }
    let t = 0, wrong = 0, n = 0; H.start(0); const cells = [...S.ground].map(S.cellOf);
    for (let i = 0; i < 600; i++) {
      t += 1000 / 30; if (!H.point(cells[(i * 37) % cells.length], t)) continue; D.log = []; D.frame(c, t, H.tracks, H.state, { ...P.st, motion: 'full' });
      const s = H.tracks.snap, w = s.way, say = w ? (w.short ? [w.cost + ' AP  \\u00b7  ' + w.short + ' short', w.paid + ' AP  \\u00b7  Stop'] : [w.cost + ' AP']) : s.note ? [s.note.text] : [];
      if (s.target && !s.target.short && !s.target.lone) say.push(s.target.chance + '%'); say.push(s.points.missing ? s.points.missing + ' AP short' : s.points.left + ' AP left'); n++;
      if (!say.every(q => D.log.includes(q)) || D.log.filter(q => /%$/.test(q)).length > 1) wrong++;
    } D.log = null; return { out, n, wrong };
  })()`);
  let least = 1, most = 0;
  for (const [name, [seen, outside]] of Object.entries(r.out)) { const old = name.endsWith(' change') ? Math.max(0, outside - r.out[name.replace(/change$/, 'enter')][1]) : 0; least = Math.min(least, seen); most = Math.max(most, old); if (seen < LEAST_SEEN) fault(`${name}: only ${(seen * 100).toFixed(0)} % of the mark is there on the first frame`); if (old > MOST_OLD) fault(`${name}: ${old.toFixed(0)} of a thousand pixels of the old mark stay`); }
  if (r.n < 300 || r.wrong) fault(`${r.wrong} of ${r.n} moves say a wrong price, chance or rest on the first frame`);
  return `at least ${(least * 100).toFixed(0)} % of a mark there at once, at most ${most.toFixed(0)} per thousand old; words right in ${r.n} moves`;
}

// ---- the fight: the plates of a way keep apart and stand the same whether the example ran there or was set there
async function plates() {
  await open();
  const r = await page.run(`(() => { const S = FightScene, D = proto.draw, c = document.createElement('canvas'), gaps = [], f = D.plate.bind(D), still = { ...proto.st, motion: 'off' }; c.width = 640; c.height = 360; let q; D.plate = (...a) => { q.push(a.slice(1, 5).map(Math.round)); f(...a); };
    const at = t => { const L = new S.Loop(); L.seek(t); L.tracks.id = 'plates' + t; D.side = D.wayAt = null; q = []; D.frame(c, t, L.tracks, L.state, still); return q; }, L = new S.Loop(); L.tracks.id = 'run'; let differ = 0, n = 0; D.wayAt = null;
    for (const t of [4100, 4300, 5100]) { const [a, b] = at(t).slice(-2); gaps.push(Math.max(Math.max(a[0], b[0]) - Math.min(a[0] + a[2], b[0] + b[2]), Math.max(a[1], b[1]) - Math.min(a[1] + a[3], b[1] + b[3]))); }
    for (let t = 1000; t < 9000; t += 40) { L.seek(t); q = []; D.frame(c, t, L.tracks, L.state, still); const run = JSON.stringify(q), k = D.wayAt; n++; if (run !== JSON.stringify(at(t))) differ++; D.wayAt = k; } D.plate = f; return { gaps, differ, n }; })()`);
  const lit = await page.run(`(() => { const D = proto.draw, P = CanvasRenderingContext2D.prototype, draw = P.drawImage, c = document.createElement('canvas'), out = []; c.width = 640; c.height = 360; let n; P.drawImage = function (i, ...a) { for (const q of ['off', 'left', 'plan', 'short']) if (i === D.art['wood.bead.' + q]) n[q] = (n[q] || 0) + 1; return draw.call(this, i, ...a); };
    for (const points of ['38', '38b']) for (const t of [13500, 4700, 18400]) { n = {}; proto.view.example(c, t, { ...proto.st, theme: 'wood', motion: 'off', points }); out.push([n.off, n.left || 0, n.plan || 0, n.short || 0].join(' ')); } P.drawImage = draw; return out.join(', '); })()`);
  if (lit !== '20 3 4 0, 20 0 7 2, 20 3 0 0, 7 3 4 0, 9 0 7 2, 7 3 0 0') fault('the lamps of the points, places left planned short, with points left, two short, on another\'s turn: ' + lit);
  const note = await page.run(`(() => { const D = proto.draw, S = FightScene, f = D.plate, M = proto.T.experience.levelNote, C = proto.T.cell, c = document.createElement('canvas'), bad = []; c.width = 640; c.height = 360; let q, seen = 0; D.plate = function (...a) { q.push(a.slice(1, 5)); return f.apply(this, a); };
    for (const k of S.ground) { const H = new S.Hand(), cell = S.cellOf(k), [x, y] = S.pos(...cell); H.start(0); H.tracks.id = 'note' + k; H.point(cell, 1000); H.level(1000); if (S.same(H.state.cursor, cell)) for (const text of [1, 1.5]) { q = []; D.frame(c, 3000, H.tracks, H.state, { ...proto.st, motion: 'off', text }); const n = q.find(a => a[0] === M.x && a[3] === M.height); if (!n) { bad.push('no note at ' + k); continue; } seen++; if (x - C.width / 2 < n[0] + n[2] && x + C.width / 2 > n[0] && y - 40 - C.height / 2 < n[1] + n[3] && y - 40 + C.height / 2 > n[1]) bad.push(k); } }
    D.plate = f; return { bad, seen }; })()`); if (note.bad.length || note.seen < 100) fault(`the note of a new level covers the cell that is pointed at (${note.seen} seen): ` + note.bad.slice(0, 5).join(' '));
  // The foot of the screen in each size of the text. It is the same on 1280 x 800, where the scene is as wide and the foot stands as far from the edge. 656: where the slots of the game begin (PadSlots.X, 984 of 1920)
  const foot = await page.run(`(() => { const D = proto.draw, S = FightScene, V = proto.T.vitals, f = D.plate, c = document.createElement('canvas'), bad = new Set(), home = V.y + 2 * V.height + V.gap; c.width = 640; c.height = 360; let q, least = 9, room = 999; D.plate = function (k, x, y, w, h) { const m = k.getTransform(); q.push([x, y + m.f / m.d, w, h]); return f.call(this, k, x, y, w, h); };
    for (const points of ['38', '38b', '39']) for (const text of [1, 1.25, 1.5]) for (let t = 0; t < proto.T.loop.length; t += 250) { q = []; D.fits = []; const where = points + ' at ' + text * 100 + ' %, ' + t + ' ms: '; proto.view.example(c, t, { ...proto.st, motion: 'off', points, text });
      const low = q.filter(a => Math.abs(a[1] + a[3] - home) < .01), bars = q.filter(a => a[0] === V.x && a[2] === V.width), at = low.find(a => a[0] === V.x + V.width + V.beside), right = q.filter(a => a[1] === 655); least = Math.min(least, ...D.fits);
      if (bars.length !== 2 || !at) { bad.add(where + 'the corner is not two bars and the points at their right'); continue; } if (Math.abs(at[1] - Math.min(...bars.map(a => a[1]))) > .01) bad.add(where + 'the points are not as high as health and fatigue');
      const end = at[0] + at[2]; room = Math.min(room, 656 - end, ...right.map(a => a[0] - end)); const s = D.snap, [x, y] = S.pos(...s.cursor), top = at[1] + 40; if (s.cursor.join() !== s.cells.hero.join() && x - 48 < end && y + 24 > top) bad.add(where + 'the cell that is pointed at lies under the corner');
      for (const a of q) if (a !== at && !bars.includes(a) && a[0] < end && a[0] + a[2] > V.x && a[1] < home && a[1] + a[3] > at[1]) bad.add(where + 'a plate lies over the corner'); }
    D.plate = f; D.fits = null; return { bad: [...bad], room, least }; })()`); for (const s of foot.bad.slice(0, 8)) fault(s); if (foot.room < 8) fault(`the points stand ${foot.room} from the slots or the prompts`); if (foot.least < .85) fault(`the words of the points shrink to ${(foot.least * 100).toFixed()} %`);
  if (r.gaps.some(g => g < 0)) fault('the plates of a way beyond the points overlap: ' + r.gaps.join()); if (r.differ) fault(`${r.differ} of ${r.n} moments place the plates otherwise than the running example`);
  return `${r.n} moments placed the same, gaps ${r.gaps.join(', ')}; the points ${foot.room.toFixed()} clear of slots and prompts, words at least ${(foot.least * 100).toFixed()} % of their size`;
}

// ---- the library itself, with a page made for it that uses what no scene may use yet: tabs, parts, a long list, things in a grid, bars, lamps, a held button, the sticks
const PROBE = `PadPrototype.scenes.splice(PadPrototype.scenes.findIndex(s => s.id === 'logbook'), 1); PadPrototype.page({
  id: 'logbook', title: 'Probe', tab: true, elements: [['look', 'Look']], numbers: { sets: { one: { name: 'One', theme: 'wood', motion: 'full', look: '1' } }, look: { 1: { name: 'Plain' } }, loop: { length: 4000, parts: [[0, 'All']], focus: { look: [[0, 4000]] } } },
  steps: [[200, 'down'], [500, 'right'], [1000, 'X', 700], [2000, { right: [1, 0] }, 400], [2600, 'RT'], [3000, 'RB']], begin: () => ({ part: 0, sorted: 0, lean: 0, gone: false, let: 0, mine: false }),
  draw(ui, s) {
    ui.page(); ui.layer('page', () => {
      ui.tabs('logbook'); ui.parts(['Quests', 'Rumours and notes', 'People'], s.part, i => s.part = i);
      ui.list('quest', 96, 208, 700, 730, s.part === 2 ? [] : Array.from({ length: 30 }, (_, i) => ({ id: i, label: 'A rather long name of a quest that has to be cut, number ' + i, off: i % 7 === 3, right: i + ' days' })));
      ui.panel(900, 208, 500, 400, 'Details'); ui.lines('Words that are broken into lines because they are longer than the panel is wide.', 930, 280, 440); ui.bar(930, 480, 400, .7, 'health'); ui.bar(930, 510, 400, .4, 'fatigue'); ui.bar(930, 540, 400, .4, 'accent'); ui.lamp(930, 560); ui.lamp(960, 560, false); ['left', 'plan', 'short', 'off'].forEach((q, i) => ui.bead(990 + i * 26, 563, q)); ui.rule(930, 470, 400); ui.plate(900, 630, 240, 44); ui.text('12 of 30', 918, 652);
      ui.grid(1440, 208, 6, 8); if (!s.gone) ui.thing('sword', 1440, 208, 61, 183, 'Sword'); ui.thing('coins', 1562, 269, 122, 122, 'Coins', { count: 120, press: () => s.gone = true }); ui.thing('off', 1440, 452, 122, 61, 'Key', { off: true }); ['D', 'Dup', 'Ddown', 'Dleft', 'Dright', 'View', 'Menu', 'LT', 'LS'].reduce((x, b) => x + ui.sign(b, x, 800, { off: b === 'LT' }) + 8, 1440);
      ui.prompts([['A', 'Read'], ['X', 'Sort', { held: ui.held('X') }], ['Y', 'Mark', { off: true }], ['B', 'Back']]);
    });
    ui.layer('ask', () => { ui.panel(560, 380, 800, 200, 'Mark it?'); ui.row('yes', 590, 480, 360, 'Yes', { center: true }); });
  },
  release(run, b, s) { s.let++; }, press(run, b, s) { if (b === 'Y') { run.open('ask', 'yes'); return true; } if (b === 'LT' || b === 'RT') { s.part = (s.part + (b === 'RT' ? 1 : 2)) % 3; run.changed('part'); return true; } return false; },
  hold(run, b, s) { if (b === 'X') { s.sorted++; run.tell('Sorted'); } }, sticks(run, { left, right }, ms, s) { s.lean += right[0] * ms; return s.mine && !!(left[0] || left[1]); }
})`;
async function library() {
  await open(); await page.run(PROBE + '; PadPrototype.visit("logbook", true)'); await page.until('proto.scene.id === "logbook"');
  const wrong = await page.run(`(() => { const P = proto, bad = [], E = P.example, c = document.createElement('canvas'), want = (what, a, b) => { if (JSON.stringify(a) !== JSON.stringify(b)) bad.push(what + ': ' + JSON.stringify(a) + ' for ' + JSON.stringify(b)); }; c.width = 960; c.height = 540;
    for (const theme of ['wood', 'glass']) for (const motion of ['full', 'calm', 'off']) for (const t of [0, 250, 560, 1300, 2500, 3050, 3990]) P.view.example(c, t, { ...P.st, theme, motion });
    const st = { ...P.st }, at = t => { E.seek(t, st); return E.run; }; want('the list goes down', at(300).focused, 'quest 1'); want('to the things at the right', /^(sword|coins|off)$/.test(at(600).focused), true); want('the list stays marked', at(600).lists.quest.chosen, 'quest 1'); want('X is not held yet', at(1300).state.sorted, 0); want('X was held', at(1800).state.sorted, 1); want('the stick leaned 400 ms', at(2500).state.lean, 400); want('the next part', at(2700).state.part, 1); want('the next page', at(3100).said.text, 'To Map');
    want('back in time', at(300).focused, 'quest 1'); const run = P.run; run.begin(0, st); for (let i = 1; i <= 40; i++) { run.press('down', i * 100, true); if (run.place().hidden && i < 30) bad.push('the focus leaves the list at ' + i); } want('the end of the list', run.focused, 'quest 29'); want('ten rows are shown', run.lists.quest.top, 20);
    const coins = run.places.find(p => p.id === 'coins'); run.touch(coins.x + 5, coins.y + 5, 5000); want('a finger on a thing', [run.focused, run.state.gone], ['coins', true]); run.begin(6000, st); run.focus('sword'); run.look(); run.state.gone = true; run.look(); want('the focus of a thing that goes', run.focused, 'coins');
    const tab = run.places.find(p => p.id === 'tab 54 5'); const map = PadPrototype.pages.find(p => p.scene === 'map'); map.scene = 'none'; run.touch(tab.x + 5, tab.y + 5, 6100); map.scene = 'map'; want('a finger on a page without its scene', run.said && run.said.text, 'Map has no scene yet'); const two = run.places.find(p => p.id === 'tab 130 2'); run.touch(two.x + 5, two.y + 5, 6200); want('a finger on a part', [run.state.part, run.focused], [2, run.focused]); want('an empty list takes the focus too', run.places.some(p => p.id === 'quest nothing'), true); return bad; })()`);
  wrong.push(...await page.run(`(() => { const P = proto, run = P.run, st = { ...P.st }, bad = [], want = (what, a, b) => { if (JSON.stringify(a) !== JSON.stringify(b)) bad.push(what + ': ' + JSON.stringify(a) + ' for ' + JSON.stringify(b)); }, idle = { left: [0, 0], right: [0, 0] };
    run.begin(0, st); run.press('up', 10, true); want('a held direction stops at the end of a list', run.focused, 'quest 0'); run.press('up', 20); want('a list in one line goes round', [run.focused, run.place().hidden], ['quest 29', undefined]); run.press('down', 30); want('and round again', run.focused, 'quest 0');
    for (let i = 0; i < 29; i++) run.press('down', 100 + i, true); const out = run.standing().filter(p => p.list !== 'quest'); for (const p of out) for (const d of ['up', 'down', 'left', 'right']) { const to = PadPrototype.next(run.standing(), p, d); if (to && to.hidden) bad.push(d + ' from ' + p.id + ' leads to a row that is scrolled away: ' + to.id); } if (!out.length) bad.push('nothing stands beside the list');
    run.begin(0, st); run.release('X', 50); want('a button that was never pressed is not let go', run.state.let, 0); run.press('X', 100); run.press('Y', 200); run.release('Y', 250); run.update(900, idle, 20); want('a hold does not go on in another layer', run.state.sorted, 0); run.press('B', 1000); run.release('B', 1010); run.update(1100, idle, 20); want('nor after it', run.state.sorted, 0); run.release('X', 1200); want('but the button is let go', run.state.let, 3);
    run.page.first = 'quest 12'; run.begin(0, st); want('the first focus is to be seen', [run.focused, run.place().hidden], ['quest 12', undefined]); delete run.page.first; run.begin(0, st);
    const x = type => dispatchEvent(new KeyboardEvent(type, { key: 'x', bubbles: true })), down = () => Object.keys(run.down).join(); P.setMode('hand'); x('keydown'); want('X is down', down(), 'X'); dispatchEvent(new Event('blur')); want('nothing is held when the window loses the hand', down(), ''); x('keyup'); x('keydown'); P.setMode('loop'); want('nor when the example takes it', down(), ''); x('keyup'); want('and nothing was let go', run.state.let, 0);
    P.setMode('hand'); run.begin(P.now, st); run.state.mine = true; fakePad.axes = [.9, 0, 0, 0]; PadPrototype.visit('menu'); PadPrototype.visit('logbook'); return bad; })()`));
  const t = await page.run('proto.now'); await page.until(`proto.now >= ${t + 500}`); const end = await page.run('fakePad.axes = [0, 0, 0, 0], [proto.scene.id, proto.run.focused].join()'); if (end !== 'logbook,quest 0') wrong.push('a page that owns the left stick, and a visit that is taken back: ' + end);
  wrong.forEach(fault); await open(); return 'tabs, parts, a list, things, bars, lamps, a held button, the sticks, a finger';
}

// ---- every page of the library, in the three sizes of text and on both screens: the example and chance. New scenes are measured by themselves
async function pages() {
  const ids = mine(await page.run('PadPrototype.scenes.filter(s => s.sizes).map(s => s.id)')), said = [];
  for (const id of ids) {
    await open(`#${id}:`);
    const r = await page.run(`(() => {
      const P = proto, PP = PadPrototype, bad = new Set(), dirs = ['up', 'down', 'left', 'right'], all = [...dirs, ...dirs, 'A', 'A', 'B', 'X', 'Y', 'LB', 'RB', 'LT', 'RT', 'View', 'Menu', 'LS', 'RS'], Run = P.run.constructor; let seed = 7, n = 0, least = 99; const r = k => (seed = seed * 48271 % 2147483647) % k;
      const lost = run => !run.place() && (run.layers.length === 1 || run.standing().length > 0);      // a layer with nothing to choose has no focus
      const look = (run, where) => {      // what is on the screen now
        PP.log = []; run.look(); const log = PP.log, low = run.choice.screen === '800' ? [-60, 1140] : [0, 1080]; n++;
        for (const t of log) { least = Math.min(least, t.size); if (t.size < 18) bad.add('text of ' + t.size + ' units: ' + t.s); if (t.s && (t.x < -1 || t.x + t.w > 1921 || t.y < low[0] || t.y > low[1])) bad.add('text beyond the screen ' + where + ': ' + t.s); } PP.log = null;
        const here = run.standing(), seen = run.places.filter(p => p.layer === run.top.name && !p.hidden); if (lost(run)) bad.add('no focus ' + where + ' on ' + run.top.name);
        for (const p of seen) { if (p.x < -1 || p.x + p.w > 1921 || p.y < low[0] - 1 || p.y + p.h > low[1] + 1) bad.add(p.id + ' stands beyond the screen ' + where); if (p.w < 44 || p.h < 44) bad.add(p.id + ' is too small for a finger: ' + [p.w, p.h].map(Math.round)); }
        for (const t of log) if (t.s && t.layer === run.top.name) for (const p of seen) if (!p.over) { const h = t.size * run.choice.text * .4, x = t.x + t.w / 2; if (t.x + t.w > p.x + 2 && t.x < p.x + p.w - 2 && t.y + h > p.y + 2 && t.y - h < p.y + p.h - 2 && !(x > p.x && x < p.x + p.w && t.y > p.y && t.y < p.y + p.h)) bad.add('the words ' + t.s + ' run into ' + p.id + ' ' + where); }
        for (let i = 0; i < seen.length; i++) for (let j = 0; j < i; j++) { const a = seen[i], b = seen[j]; if (Math.min(a.x + a.w, b.x + b.w) - Math.max(a.x, b.x) > 2 && Math.min(a.y + a.h, b.y + b.h) - Math.max(a.y, b.y) > 2 && !a.over && !b.over) bad.add(a.id + ' and ' + b.id + ' lie over each other ' + where); }
        return here;
      };
      const reach = (run, where) => { const here = run.standing(), from = new Set([run.focused]), q = [run.place()]; while (q.length) { const a = q.pop(); if (!a) break; for (const d of dirs) { const b = (P.scene.next || PP.next)(here, a, d, false, run); if (b && !from.has(b.id)) { from.add(b.id); q.push(b); } } } for (const p of here) if (!from.has(p.id)) bad.add(p.id + ' cannot be reached ' + where); };
      for (const text of [1, 1.25, 1.5]) for (const screen of ['1080', '800']) for (const set of Object.values(P.T.sets)) { const { name, ...one } = set, st = { ...one, text, screen, motion: 'full' }, where = 'at ' + text * 100 + ' % on ' + screen;
        try { const E = P.example; E.key = null; for (let t = 0; t < P.T.loop.length; t += 100) { E.seek(t, st); if (lost(E.run)) bad.add('the example loses the focus at ' + t); if (t % 500 === 0) { look(E.run, where); if (t % 2000 === 0) reach(E.run, where); } }
          const run = new Run(P.scene, P.run.art, false); run.begin(0, st); let now = 0; for (let i = 0; i < 250; i++) { const b = all[r(all.length)]; now += 30 + r(200); run.press(b, now); now += r(8) ? 40 : 600; run.update(now, { left: [0, 0], right: [0, 0] }, 20); if (!dirs.includes(b)) run.release(b, now); if (i % 10 === 0) look(run, where + ' after chance'); else if (lost(run)) bad.add('no focus after ' + b + ' ' + where); } for (let i = 0; i < 12 && run.layers.length > 1; i++) { run.press('B', now += 50); run.release('B', now); } if (run.layers.length > 1) bad.add('B does not lead out of ' + run.top.name); } catch (e) { bad.add(where + ': ' + e.stack.slice(0, 300)); }
      } return { bad: [...bad], n, least }; })()`);
    r.bad.slice(0, 12).forEach(b => fault(id + ': ' + b)); if (r.bad.length > 12) fault(`${id}: ${r.bad.length - 12} more`); said.push(`${id}: ${r.n} states, smallest text ${r.least}`);
  }
  return said.join(', ');
}

// Buttons for the hand in the scene that is open, then what came of it.
const play = async (what, buttons, code, right) => { const v = await page.run(`(() => { const r = proto.run; for (const b of ${JSON.stringify(buttons.split(' ').filter(Boolean))}) { const hold = b.endsWith('!'), k = b.replace('!', ''), t = r.now + 60; r.press(k, t); if (hold) r.update(t + 500, { left: [0, 0], right: [0, 0] }, 20); r.release(k, r.now + 40); r.update(r.now + 200, { left: [0, 0], right: [0, 0] }, 20); } const s = r.state; return ${code}; })()`); if (JSON.stringify(v) !== JSON.stringify(right)) fault(`${what}: ${JSON.stringify(v)} for ${JSON.stringify(right)}`); };
const hand = async (id, line = '') => { await open(`#${id}:${line}`); await page.run('proto.setMode("hand"); proto.run.begin(proto.now, proto.st); 0'); }, there = id => page.until(`proto.scene.id === "${id}"`);

// ---- the things: bags by chance (nothing over another, nothing lost by sorting or dividing, every thing in reach of every other), then what the four scenes do with them, with the free hand
async function things() {
  await open(); const wrong = await page.run(`(() => { const PP = PadPrototype, all = Object.keys(PP.things), bad = new Set(); let seed = 11; const r = k => (seed = seed * 48271 % 2147483647) % k, sum = b => b.items.map(i => i.thing + i.count).sort().join();
    for (let n = 0; n < 250; n++) { const b = new PP.Bag(); for (let i = 0; i < 3 + n % 45; i++) b.add(all[r(all.length)], 1 + r(5)); for (let i = 0; i < n % 9; i++) if (b.items.length > 2) b.take(b.items[r(b.items.length)].id);
      const fine = what => { const cells = new Set(); for (const i of b.items) { const t = PP.things[i.thing]; for (let x = 0; x < t.w; x++) for (let y = 0; y < t.h; y++) { const k = (i.x + x) + ',' + (i.y + y); if (i.x + x > 9 || i.y + y > 11 || cells.has(k)) bad.add(what + ': a thing over another or outside'); cells.add(k); } } };
      fine('added'); const P = b.items.map(i => ({ id: i.id, ...PP.cellBox(0, i) })), way = PP.walk(P), seen = new Set([P[0].id]), q = [P[0].id]; while (q.length) { const a = q.pop(); for (const d of ['up', 'down', 'left', 'right']) { const to = way(a, d); if (to && !seen.has(to)) { seen.add(to); q.push(to); } } } if (seen.size !== P.length) bad.add('a thing out of reach in bag ' + n);
      const was = sum(b); b.sort(); fine('sorted'); if (sum(b) !== was) bad.add('sorting loses a thing'); if (b.sort()) bad.add('a bag in order is sorted again'); const pile = b.items.find(i => i.count > 1); if (pile) { const c = b.count(pile.thing), d = b.divide(pile.id, 1); fine('divided'); if (b.count(pile.thing) !== c || d && d.count !== 1) bad.add('dividing loses a part'); } }
    return [...bad]; })()`); wrong.forEach(fault);
  await hand('bag'); await play('RS takes the rifle up, B lays it back', 'RS down B', '[s.lift, s.bag.find("rifle0").y, r.focused]', [null, 0, 'bag rifle0']); await play('it cannot lie on another', 'RS down A', '[!!s.lift, r.said.text]', [true, 'In the way: Leather Armour']); await play('down to free cells', 'B RS down down down down down down down down down down down A', '[s.lift, s.bag.find("rifle0").y]', [null, 11]);
  await page.run('proto.run.begin(proto.now, proto.st); proto.run.focus("bag gold7"); proto.run.look(); 0'); await play('a pile is divided', 'X down A A', '[s.bag.items.filter(i => i.thing === "gold").map(i => i.count), r.top.name]', [[180, 180], 'page']); await play('LS held puts in order', 'LS!', '[r.said.text, s.bag.count("gold")]', ['Your bag is in order', 360]);
  await page.run('proto.run.begin(proto.now, proto.st); proto.run.focus("bag shield12"); proto.run.look(); 0'); await play('what is broken is not worn', 'A', '[s.worn.shield, !!s.bag.find("shield12")]', [null, true]); await play('a filter passes over the rest and keeps a focus that fits', 'RT RT RT', 'PadPrototype.things[s.bag.find(r.focused.slice(4)).thing].type', 'food');
  // A button of the ten: the thing leaves the bag for it, what lay there comes back, and LT held shows the six only so long.
  const rifle = '[!!s.bag.find("rifle0"), (s.slots[3] || {}).thing || null, s.bag.count("wine"), r.top.name]'; await hand('bag'); await play('the rifle goes on RT, the wine comes back', 'Y RT', rifle, [false, 'rifle', 1, 'page']);
  await hand('bag'); await play('RS empties a button into the bag', 'Y right RS', '[s.slots.filter(Boolean).length, s.bag.items.length]', [5, 27]);
  await hand('bag'); await play('LT held and let go: B is Back again', 'Y LT! B', '[r.top.name, s.slots[9], !!s.bag.find("rifle0")]', ['page', null, true]); await play('LT tapped keeps the six for one', 'Y LT B', '[r.top.name, (s.slots[9] || {}).thing, !!s.bag.find("rifle0")]', ['page', 'rifle', false]);
  await hand('bag'); await play('while the six are meant RS takes nothing off', 'Y right LT RS', '[s.put.far, (s.slots[3] || {}).thing, s.slots.filter(Boolean).length, s.bag.items.length]', [true, 'wine', 6, 26]);
  const twice = (ms, open) => page.run(`(() => { const r = proto.run, tap = (b, t) => { r.press(b, t); r.release(b, t + 20); }; r.begin(proto.now, proto.st); let t = proto.now; ${open}; tap('Y', t + ${ms}); return [r.top.name, !!r.state.bag.find('rifle0')]; })()`);
  for (const [ms, right] of [[85, ['put', true]], [300, ['page', false]]]) { const v = await twice(ms, 'tap("Y", t)'); if (JSON.stringify(v) !== JSON.stringify(right)) fault(`Y twice within ${ms} ms: ${JSON.stringify(v)}`); }
  { const v = await twice(85, 'tap("X", t); r.focus("more 2"); tap("A", t + 400); t += 400'); if (v[0] !== 'page' || v[1]) fault(`another button than the one that opened it waits: ${JSON.stringify(v)}`); }
  // Refused for want of room: every thing keeps its place in the bag, and so in the list of names.
  const refused = await page.run(`(() => { const PP = PadPrototype, r = proto.run, all = []; for (const how of ['lay', 'wear']) { r.begin(proto.now, proto.st); const s = r.state; s.bag = new PP.Bag([['gold', 9], ['dagger'], ['salve']]); while (s.bag.add('salve')); s.slots[2] = PP.onSlot('rifle', 1); s.worn.weapon = 'rifle'; const list = () => JSON.stringify(s.bag.items), was = list(), id = s.bag.items[1].id; r.focus('bag ' + id, true); r.look(); let t = proto.now; for (const b of how === 'lay' ? ['Y', 'RB'] : ['A']) { r.press(b, t); r.release(b, t + 20); t += 300; } all.push([list() === was, /stays/.test(r.said.text)]); } return all; })()`); if (JSON.stringify(refused) !== '[[true,true],[true,true]]') fault(`a refusal moves things: ${JSON.stringify(refused)}`);
  await hand('bag'); await page.run('proto.run.focus("bag salve3"); proto.run.look(); 0'); await play('a kind has one button', 'Y Y', '[r.top.name, s.slots[1], s.bag.count("salve")]', ['put', null, 6]);
  await hand('trade'); const money = 's.coins + s.bag.count("gold")'; await play('a dagger is bought', 'A', `[${money}, s.bag.count("gold"), s.bag.count("dagger")]`, [1040, 786, 1]); await play('a sale for less asks, with the harmless answer first', 'RT A', '[r.top.name, r.focused]', ['ask', 'no']); await play('B keeps it', 'B', '[r.top.name, s.bag.count("rifle")]', ['page', 1]); await play('sold for what he has', 'A left A', `[${money}, s.coins, s.bag.count("rifle")]`, [1040, 0, 0]);
  await hand('trade'); for (const [sex, purse, pays] of [['male', 'His purse', 'He cannot pay all of it'], ['female', 'Her purse', 'She cannot pay all of it'], [null, 'Purse of Mr. Pettibone', 'Mr. Pettibone cannot pay all of it']]) { const said = await page.run(`(() => { proto.T.merchant.sex = ${JSON.stringify(sex)}; const r = proto.run; r.begin(proto.now, { ...proto.st, price: '4', text: 1 }); r.press('RT', proto.now); PadPrototype.log = []; r.look(); const all = PadPrototype.log.map(t => t.s); PadPrototype.log = null; proto.T.merchant.sex = 'male'; return all; })()`); for (const s of [purse, pays]) if (!said.some(t => t === s)) fault(`the words for the sex ${sex}: no "${s}"`); }
  // Ammunition: what the purse cannot pay for is refused with nothing moved on either side; for less it asks how many too.
  const bullets = n => page.run(`(() => { const r = proto.run; r.begin(proto.now, proto.st); r.state.coins = ${n}; r.press('RT', proto.now); r.focus('mine ' + r.state.bag.items.find(i => i.thing === 'bullets').id, true); r.look(); return 0; })()`), both = '[s.coins, s.bag.count("gold"), s.bag.count("bullets"), s.wares.find(i => i.thing === "bullets").count]';
  await bullets(5); await play('24 bullets for 5 coins are refused', 'A A', both, [5, 860, 24, 60]); await play('the word says why', '', 'r.said.text', 'He has only 5 coins, and 24 cost 24'); await page.run('proto.run.press("A", proto.now); proto.run.state.amount.count = 5; 0'); await play('5 of them go', 'A', both, [0, 865, 19, 65]);
  await bullets(0); await play('for nothing it asks first, then how many', 'A left A', '[r.top.name, s.amount.each]', ['amount', 0]); await play('and all of them go', 'A', both, [0, 860, 0, 84]);
  await hand('search'); await play('all of the chest', 'Y', '[s.theirs.length, s.bag.count("gold")]', [1, 505]);
  await hand('play'); await play('one target, then the next', 'right right', 'r.focused !== "ground"', true); await play('A held opens what can be done', 'A!', 'r.top.name', 'more'); await play('B closes it and nothing is done', 'B', '[r.top.name, s.goal]', ['page', null]); await play('LT tapped stays for one use', 'LT X', '[s.six, r.said.text]', [false, 'You now wear Dagger of the Quiet Hand']); await play('B drops the target', 'B', 'r.focused', 'ground');
  await hand('play'); await play('a throw and a spell ask for their target first', 'LT RB Y', '[s.slots[6].count, s.slots[1].count]', [3, 2]);
  const walked = await page.run(`new Promise(done => { proto.run.begin(proto.now, proto.st); const key = t => document.body.dispatchEvent(new KeyboardEvent(t, { key: 'l', bubbles: true })), s = proto.run.state; key('keydown'); setTimeout(() => { key('keyup'); done([s.x > 820, s.view[0]]); }, 400); })`); if (!walked[0] || walked[1]) fault(`the key L does not walk: ${JSON.stringify(walked)}`);
  for (const zoom of [1, 1.3]) for (const side of [-1, 1]) { const [x, y, k] = await page.run(`PadPrototype.ground.place({ zoom: ${zoom}, view: [${side * 999}, ${side * 999}] }, 0, 0)`); if (x > .5 || y > -59.5 || x + 1920 * k < 1919.5 || y + 1200 * k < 1139.5) fault(`the view at the zoom ${zoom} leaves the ground`); }
  await hand('play');
  await page.run('proto.run.press("View", proto.now); 0'); await there('bag'); await page.run('proto.run.press("View", proto.now); 0'); await there('play'); await page.run('proto.run.focus("trader"); proto.run.look(); proto.run.press("A", proto.now); proto.run.release("A", proto.now + 50); 0'); await there('talk'); await page.run('proto.run.press("down", proto.now + 300); proto.run.press("down", proto.now + 300); proto.run.press("A", proto.now + 400); 0'); await there('trade'); await page.run('proto.run.press("B", proto.now); 0'); await there('play');
  await page.run('proto.run.focus("trader"); proto.run.look(); proto.run.press("A", proto.now); proto.run.update(proto.now + 500, { left: [0, 0], right: [0, 0] }, 20); proto.run.focus("more 3"); proto.run.press("A", proto.now); 0'); await there('search'); await play('the pocket is the one that was asked for', '', 's.kind', 'pocket'); await play('each attempt asks, the harmless answer first', 'A', '[r.top.name, r.focused]', ['ask', 'no']); await page.run('proto.run.press("left", proto.now); proto.run.press("A", proto.now); 0'); await there('play'); await play('the world tells what came of it', '', '!!r.said', true);
  return '250 bags, moving, dividing, sorting, buying, selling, searching, stealing, and the way between the scenes';
}

// ---- the pages of words and numbers, with the free hand: points, spells, building, resting, fate, the logbook and a long text
async function sheets() {
  const said = text => `(P => { P.log = []; r.look(); const n = P.log.filter(t => t.s.includes(${JSON.stringify(text)})).length; P.log = null; return n; })(window.PadPrototype)`;
  const at = async id => page.run(`proto.run.focus(${JSON.stringify(id)}); proto.run.look(); 0`), pass = ms => page.run(`for (let t = 0; t < ${ms}; t += 20) proto.run.update(proto.run.now + 20, { left: [0, 0], right: [0, 0] }, 20); 0`);
  await hand('character'); await at('stat 2'); await play('a point is given and taken back', 'A A X', '[s.v.stat[2], s.v.points]', [13, 2]); await play('it is not taken below what was there', 'X X', '[s.v.stat[2], s.v.points, r.top.name]', [12, 3, 'page']); await at('skill 2'); await play('a skill asks for its attribute', 'A', '[s.v.skill[2], r.said.text]', [3, 'The next step needs Dexterity 15']);
  await at('stat 2'); await play('a step that carries another one is held', 'A A A', 's.v.points', 0); await play('no points, no step', 'A', '[s.v.stat[2], r.said.text]', [15, 'You have no points left']); await page.run('proto.run.state.v.points = 1; proto.run.state.kept.points = 4; 0'); await at('skill 2'); await play('the skill goes up with it', 'A', 's.v.skill[2]', 4); await at('stat 2'); await play('and holds it', 'X', '[s.v.stat[2], r.said.text]', [15, 'It cannot be taken back now: Melee needs Dexterity 15']);
  await play('leaving asks, B stays', 'RB B', '[r.top.name, s.v.points, proto.scene.id]', ['page', 0, 'character']); await play('all of it is taken back', 'B down down A', '[s.v.stat[2], s.v.skill[2], s.v.points]', [12, 3, 4]); await there('play');
  await hand('character', 'glass.full.2.4'); await play('a part, one subject at a time', 'RT RT down down A', '[r.focused, s.v.craft[2]]', ['subject craft 2', 3]); await play('a skill goes on a button', 'LT down down down down down X A', '[r.top.name, s.slots.some(b => b && b.name === "Pick pocket")]', ['page', true]);
  await hand('spells'); await play('the focus on a college chooses it', 'left down right', '[s.college, r.focused]', [5, 'spell 25']); await play('what is not learned is not cast', 'A', 'r.said.text', 'You have not learned it'); await at('kept 1'); await play('a spell is kept no more', 'A', 's.kept.map(k => k.run)', [2]); await at('held 0'); await play('a spell of the staff on a button', 'Y A', 's.slots.filter(b => b && b.note === "Ember Staff").length', 1);
  await page.run('proto.run.state.kept = [1, 2, 3].map(run => ({ run, n: 15 })); proto.run.look(); 0'); await at('college 3'); await play('no more spells than places', 'right down A', '[proto.scene.id, r.said.text]', ['spells', 'You can keep up no more spells']); await hand('spells', 'glass.full.2.4'); await play('the last known spell leads down to what is kept up', 'up down', 'r.focused.split(" ")[0]', 'spell'); await at('spell 70'); await play('from the end of the list', 'down', 'r.focused', 'kept 1');
  await hand('spells'); await play('in the six only LT is told, RS empties nothing', 'Y LT RS', '[s.slots.filter(Boolean).length, r.places.filter(p => p.button && p.layer === "put").map(p => p.button).filter(b => ["A", "RS"].includes(b)).length]', [8, 0]); await play('LT held and let go: B is Back again', 'LT LT! B', '[r.top.name, s.slots[9].name]', ['page', 'Short Bow']);
  await at('spell 21'); await play('a learned spell and the same one of a staff', 'Y RT', '(s.slots[3] || {}).key', 'spell 21'); await at('held 0'); await play('lie on two buttons', 'Y X', '[(s.slots[0] || {}).key, (s.slots[3] || {}).key]', ['held 21', 'spell 21']); await at('spell 20'); await play('nothing over the first spell', 'up', 'r.focused', 'spell 20'); await at('held 1'); await play('nothing under the last one', 'down', 'r.focused', 'held 1');
  await hand('character', 'glass.full.2.4'); await at('subject stat 2'); await play('each part keeps its focus', 'RT down LT', 'r.focused', 'subject stat 2'); await play('the other one too', 'RT', 'r.focused', 'subject skill 1'); await play('back to the attributes', 'LT', 'r.focused', 'subject stat 2'); await at('subject stat 5');
  for (const [will, n] of [[11, 1], [14, 0]]) { await page.run(`proto.run.state.v.stat[5] = ${will}; 0`); await play(`with Willpower ${will} the level holds the spells back`, '', said('Spells of a college at most'), n); }
  await hand('schematics'); await at('sheet0 5'); await play('a part keeps its schematic', 'RT LT', 'r.focused', 'sheet0 5'); await hand('logbook'); await at('part1 4'); await play('a part keeps its entry', 'RT LT', 'r.focused', 'part1 4');
  await hand('schematics'); await play('the two parts become one thing', 'A', '[s.bag.charges, s.bag.steel, s.bag.lantern, r.said.text]', [1, 1, 2, 'You built Miner\u2019s Lantern']); await play('until a part is missing', 'A', '[s.bag.charges, s.bag.steel, r.focused]', [0, 0, 'sheet0 1']); await at('sheet0 1'); await play('a craft one does not know well', 'RT RT RT RT RT down down A', '[s.part, r.said.text]', [5, 'Your skill in Guns is too low']);
  await hand('rest'); await play('eight hours begin', 'A', '[r.top.name, s.rest.goal]', ['passing', 8]); await pass(8 * 260); await play('and end by themselves', '', '[r.top.name, Math.floor(s.time), s.health, r.said.text]', ['page', 23, 30, 'You rested 8 hours']); await at('length 5'); await play('until morning', 'A', 's.rest.goal', 8); await pass(600); await play('A does not stop it', 'A', 'r.top.name', 'passing'); await play('B stops it at once', 'B', '[r.top.name, Math.floor(s.time), r.said.text]', ['page', 25, 'You stopped after 2 hours']); await at('length 7'); await play('there is nothing to heal', 'A', '[r.top.name, r.said.text]', ['page', 'You have no wounds']);
  await hand('rest', 'glass.full.2.4.7'); await play('in a town seven lengths, and nothing heals', 'A', '[r.places.filter(p => p.id.startsWith("length")).length, s.where]', [7, '7']); await pass(8 * 260); await play('after waiting', '', '[s.health, r.said.text]', [22, 'You waited 8 hours']);
  await hand('rest', 'glass.full.2.4.5'); await page.run('proto.run.state.time = 24 + 15.25; 0'); await play('an hour later is the same day', '', `[${said('4:15pm')}, ${said('4:15pm, next')}]`, [1, 0]); await play('eight hours later is the next one', '', said('11:15pm') + ' > 0', true);
  await hand('fate'); await at('fate 2'); await play('a fate is called, and taken back', 'A A', '[s.points, s.called]', [3, [5]]); await play('healing asks, and B leaves it', 'up up A B', '[r.top.name, s.points]', ['page', 3]); await play('healing takes a point for good', 'A left A', '[s.points, s.called]', [2, [5]]); await at('fate 3'); await play('no point, no fate', 'A down A down down A', '[s.points, s.called, r.said.text]', [0, [5, 3, 4], 'You have no fate points left']);
  await hand('logbook', 'glass.full.2.4'); await play('what is done is hidden', 'X', 'r.places.filter(p => p.id.startsWith("part1")).length', 7); await play('an entry in large letters', 'A', 'r.top.name', 'large'); await play('and back', 'A LT', '[r.top.name, s.part]', ['page', 0]); await hand('logbook'); await play('as in the game A does nothing there', 'A X', '[r.top.name, s.hide]', ['page', false]);
  await hand('reading'); await play('three lines, then a page', 'down RT', '[s.top === 3 + s.shown, s.spread]', [true, false]); await play('back to the beginning', 'LT LT', 's.top', 0); await hand('reading', 'glass.full.2.4'); await play('two pages turn', 'right', 's.top === s.shown', true); await play('the picture and back', 'X X', 's.picture', false); await hand('reading'); await play('up and down leave the picture', 'down X down', '[s.picture, s.top]', [true, 0]); await play('the text stays where it was', 'X', '[s.picture, s.top]', [false, 3]);
  await hand('bag'); await page.run('proto.run.focus(proto.run.places.find(p => p.id.startsWith("bag note")).id); proto.run.look(); proto.run.press("A", proto.now); 0'); await there('reading'); await play('the note from the bag', '', '[s.what, s.bag]', ['note', true]); await page.run('proto.run.press("B", proto.now); 0'); await there('bag');
  return 'points, spells, building, resting, fate, the logbook, a long text';
}

// ---- the maps, a talk, what is near, the menu with options and saves, with the free hand
// Drawn at rest, once for each answer: the middle of its band against the middle of its words.
const BANDS = `(() => { const r = proto.run, U = PadPrototype.Ui.prototype, dress = U.dress, bad = [], ids = r.standing().filter(p => p.id.startsWith('answer ')).map(p => p.id); let band; U.dress = function (kind, x, y, w, h) { if (kind.startsWith('answer.focus')) band = y + h / 2; return dress.apply(this, arguments); };
  try { for (const id of ids) { r.focus(id); r.now += 2000; band = null; PadPrototype.log = []; r.look(); const p = r.place(), y = PadPrototype.log.filter(t => t.s && t.x < p.x + p.w / 2 && t.y > p.y && t.y < p.y + p.h).map(t => t.y), mid = (Math.min(...y) + Math.max(...y)) / 2; if (band === null || !(Math.abs(mid - band) < .5)) bad.push([id, band, mid].join(' ')); } } finally { U.dress = dress; PadPrototype.log = null; } return ids.length ? bad : ['no answers']; })()`;
const PROMPTS = `(() => { PadPrototype.log = []; r.look(); const n = PadPrototype.log.filter(t => t.s === 'Take back').length; PadPrototype.log = null; return n; })()`;
// A name that no row can hold in one line: in focus all its words are there.
const LONG = `(() => { const p = NearbyPlace.ALL.find(q => 'near ' + q.id === r.focused), was = p.name, name = p.name = 'Farmer with a Long Way Home Before Him and Two Cows to Sell'; PadPrototype.log = []; r.look(); const b = r.place(), said = PadPrototype.log.filter(t => t.x >= b.x && t.x < b.x + 40 && t.y > b.y && t.y < b.y + b.h).map(t => t.s).join(' '); PadPrototype.log = null; p.name = was; return said === name || said; })()`;
async function ways() {
  const at = async id => page.run(`proto.run.focus(${JSON.stringify(id)}); proto.run.look(); 0`), lean = (x, y, ms) => page.run(`for (let t = 0; t < ${ms}; t += 20) proto.run.update(proto.run.now + 20, { left: [${x}, ${y}], right: [0, 0] }, 20); proto.run.look(); 0`), last = async (id, line, say) => { await hand(id, line); await at(say); };
  await last('map', 'wood.full.1.3.5', 'mark place Tarant'); await play('a place is a point of the way', 'A', '[s.on[0].points.map(p => p.place), r.focused]', [['Tarant'], 'mark place Tarant']); await play('no second one there', 'A', '[s.on[0].points.length, r.said?.text]', [1, 'A point stands here already']); await at('mark place Isle of Despair'); await play('no way to an island', 'A', '[s.on[0].points.length, r.said?.text]', [1, 'No way leads there']);
  await play('a cursor for a free place', 'X', '[r.focused, !!s.cursor, r.standing().length]', ['cursor', true, 1]); await lean(1, 0, 500); await play('it moves, and a point stands there', 'A', '[s.on[0].points.length, s.on[0].points[1].place, s.on[0].points[1].x > 1700]', [2, null, true]); await play('X takes the point under it back', 'X', 's.on[0].points.length', 1); await play('a note is written there', 'RS A A RT', '[r.top.name, s.on[0].notes.length, s.on[0].notes[2].text]', ['page', 3, 'Hh']); await play('B leads to the list', 'B', '[s.cursor, r.focused]', [null, 'mark place Isle of Despair']);
  await at('mark note 1'); await play('a note is removed', 'RS down A', '[r.top.name, s.on[0].notes.map(n => n.id)]', ['page', [2, 101]]); await play('the journey begins, and nothing else works', 'Y A RT', '[!!s.go, s.part]', [true, 0]); await play('B stops it on the way', 'B', '[s.go, s.on[0].hero.x > 742, s.on[0].points.length]', [null, true, 1]); await play('and it goes on', 'Y', '!!s.go', true); await lean(0, 0, 4000); await play('until he is there', '', '[s.go, s.on[0].hero, r.said?.text]', [null, { x: 1027, y: 1026 }, 'You have reached Tarant']);
  await play('no map of a town on the road', 'RT A X Y', '[s.part, r.places.some(p => p.id === "mark nothing"), r.top.name]', [1, true, 'page']); await hand('map', 'wood.full.1.3.6'); await play('in a town its own map', '', '[s.part, r.focused]', [1, 'mark here']); await play('no point where he stands', 'A', 's.on[1].points.length', 0); await at('mark note 12'); await play('a note of the town stays', 'RS', '[r.top.name, r.said?.text]', ['page', 'This note is not yours']); await play('from a town no journey', 'LT A', '[s.part, s.on[0].points.length, r.said?.text]', [0, 0, 'No journey starts from here']);
  await last('map', 'glass.full.2.4.5', 'mark place Black Root'); await play('the cross goes to the next mark', 'left', 'r.focused', 'mark place Liam\u2019s Workshop'); await lean(0, 1, 300); await play('the stick frees the cursor', '', '!!s.cursor', true); await play('and the cross leads back', 'right', '[s.cursor, r.focused.startsWith("mark ")]', [null, true]);
  await hand('talk'); await page.run('proto.run.update(proto.run.now + 400, { left: [0, 0], right: [0, 0] }, 20); 0'); await play('B goes to the last answer and gives none', 'B', '[s.at, r.focused]', ['first', 'answer 1.4']); await play('what cannot be said', 'up A', '[s.at, r.said?.text]', ['first', 'This cannot be said now']); await play('an answer leads on', 'up up up A', '[s.at, s.n, r.focused]', ['wreck', 2, 'answer 2.0']);
  await page.run('{ const r = proto.run, t = Math.max(r.now, r.state.since) + 300; r.press("A", t); r.press("A", t + 50); r.release("A", t + 60); } 0'); await play('a second press at once answers nothing', '', 's.at', 'robes'); await page.run('proto.run.press("Menu", proto.now); 0'); await there('system'); await play('the menu of a talk has no saves', '', 'r.places.filter(p => p.id.startsWith("menu ")).map(p => p.id)', ['menu options', 'menu quit', 'menu continue']); await page.run('proto.run.press("B", proto.now); 0'); await there('talk'); await play('and the talk is where it was', '', '[s.at, s.asked.length]', ['robes', 2]);
  // What a finger must not do on a journey, and where there is no map; a point on a place; a press that comes too early; what the list hides.
  const tap = (id, what, code, right) => play(what, '', `(() => { const q = r.places.find(${id}); r.touch(q.x + q.w / 2, q.y + q.h / 2, r.now + 30); return ${code}; })()`, right);
  for (const line of ['wood.full.1.3.5', 'glass.full.2.4.5']) { await last('map', line, 'mark place Tarant'); await play('on a journey', 'A Y', '!!s.go', true); await tap('p => /^tab .* 1$/.test(p.id) && p.y > 100', 'the other map stays shut', '[s.part, !!s.go]', [0, true]); await play('and no mark is taken', '', `(() => { const n = s.on[0].points.length; for (const p of [...r.places]) if (!/^prompt /.test(p.id)) r.touch(p.x + p.w / 2, p.y + p.h / 2, r.now); return s.on[0].points.length === n && !!s.go && !s.on[1].to; })()`, true); }
  await last('map', 'wood.full.1.3.5', 'mark place Black Root'); await play('two points', 'A down A up', 's.on[0].points.map(p => p.place)', ['Black Root', 'Caladon']); await play('the cursor on a place takes the point there back', 'X X', 's.on[0].points.map(p => p.place)', ['Caladon']);
  await hand('map', 'glass.full.2.4.5'); await play('beside the whole map lies nothing', 'LS', '(r.look(), [s.touch(100, 500), !!s.touch(960, 500)])', [null, true]);
  await hand('map', 'glass.full.2.4.5'); await play('a finger meets what still glides', '', '(() => { const at = () => r.places.find(p => p.id === "mark place Caladon").y; r.press("LS", r.now + 2000); const was = at(); r.point(1, 1, r.now + 120); return at() !== was; })()', true);
  await hand('talk'); await play('a press as the talk opens answers nothing', '', '(r.press("A", r.layers[0].opened + 60), r.release("A", r.now + 10), s.at)', 'first'); await play('B stands on the last answer', 'B', '(r.look(), r.focused)', 'answer 1.4');
  await play('no example is longer than the game takes', '', '[MapLand.maps.every(m => m.notes.every(n => n.text.length <= 49))]', [true]); await hand('system'); await play('nor a name', '', 's.saves.every(v => v.name.length <= 80)', true);
  for (const line of ['wood.full.2.4.6', 'glass.full.2.3.5', 'wood.full.2.4.5/150/800']) { await hand('nearby', line); for (const step of [0, 1900]) { await lean(1, -.3, step); await play('who is near stands beside the list', 'up', `(() => { r.now += 1000; r.look(); const L = r.places.filter(p => p.list === 'near' && !p.hidden), a = Math.min(...L.map(p => p.x)) - 30, b = Math.max(...L.map(p => p.x + p.w)) + 30; return NearbyPlace.ALL.filter(p => Math.hypot(p.x - s.x, (p.y - s.y) * 1.6) < NearbyPlace.T.reach).map(p => [p.id, s.boxes[p.id]]).filter(([, q]) => { const m = q.x + q.w / 2; return m < 0 || m > 1920 || m > a && m < b; }).map(([id]) => id); })()`, []); await play('closed', 'B', 's.open', false); } }
  for (const line of ['wood.full.1.3.5', 'glass.full.2.4.5', 'wood.full.2.4.5/150/800', 'glass.full.1.3.5/150/800']) { await hand('talk', line); const off = await page.run(BANDS); if (off.length) fault(`the band of an answer does not lie round its words, ${line}: ${off}`); }
  for (const line of ['wood.full.2.4.5', 'glass.full.2.4.5/150/800']) { await last('map', line, 'mark place Tarant'); await play('a point on the way', 'A', 's.on[0].points.length', 1); await play('one thing, one sign', '', PROMPTS, 1); await play('X takes back the point in focus, not the last', 'up A', 's.on[0].points.length', 2); await at('mark point 1'); await play('which was the first', 'X', '[s.on[0].points.length, s.on[0].points[0].place === "Tarant"]', [1, false]); }
  for (const line of ['wood.full.2.4.6', 'glass.full.2.3.5', 'wood.full.2.4.5/150/800']) { await hand('nearby', line); await lean(1, -.3, 1900); await play('the focus shows a long name whole', 'up', LONG, true); }
  await hand('nearby'); await play('the names of what is near', 'up', '[s.open, s.listed, r.standing().length]', [true, false, 5]); await play('RB goes to the next one', 'RB', 'r.focused', 'name letter-to-a-friend'); await at('name mr-pettibone'); await play('all that can be done with him', 'X', 'r.standing().map(p => p.id)', ['act', 'look', 'pocket', 'attack', 'fromhere'].map(q => 'entry ' + q)); await play('an attack on no foe asks first', 'down down down A', '[r.top.name, r.focused]', ['ask', 'no']); await play('and B goes back', 'B down A', '[r.top.name, r.said?.text]', ['target', 'Without walking up: out of reach']); await play('looking closely, and back', 'up up up A B', '[s.look, r.focused]', [false, 'entry look']);
  await play('back into the world', 'B B', '[r.top.name, s.open]', ['page', false]); await lean(1, -.3, 1900); await play('a crowd is a list', 'up', '[s.listed, r.standing().length > 6]', [true, true]); await play('of one kind', 'RB RB', 'r.standing().map(p => p.id)', ['near newspaper', 'near rusty-lever']); await play('a thing is taken and is gone', 'A up', '[s.gone, r.places.some(p => p.id === "near newspaper")]', [['newspaper'], false]);
  await hand('system'); await play('an option goes round, a slider does not', 'down down down A left RB left', '[s.values[0][0], s.values[1][0]]', [0, 0]); await play('Done leads out of B\u2019s way', 'B', '[s.at, r.focused]', ['menu', 'menu options']); await at('menu save'); await play('an old save asks', 'A A', '[r.top.name, r.focused]', ['ask', 'no']); await play('and is kept', 'B', '[r.top.name, s.saves[0].game]', ['page', '05.03.1885 14:10']); await play('the last step is never deleted', 'X left A', 's.saves.length', 8); await play('another one is', 'down X left A', 's.saves.length', 7);
  await at('saves new'); await play('a name is typed', 'Y A X! A Y A', '[s.typing.text, s.typing.size]', ['H h', 0]); await page.run('proto.run.press("RT", proto.now); 0'); await there('play'); await play('the world says that it is saved', '', 'r.said?.text', 'Saved: H h'); await page.run('proto.run.press("up", proto.now); 0'); await there('nearby'); await play('the names are open at once', '', 's.open', true);
  return 'points, notes, a journey, a talk, names and the menu of a target, options and saves';
}

// ---- the line of choice: every set and some old lines are read and written the same, it stays in the address, and it leads to its scene
async function choice() {
  const keep = async line => { await open(line); const back = await page.run('[location.hash, proto.write(proto.st), document.querySelector("#line").value]'); if (back.some(s => s !== line)) fault(`${line} comes back as ${back.join(' and ')}`); };
  const lines = ['#wood.full.21.6c.25.1a.33.35.36.38', '#glass.calm.22.6c.28.1a.33.34.37.39', '#wood.calm.2a.3b.27.30.32.35.36.39', '#wood.off.1c.5b.26.30.33.34.37a.38', '#menu:glass.calm.2.4', '#menu:wood.full.1.3', '#menu:wood.off.2.3/125', '#menu:glass.full.1.4/150/800'];
  for (const l of lines) await keep(l);
  await open(); let sets = 0;
  for (const id of await page.run('PadPrototype.scenes.map(s => s.id)')) {
    await open(`#${id}:`); const bad = await page.run('Object.entries(proto.T.sets).filter(([, { name, ...s }]) => { proto.choose(s); return proto.write(proto.read(proto.write(proto.st)) || {}) !== proto.write(proto.st) || document.querySelector("#sets [aria-pressed=true]")?.textContent !== name; }).map(([k]) => k)');
    sets += await page.run('Object.keys(proto.T.sets).length'); for (const s of bad) fault(`the set ${s} of ${id} does not come back from its line`);
  }
  await open(); if ((await page.run('proto.write(proto.st)')) !== lines[0]) fault('the page does not open with the owner\'s choice ' + lines[0]);
  for (const wrong of ['#wood.full.21', '#wood.full.99.6c.25.1a.33.35.36.38', '#tin.full.21.6c.25.1a.33.35.36.38', '#menu:wood.full.1.3.5', '#menu:wood.full.1.3/140', '#wood.full.21.6c.25.1a.33.35.36.38c', '#wood.full.21.6c.25.1a.33.35.36.39a']) if (await page.run(`proto.read(${JSON.stringify(wrong)})`)) fault(`${wrong} is taken for a choice`);
  await page.run(`(() => { const i = document.querySelector('#line'); i.value = '#menu:glass.calm.2.4'; i.dispatchEvent(new Event('input')); })()`); await page.until('proto.scene.id === "menu"');
  if ((await page.run('proto.write(proto.st)')) !== '#menu:glass.calm.2.4') fault('a line of another scene does not open it');
  await open(); const usual = await page.run(`['36', '36a', '36b', '37', '37a', '37b'].map(o => proto.read('#wood.full.21.6c.25.1a.33.35.' + o + '.38').order).join()`); if (usual !== '36,36,36b,37,37a,37') fault('the letters of the order are read as ' + usual);
  return `${lines.length} lines and ${sets} sets`;
}

// ---- keys, the pad, the mouse, chance; every wait is in the time of the page, so a busy machine changes nothing
async function hands() {
  const rest = async ms => { const t = await page.run('proto.now'); await page.until(`proto.now >= ${t + ms}`); };
  const is = async (what, code, right) => { const v = await page.run(code); if (!(typeof right === 'function' ? right(v) : v === right)) fault(`${what}: ${JSON.stringify(v)}`); return v; };
  const key = async (k, ms = 30) => { await down(k); await rest(ms); await up(k); await rest(40); };
  const send = (type, k) => page.run(`dispatchEvent(new KeyboardEvent('${type}', { key: '${k}', bubbles: true, cancelable: true }))`), down = k => send('keydown', k), up = k => send('keyup', k);
  const press = async (i, ms = 60) => { await page.run(`Object.assign(fakePad.buttons[${i}], { pressed: true, value: 1 })`); await rest(ms); await page.run(`Object.assign(fakePad.buttons[${i}], { pressed: false, value: 0 })`); await rest(60); };
  await open(); const cursor = 'proto.hand.state.cursor.join()';
  await key('ArrowDown'); await is('an arrow gives the lead', 'document.body.classList.contains("hand")', true); await is('one arrow is one step', cursor, v => v !== '0,0'); await key('Escape'); await is('Esc brings the cursor back', cursor, '0,0');
  await page.run('{ const h = proto.hand, f = h.point.bind(h); window.stepped = []; h.point = (c, t) => { const r = f(c, t); if (r) stepped.push(t); return r; }; }');
  const steady = v => v.length >= 4 && v.slice(1).every((t, i) => { const late = t - v[0] - 250 - 110 * i; return late > -1 && late <= 110; });          // the second step is due 250 ms after the first, then one every 110 ms; each comes with the next frame, at most 100 ms later
  await down('ArrowLeft'); await rest(900); await up('ArrowLeft'); await is('a held arrow repeats', 'stepped', steady); await key('Escape');
  await press(5); await is('RB, a foe', 'proto.hand.tracks.snap.target?.who ?? ""', v => !!v); const part = await page.run('proto.hand.state.part'); await press(7); await is('RT, a part of the body', 'proto.hand.state.part', v => v !== part);
  await press(2); await is('X, the next command', 'proto.hand.state.command', 'shoot'); await press(1); await is('B, back', `proto.hand.state.command + ' ' + ${cursor}`, 'move 0,0');
  await page.run('stepped.length = 0; fakePad.axes = [-.8, .45, 0, 0]; 0'); await rest(900); await page.run('fakePad.axes = [0, 0, 0, 0]; 0'); await rest(60); await is('a held stick repeats', 'stepped', steady);
  await is('a place to walk to', 'proto.hand.tracks.snap.can', true); const points = await page.run('proto.hand.state.points'); await press(0); await rest(1600); await is('A walks there', '({ at: proto.hand.state.cells.hero.join(), points: proto.hand.state.points, turn: proto.hand.state.turn })', v => v.at !== '0,0' && (v.points < points || v.turn !== 'hero'));
  await press(3); await page.until('proto.hand.state.turn !== "hero"'); await page.until('proto.hand.state.turn === "hero"'); await is('the turn comes back with all points', 'proto.hand.state.points', 7);
  const spot = await page.run('(() => { const r = document.querySelector("#stage").getBoundingClientRect(), [x, y] = FightScene.pos(...proto.hand.state.cells.bandit); return [r.x + x / 1280 * r.width, r.y + (y - 20 - FightView.top) / 720 * r.height]; })()'); await page.mouse(...spot); await rest(60); await is('the mouse on the man', 'proto.hand.tracks.snap.target?.who', 'bandit');
  const wrong = await page.run(`(() => {      // ten lamps and a line over every progress, then awards of every size: each lamp after a full line, none skipped, nothing runs back, all in time
    const S = FightScene, X = proto.T.experience, rest = (level, progress) => { const s = Math.floor(progress * 11 / 10), lamps = Math.min(10, Math.floor(s / 100)); return { t: -1e9, level, progress, sum: 0, from: { level, lamps, line: s - lamps * 100 } }; }, bad = { rest: 0, end: 0, skipped: 0, back: 0, early: 0, late: 0 };
    for (let v = 0; v < 1000; v++) { const a = rest(3, v), q = S.strip(a, 0, true); if (q.lamps !== a.from.lamps || Math.abs(q.line - a.from.line) > .01 || q.level !== 3) bad.rest++; }
    for (let v = 0; v < 1000; v += 74) for (const by of [1, 40, 140, 280, 420, 700, 2300]) {
      const H = new S.Hand(); H.start(0); H.state.xp = rest(3, v); H.gain(by, 1000); const xp = H.state.xp, to = (v + by) % 1000, goal = rest(3 + Math.floor((v + by) / 1000), to).from, full = goal.level * 11 + goal.lamps - 33 - rest(3, v).from.lamps; let last = S.strip(xp, 1000, true), end = 0;
      for (let t = 1; t < 3000; t += 2) { const q = S.strip(xp, 1000 + t, true), n = q.level * 11 + q.lamps - last.level * 11 - last.lamps; if (n > 1) bad.skipped++; if (n < 0 || (!n && q.line < last.line - .01)) bad.back++; if (n === 1 && last.line < 90) bad.early++; if (q.grows) end = t; last = q; }
      if (last.level !== goal.level || last.lamps !== goal.lamps || Math.abs(last.line - goal.line) > .01) bad.end++; if (full > 1 && end > X.batchLimit) bad.late++;
    } return Object.entries(bad).filter(([, n]) => n).map(String).join(' '); })()`); if (wrong) fault('the strip of experience: ' + wrong);
  const level = await page.run('proto.hand.state.xp.level'); await press(9); await is('Menu, a new level', 'proto.hand.state.xp.level', level + 1);
  const frames = await page.run(`(() => { const H = proto.hand, r = (() => { let s = 7; return n => (s = (s * 48271) % 2147483647) % n; })(), all = {}, c = document.createElement('canvas'); c.width = 640; c.height = 360;
    for (const [l] of proto.scene.elements) all[l] = proto.styles[l].flatMap(k => proto.T[l][k].finishes ? ['a', 'b', 'c'].map(f => k + f) : proto.T[l][k].variants ? [k + 'a', k + 'b'] : [k]); let t = proto.now;
    for (let i = 0; i < 3000; i++) { t += 16; H.update(t); const a = r(12); if (a < 5) H.step([[1, 0], [0, 1], [-1, 0], [0, -1], [1, 1], [-1, -1]][r(6)], t); else if (a === 5) H.confirm(t); else if (a === 6) H.cancel(t); else if (a === 7) H.command(['move', 'shoot', 'throw', 'spell'][r(4)], t); else if (a === 8) H.foe(1, t); else if (a === 9) H.part(1, t); else if (a === 10 && r(40) === 0 && H.free) H.end(t); else if (a === 11 && r(20) === 0) r(4) ? H.gain(r(2) ? 40 : 900, t) : H.level(t);
      if (H.state.points < 0 || new Set(Object.values(H.state.cells).map(String)).size !== 5) return 'a broken state at step ' + i; const st = { theme: ['wood', 'glass'][r(2)], motion: ['full', 'calm', 'off'][r(3)] }; for (const l in all) st[l] = all[l][r(all[l].length)]; proto.draw.frame(c, t, H.tracks, H.state, st); } return 3000; })()`); if (frames !== 3000) fault(frames);
  await open('#menu:'); const focus = 'proto.run.focused'; await key('ArrowDown'); await is('an arrow goes one row down', focus, 'attack'); await press(0); await is('A opens the question', 'proto.run.top.name + " " + proto.run.focused', 'sure no');
  await press(14); await is('the cross goes to the left', focus, 'yes'); await press(1); await is('B closes the question, the focus is where it was', 'proto.run.top.name + " " + proto.run.focused', 'page attack'); await press(13); await press(13); await press(0); await is('A on a row that is off says why', 'proto.run.said?.text', 'He sells nothing');
  await page.run(`window.letGo = []; { const f = proto.run.release.bind(proto.run); proto.run.release = (b, t) => { if (proto.run.down[b] !== undefined) letGo.push(b); return f(b, t); }; } fakePads.push({ ...fakePad, index: 1, buttons: fakePad.buttons.map(() => ({ pressed: false, value: 0 })) }); Object.assign(fakePad.buttons[2], { pressed: true, value: 1 }); 0`); await rest(60); await is('X of the first pad is held', 'Object.keys(proto.run.down).join()', 'X');
  await page.run('fakePad.connected = false; 0'); await rest(60); await is('a pad that goes while another stays lets nothing go and holds nothing', 'letGo.join() + Object.keys(proto.run.down).join()', ''); await page.run('Object.assign(fakePad.buttons[2], { pressed: false, value: 0 }); fakePad.connected = true; fakePads.pop(); 0'); await rest(60);
  const row = await page.run('(() => { const r = document.querySelector("#stage").getBoundingClientRect(), p = proto.run.place("look"); return [r.x + (p.x + 20) / 1920 * r.width, r.y + (p.y + 20) / 1080 * r.height]; })()'); await page.mouse(...row); await rest(60); await is('the mouse takes the focus', focus, 'look'); await page.mouse(...row, 'mousePressed'); await page.mouse(...row, 'mouseReleased'); await rest(40); await is('a click is A', 'proto.run.said?.text', 'Look at');
  await page.run('fakePad.axes = [0, -.9, 0, 0]; 0'); await rest(700); await page.run('fakePad.axes = [0, 0, 0, 0]; 0'); await is('a held stick goes on', focus, 'talk');
  await page.run('PadPrototype.visit("fight")'); await page.until('proto.scene.id === "fight"'); await is('a scene goes to another with the hand in the lead', 'proto.mode + " " + !!proto.hand.state', 'hand true'); await rest(60);
  return `keys, pad, mouse, ${frames} frames by chance`;
}

try {
  if (folder || pace) {
    if (folder) mkdirSync(folder, { recursive: true });
    for (const line of given.length ? given : ['#wood.full.21.6c.25.1a.33.35.36.38', '#glass.full.21.6c.25.1a.33.35.36.38']) {
      await open(line);
      if (folder) for (const t of (at ?? '7400').split(',')) { await page.run(`document.body.classList.add('whole', 'idle'); dispatchEvent(new Event('resize')); 0`); await page.wait(150); await page.run(`proto.still(${Number(t)})`); const file = join(folder, `${line.replace(/[^a-z0-9]+/gi, '-').slice(1)}-${t}.png`); await page.picture(file); console.log(file); }
      if (pace) { const r = await page.run(`document.body.classList.add('whole'), new Promise(ok => { const q = []; let last = 0; const go = t => { if (last) q.push(t - last); last = t; q.length < proto.T.loop.length / 16.7 ? requestAnimationFrame(go) : ok(q); }; requestAnimationFrame(go); })`); console.log(`${line}: ${(1000 * r.length / r.reduce((a, b) => a + b)).toFixed(1)} frames a second, ${r.filter(x => x > 20).length} of ${r.length} longer than 20 ms`); }
    }
  } else {
    await open(); if (!art && (await page.run('document.querySelector("#plain").hidden'))) fault('the page does not say that the game\'s pictures are left out');
    for (const [name, check] of Object.entries({ kit, library, styles, first, plates, pages, things, sheets, ways, choice, hands })) if (want(name)) { const t = Date.now(), before = faults.length, said = await check(); console.log(`${faults.length > before ? 'FAIL' : 'ok  '} ${name}: ${said} (${((Date.now() - t) / 1000).toFixed(1)} s)`); }
  }
  for (const e of new Set(page.errors)) fault('error in the page: ' + e);
  for (const u of page.requests) if (/^https?:/.test(u)) fault('the page asks the network for ' + u);
} catch (e) { fault(e.stack); } finally { await page.close(); }
console.log(faults.length ? `PAD PROTOTYPE FAIL: ${faults.length} faults` : 'PAD PROTOTYPE PASS');
process.exitCode = faults.length ? 1 : 0;
