using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The item in the hand of an item window is over the bars. (ARC-UI-6382)</summary>
public partial class ViewerToolsApp
{
    /// <summary>
    /// Holds an item of the open <paramref name="window"/> with a one-colour picture over the window's middle, a slot of the quick bar, a use slot, the message window and the top bar, in both rule modes (<paramref name="show"/> gives the window its look): every place shows
    /// as many pixels of the picture as the middle does, less what lies off the screen, so nothing covers a part of it. ARC_AREA_HELD_CAPTURE=PREFIX saves PREFIX-WINDOW-PLACE.png with the item's own picture. Without a screen only the layer is checked.
    /// </summary>
    private async Task CheckHeldOverBarsAsync(string window, AreaInventoryGridArea area, Action<AreaInventoryArtLook?> show, bool partner, Action<bool, string> stage)
    {
        // Some stages keep the reason out of the log.
        void Require(bool value, string why)
        {
            if (!value) GD.Print("ARC-UI-6382 held-over-bars FAIL " + why);
            stage(value, why);
        }

        // The bars are off in most smoke stages; the window takes its place between them once they are on.
        var barsBefore = _gameBarForSelfTest;
        _gameBarForSelfTest = true;
        for (long until = 0; !(_hotkeyBarView is { } wanted && wanted.IsVisibleInTree() && _gameBarPanel is { Visible: true }) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(_hotkeyBarView is { } shownBar && shownBar.IsVisibleInTree() && _gameBarPanel is { Visible: true }, $"the bars are shown with the {window} window");
        var (bar, panel, session, look) = (_hotkeyBarView!, _gameBarPanel!, _areaSession!, area.Look);
        Require(look is not null && area._view is not null, $"the {window} window shows the original look");
        var item = (partner ? area._view!.LootGrid.Select(row => (row.Entity, Cells: row.Width * row.Height, row.Broken)) : area._view!.Grid.Select(row => (row.Entity, Cells: row.Width * row.Height, row.Broken)))
            .Where(row => !row.Broken && look!.ItemArt(row.Entity) is not null).OrderBy(row => row.Cells).Select(row => row.Entity).FirstOrDefault();
        Require(item is not null, $"the {window} window has an item with a picture");
        using var image = Image.CreateEmpty(32, 32, false, Image.Format.Rgba8);
        image.Fill(Colors.Magenta);
        var plain = ImageTexture.CreateFromImage(image);
        var bars = bar.GetGlobalTransformWithCanvas();
        Vector2 Middle(Control control) => control.GetGlobalTransformWithCanvas() * (control.Size / 2);
        var slot = Middle(bar._slots[5]);
        var top = panel._strips[AreaBarStrip.Top].GetGlobalTransformWithCanvas();
        // The item's first cell is on the pointer, so it reaches right and down from there.
        var places = new (string Name, Vector2 At)[]
        {
            ("middle", area.ScreenPointForSelfTest(new Vector2(300, 60))), ("slot", slot), ("use", Middle(bar._recent[0])),
            ("message", slot + bars.BasisXform(new Vector2(0, 50))), ("top", top * new Vector2(400, 17)),
        };
        var screen = DisplayServer.GetName() != "headless";
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_HELD_CAPTURE");
        var rules = session.Rules.Mode;
        var counts = new List<string>();

        async Task<Image> Show(Vector2 at)
        {
            area.Hold(new AreaInventoryHeld(item!, null, 0) { Partner = partner });
            area.MoveAt(area.GetGlobalTransformWithCanvas().AffineInverse() * at / area._scale);
            area.QueueRedraw();
            for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.Held?.Entity == item, $"the {window} window still holds {item}");
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return GetViewport().GetTexture().GetImage();
        }

        try
        {
            if (screen && !string.IsNullOrEmpty(capture))
            {
                show(look);
                foreach (var (name, at) in places)
                {
                    using var shot = await Show(at);
                    Require(shot.SavePng($"{capture}-{window}-{name}.png") == Error.Ok, $"the {window} capture is saved");
                }
            }
            foreach (var mode in screen ? new[] { RuleMode.Original, RuleMode.Steamwoven } : [])
            {
                session.SelectRules(mode);
                Rect2 picture = default;
                foreach (var (name, at) in places)
                {
                    show(look! with { ItemArt = entity => entity == item ? plain : look.ItemArt(entity) });
                    using var shot = await Show(at);
                    var (seen, bounds) = Magenta(shot);
                    if (name == "middle")
                    {
                        picture = new Rect2(bounds.Position - at, bounds.Size);
                        Require(seen > 200 && seen >= bounds.Area * .97, $"the {window} window draws the held item over its middle ({seen} pixels in {bounds})");
                    }
                    var onScreen = new Rect2(at + picture.Position, picture.Size).Intersection(new Rect2(Vector2.Zero, shot.GetSize())).Area;
                    counts.Add($"{mode}/{name}={seen}/{onScreen:F0}");
                    Require(onScreen > 200 && seen >= onScreen * .97, $"the {window} window's held item is whole over the {name} place, {mode} ({seen} of {onScreen:F0} pixels)");
                }
            }
            Require(area._heldCanvas.Layer > panel.Layer, $"the {window} window's held item is on a layer over the bars ({area._heldCanvas.Layer} over {panel.Layer})");
        }
        finally
        {
            session.SelectRules(rules);
            area.Hold(null);
            show(look);
            _gameBarForSelfTest = barsBefore;
            for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        GD.Print($"ARC-UI-6382 native-smoke held-over-bars PASS {window} hd={InterfaceHd.Enabled && InterfaceHd.Pack is not null} {(screen ? string.Join(' ', counts) : "layer only (no screen)")}");
    }

    private static (int Count, Rect2I Bounds) Magenta(Image shot)
    {
        shot.Convert(Image.Format.Rgba8);
        var (data, width) = (shot.GetData(), shot.GetWidth());
        var (count, left, top, right, bottom) = (0, int.MaxValue, int.MaxValue, -1, -1);
        for (var i = 0; i + 3 < data.Length; i += 4)
        {
            if (data[i] <= 240 || data[i + 1] >= 16 || data[i + 2] <= 240) continue;
            var (x, y) = (i / 4 % width, i / 4 / width);
            count++;
            (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
        }
        return (count, count == 0 ? default : new Rect2I(left, top, right - left + 1, bottom - top + 1));
    }
}
