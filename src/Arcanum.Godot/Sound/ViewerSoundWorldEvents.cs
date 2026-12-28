using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Sound;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// World events that sound on their object's tile (docs/audio/positional-sound.md; checked in the 1.0.7.4 executable, docs/research/audio-evidence.md SN23-SN26): the looping sound of an animated scenery (0x42DA50), the busting and
// destroying of an object (0x43F1C0), the footsteps of NPCs and companions on walk and run frames 3 and 8 (0x4305D0), an item dropped from the inventory window (the release 0x575930), and the barks of NPCs: fidget (0x42CF40),
// attacking (1 attack in 4, 0x432700) and alerted (the combat approach goal, 0x4296D0). The rules are SoundCueRules and SceneryLoopSounds; the callers here read the object's sound fields and play through PlayCueAt (ARC-RENDER-1126).
internal sealed partial class ViewerSound
{
    // The looping voices of the shown map's sceneries, by entity: the begin node starts one only when it has none (0x42DA50 tests its handle).
    internal readonly Dictionary<string, ViewerAudioHandle> _sceneryVoices = new(StringComparer.Ordinal);
    // The gait frame each moving body drew last (action and frame), so a footstep sounds once per frame change.
    internal readonly Dictionary<AreaObjectKey, (ActorDiagnosticAction Action, int Frame)> _gaitFrames = [];
    // ARC-RENDER-1126 smoke observations: the begin nodes decided and the footsteps and barks of NPCs played.
    internal int _sceneryLoopStarts, _sceneryLoopStops, _npcFootsteps, _npcBarks, _breakSounds, _dropSounds;

    // ---- scenery loops (0x42DA50) ----

    /// <summary>
    /// Per frame, after the scenery host stepped: the voices of the loops that ended stop, and the loops that began or, in Steamwoven, every loop after a step of the
    /// player character or a switch are decided (<see cref="SceneryLoopSounds"/>). The begins wait in the host while there is no audio backend or catalogue.
    /// </summary>
    internal void TickSceneryLoopSounds(AreaSceneryHost host)
    {
        SceneryLoops.StopEnded(host);
        if (_audio is null || AreaSoundCatalog() is not { } catalog || _client.HeroWorldCell() is not { } pc) return;
        SceneryLoops.Tick(host, pc, _client.ObjectTargets()?.Gone(host.Session), Positional(catalog.Positional), host.Session.Rules.Sound, WorldSilent);
    }

    /// <summary>Whether something that stopped every sound of the world still stands over it: the hero's death, a movie, a journey over the world map. No looping sound of the world starts until it is gone.</summary>
    private bool WorldSilent => _client.HeroDeathCovering || _client.MovieCovering || _travelling;

    private SceneryLoopSounds? _sceneryLoops;
    private SceneryLoopSounds SceneryLoops => _sceneryLoops ??= new(new SceneryVoices(this));

    // The looping voices over the sound output, by entity.
    private sealed class SceneryVoices(ViewerSound sound) : ISceneryLoopVoices
    {
        public IReadOnlyCollection<string> Voiced => sound._sceneryVoices.Keys;
        public bool Sounds(string entity) => sound._sceneryVoices.TryGetValue(entity, out var voice) && sound._audio?.Volume(voice) is not null;

        public void Start(AreaScenerySound scenery, SoundCue cue, PositionalSize size)
        {
            if (sound.PlayCueAt(cue, scenery.X, scenery.Y, size, "scenery", loop: true).Result is not { Started: true, Handle: { } handle }) return;
            sound._sceneryVoices[scenery.Entity] = handle;
            sound._sceneryLoopStarts++;
        }

        public void Stop(string entity)
        {
            if (!sound._sceneryVoices.Remove(entity, out var voice)) return;
            sound._audio?.Stop(voice);
            sound._positionalVoices.RemoveAll(v => v.Handle == voice);
            sound._sceneryLoopStops++;
        }
    }

