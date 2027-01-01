/* The page around a scene: the choice of its styles, the time line of its example, and the hands (mouse, keys, gamepad). It knows no scene by name and no rule of one. */
(() => {
'use strict';
const PP = window.PadPrototype, $ = id => document.getElementById(id), FIRST = PP.scenes[0].id;
const named = line => (line.match(/#?([a-z][a-z-]*):/) || [])[1] || FIRST;      // a line without a name belongs to the first scene, as all lines of its rounds did
const scene = PP.scenes.find(s => s.id === named(location.hash)) || PP.scenes[0], T = scene.numbers, VIEW = scene.view, L = T.loop.length, rows = scene.elements;
const names = { wood: 'Brass and wood', glass: 'Dark glass', full: 'Full', calm: 'Calm', off: 'Off' };
const styles = Object.fromEntries(rows.map(([l]) => [l, Object.keys(T[l]).filter(k => /^\d+$/.test(k))]));
const other = (D, f) => D.variants && f && f !== D.usual ? f : '';      // the letter of a variant is written only when it is not the usual one
const letter = s => (s.match(/[abc]$/) || [''])[0];
const strip = ({ name, ...rest }) => rest;
let st = strip(Object.values(T.sets)[0]), kept = null, showKept = false, view = null, free = null;
const finishes = {}; for (const [l] of rows) for (const n of styles[l]) if (T[l][n].finishes) finishes[l + n] = 'a';

$('title').textContent = scene.title; $('round').textContent = T.round ? 'round ' + T.round : '';

// ---- the choice as one line: scene:theme.motion.style.style..., the styles in the order of scene.elements
const write = s => '#' + (scene.id === FIRST ? '' : scene.id + ':') + [s.theme, s.motion, ...rows.map(([l]) => s[l])].join('.');
const shape = new RegExp(`(wood|glass)\\.(full|calm|off)((\\.\\d+[abc]?){${rows.length}})(?![.\\w])`);
function read(line) {
  const p = named(line) === scene.id && (line.match(shape) || [])[0]; if (!p) return null;
  const [theme, motion, ...v] = p.split('.'), s = { theme, motion };
  for (let i = 0; i < rows.length; i++) { const [l] = rows[i], n = parseInt(v[i], 10), D = T[l][n]; if (!D || !styles[l].includes(n + '')) return null; s[l] = D.finishes ? n + (letter(v[i]) || 'a') : n + other(D, letter(v[i])); }
  return s;
}
function choose(s, quiet) { st = { ...st, ...s }; for (const [l] of rows) { const m = st[l].match(/^(\d+)([abc])$/); if (m && T[l][m[1]].finishes) finishes[l + m[1]] = m[2]; } show(); if (!quiet) try { history.replaceState(null, '', write(st)); } catch { location.hash = write(st); } }
function visit(id) { location.hash = '#' + id + ':'; location.reload(); }

// ---- time
let mode = 'loop', playing = true, speed = 1, local = 0, round = 1, focus = null, part = 0, last = 0, now = 0;
const spans = () => focus ? T.loop.focus[focus] : [[0, L]];
function advance(ms) {
  local += ms; const list = spans(), [, to] = list[part];
  if (local >= to) { const over = local - to; part = (part + 1) % list.length; if (focus) { local = list[part][0] + Math.min(over, 50); if (list.length === 1 || part === 0) round = 1; } else { local = over; round++; } }
}
function jump(t) { local = t; round = 1; const i = spans().findIndex(([a, b]) => t >= a && t < b); if (i < 0) { focus = null; part = 0; show(); } else part = i; }
function setFocus(l) { focus = l; part = 0; round = 1; if (l) { const s = T.loop.focus[l], i = s.findIndex(([a, b]) => local >= a && local < b); if (i < 0) local = s[0][0]; else part = i; } else local %= L; playing = true; show(); }
const partNow = () => T.loop.parts.reduce((a, p) => p[0] <= local % L ? p[1] : a, '');

// ---- the list
const chip = (html, f, title) => { const b = document.createElement('button'); b.className = 'chip'; b.innerHTML = html; if (title) b.title = title; b.onclick = e => { f(); if (e.detail) b.blur(); }; return b; };
const marks = [];            // [button, is it chosen]
const add = (box, b, on) => { box.append(b); marks.push([b, on]); };
for (const s of PP.scenes) add($('scenes'), chip(s.title, () => s === scene || visit(s.id)), () => s === scene);
for (const s of Object.values(T.sets)) add($('sets'), chip(s.name, () => choose(strip(s))), () => write(st) === write(strip(s)));
for (const k of ['wood', 'glass']) add($('themes'), chip(names[k], () => choose({ theme: k })), () => st.theme === k);
for (const k of ['full', 'calm', 'off']) add($('motions'), chip(names[k], () => choose({ motion: k })), () => st.motion === k);
function pick(l, v) {
  choose({ [l]: v }); if (mode === 'hand') { if (free.picked) free.picked(l, now); show(); return; }
  if (focus !== l && !T.loop.focus[l].some(([a, b]) => local >= a && local < b)) setFocus(l);       // nothing of it is to be seen now
}
for (const [l, title] of rows) {
  const row = document.createElement('div'), head = document.createElement('header'), box = document.createElement('div'), abc = document.createElement('div'), name = document.createElement('button');
  row.className = 'row'; box.className = 'run'; abc.className = 'abc'; name.className = 'name'; name.textContent = title; name.title = 'Play only the part of the example that shows it'; name.onclick = e => { setMode('loop'); setFocus(focus === l ? null : l); if (e.detail) name.blur(); };
  for (const n of styles[l]) add(box, chip(`<b>${n}</b>${T[l][n].name}`, () => pick(l, T[l][n].finishes ? n + finishes[l + n] : n + other(T[l][n], letter(st[l]))), T[l][n].motion && T[l][n].motion.accent), () => parseInt(st[l], 10) === +n);
  const varied = styles[l].find(n => T[l][n].variants), part = f => T[l][parseInt(st[l], 10)][f];
  if (varied) for (const f of 'ab') add(abc, chip(`<b>${f}</b>${T[l][varied].variants[f]}`, () => choose({ [l]: parseInt(st[l], 10) + other(T[l][parseInt(st[l], 10)], f) })), () => (letter(st[l]) || part('usual')) === f);
  for (const f of 'abc') if (styles[l].some(n => T[l][n].finishes)) add(abc, chip(`<b>${f}</b>${T.finishes[f].name}`, () => pick(l, parseInt(st[l], 10) + f)), () => st[l].endsWith(f));
  head.append(name, abc); row.append(head, box); $('rows').append(row); marks.push([row, () => focus === l && mode === 'loop', 'focus']); marks.push([abc, () => !part('finishes') && !part('variants'), 'hidden']);
}
function show() {
  for (const [b, on, what] of marks) { const v = !!on(); if (what === 'focus') b.classList.toggle('focus', v); else if (what === 'hidden') b.hidden = v; else b.setAttribute('aria-pressed', v); }
  document.documentElement.classList.toggle('glass', st.theme === 'glass'); document.body.classList.toggle('hand', mode === 'hand'); if (document.activeElement !== $('line')) $('line').value = write(st);
  $('mode-loop').setAttribute('aria-pressed', mode === 'loop'); $('mode-hand').setAttribute('aria-pressed', mode === 'hand'); $('play').textContent = playing ? 'Pause' : 'Play'; $('again').textContent = focus ? 'Show all of it' : 'Whole example'; $('again').setAttribute('aria-pressed', !focus); $('speed').textContent = 'Speed ' + ({ 1: '1', .5: '\u00bd', .25: '\u00bc', .1: '\u2152' })[speed];
  $('kept').disabled = !kept; $('kept').setAttribute('aria-pressed', showKept);
  $('help').innerHTML = mode === 'loop' ? 'Click the name of an element to repeat only its part. <b>Space</b> pause, <b>, .</b> one frame, <b>F</b> full screen, hold <b>C</b> for the kept choice. A click on the picture, an arrow key or the gamepad gives you the lead.' : free ? free.help : '';
}

// ---- hands
function setMode(m) { if (mode === m || !free) return; mode = m; if (m === 'hand') free.start(now); show(); }
const act = a => { a.run(now); show(); };
class Repeat {              // one step at once, the next after repeatFirst, then every repeatNext
  constructor() { this.dir = null; }
  update(dir, t, step) {
    if (!dir) { this.dir = null; return; }
    if (!this.dir) { this.dir = dir; this.next = t + free.repeat.repeatFirst; step(dir); return; }
    this.dir = dir; while (t >= this.next) { this.next += free.repeat.repeatNext; step(dir); }
  }
}
const keys = new Set(), keyRepeat = new Repeat(), padRepeat = new Repeat(), arrows = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }; let firstKey = 0, origin = null;
const stepHand = d => free.step(d, now);
function keyDir() { let x = 0, y = 0; for (const k of keys) { x += arrows[k][0]; y += arrows[k][1]; } return x || y ? [Math.sign(x), Math.sign(y)] : null; }
addEventListener('keydown', e => {
  if (!view || e.target === $('line') || e.metaKey || e.ctrlKey || e.altKey) return; const k = e.key, t = now;
  if (arrows[k]) {
    e.preventDefault(); if (e.repeat) return; setMode('hand');
    if (keys.size === 1 && !keys.has(k) && t - firstKey < 80 && origin) { keys.add(k); const d = keyDir(); if (d && d[0] && d[1]) { free.back(origin, t); stepHand(d); keyRepeat.dir = d; } }   // two arrows pressed together are one slanting step
    else { const first = !keys.size; if (first) { firstKey = t; origin = free.back ? free.place() : null; } keys.add(k); if (first) { keyRepeat.dir = null; keyRepeat.update(keyDir(), t, stepHand); } } return;
  }
  const onButton = document.activeElement && document.activeElement.tagName === 'BUTTON'; if (onButton && (k === 'Enter' || k === ' ')) return; const c = k.toLowerCase();
  if (c === 'f') return whole(); if (c === 'c' && kept) { showKept = true; return show(); }
  if (mode === 'loop') { if (k === ' ') { e.preventDefault(); playing = !playing; show(); } if (k === ',' || k === '.') { playing = false; const all = spans().some(([, b]) => b > L) ? 2 * L : L; jump((local + (k === '.' ? 1000 / 60 : -1000 / 60) + 2 * L) % all); show(); } return; }
  if (e.repeat) return; const a = free.actions.find(q => q.keys.includes(c)); if (a) { if (c === ' ' || c === 'enter') e.preventDefault(); act(a); }
});
addEventListener('keyup', e => { keys.delete(e.key); if (e.key.toLowerCase() === 'c' && showKept) { showKept = false; show(); } }); addEventListener('blur', () => { keys.clear(); showKept = false; });
const stage = $('stage');
const under = e => { const r = stage.getBoundingClientRect(); return [(e.clientX - r.left) / r.width * VIEW.w, (e.clientY - r.top) / r.height * VIEW.h]; };
stage.addEventListener('pointermove', e => { if (mode === 'hand') free.point(...under(e), now); idleAt = performance.now() + 2500; });
stage.addEventListener('pointerdown', e => { if (e.button || !view) return; if (mode === 'loop') { setMode('hand'); free.point(...under(e), now); return; } free.press(...under(e), now); show(); });
stage.addEventListener('contextmenu', e => { e.preventDefault(); const a = mode === 'hand' && free.actions.find(q => q.cancel); if (a) act(a); });
let wheel = 0; stage.addEventListener('wheel', e => { if (mode !== 'hand' || !free.wheel) return; e.preventDefault(); wheel += e.deltaY; if (Math.abs(wheel) > 40) { free.wheel(Math.sign(wheel), now); wheel = 0; } }, { passive: false });
const held = {}; let stickOn = false;
function pads() {
  let g = null; for (const q of navigator.getGamepads ? navigator.getGamepads() : []) if (q && q.connected && (!g || q.mapping === 'standard')) g = q; if (!g) { padRepeat.update(null); return; }
  const b = i => !!(g.buttons[i] && (g.buttons[i].pressed || g.buttons[i].value > .5)), x = g.axes[0] || 0, y = g.axes[1] || 0, far = Math.hypot(x, y); stickOn = far > (stickOn ? free.repeat.stickRelease : free.repeat.stickPress);
  let d = b(12) || b(13) || b(14) || b(15) ? [b(15) - b(14), b(13) - b(12)] : stickOn ? (() => { const a = Math.round(Math.atan2(y, x) / (Math.PI / 4)) * Math.PI / 4; return [Math.round(Math.cos(a)), Math.round(Math.sin(a))]; })() : null; if (d && !d[0] && !d[1]) d = null;
  const any = d || g.buttons.some((q, i) => b(i)); if (any && mode === 'loop') setMode('hand'); if (mode !== 'hand') return;
  padRepeat.update(d, now, stepHand);
  for (const a of free.actions) if (a.pad !== undefined) { const i = a.pad, down = b(i); if (down && !held[i]) act(a); held[i] = down; }
}

// ---- buttons
const on = (id, f) => $(id).addEventListener('click', e => { f(); show(); if (e.detail) $(id).blur(); });
on('mode-loop', () => setMode('loop')); on('mode-hand', () => setMode('hand')); on('play', () => playing = !playing); on('again', () => setFocus(null)); on('speed', () => speed = { 1: .5, .5: .25, .25: .1, .1: 1 }[speed]);
on('keep', () => { kept = { ...st }; $('keep').textContent = 'Kept ' + write(kept).slice(1); $('keep').title = 'Keeps the present choice instead'; });
$('kept').addEventListener('pointerdown', () => { showKept = !!kept; show(); }); addEventListener('pointerup', () => { if (showKept) { showKept = false; show(); } });
let idleAt = 0; function whole() { const w = document.body.classList.toggle('whole'); idleAt = performance.now() + 2500; if (w && document.documentElement.requestFullscreen) document.documentElement.requestFullscreen().catch(() => {}); else if (!w && document.fullscreenElement) document.exitFullscreen().catch(() => {}); fit(); }
on('whole', whole); on('back', whole); document.addEventListener('fullscreenchange', () => { if (!document.fullscreenElement && document.body.classList.contains('whole')) { document.body.classList.remove('whole'); } fit(); });
on('copy', () => { const i = $('line'), text = write(st), done = () => { $('copy').textContent = 'Copied'; setTimeout(() => $('copy').textContent = 'Copy', 1400); }, old = () => { i.value = text; i.select(); document.execCommand('copy') && done(); }; navigator.clipboard ? navigator.clipboard.writeText(text).then(done, old) : old(); });
function follow(line, quiet) { const s = read(line); if (s) return choose(s, quiet); const id = named(line); if (id !== scene.id && PP.scenes.some(q => q.id === id) && new RegExp('(wood|glass)\\.').test(line)) { location.hash = line.slice(line.indexOf(id + ':')); location.reload(); } }
$('line').addEventListener('input', () => follow($('line').value)); $('line').addEventListener('focus', e => e.target.select()); $('line').addEventListener('blur', show);
addEventListener('hashchange', () => follow(location.hash, true));

// ---- the time line
const bar = $('time'); let drag = false; const seekBar = e => { const r = bar.getBoundingClientRect(); jump(Math.max(0, Math.min(.9999, (e.clientX - r.left) / r.width)) * L); };
bar.addEventListener('pointerdown', e => { drag = true; bar.setPointerCapture(e.pointerId); seekBar(e); }); bar.addEventListener('pointermove', e => drag && seekBar(e)); bar.addEventListener('pointerup', () => drag = false);
let th = {}, colours = '';
function paintTime() {
  const d = Math.min(2, devicePixelRatio || 1), w = bar.clientWidth, h = 22; if (!w) return; if (bar.width !== Math.round(w * d)) { bar.width = Math.round(w * d); bar.height = h * d; } const c = bar.getContext('2d'), l = local % L;
  if (colours !== st.theme) { colours = st.theme; th = { brass: PP.colour('brass'), gold: PP.colour('gold'), lit: PP.colour('lit') }; }
  c.setTransform(d, 0, 0, d, 0, 0); c.clearRect(0, 0, w, h); const s = focus ? T.loop.focus[focus] : [[0, L]];
  c.fillStyle = th.brass; c.globalAlpha = .35; c.fillRect(0, 9, w, 4); c.globalAlpha = 1; c.fillStyle = th.gold; for (const [a, b] of s) { c.globalAlpha = .75; c.fillRect(a / L * w, 9, (Math.min(b, L) - a) / L * w, 4); if (b > L) c.fillRect(0, 9, (b - L) / L * w, 4); }
  c.globalAlpha = .8; c.fillStyle = th.brass; for (const [a] of T.loop.parts) c.fillRect(a / L * w, 5, 1, 12); c.globalAlpha = 1; c.fillStyle = th.lit; c.beginPath(); c.arc(l / L * w, 11, 6, 0, 7); c.fill();
}

// ---- frames
function fit() {
  const r = $('room').getBoundingClientRect(), w = Math.max(320, Math.floor(Math.min(r.width, r.height * 16 / 9))), px = Math.min(2560, Math.round(w * (devicePixelRatio || 1))), W = Math.round(px / 16) * 16;
  stage.style.width = w + 'px'; stage.style.height = Math.round(w * 9 / 16) + 'px'; if (stage.width !== W) { stage.width = W; stage.height = W * 9 / 16; }
}
new ResizeObserver(fit).observe($('room'));
let frames = [], shown = '';
function paint() {
  const use = showKept && kept ? kept : st;
  if (mode === 'hand') { free.update(now); free.frame(stage, now, use); } else view.example(stage, round * L + local, use);
}
function tick(at) {
  const ms = Math.min(100, at - last); last = at; now += ms;
  if (mode === 'loop' && playing && !drag) advance(ms * speed);
  pads(); if (mode === 'hand') keyRepeat.update(keyDir(), now, stepHand);
  paint(); paintTime();
  const q = mode === 'hand' ? '' : partNow(); if (q !== shown) $('what').textContent = shown = q;
  frames.push(at); while (frames[0] < at - 1000) frames.shift(); if (at - frames[0] > 950 && frames.length % 20 === 0) $('rate').textContent = frames.length + ' frames a second';
  document.body.classList.toggle('idle', performance.now() > idleAt); requestAnimationFrame(tick);
}
const fail = s => { $('bad').hidden = false; $('bad').textContent = s; };
async function open() {
  await Promise.all([500, 600, 700, 800].map(w => document.fonts.load(w + ' 18px Book'))).catch(() => {});      // without it the page is set in Georgia
  const { art, missing } = await PP.pictures(scene, /[?&]plain\b/.test(location.search));
  if (missing) { $('plain').hidden = false; $('plain').textContent = 'A simple scene of our own: the pictures of the game are ' + (missing === 'asked for' ? 'left out on purpose.' : 'not here. ./arcanum pad-prototype brings them.'); }
  view = scene.open(art); free = view.free;
  for (const a of free.actions) if (a.button) { const b = chip(a.button, () => act(a), a.title); if (a.on) add($('commands'), b, a.on); else { b.className = 'go'; $('commands').append(b); } }
  const s = read(location.hash); choose(s || {}, !s); fit(); last = performance.now(); requestAnimationFrame(t => { last = t; tick(t); });
  window.proto = { ...view.inside, view, scene, T, styles, missing, choose, read, write, setMode, setFocus, get st() { return st; }, get now() { return now; }, still(t) { mode = 'loop'; playing = false; focus = null; part = 0; local = t; round = 1; show(); paint(); }, size(w) { stage.width = w; stage.height = w * 9 / 16; } }; window.ready = true;
}
open().catch(e => fail(e.message));
})();
