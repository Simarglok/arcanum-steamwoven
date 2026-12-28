namespace Arcanum.Data.Lighting;

/// <summary>Where the light of a door or window is taken (docs/research/ledger/ARC-RENDER-6385.md): the tile next to the portal's own whose class gives the
/// ambient (a step of 0, 0 is the own tile) and the screen point, from that tile's centre, at which the lights count.</summary>
public readonly record struct PortalLightPoint(int StepX, int StepY, int FromCentreX, int FromCentreY)
{
    /// <summary>
    /// The portal branch of the object colour function (0x4DC210): the middle of the tile edge the portal stands in, on the side the view shows. An even
    /// rotation counts as the odd one above it. The two far edges (1, 7) are seen from the portal's own tile, the two near ones (3, 5) from the tile beyond
    /// the edge, so a shutter in an outer wall takes the light of the street and not of the room.
    /// </summary>
    [OriginalFunction(0x4DC210, OriginalFunctionScope.Partial)]
    public static PortalLightPoint Of(int rotation) => (rotation | 1) switch
    {
        1 => new(0, 0, 20, -10),
        3 => new(0, 1, -20, -10),
        5 => new(1, 0, 20, -10),
        7 => new(0, 0, -20, -10),
        _ => throw new ArgumentOutOfRangeException(nameof(rotation)),
    };
}
