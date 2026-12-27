# Viewer sound output and volumes (ARC-UI-040)

Status: **Implemented bounded component**, task 3 of the
[audio plan](../research/audio-evidence.md#task-plan). The AREA viewer (exterior, cave and map
mode) can play the original's sounds: the module's [sound catalogue](sound-catalog.md) resolves
an id or a file, the payload is admitted, and the engine decodes and plays it on one of the
original's three channels at the original's volumes. Music and ambient play through it since ARC-UI-041 ([scheme player](scheme-player.md)), positional event sounds
since ARC-UI-042 ([positional sound](positional-sound.md)), the dialogue voice since ARC-UI-043 ([dialogue voice](dialogue-voice.md)) and interface sounds since ARC-UI-044 ([interface sounds](interface-sounds.md)).

## Volume rules (Godot-free)

`Arcanum.Presentation.Audio` holds the original's arithmetic
([audio study](../research/audio-evidence.md) SN6, SN8, SN9, SN16, checked in the executable):

| Item | Rule |
| --- | --- |
| `AudioVolumes` | Effects, Voice, Music settings 0–10, default 5: the original's three option bars. A user preference, never in a save. |
| `AudioVolumeRules.ChannelVolume` | `setting × 127 / 10`, then for effects and music `× 80 / 100` (integer steps): effects and music 50 at 5 and 101 at 10, voice 63 at 5 and 127 at 10. |
| `StartVolume` / `AdjustedVolume` | A new effect starts at `volume × channel / 100`; a recalculation (listener or source move, later tasks) uses `volume × channel / 127`. Both scales are the original's. |
| `Amplitude` | A Steamwoven choice, NOT_VERIFIED against the original's mixer: a 0–127 volume maps linearly to amplitude, clamped (a fresh full effect at setting 10 computes 128). |
| `AudioVolumesCodec` | The preference text `{"version":1,"effects":E,"voice":V,"music":M}`; anything else reads as null (defaults). |

Ambient scheme sounds use the effects channel and scheme songs the music channel (SN14, SN16).
The original has no master or separate ambient bar; none is added here.

## Backend (Godot)

`ViewerAudioBackend` (`tools/terrain-viewer/Godot`) adds the buses `Effects`, `Voice` and
`Music` under Master (only those it created are removed again) and owns up to 32 stream players:

- `Play(payload, channel, volume, loop)`: an admitted WAV (PCM, through `AudioStreamWav`) or MP3
  (`AudioStreamMP3`, decoded progressively from memory) at a 0–127 volume. A looped WAV repeats
  its whole sample range, a looped MP3 the whole file. Statuses: `Playing`, `Silent` (decoded
  and started, but the engine has no output device: the Dummy driver of a headless run),
  `NotAdmitted`, `DecodeFailed`, `VoiceLimit` (no sound still within its length is stolen), `Disposed`.
  With all 32 voices busy, the one-shot furthest past its own length (and 0.1 s of output latency) in
  wall time gives up its voice (`AudioVoiceRules`, ARC-DEV-3710): an output device that takes no
  samples (a Mac asleep in dark wake) never finishes a sound, so the engine reports it playing for
  ever and the voices would stay full. Loops and fading voices are never taken.
- `Play(..., pan)`: a pan −1…1 routes the voice through one of nine panning buses of its channel (`Effects pan −4` …
  `+4`, an `AudioEffectPanner` at each quarter, sending to the channel bus; a Steamwoven choice, the original pans
  continuously). All 24 pan buses are built at start, with the three channel buses, under `AudioServer.Lock()`; none is added while sounds play, because the engine's `AddBus`/`SetBusName`/`SetBusSend` do not take the audio driver lock and a bus added during mixing crashed a packaged run on the CoreAudio thread (ARC-BUG-1396). They are removed with the others.
- `FadeOut(handle, ms)`: fades a voice to silence and releases it (25 ms for scheme songs); a stale handle is a no-op.
- `Reposition(handle, volume, pan)`: sets a live voice's volume and moves it to the pan bus of the new pan when the
  listener moves (ARC-UI-042); a stale handle is a no-op.
- Handles carry a slot and a generation: a stale handle never stops a later sound in its slot.
  `Stop`, `StopAll`, `IsPlaying`, `Volume`.
- `FlattenChannel(channel, channelVolume)`: when a setting changes, the original sets every live
  sound of that channel to the bare channel volume (SN8); the backend does the same.
- `Tick()` once per frame frees finished one-shot players. Engine thread only; a failure is a
  status and never touches game state.

