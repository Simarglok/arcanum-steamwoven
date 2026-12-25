using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// ARC-UI-5699 (parts of the stages "walked-offset" and "created-critter"; ledger TB12, CH11): puts a bubble and a damage line over <paramref name="owner"/> when it has none and compares their anchors with the anchor its body is drawn at
    /// (<paramref name="bodyX"/>, <paramref name="bodyY"/>, in the canvas' own pixels). Null when both stand there, else what stands where. The caller holds the text's clock (<see cref="WithTextClockHeld"/>).
    /// </summary>
    private string? TextOffBody(string owner, double bodyX, double bodyY)
    {
        var layer = FloaterLayer();
        if (layer.Bubbles.Bubbles.All(b => b.Owner != owner) && !Bubble(owner, "A line that follows its speaker")) return "no bubble was made";
        if (layer.Field.Lines(owner).Count == 0)
        {
            if (!layer.Field.Add(owner, "7 " + CombatTexts().Text(CombatFloaters.HitPointsLine), FloaterColor.White)) return "no floater was made";
            // A new line is not seen yet (CH11): it rises to where it is opaque and is held there.
            var now = (long)Time.GetTicksMsec();
            for (var i = 1; i < 60 && layer.Field.Lines(owner) is [var line, ..] && line.Offset > 2 * layer.LineHeight; i++) layer.Field.Advance(now + i * FloaterRules.StepMs, FloaterRules.DefaultSpeed);
        }
        layer.Level = FloaterRules.Numbers; layer.Redraw();
        var canvas = _canvas!.GetGlobalTransformWithCanvas();
        var body = canvas * new Vector2((float)bodyX, (float)bodyY);
        // A scaled body's hot spot is rounded once more than its anchor.
        var slack = 1.5f * canvas.Scale.X;
        foreach (var (what, anchor) in new[] { ("bubble", layer.BubbleAnchor(owner)), ("floater", layer.Anchor(owner)) })
            if (anchor is not { } at || Math.Abs(at.X - body.X) > slack || Math.Abs(at.Y - body.Y) > slack) return $"the {what} of {owner} is anchored at {anchor}, its body at {body}";
        return null;
    }

    /// <summary>The text neither rises nor ages by the real clock until the returned value is disposed, which also takes this smoke's text away.</summary>
    private TextClockHold WithTextClockHeld()
    {
        var was = (_floaterClockForSelfTest, _gameSettings.Floats);
        _floaterClockForSelfTest = true;
        return new(() =>
        {
            _floaterClockForSelfTest = was.Item1;
            if (_floaters is not { } layer) return;
            layer.Field.Clear(); layer.Bubbles.Clear(); _floaterCells.Clear(); layer.Level = was.Item2; layer.Redraw();
        });
    }

    private sealed class TextClockHold(Action end) : IDisposable { public void Dispose() => end(); }
}