    /// <summary>The scenery loops' voices stop with their runs (the loop's end node 0x42DED0 stops the run's sound handle): the window moved, the map left or the loops given up.</summary>
    internal void StopSceneryVoices()
    {
        if (_audio is not null)
            foreach (var voice in _sceneryVoices.Values) { _audio.Stop(voice); _positionalVoices.RemoveAll(v => v.Handle == voice); }
        _sceneryVoices.Clear();
        _sceneryLoops?.Reset();
    }

    // ---- busting and destroying (0x43F1C0) ----

    /// <summary>
    /// A broken object's sounds (SN25): the busting sound when the break host steps carry <see cref="SessionObjectHostSteps.BustSound"/>, the
    /// destroying sound for <see cref="SessionObjectHostSteps.DestroySound"/>, on the object's tile (none for a portal or an object with no
    /// sound base, and nothing when the id has no file). The original plays it after the BUST script (OD15).
    /// </summary>
    internal void PlayObjectBreakSounds(AreaObjectRecord row, SessionObjectHostSteps steps)
    {
        if ((steps & (SessionObjectHostSteps.BustSound | SessionObjectHostSteps.DestroySound)) == 0 || _audio is null) return;
        if (row.WorldX is null || row.WorldY is null || ObjectSoundReader.Read(row).Fields is not { } fields) return;
        var (x, y) = _client.LiveWorldCell(row);
        var size = PositionalSoundRules.Size(fields.Type, fields.SceneryFlags);
        foreach (var (flag, action, kind) in new[] { (SessionObjectHostSteps.BustSound, MiscSoundAction.Busting, "busting"), (SessionObjectHostSteps.DestroySound, MiscSoundAction.Destroying, "destroying") })
        {
            if ((steps & flag) == 0 || SoundCueRules.Misc(fields.Type, fields.SoundEffect, action) is not { } cue) continue;
            if (PlayCueAt(cue, x, y, size, kind).Result?.Started == true) _breakSounds++;
        }
    }

    // ---- footsteps of NPCs and companions (0x4305D0) ----

    /// <summary>The footsteps that sounded per body while a smoke observes the stealth walk (<see cref="ISoundPort.ObserveStealthDraws"/>).</summary>
    internal readonly Dictionary<AreaObjectKey, int> _npcFootstepsOf = [];
    /// <summary>ARC-RENDER-5383: the world cell and the sound id of the last such footstep of a body.</summary>
    internal readonly Dictionary<AreaObjectKey, (CellCoord Cell, int Id)> _npcFootstepAt = [];

    /// <summary>
    /// A moving body drew frame <paramref name="frame"/> of its <paramref name="action"/> cycle at the world cell <paramref name="cell"/>: on frames 3 and 8 of a
    /// walk or run its footsteps sound (SN26; the frame number is the cycle's, not the ART's action frame), once per frame change, for a critter that is not
    /// monstrous now (critter flags undead, animal, monster or mechanical, 0x45F730; <see cref="AreaCritterFlags"/>), by the ground tile's class and the armour its art shows; no sound while the
    /// local PC is absent or off.
    /// </summary>
    internal void NoteGaitFrame(AreaObjectKey key, AreaObjectRecord row, ActorDiagnosticAction action, int frame, CellCoord cell)
    {
        if (action is not (ActorDiagnosticAction.Walk or ActorDiagnosticAction.Run)) { _gaitFrames.Remove(key); return; }
        var now = (action, frame);
        if (_gaitFrames.TryGetValue(key, out var last) && last == now) return;
        _gaitFrames[key] = now;
        if (_audio is null || !AreaCritterFlags.FootstepSounds(_scene.Session, row, frame)) return;
        if (ObjectSoundReader.Read(row).Fields is not { } fields) return;
        var cue = SoundCueRules.Critter(CritterSoundAction.Footsteps, SessionSoundCues.Critter(fields, TileSoundAt(cell.X, cell.Y)), SessionSoundCues.LocalPc(HeroSounds()));
        if (cue is null) return;
        var played = PlayCueAt(cue, cell.X, cell.Y, PositionalSize.Large, "npc footstep");
        if (played.Result?.Started != true) return;
        _npcFootsteps++;
        if (_client.ObserveStealthDraws) { _npcFootstepsOf[key] = _npcFootstepsOf.GetValueOrDefault(key) + 1; _npcFootstepAt[key] = (cell, played.Id); }
    }

