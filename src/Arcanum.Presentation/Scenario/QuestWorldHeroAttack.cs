using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-DEV-4761 (viewer rules slice S3 remainder (f2)): the kit's attack goal of the hero on an object or a wall. The click, the goal table's steps and the hit are the viewer's own
/// (<see cref="AreaHeroObjectClick"/>, <see cref="AreaHeroAttackSteps"/>, <see cref="AreaHeroBlows"/>); the kit has no attack animation, so the swing is a fixed time.
/// </summary>
public sealed partial class QuestWorld
{
    private AreaHeroAttackGoal? _heroAttack;

    /// <summary>The attack goal the hero holds; null when none.</summary>
    public AreaHeroAttackGoal? HeroAttack => _heroAttack;

    /// <summary>The auto-attack option of the repeat test.</summary>
    public bool AutoAttack { get; set; } = true;

    private const int AttackSwingMs = 200;

    /// <summary>The attack animation the hero's swings play (frames, action frame, pause and weapon slot), for a bow, pistol or rifle that fires on; null: the fixed time, one blow a swing.</summary>
    public AttackClip? HeroAttackClip { get; set; }

    private AreaAttackPlayer? _heroSwing;

    /// <summary>The viewer's Alt click on the object or wall <paramref name="key"/> in combat mode (Shift: no walk): the attack goal starts, and <see cref="Frames"/> plays it. The click's decision is returned.</summary>
    public AreaHeroObjectClick AttackClick(AreaObjectKey key, bool shift = false)
    {
        PrepareAttack();
        var click = AreaHeroObjectClick.Decide(HeroPorts, Session, key, bodyOfAir: false, polymorphed: false, TakesDefaultThrow);
        if (click.Kind == AreaHeroObjectClickKind.DefaultThrow) TryDefaultThrow(click.Target?.Row ?? click.Wall!, critter: false, starter: false);
        if (click.Kind != AreaHeroObjectClickKind.Attack) return click;
        _heroAttack = click.Goal(null);
        _heroAttack.NoWalk = shift;
        var request = Actions.Requests.Apply(new ObjectClickRequest(_heroAttack.Name, Alt: true, Shift: shift));
        if (request.Outcome != HeroRequestOutcome.Done) _heroAttack = null;
        return click;
    }

    /// <summary>
    /// ARC-DEV-4762: the attack goal on the living NPC <paramref name="target"/> with its combat values, in combat mode (Shift: the attempt attack without a walk), as the viewer starts it (<c>StartAttackGoal</c>);
    /// <see cref="Frames"/> plays it. Null when the goal table refused the click, or (ARC-DEV-4777) when the wielded weapon "default throws": the click then starts the throw goal, if any, and no attack goal.
    /// </summary>
    public AreaHeroAttackGoal? AttackCritter(AreaCombatTarget target, bool shift = false)
    {
        ArgumentNullException.ThrowIfNull(target);
        PrepareAttack();
        if (TakesDefaultThrow)
        {
            TryDefaultThrow(target.Row, critter: true, starter: false);
            return null;
        }
        _heroAttack = new(target, target.Build.Combat!, null) { NoWalk = shift };
        if (Actions.Requests.Apply(new ObjectClickRequest(_heroAttack.Name, Alt: false, Shift: shift)).Outcome != HeroRequestOutcome.Done) _heroAttack = null;
        return _heroAttack;
    }

    /// <summary>ARC-DEV-4777: the viewer's <c>HeroAttacksBack</c>: the hero's response to the attack of <paramref name="attacker"/> (the AI host must let the hero answer).</summary>
    public void HeroAttacksBack(string attacker)
    {
        if (Combat.Target(Session, attacker) is { Dead: false, Build.Combat: not null } npc) AttackBack(npc, null);
    }

    // The viewer's HeroStartsAttackBack (ARC-DEV-4774: the response of a hero whose boomerang is back): the starter's decision is AreaHeroAttackBack's. The kit has no Body of Air here.
    private void AttackBack(AreaCombatTarget? critter, AreaObjectAttackTarget? thing)
    {
        if (_ai is not { } ai || !ReferenceEquals(ai.Session, Session) || !Session.QueryCombatMode(SessionCombatant.Hero) || !ai.HeroMayAttackBack()) return;
        AreaHeroAttackGoal goal = critter is { Build.Combat: { } combat } ? new(critter, combat, null) : new(thing!, null);
        PrepareAttack();
        var response = AreaHeroAttackBack.Respond(ai, Actions.Runs, goal.Name, bodyOfAir: false, TakesDefaultThrow, cursorBusy: _cursorItem is { } held && held != _defaultThrow.Item,
            () => goal.Target is { } thrownAt ? TryDefaultThrow(thrownAt.Row, critter: true, starter: true) : TryDefaultThrow(goal.Row, critter: false, starter: true), () =>
        {
            CancelAttack();
            _heroAttack = goal;
            var started = Actions.Runs.Attack(goal.Name, false);
            if (!started) CancelAttack();
            return started;
        });
        Note(new("hero-attacks-back", goal.Entity ?? "-", $"{response.Kind} {response.Start}"));
    }

