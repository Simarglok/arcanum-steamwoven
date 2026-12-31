using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Skills;

namespace Arcanum.World;

/// <summary>What a pick-pocket start found (ARC-SKILLS-010): the rule's answer (null when the viewer cannot answer it) and a detail
/// (identifiers and statuses only).</summary>
public sealed record AreaPickPocketStart(PickPocketOpen? Open, string Detail)
{
    /// <summary>Why the hero does not see the critter; perceived when he does or it was not asked.</summary>
    public AwarenessReason Sight { get; init; }
}

/// <summary>How a noticed failure's consequences went (PP7): where they stopped, the victim's catching-thief run (null without a script
/// at point 11) and whether the attack event ran.</summary>
public sealed record AreaPickPocketCaught(PickPocketCaughtStop? Stop, AreaScriptedUse? Script, bool AttackEvent, string Detail);

/// <summary>
/// ARC-SKILLS-010: the AREA viewer's facts for the pick-pocket skill (contract docs/world/pick-pocket-runtime.md). The start reads the
/// target's critter fields (the "no pickpocket" and mechanical flags, the stoned spell flag), its life and the hero's sight of it through
/// the map's AI host (<see cref="AreaAiHost.SeeToward"/>); the victim's facts for the session's attempt come from the same host's critter
/// view (perception, alignment, state, awareness of the hero). Godot-free; it holds no state.
/// </summary>
public static class AreaPickPocket
{
    /// <summary>The hero's id in the AI host's world.</summary>
    public const string Pc = AiSchedulerRules.Pc;

    /// <summary>ARC-DEV-304 (GT115): the status of the loot click a pick-pocket start on a dead target sends. The click goes through the click rules, so a body that carries the
    /// spoken-with-dead spell flag resolves to the talk (goal 21) and not the loot (goal 81); the line names the goal the click resolved to.</summary>
    public static string LootStatus(string name, HeroRequestResult click)
    {
        ArgumentNullException.ThrowIfNull(click);
        if (click.Outcome != HeroRequestOutcome.Done) return click.Click == Arcanum.Simulation.Goals.HeroClickGoal.Talk ? $"{name}: the talk order was refused" : $"{name}: the loot order was refused";
        return click.Click == Arcanum.Simulation.Goals.HeroClickGoal.Talk ? $"{name}: walking to talk, goal 21 started" : $"{name}: walking to loot, goal 81 started";
    }

