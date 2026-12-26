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
        if (y < SteamwovenKitTable.TwoStripBodyTopUnits || Body(draws) is not { } body) return null;
        return (body.X + x / 800 * body.Width, body.Y + (y - SteamwovenKitTable.TwoStripBodyTopUnits) / (SteamwovenKitTable.TwoStripBodyBottomUnits - SteamwovenKitTable.TwoStripBodyTopUnits) * body.Height);
    }

    /// <summary>The rectangle in device px of a part laid on the screen's body as it is drawn, or null when the body is in several pieces.</summary>
    public static (double X, double Y, double Width, double Height)? OnBody(IReadOnlyList<SteamwovenKitDraw> draws, SteamwovenMenuPart part)
    {
        ArgumentNullException.ThrowIfNull(draws);
        if (Body(draws) is not { } body) return null;
        var (across, down) = (body.Width / 800.0, body.Height / (double)(SteamwovenKitTable.TwoStripBodyBottomUnits - SteamwovenKitTable.TwoStripBodyTopUnits));
        return (body.X + part.X * across, body.Y + (part.Y - SteamwovenKitTable.TwoStripBodyTopUnits) * down, part.Width * across, part.Height * down);
    }

    private static PixelRect? Body(IReadOnlyList<SteamwovenKitDraw> draws)
    {
        var bodies = draws.Where(draw => draw.PartId.StartsWith("backdrop.", StringComparison.Ordinal)).ToList();
        return bodies.Count == 1 ? bodies[0].Rect : null;
    }
}
