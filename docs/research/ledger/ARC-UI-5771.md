# The loop sound of a scenery with one frame, or made in play (ARC-UI-5771)

Question: when does a scenery whose art has one frame sound, does one made in play, and what ends the sound? Read on 2026-12-27 by this task from the exports (one reader, F1; the operand order at the end of
0x42DA50 in the listing); no oracle run. It adds to AS1 to AS7 and GT75 to GT80; what is marked (inference) was not seen running.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5771-1 | start (0x43F710), misc sound (0x4F1050), starter (0x433580) | A scenery that is neither destroyed nor off and has no scenery flag 0x1 gets its loop when its art has several frames, or one frame and a sound base (field 0x21) other than 0. Neither the sound list nor the file is asked: a base without a sound runs a silent loop. The sound is the base + 2. | Original |
| R5771-2 | loop nodes (0x42DA50, 0x42DCF0, 0x42DDE0), frame step (0x43F7F0) | The loop of one frame is the ordinary goal 1 or 77: one begin, then a distance test and a step per pause that writes nothing. It never ends and never begins again by itself. | Original |
| R5771-3 | begin (0x42DA50), range (0x41B9E0) | The distance to the local PC is held against the range of the size class only at the begin, so in practice when the sector loads; with the installed `soundparams.mes` the ranges are 3, 10, 20 and 37 tiles. Within it the voice starts, beyond it none does, and nothing looks again when the PC comes near. A voice that started is never stopped by distance; its volume falls to 0. | Original (a gameplay slip: a player who walks up to the surf or a fire hears nothing). Doubtful, split: `SceneryLoopSoundDecidedAtBeginOnly` |
| R5771-4 | end node (0x42DED0); kill (0x423FF0), interrupt (0x424070) | Every end of the run stops its voice: destroyed (0x43CCA0), broken (0x43F1C0), an art the object must not loop on (0x43EB30), its sector or map closed. A broken scenery with a broken art starts its loop again on it, sound included; no installed sounding scenery has one. A respawn (0x43F5F0) starts it again. | Original |
| R5771-5 | off flag set (0x43D0E0) and clear (0x43D280), hourly refresh (0x4DDD90) | Switching off touches neither the run nor the voice, and no node asks the flag: a lamp that burnt at night sounds on by day, unseen. Switching on starts a loop only when none runs. | Original (a gameplay slip). Doubtful, split: `SwitchedOffSceneryKeepsSounding` |
| R5771-6 | run save (0x422350) | The save keeps the run with its begun flag and writes the sound handle as -1, so the loaded loop never begins again and stays silent until its sector is loaded anew (inference). | Original bug, technical: fixed in both modes |
| R5771-7 | create (0x43CBA0, 0x43CBF0 → 0x442260 → 0x4F2020 → 0x43F710) | A scenery made in play goes through the same start with the same sound and ends with its destruction. In single player that is the way of a summon too: 0x450C40 restarts only as a network host, which corrects GT78 and GT98. | Original |
| R5771-8 | sound slots (0x5331A0) | 54 slots for every effect; a voice at volume 0 holds one, and with none free the new sound is lost. Steamwoven has 32 voices for everything. | Original |

Not read: what a loop in progress does when the world map or a slide show stops every sound (SN30). Kept difference: a night scenery stored **on** begins its sound in the original when its sector loads by day (its flag is written after the start); here it
waits for the evening like the others. One installed scenery on an open tile is stored so.

Installed data (`SceneryLoopSoundCensusRealDataTests`, `DAT_ROOT`): 857 placed sceneries have a loop sound that plays, 19 of them with one frame. Fourteen stand in the harbour of Tarant (twelve times the surf, a gutter and a manhole), five in
The Pit (the crowd). No summoned prototype has a sound base; the markers of the two laid explosives do (files 4067 and 4069, the burning fuse; [TP2](technology.md), one with nine frames, one with one). No installed script makes a sounding
scenery ([CSO1](scripts.md)). The most loops one tile hears are 12 (Ashbury); the harbour of Tarant needs 6.
