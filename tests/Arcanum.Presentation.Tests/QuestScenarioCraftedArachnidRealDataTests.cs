using Arcanum.Data.Area;
using Arcanum.Data.Written;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario of data fix DF8 (<c>DAT_ROOT</c>, the game folder): the Medical Arachnid the hero makes from schematic 5040 is the working one. It is assembled in the bag from the schematic's components, thrown at a free tile,
/// becomes a critter that follows, and heals the hurt hero, in both rule modes. The page of the crafting window and of the gamepad names the item that is made. What stays out: the drawn window, flight and body.
/// </summary>
[TestClass]
public sealed class QuestScenarioCraftedArachnidRealDataTests
{
    private const int Schematic = 5040, Working = 15232, Paper = 14133, Critter = 28487;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_crafted_medical_arachnid_follows_and_heals_the_hero(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: Town, premade: "human-male");
        world.UseSpells();
        world.UseRules(mode);
        world.StartAi();
        var session = world.Session;
        var load = AreaSchematics.LoadData(world.Module);
        Assert.IsNotNull(load.Data, load.Detail);
        var data = load.Data;
        var record = data.Catalog.Read(Schematic).Record!;

        // The intelligence and the degrees its components ask for, bought with points as the sheet does.
        session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.Hero, 0);
        void Buy(AdvancementTrack track, int index)
        {
            for (var i = 0; i < 50 && session.QueryHeroExperience()!.UnspentPoints < 5; i++) session.AwardHeroExperience(session.Version, 2000 + (session.QueryHeroExperience()!.ToNextLevel ?? 0) * 4 / 3);
            var bought = session.SpendHeroPoint(session.Version, track, index);
            Assert.AreEqual(GameSessionDisposition.Changed, bought.Disposition, $"{track} {index}: {bought.Failure} {bought.Change?.Status}");
        }
        session.OpenHeroEditor();
        while (session.QueryHeroStats(new(0))!.Value.Snapshot!.GetEffective(CharacterStat.Intelligence) < 19) Buy(AdvancementTrack.Stat, (int)CharacterStat.Intelligence);
        foreach (var component in new[] { record.Component1, record.Component2 })
        {
            var facts = data.Facts(component.Prototypes[0])!.Value;
            while (session.QueryHeroTechnology()!.Value[facts.Discipline].Expertise < -facts.Complexity) Buy(AdvancementTrack.TechDiscipline, facts.Discipline);
        }
        session.CloseHeroEditor();

        // The paper is read from the bag, and the sheet both crafting pages draw names the working one as its product.
        var paper = session.CreateGroundItem(session.Version, new SessionItemKind(SessionItemType.Written, Paper, 0, 0), new SessionMapId(world.MapNumber), session.QueryActor().Cell, world.DropMap(), DropOwner.PcSide).Item!;
        Assert.IsTrue(AreaInventoryHost.Moved(world.Inventory.PickUp(session, paper)), "the paper is in the bag");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ReadWrittenItem(session.Version, paper, new((int)WrittenSubtype.Schematic, Schematic)).Disposition);
        var sheet = AreaSchematics.Book(session, data, _ => new SessionCraftFacts(0), AreaHoverIndex.TextProfile)!.Sheets.Single(page => page.Record == Schematic);
        Assert.AreEqual(Working, sheet.Product!.Prototype, "the page's product");

        foreach (var prototype in new[] { record.Component1.Prototypes[0], record.Component2.Prototypes[0] })
        {
            var created = session.CreateGroundItem(session.Version, data.Kind(prototype)!.Value, new SessionMapId(world.MapNumber), session.QueryActor().Cell, world.DropMap(), DropOwner.PcSide);
            Assert.IsNotNull(created.Item, $"component {prototype}: {created.Failure}");
            Assert.IsTrue(AreaInventoryHost.Moved(world.Inventory.PickUp(session, created.Item)), $"component {prototype} is in the bag");
        }
        var assembled = session.AssembleSchematic(session.Version, record, _ => new SessionCraftFacts(0), data.Facts, data.Kind, world.Inventory.InsertCheck, data.AmmoOf);
        Assert.AreEqual(GameSessionDisposition.Changed, assembled.Disposition, $"assembled: {assembled.Failure} {assembled.Plan?.Button}");
        var item = assembled.Made.Single();
        Assert.AreEqual(Working, session.QueryMadeItems().Single(made => made.Entity == item).Kind.Prototype, "the bag holds the working arachnid");

        // A free tile two cells away with a clear line, tried as the player would.
        var hero = world.HeroCell;
        var runs = world.ThrownItemRuns.Count;
        var tile = new[] { (2, 0), (0, 2), (-2, 0), (0, -2), (2, 2), (-2, -2) }.Select(d => new CellCoord(hero.X + d.Item1, hero.Y + d.Item2)).First(at =>
        {
            if (!world.Actions.Place(at)) return false;
            Assert.IsTrue(world.Actions.Place(hero), "the hero goes back");
            return true;
        });
        // A miss may scatter onto the thrower's own tile, where no script runs (GT53): the hero then picks the item up and throws again.
        AreaThrownItemRun? run = null;
        for (var seed = 1UL; seed <= 12 && run is null; seed++)
        {
            if (seed > 1) Assert.IsTrue(AreaInventoryHost.Moved(world.Inventory.PickUp(session, item)), $"the item that fell at the hero's feet is picked up before throw {seed}");
            var thrown = world.HeroThrows.Count;
            Assert.IsTrue(world.ThrowItem(item, tile, seed), $"throw {seed} started");
            for (var i = 0; i < 1500 && world.HeroThrows.Count == thrown; i++) world.Frames(1);
            for (var i = 0; i < 1500 && world.ProjectilesInFlight > 0; i++) world.Frames(1);
            run = world.ThrownItemRuns.Skip(runs).LastOrDefault(r => r.Item == item);
        }
        Assert.IsTrue(run is { Outcome: AreaThrownItemOutcome.Applied, Critter: not null, Followed: true }, $"the landing made a following critter ({run?.Outcome}: {run?.Detail}); hero {hero}, tile {tile}: {string.Join("; ", world.Log.Events.TakeLast(8).Select(e => e.Event))}");
        var arachnid = run!.Critter!;
        Assert.AreEqual(Critter, session.QueryCreatedObject(arachnid)?.Prototype);
        Assert.IsTrue(session.QueryCompanion(arachnid).LedByPc, "it follows the hero");

        // Hurt to one hit point, the hero is healed by its scrolls.
        var points = session.QueryHeroLife()!.Status.HitPoints;
        session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = points - 1 });
        Assert.AreEqual(1, session.QueryHeroLife()!.Status.HitPoints);
        for (var i = 0; i < 4000 && session.QueryHeroLife()!.Status.HitPoints < 20; i++) world.Frames(1);
        var healed = session.QueryHeroLife()!.Status.HitPoints;
        Assert.IsTrue(healed >= 20, $"a scroll heals the hero (hit points {healed} of {points})");
        Console.WriteLine($"crafted-arachnid mode={mode} item={item} critter={arachnid} hit-points=1->{healed}/{points}");
    }
}
