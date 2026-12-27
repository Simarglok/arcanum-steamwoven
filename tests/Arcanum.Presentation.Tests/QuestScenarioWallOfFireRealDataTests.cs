using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-MAGIC-5780 scenario (<c>DAT_ROOT</c>, the game folder): the hero casts the installed Wall of Fire (21) at the tile of a living NPC of the Crash Site, and the piece on that tile burns it to death through the viewer's own
/// <see cref="AreaFireBurner"/>. The hero's kill log counts it once and the dead NPC's focus is the hero (the kit has no experience data: the award is pinned by <c>SessionSpellCasterExperienceTests</c>).
/// </summary>
[TestClass]
public sealed class QuestScenarioWallOfFireRealDataTests
{
    private const int WallOfFire = 21, PieceFile = 4051;

    [TestMethod, TestCategory("RealData")]
    public void The_heros_wall_of_fire_burns_an_npc_to_death_in_the_heros_name()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, new(92958, 82592));
        world.UseSpells();
        world.StartAi();
        world.Frames(3);
        var session = world.Session;
        var caster = world.SpellCaster;
        // An NPC that lives and is not led by the hero.
        var victim = world.Area.Snapshot.Objects.Where(row => row.Type == SpellTargetObject.Npc && row.WorldX is not null).Select(AreaConversationState.EntityId).First(entity => world.Ai.Tile(entity) is not null && caster.LifeTarget(entity) is { } life && session.QueryLife(life).View is { Status.IsDead: false }
            && world.SpellCastMap.Object(entity)?.PcLeader is null);
        var tile = world.Ai.Tile(victim)!.Value;
        var started = session.StartSpellRun(session.Version, new(new(WallOfFire, caster.Facts(SessionSpellCaster.Hero)!, null, null, new((uint)tile.X, (uint)tile.Y)), Free: true),
            world.SpellRecords[WallOfFire].Run, caster.InvocationWorld(), session.SpellRolls);
        Assert.AreEqual(GameSessionDisposition.Changed, caster.Act(new(SessionSpellRunActionKind.Begin, started.Creation!.Run!.Id)).Disposition);
        var piece = session.QueryCreatedObjects(new SessionMapId(world.MapNumber)).Single(made => made.Prototype == PieceFile && made.Cell == tile);
        Assert.AreEqual(SessionSpellCaster.Hero, piece.Summoner);

        var burner = new AreaFireBurner(session, () => caster, cell => world.Ai.CrittersOn(cell), owner => world.Ai.Tile(owner));
        bool Dead() => session.QueryLife(caster.LifeTarget(victim)!).View!.Status.IsDead;
        void Burn() => burner.Burn(piece.Cell, normal: false, doubled: false, piece.Entity, piece.Summoner);
        var kills = session.QueryHeroKillLog()!.Total;
        for (var burns = 0; burns < 2000 && !Dead(); burns++) Burn();
        Assert.IsTrue(Dead(), $"{victim} burnt to death: {burner.Burns} burns took {burner.HitPointsTaken}");
        Console.WriteLine($"victim {victim} burns {burner.Burns} hit points {burner.HitPointsTaken}");
        Assert.AreEqual(kills + 1, session.QueryHeroKillLog()!.Total, "the hero's kill");
        Assert.AreEqual(SessionCombatant.Hero, session.QueryDanger(victim).Focus);
        for (var more = 0; more < 5; more++) Burn();
        Assert.AreEqual(kills + 1, session.QueryHeroKillLog()!.Total, "the body counts once");
    }
}
