using Arcanum.Data.Terrain;

namespace Arcanum.World;

/// <summary>
/// The rectangle of what is drawn over and under an object (its eye candy: fore and back overlays, underlays), as the original's rectangle builder 0x443620 makes it for them (ledger R5832-2, R5832-3, R6240-1): the scale percent, then the
/// half of a shrunk object, then the anchor, and last the drop of a wading one. The rectangle of the body itself (0x43DFD0) has the same drop (<see cref="AreaBodyStyleRules.Sink"/>).
/// </summary>
public static class AreaOverlayPartRules
{
    /// <summary>The object flags (<c>obj_f_flags</c>): the object stands in water, and it walks on water (which takes the wading away).</summary>
    public const uint Wading = 0x20000, WalksOnWater = 0x40000;

    /// <summary>The pixels a part of a wading object stands lower, whatever the object's size (0x443620 for overlays, 0x443880 for the hover rings).</summary>
    public const int WadingShift = 15;

    /// <summary>Whether these object flags say the object wades: it stands in water and does not walk on it.</summary>
    public static bool Wades(uint objectFlags) => (objectFlags & (Wading | WalksOnWater)) == Wading;

    /// <summary>Whether they say that it stands on a water tile and walks on the water.</summary>
    public static bool WalksOverWater(uint objectFlags) => (objectFlags & (Wading | WalksOnWater)) == (Wading | WalksOnWater);

    /// <summary>How many pixels lower a part of an object is drawn that wades or not.</summary>
    public static int WadingDrop(bool wades) => wades ? WadingShift : 0;

    /// <summary>
    /// One part, given as <paramref name="full"/> at its art's own size about the object's anchor, drawn for an object whose flags now are <paramref name="objectFlags"/>, in the original's order: the percent (<see cref="Percent"/>) of the size
    /// about the anchor, the shrunk half (<see cref="Shrink"/>), the wading drop, which is not halved. The drop moves the rectangle and leaves <see cref="AreaDrawCommand.Hot"/> as it is.
    /// </summary>
    /// <param name="objectScale">The object's own scale in percent (<see cref="AreaScenePlan.ScaleOf"/>).</param>
    /// <param name="artPercent">The percent of the part's art id (its scale index).</param>
    /// <param name="underlay">Whether the part is an underlay (object field 8).</param>
    /// <param name="cropsUnderlay">Whether the underlay of a shrunk object is cut instead of scaled (the rule switch <c>ShrunkUnderlayIsCropped</c>).</param>
    public static AreaDrawCommand PlacePart(AreaDrawCommand full, int objectScale, int artPercent, uint objectFlags, bool underlay, bool cropsUnderlay)
    {
        ArgumentNullException.ThrowIfNull(full);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(objectScale);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(artPercent);
        var part = Scale(full, Percent(objectScale, artPercent, underlay));
        if (AreaObjectFlags.IsShrunk(objectFlags)) part = Shrink(part, underlay, cropsUnderlay);
        var at = part.Destination;
        return part with { Destination = new TerrainRect(at.X, checked(at.Y + WadingDrop(Wades(objectFlags))), at.Width, at.Height) };
    }

    /// <summary>The percent a part is drawn at: the object's scale times the art's, a fraction of a percent dropped (0x44366E). An underlay does not take the object's scale: the object draw gives 100 for it (0x43B6A1, ledger EC12).</summary>
    public static int Percent(int objectScale, int artPercent, bool underlay) => underlay ? artPercent : checked(objectScale * artPercent) / 100;

    /// <summary>A width, height or hotspot coordinate at <paramref name="percent"/>, rounded to the nearest whole pixel and from the middle to the even one, in single precision like the original (0x4436AE).</summary>
    public static int Scaled(int value, int percent)
    {
        if (percent == 100) return value;
        var factor = (float)(percent * 0.01f);
        return (int)MathF.Round((float)(value * factor), MidpointRounding.ToEven);
    }

    private static AreaDrawCommand Scale(AreaDrawCommand full, int percent)
    {
        if (percent == 100 || full.Hot is not { } hot) return full;
        var at = full.Destination;
        var scaled = (X: Scaled(hot.X, percent), Y: Scaled(hot.Y, percent));
        return full with
        {
            Destination = new TerrainRect(checked(at.X + hot.X - scaled.X), checked(at.Y + hot.Y - scaled.Y), Math.Max(1, Scaled(at.Width, percent)), Math.Max(1, Scaled(at.Height, percent))),
            Hot = scaled,
        };
    }

    /// <summary>
    /// A part of a shrunk object as the object draw places it (ledger R5832-1 to R5832-3). A foreground or background part (fields 6 and 7) is scaled to half about its hotspot like the body (<see cref="AreaBodyStyleRules.Shrink"/>). An underlay
    /// (field 8) gets the halved rectangle too, but the original does not scale its source: with <paramref name="cropsUnderlay"/> the top left quarter of the frame is drawn there at full size, else the whole frame at half size.
    /// </summary>
    private static AreaDrawCommand Shrink(AreaDrawCommand part, bool underlay, bool cropsUnderlay)
    {
        var half = AreaBodyStyleRules.Shrink(part);
        return !underlay || !cropsUnderlay || part.Hot is null ? half
            : half with { Source = new TerrainRect(part.Source.X, part.Source.Y, half.Destination.Width, half.Destination.Height) };
    }
}
