# Session music and ambient state (ARC-WORLD-040)

Status: **Implemented bounded component**, task 4 of the
[audio plan](../research/audio-evidence.md#task-plan). The session owns which music and ambient
schemes play, as the original's sound subsystem keeps them: two scheme slots, the pair a finished
transition song restores, combat music with the world pair it restores, and the movie lock. It
holds identities only; what plays from them, when within their hours, with which fades, is the
player's (ARC-UI-041). Behaviour rows SN10–SN12, SN15, SN17–SN20 of the
[audio study](../research/audio-evidence.md), checked in the 1.0.7.4 executable.

## State

`SessionSoundState` (saved): `Slot0`, `Slot1` (scheme ids, 0 = empty), `RestorePending`,
`Restore0`/`Restore1` (the pair a finished transition song requests again), `CombatMusic`,
`PreCombat0`/`PreCombat1` (the world pair that plays when combat music stops). `QuerySound()`
returns it with the movie lock depth, a counter of combat-music starts and whether the combat
streams last started are still on; none of the three is saved (the original saves neither the lock
nor the streams), so a load never replays a stinger.

## Calls (all versioned; a change takes one revision, a call that changes nothing none; a negative id is refused as `InvalidSound`)

| Call | Original behaviour |
| --- | --- |
| `PlaySoundScheme(music, ambient)` | The scheme request (SN11): dropped while locked; an ambient equal to the music becomes 0; while combat music plays the pair only becomes the restore target; otherwise ids already in a slot keep playing, a slot no longer requested stops (its id becomes its restore id unless a restore is pending) and the others load into free slots. 0 leaves a slot empty. Scripts call it unchanged (`play_sound_scheme`, ARC-SCRIPT-040). |
| `EnterMapSound(mapDefault?)` | A map opened in play, a transition or a reload of the area (SN19; not a [teleport within the map](#a-teleport-within-the-map-shown-arc-ui-6314)): every sound stops, a pending restore is dropped, combat music and the lock are reset, then the map info's `SoundScheme` pair plays; without that line (null) nothing plays until a sector or script asks. Not for a game load: `Restore` takes the loaded map's pair (below). |
| `EnterSectorSound(music, ambient)` | The local PC placed in another sector (SN20): the pair plays unless both ids are 0. |
| `FinishSoundTransition()` | The player reports that a transition (`/over`) song ended: the restore pair is requested and the flag cleared. No installed scheme has a transition song. |
| `LockSound()` / `UnlockSound()` | A movie (SN10, nests): the slots stop and every request is dropped; the last unlock requests the pair saved by the first lock. The viewer's movie playback calls them (ARC-UI-3604, [below](#the-movie-lock-in-play-arc-ui-3604)). |
| `AttachSoundSchemes(schemes)` | The host attaches the catalogue's facts: whether a scheme id fills its slot (an index entry without a list base, such as "No Sound", leaves it empty) and whether it starts a transition. Without them every non-zero id fills its slot. Not saved. |

Combat music follows combat mode (SN17): when an NPC enters combat mode (`SetCombatMode`,
real-time or turn-based) and combat music is not already on, the slots become the pre-combat pair
and stop, and combat music starts; when the PC leaves combat mode (the toggle, the exit before a
dialog, or its death notice), combat music stops and the latest world pair requested during
combat plays. There is one flag, no nesting.

## The movie lock in play (ARC-UI-3604)

The viewer locks the shown session's sound when a movie queue starts and unlocks it when the queue ends, before the
queue's continuation runs; the start-up loading picture alone locks nothing. A map opened under a movie (the scene
loading behind the first menu) resets the lock, so the viewer takes it again. The scene's and the menu's sounds stop for
the movie, combat music keeps playing (SN10), and the scheme player forgets its slots, so the pair the unlock requests
starts its songs again.

A movie during combat music saves the empty slots. In the **Original** rule setting the unlock's request replaces the
saved pre-combat pair with them, so leaving combat restores silence; in the **Steamwoven** setting an empty saved pair
under combat music requests nothing and the pre-combat pair is kept (SN40, `SoundRuleProfile.CombatMovieLosesSchemes`,
[rule modes](rule-modes.md#registry)).

Combat music started while the lock depth is above 0 sets the flag and saves the pre-combat pair as usual, but the
combat starts do not count up, so the player starts no stinger or loop, and the unlock starts none either: the original's
two starters (0x41C3D0, 0x41C450) refuse while locked and nothing calls them again, in both rule settings
(ARC-WORLD-3650). The combat stop cuts both streams under the lock too (0x41C5A0), so combat music that was playing and
is stopped and started again under the lock goes silent, even with no player update between the two: the session reports
the streams off, apart from the combat flag, and the player stops them (ARC-WORLD-3809). Nothing reaches this in play,
since the world stands still under a movie.

## The journey over the world map (ARC-UI-5757)

`StartJourneySound` empties both slots, drops a pending restore and ends the combat streams, whose flag stays. The end of a journey
asks for nothing. `EnterMapSound(..., journeyLanding: true)`, the landing on the map the journey began on, changes nothing in the
**Original** rule setting and is an ordinary map opening in **Steamwoven** (`SoundRuleProfile.JourneyLosesSchemes`,
[reading](../research/ledger/ARC-UI-5757.md)). The sector's request follows by its own rule. The song is the
[viewer's](../audio/viewer-audio.md#travel-music); no journey is ever saved, so the snapshot knows nothing of it.

## A teleport within the map shown (ARC-UI-6314)

The original opens a map only when the destination map differs (0x4D3460), so an area teleport spell on the main map stops nothing and asks
only for the new sector's pair, unless it is 0/0 (0x4F2330, SN20). Our window is loaded again for such a teleport, but the viewer calls
`EnterMapSound` for none: the slots, the playing songs and combat music go on through the load (`ViewerSound.KeepForTeleportWithinMap`), and
`EnterSectorSound` follows when the sector changed. The debug teleport on the start map does the same. The landing of a journey keeps the rule
above. A script's teleport within the map loads no window and always behaved so. The same in both rule settings.

## Snapshot schema 18

`sound`: `{"slots":[s0,s1],"restorePending":b,"restore":[r0,r1],"combatMusic":b,"preCombat":[p0,p1]}`,
ids 0 or more. Restore refuses (`InvalidSound`) two equal non-zero slots and filled slots while
combat music is flagged (no transition produces either).

Loading follows the original (SN18): the map loads before the sound state, so the loaded map is
opened first and plays its default pair (`GameSessionRestoreOptions.SoundMapDefault`, null without
a `SoundScheme` line); then the saved restore and combat state are set and the saved slots are
requested. The saved restore ids therefore survive only while a restore is pending, and a
transition scheme in a saved slot does not arm the restore again (the catalogue facts are attached
after the restore; no installed scheme has a transition song). A save made during combat music
stores empty slots: in the **Original** rule setting their request replaces the saved pre-combat
pair, so the map default (or silence) plays through combat and leaving it restores silence; in the
**Steamwoven** setting the slots stay empty and the pre-combat pair is kept
(`SoundRuleProfile.CombatSaveLosesSchemes`, [rule modes](rule-modes.md#registry)). A host passes
the loaded map's pair to `Restore` and does not call `EnterMapSound` for that load.

## Registry and checks

Nine session functions join the [function registry](../verification/README.md) (F2): the scheme
request (full), load, stop, stop all, reset, combat music start and stop, lock and unlock
(partial: identities only). `tests/Arcanum.Session.Tests/SoundStateTests.cs` covers the request
cases, unloadable ids, the transition restore, combat music from an NPC and back from the PC, map
and sector entries, the lock, the save in both rule settings and refused saves.
