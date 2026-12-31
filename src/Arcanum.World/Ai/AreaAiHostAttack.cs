// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Party;

namespace Arcanum.World;

// An NPC's own attack: its cost and reach, the swing, the hit and the hero's or an NPC's answer to one.
public sealed partial class AreaAiHost
{
    /// <summary>ARC-WORLD-113 test seam: the attack starter (0x434B00, <see cref="AiExecutorRules.StartAttack"/>) on
    /// <paramref name="target"/>, as combat perform's attack starts it: a "default throws" weapon starts the throw goal 37.</summary>
    public void PerformAttack(string npc, string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var current = RunOf(npc);
        Started(npc, current, AiExecutorRules.StartAttack(this, npc, target, null, current));
    }

    public AiAttackFacts AttackFacts(string id, string target)
    {
        var line = AttackLine(id, target, out var targetRow);
        var foreign = line?.Blocker is { } blocker && !ReferenceEquals(blocker, targetRow);
        return new(AttackerInactive: !Active(id), TargetGone: Gone(target), TargetDead: DeadCritter(target), ForeignBlocker: foreign,
            // ARC-AI-3997: the attack-possible test's path (0x4294F0 through 0x426560) asks the flag builder for the flag 0x10, unlike the approach.
            NoPathToTarget: foreign && PlanPath(id, new AiPathRequest(AiPathKind.Attack, target, null, 1, false, false) { FacingFirst = true }, touch: false, asksPassing: true) is null);
    }

    public AiReachFacts Reach(string id, string target)
    {
        var distance = Tile(id) is { } a && Tile(target) is { } b ? AiExecutorRules.Distance(a, b) : -1;
        var values = Values(id);
        var line = AttackLine(id, target, out var targetRow);
        var clear = line is null || LineOfFireRules.ClearShot(line, targetRow!);
        return new(distance, values?.Weapon.Kind == WeaponKind.Weapon ? values.Range : 0, values?.Weapon.Kind == WeaponKind.Weapon, clear);
    }

    // The line of an attack or a spell: as the hero's own, a target beside the attacker is read as the original reads it in both rule modes, past what stands on the side tiles of the corner (LineOfFireRules.ReachTrace).
    private LineOfFireTrace<AreaObjectRecord>? AttackLine(string id, string target, out AreaObjectRecord? targetRow)
    {
        targetRow = TargetRow(target);
        if (Tile(id) is not { } from || Tile(target) is not { } to || _scene.LineOfFire() is not { } map) return null;
        var (offsetX, offsetY) = ObserverOffset(id);
        var trace = LineOfFireRules.ReachTrace(from, offsetX, offsetY, to, map, _session.Rules.Combat);
        // The line names an object by its own copy of the row (a door on its edge stops the line to itself).
        if (trace.Blocker is { } blocker && blocker.Key == targetRow?.Key) targetRow = blocker;
        return trace;
    }

    // The walk of an attack: the original's way into the target's tile, one step short. In Steamwoven, when that ends where the target cannot be struck (or there is none), the way to the nearest cell beside it that can strike;
    // without one the original's stays (CombatAnomalyProfile.BlockedAttackerStandsStill). A follower told to wait makes no such way round.
    private RoutePlan AttackRoute(string id, string? target, AreaRouteSource source, CellCoord from, CellCoord to)
    {
        var plan = RoutePlanner.PlanApproach(source, ToChart(from), ToChart(to));
        if (_session.Rules.Combat.BlockedAttackerStandsStill || target is null || _scene.LineOfFire() is not { } map || _session.QueryCompanion(id) is { Standing: CompanionStanding.Waiting } or { WaitFlag: true }) return plan;
        var row = TargetRow(target);
        bool Strikes(CellCoord cell) => StrikesFrom(cell, to, row, map);
        if (plan.Outcome == RouteOutcome.Found && Strikes(ToWorld(plan.Target))) return plan;
        var way = RoutePlanner.PlanStrike(source, ToChart(from), ToChart(to), cell => Strikes(ToWorld(cell)));
        return way.Outcome == RouteOutcome.Found ? way : plan;
    }

