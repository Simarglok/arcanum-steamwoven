using Arcanum.Data.Hd;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// The launcher with the kit of parts: every element in every state has the parts of the design, in both themes, and every text stands out from what it lies on; without the kit, or with one part missing, it is drawn plainly
// and plays as well. (ARC-UI-6420)
public partial class ViewerToolsApp
{
    private async Task LauncherKitForSelfTest(Action<bool, string> require)
    {
        var said = new List<string>();
        foreach (var theme in PadThemes.All)
        {
            await WithLauncherStage(new LauncherKit(say: said.Add) { Theme = theme }, async stage =>
            {
                await LauncherHasItsParts(stage, theme, require);
                await LauncherTextsStandOut(stage, theme, require);
            });
            require(said.Count == 0, $"{theme}: nothing is missing: {string.Join("; ", said)}");
        }
        // No kit at all: the launcher of before, in the engine's font.
        await WithLauncherStage(new LauncherKit(_ => null, said.Add), async stage =>
        {
            require(stage.Panel.Kit.Parts is null && said.Count == 1, $"a kit that is not there is told once: {string.Join("; ", said)}");
            foreach (var page in FivePages)
            {
                stage.Panel.Open(page); await stage.Frames();
                require(!LauncherBoxes(stage.Panel._view).Any(box => box is LauncherPartBox), $"{page} is drawn plainly");
                require(stage.Panel._view.Descendants<Label>().All(label => label.GetThemeFont("font") == ThemeDB.FallbackFont || label.GetThemeFont("font") == LauncherLook.Heavy), $"{page} has the engine's font");
            }
            stage.Panel.Open(LauncherPage.Play); await LauncherPlays(stage, "without the kit", require);
        });
        // The engine stretches the canvas to a larger window: the parts are still made for the pixels of the screen, and those of the window before stand in until they are.
        await WithLauncherStage(new LauncherKit(say: said.Add), async stage =>
        {
            var (kit, window) = (stage.Panel.Kit, stage.Window);
            int Wide() => kit.Parts!.Texture("page", LauncherPartSize.Usual)!.GetWidth();
            var small = Wide();
            window.Size = new(1920, 1080); await stage.Frames(1);
            require(kit.Parts is not null && stage.Panel._view.Row(new(LauncherSpot.Play))!._button.GetThemeStylebox("normal") is LauncherPartBox, "a new size of the window leaves the launcher dressed");
            await LauncherWaitForSelfTest(() => kit.Settled && Wide() == 1920, "the parts for the larger window are not made", require);
            (window.Size2DOverride, window.Size2DOverrideStretch, window.Size) = (new(1280, 720), true, new(1920, 1080)); await stage.Frames(4);
            await LauncherWaitForSelfTest(() => kit.Settled, "the parts for the stretched window are not made", require);
            require(small < 1920 && Wide() == 1920 && stage.Panel._view.Size == new Vector2(1280, 720), $"stretched, a part keeps the pixels of the screen: {small}, {Wide()}, {stage.Panel._view.Size}");
            if (System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_SCREEN_SHOTS") is { Length: > 0 } folder)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = window.GetTexture().GetImage();
                require(image.SavePng(System.IO.Path.Combine(folder, "stretched.png")) == Error.Ok, "the stretched picture is saved");
            }
        });
        // One part is missing, its picture or its row of the manifest: its element is plain, the others are not, and the log has one line.
        string[] parts = ["page", "ground", "panel", "plate", "row", "grey", "held", "focus", "focus.off", "edge", "scroll", "thumb", "divider", "sign", "prompt", "mark", "mark.on", "rule"];
        foreach (var (theme, part) in PadThemes.All.SelectMany(theme => parts.Select(part => (theme, part))))
        {
            said.Clear();
            await WithLauncherStage(new LauncherKit(name => theme == PadThemes.Wood ? name.EndsWith($"/{part}.png", StringComparison.Ordinal) ? [1, 2, 3] : PadKitFiles.Read(name) : name == "parts.json" ? WithoutRow(part) : PadKitFiles.Read(name), said.Add) { Theme = theme }, async stage =>
            {
                var drawn = stage.Panel.Kit.Parts!;
                require(said.Count == 1 && said[0].Contains($"'{part}'", StringComparison.Ordinal), $"without {part} the log has one line: {string.Join("; ", said)}");
                var play = stage.Panel._view.Row(new(LauncherSpot.Play))!;
                require(play._button.GetThemeStylebox("normal") is LauncherPartBox == (part != "focus") && ((Control)play.FindChild("Frame", true, false)).Visible == (part == "focus"), $"without {part} Play in focus is {play._button.GetThemeStylebox("normal")}");
                stage.Panel.Open(LauncherPage.Screen); await stage.Frames(4);
                var boxes = LauncherBoxes(stage.Panel._view).ToArray();
                require(boxes.OfType<LauncherPartBox>().All(box => !box.Names.Contains(part)) && boxes.OfType<LauncherPartBox>().Any(), $"without {part} the rest has its parts");
                require(drawn == stage.Panel.Kit.Parts, "and the kit is read once");
                await stage.Press(JoyButton.A);
                foreach (var row in stage.Panel._view.Descendants<LauncherRow>().Where(row => part is "mark" or "mark.on" && row.FindChild("Dot", true, false) is Panel { Visible: true }))
                    if (((Panel)row.FindChild("Dot", true, false)).GetThemeStylebox("panel") is StyleBoxFlat dot) require(dot.BorderColor == ((Label)row.FindChild("Name", true, false)).GetThemeColor("font_color"), $"{theme}: without {part} the plain mark has the colour of its text");
                await stage.Press(JoyButton.B);
                stage.Panel.Open(LauncherPage.Play); await LauncherPlays(stage, "without " + part, require);
            });
        }
        GD.Print($"ARC-UI-6420 self-test launcher kit PASS both themes, every state has its parts, {(DisplayServer.GetName() == "headless" ? "contrast not measured without a picture" : "contrast measured on the picture")}, plain without the kit and without the picture or the row of each of {parts.Length} parts");
    }

