using System.Runtime.CompilerServices;
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Reaction;
using Arcanum.Simulation.Sound;

namespace Arcanum.World;

/// <summary>
/// ARC-AI-5567: the NPC's side of its reaction to the hero, the one read of the dialog, barter, the loyalty step, the wait timer and the AI host. The original has one
/// reaction function (0x4C0D00) that takes only the two objects and reads the NPC's facts itself: the base reaction (field 0x127,
/// 0x4C12D0), and for the race term (0x4C1500) the aloof flag (NPC flag 0x20000), the monstrous test (0x45F730) and the race (stat 27).
/// ARC-AI-5608: with them whether the hero is its mind controller (0x459040, mask 0x8000000), which the read (0x4C0D00) and the change (0x4C0DE0) both ask.
/// </summary>
public static class AreaReactionFacts
{
    private const uint AloofNpc = 0x20000;
    private const int RaceStat = 27;

    // A row never changes, and the loyalty step asks at every AI tick: its stored fields are read once.
    private static readonly ConditionalWeakTable<AreaObjectRecord, StrongBox<CombatFields?>> Stored = [];

    /// <summary>The facts from the NPC's stored <paramref name="fields"/> (what a spell or script wrote into its stats already laid over them), with the critter and NPC flags the
    /// session holds over the stored ones. Null when the fields are no NPC's, or its race or base is out of the rules' range.</summary>
    public static ReactionNpcFacts? Npc(GameSessionOwner session, string entity, CombatFields? fields)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (fields is not { Critter: { } critter, Npc: { } npc }) return null;
        var race = (CharacterRace)critter.BaseStats[RaceStat];
        var written = session.QueryObjectFlags(entity);
        var facts = new ReactionNpcFacts(npc.ReactionBase, race, (unchecked((uint)written.Npc(unchecked((int)npc.Flags))) & AloofNpc) != 0,
            SoundCueRules.IsMonstrous(unchecked((uint)written.Critter(unchecked((int)critter.Flags)))),
            MindControlledByPc: session.QueryMindController(entity, written.Spell(unchecked((int)fields.Object.SpellFlags))) == SessionSpellCaster.Hero);
        return ReactionRules.IsValid(facts) ? facts : null;
    }

    /// <summary><see cref="Npc(GameSessionOwner, string, CombatFields?)"/> of an NPC's map row; null when its fields do not read.</summary>
    public static ReactionNpcFacts? Npc(GameSessionOwner session, AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var stored = Stored.GetValue(row, static r => new(CombatFieldReader.Read(r).Fields)).Value;
        return Npc(session, AreaConversationState.EntityId(row), AreaWrittenCritterFields.Over(session, row, stored));
    }
}
