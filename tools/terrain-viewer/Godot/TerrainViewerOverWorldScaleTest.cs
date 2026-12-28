using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>What stands over the world with the bars hidden, at six window sizes, one of them narrower than 4:3: the five replies (short and long ones), the message popup, a hotkey and the follower group lie on the original's 800 × 600 screen, with HD On at the strips' place
    /// and scale, with it off at the whole factor. A real click of the viewport on the first and the last pixels of a drawn row answers that row; one in the gap between two rows, or beside the band, answers nothing.
    /// After the HD switch alone, both ways, without a new window size, they stand at the new scale. The font is synthetic. (ARC-UI-6558)</summary>
    private static async Task AssertOverWorldScaleAsync(Node host)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("over-world scale: " + why); }
        Require(AreaGameBarPanel.BottomInset == 0, "no bars stand here");
        var (enabled, pack, suspended) = (InterfaceHd.Enabled, InterfaceHd.Pack, SteamwovenHud.Suspended);
        var viewport = new SubViewport { Size = new(1024, 768), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var chosen = new List<int>();
        host.AddChild(viewport);
        try
        {
            var face = new AreaArtFontFace([.. Enumerable.Repeat(new AreaInterfaceFrame(8, 15, new byte[8 * 15 * 4], 8), 224)]);
            var dialog = new AreaConversationPanel(); var popup = new AreaMessagePopupView(); var keys = new AreaHiddenHotkeyWindow(); var party = new AreaFollowerPortraits();
            foreach (var part in new Node[] { popup, keys, party, dialog }) viewport.AddChild(part);
            dialog.SetFonts(new AreaTextFonts(face, face));
            dialog.DiagnosticChromeHidden = true; dialog.NumberedReplies = false; dialog.OriginalReplyRows = true; dialog.ClickBandsDrift = false;
            const string Long = "A reply of many words that is longer than one row of the band and is broken at its right edge there";
            foreach (var size in new Vector2I[] { new(1280, 800), new(1920, 1080), new(2560, 1440), new(1024, 768), new(3440, 1440), new(1280, 1024) })
            foreach (var hd in new[] { true, false, true })
            {
                SteamwovenHud.Suspended = false;
                InterfaceHd.Configure(pack, hd);
                viewport.Size = size;
                await Frames(1);
                dialog.Open("Virgil", null, "");
                string[] texts = ["Yes.", Long, "No.", Long, "Farewell."];
                for (var i = 0; i < texts.Length; i++) { var row = i; dialog.AddReplyRow("Reply" + (row + 1), texts[row], false, () => chosen.Add(row)); }
                dialog._artDirty = true;
                await Frames(3);
                var at = $"at {size}, HD {(hd ? "on" : "off")}";
                var whole = AreaGameBarPanel.ScreenFactor(size);
                var plan = SteamwovenHud.Plan(size.X, size.Y)!;
                var scale = hd ? Math.Min(size.X / 800f, size.Y / 600f) : whole;
                var origin = hd ? new Vector2(plan.StripLeft, plan.TopStripY) : new(AreaGameBarPanel.ScreenLeft(size, whole), size.Y - 600 * whole);
                Require(!hd || Math.Abs(plan.StripScale - scale) < 1e-4, $"the strips stand at {scale} {at}, got {plan.StripScale}");
                var (frameOrigin, frameScale) = AreaOverWorldScreen.Frame(size);
                Require(Math.Abs(frameScale - scale) < 1e-4f && frameOrigin.DistanceTo(origin) < 1.01f, $"the screen lies at {origin} x{scale} {at}, got {frameOrigin} x{frameScale}");

                void Stands(string name, Rect2 got, float x, float y, float width, float height)
                {
                    var wanted = new Rect2(origin + new Vector2(x, y) * scale, new Vector2(width, height) * scale);
                    Require(got.Position.DistanceTo(wanted.Position) < 1.01f && got.Size.DistanceTo(wanted.Size) < .05f, $"{name} stands at ({x}, {y}) {width} x {height} of the original's screen {at}: {wanted}, got {got}");
                }
                Require(dialog._bandWidth is >= DialogReplyBand.MinWidth and <= DialogReplyBand.MinWidth + DialogReplyBand.Slots, $"the band is as wide as its rows made it {at}: {dialog._bandWidth}");
                var (wx, wy, ww, wh) = AreaMessagePopup.Window;
                Stands("the popup", popup.RectForSelfTest, wx, wy, ww, wh);
                Require(party.OriginForSelfTest().DistanceTo(new(origin.X, hd ? plan.TopStripY : 0)) < .01f && Math.Abs(party.ScaleForSelfTest() - scale) < 1e-4f, $"the follower group hangs from the screen's top {at}, got {party.OriginForSelfTest()} x{party.ScaleForSelfTest()}");
                var key = keys.View.SlotCentreForSelfTest(4);
                Stands("the fifth hotkey's middle", new(key, Vector2.Zero), HotkeyBarRules.SlotX[4] + 16, HotkeyBarRules.HiddenY + HotkeyBarRules.SlotTop + 16, 0, 0);
                var bandLeft = DialogReplyBand.BoxLeft(AreaGameBarLayout.ScreenWidth, dialog._bandWidth);
                var bandTop = hd ? DialogReplyBand.BoxTop(600) : DialogReplyBand.BoxTop(size.Y / whole) - (size.Y / (float)whole - 600);
                var rows = dialog.ButtonsForSelfTest();
                Require(rows.Count == DialogReplyBand.Slots, $"five replies {at}, got {rows.Count}");
                for (var row = 0; row < rows.Count; row++)
                {
                    var rect = rows[row].GetGlobalRect();
                    Stands("reply " + (row + 1), rect, bandLeft + DialogReplyBand.TextX, bandTop + DialogReplyBand.RowTop(row), dialog._bandWidth - DialogReplyBand.Margins, DialogReplyBand.RowHeight);
                    foreach (var on in new[] { rect.Position + Vector2.One, rect.End - Vector2.One, rect.GetCenter() })
                        Require(await Click(on) is [var answered] && answered == row, $"a click at {on} on reply {row + 1} ({rect}) answers it {at}: [{string.Join(", ", chosen)}]");
                    var below = new Vector2(rect.GetCenter().X, rect.End.Y + 1.5f * scale);
                    Require(await Click(below) is [], $"a click at {below} under reply {row + 1} answers nothing {at}: [{string.Join(", ", chosen)}]");
                }
                var band = new Rect2(dialog._band.Position, dialog._band.Size * scale);
                foreach (var beside in new[] { new Vector2(band.Position.X - 2, band.GetCenter().Y), new(band.End.X + 2, band.GetCenter().Y), new(band.GetCenter().X, band.Position.Y - 2), new(band.GetCenter().X, band.End.Y + 2) })
                    Require(await Click(beside) is [], $"a click at {beside} beside the band {band} answers nothing {at}: [{string.Join(", ", chosen)}]");
            }
        }
        finally
        {
            viewport.Free();
            SteamwovenHud.Suspended = suspended; InterfaceHd.Configure(pack, enabled);
        }
        GD.Print("ARC-UI-6558 self-test PASS the replies, the popup, the hotkeys and the follower group stand at the strips' scale, and the replies take a click where they are drawn, at six sizes");

        async Task Frames(int count) { for (var i = 0; i < count; i++) await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task<List<int>> Click(Vector2 at)
        {
            chosen.Clear();
            viewport.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
            foreach (var down in new[] { true, false })
                viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at, ButtonMask = down ? MouseButtonMask.Left : 0 }, inLocalCoords: true);
            await Frames(1);
            return chosen;
        }
    }
}