    // Whether a blow or a shot from the centre of a cell gets to the target: nothing but the target itself stands in the line.
    private bool StrikesFrom(CellCoord cell, CellCoord to, AreaObjectRecord? row, ILineOfFireMap<AreaObjectRecord> map)
    {
        var trace = LineOfFireRules.ReachTrace(cell, 0, 0, to, map, _session.Rules.Combat);
        return LineOfFireRules.ClearShot(trace, trace.Blocker is { } blocker && blocker.Key == row?.Key ? blocker : row!);
    }

    /// <summary>
    /// Steamwoven (ledger R6739-3): whether <paramref name="npc"/> has a clear line to <paramref name="target"/> from where it stands (it may shoot or cast), or a blow or a shot at it from some cell of the walk
    /// the attack takes (<see cref="AttackRoute"/>). Living critters in the way of the walk do not count: they move. True while there is no map to judge by.
    /// </summary>
    public bool ComesToBlows(string npc, string target)
    {
        if (Tile(npc) is not { } from || Tile(target) is not { } to || _scene.LineOfFire() is not { } map || Reach(npc, target) is not { ClearLine: false } reach) return true;
        var way = PlanFrom(npc, new AiPathRequest(AiPathKind.Attack, target, null, 1, false, false), from, to, passes: true, asksPassing: false);
        if (way is null) return false;
        var row = TargetRow(target);
        return way.Steps.Any(cell => AiExecutorRules.InReach(reach with { Distance = AiExecutorRules.Distance(cell, to), ClearLine = true }) && StrikesFrom(cell, to, row, map));
    }

    public int AttackCost(string id) => id == Pc
        ? TurnBasedRules.AttackCost(_session.QueryHeroAttack()?.WeaponSpeed ?? TurnBasedRules.UnarmedWeaponSpeed)
        : Values(id)?.AttackCost ?? TurnBasedRules.AttackCost(TurnBasedRules.UnarmedWeaponSpeed);

    /// <summary>
    /// The attempt-attack goal's start: its node 5 (0x42B9C0, read by this task) puts the attacker into combat mode, and a PC target,
    /// or an NPC target's living PC leader, too (0x4B3F50); then the turn and the attack animation (0x432700): the NPC's attack ART
    /// played at its Speed and weapon speed (<see cref="RealTimeCombatRules"/>), whose action frame is the hit.
    /// </summary>
    public AiAttackSwing BeginAttack(string id, string target)
    {
        if (!TryNpc(id, out var npc) || Values(id) is not { } values) return new(1, 1);
        if (NpcCombatMode(id) is { } context) WriteCombatMode(id, true, context);
        // ARC-COMBAT-2597 (VC38): the NPC target's leader is followed up the chain to the PC (0x45DDA0), not only the direct leader.
        if (target == Pc || PcLeader(target) is not null && !(Status(Pc)?.IsDead ?? true)) HeroIntoCombatMode();
        // ARC-RENDER-038: the attack ART of the animation and the weapon the attacker's body shows (WA1, WA4), its frames, action frame
        // and the rate of its weapon slot; an ART the viewer cannot read plays with the fixed human attack ART's timing.
        var wanted = AttackRequest(id, target);
        var answer = _scene.AttackArt(npc, wanted);
        // ARC-COMBAT-1932 (VC38, 0x42B9C0): an ART that exists in no file after the missing-art repair fails the node, which has only entered
        // combat mode so far (it does not turn the attacker): the goal ends with no swing, no bark, no begin effect and no hit.
        if (answer is { Missing: true }) return AiAttackSwing.NoArt;
        Face(id, target);
        var art = answer is { Frames: >= 1 and <= RealTimeCombatRules.MaxFrames, ActionFrame: >= 0 and <= RealTimeCombatRules.MaxFrames } read ? read : null;
        var (frames, actionFrame, rate, weapon) = art is null
            ? (FixedAttackArt.Frames, FixedAttackArt.ActionFrame, RealTimeCombatRules.AttackFramesPerSecond(AttackAnimation.Attack, AttackArtWeapon.Unarmed,
                Math.Clamp(values.Speed, 1, RealTimeCombatRules.MaxStat), FixedAttackArt.RawFramesPerSecond), AttackArtWeapon.Unarmed)
            : (art.Frames, art.ActionFrame, AreaAiAttackArtRules.FramesPerSecond(art, wanted.Animation, values.Speed), AreaAiAttackArtRules.ClipWeapon(art));
        var clip = AttackClip.Of(frames, actionFrame, RealTimeCombatRules.AttackFramePauseMs(rate, Math.Clamp(values.WeaponSpeed, -RealTimeCombatRules.MaxStat, RealTimeCombatRules.MaxStat)),
            weapon, _session.Rules.Combat);
        var moments = RealTimeCombatRules.Schedule(clip);
        var swing = AiAttackSwing.Of(clip, moments);
        var play = new AreaAiAttackPlay(id, _nowMs, wanted, art, moments) { FireOn = RealTimeCombatRules.FireOn(clip) };
        _attackPlays[id] = play;
        // ARC-RENDER-1126 (0x432700): every attacking PC or NPC rolls 1..4 at the attack's start and barks on 1; the roll comes from the session's generator here, so a headless host draws it as the viewer's does.
        var bark = _session.Roll("combat.AttackSound", 1, RealTimeCombatRules.AttackSoundSides).Roll?.Value == 1;
        _notices.Add(new(AreaAiNoticeKind.Swing, id, target) { Swing = swing, Play = play, AttackBark = bark });
        // ARC-RENDER-2011 (0x432700, the last step of the begin node): the weapon's begin effect (kind 0) on the attacker.
        WeaponAttackEffect(id, WeaponHitEffectRules.Begin, WieldedPrototype(id), Tile(target));
        return swing;
    }

