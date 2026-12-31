using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Reaction;

namespace Arcanum.World;

/// <summary>
/// The can-open test of a follower's inventory (0x575080), asked by the row Inventory of the order menu (0x56B970 draws it, 0x56A9D0 runs it) and by the arrows of the exchange window (0x574FD0). The follower of the open
/// window passes at once; anybody else must pass the whole can-speak test at flag 0 (<see cref="AreaCanSpeak.DialogStart"/>), carry none of the critter flags 0x20000008 and not be summoned (spell flag 0x4000).
/// </summary>
public sealed class AreaFollowerOpening(AreaCanSpeak canSpeak, Func<AreaCombatHost?> combat)
{
    private const uint ClosedCritterFlags = 0x20000008, SummonedSpellFlag = 0x4000;

    /// <summary>
    /// The test as an act: the window opens or an arrow steps to the follower. As in the original the follower's runs that yield to a talk (a walk, a follow) end with it, also when a flag refuses afterwards.
    /// <paramref name="shown"/> is the follower whose window is open, null without one.
    /// </summary>
    [OriginalFunction(0x575080, OriginalFunctionScope.Partial)]
    public bool Open(GameSessionOwner session, AreaSpeaker follower, string? shown) => Passes(session, follower, shown, canSpeak.DialogStart);

    /// <summary>The same answer for a look, which ends no run: the pad's pages and, outside the Original setting, the drawn menu.</summary>
    public bool CanOpen(GameSessionOwner session, AreaSpeaker follower, string? shown) => Passes(session, follower, shown, canSpeak.Forecast);

    /// <summary>The answer for one drawing of the order menu (0x56B970): the original asks the test itself each time, so the follower stops
    /// (<see cref="Arcanum.Simulation.Party.CompanionOrderRuleProfile.OrderMenuDrawStopsFollower"/>); Steamwoven only looks.</summary>
    public bool Drawn(GameSessionOwner session, AreaSpeaker follower, string? shown) =>
        session.Rules.Orders.OrderMenuDrawStopsFollower ? Open(session, follower, shown) : CanOpen(session, follower, shown);

    /// <summary>The critter flags and the spell flags of a follower now: the session's writes over the stored fields.</summary>
    public (uint Critter, uint Spell) FlagWords(GameSessionOwner session, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        var fields = combat()?.Fields(entity);
        var written = session.QueryObjectFlags(entity);
        return (unchecked((uint)written.Critter(unchecked((int)(fields?.Critter?.Flags ?? 0)))),
            unchecked((uint)written.Spell(unchecked((int)(fields?.Object.SpellFlags ?? 0)))));
    }

    private bool Passes(GameSessionOwner session, AreaSpeaker follower, string? shown, Func<AreaSpeaker, int> test)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(follower);
        var entity = AreaConversationState.EntityId(follower.Row);
        if (entity == shown) return true;
        if (test(follower) != CanSpeakRules.Free) return false;
        var (critter, spell) = FlagWords(session, entity);
        return (critter & ClosedCritterFlags) == 0 && (spell & SummonedSpellFlag) == 0;
    }
}
