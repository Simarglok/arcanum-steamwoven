using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Reaction;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>What the player gets of a talk: a window at a node, a line over the head, a greeting made without the script's words, or nothing.</summary>
public enum QuestHeardKind { Nothing, Window, Line, Greeting }

/// <summary>What the player got of a talk: the dialog script and its node or line; zeros for a greeting and for nothing.</summary>
public readonly record struct QuestHeard(QuestHeardKind Kind, int Script = 0, int Line = 0)
{
    public override string ToString() => Kind is QuestHeardKind.Window or QuestHeardKind.Line ? $"{Kind} {Script}:{Line}" : Kind.ToString();
}

/// <summary>
/// The dead, their spirits and their raise in a scenario: an NPC is killed, its spirit is called and it is raised by the hero's own casts (Conjure Spirit, Resurrect: the shared casting goal and cast host), and what a talk with it
/// brings is read as the player gets it. The set-ups of a stage of the story (a flag, a variable, the story state) are here too; <see cref="QuestActions.SetQuest"/> sets a quest.
/// </summary>
public static class QuestAfterDeath
{
    /// <summary>The spells by number.</summary>
    public const int ConjureSpirit = 56, Resurrect = 64;

    /// <summary>The frames a cast has to end, and then its work to show.</summary>
    private const int CastLimit = 1200, WorkLimit = 100;

    private const int MostCasts = 40;

    /// <summary>The life of the NPC <paramref name="entity"/>, wherever it came from.</summary>
    public static SessionLifeTarget LifeOf(this QuestWorld world, string entity) =>
        new AreaCombatHost(world.Inventory, session: () => world.Session).Critter(entity)?.Target ?? throw new InvalidOperationException("QUEST_NO_LIFE " + entity);

    /// <summary>
    /// A blow that kills the NPC, with its dying script: the killer (the script's triggerer) is the hero (<see cref="SessionSpellCaster.Hero"/>), an NPC by its entity, or nobody (a trap, a fall). False when it lives on.
    /// </summary>
    public static bool Slay(this QuestWorld world, string entity, string? killer)
    {
        world.Session.ApplyDamage(world.Session.Version, world.LifeOf(entity), new LifeDamage { HitPoints = 1_000_000 }, killer: killer);
        world.Frames(2);
        return world.Session.QueryNpcDead(entity);
    }

    /// <summary>The kill a script's action does (action 58, no killer), with the dying script. False when the NPC lives on.</summary>
    public static bool SlayByScript(this QuestWorld world, string entity)
    {
        world.Session.Kill(world.Session.Version, world.LifeOf(entity));
        world.Frames(2);
        return world.Session.QueryNpcDead(entity);
    }

    /// <summary>The hero casts Conjure Spirit on the body: null when the dead NPC can be spoken to now, else why not.</summary>
    public static string? CallSpirit(this QuestWorld world, string entity) =>
        world.CastOn(ConjureSpirit, entity, () => world.CanSpeak.SpokenWithDead(entity));

    /// <summary>The hero casts Resurrect on the body: null when the NPC lives and stands up, else why not (its flags or its raise script refuse it).</summary>
    public static string? Raise(this QuestWorld world, string entity)
    {
        if (world.CastOn(Resurrect, entity, () => !world.Session.QueryNpcDead(entity)) is { } why) return why;
        // It gets up by its own goal, so its steps go on until it can answer.
        var acted = world.NpcsAct;
        world.NpcsAct = true;
        var up = world.Speaker(entity) is not { } speaker || world.WaitUntil(() => world.CanSpeak.Forecast(speaker) == CanSpeakRules.Free, WorkLimit);
        world.NpcsAct = acted;
        return up ? null : "it stands, but cannot speak";
    }