    /// <summary>How the NPC's playing swing fires on after its hit; null for another weapon and for a swing a load cut.</summary>
    public AttackFireOn? FireOnTiming(string id) => _attackPlays.GetValueOrDefault(id)?.FireOn;

    /// <summary>The body still shows the swing's weapon (a critical miss may have broken or dropped it) and the NPC holds one more shot of it.</summary>
    public bool SuppliedToFireOn(string id) =>
        _attackPlays.TryGetValue(id, out var play) && ShownWeapon(id).Weapon == play.Wanted.Weapon && Values(id) is { } values && FireOnSupply.Has(_session, id, values.Weapon);

    public bool BacksOff(string id) => (DangerBits(id) & DangerFlags.BackingOff) != 0;

    /// <summary>The swing goes back three frames (ledger R6797-2) and the NPC turns to the target's tile of this moment; the begin effect and the bark are the swing's start alone.</summary>
    public void FireOn(string id, string target)
    {
        if (!_attackPlays.TryGetValue(id, out var play)) return;
        Face(id, target);
        _attackPlays[id] = play.Again(_nowMs);
    }

    /// <summary>ARC-RENDER-038: the NPC's attack animation playing at <paramref name="nowMs"/> and its frame, or null.</summary>
    public (AreaAiAttackPlay Play, int Frame)? AttackPose(string id, long nowMs) =>
        _attackPlays.TryGetValue(id, out var play) && play.Frame(nowMs) is { } frame ? (play, frame) : null;