    /// <summary>The viewer's <c>CancelAreaAttack</c>: the attack's run on the table ends with the goal.</summary>
    public void CancelAttack()
    {
        Actions.Runs.EndAttack("ROUTE_STOPPED_BY_ATTACK_END");
        _heroAttack = null;
    }

    // The viewer's ProcessAreaAttack: a run that ended without the goal's own end (a blow that knocks the hero down cuts it) leaves nothing of the attack, so the next click starts one.
    private void DropEndedAttack()
    {
        if (_heroAttack is not null && Actions.Runs.AttackRun is null) _heroAttack = null;
    }

    private void PrepareAttack()
    {
        if (!Session.QueryCombatMode(SessionCombatant.Hero)) Session.SetCombatMode(Session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        Actions.AttackPorts ??= new KitAttackPorts(this);
        Actions.AttackGoal ??= () => _heroAttack;
    }

    /// <summary>The reach test of the attack goal from the world cell <paramref name="from"/>.</summary>
    public bool HeroReaches(AreaObjectRecord target, CellCoord from) => Session.QueryHeroAttack() is { } hero && AreaHeroAttackSteps.InReach(HeroPorts, Session, target, from, hero);

    private sealed class KitAttackPorts(QuestWorld world) : IHeroPorts
    {
        private IHeroStrikeLive Live => (IHeroStrikeLive)world.HeroPorts;
        private AreaGridSession Grid => (AreaGridSession)world.Hero.Session!;
        private AreaHeroAttackGoal? Goal(string target) => world._heroAttack is { } goal && goal.Name == target ? goal : null;

        public AiHeroAttackTarget? AttackTarget(string target) => Goal(target) is { } goal ? AreaHeroAttackSteps.Target(Live, world.Session, goal) : null;

        public bool AttackPossible(string target)
        {
            if (Goal(target) is null) return false;
            if (AreaHeroAttackSteps.Refusal(world.Session) is not { } why) return true;
            world.Note(new("hero-attack-stopped", target, why));
            return false;
        }

        public bool InAttackReach(string target) => Goal(target) is { } goal && world.HeroReaches(goal.Row, world.HeroCell);

        public CellCoord? AttackApproachTile(string target)
        {
            if (Goal(target) is not { } goal || world.Session.QueryHeroAttack() is not { } hero) return null;
            var plan = AreaHeroAttackSteps.Plan(Live, Grid, goal, hero);
            if (plan.Cell is { } approach) return HeroAdapter.WorldTile(Grid, approach);
            world.Note(new("hero-attack-blocked", target, plan.Blocked ?? ""));
            return null;
        }

        public bool AttackWalkInReach(string target, CellCoord cell) => Goal(target) is { } goal && AreaHeroAttackSteps.WalkInReach(Live, world.Session, Grid, goal, cell, out _);

        public void HeroFaceAttack(string target)
        {
            if (Goal(target) is not { } goal) return;
            var at = Live.NpcCell(goal.Row);
            world.Hero.TurnToward(Grid.Chart.ToChart(new(at.X, at.Y)));
        }

        public AiAttackSwing? HeroBeginAttack(string target)
        {
            if (Goal(target) is null) return null;
            // ARC-DEV-4726: the attack's start charges its action points in a round, as the viewer's.
            if (world._round is { } round && world.Session.QueryHeroAttack() is { } hero && !round.ChargeAttack(hero, throws: false)) return null;
            world._heroSwing = null;
            if (world.HeroAttackClip is not { } clip) return new(AttackSwingMs, AttackSwingMs);
            world._heroSwing = new(clip, world._hostMs);
            world._heroAttack!.SwingWeapon = AreaHeroAttackSteps.WieldedWeapon(world.Session);
            return AiAttackSwing.Of(clip, RealTimeCombatRules.Schedule(clip));
        }

        public AttackFireOn? HeroFireOnTiming(string target) => Goal(target) is null ? null : world._heroSwing?.FireOnTiming;

        public bool HeroFiresOn(string target)
        {
            if (Goal(target) is not { } goal || world._heroSwing is not { } swing || !AreaHeroAttackSteps.FiresOn(Live, world.Session, Grid, goal)) return false;
            HeroFaceAttack(target);
            swing.FireOn(world._hostMs);
            return true;
        }

        public void HeroAttackHit(string target)
        {
            if (Goal(target) is { } goal && (!InAttackReach(target) || AreaHeroBlows.Hit(Live, world.Session, goal, world.HeroCell) == AreaHeroHitStep.OutOfReach))
            {
                world._heroSwing?.Abort();
                world.Note(new("hero-attack-stopped", target, "the target is out of reach"));
            }
        }

        public bool HeroAttackRepeats(string target)
        {
            if (Goal(target) is not { } goal) return false;
            var repeats = AreaHeroAttackSteps.Repeats(Live, world.Session, goal, world.Session.QueryCombatMode(SessionCombatant.Hero), world.AutoAttack);
            if (!repeats && !world.Actions.Runs.AttackQueuedBeneath) world._heroAttack = null;
            return repeats;
        }

        public void AttackEnds(string target, AiExecutorReason reason)
        {
            if (Goal(target) is null) return;
            world._heroAttack = null;
            world.Note(new("hero-attack-ends", target, reason.ToString()));
        }
    }
}
