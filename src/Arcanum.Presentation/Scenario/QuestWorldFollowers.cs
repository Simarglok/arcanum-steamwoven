using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

// ARC-DEV-4742: the followers' barks and orders and the knockbacks of a headless scenario: the decisions are the viewer's (AreaFollowerSpeech, AreaCompanionOrders, AreaKnockbackHost, AreaHeroPush); this file is the kit's live side.
public sealed partial class QuestWorld
{
    /// <summary>Every follower bark that said a line since the world opened: the speaker and the text's line.</summary>
    public List<(string Speaker, AreaSaidLine Line)> Barks { get; } = [];

    /// <summary>Whether the generated NPC files the barks are read from loaded (a run without them says nothing).</summary>
    public bool BarkTextsReady => Talk.GreetingTexts?.Status == AreaGreetingTextsStatus.Ready;

    /// <summary>Set-up (ARC-SCRIPT-4299): the follower has had its opening talk at the Crash Site already (ledger TG6: Virgil's heartbeat 1100 calls the dialog once and removes itself); it runs here and its talk is dropped.</summary>
    public void SpendOpeningHeartbeat(string entity)
    {
        if (RowOf(entity) is { } row && Use.Slot(new(MapNumber, entity), ScrPoint.Heartbeat) is { Script: > 0 })
            Use.RunHeartbeat(row, ScrPoint.Heartbeat, Session.Rules.Scripts);
    }

    private void SayFollowerLine(string entity, LoyaltyLines lines) => Bark(entity, new(lines, null, false));

    private void Bark(string entity, AreaOrderBark bark)
    {
        var listener = AreaScriptHost.PcCode;
        var said = AreaFollowerSpeech.Say(Talk, CanSpeak, Session, entity, listener, bark.RefusesFightOrFlee,
            (talk, speaker) => bark.RaceGroup is { } group ? talk.SayRaceLine(speaker, group, AiSchedulerRules.Pc) : talk.SayFollowerLine(speaker, bark.Lines!.Value, AiSchedulerRules.Pc));
        if (said.Line is { Text: not null } line) Barks.Add((entity, line));
        if (said.TurnsToListener && entity != listener) _ai?.FaceListener(entity, AiSchedulerRules.Pc);
    }

    /// <summary>The object of the shown map as an attack order's target, as the viewer's highlighted one.</summary>
    public SessionCombatant? OrderTarget(AreaObjectKey? key) => AreaCompanionOrders.Target(Combat, Session, MapNumber, key, _spellsAsked ? SpellCastMap.IdOf : null);

    /// <summary>Sends an order to the followers as the viewer's order keys and portrait menu do (facts, the order through the AI host, the acknowledgement lines).</summary>
    public SessionCompanionOrderResult Order(CompanionOrderRequest request)
    {
        var group = _bodies.Group ?? throw new InvalidOperationException("QUEST_NO_FOLLOWERS");
        var pc = (AreaGridSession)Hero.Session!;
        var ai = _ai;
        Func<string, SessionPeaceFacts>? combat = ai is not null && (request.Type is CompanionOrderType.Attack or CompanionOrderType.BackOff || request.Addressing == CompanionOrderAddressing.Text) ? ai.OrderFacts : null;
        var facts = AreaCompanionOrders.Facts(Session, group, pc.State.CommittedCell, Talk.State, companion => companion.Entity, combat, ai);
        var (result, _) = AreaCompanionOrders.Issue(Session, group, request with { Followers = facts, Target = ai is null ? null : request.Target },
            pc.State.CommittedCell, Actions.Now, ai, (outcome, speech) => Bark(outcome.Entity, AreaFollowerSpeech.InOrder(speech)));
        foreach (var outcome in result.Outcomes)
            if (AreaFollowerSpeech.Acknowledgement(outcome) is { } bark) Bark(outcome.Entity, bark);
        return result;
    }

    /// <summary>The viewer's <c>AskNearDeathOfCastStep</c>: a follower that a spell or burn step brings below a fifth says its near-death line as the step lands.</summary>
    public void AskNearDeathOfCastSteps()
    {
        var caster = SpellCaster;
        caster.DamageStepApplied = step =>
        {
            if (AreaFloaterDecisions.AsksNearDeath(step, ReferenceEquals(caster.Owner, Session)))
                AreaScriptCritterWrites.FollowerHurt(Session, _ai, () => Combat.Build(Session, step.Victim).Combat, step.Victim, step.Life);
        };
    }

    private AreaKnockbackHost? _knockbacks;

    /// <summary>Every knockback that ended since the world opened.</summary>
    public List<KnockbackFinished> KnockbackEnds { get; } = [];

    /// <summary>The knockback host of the shown session, as the viewer's <c>KnockbackHost</c> builds it; the goal steps of a push run through it.</summary>
    public AreaKnockbackHost Knockbacks
    {
        get
        {
            if (_knockbacks is { } held && ReferenceEquals(held.Session, Session)) return held;
            _knockbacks?.LoseAll();
            return _knockbacks = new(Session, new AreaAiKnockbackBodies(() => _ai), (_, end) => KnockbackEnds.Add(end), end => _ai?.RunEndNodes(end));
        }
    }

    // ARC-WORLD-5697: the knockback host only when this session has one (the viewer's ShownKnockbackHost): a save builds none, which would hold the session over a load.
    private AreaKnockbackHost? ShownKnockbacks => _knockbacks is { } held && ReferenceEquals(held.Session, Session) ? held : null;

    /// <summary>The tiles the hero entered that the map-transfer step has not run yet.</summary>
    public int HeroEntriesWaiting => _heroEntries.Count;

    private AreaAiScene WithHeroPush(AreaAiScene scene) => scene with { HeroPush = new AreaHeroPush(new QuestHeroPushLive(this)) };

    /// <summary>The combat-mode click on the NPC of <paramref name="target"/> without Alt: the hero's attack goal on it (goal 18 walking up, then 19), started through the hero's request boundary as the object click is.</summary>
    public bool AttackCritterClick(AreaCombatTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!Session.QueryCombatMode(SessionCombatant.Hero)) Session.SetCombatMode(Session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        Actions.AttackPorts ??= new KitAttackPorts(this);
        Actions.AttackGoal ??= () => _heroAttack;
        if (Combat.Build(Session, target.Entity).Combat is not { } combat) return false;
        _heroAttack = new(target, combat, null);
        if (Actions.Requests.Apply(new ObjectClickRequest(_heroAttack.Name)).Outcome == HeroRequestOutcome.Done) return true;
        _heroAttack = null;
        return false;
    }

    private sealed class QuestHeroPushLive(QuestWorld world) : IAreaHeroPushLive
    {
        public DiagnosticGridActor Actor => world.Hero;
        public bool TransferPending => false; // the kit's map changes run at once
        public void WriteLocation(AreaGridSession grid, CellCoord chart)
        {
            var at = grid.Chart.ToWorld(chart);
            var session = world.Session;
            var placement = new ActorPlacement(session.QueryActor().Map, new(checked((int)at.X), checked((int)at.Y)), Actor.StandingDirection);
            if (session.QueryActor() != placement) session.PlaceActor(session.Version, placement);
        }
        public void Entered(MapEntry entry)
        {
            if (world._transfers is not null) world._heroEntries.Enqueue(entry);
        }
        public void Moved() { } // the kit has no camera
    }
}
