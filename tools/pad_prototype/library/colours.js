/* The library: every colour that scenes share, with no logic. What each is for stands in `roles` of registry.js; a scene asks for the role.
   Gold (wood) and blue (glass) are accents only (owner, 2027-01-01): the focus, the chosen thing, the signs of buttons, the one who acts, the plan on the ground. Words, numbers, headings and lists are cream and grey, frames are brass. */
PadPrototype.themes = {
  wood: {
    gold: '#f2d28a', lit: '#ffe9b3', ink: '#1e0f07', tint: '#e6a654', brass: '#a8722a',   // gold: the accent of the theme; brass: its metal, the thin lines of frames
    cream: '#f8ebcf', glow: '#ffd9a0', ash: '#dccbc4', dim: '#beb8a7', red: '#ff6a35',
    shade: '#190c03', dull: '#b8a888', belt: '#e0a040', ember: '#ff6a35',
    line: 2.6, lightGround: 0.195, signText: '#1e0f07'
  },
  glass: {
    gold: '#8ecbf0', lit: '#d9eefa', ink: '#0c171b', tint: '#6fa4c8', brass: '#926537',   // the accent is a cool gas light; only brass and ember are warm
    cream: '#f8ebcf', glow: '#cfeaff', ash: '#bcc7cf', dim: '#beb8a7', red: '#ff6a35',
    shade: '#04090c', dull: '#8d9aa0', belt: '#6fa4c8', ember: '#f0794a',
    line: 1.5, lightGround: 0.19, signText: '#a9d8f5'
  }
};

// What has a colour of its own in the game keeps it in both themes. Bars: the rows of the bars of the original (arts 463 to 466), from the top; trough: its bed.
PadPrototype.bars = {
  health: { rows: ['#dc4d4d', '#ee4e4e', '#fe4040', '#fe1a1a', '#e10404', '#b70505', '#980909'], trough: ['#440000', '#630000', '#1e0000'] },
  fatigue: { rows: ['#6a68f0', '#6462fa', '#4340fe', '#211dfe', '#0805e1', '#0805b6', '#0b0998'], trough: ['#06053c', '#0a0858', '#02021c'] }
};
// The hero's health and fatigue, for every scene that shows them: those the character has by the game's rules (HeroSheet.pool); a check holds them equal.
PadPrototype.hero = { health: { now: 46, most: 62 }, fatigue: { now: 61, most: 70 } };
PadPrototype.points = { left: '#00f600', planned: '#e0661a', missing: '#fa0000' };       // of a turn: green of art 295, orange of 296 (its middle is #ac4b13, here lit), red of 315
// Words on the plate of the focus: dark on the brass of wood, light on the amber glass of the kit.
PadPrototype.themes.wood.onFocus = PadPrototype.themes.wood.ink; PadPrototype.themes.glass.onFocus = PadPrototype.themes.glass.lit;
// On the dull plate of the focus, where the line cannot be used now: light in both, as the game's ink `focus.off`.
PadPrototype.themes.wood.onDull = '#f3e4c6'; PadPrototype.themes.glass.onDull = '#dfe8ec';
for (const theme of Object.values(PadPrototype.themes)) for (const [name, colour] of Object.entries({ well: '#080808' /* the original's own ground under the cells of its bag, measured in its window */, silver: '#cfd2d2' /* the letters of the attributes in the original's window */, health: '#ee4e4e', fatigue: '#6462fa', poison: '#86c452', lamp: '#ff1010', lampLine: '#ff6a06', warning: '#ff8a3c' /* the same orange for words: 4.5:1 on the glass plate over a bright world */, good: '#c3edd7', magick: '#9cc4ff', left: PadPrototype.points.left, taken: PadPrototype.points.planned, missing: PadPrototype.points.missing })) {
  if (name in theme) throw new Error('The themes have a ' + name + ' already'); theme[name] = colour;
}
