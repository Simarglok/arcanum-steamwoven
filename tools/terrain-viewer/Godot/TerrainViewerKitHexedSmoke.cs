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
        HotkeyBarRules.HexedRobesIcon, HotkeyBarRules.HexedIcon,
    ];

    /// <summary>
    /// ARC-UI-5253: the inventory window's stat buttons (676, 677) in their three states, and the hexed items' icons (791 to 797, ARC-UI-5389: 440) in the hotkey slots (the bar and the hidden bar's window) and in the message window, draw the kit's part while the
    /// set holds it (<paramref name="kitFaces"/>) and the art's own frame otherwise, each in the art's own place; a slot shows the top-left 32 x 32 of the 64 x 64 units. The smoke's hero holds no hexed item, so the slots are a hotkey view of
    /// their own over the real strip, bound as the game binds it. With ARC_STEAMWOVEN_BIGBUTTONS=1 every picture is captured in the three looks (<see cref="CaptureBigButtonStatesAsync"/>).
    /// </summary>
    private async Task CheckKitHexedAsync(string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require, bool kitFaces)
    {
        var variant = kitFaces ? "-kit" : "-own";
        var from = kitFaces ? "from the kit" : "from the art's own frame";
        if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await frames(2); }

        OpenInventory(); await frames(6);
        require(InventoryOpen && _inventoryPanel is not null, $"[{tag}] the inventory opened for the stat buttons");
        await CheckKitStatButtonsAsync("inventory", tag, size, panel, _inventoryPanel!._area, frames, require, kitFaces);
        await CheckKitOvalBoxesAsync("inventory", tag, size, panel, _inventoryPanel!._area, frames, require, kitFaces);
        EndInventory(); await frames(4);
        await CheckKitHexedIconsAsync(tag, size, panel, frames, require, kitFaces);
        GD.Print($"ARC-UI-5253 native-smoke hexed PASS {tag}{variant}");
    }

    // ARC-UI-5389: the run's kit is the real one (the variant "hexed"), so no flat colour is read.
    private bool _hexedRealKit;

    /// <summary>ARC-UI-5389: the variant "hexed" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS): only the hexed icons' three looks at each size of ARC_STEAMWOVEN_SIZES, over the kit of ARC_STEAMWOVEN_KIT, with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE.</summary>
    private async Task CaptureHexedLooksAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(BigButtonsOn, "the variant hexed needs ARC_STEAMWOVEN_BIGBUTTONS=1");
        var hudWasShown = _hud?.Visible ?? false;
        if (_hud is not null) _hud.Visible = false;
        _hexedRealKit = true;
        try
        {
            foreach (var size in SteamwovenSizes())
            {
                window.ContentScaleSize = size;
                await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                panel.Relayout();
                await WaitFramesResampledAsync(frames);
                await CheckKitHexedIconsAsync($"kit-{size.X}x{size.Y}", size, panel, frames, require, kitFaces: true);
            }
        }
        finally { _hexedRealKit = false; if (_hud is not null) _hud.Visible = hudWasShown; }
    }

    // The icons in the slots of the bar and of the hidden bar's window, and in the message window for an item and for a curse; the message log is left as it was.
    private async Task CheckKitHexedIconsAsync(string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require, bool kitFaces)
    {
        var variant = kitFaces ? "-kit" : "-own";
        var from = kitFaces ? "from the kit" : "from the art's own frame";
        Texture2D? Idle(int art) => Art(art) is { Length: > 0 } shown ? shown[0] : null;
        var looks = BigButtonsOn && kitFaces && size != default;
        // The same message under the slots in every picture.
        _messageLog.ShowItem(AreaHoverDescriptions.ItemWindow(new AreaItemDescription(HexedIcons[0], "Hexed item", AreaMessageColour.White)));
        panel.MessageLog.Render();
        foreach (var compact in new[] { false, true })
        {
            var view = new AreaHotkeyBarView { Compact = compact, ZIndex = 1 }; // over the game's own slots
            panel.AddPartUnderMessageLog(view);
            try
            {
                view.CountFont = TextFonts()?.Title;
                var bound = new AreaHotkeyBarLook(Idle(HotkeyBarRules.SlotArt), [.. Enumerable.Range(0, HotkeyBarRules.Entries).Select(i => HexedIcons[i % HexedIcons.Length])
                    .Select((art, i) => new AreaHotkeySlotLook(Idle(art), null, i == 1 ? "7" : null, false, art))], [null, null], null);
                view.Bind(bound);
                await frames(4);
                var faces = view._kitFaces.ShownForSelfTest();
                require(faces.Select(item => item.Art).SequenceEqual(kitFaces ? bound.Slots.Select(slot => slot.TypeIcon!.Value) : []), $"[{tag}] the {(compact ? "hidden bar's" : "bar's")} slots draw the hexed icons {from} (got {string.Join(",", faces.Select(item => item.Art))})");
                for (var i = 0; i < HotkeyBarRules.Entries; i++)
                {
                    require(view.IconForSelfTest(i) is not null && view._icons[i].SelfModulate.A == (kitFaces ? 0 : 1), $"[{tag}] slot {i} draws its icon once, {from}");
                    if (!kitFaces) continue;
                    var texture = faces[i].Texture.GetSize();
                    // Moved by less than a pixel with the slot's own control, and the picture as much the other way: it stands still.
                    var (spare, scale) = (faces[i].Rect.Position - new Vector2(HotkeyBarRules.SlotX[i], HotkeyBarRules.SlotTop), view.GetGlobalTransformWithCanvas().Scale.X);
                    require(faces[i].Part is { } part && part.Size.IsEqualApprox(texture / 2) && faces[i].Rect.Size == new Vector2(32, 32) && spare.Abs().X <= 1 / scale && spare.Abs().Y <= 1 / scale
                            && part.Position.DistanceTo(spare * texture / 64) < 0.01f,
                        $"[{tag}] slot {i} shows the top-left 32 x 32 units of the picture (got {faces[i].Part} of {texture} at {faces[i].Rect})");
                }
                // The count's letters are made for the exact device scale: at a new one they are drawn again, though the count is the same. (ARC-UI-6141)
                var (drawn, kept) = (0, view.Scale);
                void CountDrawn() => drawn++;
                view._counts[1].Draw += CountDrawn;
                view.Scale = kept * .75f;
                await frames(3);
                view._counts[1].Draw -= CountDrawn;
                view.Scale = kept;
                await frames(3);
                require(drawn > 0, $"[{tag}] the count of slot 1 is drawn again at a new scale of the {(compact ? "hidden bar's window" : "bar")}");
                if (compact) continue;
                for (var i = 0; i < HotkeyBarRules.Entries; i++) KitHexedColour(tag, $"slot {i}", view.SlotCentreForSelfTest(i), KitFace, kitFaces, require);
                await CaptureHudAsync($"steamwoven-{tag}-hexed-slots{variant}", frames);
                if (!looks) continue;
                for (var i = 0; i < HexedIcons.Length; i++)
                {
                    var target = new BigButtonTarget("slot", "art" + HexedIcons[i], HexedIcons[i], new Rect2(HotkeyBarRules.SlotX[i], HotkeyBarRules.SlotTop, 32, 32), point => view.GetGlobalTransform() * point, _ => { }, (_, _) => { },
                        () => view.Bind(bound));
                    await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, ["idle"], whole: i == 0 || HexedIcons[i] == HotkeyBarRules.HexedIcon);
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
            require(log._icon.SelfModulate.A == (kitFaces ? 0 : 1), $"[{tag}] the message window draws icon {art} once");
            KitHexedColour(tag, $"the message window's icon {art}", log.GetGlobalTransform() * (log._icon.Position + new Vector2(32, 32)), KitFace, kitFaces, require);
            await CaptureHudAsync($"steamwoven-{tag}-hexed-message-{art}{variant}", frames);
            if (!looks) continue;
            var target = new BigButtonTarget("message", "art" + art, art, new Rect2(log._icon.Position, new Vector2(64, 64)), point => log.GetGlobalTransform() * point, _ => { }, (_, _) => { }, log.Render);
            await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, ["idle"], whole: art == HexedIcons[0] || art == HotkeyBarRules.HexedIcon);
        }
        _messageLog.ClearHover();
        log.Render();
        await frames(2);
        require(log._kitFaces.ShownForSelfTest().Count == 0, $"[{tag}] the kit's icon goes with the message");
        // ARC-UI-5389: a curse's message takes the plain hexed icon by its kind, not by an item.
        var restore = _messageLog.Keep();
        _messageLog.Post(AreaMessageEntry.Text(AreaMessageKind.Curse, "A curse"), MessageLogNow);
        log.Render();
        await frames(3);
        require(log.IconForSelfTest() == HotkeyBarRules.HexedIcon && log._kitFaces.ShownForSelfTest().Select(item => item.Art).SequenceEqual(kitFaces ? [HotkeyBarRules.HexedIcon] : []),
            $"[{tag}] a curse's message draws icon 440 {from} (got {log.IconForSelfTest()})");
        await CaptureHudAsync($"steamwoven-{tag}-hexed-curse{variant}", frames);
        if (looks) await CaptureBigButtonStatesAsync(tag, size, panel, new BigButtonTarget("curse", "art" + HotkeyBarRules.HexedIcon, HotkeyBarRules.HexedIcon, new Rect2(log._icon.Position, new Vector2(64, 64)),
            point => log.GetGlobalTransform() * point, _ => { }, (_, _) => { }, log.Render), frames, require, ["idle"], whole: true);
        restore();
        log.Render();
        await frames(2);
        require(log._kitFaces.ShownForSelfTest().Count == 0, $"[{tag}] the curse's icon goes with its message");
    }

    /// <summary>ARC-UI-5253: the two stat buttons of the open <paramref name="window"/>, wherever its mode puts them: the inventory's own places, or beside the hero's doll in the loot window.</summary>
    private async Task CheckKitStatButtonsAsync(string window, string tag, Vector2I size, AreaGameBarPanel panel, AreaInventoryGridArea area, Func<int, Task> frames, Action<bool, string> require, bool kitFaces)
    {
        var variant = kitFaces ? "-kit" : "-own";
        var from = kitFaces ? "from the kit" : "from the art's own frame";
        var looks = BigButtonsOn && kitFaces && size != default;
        foreach (var (name, button, weapon) in new[] { ("weapon", AreaWindowButton.StatWeapon, true), ("armour", AreaWindowButton.StatArmour, false) })
        {
            var art = AreaInventoryGridArea.ArtOf(button);
            var (x, y) = AreaStatHotSpots.ArtButton(area.LookMode, weapon);
            var own = area.Look!.Art[art];
            var units = new Rect2(x, y, own.GetWidth(), own.GetHeight());
            var target = new BigButtonTarget(window, name, art, units, point => area.GetGlobalTransform() * (point * area._scale),
                at => area._GuiInput(BigMotion(at * area._scale)), (at, on) => area._GuiInput(BigClick(at * area._scale, on)), () => area.QueueRedraw());
            // A point of the button over its upper part, away from the rating number.
            var (over, away) = (new Vector2(x + units.Size.X / 2, y + 20), new Vector2(x - 20, y - 60));
            var light = new Dictionary<string, double>();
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
                KitHexedColour(tag, $"the {name} stat button, {state},", target.Viewport(over), frame switch { 1 => KitFacePressed, 2 => KitFaceHover, _ => KitFace }, kitFaces, require);
                light[state] = Light(target.Viewport(units.Position + new Vector2(4, 4)), target.Viewport(units.Position + new Vector2(units.Size.X - 4, 36)));
                await CaptureHudAsync($"steamwoven-{tag}-hexed-{window}-stat-{name}-{state}{variant}", frames);
            }
            // The art's own frames really draw: something at rest, and the lit frames brighter (a blank button would pass the checks above).
            if (!kitFaces) require(light["idle"] > 0.01 && light["hover"] > light["idle"] * 1.05 && light["pressed"] > light["idle"] * 1.05, $"[{tag}] the {name} stat button shows its own idle and lit frames (light {light["idle"]:0.000}, {light["hover"]:0.000}, {light["pressed"]:0.000})");
            target.Press(away, false);
            target.Hover(away);
            if (looks) await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, whole: weapon);
        }
    }

    // The synthetic kit's flat colour at a viewport point (a look capture has the real masters, so it reads none).
    private void KitHexedColour(string tag, string what, Vector2 at, Color colour, bool kitFaces, Action<bool, string> require)
    {
        if (KitLookCapture || _hexedRealKit) return;
        using var shot = GetViewport().GetTexture().GetImage();
        var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
        var pixel = shot.GetPixel(Math.Clamp((int)(at.X * ratio.X), 0, shot.GetWidth() - 1), Math.Clamp((int)(at.Y * ratio.Y), 0, shot.GetHeight() - 1));
        require(Near(pixel, colour) == kitFaces, $"[{tag}] {what} is {(kitFaces ? "" : "not ")}the kit part's colour (got {pixel})");
    }

    // The mean of the brightest channel over a rectangle of the viewport.
    private double Light(Vector2 from, Vector2 to)
    {
        using var shot = GetViewport().GetTexture().GetImage();
        var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
        var (sum, count) = (0.0, 0);
        for (var y = (int)(from.Y * ratio.Y); y < (int)(to.Y * ratio.Y); y += 2)
            for (var x = (int)(from.X * ratio.X); x < (int)(to.X * ratio.X); x += 2)
            {
                var pixel = shot.GetPixel(x, y);
                sum += Math.Max(pixel.R, Math.Max(pixel.G, pixel.B)); count++;
            }
        return count == 0 ? 0 : sum / count;
    }
}