    // ---- barks of the AI (0x42CF40, 0x432700, 0x4296D0) ----

    /// <summary>The world cell a grid session's body stands on (its committed chart cell).</summary>
    internal static CellCoord WorldCellCoord(AreaGridSession grid)
    {
        var world = grid.Chart.ToWorld(grid.State.CommittedCell);
        return new(checked((int)world.X), checked((int)world.Y));
    }

    /// <summary>The sound id of an NPC's alerted bark (its sound base + 5), stored by the setter when the danger update makes it hostile (<see cref="AreaAiScene.AlertedSound"/>);
    /// null without a sound base, or while the local PC is absent or off.</summary>
    internal int? AiAlertedSound(string entity)
    {
        // The danger update asks inside the session's frame step: without a backend nothing is read, and a failing audio content read changes no AI state.
        if (_audio is null || _client.AiHost is null || _client.CritterRow(entity) is not { } row) return null;
        try
        {
            return ObjectSoundReader.Read(row).Fields is { } fields
                ? SoundCueRules.Critter(CritterSoundAction.Alerted, SessionSoundCues.Critter(fields), SessionSoundCues.LocalPc(HeroSounds()))?.Id : null;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or InvalidOperationException or Arcanum.Data.DatException)
        {
            GD.Print($"ARC-RENDER-1126 alerted-sound npc={entity} unread: {error.GetType().Name} {error.Message}");
            return null;
        }
    }

    /// <summary>The fidget the AI host started for an NPC: its fidget bark at its tile (the original plays it on frame 1 of the fidget animation, which is not drawn
    /// for an NPC, so the bark sounds with the fidget's start).</summary>
    internal void PlayNpcFidgetBark(string entity) => PlayNpcBark(entity, CritterSoundAction.Fidget, "fidget bark");

    /// <summary>ARC-COMBAT-4060 (sound kind 3 at the step leaving frame 1, ledger ATB31): the hero's fidget bark on its tile; an id with no file plays nothing.</summary>
    internal void PlayHeroFidgetSound() => PlayHeroSound(CritterSoundAction.Fidget, "hero fidget bark", "ARC-COMBAT-4060 hero-fidget-sound");

    /// <summary>The hero's dying sound where its dying animation starts (ledger DA3): kind 1 for the plain fall, else the gruesome kind 2.</summary>
    internal void PlayHeroDyingSound(int animation) => PlayHeroSound(DyingSoundOf(animation), "hero dying", "ARC-RES-5784 hero-dying-sound");

    private static CritterSoundAction DyingSoundOf(int animation) => animation == AreaFallenPoses.FallDown ? CritterSoundAction.Dying : CritterSoundAction.DyingGruesome;

    private void PlayHeroSound(CritterSoundAction action, string kind, string log)
    {
        var hero = HeroSounds();
        if (_client.ActorCell() is not { } cell || SoundCueRules.Critter(action, SessionSoundCues.Critter(hero), SessionSoundCues.LocalPc(hero)) is not { } cue) return;
        var started = _audio is not null && PlayCueAt(cue, cell.X, cell.Y, PositionalSize.Large, kind).Result?.Started == true;
        GD.Print($"{log} id={cue.Id} started={started}");
    }

    /// <summary>An NPC's attack began and its roll for the attacking bark came up 1 (<see cref="AreaAiNotice.AttackBark"/>, 0x432700).</summary>
    private void PlayNpcAttackBark(string entity) => PlayNpcBark(entity, CritterSoundAction.Attacking, "attacking bark");

