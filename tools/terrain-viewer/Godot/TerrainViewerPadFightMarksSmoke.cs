using Arcanum.Data.Area;
using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// A part of the stage "pad-turn": the marks of the fight show the reach and the way of the turn, lie over the shadows and under all that stands, and with a window a tree or a wall is seen to cover them. With
    /// ARC_PAD_TURN_CAPTURE it saves each chosen way at rest and in the middle of its motion.
    /// </summary>
    private async Task PadFightMarksAsync(string look, Func<int, Task> go, Func<string, Task> picture, bool capture)
    {
        var (turn, canvas) = (_pad.Turn, _canvas!);
        void Ordered(string when) => PadTurnRequire(canvas.ItemsUnderMarksForSelfTest == canvas.DrawnLayers.Marks && canvas.DrawnLayers.Standing > 0,
            $"{look}: {when} the marks lie between the shadows and the standing bodies: {canvas.ItemsUnderMarksForSelfTest} under them, {canvas.DrawnLayers}");
        PadTurnRequire(turn.MarksForSelfTest is { } drawn && ReferenceEquals(canvas.GroundMarks, drawn) && drawn.DrawnForSelfTest is { Reach: { } reach, Way: { Paid: 1 } } && reach.Cells.Count == turn.ReachForSelfTest
            && reach.Cells.Values.Any(cell => cell.BlowLeft), $"{look}: the reach with the cells a blow is left in and the way are drawn: {turn.MarksForSelfTest?.DrawnForSelfTest}");
        var marks = turn.MarksForSelfTest!;
        Ordered("in the turn");

        if (capture)
        {
            var (before, settings, hero) = (turn.Choice.Marker, _launcherSettings, _pad._world.ChartCell(ActorCell()!.Value));
            var cells = marks.DrawnForSelfTest!.Value.Reach!.Cells;
            // The farthest cell to the left and below that the points pay for, and one half as far again that they do not.
            var far = cells.Keys.OrderByDescending(cell => 2 * (cell.X - hero.X) - Math.Abs(cell.Y - hero.Y)).First();
            (long X, long Y) Map(CellCoord cell) => (ActorCell()!.Value.X + cell.X - hero.X, ActorCell()!.Value.Y + cell.Y - hero.Y);
            foreach (var style in (System.Environment.GetEnvironmentVariable("ARC_PAD_TURN_WAYS") ?? "6c").Split(','))
            {
                _launcherSettings = _launcherSettings with { FightMarks = FightMarksChoice.Workshop.With(FightMark.Way, style) };
                turn.Choice.Marker = Map(far);
                await go(10); await picture($"marks-{style}-paid");
                // A frame of this stage is a twentieth of a second: the second one is in the middle of the motion.
                marks.Clear(); await go(2); await picture($"marks-{style}-opening");
                turn.Choice.Marker = Map(new(far.X + (far.X - hero.X) / 2, far.Y + (far.Y - hero.Y) / 2));
                await go(2); await go(10); await picture($"marks-{style}-short");
            }
            (_launcherSettings, turn.Choice.Marker) = (settings, before);
            await go(4);
        }

        if (DisplayServer.GetName() == "headless") return;
        // A reach made by hand around the tallest thing in view that stands, with a cell of a light ground and one of a dark one in turn: no game is asked for it.
        var view = GetViewport().GetVisibleRect();
        var transform = AreaDrawItem.RasterTransform(GetViewport());
        Rect2 Seen(AreaDrawCommand body) => transform * new Rect2(body.Destination.X, body.Destination.Y, body.Destination.Width, body.Destination.Height);
        var room = view.Grow(-view.Size.Y * .12f);
        var tree = canvas.AreaVisibleCommands.Where(body => body is { Identity: not null, Place: AreaPartPlace.Body, Phase: >= 4, Alpha: 255, Additive: false, Multiply: false, ArtClass: not (2 or 12 or 13 or 14) } && room.Encloses(Seen(body)))
            .OrderByDescending(body => body.Destination.Height).FirstOrDefault();
        PadTurnRequire(tree is not null, $"{look}: something stands whole in view, to cover the marks"); if (tree is null) return;
        var foot = _pad._world.ChartCell((tree.MapX, tree.MapY));
        // Two cells behind it, so that its trunk stands before lit ground.
        var ground = Enumerable.Range(-4, 7).SelectMany(x => Enumerable.Range(-4, 7).Select(y => new CellCoord(foot.X + x, foot.Y + y))).ToDictionary(cell => cell, cell => new PadFightCell(1, (cell.X + cell.Y) % 2 == 0));
        async Task<Image> Shot(PadFightPicture? shown)
        {
            marks.Show(shown, FightMarksChoice.Workshop with { Motion = FightMarksMotion.Off }, PadThemes.Wood, ViewerPadWorld.Middle, 0);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return GetViewport().GetTexture().GetImage();
        }
        marks.Clear();
        using var without = await Shot(null);
        using var with = await Shot(new() { Reach = new(foot, ground) });
        Ordered("over a picture made by hand");
        var (scale, box) = (without.GetWidth() / view.Size.X, Seen(tree));
        bool Whole(int x, int y) => new[] { (0, 0), (2, 0), (-2, 0), (0, 2), (0, -2) }.All(by => ((IViewerPadWorldPort)this).AreaAlphaAt(tree, transform, x + by.Item1, y + by.Item2) == 255);
        bool Same(int x, int y) => without.GetPixel((int)(x * scale), (int)(y * scale)).IsEqualApprox(with.GetPixel((int)(x * scale), (int)(y * scale)));
        var (covers, changed, beside) = (0, 0, 0);
        for (var y = (int)box.Position.Y; y < box.End.Y; y++)
            for (var x = (int)box.Position.X; x < box.End.X; x++)
                if (Whole(x, y)) { covers++; if (!Same(x, y)) changed++; }
        var middle = transform * ViewerPadWorld.Middle(foot);
        for (var y = -60; y < 60; y++) for (var x = -120; x < 120; x++) if (!Same((int)middle.X + x, (int)middle.Y + y)) beside++;
        PadTurnRequire(covers > 200 && changed == 0 && beside > 500, $"{look}: what stands covers the marks: {tree.Identity} of {box}: {changed} of its {covers} pixels changed, and {beside} of the ground around it");
        if (capture) with.SavePng(System.IO.Path.GetFullPath(System.Environment.GetEnvironmentVariable("ARC_PAD_TURN_CAPTURE") + "-marks-cover.png"));
        GD.Print($"pad-turn {look}: {tree.Identity} covers the marks with {covers} pixels, {beside} pixels of the ground around it are marked");
        marks.Clear();
        await go(4);
    }
}
