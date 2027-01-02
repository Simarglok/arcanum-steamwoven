/* The scene `talk`: two people in the world, the line of the one who speaks and the answers. Order, buttons and rules are the game's (PadTalkPage): an answer alone ends a talk, B leads to the last one, no answer is taken for a moment after a new line, the right stick goes on in a long line, the world moves up so that nobody stands under the answers.
   The look is that of the parked ARC-GPAD-7032: the name and the line half clear over the head, the answers on one band. New here: line and answers together on the band (2), and what an answer leads to with what was asked already (4). All words are made up. */
(() => {
'use strict';
const PP = window.PadPrototype, M = PP.measures, clamp = (x, a, b) => Math.max(a, Math.min(b, x));
const T = {
  sets: {
    near: { name: 'Near the original', theme: 'wood', motion: 'full', line: '1', answers: '3', light: '5' },
    band: { name: 'All on one band', theme: 'glass', motion: 'full', line: '2', answers: '4', light: '5' }
  },
  line: { 1: { name: 'Over the head', motion: { accent: 'a new line comes up out of the ground under it, in 120 ms; it can be read from the first frame' } }, 2: { name: 'On the band, over the answers', motion: { accent: 'the same; the eye stays in one place' } } },
  answers: { 3: { name: 'The words alone', motion: { accent: 'the light slides to the next answer' } }, 4: { name: 'With what they lead to', motion: { accent: 'the same' } } },
  light: { 5: { name: 'By day' }, 6: { name: 'In bright snow' } },
  text: 26, low: 962, width: 1360, widest: 1728, row: 52, gap: 4, side: 18, wait: 250, widths: [800, 1120, 1440], name: 44, scroll: 14, view: [1010, 1.34], hero: [930, 600], man: [1050, 540],      // wait: no answer for so long after a new line; the option Answers Wait has 0, 250 and 500
  loop: { length: 16000, parts: [[0, 'The first line'], [3600, 'A short line'], [5600, 'A long one that scrolls'], [10200, 'B: to the last answer'], [12200, 'A bye']], focus: { line: [[300, 3400]], answers: [[300, 3400]], light: [[0, 3400]] } }
};
/* A line with its answers: [words, where it leads, what it does]. bye: ends the talk; trade: leads to his goods; off: cannot be given now */
const LINES = {
  first: ['Good day to you. You came down from the wreck, did you not? Half the town has been up there, and the other half waits for it to come home with something to sell.', [['I was on board. I am the only one who walked away from it.', 'wreck'], ['Who are you, and what do you do here?', 'who'], ['What do you have to sell?', 'first', 'trade'], ['My friend here will tell you that I can be trusted with a small advance on the next delivery.', 'first', 'off'], ['Good day to you.', 'end', 'bye']]],
  wreck: ['Then sit down.', [['Two men in robes were going through the dead. Do you know them?', 'robes'], ['I have been sitting. What do you have to sell?', 'first', 'trade'], ['Another time.', 'end', 'bye']]],
  robes: ['Robes? No. But a man asked for you at the inn last night, and he did not ask by name. He asked for \u201cwhoever walks down from that hill\u201d. He paid in new coins, he did not touch his soup, and when the girl came to take the bowl away he was gone without the door having moved. I have kept a shop for thirty years, and I have seen men leave without paying. I have never seen one pay and leave like that. If I were you I would not sleep in the front room, I would not say my name to the first who asks, and I would buy a good lock. I happen to have one. Take it as the advice of somebody who would like to see you again, with your purse, and in one piece.', [['What did he look like?', 'looks'], ['You would sell a lock to a man on the gallows.', 'looks'], ['I have another question.', 'first'], ['Thank you for the warning.', 'end', 'bye']]],
  looks: ['Grey. I could not tell you more. Grey coat, grey gloves, and a face one forgets while one looks at it.', [['I have another question.', 'first'], ['Show me that lock.', 'first', 'trade'], ['I have to go.', 'end', 'bye']]],
  who: ['Pettibone. I buy what people no longer want and sell it to those who do not know yet that they want it.', [['And what do I want?', 'wreck'], ['I have another question.', 'first'], ['Nothing, today.', 'end', 'bye']]]
};
const NAME = 'Mr. Pettibone', LEADS = { bye: 'ends the talk', trade: 'his goods', off: 'not now' };
// No answer for a moment after a new line, after the talk opens and after what lay over it closes: that press is often one of two.
const waits = (run, s) => run.now - Math.max(s.since, run.layers[0].opened) < T.wait;
// B leads to the last answer that can be given and ends the talk, else to the last that can be given.
const lastOf = L => { const open = L.filter(a => a.does !== 'off'); return open.findLast(a => a.does === 'bye') || open.at(-1); };
const answers = s => LINES[s.at][1].map(([words, to, does], i) => ({ id: `answer ${s.n}.${i}`, words, to, does, key: s.at + i }));

// How high the answers are, and where they begin. In focus they are written heavy, which is wider.
function places(ui, s) {
  const w = Math.min(T.width * ui.size, T.widest), x = (M.width - w) / 2, tail = a => ui.style.answers === '4' && LEADS[a.does] ? ui.wide(LEADS[a.does], 22) + 40 : 0, L = answers(s).map(a => { const lines = ui.wrap(a.words, w - 2 * T.side - tail(a), T.text, true); return { ...a, lines, h: Math.max(T.row, lines.length * ui.line(T.text) * .9 + 14) }; });
  let y = T.low - L.reduce((n, a) => n + a.h + T.gap, -T.gap); const top = y; for (const a of L) { a.y = y; y += a.h + T.gap; } return { L, x, w, top };
}
function talk(ui, s) {
  const two = ui.style.line === '2', { L, x, w, top } = places(ui, s), P = T.text, pitch = ui.line(P), fresh = ui.since('line', 120);
  // The world stands as high as it must for five short answers, whatever this line has, so it is still between two lines.
  const five = T.low - 5 * (Math.max(T.row, pitch * .9 + 14) + T.gap), need = two ? five - T.name * ui.size - 4 * pitch - 28 : five, k = T.view[1], lift = clamp(T.hero[1] + 24 / k - (need - 540) / k - 600, -140, 152), at = ui.ground([T.view[0], 600 + lift, k]), on = ([a, b]) => [at[0] + a * k, at[1] + b * k]; if (ui.style.light === '6') ui.paint(c => { c.globalCompositeOperation = 'screen'; c.fillStyle = '#aeb9c2'; c.fillRect(0, -60, M.width, 1200); });
  const [mx, my] = on(T.man), [hx, hy] = on(T.hero); ui.figure('man', mx, my, k); ui.figure('hero', hx, hy, k); const head = Math.min(my - 148 * k, hy - 130 * k);
  // what is said: as wide as its longest row, the narrowest of three shapes that stands over the heads
  const most = two ? 4 : Math.max(2, Math.floor((head - 40 - 30 - T.name * ui.size) / pitch)); let rows, W; for (const q of two ? [w / ui.size] : T.widths) { W = Math.min(q * ui.size, T.widest); rows = ui.wrap(LINES[s.at][0], W - (two ? 2 * T.side : 0), P); if (rows.length <= most) break; }
  const shown = Math.min(rows.length, most); s.most = Math.max(0, rows.length - shown); const first = Math.min(s.most, Math.floor(s.said)), part = rows.slice(first, first + shown), name = T.name * ui.size, high = name + shown * pitch + 10, wide = Math.ceil(Math.max(ui.wide(NAME, P, true), ...rows.map(l => ui.wide(l, P)))) + 2, seen = f => ui.paint(c => { c.globalAlpha *= .55 + .45 * fresh; if (fresh < 1) c.translate(0, (1 - fresh) * 8); f(); });
  const over = two ? high + 18 : 0, bed = top - over - 78; ui.part('band', -960, bed, 3840, 1500 - bed);
  s.stand = { feet: hy, words: two ? top - over : top };      // for the check: nobody stands under the words
  let left, y; if (two) { left = x + T.side; y = top - over; } else { left = clamp(mx - wide / 2, 60, M.width - 60 - wide); y = Math.max(40, head - 30 - high); ui.part('speech', left - 60, y - 32, wide + 120, high + 62); }
  const say = () => { if (two) { ui.text(NAME, left, y + name / 2, { size: P, heavy: true, role: 'accent' }); part.forEach((l, i) => ui.text(l, left, y + name + pitch * (i + .5), { size: P })); } else { ui.text(NAME, left + wide / 2, y + name / 2, { size: P, heavy: true, role: 'accent', align: 'center' }); part.forEach((l, i) => ui.text(l, left + wide / 2, y + name + pitch * (i + .5), { size: P, align: 'center' })); } }; if (ui.dry) say(); else seen(say);
  if (s.most) { const bx = two ? x + w + 12 : left + wide + 16; ui.scroll(bx, y + name, shown * pitch, first / rows.length, shown / rows.length); } if (two) ui.rule(x + T.side, top - 10, w - 2 * T.side);
  for (const a of L) {
    const off = a.does === 'off', { on: here, top: hand } = ui.place(a.id, x, a.y, w, a.h, { off, list: 'answers' }), chosen = here && hand, four = ui.style.answers === '4', asked = four && s.asked.includes(a.key); if (chosen) { if (off) ui.dress('answer.focus.grey', x, a.y, w, a.h); else ui.focusAt(x, a.y, w, a.h, 'answer.focus'); }
    const role = off ? 'off' : chosen ? 'bright' : asked ? 'quiet' : 'text', lines = chosen ? a.lines : a.lines; lines.forEach((l, i) => ui.text(l, x + T.side, a.y + a.h / 2 + (i - (lines.length - 1) / 2) * pitch * .9, { size: P, role, heavy: chosen })); if (four && LEADS[a.does]) ui.text(LEADS[a.does], x + w - T.side, a.y + a.h / 2, { size: 22, role: off ? 'off' : 'quiet', align: 'right' });
  }
}

PP.page({
  id: 'talk', title: 'Talk', numbers: T, pictures: { shared: ['world'] }, elements: [['line', 'What is said'], ['answers', 'Answers'], ['light', 'The light']],
  note: 'New against the game: the speaker\u2019s name and the half clear grounds (1, 3); line and answers on one band (2); what an answer leads to, and what was asked already is quieter (4). By day and in snow is no look, but a test of the ground under the words.',
  steps: [[900, 'down'], [1500, 'down'], [2100, 'down'], [2700, 'up'], [3100, 'up'], [3300, 'up'], [3600, 'A'], [4800, 'down'], [5200, 'up'], [5600, 'A'], [6800, { right: [0, 1] }, 1200], [8800, { right: [0, -1] }, 700], [10200, 'B'], [11200, 'up'], [11800, 'A'], [13000, 'down'], [14200, 'B'], [15000, 'A']],
  help: 'Arrows or left stick: the answers. <b>Enter A</b> gives one, <b>Esc B</b> leads to the last. <b>I K</b> or the right stick: on in a long line. <b>M Menu</b>, <b>F</b> full screen.',
  begin: () => ({ at: 'first', n: 1, asked: [], said: 0, most: 0, since: -1e9 }),
  enter(run, word, s) { if (word && word.talk) Object.assign(s, word.talk, { since: run.now }); },
  draw(ui, s) {
    ui.layer('page', () => { talk(ui, s); if (!ui.run.is('page')) return; const a = answers(s).find(q => q.id === ui.level.focus), wait = waits(ui.run, s), last = lastOf(answers(s)); ui.prompts([...(s.most ? [['RS', 'Read on']] : []), ['A', 'Answer', { off: wait || !a || a.does === 'off' }], ['B', 'To the last answer', { off: a && a.id === last.id }], ['Menu', 'Menu']]); });
  },
  press(run, b, s) {
    if (/^(up|down|left|right)$/.test(b)) return false; const L = answers(s), a = L.find(q => q.id === run.focused), last = lastOf(L);
    if (b === 'B') { run.focus(last.id); return true; } if (b === 'Menu') { const talk = { at: s.at, n: s.n, asked: s.asked }; if (!run.go('system', { from: 'talk', talk })) run.tell('To the menu'); return true; } if (b !== 'A' || !a || waits(run, s)) return true;
    if (a.does === 'off') { run.tell('This cannot be said now'); return true; } if (!s.asked.includes(a.key)) s.asked = [...s.asked, a.key];
    if (a.does === 'trade' && run.go('trade')) return true; if (a.does === 'trade') run.tell('He shows what he has'); if (a.does === 'bye') { if (run.live) { run.leave({ say: 'Mr. Pettibone nods and turns away' }); return true; } run.tell('The talk is over'); a.to = 'first'; }
    Object.assign(s, { at: a.to, n: s.n + 1, said: 0, since: run.now }); run.top.focus = `answer ${s.n}.0`; run.top.from = null; run.changed('line'); return true;
  },
  sticks(run, { right }, ms, s) { if (Math.abs(right[1]) <= .25 || !s.most) return false; s.said = clamp(s.said + right[1] * T.scroll * ms / 1000, 0, s.most + .99); return false; }
});
})();