`AudioVolumesStore`: the `effects volume`, `voice volume` and `music volume` lines (0–10) of the one settings file `user://arcanum.cfg`
(ARC-UI-1130; the old `audio_volumes_v1.json` is moved in once); a missing or out-of-range line loads 5 for that channel.
`AUDIO_VOLUMES_TEST_PATH` names a settings file for tests; an automated run
(self-test, native smoke) without it has no file at all and never reads or changes the owner's
setting.

## Findings of the retired audio lab (ARC-UI-002)

The synthetic audio lab (`experiments/audio-lab`) was removed on 2026-11-26, [#3385](https://github.com/Simarglok/arcanum-steamwoven/issues/3385); its code and its
[page](https://github.com/Simarglok/arcanum-steamwoven/blob/b85ea8319b017c999a58b5258f139c859026b6de/docs/audio/audio-lab.md) (limits, preference file, macOS export recipe) stay in git history.
The viewer admits payloads by the [sound payload rules](sound-catalog.md#payloads-arc-data-041), wider than the lab's.

- **Lab WAV admission (deliberately narrow, kept as a reference):** a canonical 44-byte RIFF/WAVE header, PCM16, mono or
  stereo, 8 to 48 kHz, exact sizes, block alignment and byte rate, at least one frame. Ancillary chunks, compressed WAV,
  extensions and mismatched declared lengths were refused before Godot's decoder, so an untrusted compressed WAV was never
  expanded; after `AudioStreamWav.LoadFromBuffer` the decoded length and format were checked again.
- **Lab retention limits:** 8 players, 1 MiB per encoded and per retained stream buffer, 8 MiB charged in total, no cache.
- **MP3:** the lab never verified MP3 playback (no licensed fixture). In the viewer the native smoke starts the original's
  MP3 travel music ([checks](#checks)); hearing is not checked.

## Viewer integration

- At startup the viewer creates the backend and loads the volumes (log line
  `ARC-UI-040 audio driver=… audible=… volumes=E/V/M from=…`).
- The catalogue is opened on first use for the module archive the area was read from, through
  the same content root as the script content (any map of any module), and kept until exit.
- `PlaySfx(id)` plays the original's non-positional effect: volume 127 and the centre pan (the
  plain play call), scaled by the effects channel at start (SN6).
- Palette (Ctrl+Shift+F9 / Start): **Sound test: next interface sound** plays the next of the
  original's fixed interface sounds (3008, 3009, 3010, 3011, 3002–3007, 3027, 3028; SN31) and
  reports the outcome; the palette's sound line shows the device, the three settings, the
  catalogue and the last result, and the AREA status line shows the last result.
- The palette's **Effects / Voice / Music volume** controls (ARC-UI-044) change the settings at once
  ([interface sounds and volumes](interface-sounds.md)).

## Travel music

A journey over the world map (`ViewerSoundTravelMusic.cs`, ARC-UI-5757, [reading](../research/ledger/ARC-UI-5757.md)) stops every sound
and loops `sound/music/arcanum.mp3` at the bare music volume, which the volume setting changes while it plays. The song goes on over
the waypoints and under the in-play menu. Whatever ends the journey (arrival, the player, an encounter, a script's teleport) cuts it at once; the
landing then asks for the schemes ([session](../world/session-sound-runtime.md#the-journey-over-the-world-map-arc-ui-5757)). While the journey
runs the hero counts as switched off: no critter sounds, and no NPC passes the AI gate (`AreaAiScene.HeroSwitchedOff`).
The looping sounds of the world (sceneries, eye candies) wait while a journey, a movie or the hero's death has stopped every sound (`ViewerSound.WorldSilent`):
none starts when night falls on the way, and they begin again after the landing, a refused one included.

Differences: the stop and the start have no fade of 25; a script's scheme request during a journey sounds beside the song, as in the original.

## Checks

- `tests/Arcanum.Presentation.Tests/AudioVolumesTests.cs`: channel volumes, the two scales,
  amplitude clamp, settings validation, codec.
- Self-test (headless and windowed, synthetic PCM, no original data):
  `ARC-UI-040 self-test audio PASS`: decode and start on a channel bus (`Silent` without a
  device), loop kept by `Tick`, flatten, refusals, voice limit, a one-shot past its length giving up its voice, stale handles after slot reuse,
  buses removed, the volume file at the test path.
- Native smoke on the original installation (exterior AREA and map mode):
  `ARC-UI-040 native-smoke audio PASS`: it starts from silence (ARC-UI-047: earlier stages' synthetic frames start many
  one-shot sounds at once, and a voice is freed only after its sound ends, so every voice can still be taken); the module's catalogue opens; every fixed interface sound
  resolves, is admitted, decodes and starts on the effects channel; the world-map travel music
  (an MP3 in the module folder) loops on the music channel; with an output device the music and at
  least one interface sound are still playing a few frames later; stop all leaves no voice. Hearing itself is not checked.
