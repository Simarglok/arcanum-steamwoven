using Arcanum.Data.Terrain;
using Arcanum.Simulation;

namespace Arcanum.World;

/// <summary>
/// ARC-MAGIC-045 (ledger OD1–OD6): how a critter's object flags change the draw of its body, as the original's draw-list builder (0x43B390), its blit set-up (0x442520, 0x443170)
/// and its frame rectangle (0x443620) read them: the flags a spell writes at run time (<c>obj_f_flags</c>: don't-draw 0x100, shrunk 0x80, translucent 0x40, invisible 0x200) over
/// the value the map data stored. A body the data already hides or shrinks is placed so by the scene plan (<see cref="AreaScenePlan"/>); this applies the change a run made since.
/// </summary>
/// <param name="Drawn">Whether the body is drawn at all: false for don't-draw, and for invisible when the local player cannot see invisible. Overlays and eye candy are not the body and stay.</param>
/// <param name="Shrunk">Whether the body is drawn at half size (the frame and its hotspot halved, 0x443620).</param>
/// <param name="Alpha">The constant alpha of the body: 255, or <see cref="AreaBodyStyleRules.TranslucentAlpha"/> for a translucent (or seen invisible) body.</param>
/// <param name="Additive">ARC-RENDER-5610: whether the blit flags ask for the additive draw (0x10, what Body of Air, Fire and Water write, 0x452B00): the body's colours are added to the ground, unlit.</param>
/// <param name="Wades">Whether the body stands in water, 15 pixels lower with its lowest rows see-through: true or false whatever the drawn command says, null as it is drawn.</param>
/// <param name="WalksOverWater">Whether it stands on a water tile and walks on the water: the body is drawn as on land, its shadow as weak as in water (0x43B390 asks the grey only for 0x20000).</param>
public readonly record struct AreaBodyStyle(bool Drawn, bool Shrunk, int Alpha, bool Additive = false, bool? Wades = null, bool WalksOverWater = false)
{
    /// <summary>The body as the data draws it.</summary>
    public static AreaBodyStyle Plain { get; } = new(true, false, 255);
}

/// <summary>The draw rules of the object flags; see <see cref="AreaBodyStyle"/>.</summary>
public static class AreaBodyStyleRules
{
    /// <summary>The object flags (<c>obj_f_flags</c>): translucent, shrunk, don't-draw, invisible.</summary>
    public const int Translucent = 0x40, Shrunk = 0x80, DontDraw = 0x100, Invisible = 0x200;

    /// <summary>The blit-flag bits (<c>obj_f_blit_flags</c> 0x10, 0x20, 0x40) that keep the blit set-up from choosing the constant alpha itself (0x442520 returns early when any is set).</summary>
    public const int OwnBlitModes = 0x70;

    /// <summary>The blit-flag bit of the additive draw; it wins over every other blend (0x443170, ledger BL1).</summary>
    public const int AdditiveBlit = 0x10;

    /// <summary>The constant alpha the blit set-up gives a translucent or invisible body (0x442520 writes 0x80 as the first blit alpha byte).</summary>
    public const int TranslucentAlpha = 0x80;

    /// <summary>The spell flag of the local player that lets it see invisible objects (<c>OSF_DETECTS_INVISIBLE</c>, 0x200, tested by 0x458A80 with the mask 0x200).</summary>
    public const int DetectsInvisibleSpell = 0x200;

    /// <summary>
    /// The style of a body whose object flags now are <paramref name="objectFlags"/> and blit flags <paramref name="blitFlags"/>. <paramref name="seesInvisible"/> says whether the local player
    /// can see invisible objects (<see cref="Drawn"/>, <see cref="ConstantAlpha"/>, the shrink flag).
    /// </summary>
    public static AreaBodyStyle Of(int objectFlags, int blitFlags, bool seesInvisible) =>
        new(Drawn(objectFlags, seesInvisible), (objectFlags & Shrunk) != 0, ConstantAlpha(objectFlags, blitFlags), (blitFlags & AdditiveBlit) != 0,
            AreaOverlayPartRules.Wades(unchecked((uint)objectFlags)) ? true : null, AreaOverlayPartRules.WalksOverWater(unchecked((uint)objectFlags)));

    /// <summary>The draw-list builder (0x43B390) skips the body of a don't-draw object (0x100) and of an invisible one (0x200) when the local player cannot see invisible; the overlays beside it are drawn either way.</summary>
    [OriginalFunction(0x43B390, OriginalFunctionScope.Partial)]
    public static bool Drawn(int objectFlags, bool seesInvisible) => (objectFlags & DontDraw) == 0 && ((objectFlags & Invisible) == 0 || seesInvisible);

    /// <summary>The blit set-up (0x442520) gives a translucent (0x40) or invisible (0x200) body the constant alpha 0x80 unless the blit flags (0x70) choose their own mode; 255 otherwise.</summary>
    [OriginalFunction(0x442520, OriginalFunctionScope.Partial)]
    public static int ConstantAlpha(int objectFlags, int blitFlags) =>
        (objectFlags & (Translucent | Invisible)) != 0 && (blitFlags & OwnBlitModes) == 0 ? TranslucentAlpha : 255;

