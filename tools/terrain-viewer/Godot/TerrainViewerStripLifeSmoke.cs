using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The moving strip in the variant "glow", at a clock of the check's own: the same time gives the same picture and another time another one; the liquid moves inside the glass alone, an empty column stands still, numbers, buttons
    /// and the message window keep their pixels; a gain of experience lets the line grow and a new lamp blink until all burn steadily, and another game's values stand at once. With ARC_STRIP_LIFE_FRAMES=DIR the frames of
    /// clips at 20 a second are saved for each size, with one picture of each state in the still light. (ARC-UI-6780)
    /// </summary>
    private async Task CheckStripLifeAsync(AreaGameBarPanel panel, AreaExperienceStripView strip, Func<Image> picture, Vector2I size, Func<int, Task> frames, Action<bool, string> require)
    {
        var time = 1.0;
        StripGlow.Clock = () => time;
        async Task<Image> At(double at) { time = at; await frames(3); return picture(); }
        async Task Alive(bool alive) { _glowAlive = alive; GlowSettings(true, true); strip.Kit = panel._experience.Kit; await frames(2); }
        var unit = 0f;
        int Differ(Image a, Image b, Rect2 units)
        {
            var area = new Rect2I((Vector2I)(units.Position * unit).Ceil(), (Vector2I)(units.Size * unit).Floor());
            using var one = a.GetRegion(area); using var two = b.GetRegion(area);
            return one.GetData().Zip(two.GetData()).Count(pair => pair.First != pair.Second);
        }
        var whole = new Rect2(0, 0, 800, 155);
        Rect2 health = new(14, 31, 28, 88), fatigue = new(754, 32, 28, 88), lamps = new(211, 37, 384, 10), line = new(216, 47, 372, 3);
        try
        {
            await Alive(false);
            // Only now: the HD option was off before, and the strip has another scale with it. (ARC-UI-6803)
            unit = panel.StripScale;
            GlowShow(panel, strip, new(24, 45, 20, 39, 0), 223, atOnce: true);
            using var still = await At(1);
            using var stillLater = await At(9);
            require(!panel._glow.Life.IsProcessing() && Differ(still, stillLater, whole) == 0, $"[{size}] with the animation off the strip stands still");
            await Alive(true);
            require(panel._glow.Alive && panel._glow.Life.IsProcessing() && strip.Run is { Moving: false, Lamps: 2 }, $"[{size}] the strip lives and its lamps burn steadily at once");
            using var one = await At(10);
            using var other = await At(11.3);
            using var again = await At(10);
            require(Differ(one, again, whole) == 0, $"[{size}] the same time is the same picture: {Differ(one, again, whole)}");
            foreach (var (what, rect) in new[] { ("health", health), ("fatigue", fatigue), ("the lamps", lamps), ("the line", line) }) require(Differ(one, other, rect) > 0, $"[{size}] {what} moves");
            foreach (var (what, rect) in GlowKept()) require(Differ(still, one, rect) == 0 && Differ(one, other, rect) == 0, $"[{size}] {what} keeps its pixels");
            require(Differ(one, other, new Rect2(211, 58, 380, 4)) == 0, $"[{size}] no light of the line reaches the message window's frame");
            // Where the movement begins anew nothing jumps.
            using var before = await At(StripMotionRules.Loop - 0.0002);
            using var after = await At(StripMotionRules.Loop + 0.0002);
            var jump = before.GetData().Zip(after.GetData()).Max(pair => Math.Abs(pair.First - pair.Second));
            require(jump <= 6, $"[{size}] the movement comes back without a jump: {jump}");
            // An empty column has no liquid, no light and no movement.
            GlowShow(panel, strip, new(0, 45, 0, 39, 0), 41, atOnce: true);
            using var empty = await At(12);
            using var emptyLater = await At(13.7);
            require(Differ(empty, emptyLater, new Rect2(0, 25, 60, 130)) == 0 && Differ(empty, emptyLater, new Rect2(745, 25, 55, 130)) == 0, $"[{size}] an empty column stands still");
            // A gain over two lamps: the line goes to the end once, the lamps blink on and burn, and it grows to its place.
            GlowShow(panel, strip, GlowFull, 223, atOnce: true);
            (await At(20)).Dispose();
            var (ends, last) = (0, strip.Run.Line);
            GlowShow(panel, strip, GlowFull, 420, atOnce: false);
            require(strip.Run is { Growing: true, Lamps: 2 }, $"[{size}] the line starts from where it stands");
            for (var step = 1; step <= 50; step++)
            {
                (await At(20 + step * 0.1)).Dispose();
                if (strip.Run.Line < last) ends++;
                last = strip.Run.Line;
            }
            require(ends == 1 && strip.Run is { Moving: false, Lamps: 4, Line: 62 }, $"[{size}] the line ran once and stands at its value: {ends} {strip.Run.Lamps} {strip.Run.Line}");
            GlowShow(panel, strip, GlowFull, 750, atOnce: true);
            require(strip.Run is { Moving: false, Lamps: 8, Line: 25 }, $"[{size}] another game's value stands at once");
            await RecordLifeAsync(panel, strip, size, Alive, At, require);
        }
        finally
        {
            StripGlow.Clock = null;
            await Alive(false);
        }
        GD.Print($"ARC-UI-6780 native-smoke living strip {size} PASS");
    }

    private async Task RecordLifeAsync(AreaGameBarPanel panel, AreaExperienceStripView strip, Vector2I size, Func<bool, Task> alive, Func<double, Task<Image>> at, Action<bool, string> require)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_STRIP_LIFE_FRAMES") is not { Length: > 0 } folder) return;
        folder = System.IO.Path.Combine(folder, $"{size.X}x{size.Y}");
        System.IO.Directory.CreateDirectory(folder);
        async Task Save(string name, double time)
        {
            using var image = await at(time);
            require(image.SavePng(System.IO.Path.Combine(folder, name + ".png")) == Error.Ok, "a frame is saved");
        }
        foreach (var (name, life, count) in new[] { ("full", GlowFull, 100), ("quarter", new AreaLife(11, 45, 10, 39, 0), 100), ("tenth", new AreaLife(5, 45, 4, 39, 0), 100), ("poisoned", new AreaLife(11, 45, 4, 39, 25), 100), ("poisoned-full", new(45, 45, 39, 39, 25), 1), ("poisoned-tenth", new(5, 45, 4, 39, 25), 1), ("gain", GlowFull, 140) })
        {
            await alive(false);
            GlowShow(panel, strip, life, 223, atOnce: true);
            await Save("still-" + name, 30);
            await alive(true);
            for (var frame = 0; frame < count; frame++)
            {
                // The gain passes the third lamp and leaves the line at 32 percent.
                if (name == "gain" && frame == 20) GlowShow(panel, strip, life, 302, atOnce: false);
                await Save($"{name}-{frame:000}", 30 + frame / 20.0);
            }
        }
    }
}
