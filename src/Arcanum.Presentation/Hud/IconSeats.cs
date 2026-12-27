using Arcanum.Presentation.Steamwoven;

namespace Arcanum.Presentation.Hud;

/// <summary>
/// Where the kit's look draws an icon of the bottom strip whose opening the kit paints at another place than the original: the two recent actions. Only the drawing moves: the buttons keep the
/// original's places for the pointer. The icons of the spell pane, of the skill pane and of the hotkey slots need nothing: they stand at the original's own places in the original's openings. (ARC-UI-6386)
/// </summary>
public static class IconSeats
{
    /// <summary>The middle of the recent-action place <paramref name="index"/> in window pixels in the kit's bottom strip at <paramref name="strip"/>. The board stands on the window's lower edge and is a little lower than
    /// 159 units (570 master px for 572.4), so its places lie up to a third of a unit off the buttons, which are drawn on whole pixels besides (at 1920x1080 the top edge was one pixel low).</summary>
    public static (double X, double Y) Recent(int index, PixelRect strip)
    {
        var (x, y) = HotkeyBarRules.RecentButtons[index];
        const double half = HotkeyBarRules.IconSize / 2.0;
        return (strip.X + (x + half) * strip.Width / AreaGameBarLayout.ScreenWidth,
            strip.Y + (y - HotkeyBarRules.StripTop + half) * strip.Height / AreaGameBarLayout.BottomHeight);
    }
}
