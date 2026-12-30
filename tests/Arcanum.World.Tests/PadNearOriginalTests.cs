using System.Diagnostics;
using Arcanum.Data.Area;
using Arcanum.Simulation.Ai;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in check on the installed original (DAT_ROOT): the pad's list at the most crowded places of a map against the pointer's own pick asked on every pixel, and what one reading costs.
/// The view is 1280 x 800 around the hero; no roof is drawn and no wall is faded. Counts and times only, no original text.
/// </summary>
[TestClass]
public sealed class PadNearOriginalTests
{
    private static string Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in check of the pad's list; this is not a synthetic pass.");
        return string.Empty;
    }

    private static TerrainViewerArguments Arguments(string root, string map) => TerrainViewerArguments.Parse(["--mode", "crash-site-area",
        "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
        "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", map]);

    private sealed class Live(AreaHoverIndex index, IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> frames) : IPadNearLive, IAreaPickLive
    {
        public PadScreenBox View;
        public long Asked;
        public AreaHoverIndex Index => index;
        public IReadOnlyList<AreaDrawCommand>? Moving { get; set; }
        public IAreaPickLive Pick => this;
        public bool Accepts(AreaObjectKey creature, ulong mask) => true;
        public bool? HeroSees(AreaObjectKey creature) => false;
        public (long X, long Y) HeroCell { get; set; }
        public bool InPick(AreaDrawCommand body) => true;
        public bool Shown(AreaDrawCommand body) => true;
        public PadScreenBox OnScreen(AreaDrawCommand body) => new(Math.Max(View.Left, body.Destination.X), Math.Max(View.Top, body.Destination.Y),
            Math.Min(View.Right, body.Destination.X + body.Destination.Width), Math.Min(View.Bottom, body.Destination.Y + body.Destination.Height));
        public bool Opaque(AreaDrawCommand body, int x, int y)
        {
            Asked++;
            var (at, source) = (body.Destination, body.Source);
            int dx = x - at.X, dy = y - at.Y;
            if (dx < 0 || dy < 0 || dx >= at.Width || dy >= at.Height) return false;
            var frame = frames[body.Frame];
            int column = dx * source.Width / at.Width, row = dy * source.Height / at.Height;
            if (body.FlipX) column = source.Width - 1 - column;
            if (body.FlipY) row = source.Height - 1 - row;
            return frame.Rgba[((source.Y + row) * frame.Width + source.X + column) * 4 + 3] != 0;
        }
        public bool RoofAt(int x, int y) => false;
        public bool AttackMapActive => false;
        public bool HeroInCombatMode => false;
        public bool OtherCursorArmed => false;
        public IReadOnlySet<string> FollowerTree() => new HashSet<string>();
        public PickHideRules.Box? DeadBox() => null;
        public (long X, long Y) LiveCell(AreaObjectRecord row) => (row.WorldX!.Value, row.WorldY!.Value);
        public bool IsCompanion(AreaObjectKey key) => false;
        public AreaPickTarget? Target(AreaObjectKey key) => new("npc", false, index.Row(key));
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow("crash site cave"), DataRow("caladon-castle main floor"), DataRow("bates mansion lev 1"), DataRow("bmc")]
    public void The_list_is_what_the_pointer_finds_on_any_pixel_and_costs_little(string map)
    {
        var root = Root();
        var area = AreaLoadOperation.Execute(1, Arguments(root, map), default).Area!;
        var names = AreaHover.LoadNames(Path.Combine(root, "modules", "Arcanum.dat"));
        var index = new AreaHoverIndex(area.Snapshot.Objects, area.Plan.Commands, names.Catalog);
        // Every creature as a moved body, as if all of them had walked: the dearer case, with the same answer.
        var live = new Live(index, area.Frames) { Moving = [.. index.Bodies.Where(b => index.Row(b.Identity!.Value).Type == AreaHoverIndex.NpcType)] };
        // The cells with the most pickable bodies around them.
        var cells = index.Bodies.Select(b => (b.MapX, b.MapY)).Distinct()
            .Select(c => (Cell: c, Count: index.Bodies.Count(b => Math.Max(Math.Abs(b.MapX - c.MapX), Math.Abs(b.MapY - c.MapY)) <= PadNear.Reach)))
            .OrderByDescending(c => c.Count).ThenBy(c => c.Cell).ToArray();
        var near = new PadNear();
        void Stand((int X, int Y) cell)
        {
            var at = index.Bodies.First(b => (b.MapX, b.MapY) == cell).Destination;
            live.HeroCell = cell;
            live.View = new(at.X - 640, at.Y - 400, at.X + 640, at.Y + 400);
        }

        int listed = 0, missed = 0;
        foreach (var (cell, _) in cells.Take(6))
        {
            Stand(cell);
            var things = near.Read(live).Select(t => t.Key).ToHashSet();
            foreach (var body in index.Bodies.Where(b => Math.Max(Math.Abs(b.MapX - cell.MapX), Math.Abs(b.MapY - cell.MapY)) <= PadNear.Reach && index.Name(b.Identity!.Value) is not null))
            {
                var around = index.Bodies.Where(b => b.Destination.X < body.Destination.X + body.Destination.Width && body.Destination.X < b.Destination.X + b.Destination.Width
                    && b.Destination.Y < body.Destination.Y + body.Destination.Height && body.Destination.Y < b.Destination.Y + b.Destination.Height).ToArray();
                var box = live.OnScreen(body);
                var pixels = 0;
                for (var y = box.Top; y < box.Bottom; y++)
                    for (var x = box.Left; x < box.Right; x++)
                        if (around.Last(b => ReferenceEquals(b, body) || live.Opaque(b, x, y)) is var front && ReferenceEquals(front, body) && live.Opaque(body, x, y)) pixels++;
                if (things.Contains(body.Identity!.Value)) { listed++; Assert.IsTrue(pixels > 0, "listed, though the pointer finds it nowhere"); }
                // A body with fewer free pixels than this may slip through the net of points.
                else if (pixels > 0) { missed++; Assert.IsTrue(pixels < 60, $"not listed with {pixels} pixels free"); }
            }
        }
        Assert.IsTrue(listed > 0);

        var times = new List<double>(); long most = 0;
        for (var pass = 0; pass < 60; pass++)
            foreach (var (cell, _) in cells.Take(40))
            {
                Stand(cell);
                live.Asked = 0;
                var from = Stopwatch.GetTimestamp();
                near.Read(live);
                most = Math.Max(most, live.Asked);
                if (pass >= 20) times.Add(Stopwatch.GetElapsedTime(from).TotalMilliseconds);
            }
        times.Sort();
        Console.WriteLine($"PAD near {map}: {index.Bodies.Count} bodies, {live.Moving!.Count} of them moved, at most {cells[0].Count} within reach, {listed} listed, {missed} with a few free pixels not; one reading: mean {times.Average():0.0000} ms, "
            + $"median {times[times.Count / 2]:0.0000}, 99 % {times[times.Count * 99 / 100]:0.0000}, most {times[^1]:0.0000}; at most {most} questions about a pixel");
        // The time is a report, as other runs share the machine; the questions are what it is made of.
        Assert.IsTrue(most < 8000, $"{most} questions about a pixel");
    }
}
