using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Magic;

namespace Arcanum.World;

/// <summary>
/// What the pointer is on once the screen pick (0x43D9F0) found a body by its pixels: the target test of the hover and of a plain press (0x4F28A0 over 0x4F2680 and 0x4F2D20, ledger R5830-1 to R5830-3, SU16). The screen pick does not
/// ask whether the body is drawn, so it also finds one that a spell hid; the target test refuses that body, unless it sleeps (a sleeper in a bed is hidden and stands for the bed).
/// </summary>
public static class AreaPointerPick
{
    // The object bit alone (Tgt_Object): what the hover and a plain press ask of an object.
    private static readonly SpellTargetArea AnyObject = new(0x4);

    /// <summary>
    /// The object the pointer names: <paramref name="found"/> when the target test passes it. Behind a refused body the original looks for no other picture: it takes the first object of the pointer's
    /// <paramref name="tile"/> that passes, else none (a press then goes to the tile). The hero is not taken there, as nowhere in this pick.
    /// </summary>
    /// <param name="found">The body the screen pick found. Null stays null: the tile's objects are not tried without a refused body (not built, ledger R5830-3).</param>
    /// <param name="map">The shown map's objects; null: nothing is known of the body, it stays.</param>
    /// <param name="passable">Whether the pick may name an object of the tile: one the view knows and does not see through.</param>
    [OriginalFunction(0x4F28A0, OriginalFunctionScope.Partial)]
    public static AreaObjectKey? Settle(AreaObjectKey? found, GameSessionOwner? session, AreaSpellCastMap? map, SpellLocation? tile, Func<AreaObjectKey, bool> passable)
    {
        ArgumentNullException.ThrowIfNull(passable);
        if (found is not { } body || session is null || map is null || map.IdOf(body) is not { } id || map.Object(id) is not { } candidate) return found;
        // What else the test refuses (destroyed, switched off) the view does not draw or pick.
        if ((Now(session, candidate).ObjectFlags & SpellTargetObject.DontDraw) == 0 || Passes(session, map, candidate)) return found;
        if (tile is not { } at) return null;
        foreach (var listed in map.ObjectsAt(at, SpellUiRules.PickTileTypes))
            if (listed.Type != SpellTargetObject.Pc && (listed.ObjectFlags & SpellUiRules.ClickThrough) == 0 && Passes(session, map, listed) && map.Row(listed.Id)?.Key is { } key && passable(key)) return key;
        return null;
    }

    /// <summary>Whether the area test (0x4F2D20) of a mask that asks only for an object passes <paramref name="candidate"/> with the flags it has now: not one that is destroyed, switched off or hidden (don't-draw) and awake.</summary>
    public static bool Passes(GameSessionOwner session, AreaSpellCastMap map, SpellTargetObject candidate)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(candidate);
        var now = Now(session, candidate);
        return SpellTargetRules.Test(new(AnyObject, Candidate: now, Target: now), map, session.Rules.Magic).Passes;
    }

    // The object with the flags the session wrote over its data's.
    private static SpellTargetObject Now(GameSessionOwner session, SpellTargetObject candidate)
    {
        var written = session.QueryObjectFlags(candidate.Id);
        return candidate with
        {
            ObjectFlags = unchecked((int)AreaObjectFlags.Of(session, candidate.Id, unchecked((uint)candidate.ObjectFlags))),
            CritterFlags = written.Critter(candidate.CritterFlags),
            CritterFlags2 = written.Critter2(candidate.CritterFlags2),
        };
    }
}
