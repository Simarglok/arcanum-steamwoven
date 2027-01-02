/* The page around a scene: the choice of its styles, the time line of its example, and the hands (mouse, keys, gamepad). It knows no scene by name and no rule of one. */
(() => {
'use strict';
const PP = window.PadPrototype, $ = id => document.getElementById(id), FIRST = PP.scenes[0].id, PLAIN = /[?&]plain\b/.test(location.search);
const named = line => (line.match(/#?([a-z][a-z-]*):/) || [])[1] || FIRST, sceneOf = id => PP.scenes.find(s => s.id === id);      // a line without a name belongs to the first scene, as all lines of its rounds did
const names = { wood: 'Brass and wood', glass: 'Dark glass', full: 'Full', calm: 'Calm', off: 'Off' };
const other = (D, f) => D.variants && f && f !== D.usual ? f : '';      // the letter of a variant is written only when it is not the usual one
const letter = s => (s.match(/[abc]$/) || [''])[0];
const strip = ({ name, ...rest }) => rest;
// What belongs to the scene that is open; enter() sets all of it.
let scene = null, T, VIEW, L, rows, former, styles, finishes, shape, st, view = null, free = null, missing = null, kept = null, showKept = false;

// ---- the choice as one line: scene:theme.motion.style.style..., the styles in the order of scene.elements; for a page also /125 or /150 (size of the text) and /800 (a screen of 1280 x 800) when they are not the usual; then @name for a situation of the scene that is not its first one
const write = s => '#' + (scene.id === FIRST ? '' : scene.id + ':') + [s.theme, s.motion, ...rows.map(([l]) => s[l])].join('.') + (scene.sizes ? (s.text > 1 ? '/' + Math.round(s.text * 100) : '') + (s.screen === '800' ? '/800' : '') : '') + (scene.situations && s.situation !== usual() ? '@' + s.situation : '');
const usual = () => scene.situations && Object.keys(scene.situations)[0];      // what the game brings about and nobody chooses: few points or many, the road or a town
function read(line) {
  const found = named(line) === scene.id && line.match(shape), p = found && found[0]; if (!p) return null; let was = ((found.groups || {}).was || '').slice(1);      // formerly: the numbers by which an old line named the situation, behind its styles
  const [theme, motion, ...v] = p.split('/')[0].split('.'), s = { theme, motion }; if (scene.sizes) { s.text = /\/125/.test(p) ? 1.25 : /\/150/.test(p) ? 1.5 : 1; s.screen = /\/800/.test(p) ? '800' : '1080'; }
  if (!was && scene.formerly && v.length > rows.length && scene.formerly[v[v.length - 1]]) was = v[v.length - 1];      // in a line without the field that came before it, it stands where that field was
  const old = was && scene.formerly[was]; if (was && !old) return null; if (was) v.pop(); if (v.length !== rows.length) { const then = former.find(f => f.length === v.length); v.splice(0, v.length, ...rows.map(([l]) => then.includes(l) ? v[then.indexOf(l)] : Object.values(T.sets)[0][l])); }      // an address from the time when more or less could be chosen here: what it does not name is as in the first set
  for (let i = 0; i < rows.length; i++) { const [l] = rows[i], n = parseInt(v[i], 10), D = T[l][n]; if (!D || !styles[l].includes(n + '') || letter(v[i]) && !(D.finishes ? T.finishes : D.variants || {})[letter(v[i])]) return null; s[l] = D.finishes ? n + (letter(v[i]) || 'a') : n + other(D, letter(v[i])); }
  const at = (line.match(/@(.*)$/) || [])[1] ?? (old || undefined); if (at !== undefined && !(scene.situations && at in scene.situations)) return null; if (scene.situations) s.situation = at || usual(); return s;
}
function choose(s, quiet) { st = { ...st, ...s }; for (const [l] of rows) { const m = st[l].match(/^(\d+)([abc])$/); if (m && T[l][m[1]].finishes) finishes[l + m[1]] = m[2]; } show(); if (!quiet) try { history.replaceState(null, '', write(st)); } catch { location.hash = write(st); } }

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
let marks = [];              // [button, is it chosen]
const add = (box, b, on) => { box.append(b); marks.push([b, on]); };
function pick(l, v) {
  choose({ [l]: v }); if (mode === 'hand') { if (free.picked) free.picked(l, now); show(); return; }
  if (focus !== l && !T.loop.focus[l].some(([a, b]) => local >= a && local < b)) setFocus(l);       // nothing of it is to be seen now
}
function list() {
  marks = []; for (const id of ['scenes', 'sets', 'themes', 'motions', 'texts', 'screens', 'situations', 'rows', 'commands']) $(id).replaceChildren(); $('title').textContent = scene.title; $('round').textContent = [T.round && 'round ' + T.round, PP.fresh && 'new: ' + PP.fresh].filter(Boolean).join(', '); $('sizes').hidden = !scene.sizes; $('situation').hidden = !scene.situations;
  for (const s of PP.scenes) if (!s.sample) add($('scenes'), chip(s.title, () => PP.visit(s.id, true)), () => s === scene);
  for (const s of Object.values(T.sets)) add($('sets'), chip(s.name, () => choose(strip(s))), () => write(st) === write({ ...st, ...strip(s) }));
  for (const k of ['wood', 'glass']) add($('themes'), chip(names[k], () => choose({ theme: k })), () => st.theme === k);
  for (const k of ['full', 'calm', 'off']) add($('motions'), chip(names[k], () => choose({ motion: k })), () => st.motion === k);
  if (scene.sizes) { for (const k of [1, 1.25, 1.5]) add($('texts'), chip(k * 100 + ' %', () => choose({ text: k })), () => st.text === k); for (const [k, n] of [['1080', '1920 \u00d7 1080'], ['800', '1280 \u00d7 800']]) add($('screens'), chip(n, () => { choose({ screen: k }); fit(); }), () => st.screen === k); }
  for (const [k, n] of Object.entries(scene.situations || {})) add($('situations'), chip(n, () => choose({ situation: k })), () => st.situation === k);
  for (const [l, title] of rows) {
    const row = document.createElement('div'), head = document.createElement('header'), box = document.createElement('div'), abc = document.createElement('div'), name = document.createElement('button');
    row.className = 'row'; box.className = 'run'; abc.className = 'abc'; name.className = 'name'; name.textContent = title; name.title = 'Play only the part of the example that shows it'; name.onclick = e => { setMode('loop'); setFocus(focus === l ? null : l); if (e.detail) name.blur(); };
    for (const n of styles[l]) add(box, chip(`<b>${n}</b>${T[l][n].name}`, () => pick(l, T[l][n].finishes ? n + finishes[l + n] : n + other(T[l][n], letter(st[l]))), T[l][n].motion && T[l][n].motion.accent), () => parseInt(st[l], 10) === +n);
    const varied = styles[l].find(n => T[l][n].variants), part = f => T[l][parseInt(st[l], 10)][f];
    if (varied) for (const f of 'ab') add(abc, chip(`<b>${f}</b>${T[l][varied].variants[f]}`, () => choose({ [l]: parseInt(st[l], 10) + other(T[l][parseInt(st[l], 10)], f) })), () => (letter(st[l]) || part('usual')) === f);
    for (const f of 'abc') if (styles[l].some(n => T[l][n].finishes)) add(abc, chip(`<b>${f}</b>${T.finishes[f].name}`, () => pick(l, parseInt(st[l], 10) + f)), () => st[l].endsWith(f));
    head.append(name, abc); row.append(head, box); $('rows').append(row); marks.push([row, () => focus === l && mode === 'loop', 'focus']); marks.push([abc, () => !part('finishes') && !part('variants'), 'hidden']);
  }
  for (const a of free.actions) if (a.button) { const b = chip(a.button, () => act(a), a.title); if (a.on) add($('commands'), b, a.on); else { b.className = 'go'; $('commands').append(b); } }
}
function show() {
  for (const [b, on, what] of marks) { const v = !!on(); if (what === 'focus') b.classList.toggle('focus', v); else if (what === 'hidden') b.hidden = v; else b.setAttribute('aria-pressed', v); }
  document.documentElement.classList.toggle('glass', st.theme === 'glass'); document.body.classList.toggle('hand', mode === 'hand'); if (document.activeElement !== $('line')) $('line').value = write(st);
  $('mode-loop').setAttribute('aria-pressed', mode === 'loop'); $('mode-hand').setAttribute('aria-pressed', mode === 'hand'); $('play').textContent = playing ? 'Pause' : 'Play'; $('again').textContent = focus ? 'Show all of it' : 'Whole example'; $('again').setAttribute('aria-pressed', !focus); $('speed').textContent = 'Speed ' + ({ 1: '1', .5: '\u00bd', .25: '\u00bc', .1: '\u2152' })[speed];
  $('kept').disabled = !kept; $('kept').setAttribute('aria-pressed', showKept);
  $('help').innerHTML = mode === 'loop' ? 'Click the name of an element to repeat only its part. <b>Space</b> pause, <b>, .</b> one frame, <b>F</b> full screen, hold <b>C</b> for the kept choice. A click on the picture, an arrow key or the gamepad gives you the lead.' : free ? free.help : '';
}

// ---- hands
const drop = () => { if (free && free.drop) free.drop(); };      // what is held when the page loses the hand
function setMode(m) { if (mode === m || !free) return; mode = m; drop(); if (m === 'hand') free.start(now, st); show(); }
const act = a => { a.run(now); if (a.up) a.up(now); show(); }, lift = a => { if (a.up) a.up(now); };      // a button of the page is pressed and let go at once
class Repeat {              // one step at once, the next after repeatFirst, then every repeatNext
  constructor() { this.dir = null; }
  update(dir, t, step) {
    if (!dir) { if (this.dir && free && free.rest) free.rest(t); this.dir = null; return; }
    if (!this.dir) { this.dir = dir; this.next = t + free.repeat.repeatFirst; step(dir, false); return; }
    this.dir = dir; while (t >= this.next) { this.next += free.repeat.repeatNext; step(dir, true); }
  }
}
const keys = new Set(), keyRepeat = new Repeat(), padRepeat = new Repeat(), arrows = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }; let firstKey = 0, origin = null;
const stepHand = (d, again = false) => free.step(d, now, again);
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
  if (e.repeat) return; if ('ijkl'.includes(c) && scene.sizes) { leans.add(c); return; } const a = free.actions.find(q => q.keys.includes(c)); if (a) { if (c === ' ' || c === 'enter' || c === 'tab') e.preventDefault(); a.run(now); show(); }
});
addEventListener('keyup', e => { keys.delete(e.key); leans.delete(e.key.toLowerCase()); const a = mode === 'hand' && view && free.actions.find(q => q.keys.includes(e.key.toLowerCase())); if (a) lift(a); if (e.key.toLowerCase() === 'c' && showKept) { showKept = false; show(); } }); addEventListener('blur', () => { keys.clear(); leans.clear(); showKept = false; drop(); });
const stage = $('stage');
const under = e => { const r = stage.getBoundingClientRect(); return [(e.clientX - r.left) / r.width * VIEW.w, scene.sizes ? (e.clientY - r.top) / r.width * VIEW.w - (r.height / r.width * VIEW.w - VIEW.h) / 2 : (e.clientY - r.top) / r.height * VIEW.h]; };
stage.addEventListener('pointermove', e => { if (mode === 'hand' && view) free.point(...under(e), now); idleAt = performance.now() + 2500; });
stage.addEventListener('pointerdown', e => { if (e.button || !view) return; if (mode === 'loop') { setMode('hand'); free.point(...under(e), now); return; } free.press(...under(e), now); show(); });
stage.addEventListener('contextmenu', e => { e.preventDefault(); const a = mode === 'hand' && free.actions.find(q => q.cancel); if (a) act(a); });
let wheel = 0; stage.addEventListener('wheel', e => { if (mode !== 'hand' || !free.wheel) return; e.preventDefault(); wheel += e.deltaY; if (Math.abs(wheel) > 40) { free.wheel(Math.sign(wheel), now); wheel = 0; } }, { passive: false });
const held = {}, leans = new Set(), quiet = ([x, y]) => { const far = Math.hypot(x, y); return far < .22 ? [0, 0] : [x / far * Math.min(1, (far - .22) / .73), y / far * Math.min(1, (far - .22) / .73)]; }; let stickOn = false, own = false, sticks = null, way = null, had = null;      // leans: I J K L as the right stick, or as the left one where the scene says leans: 'left'
function pads() {
  const lean = [leans.has('l') - leans.has('j'), leans.has('k') - leans.has('i')], walks = scene.leans === 'left'; sticks = { left: walks ? lean : [0, 0], right: walks ? [0, 0] : lean }; let g = null; for (const q of navigator.getGamepads ? navigator.getGamepads() : []) if (q && q.connected && (!g || q.mapping === 'standard' && g.mapping !== 'standard')) g = q; way = null; const pad = g ? g.index : null; if (pad !== had) { if (had !== null) { stickOn = false; padRepeat.update(null); g && g.buttons.forEach((q, i) => held[i] = q.pressed || q.value > .5); drop(); } had = pad; } if (!g) { for (const i in held) held[i] = false; return; }
  const b = i => !!(g.buttons[i] && (g.buttons[i].pressed || g.buttons[i].value > .5)), x = g.axes[0] || 0, y = g.axes[1] || 0, far = Math.hypot(x, y); stickOn = far > (stickOn ? free.repeat.stickRelease : free.repeat.stickPress);
  const X = g.axes[2] || 0, Y = g.axes[3] || 0; if (Math.hypot(x, y) > .22) sticks.left = quiet([x, y]); if (Math.hypot(X, Y) > .22) sticks.right = quiet([X, Y]);
  way = b(12) || b(13) || b(14) || b(15) ? [b(15) - b(14), b(13) - b(12)] : stickOn ? 'stick' : null; const any = way || Math.hypot(X, Y) > .5 || g.buttons.some((q, i) => b(i)); if (any && mode === 'loop') setMode('hand'); if (mode !== 'hand') return;
  if (way === 'stick') { const a = Math.round(Math.atan2(y, x) / (Math.PI / 4)) * Math.PI / 4; way = { stick: [Math.round(Math.cos(a)), Math.round(Math.sin(a))] }; } else if (way && !way[0] && !way[1]) way = null;
  for (const a of free.actions) if (a.pad !== undefined) { const i = a.pad, down = b(i); if (down && !held[i]) { a.run(now); show(); } else if (!down && held[i]) lift(a); held[i] = down; }
}
// The direction of the cross or the left stick, after the page has said whether the stick is its own.
// A scene whose cross does something else than the stick has free.cross.
const steer = () => { const stick = way && way.stick; padRepeat.update(stick ? own ? null : stick : way, now, !stick && free && free.cross ? (d, again = false) => free.cross(d, now, again) : stepHand); };

// ---- buttons
const on = (id, f) => $(id).addEventListener('click', e => { f(); show(); if (e.detail) $(id).blur(); });
on('mode-loop', () => setMode('loop')); on('mode-hand', () => setMode('hand')); on('play', () => playing = !playing); on('again', () => setFocus(null)); on('speed', () => speed = { 1: .5, .5: .25, .25: .1, .1: 1 }[speed]);
on('keep', () => { kept = { ...st }; $('keep').textContent = 'Kept ' + write(kept).slice(1); $('keep').title = 'Keeps the present choice instead'; });
$('kept').addEventListener('pointerdown', () => { showKept = !!kept; show(); }); addEventListener('pointerup', () => { if (showKept) { showKept = false; show(); } });
let idleAt = 0; function whole() { const w = document.body.classList.toggle('whole'); idleAt = performance.now() + 2500; if (w && document.documentElement.requestFullscreen) document.documentElement.requestFullscreen().catch(() => {}); else if (!w && document.fullscreenElement) document.exitFullscreen().catch(() => {}); fit(); }
on('whole', whole); on('back', whole); document.addEventListener('fullscreenchange', () => { if (!document.fullscreenElement && document.body.classList.contains('whole')) { document.body.classList.remove('whole'); } fit(); });
on('copy', () => { const i = $('line'), text = write(st), done = () => { $('copy').textContent = 'Copied'; setTimeout(() => $('copy').textContent = 'Copy', 1400); }, old = () => { i.value = text; i.select(); document.execCommand('copy') && done(); }; navigator.clipboard ? navigator.clipboard.writeText(text).then(done, old) : old(); });
function follow(line, quiet) { if (!scene) return; const s = read(line); if (s) { turn++; choose(s, quiet); return fit(); } const id = named(line); if (id !== scene.id && sceneOf(id) && (/:$/.test(line) || /(wood|glass)\./.test(line))) go(id, line); }
$('line').addEventListener('input', () => follow($('line').value)); $('line').addEventListener('focus', e => e.target.select()); $('line').addEventListener('blur', show);
addEventListener('hashchange', () => follow(location.hash, true));

// ---- the time line
const bar = $('time'); let drag = false; const seekBar = e => { const r = bar.getBoundingClientRect(); jump(Math.max(0, Math.min(.9999, (e.clientX - r.left) / r.width)) * L); };
bar.addEventListener('pointerdown', e => { drag = true; bar.setPointerCapture(e.pointerId); seekBar(e); }); bar.addEventListener('pointermove', e => drag && seekBar(e)); bar.addEventListener('pointerup', () => drag = false);
let th = {}, colours = '';
function paintTime() {
  const d = Math.min(2, devicePixelRatio || 1), w = bar.clientWidth, h = 22; if (!w) return; if (bar.width !== Math.round(w * d)) { bar.width = Math.round(w * d); bar.height = h * d; } const c = bar.getContext('2d'), l = local % L;
  if (colours !== st.theme) { colours = st.theme; th = { brass: PP.colour(st.theme, 'brass'), gold: PP.colour(st.theme, 'gold'), lit: PP.colour(st.theme, 'lit') }; }
  c.setTransform(d, 0, 0, d, 0, 0); c.clearRect(0, 0, w, h); const s = focus ? T.loop.focus[focus] : [[0, L]];
  c.fillStyle = th.brass; c.globalAlpha = .35; c.fillRect(0, 9, w, 4); c.globalAlpha = 1; c.fillStyle = th.gold; for (const [a, b] of s) { c.globalAlpha = .75; c.fillRect(a / L * w, 9, (Math.min(b, L) - a) / L * w, 4); if (b > L) c.fillRect(0, 9, (b - L) / L * w, 4); }
  c.globalAlpha = .8; c.fillStyle = th.brass; for (const [a] of T.loop.parts) c.fillRect(a / L * w, 5, 1, 12); c.globalAlpha = 1; c.fillStyle = th.lit; c.beginPath(); c.arc(l / L * w, 11, 6, 0, 7); c.fill();
}

// ---- frames
const MOST = 3840;
function fit() {
  const r = $('room').getBoundingClientRect(), R = scene && scene.sizes && st.screen === '800' ? 10 / 16 : 9 / 16, w = Math.max(320, Math.floor(Math.min(r.width, r.height / R))), D = devicePixelRatio || 1, W = Math.floor(w * D / 16) * 16, by = Math.ceil(W / MOST);      // the picture has the pixels of the screen, one for one: drawn a little larger or smaller by the browser its thin lines would differ. On a larger screen than MOST one of its pixels is a whole number of the screen's
  const a = Math.floor(W / by / 16) * 16, b = a * R; stage.style.width = a * by / D + 'px'; stage.style.height = b * by / D + 'px'; if (stage.width !== a || stage.height !== b) { stage.width = a; stage.height = b; }
  stage.style.translate = 'none'; const at = stage.getBoundingClientRect(), off = q => (Math.round(q * D) - q * D) / D; if (Math.abs(off(at.left)) + Math.abs(off(at.top)) > 1e-3) stage.style.translate = `${off(at.left)}px ${off(at.top)}px`;
}
new ResizeObserver(fit).observe($('room'));
let frames = [], shown = '', parting = null;      // parting: the last picture of the page that was left; it fades over the next one, which has the hand already
function paint() {
  const use = showKept && kept ? kept : st;
  if (mode === 'hand') free.frame(stage, now, use); else view.example(stage, round * L + local, use);
  if (parting) { const q = (now - parting.at) / (st.motion === 'calm' ? PP.motion.calm : PP.motion.close); if (q >= 1 || st.motion === 'off' || parting.picture.width !== stage.width || parting.picture.height !== stage.height) parting = null; else { const c = stage.getContext('2d'); c.setTransform(1, 0, 0, 1, 0, 0); c.globalAlpha = 1 - q; c.drawImage(parting.picture, 0, 0); c.globalAlpha = 1; } }
}
function tick(at) {
  const ms = Math.min(100, at - last); last = at; now += ms;
  if (mode === 'loop' && playing && !drag) advance(ms * speed);
  pads(); if (mode === 'hand') own = !!free.update(now, sticks, ms); if (mode === 'hand') { steer(); keyRepeat.update(keyDir(), now, stepHand); } else padRepeat.update(null);
  paint(); paintTime();
  const q = mode === 'hand' ? '' : partNow(); if (q !== shown) $('what').textContent = shown = q;
  frames.push(at); while (frames[0] < at - 1000) frames.shift(); if (at - frames[0] > 950 && frames.length % 20 === 0) $('rate').textContent = frames.length + ' frames a second';
  document.body.classList.toggle('idle', performance.now() > idleAt); requestAnimationFrame(tick);
}
const fail = s => { $('bad').hidden = false; $('bad').textContent = s; };
// Opens a scene; until its pictures are there the old one goes on. `line`: a choice to begin with; the theme, the motion and the sizes are kept otherwise.
let turn = 0;
const go = (...a) => { drop(); const at = turn + 1; enter(...a).catch(e => at === turn && fail(e.message)); };      // a scene that was given up meanwhile says nothing
const stood = {};
async function enter(id, line = '', example = true, word) {
  const mine = ++turn, next = sceneOf(id), got = await PP.pictures(next, PLAIN); if (mine !== turn) return;
  if (st && scene.situations) stood[scene.id] = st.situation;      // who comes back from another scene finds the situation as it was left
  const keep = st && { theme: st.theme, motion: st.motion, text: st.text, screen: st.screen }; scene = next; T = scene.numbers; VIEW = scene.view; L = T.loop.length; rows = scene.elements; former = (f => f.length && !Array.isArray(f[0]) ? [f] : f)(scene.former || []); missing = got.missing; kept = null; showKept = false; own = false; $('bad').hidden = true; $('keep').textContent = 'Keep to compare';
  if (mode === 'hand' && !example && stage.width) { const picture = PP.canvas(stage.width, stage.height); picture.getContext('2d').drawImage(stage, 0, 0); parting = { picture, at: now }; } else parting = null;
  styles = Object.fromEntries(rows.map(([l]) => [l, Object.keys(T[l]).filter(k => /^\d+$/.test(k))])); finishes = {}; for (const [l] of rows) for (const n of styles[l]) if (T[l][n].finishes) finishes[l + n] = 'a';
  const old = former.map(f => `(?:\\.\\d+[abc]?){${f.length}}|`).join('');      // the longer line of an earlier time first
  shape = new RegExp(`(wood|glass)\\.(full|calm|off)(?:${old}(?:\\.\\d+[abc]?){${rows.length}})${scene.formerly ? '(?<was>\\.\\d+)?' : ''}${scene.sizes ? '(/125|/150)?(/800)?' : ''}(?![./\\w])`);
  $('note').hidden = !next.note; $('note').textContent = next.note || '';
  $('plain').hidden = !missing; if (missing) $('plain').textContent = 'A simple scene of our own: the pictures of the game are ' + (missing === 'asked for' ? 'left out on purpose.' : 'not here. ./arcanum pad-prototype brings them.');
  st = { theme: 'wood', motion: 'full', ...strip(Object.values(T.sets)[0]), ...(word && word.resume ? Object.fromEntries(rows.map(([l]) => [l, word.resume.choice[l]])) : {}), ...(keep ? { theme: keep.theme, motion: keep.motion } : {}), ...(scene.sizes ? { text: keep && keep.text || 1, screen: keep && keep.screen || '1080' } : {}) }; if (!scene.sizes && keep) { delete st.text; delete st.screen; } if (scene.situations) st.situation = !example && stood[id] || usual();
  view = scene.open(got.art); free = view.free; local = part = 0; round = 1; focus = null; playing = true; shown = ''; if (example) mode = 'loop'; else { mode = 'hand'; free.start(now, st, word); }
  list(); const s = read(line); choose(s || {}, !s && !keep); fit();
  window.proto = { ...view.inside, view, scene, T, styles, missing, choose, read, write, setMode, setFocus, get mode() { return mode; }, get st() { return st; }, get now() { return now; }, still(t) { mode = 'loop'; playing = false; focus = null; part = 0; local = t; round = 1; show(); paint(); }, size(w) { stage.width = w; stage.height = w * (st.screen === '800' ? 10 : 9) / 16; } };
}
// A scene goes to another one: false when there is none of that name yet. From a page the hand keeps the lead.
PP.visit = (id, example = mode === 'loop', word) => { if (!sceneOf(id)) return false; if (scene.id === id) turn++; else go(id, '', example, word); return true; };      // the scene that is open already: one that still loads is given up
async function open() {
  await Promise.all([500, 600, 700, 750, 800].map(w => document.fonts.load(w + ' 18px Book')).concat(document.fonts.load('30px Letters', 'C\u014a'), Object.values(PP.faces).map(f => document.fonts.load(`${f.weight || 400} 30px '${f.font}'`)))).catch(() => {}); PP.fontReady();      // without it the page is set in Georgia
  await enter(sceneOf(named(location.hash)) ? named(location.hash) : FIRST, location.hash); last = performance.now(); requestAnimationFrame(t => { last = t; tick(t); }); window.ready = true;
}
open().catch(e => fail(e.message));
})();
