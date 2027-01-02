/* The scene `nearby`, part 1: its numbers, who and what is about the hero, and what can be done with each. Names, steps and chances are made up; the kinds, the words and the reasons are the game's (PadNear, PadTargetMenu, PadTargetWords). Places are those of the ground at 1920 x 1200. */
(() => {
'use strict';
const T = {
  sets: {
    today: { name: 'As in the game', theme: 'wood', motion: 'full', names: '1', list: '3', menu: '5' },
    list: { name: 'A list with its marks', theme: 'glass', motion: 'full', names: '2', list: '4', menu: '6' }
  },
  names: { 1: { name: 'Names at the things, a list when there are many', motion: { accent: 'the frame slides to the next name' } }, 2: { name: 'Always the list, with marks in the world', motion: { accent: 'the same; the ring in the world goes along' } } },
  list: { 3: { name: 'Filters on LB and RB' }, 4: { name: 'Groups, LB and RB go to the next' } },
  menu: { 5: { name: 'All of it, in grey what cannot be' }, 6: { name: 'What can be done; the rest below in a few words' } },
  zoom: 1.55, walk: 330, reach: 330, step: 52, most: 6, plate: 48, space: 14,      // units a second; how far is near; a step; the most names at their things
  loop: { length: 19000, parts: [[0, 'What is near'], [3200, 'The menu of a person'], [5600, 'Look closely'], [7400, 'Walking on'], [9600, 'A crowd: the list'], [12600, 'Kinds'], [15000, 'The menu of a chest']], focus: { names: [[500, 2800]], list: [[11000, 12400]], menu: [[3600, 5400]] } }
};
const who = (name, x, y, kind, looks, more = {}) => ({ id: name.toLowerCase().replace(/[^a-z]+/g, '-'), name, x, y, kind, looks, ...more });
const ALL = [
  who('Virgil', 690, 742, 'person', 'man', { tint: 'saturate(.35) brightness(1.1)', friend: true, lines: [['Level', '4'], ['Companion', '']] }),
  who('Mr. Pettibone', 850, 655, 'person', 'man', { trades: true, pocket: true, lines: [['Level', '12'], ['Reaction', 'courteous']], to: 'talk', free: true }),
  who('Dead Highwayman', 610, 850, 'person', 'body', { dead: true, lines: [['Dead', '']], to: 'search', word: { kind: 'body' } }),
  who('Iron-bound Chest', 950, 815, 'chest', 'chest', { lock: 63, lines: [['Locked', '']] }),
  who('Letter to a Friend', 770, 862, 'thing', 'note', { paper: 'note', lines: [['Paper', '1 stone']] }),
  // the crowd, farther to the right
  who('Farmer with a Long Way Home Before Him', 1290, 560, 'person', 'man', { tint: 'sepia(.7) brightness(.85)', pocket: true, lines: [['Level', '3'], ['Reaction', 'neutral']], to: 'talk' }), who('Town Guard', 1385, 520, 'person', 'man', { tint: 'saturate(1.3) brightness(.72)', pocket: true, armed: true, lines: [['Level', '14'], ['Reaction', 'suspicious']], to: 'talk' }), who('Nan Tolley', 1230, 640, 'person', 'man', { tint: 'saturate(.2)', pocket: true, trades: true, lines: [['Level', '2'], ['Reaction', 'amiable']], to: 'talk' }),
  who('Miner', 1470, 600, 'person', 'man', { tint: 'sepia(.5) brightness(.6)', pocket: true, lines: [['Level', '5'], ['Reaction', 'neutral']], to: 'talk' }), who('Beggar', 1180, 560, 'person', 'man', { tint: 'sepia(1) brightness(.75)', pocket: true, lines: [['Level', '1'], ['Reaction', 'courteous']], to: 'talk' }),
  who('Barrel of Salted Fish', 1420, 690, 'chest', 'barrel', { lines: [['Unlocked', '']], to: 'search', word: { kind: 'chest' } }), who('Strongbox of the Fishwives', 1300, 705, 'chest', 'chest', { lock: 0, trap: true, lines: [['Locked', '']] }), who('Door to the Customs House', 1340, 470, 'chest', 'door', { door: true, lines: [['Unlocked', '']] }), who('Newspaper', 1240, 735, 'thing', 'note', { paper: 'newspaper', lines: [['Paper', '2 stone']] }), who('Ledger of the Harbour', 1165, 800, 'thing', 'note', { paper: 'book', full: 'No free place in your bag is large enough', lines: [['Paper', '14 stone']] }), who('Rusty Lever', 1490, 500, 'thing', 'lever', { lever: true, lines: [['Jammed', '']] })
];
const KINDS = [['All', null], ['People', 'person'], ['Things', 'thing'], ['Doors, chests', 'chest']];
const act = p => p.looks === 'body' ? 'Search' : p.kind === 'person' ? 'Talk' : p.kind === 'thing' ? p.lever ? 'Pull' : 'Take' : 'Open';
// The entries of the menu: [what, words, what stands at the right, why it cannot be done now]
function entries(p, steps) {
  const L = [['act', act(p), ''], ...(p.paper ? [['read', act(p) + ' and read', 'as A held does']] : []), ['look', 'Look closely', '']]; if (p.friend) L.push(['orders', 'Give an order', '']); if (p.pocket !== undefined) L.push(['pocket', 'Pick the pocket', '']);
  if (p.lock !== undefined) { L.push(['lock', 'Pick the lock', p.lock ? `Virgil, chance ${p.lock} %` : '', p.lock ? '' : 'no lockpicks for this lock'], ['lockself', 'Pick it myself', `chance ${Math.max(5, p.lock - 30)} %`, p.lock ? '' : 'no lockpicks for this lock']); } if (p.trap) L.push(['trap', 'Disarm the trap', 'chance 48 %']);
  if (p.kind === 'person' && !p.dead) L.push(['attack', 'Attack', '', p.friend ? 'a companion, no attack' : '']); else if (p.kind === 'chest') L.push(['attack', 'Break it open', '', p.door ? 'cannot be attacked' : '']);
  if (p.dead || p.kind === 'thing' && !p.lever) L.push(['pull', 'Draw it nearer', '', steps > 1 ? 'one step away at most' : '']); L.push(['fromhere', 'Without walking up', '', steps > 2 ? 'out of reach' : '']); return L.map(([id, label, right, why = '']) => ({ id, label, right: why || right, off: !!why }));
}
window.NearbyPlace = { T, ALL, KINDS, act, entries };
})();
