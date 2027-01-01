using System.Text.RegularExpressions;
using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-WORLD-5468: an NPC and a companion step with the strides of the ARTs their art id names and, for a dwarf or halfling body, 4 more frames a second (0x437990, 0x4305D0). Archives and ART are synthetic.
[TestClass]
public sealed class AreaBodyStrideTests
{
    private const uint HumanArt = 0x20000000, DwarfArt = 0x21000000, HalflingArt = 0x22000000, MonsterArt = 0xC1000000;
    private static readonly GaitTiming Human = GaitTiming.HumanFixed;

    // The human's own offsets a frame (walk 42, 22 and 60 a cycle of 10 on an axis and a diagonal are not whole a frame, so a cycle of one frame carries them).
    private static byte[] Art(int axisX, int axisY, int diagonal, int frames = 1, int fps = 17, int groups = 8) =>
        AreaBodyMoveTests.Art(frames, fps, 6, 2, groups, offset: group => group switch { 1 => (-axisX, axisY), 2 => (-diagonal, 0), _ => (0, 0) });

    // The files of a body by its art id, each read of one noted with the bytes asked for.
    private sealed class Files(Dictionary<string, byte[]?> held)
    {
        public List<(string Path, int Count)> Read { get; } = [];
        public AreaCritterArtFiles Arts => _arts ??= new((_, _) => "mon", held.ContainsKey, (path, count) => { Read.Add((path, count)); return held[path] is { } bytes ? bytes[..Math.Min(count, bytes.Length)] : null; });
        private AreaCritterArtFiles? _arts;
    }

    private static string PathOf(uint art, int animation, int weapon = 0, int shield = 0) =>
        AreaDataOwner.CritterArtPath(art | ((uint)animation << 6) | (uint)weapon | ((uint)shield << 19), (_, _) => "mon");

    private static Files Body(uint art, byte[] walk, byte[]? run = null, byte[]? sneak = null)
    {
        var held = new Dictionary<string, byte[]?> { [PathOf(art, 1)] = walk };
        if (run is not null) held[PathOf(art, 6)] = run;
        if (sneak is not null) held[PathOf(art, 3)] = sneak;
        return new(held);
    }

    private static GaitTiming Dwarf => Body(DwarfArt, Art(20, 10, 40)).Arts.Timing(DwarfArt, 0, 0)!;

    [TestMethod]
    public void AStepTakesTheStrideOfTheBodysArtAndTheBodysRate()
    {
        foreach (var (art, bonus, walkMs, runMs, sneakMs) in new[] { (HumanArt, 0, 58, 50, 100), (DwarfArt, 4, 47, 41, 71), (HalflingArt, 4, 47, 41, 71), (MonsterArt, 0, 58, 50, 100) })
        {
            var files = Body(art, Art(20, 10, 40), Art(80, 40, 160), Art(10, 5, 16));
            var timing = files.Arts.Timing(art, 0, 0)!;
            Assert.AreEqual(bonus, timing.RateBonus);
            Assert.AreEqual((walkMs, runMs, sneakMs), (timing.FrameMs(MovementGait.Walk), timing.FrameMs(MovementGait.Run), timing.FrameMs(MovementGait.Sneak)));
            Assert.AreEqual(new GaitStride(1, 17, 20, 10, 40), timing.Walk with { Frames = null });
            // Half a tile, two tiles and a quarter of one on an axis; half, two and a fifth on a diagonal, a cycle of one frame.
            Assert.AreEqual(StepDuration.Of(walkMs * 2, 1000), timing.For(MovementGait.Walk, NeighborDirection.XPlus));
            Assert.AreEqual(StepDuration.Of(walkMs * 2, 1000), timing.For(MovementGait.Walk, NeighborDirection.XPlusYPlus));
            Assert.AreEqual(StepDuration.Of(runMs, 2000), timing.For(MovementGait.Run, NeighborDirection.XPlus));
            Assert.AreEqual(StepDuration.Of(sneakMs * 4, 1000), timing.For(MovementGait.Sneak, NeighborDirection.XPlus));
            Assert.AreEqual(StepDuration.Of(sneakMs * 5, 1000), timing.For(MovementGait.Sneak, NeighborDirection.XPlusYPlus));
            Assert.AreEqual(Human.Vault, timing.Vault, "the window jump keeps the human's time");
            // Another facing, frame, palette, animation, weapon and shield of the id is the same body.
            Assert.AreSame(timing, files.Arts.Timing(art | (5u << 11) | (3u << 14) | (2u << 4) | (1u << 6) | 4u | (1u << 19), 0, 0), "asked at each step, built once");
            // The walk, run and stealth ARTs, each its header and then its frame table, never the pictures.
            Assert.AreEqual(6, files.Read.Distinct().Count());
            Assert.AreEqual(6, files.Read.Count, string.Join(", ", files.Read));
            Assert.IsTrue(files.Read.All(read => read.Count is ArtDecoder.HeaderBytes or ArtDecoder.HeaderBytes + 1024 + 8 * 28));
        }
    }

