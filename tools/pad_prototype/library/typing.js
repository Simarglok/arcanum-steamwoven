/* The library, part 9: the letters of the pad, a layer over whatever asked for a text (the name of a save, a note on a map). Keys, places, capitals, both alphabets and the buttons are the game's of today (PadTypingPage); new here: texts that are ready to take.
   PP.type(run, s, { title, text, most, done, act(text), ready: [...] }) opens it; a scene draws ui.typing(s), and asks PP.typed first in its press and PP.typedHeld in its hold. */
(() => {
'use strict';
const PP = window.PadPrototype, U = PP.Ui.prototype, M = PP.measures;
const DIGITS = '1234567890-?', SETS = [['English', ['qwertyuiop()', 'asdfghjkl;:"', 'zxcvbnm,.!\'&']], ['\u0420\u0443\u0441\u0441\u043a\u0438\u0439', ['\u0439\u0446\u0443\u043a\u0435\u043d\u0433\u0448\u0449\u0437\u0445\u044a', '\u0444\u044b\u0432\u0430\u043f\u0440\u043e\u043b\u0434\u0436\u044d\u0451', '\u044f\u0447\u0441\u043c\u0438\u0442\u044c\u0431\u044e.,!']]], CASES = ['abc', 'Abc', 'ABC'];
const KEY = 88, GAP = 12, SIDE = 36, W = 12 * (KEY + GAP) - GAP + 2 * SIDE, X = (M.width - W) / 2;
const letter = (t, id) => { const [, r, c] = id.split(' ').map(Number), q = [DIGITS, ...SETS[t.set][1]][r][c]; return t.size ? q.toUpperCase() : q; };
PP.type = (run, s, t) => { s.typing = { text: '', most: 50, done: 'Done', set: 0, ready: [], ...t }; s.typing.size = s.typing.text ? 0 : 1; run.open('typing', 'key 2 5'); };
U.typing = function (s) {
  this.layer('typing', () => {
    const t = s.typing, extra = t.ready.length ? 76 : 0, y = 130 - extra * .7, full = t.text.length >= t.most, top = y + 210 + extra; this.panel(X, y, W, 734 + extra); this.whole(t.title, X + SIDE, y + 45, W - 2 * SIDE - 240, { size: M.title, heavy: true, role: 'title' }); this.text(`${t.text.length} of ${t.most}`, X + W - SIDE, y + 45, { size: 26, align: 'right', role: 'quiet' });
    this.plate(X + SIDE, y + 84, W - 2 * SIDE, 100); let say = t.text; while (say && this.wide(say, 30) > W - 2 * SIDE - 60) say = say.slice(1); const a = X + SIDE + 24; this.text((say === t.text ? '' : '\u2026') + say, a, y + 134, { size: 30 }); const end = a + this.wide((say === t.text ? '' : '\u2026') + say, 30) + 3; this.paint(c => { c.fillStyle = this.role('accent'); c.fillRect(end, y + 134 - 22 * this.size, 3, 44 * this.size); });
    const wide = (W - 2 * SIDE - GAP * (t.ready.length - 1)) / Math.max(1, t.ready.length); t.ready.forEach((q, i) => { const z = this.size; while (this.size > 1 && this.wide(q, 24, true) > wide - 40) this.size = Math.max(1, this.size - .05); this.row('ready ' + i, X + SIDE + i * (wide + GAP), y + 200, wide, q, { h: 60, center: true }); this.size = z; });
    const key = (id, r, c, n, label, off, size = 30) => { const w = n * (KEY + GAP) - GAP, z = this.size; while (this.size > 1 && this.wide(label, size, true) > w - 40) this.size = Math.max(1, this.size - .05); this.row(id, X + SIDE + c * (KEY + GAP), top + r * (KEY + GAP), w, label, { h: KEY, center: true, size, off }); this.size = z; };
    for (let r = 0; r < 4; r++) for (let c = 0; c < 12; c++) key(`key ${r} ${c}`, r, c, 1, letter(t, `key ${r} ${c}`), full);
    key('capitals', 4, 0, 2, CASES[t.size], false, 26); key('alphabet', 4, 2, 2, SETS[1 - t.set][0], false, 26); key('space', 4, 4, 4, 'Space', full, 26); key('delete', 4, 8, 2, 'Delete', !t.text, 26); key('done', 4, 10, 2, t.done, false, 26);
    const on = this.level.focus || ''; this.prompts([['A', /^key|^space/.test(on) ? 'Type' : 'Choose'], ['X', 'Delete', { off: !t.text, held: t.text ? this.held('X') : 0 }], ['Y', 'Space', { off: full }], ['B', 'Back'], ['RT', t.done]]);
  });
};
const put = (t, q) => { if (t.text.length >= t.most) return; t.text += q; if (t.size === 1 && /\p{L}/u.test(q)) t.size = 0; }, cut = (t, all) => { t.text = all ? '' : t.text.slice(0, -1); if (!t.text && !t.size) t.size = 1; };
PP.typed = (run, b, s) => {
  if (!run.is('typing')) return false; const t = s.typing, on = run.focused, what = b === 'A' ? on : { X: 'delete', Y: 'space', RT: 'done' }[b]; if (!what) return !/^(up|down|left|right|B)$/.test(b);
  if (what === 'done') { run.close(); t.act(t.text.trim()); } else if (what === 'delete') cut(t); else if (what === 'space') put(t, ' '); else if (what === 'capitals') t.size = (t.size + 1) % 3; else if (what === 'alphabet') t.set = 1 - t.set; else if (what.startsWith('ready')) { t.text = t.ready[+what.slice(6)]; t.size = 0; } else put(t, letter(t, what)); return true;
};
PP.typedHeld = (run, b, s) => { if (b === 'X' && run.is('typing')) { cut(s.typing, true); return true; } return false; };      // X held: all of it
})();
