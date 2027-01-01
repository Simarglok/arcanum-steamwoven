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
    /// What the head of the test asks about a speaker now, from the session's writes over the stored fields: destroyed or off (object flags 0x3; a script's toggle of an NPC the map data stores on is a record of its own), stunned, paralysed or mute (critter flags 0x2060), asleep (0x1000), spell 58 in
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
        return new CanSpeakFacts(Destroyed: Destroyed(owner, entity) || SwitchedOff(owner, entity) || (objectFlags & 0x3) != 0, StunnedParalysedOrMute: (critter & 0x2060) != 0, Asleep: (critter & 0x1000) != 0,
            Spell58: ai()?.UnderInfluence(entity, CanSpeakRules.MuteSpell) == true, Stoned: (spell & 0x10000) != 0,
            // ARC-WORLD-4665: 0x4AD800 asks the dead test 0x45D8D0 (maximum minus damage), so a maximum fallen under the damage with no death is dead too.
            Dead: dead(speaker) || life?.IsDead == true, SpokenWithDead: (spell & unchecked((uint)SessionSpellCaster.SpokenWithDeadSpellFlag)) != 0, Unconscious: unconscious);
    }

    /// <summary>ARC-WORLD-4665: how many life evaluations <see cref="Facts"/> made (one per call; tests).</summary>
    internal int LifeEvaluations { get; private set; }

    /// <summary>
    /// Whether <paramref name="speaker"/> can say a line to <paramref name="listener"/> (an entity id, <c>"pc"</c> for the hero, null for nobody). With <paramref name="refusesFightOrFlee"/> the whole test at flag 0, which ends
    /// the speaker's low runs as <see cref="DialogStart"/> does; else the test at flag 1, the activity tests skipped: the head, the spent fatigue and the partner.
    /// </summary>
    public bool LineFree(GameSessionOwner owner, AreaSpeaker speaker, string? listener, bool refusesFightOrFlee)
    {
        ArgumentNullException.ThrowIfNull(owner); ArgumentNullException.ThrowIfNull(speaker);
        if (refusesFightOrFlee) return Whole(speaker, listener, endsRuns: true) == CanSpeakRules.Free;
        var entity = AreaConversationState.EntityId(speaker.Row);
        return CanSpeakRules.Test(Facts(owner, speaker, entity), skipsActivityTests: true, () => false, () => false, TalksToAnother(entity, listener)) == CanSpeakRules.Free;
    }

    // The partner test (0x4C1110 of the speaker, answer 4): it talks to the hero in the open window and the line is for another or for nobody. A bubble left over after the talk is no talk, nor is a window whose end was asked for.
    private bool TalksToAnother(string entity, string? listener) => listener != AiSchedulerRules.Pc && ai()?.TalksToHero(entity) == true;

    /// <summary>
    /// The whole test at flag 0 as the dialog start 0x567460 asks it: the answer for the NPC <paramref name="speaker"/> toward the hero; 0 can speak. After the head the combat focus or flight of the NPC (danger state 1 or 2,
    /// 0x4AAB00) refuses with 2 (surrender does not), else the NPC's runs are interrupted at level 2 (0x424070, once, its end nodes as the AI host ends a run; a companion's follow goal is dropped with it) and a refused interrupt
    /// answers 3. The interrupt stays when a later refusal comes. The partner test (4) cannot fire: the talk is for the hero, the only partner an NPC can have.
    /// </summary>
    public int DialogStart(AreaSpeaker speaker) => Whole(speaker, AiSchedulerRules.Pc, endsRuns: true);

    /// <summary>The answer <see cref="DialogStart"/> would give now, which ends no run and changes nothing: for a look that is no act.</summary>
    public int Forecast(AreaSpeaker speaker) => Whole(speaker, AiSchedulerRules.Pc, endsRuns: false);

    private int Whole(AreaSpeaker speaker, string? listener, bool endsRuns)
    {
        if (session() is not { } owner) return CanSpeakRules.Free;
        var entity = AreaConversationState.EntityId(speaker.Row);
        var host = ai();
        return CanSpeakRules.Test(Facts(owner, speaker, entity), skipsActivityTests: false,
            () => host?.ReadDanger(entity) is DangerState.CombatFocus or DangerState.Flee,
            () => { if (!endsRuns) return host?.RefusesTalkInterrupt(entity) == true; if (host?.InterruptForTalk(entity) == false) return true; interruptGoals?.Invoke(speaker.Row.Key); return false; }, TalksToAnother(entity, listener));
    }

    /// <summary>
    /// The head of the test alone, which ends no run: whether the speaker still can speak at all (not dead, gone, stunned, asleep or unconscious). Asked at the opening of a talk with the hero whose whole test was passed before,
    /// so there is no other partner. An NPC switched off since then does not refuse: the original opened the window when the script asked, and the off flag closes none (ledger R6948-2, R6960-2); the next reply is refused.
    /// </summary>
    public bool StillAble(AreaSpeaker speaker) =>
        session() is not { } owner || CanSpeakRules.Test(Facts(owner, speaker, AreaConversationState.EntityId(speaker.Row)) with { Destroyed = Destroyed(speaker) }, skipsActivityTests: true, () => false, () => false, otherPartner: false) == CanSpeakRules.Free;

    /// <summary>Whether <paramref name="speaker"/> was destroyed (object flag 0x1), whoever did it; one that is dead or switched off was not.</summary>
    public bool Destroyed(AreaSpeaker speaker) => session() is { } owner && Destroyed(owner, AreaConversationState.EntityId(speaker.Row));

    // No written flag says it: a placed NPC's destroy is a record of its own, found by identity whatever map is named, and a created critter is no longer held.
    private static bool Destroyed(GameSessionOwner owner, string entity) => AreaUseScriptHost.Destroyed(owner, owner.QueryActor().Map.RuntimeMap, entity);
    private static bool SwitchedOff(GameSessionOwner owner, string entity) => AreaUseScriptHost.SwitchedOff(owner, owner.QueryActor().Map.RuntimeMap, entity);

    /// <summary>Whether the hero is dead: no talk waits for that to pass, as it does for an unconscious hero.</summary>
    public bool HeroDead => session()?.QueryHeroLife()?.Status.IsDead == true;

    /// <summary>Whether a script's talk the start refused is forgotten at once, as the original does (<see cref="Arcanum.Scripting.Dialog.DialogRuleProfile.RefusedScriptTalkIsLost"/>); so without a session.</summary>
    public bool RefusedScriptTalkIsLost => session()?.Rules.Dialog.RefusedScriptTalkIsLost ?? true;

    /// <summary>Whether a word a reply hands <paramref name="entity"/>, who cannot take it now, waits for them: a living follower of the hero, where the rules keep it (<see cref="Arcanum.Scripting.Scr.ScrRuleProfile.FarCompanionMissesHisWord"/> off). Anybody else loses it.</summary>
    public bool KeepsHandedWord(string entity) =>
        session() is { } owner && !owner.Rules.Scripts.FarCompanionMissesHisWord && owner.QueryParty().Followers.Any(follower => follower.Entity == entity);

    /// <summary>The world milliseconds a waiting talk's age is counted in (the AI host's clock, which stops with the frames); 0 without a host.</summary>
    public long WorldMs => ai()?.NowMs ?? 0;

    /// <summary>Whether the hero is as near to the NPC as its heartbeat needs (30 tiles, 0x4AD420): beyond it the NPC's script would not ask for the talk any more.</summary>
    public bool HeartbeatNear(string entity) => ai() is not { } host || AiSchedulerRules.IsNear(dead: false, inRound: false, host.DistanceToPc(entity));

    /// <summary>ARC-DEV-304 (GT216): the spoken-with-dead spell flag (0x2000000) of an NPC now: the spells' writes over the stored fields' spell flags.</summary>
    public bool SpokenWithDead(string entity) =>
        session() is { } owner && (owner.QueryObjectFlags(entity).Spell(unchecked((int)(combat()?.Fields(entity)?.Object.SpellFlags ?? 0))) & SessionSpellCaster.SpokenWithDeadSpellFlag) != 0;

    /// <summary>ARC-COMBAT-005, ARC-AI-1320: a dead speaker without the spoken-with-dead flag: looted, not talked to; the talk goal runs only its dialog script for it.</summary>
    public bool SilentDead(AreaSpeaker speaker) => dead(speaker) && !CanSpeakRules.DeadMayTalk(SpokenWithDead(AreaConversationState.EntityId(speaker.Row)));
}