    /// <summary>
    /// ARC-RENDER-038: the weapon part and shield bit the NPC's body shows now (0x465020, <see cref="WeaponArtRules.WieldedArt"/> over its
    /// art, ledger WA1, WA11): none out of combat mode; in it the use-art subtype of the item it wields (bare hands without one) and the
    /// shield bit for an armour item in its shield slot, its worn items as the session shows them (<see cref="AreaCombatHost.Worn"/>;
    /// none read: bare hands). A critter, monster or unique NPC art alike; an NPC whose fields are not read is taken as a critter.
    /// </summary>
    public (int Weapon, int Shield) ShownWeapon(string id)
    {
        if (id == Pc) return (0, 0);
        // Asked per mover and frame: kept per session revision (combat mode and worn items change only with it).
        var revision = _session.Version.Revision;
        if (_shownRevision != revision) { _shown.Clear(); _shownRevision = revision; }
        if (_shown.TryGetValue(id, out var known)) return known;
        var shown = (0, 0);
        if (_session.QueryCombatMode(SessionCombatant.Critter(id)))
        {
            var (use, _, shield) = Wielded(id);
            shown = WeaponArtRules.ShownParts(WeaponArtRules.WieldedArt(BodyArt(id), true, use, shield));
        }
        _shown[id] = shown;
        return shown;
    }

    /// <summary>
    /// ARC-RENDER-038: the attack ART an NPC's attack on <paramref name="target"/> wants (WA1, WA4): the weapon part and shield bit its
    /// art shows with the wielded weapon and shield, that weapon's flags, and the target's object flags as they are now (<see cref="AreaObjectFlags"/>: the shrunk flag, its data's or the Shrink spell's), its art (its height; the hero's is a critter's) and its current
    /// animation, read as lying (7) while it is unconscious or dead, else its stored art's (<see cref="WeaponArtRules.AnimationOf"/>; a
    /// target mid-fall, getting up or knocked down is NOT READY).
    /// </summary>
    public AreaAiAttackArtRequest AttackRequest(string id, string target)
    {
        var (use, flags, shield) = Wielded(id);
        var targetFields = Fields(target);
        // ARC-AI-1756 (0x42B9C0 node 5): the node reads the target's art (field 1) and object flags (field 0x13) whatever the target is. An object that is no critter (a bed, a trap's shooter, a door) has its own: the
        // flag 0x80 can pick the low attack, its art type is no body so its animation reads 0 and its height 1 (0x503E20, 0x503F60), and it is never lying (the status tests are a critter's).
        if (target != Pc && targetFields is null && _scene.ObjectFacts(target) is { } facts)
            return AreaAiAttackArtRules.Request(BodyArt(id), use, flags, shield, ObjectFlagsOf(target, facts.Flags), WeaponArtRules.AnimationOf(facts.Art), facts.Art);
        var lying = Status(target) is { IsUnconscious: true } or { IsDead: true };
        var targetArt = targetFields?.Object.CurrentArt ?? BodyArmorArtRules.CritterArt << 28;
        return AreaAiAttackArtRules.Request(BodyArt(id), use, flags, shield, ObjectFlagsOf(target, targetFields?.Object.Flags ?? 0),
            lying ? AreaAiAttackArtRules.LyingAnimation : WeaponArtRules.AnimationOf(targetArt), targetArt);
    }

    // The use art and weapon flags of the item in the NPC's weapon slot and the type of the item in its shield slot.
    private (uint? UseArt, uint Flags, int? ShieldType) Wielded(string id)
    {
        var worn = _scene.Combat.Worn(_session, id);
        var weapon = worn?.FirstOrDefault(item => item.Slot == EquipmentSlot.Weapon);
        var shield = worn?.FirstOrDefault(item => item.Slot == EquipmentSlot.Shield);
        return (weapon is { Entity: not null } w ? w.Fields.Item?.UseArtFragment : null,
            weapon is { Entity: not null } f ? (uint)(f.Fields.Weapon?.Flags ?? 0) : 0,
            shield is { Entity: not null } s ? s.Fields.Object.Type : null);
    }

    // ARC-DEV-261 (GT198): the taking-damage script of whoever the NPC's attack damages: the target (not the hero, who has no script data here), or the NPC itself on a critical self-hit, with the attacker as the damage's attacker.
    private Func<DamageRecipient, bool> TakingDamageOf(string attacker, string? target)
    {
        var asks = _scene.TakingDamage;
        return recipient => recipient == DamageRecipient.Target ? target is null || target == Pc || asks(target, attacker) : asks(attacker, attacker);
    }

