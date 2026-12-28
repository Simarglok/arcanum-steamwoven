using System.Reflection;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.World.Tests.AreaRangeStepTests;

namespace Arcanum.World.Tests;

/// <summary>The hero's own range test at a refused step of a Shift approach (0x425840, ledger R6350): what stands between the hero and a target without a rule of its own.</summary>
[TestClass]
public sealed class HeroRangeStepTests
{
    // A stand-in for the live side: the members a test names answer, any other gives its type's default.
    public class Stand : DispatchProxy
    {
        internal Dictionary<string, Func<object?>> Answers { get; } = [];
        protected override object? Invoke(MethodInfo? method, object?[]? args) =>
            Answers.TryGetValue(method!.Name, out var answer) ? answer() : method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null;
        internal static T Of<T>(params (string Member, Func<object?> Answer)[] answers) where T : class
        {
            var made = Create<T, Stand>();
            foreach (var (member, answer) in answers) ((Stand)(object)made).Answers[member] = answer;
            return made;
        }
    }

    private static bool Clear(RuleMode rules, AreaRouteSource source, CellCoord? target = null, bool portal = false, bool? own = null)
    {
        var identity = new GlobalFlagIdentity(new WorldId(Guid.NewGuid()), new ModuleId(Guid.NewGuid()));
        using var session = GameSessionOwner.Create(new(ConversationSessionFixture.Clock, AreaStartingHero.NewGameFlags(identity, new OwnerEpoch(Guid.NewGuid()), null),
            new(new(1), Walker, NeighborDirection.XPlus), Rules: rules)).Owner!;
        var grid = new AreaGridSession(source.Snapshot, SimulationTime.At(0), StepDuration.Of(1), chart: source.Chart, start: Walker);
        var ports = Stand.Of<IHeroPorts>(("ObjectTarget", () => new AiHeroTarget(target ?? Ahead(2), Portal: portal)), ("UsableFromHere", () => own));
        return new HeroAdapter(Stand.Of<IHeroLive>(("get_Session", () => session), ("get_Grid", () => grid), ("get_Ports", () => ports), ("RouteSource", () => source))).StepTowardClear("target");
    }

    private static (bool Original, bool Steamwoven) Both(AreaRouteSource source, CellCoord? target = null, bool portal = false) =>
        (Clear(RuleMode.Original, source, target, portal), Clear(RuleMode.Steamwoven, source, target, portal));

    private static (CellCoord, int, AreaStepEdgeRule, bool)[] Edge(bool portal) => [(Walker, (int)Straight, AreaStepEdgeRule.Block, portal)];

    [TestMethod]
    public void A_wall_counts_beside_the_hero_as_two_tiles_away()
    {
        Assert.AreEqual((true, true), Both(Source()));
        Assert.AreEqual((false, false), Both(Source(Edge(portal: false))));
        Assert.AreEqual((true, true), Both(Source(), Ahead(1)));
        Assert.AreEqual((false, false), Both(Source(Edge(portal: false)), Ahead(1)), "the target on the neighbouring tile");
        Assert.AreEqual((true, true), Both(Source(Edge(portal: false)), Walker), "the target on the hero's own tile");
    }

    [TestMethod]
    public void A_thing_or_a_critter_between_does_not_count()
    {
        Assert.AreEqual((true, true), Both(Source(objects: [(Ahead(1), 5)])), "a barrel");
        Assert.AreEqual((true, true), Both(Source(objects: [(Ahead(1), AreaOccupancyRules.NpcType)])), "a critter");
        Assert.AreEqual((true, true), Both(Source(live: new([], [Ahead(1)]))), "a live actor");
    }

    [TestMethod]
    public void A_locked_door_between_counts_in_Steamwoven_only_and_the_door_that_is_the_target_in_neither()
    {
        Assert.AreEqual((true, false), Both(Source(Edge(portal: true))));
        Assert.AreEqual((true, false), Both(Source(Edge(portal: true)), Ahead(1)));
        Assert.AreEqual((true, true), Both(Source(Edge(portal: true)), Ahead(1), portal: true));
        Assert.AreEqual((true, false), Both(Source(Edge(portal: true)), portal: true), "another door before the door that is the target");
        Assert.AreEqual((true, true), Both(Source(Edge(portal: true), passage: Arcanum.Data.Traversal.AreaPortalPassage.Open)), "a door the hero opens");
    }

    [TestMethod]
    public void Blocked_terrain_under_the_target_counts_beside_the_hero_too()
    {
        Assert.AreEqual((false, false), Both(Source(blockedTile: Ahead(2))));
        Assert.AreEqual((false, false), Both(Source(blockedTile: Ahead(1)), Ahead(1)));
    }

    [TestMethod]
    public void A_target_with_its_own_rule_keeps_it()
    {
        Assert.IsTrue(Clear(RuleMode.Original, Source(Edge(portal: false)), own: true));
        Assert.IsFalse(Clear(RuleMode.Original, Source(), own: false));
    }
}
