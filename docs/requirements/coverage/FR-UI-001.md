# [FR-UI-001](../ui-media-lifecycle.md#fr-ui-001) — Main menus and start of a single-player session

Status: Implemented

## Implemented

The original's main menu over the scene with `--main-menu` (ARC-UI-011, checked against the exe, MM1–MM7; under the menu the ShopMap map music plays as in the original, SN38, ARC-DEV-332, without a session and scene, ARC-UI-139): the Main, Single Player and New Game windows in the original's order, captions and hotkey letters from `MainMenu.mes`, Escape and Cancel go back;

a new game with the chosen premade hero (the browser of twelve heroes) or with a new character (the new-character window, the editor and the starting shop, ARC-UI-030, ARC-UI-033, ARC-UI-034, ARC-UI-036, ARC-UI-038) on the starting map, from any other scene through loading the starting scene (ARC-UI-012);

Last Save and Load Game through the save list; Exit Game; after leaving the game (Quit) the menu opens again, and Escape at the root leaves the game (MM6, SF3); Options opens the settings window (ARC-UI-013).

The first opening in a run does not wait for the starting map: the menu opens right after its art is read and the map loads behind it; a choice that needs the scene (Start in the browser, the New Character window's Accept; the window itself opens at once, ARC-UI-2282) waits for it to be published (ARC-DEV-381, O1 of the load diagnosis);

in map mode the starting map is not loaded at startup at all and starts loading on entering the New Game window, while Last Save and a save from the list load the save's own map at once (ARC-DEV-387); the menu music still starts together with the starting scene.

Text in art fonts in all menu windows and in the dialog box is laid onto the background with the original's blending: the glyph level is coverage by the font color, the brown pass of the captions is by addition (ARC-UI-070, MW31; a general conclusion for the following windows).

With the HD interface the art fonts are drawn with the pack's outlined frames (ARC-DEV-361), with ARC-UI-145 bilinearly without mip levels, the frames are traced with `alphamax` 0.6 and a threshold of 0.42 (the owner chose by an on-screen comparison).

The original's background, font and layout exist so far for the button windows (Main, Single Player, New Game, the in-game menu; ARC-UI-058, MW1–MW6); the settings window has the original's background 556 and page buttons (ARC-UI-059, MW7–MW8) and the page controls in the original's art on their own slots: backgrounds 688/671, arrows 667/668 with sounds 3000/3001, slider track 623, values in the `Flare12Font` font (ARC-UI-061, MW9–MW10);

the save and load windows have the original's frame, buttons and list rows (ARC-UI-062, MW11–MW16) and the save picture under cover 748 with the original's details over it (name, portrait, level, description, location, date, time, story state text), the details toggle button 747 and the lens frame 746 (ARC-UI-067, MW22–MW25; the details file of schema 2);

the bottom message window with each button's hint, the black lens with no game behind the window, "Loading Save Game..." on the black screen of Last Save and the load window standing under the clock while a chosen save loads (ARC-UI-3503, LS5, LS6, MW33, MW34; the world in the lens from play, ARC-UI-3510, and the list's scroll bar, ARC-UI-3511);

the premade hero browser has background 766, buttons 321/323/283/284, the large portrait, name, gender, race, background, hero history and the original's fifteen characteristics (ARC-UI-066, MW17–MW21, MW26; histories longer than the field show, as in the original, only the first 11 lines; with ARC-UI-068 the hero after Start keeps the number of the background's description, field 0x102);

the new-character window has background 765, ten buttons, the common character rendering (characteristics with the effect of the chosen background), the gender and race hover bars and the name field with the caret ".

The starting shop has the bars, buttons 321/323 and the barter window in the original's form at (0, 41) (ARC-UI-069, MW30; the editor, window 14, with a cut-down character sheet); the quit-game question (Quit in the in-game menu; Exit Game of the main menu, as in the original, exits at once, without a question, MM2, MM6) is in the original's common dialog box: frame 822 `DialogueBox`, text `Flare12Font`, buttons 823 and 824, answers by mouse and by the keys Y, N, Return, Escape (ARC-DEV-334, DB1–DB4, window ARC-WORLD-120; without the game folder, a project panel) ([plan](../../ui/original-windows.md#menu-windows-plan-arc-ui-058)).

The credits, the intro and the start-up movies and the loading picture play (FR-MEDIA-001, -002, ARC-UI-3501).

Evidence: `AreaMainMenuTests`, `AreaMenuArtTests`, smoke stages `menu`, `launcher` and `premade`.

## Left

None in a single-player game.

The button of a network game is hidden: deferred ([#3868](https://github.com/Simarglok/arcanum-steamwoven/issues/3868)).

## Documents

[Main menu](../../rendering/terrain-viewer.md#main-menu-arc-ui-011), [transitions](../../rendering/terrain-viewer.md#scene-flow-arc-ui-012), [launcher](../../workflow/local-development.md#project-launcher)
