/* The scene `map`, part 1: its numbers, the two pictures with what stands on them, and our own pictures where the game's are not there. Places of the land lie where the game has them (mes/gamearea.mes, one pixel for a sector), so they fit its picture; the notes are made up. */
(() => {
'use strict';
const PP = window.PadPrototype;
const T = {
  sets: {
    today: { name: 'As in the game', theme: 'wood', motion: 'full', page: '1', names: '3', where: '5' },
    wide: { name: 'The map first', theme: 'glass', motion: 'full', page: '2', names: '4', where: '5' },
    town: { name: 'A town, as in the game', theme: 'wood', motion: 'full', page: '1', names: '3', where: '6' },
    townwide: { name: 'A town, the map first', theme: 'glass', motion: 'full', page: '2', names: '4', where: '6' }
  },
  page: { 1: { name: 'A list beside the map', motion: { accent: 'the map glides to the place in focus; on a journey it goes along' } }, 2: { name: 'The map over the whole page', motion: { accent: 'the cross jumps from mark to mark, the stick moves freely; LS shows all of it' } } },
  names: { 3: { name: 'Names on plates' }, 4: { name: 'Names written on the map' } },
  where: { 5: { name: 'On the road' }, 6: { name: 'In a town' } },
  glide: 180, speed: 520, still: .2, step: 10, hours: 180,      // milliseconds; units a second of the cursor; the lean that is none; a step of the cross; hours of a journey in a second
  loop: { length: 16000, parts: [[0, 'The places'], [2400, 'Two points of a way'], [4600, 'The cursor, anywhere'], [7400, 'A note'], [9000, 'The journey'], [12600, 'The other map']], focus: { page: [[0, 9000]], names: [[0, 9000]], where: [[0, 9000]] } }
};
// name, x, y, what it is; far: no way leads there on foot
const P = (name, x, y, say, far) => ({ name, x, y, say, far });
const LAND = {
  title: 'The land', art: 'land', w: 2000, h: 2000, scale: 1, most: 30, edge: 'text', ink: 'ink',
  hero: [742, 1386],
  places: [P('Ashbury', 1495, 976, 'A city on the eastern seaboard.'), P('Black Root', 903, 1439, 'A border town.'), P('Caladon', 394, 1826, 'A thriving feudal kingdom.'), P('Crash Site', 548, 1290, 'The remains of the crashed blimp.'), P('Dernholm, capital of Cumbria', 763, 1650, 'A dying feudal kingdom.'), P('Isle of Despair', 1677, 875, 'A penal colony.', true), P('Liam\u2019s Workshop', 821, 1465, 'Liam Cameron\u2019s workshop.'), P('Roseborough', 250, 1514, 'A small town near the Ring of Brodgar.'), P('Shrouded Hills', 590, 1315, 'A small mining town.'), P('Stillwater', 811, 752, 'A small town, famed for its swords.'), P('Stonecutter Clan', 656, 886, 'The home of the Stonecutter Clan.'), P('Tarant', 1027, 1026, 'The biggest, most industrial city in Arcanum.'), P('The Williamson Homestead', 1491, 1112, 'A run-down shanty.'), P('Torin Quarry', 581, 1099, 'An ancient dwarven stone quarry.'), P('Vooriden', 1128, 1189, 'A small village just south of Tarant.')],
  notes: [{ id: 1, x: 700, y: 1300, text: 'Somebody takes a toll at this bridge', mine: true }, { id: 2, x: 960, y: 1290, text: 'Wolves. Not at night, and not alone', mine: true }]
};
const TOWN = {
  title: 'The town', art: 'town', w: 2304, h: 960, scale: 2, most: 6, edge: 'ground', ink: 'text',
  hero: [1330, 600], party: [[1302, 612]], places: [], dark: 1830,      // how far he has walked: beyond it the map is black
  notes: [{ id: 11, x: 1550, y: 420, text: 'General Store' }, { id: 12, x: 1436, y: 772, text: 'Inn' }, { id: 13, x: 1262, y: 712, text: 'Smithy' }, { id: 14, x: 950, y: 862, text: 'Doctor' }, { id: 15, x: 1110, y: 545, text: 'The smith owes me forty coins, ask him in the evening', mine: true }]
};

// ---- our own pictures: a sheet with a coast, hills and a river; a village on a meadow
const random = seed => () => (seed = seed * 48271 % 2147483647) / 2147483647;
function land() {
  const k = PP.canvas(1000, 1000), c = k.getContext('2d'), r = random(11); c.fillStyle = '#d9c9a2'; c.fillRect(0, 0, 1000, 1000);
  const coast = L => { c.beginPath(); L.forEach(([x, y]) => c.lineTo(x, y)); c.closePath(); }, main = [[165, 110], [330, 85], [430, 118], [500, 84], [680, 110], [736, 230], [780, 400], [742, 480], [766, 670], [620, 690], [545, 660], [515, 520], [500, 640], [440, 720], [410, 800], [300, 840], [190, 915], [150, 820], [135, 690], [112, 540], [150, 420], [118, 250]];
  for (const [L, col] of [[main, '#c5b284'], [[[818, 410], [862, 402], [868, 426], [832, 448]], '#c5b284'], [[[590, 820], [700, 800], [730, 840], [700, 930], [620, 940]], '#c5b284']]) { c.save(); coast(L); c.shadowColor = '#4c5c50'; c.shadowBlur = 26; c.fillStyle = col; c.fill(); c.shadowBlur = 0; c.strokeStyle = '#4a3a22'; c.lineWidth = 3; c.stroke(); c.restore(); }
  c.strokeStyle = '#5a4629'; c.lineWidth = 2; for (let i = 0; i < 110; i++) { const q = r(), x = 340 - 120 * q + (r() - .5) * 46, y = 330 + 500 * q, h = 9 + r() * 12; c.beginPath(); c.moveTo(x - h, y); c.lineTo(x, y - h); c.lineTo(x + h, y); c.stroke(); }
  c.fillStyle = '#5b6138'; for (let i = 0; i < 120; i++) { const x = 170 + r() * 210, y = 150 + r() * 300; c.beginPath(); c.arc(x, y, 3 + r() * 4, 0, 7); c.fill(); }
  c.strokeStyle = '#3f5a5c'; c.lineWidth = 6; c.beginPath(); [[420, 360], [470, 395], [495, 430], [514, 540], [512, 610]].forEach(([x, y]) => c.lineTo(x, y)); c.stroke(); c.beginPath(); [[270, 640], [300, 668], [350, 655], [395, 695], [440, 715]].forEach(([x, y]) => c.lineTo(x, y)); c.stroke(); return k;
}
function town() {
  const k = PP.canvas(1152, 480), c = k.getContext('2d'), r = random(23); c.fillStyle = '#2b3619'; c.fillRect(0, 0, 1152, 480); for (let i = 0; i < 2600; i++) { c.fillStyle = r() < .5 ? 'rgba(70,84,38,.3)' : 'rgba(18,24,10,.3)'; c.fillRect(r() * 1152, r() * 480, 3, 2); }
  c.strokeStyle = '#4b3a2b'; c.lineWidth = 26; c.lineJoin = 'round'; for (const L of [[[0, 280], [210, 230], [330, 125], [450, 150], [500, 210], [620, 220], [690, 290], [880, 310], [980, 230], [1152, 90]], [[210, 230], [330, 340], [560, 350], [690, 290]], [[360, 400], [520, 450], [700, 380]]]) { c.beginPath(); L.forEach(([x, y]) => c.lineTo(x, y)); c.stroke(); }
  const house = (x, y, w, wall) => { const poly = (col, ...p) => { c.fillStyle = col; c.beginPath(); p.forEach(([a, b]) => c.lineTo(x + a * w, y + b * w)); c.fill(); }; poly(wall, [-1, 0], [0, .5], [0, .86], [-1, .36]); poly('#5d5c58', [0, .5], [1, 0], [1, .36], [0, .86]); poly('#37322c', [-1.06, 0], [0, -.52], [1.06, 0], [0, .54]); };
  for (const [x, y, w, wall] of [[335, 85, 46, '#573521'], [455, 85, 46, '#573521'], [115, 200, 46, '#573521'], [505, 145, 56, '#8b8b86'], [695, 165, 66, '#8b8b86'], [590, 225, 48, '#8b8b86'], [517, 255, 48, '#8b8b86'], [435, 300, 48, '#8b8b86'], [600, 325, 66, '#4d3026'], [475, 395, 48, '#8b8b86'], [800, 360, 106, '#8b8b86'], [155, 435, 48, '#8b8b86'], [845, 235, 92, '#6f6a5c']]) house(x, y, w, wall); return k;
}
window.MapLand = { T, maps: [LAND, TOWN], plain: () => ({ land: land(), town: town() }) };
})();
