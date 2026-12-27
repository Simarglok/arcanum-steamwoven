using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The schemes page's two scroll arrows in each state: the kit's idle plate in the art's rectangle and the state's plate over it while the set holds them (<paramref name="kitFaces"/>), nothing of the kit otherwise. (ARC-UI-5984)</summary>
    private async Task CheckSchemesArrowsAsync(string tag, AreaCharacterSheetSchemesView schemes, Func<int, Task> frames, Action<bool, string> require, bool kitFaces)
    {
        for (long until = 0; schemes._bar is null && SmokeWaiting(ref until);) await frames(1);
        require(schemes is { Visible: true, _bar: not null }, $"[{tag}] the schemes page shows its scroll bar");
        var bar = schemes._bar!;
        var away = new Vector2(20, 200);
        foreach (var (art, at, size) in new[] { (AreaCharacterSheetSchemesLayout.UpArrowArt, bar.UpArrow, new Vector2(11, 15)), (AreaCharacterSheetSchemesLayout.DownArrowArt, bar.DownArrow, new Vector2(11, 14)) })
        {
            var place = new Rect2(at.X, at.Y, size);
            foreach (var frame in new[] { 0, 2, 1 })
            {
                schemes._GuiInput(BigMotion(frame == 0 ? away : place.GetCenter()));
                if (frame == 1) schemes._GuiInput(BigClick(place.GetCenter(), true));
                schemes.QueueRedraw();
                await frames(2);
                var shown = schemes._kitArrows._items.Where(item => item.Art == art).ToArray();
                Texture2D?[] wanted = !kitFaces ? [] : frame == 0 ? [AreaKitSheets.Face(art, 0)] : [AreaKitSheets.Face(art, 0), AreaKitSheets.Face(art, frame)];
                require(shown.Select(item => (Texture2D?)item.Texture).SequenceEqual(wanted) && shown.All(item => item.Rect == place), $"[{tag}] the scroll arrow {art} in frame {frame} is laid of {wanted.Length} kit plates in {place} (got {shown.Length})");
            }
            schemes._GuiInput(BigMotion(away));
            schemes._GuiInput(BigClick(away, false));
        }
        await frames(2);
    }
}
