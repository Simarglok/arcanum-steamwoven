using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Content;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Sound;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// Positional event sounds of the area view (docs/audio/positional-sound.md). The event rules choose a cue; it plays on the object's tile with the original's attenuation and pan around a listener at the tile in the centre of the view,
// and every live positional sound is recalculated when that tile changes. Here: the hero's footsteps, a pickup from the ground, the sounds of an attack (use, bark, out of ammunition, hit, critical, miss) and the dying bark (ARC-UI-042).
internal sealed partial class ViewerSound
{
    private sealed record PositionalVoice(ViewerAudioHandle Handle, SoundPoint Point, PositionalSize Size);

    private readonly List<PositionalVoice> _positionalVoices = [];
    internal SoundPoint? _soundListener;
    // The view-centre tile the listener last followed: an effects volume change moves the listener to the PC (SN7) until the
    // view's tile changes again.
    private SoundPoint? _viewListenerTile;
    internal (string Module, ContentPrototypes? Prototypes, TileSoundTable? Tiles, string Detail)? _cueContent;
    private (AreaSnapshot Snapshot, Dictionary<(long X, long Y), uint> Art)? _tileArt;
    private readonly Dictionary<int, ObjectSoundFields?> _prototypeSounds = [];
    private readonly Dictionary<int, SoundPayload> _cuePayloads = [];
    internal readonly Dictionary<string, int> _cuePlays = new(StringComparer.Ordinal);
    private (int Frame, ActorDiagnosticAction Action)? _stepFrame;
    internal string? _cueNotice;
    private const int MaxCuePayloads = 256;

    /// <summary>The prototype index and the tile sound classes of the area's module, opened once over the catalogue's stack.</summary>
    internal (ContentPrototypes? Prototypes, TileSoundTable? Tiles) CueContent()
    {
        if (_client.Arguments?.ModulePath is not { } module || SoundCatalogFor(module) is null || _soundContent?.Stack is not { } stack) return (null, null);
        if (_cueContent is { } cached && cached.Module == module) return (cached.Prototypes, cached.Tiles);
        var prototypes = ContentPrototypes.Open(stack);
        var tiles = TileSoundTable.Open(stack);
        var detail = $"{prototypes.Numbers.Count} prototypes, tiles {tiles.Status}";
        GD.Print($"ARC-UI-042 cue content {detail}");
        _cueContent = (module, prototypes, tiles.Table, detail);
        return (prototypes, tiles.Table);
    }

    /// <summary>The scene goes: the art of its ground, read for the sound of a tile, goes with it.</summary>
    internal void ForgetSceneTiles() => _tileArt = null;

    private void ReleaseCueContent()
    {
        _cueContent = null; _tileArt = null; _prototypeSounds.Clear(); _cuePayloads.Clear();
    }

    private void StopPositionalSound() { _positionalVoices.Clear(); _sceneryVoices.Clear(); _eyeCandyVoices.Clear(); _gaitFrames.Clear(); _soundListener = null; _viewListenerTile = null; _stepFrame = null; }

    internal static PositionalProfile Positional(SoundPositionalProfile profile)
    {
        static PositionalRange Range(SoundSizeParameters size) => new(size.MinRadius, size.MaxRadius, size.MaxVolumePercent);
        return new(Range(profile.Small), Range(profile.Medium), Range(profile.Large), Range(profile.ExtraLarge), profile.MinPanDistance, profile.MaxPanDistance);
    }

    internal ObjectSoundFields? PrototypeSounds(int prototype)
    {
        if (_prototypeSounds.TryGetValue(prototype, out var cached)) return cached;
        var fields = CueContent().Prototypes is { } prototypes ? ObjectSoundReader.ReadPrototype(prototypes.Read, prototype).Fields : null;
        _prototypeSounds[prototype] = fields;
        return fields;
    }

    /// <summary>The hero's sound fields from its prototype with the sound base of its race and gender (ARC-COMBAT-4060: the original's race and
    /// gender set writes it, so a new character does not sound like the generic prototype); without a hero, a PC with no sound base and
    /// no armour, so its footsteps still follow the ground.</summary>
    private ObjectSoundFields HeroSounds()
    {
        var hero = _scene.Session?.QueryHero();
        var fields = SessionSoundCues.Hero(hero, hero is null ? null : PrototypeSounds(hero.Prototype));
        return _travelling ? fields with { Flags = fields.Flags | SessionSoundCues.OffFlag } : fields;
    }