    /// <summary>(Not built: an un-shrink, a run clearing a 0x80 the data stored, and a run clearing an additive 0x10 the data stored: the body stays as the data draws it.) The style that changes a body drawn as <paramref name="data"/> says (the data's own object flags) into the one <paramref name="now"/> asks for: what is left to apply to the commands the scene plan made.</summary>
    public static AreaBodyStyle Delta(AreaBodyStyle data, AreaBodyStyle now) =>
        new(now.Drawn, now.Shrunk && !data.Shrunk, now.Alpha, now.Additive && !data.Additive, now.Wades ?? (data.Wades is null ? null : false), now.WalksOverWater);

    /// <summary>
    /// The command with <paramref name="style"/> applied: the additive draw in place of any other blend, unlit (0x442520, 0x443170), or its constant alpha, lit as before (ARC-RENDER-5619: the object flags 0x40 and 0x200 keep the light's colour, only the blit flags lose it; a body that already blends another way keeps its blend), and the shrink (<see cref="Shrink"/>). The caller drops an undrawn body.
    /// </summary>
    [OriginalFunction(0x443170, OriginalFunctionScope.Partial)]
    public static AreaDrawCommand Apply(AreaDrawCommand command, AreaBodyStyle style)
    {
        ArgumentNullException.ThrowIfNull(command);
        var result = command;
        // The additive bit is the elemental body's: a critter still drawn in its own human or unique body (a companion's, a fallen pose: not built) stays as it is.
        if (style.Additive && command.ArtClass is not (2 or 13 or 14)) result = result with { Additive = true, Multiply = false, Alpha = 255, Unlit = true, WadeRows = 0 };
        else if (style.Alpha != 255 && !command.Additive && !command.Multiply && command.Alpha == 255) result = result with { Alpha = style.Alpha };
        if (style.Shrunk) result = Shrink(result);
        return style.Wades is { } wades ? Sink(result, wades) : result;
    }

    /// <summary>
    /// A frame's width, height or hotspot coordinate in the object rectangle, whose registry row and mark are <see cref="Sink"/>'s (ledger R6290-1): times the object's <paramref name="scale"/> in percent, rounded to the nearest whole pixel as an eye-candy part is
    /// (<see cref="AreaOverlayPartRules.Scaled"/>), then for a <paramref name="shrunk"/> object shifted right by one.
    /// </summary>
    public static int Sized(int value, int scale, bool shrunk) => AreaOverlayPartRules.Scaled(value, scale) >> (shrunk ? 1 : 0);

    /// <summary>
    /// The command of a body that stands in water, or no longer does: the object rectangle (0x43DFD0) lies <see cref="AreaOverlayPartRules.WadingShift"/> pixels lower, neither scaled nor halved, and the lowest
    /// <see cref="AreaScenePlan.WadingRows"/> rows as drawn (all rows of a flat body) are see-through (0x43B390). Those rows replace only the alpha modes, so an additive or multiply body is lowered and keeps its blend.
    /// </summary>
    [OriginalFunction(0x43DFD0, OriginalFunctionScope.Partial)]
    public static AreaDrawCommand Sink(AreaDrawCommand command, bool wades)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Sunk == wades) return command;
        var at = command.Destination;
        return command with
        {
            Destination = new TerrainRect(at.X, checked(at.Y + (wades ? AreaOverlayPartRules.WadingShift : -AreaOverlayPartRules.WadingShift)), at.Width, at.Height),
            Sunk = wades, WadeRows = !wades || command.Additive || command.Multiply ? 0 : WadingRows(command, at.Height),
        };
    }

    private static int WadingRows(AreaDrawCommand command, int height) => command.Phase == 4 ? Math.Min(AreaScenePlan.WadingRows, height) : height;

    /// <summary>
    /// ARC-INPUT-5724 (ledger SHP1–SHP3): the command the pick tests for a body drawn with <paramref name="style"/>. The original's screen pick (0x43D9F0) takes the object rectangle (0x43DFD0), halved for a shrunk object like the drawn
    /// one and lowered for a wading one, and reads the frame's pixel at twice the point's offset in it. It reads neither don't-draw nor invisible, so the rest of the style changes nothing here.
    /// </summary>
    public static AreaDrawCommand Picked(AreaDrawCommand command, AreaBodyStyle style)
    {
        var sized = style.Shrunk ? Shrink(command) : command;
        return style.Wades is { } wades ? Sink(sized, wades) : sized;
    }

    /// <summary>The frame rectangle of a shrunk body (0x443620): the frame width, height and hotspot are each shifted right by one, so the rectangle halves about the hotspot. A command without a hotspot (<see cref="AreaDrawCommand.Hot"/>) keeps its size.</summary>
    [OriginalFunction(0x443620, OriginalFunctionScope.Partial)]
    public static AreaDrawCommand Shrink(AreaDrawCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Hot is not { } hot) return command;
        var at = command.Destination;
        var half = (hot.X >> 1, hot.Y >> 1);
        return command with
        {
            Destination = new TerrainRect(checked(at.X + hot.X - half.Item1), checked(at.Y + hot.Y - half.Item2), Math.Max(1, at.Width >> 1), Math.Max(1, at.Height >> 1)),
            Hot = half,
            // The rows in the water are counted as drawn: they are not halved (0x43B390).
            WadeRows = command.WadeRows == 0 ? 0 : WadingRows(command, Math.Max(1, at.Height >> 1)),
        };
    }
}
