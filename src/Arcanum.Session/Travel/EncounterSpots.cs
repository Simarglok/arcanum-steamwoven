using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Travel;

namespace Arcanum.Session;

/// <summary>Where a random encounter's creature stands and faces (0x559260 after the build, ledger PO18, R5778-1, R5778-2): the blocked-tile search, the other critter's tile and the turn toward the place of the roll.</summary>
internal static class EncounterSpots
{
    /// <summary>
    /// The tile a creature made on <paramref name="spot"/> ends on, or null when it is destroyed. A blocked spot is searched again with six steps in a drawn direction and the new tile must not be blocked either;
    /// a tile with a critter on it (the host's, or one of <paramref name="taken"/>, this roll's own) destroys the creature. The search starts at the hero's tile. During a journey that is the tile the party left, far from
    /// the marker: Original keeps it (<see cref="TravelRuleProfile.EncounterSearchStartsAtHero"/>), Steamwoven searches round the place of the roll.
    /// </summary>
    public static CellCoord? Settle(SessionEncounterSite site, TravelRuleProfile rules, CellCoord spot, HashSet<CellCoord> taken, SessionDropRolls rolls)
    {
        if (site.Blocked?.Invoke(spot) == true)
        {
            var (centre, drops) = !rules.EncounterSearchStartsAtHero && site.RollDropMap is { } round ? (RollCell(site), round) : (site.HeroCell, site.DropMap);
            CellCoord? moved = null;
            if (drops is not null)
            {
                try { moved = DropPlacementRules.PlaceOnce(centre, EncounterRules.Ring, DropOwner.PcSide, new WithTaken(drops, taken), rolls.Roll(DropRoll.Direction, 0, DropPlacementRules.MaxDirection)); }
                catch (SessionDropRolls.ExhaustedException) { }
            }
            // The search may end where it began (a direction in place, no path): the tile is asked of the map that was searched, which knows who stands at its centre.
            if (moved is not { } relocated || site.Blocked(relocated) || drops!.HasCritter(relocated)) return null;
            spot = relocated;
        }
        return taken.Add(spot) && (site.Critter?.Invoke(spot) ?? site.DropMap?.HasCritter(spot)) != true ? spot : null;
    }

    /// <summary>The creature is turned from the tile it ends on toward the place of the roll (the hero's tile, or the marker of a journey).</summary>
    /// <remarks>Executable: 0x559260 calls 0x4B8D50, then 0x502930 and 0x43EB30.</remarks>
    public static NeighborDirection Facing(SessionEncounterSite site, CellCoord spot) => (NeighborDirection)LineOfFireRules.Rotation(spot, RollCell(site));

    /// <summary>The standpoints recorded for a creature made on <paramref name="spot"/> that stands on <paramref name="tile"/>: under Original the spot it was moved off, day and night (ledger R6996-1,
    /// <see cref="TravelRuleProfile.MovedEncounterCreatureKeepsBlockedHome"/>); none for a creature that was not moved and under Steamwoven, where its row's own, the tile it stands on, hold.</summary>
    public static IReadOnlyList<MapChangeEdit> Home(TravelRuleProfile rules, SessionMapId map, string entity, CellCoord spot, CellCoord tile)
    {
        if (spot == tile || !rules.MovedEncounterCreatureKeepsBlockedHome) return [];
        var home = SessionNpcStandpoint.Pack((uint)spot.X, (uint)spot.Y);
        return [new(map, SessionNpcStandpoint.Key(entity, day: true), home), new(map, SessionNpcStandpoint.Key(entity, day: false), home)];
    }

    // The creatures this roll made already stand on their tiles, which the host's map does not know yet: the walk of the search goes past them.
    private sealed class WithTaken(IDropMap map, HashSet<CellCoord> taken) : IDropMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => map.Step(from, rotation);
        public DropPath Path(CellCoord from, CellCoord to, DropOwner owner) => map.Path(from, to, owner);
        public bool HasCritter(CellCoord cell) => taken.Contains(cell) || map.HasCritter(cell);
    }

    private static CellCoord RollCell(SessionEncounterSite site) => new(checked((int)site.Place.Location.X), checked((int)site.Place.Location.Y));
}