    /// <summary>The sound fields of an item or NPC by entity: a kit item from its prototype, anything else from its map row. ARC-DEV-315: an item the
    /// session made (the hero's, one lying on the ground, one added to <paramref name="holder"/>) has no row and is a copy of its prototype, so its
    /// prototype's (<see cref="AreaMadeItems"/>).</summary>
    internal ObjectSoundFields? EntitySounds(string entity, string? holder = null)
    {
        if (_scene.Session is { } session && session.QueryHeroKit().FirstOrDefault(k => k.Entity == entity) is { Entity: not null } kit)
            return PrototypeSounds(kit.Kind.Prototype);
        if (_client.EntityRow(entity) is { } row) return ObjectSoundReader.Read(row).Fields;
        return _scene.Session is { } made && AreaMadeItems.Prototype(made, entity, holder) is { } prototype ? PrototypeSounds(prototype) : null;
    }

    /// <summary>The footstep class of the ground tile at a world cell (the area's terrain), or null.</summary>
    internal int? TileSoundAt(long x, long y)
    {
        if (_scene.Area is not { } area || CueContent().Tiles is not { } tiles) return null;
        if (_tileArt is not { } art || !ReferenceEquals(art.Snapshot, area.Snapshot))
        {
            var map = new Dictionary<(long, long), uint>();
            foreach (var tile in area.Snapshot.Terrain) map.TryAdd((tile.WorldX, tile.WorldY), tile.RawArt);
            _tileArt = art = (area.Snapshot, map);
        }
        return art.Art.TryGetValue((x, y), out var raw) ? tiles.SoundClass(raw) : null;
    }

    /// <summary>The listener: the tile at the centre of the view (SN7), in world cells.</summary>
    private SoundPoint? ViewListener()
    {
        if (_client.Camera is null || _scene.Actor.Session is not AreaGridSession grid) return null;
        var cell = AreaSoundListener.ChartCell(_client.Camera.State.X, _client.Camera.State.Y);
        var world = grid.Chart.ToWorld(cell);
        return PositionalSoundRules.Point(world.X, world.Y);
    }

    /// <summary>Per frame: the listener follows the view; when its tile changes every live positional sound takes the new volume
    /// (scaled by the channel / 127, the original's recalculation) and pan.</summary>
    private void TickPositionalSound()
    {
        if (_audio is null || AreaSoundCatalog() is not { } catalog) return;
        _positionalVoices.RemoveAll(v => _audio.Volume(v.Handle) is null);
        TickFootsteps();
        if (ViewListener() is not { } listener || listener == _viewListenerTile) return;
        _viewListenerTile = listener;
        MoveSoundListener(listener, catalog);
    }

    internal void MoveSoundListener(SoundPoint listener, SoundCatalog catalog)
    {
        _soundListener = listener;
        if (_audio is null) return;
        var profile = Positional(catalog.Positional);
        var effects = AudioVolumeRules.ChannelVolume(_audioVolumes, AudioChannel.Effects);
        foreach (var voice in _positionalVoices)
        {
            var level = PositionalSoundRules.Level(voice.Point, listener, profile, voice.Size);
            _audio.Reposition(voice.Handle, AudioVolumeRules.AdjustedVolume(level.Volume, effects), PositionalSoundRules.Pan(level.Balance));
        }
    }

    /// <summary>Plays <paramref name="cue"/> on the world cell (<paramref name="x"/>, <paramref name="y"/>): the variant drawn
    /// with the audio generator, the material fallback of a weapon hit (an empty record falls back only in the Steamwoven
    /// setting, rule SN23), the start volume and pan from the listener. Returns the id and what the backend did.</summary>
    internal (int Id, ViewerAudioResult? Result) PlayCueAt(SoundCue cue, long x, long y, PositionalSize size, string kind, bool loop = false)
    {
        if (_audio is null || AreaSoundCatalog() is not { } catalog) return (cue.Id, null);
        var emptyFallsBack = _scene.Session?.Rules.Sound.EmptyHitRecordSilent != true;
        var id = SoundCueRules.Choose(cue, i => catalog.ResolveSfx(i).Status switch
        {
            SfxStatus.Named => SoundIdState.Named,
            SfxStatus.EmptyRecord => SoundIdState.EmptyRecord,
            _ => SoundIdState.Unknown,
        }, _audioRandom.Next, emptyFallsBack);
        var sfx = catalog.ResolveSfx(id);
        if (!sfx.Playable) { _cueNotice = $"{kind} {id}: {sfx.Status}"; return (id, null); }
        if (!_cuePayloads.TryGetValue(id, out var payload))
        {
            payload = catalog.OpenPayload(sfx.File!);
            if (_cuePayloads.Count >= MaxCuePayloads) _cuePayloads.Clear();
            _cuePayloads[id] = payload;
        }
        var point = PositionalSoundRules.Point(x, y);
        var listener = _soundListener ??= ViewListener() ?? point;
        var level = PositionalSoundRules.Level(point, listener, Positional(catalog.Positional), size);
        var volume = AudioVolumeRules.StartVolume(level.Volume, AudioVolumeRules.ChannelVolume(_audioVolumes, AudioChannel.Effects));
        var result = _audio.Play(payload, AudioChannel.Effects, volume, loop, pan: PositionalSoundRules.Pan(level.Balance));
        if (result.Handle is { } handle) _positionalVoices.Add(new(handle, point, size));
        if (result.Started) _cuePlays[kind] = _cuePlays.GetValueOrDefault(kind) + 1;
        _cueNotice = $"{kind} {id}: {result.Status} volume {level.Volume} balance {level.Balance}";
        return (id, result);
    }

