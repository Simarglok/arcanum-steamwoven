# [FR-MEDIA-003](../ui-media-lifecycle.md#fr-media-003) — Effects, voices and music with independent settings

Status: Partial — in the viewer

## Implemented

The sound catalog and admission of all 3,410 files (ARC-DATA-040/041); output to three channels with volumes (ARC-UI-040), music and ambience (ARC-UI-041), positional sounds (ARC-UI-042; the viewer sounds the hero's steps, pickup, attacks, opening, closing and lockedness of doors and containers and the NPCs' death bark, ARC-DEV-296; ARC-RENDER-1126 adds the looping sound of animated scenery, the busting and destroying sounds of broken objects, the footsteps of NPCs and companions (on the tile under the body, ARC-RENDER-5383; none for a creature that is monstrous now, ARC-UI-5670), the sound of an item dropped to the ground and the NPCs' fidget, attacking and alerted barks; ARC-UI-5858 the hit, critical and miss sounds of NPCs and companions and of attacks on objects and walls, SN41; ARC-UI-5865 the bow and the hit of a trap's shot, SN42; ARC-UI-6295 that hit is an arrow's in both modes), dialog voice (ARC-UI-043), interface sounds and volume sliders (ARC-UI-044);

main menu music: before the menu the original opens the ShopMap map, whose sector (0, 0) plays scheme 26 "Main Menu" (arcanum.mp3, SN38, ARC-DEV-332); the viewer plays it with the scheme player without a session and scene from the moment the menu opens until the game starts or loads (ARC-UI-139); the interface bar buttons (3000/3001) and the menu window buttons (hover 3026, press 3027, ARC-UI-018).

Doors, containers, scenery, steps, barks, hits, items, windows, spells and script effects have their sounds (ARC-RENDER-1126, ARC-SCRIPT-1829, ARC-MAGIC-5457, ARC-COMBAT-5011, -4060), and the DLG lines their voices (ARC-SCRIPT-3124).

## Left

A drop into the inventory grid, on the hero's doll and on a hotkey slot plays the item's drop sound, a refused one too; taken cells are silent (ARC-UI-5762, ledger R5762-1, R5762-2). So do the lift (pickup sound), a move between holders, the drop and use icons and the bet box (ARC-UI-6260, ledger [R6260-1 to R6260-4](../../research/ledger/ARC-UI-6260.md)).

Reservation: not checked by ear.

## Documents

[Sound catalog](../../audio/sound-catalog.md), [audio output](../../audio/viewer-audio.md), [audio research](../../research/audio-evidence.md)
