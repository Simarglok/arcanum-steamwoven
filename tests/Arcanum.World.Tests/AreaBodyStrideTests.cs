using System.Text.RegularExpressions;
using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-WORLD-5468: an NPC and a companion step with the strides of the ARTs they are drawn with and, for a dwarf or halfling body, 4 more frames a second (0x437990, 0x4305D0). Archives and ART are synthetic.
[TestClass]
public sealed class AreaBodyStrideTests
{
    private const uint HumanArt = 0x20000000, DwarfArt = 0x21000000, HalflingArt = 0x22000000, MonsterArt = 0xC1000000;
    private static readonly GaitTiming Human = GaitTiming.HumanFixed;

    // The human's own offsets a frame (walk 42, 22 and 60 a cycle of 10 on an axis and a diagonal are not whole a frame, so a cycle of one frame carries them).
    private static byte[] Art(int axisX, int axisY, int diagonal, int frames = 1, int fps = 17, int groups = 8) =>
        AreaBodyMoveTests.Art(frames, fps, 6, 2, groups, offset: group => group switch { 1 => (-axisX, axisY), 2 => (-diagonal, 0), _ => (0, 0) });

    private static void WithBody(byte[] walk, byte[]? run, byte[]? sneak, uint art, Action<AreaBodyMoves, uint, AreaVisualRecord, string> test)
    {
        var entries = new List<(string, byte[])> { ("art/critter/hmm/hmmuwxaa.art", AreaBodyMoveTests.Art(1, 10, 6, 2)), ("art/critter/hmm/hmmuwxab.art", walk) };
        if (run is not null) entries.Add(("art/critter/hmm/hmmuwxag.art", run));
        if (sneak is not null) entries.Add(("art/critter/hmm/hmmuwxad.art", sneak));
        entries.Add(("art/critter/hmm/hmmuwxbb.art", Art(10, 5, 20)));
        AreaBodyMoveTests.WithArchive(entries, (path, identity) =>
        {
            var visual = AreaBodyMoveTests.Visual(identity(0)) with { RawArt = art };
            test(AreaBodyMoveArt.Load(visual, path), art, visual, path);
        });
    }

    [TestMethod]
    public void AStepTakesTheStrideOfTheDrawnArtAndTheBodysRate()
    {
        foreach (var (art, bonus, walkMs, runMs, sneakMs) in new[] { (HumanArt, 0, 58, 50, 100), (DwarfArt, 4, 47, 41, 71), (HalflingArt, 4, 47, 41, 71), (MonsterArt, 0, 58, 50, 100) })
            WithBody(Art(20, 10, 40), Art(80, 40, 160), Art(10, 5, 16), art, (moves, raw, _, _) =>
            {
                var timing = moves.Timing(raw);
                Assert.AreEqual(bonus, timing.RateBonus);
                Assert.AreEqual((walkMs, runMs, sneakMs), (timing.FrameMs(MovementGait.Walk), timing.FrameMs(MovementGait.Run), timing.FrameMs(MovementGait.Sneak)));
                Assert.AreEqual(new GaitStride(1, 17, 20, 10, 40), timing.Walk with { Frames = null });
                // Half a tile, two tiles and a quarter of one on an axis; half, two and a fifth on a diagonal, a cycle of one frame.
                Assert.AreEqual(StepDuration.Of(walkMs * 2, 1000), timing.For(MovementGait.Walk, NeighborDirection.XPlus));
                Assert.AreEqual(StepDuration.Of(walkMs * 2, 1000), timing.For(MovementGait.Walk, NeighborDirection.XPlusYPlus));
                Assert.AreEqual(StepDuration.Of(runMs, 2000), timing.For(MovementGait.Run, NeighborDirection.XPlus));
                Assert.AreEqual(StepDuration.Of(sneakMs * 4, 1000), timing.For(MovementGait.Sneak, NeighborDirection.XPlus));
                Assert.AreEqual(StepDuration.Of(sneakMs * 5, 1000), timing.For(MovementGait.Sneak, NeighborDirection.XPlusYPlus));
                Assert.AreSame(timing, moves.Timing(raw), "asked at each step, built once");
                Assert.AreEqual(Human.Vault, timing.Vault, "the window jump keeps the human's time");
            });
    }

