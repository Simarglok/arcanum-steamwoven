using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>The sleep and fate windows on the strips' screen at three window sizes: with the HD option on at the strips' scale, wholly on the screen, and a real click of the viewport on each row's
    /// button at its place on that screen runs that row; with it off at the whole factor of the original's screen. The arts are synthetic, of the sizes of the original's (ARC-UI-6067).</summary>
    private static async Task AssertPopupScaleAsync(Node host)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("popup scale: " + why); }
        static ImageTexture Art(int width, int height)
        {
            using var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
            image.Fill(Colors.Gray);
            return ImageTexture.CreateFromImage(image);
        }

        var (enabled, pack, suspended) = (InterfaceHd.Enabled, InterfaceHd.Pack, SteamwovenHud.Suspended);
        var viewport = new SubViewport { Size = new(1024, 768), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        host.AddChild(viewport);
        try
        {
            var font = new AreaArtFontFace([.. Enumerable.Repeat(new AreaInterfaceFrame(5, 8, Enumerable.Repeat((byte)255, 5 * 8 * 4).ToArray(), 6), 225)]);
            var button = Enumerable.Range(0, 3).Select(_ => (Texture2D)Art(18, 13)).ToArray();
            var sleep = new AreaSleepView(); var fate = new AreaFateView();
            viewport.AddChild(sleep); viewport.AddChild(fate);
            sleep.SetArt(new Dictionary<int, Texture2D[]> { [AreaSleepLayout.BackgroundArt] = [Art(227, 152)], [AreaSleepLayout.ButtonArt] = button }, font);
            fate.SetArt(new Dictionary<int, Texture2D[]> { [AreaFateLayout.BackgroundArt] = [Art(250, 237)], [AreaFateLayout.ButtonArt] = button }, font, AreaFateTexts.Project("self-test"));
            var slept = new List<int>(); var toggled = new List<int>();
            sleep.RowPressed += slept.Add;
            fate.KindToggled += (kind, _) => toggled.Add(kind);
            const int Rows = 8;
            foreach (var hd in new[] { true, false })
            foreach (var size in new Vector2I[] { new(1024, 768), new(1920, 1080), new(2560, 1440) })
            {
                SteamwovenHud.Suspended = false;
                InterfaceHd.Configure(pack, hd);
                viewport.Size = size;
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
                sleep.Open([.. Enumerable.Range(0, Rows).Select(row => "Row " + row)]); fate.Open(); fate.Buttons.Reset();
                var plan = SteamwovenHud.Plan(size.X, size.Y)!;
                var whole = AreaGameBarPanel.ScreenFactor(size);
                var (origin, scale) = hd ? (new Vector2(plan.StripLeft, plan.TopStripY), (float)plan.StripScale) : (new Vector2(AreaGameBarPanel.ScreenLeft(size, whole), 0), whole);
                Require(!hd || Math.Abs(scale - size.Y / 600f) < 1e-4f, $"the strips stand at {size.Y / 600f} at {size}, got {scale}");
                foreach (var (name, view, x, y) in new (string, Control, int, int)[] { ("sleep", sleep, AreaSleepLayout.ScreenX, AreaSleepLayout.ScreenY), ("fate", fate, AreaFateLayout.ScreenX, AreaFateLayout.ScreenY) })
                {
                    var at = $"the {name} window at {size}, HD {(hd ? "on" : "off")}";
                    Require(Math.Abs(view.Scale.X - scale) < 1e-4f && view.Scale.X == view.Scale.Y, $"{at} has the scale {scale}, got {view.Scale}");
                    Require(view.Position == (origin + new Vector2(x, y) * scale).Round(), $"{at} hangs at ({x}, {y}) of the strips' screen on a whole pixel, got {view.Position}");
                    var end = view.Position + view.Size * view.Scale;
                    Require(view.Position.X >= 0 && view.Position.Y >= 0 && end.X <= size.X + .01f && end.Y <= size.Y + .01f, $"{at} lies on the screen, got {view.Position} to {end}");
                    Require(view.TextureFilter == (scale == MathF.Round(scale) ? CanvasItem.TextureFilterEnum.Nearest : CanvasItem.TextureFilterEnum.Linear), $"{at} is sampled as its scale asks, got {view.TextureFilter}");
                }

                void Click(int screenX, int screenY, (int X, int Y) button)
                {
                    var at = origin + new Vector2(screenX + button.X + 9, screenY + button.Y + 6.5f) * scale;
                    viewport.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
                    foreach (var down in new[] { true, false })
                        viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at, ButtonMask = down ? MouseButtonMask.Left : 0 }, inLocalCoords: true);
                }
                slept.Clear(); toggled.Clear();
                for (var row = 0; row < Rows; row++) Click(AreaSleepLayout.ScreenX, AreaSleepLayout.ScreenY, AreaSleepLayout.ButtonAt(row));
                for (var kind = 0; kind < AreaFateLayout.Kinds; kind++) Click(AreaFateLayout.ScreenX, AreaFateLayout.ScreenY, AreaFateLayout.ButtonAt(kind));
                Require(slept.SequenceEqual(Enumerable.Range(0, Rows)), $"a click on each length runs it at {size}, HD {hd}: [{string.Join(", ", slept)}]");
                Require(toggled.SequenceEqual(Enumerable.Range(0, AreaFateLayout.Kinds)), $"a click on each fate toggles it at {size}, HD {hd}: [{string.Join(", ", toggled)}]");
            }
        }
        finally
        {
            viewport.Free();
            SteamwovenHud.Suspended = suspended; InterfaceHd.Configure(pack, enabled);
        }
        GD.Print("popup scale self-test PASS the sleep and fate windows stand at the strips' scale and take a click on every row at three sizes");
    }
}