    // Ledger R5777-3, R5777-4: the jump's time is the body's own vault ART's whatever weapon it shows, by its header alone; a body that jumps no window asks for none.
    [TestMethod]
    public void AWindowJumpTakesTheTimeOfTheBodysOwnVaultArt()
    {
        Files With(uint art, byte[]? vault) => new(new() { [PathOf(art, 1)] = Art(20, 10, 40), [PathOf(art, AreaBodyMoveArt.Vault)] = vault });
        var files = With(HumanArt, AreaBodyMoveTests.Art(9, 8, 6, 2, action: 8));
        var own = files.Arts.Timing(HumanArt, 3, 1)!;
        Assert.AreEqual((StepDuration.Of(9, 8), StepDuration.Of(7, 8), 125), (own.Vault!.Value, own.VaultEntry!.Value, own.VaultFrameMs));
        Assert.AreEqual(1, files.Read.Count(read => read == (PathOf(HumanArt, AreaBodyMoveArt.Vault), ArtDecoder.HeaderBytes)));
        Assert.AreEqual((Human.Vault, Human.VaultEntry), (With(HumanArt, null).Arts.Timing(HumanArt, 0, 0)!.Vault, With(HumanArt, null).Arts.Timing(HumanArt, 0, 0)!.VaultEntry), "a vault that does not read");
        Assert.AreEqual(StepDuration.Of(7, 8), With(MonsterArt, AreaBodyMoveTests.Art(9, 8, 6, 2, action: 8)).Arts.Timing(MonsterArt, 0, 0)!.VaultEntry, "the monster species that jumps");
        const uint beast = MonsterArt + (1u << 23);
        var other = With(beast, AreaBodyMoveTests.Art(9, 8, 6, 2, action: 8));
        Assert.AreEqual(Human.VaultEntry, other.Arts.Timing(beast, 0, 0)!.VaultEntry);
        Assert.IsFalse(other.Read.Any(read => read.Path == PathOf(beast, AreaBodyMoveArt.Vault)));
    }

    [TestMethod]
    public void AMissingRunOrStealthArtIsTheWalkAndTheShownWeaponGivesTheStrides()
    {
        var plain = Body(HumanArt, Art(20, 10, 40)).Arts.Timing(HumanArt, 0, 0)!;
        Assert.AreEqual((plain.Walk, plain.Walk), (plain.Run, plain.Sneak));
        Assert.AreEqual(StepDuration.Of(100, 1000), plain.For(MovementGait.Run, NeighborDirection.XPlus), "the walk's stride at the run's rate");
        var files = new Files(new()
        {
            [PathOf(HumanArt, 1)] = Art(20, 10, 40), [PathOf(HumanArt, 6)] = Art(80, 40, 160), [PathOf(HumanArt, 1, 3)] = Art(16, 8, 32), [PathOf(HumanArt, 3, 3)] = Art(12, 6, 24), [PathOf(HumanArt, 3, 3, 1)] = Art(8, 4, 16),
            [PathOf(HumanArt, 1, 4)] = null,
        });
        (int, int, int) Strides(int weapon, int shield) => files.Arts.Timing(HumanArt, weapon, shield) is { } timing ? (timing.Walk.AxisDx, timing.Run.AxisDx, timing.Sneak.AxisDx) : default;
        Assert.AreEqual((16, 80, 12), Strides(3, 0), "the walk and the stealth walk keep the weapon, the run clears it");
        Assert.AreEqual((16, 80, 8), Strides(3, 1), "the walk clears the shield, the stealth walk keeps it");
        Assert.AreEqual((20, 80, 20), Strides(5, 0), "no walk with that weapon: the walk without it, and the stealth walk is the walk");
        Assert.AreEqual((20, 80, 20), Strides(4, 0), "an armed walk that does not read is no other");
        files = new(new() { [PathOf(HumanArt, 1)] = Art(20, 10, 40), [PathOf(HumanArt, 3)] = Art(10, 5, 20), [PathOf(HumanArt, 3, 3)] = Art(12, 6, 24) });
        Assert.AreEqual((20, 20, 12), Strides(3, 1), "no stealth walk with the shield: the one without it");
        Assert.AreEqual((20, 20, 10), Strides(5, 1), "none with the weapon: the bare one, not the walk");
    }

