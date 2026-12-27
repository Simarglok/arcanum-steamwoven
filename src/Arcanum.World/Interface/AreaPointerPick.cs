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
    /// <summary>What the hover out of combat mode asks of an object: any (<c>Tgt_Object</c>, 0x5C7284).</summary>
    public const ulong HoverMask = 0x4;

    /// <summary>What a plain press, and the hover in combat mode, ask (0x551F80): any object but a wall. The bits that spare the followers and the dead are the pick's own (<see cref="AreaPickSparing"/>).</summary>
    public const ulong PressMask = HoverMask | 0x200UL << 32;

    /// <summary>
    /// The object the pointer names: <paramref name="found"/> when the target test passes it. Behind a refused body the original looks for no other picture: it takes the first object of the pointer's
    /// <paramref name="tile"/> that passes, else none (a press then goes to the tile). The hero is not taken there, as nowhere in this pick.
    /// </summary>
    /// <param name="found">The body the screen pick found. Null stays null: the tile's objects are not tried without a refused body (not built, ledger R5830-3).</param>
    /// <param name="map">The shown map's objects; null: nothing is known of the body, it stays.</param>
    /// <param name="mask">What the pointer asks of an object: <see cref="HoverMask"/> or <see cref="PressMask"/>.</param>
    /// <param name="passable">Whether the pick may name an object of the tile: one the view knows and does not see through.</param>
    [OriginalFunction(0x4F28A0, OriginalFunctionScope.Partial)]
    public static AreaObjectKey? Settle(AreaObjectKey? found, GameSessionOwner? session, AreaSpellCastMap? map, SpellLocation? tile, ulong mask, Func<AreaObjectKey, bool> passable)
    {
        ArgumentNullException.ThrowIfNull(passable);
        // Asked first, as nearly every body stands unhidden: a body its map data hides is not drawn and so never found, and what else the test refuses (destroyed, switched off) the view does not pick.
        if (found is not { } body || session is null || map?.IdOf(body) is not { } id || (AreaObjectFlags.Of(session, id, 0u) & SpellTargetObject.DontDraw) == 0) return found;
        if (map.Object(id) is not { } candidate || Passes(session, map, candidate, mask)) return found;
        if (tile is not { } at) return null;
        foreach (var listed in map.ObjectsAt(at, SpellUiRules.PickTileTypes))
            if (listed.Type != SpellTargetObject.Pc && (listed.ObjectFlags & SpellUiRules.ClickThrough) == 0 && Passes(session, map, listed, mask) && map.Row(listed.Id)?.Key is { } key && passable(key)) return key;
        return null;
    }

    /// <summary>Whether the area test (0x4F2D20) passes <paramref name="candidate"/> with the flags it has now for <paramref name="mask"/>: never one that is destroyed, switched off or hidden (don't-draw) and awake.</summary>
    public static bool Passes(GameSessionOwner session, AreaSpellCastMap map, SpellTargetObject candidate, ulong mask = HoverMask)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(candidate);
        var now = Now(session, candidate);
        return SpellTargetRules.Test(new(new(mask), Candidate: now, Target: now), map, session.Rules.Magic).Passes;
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