    /// <summary>The hero's footsteps on frames 3 and 8 of its walk or run (SN26).</summary>
    private void TickFootsteps()
    {
        if (_scene.Actor.Session is not AreaGridSession grid) { _stepFrame = null; return; }
        var current = (_scene.Actor.CurrentFrame, _scene.Actor.State.Action);
        if (_stepFrame == current) return;
        _stepFrame = current;
        if (current.Action is not (ActorDiagnosticAction.Walk or ActorDiagnosticAction.Run) || !SoundCueRules.FootstepFrame(current.CurrentFrame)) return;
        PlayHeroFootstep(grid);
    }

    internal (int Id, ViewerAudioResult? Result)? PlayHeroFootstep(AreaGridSession grid)
    {
        var cell = grid.Chart.ToWorld(grid.State.CommittedCell);
        var hero = HeroSounds();
        var cue = SoundCueRules.Critter(CritterSoundAction.Footsteps, SessionSoundCues.Critter(hero, TileSoundAt(cell.X, cell.Y)), SessionSoundCues.LocalPc(hero));
        return cue is null ? null : PlayCueAt(cue, cell.X, cell.Y, PositionalSize.Large, "footstep");
    }

    /// <summary>A pickup from the ground: the item's pickup sound on the picker (the local PC).</summary>
    internal void PlayPickupSound(string item)
    {
        if (_client.ActorCell() is not { } cell || EntitySounds(item) is not { } fields) return;
        if (SoundCueRules.Item(ItemSoundAction.Pickup, SessionSoundCues.Item(fields)) is { } cue) PlayCueAt(cue, cell.X, cell.Y, PositionalSize.Large, "pickup");
    }

    private ObjectSoundFields? HeroWeaponSounds() =>
        _scene.Session?.QueryEquipment().Worn.FirstOrDefault(w => w.Slot == EquipmentSlot.Weapon) is { Entity: { } entity } ? EntitySounds(entity) : null;

    /// <summary>An attack starts: the weapon's use sound on the hero and, when the attack sound roll is 1, its attacking bark.</summary>
    internal void PlayAttackStartSounds(int? attackSoundRoll)
    {
        if (_client.ActorCell() is not { } cell) return;
        var weapon = HeroWeaponSounds();
        if (SoundCueRules.AttackStart(false, weapon is null ? null : SessionSoundCues.Item(weapon)) is { } start) PlayCueAt(start.Cue, cell.X, cell.Y, PositionalSize.Large, "attack");
        var hero = HeroSounds();
        if (attackSoundRoll == 1 && SoundCueRules.Critter(CritterSoundAction.Attacking, SessionSoundCues.Critter(hero), SessionSoundCues.LocalPc(hero)) is { } bark)
            PlayCueAt(bark, cell.X, cell.Y, PositionalSize.Large, "bark");
    }

    /// <summary>
    /// ARC-COMBAT-2698 (0x4B3170 → 0x4F0BF0 code 3, 0x41B930): the dispatcher's ammunition refusal plays the weapon's out-of-ammunition sound (its sound base + 7) once, on the thrower, and prints or floats no text
    /// (the ledger's "message code 3" is this sound). <paramref name="weapon"/> is the refused weapon's sound fields, read before it left the thrower; nothing plays for an item without a sound base or without an audio backend.
    /// </summary>
    internal void PlayAmmunitionRefusalSound(ObjectSoundFields? weapon, long x, long y)
    {
        if (_audio is null || weapon is null) return;
        if (SoundCueRules.AttackStart(true, SessionSoundCues.Item(weapon)) is { } cue) PlayCueAt(cue.Cue, x, y, PositionalSize.Large, "out of ammunition");
    }

