using Arcanum.Presentation.Steamwoven;

namespace Arcanum.Presentation;

/// <summary>
/// ARC-UI-4287: where the sockets of a two-strip screen's round buttons are on the screen. The kit's strips, body and hardware rings are drawn on whole device pixels, while the screen's view draws its buttons at the fraction of the layout, so a button
/// stood up to half a pixel (0.38 units at 1024 x 768) off the ring or the painted socket round it. The button is drawn at the socket instead. Godot-free: device px in, device px out.
/// </summary>
public static class SteamwovenKitSeat
{
    /// <summary>The ring part laid round Back and Next (<see cref="SteamwovenKitTable.MenuBottomLayers"/>).</summary>
    public const string MenuRing = "hardware.menu_ring";

    /// <summary>
    /// The centre of the socket of the round part whose centre is at the unit point (<paramref name="x"/>, <paramref name="y"/>) of the 800 × 600 screen: the opening of the menu ring drawn round it, else the same place of the screen's own
    /// body as drawn. Null where neither is known (a strip without a ring there, a body in several pieces): the part stays at the layout's place.
    /// </summary>
    public static (double X, double Y)? Centre(IReadOnlyList<SteamwovenKitDraw> draws, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(draws);
        if (y >= SteamwovenKitTable.TwoStripBodyBottomUnits)
        {
            // The strip's two rings stand 600 units apart: the one of this half of the screen.
            var rings = draws.Where(draw => draw.PartId == MenuRing).OrderBy(draw => draw.Rect.X).ToList();
            if (rings.Count != 2) return null;
            var ring = rings[x < 400 ? 0 : 1].Rect;
            return (ring.X + SteamwovenKitComposer.MenuRingOpeningX / SteamwovenKitComposer.MenuRingMaster * ring.Width, ring.Y + SteamwovenKitComposer.MenuRingOpeningY / SteamwovenKitComposer.MenuRingMaster * ring.Height);
        }
        var bodies = draws.Where(draw => draw.PartId.StartsWith("backdrop.", StringComparison.Ordinal)).ToList();
        if (y < SteamwovenKitTable.TwoStripBodyTopUnits || bodies.Count != 1) return null;
        var body = bodies[0].Rect;
        return (body.X + x / 800 * body.Width, body.Y + (y - SteamwovenKitTable.TwoStripBodyTopUnits) / (SteamwovenKitTable.TwoStripBodyBottomUnits - SteamwovenKitTable.TwoStripBodyTopUnits) * body.Height);
    }
}
