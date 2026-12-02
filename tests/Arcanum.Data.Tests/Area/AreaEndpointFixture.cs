using Arcanum.Data.Area;
using Arcanum.Data.Maps;

namespace Arcanum.Data.Tests.Area;

internal static class AreaEndpointFixture
{
    /// <summary>The endpoints of the unconditional use sites in <paramref name="transitions"/> whose trigger is a static
    /// object of a sector <paramref name="core"/> accepts, ordered by sector and ordinal (ARC-DATA-036): the rule the pinned
    /// plans' endpoints are checked against.</summary>
    public static IReadOnlyList<AreaEndpoint> FromTransitions(MapTransitionSet transitions, Func<AreaSectorCoordinate, bool> core) =>
        transitions.Unconditional
            .Where(s => s.Trigger == MapTransitionTrigger.Use && s.Object is { Sector: { } sector, Prototype: not null } && core(new(sector.X, sector.Y)))
            .Select(s => new AreaEndpoint(s.Object!.Sector!.Value.Id, s.Object.Index, s.Object.Prototype!.Value, AreaEndpoints.UseSap, s.Script, s.DestinationCatalogue,
                s.DestinationRuntime, s.Arrival.X, s.Arrival.Y, s.Object.OwnIdSha256))
            .OrderBy(e => e.Sector).ThenBy(e => e.Ordinal).ToArray();
}
