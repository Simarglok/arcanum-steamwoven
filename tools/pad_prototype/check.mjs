// The checks of the prototype of the gamepad's interface, in headless Chrome without a package and without the game's art:
//   node tools/pad_prototype/check.mjs [--only kit,styles,first,plates,choice,hands]
//   node tools/pad_prototype/check.mjs --pictures FOLDER [--at MS,MS] [--art] [LINE ...]     pictures of choices at moments of the example; never into git
//   node tools/pad_prototype/check.mjs --pace [--art] [LINE ...]                             frames a second over one whole example
import { spawn } from 'node:child_process';
import { mkdirSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { launch } from '../../docs/ui/console-interface/prototype/browser.mjs';

const here = dirname(fileURLToPath(import.meta.url)), given = process.argv.slice(2);
const flag = name => { const i = given.indexOf(name); if (i < 0) return false; given.splice(i, 1); return true; };
const value = name => { const i = given.indexOf(name); return i < 0 ? null : given.splice(i, 2)[1]; };
const art = flag('--art'), pace = flag('--pace'), folder = value('--pictures'), at = value('--at'), only = value('--only')?.split(',');
// All of it: three browsers side by side, each with its own part.
if (!folder && !pace && !only) {
  const parts = ['kit,styles', 'first,plates,choice', 'hands'].map(part => new Promise(done => { let said = ''; const run = spawn(process.execPath, [fileURLToPath(import.meta.url), '--only', part, ...(art ? ['--art'] : [])]); for (const s of [run.stdout, run.stderr]) s.on('data', d => said += d); run.on('close', code => done([code, said])); }));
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
const open = async (line = '') => { await page.run('location.href = "about:blank"'); await page.until('location.href === "about:blank"'); await page.open(url(line)); if (!(await page.run('!!window.ready'))) throw new Error(await page.run('document.querySelector("#bad").textContent')); };
const want = name => !only || only.includes(name);

// ---- the kit: what the page repeats of it is the same there, and every picture of the game is named for the script that brings it
async function kit() {
  const real = JSON.parse(readFileSync(join(here, '../../assets/pad-kit/parts.json'))), source = JSON.parse(readFileSync(join(here, 'sources.json')));
  const mine = await page.run('({ parts: PadPrototype.parts, game: Object.fromEntries(PadPrototype.scenes.filter(s => s.pictures?.game).map(s => [s.id, s.pictures.game])), corner: window.FIGHT_MARKS.plate.corner })');
  for (const [name, p] of Object.entries(mine.parts)) if (real[name]?.stretch !== 'nine' || real[name].cut !== p.cut || real[name].out !== p.out) fault(`the part ${name} is ${JSON.stringify(p)} here and ${JSON.stringify(real[name])} in the kit`);
  if (mine.corner !== real.plate.cut * 2) fault(`the plates of the fight cut ${mine.corner} pixels, the kit ${real.plate.cut * 2}`);
  for (const id of new Set([...Object.keys(mine.game), ...Object.keys(source)])) if ([...(mine.game[id] ?? [])].sort().join() !== [...(source[id]?.names ?? [])].sort().join()) fault(`the pictures of the scene ${id} are not those of sources.json`);
  return `${Object.keys(mine.parts).length} parts as in the kit`;
}

// ---- every style of every element, with its finishes and variants, in both themes and every motion, over the whole example
async function styles() {
  const ids = await page.run('PadPrototype.scenes.map(s => s.id)'), said = [];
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
    const P = proto, S = FightScene, T = P.T, D = P.draw, out = {}, w = 960, h = 540, c = document.createElement('canvas'); c.width = w; c.height = h; const x = c.getContext('2d', { alpha: false, willReadFrequently: true }); P.setMode('hand'); P.still(0);
    const shot = () => x.getImageData(0, 0, w, h).data, H = new S.Hand(); H.tracks.id = 'test';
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
      if (s.target && !s.target.short && !s.target.lone) say.push(s.target.chance + '%'); say.push(s.points.left + ' AP left'); n++;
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
  if (r.gaps.some(g => g < 0)) fault('the plates of a way beyond the points overlap: ' + r.gaps.join()); if (r.differ) fault(`${r.differ} of ${r.n} moments place the plates otherwise than the running example`);
  return `${r.n} moments placed the same, gaps ${r.gaps.join(', ')}`;
}

// ---- the line of choice: every set and some old lines are read and written the same, it stays in the address, and it leads to its scene
async function choice() {
  const keep = async line => { await open(line); const back = await page.run('[location.hash, proto.write(proto.st), document.querySelector("#line").value]'); if (back.some(s => s !== line)) fault(`${line} comes back as ${back.join(' and ')}`); };
  const lines = ['#wood.full.21.6c.25.1a.33.35.36.38', '#glass.calm.22.6c.28.1a.33.34.37.39', '#wood.calm.2a.3b.27.30.32.35.36.39', '#wood.off.1c.5b.26.30.33.34.37a.38', '#menu:glass.calm.2.4', '#menu:wood.full.1.3'];
  for (const l of lines) await keep(l);
  await open(); let sets = 0;
  for (const id of await page.run('PadPrototype.scenes.map(s => s.id)')) {
    await open(`#${id}:`); const bad = await page.run('Object.entries(proto.T.sets).filter(([, { name, ...s }]) => { proto.choose(s); return proto.write(proto.read(proto.write(s)) || {}) !== proto.write(s) || document.querySelector("#sets [aria-pressed=true]")?.textContent !== name; }).map(([k]) => k)');
    sets += await page.run('Object.keys(proto.T.sets).length'); for (const s of bad) fault(`the set ${s} of ${id} does not come back from its line`);
  }
  await open(); if ((await page.run('proto.write(proto.st)')) !== lines[0]) fault('the page does not open with the owner\'s choice ' + lines[0]);
  for (const wrong of ['#wood.full.21', '#wood.full.99.6c.25.1a.33.35.36.38', '#tin.full.21.6c.25.1a.33.35.36.38', '#menu:wood.full.1.3.5']) if (await page.run(`proto.read(${JSON.stringify(wrong)})`)) fault(`${wrong} is taken for a choice`);
  await page.run(`(() => { const i = document.querySelector('#line'); i.value = '#menu:glass.calm.2.4'; i.dispatchEvent(new Event('input')); })()`); await page.until('window.ready && proto.scene.id === "menu"');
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
  await open('#menu:'); await key('ArrowDown'); await press(13); await is('the menu goes two rows down', 'proto.hand.row', 2); await press(0); await is('A chooses', 'proto.hand.pressed', 'Chosen: Pick the pocket'); await press(1); await is('B goes to the first', 'proto.hand.row', 0);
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
    for (const [name, check] of Object.entries({ kit, styles, first, plates, choice, hands })) if (want(name)) { const t = Date.now(), before = faults.length, said = await check(); console.log(`${faults.length > before ? 'FAIL' : 'ok  '} ${name}: ${said} (${((Date.now() - t) / 1000).toFixed(1)} s)`); }
  }
  for (const e of page.errors) fault('error in the page: ' + e);
  for (const u of page.requests) if (/^https?:/.test(u)) fault('the page asks the network for ' + u);
} catch (e) { fault(e.stack); } finally { await page.close(); }
console.log(faults.length ? `PAD PROTOTYPE FAIL: ${faults.length} faults` : 'PAD PROTOTYPE PASS');
process.exitCode = faults.length ? 1 : 0;
