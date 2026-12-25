namespace Arcanum.World;

/// <summary>
/// ARC-UI-2714: where the round view (the lens) of a menu window stands. The original's arts put it at five different places (the inventory 11, 9; the character sheet
/// 12, 10; the loot and barter windows 16, 17; the logbook, the map and the reading window 25, 24; the schematics 50, 26; each 89 × 89 units from the window's corner).
/// With a kit window background (the Steamwoven layout, ARC-UI-3143: the generated window arts are retired; the fallback is the HD pack's art) the background carries the hole at one common place, <see cref="X"/>, <see cref="Y"/>, so that
/// switching between windows leaves the lens where it was. It is the inventory window's own place, because that window's content fixes it: the item grid starts at y 107, right
/// under the lens's 89 units from y 9, so a lens any lower would cut into the grid (the median, 16, 17, would need the whole grid and the equipment doll moved 8 units down).
/// Every other window's lens only moves toward the corner, into wood that holds nothing (the loot and barter windows 5, 8 units; the sheet 1, 1; the logbook, the map and the
/// reading window 14, 15; the schematics 39, 17), so no window's content moves. <see cref="Unified"/> follows the kit background in use (the art drawn is then the kit's);
/// the pack's art keeps every window's own place.
/// ARC-UI-3101, ARC-UI-3296: the covered windows have a composed kit surface (the inventory, the character sheet, the logbook, the schematic and reading windows, the world map) whose lens circle stands where it was measured, not at the common place: while such a
/// surface shows (<see cref="Surface"/>) the lens is there. The surfaces carry no ring; the ring is one kit part laid over the game view by the viewer (<c>AreaKitLens</c>), and the lens is <see cref="Side"/> units wide everywhere. Godot-free.
/// </summary>
public static class AreaLensPlace
{
    /// <summary>The common place's corner, in window units.</summary>
    public const int X = 11, Y = 9;

    /// <summary>True while a kit window background is published (the viewer sets it with the background): the lenses stand at <see cref="X"/>, <see cref="Y"/>.</summary>
    public static bool Unified { get; set; }

    /// <summary>ARC-UI-3101: the corner of the lens square of the composed kit surface that shows now, or null (none: the original's arts or the common place stand). The viewer sets it with the kit background (<c>AreaKitLens</c>).</summary>
    public static (int X, int Y)? Surface { get; set; }

    /// <summary>The side of the lens's square, in window units: the original's 89 (the circle inscribed in it is the lens).</summary>
    public const int Side = 89;

    /// <summary>The corner a window's lens stands at: the shown kit surface's lens (<see cref="Surface"/>), else <paramref name="original"/> (the window's own place in the original) or the common place while <see cref="Unified"/>.</summary>
    public static (int X, int Y) Corner((int X, int Y) original) => Surface ?? (Unified ? (X, Y) : original);
}
