/* The scene `reading`: a long text, from the bag, a chest, the ground or the world; closing it leads back to where the paper was. The sheet, its buttons and its steps are the game's of today (PadReadingPage): up and down three lines, one while held, left and right a page; new here: two pages side by side, and paper. Under X stands the picture the original has; here it is drawn by ourselves. The texts are made up. */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures;
const T = {
  sets: { chosen: { name: 'Chosen', sheet: '2', ground: '4' } },      // the owner's choice, 2027-01-02, in both themes
  sheet: { 1: { name: 'One sheet that scrolls', motion: { accent: 'the lines stand in the new place at once' } }, 2: { name: 'Two pages that turn', motion: { accent: 'the next two pages slide in from their side in 120 ms' } } },
  ground: { 3: { name: 'On the plate of the kit' }, 4: { name: 'On paper' } },
  one: { x: 460, y: 130, w: 1000, h: 820, side: 50, top: 106, text: 590 }, two: { x: 130, y: 84, w: 1660, h: 866, side: 64, top: 96, text: 646, gap: 90 }, size: 28, small: 20, close: [810, 300, 72],
  loop: { length: 11000, parts: [[0, 'The beginning'], [2000, 'Line by line'], [4200, 'Page by page'], [7200, 'As the original shows it'], [9600, 'Closing it']], focus: { sheet: [[0, 2000]], ground: [[0, 2000]] } }
};
// The title is the name of the thing, so a paper is called alike wherever it is met.
const TEXTS = {
  book: 'THE SECOND LAMP\n\nThe harbour of Brinmouth has two lamps. One of them is on every map; the other is lit by whoever has a boat to bring in and no wish to be asked about it.\n\nI came there in the last week of autumn, with a crate that did not belong to me and a name that did not either. The master of the harbour looked at both and wrote down only the crate.\n\n\u201CYou will want a room,\u201D he said. \u201CTake the one above the tavern. The window looks at the quay, and the landlord does not.\u201D\n\nFor three nights I sat at that window. The first lamp turned, as it should, and the ships came in, as they should, and nobody in the whole town looked at the dark end of the quay. They did not look so carefully that on the third night I put on my coat and went there.\n\nTHE LEDGER\n\nThe ledger of the customs house has three columns. In the first stands the day, in the second the ship. In the third stands what it carried; and on some days the clerk, who had a beautiful hand, wrote there the word \u201Cnothing\u201D and beside it a sum.\n\nI have read many books. I have never read one that said so much in one word. Nothing, forty. Nothing, sixty-five. Nothing, and a sum so large that he had written it twice, as if he did not believe it himself.\n\nI asked him about it. He closed the book, wiped his pen and said that the window was draughty, and that the last man who asked had caught his death.\n\nTHE KEEPER\n\nThe keeper of Lock Nine is an old man with an old dog, and both of them are deaf on the side on which one stands. He opens the gates twice a day. \u201CThe water does not ask who is in the boat,\u201D he told me. \u201CWhy should I?\u201D\n\nBut he keeps a list. He showed it to me when the dog had decided that I was no customs man. Every boat that came at night, with its name, and where there was no name, with a small drawing of it. There were many drawings. He draws well.\n\nOn the last page was a boat I knew. I had come in it.\n\nWHAT I LEFT OUT\n\nSomebody will find this book, I suppose, in the drawer of the room above the tavern. If you are that somebody: the window does look at the quay. Put out your candle first. Count the lamps, and when there are three, go home by the other road and say that you have seen two.',
  note: 'Do not come to the house. Come to the quay when the lamp shows twice, and bring the ledger. If you see the captain, you have not seen me.\n\nBurn this. I know you will not.',
  newspaper: 'TOLL ON THE QUAY\n\nThe toll that is taken on the quay since the spring is NOT a toll of the town. The council knows of it and is thinking.\n\nLOST AND FOUND\n\nLost, one glove, left. Found, one glove, right. The owner may come to this office and bring the other hand.\n\nTHE WEATHER\n\nFog in the morning, and smoke from the works towards noon. Ships are asked to ring.',
  schematic: 'FOR THE WORKSHOP\n\nParts: fuel and a rag. Discipline: explosives.\n\nThe drawing that belongs here was cut out with care, and somebody has written beside the hole: \u201CAsk me first.\u201D\n\nA WARNING\n\nNot to be made near curtains, or near anybody you hope to see again.'
};
const head = t => t.length > 2 && t === t.toUpperCase() && /[A-Z]/.test(t);
// The text in lines of the width w; a heading is heavy and stands in the middle.
const broken = (ui, text, w, size) => text.split('\n').flatMap(p => p ? ui.wrap(p, w, size, head(p)).map(l => ({ text: l, head: head(p) })) : [{ text: '', head: false }]);
// For pages that turn: none begins with an empty line or ends with a heading.
const paged = (L, n) => { const out = [], empty = { text: '', head: false }; for (let i = 0; i < L.length; i++) { const at = out.length % n; if (!at && !L[i].text) continue; if (L[i].head && at > n - 4) while (out.length % n) out.push(empty); out.push(L[i]); } return out; };

