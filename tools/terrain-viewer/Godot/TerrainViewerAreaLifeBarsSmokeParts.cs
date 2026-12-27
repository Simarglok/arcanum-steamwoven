using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaLifeBars.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal (int Health, string HealthText, int Fatigue, string FatigueText, bool Poisoned)? HoverBarsForSelfTest =>
        _hoverPanel?.Visible == true ? _hoverBars?.ValuesForSelfTest() : null;

    /// <summary>
    /// Where a check expects the original's 800 x 600 screen: its top left and its scale. With <paramref name="bars"/> shown in the Steamwoven look the layout plan's bottom strip says it (its top is the screen's line 441),
    /// else it is centred at the whole factor on the window's bottom. Worked out from the plan and the window, not read from the drawn bars. (ARC-DEV-5972)
    /// </summary>
    private (Vector2 Origin, float Scale) OriginalScreenForSmoke(bool bars)
    {
        var view = GetViewport().GetVisibleRect().Size;
        if (bars && AreaGameBarPanel.SteamwovenOn && SteamwovenHud.Plan((int)view.X, (int)view.Y) is { } plan)
        {
            var strips = (float)plan.StripScale;
            return (new Vector2(plan.StripLeft, plan.BottomStripY - AreaGameBarLayout.BottomTop * strips), strips);
        }
        var factor = AreaGameBarPanel.ScreenFactor(view);
        return (new Vector2(MathF.Round((view.X - AreaGameBarLayout.ScreenWidth * factor) / 2), view.Y - AreaGameBarLayout.ScreenHeight * factor), factor);
    }
}
