using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What a new text bubble's place is chosen against, in window pixels: the rectangle it has to lie in, and the point that stands for the middle (400, 300) of the original's screen, from which the rule tells the regions
/// apart; null where that is the rectangle's own middle; the part of the rectangle that is taken, if any; and whether the window is the original's screen at a fractional scale, whose rounded edges may lack a part of a pixel.</summary>
internal readonly record struct AreaBubbleSpace(Rect2 View, Vector2? Middle, Rect2? Taken = null, bool Rounded = false)
{
    /// <summary>
    /// The Original look and HD's 4:3 composition (<paramref name="playViewCentred"/>) are the original's screen: the regions are counted from its middle with the bars shown and hidden, and a bubble lies in the part
    /// the strips leave free, as in the original (ledger R6568-1; ARC-UI-6568, ARC-UI-6572). With HD On at full width the camera looks at the window's middle, not at the middle between the
    /// strips: the regions are counted from there, so a speaker has the region it has in the original, whose camera looks at the point (400, 241) of its screen; and the shown replies
    /// (<paramref name="replies"/>) are taken. (ARC-UI-6562)
    /// </summary>
    internal static AreaBubbleSpace Of(Vector2 window, bool playViewCentred, Rect2? replies)
    {
        var (top, size) = AreaGameBarPanel.FreeArea(window);
        if (!AreaGameBarPanel.SteamwovenOn) return new(new(0, top, size), window / 2, Rounded: true);
        var free = AreaGameBarPanel.FreeRect(window);
        if (playViewCentred) return new(free, window / 2, Rounded: true);
        var below = (OriginalComposition.ScreenHeight / 2 - (float)OriginalComposition.PlayViewCentreY) * AreaGameBarPanel.ScreenScale(window);
        return new(free, window / 2 + new Vector2(0, below), replies);
    }
}
