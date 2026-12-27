using Arcanum.Data.Terrain;
using Arcanum.Simulation;

namespace Arcanum.World;

/// <summary>
/// The rectangle of what is drawn over and under an object (its eye candy: fore and back overlays, underlays), as the original's rectangle builder 0x443620 makes it for them (ledger R5832-2, R5832-3, R6240-1): the scale percent, then the
/// half of a shrunk object, then the anchor, and last the drop of a wading one. The rectangle of the body itself (0x43DFD0) has no such drop.
/// </summary>
public static class AreaOverlayPartRules
{
    /// <summary>The object flags (<c>obj_f_flags</c>): the object stands in water, and it walks on water (which takes the wading away).</summary>
    public const uint Wading = 0x20000, WalksOnWater = 0x40000;

    /// <summary>The pixels a part of a wading object stands lower, whatever the object's size (0x443620 for overlays, 0x443880 for the hover rings).</summary>
    public const int WadingShift = 15;

    /// <summary>Whether these object flags say the object wades: it stands in water and does not walk on it.</summary>
    public static bool Wades(uint objectFlags) => (objectFlags & (Wading | WalksOnWater)) == Wading;

    /// <summary>How many pixels lower a part of an object is drawn that wades or not.</summary>
    public static int WadingDrop(bool wades) => wades ? WadingShift : 0;

    /// <summary>
    /// One part, given as <paramref name="full"/> at its art's own size about the object's anchor, drawn for an object whose flags now are <paramref name="objectFlags"/>, in the original's order: <paramref name="percent"/> of the size about the
    /// anchor, the shrunk half (<see cref="Shrink"/>), the wading drop, which is not halved. The drop moves the rectangle and leaves <see cref="AreaDrawCommand.Hot"/> as it is.
    /// </summary>
    /// <param name="underlay">Whether the part is an underlay (object field 8).</param>
    /// <param name="cropsUnderlay">Whether the underlay of a shrunk object is cut instead of scaled (the rule switch <c>ShrunkUnderlayIsCropped</c>).</param>
    [OriginalFunction(0x443620, OriginalFunctionScope.Partial)]
    public static AreaDrawCommand PlacePart(AreaDrawCommand full, int percent, uint objectFlags, bool underlay, bool cropsUnderlay)
    {
        ArgumentNullException.ThrowIfNull(full);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(percent);
        var part = Scale(full, percent);
        if (AreaObjectFlags.IsShrunk(objectFlags)) part = Shrink(part, underlay, cropsUnderlay);
        var at = part.Destination;
        return Wades(objectFlags) ? part with { Destination = new TerrainRect(at.X, checked(at.Y + WadingShift), at.Width, at.Height) } : part;
    }

    private static AreaDrawCommand Scale(AreaDrawCommand full, int percent)
    {
        if (percent == 100 || full.Hot is not { } hot) return full;
        var at = full.Destination;
        var scaled = (X: hot.X * percent / 100, Y: hot.Y * percent / 100);
        return full with
        {
            Destination = new TerrainRect(checked(at.X + hot.X - scaled.X), checked(at.Y + hot.Y - scaled.Y), Math.Max(1, at.Width * percent / 100), Math.Max(1, at.Height * percent / 100)),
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
