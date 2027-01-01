using Arcanum.Data.Characters;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Who keeps to the dark on its way (ledger LR9): the hero and a follower the AI host walks, while concealed and without prowling training. Invented rows, cells and light.</summary>
[TestClass]
public sealed class AreaDarkWay6995Tests
{
    private static readonly AreaChart Chart = new(0, 0, new(0, 0), "TEST");
    private static readonly CellCoord Start = AreaAiRouteTests.NpcCell;
    private static CellCoord East(int steps) => new(Start.X + steps, Start.Y);

    private sealed class Live(GameSessionOwner session) : IPcOccupancyLive
    {
        public int Lights;
        public SkillTraining Training;
        public GameSessionOwner? Session => session;
        public AreaGridSession? Grid => null;
        public int Map => AreaAiRouteTests.Map;
        public AreaObjectTargets? ObjectTargets() => null;
        public AreaAiHost? Ai => null;
        public AreaCompanionGroup? Companions => null;
        public AreaCombatHost? Combat => null;
        public Func<CellCoord, int> CellLights() { Lights++; return cell => cell == East(3) ? 200 : 30; }
        public SkillTraining ProwlingTraining(string entity) => Training;
    }

    private static void Toggle(GameSessionOwner session) => Assert.AreEqual(GameSessionDisposition.Changed, session.ToggleHeroConcealment(session.Version).Disposition);

    [TestMethod]
    public void A_hidden_follower_without_training_goes_round_the_light_on_every_kind_of_path()
    {
        Live? live = null;
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)), hero: () => new(30, 30), companion: true, led: true,
            adjust: (session, s) => { var overlay = new AreaPcOverlay(live = new(session)); return s with { Shared = s.Shared with { WayLight = walker => overlay.WayLight(Chart, walker) } }; });
        using var session = scene.Session;
        bool Through(AiPathKind kind) => scene.Host.PlanPath(scene.Npc, new AiPathRequest(kind, null, East(6), 1, false, false))!.Steps.Contains(East(3));
        var kinds = new[] { AiPathKind.ToTile, AiPathKind.Near, AiPathKind.Attack, AiPathKind.Escape };
        foreach (var kind in kinds) Assert.IsTrue(Through(kind), $"{kind}: not hidden");
        Assert.AreEqual(0, live!.Lights, "no light is read for it");
        Toggle(session);
        foreach (var kind in kinds) Assert.IsFalse(Through(kind), $"{kind}: round the light");
        var straight = new AiPathRequest(AiPathKind.Escape, null, East(6), 1, false, false) { Straight = true };
        foreach (var (rules, none) in new[] { (RuleMode.Original, true), (RuleMode.Steamwoven, false) })
        {
            session.SelectRules(rules);
            Assert.AreEqual(none, scene.Host.PlanPath(scene.Npc, straight) is null, $"{rules}: the straight line of an escape");
        }
        live.Training = SkillTraining.Apprentice;
        foreach (var kind in kinds) Assert.IsTrue(Through(kind), $"{kind}: trained");
        session.SelectRules(RuleMode.Original);
        Assert.IsNotNull(scene.Host.PlanPath(scene.Npc, straight));
        session.SelectRules(RuleMode.Steamwoven);
        live.Training = SkillTraining.None;
        Toggle(session);
        foreach (var kind in kinds) Assert.IsTrue(Through(kind), $"{kind}: no longer hidden");
    }

    [TestMethod]
    public void The_hero_goes_round_by_its_own_concealment_and_training()
    {
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)));
        using var session = scene.Session;
        var live = new Live(session) { Training = SkillTraining.Master };
        var overlay = new AreaPcOverlay(live);
        bool Round() => !RoutePlanner.Plan(new AreaRouteSource(scene.Steps!, Chart, light: () => overlay.WayLight(Chart, AiSchedulerRules.Pc)), Start, East(6)).Cells.Contains(East(3));
        Assert.IsFalse(Round(), "not hidden");
        Toggle(session);
        Assert.IsNotNull(overlay.WayLight(Chart, AiSchedulerRules.Pc));
        Assert.AreEqual(0, live.Lights, "an answer only looked at reads no light");
        Assert.IsTrue(Round());
        Assert.AreEqual(1, live.Lights, "one plan takes the light once");
        Assert.IsNull(overlay.WayLight(Chart, scene.Npc), "a critter that is not hidden");
        // The training asks for a level of the skill.
        Assert.AreEqual(GameSessionFailure.None, session.AddHeroEffect(session.Version, new(399, [new EffectChange(EffectAttributeKind.BasicSkill, (int)Skill.Prowling, EffectChangeOperator.Add, 4)]), EffectCause.Item).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetHeroSkillTraining(session.Version, Skill.Prowling, SkillTraining.Apprentice).Disposition);
        Assert.IsFalse(Round(), "trained");
    }

    [TestMethod]
    public void The_light_is_asked_at_the_world_cell_of_the_chart_s_cell()
    {
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)));
        using var session = scene.Session;
        Toggle(session);
        var chart = new AreaChart(5, 7, new(0, 0), "TEST");
        var light = new AreaPcOverlay(new Live(session)).WayLight(chart, AiSchedulerRules.Pc)!;
        Assert.AreEqual(200, light(chart.ToChart(new(East(3).X, East(3).Y))));
        Assert.AreEqual(30, light(East(3)));
    }
}
