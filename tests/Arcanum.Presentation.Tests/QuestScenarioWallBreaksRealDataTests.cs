using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-MAGIC-5489 scenario (<c>DAT_ROOT</c>, the game folder): the installed Wall of Stone (17) and Wall of Force (32) across the hero's way on the Crash Site, hit by the installed Fireflash (22) and dynamite (176)
/// at a tile. The stone takes the damage and dynamite breaks it, the force takes none; the hero's way through the broken pieces is free in Steamwoven only, also after a save and a load; the spell's end destroys every piece.
/// </summary>
[TestClass]
public sealed class QuestScenarioWallBreaksRealDataTests
{
    private const int Stone = 17, Force = 32, Fireflash = 22, Dynamite = 176;

    [TestMethod, TestCategory("RealData")]
    [DataRow(Stone, 4052, RuleMode.Original)]
    [DataRow(Stone, 4052, RuleMode.Steamwoven)]
    [DataRow(Force, 4050, RuleMode.Steamwoven)]
    public void Explosions_at_a_wall(int spell, int file, RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, new(92958, 82592));
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        world.UseRules(mode);
        var mapId = new SessionMapId(world.MapNumber);
        SessionCreatedObject[] Pieces() => [.. world.Session.QueryCreatedObjects(mapId).Where(o => o.Prototype == file)];
        SessionObjectState State(string piece) => world.Session.QueryObject(world.SpellCastMap.CreatedTarget!(piece)!.Object!);
        var (from, step) = QuestScenarioWallsBlockRealDataTests.OpenWay(world);
        CellCoord On(int n) => new(from.X + step.X * n, from.Y + step.Y * n);
        Assert.IsTrue(world.Actions.Place(from));
        world.Frames(1);
        bool Crosses(CellCoord goal)
        {
            Assert.AreEqual(HeroRequestOutcome.Done, world.Actions.Requests.Apply(new WalkRequest(world.Chart.ToChart(new(goal.X, goal.Y)), false)).Outcome);
            var seen = new HashSet<CellCoord>();
            for (var i = 0; i < 1200 && world.HeroCell != goal; i++) { world.Frames(1); seen.Add(world.HeroCell); }
            Assert.AreEqual(goal, world.HeroCell);
            world.WaitUntil(() => world.Actions.Runs.WalkRun is null, 200);
            return seen.Contains(On(4));
        }
        AreaObjectHit[] Blast(int record)
        {
            world.SpellCastMap.TakeObjectHits();
            Assert.AreEqual(SpellCastAttemptOutcome.Started, world.SpellCaster.CastAtTileWithoutCaster(record, new((uint)On(4).X, (uint)On(4).Y)).Outcome, $"record {record}");
            var hits = new List<AreaObjectHit>();
            for (var i = 0; i < 400; i++) { world.SpellCaster.ProcessEvents(); world.Frames(1); hits.AddRange(world.SpellCastMap.TakeObjectHits()); }
            return [.. hits.Where(hit => SessionCreatedObject.KindOf(hit.Id) == SessionCreatedKind.Scenery)];
        }

        var caster = world.SpellCaster;
        var started = world.Session.StartSpellRun(world.Session.Version, new(new(spell, caster.Facts(SessionSpellCaster.Hero)!, null, null, new((uint)On(4).X, (uint)On(4).Y)), Free: true),
            world.SpellRecords[spell].Run, caster.InvocationWorld(), world.Session.SpellRolls);
        var run = started.Creation!.Run!.Id;
        Assert.AreEqual(GameSessionDisposition.Changed, caster.Act(new(SessionSpellRunActionKind.Begin, run)).Disposition);
        world.Frames(2);
        var pieces = Pieces();
        Assert.IsTrue(pieces.Length >= 3 && pieces.Any(p => p.Cell == On(4)), "the wall stands across the way");
        var target = world.SpellCastMap.CreatedTarget!(pieces[0].Entity)!.Object!.Baseline;
        Console.WriteLine($"piece file {file} points {target.Points}+{target.Adjustment} invulnerable {target.Invulnerable} resistances {target.Resistances} magic {world.SpellCastMap.ObjectMagicResistance(pieces[0].Entity)} destroyed-art {target.HasDestroyedArt}");

        var flash = Blast(Fireflash);
        Console.WriteLine("fireflash " + string.Join(" ", flash.Select(h => $"{h.Id}:{h.Hit.Damage}:{h.Hit.Break}")));
        var blast = Blast(Dynamite);
        Console.WriteLine("dynamite " + string.Join(" ", blast.Select(h => $"{h.Id}:{h.Hit.Damage}:{h.Hit.Break}")));
        Assert.AreEqual(pieces.Length, Pieces().Length, "a break tells the spell nothing: its run still holds every piece");
        if (spell == Force)
        {
            Assert.IsTrue(pieces.All(p => State(p.Entity) is { Damage: 0, Condition: SessionObjectCondition.Whole }), "Wall of Force takes none");
            Assert.IsFalse(Crosses(On(8)));
        }
        else
        {
            Assert.IsTrue(flash.Length > 0 && flash.All(h => h.Hit is { Broken: false, Damage: > 0 and < 100 }), "Fireflash hurts it");
            Assert.IsTrue(pieces.All(p => world.Session.QueryObjectCondition(mapId, p.Entity, Arcanum.Simulation.Combat.DamageableObjectKind.Scenery) == SessionObjectCondition.Busted), "dynamite breaks the five pieces");
            var free = mode == RuleMode.Steamwoven;
            Assert.AreEqual(free, Crosses(On(8)), "the way through the wall");
            Crosses(from);
            world.SaveAndLoad();
            world.StartAi();
            world.Frames(5);
            Assert.AreEqual(pieces.Length, Pieces().Length);
            Assert.AreEqual(free, Crosses(On(8)), "and after a load");
            Assert.AreEqual(0, Blast(Dynamite).Length, "a broken piece takes nothing more");
        }
        Assert.AreEqual(GameSessionDisposition.Changed, world.SpellCaster.Act(new(SessionSpellRunActionKind.Interrupt, run)).Disposition);
        world.Frames(3);
        Assert.AreEqual(0, Pieces().Length, "the spell's end destroys the broken pieces too");
        Assert.IsTrue(Crosses(world.HeroCell == from ? On(8) : from), "the way is free");
    }
}