    [TestMethod]
    public void AMissingRunOrStealthArtIsTheWalkAndTheShownWeaponsWalkGivesTheStride()
    {
        WithBody(Art(20, 10, 40), null, null, HumanArt, (moves, raw, visual, path) =>
        {
            var timing = moves.Timing(raw);
            Assert.AreEqual((timing.Walk, timing.Walk), (timing.Run, timing.Sneak));
            Assert.AreEqual(StepDuration.Of(100, 1000), timing.For(MovementGait.Run, NeighborDirection.XPlus), "the walk's stride at the run's rate");
            var armed = AreaBodyMoveArt.LoadArmed(visual, path, AreaBodyMoveArt.Walk, 1, 0).Art!;
            var shown = moves.Timing(raw, armed);
            Assert.AreEqual((armed.Stride, armed.Stride, armed.Stride), (shown.Walk, shown.Run, shown.Sneak));
            Assert.AreNotEqual(timing.Walk, shown.Walk);
        });
    }

    [TestMethod]
    public void AnArtThatDoesNotReadOrHasNoStrideKeepsTheHumanTiming()
    {
        // No offsets at all, none on a diagonal, and one rotation for every facing.
        foreach (var walk in new[] { Art(0, 0, 0), Art(20, 10, 0), Art(20, 10, 40, groups: 1) })
            WithBody(walk, Art(80, 40, 160), null, HumanArt, (moves, raw, _, _) =>
            {
                Assert.IsNull(moves.Walk!.Stride);
                var timing = moves.Timing(raw);
                Assert.AreEqual((Human.Walk, 80), (timing.Walk, timing.Run.AxisDx), "gait by gait");
                Assert.AreEqual(Human.For(MovementGait.Walk, NeighborDirection.XPlus), timing.For(MovementGait.Walk, NeighborDirection.XPlus));
            });
        WithBody(Art(20, 10, 40), Art(0, 0, 0), Art(0, 0, 0), HumanArt, (moves, raw, _, _) =>
            Assert.AreEqual((20, Human.Run, Human.Sneak), (moves.Timing(raw).Walk.AxisDx, moves.Timing(raw).Run, moves.Timing(raw).Sneak)));
        WithBody(Art(20, 10, 40), null, null, DwarfArt, (_, raw, visual, _) =>
            Assert.AreSame(Human, AreaBodyMoveArt.Load(visual, null).Timing(raw), "an archive that is not there"));
    }

