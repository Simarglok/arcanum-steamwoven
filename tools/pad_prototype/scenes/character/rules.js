/* The character, part 1: the hero with his points, and what can be bought for one. Words, needs and limits are the game's (CharacterPointRules, CharacterStatRules, AutoLevelRules); the hero, his numbers and all names are made up. */
(() => {
'use strict';
const PP = window.PadPrototype, H = window.HeroSheet = {};
const STATS = H.stats = [['Strength', 'Damage of blows, what you can carry, and health.'], ['Constitution', 'Fatigue, healing and how fast poison leaves you.'], ['Dexterity', 'Speed in a fight, bows and blades, and nimble fingers.'], ['Beauty', 'The first impression you make.'], ['Intelligence', 'How many spells you keep up, and how far you get in the crafts.'], ['Willpower', 'The harder spells, some health and fatigue, and resistance to the spells of others.'], ['Perception', 'Firearms, and seeing traps.'], ['Charisma', 'How many follow you, and how well you persuade.']];
H.letters = ['ST', 'C\u014a', 'DX', 'BE', 'I\u014a', 'WP', 'PE', 'CH'];      // as the original has them; its N with the long leg is another letter in our font
H.groups = ['Fighting', 'Thieving', 'Social', 'Technical'];
// name, the attribute it asks for, what it does, what stands for it on a button (a thing), its picture among those of the game
const SKILLS = H.skills = [['Bow', 2, 'Hitting with bow and arrow.'], ['Dodge', 2, 'Stepping out of the way of a blow.'], ['Melee', 2, 'Hitting with blades, axes and clubs.'], ['Throwing', 2, 'Hitting with knives, flasks and stones.'], ['Backstab', 2, 'A blow from behind does more.'], ['Pick pocket', 2, 'Taking from people unseen, and planting on them.', 1, 'pick-pocket'], ['Prowling', 6, 'Walking unseen and unheard.', 1, 'prowling'], ['Spot traps', 6, 'Seeing a trap before it sees you.', 0, 'spot-trap'],
  ['Gambling', 4, 'Staking coins for the goods of a merchant.'], ['Haggling', 5, 'Better prices, and merchants buy more kinds of goods.'], ['Healing', 4, 'More health from bandages.', 1, 'heal'], ['Persuasion', 7, 'Opens more answers in talks and lets more companions follow you.'], ['Repair', 4, 'Mending things; less of them is lost each time.', 1, 'repair'], ['Firearms', 6, 'Hitting with rifles and pistols.'], ['Pick locks', 2, 'Opening what is locked, without the key.', 1, 'pick-locks'], ['Disarm traps', 6, 'Making a trap harmless.', 1, 'disarm-traps']];
// The eight crafts: what a craft is, and what each of its seven degrees teaches to build
const CRAFTS = H.crafts = [['Herbs', 'Salves and tonics from what grows at the roadside.', 'Soothing Paste|Bandage Balm|Night Drops|Sleeping Draught|Strong Tonic|Clear Head|The Long Breath'], ['Chemistry', 'Oils, acids and smoke.', 'Spirit of Salt|Bitter Vial|Acid|Fire Water|Gas|Stun Flask|Quiet Death'], ['Electricity', 'Cells, lamps and blows that crackle.', 'Charged Cell|Carbon Lamp|Ring of Sparks|Coil|Healing Coat|Staff of Shocks|Great Coil'], ['Explosives', 'Things that are thrown once.', 'Cracker|Fire Flask|Grenade|Flash|Charge|Great Charge|Mine'],
  ['Guns', 'Pistols and rifles better than those one can buy.', 'Travel Pistol|Bullets|Hushed Pistol|Long Pistol|Folding Rifle|Looking-glass Rifle|The Elephant Gun'], ['Machines', 'Springs, gears and things that walk.', 'Spring Knife|Trap|Eye Glass|Spider|Lock Opener|Clock Man|Iron Friend'], ['Smithing', 'Blades and plates of good steel.', 'Steel|Light Mail|Broad Axe|Gauntlets|Fine Plate|Balanced Sword|The Great Plate'], ['Cures', 'Against poison, weakness and worse.', 'Clean Cloth|Antidote|Strong Arm|Sharp Eye|Quick Hand|Bright Mind|Everything at Once']].map(([name, text, list]) => [name, text, list.split('|')]);
const COLLEGES = PP.colleges;
const BEAUTY = [-65, -52, -42, -33, -25, -18, -12, -7, -3, 0, 3, 7, 12, 18, 25, 33, 42, 52, 65], signed = n => (n > 0 ? '+' : n < 0 ? '\u2212' : '') + Math.abs(n), blow = x => { const b = x < 10 ? Math.trunc((x - 10) / 2) : x - 10; return x >= 20 ? 2 * b : b; };
// What follows from the attributes, as the original reckons it (CharacterStatRules.DerivedBase): name, the attribute, the value of it, what it says
const DERIVED = H.derived = [['Carry weight', 0, x => `${500 * x}`, 'What you can carry before it slows you down.'], ['Damage bonus', 0, x => signed(blow(x)), 'Added to the damage of your blows.'], ['Armour bonus', 2, x => signed(x - 10), 'What your dexterity adds to your armour.'], ['Speed', 2, x => `${x >= 20 ? x + 5 : x}`, 'The points you have in a turn.'], ['Healing', 1, x => `${Math.floor((x + 1) / 3)}`, 'How many wounds close in an hour of rest.'], ['Against poison', 1, x => `${x}`, 'How fast poison leaves you.'], ['Reaction', 3, x => signed(x >= 20 ? 10 * x - 100 : BEAUTY[x - 1]), 'What strangers think of you before you speak.'], ['Companions', 7, x => `${Math.floor(x / 4)}`, 'How many can follow you.']];
H.hero = { name: 'Silas Marrow', race: 'Human, man', age: '31 years', alignment: 14, aptitude: 12 };      // alignment: -100 evil to 100 good; aptitude: -100 technology to 100 magick
H.resist = [['Damage', 12, 12, 0], ['Magick', 0, 0, 0], ['Fire', 5, 5, 0], ['Poison', 25, 0, 25], ['Electricity', 0, 0, 0]];      // now, by what he wears, by spells and potions
 H.about = [['Experience', '8 420/10 000', 'What you have learned on the way. Each new level brings a point.'], ['To the next level', '1 580', '', .84], ['Alignment', signed(H.hero.alignment), 'What your deeds say about you.'], ['Aptitude', H.hero.aptitude + ' magick', 'To which side you lean. Magick and machines do not like each other.']];
H.schemes = ['None, I choose myself', 'Fighter', 'Gunsmith', 'Healer', 'Thief', 'Mage of fire'];
const NEED = H.need = { skill: [0, 6, 9, 12, 15, 18], craft: [0, 5, 8, 11, 13, 15, 17, 19], will: [0, 6, 9, 12, 15, 18], level: [0, 1, 1, 5, 10, 15] }, LEVEL = H.level = 6, MOD = H.mod = { 0: 2, 3: -1 };      // what the original asks for a step; MOD: what things and blessings do to an attribute
const MOST = H.most = { stat: 20, pool: 99, skill: 5, craft: 7, college: 5 };
const now = H.now = (s, i, v = s.v) => v.stat[i] + (MOD[i] || 0), copy = H.copy = v => JSON.parse(JSON.stringify(v)); H.spent = s => s.kept.points - s.v.points;
// What the game may bring: how many points wait to be spent. The original has no end to them.
H.situations = { few: ['A few points', 3], none: ['No point', 0], one: ['One point', 1], hero: ['A new hero', 5], full: ['A full row', 10], many: ['Forty points', 40] };
H.begin = (situation = 'few') => ({ points: H.situations[situation][1], pool: [3, 6], stat: [9, 9, 12, 8, 12, 12, 9, 10], skill: [0, 2, 3, 1, 0, 1, 2, 0, 0, 1, 1, 2, 1, 2, 2, 1], craft: [1, 0, 2, 0, 3, 1, 0, 0], college: COLLEGES.map(c => c.known) });

// Why a value cannot stand as it is: null when it can.
function wrong(s, v, kind, i) {
  const n = v[kind][i]; if (kind === 'skill') return now(s, SKILLS[i][1], v) < NEED.skill[n] ? `needs ${STATS[SKILLS[i][1]][0]} ${NEED.skill[n]}` : null; if (kind === 'craft') return now(s, 4, v) < NEED.craft[n] ? `needs Intelligence ${NEED.craft[n]}` : null;
  if (kind === 'college') return LEVEL < NEED.level[n] ? `needs level ${NEED.level[n]}` : now(s, 5, v) < NEED.will[n] ? `needs Willpower ${NEED.will[n]}` : null; return null;
}
const points = H.points = kind => kind in MOST;
// What keeps the next step away, in few words for a row; null when a point buys it.
const lacks = H.lacks = (s, kind, i) => { if (s.v[kind][i] >= MOST[kind]) return 'all learned'; const v = copy(s.v); v[kind][i]++; return wrong(s, v, kind, i) || (s.v.points < 1 ? 'no points left' : null); };
H.why = (s, kind, i) => { if (!points(kind)) return 'It follows from the others'; const w = lacks(s, kind, i); return !w ? null : w === 'all learned' ? 'This is the most there is' : w === 'no points left' ? 'You have no points left' : 'The next step ' + w; };
// What holds a step that was bought now: something that was bought on top of it. Null: it can be taken back.
H.holds = (s, kind, i) => { if (!points(kind) || s.v[kind][i] <= s.kept[kind][i]) return ''; const v = copy(s.v); v[kind][i]--; if (kind === 'stat') for (const [k, names] of [['skill', SKILLS], ['craft', CRAFTS], ['college', COLLEGES]]) for (let q = 0; q < names.length; q++) if (wrong(s, v, k, q)) return `${names[q][0] || names[q].name} ${wrong(s, v, k, q)}`; return null; };
H.change = (run, s, kind, i, by) => { s.v[kind][i] += by; s.v.points -= by; s.last = kind + ' ' + i; run.changed('step'); };
// A and X on something that costs a point, on every tab. True when the point went over.
H.learn = (run, s, kind, i) => { const w = H.why(s, kind, i); if (w) { run.tell(w); return false; } H.change(run, s, kind, i, 1); return true; };
H.takeBack = (run, s, kind, i) => { const h = H.holds(s, kind, i); if (h === null) { H.change(run, s, kind, i, -1); return true; } run.tell(h ? `It cannot be taken back now: ${h}` : 'Nothing here was bought just now'); return false; };
H.word = n => `${n} point${n === 1 ? '' : 's'}`;

// Leaving with points that are not kept yet asks once about all of them; what uses a point that is not kept asks to keep it first.
H.keep = (run, s, go) => { if (H.spent(s) < 1) { go(); return; } s.go = go; run.open('keep', 'keep'); };
H.first = (run, s, what, act) => PP.ask(run, s, { title: H.spent(s) === 1 ? 'Keep the point you spent?' : `Keep the ${H.spent(s)} points you spent?`, text: `${what} is learned with a point that is not kept yet. Once it is kept it cannot be taken back.`, yes: 'Keep', no: 'Back', act: () => { s.kept = copy(s.v); run.changed('step'); act(); } });

// Health and fatigue as the original reckons them (LifeRules.MaxHitPoints, MaxFatigue): four for a point spent here, two for one of Strength or Constitution, one for one of Willpower. What he has lost stays lost when the most grows.
const LOST = ['health', 'fatigue'].map(k => PP.hero[k].most - PP.hero[k].now); H.pools = ['Health', 'Fatigue']; H.feeds = [[0, 5], [1, 5]];
const pool = H.pool = (s, i, v = s.v) => { const most = 4 * v.pool[i] + 2 * (now(s, H.feeds[i][0], v) + LEVEL) + now(s, 5, v) + 4; return { now: most - LOST[i], most, words: `${most - LOST[i]}/${most}` }; };
// What one step more would change, in rows of now and then. Of an attribute that is told beside it.
H.after = (s, kind, i) => { const n = s.v[kind][i]; if (kind === 'pool') { const m = pool(s, i).most; return [[H.pools[i], `${m}`, `${m + 4}`]]; } return kind === 'skill' ? [['Level', `${4 * n}`, `${4 * n + 4}`]] : [[kind === 'craft' ? 'Degree' : 'Spells', `${n}`, `${n + 1}`]]; };
H.room = x => Math.min(5, Math.floor(x / 4));      // places for active spells (MaintainBarRules)

// ---- what Spells and Schematics have alike: the column at the left chooses, the list beside it shows, the panel tells
const M = PP.measures; H.place = { left: { x: 96, w: 384 }, head: 88, x: 504, w: 704, panel: { x: 1248, y: M.top, w: 576, h: 738 } };
/* The points to spend, on all tabs in the same place: as many lamps as the field is wide, never more; the words tell how many there are. What is free is green from the left, what is spent and not kept orange from the right,
   and one lamp stays green while a point is free. More free points than green lamps: the last of them goes out and comes back slowly; where nothing may move it has a plus. */
const LAMP = { d: 26, pitch: 34, side: 20, slow: 2000 };
H.seats = (free, bought, w) => { const all = Math.floor((w - 2 * LAMP.side + LAMP.pitch - LAMP.d) / LAMP.pitch), plan = Math.min(bought, all - (free ? 1 : 0)), left = Math.min(free, all - plan); return { all, left, plan, more: free > left }; };
H.head = (ui, s) => { const { x, w } = H.place.left, y = M.top, n = H.spent(s), L = H.seats(s.v.points, n, w), r = n ? `${n} not kept` : ''; ui.panel(x, y, w, H.place.head); const a = r ? ui.wide(r) : 0; ui.whole(s.v.points ? H.word(s.v.points) + ' to spend' : 'No points to spend', x + 20, y + 28, w - 52 - Math.min(a, 130), { size: 26, heavy: true }); if (r) ui.whole(r, x + w - 20, y + 28, 130, { align: 'right', role: 'taken', heavy: true });
  for (let k = 0; k < L.left + L.plan; k++) { const q = x + LAMP.side + k * LAMP.pitch, t = y + 52, last = L.more && k === L.left - 1; if (!last) { ui.bead(q, t, k < L.left ? 'left' : 'plan', LAMP.d); continue; }
    if (ui.choice.motion === 'full') { ui.bead(q, t, 'off', LAMP.d); ui.paint(c => { c.globalAlpha *= .5 + .5 * Math.cos(ui.now / LAMP.slow * 2 * Math.PI); ui.bead(q, t, 'left', LAMP.d); }); } else { ui.bead(q, t, 'left', LAMP.d); ui.paint(c => { const m = q + LAMP.d / 2, v = t + LAMP.d / 2; c.fillStyle = ui.role('ground'); c.fillRect(m - 7, v - 2, 14, 4); c.fillRect(m - 2, v - 7, 4, 14); }); } } };
// A row at the left: a picture, a name, how much of it. bought: how many points of it are not kept.
// The soft edge of the pictures on Spells and Skills, by the row "Edge of a picture".
H.edge = ui => ({ 12: 'shade', 13: 'own', 14: 'brass', 15: 'lifted' })[ui.style.edge] || null;
// The sign of a skill: the game's square picture without its own bevelled edge (2 of 32 pixels at each side), or a round one of ours until it has its own.
H.skillSign = (ui, i, x, y, d, lit = false) => { const n = H.skills[i][4]; if (n) ui.edged('skills/' + n, x, y, d, H.edge(ui), { cut: 2 / 32, lit }); else ui.own('sign.plain', x, y, d); };
H.choice = (ui, id, name, right, { picture = null, here = false, dim = false, bought = 0 } = {}) => ({ id, label: '', marked: here, draw: b => { const m = b.y + b.h / 2, c = b.role === 'onFocus' ? b.role : null, S = ui.seat(b), a = picture ? S.name - b.x - 6 : 6, r = right ? Math.min(ui.wide(right, 24, b.heavy), 130) : 0; if (picture) ui.image(picture, S.x, S.y, S.d, S.d, { alpha: dim ? .5 : 1 }); ui.whole(name, b.x + a + 6, m, b.w - a - r - 30, { role: c || (dim ? 'off' : 'text'), heavy: b.heavy }); if (right) ui.whole(right, b.x + b.w - 12, m, 130, { align: 'right', role: c || (bought ? 'taken' : 'quiet'), heavy: b.heavy || bought > 0 }); } });
// A row in the middle: its picture, its name, the button it lies on, and what can be said of it in few words. say: [words, role]
H.entry = (ui, id, name, say, { off = false, key = -1, picture, bought = false } = {}) => ({ id, label: '', off, draw: b => { const m = b.y + b.h / 2, c = /^on/.test(b.role) ? b.role : null, S = ui.seat(b), a = S.name - b.x; picture(S.x, S.y, S.d); const r = Math.min(ui.wide(say[0], 24, bought), b.w * .46), k = key < 0 ? 0 : ui.keysWide(key) + 8; ui.whole(name, b.x + a, m, b.w - a - r - k - 30, { role: c || (off ? 'off' : 'text'), heavy: b.heavy }); if (k) ui.keys(key, b.x + b.w - 14 - r - k, m); ui.whole(say[0], b.x + b.w - 14, m, r + 2, { role: c || (say[1] === 'off' ? 'quiet' : say[1]) || 'quiet', align: 'right', heavy: bought }); } });
// Left leads to the column, right back to the list; up and down stay on their side. low: the places under the list, if there are any.
H.next = (places, from, dir, again, run, left, lists, low = null) => {
  const on = (p, n) => p.id.startsWith(n + ' '), column = places.filter(p => on(p, left)), list = places.filter(p => lists.some(n => on(p, n))), under = low ? places.filter(p => on(p, low)) : [], kept = (L, n) => { const c = (run.lists[n] || {}).chosen; return L.find(p => p.id === c) || L[0] || null; }, mid = () => kept(list, list.length ? list[0].list : ''), home = () => kept(column, left);
  if (on(from, left)) return dir === 'right' ? again ? null : mid() : dir === 'left' ? null : PP.next(column, from, dir, again);
  if (low && on(from, low)) return dir === 'up' ? again ? null : mid() : dir === 'down' ? null : PP.next(under, from, dir, true) || (dir === 'left' && !again ? home() : null);
  if (dir === 'left') return again ? null : home(); if (dir === 'right') return null; return PP.next(list, from, dir, true) || (dir === 'down' && !again && under.length ? under[0] : null);
};
})();