    /// <summary>The time from asking for the launcher to its first picture, in a process that drew none before: with ARC_PAD_KIT on an empty folder that of the plain one. (ARC_LAUNCHER_PROBE=start)</summary>
    private async Task LauncherFirstPictureForSelfTest()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await WithLauncherStage(LauncherLook.Ahead(new(1280, 800), PadLook.Usual), _ => Task.CompletedTask, async () =>
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GD.Print($"ARC-UI-6420 first picture of the launcher after {clock.Elapsed.TotalMilliseconds:0} ms");
        });
    }

    /// <summary>A launcher of the test's own with a game that is ready, drawn with this kit.</summary>
    private async Task WithLauncherStage(LauncherKit kit, Func<LauncherStage, Task> run, Func<Task>? drawn = null)
    {
        var window = new SubViewport { Size = new(1280, 800), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(window);
        LauncherStage stage = null!;
        var clock = new HandClock();
        var panel = new LauncherPanel { Clock = clock, Pad = () => stage.Pad, Build = new ViewerBuildInfo("1a2b3c4d5e" + new string('f', 30), "2026-12-27"), Kit = kit };
        stage = new(window, panel, clock) { Screen = ExampleScreen(ExampleGame(ExampleFolder), found: [ExampleGame(ExampleFolder), ExampleGame(@"C:\Games\Arcanum")]) };
        try
        {
            window.AddChild(panel);
            panel.PlayRequested += () => stage.Asked.Add("play");
            panel.Hd = new(true, HdPackSourceMode.Auto, WorldZoomCap: 2, Reads: "HD pack: installed, of 2026-12-20");
            panel.Monitors = ExampleMonitors(2);
            panel.Render(stage.Screen);
            if (drawn is not null) await drawn();
            await stage.Frames(4);
            await run(stage);
        }
        finally { RemoveChild(window); window.QueueFree(); }
    }

    private static async Task LauncherPlays(LauncherStage stage, string what, Action<bool, string> require)
    {
        await stage.Frames(); stage.Asked.Clear();
        require(stage.Focus is { Spot: LauncherSpot.Play }, $"{what} the focus is on Play: {stage.Focus}");
        await stage.Press(JoyButton.A);
        require(stage.Asked.SequenceEqual(["play"]), $"{what} one press plays: {string.Join(", ", stage.Asked)}");
    }

    /// <summary>Every box of what is in sight.</summary>
    private static IEnumerable<StyleBox> LauncherBoxes(Control of)
    {
        foreach (var control in of.Descendants<Control>().Where(control => control.IsVisibleInTree()))
            foreach (var name in control switch { Button => ["normal", "hover", "pressed", "focus"], ScrollBar => ["scroll", "grabber"], Panel or PanelContainer => ["panel"], _ => Array.Empty<string>() })
                if (control.HasThemeStyleboxOverride(name)) yield return control.GetThemeStylebox(name);
    }

    private static string PartsOf(StyleBox box) => box is LauncherPartBox parts ? string.Join(' ', parts.Names) : box is StyleBoxEmpty ? "" : "plain";

    /// <summary>The parts of docs/ui/console-interface/launcher-look.md, element by element.</summary>
    private static async Task LauncherHasItsParts(LauncherStage stage, string theme, Action<bool, string> require)
    {
        var (panel, view) = (stage.Panel, stage.Panel._view);
        void Has(LauncherRow row, string what, string normal, string hover)
        {
            var button = row._button;
            require(PartsOf(button.GetThemeStylebox("normal")) == normal && PartsOf(button.GetThemeStylebox("hover")) == hover && PartsOf(button.GetThemeStylebox("focus")) == "",
                $"{theme}: {what} has {PartsOf(button.GetThemeStylebox("normal"))} and under the mouse {PartsOf(button.GetThemeStylebox("hover"))}, not {normal} and {hover}");
            require(!((Control)row.FindChild("Frame", true, false)).Visible, $"{theme}: {what} has no second frame");
            var heavy = ((FontVariation)((Label)row.FindChild("Name", true, false)).GetThemeFont("font")).VariationOpentype.Values.First().AsInt32() > 500;
            require(heavy == (row.Focused || row.Key.Spot == LauncherSpot.Play || row.Text.Marked && row.Key.Spot != LauncherSpot.Line), $"{theme}: {what}: heavy letters tell the focus and the choice");
        }
        string Box(string name) => PartsOf(((Control)view.FindChild(name, true, false)).GetThemeStylebox("panel"));
        LauncherRow Line(LauncherLineId id) => view.Row(new(LauncherSpot.Line, Line: new(id)))!;
        LauncherRow Choice(LauncherLineId id, int at) => view.Row(new(LauncherSpot.Choice, at, new(id)))!;
        LauncherRow Tab(LauncherPage page) => view.Row(new(LauncherSpot.Tab, (int)page))!;
        require(Box("Ground") == "page" && Box("DetailsPanel") == "ground panel" && Box("Rule") == "rule", $"{theme}: ground, panel and rule: {Box("Ground")}, {Box("DetailsPanel")}, {Box("Rule")}");
        require(Box("Prompt") == "prompt" && PartsOf(((PanelContainer)view.FindChild("Letter", true, false).GetParent().GetParent()).GetThemeStylebox("panel")) == "sign", $"{theme}: prompts and signs");
        Has(view.Row(new(LauncherSpot.Play))!, "Play in focus", "focus", "focus");
        Has(Tab(LauncherPage.Play), "the chosen page", "held", "held edge");
        Has(Tab(LauncherPage.Game), "a page", "", "edge");
        await stage.Press(JoyButton.DpadDown);
        Has(view.Row(new(LauncherSpot.Play))!, "Play", "plate", "plate held");
        // frames: each turn is one press, at most one for each row
        for (var up = 0; up < 3 && stage.Focus is not { Spot: LauncherSpot.Tab }; up++) await stage.Press(JoyButton.DpadUp);
        Has(Tab(LauncherPage.Play), "a page in focus", "focus", "focus");
        panel.Open(LauncherPage.Screen); await stage.Frames();
        Has(Line(LauncherLineId.Window), "a line in focus", "focus", "focus");
        Has(Line(LauncherLineId.WorldZoom), "a line", "row", "row edge");
        await stage.Press(JoyButton.A);
        var taken = stage.Page.Line(new(LauncherLineId.Window))!.Chosen;
        Has(Line(LauncherLineId.Window), "the line whose values have the focus", "held", "held edge");
        Has(Choice(LauncherLineId.Window, taken), "the value that is taken, in focus", "focus", "focus");
        Has(Choice(LauncherLineId.Window, taken == 0 ? 1 : 0), "a value", "row", "row edge");
        string Mark(LauncherRow row) => PartsOf(((Panel)row.FindChild("Dot", true, false)).GetThemeStylebox("panel"));
        require(Mark(Choice(LauncherLineId.Window, taken)) == "mark.on" && Mark(Choice(LauncherLineId.Window, taken == 0 ? 1 : 0)) == "mark", $"{theme}: the mark is lit at the value that is taken alone");
        await stage.Press(JoyButton.B);
        Line(LauncherLineId.WorldZoom)._button.GrabFocus(); await stage.Frames();
        Has(Choice(LauncherLineId.WorldZoom, 3), "a value that cannot be had", "grey", "grey");
        Choice(LauncherLineId.WorldZoom, 3)._button.GrabFocus(); await stage.Frames();
        Has(Choice(LauncherLineId.WorldZoom, 3), "and in focus", "focus.off", "focus.off");
        // What is off with HD.
        panel.Hd = panel.Hd with { Hd = false }; panel.Open(LauncherPage.Hd); await stage.Frames();
        if (stage.Page.Lines.FirstOrDefault(line => line.Refused.Length > 0) is { } refused)
        {
            var row = view.Row(new(LauncherSpot.Line, Line: refused.Key))!;
            Has(row, "a line that is refused", row.Focused ? "focus.off" : "grey", row.Focused ? "focus.off" : "grey");
        }
        panel.Hd = panel.Hd with { Hd = true };
        panel.Open(LauncherPage.Advanced); await stage.Frames();
        Line(LauncherLineId.Reset)._button.GrabFocus(); await stage.Frames(); await stage.Press(JoyButton.A);
        var box = panel._question;
        require(PartsOf(box.Descendants<PanelContainer>()[0].GetThemeStylebox("panel")) == "page ground panel", $"{theme}: the question has its box");
        foreach (var answer in box.Descendants<LauncherRow>()) Has(answer, "an answer", answer.Focused ? "focus" : "row", answer.Focused ? "focus" : "row edge");
        await stage.Press(JoyButton.B);
        // The way out for mouse and finger, and a list that is longer than its place.
        stage.Pad = null;
        panel.Open(LauncherPage.Hd); await stage.Frames();
        await stage.Click(view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.HdFonts)))!); await stage.Frames();
        Has(view._leave, "the way out", "plate", "plate held");
        stage.Pad = GlyphFamily.Xbox;
        panel.Look = new(1.5); panel.Open(LauncherPage.Screen); await stage.Frames(4);
        foreach (var scroll in new[] { view._list, view._details })
            require(PartsOf(scroll.GetVScrollBar().GetThemeStylebox("scroll")) == "scroll" && PartsOf(scroll.GetVScrollBar().GetThemeStylebox("grabber")) == "thumb", $"{theme}: {scroll.Name} has its bar");
        var (frame, moved) = (((Control)view.FindChild("DetailsPanel", true, false)).GetGlobalRect(), view._details.GetGlobalRect());
        var unit = Math.Min(stage.Window.Size.X / 1728f, stage.Window.Size.Y / 1080f);
        require(frame.GrowIndividual(-11 * unit, -17 * unit, -21 * unit, -17 * unit).Encloses(moved), $"{theme}: what is scrolled lies behind the frame and clear of its corners: {moved} in {frame}");
        panel.Look = PadLook.Usual; panel.Open(LauncherPage.Play); await stage.Frames(4);
    }

    private static byte[] WithoutRow(string part)
    {
        var rows = System.Text.Json.Nodes.JsonNode.Parse(PadKitFiles.Read("parts.json")!)!.AsObject();
        rows.Remove(part);
        return System.Text.Encoding.UTF8.GetBytes(rows.ToJsonString());
    }

    /// <summary>The frame of the focus on the picture: the light of its strongest line around the element, against that of what lies just outside it. Each line is taken in the middle of its pixels.</summary>
    private static double LauncherFrameStandsOut(LauncherRow row, Rect2 seen, byte[] bytes, int width, LauncherParts parts)
    {
        var (part, place) = (parts.Kit.For("row", ".focus")![^1].Part, row._button.GetGlobalRect());
        var reach = (int)Math.Ceiling(part.Out * parts.Texture(part.Name, LauncherPartSize.Usual)!.GetWidth() / part.Width);
        for (var up = row.GetParent(); up is not null; up = up.GetParent()) if (up is ScrollContainer scroll) seen = seen.Intersection(scroll.GetGlobalRect());
        double Ring(int away)
        {
            var (left, top, right, bottom) = ((int)Math.Round(place.Position.X) - away, (int)Math.Round(place.Position.Y) - away, (int)Math.Round(place.End.X) + away - 1, (int)Math.Round(place.End.Y) + away - 1);
            var light = new List<double>();
            void Take(int x, int y) { if (seen.HasPoint(new(x + .5f, y + .5f))) { var at = 4 * (y * width + x); light.Add(LauncherContrast(Color.Color8(bytes[at], bytes[at + 1], bytes[at + 2]), Colors.Black)); } }
            for (var x = left; x <= right; x++) { Take(x, top); Take(x, bottom); }
            for (var y = top; y <= bottom; y++) { Take(left, y); Take(right, y); }
            light.Sort();
            return light.Count == 0 ? 1 : light[light.Count / 2];
        }
        return Enumerable.Range(1, reach).Max(Ring) / Ring(reach + 2);
    }

    /// <summary>Under 99 of 100 pixels of every text the picture leaves 4.5 : 1 to its ink, and 3 : 1 to that of what is off; the frame of the focus has 3 : 1. The lowest of each text is printed.</summary>
    private async Task LauncherTextsStandOut(LauncherStage stage, string theme, Action<bool, string> require)
    {
        if (DisplayServer.GetName() == "headless") return;
        var (panel, lowest, tall) = (stage.Panel, new SortedDictionary<string, double>(), LetterHeights());
        foreach (var size in new Vector2I[] { new(1920, 1080), new(1280, 800) })
            foreach (var text in new[] { 1, 1.25, 1.5 })
            {
                (stage.Window.Size, panel.Look) = (size, new(text, text == 1.25));
                foreach (var page in new[] { LauncherPage.Play, LauncherPage.Screen, LauncherPage.Hd, LauncherPage.Game, LauncherPage.Advanced })
                {
                    panel.Open(page); await stage.Frames(3);
                    if (page == LauncherPage.Screen) await stage.Press(JoyButton.A);
                    if (page == LauncherPage.Advanced) { panel.PressForSelfTest(new(LauncherSpot.Line, Line: new(LauncherLineId.Reset))); await stage.Frames(3); }
                    await LauncherWaitForSelfTest(() => panel.Kit.Settled, "the parts for the window are not made", require);
                    await stage.Frames(3);
                    var labels = (panel._question.Asked is null ? (Control)panel._view : panel._question).Descendants<Label>().Where(label => label.IsVisibleInTree() && label.Text.Trim().Length > 0 && label.GetGlobalRect().HasArea() && Shows(label)).ToArray();
                    foreach (var label in labels) label.SelfModulate = Colors.Transparent;
                    await stage.Frames(2);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = stage.Window.GetTexture().GetImage();
                    foreach (var label in labels) label.SelfModulate = Colors.White;
                    image.Convert(Image.Format.Rgba8);
                    var (bytes, width) = (image.GetData(), image.GetWidth());
                    var held = (panel._question.Asked is null ? (Control)panel._view : panel._question).Descendants<LauncherRow>().Single(row => row.Focused);
                    var frame = LauncherFrameStandsOut(held, new(Vector2.Zero, size), bytes, width, panel.Kit.Parts!);
                    require(frame >= 3, $"{theme}: the frame of the focus has {frame:0.00} : 1 ({page}, {size.X}x{size.Y}, text {text * 100:0} %)");
                    lowest["focus frame"] = Math.Min(frame, lowest.GetValueOrDefault("focus frame", 99));
                    foreach (var label in labels)
                    {
                        var (ink, seen, contrasts) = (label.GetThemeColor("font_color"), new Rect2(Vector2.Zero, size), new List<double>());
                        for (var up = label.GetParent(); up is not null; up = up.GetParent()) if (up is ScrollContainer scroll) seen = seen.Intersection(scroll.GetGlobalRect());
                        foreach (var line in Lines(label, label.GetThemeFontSize("font_size") * tall(label.GetThemeFont("font"))))
                        {
                            var rect = new Rect2(line.Position + label.GlobalPosition, line.Size).Intersection(seen);
                            for (var y = (int)rect.Position.Y; y < (int)rect.End.Y; y++) for (var x = (int)rect.Position.X; x < (int)rect.End.X; x++) { var at = 4 * (y * width + x); contrasts.Add(LauncherContrast(ink, Color.Color8(bytes[at], bytes[at + 1], bytes[at + 2]))); }
                        }
                        if (contrasts.Count == 0) continue; // scrolled out of its list
                        contrasts.Sort();
                        var (reached, kit) = (contrasts[contrasts.Count / 100], panel.Kit.Parts!.Kit);
                        var off = new[] { "off", "focus.off" }.Select(name => kit.Ink(name)).Any(grey => Color.Color8(grey.R, grey.G, grey.B) == ink);
                        require(reached >= (off ? 3 : 4.5), $"{theme}: '{label.Text}' has {reached:0.00} : 1 ({page}, {size.X}x{size.Y}, text {text * 100:0} %)");
                        var of = label.Name + (off ? ", off" : "");
                        lowest[of] = Math.Min(reached, lowest.GetValueOrDefault(of, 99));
                    }
                    if (panel._question.Asked is not null) await stage.Press(JoyButton.B);
                }
            }
        (stage.Window.Size, panel.Look) = (new(1280, 800), PadLook.Usual);
        // The letters of each line, from the top of a tall one to the bottom of a hanging one.
        static IEnumerable<Rect2> Lines(Label label, float high) => Enumerable.Range(0, label.Text.Length).Select(label.GetCharacterBounds).Where(box => box.Size.X > 0).GroupBy(box => box.Position.Y)
            .Select(line => { var whole = line.Aggregate((one, other) => one.Merge(other)); return new Rect2(whole.Position.X, whole.GetCenter().Y - high / 2, whole.Size.X, high); });
        // A sign that leads nowhere keeps its place unseen.
        static bool Shows(Node node) { for (var up = node.GetParent(); up is CanvasItem item; up = up.GetParent()) if (item.Modulate.A == 0) return false; return true; }
        GD.Print($"ARC-UI-6420 launcher contrast {theme}: {string.Join(", ", lowest.Select(one => $"{one.Key} {one.Value:0.0}"))}");
    }
}
