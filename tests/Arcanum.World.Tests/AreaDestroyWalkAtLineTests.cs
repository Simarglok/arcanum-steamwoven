using Arcanum.Data.Area;
using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4500 (ledger IAT40; exe 0x43CCA0 → 0x45E180 → 0x4639E0 → 0x467860 → 0x466E50): the inventory-on-destroy walk of an NPC with the shown map's use host answering. The party links go first, then per item (the list last item first) the item
/// leaves the list, its wield off (25, a worn place) and remove item (28) run at their lines and the item is dropped before the next is taken, so an item's scripts see the earlier ones already on the ground; the destroyed flag is last. On main every script was
/// planned on the state before anything moved and all the drops came after.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private const string FirstRelic = "walk-relic-a", SecondRelic = "walk-relic-b";
    private static readonly CellCoord WalkSpot = new(5, 5);

    // An NPC whose list holds two relics (flag 0x400000): A (name 7021) first with the given point 28 script, B (name 7022) last, so the walk takes B and then A.
    private static (GameSessionOwner Session, AreaItemScriptHost Items) NpcWithTwoRelics(ScriptContent content, int scriptOfA)
    {
        var session = HeroAt(HeroAlignmentStart);
        var npcRow = ItemRow(7, NpcType);
        var kindA = new SessionItemKind(SessionItemType.Generic, 5721, 7021, 35721);
        var kindB = new SessionItemKind(SessionItemType.Generic, 5722, 7022, 35722);
        var map = new AreaInventoryMap(1,
            new SessionMapInventorySeed([new SessionSeedHolder(ThrowNpc, SessionHolderKind.Npc, false, true, [], [FirstRelic, SecondRelic])],
                [new SessionSeedItem(FirstRelic, new SessionItemFacts(kindA, 5, 0, 0, null, [SessionScriptPoint.RemoveItem]) { Invulnerable = true }, null),
                 new SessionSeedItem(SecondRelic, new SessionItemFacts(kindB, 5, 0, 0, null, []) { Invulnerable = true }, null)]),
            new Dictionary<string, AreaObjectRecord> { [ThrowNpc] = npcRow, [FirstRelic] = ItemRow(8, GenericType, (SessionScriptPoint.RemoveItem, scriptOfA)), [SecondRelic] = ItemRow(9, GenericType) });
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [map], content, shownScripts: () => host);
        host = new AreaUseScriptHost(session, 1, [npcRow], [], content, World()) { ItemScripts = items };
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), map.Seed).Disposition);
        return (session, items);
    }

    private static bool Lies(GameSessionOwner session, string item) => session.QueryMapChange(new(1), MapChangeKey.ForEntity(item, GameSessionOwner.ItemDroppedProperty)) is not null;

    [TestMethod]
    public void A_destroyed_npc_s_item_runs_remove_item_after_the_items_walked_before_it_were_dropped()
    {
        WithContent(content =>
        {
            var (session, items) = NpcWithTwoRelics(content, 985);
            using var _ = session;
            Assert.IsNull(session.DestroyMapNpcRefusal(new(1), ThrowNpc, WalkSpot, items));
            var result = session.DestroyMapNpc(session.Version, new(1), ThrowNpc, WalkSpot, scripts: items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure), result.Failure.ToString());
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the first item's remove item saw the later one already off the list");
            Assert.IsTrue(Lies(session, FirstRelic) && Lies(session, SecondRelic), "both lie on the ground");
            Assert.AreEqual(1L, session.QueryMapChange(new(1), MapChangeKey.ForEntity(ThrowNpc, GameSessionOwner.ObjectDestroyedProperty)));
        });
    }

    [TestMethod]
    public void A_destroyed_companion_leaves_the_party_before_its_items_remove_item_scripts_run()
    {
        WithContent(content =>
        {
            var (session, items) = NpcWithTwoRelics(content, 986);
            using var _ = session;
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, ThrowNpc).Disposition);
            var result = session.DestroyMapNpc(session.Version, new(1), ThrowNpc, WalkSpot, scripts: items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure), result.Failure.ToString());
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the script saw the NPC out of the party");
            Assert.AreEqual(CompanionStanding.Free, session.QueryCompanion(ThrowNpc).Standing);
        });
    }

    [TestMethod]
    public void A_destroyed_npc_s_worn_item_runs_wield_off_then_remove_item_at_their_lines_before_it_is_dropped()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _, wearer) = NpcWieldingDagger(session, content, [(SessionScriptPoint.WieldOff, 961), (SessionScriptPoint.RemoveItem, 962)], invulnerable: true);
            session.NpcWearerScripts = _ => wearer;
            var result = session.DestroyMapNpc(session.Version, new(1), ThrowNpc, WalkSpot, scripts: items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure), result.Failure.ToString());
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "remove item read the alignment the wield-off run had applied");
            Assert.IsTrue(Lies(session, Grenade));
            Assert.IsTrue(session.QueryHolderItems(ThrowNpc)?.Any(held => held.Entity == Grenade) != true, "the item left the NPC's list");
        });
    }
}
