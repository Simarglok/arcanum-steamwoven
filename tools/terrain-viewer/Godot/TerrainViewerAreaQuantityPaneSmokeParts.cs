using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaQuantityPane.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal AreaQuantityPaneView? QuantityPaneForSelfTest => _quantityPaneView is { Visible: true } ? _quantityPaneView : null;

    internal int QuantityPanePressesForSelfTest => _quantityPanePressesForSelfTest;

    // ARC-UI-1818: the opt-in window-art part (see WindowArtSmokeAsync) for the pane while the question is up: the background (298) and the three buttons' idle frames (299, 33, 32; the 13 x 10 up and down buttons stay pictures) draw at the strip's own device scale.
    private Task QuantityPaneArtSmokeAsync() => WindowArtSmokeAsync("quantity-pane", () =>
        {
            var view = _quantityPaneView;
            var found = new List<HdInterfaceTexture>();
            if (view?.BackgroundForSelfTest is HdInterfaceTexture background) found.Add(background);
            foreach (var button in QuantityPaneRules.Buttons.Where(button => button.Art is not (805 or 804)))
                if (view?.ButtonArtForSelfTest(button.Action) is HdInterfaceTexture texture) found.Add(texture);
            return found;
        }, [QuantityPaneRules.BackgroundArt, .. QuantityPaneRules.Buttons.Select(button => button.Art).Where(art => art is not (805 or 804))], BarDeviceScale, () => _quantityPaneView?.BackgroundForSelfTest is not null, new Vector2I(1600, 1200));
}
