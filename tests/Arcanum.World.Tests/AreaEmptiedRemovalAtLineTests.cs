using System.Text;
using Arcanum.Data.Characters;
using Arcanum.Data.Messages;
using Arcanum.Data.Scripts;
using Arcanum.Data.Technology;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Technology;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4501 (ledger IAT41; exe 0x464830, 0x4658E0, 0x578EA0, 0x56E720): the remove-item run (28) of a gold pile or ammunition stack an operation empties and of an assembly's components, with the shown map's use host answering. Script 950 adjusts the hero's
/// alignment by -200 and then reads it, setting the flag when it reads 100: every effect group applies at its line and the pile, stack or component is deleted after it. On main the run was planned, the adjust collected with the overlay that stops the later read, and the
/// operation refused.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static AreaItemScriptHost ItemsHostFor(GameSessionOwner session, ScriptContent content)
    {
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
        host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
        return items;
    }

    private static void AssertEmptiedAtLine(GameSessionOwner session, AreaItemScriptHost items, int runs, GameSessionDisposition disposition, GameSessionFailure failure, int collected)
    {
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (disposition, failure), failure.ToString());
        Assert.AreEqual(HeroAlignmentStart - 200 * runs, session.QueryHeroStoredStat(19), "the adjust applied at its line");
        Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the read after the adjust saw the adjusted alignment");
        Assert.AreEqual(0, collected, "nothing was collected");
    }

    [TestMethod]
    public void A_whole_gold_pile_taken_from_the_hero_runs_remove_item_at_its_lines_before_the_pile_is_gone()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(500);
            var (items, _) = GoldNpcWith(session, content, 0, [(SessionScriptPoint.RemoveItem, 950)]);
            var taken = session.TakeHeroGold(session.Version, 500, items);
            AssertEmptiedAtLine(session, items, 1, taken.Disposition, taken.Failure, taken.Scripts.Sum(run => run.Run.Effects.States.Count));
            Assert.AreEqual(0, session.QueryGold());
        });
    }

    [TestMethod]
    public void A_whole_gold_pile_the_hero_drops_runs_remove_item_at_its_lines_before_the_new_pile_is_made()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(500);
            var (items, _) = GoldNpcWith(session, content, 0, [(SessionScriptPoint.RemoveItem, 950)]);
            var dropped = session.DropHeroGold(session.Version, 500, SessionHeroGrid.GoldKind, items);
            AssertEmptiedAtLine(session, items, 1, dropped.Disposition, dropped.Failure, dropped.Scripts.Sum(run => run.Run.Effects.States.Count));
            Assert.AreEqual(0, session.QueryGold());
            Assert.IsNotNull(dropped.Item, "the new pile lies on the tile");
        });
    }

    // The schematic window's invented data: two neutral parts (prototype 2120) make one product.
    private static readonly SessionItemKind SchematicPart = new(SessionItemType.Generic, 2120, 1, 2);
    private static readonly SessionItemKind SchematicProduct = new(SessionItemType.Generic, 2320, 5, 6);

    private static MesFile SchematicMes(string text) => MesFile.Parse(Encoding.Latin1.GetBytes(text)).File!;

    [TestMethod]
    public void An_assembly_runs_remove_item_of_each_component_at_its_lines_in_turn_before_the_products_are_made()
    {
        WithContent(content =>
        {
            var catalog = SchematicCatalog.Create(SchematicMes("{2000}{4}{2001}{5}{2002}{300}{2003}{2100}{2004}{2100}{2005}{2300}{2006}{1}\n"),
                SchematicMes("{0}{Missing}{1}{Expertise}{2}{Done}{3}{Hover}{4}{Widget}{5}{A widget.}"));
            Assert.AreEqual(TechnologyDataStatus.Read, catalog.Status, $"{catalog.Refusal}");
            var definition = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 8, 8, 8, 15, 8, 8, 8, 0, 0], 1, 5, 0,
                null, null, 385, [new(SchematicPart), new(SchematicPart)], Advancement: SessionHeroAdvancement.None with { TechDegrees = [2, 0, 0, 0, 0, 0, 0, 0] });
            var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, definition, 2352, 0, null, "synthetic");
            using var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), 1, load).Owner!;
            Assert.AreEqual(GameSessionDisposition.Changed, session.ChangeHeroAlignment(session.Version, HeroAlignmentStart).Disposition);
            session.AttachItemScripts(prototype => prototype == 2120 ? [new SessionPrototypeScript(SessionScriptPoint.RemoveItem, 950, 0, 0)] : null);
            var items = ItemsHostFor(session, content);
            session.StandingItemScripts = () => items;
            var facts = new Dictionary<int, (ComponentFacts, SessionItemKind)> { [2120] = (new(0, 3), SchematicPart), [2320] = (new(0, 3), SchematicProduct) };
            var result = session.AssembleSchematic(session.Version, catalog.Catalog!.Read(2000).Record!, _ => new SessionCraftFacts(0), prototype => facts[prototype].Item1, prototype => facts[prototype].Item2, _ => SessionInsertVerdict.Accepted);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure), result.Failure.ToString());
            Assert.AreEqual(HeroAlignmentStart - 400, session.QueryHeroStoredStat(19), "each component's 28 applied at its line, one after the other");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the second read saw what the first run applied");
            Assert.IsTrue(result.Consumed.All(session.IsItemDestroyed), "both components are deleted");
            Assert.AreEqual(1, result.Made.Count, "the product is made after them");
        });
    }
}
