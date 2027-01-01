using Arcanum.Data.Combat;
using Arcanum.Data.Fixes;
using Arcanum.Data.Objects;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// The medallion of a pending mastery test in Tulla that its master gives again for a lost one (ledger R6942-7, Steamwoven only, <see cref="DataFixProfile.LostTestMedallionStaysLost"/>). The dialog fix lets the master hand it over
/// (<see cref="MasteryTestFix"/>); this says which item it is when he has none left: one of our own prototypes (<see cref="OwnPrototypes.FirstMedallion"/>).
/// </summary>
internal static class AreaMasteryMedallion
{
    /// <summary>The kind of the medallion named <paramref name="name"/> while a test is pending; null for any other item, without a pending test, in Original and when the prototype does not read.</summary>
    public static SessionItemKind? GivenAgain(GameSessionOwner session, int name, Func<int, CombatFields?>? prototypes)
    {
        var college = name - MasteryTestFix.FirstMedallion;
        if (college is < 0 or >= MasteryTestFix.Colleges || !session.Rules.Data.Applies(MasteryTestFix.LostRow)) return null;
        if (session.Flags.Read(new(new(Guid.NewGuid()), session.Flags.Version, new(MasteryTestFix.PendingFlag))).Value != true) return null;
        return prototypes?.Invoke(OwnPrototypes.FirstMedallion + college) is { Item: not null } fields
            ? new((SessionItemType)fields.Object.Type, OwnPrototypes.FirstMedallion + college, fields.Object.Name, fields.Object.Description) : null;
    }
}
