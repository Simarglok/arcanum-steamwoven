using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// ARC-UI-3335: the four pop-up panels of <see cref="AreaKitPanels"/> (the Fate window, the Sleep window, the quit question's box, the follower's order menu) over the world: each draws the kit's part over the art's rectangle with the shared soft
    /// shadow outside it, the shadow darkens the picture beside the panel by the rule's share, and without the kit's part the art's own frame stands with no shadow. With ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE each is captured in the three
    /// looks (<see cref="CaptureBigButtonStatesAsync"/>). The smoke's hero may have no place to sleep, and no follower, so those windows and the box are views of the check's own, bound as the game binds them.
    /// </summary>
    private async Task CheckKitPanelsAsync(string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await frames(2); }
        for (long until = 0; !(FateArtReadyForSelfTest && SleepArtReadyForSelfTest) && SmokeWaiting(ref until);) await frames(1);
        require(FateArtReadyForSelfTest && SleepArtReadyForSelfTest && DialogBoxArt() is not null, $"[{tag}] the pop-ups' art is read");

        ToggleFate("smoke");
        await frames(3);
        var fate = FateViewForSelfTest!;
        require(FateOpen, $"[{tag}] the Fate window opened: {_gameBarNotice}");
        await CheckKitPanelAsync("fate", AreaFateLayout.BackgroundArt, fate, fate._kitPanel, () => { fate.Place(); fate.QueueRedraw(); }, tag, size, panel, frames, require);
        ToggleFate("smoke");
        await frames(2);

        var layer = new CanvasLayer { Name = "KitPanelsSmoke", Layer = 4 };
        AddChild(layer);
        var quit = new AreaQuitPanel();
        var portraits = new AreaFollowerPortraits();
        try
        {
            var sleep = new AreaSleepView();
            layer.AddChild(sleep);
            var sleepArt = _sleepArtTask!.Result;
            sleep.SetArt(AreaSleepLayout.ArtNumbers.Where(number => number != AreaSleepLayout.FontArt).ToDictionary(number => number,
                number => sleepArt.Art[number].Frames.Select(frame => (Texture2D)InterfaceHd.Texture(frame, premultipliedAlpha: true)).ToArray()), new AreaArtFontFace(sleepArt.Art[AreaSleepLayout.FontArt].Frames));
            sleep.Open([.. Enumerable.Range(0, AreaRestRules.ButtonCount(false)).Select(i => SleepTexts().Label(i, false))]);
            await CheckKitPanelAsync("sleep", AreaSleepLayout.BackgroundArt, sleep, sleep._kitPanel, () => { sleep.Place(); sleep.QueueRedraw(); }, tag, size, panel, frames, require);
            sleep.CloseView();

            AddChild(quit);
            quit.SetDialogArt(DialogBoxArt()!);
            quit.Ask(QuitTextsNow().Text(AreaMainMenuTexts.QuitQuestion));
            await CheckKitPanelAsync("quit", AreaDialogBoxLayout.BackgroundArt, quit._dialog, quit._dialog._kitPanel, quit._dialog.QueueRedraw, tag, size, panel, frames, require);
            // Its cover would darken the next panel's picture.
            quit.Dismiss();

            for (long until = 0; _portraitContent is not { ArtReady: true } && SmokeWaiting(ref until);) await frames(1);
            var content = _portraitContent;
            require(content is { ArtReady: true }, $"[{tag}] the follower panel's art is read");
            AddChild(portraits);
            portraits.Bind(InterfaceTextures(content!.Art));
            (portraits.MenuTexts, portraits.MenuFont) = (content.Menu, TextFonts()?.Text);
            portraits.Show([("smoke:0", "F0", (AreaLife?)new AreaLife(100, 100, 50, 60, 0), (Texture2D?)null)]);
            await frames(2);
            // A change of the window's size closes the menu, so a redraw opens it again.
            void Orders() { if (portraits.MenuShown) portraits.LayMenuPanel(); else portraits.OpenMenu("smoke:0"); }
            Orders();
            require(portraits.MenuShown && portraits._menuPanel is not null, $"[{tag}] the order menu opened with its panel");
            await CheckKitPanelAsync("orders", AreaFollowerPanelRules.MenuArt, portraits._menu, portraits._menuPanel!, Orders, tag, size, panel, frames, require);
        }
        finally { layer.QueueFree(); quit.QueueFree(); portraits.QueueFree(); await frames(2); }
        GD.Print($"ARC-UI-3335 native-smoke kit-panels PASS {tag}");
        await CheckStripPanesAsync(tag, panel, frames, require);
        await CheckFollowerFrameLooksAsync(tag, frames, require);
        await CheckFollowerButtonLooksAsync(tag, frames, require);
    }

    private async Task CheckKitPanelAsync(string name, int art, Control view, AreaKitPanelLayer kit, Action redraw, string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        redraw();
        await frames(3);
        await WaitFramesResampledAsync(frames);
        var units = new Rect2(Vector2.Zero, view.Size);
        require(kit.Visible && kit._face._items is [var item] && item.Art == art && item.Rect == units && SteamwovenKitStore.PartOf(item.Texture) == AreaKitPanels.Table[art].Part,
            $"[{tag}] the {name} panel is {AreaKitPanels.Table[art].Part} over its art's rectangle {units}");
        var reach = AreaKitPanels.ShadowReach;
        require(kit._shadow.Position == new Vector2(-reach, -reach) && kit._shadow.Size == units.Size + new Vector2(2 * reach, 2 * reach), $"[{tag}] the {name} panel's shadow lies round it (got {kit._shadow.GetRect()})");

        // The picture beside the lower edge with the shadow and without it: the rule's share of black, the median over the points, over a light sheet of the check's own just under the pop-up's layer (the world may be dark or move).
        async Task<Image> Shot() { await frames(3); return GetViewport().GetTexture().GetImage(); }
        var sheet = new CanvasLayer { Name = "KitPanelsSheet", Layer = view.GetCanvasLayerNode().Layer - 1 };
        var light = new ColorRect { Color = new Color(.8f, .8f, .8f), MouseFilter = Control.MouseFilterEnum.Ignore };
        light.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        sheet.AddChild(light);
        AddChild(sheet);
        using (var with = await Shot())
        {
            kit._shadow.Visible = false;
            using var without = await Shot();
            kit._shadow.Visible = true;
            var toScreen = view.GetGlobalTransformWithCanvas();
            var ratios = new List<float>();
            // The engine puts a canvas item's origin on a whole pixel, and a pixel shows the shadow at its centre: the rule is read there.
            toScreen.Origin = toScreen.Origin.Round();
            var y = units.Size.Y + 2f;
            var read = (toScreen.AffineInverse() * ((toScreen * new Vector2(units.Size.X / 2, y)).Floor() + new Vector2(.5f, .5f))).Y;
            for (var x = units.Size.X * .3f; x < units.Size.X * .8f; x += 2f)
            {
                var at = (Vector2I)(toScreen * new Vector2(x, y)).Floor();
                if (at.X < 0 || at.Y < 0 || at.X >= with.GetWidth() || at.Y >= with.GetHeight()) continue;
                var (a, b) = (with.GetPixelv(at), without.GetPixelv(at));
                if (b.R + b.G + b.B > .3f) ratios.Add((a.R + a.G + a.B) / (b.R + b.G + b.B));
            }
            ratios.Sort();
            var share = 1f - AreaKitPanels.ShadowAt(units.Size.X, units.Size.Y, units.Size.X / 2, read);
            require(ratios.Count >= 10, $"[{tag}] the {name} panel's shadow is measured at 10 points or more (got {ratios.Count})");
            require(Math.Abs(ratios[ratios.Count / 2] - share) < .03f, $"[{tag}] the {name} panel's shadow leaves {share:F3} of the picture {read - units.Size.Y:F2} units under it (got {ratios[ratios.Count / 2]:F3} of {ratios.Count} points)");
            GD.Print($"ARC-UI-3335 {tag} {name} shadow at={read - units.Size.Y:F2} share={share:F3} measured={ratios[ratios.Count / 2]:F3} points={ratios.Count}");
        }
        sheet.QueueFree();

        AreaKitFlatFaces.SuppressedForSelfTest.Add(art);
        try { redraw(); await frames(3); require(!kit.Visible, $"[{tag}] without the kit's part the {name} panel is the art's own frame with no shadow"); }
        finally { AreaKitFlatFaces.SuppressedForSelfTest.Remove(art); redraw(); await frames(3); }
        require(kit.Visible, $"[{tag}] the {name} panel is the kit's again");
        if (!BigButtonsOn) return;
        var target = new BigButtonTarget("panel", name, art, units, point => view.GetGlobalTransformWithCanvas() * point, _ => { }, (_, _) => { }, redraw) { Margin = 24 };
        await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, ["idle"], whole: true);
    }

    /// <summary>ARC-UI-3335: the variant "panels" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS): only the checks and pictures of the pop-up panels at each size of ARC_STEAMWOVEN_SIZES, over the kit of ARC_STEAMWOVEN_KIT.</summary>
    private async Task CheckKitPanelLooksAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        var hudWasShown = _hud?.Visible ?? false;
        if (_hud is not null) _hud.Visible = false;
        try
        {
            foreach (var size in SteamwovenSizes())
            {
                window.ContentScaleSize = size;
                await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                panel.Relayout();
                await WaitFramesResampledAsync(frames);
                await CheckPopupScaleAsync($"kit-{size.X}x{size.Y}", panel._plan, frames, require);
                await CheckKitPanelsAsync($"kit-{size.X}x{size.Y}", size, panel, frames, require);
                await CaptureStripLooksAsync($"kit-{size.X}x{size.Y}", size, panel, frames, require);
            }
        }
        finally { if (_hud is not null) _hud.Visible = hudWasShown; }
    }
}