    /// <summary>
    /// ARC-COMBAT-2710 (the attack dispatcher's no-ammunition branch, ledger TW8): the hero's ordinary attack (critter, object or wall, melee or ranged) the ammunition check refused plays the wielded weapon's out-of-ammunition sound on the hero, beside the use sound
    /// the swing's start already played. Call it before the auto switch (<see cref="TerrainViewerApp.HeroOutOfAmmunition"/>) changes the wielded weapon; any other refusal or outcome plays nothing.
    /// </summary>
    internal void PlayHeroAmmunitionRefusalSound(AttackRefusal? refusal)
    {
        if (_audio is null || _client.ActorCell() is not { } cell || SessionSoundCues.AmmunitionRefusal(refusal, HeroWeaponSounds()) is not { } cue) return;
        PlayCueAt(cue.Cue, cell.X, cell.Y, PositionalSize.Large, "out of ammunition");
    }

    /// <summary>ARC-COMBAT-2710: an NPC's ordinary attack the ammunition check refused plays its wielded weapon's out-of-ammunition sound on the NPC (the weapon is still in its hand: a refusal changes nothing).</summary>
    internal void PlayNpcAmmunitionRefusalSound(string npc, AttackRefusal? refusal)
    {
        if (_audio is null || refusal != AttackRefusal.OutOfAmmunition || _scene.Session is not { } session || _client.CombatHost?.Worn(session, npc) is not { } worn || _client.EntityRow(npc) is not { WorldX: not null } row) return;
        if (worn.FirstOrDefault(item => item.Slot == EquipmentSlot.Weapon && item.Entity is not null) is not { Entity: { } weapon }) return;
        var (x, y) = _client.LiveWorldCell(row);
        PlayAmmunitionRefusalSound(EntitySounds(weapon, npc), x, y);
    }

    /// <summary>
    /// ARC-UI-5858 (audio study SN41; 0x4B3770, 0x4B2F60 → 0x4F0BF0, 0x4F0ED0): the result sounds of an attack of the hero (<paramref name="attacker"/> null) or of an NPC, a companion included, on a critter, an object or a wall
    /// (<see cref="SessionSoundCues.Result"/>): on the attacker, a critical hit's bark on the target. One that <paramref name="flies"/> sounds when its projectile strikes. <paramref name="target"/> is null for the hero; a target or an attacker whose row is not found gives no sound.
    /// </summary>
    internal void PlayStrikeSounds(string? attacker, AreaStrikeWeapon? weapon, AreaObjectRecord? target, string targetEntity, AttackResolution? resolution, bool flies)
    {
        if (_audio is null || flies || resolution is not { Refusal: AttackRefusal.None }) return;
        if (target is null && targetEntity != Arcanum.Simulation.Ai.AiSchedulerRules.Pc) return;
        var attackerRow = attacker is null ? null : _client.EntityRow(attacker);
        if (StrikeCell(attacker is null, attackerRow) is not { } from) return;
        var cues = SessionSoundCues.Result(resolution, flies,
            weapon is null ? null : EntitySounds(weapon.Entity, attacker) ?? (weapon.Prototype is { } prototype ? PrototypeSounds(prototype) : null),
            StrikeFields(target), WornArmorSounds(target is null ? null : targetEntity), StrikeFields(attackerRow), WornArmorSounds(attacker), SessionSoundCues.LocalPc(HeroSounds()));
        var played = new List<int>();
        foreach (var placed in cues)
            if ((placed.Source == SoundCueSource.Target ? StrikeCell(target is null, target) : from) is { } at)
                played.Add(PlayCueAt(placed.Cue, at.X, at.Y, PositionalSize.Large, attacker is null ? "attack" : "npc attack").Id);
        GD.Print($"ARC-UI-5858 strike-sound attacker={attacker ?? "hero"} target={targetEntity} weapon={weapon?.Entity ?? "none"} outcome={resolution.Outcome} ids={string.Join(",", played)}");
    }

    internal void PlayObjectStrikeSounds(string? attacker, AreaStrikeWeapon? weapon, AreaObjectRecord struck, SessionObjectAttackResult result) =>
        PlayStrikeSounds(attacker, weapon, struck, $"{struck.Type}:{struck.Key.SourceIndex}", result.Resolution, result.Shots.Count > 0);