    // ARC-SCRIPT-1483: the combat-point scripts of an NPC's hit on <paramref name="victim"/> (null: no victim named, none run, but for a critical miss's self-hit, ARC-SCRIPT-2841: the attacker is its own victim).
    private Action<SessionHitScriptEvent> HitScriptsOf(string attacker, string? victim)
    {
        var run = _scene.HitScripts;
        return hit => { if (hit.SelfHit) run(attacker, attacker, hit); else if (victim is not null) run(attacker, victim, hit); };
    }

    // ARC-SCRIPT-2828: the armour scripts of a critical damage step of an NPC's attack on <paramref name="victim"/> (null: a throw at a location or a strike on an object; only the attacker's own critical self-hit can reach the scripts then, so the attacker stands for it).
    private Action<SessionArmourCriticalEvent> ArmourScriptsOf(string attacker, string? victim)
    {
        var run = _scene.ArmourScripts;
        return armour => run(attacker, victim ?? attacker, armour);
    }

    /// <summary>The hit step: the session's NPC attack (<see cref="GameSessionOwner.AttackByNpc"/>), then the attack event. ARC-DEV-282: a bow or firearms attack whose weapon has a projectile
    /// art is decided here and its arrow flies (<see cref="AreaAiScene.LaunchShot"/>); its damage is <see cref="LandShot"/>'s, at the strike.</summary>
    public void Hit(string id, string target)
    {
        // ARC-AI-1756 (0x4B3170, SC16): a scenery target that holds an occupant (a bed's sleeper) is replaced by the occupant in both target slots before anything else; the check then carries -30.
        var inBed = false;
        if (OccupantInPlaceOf(id, target) is { } occupant) { target = occupant; inBed = true; }
        var aimed = target;
        // ARC-COMBAT-1140 (RA4, RH5): a door, container, scenery, trap or wall that stops the line of fire takes the shot in place of the target.
        if (HitBlockingObject(id, target)) return;
        target = LineOfFireStruck(id, target);
        // ARC-AI-1636: the focus is an object that is no critter (a door, container, scenery or trap) and nothing stops the line to it: the attack is the session's object attack.
        if (target == aimed && target != Pc && _scene.ObjectFacts(target) is not null) { HitObjectFocus(id, target); return; }
        if (NpcAttackOf(id, target, flight: _scene.LaunchShot is not null, inBed) is not { } attack) return;
        if (target == aimed) attack = WokenBeforeCheck(id, target, attack);
        // ARC-COMBAT-1930 (0x4B2810): the loudness is the context weapon's, read before the roll (a critical may drop or break the weapon).
        var noise = AwarenessRules.WeaponLoudness(Wielded(id).Flags);
        var weapon = WieldedPrototype(id); // the context's weapon, read before the strike (a critical may drop or break it)
        var strikeWeapon = StrikeWeaponOf(id);
        var result = _session.AttackByNpc(_session.Version, attack);
        Trace(id).Hit = $"{result.Disposition} {result.Failure} {result.Resolution?.Outcome} {result.Life?.HitPointDamage}" + (target == aimed ? "" : $" (the line of fire struck {target} instead of {aimed})");
        _notices.Add(new(AreaAiNoticeKind.Hit, id, target) { Result = result, StrikeWeapon = strikeWeapon });
        NeedsAmmunition(id, result.Resolution);
        if (result.Disposition != GameSessionDisposition.Rejected && result.Resolution?.Refusal == AttackRefusal.None)
        {
            // ARC-COMBAT-1930 (0x4B3170, PF1, VC28, VCG9): a shot that flies sends no attack event at the shot; the projectile's end alerts only the object it strikes. A shot decided a hit raises its event here for the aimed target
            // (its arrival's time is the accepted deviation A), a shot decided a miss raises none (PF5, PF6: it never strikes its aimed target; a stray it meets is alerted by LandShot). An attack that does not fly raises it,
            // hit or miss, with the weapon's loudness (0x4B2810).
            // ARC-COMBAT-2164 (EX15, 0x4B3170): an attack that does not fly and met a line-of-fire blocker notifies the aimed target in the Original setting and the blocker (accidental) in Steamwoven (HostilityRules.RangedBlockerNotice); an aimed object that is no critter has no event to take.
            if (result.Shots.Count == 0 && target != aimed) BlockerAttackEvent(id, aimed != Pc && _scene.ObjectFacts(aimed) is not null ? null : aimed, target, noise);
            else if (result.Shots.Count == 0 || result.Resolution.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit) AttackEvent(id, target, loudness: noise);
            // ARC-RENDER-2011 (0x4B3170): the weapon's swing effect (kind 1) on the attacker for every attack that was not refused, hit or miss, after the roll and the strike and before the hit effect.
            WeaponAttackEffect(id, WeaponHitEffectRules.Swing, weapon, Tile(target));
            // ARC-DEV-292: a hit or a miss on an NPC that did not fly (a shot's damage is LandShot's) gives the victim its immediate pass (0x4B52FC, 0x4B3948, the ranged miss 0x4B30F5).
            HitEffect(target, result, WieldedPrototype(id));
            PassAfterHit(id, target, result);
        }
        // ARC-DEV-282: the arrows leave the shooter's tile for the target's; one the viewer cannot fly strikes at once (a hit lands, a miss ends).
        LaunchingWeapon = (id, weapon);
        try
        {
            foreach (var shot in result.Shots)
            {
                RegisterShotWeapon(shot, weapon);
                if (Tile(id) is not { } from || Tile(target) is not { } to || _scene.LaunchShot?.Invoke(id, target, shot, from, to) != true)
                {
                    LandShot(id, shot, target);
                    _session.EndShot(shot);
                }
            }
        }
        finally { LaunchingWeapon = null; }
    }

