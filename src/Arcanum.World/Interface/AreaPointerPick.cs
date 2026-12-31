using Arcanum.Data.Area;
using Arcanum.Session;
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
    public const ulong PressMask = HoverMask | NotAWall;

    private const ulong NotAWall = 0x200UL << 32;

    /// <summary>
    /// The object the pointer names: <paramref name="found"/> when the target test passes it. With no picture under the pointer, and behind a refused body, the original looks for no other picture: it takes the first object of the
    /// pointer's <paramref name="tile"/> that passes, in the order of the tile's list (<see cref="AreaTileList"/>: what lies flat, then from the back), else none; a press then goes to the tile.
    /// </summary>
    /// <param name="found">The body the screen pick found; null for none, also under a roof's pixel, and for one that is not drawn at all.</param>
    /// <param name="map">The shown map's objects; null: nothing is known of the body or the tile, <paramref name="found"/> stays.</param>
    /// <param name="mask">What the pointer asks of an object: <see cref="HoverMask"/> or <see cref="PressMask"/>.</param>
    /// <param name="passable">Whether the pick may name an object of the tile: one the view knows and does not see through.</param>
    /// <param name="heroEnds">The pointer asks for the hero too (out of combat mode): he is an object of his tile there, a press on him does nothing (0x54ED30), and what the list holds after him is not reached. This pick names him nowhere, so
    /// it then answers none.</param>
    public static AreaObjectKey? Settle(AreaObjectKey? found, GameSessionOwner? session, AreaSpellCastMap? map, SpellLocation? tile, ulong mask, Func<AreaObjectKey, bool> passable, bool heroEnds = false)
    {
        ArgumentNullException.ThrowIfNull(passable);
        if (session is null || map is null) return found;
        if (found is { } body)
        {
            if (map.IdOf(body) is not { } id) return found;
            // Nearly every body stands unhidden and is no wall; what else the test refuses (destroyed, switched off) the view does not pick.
            var hidden = (AreaObjectFlags.Of(session, id, 0u) & SpellTargetObject.DontDraw) != 0;
            if (!hidden && (mask & NotAWall) == 0) return found;
            if (map.Object(id) is not { } candidate || !hidden && candidate.Type != AreaHoverIndex.WallType || Accepts(session, map, candidate, mask)) return found;
        }
        if (tile is not { } at) return null;
        foreach (var listed in map.ObjectsAt(at, SpellUiRules.PickTileTypes))
        {
            if (listed.Type == SpellTargetObject.Pc) { if (heroEnds) return null; continue; }
            if ((listed.ObjectFlags & SpellUiRules.ClickThrough) == 0 && Accepts(session, map, listed, mask) && map.KeyOf(listed.Id) is { } key && passable(key)) return key;
        }
        return null;
    }

    /// <summary>Whether the area test (0x4F2D20) passes <paramref name="candidate"/> with the flags it has now for <paramref name="mask"/>: never one that is destroyed, switched off or hidden (don't-draw) and awake.</summary>
    public static bool Accepts(GameSessionOwner session, AreaSpellCastMap map, SpellTargetObject candidate, ulong mask = HoverMask)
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
