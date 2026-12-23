using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-5368: a box has no hover and no pressed look: with nothing held, pointing at it and pressing the button on it leave its rest face, pixel for pixel.</summary>
    private async Task CheckKitOvalBoxPointedAsync(string window, string tag, string name, int art, Rect2 units, AreaInventoryGridArea area, Func<int, Task> frames, Action<bool, string> require, bool kitFaces)
    {
        area.Hold(null);
        Image Crop()
        {
            using var shot = GetViewport().GetTexture().GetImage();
            var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
            Vector2 Pixel(Vector2 at) => area.GetGlobalTransform() * (at * area._scale) * ratio;
            var (from, to) = (Pixel(units.Position), Pixel(units.End));
            return shot.GetRegion(new Rect2I((int)from.X, (int)from.Y, (int)(to.X - from.X), (int)(to.Y - from.Y)));
        }
        async Task<byte[]> Pixels(Vector2 at) { area.MoveAt(at); area.QueueRedraw(); await frames(3); using var crop = Crop(); return crop.GetData(); }
        var rest = await Pixels(units.Position - new Vector2(40, 40));
        var pointed = await Pixels(units.GetCenter());
        area._GuiInput(BigClick(units.GetCenter() * area._scale, true));
        var pressed = await Pixels(units.GetCenter());
        area._GuiInput(BigClick(units.GetCenter() * area._scale, false));
        var faces = area._flatFaces.ShownForSelfTest().Where(item => item.Art == art).ToArray();
        require(faces.Length == (kitFaces ? 1 : 0), $"[{tag}] the {window} window's {name} box shows its rest art {art} under the pointer");
        require(rest.Length > 0 && rest.AsSpan().SequenceEqual(pointed) && rest.AsSpan().SequenceEqual(pressed), $"[{tag}] the {window} window's {name} box looks the same at rest, pointed at and pressed with nothing held");
        GD.Print($"ARC-UI-5368 {tag} {window} {name}: rest = pointed at = pressed, {rest.Length} bytes");
    }

    /// <summary>
    /// ARC-UI-5368: the parchment boxes Use, Drop and (barter) Gamble of the open <paramref name="window"/>: at rest, with an item the box takes over them (lit) and, in the loot and barter windows, with one it refuses, each drawn once from the kit's
    /// part in the art's own rectangle while the set holds it (<paramref name="kitFaces"/>) and from the art's own frame otherwise. The kit's colour (synthetic set) is read at the box's middle; the held item's layer stands over the boxes'. The item is held far from the box (its
    /// offset in the item), so the pictures show the box alone. With ARC_STEAMWOVEN_BIGBUTTONS=1 every state is captured in the three looks (<see cref="CaptureBigButtonStatesAsync"/>).
    /// </summary>
    private async Task CheckKitOvalBoxesAsync(string window, string tag, Vector2I size, AreaGameBarPanel panel, AreaInventoryGridArea area, Func<int, Task> frames, Action<bool, string> require, bool kitFaces)
    {
        var barter = area.BarterLook;
        // The own window draws no refused box (mode 0 never picks a holder's item).
        var partner = barter || window == "loot";
        var boxes = new List<(string Name, int Off, int On, int Refused, (int X, int Y) At)>
        {
            ("use", AreaInventoryArtLayout.UseOffArt, AreaInventoryArtLayout.UseOnArt, AreaLootArtLayout.UseRefusedArt, AreaInventoryArtLayout.UseBox),
            ("drop", AreaInventoryArtLayout.DropOffArt, AreaInventoryArtLayout.DropOnArt, AreaLootArtLayout.DropRefusedArt, AreaInventoryArtLayout.DropBox),
        };
        if (barter) boxes.Add(("gamble", AreaBarterArtLayout.GambleOffArt, AreaBarterArtLayout.GambleOnArt, AreaBarterArtLayout.GambleRefusedArt, AreaBarterArtLayout.GambleBox));
        foreach (var box in boxes)
        {
            var units = new Rect2(box.At.X, box.At.Y, 80, 43);
            await CheckKitOvalBoxPointedAsync(window, tag, box.Name, box.Off, units, area, frames, require, kitFaces);
            foreach (var (state, art) in partner ? new[] { ("lit", box.On), ("refused", box.Refused) } : [("lit", box.On)])
            {
                void Move(Vector2 at)
                {
                    var over = units.HasPoint(at);
                    area.Hold(over ? new AreaInventoryHeld("ARC-UI-5368-smoke", null, 99) { Partner = state == "refused" } : null);
                    area.MoveAt(at);
                    area.TrackGambleAt(at);
                    if (over && box.Name == "gamble") area.SetGambleGate(state == "lit");
                    area.QueueRedraw();
                }
                var target = new BigButtonTarget(window, box.Name + "-" + state, box.Off, units, point => area.GetGlobalTransform() * (point * area._scale), Move, (_, _) => { }, () => area.QueueRedraw()) { OtherArts = [art] };
                var away = new Vector2(box.At.X - 40, box.At.Y - 40);
                foreach (var (at, shown, what) in new[] { (away, box.Off, "at rest"), (units.GetCenter(), art, state) })
                {
                    Move(at);
                    await frames(3);
                    var faces = area._flatFaces.ShownForSelfTest().Where(item => item.Art is var number && (number == box.Off || number == box.On || number == box.Refused)).ToArray();
                    require(kitFaces ? faces.Length == 1 && faces[0].Art == shown && ReferenceEquals(faces[0].Texture, AreaKitFlatFaces.Face(shown, 0, GetViewport().GetVisibleRect().Size)) : faces.Length == 0,
                        $"[{tag}] the {window} window's {box.Name} box, {what}, is art {shown} {(kitFaces ? "from the kit" : "from its own frame")} (the layer shows {string.Join(",", faces.Select(face => face.Art))})");
                    if (kitFaces) require(faces[0].Rect.IsEqualApprox(new Rect2(units.Position * area._scale, units.Size * area._scale)), $"[{tag}] the {box.Name} box keeps the art's rectangle (got {faces[0].Rect})");
                    KitHexedColour(tag, $"the {window} window's {box.Name} box, {what},", target.Viewport(units.GetCenter()), KitFace, kitFaces, require);
                }
                Move(away);
                if (BigButtonsOn && kitFaces && size != default) await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, ["idle", "hover"], whole: box.Name == "use" && state == "lit");
            }
        }
        require(area.GetNode<Control>("Held").GetIndex() > area._flatFaces.GetIndex(), $"[{tag}] the {window} window draws the held item over its boxes");
        area.Hold(null);
        await frames(2);
        GD.Print($"ARC-UI-5368 native-smoke oval boxes PASS {tag} {window} {(kitFaces ? "kit" : "own")}");
    }
}