    [TestMethod]
    public void AnArtThatDoesNotReadOrHasNoStrideKeepsTheHumanTiming()
    {
        // No offsets at all, none on a diagonal, and one rotation for every facing.
        foreach (var walk in new[] { Art(0, 0, 0), Art(20, 10, 0), Art(20, 10, 40, groups: 1) })
        {
            var timing = Body(HumanArt, walk, Art(80, 40, 160)).Arts.Timing(HumanArt, 0, 0)!;
            Assert.AreEqual((Human.Walk, 80), (timing.Walk, timing.Run.AxisDx), "gait by gait");
            Assert.AreEqual(Human.For(MovementGait.Walk, NeighborDirection.XPlus), timing.For(MovementGait.Walk, NeighborDirection.XPlus));
        }
        var still = Body(HumanArt, Art(20, 10, 40), Art(0, 0, 0), Art(0, 0, 0)).Arts.Timing(HumanArt, 0, 0)!;
        Assert.AreEqual((20, Human.Run, Human.Sneak), (still.Walk.AxisDx, still.Run, still.Sneak));
        Assert.IsNull(new Files([]).Arts.Timing(DwarfArt, 0, 0), "no walk at all");
        Assert.IsNull(Body(DwarfArt, Art(20, 10, 40)[..(ArtDecoder.HeaderBytes + 1100)]).Arts.Timing(DwarfArt, 0, 0), "a file that ends in its frame table");
        Assert.IsNull(Body(HumanArt, Art(20, 10, 40)).Arts.Timing(6u << 28, 0, 0), "an item's art id is no body");
    }

