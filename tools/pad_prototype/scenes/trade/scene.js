/* The scene `trade`: buying, selling and a stake, on the screen on which things change hands (library/exchange.js). What A does and what is asked first is the game's of today (PadTradePage). Prices, purses and the merchant's words are invented. */
(() => {
'use strict';
const PP = window.PadPrototype, things = PP.things;
const T = {
  sets: {
    today: { name: 'As in the game', theme: 'wood', motion: 'full', sides: '1', price: '3', compare: '5' },
    ledger: { name: 'Ledger', theme: 'glass', motion: 'full', sides: '2', price: '4', compare: '6' }
  },
  sides: { 1: { name: 'List and your bag', layout: 'bag', motion: { accent: 'a thing flies to its cells in 160 ms; the page is done at once' } }, 2: { name: 'Two lists with prices', layout: 'lists', motion: { accent: 'a thing flies to the other list' } } },
  price: { 3: { name: 'In words' }, 4: { name: 'Both purses' } },
  compare: { 5: { name: 'Two columns', as: 'columns' }, 6: { name: 'What changes', as: 'change' } },
  merchant: { name: 'Mr. Pettibone', sex: 'male' },      // sex: null where the game knows none; then his name stands for him
  sells: 1.0, buys: 0.5,      // what he asks and gives for the worth of a thing; made up
  loop: { length: 15000, parts: [[0, 'What he has'], [2600, 'Buying'], [5000, 'How many'], [8000, 'Selling'], [8900, 'He has too few coins'], [13400, 'A stake']], focus: { sides: [[0, 4000]], price: [[1500, 4500]], compare: [[1000, 2600]] } }
};
const wares = [['dagger'], ['salve', 4], ['fine-dagger'], ['bullets', 60], ['helmet'], ['gem-ring'], ['bandages', 3], ['rope'], ['lantern'], ['steel', 2], ['pistol'], ['camera'], ['gold', 300], ['suit', 1, 'worn']];
const price = (i, mine) => { const t = things[i.thing]; return Math.max(t.worth ? 1 : 0, Math.round(t.worth * (mine ? T.buys : T.sells))); }, purse = s => s.bag.count('gold');
const unwanted = { newspaper: 1, note: 1, gold: 1 }, sold = i => i.thing !== 'gold' && !i.worn;
// He and his only for a person whose sex the game knows.
const M = () => T.merchant, who = () => ({ male: 'He', female: 'She' })[M().sex] || M().name, whose = () => ({ male: 'His purse', female: 'Her purse' })[M().sex] || 'Purse of ' + M().name;
// What he pays when he has too little.
const pays = (s, i) => Math.min(price(i, true), s.coins);

const X = PP.exchange({
  layout: c => T.sides[c.sides].layout, compare: c => T.compare[c.compare].as,
  names: () => ({ title: 'Trade', partner: M().name, theirs: 'For sale, price of one', mine: 'What you carry', nothing: 'Nothing is left for sale' }),
  list: s => s.wares, word: (s, mine) => mine ? 'Sell' : 'Buy',
  right: (s, i, mine) => mine ? [unwanted[i.thing] || !price(i, true) ? 'not bought' : String(price(i, true)), null] : !sold(i) && !i.worn ? ['not for sale', null] : [(i.worn ? 'worn, ' : '') + price(i, false), null],
  why: (s, i, mine) => mine ? unwanted[i.thing] || !price(i, true) ? 'not bought' : null : i.thing === 'gold' ? 'not for sale' : purse(s) < price(i, false) ? 'too dear' : !things[i.thing].stack && !s.bag.room(i.thing) ? 'no room' : null,
  answer: (s, i, mine) => mine ? unwanted[i.thing] || !price(i, true) ? ['It is not bought here', false] : pays(s, i) < price(i, true) ? [`${who()} cannot pay all of it`, false] : [`${who()} can take it`, true] : i.thing === 'gold' ? ['Coins are not for sale', false] : purse(s) < price(i, false) ? [`You have only ${purse(s)} coins`, false] : !things[i.thing].stack && !s.bag.room(i.thing) ? ['No free place in your bag is large enough', false] : ['There is room in your bag', true],
  foot(ui, s, i, mine, x, y, w) {
    const from = y, n = mine ? pays(s, i) : price(i, false), full = price(i, mine), none = mine ? unwanted[i.thing] || !full : i.thing === 'gold', each = i.count > 1 ? ' each' : '';
    if (none) { y = ui.lines(mine ? 'Not bought here' : 'Not for sale', x, y, w, { size: 28, heavy: true }); return y - from + 8; }
    y = ui.lines(mine ? `You get ${n}${n < full ? ' of ' + full : ''}${each}` : `Price ${full}${each}`, x, y, w, { size: 28, heavy: true });
    if (ui.style.price === '3') return ui.lines(mine ? n < full ? '\u201cThat is all I have left, friend.\u201d' : '\u201cI can find a buyer for that.\u201d' : purse(s) < full ? '\u201cLook as long as you like.\u201d' : `\u201c${full} coins, and it is yours.\u201d`, x, y, w, { role: 'quiet' }) - from + 10;
    // The purses of both before and after.
    const p = ui.line() + 4, you = purse(s), to = mine ? n : -full, wide = ui.wide('00000', 24, true) + 12; for (const [owner, now, by] of [['Your purse', you, to], [whose(), s.coins, -to]]) { const m = y + p / 2, good = now + by >= 0; ui.whole(owner, x, m, w - 2 * wide - 52, { role: 'quiet' }); ui.text(now, x + w - wide - 40, m, { align: 'right' }); ui.paint(c => { const a = x + w - wide - 20; c.strokeStyle = ui.role('quiet'); c.lineWidth = 2.5; c.beginPath(); c.moveTo(a - 9, m); c.lineTo(a + 9, m); c.moveTo(a + 3, m - 6); c.lineTo(a + 9, m); c.lineTo(a + 3, m + 6); c.stroke(); }); ui.text(good ? now + by : 'too few', x + w, m, { align: 'right', heavy: true, role: good ? 'text' : 'danger' }); y += p; }
    return y - from + 10;
  },
  act(run, s, i, mine) {
    const name = things[i.thing].name, go = n => {
      // What the purse cannot pay for all of them is refused, with nothing moved.
      if (mine) { const all = pays(s, i) * n; if (all > s.coins) { run.tell(`${who()} has only ${s.coins} coins, and ${n} cost ${all}`); return; } s.bag.take(i.id, n); s.bag.add('gold', all); s.coins -= all; const kept = s.wares.find(q => q.thing === i.thing && !q.worn); X.fly(run, s, i, null); if (kept) kept.count += n; else s.wares.push({ id: 'sold' + s.made++, thing: i.thing, count: n }); run.tell(`You sold ${name}${n > 1 ? ` (${n})` : ''} for ${all}`); return; }
      const cost = price(i, false) * n; if (cost > purse(s)) { run.tell(`You have only ${purse(s)} coins`); return; } const got = s.bag.add(i.thing, n); if (!got) { run.tell('No free place in your bag is large enough'); return; }
      const purseItem = s.bag.items.find(q => q.thing === 'gold'); s.bag.take(purseItem.id, cost); s.coins += cost; X.fly(run, s, i, got); i.count -= n; if (!i.count) s.wares.splice(s.wares.indexOf(i), 1); run.tell(`You bought ${name}${n > 1 ? ` (${n})` : ''} for ${cost}`);
    };
    const ask = () => { if (things[i.thing].stack) X.many(run, s, i, mine ? pays(s, i) : price(i, false), mine ? 'Sell' : 'Buy', go); else go(1); };      // as in the game only ammunition asks how many
    if (mine && pays(s, i) < price(i, true)) { PP.ask(run, s, { title: 'Sell it for less?', text: `The price is ${price(i, true)}, but there ${s.coins === 0 ? 'are no coins' : `are only ${s.coins} coins`} to pay with.`, yes: 'Sell', no: 'Keep it', act: ask }); return; }
    ask();
  },
  more: (run, s, i, mine) => mine ? [] : [['Stake coins for it', i.worn || i.thing === 'gold' ? 'not possible' : '', () => PP.ask(run, s, { title: 'Stake coins for it?', text: `You stake ${price(i, false)} coins. If you lose, they are gone.\nThe chance to win: 38 %`, yes: 'Stake', no: 'Not now', act: () => { if (purse(s) < price(i, false)) { run.tell(`You have only ${purse(s)} coins`); return; } s.bag.take(s.bag.items.find(q => q.thing === 'gold').id, price(i, false)); s.coins += price(i, false); run.tell(`You lost ${price(i, false)} coins`); } }), !!i.worn || i.thing === 'gold'],
    ...(things[i.thing].slots ? [['Wear at once', s.worn[things[i.thing].slots[0]] ? 'taken by ' + things[s.worn[things[i.thing].slots[0]]].name : '', () => { const q = things[i.thing].slots[0], cost = price(i, false); s.bag.take(s.bag.items.find(g => g.thing === 'gold').id, cost); s.coins += cost; s.worn[q] = i.thing; if (!--i.count) s.wares.splice(s.wares.indexOf(i), 1); run.tell('You now wear ' + things[i.thing].name); }, !!s.worn[things[i.thing].slots[0]] || purse(s) < price(i, false)]] : [])],
  back: run => run.leave({ say: M().name + ' nods' })
});

PP.page({
  id: 'trade', title: 'Trade', numbers: T, pictures: { shared: ['things', 'sums'] }, next: X.next,
  elements: [['sides', 'The two sides'], ['price', 'Price'], ['compare', 'Comparison']],
  first: 'theirs w0',
  note: 'New against the game: two lists (2), both purses before and after (4), the comparison by what changes (6).',
  steps: [[700, 'down'], [1300, 'down'], [2000, 'up'], [2300, 'up'], [3000, 'A'], [3900, 'down'], [4300, 'down'], [5000, 'A'], [5500, 'down'], [5800, 'down'], [6100, 'left'], [6400, 'left'], [7000, 'A'], [8000, 'RT'], [8900, 'A'], [10300, 'left'], [11000, 'A'], [12300, 'LT'], [13000, 'down'], [13400, 'X'], [13900, 'down'], [14200, 'A'], [14800, 'B']],
  begin: () => ({ wares: wares.map(([thing, count = 1, worn], i) => ({ id: 'w' + i, thing, count, worn: !!worn })), made: 0, coins: 180, side: 'theirs', mine: null, worn: { weapon: 'staff', armour: 'suit', feet: 'boots' },
    bag: new PP.Bag([['rifle'], ['hat'], ['newspaper'], ['sword'], ['shield'], ['gold', 860], ['bullets', 24], ['salve'], ['salve'], ['ring'], ['blue-potion'], ['bread'], ['necklace'], ['gears'], ['pouch'], ['wine'], ['schematic']]) }),
  draw(ui, s) {
    ui.layer('page', () => X.draw(ui, s));
    ui.boxes(s);
  },
  press: (run, b, s, again) => X.press(run, b, s, again)
});
})();
