using Arcanum.Data.Scripts;

namespace Arcanum.Scripting.Scr;

/// <summary>
/// What a script reads of a null handle: a role or object variable that names nobody, as the attacker of damage or a death nobody dealt (ARC-SCRIPT-6335, ledger R6335-1 to R6335-4). The original tests for it nowhere in the
/// object getter (0x406CA0): the handle resolves to slot 0 of the object pool, which holds the first prototype the game loads, a wall. Only the answers an installed script asks for are here; the ledger lists the rest.
/// </summary>
internal static class ScrNullHandle
{
    /// <summary>The type field: a wall (R6309-2).</summary>
    internal const int ObjectType = 0;

    /// <summary>The name field of the installed prototype, file number 1020.</summary>
    internal const int Name = 400;

    /// <summary>A guard condition (0x4451B0) of a null handle: it holds and wields nothing, has no reputation, is named as the wall is, and its quest state is the game's, as any object's that is no PC (<paramref name="globalQuestHolds"/>).</summary>
    internal static bool Guard(int type, int first, Func<bool> globalQuestHolds) => type switch
    {
        ScrCatalogue.Condition.PcQuestState => globalQuestHolds(),
        ScrCatalogue.Condition.IsNamed => first == Name,
        ScrCatalogue.Condition.HasItemNamed or ScrCatalogue.Condition.IsWieldingItem or ScrCatalogue.Condition.HasReputation => false,
        _ => throw new ArgumentOutOfRangeException(nameof(type), "Not a guard condition."),
    };
}
