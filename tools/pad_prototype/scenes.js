/* The list of scenes: the files of each folder scenes/<name>/ in their order; the page shows them in this order and opens with the first.
   A scene is added by its folder and its line here. The lines of the planned ones stand here already, so that several people fill them without meeting: put the file names between the quotes, and leave the comments between the lines. */
PadPrototype.folders = {
  fight: 'marks turn draw plain scene',
  menu: 'scene',
  // #7085: the play screen with its HUD and slots
  play: 'world hud scene',
  // the bag
  bag: 'scene',
  // trade
  trade: 'scene',
  // searching a body or a chest, picking a pocket
  search: 'scene',
  // #7087: the character; #7117: with the spells and the schematics as its tabs
  character: 'rules spells sheets attributes scene',
  // logbook
  logbook: 'scene',
  // a long text to read
  reading: 'kinds scene',
  // rest and waiting
  rest: 'scene',
  // fate
  fate: 'scene',
  // #7086: the maps
  map: 'land scene',
  // a talk
  talk: 'scene',
  // the menu in play, options, saves, questions, typing a name
  system: 'scene',
  // the list Nearby
  nearby: 'place scene'
};
// What the foot of the page names as new since the owner last looked.
PadPrototype.fresh = 'Paper of a journal, pages that turn over, every kind of writing in its own look; the active spells in sight in Play and in the fight, no dashed frames, Character with Spells and Schematics as its tabs, the signs of buttons at spells and things';
for (const [folder, files] of Object.entries(PadPrototype.folders)) for (const file of files.split(' ')) if (file) document.write(`<script src="${versioned(`scenes/${folder}/${file}.js`)}"><\/script>`);
