using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-5253: the arts of the hexed items' icons, in the order the smoke puts them on the slots.
    private static readonly int[] HexedIcons =
    [
        HotkeyBarRules.HexedMeleeIcon, HotkeyBarRules.HexedBowIcon, HotkeyBarRules.HexedShieldIcon, HotkeyBarRules.HexedClothesIcon, HotkeyBarRules.HexedMedallionIcon, HotkeyBarRules.HexedRingIcon,
        HotkeyBarRules.HexedRobesIcon,
    ];

    /// <summary>
    /// ARC-UI-5253: the inventory window's stat buttons (676, 677) in their three states, and the hexed items' icons (791 to 797) in the hotkey slots (the bar and the hidden bar's window) and in the message window, draw the kit's part while the
    /// set holds it (<paramref name="kitFaces"/>) and the art's own frame otherwise, each in the art's own place; a slot shows the top-left 32 x 32 of the 64 x 64 units. The smoke's hero holds no hexed item, so the slots are a hotkey view of
    /// their own over the real strip, bound as the game binds it. With ARC_STEAMWOVEN_BIGBUTTONS=1 every picture is captured in the three looks (<see cref="CaptureBigButtonStatesAsync"/>).
    /// </summary>
    private async Task CheckKitHexedAsync(string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require, bool kitFaces)
    {
        var variant = kitFaces ? "-kit" : "-own";
        var from = kitFaces ? "from the kit" : "from the art's own frame";
        Texture2D? Idle(int art) => Art(art) is { Length: > 0 } shown ? shown[0] : null;
        // The synthetic kit's flat colour at a viewport point (a look capture has the real masters, so it reads none).
        void Colour(string what, Vector2 at, Color colour)
        {
            if (KitLookCapture) return;
            using var shot = GetViewport().GetTexture().GetImage();
            var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
            var pixel = shot.GetPixel(Math.Clamp((int)(at.X * ratio.X), 0, shot.GetWidth() - 1), Math.Clamp((int)(at.Y * ratio.Y), 0, shot.GetHeight() - 1));
            require(Near(pixel, colour) == kitFaces, $"[{tag}] {what} is {(kitFaces ? "" : "not ")}the kit part's colour (got {pixel})");
        }
        var looks = BigButtonsOn && kitFaces && size != default;
        if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await frames(2); }

        OpenInventory(); await frames(6);
        require(InventoryOpen && _inventoryPanel is not null, $"[{tag}] the inventory opened for the stat buttons");
        var area = _inventoryPanel!._area;
        foreach (var (name, button, weapon) in new[] { ("weapon", AreaWindowButton.StatWeapon, true), ("armour", AreaWindowButton.StatArmour, false) })
        {
            var art = AreaInventoryGridArea.ArtOf(button);
            var (x, y) = AreaStatHotSpots.ArtButton(area.LookMode, weapon);
            var own = area.Look!.Art[art];
            var units = new Rect2(x, y, own.GetWidth(), own.GetHeight());
            var target = new BigButtonTarget("inventory", name, art, units, point => area.GetGlobalTransform() * (point * area._scale),
                at => area._GuiInput(BigMotion(at * area._scale)), (at, on) => area._GuiInput(BigClick(at * area._scale, on)), () => area.QueueRedraw());
            // A point of the button over its upper part, away from the rating number.
            var (over, away) = (new Vector2(x + units.Size.X / 2, y + 20), new Vector2(x - 20, y - 60));
            foreach (var (state, frame) in new[] { ("idle", 0), ("hover", 2), ("pressed", 1) })
            {
                target.Hover(state == "idle" ? away : over);
                if (state == "pressed") target.Press(over, true);
                target.Redraw();
                await frames(3);
                var faces = area._flatFaces.ShownForSelfTest().Where(item => item.Art == art).ToArray();
                require(area.ButtonsDrawnForSelfTest()[button] == frame, $"[{tag}] the {name} stat button is on frame {frame} when {state} (got {area.ButtonsDrawnForSelfTest()[button]})");
                require(kitFaces ? faces.Length == 1 && ReferenceEquals(faces[0].Texture, AreaKitFlatFaces.Face(art, frame, GetViewport().GetVisibleRect().Size)) : faces.Length == 0, $"[{tag}] the {name} stat button, {state}, is drawn {from}");
                if (kitFaces) require(faces[0].Rect.IsEqualApprox(new Rect2(units.Position * area._scale, units.Size * area._scale)), $"[{tag}] the {name} stat button keeps the art's rectangle (got {faces[0].Rect})");
                Colour($"the {name} stat button, {state},", target.Viewport(over), frame switch { 1 => KitFacePressed, 2 => KitFaceHover, _ => KitFace });
                await CaptureHudAsync($"steamwoven-{tag}-hexed-stat-{name}-{state}{variant}", frames);
            }
            target.Press(away, false);
            target.Hover(away);
            if (looks) await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, whole: weapon);
        }
        EndInventory(); await frames(4);

        foreach (var compact in new[] { false, true })
        {
            var view = new AreaHotkeyBarView { Compact = compact, ZIndex = 1 }; // over the game's own slots
            panel.AddPartUnderMessageLog(view);
            try
            {
                view.CountFont = TextFonts()?.Title;
                var bound = new AreaHotkeyBarLook(Idle(HotkeyBarRules.SlotArt), [.. Enumerable.Range(0, HotkeyBarRules.Entries).Select(i => i < HexedIcons.Length
                    ? new AreaHotkeySlotLook(Idle(HexedIcons[i]), null, i == 1 ? "7" : null, false, HexedIcons[i]) : new AreaHotkeySlotLook(null, null, null, false))], [null, null], null);
                view.Bind(bound);
                await frames(4);
                var faces = view._kitFaces.ShownForSelfTest();
                require(faces.Select(item => item.Art).SequenceEqual(kitFaces ? HexedIcons : []), $"[{tag}] the {(compact ? "hidden bar's" : "bar's")} slots draw the hexed icons {from} (got {string.Join(",", faces.Select(item => item.Art))})");
                for (var i = 0; i < HexedIcons.Length; i++)
                {
                    require(view.IconForSelfTest(i) is not null && view._icons[i].SelfModulate.A == (kitFaces ? 0 : 1), $"[{tag}] slot {i} draws its icon once, {from}");
                    if (!kitFaces) continue;
                    var texture = faces[i].Texture.GetSize();
                    require(faces[i].Rect == new Rect2(HotkeyBarRules.SlotX[i], HotkeyBarRules.SlotTop, 32, 32) && faces[i].Part is { } part && part.Position == Vector2.Zero && part.Size.IsEqualApprox(texture / 2),
                        $"[{tag}] slot {i} shows the top-left 32 x 32 units of the picture (got {faces[i].Part} of {texture} at {faces[i].Rect})");
                }
                if (compact) continue;
                for (var i = 0; i < HexedIcons.Length; i++) Colour($"slot {i}", view.SlotCentreForSelfTest(i), KitFace);
                await CaptureHudAsync($"steamwoven-{tag}-hexed-slots{variant}", frames);
                if (!looks) continue;
                for (var i = 0; i < HexedIcons.Length; i++)
                {
                    var target = new BigButtonTarget("slot", "art" + HexedIcons[i], HexedIcons[i], new Rect2(HotkeyBarRules.SlotX[i], HotkeyBarRules.SlotTop, 32, 32), point => view.GetGlobalTransform() * point, _ => { }, (_, _) => { },
                        () => view.Bind(bound));
                    await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, ["idle"], whole: i == 0);
                }
            }
            finally { view.QueueFree(); await frames(2); }
        }

        var log = panel.MessageLog;
        foreach (var art in HexedIcons)
        {
            _messageLog.ShowItem(AreaHoverDescriptions.ItemWindow(new AreaItemDescription(art, "Hexed item", AreaMessageColour.White)));
            log.Render();
            await frames(3);
            var faces = log._kitFaces.ShownForSelfTest();
            require(log.IconForSelfTest() == art, $"[{tag}] the message window shows icon {art} (got {log.IconForSelfTest()})");
            require(kitFaces ? faces.Count == 1 && faces[0].Art == art && faces[0].Part is null && faces[0].Rect == new Rect2(log._icon.Position, new Vector2(64, 64)) : faces.Count == 0, $"[{tag}] the message window draws icon {art} whole {from}");
            Colour($"the message window's icon {art}", log.GetGlobalTransform() * (log._icon.Position + new Vector2(32, 32)), KitFace);
            await CaptureHudAsync($"steamwoven-{tag}-hexed-message-{art}{variant}", frames);
            if (!looks) continue;
            var target = new BigButtonTarget("message", "art" + art, art, new Rect2(log._icon.Position, new Vector2(64, 64)), point => log.GetGlobalTransform() * point, _ => { }, (_, _) => { }, log.Render);
            await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, ["idle"], whole: art == HexedIcons[0]);
        }
        _messageLog.ClearHover();
        log.Render();
        await frames(2);
        require(log._kitFaces.ShownForSelfTest().Count == 0, $"[{tag}] the kit's icon goes with the message");
        GD.Print($"ARC-UI-5253 native-smoke hexed PASS {tag}{variant}");
    }
}
