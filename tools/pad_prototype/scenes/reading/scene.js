/* The scene `reading`: a long text, from the bag, a chest, the ground or the world; closing it leads back to where the paper was. The sheet, its buttons and its steps are the game's of today (PadReadingPage): up and down three lines, one while held, left and right a page; new here: two pages side by side, and the look each kind of writing has in the original (kinds.js). Under X stands the picture the original has; here it is drawn by ourselves. The texts are made up. */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures;
const T = {
  sets: { chosen: { name: 'Chosen', sheet: '2', ground: '4' } },      // the owner's choice, 2027-01-02, in both themes
  sheet: { 1: { name: 'One sheet that scrolls', motion: { accent: 'the lines stand in the new place at once' } }, 2: { name: 'Two pages that turn', motion: { accent: 'on paper the page lifts, bends and goes over the spine in 600 ms; the next press lets it fall and turns the next one; on the plate the two pages slide in' } } },
  ground: { 3: { name: 'On the plate of the kit' }, 4: { name: 'On paper' } },
  one: { x: 460, y: 130, w: 1000, h: 820, side: 50, top: 106, text: 590 }, two: { x: 130, y: 84, w: 1660, h: 866, side: 64, top: 96, text: 646, gap: 90 }, size: 28, small: 20, close: [810, 300, 72],
  // On paper: the open book and one page of it that scrolls; near: from the spine, far: from the open side, head: the line of the name, top and foot: what stays free above and below the words.
  paper: { book: { x: 110, y: 42, w: 1700, h: 846 }, page: { x: 430, y: 42, w: 1060, h: 846 }, near: 60, far: 50, head: 52, top: 96, foot: 44, close: [810, 904, 300, 56] },
  loop: { length: 11000, parts: [[0, 'The beginning'], [2000, 'Line by line'], [4200, 'Page by page'], [7200, 'As the original shows it'], [9600, 'Closing it']], focus: { sheet: [[0, 2000]], ground: [[0, 2000]] } }
};
const K = window.PadReading, TEXTS = K.texts, BOOK = { body: 'book', head: 'title' };
/* Where the text stands now: `lines` in all, `fits` on a page; turned: it goes page by page and not line by line; pair: two pages are open. Gives back the words of the place, as 3 and 4 of 10. */
function measured(ui, s, lines, fits, turned, pair, width) {
  const step = pair ? 2 * fits : fits, key = width + ' ' + ui.size + ' ' + turned; if (s.width !== key) { s.top = s.lines > 1 ? Math.round(s.top / s.lines * lines) : 0; s.width = key; s.turns = []; }      // other letters: the place in the text stays
  s.lines = lines; s.shown = step; s.spread = pair; s.last = turned ? Math.floor((lines - 1) / step) * step : Math.max(0, lines - fits); if (turned) s.top -= s.top % step; s.top = Math.max(0, Math.min(s.top, s.last));
  const pages = Math.ceil(lines / (pair ? fits : step)), page = pair ? s.top / fits + 1 : s.top === s.last ? pages : Math.floor(s.top / step) + 1; s.turned = false; return pages < 2 ? '' : placed(page, pages, pair);
}
const placed = (page, pages, pair) => pair && page < pages ? `${page} and ${page + 1} of ${pages}` : `${page} of ${pages}`;
const prompts = (ui, s) => ui.prompts([['A', 'Close'], ['X', s.picture ? 'Text' : 'Picture'], ['B', 'Back'], ['LT', 'Page back', { off: s.top < 1 }], ['RT', 'Page on', { off: s.top >= s.last }]]);
// A book lies open, or one page of it scrolls; all else has the build it has in the original, whatever the style of the sheet. The picture of the original always has its pages.
function onPaper(ui, s) {
  const [name, text] = TEXTS[s.what], P = T.paper, turned = s.picture || ui.style.sheet === '2'; ui.world(.55);
  ui.layer('page', () => {
    const z = ui.size; if (s.picture) ui.size = 1; if (s.what !== 'book') loose(ui, s); else {
      const book = turned, G = book ? P.book : P.page, size = s.picture ? T.small : T.size, edge = PP.book.rim + PP.book.slot, wide = book ? G.w / 2 - edge : G.w - edge - PP.book.gutter, high = G.h - 2 * PP.book.rim, w = wide - P.near - P.far, room = high - P.top - P.foot, p = ui.line(size), fits = Math.floor(room / p);
      const L = turned ? K.paged(K.broken(ui, text, w, size, BOOK), fits) : K.broken(ui, text, w, size, BOOK), count = measured(ui, s, L.length, fits, turned, book, 'paper ' + w + ' ' + size), pages = Math.ceil(L.length / fits); s.turned = turned;
      // The head of a page: the name at the left, the place at the right; an open book has the first on its left page and the second on its right one.
      const body = (B, x, from, title, place) => { const r = place ? ui.wide(place, 26) + 30 : 0; if (title) ui.whole(title, x, B.y + P.head, w - r, { size: M.title, heavy: true, role: 'ink' }); if (place) ui.text(place, x + w, B.y + P.head, { size: 26, align: 'right', role: 'ink' }); K.written(ui, L.slice(from, from + fits), x, B.y + P.top, w, size, 'ink', BOOK); };
      if (!turned) { const B = ui.journal(G.x, G.y, G.w, G.h, s.last ? s.top / s.last : .5); body(B, B.x + P.near, s.top, name, count); if (s.last) ui.scroll(B.x + B.w - 26, B.y + P.top, room, s.top / L.length, fits / L.length); }
      else ui.turned(G.x, G.y, G.w, G.h, { page: s.top / s.shown, count: Math.ceil(L.length / s.shown), turns: s.turns, key: [s.what, s.picture].join(' '), face: (n, side, B) => side === 'left' ? body(B, B.x + P.far, n * s.shown, name, '') : body(B, B.x + P.near, n * s.shown + fits, '', pages < 2 ? '' : placed(2 * n + 1, pages, true)) });
    }
    ui.size = z; const [x, y, W, H] = P.close; ui.row('close', x, y, W, 'Close', { h: H, center: true, size: 26 }); prompts(ui, s);
  });
}
// A note, a newspaper, a telegram, a plaque: pages are counted one by one. A picture has none.
function loose(ui, s) {
  const G = K.numbers[s.what]; if (s.what === 'picture') { measured(ui, s, 1, 1, true, false, 'picture'); ui.paint(c => { c.shadowColor = 'rgba(0,0,0,.7)'; c.shadowBlur = 26; c.shadowOffsetY = 6; const i = ui.art.picture, k = i ? Math.min(G.w / i.width, G.h / i.height) : 0; if (i) c.drawImage(i, G.x + (G.w - i.width * k) / 2, G.y + (G.h - i.height * k) / 2, i.width * k, i.height * k); }); return; }
  const D = K[s.what](ui, TEXTS[s.what], s.picture ? T.small : 0); measured(ui, s, D.pages, 1, true, false, 'loose ' + s.what + s.picture); s.turned = true;
  ui.piled(G.x, G.y, G.w, G.h, { ...D, page: s.top, count: D.pages, turns: s.turns, key: [s.what, s.picture].join(' ') });
}

