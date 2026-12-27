# The picture of a broken window (ARC-RENDER-5758)

Read on 2026-12-27 by one Opus reader (F1) in the decompiled C of the retail 1.0.7.4 executable, nothing run. It continues [LK12](world.md#doors-containers-and-locks-arc-res-065), [OD8](combat.md#object-damage-arc-combat-008) and MA5 of [data.md](data.md). Source: [#5758](https://github.com/Simarglok/arcanum-steamwoven/issues/5758).

| ID | Function | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5758-1 | portal bust 0x4F06E0, busted ART 0x4EC830, name 0x4EC620 | As LK12: the window's art id gets bit 0x200 and frame 0 (an id that has the bit is kept), whoever broke it. The name's sixth letter from the end becomes D. No step asks whether the file exists. | in the original |
| R5758-2 | art cache 0x51AA90, rectangle 0x43DFD0, pick 0x43D9F0 | When the D file is missing the cache draws `art/badart.art` under the same id, with that file's size, hot spot and pixels; the class 3 offset still applies. So a broken grille is all but gone and can hardly be pointed at. | in the original |
| R5758-3 | object fields 1 and 46 | The art id and the busted flag are ordinary object fields, and nothing read clears the bit, so they stay over a map change and a load. The save path itself was not traced. | in the original |
| R5758-4 | step and shot test 0x43FE00, window test 0x4273B0 | The test asks the art's bit 0x200, not the file: a broken window lets steps and shots pass. The wall's window piece still makes the step a jump. Steamwoven reads the busted flag, which goes with the bit, and has the same results. | in the original |
| R5758-5 | portal steps 0x4F0950, 0x4F0A90 | A busted ART of one frame never opens or closes; a use does nothing visible. | in the original |

## Installed data

`AreaExtraArtOriginalTests.Every_whole_window_has_a_busted_picture_or_the_originals_stand_in` counts the windows in the sector files of all maps: 1,022 whole and 15 already busted, none invulnerable, none with the busted flag on a whole art.
Of the whole ones 959 have their own busted picture, always of one frame, and 63 have none (prison, dungeon and sewer grilles and some windows of a few towns). `badart.art` is 1 x 2 pixels.

## What Steamwoven keeps

`AreaPortals.ChangedArts` derives the art id from the session's busted flag, so there is no new save field. It sets the bit on an art a script's change art number wrote too, since that action leaves the bit as it is ([AD1](scripts.md)).
Not reached: a wall break (0x4E1490) also busts the windows on its edge, but no attack breaks a wall ([OD1](combat.md#object-damage-arc-combat-008)).
Also not reached: change art number on a window that is already broken tests the file of the busted id in the original and of the whole id here ([#6291](https://github.com/Simarglok/arcanum-steamwoven/issues/6291)); no installed script names a door or window ([AN7, AN14](scripts.md)).
