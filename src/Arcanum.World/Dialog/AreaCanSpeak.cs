using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Reaction;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-4308 (lifted from the viewer, ARC-UI-2030): the can-speak test of the original (0x4AD800) over the session's writes, asked by the viewer's talk start, its follower lines and its barter, and by the headless quest kit's
/// talk, so that no second copy of the facts exists. It holds delegates for what it reads (the session, the combat host, the AI host, the dead-speaker rule and the interrupt of a companion's goals), each answered when asked.
/// </summary>
public sealed class AreaCanSpeak(Func<GameSessionOwner?> session, Func<AreaCombatHost?> combat, Func<AreaAiHost?> ai, Func<AreaSpeaker, bool> dead, Action<AreaObjectKey>? interruptGoals = null)
{
    /// <summary>
    /// What the head of the test asks about a speaker now, from the session's writes over the stored fields: destroyed or off (object flags 0x3), stunned, paralysed or mute (critter flags 0x2060), asleep (0x1000), spell 58 in
    /// effect, stoned (spell flag 0x10000), dead (with the spoken-with-dead flag) and the spent fatigue (0x45D800). ARC-SCRIPT-4145: the life facts are read by identity, so a companion from another window of the shown map,
    /// which that map's rows do not list, is read too.
    /// </summary>
    public CanSpeakFacts Facts(GameSessionOwner owner, AreaSpeaker speaker, string entity)
    {
        var host = combat();
        var fields = host?.Fields(entity);
        var written = owner.QueryObjectFlags(entity);
        var critter = unchecked((uint)written.Critter(unchecked((int)(fields?.Critter?.Flags ?? 0))));
        var spell = unchecked((uint)written.Spell(unchecked((int)(fields?.Object.SpellFlags ?? 0))));
        var objectFlags = unchecked((uint)written.Object(unchecked((int)(fields?.Object.Flags ?? 0))));
        // ARC-WORLD-4665: one life evaluation per call serves the unconscious and the dead test (0x4AD800 asks 0x45D800 and 0x45D8D0).
        LifeEvaluations++;
        var life = host?.Build(owner, entity).Combat is { } built ? owner.QueryLife(built.Target).View?.Status : null;
        var unconscious = life?.IsUnconscious == true;
        // ARC-SCRIPT-4626: a created critter the session destroyed is no longer held, so no flag can say it.
        var gone = SessionCreatedObject.KindOf(entity) == SessionCreatedKind.Critter && owner.QueryCreatedObject(entity) is null;
        return new CanSpeakFacts(Destroyed: gone || (objectFlags & 0x3) != 0, StunnedParalysedOrMute: (critter & 0x2060) != 0, Asleep: (critter & 0x1000) != 0,
            Spell58: ai()?.UnderInfluence(entity, CanSpeakRules.MuteSpell) == true, Stoned: (spell & 0x10000) != 0,
            // ARC-WORLD-4665: 0x4AD800 asks the dead test 0x45D8D0 (maximum minus damage), so a maximum fallen under the damage with no death is dead too.
            Dead: dead(speaker) || life?.IsDead == true, SpokenWithDead: (spell & unchecked((uint)SessionSpellCaster.SpokenWithDeadSpellFlag)) != 0, Unconscious: unconscious);
    }

    /// <summary>ARC-WORLD-4665: how many life evaluations <see cref="Facts"/> made (one per call; tests).</summary>
    internal int LifeEvaluations { get; private set; }

    /// <summary>The test as a follower's line asks it (flag 1, the activity tests skipped): the head and the spent fatigue only.</summary>
    public bool FollowerFree(GameSessionOwner owner, AreaSpeaker speaker, string entity) =>
        CanSpeakRules.Test(Facts(owner, speaker, entity), skipsActivityTests: true, () => false, () => false, otherPartner: false) == CanSpeakRules.Free;

    /// <summary>
    /// The whole test at flag 0 as the dialog start 0x567460 asks it: the answer for the NPC <paramref name="speaker"/> toward the hero; 0 can speak. After the head the combat focus or flight of the NPC (danger state 1 or 2,
    /// 0x4AAB00) refuses with 2 (surrender does not), else the NPC's runs are interrupted at level 2 (0x424070, once, its end nodes as the AI host ends a run; a companion's follow goal is dropped with it) and a refused interrupt
    /// answers 3. The interrupt stays when a later refusal comes. The other-partner test (4) cannot fire with one player character.
    /// </summary>
    public int DialogStart(AreaSpeaker speaker)
    {
        if (session() is not { } owner) return CanSpeakRules.Free;
        var entity = AreaConversationState.EntityId(speaker.Row);
        var host = ai();
        return CanSpeakRules.Test(Facts(owner, speaker, entity), skipsActivityTests: false,
            () => host?.ReadDanger(entity) is DangerState.CombatFocus or DangerState.Flee,
            () => { if (host?.InterruptForTalk(entity) == false) return true; interruptGoals?.Invoke(speaker.Row.Key); return false; }, otherPartner: false);
    }

    /// <summary>ARC-DEV-304 (GT216): the spoken-with-dead spell flag (0x2000000) of an NPC now: the spells' writes over the stored fields' spell flags.</summary>
    public bool SpokenWithDead(string entity) =>
        session() is { } owner && (owner.QueryObjectFlags(entity).Spell(unchecked((int)(combat()?.Fields(entity)?.Object.SpellFlags ?? 0))) & SessionSpellCaster.SpokenWithDeadSpellFlag) != 0;

    /// <summary>ARC-COMBAT-005, ARC-AI-1320: a dead speaker without the spoken-with-dead flag: looted, not talked to; the talk goal runs only its dialog script for it.</summary>
    public bool SilentDead(AreaSpeaker speaker) => dead(speaker) && !CanSpeakRules.DeadMayTalk(SpokenWithDead(AreaConversationState.EntityId(speaker.Row)));
}