    [TestMethod]
    public void AnNpcTheWindowLeftStepsWithItsOwnStrideAndTheWeaponItShows()
    {
        // The rat of the issue: a body whose stride is not the human's, walking when the window moves away from it.
        using var f = AreaAiHostRebindTests.Open(changeB: row => row with { EffectiveFields = [.. AreaAiHostRebindTests.NpcWith(row.Key, new(130, 10), (170, 40)).EffectiveFields.Select(field => field.Slot == 0 ? field with { Number = MonsterArt } : field)] });
        var files = new Files(new() { [PathOf(MonsterArt, 1)] = Art(20, 10, 40), [PathOf(MonsterArt, 6)] = Art(80, 40, 160), [PathOf(MonsterArt, 1, 1)] = Art(10, 5, 20) });
        AreaAiHost? host = null;
        AreaAiScene Own(AreaAiScene scene) => scene with
        {
            Shared = scene.Shared with { Timing = Human, BodyTiming = (id, own) => AreaNpcWornArt.Now(own, id, f.Session, _ => null) is { } art ? files.Arts.Timing(art, host!.ShownWeapon(id).Weapon, host.ShownWeapon(id).Shield) : null },
        };
        host = f.Build(Own(f.Scene(64, AreaStepSnapshot.Union([AreaAiHostRebindTests.Sector(1, 0), AreaAiHostRebindTests.Sector(2, 0)]), [new AreaAiNpc(f.B, f.RowB, new CellCoord(130, 10))])));
        host.RunStandpoints(f.B);
        host.Rebind(Own(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)])));
        Assert.AreEqual(new CellCoord(170, 40), host.Tile(f.B), "setup: the host still runs the NPC the window left");

        void Steps(int weapon, bool running)
        {
            var own = files.Arts.Timing(MonsterArt, weapon, 0)!; var gait = running ? MovementGait.Run : MovementGait.Walk;
            var at = host.Tile(f.B)!.Value;
            var ms = host.BeginStep(f.B, new CellCoord(at.X + 1, at.Y), running);
            var paced = Enumerable.Range(1, 30).Select(speed => own.Paced(new(speed))).First(p => p.FrameMs(gait) == host.Movers.Of(f.B)!.FrameMs);
            Assert.AreEqual(Ms(paced), ms, $"weapon {weapon} running {running}");
            Assert.AreNotEqual(Ms(Human.Paced(new(8))), Ms(own), "setup: not the human's");
            int Ms(GaitTiming timing) { var value = timing.For(gait, NeighborDirection.XPlus).Value; return (int)(value.Numerator * 1000 / value.Denominator); }
        }
        Steps(0, running: false);
        Steps(0, running: true);
        Assert.IsNotNull(host.EnterCombatMode(f.B));
        Assert.AreEqual((1, 0), host.ShownWeapon(f.B), "setup: bare hands in combat mode");
        Steps(1, running: false);
    }

    [TestMethod]
    public void TheAiHostsStepAsksTheBodyAndFallsBackToTheScenesTiming()
    {
        {
            var own = Dwarf;
            using var f = AreaAiHostRebindTests.Open();
            var asked = new List<string>();
            var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new(40, 10))]) with
            {
                Shared = AreaAiEmptyScene.Shared with { Timing = Human, BodyTiming = (id, _) => { asked.Add(id); return id == f.A ? own : null; } },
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
        }
    }

    [TestMethod]
    public void AGridSessionTakesTheBodysTimingWhenAStepIsAdmittedAndKeepsItForTheStepsDrawing()
    {
        {
            GaitTiming? body = null;
            var grid = new AreaGridSession(AreaAiHostRebindTests.Sector(0, 0), SimulationTime.At(0), chart: new AreaChart(0, 0, new(0, 0), "TEST"), start: new CellCoord(10, 10)) { Timing = Human, BodyTiming = () => body };
            body = Dwarf;
            Assert.AreSame(Human, grid.Timing, "nothing is asked before a step");
            grid.Advance(SimulationTime.At(2, 1000), [new InputBatch(SimulationTime.At(1, 1000), [MovementInput.Set(1, ActorIntent.Toward(NeighborDirection.XPlus))])]);
            Assert.AreSame(body, grid.Timing);
            Assert.AreEqual(body.For(MovementGait.Walk, NeighborDirection.XPlus), grid.State.Segment!.Assessment.Duration);
            Assert.AreEqual(47, grid.Timing!.FrameMs(grid.State.Segment.Assessment), 1e-9);
        }
    }

    [TestMethod]
    public void TheCompanionBodiesAndTheAiSceneAskTheirLiveSideForTheBodysTiming()
    {
        {
            var own = Dwarf;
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
            Assert.AreSame(own, shared.BodyTiming("npc", template.Speaker.Row));
            Assert.AreSame(Human, shared.Timing);
        }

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
        live.Lit = entity => entity == straight.Companion.Entity ? cell => cell == fire ? 200 : 30 : null;
        var dark = Follow(way).Plan!;
        Assert.AreEqual((RouteOutcome.Found, RouteMethod.LocalSearch), (dark.Outcome, dark.Method!.Value));
        Assert.IsFalse(dark.Cells.Contains(fire), "and one that keeps to the dark goes round a lit tile");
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
                    var bytes = archive.ReadEntry(entry); var metadata = ArtDecoder.Inspect(bytes, decoder);
                    if (metadata.Header.PhysicalGroupCount > 2) Assert.AreEqual(GaitStride.Of(metadata), GaitStride.Of(ArtDecoder.InspectFrameTable(archive.ReadEntryStart(entry, ArtDecoder.FrameTableEnd(metadata.Header)))), name + ": the stride of its first bytes is the whole file's");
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
    internal sealed class Live : ICompanionBodiesLive, IAiSceneLive
    {
        public GaitTiming? Timing { get; set; }
        public string? Asked { get; set; }
        public GaitTiming? TimingOf(string entity, AreaObjectRecord row) { Asked = entity; return Timing; }
        public GaitTiming? BodyTiming(string entity, AreaObjectRecord row) => Timing;
        public bool HumanTiming => true;
        public IReadOnlySet<AreaObjectKey> Removed() => new HashSet<AreaObjectKey>();
        public IReadOnlySet<CellCoord>? KnownTraps(AreaChart chart) => null;
        public Func<string, IReadOnlySet<CellCoord>?>? Burning { get; set; }
        public IReadOnlySet<CellCoord>? Fires(AreaChart chart, string entity) => Burning?.Invoke(entity);
        public Func<string, Func<CellCoord, int>?>? Lit { get; set; }
        public Func<CellCoord, int>? WayLight(AreaChart chart, string entity) => Lit?.Invoke(entity);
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
        public bool SlipsOn(string entity, CellCoord cell) => false;
        public void KnockDown(string entity) { }
        public bool Icy(CellCoord cell) => false;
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
