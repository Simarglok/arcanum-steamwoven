using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// The merchant of the shop before a new game as a wearer (0x464D20, 0x466510, ledger R6767-1). No map is shown there, so there is no AI host to ask: its race, gender, life state, art, stats and carry weight come from the shop map's own rows and the shop's session.
/// </summary>
internal static class AreaShopWearer
{
    /// <summary>Gives the shop's inventory host what a release on a slot of the merchant's figure asks.</summary>
    /// <param name="world">The shop's event world over the same <paramref name="combat"/>, with its restock host and item scripts.</param>
    internal static void Describe(GameSessionOwner session, AreaInventoryHost inventory, AreaCombatHost combat, AreaEventWorld world)
    {
        inventory.NpcWielder = world.RestockWielder;
        inventory.NpcWearerFacts = (map, npc) => world.RestockWielder(map, npc)?.Wearer;
        inventory.NpcWearer = world.NpcWieldScripts;
        inventory.NpcSlotInsertCheck = npc => WeightCheck(session, combat, npc);
    }

    // The weight alone: what goes onto a slot needs no room in the grid. Null for an NPC without combat values.
    private static SessionInsertCheck? WeightCheck(GameSessionOwner session, AreaCombatHost combat, string npc)
    {
        if (combat.Build(session, npc).Combat is not { } raw) return null;
        var build = session.Levelled(raw);
        var state = session.QueryLife(build.Target).View?.Record.State ?? build.Loaded;
        return item => AreaNpcWeightTest.Fits(session, build, state, session.QueryHolderItems(npc) ?? [], item) ? SessionInsertVerdict.Accepted : SessionInsertVerdict.TooHeavy;
    }
}