    /// <summary>
    /// The hero's own cast on the NPC, whole and with its full fatigue, played to its end; null when <paramref name="worked"/> holds then, else what the cast host answered. The hero must be able to cast it (<see cref="MakeCaster"/>). A cast without a
    /// line of fire is tried from the next free cell beside the NPC, and one the NPC resisted is cast again, as a player does: no scenario may hang on that roll.
    /// </summary>
    public static string? CastOn(this QuestWorld world, int spell, string entity, Func<bool> worked)
    {
        world.UseSpells();
        var answer = "no cell beside the NPC";
        foreach (var beside in world.CellsBeside(entity))
        {
            if (!world.Actions.Place(beside)) continue;
            world.Frames(1);
            var blocked = false;
            for (var cast = 0; cast < MostCasts && !blocked; cast++)
            {
                world.Session.Heal(world.Session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
                var logged = world.SpellCaster.Log.Count;
                var started = world.HeroCast(spell, entity, SpellLocation.None);
                answer = started.Why ?? "not started";
                if (!started.Started) { blocked = answer.StartsWith(nameof(SpellCastAttemptOutcome.NoLineOfFire), StringComparison.Ordinal); if (blocked) break; return answer; }
                world.WaitUntil(() => !world.HeroCasting, CastLimit);
                if (world.WaitUntil(worked, WorkLimit)) { world.Frames(2); return null; }
                var log = world.SpellCaster.Log.Skip(logged).ToArray();
                answer = string.Join(" | ", log.Select(entry => $"{entry.Kind}:{entry.Value}"));
                if (!log.Any(entry => entry.Kind == SpellCastEventKind.Resisted)) return answer;
            }
            if (!blocked) return answer;
        }
        return answer;
    }

    private static IEnumerable<CellCoord> CellsBeside(this QuestWorld world, string entity)
    {
        // The body of a companion of another map or window lies where the party's record has it.
        var body = world.Session.QueryNpcDead(entity) ? AreaCompanionPlacement.StandingCell(world.Session, new(world.MapNumber), entity) : null;
        if ((body ?? world.CellOf(entity)) is not { } at) yield break;
        foreach (var reach in new[] { 2, 3, 1 })
            foreach (var (dx, dy) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
                yield return new(at.X + dx * reach, at.Y + dy * reach);
    }

    /// <summary>
    /// Set-up: the hero gets the willpower Resurrect asks for (18) and the intelligence for spells kept on the bar (12), bought with points as the sheet does; the points come from experience, so its level rises, to
    /// <paramref name="level"/> at least (a follower of a much higher level stays behind after its raise). The world is opened with a pre-made hero: the invented one has no experience rules.
    /// </summary>
    public static void MakeCaster(this QuestWorld world, int level = 1)
    {
        var session = world.Session;
        session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.Hero, 0);
        session.OpenHeroEditor();
        Buy(CharacterStat.Willpower, 18);
        Buy(CharacterStat.Intelligence, 12);
        session.CloseHeroEditor();
        for (var i = 0; i < 100 && session.QueryHeroExperience()!.Level < level; i++) Learn();
        if (session.QueryHeroExperience()!.Level < level) throw new InvalidOperationException("QUEST_CASTER level " + session.QueryHeroExperience()!.Level);

        void Learn() => session.AwardHeroExperience(session.Version, 2000 + (session.QueryHeroExperience()!.ToNextLevel ?? 0) * 4 / 3);
        void Buy(CharacterStat stat, int value)
        {
            while (session.QueryHeroStats()!.GetEffective(stat) < value)
            {
                for (var i = 0; i < 50 && session.QueryHeroExperience()!.UnspentPoints < 5; i++) Learn();
                if (session.SpendHeroPoint(session.Version, AdvancementTrack.Stat, (int)stat) is { Disposition: not GameSessionDisposition.Changed } refused) throw new InvalidOperationException($"QUEST_CASTER {stat} {refused.Failure}");
            }
        }
    }

    /// <summary>
    /// Set-up: the NPC joins by its own will: it passes the follow check with its real facts and is not forced, so it counts against the number the hero may lead. Null when it follows, else why it refuses.
    /// </summary>
    public static FollowConsent? JoinWillingly(this QuestWorld world, string entity)
    {
        var session = world.Session;
        // The facts are read of a follower: it is led for the moment of the reading.
        session.ForceJoinParty(session.Version, entity);
        var facts = world.Ai.RaisedFacts(entity)?.Hero ?? throw new InvalidOperationException("QUEST_JOIN_FACTS " + entity);
        session.LeaveParty(session.Version, entity, new PartyLeave(Force: true));
        var joined = session.JoinParty(session.Version, entity, facts, force: false);
        world.CompanionsChanged();
        return joined.Disposition == GameSessionDisposition.Changed ? null : joined.Consent ?? throw new InvalidOperationException($"QUEST_JOIN {entity} {joined.Failure}");
    }

    /// <summary>Set-up: the hero's alignment is the NPC's, so that it does not leave or stay behind for that.</summary>
    public static void AgreeWith(this QuestWorld world, string entity) => world.Session.ChangeHeroAlignment(world.Session.Version, world.Ai.AlignmentOf(entity) ?? 0);

    /// <summary>Set-up: the NPC likes the hero as one who was won over does (reaction 100), whatever it thinks of its race.</summary>
    public static void Befriend(this QuestWorld world, string entity)
    {
        if (world.Ai.RaisedFacts(entity)?.Reaction is not { } sides) throw new InvalidOperationException("QUEST_REACTION " + entity);
        if (world.Session.SetReaction(world.Session.Version, entity, sides.Npc, sides.Pc, 100).Disposition == GameSessionDisposition.Rejected) throw new InvalidOperationException("QUEST_REACTION " + entity);
    }

    /// <summary>
    /// Set-up: people of the shown map follow the hero by their own will until it may lead no more (<see cref="FollowConsent.LimitReached"/>); <paramref name="except"/> is not asked. Returns who joined; throws when the map has too few who would.
    /// </summary>
    public static IReadOnlyList<string> FillParty(this QuestWorld world, string except)
    {
        var joined = new List<string>();
        foreach (var npc in world.Ai.Scene.Npcs.Select(npc => npc.Entity).Where(npc => npc != except).ToArray())
        {
            if (world.Session.QueryCompanion(npc).LedByPc || world.Session.QueryNpcDead(npc) || world.CellOf(npc) is null || world.IsOff(npc)) continue;
            if (world.Ai.Find(npc) is null) continue;
            switch (world.JoinWillingly(npc))
            {
                case null: joined.Add(npc); break;
                case FollowConsent.LimitReached: return joined;
            }
        }
        if (joined.Count > 0 && joined.Count >= world.Session.QueryHeroPartySide()!.MaxFollowers) return joined;
        throw new InvalidOperationException($"QUEST_FILL_PARTY {joined.Count}");
    }

    /// <summary>Set-up: the follower leaves the hero.</summary>
    public static void SendAway(this QuestWorld world, string entity)
    {
        world.Session.LeaveParty(world.Session.Version, entity, new PartyLeave(Force: true));
        world.CompanionsChanged();
    }

    private static AreaSpeaker? Speaker(this QuestWorld world, string entity) => world.Talk.TalkerOf(entity, speaker => AreaConversationState.EntityId(speaker.Row), _ => true);

    /// <summary>Ends the open talk without a reply, if there is one.</summary>
    public static void EndTalk(this QuestWorld world)
    {
        if (world.Dialog.Open is { } open) world.Dialog.Flow.EndConversation(open, resume: false);
    }

    /// <summary>
    /// The hero talks to the NPC, alive, dead or called, and gets what its dialog point brings: a window, or the line it says itself (not one its script lets others say). The talk goal's arrival is asked for at once: the way there is the walk scenarios' matter. A talk still open is ended first; the window this one opens stays open (<see cref="QuestDialogLive.Open"/>).
    /// </summary>
    public static QuestHeard Ask(this QuestWorld world, string entity)
    {
        if (world.Speaker(entity) is not { } speaker) return default;
        world.EndTalk();
        var shown = world.Log.Events.Count;
        world.Dialog.Flow.VoiceStart = null;
        world.Dialog.Request(speaker);
        if (world.Dialog.Open is { } open) return new(QuestHeardKind.Window, world.Dialog.Flow.VoiceStart?.DialogScript ?? 0, open.CurrentNode.Value);
        if (world.SaidBy(entity, shown) is { } said) return said;
        return new(world.Dialog.Flow.VoiceStart?.Status == AreaConversationStartStatus.GenericGreeting ? QuestHeardKind.Greeting : QuestHeardKind.Nothing);
    }

    /// <summary>
    /// The hero gives the reply <paramref name="reply"/> in the open window of the NPC, and gets what follows: a window (the next node, or one the NPC's script opens after the talk), the line it says over its own head, or nothing. Null when the
    /// window has no such reply.
    /// </summary>
    public static QuestHeard? Answer(this QuestWorld world, string entity, int reply)
    {
        var script = world.Dialog.Flow.VoiceStart?.DialogScript ?? 0;
        var shown = world.Log.Events.Count;
        if (!world.Dialog.Choose(reply)) return null;
        world.DrainFloats();
        if (world.Dialog.Open is { } open) return new(QuestHeardKind.Window, world.Dialog.Flow.VoiceStart?.DialogScript ?? script, open.CurrentNode.Value);
        return world.SaidBy(entity, shown) ?? default;
    }

    // The first line the NPC itself said since the event `from`; a script may let others near it speak too.
    private static QuestHeard? SaidBy(this QuestWorld world, string entity, int from)
    {
        var who = world.ScriptOf(entity);
        var said = world.Log.Events.Skip(from).Select(logged => logged.Event).FirstOrDefault(logged => logged.Kind == "said" && logged.Subject == who);
        return said?.Detail.Split(':') is not [var script, var line] ? null : script == "0" ? new(QuestHeardKind.Greeting) : new(QuestHeardKind.Line, int.Parse(script), int.Parse(line));
    }

    /// <summary>
    /// Set-up: the NPC is woken as by its sector that loads again on another day: the script of its first heartbeat (point 10) runs once. A stage of the story shows some people in it; the heartbeat proper (point 19) runs by itself in the frames.
    /// </summary>
    public static void WakeUp(this QuestWorld world, string entity)
    {
        if (world.Known.Critter(entity) is { } row) world.Use.RunHeartbeat(row, ScrPoint.FirstHeartbeat, world.Session.Rules.Scripts);
        world.Frames(1);
    }

    /// <summary>Whether the NPC is switched off now: it is in the map's data, but not in play.</summary>
    public static bool IsOff(this QuestWorld world, string entity) => world.Use.IsSwitchedOff(new(world.MapNumber, entity)) == true;

    /// <summary>Set-up: the global flag <paramref name="flag"/>.</summary>
    public static void SetFlag(this QuestWorld world, int flag, bool value)
    {
        var flags = world.Session.Flags;
        flags.Write(new(new(Guid.NewGuid()), flags.Version, new(flag), value));
        if (world.Flag(flag) != value) throw new InvalidOperationException("QUEST_SET_FLAG " + flag);
    }

    /// <summary>Set-up: the global variable <paramref name="variable"/>.</summary>
    public static void SetVariable(this QuestWorld world, int variable, int value)
    {
        if (world.Session.SetGlobalVariable(world.Session.Version, variable, value).Disposition == GameSessionDisposition.Rejected) throw new InvalidOperationException("QUEST_SET_VARIABLE " + variable);
    }

    /// <summary>Set-up: the state of the story, which only rises.</summary>
    public static void RaiseStory(this QuestWorld world, int state)
    {
        if (world.Session.RaiseStoryState(world.Session.Version, state).Disposition == GameSessionDisposition.Rejected) throw new InvalidOperationException("QUEST_STORY " + state);
    }
}
