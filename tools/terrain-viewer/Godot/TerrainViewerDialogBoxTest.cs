using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>The dialog box with an art set that lacks a button's art: the box draws to its end without that button, nothing answers at its place and
    /// the other button still answers; a whole set given to the open box brings the button back. (ARC-UI-6454)</summary>
    private static async Task AssertDialogBoxWithoutButtonArtAsync(Node host)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-6454 dialog box self-test: " + why); }
        var face = new AreaArtFontFace(Enumerable.Range(0, 224).Select(_ => new AreaInterfaceFrame(8, 15, new byte[8 * 15 * 4], 8)).ToArray());
        var pixel = ImageTexture.CreateFromImage(Image.CreateEmpty(28, 29, false, Image.Format.Rgba8));
        IReadOnlyList<Texture2D> frames = [pixel, pixel, pixel];
        AreaDialogBoxArt Art(params (int Number, IReadOnlyList<Texture2D> Frames)[] buttons) => new(pixel, buttons.ToDictionary(button => button.Number, button => button.Frames), face, 15);
        const int accept = AreaDialogBoxLayout.AcceptArt, cancel = AreaDialogBoxLayout.CancelArt;
        var (yesPoint, noPoint) = (new Vector2(80, 110), new Vector2(232, 110));
        var box = new AreaDialogBoxView();
        var answers = new List<bool>();
        box.AnswerRequested += answers.Add;
        host.AddChild(box);
        try
        {
            foreach (var (name, art, yes, no) in new[]
            {
                ("no accept art", Art((cancel, frames)), false, true), ("an accept art without frames", Art((accept, []), (cancel, frames)), false, true),
                ("no cancel art", Art((accept, frames)), true, false), ("no button art", Art(), false, false), ("the whole set", Art((accept, frames), (cancel, frames)), true, true),
            })
            {
                // The draw's last step sets the shown round parts: the mark stays when the draw does not come or throws (an exception of a draw only reaches the log).
                box._rings._shown = [-1];
                box.SetArt(art);
                // The first set comes before the box opens, each later one while it is open.
                if (!box.Visible) box.Show("Quit the game?", AreaDialogBoxKind.YesNo, (100, 100));
                for (var i = 0; i < 2; i++) await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(!box._rings._shown.Contains(-1), name + ": the box was drawn to its end");
                Require(box.ButtonCentreForSelfTest(true) is not null == yes && box.ButtonCentreForSelfTest(false) is not null == no, name + ": the box shows the buttons it has art for");
                answers.Clear();
                Click(yesPoint); Click(noPoint);
                var expected = new List<bool>();
                if (yes) expected.Add(true);
                if (no) expected.Add(false);
                Require(answers.SequenceEqual(expected), $"{name}: the shown buttons alone answer ({string.Join(",", answers)})");
            }
        }
        finally { host.RemoveChild(box); box.QueueFree(); }
        GD.Print("ARC-UI-6454 self-test PASS dialog box without a button's art");

        void Click(Vector2 at)
        {
            foreach (var pressed in new[] { true, false }) box._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at });
        }
    }
}