PP.page({
  id: 'reading', title: 'Reading', numbers: T, elements: [['sheet', 'The sheet'], ['ground', 'The ground']], first: 'close', situations: K.names, pictures: { game: ['picture'] }, plain: K.plain,
  note: 'New against the game: two pages side by side (2), and paper (4), on which each kind of writing keeps the look it has in the original; Situation shows all seven. Under X the letters are as small as in the original\u2019s picture.',
  steps: [[2000, 'down'], [2600, 'down'], [3200, 'down'], [3800, 'up'], [4400, 'RT'], [5400, 'RT'], [6400, 'LT'], [7300, 'X'], [8600, 'X'], [9800, 'B']],
  begin: run => ({ what: run && run.choice && run.choice.situation || 'book', situation: null, top: 0, by: 1, picture: false, lines: 1, shown: 1, back: null, turns: [] }),
  // What is opened from elsewhere is its own situation.
  enter(run, w, s) { const what = w && TEXTS[w.thing] ? w.thing : 'book'; run.choice.situation = s.situation = what; Object.assign(s, { what: w && TEXTS[w.thing] ? w.thing : 'book', back: w && w.back || null, top: 0, width: '', picture: false, other: null, turns: [] }); if (w && w.say) run.tell(w.say); },
  draw(ui, s) {
    if (s.situation !== ui.style.situation) { const first = s.situation === null; s.situation = ui.style.situation; if (!first || !s.back) Object.assign(s, { what: s.situation, top: 0, width: '', lines: 1, picture: false, other: null, turns: [] }); }
    if (s.picture || ui.style.ground === '4') { onPaper(ui, s); return; }
    const [name, text] = TEXTS[s.what], spread = ui.style.sheet === '2', G = spread ? T.two : T.one; ui.world(.55);
    ui.layer('page', () => {
      ui.panel(G.x, G.y, G.w, G.h); const size = T.size, w = spread ? (G.w - 2 * G.side - G.gap) / 2 : G.w - 2 * G.side, p = ui.line(size), fits = Math.floor(G.text / p), L = spread ? K.paged(K.broken(ui, text, w, size), fits) : K.broken(ui, text, w, size);
      const count = measured(ui, s, L.length, fits, spread, spread, w + ' ' + size), r = count ? ui.wide(count, 26) + 30 : 0;
      ui.whole(name, G.x + G.side, G.y + 54, G.w - 2 * G.side - r, { size: M.title, heavy: true, role: 'title' }); if (count) ui.text(count, G.x + G.w - G.side, G.y + 54, { size: 26, align: 'right', role: 'quiet' });
      const column = (from, x) => K.written(ui, L.slice(from, from + fits), x, G.y + G.top, w, size, 'text');
      if (spread) { ui.slide('page', s.by, () => { column(s.top, G.x + G.side); column(s.top + fits, G.x + G.side + w + G.gap); }); ui.paint(c => { c.globalAlpha *= .6; c.fillStyle = ui.role('frame'); c.fillRect(G.x + G.w / 2 - .75, G.y + G.top, 1.5, G.text); }); }
      else { column(s.top, G.x + G.side); if (s.last) ui.scroll(G.x + G.w - 32, G.y + G.top, G.text, s.top / L.length, fits / L.length); }
      ui.row('close', T.close[0], G.y + G.h - T.close[2] - (spread ? 24 : 26), T.close[1], 'Close', { h: T.close[2], center: true, size: 26 }); prompts(ui, s);
    });
  },
  press(run, b, s, again) {
    const turn = by => { const to = Math.max(0, Math.min(s.last, s.top + by * s.shown)); if (to === s.top) return; if (s.turned) s.turns = PP.turn(s.turns, s.top / s.shown, by, run.now); s.top = to; s.by = by; run.changed('page'); }, line = { up: -1, down: 1 }[b], page = { left: -1, right: 1, LT: -1, RT: 1 }[b];
    if (line) { if (s.picture) return true; if (s.spread || s.turned) { if (!again) turn(line); } else s.top = Math.max(0, Math.min(s.last, s.top + line * (again ? 1 : 3))); return true; } if (page) { if (!again) turn(page); return true; } if (b === 'X') { const { top, width, lines } = s; Object.assign(s, s.other || { top: 0, width: '', lines: 1 }, { picture: !s.picture, turns: [], other: { top, width, lines } }); return true; }      // the text and the picture keep their own places
    if (b === 'A' || b === 'B') { if (!s.back || !run.go(s.back.page.id, { resume: s.back })) run.leave(); return true; } return false;
  }
});
})();
