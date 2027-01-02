/* The scene `fight` of the prototype: every number of the marks of a fight, and nothing else. No logic here. What all scenes share (the colours) stands in library/colours.js.
   The prototype draws from this table alone; the game's code takes the same names and values.

   Units    1 unit = 1 pixel at 1280 x 800, 1.5 pixels at 1920 x 1080. A cell of the ground is 80 x 40 units.
   Times    milliseconds. Opacity 0..1. Angles in radians.
   Colours  a name is looked up in themes[theme]; a value with # is the same in both themes.
   Shapes   SVG path data in units; y grows downwards; 0,0 is the point the mark is put at.
   Motion   enter: the line opens. change: another cell, foe or part while it is open. exit: it closes and nothing opens in its place.
            Geometry, price, chance and warning are whole on the first frame; only the accent named in `accent` takes the time. */
window.FIGHT_MARKS = {
  round: 7,                        // of the prototype; the line of a choice means the same in every round, but a bare 37 is 37b since round 4

  cell: { width: 80, height: 40 },

  themes: PadPrototype.themes,     // library/colours.js: the same for every scene

  words: { heal: '#a9e6d9', harm: '#ffad80', clear: '#c3edd7', blocked: '#ffa67e', danger: '#ffbc8f', short: '#ffac80' },

  motion: {
    modes: ['full', 'calm', 'off'],
    accentFrom: 0.5,             // opacity an accent starts from, so the first frame can be read
    calm: { enter: 60, exit: 40, from: 0.6 },   // one change of brightness, nothing moves
    restartGap: 160,             // a change sooner than this after the last one starts no new accent: the running one goes on at the new place
    flash: '#ffffff', glow: 'glow',   // colours of an accent
    easing: { out: [0.25, 0.46, 0.45, 0.94], linear: [0, 0, 1, 1] }   // cubic-bezier; out for everything that grows or settles, linear for what runs along a line
  },

  // How a finish of the older styles (reach 1 2, way 1 3 5 6, area 1) lies in the ground. The wear picture is fixed to the world.
  finishes: {
    a: { name: 'see-through', shadow: 0.50, mark: 0.55, overlay: 0, blur: 2.2 },
    b: { name: 'worn', shadow: 0.38, mark: 0.50, overlay: 2, blur: 2.2, wear: { picture: 'wear.png', units: 256 } },   // overlay: how many times the mark is laid on with the blend mode "overlay"
    c: { name: 'broken', shadow: 0.42, mark: 0.68, overlay: 0, blur: 2.2 }
  },

  reach: {
    1: {
      name: 'Border and two belts', finishes: true,
      motion: { enter: 110, change: 60, exit: 70, easing: 'out', accent: 'the border gains contrast; on a change only the new edges' },
      allFill: 0.035, nearFill: 0.09, nearFillWorn: 0.36, nearBlendWorn: 'soft-light', fill: 'belt',
      border: 'gold', borderShadow: 'shade', borderShadowExtra: 3, leastWidth: 1.6, brokenWidth: 0.8, brokenDash: [11, 11.36], brokenDashStart: -5.6,
      inner: 'gold', innerWidth: 1.6, innerDash: [5, 6], innerOpacity: 0.7, innerDashBroken: [3, 5], changeExtra: 1
    },
    2: {
      name: 'Studs', finishes: true,
      motion: { enter: 90, change: 50, exit: 60, easing: 'linear', accent: 'a glint runs from the hero outwards; on a change only new studs' },
      flat: 0.52, near: { radius: 5.6, shadow: 7.5, colour: 'gold' }, far: { radius: 3.1, shadow: 4.6, colour: 'dull' },
      brokenNear: { armX: 6, armY: 3.4, width: 1.5 }, brokenFar: { radius: 2.3 },
      glint: { colour: 'lit', width: 0.3 }
    },
    21: {
      name: 'Lantern slide',
      motion: { enter: 120, change: 60, exit: 70, easing: 'out', accent: 'the light opens from the hero; on a change only new cells' },
      near: { light: 'tint', blend: 'screen', warmth: 'gold', warmthOpacity: 0.10, warmthX: 32, warmthY: 14 },
      far: { dark: '#080904', darkOpacity: 0.40, line: 'tint', lineWidth: 1.22, lineOpacity: 0.58, lineStep: 4 },
      openFrom: 0.5, openRadius: 700, farFrom: 0.7, changeLight: 0.22, quietEdge: { colour: 'tint', width: 1.0, opacity: 0.22 }
    },
    22: {
      name: 'Cut brass',
      motion: { enter: 100, change: 50, exit: 60, easing: 'out', accent: 'the teeth grow out of the edge; on a change only new joints' },
      // one edge of a cell, its lower right one; the other three are mirrored
      outer: { shape: 'M0 20Q11 19 20 10Q30 10 40 0', shadow: '#100c06', shadowWidth: 3, shadowOpacity: 0.7, wood: '#dfb277', glass: '#9ebcd1', width: 1.45, opacity: 0.87 },
      near: { shape: 'M0 20L10 15L8 10L17 11.5L26 7L24 2L33 3.5L40 0', line: 'M0 20L40 0', teeth: 'M10 15L8 10L17 11.5ZM26 7L24 2L33 3.5Z', shadow: '#100901', shadowWidth: 4, shadowOpacity: 0.7, colour: 'gold', width: 2, opacity: 0.95, teethColour: 'lit', teethOpacity: 0.68, growFrom: 0.25 }   // teethOpacity: while a way is shown
    }
  },

  way: {
    request: { size: 24, shadow: 'ink', shadowWidth: 3.4, colour: 'lit', width: 2.2, opacity: 0.95, clearOfEdge: 10 },   // the cell asked for beyond the points
    stop: {                                                                                           // the hero's last cell in 23 and 24
      shape: 'M-26 1Q-17 12 0 12Q17 12 26 1L16 3L20 5Q10 9 0 8Q-12 8 -20 5L-16 3Z', shadow: 'ink', shadowWidth: 3, shadowOpacity: 0.83, colour: 'lit',
      bead: 6, beadAt: 11, beadColour: 'gold', scale: 0.84, scaleShort: 1
    },
    1: {
      name: 'Strip with studs', finishes: true,
      motion: { enter: 150, change: 60, exit: 60, easing: 'linear', accent: 'a glint runs to the finish; on a change the last stud shines' },
      shadowWidth: 8, widthExtra: 1, brokenDash: [9, 8], stud: 5, studBroken: 4.2, flat: 0.52,
      disc: { shadow: 24, rx: 20, ry: 10.4, width: 2.6, bead: 6, brokenDash: [7, 5], changeScale: 1.5 },   // also the end of way 3
      unpaid: { colour: 'ash', width: 2.2, dash: [4, 7], shadow: 2.4, shadowOpacity: 0.6 }, glint: { colour: 'lit', length: 34, width: 2.4, opacity: 0.95 }
    },
    3: {
      name: 'Footprints', finishes: true,
      motion: { enter: 160, change: 60, exit: 60, easing: 'out', accent: 'the feet press one after the other; on a change the last pair' },
      sole: 'M-9 0a4 3.6 0 0 1 7 -2.6q5 -3.6 10 -1.6a4.6 4.4 0 0 1 0 8.4q-5 2 -10 -1.6a4 3.6 0 0 1 -7 -2.6z',
      step: 19, first: 12, aside: 6, asideFlat: 0.7, scaleX: 0.92, scaleY: 0.7, shadowWidth: 4, brokenWidth: 1.8, pressFrom: 1.28, discShadow: 22, discShadowOpacity: 0.6, flat: 0.52,
      unpaid: { colour: 'ash', width: 1.5, first: 16, shadow: 2.4, shadowOpacity: 0.6 }
    },
    5: {
      name: 'Cells with the points', finishes: true,
      motion: { enter: 80, change: 50, exit: 50, easing: 'out', accent: 'the edges come up; on a change the last one; numbers at once' },
      shadowSize: 0.66, size: 0.60, lastSize: 0.80, fill: 0.13, lastFill: 0.35, width: 1.4, lastWidth: 2.4, brokenDash: [6, 5],
      number: 16, lastNumber: 18, numberShadow: 3, numberShadowOpacity: 0.6, numberOpacity: 1.0, numberDown: 1, changeExtra: 1.4,
      unpaid: { size: 0.56, colour: 'ash', width: 1.7, dash: [3, 5], shadow: 2.4, shadowOpacity: 0.6 }
    },
    6: {
      name: 'Route of an old map', finishes: true,
      motion: { enter: 130, change: 60, exit: 60, easing: 'out', accent: 'the ink darkens; on a change the last dash' },
      shadowWidth: 7, width: 3.2, dash: [14, 10], brokenWidth: 2.7, brokenDash: [7, 7],
      cross: { x: 18, y: 9, width: 4, brokenWidth: 3, shadowWidth: 9 }, unpaid: { colour: 'ash', width: 2.2, dash: [4, 7], shadow: 2.4, shadowOpacity: 0.6 }
    },
    23: {
      name: 'Afterimages',
      motion: { enter: 160, change: 70, exit: 70, easing: 'out', accent: 'the echoes come up along the way; on a change the new ones' },
      every: 2, firstOpacity: 0.30, lastOpacity: 0.88, body: 0.86, sprite: 0.44, top: 'lit', middle: 'tint', middleAt: 0.45, bottom: 'ink',
      hatch: { step: 3.7, width: 0.65, colour: 'lit', opacity: 0.51 }, outline: { width: 0.8, colour: 'lit', opacity: 0.85 }, hollow: { width: 1.2, colour: 'lit', opacity: 0.72 },
      keepFromLiving: 1            // no echo this many cells or nearer to another living body, the stop excepted
    },
    24: {
      name: 'Escapement',
      motion: { enter: 140, change: 50, exit: 50, easing: 'linear', accent: 'light slides along the scale; on a change the last long tick' },
      every: 10, flat: 0.81, tick: 3.4, pointTick: 7, shadowWidth: 4, shadowOpacity: 0.67, width: 1.9, pointWidth: 2.8, colour: 'gold', pointColour: 'lit', opacity: 0.85,
      unpaid: { colour: 'ash', opacity: 0.6 }, bar: { half: 13, shadowWidth: 7, width: 4, colour: 'red', glint: 'lit', glintWidth: 1.4, glintAside: -3, glintShorter: 4 }, glint: { length: 46, colour: '#ffffff', opacity: 0.9 }
    }
  },

  target: {
    25: {
      name: 'Foil print',
      motion: { enter: 150, change: 80, exit: 50, easing: 'linear', accent: 'a gleam crosses the figure inside its own outline' },
      wash: 'tint', washOpacity: 0.16, hatch: { step: 4.5, width: 1.15, colour: 'lit', opacity: 0.40 },
      sheen: { colour: 'lit', beast: 0.35, stops: [[0, 0], [0.32, 0.07], [0.48, 0.28], [0.52, 0.22], [0.64, 0.13], [1, 0]] }, gleam: { colour: '#ffffff', opacity: 0.85, width: 0.30 }
    },
    26: {
      name: 'Burnt shadow',
      motion: { enter: 120, change: 90, exit: 70, easing: 'out', accent: 'the shadow runs out from the foot; on a change only its edge glows' },
      man: { lean: 0.72, flat: -0.27 }, beast: { lean: 0.54, flat: -0.64 }, lengthFrom: 0.55,
      burn: '#100906', burnOpacity: 0.85, edge: 'red', edgeWidth: 2.2, edgeOpacity: 0.95, hatch: { step: 4.2, width: 1.5, opacity: 0.6 }, clearFoot: { rx: 17, ry: 12.8, from: 0.45 }, clearFootBeast: { rx: 9, ry: 6, from: 0.45 }   // lean is mirrored when something stands at the left
    },
    27: {
      name: 'Tintype',
      motion: { enter: 100, change: 60, exit: 50, easing: 'out', accent: 'the small picture develops; on a change its light' },
      brighter: 0.35, picture: { width: 50, boxWidth: 42, boxHeight: 48 }, light: '#8a8680', lightX: 26, lightY: 34, lightOpacity: 0.7, changeLight: 0.4, back: '#dcd8d0', backOpacity: 1.0, sprite: 0.63, developFrom: 0.35
    },
    28: {
      name: 'Darkroom',
      motion: { enter: 120, change: 70, exit: 80, easing: 'out', accent: 'the ground darkens; on a change the old ground is back at once' },
      dark: '#040a0d', outer: 0.91, inner: 0.76, innerColour: '#110c07', man: { rx: 148, ry: 118, innerX: 86, innerY: 80, up: 43 }, beast: { rx: 130, ry: 104, innerX: 76, innerY: 70, up: 12 },
      overMarks: 0.40,             // what is left of the darkness over leaves and over the marks of the ground
      brighter: 0.58, darkFrom: 0.45
    },
    29: {
      name: 'Duelling blade',
      motion: { enter: 90, change: 90, exit: 50, easing: 'out', accent: 'the blade comes out of the plate' },
      enterBy: 5, changeBy: 4, length: 64, scale: 1.05, angle: 0.48, tip: { man: [16, -5], beast: [10, -6] }, plateGap: 8,
      blade: { edge: 'M0 0L11 -3.6L45 -3L45 3L11 3.6Z', upper: 'M0 0L11 -3.6L45 -3L45 0Z', groove: [11, 40], guard: 'M41 -9Q49 -5 47 0Q49 5 41 9L42 5L44 0L42 -5Z', stone: 'red', stoneDark: '#5c260e',
        wood: { dark: '#1a0e07', steel: '#cca964', light: '#fff2c7', groove: '#69401a', gripDark: '#221308', grip: '#b27c39', wire: '#4b2611', guard: 'gold', guardDark: '#271406', pommel: 'brass', shine: 'cream' },
        glass: { dark: '#071015', steel: '#a2bccc', light: '#eef8ff', groove: '#3d5a6c', gripDark: '#0a161d', grip: '#3f6a84', wire: '#16303f', guard: 'gold', guardDark: '#0a1b25', pommel: 'tint', shine: 'lit' } },
      inPlate: { scale: 0.62 }     // no free side: the blade lies in the plate
    },
    portraitInAction: true,        // 27 keeps its picture in the plate of a spell or a shot
    underAction: { 25: 0.5, 26: 0.5, 27: 1, 28: 0.5, 29: 0 },   // strength while a spell or a shot aims at the same creature
    underArea: { 25: 0.4, 26: 0.4, 27: 0.4, 28: 0, 29: 0 }        // ... while it stands in the middle of an area
  },

  area: {
    radius: 2.3,                   // cells
    flight: { from: { right: 18, left: -10, up: 52 }, steep: 60, steepLess: 40, highest: -70 },   // a throw under `steep` units aside rises less
    warning: { above: 14, glow: '#461306', glowRadius: 29, glowOpacity: 0.87,
      triangle: 'M0 -15L15 11H-15Z', triangleColour: 'red', signDark: '#2a0a03', outline: 4, strokeWidth: 3, dot: 1.7, shieldDark: '#130b07', shieldRim: 2.4, inPlate: 0.72,
      shield: 'M-11 -10Q-4 -9 0 -13Q6 -9 11 -10L10 1Q9 10 0 15Q-9 10 -10 1Z', shieldFill: '#5e1e0e', crack: 'M-6 -13L3 -3L-1 -2L6 12L-6 -2L-2 -4Z', crackColour: '#ffe69e', shieldScale: 0.94 },
    1: {
      name: 'Field of cells', finishes: true, sign: 'triangle',
      motion: { enter: 100, change: 50, exit: 60, easing: 'out', accent: 'the edges come up; on a change only new ones' },
      idle: { every: 2400, run: 600, what: 'a dot runs along the flight' }, dot: { radius: 3.4, colour: 'lit', rim: 1.5, rimOpacity: 0.7 },
      fill: 0.18, leastWidth: 1.9, fillWorn: 0.45, blendWorn: 'soft-light', colour: 'ember', shadowExtra: 3, brokenWidth: 0.9, brokenDash: [11, 11.36], brokenDashStart: -5.6, innerWidth: 0.8, innerOpacity: 0.7, changeExtra: 0.6,
      middle: { size: 0.5, width: 1.8, colour: 'gold', opacity: 0.75, shadowExtra: 3, shadowOpacity: 0.5 }, arc: { lift: 98, shadowWidth: 5, shadowOpacity: 0.55, width: 2, dash: [9, 7], colour: 'gold', opacity: 0.75 }
    },
    30: {
      name: 'Powder burn', sign: 'triangle',
      motion: { enter: 120, change: 60, exit: 70, easing: 'out', accent: 'the middle flashes; on a change the new middle' },
      idle: { every: 2600, run: 600, what: 'one spark runs along the flight' }, spark: { scale: 0.7, colour: 'lit', glow: 24, glowOpacity: 0.7 },
      size: 39, fill: '#e74716', fillOpacity: 0.19, burn: '#772106', burnWidth: 10, burnOpacity: 0.54, rim: 'red', rimWidth: 3, rimOpacity: 0.5, coals: { picture: 'coals.png' },   // mirrored by the cell: x when u is odd, y when v is odd
      edgeDark: '#421306', edgeDarkWidth: 3, edgeDarkOpacity: 0.84, edge: '#ff8651', edgeWidth: 1.35, edgeOpacity: 0.9,
      middle: { glowX: 45, glowY: 24, glowOpacity: 0.93, shape: 'M0 -12L2 -3L8 -6L4 -1L15 0L4 2L8 7L2 4L0 12L-2 4L-8 7L-4 1L-15 0L-4 -2L-8 -6L-2 -3Z', dark: '#381403', darkWidth: 2.4, colour: '#ffe6a8', bead: 2.5, scale: 1.22, flashScale: 1.5, flashGlow: 0.5 },
      arc: { lift: 170, shadowWidth: 4, shadowOpacity: 0.77, width: 2.5, dash: [1, 6], colour: 'gold', opacity: 0.98 }
    },
    31: {
      name: 'Prism', sign: 'shield',
      motion: { enter: 140, change: 60, exit: 70, easing: 'out', accent: 'light runs over the facets; they turn to a new middle at once' },
      idle: { every: 2800, run: 650, what: 'three shards run along the flight' }, shard: { sizes: [3, 4.2, 5.4], apart: 0.07, colour: 'lit' },
      size: 38, turn: [15, 7], facets: [['#ff9261', 0.23], ['#ed4513', 0.18], ['#ed4513', 0.43], ['#ff9261', 0.32]], seam: '#531903', seamWidth: 1.35, seamOpacity: 0.8,
      lowLeft: ['#ff9863', 1, 0.71], lowRight: ['red', 1, 0.84], edge: 'red', edgeWidth: 2, edgeOpacity: 0.9, glint: 0.38, glintReach: 220, glintSharp: 3, glintOld: 0.35,   // the glint runs outwards from the middle; on a change weaker in cells that stay
      middle: { glowX: 33, glowY: 23, glowOpacity: 0.85, body: 'M-12 0L0 -19L12 0L0 8Z', light: 'M-12 0L0 -19L0 3Z', low: 'M-12 0L0 3L12 0L0 8Z', lowColour: '#ae330c', shadowWidth: 3, flash: 0.6 },
      arc: { lift: 170, shadowWidth: 3, shadowOpacity: 0.65, width: 1.4, colour: 'tint', opacity: 0.93 }
    }
  },

  spell: {
    signShadow: 2,
    friend: { colour: '#8fe3cf', sign: 'M-2 -8H2V-2H8V2H2V8H-2V2H-8V-2H-2Z', signColour: '#acffde' },
    foe: { colour: '#ff6a35', sign: 'M2 -11L-7 1L-1 1L-4 11L7 -3H1Z', signColour: '#ff9857' },
    32: {
      name: 'Living sigils',
      motion: { enter: 110, change: 60, exit: 60, easing: 'out', accent: 'fronds or thorns unfold from the foot; on a change their edges shine' },
      friend: { frond: 'M10 4Q35 -6 26 -26Q20 -42 32 -47Q42 -51 41 -40Q39 -34 34 -37', frondLength: 96, leaf: 'M5 7Q35 5 34 -19' },     // right half; the left is mirrored
      foe: { frond: 'M14 3L35 -3L28 -13L43 -18L32 -32L52 -26', frondLength: 90, leaf: 'M5 7L41 2L38 -7' },
      unfoldFrom: 0.45, shadowWidth: 4, shadowOpacity: 0.78, width: 2.05, leafWidth: 1.35, leafOpacity: 0.9, glowX: 26, glowY: 16, glowAt: 5, glowOpacity: 0.62, signAt: 6, signScale: 1.05
    },
    33: {
      name: 'Spell transfer',
      motion: { enter: 150, change: 70, exit: 60, easing: 'linear', accent: 'a run along the thread; on a change the sparks' },
      idle: { every: 2500, run: 500, what: 'one wave along the thread' }, wave: { length: 40, width: 3.4, colour: '#ffffff', opacity: 0.9 },
      thread: { shadowWidth: 3.7, shadowOpacity: 0.66, width: 1.5, opacity: 0.9, beads: [2, 7], beadWidth: 2.8, beadColour: 'lit', beadOpacity: 0.95 },
      friendBend: [0.33, 0.4], foeLift: 24, endAside: 6, endFriend: 0.5, endFoe: 0.62, changeGlow: 0.6, changeSign: 0.35, tintFriend: 0.26, tintFoe: 0.23, glow: 15, glowOpacity: 0.55,
      // places in the box of the figure: x from its middle in half widths, y from its foot in heights, size
      signs: [[-1.5, 0.84, 0.72], [1.35, 0.92, 0.6], [-1.15, 0.30, 0.66], [1.05, 0.52, 0.72]], signsFoe: [[-1.2, 0.20, 0.84], [1.25, 1.02, 0.84]],
      dust: [[-1.3, 0.55], [1.5, 0.70], [-0.9, 0.98], [1.2, 0.25], [-1.6, 0.16], [1.55, 0.12], [-1.05, 0.70], [0.95, 0.80], [1.35, 0.40], [-1.45, 0.42]], dustRadius: 1.1, dustOpacity: 0.7
    }
  },

  shot: {
    from: { right: 18, left: -10, up: 49 }, to: { man: [21, 43], beast: [16, 13] },
    shortRest: 18, shortBlockScale: 0.65, shortFlashScale: 1.15,   // less than shortRest units from the block to the target: a smaller sign, so it does not seem to hit
    34: {
      name: 'Ricochet',
      motion: { enter: 100, change: 50, exit: 50, easing: 'out', accent: 'the spark at the first thing in the way' },
      shadowWidth: 3.7, shadowOpacity: 0.8, width: 1.65, colour: 'lit', opacity: 0.95, rest: { dash: [2, 8], colour: 'red', width: 1.8, shadowOpacity: 0.7 },
      head: 'M0 0L-12 -5L-9 0L-12 5Z', headColour: 'gold', headShadow: 2, headFlash: 0.35, glow: '#4f1002', glowRadius: 26, glowOpacity: 0.9,
      spark: 'M-7 -12L-2 1L-10 9L3 5L7 12L8 0L15 -3L5 -5L2 -15L-2 -6Z', sparkColour: 'red', sparkShadow: 3, flashScale: 1.45, chips: { count: 5, from: [-13, -1], to: [-20, -2], stepFrom: [-2, -3], stepTo: [-4, -4], colour: 'gold', width: 1.4, opacity: 0.86 }
    },
    35: {
      name: 'Breech lock',
      motion: { enter: 90, change: 85, exit: 50, easing: 'out', accent: 'the two leaves of the lock close; on a change a glint' },
      every: 24, round: 'M-6 -2H2L6 0L2 2H-6Z', roundColour: 'gold', roundShadow: 2, roundLight: 'lit', roundLightLine: [-5, -1, 2, -1], roundLightWidth: 1, roundLightOpacity: 0.9, clearOfLock: 16, rest: { colour: '#ff9464', dark: '#140e0b', darkWidth: 4, half: 4, width: 1.4, opacity: 0.95 },
      left: 'M-9 -11L0 -6V6L-9 11Z', right: 'M9 -11L0 -6V6L9 11Z', colour: 'red', shadowWidth: 4, slit: 2.6, slitHalf: 4, openBy: 9, changeGlint: 0.8, glow: '#4f1002', glowRadius: 26, glowOpacity: 0.9
    }
  },

  order: {
    shown: 4,                      // plates or rows; who else waits stands behind them as a number, as in +8
    36: { name: 'Turn line', variants: { a: 'all pictured', b: 'first only' }, usual: 'a', motion: { enter: 100, change: 120, exit: 70, easing: 'out', accent: 'the line under the name lights; names and pictures at once, the plates behind them slide' },
      slide: 6, y: 20, height: 39, firstHeight: 56, gap: 5, text: 17.2, line: 2.2, lineAt: 47, textAt: 19, firstTextAt: 24, lineFrom: 0.35, pad: 11,
      picture: { size: 46, at: 5, gap: 9 }, small: { size: 28, at: 5.5, gap: 8, number: 12 } },
    37: { name: 'Dispatch board', variants: { a: 'all pictured', b: 'first only' }, usual: 'b', motion: { enter: 100, change: 100, exit: 60, easing: 'out', accent: 'the upper row lights; text and pictures at once, its ground rises' },
      rise: 4, x: 40, y: 20, width: 216, height: 150, text: 17, firstText: 19, rows: [30, 77, 103, 129], nameUp: 10, nowDown: 12, rule: 60, light: 'gold', lightOpacity: 0.16, lightFrom: 0.5,
      picture: { size: 46, at: 7, gap: 10 }, small: { size: 22, gap: 8 } }
  },

  // The picture of a fighter. A portrait of the game where there is one; else made from the fighter's own sprite, as 27 does: a light, a pale body, the sprite on it.
  faces: { ground: '#120b07', groundGlass: '#0a1418', light: '#8a8680', lightOpacity: 0.62, back: '#dcd8d0', backOpacity: 1.0, sprite: 0.84, brighter: 0.55, frame: 'brass', frameWidth: 1.2, litFrom: 1,
    cut: { man: [17, 3, 36], beast: [0, 3, 34], hero: [60, -2, 60] } },     // the square of the sprite that is shown: x, y, side, in units of the source

  // Ten lamps and a line under them. The way to the next level has eleven parts: a lamp for each full part, the line for the part that is filling; after the tenth lamp the line runs once more, to the new level.
  experience: {
    parts: 11, lamps: 10, x: 48, y: 695, step: 119, width: 113, height: 16,
    pictures: { off: 'tube.off', lit: 'tube', halo: 'tube.halo', room: 12 }, haloOpacity: 0.66, over: 1.0,      // room: units of light around the lamp in the picture of its halo; over: how much of a burning above 1 is added to the lamp
    // rows of the line: those of art 772, a light middle between orange edges
    line: { x: 50, y: 714.5, width: 1180, groove: '#070504', grooveWidth: 5, edge: 'brass', edgeWidth: 1, edgeOpacity: 0.55, rows: [['#db4e06', 3, 0], ['#ff6a06', 2, -0.5], ['#ffc87a', 1.1, 0]], glow: '#ff8c26' },
    // the current: two clots of light run along the line, a faint shine lies around it and at its end; while it grows its end shines and throws sparks, as in the game's living strip
    current: { every: 5000, room: 44, reach: 21, core: '#fff0d8', coreOpacity: 0.55, glowOpacity: 0.24, glowHeight: 6, rest: 0.05, growing: 0.14, tip: '#ffcc80', tipRadius: 7, tipGrows: 13, tipOpacity: 0.28, tipGrowsOpacity: 0.85, tipBeat: 0.06, tipEvery: 714,
      sparks: 6, sparkTime: 333, sparkFar: 19, sparkSize: 1.1, sparkColour: '#ffe6b3' },
    // a burning lamp trembles faintly and dips for a moment every twelve seconds, each at its own time
    flicker: { tremble: 0.022, turns: [71, 67, 13, 29], loop: 60000, dip: 0.16, dipEvery: 12000, dipWidth: 50, apart: 2900 },
    shortRun: 250, longRun: 1100,                // the time of the line over no length and over all of it, as in the game's strip; for an award that wins one lamp or none
    extraRun: 180, batchLimit: 1200,             // several lamps by one award: a run for each, every one after the first takes extraRun, all together at most batchLimit; what does not fit is shown as one number and the run of the last lamp
    strike: { time: 1600, catches: 1200, power: 0.5, over: 0.16, blinks: [[0, 70, 0.55], [220, 50, 0.35], [500, 120, 0.95], [780, 60, 0.45], [980, 160, 1.1]] },   // a new lamp from the moment its own line is full: blinks [begins, dies in, how bright], then it catches; power: 1 dims to dark between them, 0.5 to a half
    spark: { time: 320, radius: 16, opacity: 0.55, sparks: 9, flies: 700, far: [6, 24], falls: 27 },      // at the right end, when the line is full
    levelNote: { time: 2600, fade: 250, x: 40, over: 6, height: 32, word: 'New level', award: 'Experience', between: '    \u00b7    ' },
    gain: { press: 40, big: 280, blow: 25, worth: 10 }, begin: { level: 12, progress: 480 }          // progress in thousandths of the way to the next level; worth: points of experience for one of them, made up
  },

  // Health and fatigue: a name, a small number and a bar on a plate of its own, as in the HUD of the game; they never move, in a fight the points stand beside them, `beside` units to the right and as high as both. The colours are the rows of the bars of the original (arts 463 to 466), the same in both themes.
  vitals: { x: 40, y: 634, width: 256, beside: 5, height: 26, gap: 4, pad: 12, text: 15, number: 14, textAt: 9.5, bar: { at: 17.5, side: 8, height: 5, edge: 'brass', edgeWidth: 0.8, edgeOpacity: 0.6 },
    health: { name: 'Health', now: PadPrototype.hero.health.now, full: PadPrototype.hero.health.most, ...PadPrototype.bars.health },
    fatigue: { name: 'Fatigue', now: PadPrototype.hero.fatigue.now, full: PadPrototype.hero.fatigue.most, ...PadPrototype.bars.fatigue } },

  // The row of the active spells (library/active.js) stands over the two bars, `over` units above them, as wide as they are.
  active: { over: 5, height: 38 },
  clock: { day: 'Day 1', time: '15:00', date: '1/1/1885', between: '    \u00b7    ', right: 1240, y: 20, height: 34, text: 18, pad: 16 },   // the date as the clock's tip and the saves write it: no zeros, the order of day and month is the system's

  points: {
    most: 20,                      // lamps, as in the original
    colours: PadPrototype.points,       // of the words' lines in 39 and of the running lamps: green of art 295, orange of 296 (its middle is #ac4b13, here lit), red of 315
    others: { lamps: 20, step: 100, apart: 7, word: 'acts' },                    // another's turn: three green lamps run along the row, a step every 100 ms, a lap of 2 s; only in full motion
    // round glass on a thin brass rod, as in the original: every place has its lamp, in groups of five with a cross between the groups
    38: { name: 'Lamps on a rod', variants: { a: 'twenty places', b: 'own places, large' }, usual: 'a', motion: { enter: 90, change: 60, exit: 50, easing: 'out', accent: 'the lamps light; on a change those that will be taken turn from green to orange' },
      // large: what is otherwise with larger text, where the prompts come near.
      // lamp: its width; step: from one to the next; groupGap: what a cross adds; lampsAt: the middle of the rod; end: the width of the piece at each end. All stands in the middle of the plate; with more places than fit it is drawn smaller
      a: { width: 300, lamp: 12.4, step: 12.6, groupGap: 5, lampsAt: 40.5, end: 11, large: { width: 288, step: 12.4, groupGap: 4, end: 9, margin: 5 } },
      b: { width: 256, lamp: 20, step: 21.6, groupGap: 9, lampsAt: 40.5, end: 15, large: { width: 288 } },
      margin: 7, textAt: 16, text: 18, rest: 18.5, group: 5,
      // left: green and lit; planned, what the step or blow will take: dim orange; missing, what the plan costs more than there is: red; off, spent or not there: dark glass
      pictures: { off: 'bead.off', left: 'bead.left', leftHalo: 'bead.left.halo', planned: 'bead.plan', missing: 'bead.short', missingHalo: 'bead.short.halo', rod: 'rod', joint: 'rod.joint', cross: 'rod.cross', end: 'rod.end' }, leftHaloOpacity: 0.42, missingHaloOpacity: 0.55,
      glowFrom: 0.35 },
    39: { name: 'Adding machine', motion: { enter: 80, change: 70, exit: 50, easing: 'out', accent: 'the window lights; on a change a gleam rolls through it' },
      width: 254, inner: 60, window: [156, 6, 90, 48], windowDark: '#080805', windowOpacity: 0.62, number: 27, rest: 26, short: 21, underline: 2.4, gleamOpacity: 0.35, lightFrom: 0.5, tick: { at: 42, width: 6, height: 9, off: '#2b2018', margin: 16, step: 10.35, group: 5, groupGap: 6 } }
  },

  // Two styles in one place. `reach` goes down to `rest` in the cells of the other mark and keeps its outer edge.
  quarrels: {
    rest: 0.30,
    reachUnderWay: { 2: [1, 3, 24], 21: [24], 22: [5, 6] },
    reachUnderArea: { 1: [1, 30, 31], 2: [1, 30, 31], 21: [1, 30, 31], 22: [1, 30, 31] },
    areaTeeth: 0.12,               // the teeth of reach 22 in the cells of an area, also where the two edges meet
    echoBesideTarget: 0.38,        // way 23: the most the last echo may have beside the foe that is aimed at
    lightUnderDarkroom: 0.60,      // reach 21 while target 28 is lit
    // Two rules without a number: never a flight and a straight shot together; a spell or a shot has one receiver and one plate.
  },

  plate: {
    shotSteps: 8, shotBox: [16, 14], shotWeight: 3, shadowWeight: 4, gapShadow: 26,   // what a plate leaves free: the line past a block, the second shadow of 26
    // priceGap: between the two plates of a way; keepSide: a plate of a way stays on its side while it covers less than this (units x units x weight)
    target: [162, 61], spell: [186, 62], shot: [211, 64], area: [214, 62], price: 32, priceGap: 6, keepSide: 60, name: 16.2, line: 18, chance: 20, gap: 14, corner: 24, cornerDrawn: 9, out: 6,
    pad: 13, nameAt: 17, ruleAt: 31, actAt: 46, keyAt: 27, wordAt: 50, rule: 'brass', ruleOpacity: 0.8 },

  sets: {
    workshop: { name: 'Workshop', theme: 'wood', motion: 'full', reach: '21', way: '6c', target: '25', area: '1a', spell: '33', shot: '35', order: '36', points: '38' },   // the owner's choice, 2027-01-01
    clockwork: { name: 'Clockwork', theme: 'wood', motion: 'full', reach: '21', way: '24', target: '29', area: '31', spell: '32', shot: '34', order: '36', points: '38' },
    watch: { name: 'Night Watch', theme: 'glass', motion: 'calm', reach: '22', way: '6c', target: '28', area: '1a', spell: '33', shot: '34', order: '37', points: '39' },
    map: { name: 'Field Map', theme: 'wood', motion: 'calm', reach: '2a', way: '3b', target: '27', area: '30', spell: '32', shot: '35', order: '36', points: '39' }
  },

  cursor: { repeatFirst: 250, repeatNext: 110, stickPress: 0.5, stickRelease: 0.35 },

  // The example: what changes when. Cells are [u, v]; the hero begins at [0, 0]; x = (u + v) * 40, y = (u - v) * 20.
  loop: {
    length: 20000,
    parts: [[0, 'Order and points'], [1000, 'The reach opens'], [2000, 'A near cell'], [3000, 'A far cell'], [4000, 'Beyond the points'], [5000, 'Back, the way turns'], [6000, 'The man as a foe'], [7000, 'Another part of the body'],
      [8000, 'The wolf'], [9000, 'Harm for the wolf'], [10000, 'Help for an ally'], [11000, 'A throw at a free cell'], [12000, 'The area reaches an ally'], [13000, 'Moved to a safe cell'], [14000, 'A clear shot'], [15000, 'A trunk in the way'],
      [16000, 'The trunk far from the target'], [17000, 'The step is confirmed'], [18000, 'The wolf\u2019s turn'], [19000, 'The order moves on']],
    focus: { reach: [[1000, 6000]], way: [[2000, 6000], [17000, 18000]], target: [[6000, 9000]], area: [[11000, 14000]], spell: [[9000, 11000]], shot: [[14000, 17000]], order: [[18000, 22000]], points: [[2000, 6000], [17000, 18000]] },
    start: { hero: [0, 0], bandit: [0, -6], scout: [3, 6], wolf: [0, 2], grey: [0, 6] },
    steps: [
      [0, { turn: 'hero', points: 7, command: 'none', cursor: [0, 0], part: 'Torso' }],
      [1000, { command: 'move' }],
      [2000, { cursor: [1, -1] }], [2250, { cursor: [1, -2] }], [2360, { cursor: [1, -3] }],
      [3000, { cursor: [1, -4] }], [3250, { cursor: [1, -5] }], [3360, { cursor: [1, -6] }], [3470, { cursor: [1, -7] }],
      [4000, { cursor: [2, -8] }], [4250, { cursor: [2, -9] }],
      [5000, { cursor: [2, -8] }], [5250, { cursor: [2, -7] }], [5360, { cursor: [2, -6] }], [5470, { cursor: [2, -5] }],
      [6000, { cursor: [0, -6] }], [7000, { part: 'Arms' }], [7500, { part: 'Head' }],
      [8000, { cursor: [0, 2] }],
      [9000, { command: 'spell' }], [10000, { cursor: [3, 6] }],
      [11000, { command: 'throw', cursor: [1, -5] }],
      [11600, { cursor: [1, -4] }], [11700, { cursor: [1, -3] }], [11800, { cursor: [1, -2] }], [11900, { cursor: [1, -1] }], [12000, { cursor: [1, 0] }], [12100, { cursor: [1, 2] }], [12200, { cursor: [1, 3] }], [12300, { cursor: [1, 4] }], [12400, { cursor: [1, 5] }],
      [13000, { cursor: [0, 4] }],
      [14000, { command: 'shoot', cursor: [0, -6] }], [15000, { cursor: [0, 2] }], [16000, { cursor: [0, 6] }],
      [17000, { command: 'move', cursor: [1, -3], part: 'Torso' }],
      [17200, { command: 'none', points: 4, walk: { who: 'hero', path: [[0, 0], [1, -1], [1, -2], [1, -3]], each: 110 } }],
      [17540, { command: 'move', cursor: [1, -5] }],
      [18000, { turn: 'wolf', command: 'none' }], [18300, { walk: { who: 'wolf', path: [[0, 2], [0, 1], [0, 0]], each: 150 } }],
      [19000, { turn: 'bandit' }], [19700, { home: 300 }]
    ]
  }
};