    [TestMethod]
    public void TheAiHostsStepAsksTheBodyAndFallsBackToTheScenesTiming()
    {
        WithBody(Art(20, 10, 40), null, null, DwarfArt, (moves, raw, _, _) =>
        {
            var own = moves.Timing(raw);
            using var f = AreaAiHostRebindTests.Open();
            var asked = new List<string>();
            var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new(40, 10))]) with
            {
                Shared = AreaAiEmptyScene.Shared with { Timing = Human, BodyTiming = id => { asked.Add(id); return id == f.A ? own : null; } },
            });
            foreach (var (id, timing) in new[] { (f.A, own), (f.B, Human) })
            {
                var at = host.Tile(id)!.Value;
                var ms = host.BeginStep(id, new CellCoord(at.X + 1, at.Y), running: false);
                var frame = host.Movers.Of(id)!.FrameMs;
                var pace = Enumerable.Range(1, 30).Select(speed => timing.Paced(new(speed))).First(p => p.FrameMs(MovementGait.Walk) == frame);
                var step = pace.For(MovementGait.Walk, NeighborDirection.XPlus).Value;
                Assert.AreEqual((int)(step.Numerator * 1000 / step.Denominator), ms, id);
            }
            CollectionAssert.AreEqual(new[] { f.A, f.B }, asked);
        });
    }

    [TestMethod]
    public void AGridSessionTakesTheBodysTimingWhenAStepIsAdmittedAndKeepsItForTheStepsDrawing()
    {
        WithBody(Art(20, 10, 40), null, null, DwarfArt, (moves, raw, _, _) =>
        {
            GaitTiming? body = null;
            var grid = new AreaGridSession(AreaAiHostRebindTests.Sector(0, 0), SimulationTime.At(0), chart: new AreaChart(0, 0, new(0, 0), "TEST"), start: new CellCoord(10, 10)) { Timing = Human, BodyTiming = () => body };
            body = moves.Timing(raw);
            Assert.AreSame(Human, grid.Timing, "nothing is asked before a step");
            grid.Advance(SimulationTime.At(2, 1000), [new InputBatch(SimulationTime.At(1, 1000), [MovementInput.Set(1, ActorIntent.Toward(NeighborDirection.XPlus))])]);
            Assert.AreSame(body, grid.Timing);
            Assert.AreEqual(body.For(MovementGait.Walk, NeighborDirection.XPlus), grid.State.Segment!.Assessment.Duration);
            Assert.AreEqual(47, grid.Timing!.FrameMs(grid.State.Segment.Assessment), 1e-9);
        });
    }

    [TestMethod]
    public void TheCompanionBodiesAndTheAiSceneAskTheirLiveSideForTheBodysTiming()
    {
        WithBody(Art(20, 10, 40), null, null, DwarfArt, (moves, raw, _, _) =>
        {
            var own = moves.Timing(raw);
            var (steps, template) = AreaCompanionOrderTests.Load();
            using var session = ConversationSessionFixture.Create();
            var hero = new AreaGridSession(steps, SimulationTime.At(0), chart: AreaChart.Exterior);
            var live = new Live { Timing = own };
            var group = new AreaCompanionBodies(live).Bind([template], session, hero, new(1), Human);
            var companion = group.Companions.Single();
            Assert.AreSame(own, Step(companion.Grid), "its own body's");
            Assert.AreEqual(companion.Entity, live.Asked);
            // The actor stood anew after a jump asks too, and a body that does not answer steps as the human.
            Assert.IsTrue(group.JumpTo(companion.Entity, new(9, 5)));
            live.Asked = null;
            Assert.AreSame(own, Step(companion.Grid), "after a jump");
            Assert.AreEqual(companion.Entity, live.Asked);
            live.Timing = null;
            var plain = new AreaCompanionBodies(live).Bind([template], session, hero, new(1), Human).Companions.Single();
            Assert.AreSame(Human, Step(plain.Grid), "no body to read");

            live.Timing = own;
            var shared = AreaAiAssembly.Shared(live, session, AreaChart.Exterior);
            Assert.AreSame(own, shared.BodyTiming("npc"));
            Assert.AreSame(Human, shared.Timing);
        });

        static GaitTiming? Step(AreaGridSession grid)
        {
            var at = grid.State.Time;
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                var start = new AreaGridSession(grid.Snapshot, at, chart: grid.Chart, start: grid.State.CommittedCell) { Timing = grid.Timing, BodyTiming = grid.BodyTiming };
                start.Advance(SimulationTime.At(1), [new InputBatch(SimulationTime.At(1, 2), [MovementInput.Set(1, ActorIntent.Toward(direction))])]);
                if (start.State.Segment is not { } segment) continue;
                Assert.AreEqual(start.Timing!.For(MovementGait.Walk, direction), segment.Assessment.Duration);
                return start.Timing;
            }
            throw new AssertFailedException("no open step");
        }
    }

    /// <summary>The follow walk of a bound companion asks its live side for the fires that companion keeps out of (ledger R5779-6) and goes round them.</summary>
    [TestMethod]
    public void AFollowersWalkGoesRoundTheFiresItsLiveSideNames()
    {
        var (steps, template) = AreaCompanionOrderTests.Load();
        using var session = ConversationSessionFixture.Create();
        var hero = new AreaGridSession(steps, SimulationTime.At(0), chart: AreaChart.Exterior);
        var live = new Live();
        (AreaCompanion Companion, RoutePlan? Plan) Follow(CellCoord step)
        {
            var companion = new AreaCompanionBodies(live).Bind([template], session, hero, new(1), Human).Companions.Single();
            var from = companion.Grid.State.CommittedCell;
            companion.Follow.Update(companion.Grid.State, new(from.X + 8 * step.X, from.Y + 8 * step.Y), spreadOut: false, following: true, SimulationTime.At(1), new(NavigationRuleProfile.Steamwoven));
            companion.Follow.Drive(companion.Grid.State, SimulationTime.At(1), (until, batches) => companion.Grid.Advance(until, batches.ToArray()).Movement);
            return (companion, companion.Follow.Route.LastPlan);
        }
        var way = new CellCoord[] { new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(-1, -1), new(1, -1), new(-1, 1) }
            .First(step => Follow(step).Plan is { Outcome: RouteOutcome.Found, Method: RouteMethod.Direct, Steps.Count: >= 5 });
        var straight = Follow(way);
        var fire = straight.Plan!.Cells.Skip(2).First();
        live.Burning = entity => entity == straight.Companion.Entity ? new HashSet<CellCoord> { fire } : null;
        var round = Follow(way).Plan!;
        Assert.AreEqual((RouteOutcome.Found, RouteMethod.LocalSearch), (round.Outcome, round.Method!.Value));
        Assert.IsFalse(round.Cells.Contains(fire), string.Join(" ", round.Cells));
        live.Burning = _ => null;
        Assert.AreEqual(RouteMethod.Direct, Follow(way).Plan!.Method, "one that does not mind fire");
    }

    /// <summary>Opt-in (DAT_ROOT = the game folder): the walk, run and stealth ARTs of every installed critter, monster and unique NPC body: which carry a stride, and how the walk's tile time compares with the human's.</summary>
    [TestMethod, TestCategory("RealData")]
    public void InstalledWalkArtsAndTheirTileTimesAgainstTheHumans()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var wanted = new Regex(@"^art/(critter|monster|unique_npc)/.*x[a-z]([bdg])\.art$", RegexOptions.IgnoreCase);
        var options = new DatReaderOptions { MaxArchiveBytes = 536870912, MaxStoredEntryBytes = AreaArtArchives.MaxArtBytes, MaxDecodedEntryBytes = AreaArtArchives.MaxArtBytes };
        var decoder = new ArtDecoderOptions { MaxInputBytes = AreaArtArchives.MaxArtBytes, MaxFrameCount = 8 * 64, AllowTrailingBytes = true };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<(string Name, char Gait, GaitStride? Stride)>(); var unread = new List<string>();
        foreach (var path in Directory.EnumerateFiles(root, "*.dat").Order(StringComparer.OrdinalIgnoreCase))
        {
            using var archive = DatArchive.Open(path, options);
            foreach (var entry in archive.Entries)
            {
                var name = AreaFallenPoses.Name(entry);
                if (wanted.Match(name) is not { Success: true } match || !seen.Add(name)) continue;
                try
                {
                    var metadata = ArtDecoder.Inspect(archive.ReadEntry(entry), decoder);
                    rows.Add((name, char.ToLowerInvariant(match.Groups[2].Value[0]), metadata.Header.PhysicalGroupCount > 2 && GaitStride.Of(metadata) is { IsValid: true } stride ? stride : null));
                }
                catch (Exception error) when (error is DatException or ArtException or ArgumentException) { unread.Add($"{name} {error.GetType().Name}"); }
            }
        }
        // The bodies whose tile time leaves the human's by more than a third, with the part of the human's time on an axis.
        string Ratio(char letter, MovementGait gait, string name)
        {
            var row = rows.Single(r => r.Gait == letter && r.Name.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase)); var stride = row.Stride!;
            var bonus = Regex.IsMatch(row.Name, "critter/(df|gh)", RegexOptions.IgnoreCase) ? 4 : 0;
            return ((double)Ms(new(stride, stride, GaitTiming.BaseSpeed, rateBonus: bonus, sneak: stride), gait, NeighborDirection.XPlus) / Ms(Human, gait, NeighborDirection.XPlus)).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }
        foreach (var (gait, letter) in new[] { (MovementGait.Walk, 'b'), (MovementGait.Run, 'g') })
            Console.WriteLine($"ARC-WORLD-5468 {gait}: " + string.Join(", ", rows.Where(r => r.Gait == letter && r.Stride is not null).Select(r => Path.GetFileName(r.Name).ToLowerInvariant()).Distinct()
                .Select(name => (name, ratio: Ratio(letter, gait, name))).Where(r => double.Parse(r.ratio, System.Globalization.CultureInfo.InvariantCulture) is < 0.67 or > 1.33).Select(r => $"{r.name} {r.ratio}")));
        Console.WriteLine("ARC-WORLD-5468 unread: " + string.Join(", ", unread));
        Assert.AreEqual(0, unread.Count, "every installed gait ART reads within the body loaders' limit (ARC-WORLD-5520)");
        Assert.AreEqual((125, 106, 475), (rows.Count(r => r.Gait == 'b'), rows.Count(r => r.Gait == 'g'), rows.Count(r => r.Gait == 'd')), "the installed walk, run and stealth ARTs changed");
        CollectionAssert.AreEquivalent(new[] { "ghmstxab.art", "kr1uwxab.art", "kr3uwxab.art" }, rows.Where(r => r.Stride is null).Select(r => Path.GetFileName(r.Name).ToLowerInvariant()).ToArray(), "three walks move nothing");
        Assert.AreEqual(("1.00", "1.00", "1.00"), (Ratio('b', MovementGait.Walk, "hmmuwxab.art"), Ratio('g', MovementGait.Run, "hmmuwxag.art"), Ratio('b', MovementGait.Walk, "efmuwxab.art")), "the human and the elf");
        Assert.AreEqual(("1.26", "1.25"), (Ratio('b', MovementGait.Walk, "dfmuwxab.art"), Ratio('g', MovementGait.Run, "dfmuwxag.art")), "a dwarf's shorter stride outweighs its faster frames");

        static int Ms(GaitTiming timing, MovementGait gait, NeighborDirection direction) { var value = timing.For(gait, direction).Value; return (int)(value.Numerator * 1000 / value.Denominator); }
    }

    // Every live question answered neutrally, but the body's timing.
    private sealed class Live : ICompanionBodiesLive, IAiSceneLive
    {
        public GaitTiming? Timing { get; set; }
        public string? Asked { get; set; }
        public GaitTiming? TimingOf(string entity) { Asked = entity; return Timing; }
        public GaitTiming? BodyTiming(string entity) => Timing;
        public bool HumanTiming => true;
        public IReadOnlySet<AreaObjectKey> Removed() => new HashSet<AreaObjectKey>();
        public IReadOnlySet<CellCoord>? KnownTraps(AreaChart chart) => null;
        public Func<string, IReadOnlySet<CellCoord>?>? Burning { get; set; }
        public IReadOnlySet<CellCoord>? Fires(AreaChart chart, string entity) => Burning?.Invoke(entity);
        public bool CritterDead(AreaObjectKey key) => false;
        public bool HeldByAi(string entity) => false;
        public Arcanum.Simulation.Party.FollowHold HoldOf(string entity) => Arcanum.Simulation.Party.FollowHold.None;
        public bool WalkGoesOn(string entity) => false;
        public GaitPace PaceOf(string entity) => GaitPace.Base;
        public Arcanum.Simulation.Combat.SkillTraining ProwlingTraining(string entity) => Arcanum.Simulation.Combat.SkillTraining.None;
        public AreaOccupancy WithAiMovers(AreaOccupancy occupancy) => occupancy;
        public IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>? Passages(string entity) => null;
        public bool StepDoors(string entity, AreaStepAssessment step) => true;
        public bool TrapSpottedOn(string entity, CellCoord cell) => false;
        public void AttachHome(GameSessionOwner session, string entity, int homeMap) { }
        public GameSessionOwner? Session => null;
        public AreaDoorHost? Doors => null;
        public AreaPortals? Portals => null;
        public AreaCompanionGroup? Group => null;
        public AreaConversationState? TalkState => null;
        public AreaPcOverlay Overlay => throw new InvalidOperationException("not asked");
        public Arcanum.Data.Characters.AiParameterTable? Parameters => null;
        public Func<string, (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers)?> NpcSheet => _ => null;
        public AreaScriptHooks Hooks { get; } = new(null!);
    }
}
