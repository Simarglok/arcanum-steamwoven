using System.Collections.Frozen;
using Arcanum.Simulation;
using Arcanum.Simulation.Magic;

namespace Arcanum.Session;

/// <summary>
/// The spell flags that a follower and its leader share, as the original's join and removal write them (ledger XR7, XR10, TF3): Tempus Fugit, which a joiner copies from its leader and loses with it, and the mark
/// of a caster who has a familiar, which refuses him the spell until the familiar leaves him. Every leave of a follower comes to <see cref="Leave"/>, whoever leads it. The caller's revision covers the writes.
/// Only flags the session wrote are seen: a bit that only the map data stores is neither read nor cleared here.
/// </summary>
internal sealed class FollowerSpellFlags(ObjectFlagDomain flags)
{
    /// <summary>Tempus Fugit among the spell flags.</summary>
    internal const int TempusFugit = SessionSpellCaster.TempusFugitSpellFlag;

    // The prototype files of the creatures Familiar makes: its summon list belongs to no other spell.
    private static readonly FrozenSet<int> FamiliarFiles =
        SummonLists.EntriesOf(SummonLists.Familiar).Select(entry => entry.Prototype + SessionSpellCaster.PrototypeFileOffset).ToFrozenSet();

    private readonly ObjectFlagDomain _flags = flags;

    /// <summary>Whether a join under <paramref name="leader"/> copies Tempus Fugit: its written flags hold it, and the joiner is an object that can carry written flags.</summary>
    internal bool JoinCopiesTempusFugit(string follower, string leader = SessionSpellCaster.Hero) => ObjectFlagDomain.ObjectFlagEntity(follower)
        && (_flags.Flags.GetValueOrDefault(leader).Spell(0) & TempusFugit) != 0;

    /// <summary>Whether the copy would need an entry beyond the bound of critters with written flags.</summary>
    internal bool JoinOverflows(string follower, string leader = SessionSpellCaster.Hero) =>
        JoinCopiesTempusFugit(follower, leader) && !_flags.Flags.ContainsKey(follower) && _flags.Flags.Count >= ObjectFlagDomain.MaxObjectFlagCritters;

    /// <summary>The copy at the end of the join: a plain write, with no run and no count.</summary>
    internal void WriteTempusFugitOnJoin(string follower) =>
        _flags.PutObjectFlags(follower, _flags.Flags.GetValueOrDefault(follower).With(SessionObjectFlagField.Spell, TempusFugit, true));

    /// <summary>
    /// The first step of every removal from a leader (0x45E040): the leaver loses Tempus Fugit, and a familiar (NPC flag 0x8000) takes the mark 0x40000000 off the spell flags of <paramref name="leader"/>, who may then
    /// cast the spell again. It does not ask whether that leader has another familiar, and the leaver keeps its own flag. A wait, a death, a destroy and a join of one that has a leader are such removals; an unwait is not.
    /// </summary>
    [OriginalFunction(0x459EA0, OriginalFunctionScope.Partial)]
    internal void Leave(string follower, string leader)
    {
        ClearTempusFugit(follower);
        if (IsFamiliar(follower)) ClearFamiliarMark(leader);
    }

    /// <summary>The follower's half alone. The clear is a write over the data, so it leaves a cleared bit behind.</summary>
    internal void ClearTempusFugit(string follower)
    {
        if (!_flags.Flags.TryGetValue(follower, out var old) || (old.Spell(0) & TempusFugit) == 0) return;
        _flags.PutObjectFlags(follower, old.With(SessionObjectFlagField.Spell, TempusFugit, false));
    }

    /// <summary>
    /// Mends a save made while no leave took the mark off and the creature got no flag of its own: each creature of the spell gets its NPC flag, then a leader who holds the mark with no living familiar among
    /// <paramref name="followersOf"/> loses it. A save made since then stays as it is, but for a mark whose creature could not be made: that goes too.
    /// </summary>
    internal void MendFamiliars(IEnumerable<SessionCreatedObject> created, Func<string, IEnumerable<string>> followersOf, Func<string, bool> dead)
    {
        foreach (var made in created)
            if (made is { Kind: SessionCreatedKind.Critter, Summoner: not null } && FamiliarFiles.Contains(made.Prototype) && !IsFamiliar(made.Entity)
                && _flags.Flags.TryGetValue(made.Entity, out var old))
                _flags.PutObjectFlags(made.Entity, old.With(SessionObjectFlagField.Npc, SessionSpellCaster.FamiliarNpcFlag, true));
        foreach (var leader in _flags.Flags.Where(pair => (pair.Value.SpellSet & SessionSpellCaster.FamiliarSpellFlag) != 0).Select(pair => pair.Key).ToArray())
            if (!followersOf(leader).Any(follower => IsFamiliar(follower) && !dead(follower))) ClearFamiliarMark(leader);
    }

    private bool IsFamiliar(string critter) => (_flags.Flags.GetValueOrDefault(critter).NpcSet & SessionSpellCaster.FamiliarNpcFlag) != 0;

    // The mark is only ever set by the spell, so taking it off gives the data's value back and leaves no change behind.
    private void ClearFamiliarMark(string leader)
    {
        if (!_flags.Flags.TryGetValue(leader, out var old) || (old.SpellSet & SessionSpellCaster.FamiliarSpellFlag) == 0) return;
        var now = old.With(SessionObjectFlagField.Spell, SessionSpellCaster.FamiliarSpellFlag, false, dataHas: false);
        if (now.IsEmpty) _flags.DropObjectFlags(leader); else _flags.PutObjectFlags(leader, now);
    }
}
