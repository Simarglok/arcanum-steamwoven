using Arcanum.Presentation.Steamwoven;

namespace Arcanum.Presentation.Hud;

/// <summary>
/// Where the kit's look draws the icons of the bottom strip so that each stands in the middle of the opening the kit paints for it. Only the drawing moves: the buttons keep the original's places
/// for the pointer. The spell pane's wells and the hotkey slots need nothing: their icons stand in the middle at the original's own places. (ARC-UI-6386)
/// </summary>
public static class IconSeats
{
    /// <summary>How far a skill's icon is drawn from its button, units: the wells of art 274 are 44 units square from 85 + 63 n, 16 of the pane, so their middle is 107 where the button's is 108.</summary>
    public static (double X, double Y) SkillShift { get; } = (-1, 0);

    /// <summary>The middle of the recent-action place <paramref name="index"/> in window pixels in the kit's bottom strip at <paramref name="strip"/>. The board is drawn a little lower than 159 units (570 master px for 572.4),
    /// so its places stand higher than the buttons, the more the lower they are: here by half a unit.</summary>
    public static (double X, double Y) Recent(int index, PixelRect strip)
    {
        var (x, y) = HotkeyBarRules.RecentButtons[index];
        const double half = HotkeyBarRules.IconSize / 2.0;
        return (strip.X + (x + half) * strip.Width / AreaGameBarLayout.ScreenWidth,
            strip.Y + (y - HotkeyBarRules.StripTop + half) * strip.Height / AreaGameBarLayout.BottomHeight);
    }
}
