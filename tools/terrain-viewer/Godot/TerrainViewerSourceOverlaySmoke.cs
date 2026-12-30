using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-4215: the part of the kit smoke (variant "kit") that runs at 2560 x 1440: the source overlay over the play screen and the inventory with the synthetic kit, one outline colour of each source read back by pixel
    // (kit parts; stand-ins for the fixtures a second synthetic set leaves out; the HD pack's frames; a Legacy frame of an art made up here, which no pack holds), the summary's lines, a background missing with its reason,
    // the game's own screenshot without the overlay, and the HD option off. Captures: PREFIX-hud-steamwoven-sources-2560x1440[-inventory].png, and with ARC_STEAMWOVEN_KIT naming a folder the same over that kit
    // (PREFIX-hud-steamwoven-sources-real-2560x1440[-inventory].png, for a look; no checks).
    private async Task CheckSourceOverlayAsync(string root, string sourcesRoot, string noDollRoot, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        const string tag = "sources-2560x1440";
        require(_sourceOverlay is null && !AreaSourceProbe.On, $"[{tag}] the overlay is off at the start");
        void Chord()
        {
            InputWorld(new InputEventKey { Keycode = Key.U, PhysicalKeycode = Key.U, CtrlPressed = true, Pressed = true });
            InputWorld(new InputEventKey { Keycode = Key.U, PhysicalKeycode = Key.U, CtrlPressed = true, Pressed = false });
        }
        async Task ReadAsync()
        {
            require(_sourceOverlay is not null, $"[{tag}] the overlay is on");
            var layer = _sourceOverlay!;
            var from = layer.ReadingsForSelfTest;
            for (long until = 0; layer.ReadingsForSelfTest < from + 2 && SmokeWaiting(ref until);) await frames(1);
            require(layer.ReadingsForSelfTest >= from + 2, $"[{tag}] the overlay read the tree");
            await frames(2);
        }

        // A Legacy-only art: a frame no pack has an entry for, at the world beside the column.
        var rgba = new byte[64 * 64 * 4];
        for (var i = 0; i < rgba.Length; i += 4) (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = (90, 90, 90, 255);
        var identity = new HdInterfaceArtIdentity(new string('0', 64), rgba.Length, new string('0', 64));
        var frame = UiSourceArtNames.Note(new AreaInterfaceFrame(64, 64, rgba, Hd: HdInterfaceKey.Query(identity, 0, 64, 64, rgba)), "smoke Legacy-only art");
        var probeLayer = new CanvasLayer { Name = "SmokeLegacyProbe", Layer = 20 };
        probeLayer.AddChild(new TextureRect { Texture = InterfaceHd.Texture(frame), Position = new Vector2(60, 720) });
        AddChild(probeLayer);
        var found = new HashSet<UiElementSource>();
        // A pixel of some element's outline of the source is on screen in its colour (labels and the summary box cover parts of some outlines).
        void ReadOutlines(string where, params UiElementSource[] sources)
        {
            using var image = GetViewport().GetTexture().GetImage();
            foreach (var source in sources)
            {
                var colour = AreaSourceOverlayLayer.ColourOf(source);
                var hit = _sourceOverlay!.ElementsForSelfTest().Where(element => element.Source == source).Any(element =>
                    Enumerable.Range(0, (int)element.Width).Any(dx =>
                    {
                        var (x, y) = ((int)element.X + dx, (int)element.Y + 1);
                        return x >= 0 && y >= 0 && x < image.GetWidth() && y < image.GetHeight() && Near(image.GetPixel(x, y), colour);
                    }));
                require(hit, $"[{tag}] {where}: an outline of the {UiSourceReport.Name(source)} colour is on screen ({_sourceOverlay!.ElementsForSelfTest().Count(element => element.Source == source)} elements of it)");
                found.Add(source);
            }
        }
        try
        {
            SteamwovenKitStore.UseRoot(sourcesRoot);
            panel.Relayout();
            await frames(4);
            Chord();
            require(_sourceOverlay is not null && AreaSourceProbe.On, $"[{tag}] Ctrl+U shows the overlay");
            await ReadAsync();
            await WaitFramesResampledAsync(frames);
            await ReadAsync();
            var lines = _sourceOverlay!.SummaryForSelfTest();
            require(lines.Contains("HUD top strip: kit background: yes") && lines.Contains("HUD bottom strip: kit background: yes") && lines.Any(line => line.StartsWith("HUD: kit ", StringComparison.Ordinal)),
                $"[{tag}] the play screen's summary names the strips and the HUD's counts: {string.Join(" / ", lines)}");
            require(_sourceOverlay!.ElementsForSelfTest().Any(element => element is { Source: UiElementSource.Kit, Label: "board.inttop" }), $"[{tag}] the top strip is labelled with its part id");
            require(_sourceOverlay!.ElementsForSelfTest().Any(element => element is { Source: UiElementSource.Pack } && element.Label.StartsWith("art ", StringComparison.Ordinal)), $"[{tag}] a pack frame is labelled with its art number");
            require(_sourceOverlay!.ElementsForSelfTest().Any(element => element is { Source: UiElementSource.Legacy, Label: "smoke Legacy-only art" }), $"[{tag}] the art no pack holds is Legacy");
            ReadOutlines("play screen", UiElementSource.Kit, UiElementSource.Pack, UiElementSource.Legacy);
            await CaptureHudAsync("steamwoven-" + tag, frames);

            // The game's own screenshot (Ctrl+B, the owner checks) leaves the overlay out, and the overlay is back after it.
            var legacy = _sourceOverlay!.ElementsForSelfTest().First(element => element.Label == "smoke Legacy-only art");
            var (png, _, missing) = CaptureBugReportScreen();
            require(png is not null && _sourceOverlay!.Visible, $"[{tag}] the game's screenshot is taken and the overlay shown again ({missing})");
            using (var shot = new Image())
            {
                require(shot.LoadPngFromBuffer(png!) == Error.Ok, $"[{tag}] the screenshot decodes");
                var outline = AreaSourceOverlayLayer.ColourOf(UiElementSource.Legacy);
                require(Enumerable.Range(0, (int)legacy.Width).All(dx => !Near(shot.GetPixel((int)legacy.X + dx, (int)legacy.Y + (int)legacy.Height - 1), outline)), $"[{tag}] the screenshot has no outline of the overlay");
            }

            OpenInventory(); await frames(4);
            await WaitFramesResampledAsync(frames);
            await ReadAsync();
            lines = _sourceOverlay!.SummaryForSelfTest();
            require(lines.Any(line => line.StartsWith("Inventory window: kit background: yes | kit ", StringComparison.Ordinal)), $"[{tag}] the inventory's summary line: {string.Join(" / ", lines)}");
            require(_sourceOverlay!.ElementsForSelfTest().Any(element => element is { Source: UiElementSource.StandIn, Label: "fixture.count_pit", Window: "Inventory window" })
                && _sourceOverlay!.ElementsForSelfTest().Any(element => element is { Source: UiElementSource.Kit, Label: "backdrop.pdoll" }), $"[{tag}] the missing count pits are stand-ins, the background is the kit's");
            require(_sourceOverlay!.ElementsForSelfTest().Any(element => element is { Source: UiElementSource.Pack or UiElementSource.Legacy, Window: "Inventory window" } && element.Label.StartsWith("item ", StringComparison.Ordinal)),
                $"[{tag}] an item's picture is the pack's, or Legacy where the pack has none (ARC-UI-6180): {string.Join(", ", _sourceOverlay!.ElementsForSelfTest().Where(element => element.Window == "Inventory window").Select(element => element.Label).Distinct())}");
            ReadOutlines("inventory", UiElementSource.Kit, UiElementSource.StandIn, UiElementSource.Pack);
            require(found.Count == 4, $"[{tag}] an outline of each of the four sources was read back");
            await CaptureHudAsync("steamwoven-" + tag + "-inventory", frames);

            // A background with a piece missing: the line says which and why.
            SteamwovenKitStore.UseRoot(noDollRoot);
            panel.Relayout();
            await frames(4);
            await ReadAsync();
            require(_sourceOverlay!.SummaryForSelfTest().Any(line => line.StartsWith("Inventory window: kit background: NO (backdrop.pdoll: missing piece)", StringComparison.Ordinal)),
                $"[{tag}] the missing background names its piece: {string.Join(" / ", _sourceOverlay!.SummaryForSelfTest())}");
            EndInventory(); await frames(3);

            if (System.Environment.GetEnvironmentVariable(SteamwovenKitRoot.EnvName) is { Length: > 0 } real && System.IO.Directory.Exists(real))
            {
                // For a look: the same two screens over the kit the run was given.
                SteamwovenKitStore.ClearOverride();
                probeLayer.Visible = false;
                panel.Relayout();
                await frames(4);
                await WaitFramesResampledAsync(frames);
                await ReadAsync();
                await CaptureHudAsync("steamwoven-sources-real-2560x1440", frames);
                OpenInventory(); await frames(4);
                await WaitFramesResampledAsync(frames);
                await ReadAsync();
                GD.Print("ARC-UI-4215 real kit inventory: " + string.Join(" / ", _sourceOverlay!.SummaryForSelfTest()));
                await CaptureHudAsync("steamwoven-sources-real-2560x1440-inventory", frames);
                EndInventory(); await frames(3);
                probeLayer.Visible = true;
            }

            Chord();
            require(_sourceOverlay is null && !AreaSourceProbe.On, $"[{tag}] Ctrl+U hides the overlay");

            // HD option off: an open overlay goes, and the key shows none.
            SteamwovenKitStore.UseRoot(root);
            Chord();
            require(_sourceOverlay is not null, $"[{tag}] the overlay is on again");
            var savedHd = _gameSettings.HdInterface;
            _gameSettings = _gameSettings with { HdInterface = false };
            SyncInterfaceHd(); panel.Relayout();
            await frames(4);
            require(_sourceOverlay is null && !AreaSourceProbe.On, $"[{tag}] turning the HD option off hides the overlay");
            Chord();
            require(_sourceOverlay is null && !AreaSourceProbe.On, $"[{tag}] with the HD option off the key shows no overlay");
            _gameSettings = _gameSettings with { HdInterface = savedHd };
            SyncInterfaceHd(); panel.Relayout();
            await frames(4);
            GD.Print("ARC-UI-4215 source overlay smoke PASS");
        }
        finally
        {
            ShowSourceOverlay(false);
            probeLayer.QueueFree();
            SteamwovenKitStore.UseRoot(root);
            panel.Relayout();
            await frames(4);
        }
    }

    /// <summary>
    /// ARC-UI-4387: the source overlay lists each discipline tab and page arrow of the open schematic window once, as the part the window draws (the kit's face, or the art's own frame in a set without the faces), and its summary counts just
    /// those elements: with the window at rest, and with the pointer going on and off an arrow every frame, so that the window draws again between any two frames of a reading.
    /// </summary>
    private async Task CheckSourceOverlayOnceAsync(string tag, AreaSchematicWindowView window, bool kitFaces, Action hover, Action leave, Func<int, Task> frames, Action<bool, string> require)
    {
        const string name = "Schematic window";
        List<(int Art, (int X, int Y) At, int Width, int Height)> places = [.. Enumerable.Range(0, AreaSchematicWindowLayout.Disciplines).Select(discipline => (AreaSchematicWindowLayout.DisciplineArt(discipline), AreaSchematicWindowLayout.DisciplineTab(discipline), 27, 40)),
            (AreaSchematicWindowLayout.PreviousArt, AreaSchematicWindowLayout.Previous, 18, 22), (AreaSchematicWindowLayout.NextArt, AreaSchematicWindowLayout.Next, 18, 22)];
        string Check(string when)
        {
            var transform = window.GetGlobalTransformWithCanvas();
            var elements = _sourceOverlay!.ElementsForSelfTest().Where(element => element.Window == name).ToList();
            foreach (var (art, at, width, height) in places)
            {
                var place = transform * new Rect2(at.X, at.Y, width, height);
                // The elements of about this size in the middle of the place: a tab's face reaches up to 2.5 units over the art's rectangle.
                var here = elements.Where(element => element.Width < 1.5f * place.Size.X && element.Height < 1.5f * place.Size.Y && place.GetCenter().DistanceTo(new(element.X + element.Width / 2, element.Y + element.Height / 2)) < 3 * transform.Scale.X).ToList();
                require(here.Count == 1 && here[0].Source == UiElementSource.Kit == kitFaces, $"[{tag}] {when}: the overlay lists art {art}'s place once, {(kitFaces ? "as the kit's part" : "as the art's own frame")} (got {string.Join(", ", here.Select(element => $"{UiSourceReport.Name(element.Source)} {element.Label}"))})");
            }
            int Of(UiElementSource source) => elements.Count(element => element.Source == source);
            var counts = $"{name}: kit background: yes | kit {Of(UiElementSource.Kit)}, stand-in {Of(UiElementSource.StandIn)}, pack {Of(UiElementSource.Pack)}, Legacy {Of(UiElementSource.Legacy)}";
            require(_sourceOverlay!.SummaryForSelfTest().Contains(counts), $"[{tag}] {when}: the summary counts the listed elements ({counts}): {string.Join(" / ", _sourceOverlay!.SummaryForSelfTest())}");
            return counts;
        }
        leave();
        ShowSourceOverlay(true);
        require(_sourceOverlay is not null, $"[{tag}] the source overlay is on over the schematic window");
        try
        {
            var layer = _sourceOverlay!;
            for (long until = 0; layer.ReadingsForSelfTest < 2 && SmokeWaiting(ref until);) await frames(1);
            require(layer.ReadingsForSelfTest >= 2, $"[{tag}] the overlay read the schematic window");
            var rest = Check("at rest");
            var on = false;
            foreach (var pass in new[] { "first", "second" })
            {
                var from = layer.ReadingsForSelfTest;
                for (long until = 0; layer.ReadingsForSelfTest == from && SmokeWaiting(ref until);)
                {
                    on = !on;
                    if (on) hover(); else leave();
                    await frames(1);
                }
                require(layer.ReadingsForSelfTest > from, $"[{tag}] the overlay read the window under a moving pointer ({pass} reading)");
                var moving = Check($"with the pointer moving, {pass} reading");
                require(moving == rest, $"[{tag}] the moving pointer adds no element to the counts ({rest}; {moving})");
            }
        }
        finally
        {
            ShowSourceOverlay(false);
            leave();
            await frames(2);
        }
    }
}