    /// <summary>
    /// The start on <paramref name="npc"/> (0x57A320 through <see cref="PickPocketRules.Open"/>): null when the critter's fields do not read
    /// or the AI host does not know it (then nothing opens). The hero's sight is taken turned toward the target.
    /// </summary>
    public static AreaPickPocketStart Start(GameSessionOwner session, AreaAiHost ai, CombatFields? fields, string npc)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(ai);
        ArgumentNullException.ThrowIfNull(npc);
        if (fields is not { Critter: { } critter, Object: { } obj }) return new(null, "the critter's fields do not read");
        if (ai.Find(npc) is not { } target) return new(null, "the AI host does not know the critter");
        var heroDead = session.QueryHeroLife()?.Status.IsDead ?? true;
        var sight = ai.SeeToward(Pc, npc);
        // The flags as they are now, with what a spell or a summoning wrote.
        var written = session.QueryObjectFlags(npc);
        var facts = new PickPocketOpenFacts(heroDead, npc == Pc, ai.Stoned(npc),
            (written.Critter2(unchecked((int)critter.Flags2)) & PickPocketRules.NoPickpocketFlag2) != 0, (written.Critter(unchecked((int)critter.Flags)) & PickPocketRules.MechanicalFlag) != 0, target.Dead, sight.Excess == 0);
        return new(PickPocketRules.Open(facts), $"sight={sight.Excess}/{sight.Reason} flags=0x{critter.Flags:X8} flags2=0x{critter.Flags2:X8} dead={target.Dead}") { Sight = sight.Reason };
    }

    /// <summary>The hero, turned toward the critter or body, sees it: at most his perception (1 to 10) in tiles, with nothing in between (<see cref="AreaAiHost.SeeToward"/>).</summary>
    public static bool Sees(AreaAiHost ai, string npc)
    {
        ArgumentNullException.ThrowIfNull(ai);
        return ai.SeeToward(Pc, npc).Excess == 0;
    }

    /// <summary>
    /// What the skill bar still asks between a body's use script and the window (ledger R6718-5): a hero in another shape and a body with a running goal (it still falls, or a blow pushes it) end the press silently. Asked where the
    /// window opens without a walk (<see cref="Arcanum.Simulation.Items.ItemRuleProfile.PickPocketCursorOpensBodyFromAfar"/>).
    /// </summary>
    public static bool BodyLetsOpen(GameSessionOwner session, AreaAiHost ai, string body)
    {
        ArgumentNullException.ThrowIfNull(ai);
        return !AreaSpellHolds.HeroForms(session).Polymorphed && ai.RunOf(body) is null;
    }

    /// <summary>Whether a press on what <paramref name="start"/> was asked of opens a window: a pocket or a body, a body only while the hero sees it where nobody walks to it.</summary>
    public static bool Opens(GameSessionOwner session, AreaPickPocketStart start)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(start);
        return start.Open == PickPocketOpen.Steal || start.Open == PickPocketOpen.Loot && (!session.Rules.Items.PickPocketCursorOpensBodyFromAfar || start.Sight == AwarenessReason.Perceived);
    }

    /// <summary>
    /// The victim's facts for <see cref="GameSessionOwner.PickPocket"/>: the AI host's effective perception and stored alignment of the
    /// critter, its state (unconscious, asleep, stunned; a paralysis the host folds into stunned reads as stunned), and whether it is unaware
    /// of the hero (out of combat mode and neither seeing nor hearing it at normal loudness, SC6). The viewer has no summoned critters, so a
    /// victim is never the hero's summon. Null when the host does not know it.
    /// </summary>
    public static SessionPickPocketVictim? Victim(AreaAiHost ai, string npc)
    {
        ArgumentNullException.ThrowIfNull(ai);
        if (ai.Find(npc) is not { } critter) return null;
        var conditions = (critter.Unconscious ? SkillTargetConditions.Unconscious : 0) | (critter.Asleep ? SkillTargetConditions.Sleeping : 0) |
            (critter.Stunned ? SkillTargetConditions.Stunned : 0);
        var unaware = !critter.InCombatMode && ai.See(npc, Pc).Excess != 0 && ai.Hear(npc, Pc, Loudness.Normal).Excess != 0;
        return new(npc)
        {
            Perception = Math.Clamp(critter.Perception, -GameSessionOwner.MaxPickPocketStat, GameSessionOwner.MaxPickPocketStat),
            Alignment = Math.Clamp(critter.Alignment, SessionHeroLimits.MinAlignment, SessionHeroLimits.MaxAlignment),
            Conditions = conditions,
            Unaware = unaware,
        };
    }

    /// <summary>
    /// The question of a right release in the steal window before anything is lifted (0x57431D, ledger R6503-1): the insert check of the receiver, the victim for a plant and the hero for a steal, with the whole
    /// stack. The refusal, after which no attempt starts, or null when the attempt may go on. A drag (<paramref name="rightRelease"/> false) is not asked: its attempt comes first and the move finds the room.
    /// The hero reads why its own item cannot be planted; the original tells the refusal of the victim's item to the victim, so nobody reads it (<see cref="Arcanum.Simulation.Items.ItemRuleProfile.RefusedRightReleaseStealIsSilent"/>).
    /// </summary>
    /// <param name="kind">The planted item's kind; null when its facts do not read, which the attempt answers.</param>
    public static InventoryMutationResult? RefusedBeforeLift(GameSessionOwner session, AreaInventoryHost host, string victim, PickPocketDirection direction, string item, SessionItemKind? kind, bool rightRelease)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!rightRelease) return null;
        if (direction == PickPocketDirection.Plant) return kind is { } planted ? AreaLootMoves.RefusedBeforeLift(session, host, victim, item, planted) : null;
        return AreaLootMoves.TakeRefused(session, host, victim, item) is not { } refused ? null
            : session.Rules.Items.RefusedRightReleaseStealIsSilent ? refused : session.NoteHeroTransferRefusal(refused);
    }

    /// <summary>
    /// One attempt (<see cref="GameSessionOwner.PickPocket"/>) with the insert check of the receiver: the hero's for a theft, the victim's weight and room for a plant (0x461CA0 → 0x466510, ledger R6523-1). A move
    /// that is refused after the roll succeeded is told to the end that is the hero, the thief or the giver (0x4673F0, R6490-1).
    /// </summary>
    /// <param name="stack">The kind of a new coin pile or ammunition stack; default for anything else.</param>
    public static SessionPickPocketResult Attempt(GameSessionOwner session, AreaInventoryHost host, SessionPickPocketVictim victim, PickPocketDirection direction, string item, SessionItemKind stack,
        ISessionCombatWorld? world, ISessionItemTriggers? triggers)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(victim);
        var check = direction == PickPocketDirection.Plant ? AreaLootMoves.HolderCheck(session, host, victim.Npc) : host.InsertCheck;
        var result = session.PickPocket(session.Version, victim, direction, item, stack, check, world, host.ItemScripts(session), triggers, host.NpcWearer?.Invoke(session.QueryActor().Map, victim.Npc));
        if (result is { Disposition: GameSessionDisposition.Changed, Move: { Disposition: GameSessionDisposition.Rejected } refused }) session.NoteHeroTransferRefusal(refused);
        return result;
    }

    /// <summary>
    /// The line of the skill messages that tells how an attempt ended, or null when none was made (a refused charge, a refused move): the original's two callbacks, called for a PC thief after the roll, the move and a
    /// caught thief's consequences, post it in the message window as a hover text and float it over the thief, white after a success and red after a failure, whatever window is open (R6645-4). A success whose thing did not
    /// move is a failure there too (PP3).
    /// </summary>
    [OriginalFunction(0x57A7F0, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x57A8C0, OriginalFunctionScope.Partial)]
    public static int? ResultLine(SessionPickPocketResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Disposition == GameSessionDisposition.Rejected ? null : result.Moved > 0 ? PickPocketRules.SuccessLine : PickPocketRules.FailureLine;
    }

    /// <summary>What the steal window says after <see cref="RefusedBeforeLift"/>.</summary>
    public static string RefusedText(InventoryMutationResult refused, PickPocketDirection direction, string name) =>
        "pick pocket: " + (direction == PickPocketDirection.Plant ? AreaLootMoves.GivenText(refused, name) : AreaLootMoves.TakenText(refused, name));

    /// <summary>
    /// A noticed failure's consequences (PP7) after the session's attempt: the PC thief has no script of its own here (point 33 is not
    /// run); the victim's script at point 11 runs through <paramref name="catchingThief"/> when its row has one (any answer but run
    /// default stops; a run the host cannot finish stops too, as Not ready, and applies nothing); then a victim the hero leads stops; else
    /// the attack event of the hero on the victim runs through <paramref name="attack"/> (the AI host's <see cref="AreaAiHost.HeroAttacked"/>).
    /// </summary>
    public static AreaPickPocketCaught Caught(GameSessionOwner session, AreaObjectRecord victim, string npc, Func<AreaObjectRecord, AreaScriptedUse>? catchingThief,
        Action<string> attack)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(victim);
        ArgumentNullException.ThrowIfNull(attack);
        AreaScriptedUse? ran = null;
        var runsDefault = true;
        if (AreaUseScriptHost.LoadedSlot(victim, AreaUseScriptHost.CatchingThiefPoint) is { Script: > 0 })
        {
            if (catchingThief is null) return new(null, null, false, "catching-thief script: no script host (Not ready)");
            ran = catchingThief(victim);
            if (!AreaUseScriptHost.AnswerStands(ran)) return new(null, ran, false, $"catching-thief script {ran.Outcome}: {ran.Detail} (Not ready)");
            runsDefault = ran.Run?.Outcome != Arcanum.Scripting.Scr.ScrOutcome.SkipDefault;
        }
        var stop = PickPocketRules.Caught(runsDefault, session.QueryCompanion(npc).LedByPc);
        if (stop != PickPocketCaughtStop.None) return new(stop, ran, false, $"stop={stop}");
        attack(npc);
        return new(stop, ran, true, "attack event");
    }
}
