/* What every scene shares: the list of scenes, the parts of the game's kit and where pictures come from. A scene calls PadPrototype.add once.
   No modules and no server: the page is opened by a double click. */
(() => {
'use strict';
const scenes = [], KIT = '../../assets/pad-kit/themes/', OWN = 'pictures/', GAME = '../../local/pad-prototype/art/';   // GAME: ignored by git, filled by ./arcanum pad-prototype

// The parts a scene stretches itself, in units of 1920 x 1080 (a picture of the kit has 2 pixels a unit). The same numbers as assets/pad-kit/parts.json; the checks hold the two equal.
const parts = { panel: { cut: 48, out: 12 }, plate: { cut: 12, out: 6 }, row: { cut: 9, out: 0 }, focus: { cut: 18, out: 9 } };

/* The kit's lamps on dark glass still burn warm; the owner chose a cool gas light for them (2027-01-01). Until the kit has it, the page lays this colour over the kit's own
   picture: over the glass and the light around it, not over the brass rim between `rim` and `glass` (x, y, width, height, cut corner; in pixels of the picture). */
const coolLight = { colour: '#70bae8', lamp: { rim: [8, 6, 32, 60, 7], glass: [12, 10, 24, 52, 5] }, long: { rim: [12, 12, 144, 24, 7], glass: [16, 16, 136, 16, 5] } };

const canvas = (w, h) => { const c = document.createElement('canvas'); c.width = w; c.height = h; return c; };
function cool(picture, { rim, glass }) {
  const c = canvas(picture.width, picture.height), x = c.getContext('2d'), eight = (p, [a, b, w, h, q]) => { p.moveTo(a + q, b); for (const [u, v] of [[a + w - q, b], [a + w, b + q], [a + w, b + h - q], [a + w - q, b + h], [a + q, b + h], [a, b + h - q], [a, b + q]]) p.lineTo(u, v); p.closePath(); };
  const p = new Path2D(); p.rect(0, 0, c.width, c.height); eight(p, rim); eight(p, glass);
  x.drawImage(picture, 0, 0); x.globalCompositeOperation = 'color'; x.fillStyle = coolLight.colour; x.fill(p, 'evenodd'); x.globalCompositeOperation = 'destination-in'; x.drawImage(picture, 0, 0); return c;
}

const load = src => new Promise((ok, no) => { const i = new Image(); i.onload = () => ok(i); i.onerror = () => no(new Error('The picture ' + src + ' is missing.')); i.src = src; });

/* All pictures of a scene by name: parts of the kit as `wood.plate`, our own and the game's by their plain names.
   Without the game's pictures, or with one of them missing, the scene draws simple ones itself: scene.plain() gives a canvas for every name in pictures.game. */
async function pictures(scene, plain) {
  const P = scene.pictures || {}, art = {}, own = [];
  for (const theme of ['wood', 'glass']) for (const n of P.kit || []) own.push(load(KIT + theme + '/' + n + '.png').then(i => art[theme + '.' + n] = theme === 'glass' && coolLight[n] ? cool(i, coolLight[n]) : i));
  for (const n of P.own || []) own.push(load(OWN + n + '.png').then(i => art[n] = i));
  await Promise.all(own);
  let missing = plain ? 'asked for' : null;
  if (!plain && P.game) await Promise.all(P.game.map(n => load(GAME + scene.id + '/' + n + '.png').then(i => art[n] = i))).catch(e => missing = e.message);
  if (P.game && missing) Object.assign(art, scene.plain());
  return { art, missing: P.game ? missing : null };
}

// A part of the kit stretched over a box: corners stay, sides and middle grow. `scale` is how large one unit of 1920 x 1080 is drawn.
function stretch(c, picture, part, x, y, w, h, scale = 1) {
  const { cut, out } = parts[part], s = cut * 2, d = cut * scale, o = out * scale, W = picture.width, H = picture.height;
  const a = [0, s, W - s, W], b = [0, s, H - s, H], u = [x - o, x - o + d, x + w + o - d, x + w + o], v = [y - o, y - o + d, y + h + o - d, y + h + o];
  for (let i = 0; i < 3; i++) for (let j = 0; j < 3; j++) c.drawImage(picture, a[i], b[j], a[i + 1] - a[i], b[j + 1] - b[j], u[i], v[j], u[i + 1] - u[i], v[j + 1] - v[j]);
}

window.PadPrototype = {
  scenes, parts, canvas, pictures, stretch,
  add(scene) {
    for (const k of ['id', 'title', 'numbers', 'elements', 'view', 'open']) if (!scene[k]) throw new Error(`A scene without ${k}`);
    if (scenes.some(s => s.id === scene.id)) throw new Error('Two scenes with the name ' + scene.id);
    if (scene.pictures && scene.pictures.game && !scene.plain) throw new Error(scene.id + ' needs simple pictures of its own for a computer without the game');
    scenes.push(scene);
  },
  // The colours of the page in the chosen theme, for a scene without a table of its own.
  colour: name => getComputedStyle(document.documentElement).getPropertyValue('--' + name).trim()
};
})();
