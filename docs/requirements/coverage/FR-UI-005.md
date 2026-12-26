# [FR-UI-005](../ui-media-lifecycle.md#fr-ui-005) — Dialogue line choice, messages, tooltips and floating text

Status: Implemented

## Implemented

Up to 5 options, choice by mouse and controller, and in the Steamwoven setting by the digit keys 1–5 with each reply numbered (ARC-UI-2019; Original: no numbers, digits dead) (the conversation panel's texts in the original's font 229 with its blending, ARC-UI-071; the original's reply band is built with the same font 229, 0x4C9280, F1);

the NPC's last line is said as a bubble over the NPC and the dialog window closes at once (ARC-UI-2028); the NPC's line of an open dialog is a persistent text bubble over the NPC, replaced by each answer and given the default life at the dialog's end, and the panel lists only the replies (ARC-UI-2027);

a script's fade clears every bubble and an object destroyed or switched off loses its bubble (ARC-UI-2034, TB16) and its damage lines, and a kill drops the victim's queued damage lines (ARC-UI-5728, TB34); the dialog start interrupts the hero and turns it to the NPC, the NPC turns to the hero at its line and the hero at its picked reply (ARC-UI-2029, TB26);

a script's float line, a float headline and the followers' comments turn their idle living speaker to the listener they carry (ARC-UI-2055, TB28); the AI's fleeing lines (a surrendered NPC attacked anew, the danger setter's entry) and the followers' order acknowledgements are bubbles that turn the speaker to its listener (ARC-UI-2079, TB28; the curse's race line and the move order's lines are bubbles too, ARC-UI-2085, the move order has no viewer input, and so is the guard witnesses' line, ARC-AI-2084);

the name under the cursor and the merchant's name in the trade window (for an NPC its own name after the introduction, ARC-DEV-172, ARC-DEV-297); the cursor with the original's pictures by the exe's rule: glove, sword in combat mode, aimed attack cursors, the animated spell target cursor (ARC-UI-056);

highlight of the item, container, door and scenery under the cursor and their description in the message window with a picture and name, for doors and containers with a lock line, for doors, containers and scenery with a durability line "current/max" in red on the right (ARC-UI-107), for creatures with health and fatigue bars (ARC-UI-057) and a second line: the level on the right, for NPCs on the left the reaction, the concealment state or the alignment, for the dead a "dead" line in red, the alignment aura image when a spell is cast (ARC-UI-109);

in combat mode a live creature gets, instead of the picture, the combat panel 0x554830: the chance to hit with the weapon in hand and an icon for each check penalty (weapon heavier than strength, target out of range, distance, cover, darkness, wound, blocked line of fire, cancellation of magick or technology), read when the pointer enters (ARC-UI-124);

items get an item window with the same set of lines as in the original: weapon speed, the effects line, weapon or armor, quantity, keys, the use bonus, magick or technology, charges and uses, weight and durability (ARC-UI-108; a line longer than its rectangle is broken at its width and the tail beyond its height is not drawn, as 0x550A10 does, ARC-UI-1115, OH20; the action-point cost under the pointer in a turn-based round is previewed on the lamps, ARC-UI-1114 (the lamp panel, the lamps and the end-turn button draw the original's art 294, 295, 296, 315 and 297 when the game's art read, ARC-UI-1888; in the Generated interface the panel, the button and the hotkey slot are generated chrome, ARC-UI-1821), but not in the item window, and there is no key count of the ring itself: the hero's key count is shown);

script print lines in the status line and the loot window; the message window (a history of ten) with messages about a new level (ARC-UI-046); floating attack text over the hero, NPCs and objects with the texts of `mes\combat.mes`, the original's colors, rise, line overlap and fading, levels and speed on the Video page of the settings window (ARC-UI-021).

The description of an object first runs its examine script (point 0, ARC-DEV-326, HK24): the "skip" answer leaves the object without a description (world, hotkeys, inventory, barter and dialog).

Text bubbles over objects (ARC-UI-1997, ledger TB1–TB22: script, follower and greeting lines, white or green, the Text Duration setting on the real clock, eight placement slots; drawn at the screen's whole factor like the bars, ARC-UI-2278, TB31; the floating lines at the same factor, ARC-UI-2289, TB32) are built, the dialog NPC line among them (ARC-UI-2027);

a reply is chosen on the mouse press, and under the Original setting the reply stack takes the original's 19 px row pitch with its y / 20 click bands and hover bookkeeping, relit against the live pointer after every rebuild of the rows (ARC-UI-2025, ARC-UI-2052, ledger DH1–DH9); the release of the reply click reaches the window the reply opened in both settings (ARC-UI-2071, ledger DH10, SW12), laid in the original's 400 px centred translucent strip over the view with white rows, a yellow hovered row and a row shadow (ARC-UI-2022, ledger DH11–DH14; in both settings, with no diagnostic header, ledger, hint or Leave in normal play and drawn at the screen's whole factor like the bars: ARC-UI-2268, closes #2073, and resting on the bottom bar's top edge at any view height: ARC-UI-2770, ledger DB3; ARC-UI-2083: the widening checked on the installed fonts, never more than five rows, DH15);

a creature under the pointer gets the original's two coloured rings (ARC-UI-1117: art 467 under and 468 over, in the colour of an NPC's reaction category, an NPC's both 555 in combat mode, animated; decided when the pointer enters the creature, so a combat toggle under the pointer changes them only at the next hover), the combat panel is read when the pointer enters, without redrawing when the combat mode changes under the pointer, without the target's awareness and light (as in an attack), the picture is placed by the upper left corner (not checked against the original);

ARC-UI-2940: the turn-order list, the hotkey bar's names of items without an icon, the followers' initials, the floating tooltip's bar texts, the floaters and the bar numbers draw in the original's art fonts only (HD redraw with the HD interface on) and nothing without the font, never Godot's default font.

Evidence: `TextBubblesTests`, smoke stages `floaters` and `hover`.

## Left

None.

## Documents

[Tooltip under the cursor](../../rendering/terrain-viewer.md#hover-tooltip-and-action-cursor-arc-ui-005), [hovered object window](../../rendering/terrain-viewer.md#hovered-object-window-and-highlight-arc-ui-057), [the original's cursor](../../rendering/terrain-viewer.md#original-cursor-art-arc-ui-056), [print line](../../scripting/scr-dispatcher-runtime.md#print-line-arc-script-013-slice-s6), [new level messages](../../rendering/terrain-viewer.md#level-up-messages-arc-ui-046), [floating text](../../rendering/terrain-viewer.md#floating-text-arc-ui-021), [Controller schemes experiment](../../input/controller-schemes.md) (epic #1371).

ARC-UI-3136: no Godot tooltip or fallback window text is drawn in a player's run (hover hints in art 229, fallback boxes developer-only; the menu note, the save list's details, notice and overwrite/delete question (the original's dialog box) and the gamepad prompt strip draw in art 229 too, ARC-UI-2968 PR #3150; [fonts](../../ui/steamwoven-interface-fonts.md#non-original-text-in-the-viewer-today)).

ARC-UI-3120: the creation editor's and the opening shop's bottom message window is the original's text bar (the sheet's hover texts, Accept and Back hints, refusals as stored type-4 messages; [terrain viewer](../../rendering/terrain-viewer.md), ledger MW32); not yet: the editor's spell hint (#3231) and the shop's item hover (#3230).

The save and load windows write each button's hint in their bottom message window (ARC-UI-3503, MW33).
