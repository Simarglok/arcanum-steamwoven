/* The library, part 1: the list of scenes, the colours with their roles, where pictures come from. A scene calls PadPrototype.add or, for a page of the interface, PadPrototype.page.
   No modules and no server: the page is opened by a double click. */
(() => {
'use strict';
const scenes = [], KIT = '../../assets/pad-kit/themes/', PROPOSED = 'library/proposed/', GAME = '../../local/pad-prototype/art/';   // GAME: ignored by git, filled by ./arcanum pad-prototype

// Parts that the prototype tries before the kit has them, drawn by library/lamps.py and library/instruments.py: one that the kit takes over goes from here and from `proposed/`. They come before a part of the kit with the same name.
const proposed = ['lamp', 'bead.off', 'bead.left', 'bead.left.halo', 'bead.plan', 'bead.short', 'bead.short.halo', 'rod', 'rod.joint', 'rod.cross', 'rod.end', 'tube', 'tube.off', 'tube.halo',
  'dial', 'dial.needle', 'scale', 'scale.pointer', 'mark.heart', 'mark.cross', 'glass', 'glass.red', 'glass.plan', 'group.fight', 'group.thief', 'group.social', 'group.tech', 'sign.plain'];

// What a colour is for. The names on the right are those of `themes` in colours.js; a scene asks for the role and never writes a colour of its own for these.
const roles = {
  text: 'cream', quiet: 'dim', off: 'dull', title: 'cream', frame: 'brass', ground: 'shade',                                // words, numbers, headings and lists are cream and grey; frames are brass
  accent: 'gold', bright: 'lit', onFocus: 'onFocus', onDull: 'onDull',                                                         // only the focus, the chosen thing, the signs of buttons, the one who acts, the plan on the ground
  silver: 'silver',                                                                                                             // the two letters of an attribute
  well: 'well',                                                                                                                 // the ground under things that lie in cells
  danger: 'red', good: 'good', magick: 'magick', health: 'health', fatigue: 'fatigue', poison: 'poison', lamp: 'lamp', line: 'lampLine', left: 'left', taken: 'taken', missing: 'missing'      // what has a colour of its own in the game keeps it, in both themes
};

const canvas = (w, h) => { const c = document.createElement('canvas'); c.width = Math.max(1, Math.round(w)); c.height = Math.max(1, Math.round(h)); return c; };
const load = src => new Promise((ok, no) => { const i = new Image(); i.onload = () => ok(i); i.onerror = () => no(new Error('The picture ' + src + ' is missing.')); i.src = window.versioned(src); });
const loaded = new Map(), once = (key, f) => { if (!loaded.has(key)) loaded.set(key, f()); return loaded.get(key); };
const part = (theme, n) => once(theme + '.' + n, () => load(proposed.includes(n) ? PROPOSED + theme + '.' + n + '.png' : KIT + theme + '/' + n + '.png'));

/* All pictures of a scene by name: parts of the kit as `wood.plate` (a page gets the whole kit), our own from scenes/<id>/ and the game's by their plain names.
   Without the game's pictures, or with one of them missing, the scene draws all of them itself: scene.plain() gives a canvas for every name in pictures.game. */
async function pictures(scene, plain) {
  const P = scene.pictures || {}, art = {}, wait = [];
  for (const theme of ['wood', 'glass']) for (const n of P.kit || new Set([...Object.keys(window.PadPrototype.kit.parts), ...proposed])) wait.push(part(theme, n).then(i => art[theme + '.' + n] = i));
  for (const n of P.own || []) wait.push(once(scene.id + '/' + n, () => load('scenes/' + scene.id + '/' + n + '.png')).then(i => art[n] = i));
  await Promise.all(wait);
  // [folder, the name in `art`, the file]: the scene's own and those of a group that several scenes show, as `things/dagger`
  const all = [...(P.game || []).map(n => [scene.id, n, n]), ...(P.shared || []).flatMap(g => window.PadPrototype.shared[g].names.map(n => [g, g + '/' + n, n]))]; if (!all.length) return { art, missing: null };
  const game = plain ? [] : await Promise.allSettled(all.map(([folder, , n]) => once('game/' + folder + '/' + n, () => load(GAME + folder + '/' + n + '.png')))), bad = game.find(r => r.status === 'rejected');
  if (!plain && !bad) all.forEach(([, n], i) => art[n] = game[i].value);      // all of them or none, never a mixture
  else { if (P.game) Object.assign(art, scene.plain()); for (const g of P.shared || []) for (const [n, c] of Object.entries(once('plain/' + g, () => window.PadPrototype.shared[g].plain()))) art[g + '/' + n] = c; }
  return { art, missing: plain ? 'asked for' : bad ? bad.reason.message : null };
}

window.PadPrototype = {
  scenes, roles, proposed, canvas, pictures,
  shared: {},      // groups of pictures for several scenes: { names, plain() }, see things.js
  kit: null, themes: null, bars: null, points: null,      // kit.data.js and colours.js fill these
  add(scene) {
    for (const k of ['id', 'title', 'numbers', 'elements', 'view', 'open']) if (!scene[k]) throw new Error(`A scene without ${k}`);
    if (!/^[a-z][a-z-]*$/.test(scene.id)) throw new Error(scene.id + ' is no name of a scene');
    if (scenes.some(s => s.id === scene.id)) throw new Error('Two scenes with the name ' + scene.id);
    if (scene.pictures && scene.pictures.game && !scene.plain) throw new Error(scene.id + ' needs simple pictures of its own for a computer without the game');
    scenes.push(scene);
  },
  colour(theme, role) { const c = this.themes[theme][roles[role] || role]; if (!c) throw new Error('No colour for ' + role); return c; }
};
})();
