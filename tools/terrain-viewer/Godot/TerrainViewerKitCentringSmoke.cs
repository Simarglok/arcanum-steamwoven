using System.Text.Json;
using System.Text.Json.Nodes;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-DEV-4216: the in-game centring capture of the kit smoke. With ARC_STEAMWOVEN_CENTRING=DIR (and ARC_STEAMWOVEN_KIT naming the baked kit to measure) a window is read twice through the source overlay's walk:
    // over the kit (where each kit part is drawn; the parts of ARC_STEAMWOVEN_KIT over stand-ins for those it lacks, see CentringKit) and with no kit (where the original art, or the HD pack's redraw of it, is drawn). One JSON file per window and size goes to DIR; tools/steamwoven_ui/centring_check.py
    // measures them. No image is written, except the crops of the held buttons (pressed/, CaptureHeldButtonAsync).
    private static string? CentringFolder => System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_CENTRING") is { Length: > 0 } folder ? folder : null;

    private readonly Dictionary<SteamwovenStep, string> _centringKits = [];
    private readonly List<string> _centringRoots = [];   // every folder made, a half-written one too

    // The merged sets hold copies of the kit's parts, so they go with the smoke that made them.
    private void DeleteCentringKits()
    {
        foreach (var root in _centringRoots)
            try { System.IO.Directory.Delete(root, true); }
            catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { GD.Print("ARC-DEV-4216 centring kit not removed: " + exception.Message); }
        _centringRoots.Clear();
        _centringKits.Clear();
    }

    /// <summary>
    /// The kit a window is read over: the smoke's synthetic set of the step with every part of ARC_STEAMWOVEN_KIT's set laid over it (its file and its manifest record). A window background the installed kit does
    /// not hold yet is then a flat stand-in, so the parts that only draw over a kit background (the sheet's) are drawn and measured; a stand-in changes no part's place.
    /// </summary>
    private string CentringKit(SteamwovenStep step, Action<bool, string> require)
    {
        if (_centringKits.TryGetValue(step, out var made)) return made;
        var name = SteamwovenKitSet.FolderName(step);
        var real = System.IO.Path.Combine(System.Environment.GetEnvironmentVariable(SteamwovenKitRoot.EnvName) ?? "", name);
        require(System.IO.File.Exists(System.IO.Path.Combine(real, "manifest.json")), $"[centring] ARC_STEAMWOVEN_KIT holds the {name} set");
        var root = System.IO.Directory.CreateTempSubdirectory("arc-steamwoven-kit-centring-").FullName;
        _centringRoots.Add(root);
        WriteSyntheticKitSet(root, step);
        var merged = System.IO.Path.Combine(root, name);
        var manifest = JsonNode.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(real, "manifest.json")))!.AsObject();
        var records = manifest["parts"]!.AsArray();
        var held = records.Select(record => (string)record!["id"]!).ToHashSet(StringComparer.Ordinal);
        foreach (var file in System.IO.Directory.GetFiles(real, "*.png")) System.IO.File.Copy(file, System.IO.Path.Combine(merged, System.IO.Path.GetFileName(file)), true);
        foreach (var record in JsonNode.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(merged, "manifest.json")))!["parts"]!.AsArray())
            if (!held.Contains((string)record!["id"]!)) records.Add(record.DeepClone());
        System.IO.File.WriteAllText(System.IO.Path.Combine(merged, "manifest.json"), manifest.ToJsonString());
        GD.Print($"ARC-DEV-4216 centring kit {name}: {held.Count} parts of ARC_STEAMWOVEN_KIT, {records.Count - held.Count} stand-ins");
        return _centringKits[step] = root;
    }

    private static object CentringRow((UiElementSource Source, string Label, Rect2 Rect, Vector2 Shift) e) => new Dictionary<string, object>
    {
        ["label"] = e.Label, ["x"] = e.Rect.Position.X, ["y"] = e.Rect.Position.Y, ["w"] = e.Rect.Size.X, ["h"] = e.Rect.Size.Y, ["shift"] = new[] { e.Shift.X, e.Shift.Y },
    };

    /// <summary>
    /// One window, open now. <paramref name="refresh"/> redraws what does not follow the kit folder by itself; <paramref name="restore"/> puts back the kit folder the smoke ran with.
    /// </summary>
    private async Task DumpKitCentringAsync(string window, Vector2I size, SteamwovenStep step, Action refresh, Action restore, Func<int, Task> frames, Action<bool, string> require)
    {
        await MeasureRoundCentresAsync(window, size, frames, require);
        if (CentringFolder is not { } folder) return;
        var tag = $"centring {window} {size.X}x{size.Y}";
        require(_sourceOverlay is null, $"[{tag}] the source overlay is off before the capture");
        async Task<IReadOnlyList<(UiElementSource Source, string Label, Rect2 Rect, Vector2 Shift)>> ReadAsync()
        {
            _gameBarPanel?.Relayout();
            await frames(3);
            refresh();
            await frames(4);
            await WaitFramesResampledAsync(frames);
            ShowSourceOverlay(true);
            require(_sourceOverlay is not null, $"[{tag}] the source overlay needs the HD option");
            var layer = _sourceOverlay!;
            for (long until = 0; layer.ReadingsForSelfTest < 2 && SmokeWaiting(ref until);) await frames(1);
            require(layer.ReadingsForSelfTest >= 2, $"[{tag}] the overlay read the tree");
            var read = layer.UnroundedForSelfTest().ToList();
            ShowSourceOverlay(false);
            return read;
        }
        try
        {
            SteamwovenKitStore.UseRoot(CentringKit(step, require));
            require(SteamwovenKitStore.SetFor(step) is not null, $"[{tag}] the {SteamwovenKitSet.FolderName(step)} set is read");
            var kit = await ReadAsync();
            SteamwovenKitStore.UseRoot(null);
            var art = await ReadAsync();
            System.IO.Directory.CreateDirectory(folder);
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, $"{window}-{size.X}x{size.Y}.json"), JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["schema"] = 1, ["window"] = window, ["size"] = new[] { size.X, size.Y }, ["step"] = SteamwovenKitSet.FolderName(step),
                ["kit"] = kit.Where(e => e.Source == UiElementSource.Kit).Select(CentringRow).ToArray(), ["art"] = art.Where(e => e.Source != UiElementSource.Kit).Select(CentringRow).ToArray(),
            }));
            GD.Print($"ARC-DEV-4216 {tag} kit={kit.Count(e => e.Source == UiElementSource.Kit)} art={art.Count(e => e.Source != UiElementSource.Kit)}");
        }
        finally
        {
            if (_sourceOverlay is not null) ShowSourceOverlay(false);
            restore();
            _gameBarPanel?.Relayout();
            await frames(3);
            refresh();
            await frames(3);
        }
    }

    // ARC-UI-4263: the top strip's five light buttons (Character, Logbook, Inventory and the Map button's two faces), idle and lit: the events that light them do not happen in the smoke, so the state is set and put back.
    private async Task DumpBarLightsCentringAsync(Func<string, Action?, Task> dump, Func<int, Task> frames, Action<bool, string> require)
    {
        var lights = _gameBar.Lights;
        var (mask, mode) = (lights.LitMask, lights.MapMode);
        try
        {
            foreach (var (window, lit, face) in new[] { ("bar-idle-town", 0, AreaLightSlot.TownMap), ("bar-idle-world", 0, AreaLightSlot.WorldMap), ("bar-lit-town", 31, AreaLightSlot.TownMap), ("bar-lit-world", 31, AreaLightSlot.WorldMap) })
            {
                lights.Restore(lit, face);
                _gameBarPanel?.Render();
                await frames(3);
                await dump(window, null);
                require(lights.LitMask == lit && lights.MapMode == face, $"[centring] {window} keeps its lights through the capture");
            }
        }
        finally
        {
            lights.Restore(mask, mode);
            _gameBarPanel?.Render();
            await frames(3);
        }
    }

    // The play screen's ringed round buttons: the top strip's two (art 137) and the bottom strip's four (arts 470 to 473).
    private static readonly AreaBarButton[] RingedBarButtons = [.. AreaGameBarLayout.Buttons.Where(spec => spec.Art is 137 or (>= 470 and <= 473)).Select(spec => spec.Button)];

    /// <summary>
    /// ARC-UI-4453: each ringed bar button of the play screen held down by a left press, over the real kit: the crop of the rendered frame round it (pressed/play-WxH-BUTTON.png) and the kit parts drawn there while it is held
    /// (pressed/play-WxH.json). <c>centring_check.py --pressed</c> reads the pressed dome and the ring in the picture. The button is let go off its place, so nothing stays activated.
    /// </summary>
    private async Task DumpPressedCentringAsync(Vector2I size, SteamwovenStep step, string root, Func<int, Task> frames, Action<bool, string> require)
    {
        var tag = $"centring pressed {size.X}x{size.Y}";
        require(_sourceOverlay is null && _gameBarPanel is not null, $"[{tag}] the bars stand and the source overlay is off before the capture");
        require(RingedBarButtons.Length == 6, $"[{tag}] the play screen has six ringed buttons, got {RingedBarButtons.Length}");
        var panel = _gameBarPanel!;
        var rows = new List<Dictionary<string, object>>();
        // Let go off the button, so a push button does nothing. A press turns a toggle (Skills, Spells) on and opens its pane, so a click turns it off again.
        async Task LetGoAsync(AreaBarButton button, BarSmokePointer pointer)
        {
            pointer.Leave();
            pointer.ReleaseOutside();
            await frames(2);
            if (AreaGameBarLayout.Spec(button).Kind == AreaBarButtonKind.Toggle && _gameBar.IsOn(button))
            {
                pointer.Hover(); pointer.Press(); pointer.ReleaseInside(); pointer.Leave();
                await frames(4);
            }
        }
        try
        {
            SteamwovenKitStore.UseRoot(CentringKit(step, require));
            panel.Relayout();
            await frames(4);
            await WaitFramesResampledAsync(frames);
            foreach (var button in RingedBarButtons)
            {
                var rect = panel._buttons[button];
                using var pointer = new BarSmokePointer(this, panel, button);
                pointer.Hover();
                pointer.Press();
                rows.Add(await CaptureHeldButtonAsync("play", button.ToString(), AreaGameBarLayout.Buttons.First(spec => spec.Button == button).Art, rect.GetGlobalRect(), size, () => panel.FrameForSelfTest(button), null,
                    () => LetGoAsync(button, pointer), frames, require));
            }
            WriteHeldButtons("play", size, step, rows);
            GD.Print($"ARC-UI-4453 {tag} buttons={rows.Count}");
        }
        finally
        {
            if (_sourceOverlay is not null) ShowSourceOverlay(false);
            SteamwovenKitStore.UseRoot(root);
            panel.Relayout();
            await frames(3);
        }
    }

    /// <summary>
    /// One button that a press holds down now: the crop of the rendered frame round it (pressed/WINDOW-WxH-BUTTON.png) and its row for pressed/WINDOW-WxH.json, the kit parts drawn there while it is held. <paramref name="place"/> is
    /// the art's rectangle in viewport px, <paramref name="shown"/> the frame the button shows (1 is Down, 0 idle), <paramref name="letGo"/> ends the press without activating anything.
    /// <paramref name="pressAgain"/> repeats a press that goes through the window's GUI, whose engine can drop the hover at any frame (ARC-DEV-3371); null for one that does not.
    /// </summary>
    private async Task<Dictionary<string, object>> CaptureHeldButtonAsync(string window, string button, int art, Rect2 place, Vector2I size, Func<int> shown, Action? pressAgain, Func<Task> letGo, Func<int, Task> frames, Action<bool, string> require)
    {
        var tag = $"centring pressed {window} {size.X}x{size.Y}";
        Image shot;
        List<(UiElementSource Source, string Label, Rect2 Rect, Vector2 Shift)> kit;
        // frames: counts presses, not time; each attempt holds by the clock (HoldDownAsync) and waits for the overlay with SmokeWaiting
        for (var attempt = 1; ; attempt++)
        {
            await HoldDownAsync(frames);
            shot = GetViewport().GetTexture().GetImage();
            ShowSourceOverlay(true);
            require(_sourceOverlay is not null, $"[{tag}] the source overlay needs the HD option");
            var layer = _sourceOverlay!;
            for (long until = 0; layer.ReadingsForSelfTest < 2 && SmokeWaiting(ref until);) await frames(1);
            require(layer.ReadingsForSelfTest >= 2, $"[{tag}] the overlay read the tree");
            kit = [.. layer.UnroundedForSelfTest().Where(e => e.Source == UiElementSource.Kit && e.Rect.HasPoint(place.GetCenter()) && e.Rect.Size.X < 3 * place.Size.X)];
            ShowSourceOverlay(false);
            // Read after the picture and the parts: still held, so both are of the pressed state (a lost focus or hover lets a held button go).
            if (shown() == 1 || pressAgain is null || attempt == 3) break;
            GD.Print($"ARC-UI-5553 {tag} {button} lost its press, pressed again");
            shot.Dispose();
            pressAgain();
        }
        using var picturedFrame = shot;
        require(new Vector2I(shot.GetWidth(), shot.GetHeight()) == size, $"[{tag}] the frame is {size}, got {shot.GetWidth()}x{shot.GetHeight()}");
        require(shown() == 1, $"[{tag}] {button} shows its pressed frame while it is held, got {shown()}");
        await letGo();
        require(shown() == 0, $"[{tag}] {button} is idle again after it is let go, got {shown()}");
        var crop = new Rect2I((Vector2I)place.Position, (Vector2I)place.Size).Grow((int)(place.Size.X * 0.6f)).Intersection(new Rect2I(Vector2I.Zero, size));
        var folder = System.IO.Path.Combine(CentringFolder!, "pressed");
        System.IO.Directory.CreateDirectory(folder);
        var picture = $"{window}-{size.X}x{size.Y}-{button}.png";
        using var part = shot.GetRegion(crop);
        if (part.SavePng(System.IO.Path.Combine(folder, picture)) != Error.Ok) throw new InvalidOperationException("ARC-UI-4453 pressed crop not saved: " + picture);
        return new() { ["button"] = button, ["art"] = art, ["picture"] = picture, ["corner"] = new[] { crop.Position.X, crop.Position.Y }, ["kit"] = kit.Select(CentringRow).ToArray() };
    }

    private static void WriteHeldButtons(string window, Vector2I size, SteamwovenStep step, List<Dictionary<string, object>> rows) =>
        System.IO.File.WriteAllText(System.IO.Path.Combine(CentringFolder!, "pressed", $"{window}-{size.X}x{size.Y}.json"), JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["schema"] = 1, ["window"] = window, ["size"] = new[] { size.X, size.Y }, ["step"] = SteamwovenKitSet.FolderName(step), ["buttons"] = rows,
        }));

    /// <summary>
    /// ARC-UI-5553: the menu strips' two ringed buttons, Back (art 323) and Next (art 321), held down on the new character screen, as <see cref="DumpPressedCentringAsync"/> holds the bars'. The press is let go in the
    /// middle of the screen, on no button, so the screen stays open.
    /// </summary>
    private async Task DumpPressedMenuCentringAsync(Vector2I size, SteamwovenFullScreenPlan plan, AreaNewCharacterArtView view, Action restore, Func<int, Task> frames, Action<bool, string> require)
    {
        var step = plan.Layout.Step;
        require(_sourceOverlay is null && view.IsVisibleInTree(), $"[centring pressed new-character {size.X}x{size.Y}] the screen stands and the source overlay is off before the capture");
        var rows = new List<Dictionary<string, object>>();
        void Point(Vector2 at) => GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
        void Button(Vector2 at, bool down) => GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at }, true);
        var away = new Vector2(plan.Zone.X + plan.Zone.Width / 2, plan.Zone.Y + plan.Zone.Height / 2);
        try
        {
            SteamwovenKitStore.UseRoot(CentringKit(step, require));
            view.QueueRedraw();
            await frames(4);
            await WaitFramesResampledAsync(frames);
            foreach (var button in new[] { AreaNewCharacterArtButton.Cancel, AreaNewCharacterArtButton.Accept })
            {
                var (art, x, y) = AreaNewCharacterArtLayout.Button(button);
                var place = view.GetGlobalTransform() * new Rect2(x, y, 61, 61);
                void Press() { Point(place.GetCenter()); Button(place.GetCenter(), true); }
                Press();
                rows.Add(await CaptureHeldButtonAsync("new-character", art == AreaPremadeBrowserArtLayout.BackArt ? "Back" : "Next", art, place, size, () => view.Frame(button), Press, async () =>
                {
                    Point(away);
                    Button(away, false);
                    await frames(2);
                }, frames, require));
                require(view.IsVisibleInTree(), $"[centring pressed new-character {size.X}x{size.Y}] the screen stays open after {button} is let go");
            }
            WriteHeldButtons("new-character", size, step, rows);
            GD.Print($"ARC-UI-5553 centring pressed new-character {size.X}x{size.Y} buttons={rows.Count}");
        }
        finally
        {
            if (_sourceOverlay is not null) ShowSourceOverlay(false);
            // A failed check may leave a button held.
            if (view._pressed is not null) Button(away, false);
            restore();
            view.QueueRedraw();
            await frames(3);
        }
    }

    // ARC-UI-4263: the open barter window shown as the follower's (art 825), which alone has the two cycle buttons (arts 757 and 758), and put back as it was.
    private async Task DumpFollowerBarterCentringAsync(Func<string, Action?, Task> dump, Func<int, Task> frames, Action<bool, string> require)
    {
        require(_barterPanel?.ArtForSelfTest() is not null && _barterPanel.View is not null, "[centring] the barter window has its art");
        var panel = _barterPanel!;
        var (plain, shown) = (panel.ArtForSelfTest()!.Value, panel.View!);
        try
        {
            panel.Render(shown, null, (plain.Inventory, plain.Frame with { Background = AreaBarterArtLayout.FollowerArt }));
            await frames(4);
            require(panel._area.CycleShown, "[centring] the follower's barter window shows its cycle buttons");
            await dump("barter-follower", () => { AreaKitFixturesProbes.ResetForSelfTest(); panel._area.QueueRedraw(); });
        }
        finally
        {
            panel.Render(shown, null, plain);
            await frames(4);
        }
    }

    // The windows of the play screen that draw socketed kit parts, or have a kit background that may come to.
    private async Task DumpPlayCentringAsync(Vector2I size, SteamwovenHudPlan plan, string root, Func<int, Task> frames, Action<bool, string> require)
    {
        var step = plan.Layout.Step;
        Task Dump(string window, Action? refresh = null) => DumpKitCentringAsync(window, size, step, refresh ?? (() => { }), () => SteamwovenKitStore.UseRoot(root), frames, require);
        _smokeKitBackdrop = null;
        await Dump("play");
        if (CentringFolder is not null)
        {
            await DumpBarLightsCentringAsync(Dump, frames, require);
            await DumpPressedCentringAsync(size, step, root, frames, require);
        }

        OpenInventory(); await frames(5);
        require(InventoryOpen, "[centring] the inventory opens");
        await Dump("inventory");
        EndInventory(); await frames(3);

        // The doll and bag buttons (338, 339) stand in the loot and barter windows only. The loot window is over a pile the size's loot check left on the hero's tile.
        var pile = _areaSession?.QueryJunkPiles().FirstOrDefault()?.Entity;
        require(pile is not null, "[centring] the loot check left a pile for the loot window");
        OpenInventory(pile!); await frames(5);
        require(InventoryOpen, "[centring] the loot window opens");
        await Dump("loot");
        EndInventory(); await frames(3);
        for (long until = 0; _barterData is null && SmokeWaiting(ref until);) { AdoptBarterData(); await frames(1); }
        var barter = SteamwovenBarter();
        require(barter is not null, "[centring] the map has a trading NPC for the barter window");
        OpenBarterWindow(barter!); await frames(6);
        require(BarterOpen, "[centring] the barter window opens");
        await Dump("barter");
        await DumpFollowerBarterCentringAsync(Dump, frames, require);
        CloseBarterByPlayer(); await frames(3);

        OpenSheet(); await frames(5);
        require(SheetOpen, "[centring] the sheet opens");
        foreach (var (tab, name) in new[] { (AreaSheetTab.Skills, "sheet-skills"), (AreaSheetTab.Tech, "sheet-tech"), (AreaSheetTab.Spells, "sheet-spells"), (AreaSheetTab.Schemes, "sheet-schemes") })
        {
            _sheetPanel!.SelectTabForSelfTest(tab);
            await frames(4);
            await Dump(name);
        }
        EndSheet(); await frames(3);

        OpenLogbook(); await frames(5);
        require(LogbookOpen, "[centring] the logbook opens");
        await Dump("logbook");
        CloseLogbookByPlayer(); await frames(3);

        OpenSchematics(); await frames(5);
        require(SchematicsOpen, "[centring] the schematics open");
        await Dump("schematics");
        CloseSchematicsByPlayer(); await frames(3);

        // The ringed buttons of the quantity pane, the map note entry and the dialog box, each view bound with the original's arts and stood at the bars' scale (the game opens them only over a state the smoke has not).
        var factor = plan.Column.TopStrip.Width / 800f;
        var layer = new CanvasLayer { Name = "KitCentringViews", Layer = 60 };
        AddChild(layer);
        try
        {
            var pane = new AreaQuantityPaneView { Scale = new Vector2(factor, factor) };
            var note = new AreaMapNoteEntryView { Position = new Vector2(0, 220 * factor), Scale = new Vector2(factor, factor) };
            layer.AddChild(pane); layer.AddChild(note);
            // A view takes or drops the kit's face when it is bound, so each reading binds again.
            void Bind()
            {
                pane.Bind(new(null, [.. QuantityPaneRules.Buttons.Select(button => Art(button.Art))], null));
                note.Bind(new(null, [.. MapNoteEntry.Buttons.Select(b => Art(b.Art))], [.. MapNoteEntry.Markers.Select(m => Art(m.Art))], null!));
                note.SetState("", 0);
            }
            Bind();
            await Dump("quantity-note", Bind);
            pane.Visible = note.Visible = false;
            require(DialogBoxArt() is not null, "[centring] the dialog box art loads");
            var dialog = new AreaDialogBoxView();
            layer.AddChild(dialog);
            dialog.SetArt(DialogBoxArt()!);
            dialog.Show("?", AreaDialogBoxKind.YesNo, (420, 20));
            await Dump("dialog-box", dialog.QueueRedraw);
        }
        finally { layer.QueueFree(); }
        await frames(3);
    }
}
