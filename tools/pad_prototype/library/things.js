/* The library, part 4: the things of the game for the scenes that show them (bag, trade, search, the slots): a list of made-up examples with the sizes of the original, a bag of 10 x 12 cells, and the way of the focus
   from thing to thing. Numbers and prices are invented. The pictures are the game's own, brought by ./arcanum pad-prototype; without them each thing is drawn here as a simple shape. */
(() => {
'use strict';
const PP = window.PadPrototype, { canvas } = PP;

// kind: what the game calls it; type: the filter it falls under; w, h: its cells; look: its simple shape and colour; stats: for the panel; slots: where it is worn; use: what A does in the bag; stack: a pile
const T = (name, kind, type, w, h, look, worth, weight, more = {}) => ({ name, kind, type, w, h, look, worth, weight, ...more });
const arm = (damage, fatigue, speed, condition, more = {}) => ({ slots: ['weapon'], stats: { damage, fatigue, speed, condition }, ...more }), dress = (slot, armour, condition, more = {}) => ({ slots: [].concat(slot), stats: { armour, condition }, ...more });
const things = PP.things = {
  dagger: T('Dagger', 'Weapon', 'arms', 1, 2, ['blade', '#b9bcc0'], 74, 20, arm([1, 4], [1, 2], 10, [50, 50])),
  'fine-dagger': T('Dagger of the Quiet Hand', 'Weapon', 'arms', 1, 2, ['blade', '#7fa3c4'], 640, 15, arm([3, 8], [1, 2], 14, [90, 90], { magick: true })),
  sword: T('Broadsword', 'Weapon', 'arms', 1, 6, ['blade', '#c4c8cc'], 310, 90, arm([4, 12], [2, 5], 7, [110, 140])),
  staff: T('Quality Staff', 'Weapon', 'arms', 1, 7, ['pole', '#6d4d33'], 120, 70, arm([1, 8], [3, 12], 10, [80, 80])),
  hammer: T('Smith\u2019s Hammer', 'Weapon', 'arms', 2, 3, ['hammer', '#b08a48'], 180, 120, arm([3, 10], [4, 9], 5, [22, 130])),
  pistol: T('Flintlock Pistol', 'Weapon', 'arms', 3, 2, ['gun', '#565a5e'], 260, 45, arm([2, 9], [0, 0], 9, [60, 75])),
  rifle: T('Hunting Rifle', 'Weapon', 'arms', 7, 1, ['gun', '#7a4a2c'], 840, 110, arm([5, 18], [0, 0], 4, [95, 95])),
  bow: T('Short Bow', 'Weapon', 'arms', 1, 4, ['bow', '#4a4038'], 150, 30, arm([1, 7], [0, 0], 12, [40, 55])),
  bullets: T('Bullets', 'Ammunition', 'arms', 2, 1, ['coins', '#b58b3a'], 2, 0, { stack: true }), arrows: T('Arrows', 'Ammunition', 'arms', 1, 3, ['pole', '#8a8296'], 1, 0, { stack: true }),
  suit: T('Brown Smoking Jacket', 'Clothes', 'clothes', 2, 2, ['cloth', '#6b3f2a'], 95, 40, dress('armour', 2, [30, 30])), leather: T('Leather Armour', 'Clothes', 'clothes', 3, 2, ['cloth', '#7a4630'], 280, 150, dress('armour', 12, [85, 100])),
  hat: T('Top Hat', 'Clothes', 'clothes', 2, 2, ['hat', '#34363a'], 60, 10, dress('head', 1, [20, 20])), helmet: T('Fine Helmet', 'Clothes', 'clothes', 2, 2, ['hat', '#4d6478'], 220, 60, dress('head', 7, [70, 70])),
  boots: T('Boots', 'Clothes', 'clothes', 2, 2, ['boot', '#35322f'], 45, 30, dress('feet', 2, [40, 40])), gloves: T('Leather Gloves', 'Clothes', 'clothes', 2, 2, ['cloth', '#8a5a3c'], 55, 10, dress('hands', 2, [25, 30])),
  shield: T('Wooden Shield', 'Clothes', 'clothes', 3, 3, ['round', '#4b443c'], 130, 100, dress('shield', 8, [0, 60], { broken: true })),
  ring: T('Plain Ring', 'Clothes', 'clothes', 1, 1, ['ring', '#a8893e'], 40, 1, dress(['ring', 'ring2'], 0, [10, 10])), 'gem-ring': T('Ring of Influence', 'Clothes', 'clothes', 1, 1, ['ring', '#8fb4ff'], 1250, 1, dress(['ring', 'ring2'], 3, [10, 10], { magick: true })),
  necklace: T('Necklace with a Red Stone', 'Clothes', 'clothes', 2, 1, ['ring', '#c0392b'], 330, 2, dress('neck', 1, [10, 10])),
  salve: T('Healing Salve', 'Potion or food', 'food', 1, 1, ['bowl', '#8d6a4a'], 129, 5, { use: 'Use', say: 'Heals a little.' }), bandages: T('Surgeon\u2019s Bandages and Assorted Dressings', 'Potion or food', 'food', 1, 1, ['box', '#b9a75e'], 35, 5, { use: 'Use', say: 'Stops the bleeding.' }),
  'red-potion': T('Potion of Healing', 'Potion or food', 'food', 1, 1, ['bottle', '#c83232'], 210, 5, { use: 'Use', say: 'Heals at once.', magick: true }), 'blue-potion': T('Fatigue Restorer', 'Potion or food', 'food', 1, 1, ['bottle', '#2f55c8'], 90, 5, { use: 'Use', say: 'Takes away fatigue.' }),
  bread: T('Bread', 'Potion or food', 'food', 3, 1, ['loaf', '#b9773a'], 3, 10, { use: 'Use', say: 'Fills the stomach.' }), wine: T('Bottle of Wine', 'Potion or food', 'food', 1, 3, ['bottle', '#4a2f3a'], 12, 15, { use: 'Use', say: 'Lightens the heart and the head.' }),
  note: T('Letter to a Friend', 'Paper', 'papers', 2, 2, ['paper', '#c9b894'], 1, 1, { use: 'Read' }), newspaper: T('The Tarantian, Evening Edition', 'Paper', 'papers', 2, 2, ['paper', '#a9a9a4'], 1, 2, { use: 'Read' }), book: T('A Red Book', 'Paper', 'papers', 2, 2, ['box', '#6b1d22'], 25, 20, { use: 'Read' }),
  scroll: T('Scroll of Unlocking', 'Scroll', 'papers', 2, 1, ['loaf', '#cdbd98'], 160, 2, { use: 'Use', say: 'Opens what is locked.', magick: true }), schematic: T('Schematic: Molotov Cocktail', 'Paper', 'papers', 2, 2, ['paper', '#d6c48e'], 200, 1, { use: 'Read' }),
  key: T('Iron Key', 'Key', 'other', 1, 1, ['key', '#55565a'], 0, 1), lockpicks: T('Lockpicks', 'Thing', 'other', 2, 1, ['key', '#9a9ca0'], 85, 5, { use: 'Use lockpicks' }), gold: T('Gold', 'Money', 'other', 2, 1, ['coins', '#c79a3c'], 1, 0, { stack: true }),
  watch: T('Pocket Watch', 'Thing', 'other', 1, 2, ['round', '#c9a24a'], 75, 3), spring: T('Small Spring', 'Thing', 'other', 1, 1, ['ring', '#8b8e92'], 15, 2), steel: T('Pure Steel', 'Thing', 'other', 2, 1, ['box', '#9aa0a4'], 60, 40), gears: T('Large Gears', 'Thing', 'other', 2, 2, ['round', '#a0714f'], 70, 60),
  pouch: T('Tool Pouch', 'Thing', 'other', 2, 1, ['loaf', '#7a4526'], 110, 20), rope: T('Rope', 'Thing', 'other', 2, 1, ['ring', '#7d7a70'], 10, 25), lantern: T('Miner\u2019s Lantern', 'Thing', 'other', 2, 2, ['round', '#b4655a'], 65, 30), kerosene: T('Kerosene', 'Thing', 'other', 1, 1, ['box', '#8c8a78'], 20, 10),
  grenade: T('Explosive Grenade', 'Weapon', 'arms', 1, 1, ['round', '#7d8186'], 190, 10, { use: 'Throw' }), compass: T('Compass', 'Thing', 'other', 1, 1, ['round', '#8d8468'], 50, 5), charges: T('Charges', 'Ammunition', 'arms', 1, 1, ['box', '#3e4246'], 6, 0, { stack: true }), camera: T('Camera', 'Thing', 'other', 2, 2, ['box', '#4a3a30'], 450, 50)
};

const shapes = {
  blade: (c, w, h) => { c.fillRect(w / 2 - 4, 6, 8, h * .7); c.fillStyle = '#6d4d33'; c.fillRect(w / 2 - 13, h * .7, 26, 5); c.fillRect(w / 2 - 4, h * .7, 8, h * .3 - 6); }, pole: (c, w, h) => c.fillRect(w / 2 - 4, 6, 8, h - 12), hammer: (c, w, h) => { c.fillRect(w * .2, h * .08, w * .6, h * .2); c.fillRect(w / 2 - 6, h * .2, 12, h * .72); },
  gun: (c, w, h) => { c.fillRect(8, h * .32, w - 16, Math.max(8, h * .16)); c.beginPath(); c.moveTo(8, h * .32); c.lineTo(w * .3, h * .32); c.lineTo(w * .16, h * .9); c.lineTo(5, h * .9); c.fill(); }, bow: (c, w, h) => { c.lineWidth = 5; c.beginPath(); c.ellipse(w * .35, h / 2, w * .35, h * .46, 0, -1.5, 1.5); c.stroke(); },
  coins: (c, w, h) => { for (const [x, y] of [[.2, .7], [.5, .45], [.5, .75], [.8, .62]]) { c.beginPath(); c.ellipse(w * x, h * y, w * .13, h * .14, 0, 0, 7); c.fill(); c.stroke(); } }, cloth: (c, w, h) => { c.beginPath(); [[.3, .12], [.7, .12], [.95, .36], [.78, .5], [.76, .9], [.24, .9], [.22, .5], [.05, .36]].forEach(([x, y]) => c.lineTo(w * x, h * y)); c.fill(); },
  hat: (c, w, h) => { c.fillRect(w * .26, h * .16, w * .48, h * .56); c.beginPath(); c.ellipse(w / 2, h * .74, w * .44, h * .12, 0, 0, 7); c.fill(); }, boot: (c, w, h) => { for (const x of [.14, .52]) { c.fillRect(w * x, h * .12, w * .2, h * .7); c.fillRect(w * x, h * .68, w * .34, h * .18); } }, round: (c, w, h) => { c.beginPath(); c.ellipse(w / 2, h / 2, w * .4, h * .4, 0, 0, 7); c.fill(); c.stroke(); },
  ring: (c, w, h) => { c.lineWidth = 7; c.beginPath(); c.ellipse(w / 2, h / 2, w * .32, h * .3, 0, 0, 7); c.stroke(); }, bowl: (c, w, h) => { c.beginPath(); c.ellipse(w / 2, h * .45, w * .4, h * .42, 0, 0, Math.PI); c.fill(); c.fillRect(w * .55, h * .14, 6, h * .32); }, box: (c, w, h) => { c.fillRect(w * .14, h * .16, w * .72, h * .7); c.strokeRect(w * .14, h * .16, w * .72, h * .7); },
  bottle: (c, w, h) => { c.fillRect(w * .4, h * .08, w * .2, h * .4); c.beginPath(); c.ellipse(w / 2, h * .66, w * .34, h * .26, 0, 0, 7); c.fill(); }, loaf: (c, w, h) => { c.beginPath(); c.ellipse(w / 2, h / 2, w * .44, h * .28, -.08, 0, 7); c.fill(); c.stroke(); }, paper: (c, w, h) => { c.fillRect(w * .18, h * .08, w * .64, h * .84); c.fillStyle = '#4a4030'; for (let i = 0; i < 5; i++) c.fillRect(w * .26, h * (.22 + i * .12), w * (.48 - i % 2 * .14), 3); },
  key: (c, w, h) => { c.lineWidth = 6; c.beginPath(); c.ellipse(w * .24, h / 2, 9, 9, 0, 0, 7); c.stroke(); c.fillRect(w * .34, h / 2 - 3, w * .54, 6); c.fillRect(w * .74, h / 2, 5, 12); }
};
// What loses a piece when it is used, also where it asks for a target first. What stays (to wear, to read, lockpicks, a camera) is none of it.
PP.spent = thing => !!things[thing] && /^(Use|Throw)$/.test(things[thing].use);
// What is opened and read: a newspaper, a note, a book, a schematic.
PP.readable = thing => !!things[thing] && things[thing].use === 'Read';
// Pictures that several scenes show: a scene says shared: ['things'] and finds them as `things/dagger`. `plain` stands in for all of them.
const simple = (w, h, look) => { const k = canvas(w, h), c = k.getContext('2d'); c.fillStyle = look[1]; c.strokeStyle = look[0] === 'bow' || look[0] === 'ring' || look[0] === 'key' ? look[1] : 'rgba(0,0,0,.5)'; c.lineWidth = 2; shapes[look[0]](c, k.width, k.height); return k; };
const all = (L, f) => Object.fromEntries(L.map(n => [n, f(n)]));
PP.shared.things = { names: Object.keys(things), plain: () => all(Object.keys(things), id => simple(things[id].w * 61, things[id].h * 61, things[id].look)) };
// How a thing looks when it is worn, where the original has a picture of its own for that: arms and armour. What is not among them wears the picture of the bag.
PP.shared.worn = { names: ['hammer', 'sword', 'dagger', 'fine-dagger', 'staff', 'pistol', 'rifle', 'bow', 'suit', 'leather'], plain: () => all(PP.shared.worn.names, id => simple(300, 480, things[id].look)) };
// What lies dim in a place of the body where nothing is worn. They are those of the HD interface; the kit gets its own, as the parts place.head, place.neck and so on.
PP.shared.places = { names: ['head', 'neck', 'hands', 'ring', 'ring2', 'weapon', 'armour', 'shield', 'feet'], plain: () => all(PP.shared.places.names, id => { const [w, h, look] = { head: [2, 2, 'hat'], neck: [2, 1, 'ring'], hands: [2, 2, 'loaf'], ring: [1, 1, 'ring'], ring2: [1, 1, 'ring'], weapon: [3, 4, 'blade'], armour: [4, 5, 'cloth'], shield: [3, 4, 'round'], feet: [2, 2, 'boot'] }[id]; return simple(w * 114, h * 114, [look, '#8f8f8f']); }) };
// The signs of the sums, in the order of the original's window.
PP.shared.sums = { names: ['gold', 'arrows', 'bullets', 'charges', 'fuel'], plain: () => all(PP.shared.sums.names, id => simple(90, 60, { gold: ['coins', '#c79a3c'], arrows: ['bow', '#9a7a4a'], bullets: ['coins', '#8d8468'], charges: ['box', '#3e6a46'], fuel: ['bottle', '#a03a2c'] }[id])) };

// The place in which the play screen stands, and who is in it.
const limb = (c, col, w, ...p) => { c.strokeStyle = col; c.lineWidth = w; c.lineCap = 'round'; c.beginPath(); p.forEach(([a, b]) => c.lineTo(a, b)); c.stroke(); }, dot = (c, col, x, y, r, q = r) => { c.fillStyle = col; c.beginPath(); c.ellipse(x, y, r, q, 0, 0, 7); c.fill(); };
const person = (w, h, x, coat) => { const k = canvas(w, h), c = k.getContext('2d'); limb(c, '#2c2a24', 30, [x - 18, h * .55], [x - 22, h - 20]); limb(c, '#2c2a24', 30, [x + 18, h * .55], [x + 20, h - 20]); limb(c, coat, 60, [x, h * .3], [x, h * .52]); limb(c, coat, 20, [x - 38, h * .26], [x - 46, h * .52]); limb(c, coat, 20, [x + 38, h * .26], [x + 46, h * .52]); dot(c, '#bd9070', x, h * .11, 20, 26); return k; };
PP.shared.world = { names: ['ground', 'hero', 'man'], plain: () => { const ground = canvas(1280, 800); ground.getContext('2d').drawImage(PP.world(), 0, 0, 1280, 800); return { ground, hero: person(324, 320, 186, '#7c5a3a'), man: person(132, 340, 66, '#4f6a45') }; } };

/* A bag of 10 x 12 cells. An item: { id, thing, count, x, y }, x and y in cells. Nothing here is a rule of the game: the first free place from the upper left, and an order by size on request. */
const W = 10, H = 12;
PP.Bag = class {
  constructor(list = []) { this.items = []; this.made = 0; for (const [thing, count = 1, x, y] of list) if (x === undefined) this.add(thing, count); else this.items.push({ id: thing + this.made++, thing, count, x, y }); }
  find(id) { return this.items.find(i => i.id === id) || null; }
  // What lies in the way of a thing at a place; null when it is free.
  inTheWay(thing, x, y, but = null) { const t = things[thing]; return this.items.find(i => { const o = things[i.thing]; return i.id !== but && x < i.x + o.w && i.x < x + t.w && y < i.y + o.h && i.y < y + t.h; }) || null; }
  room(thing) { const t = things[thing]; for (let y = 0; y + t.h <= H; y++) for (let x = 0; x + t.w <= W; x++) if (!this.inTheWay(thing, x, y)) return [x, y]; return null; }
  // The item it became, also a pile that it joined; null when there is no room.
  add(thing, count = 1) { const pile = things[thing].stack && this.items.find(i => i.thing === thing); if (pile) { pile.count += count; return pile; } const at = this.room(thing); if (!at) return null; const i = { id: thing + this.made++, thing, count, x: at[0], y: at[1] }; this.items.push(i); return i; }
  take(id, count = Infinity) { const i = this.find(id); if (!i) return 0; const n = Math.min(count, i.count); i.count -= n; if (i.count <= 0) this.items.splice(this.items.indexOf(i), 1); return n; }
  // So many of one thing go and another comes in its stead; false, and all lies as before, when there is no room for it.
  swap(id, count, thing, many = 1) { const i = this.find(id), at = this.items.indexOf(i), had = i.count; this.take(id, count); if (this.add(thing, many)) return true; i.count = had; if (!this.items.includes(i)) this.items.splice(at, 0, i); return false; }
  // A part of a pile beside it; null when it has no place.
  divide(id, count) { const i = this.find(id), at = i && this.room(i.thing); if (!at || count <= 0 || count >= i.count) return null; i.count -= count; const n = { id: i.thing + this.made++, thing: i.thing, count, x: at[0], y: at[1] }; this.items.push(n); return n; }
  // The large ones first. false: it was in order already, or they have no room that way.
  sort() {
    const was = this.items.map(i => [i, i.x, i.y]), old = was.map(([i, x, y]) => i.id + x + ',' + y).sort().join(), all = [...this.items].sort((a, b) => { const p = things[a.thing], q = things[b.thing]; return q.h - p.h || q.w - p.w || p.name.localeCompare(q.name) || a.id.localeCompare(b.id); }); this.items = [];
    for (const i of all) { const at = this.room(i.thing); if (!at) { this.items = was.map(([j, x, y]) => Object.assign(j, { x, y })); return false; } [i.x, i.y] = at; this.items.push(i); } return this.items.map(i => i.id + i.x + ',' + i.y).sort().join() !== old;
  }
  count(thing) { return this.items.reduce((n, i) => n + (i.thing === thing ? i.count : 0), 0); }
  get weight() { return this.items.reduce((n, i) => n + things[i.thing].weight * (things[i.thing].stack ? 1 : i.count), 0); }
};
PP.Bag.columns = W; PP.Bag.rows = H;

/* The way of the focus from thing to thing, as the game has it (src/Arcanum.Presentation/Pad/PadWalk.cs): the nearest one that lies wholly on the pressed side, what lies aside counts three times; where that leaves one out of
   reach, the step that costs least more is turned to it. Two fields (`field`), the bag and the body, are crossed by left and right alone. Gives back (id, direction) => id, or null. */
const DIRS = ['up', 'down', 'left', 'right'], kept = new Map();
PP.walk = places => {
  const key = places.map(p => [p.id, p.x, p.y, p.w, p.h, p.field].join()).join(';'); if (kept.has(key)) return kept.get(key); const n = places.length, far = 1e6;
  const cost = (a, b, d) => {
    const A = places[a], B = places[b], across = d < 2, crosses = (A.field || 0) !== (B.field || 0); if (a === b || across && crosses) return Infinity; const ahead = d === 0 ? A.y - B.y - B.h : d === 1 ? B.y - A.y - A.h : d === 2 ? A.x - B.x - B.w : B.x - A.x - A.w; if (ahead < 0) return Infinity;
    const gap = across ? Math.max(B.x - A.x - A.w, A.x - B.x - B.w) : Math.max(B.y - A.y - A.h, A.y - B.y - B.h), aside = across ? Math.abs(B.x + B.w / 2 - A.x - A.w / 2) : Math.abs(B.y + B.h / 2 - A.y - A.h / 2); return ahead + Math.max(0, gap) * 3 + aside * .35 + (crosses ? far : 0);
  };
  const go = places.map((_, a) => DIRS.map((_, d) => { let to = -1, low = Infinity; for (let b = 0; b < n; b++) { const c = cost(a, b, d); if (c < low) { low = c; to = b; } } return to; }));
  const met = back => { const seen = Array(n).fill(false), q = n ? [0] : []; if (n) seen[0] = true; while (q.length) { const a = q.shift(); for (let b = 0; b < n; b++) if (!seen[b] && (back ? go[b].includes(a) : go[a].includes(b))) { seen[b] = true; q.push(b); } } return seen; }, many = s => s.filter(Boolean).length;
  const turn = (seen, back) => { const all = []; for (let a = 0; a < n; a++) for (let b = 0; b < n; b++) if (seen[a] !== back && seen[b] === back) for (let d = 0; d < 4; d++) { const c = cost(a, b, d); if (c < Infinity) all.push([c - cost(a, go[a][d], d), a, d, b]); } const had = many(seen), other = many(met(!back)); all.sort((p, q) => p[0] - q[0]); for (const [, a, d, b] of all) { const was = go[a][d]; go[a][d] = b; if (many(met(back)) > had && many(met(!back)) >= other) return true; go[a][d] = was; } return false; };
  for (const back of [false, true]) for (let s = met(back); s.includes(false) && turn(s, back); s = met(back));
  const index = new Map(places.map((p, i) => [p.id, i])), way = (id, dir) => { const a = index.get(id), b = a === undefined ? -1 : go[a][DIRS.indexOf(dir)]; return b < 0 ? null : places[b].id; }; if (kept.size > 400) kept.clear(); kept.set(key, way); return way;
};
})();