    /// <summary>The hit of a trap's shot on <paramref name="struck"/> (<see cref="SessionSoundCues.TrapShotHit"/>), heard from the shooter object's cell. The hero comes as the projectiles' own row for it.</summary>
    internal void PlayTrapShotHitSound(string shooter, CellCoord from, AreaObjectRecord struck)
    {
        if (_audio is null) return;
        var target = struck.Key == AreaProjectileFlights.HeroRow.Key ? null : struck;
        var critter = target is null || target.Type is SoundCueRules.PcType or SoundCueRules.NpcType;
        var armor = critter ? WornArmorSounds(target is null ? null : AreaConversationState.EntityId(target)) : null;
        if (SessionSoundCues.TrapShotHit(StrikeFields(target), armor) is not { } placed) return;
        var played = PlayCueAt(placed.Cue, from.X, from.Y, PositionalSize.Large, "trap shot");
        GD.Print($"ARC-UI-5865 trap-shot-sound shooter={shooter} at={from.X},{from.Y} struck={struck.Type}:{struck.Key.SourceIndex} id={played.Id}");
    }

    // The live cell and the sound fields of an attack's side: the hero's for no row.
    private (long X, long Y)? StrikeCell(bool hero, AreaObjectRecord? row) =>
        hero ? _client.ActorCell() is { } cell ? (cell.X, cell.Y) : null : row is { WorldX: not null, WorldY: not null } ? _client.LiveWorldCell(row) : null;

    private ObjectSoundFields? StrikeFields(AreaObjectRecord? row) => row is null ? HeroSounds() : ObjectSoundReader.Read(row).Fields;

    /// <summary>The body armour the hero (null) or a critter wears, which a hit on it sounds on; ARC-DEV-315: by entity, so a made armour (no row) sounds through its prototype too.</summary>
    private ObjectSoundFields? WornArmorSounds(string? critter)
    {
        if (_scene.Session is not { } session) return null;
        if (critter is null) return session.QueryEquipment().Worn.FirstOrDefault(w => w.Slot == EquipmentSlot.Armor) is { Entity: { } worn } ? EntitySounds(worn) : null;
        if (_client.CombatHost?.WornArmorEntity(session, critter) is not { } armor) return null;
        return _client.CombatHost.WornArmor(session, critter) is { } row ? ObjectSoundReader.Read(row).Fields : EntitySounds(armor, critter);
    }

    // The deaths whose bark played (by death time), so the attack's own call and the dying animation's start (any killer) play it once.
    internal readonly Dictionary<(int Map, string Entity), long?> _dyingBarked = [];

    /// <summary>The bodies that lie there are seen for the first time under this game and map: every death may be heard again.</summary>
    internal void ForgetDyingBarks() => _dyingBarked.Clear();

    /// <summary>
    /// ARC-DEV-296 (B38, SN26): an NPC's dying bark, played where the dying animation starts (<c>AGbeginAnimDying</c>, 0x42D570), so for
    /// any death whoever dealt it (a spell, a follower, a burn); type 1 for the fall-down death, else type 2 (gruesome). Once per death.
    /// </summary>
    internal void PlayDyingBark(string entity, AreaObjectRecord row, int animation, long? deathMs)
    {
        var key = (_scene.CurrentMap, entity);
        if (_dyingBarked.TryGetValue(key, out var seen) && seen == deathMs) return;
        _dyingBarked[key] = deathMs;
        if (_client.ActorCell() is null || ObjectSoundReader.Read(row).Fields is not { } fields || row.WorldX is null || row.WorldY is null) return;
        // Where it dies, not its map cell: the AI may have walked it.
        var (x, y) = _client.LiveWorldCell(row);
        var action = animation == AreaFallenPoses.FallDown ? CritterSoundAction.Dying : CritterSoundAction.DyingGruesome;
        if (SoundCueRules.Critter(action, SessionSoundCues.Critter(fields), SessionSoundCues.LocalPc(HeroSounds())) is { } cue)
            PlayCueAt(cue, x, y, PositionalSize.Large, "dying");
    }

    private string CueStatus() => _cuePlays.Count == 0 && _cueNotice is null ? ""
        : $" | event sounds: {string.Join(", ", _cuePlays.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key} {p.Value}"))}{(_cueNotice is null ? "" : $" (last {_cueNotice})")}";
}
