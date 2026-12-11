using Arcanum.Data.Area;
using Arcanum.TerrainViewer.Core;
using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4442 (ledger IAT39): the removal run (remove item 28) of an item a script or a use destroys out of a holder's list, with the shown map's use host answering: every effect group applies at its line and the item is deleted after
/// it (the original's order, 0x43CCA0 → 0x466E00 → 0x467860). Script 950 adjusts the hero's alignment by -200 and then reads it, setting the flag when it reads 100: on main the run was planned, the adjust collected with the overlay that stops
/// the later read, and the destroy refused.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static readonly SessionItemKind SpentFood = new(SessionItemType.Food, 10073, 7013, 10073), SpentGeneric = new(SessionItemType.Generic, 10074, 7014, 10074);

    private static (AreaItemScriptHost Items, string Entity) HeroItemWith(GameSessionOwner session, ScriptContent content, SessionItemKind kind, int script)
    {
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
        host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
        session.AttachItemScripts(prototype => prototype == kind.Prototype ? [new SessionPrototypeScript(SessionScriptPoint.RemoveItem, script, 0, 0)] : null);
        var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
        Assert.IsNotNull(session.CreateMadeItem(new(entity, kind, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0))));
        return (items, entity);
    }

    private static void AssertRemovedAtLine(GameSessionOwner session, AreaItemScriptHost items, string entity, InventoryMutationResult result)
    {
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure), result.Failure.ToString());
        Assert.AreEqual(HeroAlignmentStart - 200, session.QueryHeroStoredStat(19), "the adjust applied at its line");
        Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the read after the adjust saw the adjusted alignment");
        Assert.IsTrue(session.IsItemDestroyed(entity), "the item is deleted after its remove-item script");
        Assert.AreEqual(0, result.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
    }

    [TestMethod]
    public void A_hero_s_used_up_item_runs_remove_item_at_its_lines_before_it_is_deleted()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, entity) = HeroItemWith(session, content, SpentFood, 950);
            AssertRemovedAtLine(session, items, entity, session.DestroyUsedItemWithLines(session.Version, entity, items));
        });
    }

    [TestMethod]
    public void A_script_s_destroy_item_named_runs_remove_item_at_its_lines_before_it_is_deleted()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, entity) = HeroItemWith(session, content, SpentGeneric, 950);
            AssertRemovedAtLine(session, items, entity, session.DestroyNamedItem(session.Version, null, SpentGeneric.Name, items));
        });
    }

    [TestMethod]
    public void A_transformed_item_runs_remove_item_at_its_lines_before_it_is_deleted()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, entity) = HeroItemWith(session, content, SpentGeneric, 950);
            AssertRemovedAtLine(session, items, entity, session.DestroyTransformedItem(session.Version, entity, items));
        });
    }

    [TestMethod]
    public void An_item_whose_remove_item_script_destroys_itself_is_deleted_once_and_the_run_ends()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, entity) = HeroItemWith(session, content, SpentGeneric, 980);
            var result = session.DestroyNamedItem(session.Version, null, SpentGeneric.Name, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure), result.Failure.ToString());
            Assert.IsTrue(session.IsItemDestroyed(entity));
        });
    }

    [TestMethod]
    public void An_npc_s_deleted_item_runs_remove_item_at_its_lines_before_it_is_deleted()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var npcRow = ItemRow(7, NpcType);
            var kind = new SessionItemKind(SessionItemType.Food, 2002, 3002, 32002);
            var map = new AreaInventoryMap(1,
                new SessionMapInventorySeed([new SessionSeedHolder(ThrowNpc, SessionHolderKind.Npc, false, true, [], [Grenade])],
                    [new SessionSeedItem(Grenade, new SessionItemFacts(kind, 5, 0, 0, null, [SessionScriptPoint.RemoveItem]), null)]),
                new Dictionary<string, AreaObjectRecord> { [ThrowNpc] = npcRow, [Grenade] = ItemRow(8, 5, (SessionScriptPoint.RemoveItem, 950)) });
            AreaUseScriptHost host = null!;
            var items = new AreaItemScriptHost(session, [map], content, shownScripts: () => host);
            host = new AreaUseScriptHost(session, 1, [npcRow], [], content, World()) { ItemScripts = items };
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), map.Seed).Disposition);
            AssertRemovedAtLine(session, items, Grenade, session.RemoveItemFromNpc(session.Version, ThrowNpc, Grenade, items));
        });
    }
}
