/* The scene `search`: a chest, a dead body, and the pocket of a living man, on the screen on which things change hands (library/exchange.js). What A does and what is asked first is the game's of today (PadExchangePage, PadPocketPage).
   The play screen leads here and says which of the three it is; in the example B goes from one to the next. Chances are invented. */
(() => {
'use strict';
const PP = window.PadPrototype, things = PP.things;
const T = {
  sets: {
    today: { name: 'As in the game', theme: 'wood', motion: 'full', place: '1', chance: '3', compare: '5' },
    quick: { name: 'Over the world', theme: 'glass', motion: 'full', place: '2', chance: '4', compare: '6' }
  },
  place: { 1: { name: 'A page of its own', layout: 'bag', motion: { accent: 'a thing flies to its cells in 160 ms; the page is done at once' } }, 2: { name: 'A window over the world', layout: 'window', motion: { accent: 'the window stays, its list slides to the other side' } } },
  chance: { 3: { name: 'In words' }, 4: { name: 'Two scales' } },
  compare: { 5: { name: 'Two columns', as: 'columns' }, 6: { name: 'What changes', as: 'change' } },
  world: .28,      // how dark the world is behind the window
  loop: { length: 15000, parts: [[0, 'A chest'], [3000, 'Coins: how many'], [5000, 'Your side'], [6400, 'Take all'], [7600, 'A dead man'], [10000, 'The pocket of a living man'], [12000, 'The question before each attempt']], focus: { place: [[0, 5000]], chance: [[10300, 12000]], compare: [[1200, 3000]] } }
};
const PLACES = {
  chest: { partner: 'Iron-bound Chest', title: 'Search', theirs: 'What lies in it', list: [['bread'], ['dagger'], ['helmet'], ['gold', 145], ['gem-ring'], ['bandages', 2], ['wine'], ['note'], ['grenade'], ['staff'], ['kerosene'], ['compass'], ['book']] },
  body: { partner: 'Dead Highwayman', title: 'Search', theirs: 'What lies on him', list: [['gold', 23], ['bullets', 12], ['key'], ['shield'], ['hammer'], ['leather', 1, 'worn'], ['gloves', 1, 'worn']] },
  pocket: { partner: 'Mr. Pettibone', title: 'Pick a pocket', theirs: 'What can be taken', list: [['gold', 140, 0, 46, 31], ['bullets', 30, 0, 41, 35], ['watch', 1, 0, 28, 44], ['salve', 1, 0, 52, 24], ['gem-ring', 1, 'worn', 4, 88], ['note', 1, 0, 44, 38]] }
}, ORDER = Object.keys(PLACES);
// Beside the window the camera makes room for the hero and whom he searches. The picture of the ground is too small to move that far, so here the two stand elsewhere on it.
const WORLD = { x: 1405, y: 660, left: false, zoom: 1, view: [0, 0] }, BESIDE = { chest: ['chest', 1560, 640], body: ['body', 1560, 630], pocket: ['trader', 1530, 620] };
const beside = s => { const [id, x, y] = BESIDE[s.kind]; return { [id]: { x, y } }; };
const turnTo = (run, s, kind) => { const P = PLACES[kind]; Object.assign(s, { kind, side: 'theirs', theirs: P.list.map(([thing, count = 1, worn, chance, noticed], i) => ({ id: kind + i, thing, count, worn: !!worn, chance, noticed })) }); delete run.lists.theirs; run.focus('theirs ' + kind + '0', true); run.changed('side'); };
// The chance to plant a thing: the larger the harder.
const odds = (s, i, mine) => mine ? { chance: Math.max(3, 60 - 9 * things[i.thing].w * things[i.thing].h), noticed: Math.min(95, 20 + 8 * things[i.thing].w * things[i.thing].h) } : i, pocket = s => s.kind === 'pocket';

const X = PP.exchange({
  layout: c => T.place[c.place].layout, compare: c => T.compare[c.compare].as, behind: (ui, s) => { PP.ground.draw(ui, WORLD, beside(s)); ui.paint(c => { c.globalAlpha *= T.world; c.fillStyle = '#000'; c.fillRect(0, -60, 1920, 1200); }); },
  names: s => ({ ...PLACES[s.kind], mine: pocket(s) ? 'What you can plant' : 'What you carry', nothing: pocket(s) ? 'Nothing to take' : 'Nothing in it', noAll: pocket(s) }),
  list: s => s.theirs, word: (s, mine) => pocket(s) ? mine ? 'Try to plant' : 'Try to take' : mine ? 'Put in' : 'Take',
  right: (s, i, mine) => pocket(s) ? [(i.worn ? 'worn, ' : '') + odds(s, i, mine).chance + ' %', null] : i.worn ? ['worn', 'quiet'] : things[i.thing].broken ? ['broken', 'danger'] : ['', null],
  why: (s, i, mine) => !mine && !things[i.thing].stack && !s.bag.room(i.thing) ? 'no room' : null,
  answer: (s, i, mine) => mine ? [pocket(s) ? 'There is room for it there' : 'It can lie there', true] : things[i.thing].stack && s.bag.count(i.thing) ? ['It joins what you have', true] : s.bag.room(i.thing) ? ['There is room in your bag', true] : ['No free place in your bag is large enough', false],
  foot(ui, s, i, mine, x, y, w) {
    if (!pocket(s)) return 0; const from = y, o = odds(s, i, mine); if (ui.style.chance === '3') { y = ui.lines(`Chance: ${o.chance} %`, x, y, w, { size: 28, heavy: true }); return ui.lines(`To be noticed: ${o.noticed} %`, x, y, w) - from + 10; }
    for (const [word, v, role] of [['It works', o.chance, 'good'], ['You are noticed', o.noticed, 'danger']]) { const m = y + ui.line() / 2; ui.text(word, x, m, { role: 'quiet' }); ui.text(v + ' %', x + w, m, { align: 'right', heavy: true }); y += ui.line(); ui.bar(x, y, w, v / 100, role, 10); y += 18; } return y - from + 6;
  },
  read: (run, s, i) => X.take(run, s, i, true),
  act: (run, s, i, mine) => X.take(run, s, i, false, mine),
  more: (run, s, i, mine) => { const q = (things[i.thing].slots || [])[0]; return mine || pocket(s) || !q ? [] : [['Wear at once', things[i.thing].broken ? 'it is broken' : s.worn[q] ? 'for ' + things[s.worn[q]].name : '', () => { const was = s.worn[q]; if (was && !s.bag.add(was)) { run.tell(things[was].name + ' stays on: there is no room in your bag'); return; } s.worn[q] = i.thing; s.theirs.splice(s.theirs.indexOf(i), 1); run.tell(`You now wear ${things[i.thing].name}${was ? `. ${things[was].name} is back in your bag` : ''}`); }, !!things[i.thing].broken]]; },
  // Nobody is robbed of everything at once.
  all: ['Take all', (run, s) => { const had = s.theirs.length; s.theirs = s.theirs.filter(i => !s.bag.add(i.thing, i.count)); const left = s.theirs.map(i => things[i.thing].name); run.changed('side'); run.tell(left.length ? `You took ${had - left.length}. Left there: ${left.slice(0, 3).join(', ')}${left.length > 3 ? ` and ${left.length - 3} more` : ''}` : 'You took everything'); }],
  back: (run, s) => { run.leave(); if (!run.live) turnTo(run, s, ORDER[(ORDER.indexOf(s.kind) + 1) % 3]); }
});
// What is taken by the game's own rules: a pocket asks first, a bag without room refuses. read: what was taken is opened at once.
X.take = (run, s, i, read, mine = false) => {
    const t = things[i.thing], name = i.thing === 'gold' ? 'gold' : t.name, say = n => i.thing === 'gold' ? n + ' gold' : n > 1 ? `${name} (${n})` : name;
    if (pocket(s)) {
      const o = odds(s, i, mine), most = Math.min(i.count, i.thing === 'gold' ? 100 : t.stack ? 20 : 1);      // as the game has it
      PP.ask(run, s, { title: `${mine ? 'Try to plant' : 'Try to take'}: ${t.name}?`, text: `One attempt${most < i.count ? `, for ${most} of ${i.count}` : ''}.\nThe chance: ${o.chance} %\nTo be noticed: ${o.noticed} %\nIf it is noticed, it may come to a fight.`, yes: 'Try it', no: 'Better not',
        act: () => { const well = o.chance >= 40; if (well && read && run.live) { run.go('reading', { thing: i.thing, say: `Nobody noticed: you took ${say(most)}` }); return; } run.leave({ say: well ? `Nobody noticed: you ${mine ? 'planted' : 'took'} ${say(most)}` : `It did not work, and nobody noticed: ${name} stays ${mine ? 'with you' : 'there'}` }); if (!run.live) turnTo(run, s, 'chest'); } }); return;
    }
    X.many(run, s, i, null, mine ? 'Put in' : 'Take', n => {
      if (mine) { s.bag.take(i.id, n); const pile = t.stack && s.theirs.find(q => q.thing === i.thing); if (pile) pile.count += n; else s.theirs.push({ id: 'put' + s.made++, thing: i.thing, count: n }); X.fly(run, s, i, null); run.tell(`You put ${say(n)} in`); return; }
      const got = s.bag.add(i.thing, n); if (!got) { run.tell('No free place in your bag is large enough'); return; } X.fly(run, s, i, got); i.count -= n; if (!i.count) s.theirs.splice(s.theirs.indexOf(i), 1); if (read) run.read(i.thing, `You took ${say(n)}`); else run.tell(`You took ${say(n)}`);
    });
  };

PP.page({
  id: 'search', title: 'Searching and pockets', numbers: T, pictures: { shared: ['things', 'sums', 'world'] }, next: X.next,
  elements: [['place', 'Where it stands'], ['chance', 'The chance'], ['compare', 'Comparison']],
  first: 'theirs chest0',
  note: 'New against the game: the window over the world, with the camera making room for the two beside it (2), the two scales (4), the comparison by what changes (6). A held on a paper takes and reads it; View held is More, as it is everywhere.',
  steps: [[700, 'down'], [1200, 'down'], [1700, 'A'], [2600, 'up'], [3000, 'down'], [3400, 'A'], [3900, 'down'], [4300, 'left'], [4700, 'A'], [5300, 'RT'], [5900, 'right'], [6200, 'LT'], [6600, 'Y'], [7600, 'B'], [8200, 'down'], [8600, 'down'], [9000, 'down'], [10000, 'B'], [10600, 'down'], [10900, 'down'], [12000, 'A'], [13800, 'left'], [14300, 'A']],
  begin: () => ({ kind: 'chest', made: 0, side: 'theirs', mine: null, worn: { weapon: 'dagger', armour: 'suit', head: 'hat', feet: 'boots' }, theirs: PLACES.chest.list.map(([thing, count = 1], i) => ({ id: 'chest' + i, thing, count, worn: false })),
    bag: new PP.Bag([['rifle'], ['sword'], ['book'], ['newspaper'], ['gold', 360], ['bullets', 24], ['arrows', 30], ['salve'], ['salve'], ['salve'], ['scroll'], ['lockpicks'], ['necklace'], ['gears'], ['bow'], ['pouch'], ['camera'], ['lantern'], ['ring']]) }),
  enter: (run, word, s) => { if (word && PLACES[word.kind]) { while (run.layers.length > 1) run.layers.pop(); turnTo(run, s, word.kind); } },
  draw(ui, s) { ui.layer('page', () => X.draw(ui, s)); ui.boxes(s); },
  press: (run, b, s, again) => X.press(run, b, s, again), hold: X.hold, release: X.release
});
})();
