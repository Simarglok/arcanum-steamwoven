/* The library, part 8: what the pages of words and numbers share (character, rest, fate, logbook, reading): facts in rows, steps that are bought, the panel of what is open, signs and drawings, paper,
   the plates that take a spell or a skill on a button. The signs and drawings of the game are brought by ./arcanum pad-prototype; without them simple ones are drawn here. */
(() => {
'use strict';
const PP = window.PadPrototype, U = PP.Ui.prototype, M = PP.measures, { canvas } = PP;

// ---- pictures
const SIGNS = { travel: '#5d4a86', insight: '#4a4438', air: '#2f7d86', earth: '#6a4526', fire: '#96301f', water: '#24558a', force: '#7a641f', mind: '#1f7a55', counter: '#8a2a62', shape: '#5c5c60', nature: '#3f7a1c', grave: '#8a211c', healing: '#226a72', illusion: '#7d1f80', calling: '#3b2784', time: '#8a6420',
  herbs: '#4b3f9a', chemistry: '#96302a', electricity: '#a07a24', explosives: '#7a2c26', guns: '#5a5654', machines: '#3b4a78', smithing: '#5f6164', cures: '#2f6468' };
PP.shared.signs = { names: Object.keys(SIGNS), plain: () => Object.fromEntries(Object.entries(SIGNS).map(([n, col], i) => { const k = canvas(84, 84), c = k.getContext('2d'); c.translate(42, 42); c.fillStyle = '#8a6a34'; c.beginPath(); c.arc(0, 0, 40, 0, 7); c.fill(); c.fillStyle = col; c.beginPath(); c.arc(0, 0, 32, 0, 7); c.fill();
  c.strokeStyle = 'rgba(0,0,0,.7)'; c.lineWidth = 5; c.beginPath(); for (let q = 0; q <= 3 + i % 5; q++) { const a = q * (2 + i % 3) * Math.PI * 2 / (3 + i % 5); c.lineTo(18 * Math.sin(a), -18 * Math.cos(a)); } c.stroke(); return [n, k]; })) };
// The skills that the game's own pane has a picture for.
PP.shared.skills = { names: ['prowling', 'pick-pocket', 'heal', 'repair', 'pick-locks', 'spot-trap', 'disarm-traps'], plain: () => Object.fromEntries(PP.shared.skills.names.map((n, i) => { const k = canvas(64, 64), c = k.getContext('2d'); c.fillStyle = '#2b2b2b'; c.fillRect(0, 0, 64, 64); c.strokeStyle = '#8a8a8a'; c.lineWidth = 3; c.strokeRect(2, 2, 60, 60); c.fillStyle = '#c8ccd0'; c.beginPath(); for (let q = 0; q < 3 + i; q++) c.lineTo(32 + 20 * Math.sin(q * 2.2), 32 - 20 * Math.cos(q * 2.2)); c.fill(); return [n, k]; })) };
// The eighty spells as the game draws them, a square with the sign of the college and a stroke for each rank; in the order of PP.colleges, five of each.
const SPELLS = 'conveyance|divination|air|earth|fire|water|force|mental|meta|morph|nature|evilnecro|goodnecro|phantasm|summoning|temporal'.split('|').flatMap(n => [1, 2, 3, 4, 5].map(r => `s_${n}${r}`));
PP.shared.spells = { names: SPELLS, plain: () => Object.fromEntries(SPELLS.map((n, i) => { const k = canvas(64, 64), c = k.getContext('2d'); c.fillStyle = `hsl(${Math.floor(i / 5) * 22} 45% 34%)`; c.fillRect(0, 0, 64, 64); c.strokeStyle = '#111'; c.lineWidth = 5; c.beginPath(); c.arc(24, 36, 14, i, i + 4.4); c.stroke(); c.fillStyle = '#fff'; for (let q = 0; q <= i % 5; q++) c.fillRect(46, 8 + 10 * q, 12, 5); return [n, k]; })) };
/* The picture of one spell, n: five for each college in the order of PP.colleges. Everything that shows a single spell asks here, so all follow one choice: PP.options.spell, which the page Character sets by its row "A spell". Square is a spell, round a college.
   PP.spellPicture names the picture for a scene that draws by itself: { name, square, rank }; rank: how many strokes it still has to draw. */
PP.spellPicture = n => PP.options.spell === '10' ? { name: 'signs/' + PP.colleges[Math.floor(n / 5)].id, square: false, rank: n % 5 + 1 } : { name: 'spells/' + SPELLS[n], square: true, rank: 0 };
// The square picture stands without a frame of ours. cut: its own bevelled edge, 7 of 128 pixels at each side.
PP.spellEdge = { frame: false, cut: 7 / 128 };
U.spell = function (n, x, y, d, { off = false, edge = null, lit = false } = {}) {
  const P = PP.spellPicture(n), alpha = off ? .45 : 1; if (P.square) { const E = PP.spellEdge, m = E.frame ? 2 : 0; if (m) this.dress('thing', x, y, d, d); this.edged(P.name, x + m, y + m, d - 2 * m, edge, { alpha, lit, cut: E.cut }); return; } const e = d * .88, a = x + (d - e) / 2, b = y + (d - e) / 2, g = e / 44; this.image(P.name, a, b, e, e, { alpha });
  this.paint(c => { c.globalAlpha *= off ? .5 : 1; for (let i = 0; i < P.rank; i++) { c.fillStyle = this.role('ground'); c.fillRect(a + e - 4 * g, b + e - (7 + i * 8) * g, 12 * g, 6 * g); c.fillStyle = this.role('text'); c.fillRect(a + e - 3 * g, b + e - (6 + i * 8) * g, 10 * g, 3.5 * g); } });
};
// The signs of magick and of technology: the two buttons of the original's sheet.
PP.shared.aptitude = { names: ['magick', 'technology'], plain: () => Object.fromEntries([['magick', '#2c62c8'], ['technology', '#c8641c']].map(([n, col], i) => { const k = canvas(96, 96), c = k.getContext('2d'); c.fillStyle = '#4a4424'; c.beginPath(); c.arc(48, 48, 46, 0, 7); c.fill(); c.fillStyle = col; c.beginPath(); for (let q = 0; q < (i ? 16 : 3); q++) { const r = i && q % 2 ? 22 : 32, a = q * Math.PI * 2 / (i ? 16 : 3); c.lineTo(48 + r * Math.sin(a), 48 - r * Math.cos(a)); } c.fill(); return [n, k]; })) };
// The drawings on the sheets, the game's own by their names there, one for each sheet in the order of the sheets: seven for each craft, then those that were found.
PP.shared.drawings = { names: [
  'heal_lite_scheme|wonder_drug_scheme|s_reanimator|heal_accelerator_scheme|energizer_scheme|s_invigorator|fatigue_limiter_scheme',
  'animal_lure_scheme|animal_scent_scheme|acid_scheme|molitov_schematic|s_knock_out_gas|stun_grenade_scheme|poison_scheme',
  'charges_scheme|electric_light_scheme|s_charged_ring|fire_obstruction_scheme|healing_jacket_scheme|shocking_staff_scheme|telsa_rod_scheme',
  's_dynamite|s_plastique|explosive_grenade_scheme|flash_grenadescheme|s_detonator|s_time_bomb|s_mustard_gas_grenade',
  'fine_pistol_scheme|bullets_scheme|hushed_pistol_scheme|s_long_range_pistol|folding_rifle_scheme|looking_glass_rifle_scheme|elephant_gun_scheme',
  's_blade_launcher|s_bear_trap|s_wheel_clan_spectacles|s_spike_trap|s_auto_skeleton_key|clockwotk_decoy_scheme|automaton_schem',
  'pure_ore_scheme|ultralite_chain_mail_scheme|s_envenomed_axe|dwarven_gauntlet_scheme|eliteplate_schematic|sword_of_balance_scheme|machinedplate_schematic',
  'cure_poison_scheme|s_elixir_of_hypnotic_suggestion|strength_booster_scheme|perception_booster_scheme|s_dex_booster|intelligence_booster_scheme|cure_all_scheme',
  'fuel_scheme|fatigue_restore_scheme|revolver_schem|smoke_grenade_scheme|hallicinite_scheme|ultralite_axe_scheme'
].join('|').split('|'), plain: () => Object.fromEntries(PP.shared.drawings.names.map((n, i) => { const k = canvas(320, 244), c = k.getContext('2d'); c.fillStyle = '#fff'; c.fillRect(0, 0, 320, 244); c.strokeStyle = '#6a4412'; c.lineWidth = 3; c.strokeRect(30, 20, 260, 204);
  c.beginPath(); for (let q = 0; q < 4 + i % 4; q++) { c.moveTo(160, 122); c.lineTo(160 + 125 * Math.cos(q + i), 122 + 98 * Math.sin(q + i)); } c.stroke(); c.beginPath(); c.arc(160, 122, 20 + 1.2 * i, 0, 7); c.stroke(); return [n, k]; })) };
PP.shared.faces = { names: ['face-hero'], plain: () => { const k = canvas(160, 160), c = k.getContext('2d'); c.fillStyle = '#7d8790'; c.fillRect(0, 0, 160, 160); c.fillStyle = '#2a2420'; c.fillRect(20, 122, 120, 38); c.fillStyle = '#c29a78'; c.beginPath(); c.ellipse(80, 78, 36, 48, 0, 0, 7); c.fill(); c.fillStyle = '#4a3420'; c.fillRect(42, 24, 76, 24); return { 'face-hero': k }; } };
/* A picture with a very soft edge, seen only when one looks for it. edge: the name of one in EDGES, or nothing. A round sign has a rim of metal already and gets none. lit: it lies on the focus, where a dark edge is half as strong, so that no box comes of it, and the shade goes on softly into the metal. alpha is the picture's, and the edge goes pale with it.
   The box and its hairline lie on whole pixels of the screen. */
const EDGES = {
  shade: (c, b, o) => { const k = 3.5 * o.a, dark = q => `rgba(0,0,0,${q * (o.lit ? .5 : 1)})`, [x, y, d] = b; if (o.lit) { c.save(); cast(c, b, o.a, .6, 4, .5); c.restore(); } for (const [u, v, w, h, p, q, r, s] of [[x, y, k, d, x, 0, x + k, 0], [x + d - k, y, k, d, x + d, 0, x + d - k, 0], [x, y, d, k, 0, y, 0, y + k], [x, y + d - k, d, k, 0, y + d, 0, y + d - k]]) { const g = c.createLinearGradient(p, q, r, s); g.addColorStop(0, dark(.6)); g.addColorStop(1, dark(0)); c.fillStyle = g; c.fillRect(u, v, w, h); } },
  own: (c, b, o) => { c.globalAlpha *= .35; hairline(c, b, o.a); c.drawImage(ground(o.picture, o.cut), ...b, b[2]); },
  brass: (c, b, o) => { c.globalAlpha *= .25; hairline(c, b, o.a); c.fillStyle = o.line; c.fillRect(...b, b[2]); },
  lifted: (c, b, o) => cast(c, b, o.a, o.lit ? .45 : .9, 6, 1)
};
// A soft shadow around a box, `down` units lower, and nothing within it.
const cast = (c, b, a, force, blur, down) => { const k = 2 * blur * a; c.beginPath(); c.rect(b[0] - k, b[1] - k, b[2] + 2 * k, b[2] + 2 * k); c.rect(...b, b[2]); c.clip('evenodd'); c.shadowColor = `rgba(0,0,0,${force})`; c.shadowBlur = blur * a; c.shadowOffsetY = down * a; c.fillStyle = '#000'; c.fillRect(...b, b[2]); };
const hairline = (c, [x, y, d], a) => { const m = Math.max(1, Math.round(a)); c.beginPath(); c.rect(x, y, d, d); c.rect(x + m, y + m, d - 2 * m, d - 2 * m); c.clip('evenodd'); };
// The picture's own ground, from its lower left corner, and a little lighter; drawn and never read, since a picture from a file may not be read.
const grounds = new WeakMap(), ground = (i, cut) => { let k = grounds.get(i); if (!k) { k = canvas(1, 1); const c = k.getContext('2d'), s = i.width * .2, half = canvas(4, 4), h = half.getContext('2d'); h.drawImage(i, i.width * cut, i.height * (.8 - cut), s, s, 0, 0, 4, 4); c.drawImage(half, 0, 0, 4, 4, 0, 0, 1, 1); c.globalAlpha = .4; c.fillStyle = '#fff'; c.fillRect(0, 0, 1, 1); grounds.set(i, k); } return k; };
U.edged = function (name, x, y, d, edge, { alpha = 1, cut = 0, lit = false } = {}) {
  const f = EDGES[edge]; if (!f || this.dry) return this.image(name, x, y, d, d, { alpha, cut }); const m = this.c.getTransform(), a = m.a, X = Math.round(a * x + m.e), Y = Math.round(m.d * y + m.f), D = Math.round(a * d), o = { a, lit, cut, picture: this.art[name], line: this.role('frame') };
  const rim = () => this.paint(c => { c.setTransform(1, 0, 0, 1, 0, 0); c.globalAlpha *= alpha; f(c, [X, Y, D], o); }); if (edge === 'lifted') rim(); this.image(name, (X - m.e) / a, (Y - m.f) / m.d, D / a, D / a, { alpha, cut }); if (edge !== 'lifted') rim();
};
// A picture in a box, whole and in its middle. mix: how it lies on what is under it; own: never larger than it is, so that it stays sharp; cut: the part of its width that is left out at each side.
U.image = function (name, x, y, w, h, { alpha = 1, mix = null, own = false, off = false, cut = 0 } = {}) { let i = this.art[name]; if (!i) { if (this.dry) return; throw new Error('No picture ' + name); } if (off && !this.dry) { i = PP.pale(i); alpha *= .5; } this.paint(c => { const k = Math.min(w / i.width, h / i.height, own ? 1 / c.getTransform().a : Infinity); c.globalAlpha *= alpha; c.imageSmoothingQuality = 'high'; if (mix) c.globalCompositeOperation = mix; const m = cut * i.width, n = cut * i.height; c.drawImage(i, m, n, i.width - 2 * m, i.height - 2 * n, x + (w - i.width * k) / 2, y + (h - i.height * k) / 2, i.width * k, i.height * k); }); };

// Rough paper of our own, drawn once: fibres and a darker edge. It stands for the sheets of the game.
let paper = null;
const sheet = () => { if (paper) return paper; paper = canvas(900, 700); const c = paper.getContext('2d'); let seed = 19; const r = () => (seed = seed * 48271 % 2147483647) / 2147483647; c.fillStyle = '#cdbb95'; c.fillRect(0, 0, 900, 700);
  for (let i = 0; i < 5200; i++) { const x = r() * 900, y = r() * 700, a = r() * 7, l = 3 + r() * 13; c.strokeStyle = r() < .5 ? 'rgba(84,58,26,.075)' : 'rgba(255,246,220,.1)'; c.lineWidth = .6 + r(); c.beginPath(); c.moveTo(x, y); c.lineTo(x + l * Math.cos(a), y + l * Math.sin(a) * .5); c.stroke(); }
  for (let i = 0; i < 26; i++) { const k = 26 - i; c.strokeStyle = `rgba(70,42,14,${.0045 * k})`; c.lineWidth = 2 * i + 2; c.strokeRect(0, 0, 900, 700); } return paper; };
U.paper = function (x, y, w, h) { this.paint(c => { c.shadowColor = 'rgba(0,0,0,.7)'; c.shadowBlur = 14; c.shadowOffsetY = 4; c.drawImage(sheet(), x, y, w, h); }); };

/* The ruling of a schematic, a layer of its own between the paper and the drawing. Measured in the original's bare sheet: a line of one pixel each 32, its ink leaves .93, .70 and .05 of the paper's red, green and blue,
   and is nearly gone at some places and full at others. pitch: in units; the squares begin so that what is left over is the same on both sides. Lines lie on whole pixels; their strength is a fixed pattern. */
const RULING = { ink: 'rgb(237,178,13)', wave: 44, least: .1, most: .8 }, rulings = new Map();
const ruling = (w, h, step, line) => {
  const id = [w, h, step, line].join(), had = rulings.get(id); if (had) return had; const k = canvas(w, h), c = k.getContext('2d'); let seed = 7; const r = () => (seed = seed * 48271 % 2147483647) / 2147483647; c.fillStyle = RULING.ink;
  for (const [long, wide, put] of [[h, w, (a, t, n) => c.fillRect(a, t, line, n)], [w, h, (a, t, n) => c.fillRect(t, a, n, line)]]) {
    let n = Math.floor(wide / step); if (wide - n * step < 12) n--; const from = Math.floor((wide - n * step) / 2), slow = RULING.wave * line; for (let i = 0; i <= n; i++) { let a = r(), b = r(); for (let t = 0, q = 0; t < long; t += 2, q += 2) { if (q >= slow) { q = 0; a = b; b = r(); } const v = (a + (b - a) * q / slow) * .7 + r() * .3; c.globalAlpha = RULING.least + (RULING.most - RULING.least) * v; put(from + i * step, t, 2); } }
  }
  if (rulings.size > 40) rulings.clear(); rulings.set(id, k); return k;
};
U.ruling = function (x, y, w, h, pitch) { this.paint(c => { const m = c.getTransform(), X = Math.round(x * m.a + m.e), Y = Math.round(y * m.d + m.f), W = Math.round((x + w) * m.a + m.e) - X, H = Math.round((y + h) * m.d + m.f) - Y, step = Math.round(pitch * m.a); if (W < 8 || H < 8 || step < 4) return; const k = ruling(W, H, step, Math.max(1, Math.round(1.1 * m.a))); c.setTransform(1, 0, 0, 1, 0, 0); c.globalCompositeOperation = 'multiply'; c.drawImage(k, X, Y); }); };

// ---- the sixteen colleges of five spells, how many of each the hero knows, and the eight crafts by their signs. All names are made up
PP.colleges = [['travel', 'Travel', 1, 'Leap|Long Door|Open Way|Far Step|Gate', 'Ways through space: doors, distances and things that should be somewhere else.'], ['insight', 'Insight', 0, 'Sense Magick|Read the Past|Clear Eye|True Sight|Foretell', 'Seeing what is hidden, and what was.'], ['air', 'Air', 0, 'Gust|Choking Fog|Lift|Whirl|Storm Form', 'Wind, breath and height.'], ['earth', 'Earth', 2, 'Mudhold|Stone Skin|Wall of Sand|Quake|Rock Form', 'Stone and soil, slow and hard to move.'],
  ['fire', 'Fire', 3, 'Light Touch|Burn|Wall of Fire|Ring of Fire|Ember Form', 'Light and heat. It asks for a strong will and leaves a mark on the ground.'], ['water', 'Water', 0, 'Cleanse|Rust|Hold of Ice|Drown|Tide Form', 'What flows, and what it takes along.'], ['force', 'Force', 3, 'Spark Lash|Ward|Shield Wall|Fan of Bolts|Unmake', 'Raw power, without a shape of its own.'], ['mind', 'Mind', 0, 'Calm|Daze|Command|Terror|Puppet', 'The thoughts of others, and how they bend.'],
  ['counter', 'Counter', 0, 'Dampen|Unweave|Mirror|Seal|Null Field', 'Magick against magick.'], ['shape', 'Shape', 1, 'Swell|Dwindle|Change|Stiffen|Remake', 'Things and bodies that become other ones.'], ['nature', 'Nature', 0, 'Soothe the Beast|Tangle|Rain|Call of the Wild|Oak Form', 'Beasts, roots and weather.'], ['grave', 'Grave', 0, 'Wither|Sap|Speak with the Dead|Raise|Harvest', 'What is left when life goes.'],
  ['healing', 'Healing', 2, 'Mend Flesh|Cure|Restore|Great Mending|Return', 'Flesh, blood and breath, put right again.'], ['illusion', 'Illusion', 0, 'Glimmer|Haze|Hide|Phantom|Vanish', 'What is not there, and looks as if it were.'], ['calling', 'Calling', 1, 'Call a Rat|Call a Hound|Call a Bear|Call an Ogre|Call a Fiend', 'Helpers from elsewhere, for as long as you hold them.'], ['time', 'Time', 0, 'Slow|Haste|Hold|Rewind|Stop', 'The pace of things, and of people.']]
  .map(([id, name, known, spells, text]) => ({ id, name, known, spells: spells.split('|'), text }));
PP.crafts = ['herbs', 'chemistry', 'electricity', 'explosives', 'guns', 'machines', 'smithing', 'cures'];

// ---- words and numbers
/* Rows of a name and its value with a thin line under each: [[name, value, role]]. What is too long for one line takes two. Gives back where the next thing can stand. */
U.facts = function (x, y, w, rows, { size = M.row.text, rule = true } = {}) {
  for (const [name, value, role = 'text'] of rows) { const p = this.line(size) + 2; if (this.wide(name, size) + this.wide(value, size, true) + 24 <= w) { this.text(name, x, y + p / 2, { size, role: 'quiet' }); this.text(value, x + w, y + p / 2, { size, role, heavy: true, align: 'right' }); y += p; }
    else { y = this.lines(name, x, y, w, { size, role: 'quiet' }); for (const l of this.wrap(value, w, size, true)) { this.text(l, x + w, y + p / 2, { size, role, heavy: true, align: 'right' }); y += p; } } if (rule) this.rule(x, y, w); y += 3; }
  return y;
};
// What changes: name, now, an arrow, then. The new value is the strong one.
U.becomes = function (x, y, w, rows) { for (const [name, now, then] of rows) { const p = this.line() + 2, a = this.wide(then, M.row.text, true), two = this.wide(name) + this.wide(now) + a + 74 > w, m = () => y + p / 2; if (two) y = this.lines(name, x, y, w, { role: 'quiet' }); else this.text(name, x, m(), { role: 'quiet' });
  this.text(now, x + w - a - 46, m(), { align: 'right', role: 'quiet' }); this.paint(c => { const q = x + w - a - 23, k = m(); c.fillStyle = this.role('quiet'); c.beginPath(); c.moveTo(q - 6, k - 7); c.lineTo(q + 7, k); c.lineTo(q - 6, k + 7); c.fill(); }); this.text(then, x + w, m(), { heavy: true, align: 'right' }); y += p; this.rule(x, y, w); y += 3; } return y; };
/* Steps of a skill, a craft or a college in the width w: had, bought now and not kept yet (the colour of what will be taken, and higher), not there. next: the one that would come shows as an outline; bed: a dark ground under them, for the row in focus. */
U.steps = function (x, middle, w, n, had, now = 0, { next = false, fresh = 1, bed = false } = {}) { const gap = 5, one = (w - gap * (n - 1)) / n; if (bed) this.paint(c => { c.globalAlpha *= .82; c.fillStyle = this.role('ground'); c.fillRect(x - 9, middle - 15, w + 18, 30); }); for (let i = 0; i < n; i++) { const a = x + i * (one + gap), plan = i >= had && i < had + now, h = plan ? 16 : 10, last = plan && i === had + now - 1; this.bar(a, middle - h / 2, one, i < had ? 1 : plan ? (last ? fresh : 1) : 0, plan ? 'taken' : 'text', h); if (next && i === had + now) this.paint(c => { c.strokeStyle = this.role('taken'); c.lineWidth = 2; c.strokeRect(a + 1, middle - 7, one - 2, 14); }); } };
/* The instruments of the character's sheet, from library/proposed. own: a part of the theme as a picture in a box. */
U.own = function (name, x, y, w, h = w, alpha = 1) { this.image(this.theme + '.' + name, x, y, w, h, { alpha }); };
// A glass tube of n steps: red so far as it is had, orange where a step is bought and not kept. fresh: how far the last one has filled.
U.tube = function (x, middle, w, n, had, now = 0, { h = 18, fresh = 1 } = {}) { const i = k => this.art[this.theme + '.' + k], y = middle - h / 2, edge = 7, one = (w - 2 * edge) / n, lay = (name, a, b) => { if (b > a) this.paint(c => { c.beginPath(); c.rect(x + a, y, b - a, h); c.clip(); const P = i(name); PP.lay(c, P, [0, 16, P.width - 16, P.width], [0, P.height], [x, x + 8, x + w - 8, x + w], [y, y + h]); }); };
  lay('glass', 0, w); const to = edge + one * had; if (had) lay('glass.red', edge - 1, to); if (now) lay('glass.plan', had ? to : edge - 1, to + one * (now - 1 + fresh)); this.paint(c => { c.fillStyle = this.role('ground'); c.globalAlpha *= .75; for (let k = 1; k < n; k++) c.fillRect(x + edge + one * k - 1, y + 3, 2, h - 6); }); };
/* Where the pieces of the two instruments stand, in pixels of their pictures: a new drawing changes these numbers and nothing else (#7116).
   dial: its side, the point the needle turns round, how far it leans at 100, the middle of the window. needle: its size and the point in it that lies on that place.
   scale: its size, the places of -100 and 100, the size of the pointer and the height of its tip over the upper edge; ends: the side of the signs in units, and what is free beside them. */
// How large they stand in the hero's panel, in units: the width of the dial, and of the scale with its two signs.
PP.instruments = { dial: 190, scale: 352 };
const DIAL = { side: 300, at: [150, 170], lean: 65, window: 225, number: 40, needle: { w: 40, h: 200, at: [20, 100] } }, SCALE = { w: 480, h: 56, from: 24, to: 456, pointer: { w: 36, h: 44, over: 15 }, ends: 48, free: 4 };
// The alignment, -100 to 100: a round dial of the width d with its needle, and the number in its window.
U.dial = function (x, y, d, value, say) { this.own('dial', x, y, d); const D = DIAL, k = d / D.side, N = this.art[this.theme + '.dial.needle'], n = D.needle; this.paint(c => { c.translate(x + D.at[0] * k, y + D.at[1] * k); c.rotate(value / 100 * D.lean * Math.PI / 180); c.drawImage(N, -n.at[0] * k, -n.at[1] * k, n.w * k, n.h * k); }); const z = this.size; this.size = Math.min(z, 1); this.text(say, x + d / 2, y + D.window * k, { size: Math.max(18, D.number * k), heavy: true, align: 'center' }); this.size = z; };
// The aptitude, -100 (technology) to 100 (magick): a lying scale with its pointer.
U.scale = function (x, y, w, value) { const S = SCALE, side = S.ends, long = w - 2 * side - 2 * S.free, k = long / S.w, h = S.h * k, a = x + side + S.free, t = y + (side - h) / 2, p = S.pointer, q = Math.max(.6, k); this.image('aptitude/technology', x, y, side, side); this.image('aptitude/magick', x + w - side, y, side, side); this.own('scale', a, t, long, h); this.own('scale.pointer', a + (S.from + (S.to - S.from) * (value + 100) / 200) * k - p.w * q / 2, t - p.over * q, p.w * q, p.h * q); return side; };
/* The panel of what is open. draw(x, y, w) says where it ends; the words get smaller before they run out of the panel. foot(x, y, w): what stands at the lower edge, gives back where it ends. */
U.story = function (box, draw, { foot = null, side = 30, top = 24, least = 1, bare = false } = {}) {
  if (!bare) this.panel(box.x, box.y, box.w, box.h); const x = box.x + side, w = box.w - 2 * side, high = box.h - top - 22;
  this.fitted(high, () => { let low = 0; if (foot) { const log = PP.log, dry = this.dry, places = this.places; PP.log = null; this.dry = true; this.places = []; low = foot(x, 0, w); PP.log = log; this.dry = dry; this.places = places; } const end = draw(x, box.y + top, w, box.y + top + high - low - (foot ? 14 : 0)); if (foot) foot(x, box.y + top + high - low, w); return end - box.y - top + low + (foot ? 14 : 0); }, least);
};
// Title and the quiet line under it, as every panel begins; sign: a picture before them.
// The two letters of the attribute i round the middle (x, y), in the face that stands for the original's. They hardly grow with the text: the name beside them does.
U.letters = function (i, x, y, size, role = 'silver') { const s = window.HeroSheet.letters[i], z = size * Math.min(this.size, 1.08); if (PP.log) PP.log.push({ s, x: x - z * .9, y, w: z * 1.8, size: z / this.size, role, layer: this.level && this.level.name }); if (this.dry) return; this.paint(c => { c.font = `${z.toFixed(2)}px Letters, Book, serif`; c.textAlign = 'center'; c.textBaseline = 'alphabetic'; c.fillStyle = this.role(role); c.fillText(s, x, y + z * .36); }); };
U.heading = function (title, under, x, y, w, { sign = null, role = 'title' } = {}) { const d = sign ? 76 : 0; if (sign) y += 6;      // as far from the upper edge of the panel as from its left one
  if (typeof sign === 'function') sign(x, y); else if (sign) this.image(sign, x, y, 62, 62); const end = this.lines(title, x + d, y, w - d, { size: M.title, heavy: true, role, most: 2 }); return Math.max(under ? this.lines(under, x + d, end, w - d, { role: 'quiet' }) : end, sign ? y + 66 : 0) + 10; };

// Another part of a page: each keeps its own focus (PadParts of the game). first: where the focus goes in a part that was not open yet; without it, to the nearest place.
PP.part = (run, s, to, by, first = null) => { s.foci = s.foci || {}; s.foci[s.part] = run.focused; s.part = to; s.by = by; run.changed('part'); const id = s.foci[to] || first; if (id) run.focus(id, true); };

// ---- a spell or a skill on one of the ten buttons: the plates the page Inventory has for things. what: { key, name, note, sign }; key tells a learned spell from the same one of a thing
const BUTTONS = ['X', 'Y', 'RB', 'RT', 'X', 'Y', 'RB', 'RT', 'A', 'B'], SPOTS = [[0, 1], [1, 0], [0, 0], [2, 0], [0, 1], [1, 0], [0, 0], [2, 0], [1, 1], [2, 1]], nameOf = i => (i < 4 ? '' : 'LT and ') + BUTTONS[i];
/* What lies on a button shows its sign. PP.buttonOf gives the signs of a button by its place among the ten: LT before the six more. */
PP.buttonOf = i => i < 0 ? [] : i < 4 ? [BUTTONS[i]] : ['LT', BUTTONS[i]];
U.keysWide = function (i, k = 1) { return PP.buttonOf(i).reduce((w, b) => w + (this.signWidth(b) + 4) * k, 0); };
U.keys = function (i, x, middle, k = 1) { for (const b of PP.buttonOf(i)) { const w = this.signWidth(b) * k; this.paint(c => { c.translate(x, middle); c.scale(k, k); this.sign(b, 0, 0); }); x += w + 4 * k; } };
/* One button that puts on a button when it is pressed and frees that button when it is held for a second. place: where it lies now, or -1; then it acts at the press. The scene asks PP.held and PP.left in its hold and release, and PP.grips in long. */
PP.grip = (run, s, b, place, put, free) => { s.grip = null; if (place < 0) put(); else s.grip = { b, put, free }; };
PP.grips = (b, s) => s.grip && s.grip.b === b ? PP.motion.long : 0;
PP.held = (b, s) => { const g = s.grip; if (!g || g.b !== b) return false; s.grip = null; g.free(); return true; };
PP.left = (b, s, here) => { const g = s.grip; if (!g || g.b !== b) return false; s.grip = null; if (here) g.put(); return true; };      // here: the layer in which it was pressed is still the uppermost
PP.buttonName = i => nameOf(i);
const lies = s => s.slots.findIndex(b => b && b.key === s.put.what.key);
PP.put = (run, s, what, opener) => { s.slots = s.slots || PP.slots(); s.put = { what, far: false, down: false, opener, at: run.now }; const at = lies(s), free = s.slots.findIndex(b => !b); run.open('put', 'slot ' + (at >= 0 ? at : free >= 0 ? free : 0)); };
U.putBox = function (s) {
  this.layer('put', () => {
    const P = s.put, X = 64, W = 1792, h = this.slotHeight(), top = 250 - 40 * (this.size - 1), high = 232 + 2 * h + 14 + 28, at = lies(s), far = X + W - 24 - 840; this.panel(X, top, W, high); this.whole('Put on a button: ' + P.what.name, 960, top + 48, W - 60, { size: M.title, heavy: true, align: 'center', role: 'title' });
    this.whole(at >= 0 ? `It lies on ${nameOf(at)} now and changes places with what lies on the button you choose.` : 'What lay on the button before gives way.', 960, top + 102, W - 60, { align: 'center', role: 'quiet' });
    this.text('Straight on the button', X + 24, top + 164, { size: 26, heavy: !P.far, role: P.far ? 'quiet' : 'text' }); this.place('six', far, top + 138, 480, 52, { aside: true, button: 'LT' }); const g = this.sign('LT', far, top + 164); this.text(P.far ? P.down ? 'held: one of these' : 'one of these now' : 'and one of these', far + g + 12, top + 164, { size: 26, heavy: P.far, role: P.far ? 'text' : 'quiet' });
    s.slots.forEach((b, i) => { const [a, r] = SPOTS[i], x = (i < 4 ? X + 24 : far) + a * 282, y = top + 214 + r * (h + 20) + (a === 1 ? 14 : 0), side = Math.min(h, 100); this.slot('slot ' + i, x, y, BUTTONS[i], b, { h, marked: i === at }); });
    const i = +this.level.focus.split(' ')[1]; this.prompts(P.far ? [['LT', 'Back to the four']] : [['A', i === at ? 'Leave it here' : 'Put it here'], ['B', 'Back'], ['LT', 'Six more'], ['RS', 'Empty it', { off: !s.slots[i] }]]);
  });
};
// Asked first in the press of a scene, as PP.boxes: true when the plates took the button.
PP.putting = (run, b, s) => {
  if (!run.is('put')) return false; const P = s.put; if (b === P.opener && run.now - P.at < 250) { P.at = run.now; return true; }      // the button that opened it, pressed again at once, does nothing (PadStack.QuietAfterA)
  const here = +run.focused.split(' ')[1], place = BUTTONS.findIndex((x, i) => x === b && i >= 4 === P.far), lay = i => { const was = lies(s), now = { ...P.what, count: 0 }; if (was >= 0) s.slots[was] = s.slots[i]; s.slots[i] = now; run.close(); run.tell(`${now.name} is on ${nameOf(i)}.`); };
  if (b === 'LT') P.far = P.down = !P.far; else if (P.far ? place >= 0 : place >= 0 && b !== 'A' && b !== 'B') lay(place); else if (b === 'A') lay(here); else if (b === 'RS') { if (!P.far && s.slots[here]) { run.tell(`${s.slots[here].name} is off ${nameOf(here)}.`); s.slots[here] = null; } } else return false; return true;
};
// LT let go: after a tap the six stay for one press, after holding the four are back, and A and B are what they were.
PP.putLeft = (run, b, s, { held }) => { const P = s.put; if (b === 'LT' && P && P.down) { P.down = false; if (held >= 300) P.far = false; } };
})();