    /// <summary>
    /// ARC-COMBAT-4970 (ledger BP3): the immediate pass after an NPC's attack. A critical miss makes the attacker the struck object (its weapon damage falls on itself), so neither the aimed target nor a line-of-fire
    /// blocker is struck and the pass (it reads only the NPC's own state) goes to the attacker, when its own damage step was not refused (script veto, failure, prevention) and it lives (<see cref="Struck"/>); any other outcome gives it to the victim.
    /// </summary>
    internal void PassAfterHit(string attacker, string victim, SessionAttackResult result)
    {
        if (result.Resolution?.Outcome == AttackOutcome.CriticalMiss)
        {
            if (!SelfHitReached(result)) return;
            // The attacker's own step is running: its pass waits for the step's end (the state between the hit and the end of the step is the only difference from the original, which runs it at the hit).
            if (_stepping.Contains(attacker) && _pendingSelfPass is null) _pendingSelfPass = attacker;
            else Struck(attacker);
        }
        else if (VictimReached(result)) Struck(victim);
    }

    /// <summary>ARC-COMBAT-4970: whether a critical miss's damage step on the attacker itself reached the pass (the damage procedure did not exit early: no veto, no step failure, the damage not prevented; an attack with no damage step reaches none).</summary>
    public static bool SelfHitReached(SessionAttackResult? result) =>
        result is { Disposition: not GameSessionDisposition.Rejected, Resolution: { Refusal: AttackRefusal.None, Outcome: AttackOutcome.CriticalMiss, Damage: { Recipient: DamageRecipient.Attacker } damage } } && result.Shots.Count == 0
        && !result.Vetoed && result.StepFailure == GameSessionFailure.None && damage.Prevented == DamagePrevention.None;

    /// <summary>
    /// ARC-AI-2625 (0x4C7160 case 1): the actor tests of the dodge attempt, in the exe's order: unconscious (0x45D800: fatigue at or below 0 and not undead), the spell flag 0x10000 (stoned), critter flags 0x60 (stunned 0x20 or paralysed
    /// 0x40). Any of them forces the failure (no success, no critical). The attempt tests no death: a dead critter that none of these holds could dodge.
    /// </summary>
    private bool DodgeRefused(string id) => Unconscious(id) || HeldByFlags(id);

