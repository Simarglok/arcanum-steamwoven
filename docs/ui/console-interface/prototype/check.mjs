// Tests of the prototype (ARC-GPAD-6431): node docs/ui/console-interface/prototype/check.mjs [--only NAME] [--pictures FOLDER]
//
//   measure  every screen: text sizes, contrast, safe area, touch sizes against docs/ui/console-interface/rules.md
//   focus    every screen: the D-pad reaches each element, B leads back to the world, nothing is without a focus
//   faults   three planted faults, which the focus test has to find
//   bag      the bag's grid, the own bag and full ones made up: each thing is reached, each step goes to the pressed side
//   monkey   some thousand presses by chance: never an error, never a state without a focus, B always leads back
//   play     a walk through all tasks with a simulated pad
//   touch    keys and touch at 1280 x 800
//
// The parts run beside each other, each in a browser of its own, in about a minute; --only NAME runs one.
// It needs Node 22 and Chrome or Edge, no package. A real pad is not tested here.
import { mkdirSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { launch } from './browser.mjs';

const here = dirname(fileURLToPath(import.meta.url));
const PAGE = pathToFileURL(join(here, 'prototype.html')).href;
const at = process.argv.indexOf('--pictures');
const pictures = at > 0 ? process.argv[at + 1] : null;
if (pictures) mkdirSync(pictures, { recursive: true });

let failed = 0;
const report = (name, ok, detail = '') => {
  if (!ok) failed++;
  console.log(`${ok ? 'ok  ' : 'FAIL'} ${name}${detail ? ': ' + detail : ''}`);
};

// ---- every screen and how to come to it from a new game ----
const part = (tab, n) => `openPage('${tab}'); render(); for (let i = 0; i < ${n}; i++) tap('RT');`;
const item = key => `openPage('Inventory'); render(); onTop().focus = 'b:' + proto.S.bag.find(b => b.k === '${key}').id;`;
const inFight = code => `goScene('fight'); render(); onTop().guard = 0; ${code}`;
const SCREENS = [
  ['hello', `open('hello')`],
  ['world', ``],
  ['world, the target dropped', `tap('B')`],
  ['world, layer of LT', `press('LT'); release('LT')`],
  ['world, names', `tap('DU')`],
  ['world, list of names', `goScene('market'); render(); tap('DU')`],
  ['world, menu of a person', `openTargetMenu(object('captain'))`],
  ['world, menu of the chest', `const h = proto.S.actors[0]; h.i = 4; h.j = 3; Cam.i = 4; Cam.j = 3; openTargetMenu(object('chest'))`],
  ['world, target of a spell', `tap('Y')`],
  ['world, place for the hound', `press('LT'); release('LT'); tap('A')`],
  ['companions', `tap('DD')`],
  ['sheet of a companion', `open('sheet', { who: 'fenn' })`],
  ['turn, walking', inFight(`const f = proto.S.fight; f.marker = [19, 6]`)],
  ['turn, too far', inFight(`const f = proto.S.fight; f.marker = [10, 9]`)],
  ['turn, attack', inFight(`tap('DR')`)],
  ['turn, layer of LT', inFight(`press('LT'); release('LT')`)],
  ['turn, fire on the ground', inFight(`press('LT'); release('LT'); tap('Y')`)],
  ['turn, ending it', inFight(`tap('LB')`)],
  ['turn of a companion', inFight(`tap('LB'); onTop().guard = 0; tap('LB')`)],
  ['talk', `goScene('talk')`],
  ['talk, read back', `goScene('talk'); render(); onTop().guard = 0; tap('X')`],
  ['trade, buying', `goScene('trade')`],
  ['trade, selling', `goScene('trade'); render(); tap('RT')`],
  ['trade, more', `goScene('trade'); render(); tap('X')`],
  ['trade, how many', `goScene('trade'); render(); tap('DD'); tap('DD'); tap('A')`],
  ['searching a crate', `openExchange('loot', 'tar', 'Tar crate')`],
  ['belongings', `openExchange('pack', 'fenn', 'Tobias Fenn')`],
  ['picking a pocket', `openExchange('steal', 'pocket:captain', 'Captain Odo Brask', 48)`],
  ['picking a pocket, the question', `openExchange('steal', 'pocket:captain', 'Captain Odo Brask', 48); render(); tap('A')`],
  ['inventory, all', `openPage('Inventory')`],
  ['inventory, worn', `openPage('Inventory'); render(); tap('LT')`],
  ['inventory, in the grid', `openPage('Inventory'); render(); tap('DR'); tap('DR')`],
  ['inventory, worn, in the grid', `openPage('Inventory'); render(); tap('LT'); tap('DR'); tap('DR'); tap('DR')`],
  ['inventory, tonics, in the grid', part('Inventory', 3) + ` tap('DR')`],
  ['inventory, taken up from the grid', `openPage('Inventory'); render(); tap('DR'); tap('DR'); tap('R3')`],
  ['inventory, empty', `proto.S.bag = []; openPage('Inventory')`],
  ['inventory, tonics', part('Inventory', 3)],
  ['inventory, more', `${item('red')} render(); tap('X')`],
  ['inventory, moving by hand', `${item('lamp')} render(); tap('X'); tap('DD'); tap('A')`],
  ['inventory, to a button', `${item('axe')} render(); tap('Y')`],
  ['inventory, split', `${item('knives')} render(); tap('X'); for (let i = 0; i < 2; i++) tap('DD'); tap('A')`],
  ['character', `openPage('Character')`],
  ['character, a point spent', `openPage('Character'); render(); tap('A')`],
  ['character, leaving', `openPage('Character'); render(); tap('A'); tap('B')`],
  ['character, schemes', `openPage('Character'); render(); tap('Y')`],
  ['spells', `openPage('Spells')`],
  ['schematics', `openPage('Schematics')`],
  ['schematics, a craft', part('Schematics', 6)],
  ['schematics, empty', part('Schematics', 8)],
  ['logbook', `openPage('Logbook')`],
  ['logbook, quests', part('Logbook', 1)],
  ['logbook, messages', part('Logbook', 7)],
  ['map, the land', `proto.S.way.World = [[47, 58], [55, 76]]; openPage('Map')`],
  ['map, the town', part('Map', 1)],
  ['map, free point', `openPage('Map'); render(); tap('X')`],
  ['rest', `openPage('Rest')`],
  ['fate', `openPage('Fate')`],
  ['fate, the question', `openPage('Fate'); render(); tap('A')`],
  ['reading', `open('reading', { text: ['A letter', 'Do not come to the house.'] })`],
  ['game menu', `tap('Menu')`],
  ['options', `open('options')`],
  ['save', `open('saves', { mode: 'save' })`],
  ['load', `open('saves', { mode: 'load' })`],
  ['what to look for', `open('look')`],
  ['what every button does', `open('buttons')`],
  ['fallen', `open('dead')`],
];
const setup = code =>
  `(() => { const { S, open, close, render, tap, press, release, openPage, openExchange, openTargetMenu, goScene, onTop, object, Aim, LtState, Cam } = proto; proto.startAgain(); render(); ${code}; render(); onTop().guard = 0; })()`;

// ---- code that runs in the page ----
const IN_PAGE = `
window.test = {
  // The shades of a colour as WCAG counts them.
  light(c) { const [r, g, b] = c.match(/[\\d.]+/g).map(v => (v /= 255) <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4); return 0.2126 * r + 0.7152 * g + 0.0722 * b; },
  ratio(a, b) { const [x, y] = [test.light(a), test.light(b)]; return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); },
  pen: document.createElement('canvas').getContext('2d'),

  // Every text and every touch target of what is on the screen now, in pixels of the 1920 x 1080 stage.
  measure() {
    const stage = document.querySelector('#stage'), o = stage.getBoundingClientRect(), k = o.width / 1920, bad = [], out = { texts: 0, smallest: 999, contrast: 99, targets: 0, target: 999 };
    const own = document.querySelector('#hud').lastElementChild, dimmed = own?.querySelector('.scrim'), all = dimmed ? [own] : [document.querySelector('#hud'), document.querySelector('#tags')];
    const place = r => ({ x: (r.left - o.left) / k, y: (r.top - o.top) / k, x2: (r.right - o.left) / k, y2: (r.bottom - o.top) / k });
    const plate = e => { for (let n = e; n && n !== stage; n = n.parentElement) { const c = getComputedStyle(n).backgroundColor; if (!/, 0\\)$/.test(c)) return /rgba/.test(c) ? null : c; } return undefined; };
    for (const root of all) {
      const walk = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
      while (walk.nextNode()) {
        const node = walk.currentNode, s = node.data.trim(), e = node.parentElement; if (!s || !e.getClientRects().length) continue;
        const css = getComputedStyle(e), range = document.createRange(); range.selectNodeContents(node); const r = range.getBoundingClientRect(), p = place(r); if (!r.width) continue;
        out.texts++; test.pen.font = css.fontWeight + ' ' + css.fontSize + ' ' + css.fontFamily; const m = test.pen.measureText('hp'), size = m.actualBoundingBoxAscent + m.actualBoundingBoxDescent;
        out.smallest = Math.min(out.smallest, size); if (size < 22) bad.push('text of ' + size.toFixed(1) + ' px: ' + s);
        if (p.x < 95 || p.x2 > 1825 || p.y < 53 || p.y2 > 1027) bad.push('outside the safe area: ' + s + ' ' + [p.x, p.y, p.x2, p.y2].map(Math.round));
        const mid = [(r.left + r.right) / 2, (r.top + r.bottom) / 2], over = document.elementsFromPoint(...mid).find(x => stage.contains(x)); let ground = plate(e);
        // A box beside the text's own ones can be its plate: the nearest solid one under it in the same layer.
        if (ground === undefined) for (const x of document.elementsFromPoint(...mid)) { if (!stage.contains(x) || x === stage || x.tagName === 'CANVAS') continue; const c = getComputedStyle(x).backgroundColor; if (!/, 0\\)$/.test(c) && !/rgba/.test(c)) { ground = c; break; } }
        if (!ground) bad.push('on the bare world: ' + s); else { const c = test.ratio(css.color, ground); out.contrast = Math.min(out.contrast, c); if (c < 4.5) bad.push('contrast ' + c.toFixed(1) + ': ' + s); }
        if (over && !over.contains(e) && !e.contains(over) && !over.closest('.b')?.contains(e) && getComputedStyle(over).backgroundColor !== 'rgba(0, 0, 0, 0)') bad.push('covered: ' + s + ' by ' + over.textContent.slice(0, 30));
        const box = e.closest('.b'), clip = e.closest('[style*=ellipsis]'); if (clip && clip.scrollWidth > clip.clientWidth + 1) bad.push('cut short: ' + s); if (box) { const b = place(box.getBoundingClientRect()); if (p.x < b.x - 1 || p.x2 > b.x2 + 1 || p.y < b.y - 4 || p.y2 > b.y2 + 4) bad.push('leaves its box: ' + s + ' ' + [p.x, p.y, p.x2, p.y2, b.x, b.y, b.x2, b.y2].map(Math.round)); }
      }
      const hits = [...root.querySelectorAll('[data-f],[data-press],[data-tap],[data-strip]')].map(e => [e, place(e.getBoundingClientRect())]);
      for (const [e, p] of hits) { if (!e.getClientRects().length) continue; const m = Math.min(p.x2 - p.x, p.y2 - p.y); out.targets++; out.target = Math.min(out.target, m); if (m < 47.5) bad.push('target of ' + m.toFixed(0) + ' px: ' + e.textContent.slice(0, 40)); }
      hits.forEach(([e, a], i) => hits.slice(i + 1).forEach(([f, b]) => { if (!e.contains(f) && !f.contains(e) && a.x < b.x2 - 1 && b.x < a.x2 - 1 && a.y < b.y2 - 1 && b.y < a.y2 - 1) bad.push('targets over each other: ' + e.textContent.slice(0, 30) + ' | ' + f.textContent.slice(0, 30)); }));
    }
    return { ...out, bad: [...new Set(bad)] };
  },

  // One focus, seen on the screen with fill and frame.
  focusFault() {
    const l = proto.onTop(), name = proto.focusName(); if (!name) return 'no focus on ' + l.name; if (!l.all.length) return '';
    const own = document.querySelector('#hud').lastElementChild, on = own.querySelectorAll('.fo[data-f]'), ring = document.querySelector('#ring'); if (on.length !== 1) return on.length + ' elements in focus on ' + l.name;
    const e = on[0]; if (ring.hidden || !ring.style.transform.includes(e.offsetLeft - 8 + 'px')) return 'the frame is not at the focus on ' + l.name; if (e.offsetLeft < 0 || e.offsetTop < 0 || e.offsetLeft + e.offsetWidth > 1920 || e.offsetTop + e.offsetHeight > 1080) return 'focus off the screen on ' + l.name; return '';
  },

  // From the first focus the four directions have to reach every element. What is chosen beside the focus (data-sel) counts, too.
  reach() {
    const l = proto.onTop(), depth = proto.layers.length, seen = new Set([proto.focusName()]), queue = [l.focus], chosen = new Set(), bad = [], all = new Set(l.all), sel = new Set([...document.querySelectorAll('[data-sel]')].map(e => e.dataset.sel));
    const look = () => { document.querySelectorAll('[data-on]').forEach(e => chosen.add(e.dataset.sel)); }; look(); if (!l.all.length) { for (const d of 'DR DU DU DU DU DD DD DD DD DR DR DL'.split(' ')) { proto.tap(d); proto.drawTags(); look(); if (proto.onTop() !== l) proto.close(); const f = test.focusFault(); if (f) bad.push(f); } }
    else while (queue.length) { const from = queue.shift(); for (const d of ['DU', 'DD', 'DL', 'DR']) { l.focus = from; proto.render(); proto.tap(d); look(); const f = test.focusFault(); if (f) bad.push(f); if (proto.layers.length !== depth) { bad.push(d + ' on ' + from + ' leaves the screen'); return { all: all.size, bad }; } if (!seen.has(l.focus)) { seen.add(l.focus); queue.push(l.focus); } } }
    for (let i = 0; sel.size && l.all.length && i < 8; i++) { proto.tap(i < 6 ? 'DR' : 'DL'); look(); }
    for (const k of all) if (!seen.has(k)) bad.push('not reached: ' + k); if (l.all.length || proto.S.fight) for (const k of sel) if (!chosen.has(k)) bad.push('not chosen: ' + k); return { all: all.size, bad: [...new Set(bad)] };
  },

  // B again and again has to end in the world, with a focus after every press. Only a talk is ended by its last answer: B leads there, A gives it.
  back() { for (let i = 0; i < 14; i++) { proto.onTop().guard = 0; const f = test.focusFault(); if (f) return f; if (proto.onTop() === proto.layers[0] && !proto.LtState.on) return ''; const at = proto.focusName(); if (proto.LtState.on) proto.tap('LT'); else proto.tap('B'); if (proto.onTop().name === 'talk' && proto.focusName() === at) proto.tap('A'); } return 'B does not lead back from ' + proto.onTop().name; },

  // A bag without a free cell, with a thing of one cell between two large ones, either side by side or one above the other.
  fullBag(seed) {
    const rnd = () => (seed = (seed * 1103515245 + 12345) % 2147483648) / 2147483648, bag = [], size = b => [ITEMS[b.k].w, ITEMS[b.k].h];
    const at = (i, j) => bag.find(b => b.i <= i && i < b.i + size(b)[0] && b.j <= j && j < b.j + size(b)[1]), large = b => b && size(b)[0] * size(b)[1] >= 4;
    for (let j = 0; j < 12; j++) for (let i = 0; i < 10; i++) { if (at(i, j)) continue; const fit = Object.keys(ITEMS).filter(k => { const { w, h } = ITEMS[k]; if (i + w > 10 || j + h > 12) return false; for (let y = j; y < j + h; y++) for (let x = i; x < i + w; x++) if (at(x, y)) return false; return true; }); bag.push({ id: 'g' + bag.length, k: fit[Math.floor(rnd() * fit.length)], n: 1, i, j }); }
    const between = bag.some(b => size(b).join() === '1,1' && ((large(at(b.i - 1, b.j)) && large(at(b.i + 1, b.j))) || (large(at(b.i, b.j - 1)) && large(at(b.i, b.j + 1)))));
    return between ? bag : null;
  },
  // Every thing that is lit, from every other one, with the D-pad alone; a step goes wholly to the pressed side or stays; left at the edge leads to the same thing in the list and right back.
  walkBag(part) {
    const m = (proto.MEMORY['Inventory:part'] ??= { at: 1, focus: {} }), l = proto.onTop(), bad = []; m.at = part; m.grid = false; l.focus = part ? null : 'w:Weapon'; proto.render();
    const lit = [...document.querySelectorAll('[data-f^="g:"]')].map(e => e.dataset.f), of = key => { const b = proto.S.bag.find(b => 'g:' + b.id === key), { w, h } = ITEMS[b.k]; return { l: b.i, r: b.i + w, u: b.j, d: b.j + h }; }, to = {}; let edges = 0;
    const lies = (a, b, d) => ({ DL: b.r <= a.l, DR: b.l >= a.r, DU: b.d <= a.u, DD: b.u >= a.d })[d];
    for (const from of lit) { to[from] = new Set(); for (const d of ['DU', 'DD', 'DL', 'DR']) { l.focus = from; proto.render(); proto.tap(d); const f = test.focusFault(); if (f) bad.push(f); const now = l.focus, some = lit.some(k => k !== from && lies(of(from), of(k), d));
      if (now === from) { if (some) bad.push(d + ' does nothing on ' + from); } else if (now[0] === 'g') { to[from].add(now); if (!lies(of(from), of(now), d)) bad.push(d + ' leads from ' + from + ' to ' + now); }
      else { edges++; if (some || d !== 'DL' || (part && now !== 'b:' + from.slice(2)) || (!part && now[0] !== 'w')) bad.push(d + ' leaves the grid from ' + from + ' to ' + now); if (part) { proto.tap('DR'); if (l.focus !== from) bad.push('right leads back to ' + l.focus + ', not to ' + from); } } } }
    for (const from of lit) { const seen = new Set([from]); for (const a of seen) for (const b of to[a]) seen.add(b); if (seen.size < lit.length) bad.push('from ' + from + ' only ' + seen.size + ' of ' + lit.length + ' things'); }
    if (lit.length && !edges) bad.push('no way out of the grid'); return { things: lit.length, bad: [...new Set(bad)] };
  },

  monkey(seed, n) {
    const rnd = () => (seed = (seed * 1103515245 + 12345) % 2147483648) / 2147483648, keys = ['A', 'A', 'A', 'B', 'X', 'Y', 'LB', 'RB', 'LT', 'RT', 'View', 'Menu', 'L3', 'R3', 'DU', 'DD', 'DL', 'DR', 'DU', 'DD', 'DL', 'DR'], log = [], seen = new Set();
    for (let i = 0; i < n; i++) { const k = keys[Math.floor(rnd() * keys.length)]; log.push(k); if (log.length > 12) log.shift(); proto.onTop().guard = 0; proto.Input.LS = [0, 0]; try { proto.tap(k); for (let s = Math.floor(rnd() * 12); s > 0; s--) proto.step(0.05); proto.render(); proto.drawWorld(); proto.drawTags(); } catch (e) { return { bad: e.stack.slice(0, 500) + ' after ' + log.join(' '), seen: [...seen] }; }
      seen.add(proto.onTop().name); const f = test.focusFault(); if (f) return { bad: f + ' after ' + log.join(' '), seen: [...seen] }; if (i % 60 === 59) { const b = test.back(); if (b) return { bad: b + ' after ' + log.join(' '), seen: [...seen] }; } if (i % 400 === 399) { proto.goScene(['fight', 'market', 'square', 'talk', 'trade'][Math.floor(i / 400) % 5]); } }
    return { bad: '', seen: [...seen] };
  },
};`;

// ---- the parts of the test ----
const total = { good: 0, smallest: 999, contrast: 99, target: 999, texts: 0, targets: 0, elements: 0 };
async function screens(page, share) {
  for (const [n, [name, code]] of SCREENS.entries()) {
    if (n % SHARES !== share) continue;
    await page.run(setup(code));
    await page.wait(name.includes('ground') || name.includes('place') || name.includes('turn') ? 450 : 200);
    await page.run('new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => done())))');
    if (pictures) await page.picture(join(pictures, `${String(n + 1).padStart(2, '0')}-${name.replace(/[^a-z]+/gi, '-')}.png`));
    const m = await page.run('test.measure()');
    const r = await page.run('test.reach()');
    await page.run(setup(code));
    const b = await page.run('test.back()');
    const bad = [...m.bad, ...r.bad, ...(b ? [b] : [])];
    if (bad.length) report(`screen "${name}"`, false, '\n       ' + bad.slice(0, 8).join('\n       '));
    else total.good++;
    for (const k of ['smallest', 'contrast', 'target']) total[k] = Math.min(total[k], m[k]);
    total.texts += m.texts;
    total.targets += m.targets;
    total.elements += r.all;
  }
}

// The test has to find what it is there for.
async function faults(page) {
  const plant = async (name, screen, code, probe) => {
    await page.run(setup(SCREENS.find(s => s[0] === screen)[1]));
    await page.run(`(() => { ${code}; proto.render(); })()`);
    const found = await page.run(probe);
    report(`planted fault, ${name}`, !!found, found ? `found: ${found}` : 'not found');
    await page.open(PAGE);
    await page.run(IN_PAGE);
  };
  await plant('right does nothing on the spells', 'spells', `proto.LAYERS.Spells.nav = d => d === 'r'`, `test.reach().bad[0]`);
  await plant('B is dead in a question', 'character, leaving', `proto.LAYERS.box.on.B = () => {}`, `test.back()`);
  await plant(
    'the focus is lost after a sale',
    'trade, selling',
    `const l = proto.onTop(); l.focus = 'R:gone'; proto.render = () => {}; document.querySelector('#hud .fo').classList.remove('fo')`,
    `test.focusFault()`,
  );
}

const inBag = (bag, part) => `(() => { proto.startAgain(); ${bag}; proto.openPage('Inventory'); proto.render(); return test.walkBag(${part}); })()`;
async function grid(page) {
  const bags = [['the own bag', '']];
  for (let seed = 1; bags.length < 5; seed++) if (await page.run(`!!test.fullBag(${seed})`)) bags.push([`full bag ${seed}`, `proto.S.bag = test.fullBag(${seed})`]);
  bags.push(['one thing', `proto.S.bag = proto.S.bag.filter(b => b.k === 'lamp')`]);
  for (const [name, code] of bags) {
    const found = [];
    // Worn, All, and the five filters, where the rest is dim.
    for (let part = 0; part < 7; part++) found.push(await page.run(inBag(code, part)));
    const bad = found.flatMap((r, part) => r.bad.map(b => `part ${part}: ${b}`));
    report(`the grid, ${name}`, !bad.length && found[1].things > 0, bad.length ? '\n       ' + bad.slice(0, 8).join('\n       ') : `${found.map(r => r.things).join(', ')} things reached in the seven parts`);
  }
  // From the grid into a part with nothing in it, and the last thing gone from under the focus: the focus stays on the page, and the next part with things leads into the grid again.
  const empty = async (name, code, again) => {
    const bad = await page.run(`(() => { try { proto.startAgain(); proto.S.bag = proto.S.bag.filter(b => b.k === 'lamp'); proto.openPage('Inventory'); proto.render(); proto.tap('DR'); ${code}
      for (const k of ['', 'DU', 'DD', 'DL', 'DR', 'A', 'Y', 'R3', 'X', 'B']) { if (k) proto.tap(k); proto.onTop().guard = 0; const f = test.focusFault(); if (f) return (k || 'at once') + ': ' + f; }
      proto.tap('B'); proto.openPage('Inventory'); proto.render(); const f = test.focusFault(); if (f) return 'opened again: ' + f;
      ${again} return ''; } catch (e) { return e.message; } })()`);
    report(`the grid, ${name}`, !bad, bad);
  };
  await empty('into an empty part', `proto.tap('RT');`, `for (let i = 0; i < 3; i++) proto.tap('RT'); if (!proto.focusName().startsWith('g:')) return 'not in the grid again: ' + proto.focusName();`);
  await empty('the last thing gone', `proto.S.bag = []; proto.render();`, '');
  await empty('the last thing gone, worn', `proto.tap('LT'); proto.S.bag = []; proto.render();`, '');
  const plant = async (name, code) => {
    const bad = (await page.run(`(() => { const L = proto.LAYERS.Inventory, nav = L.nav; L.nav = ${code}; try { return ${inBag('', 1)}; } finally { L.nav = nav; } })()`)).bad;
    report(`planted fault, ${name}`, !!bad.length, bad[0] ? `found: ${bad[0]}` : 'not found');
  };
  await plant('up does nothing in the grid', `(d, l, again) => (d === 'u' && l.focus[0] === 'g') || nav(d, l, again)`);
  await plant('left and right are changed in the grid', `(d, l, again) => nav(l.focus[0] === 'g' ? ({ l: 'r', r: 'l' })[d] ?? d : d, l, again)`);
}

async function monkey(page, seed) {
  await page.run(setup(''));
  const r = await page.run(`(() => { const g = proto.OPT.guard; proto.OPT.guard = 0; const r = test.monkey(${seed}, 2000); proto.OPT.guard = g; return r; })()`);
  report(`2,000 presses by chance, seed ${seed}`, !r.bad, r.bad || `met ${r.seen.length} kinds of layers`);
}

// ---- playing with a simulated pad: the page reads it as it would read a real one ----
const BUTTON = { A: 0, B: 1, X: 2, Y: 3, LB: 4, RB: 5, LT: 6, RT: 7, View: 8, Menu: 9, L3: 10, R3: 11, DU: 12, DD: 13, DL: 14, DR: 15 };
function hands(page) {
  const set = (b, on) => page.run(`Object.assign(fakePad.buttons[${BUTTON[b]}], { pressed: ${on}, value: ${on ? 1 : 0} })`);
  // Two frames later the page has read the pad, however slow the machine is.
  const seen = () => page.run('new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => done())))');
  const hand = {
    async hit(...list) {
      // In the page itself: a press is one frame long, so it never turns into a held button on a busy machine.
      await page.run(`(async () => {
        const frame = () => new Promise(done => requestAnimationFrame(done));
        for (const i of [${list.map(b => BUTTON[b])}]) {
          Object.assign(fakePad.buttons[i], { pressed: true, value: 1 });
          await frame();
          Object.assign(fakePad.buttons[i], { pressed: false, value: 0 });
          await frame();
          await frame();
        }
      })()`);
    },
    async hold(b, ms) {
      await set(b, true);
      await page.wait(ms);
      await set(b, false);
      await page.wait(60);
    },
    down: b => set(b, true).then(seen),
    up: b => set(b, false).then(seen),
    stick: (x, y, i = 0) => page.run(`fakePad.axes[${i}] = ${x}; fakePad.axes[${i + 1}] = ${y}`),
    async push(x, y, ms) {
      await hand.stick(x, y);
      await page.wait(ms);
      await hand.stick(0, 0);
      await page.wait(80);
    },
    // Presses a direction until the wanted element has the focus.
    async to(key, dir, most = 30) {
      for (let i = 0; i < most; i++) {
        if ((await page.run('proto.focusName()')) === key) return;
        await hand.hit(dir);
      }
      throw new Error(`${key} not reached with ${dir}; focus ${await page.run('proto.focusName()')}`);
    },
  };
  return hand;
}

async function play(page, half) {
  const h = hands(page),
    is = code => page.run(code),
    top = () => is('proto.onTop().name');
  const step = async (name, f) => {
    if (!half(name)) return;
    try {
      await f();
      report('play, ' + name, true);
    } catch (e) {
      report('play, ' + name, false, e.message);
      await page.picture(join(process.env.TMPDIR ?? '/tmp', 'arc-gpad-6431-fault.png')).catch(() => {});
      await is('proto.closeAll()');
    }
  };
  const want = (what, got, wanted) => {
    if (JSON.stringify(got) !== JSON.stringify(wanted)) throw new Error(`${what}: ${JSON.stringify(got)}, wanted ${JSON.stringify(wanted)}`);
  };
  await page.open(PAGE);
  await is(IN_PAGE);
  await h.hit('A');
  const place = () => is('[proto.S.actors[0].i, proto.S.actors[0].j]');
  await step('begin, walk slowly and run', async () => {
    want('layer', await top(), 'world');
    const a = await place();
    await h.push(-0.6, 0, 700);
    const b = await place();
    await h.push(1, 0, 700);
    const c = await place();
    const slow = Math.hypot(b[0] - a[0], b[1] - a[1]),
      fast = Math.hypot(c[0] - b[0], c[1] - b[1]);
    if (!(slow > 0.7 && fast > slow * 1.5)) throw new Error(`slow ${slow.toFixed(2)}, fast ${fast.toFixed(2)}`);
  });
  await step('the target stays when the stick is let go', async () => {
    const t = await is('proto.focusName()');
    await page.wait(400);
    want('target', await is('proto.focusName()'), t);
    await h.stick(0, 0);
    if (!t.startsWith('target:')) throw new Error('no target: ' + t);
  });
  await step('through the open door without aiming at it', async () => {
    for (const i of [4.6, 5, 5.4]) {
      await is(`(() => { proto.goScene('square'); const h = proto.S.actors[0]; h.i = ${i}; h.j = 8; proto.S.things[0].open = true; })()`);
      await h.push(0.894, -0.447, 700);
      const [, j] = await place();
      if (j > 5.4) throw new Error(`from ${i} the hero stands at ${j.toFixed(2)}`);
    }
    await is(`proto.S.things[0].open = false; proto.goScene('square')`);
  });
  await step('from the next tile: a talk, a second talk, a crate; a door does not close on the hero', async () => {
    const beside = (id, more = '') =>
      is(
        `(() => { proto.goScene('square'); const h = proto.S.actors[0], o = proto.object('${id}'); [h.i, h.j] = [Math.round(o.i) + 1, Math.round(o.j)]; h.path = []; ${more}; proto.setTarget('${id}', true); })()`,
      );
    await beside('captain');
    await h.hit('A');
    want('at once', await top(), 'talk');
    await page.wait(260);
    await h.hit('B', 'A');
    want('ended', await top(), 'world');
    await h.hit('A');
    want('a second talk', await top(), 'talk');
    await page.wait(260);
    await h.hit('Menu');
    want('the game menu over a talk', await top(), 'menu');
    await h.hit('B', 'B', 'A');
    want('ended again', await top(), 'world');
    await beside('tar');
    await h.hit('A');
    want('the crate', await top(), 'exchange');
    await h.hit('B');
    await is(
      `(() => { proto.goScene('square'); const h = proto.S.actors[0], d = proto.object('door'); d.open = true; [h.i, h.j] = [d.i, d.j]; h.path = []; proto.setTarget('door', true); })()`,
    );
    await h.hit('A');
    want('the door stays open', await is(`proto.object('door').open`), true);
    const a = await place();
    await h.push(0, 1, 300);
    const b = await place();
    if (Math.hypot(b[0] - a[0], b[1] - a[1]) < 0.3) throw new Error('the hero is stuck in the doorway');
    await is(`proto.object('door').open = false; proto.goScene('square')`);
  });
  await step('camera and zoom', async () => {
    await h.stick(1, 0, 2);
    await page.wait(400);
    await h.stick(0, 0, 2);
    if (Math.abs(await is('proto.Cam.di')) < 1) throw new Error('the camera did not move');
    await h.hit('R3');
    want('zoom', await is('proto.Cam.zoom'), 0.8);
    await h.hit('R3', 'R3');
  });
  await step('names nearby, menu of a target, two ways', async () => {
    await is(`proto.goScene('square')`);
    await h.hit('DU');
    want('layer', await top(), 'nearby');
    await h.hit('X');
    want('layer', await top(), 'list');
    await h.hit('B');
    want('layer', await top(), 'world');
    await h.hold('A', 600);
    want('held', await top(), 'list');
    await h.hit('B');
  });
  await step('slots: LT held and tapped, a second tap closes', async () => {
    await h.down('LT');
    want('held', await is('proto.LtState.on'), 'held');
    await h.up('LT');
    want('tapped', await is('proto.LtState.on'), 'tapped');
    await h.hit('LT');
    want('closed', await is('proto.LtState.on'), null);
    await is(`proto.S.fatigue = 41`);
    await h.hit('LT', 'B');
    want('blue tonic', await is('proto.S.fatigue'), 71);
    want('layer closed by its use', await is('proto.LtState.on'), null);
  });
  await step('orders', async () => {
    await h.hit('DD', 'DR', 'DU', 'DU', 'DU', 'A');
    want('Fenn', await is('proto.S.orders.fenn'), 'wait');
    await h.hit('DD', 'DL', 'DD', 'DU', 'A');
  });
  await step('a talk that leads to trade', async () => {
    await is(`proto.goScene('square'); proto.Aim.id = 'captain'`);
    await h.hit('A');
    await page.until(`proto.onTop().name === 'talk'`);
    await h.hit('DD');
    want('guarded', await is('proto.focusName()'), 'q:0');
    await page.wait(260);
    await h.hit('DD', 'A');
    await page.wait(260);
    want('next line', await is('proto.onTop().data.node'), 'asked');
    await h.hit('DD', 'A');
    want('layer', await top(), 'exchange');
  });
  await step('trade: buy several, sell one, a refusal', async () => {
    const c = await is('proto.S.coins'),
      n = await is(`proto.count('red')`);
    await h.hit('DD', 'DD', 'A');
    want('layer', await top(), 'amount');
    await h.hit('DR', 'A');
    want('tonics', await is(`proto.count('red')`), n + 2);
    if ((await is('proto.S.coins')) >= c) throw new Error('nothing was paid');
    await h.hit('RT');
    await h.hit('DD', 'A');
    want('axe sold', await is(`proto.count('axe')`), 0);
    if (await is('test.focusFault()')) throw new Error(await is('test.focusFault()'));
    await h.hit('A');
    want('coat refused', await is(`proto.count('coat')`), 1);
    await h.hit('B');
    want('back in the talk', await top(), 'talk');
    await page.wait(300);
    await h.hit('B', 'B');
    want('B does not end a talk', await top(), 'talk');
    want('B leads to the last answer', await is(`proto.focusName() === 'q:' + (document.querySelectorAll('[data-f^="q:"]').length - 1)`), true);
    await h.hit('A');
    await page.wait(100);
    want('world', await top(), 'world');
  });
  await step('inventory: wear, move by hand, split, drop, sort and undo, filter', async () => {
    const find = k => `proto.S.bag.find(b => b.k === '${k}')`;
    await h.hit('View');
    want('layer', await top(), 'Inventory');
    await h.to('b:' + (await is(find('coat') + '.id')), 'DD');
    await h.hit('A');
    want('coat on', await is('proto.S.worn.Armour'), 'coat');
    want('vest in the bag', await is(`proto.count('vest')`), 1);
    await h.to('b:' + (await is(find('lamp') + '.id')), 'DD');
    await h.hit('X', 'DD', 'A');
    want('lifted', await is('proto.focusName()'), 'lift');
    await h.hit('DD', 'DD', 'DD', 'DD', 'DD', 'A');
    want('still lifted, the flasks are in the way', await is('proto.focusName()'), 'lift');
    await h.hit('DR', 'A');
    want('lamp lies', await is(`(({ i, j }) => [i, j])(${find('lamp')})`), [5, 9]);
    await h.to('b:' + (await is(find('rounds') + '.id')), 'DD');
    await h.hit('X', 'DD', 'A');
    want('split asks', await top(), 'amount');
    await h.hit('DU', 'A');
    want('two piles', await is(`proto.S.bag.filter(b => b.k === 'rounds').map(b => b.n).sort()`), [11, 37]);
    await h.to('b:' + (await is(find('pipe') + '.id')), 'DD');
    await h.hit('X', 'DU', 'DU', 'A');
    want('dropped', await is(`proto.count('pipe')`), 0);
    const pile = await is(
      `(() => { const b = proto.S.bag.find(b => b.k === 'rounds' && b.n === 37); proto.S.bag.splice(proto.S.bag.indexOf(b), 1); const o = { ...proto.S.things.at(-1), id: 'pile', gives: 'rounds', n: 37, gone: false }; proto.S.things.push(o); proto.reach(o); return [proto.count('rounds'), o.gone]; })()`,
    );
    want('a pile comes back whole', pile, [48, true]);
    const was = await is('JSON.stringify(proto.S.bag.map(b => [b.id, b.i, b.j]).sort())');
    await h.hit('X', 'DU', 'A');
    if ((await is('JSON.stringify(proto.S.bag.map(b => [b.id, b.i, b.j]).sort())')) === was) throw new Error('not sorted');
    await h.hit('X', 'DU', 'A');
    want('as before', await is('JSON.stringify(proto.S.bag.map(b => [b.id, b.i, b.j]).sort())'), was);
    await h.hit('RT');
    want('filter', await is(`proto.MEMORY['Inventory:part'].at`), 2);
  });
  await step('the grid: from the list and back, taken up, put down, laid back, the body, the filter, a held stick', async () => {
    const id = async k => await is(`proto.S.bag.find(b => b.k === '${k}').id`),
      focus = () => is('proto.focusName()'),
      lies = k => is(`(({ i, j }) => [i, j])(proto.S.bag.find(b => b.k === '${k}'))`);
    await is(`proto.goScene('square'); proto.startAgain(); proto.render()`);
    await h.hit('View');
    const ring = await id('ring'),
      mirror = await id('mirror'),
      gears = await id('gears');
    await h.to('b:' + ring, 'DD');
    await h.hit('DR');
    want('the same thing in the grid', await focus(), 'g:' + ring);
    await h.hit('DD');
    want('below the ring', await focus(), 'g:' + mirror);
    await h.hit('DU', 'DL');
    want('left of the ring', await focus(), 'g:' + gears);
    // Taken up by one press and put down elsewhere; then taken up and laid back.
    await h.hit('R3');
    want('taken up', await focus(), 'lift');
    await h.hit('DD', 'DD', 'DD', 'DD', 'DD', 'DD', 'DD', 'A');
    want('put down', [await lies('gears'), await focus()], [[7, 10], 'g:' + gears]);
    await h.hit('R3', 'DL', 'B');
    want('laid back', [await lies('gears'), await focus(), await top()], [[7, 10], 'g:' + gears, 'Inventory']);
    // The menu and Y as in the list.
    await h.hit('X');
    want('the menu', await top(), 'list');
    await h.hit('B');
    want('back from the menu', await focus(), 'g:' + gears);
    // The page is left and opened again: still in the grid.
    await h.hit('B', 'View');
    want('remembered', await focus(), 'g:' + gears);
    // A held stick stops at the edge, a new push leads to the list.
    await h.push(-1, 0, 1300);
    want('held to the edge', (await focus())[0], 'g');
    await h.push(-1, 0, 60);
    want('a new push', (await focus())[0], 'b');
    // The filter keeps the place; the coat is worn from the grid, and the vest lies where the focus is.
    await h.hit('DR', 'RT', 'RT');
    want('clothes only', await is(`document.querySelector('#hud .fo').dataset.f[0] + [...document.querySelectorAll('[data-f^="g:"]')].length`), 'g4');
    await h.hit('LT', 'LT', 'LT');
    want('worn', [await is(`proto.MEMORY['Inventory:part'].at`), (await focus())[0]], [0, 'g']);
    await is(`proto.onTop().focus = 'g:' + proto.S.bag.find(b => b.k === 'coat').id; proto.render()`);
    await h.hit('A');
    want('coat on, the vest in its place', [await is('proto.S.worn.Armour'), await focus()], ['coat', 'g:' + (await id('vest'))]);
    for (let i = 0; i < 12 && (await focus())[0] === 'g'; i++) await h.hit('DL');
    want('on the body', (await focus())[0], 'w');
    await h.to('w:Weapon', 'DL');
    await h.hit('DR', 'DR', 'DR');
    want('from the body into the grid', (await focus())[0], 'g');
    await h.hit('B');
    want('world', await top(), 'world');
    await h.hit('View');
    await is(`proto.MEMORY['Inventory:part'].at = 1; proto.onTop().focus = proto.focusName().replace('g:', 'b:'); proto.render()`);
  });
  await step('a point spent, taken back, spent and kept', async () => {
    await h.hit('RB');
    want('layer', await top(), 'Character');
    await h.hit('A');
    want('points', await is('proto.S.points'), 1);
    await h.hit('Menu');
    want('asks before the menu too', await top(), 'box');
    await page.wait(260);
    await h.hit('Menu');
    want('no way round the question', await top(), 'box');
    await h.hit('DR', 'A');
    want('stays', await top(), 'Character');
    await h.hit('X');
    want('points', await is('proto.S.points'), 2);
    await h.hit('Menu');
    want('menu', await top(), 'menu');
    await h.hit('B');
    await h.hit('DR', 'A', 'RB');
    want('asks', await top(), 'box');
    await page.wait(260);
    await h.hit('A');
    want('layer', await top(), 'Spells');
    want('kept', await is('proto.S.points'), 1);
  });
  await step('a spell put on a button', async () => {
    await h.to('s:6:1', 'DR');
    await h.hit('Y');
    want('layer', await top(), 'assign');
    await h.hit('RT');
    want('slot 4', await is('proto.S.slots[3]'), 'ward');
    await h.hit('Y', 'LT', 'X');
    want('slot 5', await is('proto.S.slots[4]'), 'ward');
  });
  await step('schematics, logbook, map, rest, fate', async () => {
    await h.hit('RB');
    await h.hit('A');
    want('built', await is(`proto.count('signal')`), 1);
    await h.hit('RB', 'RT', 'DD', 'RB');
    want('layer', await top(), 'Map');
    await h.hit('DD', 'A', 'DD', 'A');
    want('points', await is('proto.S.way.World.length'), 2);
    await h.hit('X');
    await h.push(1, 0.3, 300);
    await h.hit('A', 'B');
    want('points', await is('proto.S.way.World.length'), 3);
    await h.hit('Y');
    await h.hit('Menu');
    want('the menu over a trip', await top(), 'menu');
    await h.hit('B');
    want('the trip goes on', await is('!!proto.onTop().data.trip'), true);
    await page.until(`proto.onTop().name === 'box'`, 12000);
    await page.wait(260);
    await h.hit('A');
    await h.hit('RB');
    want('layer', await top(), 'Rest');
    const m = await is('proto.S.min');
    await h.hit('A');
    want('rested', await is(`Math.round(proto.S.min - ${m})`), 480);
    await h.hit('RB', 'DD', 'A');
    want('armed', await is('proto.S.armed'), [1]);
    await h.hit('B');
    want('world', await top(), 'world');
  });
  await step('a round: path and cost, called shot, ground spell, tonic, end of the turn, victory', async () => {
    await is(`proto.startAgain(); proto.OPT.fast = true; proto.goScene('fight')`);
    await page.wait(200);
    want('focus', await is('proto.focusName()'), 'marker:18,8');
    await h.push(1, 0, 60);
    want('marker', await is('proto.focusName()'), 'marker:19,7');
    want('cost', await is('proto.planWords().use'), 2);
    await h.hit('A');
    await page.until('proto.S.fight.pts === 12');
    await page.until('proto.S.fight && !proto.Play.run');
    await h.hit('LT', 'Y');
    want('fire', await top(), 'aimer');
    await h.push(0, 1, 60);
    await h.push(0, -1, 60);
    await h.hit('A');
    want('paid', await is('proto.S.fight.pts'), 8);
    await h.hit('DR', 'DU', 'DU');
    want('head', (await is('proto.focusName()')).slice(-2), ':0');
    await h.hit('RB');
    want('tonic', await is('proto.S.fight.pts'), 4);
    const stood = await place();
    await h.hit('LT', 'DU', 'X');
    want('menu in a round', await top(), 'list');
    want(
      'nobody walks for nothing',
      await is(`(() => { const f = proto.S.actors.find(a => a.id === 'vark'); return proto.goTo([Math.round(f.i), Math.round(f.j)], 1, () => {}); })()`),
      false,
    );
    await h.hit('B');
    want('still there', await place(), stood);
    await h.hit('LB');
    want('asks', await top(), 'box');
    await h.hit('LB');
    want('a double tap does not end it', await top(), 'box');
    await page.wait(260);
    await h.hit('A');
    want('A keeps the turn', [await top(), await is('proto.S.fight.pts')].join(), 'turn,4');
    await h.hit('LB');
    await page.wait(260);
    await h.hit('LB');
    for (let n = 0; n < 60 && (await is('!!proto.S.fight')); n++) {
      await page.until(`!proto.S.fight || proto.focusName().startsWith('marker') || proto.focusName().startsWith('foe')`, 20000);
      if (!(await is('!!proto.S.fight'))) break;
      if (n === 0) await is('proto.S.actors[0].hp = 80');
      if ((await is('proto.S.fight.aim')) === null) await h.hit('DR');
      await h.hit('A');
      await page.wait(350);
    }
    want('over', await is('proto.S.fight'), null);
    want('foes left', await is(`proto.S.actors.filter(a => a.side === 'foe' && a.hp > 0).length`), 0);
    want('box', await top(), 'box');
    await page.wait(260);
    await h.hit('A');
    want('world', await top(), 'world');
  });
  await step('game menu, save, load, options, start again', async () => {
    await h.hit('Menu', 'DD', 'DD', 'DD', 'A');
    want('layer', await top(), 'options');
    await h.hit('DR');
    want('rounds', await is('proto.OPT.fast'), false);
    await h.hit('B', 'DD', 'A');
    want('saved', await is('proto.SAVES.length'), 1);
    await is('proto.S.coins = 5');
    await h.hit('DD', 'DD', 'A', 'A');
    if ((await is('proto.S.coins')) === 5) throw new Error('not loaded');
    await h.hit('Menu', 'DU', 'A');
    await page.wait(260);
    await h.hit('A');
    want('new', await is('proto.S.coins'), 1284);
  });
  await step('signs follow the device', async () => {
    want('pad', await is('proto.Input.dev'), 'pad');
    await page.key('keyDown', 'ArrowRight');
    await page.key('keyUp', 'ArrowRight');
    await page.wait(60);
    want('keys', await is('proto.Input.dev'), 'key');
    if (!(await is(`!!document.querySelector('#hud .g.key')`))) throw new Error('no key signs');
    await h.hit('B');
    await page.wait(60);
    want('pad again', await is('proto.Input.dev'), 'pad');
  });
}

async function keysAndTouch(page) {
  const is = code => page.run(code),
    want = (what, got, wanted) =>
      report(`1280 x 800, ${what}`, JSON.stringify(got) === JSON.stringify(wanted), JSON.stringify(got) === JSON.stringify(wanted) ? '' : JSON.stringify(got));
  await page.size(1280, 800, true);
  await page.open(PAGE);
  await is(IN_PAGE);
  const key = async c => {
    await page.key('keyDown', c);
    await page.wait(40);
    await page.key('keyUp', c);
    await page.wait(40);
  };
  const spot = sel =>
    is(`(() => { const r = document.querySelector(${JSON.stringify(sel)}).getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; })()`);
  const finger = async sel => {
    await page.touch(...(await spot(sel)));
    await page.wait(90);
  };
  await key('Enter');
  await key('Tab');
  want('keys open the pages', await is('proto.onTop().name'), 'Inventory');
  await finger('[data-strip="RB:2"]');
  want('a tap on a tab', await is('proto.onTop().name'), 'Spells');
  await finger('[data-f="s:12:0"]');
  want('a tap casts the spell', await is('proto.onTop().name'), 'aimer');
  await finger('[data-press="B"]');
  want('a tap on the sign of B', await is('proto.onTop().name'), 'world');
  const a = await is('[proto.S.actors[0].i, proto.S.actors[0].j]');
  await page.touch(560, 330);
  await page.wait(900);
  const b = await is('[proto.S.actors[0].i, proto.S.actors[0].j]');
  want('a tap on the ground walks', Math.hypot(b[0] - a[0], b[1] - a[1]) > 0.8, true);
  await is(`proto.goScene('talk')`);
  await page.wait(330);
  await finger('[data-f="q:2"]');
  want('a tap answers', await is('proto.onTop().name'), 'exchange');
  want('no focus lost', await is('test.focusFault()'), '');
  const small = await is(
    `(() => { let s = 999; for (const e of document.querySelectorAll('#hud span')) if (e.textContent.trim()) s = Math.min(s, parseFloat(getComputedStyle(e).fontSize)); return s * document.querySelector('#stage').getBoundingClientRect().width / 1920; })()`,
  );
  want('smallest letter over the 9 px of the Steam Deck', small > 9, true);
}

// ---- the parts, each in a browser of its own ----
const SHARES = 3;
const SECOND = /^(a round|game menu|signs)/;
const PARTS = [
  ...Array.from({ length: SHARES }, (_, i) => ['measure', p => screens(p, i)]),
  ['faults', faults],
  ['bag', grid],
  ...[11, 22, 33].map(seed => ['monkey', p => monkey(p, seed)]),
  ['play', p => play(p, name => !SECOND.test(name))],
  ['play', p => play(p, name => SECOND.test(name))],
  ['touch', keysAndTouch],
];
const only = process.argv.includes('--only') ? process.argv[process.argv.indexOf('--only') + 1] : null;
const queue = PARTS.filter(p => !only || p[0] === only || (only === 'focus' && p[0] === 'measure'));

async function runPart([name, f]) {
  const page = await launch();
  try {
    await page.open(PAGE);
    await page.run(IN_PAGE);
    await f(page);
  } catch (e) {
    report(`${name}, the test itself`, false, e.stack);
  } finally {
    await page.close();
  }
  if (page.errors.length) report(`${name}, no error in the page`, false, page.errors[0].slice(0, 400));
  const out = page.requests.filter(r => !/^(file|data|blob):/.test(r));
  if (out.length) report(`${name}, no request to a network`, false, out[0]);
}

if (!queue.length) report(`a part named ${only}`, false);
const measured = queue.some(p => p[0] === 'measure');
await Promise.all(
  Array.from({ length: 5 }, async () => {
    while (queue.length) await runPart(queue.shift());
  }),
);
if (measured)
  report(
    'measure and focus',
    total.good === SCREENS.length,
    `${total.good} of ${SCREENS.length} screens; ${total.texts} texts, smallest ${total.smallest.toFixed(1)} px, lowest contrast ${total.contrast.toFixed(1)} : 1; ${total.targets} touch targets, smallest ${total.target.toFixed(0)} px; ${total.elements} elements reached with the D-pad`,
  );
if (!failed) console.log('ok   no error in a page, no request to a network');
console.log(failed ? `${failed} FAILED` : 'PASS');
process.exit(failed ? 1 : 0);
