using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-COMBAT-020, ARC-MAGIC-5646 (ledger TB13, VL3, VL10): when each critter of the shown map was attached to its sector's list, the one record the round's scan (<see cref="AreaRoundScan"/>) and a script's critters in vicinity
/// (<see cref="AreaUseScriptHost.CrittersInVicinity"/>) order a sector by. The original attaches at the head of the list at a creation (0x4058E0, 0x4E3980) and at a move into another sector (0x4E3A70), so a higher number is a later
/// entry and comes first; a move inside a sector keeps the place. The first <see cref="Sync"/> after a map opens is the arrival: map NPCs in their data's sector (<see cref="Loaded"/>), those saved in another one
/// (<see cref="LoadedElsewhere"/>), the map's created critters oldest to newest, the hero, then the followers from the last to the first. The original writes no entry to a save and rebuilds its lists at a load (0x40F4E0), so nothing here is
/// saved; its order of the created critters is then that of their object slots, which nothing fixes, and this one keeps them newest first on purpose (VL10). Caller-serialized; no Godot.
/// </summary>
public sealed class AreaSectorEntries
{
    /// <summary>The entry of a map NPC that stands in the sector its map data puts it in since the map opened.</summary>
    public const long Loaded = 0;

    /// <summary>The entry of a map NPC first seen in another sector than its map data's: its saved place put it there when the map opened.</summary>
    public const long LoadedElsewhere = 1;

    private const string HeroKey = "";
    private readonly Dictionary<string, (long Sector, long Entered)> _entries = new(StringComparer.Ordinal);
    private long _next = LoadedElsewhere;
    private (GameSessionOwnerIdentity? Session, int Map) _of;
    private (long Revision, long Movers, int Npcs) _seen = (-1, -1, -1);

    /// <summary>Records where the critter (null: the hero) stands; a new sector, or a critter not seen yet, takes the next entry number.</summary>
    public void Observe(string? entity, CellCoord world)
    {
        var key = entity ?? HeroKey;
        var sector = AreaCombatScan.Sector(world);
        if (_entries.TryGetValue(key, out var known) && known.Sector == sector) return;
        _entries[key] = (sector, ++_next);
    }

    /// <summary>Records a map NPC, which came with the map: first seen it has the entry of the map's opening, and only a later change of sector takes a number.</summary>
    public void ObserveLoaded(string entity, CellCoord world, CellCoord home)
    {
        if (_entries.ContainsKey(entity)) Observe(entity, world);
        else _entries[entity] = (AreaCombatScan.Sector(world), AtOpening(world, home));
    }

    /// <summary>Gives a critter not seen yet (null: the hero) the next number; one already recorded keeps its entry.</summary>
    public void Admit(string? entity, CellCoord world)
    {
        if (!_entries.ContainsKey(entity ?? HeroKey)) Observe(entity, world);
    }

    /// <summary>The critter's (null: the hero's) last entry number, <see cref="Loaded"/> when never observed.</summary>
    public long Of(string? entity) => _entries.TryGetValue(entity ?? HeroKey, out var known) ? known.Entered : Loaded;

    /// <summary>A map NPC's entry number; one never observed has the entry of the map's opening.</summary>
    public long OfLoaded(string entity, CellCoord world, CellCoord home) => _entries.TryGetValue(entity, out var known) ? known.Entered : AtOpening(world, home);

    public void Clear() { _entries.Clear(); _next = LoadedElsewhere; _of = default; _seen = (-1, -1, -1); }

    /// <summary>
    /// Records where everyone of the shown map stands now: the hero, the <paramref name="companions"/> in the group's order, the NPCs of <paramref name="ai"/> (null or another map's: none) and the critters the session created. Another
    /// session or map starts again. Called each frame and before each reading. Of what happened since the last call the moves come first and the creations last (a tile script's creature is made after the hero stepped on its tile);
    /// several moves of one frame are taken as map NPCs, created critters, the hero, then the followers from the last to the first.
    /// </summary>
    public void Sync(GameSessionOwner session, int map, CellCoord hero, IEnumerable<(string Entity, CellCoord World)> companions, AreaAiHost? ai)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(companions);
        var version = session.Version;
        if (_of != (version.Owner, map)) { Clear(); _of = (version.Owner, map); }
        var arriving = !_entries.ContainsKey(HeroKey);
        var party = companions.ToArray();
        if (ai is not null && (ai.Scene.RuntimeMap != map || !ReferenceEquals(ai.Session, session))) ai = null;
        // The NPCs' places and the created critters are session state, so nothing of theirs moved while the revision, the movers and the host's list stand.
        var seen = (version.Revision, ai?.Movers.Version ?? -1, ai?.Scene.Npcs.Count ?? -1);
        List<(string Entity, CellCoord World)> made = [];
        if (arriving || seen != _seen)
        {
            _seen = seen;
            foreach (var npc in ai?.Scene.Npcs ?? [])
                if (SessionCreatedObject.Number(npc.Entity, SessionCreatedObject.CritterPrefix) is null && !InParty(npc.Entity)) ObserveLoaded(npc.Entity, ai!.Movers.CellOf(npc.Entity, npc.Origin), npc.Origin);
            foreach (var critter in session.QueryCreatedObjects(new SessionMapId(map)).Where(o => o.Kind == SessionCreatedKind.Critter && !InParty(o.Entity)).OrderBy(o => SessionCreatedObject.Number(o.Entity)))
            {
                var at = ai?.Movers.Of(critter.Entity)?.Cell ?? session.QueryNpcPlace(critter.Entity)?.World ?? critter.Cell;
                if (arriving || _entries.ContainsKey(critter.Entity)) Observe(critter.Entity, at);
                else made.Add((critter.Entity, at));
            }
        }
        Observe(null, hero);
        for (var i = party.Length - 1; i >= 0; i--) Observe(party[i].Entity, party[i].World);
        foreach (var (entity, at) in made) Observe(entity, at);

        bool InParty(string entity) => Array.Exists(party, c => c.Entity == entity);
    }

    private static long AtOpening(CellCoord world, CellCoord home) => AreaCombatScan.Sector(world) == AreaCombatScan.Sector(home) ? Loaded : LoadedElsewhere;
}