PP.page({
  id: 'reading', title: 'Reading', numbers: T, elements: [['sheet', 'The sheet'], ['ground', 'The ground']], first: 'close',
  note: 'New against the game: two pages side by side (2), and paper (4). Under X the game shows the original\u2019s picture; here a sheet of our own stands for it.',
  steps: [[2000, 'down'], [2600, 'down'], [3200, 'down'], [3800, 'up'], [4400, 'RT'], [5400, 'RT'], [6400, 'LT'], [7300, 'X'], [8600, 'X'], [9800, 'B']],
  begin: () => ({ what: 'book', top: 0, by: 1, picture: false, lines: 1, shown: 1, back: null }),
  enter(run, w, s) { Object.assign(s, { what: w && TEXTS[w.thing] ? w.thing : 'book', back: w && w.back || null, top: 0, width: '', picture: false, other: null }); if (w && w.say) run.tell(w.say); },
  draw(ui, s) {
    const name = PP.things[s.what].name, text = TEXTS[s.what], spread = s.picture || ui.style.sheet === '2', paper = s.picture || ui.style.ground === '4', G = spread ? T.two : T.one; ui.world(.55);
    ui.layer('page', () => {
      if (paper) ui.paper(G.x, G.y, G.w, G.h); else ui.panel(G.x, G.y, G.w, G.h); const z = ui.size; if (s.picture) ui.size = 1; const size = s.picture ? T.small : T.size, w = spread ? (G.w - 2 * G.side - G.gap) / 2 : G.w - 2 * G.side, p = ui.line(size), fits = Math.floor(G.text / p), L = spread ? paged(broken(ui, text, w, size), fits) : broken(ui, text, w, size), step = spread ? 2 * fits : fits, role = paper ? 'ink' : 'text';
      if (s.width !== w + ' ' + ui.size + ' ' + size) { s.top = s.lines > 1 ? Math.round(s.top / s.lines * L.length) : 0; s.width = w + ' ' + ui.size + ' ' + size; }      // other letters: the place in the text stays
      s.lines = L.length; s.shown = step; s.spread = spread; s.last = spread ? Math.floor((L.length - 1) / step) * step : Math.max(0, L.length - fits); if (spread) s.top -= s.top % step; s.top = Math.max(0, Math.min(s.top, s.last));
      const pages = Math.ceil(L.length / (spread ? fits : step)), page = spread ? s.top / fits + 1 : s.top === s.last ? pages : Math.floor(s.top / step) + 1, count = pages < 2 ? '' : spread && page < pages ? `${page} and ${page + 1} of ${pages}` : `${page} of ${pages}`, r = count ? ui.wide(count, 26) + 30 : 0;
      ui.whole(name, G.x + G.side, G.y + 54, G.w - 2 * G.side - r, { size: M.title, heavy: true, role: paper ? 'ink' : 'title' }); if (count) ui.text(count, G.x + G.w - G.side, G.y + 54, { size: 26, align: 'right', role: paper ? 'ink' : 'quiet' });
      const column = (from, x) => L.slice(from, from + fits).forEach((l, i) => { if (l.text) ui.text(l.text, l.head ? x + w / 2 : x, G.y + G.top + p * (i + .5), { size, role, heavy: l.head, align: l.head ? 'center' : 'left' }); });
      if (spread) { ui.slide('page', s.by, () => { column(s.top, G.x + G.side); column(s.top + fits, G.x + G.side + w + G.gap); }); ui.paint(c => { const x = G.x + G.w / 2; if (paper) { const g = c.createLinearGradient(x - 46, 0, x + 46, 0); g.addColorStop(0, 'rgba(50,28,8,0)'); g.addColorStop(.5, 'rgba(50,28,8,.42)'); g.addColorStop(1, 'rgba(50,28,8,0)'); c.fillStyle = g; c.fillRect(x - 46, G.y, 92, G.h); } else { c.globalAlpha *= .6; c.fillStyle = ui.role('frame'); c.fillRect(x - .75, G.y + G.top, 1.5, G.text); } }); }
      else { column(s.top, G.x + G.side); if (s.last) ui.scroll(G.x + G.w - 32, G.y + G.top, G.text, s.top / L.length, fits / L.length); }
      ui.size = z; ui.row('close', T.close[0], G.y + G.h - T.close[2] - (spread ? 24 : 26), T.close[1], 'Close', { h: T.close[2], center: true, size: 26 });
      ui.prompts([['A', 'Close'], ['X', s.picture ? 'Text' : 'Picture'], ['B', 'Back'], ['LT', 'Page back', { off: s.top < 1 }], ['RT', 'Page on', { off: s.top >= s.last }]]);
    });
  },
  press(run, b, s, again) {
    const turn = by => { const to = Math.max(0, Math.min(s.last, s.top + by * s.shown)); if (to === s.top) return; s.top = to; s.by = by; run.changed('page'); }, line = { up: -1, down: 1 }[b], page = { left: -1, right: 1, LT: -1, RT: 1 }[b];
    if (line) { if (s.picture) return true; if (s.spread) { if (!again) turn(line); } else s.top = Math.max(0, Math.min(s.last, s.top + line * (again ? 1 : 3))); return true; } if (page) { if (!again) turn(page); return true; } if (b === 'X') { const { top, width, lines } = s; Object.assign(s, s.other || { top: 0, width: '', lines: 1 }, { picture: !s.picture, other: { top, width, lines } }); return true; }      // the text and the picture keep their own places
    if (b === 'A' || b === 'B') { if (!s.back || !run.go(s.back.page.id, { resume: s.back })) run.leave(); return true; } return false;
  }
});
})();