    // The NPC's combat-mode facts (the toggle's refusals read them), or null when it has none. The crouch is the shown art, not the concealment flag: a flagged critter that stands or steps
    // the stealth walk enters and leaves combat mode (0x4B3F80; ledger R6340-3).
    private SessionCombatModeContext? NpcCombatMode(string npc)
    {
        if (Build(npc) is not { } build || Fields(npc) is not { } fields || LifeState(npc) is not { } state) return null;
        return new SessionCombatModeContext { Facts = AreaCombatWorld.Facts(build, fields, state), Concealed = ShownAnimation(npc) == AiExecutorRules.ConcealedAnimation };
    }

    /// <summary>ARC-COMBAT-3609 (0x4A9AD0): whether the hero's state now lets it attack back (<see cref="HeroAttackBackRules.AttacksBack"/> over the hero's goals, the auto attack option and the round).
    /// The art test asks the scene's <see cref="AreaAiScene.HeroIdle"/> (the hero runs no action the viewer holds) and, ARC-COMBAT-3979, <see cref="HeroAttackBackRules.ArtCountsAsIdle"/> of the art
    /// shown, so a Wine drinker whose timed random fidget plays the stunned animation is refused in the Original setting only (ATB24). The fidgets of the combat-mode entry and of the done runs (TH9)
    /// keep the art's animation 0 and so never refuse (ARC-COMBAT-3667, ATB10).</summary>
    public bool HeroMayAttackBack() =>
        HeroAttackBackRules.AttacksBack(_session.Rules.Combat, _session.QueryGoals(), _scene.HeroIdle() && HeroAttackBackRules.ArtCountsAsIdle(_session.Rules.Combat, _session.QueryGoals(), Pc, ShownAnimation(Pc)),
            _scene.HeroAutoAttack(), _session.QueryCombatRound() is not null);

    /// <summary>ARC-COMBAT-3667: the attack starter for the hero's response (<see cref="HeroAttackBackRules.Start"/> over this host's tiles and please-move runs).</summary>
    public HeroAttackStart HeroStartsAttack(bool gate, bool bodyOfAir, bool equalQueued, Func<bool> startRun) => HeroAttackBackRules.Start(this, gate, bodyOfAir, equalQueued, startRun);

    /// <summary>
    /// ARC-COMBAT-3666 (the second end of 0x4B2690 into 0x4A9AD0 with the hero as the thrower, ledger BR3, BR6, BR8–BR10): the hero's boomerang is back, and the hero responds to what it was thrown at as an
    /// attacked hero does to its attacker: the dialog ends, it enters combat mode (in a round its entry started the turn goes to a living critter target), and the answer says whether it now attacks the target
    /// (<see cref="HeroMayAttackBack"/>; an own follower only in the Original setting). <paramref name="target"/> is the session entity the shot was fired at, null when the flight goal's own end passes none
    /// (and for a target the viewer cannot name): no turn and no attack then. The original asks its attack and the turn set with that null too; Steamwoven does neither in both settings.
    /// </summary>
    public bool HeroBoomerangBack(string? target) => PcResponds(target, mayTakeTurn: target is not null && Life(target) is not null);

