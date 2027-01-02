using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The round button with the arrows (art 139, WM31, WM61, WM62) of the open view (ARC-UI-7120): shown in every kind, hit at its place, with its hint. In the views that scroll a press
    /// and a hold step the view and a press in the dead zone centres; in the continent view they move nothing, in the picture on the screen or in the map view behind it, and do not zoom in
    /// (WM34). No frame runs between a press and its release. The view is left at <paramref name="mapOffset"/>, the town map centred.</summary>
    private static void CheckMapArrows(AreaWorldMapArtView view, (int X, int Y) mapOffset)
    {
        var kind = view.Kind;
        void Require(bool value, string why) { if (!value) throw new InvalidOperationException($"ARC-UI-7120 world-map arrows smoke, {kind}: {why}"); }
        (int X, int Y) At() => kind == AreaWorldMapKind.Town ? view.TownOffset : view.Offset;
        var (_, x, y) = AreaWorldMapArtLayout.Button(AreaWorldMapArtButton.Compass);
        var (zoneX, zoneY, zoneWidth, zoneHeight) = AreaWorldMapArtLayout.CompassDeadZone;
        Vector2 middle = new(zoneX + zoneWidth / 2f, zoneY + zoneHeight / 2f), west = new(x + 5, middle.Y), east = new(x + 40, middle.Y);
        Require(view.Shown(AreaWorldMapArtButton.Compass) && view.ButtonAt(middle) == AreaWorldMapArtButton.Compass, "the button is shown in its ring");
        var hints = new List<string?>();
        void Collect(string? hint) => hints.Add(hint);
        view.HintRequested += Collect;
        view.PointerForSelfTest(new Vector2(x - 40, y - 60));
        hints.Clear();
        view.PointerForSelfTest(west);
        view.HintRequested -= Collect;
        Require(hints is [{ Length: > 0 }], $"the hover asks for the button's hint once, got {hints.Count}");
        var steps = 0;
        foreach (var point in new[] { west, east, middle })
        {
            view.PointerForSelfTest(point);
            var before = At();
            view.LeftForSelfTest(point, true);
            Require(view._pressed == AreaWorldMapArtButton.Compass, $"the press at {point} holds the button");
            view._nextCompass = 0; // the 250 ms of the held press are over
            view._Process(0);
            if (At() != before) steps++;
            Require(kind != AreaWorldMapKind.Continent || At() == before, $"a press and a hold at {point} move nothing: {before} -> {At()}");
            view.LeftForSelfTest(point, false);
            Require(view.Kind == kind, $"a release at {point} keeps the view, got {view.Kind}");
            Require(kind != AreaWorldMapKind.Continent || At() == before, $"a release at {point} moves nothing: {before} -> {At()}");
        }
        if (kind == AreaWorldMapKind.Map) Require(steps > 0, "a press beside the dead zone scrolls the view");
        if (kind == AreaWorldMapKind.Town) Require(steps > 0 || view.TownMaxOffset.X == 0, "a press beside the dead zone scrolls the town map");
        if (kind != AreaWorldMapKind.Town) view.SetOffsetForSelfTest(mapOffset);
        GD.Print($"ARC-UI-7120 native-smoke worldmap-arrows PASS kind={kind} steps={steps}");
    }
}

public static partial class TerrainViewerSelfTest
{
    /// <summary>The window shows the round button with the arrows in each of its three views (WM62, ARC-UI-7120).</summary>
    private static void AssertMapArrowsShown()
    {
        var view = new AreaWorldMapArtView();
        try
        {
            foreach (var kind in Enum.GetValues<AreaWorldMapKind>())
            {
                view._kind = kind;
                if (!view.Shown(AreaWorldMapArtButton.Compass)) throw new InvalidOperationException($"ARC-UI-7120 self-test: the button with the arrows is hidden in the view {kind}");
            }
        }
        finally { view.Free(); }
    }
}