    /// <summary>
    /// ARC-COMBAT-5011 (the dispatcher's use sound, action 2): an NPC's attack began: its wielded weapon's use sound on the NPC, then the attacking bark when its roll came up 1 (an NPC's arrow shot starts the same way).
    /// </summary>
    internal void PlayNpcAttackStartSounds(string entity, bool bark)
    {
        if (_audio is not null && _scene.Session is { } session && _client.CombatHost?.Worn(session, entity) is { } worn && _client.CritterRow(entity) is { WorldX: not null } row
            && worn.FirstOrDefault(item => item.Slot == EquipmentSlot.Weapon && item.Entity is not null) is { Entity: { } weapon }
            && SessionSoundCues.AttackStart(EntitySounds(weapon, entity)) is { } start)
        {
            var (x, y) = _client.LiveWorldCell(row);
            PlayCueAt(start.Cue, x, y, PositionalSize.Large, "attack");
        }
        if (bark) PlayNpcAttackBark(entity);
    }

    // The critter is asked for by identity: the AI scene's list leaves out every follower of the hero, whose barks sound like any NPC's (ARC-RENDER-5886).
    private void PlayNpcBark(string entity, CritterSoundAction action, string kind)
    {
        if (_audio is null || _client.CritterRow(entity) is not { WorldX: not null } row || ObjectSoundReader.Read(row).Fields is not { } fields) return;
        if (SoundCueRules.Critter(action, SessionSoundCues.Critter(fields), SessionSoundCues.LocalPc(HeroSounds())) is not { } cue) return;
        var (x, y) = _client.LiveWorldCell(row);
        if (PlayCueAt(cue, x, y, PositionalSize.Large, kind).Result?.Started == true) _npcBarks++;
    }

    /// <summary>A sound id a goal asked for on an NPC (the alerted bark of the approach goal): played on its tile, nothing without an audio backend.</summary>
    internal void PlayNpcSoundId(string entity, int? id, string kind)
    {
        if (_audio is null || id is not { } sound || _client.CritterRow(entity) is not { WorldX: not null } row) return;
        var (x, y) = _client.LiveWorldCell(row);
        if (PlayCueAt(new SoundCue(sound), x, y, PositionalSize.Large, kind).Result?.Started == true) _npcBarks++;
    }

    // ---- item drop (the release 0x575930) ----

    /// <summary>The sound facts of an item the hero is about to drop (read before the drop moves it): null for the coins, which sound as gold, and for an item whose
    /// facts do not read.</summary>
    internal SoundItem? DropSoundFacts(string item) =>
        item == SessionHeroGrid.GoldEntity ? new SoundItem(0, 0, 0, SoundCueRules.GoldDescription) : EntitySounds(item) is { } fields ? SessionSoundCues.Item(fields) : null;

    /// <summary>An item the hero dropped to the ground from the inventory window: its drop sound (5960 + material class, gold 5968), not positional, as the original's
    /// release of a held item plays it (0x41B780).</summary>
    internal void PlayDroppedItemSound(SoundItem? sounding)
    {
        if (_audio is null || sounding is null || SoundCueRules.Item(ItemSoundAction.Drop, sounding) is not { } cue) return;
        if (PlayInterfaceSound(cue.Id, "item dropped")) _dropSounds++;
    }

    /// <summary>An item released in its window or on the hotkey bar plays its drop sound once, and the occupant a wear move put on the cursor its pickup sound after it
    /// (<see cref="AreaInventoryDrag.ReleaseSounds"/>). Null plays nothing (a skill or a spell of the bar).</summary>
    internal void PlayReleasedItemSounds(string? item, AreaInventoryDropKind kind = AreaInventoryDropKind.PutBack, EquipmentMutationResult? result = null)
    {
        if (item is null) return;
        var (dropped, pickedUp) = AreaInventoryDrag.ReleaseSounds(kind, result);
        if (dropped) PlayDroppedItemSound(DropSoundFacts(item));
        if (pickedUp is not null) PlayTakenItemSound(pickedUp);
    }
}