    /// <summary>
    /// ARC-COMBAT-3848 (the second end of 0x4B2690 into 0x4A9AD0 with an NPC as the thrower, ledger BR8–BR10, NB rows): the NPC's boomerang is back. Nothing when the thrower and
    /// <paramref name="target"/> (the session entity the shot was fired at; null: the flight goal's own end, or a wall) are the same. The player's open dialog ends (the original's single-player hook answers
    /// the local player for any object; <see cref="CombatAnomalyProfile.NpcBoomerangEndsDialog"/>, kept in the Original setting only). A thrower out of combat mode enters it (an NPC starts no round) and, in a
    /// round, the turn is set to a living critter target. Then, outside a round with the player's "auto attack" option on and with goals that allow it (0x423300, 0x423470), it attacks the target again
    /// through the attack starter 0x434B00 (a "default throws" weapon throws; fatigue above 8 runs). A dead target is not attacked (the original's run ends at its first test). True when an attack started.
    /// </summary>
    public bool NpcBoomerangBack(string thrower, string? target)
    {
        ArgumentNullException.ThrowIfNull(thrower);
        if (thrower == Pc || thrower == target || !Walks(thrower)) return false;
        if (_session.Rules.Combat.NpcBoomerangEndsDialog && _scene.ConversationPartner() is { } partner) EndConversation(partner);
        if (!_session.QueryCombatMode(SessionCombatant.Critter(thrower)))
        {
            EnterCombatMode(thrower);
            // The hero is a critter too (Life names none for it).
            if (target is not null && (target == Pc ? Status(Pc) is { IsDead: false } : Life(target) is not null) && Combatant(target) is { } other && _session.QueryCombatRound() is not null
                && _scene.HeroCombatMode().World is { } world)
                _session.SetCombatTurn(_session.Version, other, world);
        }
        if (target is null || Status(target) is { IsDead: true }
            || !HeroAttackBackRules.CritterAttacksBack(_session.Rules.Combat, _session.QueryGoals(), thrower, AttackPose(thrower, _nowMs) is null, _scene.HeroAutoAttack(), _session.QueryCombatRound() is not null)) return false;
        var current = RunOf(thrower);
        var started = Started(thrower, current, AiExecutorRules.StartAttack(this, thrower, target, null, current));
        Trace(thrower).Reaction += started ? $" boomerang back: attacks {target}" : " boomerang back: no attack";
        return started;
    }

    // The PC's response (0x4A9AD0) to the other object, its attacker or its returning boomerang's target: first the dialog-end callback (0x5F848C → 0x5678D0, GT140: it ends the PC's dialog, whoever the partner
    // is), then the entry into combat mode (0x4B3F50); ARC-COMBAT-3665 (ATB1, ATB7, ATB8): only a hero that was out of combat mode enters it, and in a round (the one its entry started) the turn goes to the
    // other. ARC-COMBAT-3609 (ATB3–ATB6): whether the hero then attacks it: outside a round with auto attack on and a hero whose goals allow it, never an own follower in Steamwoven.
    private bool PcResponds(string? other, bool mayTakeTurn)
    {
        if (_scene.ConversationPartner() is { } partner) EndConversation(partner);
        var entry = HeroIntoCombatMode();
        if (other is null) return false;
        if (mayTakeTurn && entry is not null) PassTurnToAttacker(other, entry);
        return !HeroAttackBackRules.LetsFollowerPass(_session.Rules.Combat, PcLeader(other) == Pc) && HeroMayAttackBack();
    }

    // The hero's entry into combat mode (0x4B3F50): the context it ran with, or null without a hero or for one already in the mode. A refused entry (stunned, paralysed) still answers the context on
    // purpose: the caller does not use the entry's result, as the original (ATB7); a refusal starts no round.
    private SessionCombatModeContext? HeroIntoCombatMode(SessionCombatModeContext? with = null)
    {
        if (_session.QueryHero() is null || _session.QueryCombatMode(SessionCombatant.Hero)) return null;
        var context = (with ?? _scene.HeroCombatMode()) with { Entry = this };
        WriteCombatMode(Pc, true, context);
        return context;
    }

    // The PC victim's turn set (0x4A9AD0 → 0x4B6E70, ATB7): with a round running the attacker holds the turn; the Original setting also hands it to the hero's own follower (ATB8).
    // The entry's result is not used, as in the original; the round flag is read after it.
    private void PassTurnToAttacker(string attacker, SessionCombatModeContext entry)
    {
        if (entry.World is not { } world || _session.QueryCombatRound() is null) return;
        if (PcLeader(attacker) == Pc && !_session.Rules.Combat.OwnFollowerAttackTakesTurn) return;
        var passed = _session.SetCombatTurn(_session.Version, Combatant(attacker)!, world);
        Trace(attacker).Reaction += passed.Disposition == GameSessionDisposition.Changed ? " takes the turn" : $" turn not taken: {passed.Failure}";
    }
}
