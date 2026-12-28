using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What a new text bubble's place is chosen against, in window pixels: the rectangle it has to lie in, and the point that stands for the middle (400, 300) of the original's screen, from which the rule tells the regions
/// apart; null where that is the rectangle's own middle.</summary>
internal readonly record struct AreaBubbleSpace(Rect2 View, Vector2? Middle)
{
    /// <summary>
    /// In the Original look and in HD's 4:3 composition (<paramref name="playViewCentred"/>) the part the strips leave free, as it was. With HD On at full width the camera looks at the window's middle, not at the middle between the
    /// strips: the regions are counted from there, so a speaker has the region it has in the original, whose camera looks at the point (400, 241) of its screen; and the shown replies, whose top edge is
    /// <paramref name="repliesTop"/>, are not free. (ARC-UI-6562)
    /// </summary>
    internal static AreaBubbleSpace Of(Vector2 window, bool playViewCentred, float? repliesTop)
    {
        var free = AreaGameBarPanel.FreeRect(window);
        if (playViewCentred || !AreaGameBarPanel.SteamwovenOn) return new(free, null);
        if (repliesTop is { } top && top < free.End.Y) free.Size = new(free.Size.X, Math.Max(1, top - free.Position.Y));
        var below = (OriginalComposition.ScreenHeight / 2 - (float)OriginalComposition.PlayViewCentreY) * AreaGameBarPanel.ScreenScale(window);
        return new(free, window / 2 + new Vector2(0, below));
    }
}
