using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-MAGIC-5490 scenario (<c>DAT_ROOT</c>, the game folder): the installed Wall of Stone (17) and its piece's prototype between the hero with a lent bow and a living NPC of the town. One piece on the line is 20 on the
/// hero's check, two make it walk instead of shooting; the NPC's line reads the same; a broken piece covers on in Original only and the spell's end takes the cover away.
/// </summary>
[TestClass]
public sealed class QuestScenarioWallCoverRealDataTests
{
    private const int StoneSpell = 17, StoneFile = 4052;

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_wall_covers_from_the_heros_arrow_and_the_NPCs(RuleMode mode)
    {
        if (QuestScenarioHeroShotRealDataTests.Open(spells: true) is not { } opened) return;
        opened.World.UseRules(mode);
        var scene = Straight(opened) ?? throw new AssertFailedException("a living NPC with a free straight line of five cells");
        var (world, target, hero) = scene;
        var session = world.Session;
        var map = new SessionMapId(world.MapNumber);
        var at = QuestScenarioHeroShotRealDataTests.At(target.Row);
        LineOfFireTrace<Arcanum.Data.Area.AreaObjectRecord> Trace()
        {
            world.Frames(1);
            return LineOfFireRules.Trace(hero, 0, 0, at, world.LineOfFireNow()!, session.Rules.Combat);
        }
        bool NpcClear() => world.Ai.Reach(target.Entity, AiSchedulerRules.Pc).ClearLine;
        var clear = Trace();
        Assert.AreEqual((0, null), (clear.Cost, clear.Blocker), "the picked line is free");
        Assert.IsTrue(NpcClear());
        var straight = clear.Tiles.Where(cell => cell != at).ToArray();
        Console.WriteLine($"{mode} hero={hero} target={at} straight={string.Join(' ', straight)}");
        string Put(CellCoord cell) => session.CreateObject(session.Version, SessionCreatedKind.Scenery, StoneFile, map, cell, 0, 0, SessionCreatedObject.SummonedFlag).Object!.Entity;

        var one = Put(straight[0]);
        Assert.AreEqual(20, Trace().Cost);
        Assert.IsTrue(NpcClear(), "one piece leaves the NPC its shot");

        var two = Put(straight[1]);
        Assert.AreEqual(40, Trace().Cost);
        Assert.IsFalse(NpcClear(), "two pieces take the NPC's clear shot");
        var goal = world.AttackCritter(target)!;
        for (var frames = 0; frames < 400 && world.HeroAttack is not null && goal.Attacks == 0 && world.HeroCell == hero; frames++) world.Frames(1);
        Assert.AreEqual(0, goal.Attacks, "no shot through two pieces");
        Assert.AreNotEqual(hero, world.HeroCell, "the hero walks to the target instead");
        world.CancelAttack();
        world.WaitUntil(() => world.Actions.Runs.WalkRun is null, 200);
        QuestScenarioHeroShotRealDataTests.Stand(scene, hero);

        world.SpellCaster.ApplyScriptDamage(one, 1000, 0, unresistable: false);
        Assert.AreEqual(mode == RuleMode.Original ? 40 : 20, Trace().Cost, "the broken piece");
        session.DestroyCreatedObject(session.Version, one);
        session.DestroyCreatedObject(session.Version, two);
        Assert.AreEqual(0, Trace().Cost);

        // The spell itself: its pieces stand on the line until the run ends.
        var caster = world.SpellCaster;
        var run = session.StartSpellRun(session.Version, new(new(StoneSpell, caster.Facts(SessionSpellCaster.Hero)!, null, null, new((uint)straight[1].X, (uint)straight[1].Y)), Free: true),
            world.SpellRecords[StoneSpell].Run, caster.InvocationWorld(), session.SpellRolls).Creation!.Run!.Id;
        Assert.AreEqual(GameSessionDisposition.Changed, caster.Act(new(SessionSpellRunActionKind.Begin, run)).Disposition);
        world.Frames(2);
        var walled = Trace();
        Console.WriteLine($"{mode} wall pieces={string.Join(' ', session.QueryCreatedObjects(map).Select(o => o.Cell))} cost={walled.Cost}");
        Assert.IsTrue(walled is { Cost: >= 20, Blocker: null });
        Assert.AreEqual(GameSessionDisposition.Changed, caster.Act(new(SessionSpellRunActionKind.Interrupt, run)).Disposition);
        world.Frames(3);
        Assert.AreEqual(0, Trace().Cost, "the spell's end takes the cover away");
        Assert.IsTrue(NpcClear());

        // The shot comes last: it angers the NPC, which then leaves its cell.
        Put(straight[0]);
        var shot = QuestScenarioHeroShotRealDataTests.ShootOnce(scene)!;
        Assert.AreEqual(hero, world.HeroCell, "the hero shoots past one piece from where it stands");
        Assert.AreEqual(20, shot.Resolution!.Difficulty!.Cover);
    }

    // The hero five cells from a living NPC of the map along one axis, the line free both ways, so each cell between them is one edge step.
    private static QuestScenarioHeroShotRealDataTests.Scene? Straight(QuestScenarioHeroShotRealDataTests.Scene opened)
    {
        var world = opened.World;
        var profile = world.Session.Rules.Combat;
        foreach (var row in world.Area.Snapshot.Objects.Where(row => row.Type == 16 && row.WorldX is not null && row.WorldY is not null))
        {
            if (world.Combat.Target(world.Session, world.MapNumber, row.Key) is not { Dead: false, Follower: false, Build.Combat: not null } target || world.Session.QueryLife(target.Build.Combat!.Target).View?.Status.IsDead == true) continue;
            var at = QuestScenarioHeroShotRealDataTests.At(row);
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                CellCoord from = new(at.X + 5 * dx, at.Y + 5 * dy);
                var lines = world.LineOfFireNow()!;
                if (!lines.Contains(from) || LineOfFireRules.Trace(from, 0, 0, at, lines, profile) is not { Cost: 0, Blocker: null, LineFailed: false, Tiles.Count: 5 }
                    || LineOfFireRules.Trace(at, 0, 0, from, lines, profile) is not { Cost: 0, Blocker: null, Tiles.Count: 5 } || !world.Actions.Place(from)) continue;
                world.Frames(1);
                if (world.Ai.Tile(target.Entity) == at && world.Ai.Reach(target.Entity, AiSchedulerRules.Pc).ClearLine) return new(world, target, from);
            }
        }
        return null;
    }
}
