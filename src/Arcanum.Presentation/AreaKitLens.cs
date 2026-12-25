using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>
/// ARC-UI-3101, ARC-UI-3296: the lens of the kit windows. The window surfaces carry wood and the open circle only; the ring is one kit part, <see cref="RingPart"/> (<see cref="FilledRingPart"/> for the dark-filled lens of art 367),
/// which the viewer lays once over the game view, centred on the lens circle (the circle inscribed in the original's 89-unit square, <see cref="AreaLensPlace.Side"/>). A set without the part keeps the old lens art's ring.
/// <see cref="CornerOf"/> is where the circle of a window with a composed surface stands: the specs <c>tools/steamwoven_ui/zone_specs/ctx-*.json</c> (<c>lens_holes</c>) open the surface (and, in the surfaces not yet rebuilt without it, cast the older soft shadow of the ring; the ring part draws its own shadow now, ARC-UI-4388)
/// (the inventory family's loot and barter backgrounds share the inventory's opening, ARC-UI-2928; master px = 3.6 per unit, the window zone's piece starts at master row <see cref="SurfaceTop"/>). The corners follow the brass ring the original paints in its window arts (PDoll, char_maint, LogBooks_Side, Schematic_Base), which is
/// centred about 1 unit above the game view's 89-unit square; one concentric ring cannot match both, so the ring stands where the original's ring is and the view is 1 unit above the original's. Godot-free.
/// </summary>
public static class AreaKitLens
{
    /// <summary>The ring over a lens that shows the game view, and the one with art 367's dark fill.</summary>
    public const string RingPart = "hardware.lens_ring", FilledRingPart = "hardware.lens_ring_filled";

    /// <summary>The side of both ring parts in master pixels: the lens art's 318 px square plus 30 px on every side (<c>hardware_kit.py</c> RING_WHOLE). The picture holds the ring and its shadow (ARC-UI-4388: down and right of the ring,
    /// 2.35 units at most beyond the band, none in the opening), so the window draws the one part and no background carries the shadow; the ring's centre is the picture's centre.</summary>
    public const int RingMaster = 378;

    /// <summary>The outer radius in master pixels of the ARC-UI-3296 ring (3.4 units on the 159 px lens circle), which the baked soft shadow of older surfaces (<c>lens_holes</c>, #2929, #2930) used; the ring part is wider since ARC-UI-4408 (174 px) and its own shadow does not depend on this.</summary>
    public const int RingOuterMaster = 171;

    /// <summary>The master row of a composed surface at which the window zone's piece starts.</summary>
    public const int SurfaceTop = 150;

    /// <summary>The ring's side in window units: the master drawn at the kit's 3.6 master px a unit, so it is 1:1 at the exact steps. Its inner circle (44.17 units) lies just under the lens circle (44.5).</summary>
    public static double RingSide => RingMaster / SteamwovenKitTable.MasterPerUnit;

    private static readonly Dictionary<SteamwovenKitWindow, (int X, int Y)> Corners = new()
    {
        [SteamwovenKitWindow.Inventory] = (11, 8),
        // ARC-UI-2928: the loot, barter and barter-with-follower backgrounds are the same bare wood as the inventory's left half (family_backdrop.py), with the same opening.
        [SteamwovenKitWindow.Loot] = (11, 8),
        [SteamwovenKitWindow.Barter] = (11, 8),
        [SteamwovenKitWindow.BarterFollower] = (11, 8),
        [SteamwovenKitWindow.Character] = (12, 9),
        [SteamwovenKitWindow.Logbook] = (25, 23),
        [SteamwovenKitWindow.Reading] = (25, 23),
        [SteamwovenKitWindow.Schematic] = (50, 25),
        // ARC-UI-2932: the world map's frame (its map, continent and town views), on the ring art 138 paints; the frame is plain wood there.
        [SteamwovenKitWindow.WorldMap] = (25, 23),
    };

    /// <summary>The corner of the lens square of the surface of <paramref name="window"/>, or null (no kit background).</summary>
    public static (int X, int Y)? CornerOf(SteamwovenKitWindow? window) => window is { } known && Corners.TryGetValue(known, out var corner) ? corner : null;

    /// <summary>The kit part that replaces the ring of the lens art <paramref name="art"/>.</summary>
    public static string RingPartOf(int art) => art == 367 ? FilledRingPart : RingPart;

    /// <summary>The ring's square (corner and side, window units) over the lens whose square has its corner at (<paramref name="x"/>, <paramref name="y"/>): both squares share one centre.</summary>
    public static (double X, double Y, double Side) RingRect(double x, double y)
    {
        var shift = (AreaLensPlace.Side - RingSide) / 2.0;
        return (x + shift, y + shift, RingSide);
    }
}
