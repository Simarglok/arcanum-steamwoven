using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-COMBAT-005: the hero's attack in the AREA view, in real time and without AI (no NPC fights back). In combat mode a left
// click on a living NPC attacks it, as the original's click does (ledger FA1–FA6): Shift makes it the "attempt attack" goal
// (here the same attack), a follower of the hero is attacked only with left Alt held, a corpse is looted only with Alt, and
// holding , . or / aims at the head, an arm or a leg. The hero walks (running, as every object approach) within its weapon's
// reach first, then plays its bare-handed attack ART at the rate of its Speed and weapon; the frame that shows the action
// frame runs the hit through the session (resolution, damage, experience), and with the auto-attack setting (on, the
// original's default) the attack starts again 5 ms after it ends while the target lives. A click elsewhere, the stick, a
// dialog, a quick load, the hero leaving combat mode (refused while the animation plays: the exit gate's attempt-attack test)
// or losing the ability to act stop it; a refused hit ends it. A companion (it moves with its own actor) is attacked like any
// follower, with left Alt (ARC-COMBAT-1945). The status line names the outcome; a killed NPC can be looted (Alt in combat mode, a plain click out of it).
public partial class TerrainViewerApp
{
    private AreaCombatHost? _combatHost;
    // ARC-WORLD-036: the effect rules of the hero's start tables, for the followers' effects (null without --hero).
    private Func<int, Arcanum.Data.Characters.EffectRule?>? _areaEffectRules;
    private string? _attackNotice;
    private AttackGoal? _attack;
    // Left Alt as the key events report it (a follower is attacked only with left Alt, FA2).
    private bool _leftAltHeld;
    // Tests set the held aim key and Shift that a native click would read from the keyboard.
    private HitLocation? _attackAimForSelfTest;
    // ARC-COMBAT-012: the line-of-fire smoke lends the hero a reach beyond 1 (no kit holds a reach weapon); the struck object is in
    // the hero's real reach.
    private int? _attackReachForSelfTest;
    // ARC-COMBAT-012: the entity the last line of fire struck instead of the goal's target.
    private string? _lineOfFireStruck;

    private int HeroReach(SessionHeroAttack? hero) => _attackReachForSelfTest ?? hero?.Range ?? 1;

    /// <summary>One attack goal: its target, the aim, and either the walk to reach it or the attack animation playing (or the
    /// 5 ms pause before the auto-attack repeat).</summary>
    private sealed class AttackGoal(AreaObjectRecord row, string entity, HitLocation? aim)
    {
        public AttackGoal(AreaCombatTarget target, SessionCritterCombat combat, HitLocation? aim) : this(target.Row, target.Entity, aim)
        {
            Target = target; Combat = combat;
        }

        public AttackGoal(AreaObjectAttackTarget target, HitLocation? aim) : this(target.Row, target.Entity, aim) => Object = target;

        // ARC-COMBAT-1941 (0x54ED30, the combat-mode table): a wall (type 0) is a target of the Alt click; its hit takes nothing (OD1), so it has no baseline (no <see cref="Object"/>).
        public AttackGoal(AreaObjectRecord wall, HitLocation? aim) : this(wall, WallEntity(wall), aim) => Wall = true;

        // The goal's identity: the source index alone is only unique inside one sector, so the sector is part of it. The floater and the line-of-fire log keep their own short id (<see cref="WallFloaterId"/>).
        public static string WallEntity(AreaObjectRecord wall) => $"wall:{wall.Key.Sector}:{wall.Key.SourceIndex}";

        public static string WallFloaterId(AreaObjectRecord wall) => $"wall:{wall.Key.SourceIndex}";

        /// <summary>The target is a wall.</summary>
        public bool Wall { get; }

        public AreaObjectRecord Row { get; } = row;
        public string Entity { get; } = entity;
        // ARC-COMBAT-005: an NPC target with its combat values; ARC-COMBAT-008: an object target instead.
        public AreaCombatTarget? Target { get; }
        public SessionCritterCombat? Combat { get; }
        public AreaObjectAttackTarget? Object { get; }
        public HitLocation? Aim { get; } = aim;
        public AreaAttackPlayer? Player { get; set; }
        public int Octant { get; set; }
        /// <summary>ARC-RENDER-039: the playing animation (20 attack, 21 low attack, 14 throw) and the action that draws it (the attack
        /// for a repaired low attack).</summary>
        public int Animation { get; set; } = Arcanum.Simulation.Equipment.WeaponArtRules.AttackAnimation;
        public ActorDiagnosticAction Action { get; set; } = ActorDiagnosticAction.Attack;
        public int Attacks { get; set; }
        // The walks to the target this click made (Steamwoven's cap of three: a walk that arrived and still left the target out of reach is not tried again and again).
        public int Approaches { get; set; }
        // The last hit ended the goal (refused, or the resolver refused the attack): no repeat follows.
        public bool Stop { get; set; }
        // ARC-COMBAT-008: the last hit broke the object: no repeat follows.
        public bool Broke { get; set; }
        // ARC-COMBAT-015: the walk stopped at a clear shot (Steamwoven, EX9), and the cell last tested on the walk (ARC-DEV-181: the attack goal's walk asks the viewer at each cell it commits to).
        public bool ClearShotStop { get; set; }
        public CellCoord? TestedCell { get; set; }
        // ARC-DEV-270 (GS26, GS27): the click had Shift, so the hero attacks from where it stands (goal 19 with run flag 0x100) and walks no approach.
        public bool NoWalk { get; set; }
    }

    /// <summary>An attack animation is playing (the exit gate's attempt-attack test).</summary>
    private bool AttackPlaying => _attack?.Player is { Playing: true } || ThrowPlaying;

    private bool AttackMapActive => _combatHost is not null && _areaSession is not null && _readyMode == TerrainViewerMode.Area
        && _combatHost.Covers(CurrentAreaMap);

    private void BindAreaCombat(AreaInventoryHost host)
    {
        CancelAreaAttack(null); CancelSpellCast(null); ClearAreaProjectiles("the map changed"); _combatHost = WorldAssembly.Combat(host, () => _areaSession, CombatPrototype); _attackNotice = null; _spellCasterStamp = null;
    }

    // ARC-WORLD-106: a made item's prototype fields for the NPC combat host, from the barter data (null while it loads).
    private Arcanum.Data.Combat.CombatFields? CombatPrototype(int prototype)
    {
        AdoptBarterData();
        return _barterData?.Data?.Prototype(prototype);
    }

    // ARC-DEV-119 (MIG9 S5c): the window move of one session keeps the map's AI host (the combat host it gets is the next window's, bound by AreaAiHostNow's rebind); its
    // casting runs end here, while the cast host they were charged on is still the shown one. Any other unbinding (a map change, a load, a leave) retires it.
    private void UnbindAreaCombat()
    {
        // The publish unbinds twice, the second time after the scene's teardown cleared _areaSession; a session that is not the host's shows in the stamp (AreaAiHostNow builds again).
        if (_aiKeepAcrossWindowMove && _aiHost is { } kept && (_areaSession is null || ReferenceEquals(kept.Session, _areaSession))) kept.ReleaseCasts();
        else { RetireAiHost(); _aiHostStamp = null; }
        CancelAreaAttack(null); CancelSpellCast(null); ClearAreaProjectiles("the map changed"); _combatHost = null; _attackNotice = null; _spellCasterStamp = null;
    }

    private static long Milliseconds(SimulationTime time) => (long)(time.Value.Numerator * 1000 / time.Value.Denominator);
    // ARC-DEV-125: the clock of the rules the hero's systems and the animations run on (the frame's world milliseconds in play).
    private long WorldMilliseconds() => Milliseconds(WorldTime);

    /// <summary>Tracks left Alt from the key events (the mouse event only says that some Alt is held).</summary>
    private void TrackAttackModifiers(InputEventKey key)
    {
        if (key.Keycode == Key.Alt && key.Location != KeyLocation.Right) _leftAltHeld = key.Pressed;
    }

    // A key-up lost to a focus change cannot leave left Alt held: Alt must still be down.
    private bool LeftAltHeld => _leftAltForSelfTest || _leftAltHeld && Godot.Input.IsKeyPressed(Key.Alt);
    // Tests set the left Alt a native click would read from the keyboard.
    private bool _leftAltForSelfTest;

    /// <summary>ARC-COMBAT-005: a companion of the shown map (it moves with its own actor); attacking one is not ready.</summary>
    private bool IsAreaCompanion(AreaObjectKey key) => _areaCompanions?.Companions.Any(c => c.Speaker.Row.Key == key) == true;

    private HitLocation? HeldAim()
    {
        if (_attackAimForSelfTest is { } aim) return aim;
        if (Godot.Input.IsPhysicalKeyPressed(Key.Comma)) return HitLocation.Head;
        if (Godot.Input.IsPhysicalKeyPressed(Key.Period)) return HitLocation.Arm;
        if (Godot.Input.IsPhysicalKeyPressed(Key.Slash)) return HitLocation.Leg;
        return null;
    }

    /// <summary>The NPC under the screen point while the hero is in combat mode (ARC-UI-005 pick), or null.</summary>
    private AreaCombatTarget? CombatTargetAt(Vector2 screen) =>
        AttackMapActive && HeroInCombatMode && AreaObjectAtScreen(screen) is { } key ? AreaTargetOf(key) : null;

    /// <summary>ARC-DEV-076 (MIG3): the NPC drawn as <paramref name="key"/> by identity: a row of a held map, else a companion carried
    /// here whose home map is not held (asked by its entity, which reads that map once).</summary>
    private AreaCombatTarget? AreaTargetOf(AreaObjectKey key) =>
        _combatHost!.Target(_areaSession!, key)
        ?? (_areaCompanions?.Companions.FirstOrDefault(c => c.Key == key) is { } visitor ? _combatHost.Target(_areaSession!, visitor.Entity) : null);

    /// <summary>
    /// ARC-COMBAT-1944 (VC62): out of combat mode, a living NPC whose first run is an attack aimed at the hero or, through the leader chain, a follower puts the hero into combat mode
    /// before the click resolves, even when the decision then builds nothing. The click rules decide (<see cref="HeroClickRules.Decide"/>: <c>EntersCombatMode</c>); the hero's own refusals (stoned, stunned, dead) keep it out.
    /// True when the hero entered combat mode (the caller's attack branch then takes the press).
    /// </summary>
    // (The original does it before the type switch of its click decision, 0x54ED30.)
    private bool EnterCombatModeForAttacker(Vector2 screen, bool alt, bool shift)
    {
        if (HeroInCombatMode || !AttackMapActive || _areaSession is not { } session || _combatHost is null || session.QueryHero() is null) return false;
        if (AreaObjectAtScreen(screen) is not { } key || AreaTargetOf(key) is not { } target) return false;
        var facts = new HeroClickFacts(HeroActing(session), false, false, false, false, HeroClickTarget.Critter, TargetDead: target.Dead,
            TargetAttacksHero: NpcAttacksHero(session, target.Entity), Alt: alt, Shift: shift);
        if (!HeroClickRules.Decide(facts).EntersCombatMode) return false;
        ToggleCombatMode();
        GD.Print($"ARC-COMBAT-1944 click on an attacker entered combat mode target={target.Entity} in={HeroInCombatMode}");
        return HeroInCombatMode;
    }

    /// <summary>ARC-COMBAT-1943: the hero's Body of Air (spell flag 0x4) and polymorph (0x20000) flags the click rules read (what the spells wrote on the hero; false with no session).</summary>
    private (bool BodyOfAir, bool Polymorphed) HeroClickSpells()
    {
        if (_areaSession is not { } session) return default;
        var spell = session.QueryObjectFlags(SessionSpellCaster.Hero).Spell(0);
        return ((spell & SessionSpellCaster.BodyOfAirSpellFlag) != 0, (spell & SessionSpellCaster.PolymorphedSpellFlag) != 0);
    }

    /// <summary>ARC-COMBAT-1943 (the hero click decision): a click that would attack while the hero is in Body of Air builds no goal and shows line 25 of intgame.mes in the message bar (text kind 6). True when the hero is in that form.</summary>
    private bool RefuseAttackInBodyOfAir()
    {
        if (!HeroClickSpells().BodyOfAir) return false;
        ShowBodyOfAirMessage();
        return true;
    }

    /// <summary>The last line 25 shown for a refused attack (the smoke reads it: a hover-kind entry is not stored in the log).</summary>
    private string? _bodyOfAirLine;

    private void ShowBodyOfAirMessage()
    {
        var line = (_gameBarContent?.Texts ?? AreaGameBarTexts.Project("no game bar")).Text(AreaGameBarTexts.BodyOfAirMessage);
        _bodyOfAirLine = line;
        PostMessage(AreaMessageEntry.Text(AreaMessageKind.Hover, line), "body of air");
        GD.Print($"ARC-COMBAT-1943 body-of-air attack refused line=\"{line}\"");
        RefreshAreaStatus();
    }

    /// <summary>ARC-COMBAT-1944: the NPC's first run attacks the hero, or a creature whose chain of PC leaders ends at the hero (the goal table's first-run-attacks test, compared through the PC leader).</summary>
    private static bool NpcAttacksHero(GameSessionOwner session, string npc) =>
        session.QueryGoals().FirstRunAttacks(npc, AreaHeroRunsHost.Hero, id =>
        {
            try { return session.QueryPcLeader(id); }
            catch (ArgumentException) { return null; } // an id that is no session entity has no leader
        }) is not null;

    /// <summary>A guarded left press (see <c>WorldRouteClick</c>) in combat mode on an NPC: true when the press belongs to combat
    /// (an attack, a refused one). ARC-INPUT-1937: with no Alt key held the pick has already seen through the followers and the dead, so a corpse or follower reaches here only with an Alt key (a corpse with Alt is looted, a follower attacked with left Alt; right Alt gets the refusal below, FA2).</summary>
    private bool TryAreaAttack(Vector2 screen, bool alt, bool shift = false)
    {
        // ARC-COMBAT-008: an object is attacked only with Alt held (ledger OD14); without it the click uses the object as out of combat.
        if (CombatTargetAt(screen) is not { } target) return alt && TryAreaObjectAttack(screen, shift);
        return AttackCritterClick(target, alt, shift);
    }

    /// <summary>
    /// The combat-mode click on the NPC <paramref name="target"/> (a press on its body, or ARC-COMBAT-1945 the release over a follower's portrait, 0x56A9D0 → 0x54EA80 → 0x54ED30): true when the click belongs to combat (an attack, a
    /// refused one). A follower, a companion that moves with its own actor included, is attacked only with left Alt held.
    /// </summary>
    private bool AttackCritterClick(AreaCombatTarget target, bool alt, bool shift)
    {
        // FA6: a hero that cannot act (stoned, stunned, paralysed, unconscious, dead) does nothing with the click.
        if (_areaSession!.QueryHeroLife() is not { Status.IsActive: true })
        {
            _attackNotice = "the hero cannot act";
            RefreshAreaStatus();
            return true;
        }
        if (target.Dead)
        {
            // FA3: a corpse in combat mode is looted with Alt; the no-Alt branch is never reached (the pick sees through the corpse, ARC-INPUT-1937).
            if (alt) return false;
            _attackNotice = "a corpse in combat mode: Alt+click loots it";
            RefreshAreaStatus();
            return true;
        }
        if (target.Follower && !LeftAltHeld)
        {
            _attackNotice = "a follower is attacked only with left Alt held";
            RefreshAreaStatus();
            return true;
        }
        // ARC-COMBAT-1943: the Body of Air test sits after the follower's Alt test, on the way to the attack goal.
        if (RefuseAttackInBodyOfAir()) return true;
        if (target.Build.Combat is not { } combat)
        {
            _attackNotice = $"cannot attack: {target.Build.Failure}";
            GD.Print($"ARC-COMBAT-005 attack refused build={target.Build.Failure}");
            RefreshAreaStatus();
            return true;
        }
        // ARC-COMBAT-2524 (RH2, TW1, TW11): the attack start of a "default throws" weapon starts the throw goal at the critter's location instead of the attack goal.
        if (HeroTakesDefaultThrow())
        {
            ClickDefaultThrow(TryDefaultThrowClick(target), target.Entity);
            return true;
        }
        CancelTalkApproach("an attack replaced it"); CancelAreaUseApproach("an attack replaced it"); CancelInventoryApproach("an attack replaced it");
        // ARC-COMBAT-1949 (VC62): the same target clicked again goes through the start branch of 0x54ED30 (an equal goal is ignored with the auto attack option on, queued beneath the running attack with it off).
        if (_attack is { } running && running.Entity == target.Entity && !running.Stop) { RepeatAttackClick(running, shift); return true; }
        CancelAreaAttack(null);
        _attack = new(target, combat, HeldAim()) { NoWalk = shift };
        StartAttackGoal(_attack);
        return true;
    }

    /// <summary>
    /// ARC-COMBAT-1949 (VC62): a left click on the target the hero already attacks. The click is an <see cref="ObjectClickRequest"/> like the first one: the start branch of 0x54ED30 ignores it with the auto attack option on (an equal
    /// goal is queued; 18 and 19 count as equal, so a Shift click on a plain attack's target is ignored too), queues a repeated attack beneath the running one with the option off, or (the run's top goal being idle, or the run gone) restarts it,
    /// which carries the click's Shift into the viewer's goal. The goal the viewer holds stays: its ports find it by the target.
    /// </summary>
    private void RepeatAttackClick(AttackGoal running, bool shift)
    {
        var request = HeroRequests.Apply(new ObjectClickRequest(AttackTargetOf(running), Alt: running.Object is not null || running.Wall, Shift: shift));
        GD.Print($"ARC-COMBAT-1949 attack-repeat outcome={request.Outcome} start={request.Start} target={running.Entity}");
        if (request.BodyOfAirMessage) ShowBodyOfAirMessage(); // ARC-COMBAT-1943: the hero turned into air under a running attack: the repeated click shows line 25.
        // A run the click started again carries the click's Shift and begins from nothing (as StartAttackGoal sets the goal up); a queued attack or an ignored click leaves the goal as it is.
        if (request.Outcome == HeroRequestOutcome.Done && request.Start is Arcanum.Simulation.Goals.HeroClickStart.InterruptAndStart or Arcanum.Simulation.Goals.HeroClickStart.Start)
        {
            running.NoWalk = shift; running.ClearShotStop = false; running.TestedCell = null;
        }
    }

    /// <summary>ARC-COMBAT-3862, ARC-COMBAT-3981 (ledger ATB5, TA2): whether an attack of the hero, started by the click or by the attack-back, takes the default-throw branch
    /// (<see cref="Arcanum.Simulation.Ai.HeroAttackBackRules.TakesDefaultThrow"/> over the wielded weapon). Once taken, no attack goal starts, whether or not the throw does.</summary>
    private bool HeroTakesDefaultThrow() =>
        Arcanum.Simulation.Ai.HeroAttackBackRules.TakesDefaultThrow(HeroDefaultThrowWeight() is not null,
            _areaSession?.QueryEquipment().Worn.FirstOrDefault(w => w.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon)?.Item);

    /// <summary>ARC-COMBAT-3981 (0x54ED30): the click's default-throw branch returns whatever the throw starter answers: the running attack and the approaches stay as they are. A started or refused
    /// throw says so on its own line; a throw with no item to query (or the cursor holding another item) says it here.</summary>
    private static void ClickDefaultThrow(bool taken, string target)
    {
        if (!taken) GD.Print($"ARC-COMBAT-3981 attack-click target={target} default-throw not started, no attack");
    }

    // ARC-COMBAT-008: the attackable objects of the shown map, rebuilt when the map or its portals are bound again.
    private AreaObjectTargets? _objectTargets;
    private object? _objectTargetsStamp;

    private AreaObjectTargets? ObjectTargets()
    {
        // The exterior and the cave have no session portals (map mode binds them): their containers and scenery are targets all the same.
        if (!AttackMapActive || _readyArea is not { } area) return null;
        var stamp = (area, (object?)_areaPortals);
        if (!Equals(stamp, _objectTargetsStamp))
        {
            var inventory = _inventoryHost?.Maps.FirstOrDefault(m => m.RuntimeMap == area.Snapshot.RuntimeMap);
            _objectTargets = _areaPortals is { } portals ? AreaObjectTargets.From(area.Snapshot, portals, inventory)
                : new AreaObjectTargets(area.Snapshot.RuntimeMap, area.Snapshot.Objects, new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), inventory);
            _objectTargetsStamp = stamp;
            GD.Print($"ARC-COMBAT-008 object-targets map={_readyMapName} objects={_objectTargets.Count}");
        }
        return _objectTargets;
    }

    /// <summary>ARC-COMBAT-008: a guarded left press with Alt in combat mode on a door, window, container, scenery or (ARC-COMBAT-1941) a wall, Shift picking the attempt attack without a walk: the original's click
    /// gives these the attack goal (ledger OD14; an item on the ground is picked up and a trap walked to, as without combat mode): true
    /// when the press belongs to combat.</summary>
    private bool TryAreaObjectAttack(Vector2 screen, bool shift = false) =>
        AttackMapActive && HeroInCombatMode && AreaObjectAtScreen(screen) is { } key && AreaObjectAttackClick(key, shift);

    /// <summary>The Alt attack click on the object <paramref name="key"/> once the press picked it (<see cref="TryAreaObjectAttack"/>): true when the click belongs to combat.</summary>
    private bool AreaObjectAttackClick(AreaObjectKey key, bool shift)
    {
        if (!AttackMapActive || !HeroInCombatMode) return false;
        AreaObjectAttackTarget? target = ObjectTargets()?.Target(_areaSession!, key, AreaTrapped);
        // ARC-COMBAT-1941 (VC62): a wall is no object target (it has no damage baseline) but takes the attack goal all the same.
        var wall = target is null && _readyArea?.Snapshot.Objects.FirstOrDefault(o => o.Key == key) is { Type: 0, WorldX: not null, WorldY: not null } row ? row : null;
        if (target is null && wall is null || target?.Kind is Arcanum.Simulation.Combat.DamageableObjectKind.Item or Arcanum.Simulation.Combat.DamageableObjectKind.Trap)
            return false;
        if (_areaSession!.QueryHeroLife() is not { Status.IsActive: true })
        {
            _attackNotice = "the hero cannot act";
            RefreshAreaStatus();
            return true;
        }
        // ARC-COMBAT-1943 (0x54ED30): a polymorphed hero's click on a container is refused silently before the Alt attack; Body of Air then refuses every attack goal with line 25.
        if (target?.Kind == Arcanum.Simulation.Combat.DamageableObjectKind.Container && HeroClickSpells().Polymorphed) return true;
        if (RefuseAttackInBodyOfAir()) return true;
        // ARC-COMBAT-2735 (RH2, TW1): a "default throws" weapon throws at the object's location, never at the object (the attack start builds the throw goal for any attacker target).
        if (HeroTakesDefaultThrow())
        {
            var struck = target?.Entity ?? AttackGoal.WallEntity(wall!);
            ClickDefaultThrow(TryDefaultThrowObjectClick(target?.Row ?? wall!, struck), struck);
            return true;
        }
        if (target?.Refusal is not null)
        {
            _attackNotice = $"cannot attack: {target.Refusal}";
            GD.Print($"ARC-COMBAT-008 object-attack refused entity={target.Entity} detail={target.Refusal}");
            RefreshAreaStatus();
            return true;
        }
        CancelTalkApproach("an attack replaced it"); CancelAreaUseApproach("an attack replaced it"); CancelInventoryApproach("an attack replaced it");
        var entity = target?.Entity ?? AttackGoal.WallEntity(wall!);
        // ARC-COMBAT-1949 (VC62): the same target clicked again goes through the start branch of 0x54ED30, as for a creature.
        if (_attack is { } running && running.Entity == entity && !running.Stop) { RepeatAttackClick(running, shift); return true; }
        CancelAreaAttack(null);
        _attack = target is not null ? new(target, HeldAim()) { NoWalk = shift } : new(wall!, HeldAim()) { NoWalk = shift };
        StartAttackGoal(_attack);
        return true;
    }

    /// <summary>ARC-COMBAT-008: the hit on an object at the action frame, through the session; the view then redraws what the hit
    /// destroyed, busted or switched off.</summary>
    private void RunObjectAttackHit(AttackGoal goal, AreaObjectAttackTarget target, int distance)
    {
        var owner = _areaSession!;
        // ARC-COMBAT-011: the object as it is now, its use script's trap included (a use may have changed the script).
        if (ObjectTargets()?.Target(owner, target.Row.Key, AreaTrapped) is { Refusal: null } now) target = now;
        // ARC-COMBAT-016: with a projectile art the shot flies and strikes on arrival (ledger PF1).
        var flight = ShotFlight(owner.QueryHeroAttack());
        var struckEntity = target.Entity;
        var weaponBefore = HeroWeaponPrototype(owner, null); // the context's weapon, read before the strike (a thrown or broken weapon leaves the hand)
        var result = owner.AttackObject(owner.Version, target.Attack(distance, goal.Aim, AreaCombatHost.HeroWorn(owner, _areaKitDurability)) with
        {
            // ARC-DEV-261 (GT198): the struck object's taking-damage script, with the hero as the attacker.
            TakingDamage = () => TakingDamageGoesOn(struckEntity, SessionSpellCaster.Hero),
            HitScripts = HeroHitScripts(struckEntity), ArmourScripts = HeroArmourScripts(struckEntity),
            DropMap = AreaDropMapNow(), Flight = flight is not null,
            // ARC-COMBAT-017: a weapon that "default throws" leaves the hand and flies (ledger RH2).
            Throw = flight is null ? null : HeroThrow(goal),
        });
        goal.Attacks++;
        goal.Stop = result.Disposition == GameSessionDisposition.Rejected || result.Resolution?.Refusal is { } refusal && refusal != AttackRefusal.None;
        HeroSwingEffect(goal, result.Disposition, result.Resolution?.Refusal, weaponBefore);
        if (result.Shot is { } shot)
        {
            // ARC-COMBAT-018: a bow at expert shoots two projectiles on the same line.
            foreach (var projectile in result.Shots) LaunchProjectile(goal, projectile, flight!.Value, result.Resolution!, target.Row, null, target, null, weaponBefore);
            // ARC-COMBAT-017: a throw is the throw goal, not the attack goal: nothing repeats it (ledger TW1).
            if (owner.QueryThrownShot(shot) is not null) goal.Stop = true;
            if (result.Life is null) { SyncAreaInventory(); RefreshAreaStatus(); return; }
        }
        // ARC-DEV-260: a ranged weapon with no missile art resolves at once but is still a ranged attack (its trap has no triggerer, OD4).
        FinishObjectHit(goal, target, result, RangedPath(owner.QueryHeroAttack()));
    }

    /// <summary>What follows an attack on a non-critter object (at once, or when a projectile struck it): the goal's break, the status
    /// line, a stun's end and the inventory.</summary>
    private void FinishObjectHit(AttackGoal? goal, AreaObjectAttackTarget target, SessionObjectAttackResult result, bool ranged = false, bool byHero = true, string? attacker = null)
    {
        var owner = _areaSession!;
        // ARC-COMBAT-1720: a weapon the wear broke is replaced at once (0x4B5580 → 0x4B83E0); an object has no magnetic inversion.
        if (byHero) HeroWeaponWornOut(result.Wear, target.Row, false);
        // ARC-COMBAT-1738 (0x4B3170 → 0x4B83E0): the ammunition check refused the attack, so the best weapon for the target is wielded.
        if (byHero) HeroOutOfAmmunition(result.Resolution?.Refusal, target.Row, false);
        // A blocker the line of fire struck instead (ARC-COMBAT-012) does not end the goal on the clicked target when it breaks.
        if (goal is not null && target.Row.Key == goal.Row.Key)
            goal.Broke = result.Object?.Broken == true || result.Item?.Break is Arcanum.Simulation.Items.ItemBreakStep.Broken or Arcanum.Simulation.Items.ItemBreakStep.Deleted;
        _attackNotice = AreaObjectTargets.Describe(result);
        FloatObjectAttack(result, target.Entity, target.Row, attacker);
        GD.Print($"ARC-COMBAT-008 object-attack-hit target={target.Entity} disposition={result.Disposition} failure={result.Failure}"
            + $" outcome={result.Resolution?.Outcome} damage={result.Object?.Damage}/{result.Item?.Condition?.Damage} break={result.Object?.Break}/{result.Item?.Break}"
            + $" host={result.Host} step={result.StepFailure} wear={string.Join(",", result.Wear?.Steps.Select(s => $"{s.Kind}:{s.Entity}:{s.Amount}:{s.Skip}") ?? [])}"
            + $" crit={AreaCombatHost.Criticals(result.Resolution, result.Criticals)}");
        if (byHero && result.Life is { } self && self.Events.HasFlag(LifeEvents.Stunned)) HeroStunned(owner);
        // ARC-DEV-260: the object's trap and its BUST script (the hero is the breaker; a ranged attack sets the trap off with no triggerer), then the hits their effects dealt.
        RunObjectBreakSteps(target.Row, result.Host, byHero, ranged);
        // ARC-AI-2084 (0x4B4390 → 0x4AEE50): after the break, the guards near a portal, container or scenery see or hear the hero's or a player character's follower's attack on it.
        if ((byHero ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : attacker) is { } witnessed) WitnessesOfObjectHit(target.Entity, target.Row, result.Host, witnessed);
        LogObjectHits();
        LogItemHits();
        SyncAreaInventory();
        RefreshAreaStatus();
    }

    /// <summary>ARC-COMBAT-010: the shown map as a drop reads it now: the step evidence with the doors' runtime passage, the map's
    /// rows less what the session destroyed or switched off, the dead as the session and the map data know them, and the hero's and
    /// the companions' live cells. Null without the actor.</summary>
    private AreaDropMap? AreaDropMapNow()
    {
        if (_worldActor.Session is not AreaGridSession session || _readyArea is not { } area || _areaSession is not { } owner) return null;
        var occupancy = AreaPcOccupancy() ?? AreaOccupancy.None;
        static CellCoord World(AreaGridSession s, CellCoord chart) { var w = s.Chart.ToWorld(chart); return new(checked((int)w.X), checked((int)w.Y)); }
        var live = occupancy.Occupied.Select(c => World(session, c)).Append(World(session, session.State.CommittedCell)).ToHashSet();
        // ARC-DEV-371: the critters the session created stand on their cells as the map's critters do (a created critter has no row in the map's objects).
        foreach (var made in owner.QueryCreatedObjects(new SessionMapId(CurrentAreaMap))) if (made.Kind == SessionCreatedKind.Critter) live.Add(made.Cell);
        var gone = ObjectTargets()?.Gone(owner) ?? new HashSet<AreaObjectKey>();
        var map = CurrentAreaMap;
        return new(session.Snapshot, area.Snapshot.Objects, occupancy.Moved, live, row => gone.Contains(row.Key),
            row => AreaCritterDead(owner, map, row), session.Portals);
    }

    // Whether a critter row is dead in the session or its map data (a drop's and a line of fire's dead test).
    private bool AreaCritterDead(GameSessionOwner owner, int map, AreaObjectRecord row) => AreaCritterDead(owner, map, row.Key);

    private bool AreaCritterDead(GameSessionOwner owner, int map, AreaObjectKey key) =>
        _combatHost?.Target(owner, map, key) is { } target &&
            (target.Dead || target.Build.Combat is { } combat && owner.QueryLife(combat.Target).View?.Status.IsDead == true);

    /// <summary>ARC-WORLD-073: whether a T0 critter record is dead in the session or its map data (the click route's critter checks).</summary>
    private bool AreaCritterDeadNow(AreaObjectKey key) => _areaSession is { } owner && AreaCritterDead(owner, CurrentAreaMap, key);

    /// <summary>ARC-WORLD-065: the shown map's objects the session destroyed or switched off (the same set while nothing changed);
    /// the original's object lists skip them, so they block no step (ledger FC1–FC3).</summary>
    private IReadOnlySet<AreaObjectKey> AreaRemovedObjects() =>
        _areaSession is { } session && ObjectTargets() is { } targets ? targets.Gone(session) : NoRemovedObjects;

    private static readonly IReadOnlySet<AreaObjectKey> NoRemovedObjects = new HashSet<AreaObjectKey>();

    // ARC-RENDER-3126: one object's membership of AreaRemovedObjects, without walking every object of the map.
    private bool AreaIsRemoved(AreaObjectKey key) => _areaSession is { } session && ObjectTargets() is { } targets && targets.IsGone(session, key);
    private (IReadOnlySet<AreaObjectKey> Removed, AreaOccupancy Value)? _removedOnlyOccupancy;

    /// <summary>ARC-WORLD-016/065: the PC's live overlay: the companions' (which moves the removed objects too), or with no
    /// companions the removed objects alone (null when there are none).</summary>
    private AreaOccupancy? AreaPcOccupancy() => WithSwitchedOn(WithAiMovers(CompanionPcOccupancy()));

    // ARC-WORLD-092: the AI's moved NPCs are added by WithAiMovers.
    private AreaOccupancy? CompanionPcOccupancy()
    {
        if (_areaCompanions is { } group) return group.OccupancyForPc();
        var removed = AreaRemovedObjects();
        if (removed.Count == 0) return null;
        if (_removedOnlyOccupancy is { } known && ReferenceEquals(known.Removed, removed)) return known.Value;
        var value = AreaOccupancy.None.WithRemoved(removed);
        _removedOnlyOccupancy = (removed, value);
        return value;
    }

    /// <summary>ARC-COMBAT-011: whether a row's use script is a trap (OD6), through the shown map's use-script host; false without
    /// script content (the status line then cannot say that a trap goes off).</summary>
    private bool AreaTrapped(AreaObjectRecord row) => _readyArea is { } area && UseScriptHost(area.Snapshot)?.IsTrap(row) == true;

    /// <summary>
    /// ARC-DEV-187 (MIG13 S13a): the hero's stun is its goal 57 on the table (the session starts it with the life step, which interrupts the hero's other runs; the hero host's step ends it and clears the bit): nothing to do here
    /// when the run exists; without one (no hero host, or the start was refused) the bit ends at once as before.
    /// </summary>
    private void HeroStunned(GameSessionOwner owner)
    {
        if (HeroRunsHost()?.StunRun is not null) { GD.Print("ARC-DEV-187 hero stun is a run of the table"); return; }
        EndStun(owner, SessionLifeTarget.Hero, "hero");
    }

    /// <summary>ARC-DEV-187: the stun goal's end node for the hero: the stunned bit is cleared (idempotent).</summary>
    internal void HeroStunEnded()
    {
        if (_areaSession is not { } owner) return;
        var cleared = owner.ClearStun(owner.Version, SessionLifeTarget.Hero);
        // ARC-COMBAT-1741: the hero shows its standing art again (the stun nodes wrote the stunned art).
        _aiHost?.ClearHeroArt();
        if (cleared.Disposition == GameSessionDisposition.Changed) GD.Print("ARC-DEV-187 hero stun ended by its goal");
    }

    // ARC-COMBAT-009: the original keeps a critter stunned while its stun animation (goal 57) runs. ARC-COMBAT-1741: the viewer plays it where the body's art has it; this fallback ends the stun at once
    // for a stun with no run (no AI host or hero host, or the start refused), as the session's contract has it for an animation that could not start.
    private static void EndStun(GameSessionOwner owner, SessionLifeTarget target, string who)
    {
        var cleared = owner.ClearStun(owner.Version, target);
        GD.Print($"ARC-COMBAT-009 stun-ended who={who} disposition={cleared.Disposition} (no stun run to play the animation)");
    }

    /// <summary>
    /// ARC-DEV-181 (MIG13 S12a): the hero's attack is goal 18 of the goal table (goal 19 once the target is in reach), started by the object click as the talk, the use and the pickup are: <see cref="HeroRequests"/> decides the goal
    /// (GS26), the host starts it (GS27). The goal's nodes test the reach, walk the hero within it (the walk goal 3 to the planner's approach cell) and swing; the hit, the animation, the action points and the repeat are the ports below.
    /// </summary>
    private void StartAttackGoal(AttackGoal goal)
    {
        if (_worldActor.Session is not AreaGridSession || _areaSession is null || HeroRunsHost() is null) { CancelAreaAttack("no actor"); return; }
        _attackOwner = _areaSession;
        goal.ClearShotStop = false; goal.TestedCell = null;
        var request = HeroRequests.Apply(new ObjectClickRequest(AttackTargetOf(goal), Alt: goal.Object is not null || goal.Wall, Shift: goal.NoWalk));
        GD.Print($"ARC-DEV-181 attack-click outcome={request.Outcome} goal={request.Click} target={goal.Entity}");
        if (request.Outcome != HeroRequestOutcome.Done) CancelAreaAttack(request.Click is Arcanum.Simulation.Goals.HeroClickGoal.Attack or Arcanum.Simulation.Goals.HeroClickGoal.AttemptAttack ? "the click was refused" : $"the click is {request.Click}");
    }

    /// <summary>
    /// ARC-COMBAT-3609 (the PC victim's response 0x4A9AD0, ledger ATB3–ATB5): the attacked hero attacks <paramref name="attacker"/> back (<see cref="HeroStartsAttackBack"/>). A dead attacker is not attacked.
    /// </summary>
    private void HeroAttacksBack(string attacker)
    {
        if (_areaSession is { } owner && _combatHost?.Target(owner, attacker) is { Dead: false, Build.Combat: { } combat } npc) HeroStartsAttackBack(new(npc, combat, null));
    }

    /// <summary>
    /// The response's attack (0x4A9AD0 → 0x434AE0 → 0x434B00), of an attacked hero and, ARC-COMBAT-3666, of a hero whose boomerang is back (a critter or an object): the attack starter, not the click's start
    /// branch: goal 18, never aimed, running by the always-run rule (0x4304C0), nothing in Body of Air; a "default throws" weapon throws itself (ARC-COMBAT-3982: never a spare) at the target's tile. The state is asked again here, after the notices
    /// before this one (the hit's stun, a first attacker's attack back), and the actions the viewer holds outside the goal table (a followed route, a turn, a held walk, a spell) count as the original's main runs. ARC-COMBAT-3667: behind the throw branch the
    /// start goes through <see cref="Arcanum.Simulation.Ai.HeroAttackBackRules.Start"/>: a refused start asks the critters on the hero's tile to step apart (0x4364D0), a tile sharer the finder
    /// names is asked to step aside (0x4363E0; the hero's combat-mode fidget normally keeps the finder from naming one). NOT READY: the default throw while the cursor holds another item.
    /// </summary>
    private void HeroStartsAttackBack(AttackGoal goal)
    {
        if (_areaSession is not { } owner || _worldActor.Session is not AreaGridSession || HeroRunsHost() is not { } runs || _combatHost is null || !HeroInCombatMode
            || _aiHost is not { } ai || !ReferenceEquals(ai.Session, owner) || !ai.HeroMayAttackBack()) return;
        if (_spellGoal is not null || _stickHeld || HeroTurning || _worldRoute is { Status: Arcanum.Simulation.Navigation.RouteFollowStatus.Following }) return;
        var bodyOfAir = HeroClickSpells().BodyOfAir;
        void CancelApproaches() { CancelTalkApproach("an attack replaced it"); CancelAreaUseApproach("an attack replaced it"); CancelInventoryApproach("an attack replaced it"); }
        // The starter's default-throw branch comes before its gate (ATB5), and once taken the starter never goes on to the attack (ARC-COMBAT-3862): whatever stops the viewer's throw, nothing else starts.
        // A "default throws" weapon throws through the game cursor here: while the cursor holds another item nothing is started (NOT READY: the original takes the weapon from its slot whatever the cursor
        // holds); nothing in Body of Air either. A weapon the remove check refuses does not take the branch.
        if (HeroTakesDefaultThrow())
        {
            if (bodyOfAir || (_gameCursorItem is { } held && held.Item != _defaultThrowCursorItem)) return;
            CancelApproaches();
            // A started or refused throw says so on its own line; a throw with no item to query says it here.
            if (!TryDefaultThrowStart(goal))
                GD.Print($"ARC-COMBAT-3862 attack-back target={goal.Entity} default-throw not started, no attack");
            return;
        }
        var run = Arcanum.Simulation.Goals.HeroInputRules.AlwaysRun(_alwaysRunOption, Godot.Input.IsKeyPressed(Key.Ctrl), _numLockRun);
        var equal = runs.StartContext(Arcanum.Simulation.Goals.HeroClickGoal.Attack, AttackTargetOf(goal)).EqualGoalQueued;
        var outcome = ai.HeroStartsAttack(runs.MayTalk, bodyOfAir, equal, () =>
        {
            CancelApproaches();
            CancelAreaAttack(null);
            _attack = goal;
            _attackOwner = owner;
            _mapFarGoal = null;
            var started = runs.Attack(AttackTargetOf(goal), run);
            if (!started) CancelAreaAttack(null);
            return started;
        });
        GD.Print($"ARC-COMBAT-3609 attack-back target={goal.Entity} run={run} started={outcome == Arcanum.Simulation.Ai.HeroAttackStart.Started} outcome={outcome}");
    }

    /// <summary>The target string the attack goal holds: the target's session entity (the viewer's one attack names it).</summary>
    private static string AttackTargetOf(AttackGoal goal) => "atk:" + goal.Entity;

    /// <summary>The attack the goal's string names (the one attack the hero has), or null. ARC-DEV-317: a restored attack run is adopted (<see cref="AdoptRestoredAttack"/>).</summary>
    private AttackGoal? AttackGoalOf(string target) => _attack is { } goal ? AttackTargetOf(goal) == target ? goal : null : AdoptRestoredAttack(target);

    // ARC-DEV-317 (MIG14 S9b): the session whose attacks the viewer has seen (clicked or adopted); an attack run of another session found with no attack held is one a load restored.
    private GameSessionOwner? _attackOwner;

    /// <summary>
    /// ARC-DEV-317 (MIG14 S9b): the attack a load restored. The run's target string names the session entity; the viewer's attack is rebuilt from it (an NPC with its combat values, an attackable object or a wall), with no aim (the
    /// held aim is the click's) and the Shift click's no-walk from the run's flag. A swing the save cut between its start and its hit (goal 19 at node 2) replays from its first frame without charging again: the hit comes at the
    /// restored step. A session the viewer has held an attack in adopts nothing (an attack it cancelled is not taken up again).
    /// </summary>
    private AttackGoal? AdoptRestoredAttack(string target)
    {
        if (_areaSession is not { } owner || ReferenceEquals(_attackOwner, owner) || !target.StartsWith("atk:", StringComparison.Ordinal) || HeroRunsHost()?.AttackRun is not { } run
            || run.Bottom.Target != target || _worldActor.Session is not AreaGridSession) return null;
        _attackOwner = owner;
        var entity = target["atk:".Length..];
        AttackGoal? goal = _combatHost?.Target(owner, entity) is { Build.Combat: { } combat } npc ? new(npc, combat, null)
            : ObjectTargets() is { } objects && objects.KeyOfEntity(entity) is { } key && objects.Target(owner, key, AreaTrapped) is { Refusal: null } thing ? new(thing, null)
            // ARC-COMBAT-1941: a wall the attack run names (its entity names the wall's sector and source index).
            : _readyArea?.Snapshot.Objects.Where(o => o.Type == 0 && o.WorldX is not null && o.WorldY is not null && AttackGoal.WallEntity(o) == entity).ToArray() is [{ } wall] ? new(wall, null) : null;
        if (goal is null) { GD.Print($"ARC-DEV-317 attack-adopt target={entity} refused (no target here)"); return null; }
        goal.NoWalk = (run.Flags & Arcanum.Simulation.Goals.GoalRunFlags.NoWalk) != 0;
        _attack = goal;
        if (run.Top is { Goal: Arcanum.Simulation.Goals.GoalType.AttemptAttack, Node: 2 } && _areaSession.QueryHeroAttack() is { } hero) BeginAttackAnimation(goal, hero, replay: true);
        GD.Print($"ARC-DEV-317 attack-adopt target={entity} top={run.Top.Goal}:{run.Top.Node} swing={goal.Player is not null}");
        return goal;
    }

    /// <summary>The hero walks to its attack target: the attack run holds a walk goal.</summary>
    internal bool AttackApproaching => HeroRunsHost()?.AttackWalking == true;

    // Self-test knobs (ARC-DEV-181): the line-of-fire smoke makes the goal's reach test pass although the line is blocked (as when the line changed after the test), so the hit meets the blocker.
    private bool _attackAlwaysInReachForSelfTest;

    /// <summary>ARC-DEV-181 (smokes): the click starts the goal, whose first step comes on the next table tick; the smoke ticks until the hero walks or swings, or the attack is over.</summary>
    internal void AttackSettleForSelfTest(int limit = 60)
    {
        for (var i = 0; i < limit && _attack is { Player: null } && !AttackApproaching; i++)
        {
            _areaSmokeTime++; SmokeTickHeroRuns();
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
        }
    }

    // ---- the ports of the attack goals (IAreaHeroRunsViewer) ----

    internal AiHeroAttackTarget? HeroAttackTarget(string target)
    {
        if (AttackGoalOf(target) is not { } goal || _areaSession is not { } owner || !AttackMapActive) return null;
        var (x, y) = LiveWorldCell(goal.Row);
        var tile = new CellCoord(checked((int)x), checked((int)y));
        // An object stays a target while the session draws it and the last hit did not break it (ARC-COMBAT-008).
        var now = goal.Combat is null ? null : AreaTargetOf(goal.Row.Key);
        var dead = goal.Wall ? false : goal.Combat is null ? goal.Broke || _objectTargets?.Target(owner, goal.Row.Key) is null
            : now?.Dead != false || owner.QueryLife(goal.Combat.Target).View?.Status.IsDead != false;
        return new(tile, dead);
    }

    internal bool HeroAttackPossible(string target)
    {
        if (AttackGoalOf(target) is null || _areaSession is not { } owner) return false;
        var hero = owner.QueryHeroAttack();
        if (hero is null) return AttackStopped("needs a hero (start with --hero)");
        if (!hero.Supported) return AttackStopped($"a {hero.Skill} weapon cannot attack yet");
        // ARC-COMBAT-019: no attack starts while the hero's boomerang is away (0x434B00).
        if (owner.QueryBoomerangInFlight()) return AttackStopped("the boomerang is still in flight");
        return true;
    }

    private bool AttackStopped(string why)
    {
        _attackNotice = "attack stopped: " + why;
        GD.Print("ARC-COMBAT-005 attack-cancel " + why);
        return false;
    }

    internal bool HeroInAttackReach(string target)
    {
        if (AttackGoalOf(target) is not { } goal || _areaSession is not { } owner || owner.QueryHeroAttack() is not { } hero || HeroRunsViewerTile() is not { } here) return false;
        return _attackAlwaysInReachForSelfTest || InAttackReach(goal.Row, here, hero);
    }

    private CellCoord? HeroRunsViewerTile()
    {
        if (_worldActor.Session is not AreaGridSession grid) return null;
        var state = grid.State;
        var cell = state.Segment is { } segment ? state.Phase == MovementPhase.Returning ? segment.From : segment.To : state.CommittedCell;
        return WorldTile(grid, cell);
    }

    internal CellCoord? HeroAttackApproachTile(string target)
    {
        if (AttackGoalOf(target) is not { } goal || _worldActor.Session is not AreaGridSession session || _areaSession?.QueryHeroAttack() is not { } hero) return null;
        var cell = session.Chart.ToWorld(session.State.CommittedCell);
        var distance = Chebyshev(goal.Row, (cell.X, cell.Y));
        var (x, y) = LiveWorldCell(goal.Row);
        // ARC-DEV-270: a Shift click walks no approach (run flag 0x100): the swing is from where the hero stands, or the attack ends.
        if (goal.NoWalk) { _attackBlockedNotice = $"Shift: the target is not in reach from here ({distance} cells)"; GD.Print("ARC-DEV-270 shift-attack no approach (run flag 0x100)"); return null; }
        if (goal.Approaches >= AttackApproaches) { _attackBlockedNotice = distance <= HeroReach(hero) ? "no clear shot at the target" : $"the target stays {distance} cells away"; return null; }
        // A new walk tests the clear shot afresh (the memo of the last walk's cell is stale after a repeat or a target that moved).
        goal.ClearShotStop = false; goal.TestedCell = null;
        if (AttackApproachCell(session, x, y) is not { } approach) { _attackBlockedNotice = distance <= HeroReach(hero) ? "no clear shot at the target and no approach" : $"the target is {distance} cells away and no route reaches it"; return null; }
        goal.Approaches++;
        SetObjectApproachGait();
        _attackNotice = distance <= HeroReach(hero) ? "walking to attack: no clear shot" : $"walking to attack: {distance} cells away";
        GD.Print($"ARC-COMBAT-005 attack-approach distance={distance} goal={approach}");
        RefreshAreaStatus();
        return WorldTile(session, approach);
    }

    private const int AttackApproaches = 3;

    // Why the attack could not begin (no ART for the body); null: it was not paid (the turn-based notice says).
    private string? _attackBeginNotice;

    // Why the last approach found no way (the attack's end says it).
    private string? _attackBlockedNotice;

    /// <summary>
    /// ARC-COMBAT-015 (EX9): on the ranged path, Steamwoven stops the walk to the target at the first cell the hero commits to from which the reach test passes (the started step still ends at its cell centre); the Original setting
    /// (<see cref="CombatAnomalyProfile.RangedApproachSkipsClearShot"/>) walks on to the approach's tile, as the original's callback does while the attack is possible. Asked by the attack's walk at each cell.
    /// </summary>
    internal bool HeroAttackWalkInReach(string target)
    {
        if (AttackGoalOf(target) is not { } goal || _areaSession is not { } owner || owner.Rules.Combat.RangedApproachSkipsClearShot
            || owner.QueryHeroAttack() is not { } hero || !RangedPath(hero) || _worldActor.Session is not AreaGridSession session) return false;
        var cell = session.State.CommittedCell;
        if (goal.TestedCell == cell) return goal.ClearShotStop;
        goal.TestedCell = cell;
        var world = session.Chart.ToWorld(cell);
        if (!InAttackReach(goal.Row, new(checked((int)world.X), checked((int)world.Y)), hero)) return false;
        goal.ClearShotStop = true;
        _clearShotStops++;
        GD.Print($"ARC-COMBAT-015 clear-shot stop at={world.X},{world.Y} target={goal.Entity}");
        return true;
    }

    internal Arcanum.Simulation.Ai.AiAttackSwing? HeroBeginAttack(string target)
    {
        if (AttackGoalOf(target) is not { } goal || _areaSession?.QueryHeroAttack() is not { } hero) return null;
        return BeginAttackAnimation(goal, hero);
    }

    internal void HeroAttackHit(string target)
    {
        if (AttackGoalOf(target) is { Player: not null } goal && _worldActor.Session is AreaGridSession session) RunAttackHit(goal, session);
    }

    /// <summary>The repeat test (0x429760, RT7) after the swing: a hero in combat mode with the auto-attack option outside a round, whose target is still there, attacks again; any other attack ends.</summary>
    internal bool HeroAttackRepeats(string target)
    {
        if (AttackGoalOf(target) is not { } goal || _areaSession is not { } owner) return false;
        _worldActor.AttackPose = null;
        goal.Player = null;
        var known = HeroAttackTarget(target);
        var repeats = !goal.Stop && RealTimeCombatRules.Repeats(new(HeroInCombatMode, true, _gameSettings.AutoAttack,
            owner.QueryCombatRound() is not null, known is null, known is { Dead: true }, false, false, false, owner.QueryBoomerangInFlight()));
        GD.Print($"ARC-COMBAT-005 attack-end target={goal.Entity} attacks={goal.Attacks} repeat={repeats}");
        // ARC-COMBAT-1949: a repeated click queued another attack beneath this one (the option off): the goal stays for the run's next frame, which swings at the same target.
        if (!repeats && HeroRunsHost()?.AttackQueuedBeneath != true) _attack = null;
        PublishWorldSelection(); RefreshAreaStatus();
        return repeats;
    }

    /// <summary>
    /// ARC-COMBAT-2736: a Shift use, loot or pickup out of reach ended at its first step (no-walk flag 0x100, GT148/GT213; the original says nothing). The status line that said the goal started says the hero stays where it is
    /// (the portal notice for a door or window, the inventory line for a loot or pickup, the use line for any other trigger object).
    /// </summary>
    internal void HeroClickNoWalkEnds(Arcanum.Simulation.Goals.GoalType goal, string target)
    {
        var line = goal switch
        {
            Arcanum.Simulation.Goals.GoalType.PickupItem => "Shift: no walk, the pickup ended before the item was reached",
            Arcanum.Simulation.Goals.GoalType.UseContainer => "Shift: no walk, the looting ended before the target was reached",
            _ => "Shift: no walk, the use ended before the target was reached",
        };
        if (goal is Arcanum.Simulation.Goals.GoalType.PickupItem or Arcanum.Simulation.Goals.GoalType.UseContainer) _inventoryStatus = line;
        else if (_areaDoors?.PortalOf(target) is not null) _portalNotice = line;
        else _areaUseStatus = line;
        RefreshAreaStatus();
    }

    /// <summary>An attack goal ends the run (the node says why): the attack is cleared and the status line says it.</summary>
    internal void HeroAttackEnds(string target, Arcanum.Simulation.Ai.AiExecutorReason reason)
    {
        if (AttackGoalOf(target) is not { } goal || _areaSession?.QueryHeroAttack() is not { } hero) return;
        var distance = _worldActor.Session is AreaGridSession session && session.Chart.ToWorld(session.State.CommittedCell) is var cell ? Chebyshev(goal.Row, (cell.X, cell.Y)) : 0;
        var why = reason switch
        {
            Arcanum.Simulation.Ai.AiExecutorReason.AttackBlocked => _attackBlockedNotice ?? (goal.NoWalk ? $"Shift: the target is not in reach from here ({distance} cells)" : distance <= HeroReach(hero) ? "no clear shot at the target" : $"the target stays {distance} cells away"),
            Arcanum.Simulation.Ai.AiExecutorReason.Unpaid => _attackBeginNotice ?? _turnBasedNotice,
            _ => null,
        };
        _attackBlockedNotice = null;
        ClearAttack(why);
    }

    /// <summary>The attack the hero has is over: nothing of it is left on the hero (its pose, its status).</summary>
    private void ClearAttack(string? why)
    {
        if (_attack is null) return;
        _attack = null;
        _worldActor.AttackPose = null;
        if (why is not null) { _attackNotice = "attack stopped: " + why; GD.Print("ARC-COMBAT-005 attack-cancel " + why); }
        if (_worldActor.Session is not null && _readyActorPlan is not null) PublishWorldSelection();
    }

    /// <summary>
    /// ARC-WORLD-073: the cell the attack's approach walks to, as the original's (ledger AP1–AP4, 0x4280D0): the shared request's route to
    /// the target's own tile with flag 0x1 and the walk's first budget, one step short of it, over the PC's steps with living critters
    /// blocking in and out of combat mode (the approach never sets the request's flag 0x10); null when it has no route (the attack ends).
    /// The cell is reachable by construction; the weapon's reach is tested when the walk ends (the ranged walk goes to the same cell).
    /// </summary>
    internal static CellCoord? AttackApproachCell(AreaGridSession session, long worldX, long worldY)
    {
        var routes = new AreaRouteSource(session.Snapshot, session.Chart, session.Occupancy, () => session.Portals?.Invoke());
        var target = session.Chart.ToChart(new(worldX, worldY));
        return RoutePlanner.PlanApproach(routes, session.State.CommittedCell, target) is { Outcome: RouteOutcome.Found } plan ? plan.Target : null;
    }

    /// <summary>Starts one attack animation: the clip from the attack ART (since ARC-RENDER-039 the low attack or the throw, as the
    /// original picks it) and the hero's Speed and weapon, the attack sound roll (a draw the original makes at every attack start), the
    /// facing toward the target.</summary>
    // ARC-DEV-317: <paramref name="replay"/> is a restored swing played again from its first frame: it was paid at its start before the save, so nothing is charged, and its start sound is not played again.
    private Arcanum.Simulation.Ai.AiAttackSwing? BeginAttackAnimation(AttackGoal goal, SessionHeroAttack hero, bool replay = false)
    {
        // ARC-RENDER-039: the attack, low attack or throw (WA4); a body without that ART does not attack (the original's goal fails, WA5).
        var animation = HeroAttackArt.Animation(hero.Skill, goal.Row, LyingAnimation(goal));
        if (HeroAttackArt.Clip(_worldActor.Profile, animation) is not var (action, art, rateTable))
        { _attackBeginNotice = $"the hero's body has no ART for attack animation {animation}"; return null; }
        // ARC-COMBAT-020: in a turn-based round the attack's start charges its action points (ledger CT2); refused, there is no attack.
        // ARC-UI-063: a "default throws" weapon starts the throw goal instead, which costs the throw's points (TT4).
        var throws = ShotFlight(hero) is not null && HeroThrow(goal) is not null;
        if (!replay && !ChargeHeroAction(throws ? _areaSession!.QueryHeroThrowCost() : TurnBasedRules.AttackCost(hero.WeaponSpeed), throws ? "throw" : "attack"))
        { _attackBeginNotice = null; return null; } // the unpaid attack kills the run (the goal says why through HeroAttackEnds)
        // ARC-RENDER-037: the rate is the art id's weapon slot's (the hero's body shows its weapon in combat mode, WA1): the attack ART's
        // (the throw's file drops the weapon, the art id keeps it).
        // ARC-MAGIC-052: a monster body's stand-in attack ART carries the weapon part 15 (no file names it), which is no weapon: it rates as no weapon.
        var weaponPart = (AttackArtWeapon)Arcanum.Simulation.Equipment.WeaponArtRules.Weapon(_worldActor.Profile.Attack!.Selector);
        var weapon = Enum.IsDefined(weaponPart) ? weaponPart : AttackArtWeapon.NoWeapon;
        var rate = RealTimeCombatRules.AttackFramesPerSecond(rateTable, weapon, Math.Clamp(hero.Speed, 1, RealTimeCombatRules.MaxStat),
            art.RawFramesPerSecond);
        var clip = new AttackClip(art.FramesPerGroup, art.ActionFrame, RealTimeCombatRules.AttackFramePauseMs(rate, hero.WeaponSpeed), weapon);
        var sound = replay ? new SessionRollResult(null, GameSessionFailure.None) : _areaSession!.Roll("combat.AttackSound", 1, RealTimeCombatRules.AttackSoundSides);
        var session = (AreaGridSession)_worldActor.Session!;
        var (tx, ty) = LiveWorldCell(goal.Row);
        var targetCell = session.Chart.ToChart(new(tx, ty));
        goal.Octant = AreaCombatHost.Facing(session.State.CommittedCell, targetCell) is { } facing ? DiagnosticGridActor.Octant(facing)
            : DiagnosticGridActor.RenderState(session.State).Facing;
        goal.Player = new AreaAttackPlayer(clip, WorldMilliseconds());
        goal.Animation = animation; goal.Action = action;
        _worldActor.AttackPose = (action, goal.Octant, 0);
        if (!replay) { PlayAttackStartSounds(sound.Roll?.Value); HeroWeaponEffect(WeaponHitEffectRules.Begin, goal.Octant, _areaSession is { } begun ? HeroWeaponPrototype(begun, null) : null); }
        GD.Print($"ARC-COMBAT-005 attack-start target={goal.Entity} weapon={weapon} animation={animation} drawn={action} art=0x{art.Selector:x8} frames={clip.Frames} action={clip.ActionFrame} pause={clip.PauseMs} rate={rate}"
            + $" sound={sound.Roll?.Value.ToString() ?? (replay ? "replay" : sound.Failure.ToString())} aim={goal.Aim?.ToString() ?? "none"}");
        PublishWorldSelection();
        // The goal's swing (the table waits for the action frame, the hit step, then the rest of the animation): the same schedule the player follows.
        var moments = RealTimeCombatRules.Schedule(clip);
        var hit = moments.FirstOrDefault(m => m.Kind == AttackUpdateKind.Hit);
        var end = moments[^1];
        var actionMs = (int)Math.Max(1, hit.Kind == AttackUpdateKind.Hit ? hit.AtMs : end.AtMs);
        return new Arcanum.Simulation.Ai.AiAttackSwing(actionMs, (int)Math.Max(1, end.AtMs - actionMs));
    }

    /// <summary>Per frame, before the actor advances: the attack's guards (a window, the hero's state, combat mode) and its animation's pose. The walk, the hit and the repeat are the goal's.</summary>
    private void ProcessAreaAttack()
    {
        if (_attack is not { } goal) return;
        if (!AttackMapActive || _areaSession is not { } owner || _worldActor.Session is not AreaGridSession) { CancelAreaAttack("the map changed"); return; }
        if (WorldModal || ConversationOpen) { CancelAreaAttack("a dialog or window opened"); return; }
        if (owner.QueryHeroLife() is not { Status.IsActive: true }) { CancelAreaAttack("the hero cannot act"); return; }
        if (goal.Player is null && !HeroInCombatMode) { CancelAreaAttack("left combat mode"); return; }
        // The run is gone (a round's start sweep, an interrupt, the goal's own end): nothing of the attack is left.
        if (HeroRunsHost() is { AttackRun: null } ended)
        {
            ClearAttack((goal.Player is null ? "the walk to attack stopped" : "the swing was interrupted") + (ended.LastAttackEnd is { } how ? $" ({how})" : ""));
            return;
        }
        if (goal.Player is not { } player) return;
        var now = WorldMilliseconds();
        var changed = false;
        foreach (var (_, update) in player.Advance(now, () => owner.QueryHeroLife() is { Status.IsActive: true }))
        {
            changed = true;
            if (update.Kind == AttackUpdateKind.Ended || !player.Playing) break;
        }
        if (_attack == goal && player.Playing && changed) { _worldActor.AttackPose = (goal.Action, goal.Octant, player.Playback.Frame); PublishWorldSelection(); }
    }

    /// <summary>The update that shows the action frame: the target still within reach is hit through the session, else the
    /// animation ends without a hit.</summary>
    private void RunAttackHit(AttackGoal goal, AreaGridSession session)
    {
        var owner = _areaSession!;
        var cell = session.Chart.ToWorld(session.State.CommittedCell);
        var distance = Chebyshev(goal.Row, (cell.X, cell.Y));
        if (distance > HeroReach(owner.QueryHeroAttack()))
        {
            goal.Player!.Abort();
            _attackNotice = "the target is out of reach";
            return;
        }
        // ARC-COMBAT-012: a reach above 1 takes the original's ranged path, whose line of fire may strike something else first.
        // ARC-COMBAT-2168 (0x4B3170, SC16): the record's first step turns an occupied bed into its occupant, and only then does the ranged path trace the line (RA4), so the sleeper is out of the bed before
        // a blocker is looked for. The trace still ends at the bed's tile (0x4B2210 set the record's location from the click), where the last step skips every object but walls and portals: the bed never blocks
        // or covers. A blocker strikes in place of the occupant, who keeps the -30 of being pulled out.
        var (pulledOut, occupantGoal) = BedOccupantGoal(goal);
        var trace = RangedPath(owner.QueryHeroAttack()) ? LoggedLineOfFire(session, goal.Row) : null;
        if (trace?.Blocker is { } blocker && blocker.Key != goal.Row.Key) { StrikeBlocker(goal, blocker, session, pulledOut); return; }
        if (occupantGoal is not null) { HitCritter(goal, occupantGoal, (int)distance, ShotLine(trace, goal.Row), inBed: true); return; }
        if (goal.Object is { } struck) { RunObjectAttackHit(goal, struck, (int)distance); return; }
        if (goal.Wall) { StrikeWall(goal, goal.Row, (int)distance, false); return; }
        HitCritter(goal, goal, (int)distance, ShotLine(trace, goal.Row));
    }

    /// <summary>
    /// ARC-COMBAT-1942 (0x4B3170, SC16): the hero's blow on the scenery <paramref name="goal"/> targets, when it is a bed with an occupant: the occupant leaves the bed through the unseat 0x45F3A0 and is returned as the target of the
    /// blow, whose check carries -30 (TargetWasInBed). The goal keeps the bed, so the next blow strikes the empty bed. ARC-COMBAT-2171: PulledOut says an occupant left the bed, whether or not the combat host has values for it
    /// (0x4B3170 keeps the -30 of a blow that struck something else on the line whenever the occupant was pulled out); Goal is the occupant's goal, null for any other target, and for an occupant the combat host has no values for, who stays pulled out
    /// while the bed takes the blow.
    /// </summary>
    private (bool PulledOut, AttackGoal? Goal) BedOccupantGoal(AttackGoal goal)
    {
        if (goal.Object is not { Row.Type: 3 } bed || _aiHost?.HeroBlowOccupant(bed.Entity) is not { } occupant) return (false, null);
        if (_combatHost!.Target(_areaSession!, occupant) is { Dead: false, Build.Combat: { } combat } npc)
        {
            GD.Print($"ARC-COMBAT-1942 bed-blow bed={bed.Entity} occupant={occupant}");
            return (true, new AttackGoal(npc, combat, goal.Aim));
        }
        GD.Print($"ARC-COMBAT-1942 bed-blow bed={bed.Entity} occupant={occupant} has no combat values: the bed takes the blow");
        return (true, null);
    }

    /// <summary>ARC-COMBAT-012/015: the attack takes the original's ranged path (RA1: the throwing skill or a reach above 1).</summary>
    private bool RangedPath(SessionHeroAttack? hero) => HeroReach(hero) > 1 || hero?.Skill == CombatSkill.Throwing;

    /// <summary>ARC-COMBAT-012: the line of fire from the tile <paramref name="from"/> (world cell) to the target's (0x4ADE00), from the
    /// tile's centre (the hero stands settled, so no pixel offset); null without the shown map's line-of-fire view or target cell.</summary>
    // A target next to the hero is read as the Original setting reads it (owner decision 2026-10-28, LineOfFireRules.ReachTrace): the
    // reach test, the redirect and the check read the same line.
    private LineOfFireTrace<AreaObjectRecord>? TraceLineOfFire(CellCoord from, AreaObjectRecord target) =>
        target.WorldX is not null && target.WorldY is not null && AreaLineOfFireNow() is { } map && _areaSession is { } owner
            && LiveWorldCell(target) is var (x, y)
            ? LineOfFireRules.ReachTrace(from, 0, 0, new(checked((int)x), checked((int)y)), map, owner.Rules.Combat) : null;

    /// <summary>ARC-COMBAT-012: the line of fire from the hero's committed cell to <paramref name="target"/>, logged; the original strikes
    /// its blocker instead of the target (ledger RA4).</summary>
    private LineOfFireTrace<AreaObjectRecord>? LoggedLineOfFire(AreaGridSession session, AreaObjectRecord target)
    {
        var hero = session.Chart.ToWorld(session.State.CommittedCell);
        if (TraceLineOfFire(new(checked((int)hero.X), checked((int)hero.Y)), target) is not { } trace) return null;
        GD.Print($"ARC-COMBAT-012 line-of-fire target={target.Key.Kind}:{target.Key.SourceIndex} cost={trace.Cost} failed={trace.LineFailed}"
            + $" tiles={trace.Tiles.Count} blocker={(trace.Blocker is { } b ? $"{b.Key.Kind}:{b.Key.SourceIndex} type={b.Type}" : "none")}");
        return trace;
    }

    /// <summary>ARC-COMBAT-015: what the shared check reads of a line traced to <paramref name="struck"/> (SC8): its cost and whether
    /// another object stops it.</summary>
    private static SessionLineOfFire? ShotLine(LineOfFireTrace<AreaObjectRecord>? trace, AreaObjectRecord struck) =>
        trace is null ? null : new SessionLineOfFire(Math.Min(trace.Cost, AttackResolver.MaxMagnitude), trace.Blocker is { } b && b.Key != struck.Key);

    /// <summary>
    /// ARC-COMBAT-015: the attack goal's reach test (0x429960, ledger EX8, RH1) from the world cell <paramref name="from"/>: the target
    /// within the weapon's reach and a clear shot (<see cref="LineOfFireRules.InReach{TObject}"/>: the line's cost below 26 and nothing
    /// but the target stopping it), for every weapon, a melee one next to its target too. A map without a line-of-fire view tests the
    /// reach alone.
    /// </summary>
    private bool InAttackReach(AreaObjectRecord target, CellCoord from, SessionHeroAttack hero)
    {
        var reach = HeroReach(hero);
        var distance = Chebyshev(target, (from.X, from.Y));
        if (distance > reach) return false;
        if (TraceLineOfFire(from, target) is not { } trace) return true;
        // The original compares object handles: the blocker is the target when it is the same row.
        return LineOfFireRules.InReach((int)distance, reach, trace, trace.Blocker is { } blocker && blocker.Key == target.Key ? blocker : target);
    }

    /// <summary>ARC-COMBAT-012: the shown map as the line of fire reads it now: the step evidence's tiles, the map's rows less what the
    /// session destroyed or switched off, the dead as the session and the map data know them, the doors' and windows' session state,
    /// and the companions on their live cells.</summary>
    private AreaLineOfFire? AreaLineOfFireNow()
    {
        if (_worldActor.Session is not AreaGridSession session || _readyArea is not { } area || _areaSession is not { } owner) return null;
        var occupancy = AreaPcOccupancy() ?? AreaOccupancy.None;
        var live = new Dictionary<CellCoord, AreaObjectRecord>();
        if (_areaCompanions is { } group)
            foreach (var companion in group.Companions)
            {
                var (x, y) = group.WorldCell(companion.Speaker);
                live.TryAdd(new(checked((int)x), checked((int)y)), companion.Speaker.Row);
            }
        // ARC-WORLD-092: the NPCs the AI walked stand on their cells now.
        if (_aiHost is { } ai)
            foreach (var npc in ai.Scene.Npcs)
                if (ai.Movers.IsMoved(npc.Entity)) live.TryAdd(ai.Movers.Of(npc.Entity)!.Cell, npc.Row);
        var gone = ObjectTargets()?.Gone(owner) ?? new HashSet<AreaObjectKey>();
        var map = CurrentAreaMap;
        var portals = _areaPortals;
        return new(session.Snapshot, area.Snapshot.Objects, occupancy.Moved, live, row => gone.Contains(row.Key), row => AreaCritterDead(owner, map, row),
            row => portals is not null && portals.TryGet(row.Key, out var portal) && owner.QueryOpenable(portals.Openable(portal), portal.Baseline) is var state
                ? state.Open || (state.Flags & Arcanum.Simulation.Locks.LockRules.BustedBit) != 0 : null);
    }

    /// <summary>ARC-COMBAT-012: the shot strikes the object that stopped the line of fire: an NPC through the critter attack (its own
    /// rolls), a door, window, container, scenery or trap through the object attack, and since ARC-COMBAT-015 a wall, which takes the
    /// shot and nothing else (ledger RH5); striking an NPC without combat values is not ready, and the goal ends without
    /// a hit. A companion on the line is struck like any critter (ARC-COMBAT-2568, RH6). The goal's reach test (RH1) admits only a clear line, so a blocker shows up here only when the line changed after it.</summary>
    private void StrikeBlocker(AttackGoal goal, AreaObjectRecord blocker, AreaGridSession session, bool inBed = false)
    {
        var owner = _areaSession!;
        var cell = session.Chart.ToWorld(session.State.CommittedCell);
        var distance = (int)Chebyshev(blocker, (cell.X, cell.Y));
        // ARC-COMBAT-2568 (RH6, 0x4B3170, 0x4B2F60): a companion on the line of fire is struck like any critter (no leader or self test), by its identity and its live cell.
        if (AreaTargetOf(blocker.Key) is { Dead: false, Build.Combat: { } combat } npc)
        {
            GD.Print($"ARC-COMBAT-012 line-of-fire strikes npc={npc.Entity} instead of {goal.Entity}");
            _lineOfFireStruck = npc.Entity;
            // ARC-COMBAT-015: the shared check traces its own line, to the struck NPC (SC8).
            HitCritter(goal, new AttackGoal(npc, combat, goal.Aim), distance, ShotLine(LoggedLineOfFire(session, blocker), blocker), inBed);
            return;
        }
        if (ObjectTargets()?.Target(owner, blocker.Key, AreaTrapped) is { Refusal: null } struck
            && struck.Kind is not Arcanum.Simulation.Combat.DamageableObjectKind.Item)
        {
            GD.Print($"ARC-COMBAT-012 line-of-fire strikes object={struck.Entity} instead of {goal.Entity}");
            _lineOfFireStruck = struck.Entity;
            RunObjectAttackHit(goal, struck, distance);
            return;
        }
        if (blocker.Type == 0) { StrikeWall(goal, blocker, distance, true); return; }
        goal.Stop = true;
        _attackNotice = $"the line of fire stops at {(IsAreaCompanion(blocker.Key) ? "a companion without combat values" : $"an object of type {blocker.Type}")}: striking it is not ready";
        GD.Print($"ARC-COMBAT-012 line-of-fire stopped type={blocker.Type} (not ready)");
        RefreshAreaStatus();
    }

    /// <summary>
    /// ARC-COMBAT-015, ARC-COMBAT-1941: the hit on a wall, the one the line of fire struck instead of the target (<paramref name="byLine"/>) or the one the click's goal targets: the session's wall attack, which takes nothing from the wall (OD1)
    /// and spends the weapon's ammunition, the throw and the wear as any attack does. The weapon's hit scripts and the wall's taking-damage script run as for any struck object (ARC-COMBAT-1973, RH5).
    /// </summary>
    private void StrikeWall(AttackGoal goal, AreaObjectRecord wall, int distance, bool byLine)
    {
        var owner = _areaSession!;
        GD.Print(byLine ? $"ARC-COMBAT-015 line-of-fire strikes wall={wall.Key.Kind}:{wall.Key.SourceIndex} instead of {goal.Entity}" : $"ARC-COMBAT-1941 wall-attack target={goal.Entity}");
        if (byLine) _lineOfFireStruck = AttackGoal.WallFloaterId(wall);
        var flight = ShotFlight(owner.QueryHeroAttack());
        var weaponBefore = HeroWeaponPrototype(owner, null); // the context's weapon, read before the strike (a thrown or broken weapon leaves the hand)
        var result = owner.AttackObject(owner.Version, new SessionObjectAttack
        {
            Wall = true, Aim = goal.Aim, Distance = distance, HeroWorn = AreaCombatHost.HeroWorn(owner, _areaKitDurability), DropMap = AreaDropMapNow(),
            // ARC-COMBAT-016: the projectile flies to the wall and strikes it on arrival.
            Flight = flight is not null, Throw = flight is null ? null : HeroThrow(goal),
            // ARC-COMBAT-1973 (RH5): the weapon's hit scripts (7, 34) with the wall as the extra object and the wall's taking-damage script (23), as for any struck object.
            TakingDamage = () => TakingDamageGoesOn(AreaUseScriptHost.EntityId(wall), SessionSpellCaster.Hero),
            HitScripts = HeroHitScripts(AreaUseScriptHost.EntityId(wall)), ArmourScripts = HeroArmourScripts(AreaUseScriptHost.EntityId(wall)),
        });
        goal.Attacks++;
        goal.Stop = result.Disposition == GameSessionDisposition.Rejected || result.Resolution?.Refusal is { } refusal && refusal != AttackRefusal.None;
        HeroSwingEffect(goal, result.Disposition, result.Resolution?.Refusal, weaponBefore);
        // ARC-COMBAT-1738: a wall takes the same re-wields (a worn-out weapon, no ammunition) as any struck object.
        HeroWeaponWornOut(result.Wear, wall, false);
        HeroOutOfAmmunition(result.Resolution?.Refusal, wall, false);
        if (result.Shot is { } shot)
        {
            foreach (var projectile in result.Shots) LaunchProjectile(goal, projectile, flight!.Value, result.Resolution!, wall, null, null, null, weaponBefore);
            // ARC-COMBAT-017: a throw is the throw goal, not the attack goal: nothing repeats it (ledger TW1).
            if (owner.QueryThrownShot(shot) is not null) goal.Stop = true;
            if (result.Life is null) { SyncAreaInventory(); RefreshAreaStatus(); return; }
        }
        _attackNotice = (byLine ? "the line of fire struck a wall: " : "the wall: ") + AreaObjectTargets.Describe(result);
        FloatObjectAttack(result, AttackGoal.WallFloaterId(wall), null);
        GD.Print($"ARC-COMBAT-015 wall-hit disposition={result.Disposition} failure={result.Failure} outcome={result.Resolution?.Outcome}"
            + $" prevented={result.Resolution?.Damage?.Prevented} ammo={result.Ammunition?.UnitsAfter.ToString() ?? "none"} step={result.StepFailure}");
        if (result.Life is { } self && self.Events.HasFlag(LifeEvents.Stunned)) HeroStunned(owner);
        SyncAreaInventory();
        RefreshAreaStatus();
    }

    /// <summary>The hit on an NPC through the session: <paramref name="struck"/> is the NPC hit (the goal's own target, or the one the
    /// line of fire struck instead), <paramref name="goal"/> the goal whose count and end it sets.</summary>
    private void HitCritter(AttackGoal goal, AttackGoal struck, int distance, SessionLineOfFire? line, bool inBed = false)
    {
        var owner = _areaSession!;
        // ARC-COMBAT-016: with a projectile art the shot flies and strikes on arrival (ledger PF1).
        var flight = ShotFlight(owner.QueryHeroAttack());
        var noise = HeroWeaponNoise(owner);
        // ARC-COMBAT-017: a weapon that "default throws" leaves the hand and flies (ledger RH2).
        var weaponBefore = HeroWeaponPrototype(owner, null); // the context's weapon, read before the strike (a thrown or broken weapon leaves the hand)
        // ARC-TECHNOLOGY-3869 smoke seam: a smoke whose shot must hit sets the session's random stream at the action frame, as the held throw's (the stream's draws before it are not the smoke's to count).
        if (_heroAttackSeedForSelfTest is { } seed) { owner.RestoreRandom(new SessionRandomState(seed, 0)); _heroAttackSeedForSelfTest = null; }
        var result = owner.AttackCritter(owner.Version, CritterAttack(struck, distance, line, inBed) with
        {
            Flight = flight is not null, Throw = flight is null ? null : HeroThrow(goal), TargetWasInBed = inBed,
        });
        goal.Attacks++;
        // ARC-WORLD-092: the attack event of a resolved attack: the victim (and the witnesses of the noise) react.
        // ARC-COMBAT-1930 (0x4B3170, PF1, PF5, VCG9): a shot that flies sends no event at the shot; the projectile's end alerts only what it strikes. A shot decided a hit raises it here for the aimed critter (the arrival's time is the
        // accepted deviation A), one decided a miss never strikes its aimed target and raises none (a stray it meets is alerted at the strike). An attack that does not fly raises it, hit or miss. The weapon's loudness rides on it (0x4B2810).
        if (result.Disposition != GameSessionDisposition.Rejected && result.Resolution?.Refusal == AttackRefusal.None
            && (result.Shot is null || result.Resolution.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit))
        {
            // ARC-COMBAT-2164 (EX15, 0x4B3170): an attack that does not fly and struck a line-of-fire blocker notifies the aimed critter in the Original setting, the blocker (accidental) in Steamwoven.
            if (result.Shot is null && !ReferenceEquals(struck, goal)) _aiHost?.HeroBlockerAttacked(goal.Combat is null ? null : goal.Entity, struck.Entity, noise);
            else _aiHost?.HeroAttacked(struck.Entity, noise);
        }
        // A refused attack, or one the resolver refused, ends the goal: repeating it would refuse again.
        goal.Stop = result.Disposition == GameSessionDisposition.Rejected || result.Resolution?.Refusal is { } refusal && refusal != AttackRefusal.None;
        HeroSwingEffect(goal, result.Disposition, result.Resolution?.Refusal, weaponBefore);
        if (result.Shot is { } shot)
        {
            // ARC-COMBAT-018: a bow at expert shoots two projectiles on the same line; a missed throw flies to its scattered tile.
            foreach (var projectile in result.Shots) LaunchProjectile(goal, projectile, flight!.Value, result.Resolution!, struck.Row, struck, null, result.Scatter, weaponBefore);
            // ARC-COMBAT-017: a throw is the throw goal, not the attack goal: nothing repeats it (ledger TW1).
            if (owner.QueryThrownShot(shot) is not null) goal.Stop = true;
            // A critical miss turned on the hero at the shot; anything else waits for the strike.
            if (result.Life is null) { _lastCritterAttackForSelfTest = result; SyncAreaInventory(); RefreshAreaStatus(); return; }
        }
        // ARC-AI-1639: the attack's end calls the taunt (0x4B6B90) only for an attack without a flight: a shot or a throw has record bit 0x200 and 0x4B3170 skips the call (a default-throw weapon has weapon type 3).
        FinishCritterHit(struck, result, selfHitReachesTaunt: result.Shot is null);
    }

    /// <summary>ARC-TECHNOLOGY-3869: the seed the next hero strike on a critter starts its rolls from (null outside a smoke); the strike takes it.</summary>
    private ulong? _heroAttackSeedForSelfTest;

    /// <summary>
    /// ARC-RENDER-2011 (ledger RH9): the weapon's own effect of <paramref name="kind"/> (<see cref="WeaponHitEffectRules.Begin"/> at the attack animation's start; <see cref="WeaponHitEffectRules.Swing"/> in the strike) on the hero, with
    /// the art turned to its facing <paramref name="octant"/>. No weapon wielded, or no cast host on the map: none.
    /// </summary>
    private void HeroWeaponEffect(int kind, int octant, int? weapon)
    {
        if (weapon is null || SpellCasterNow() is not { } caster) return;
        caster.WeaponAttackEffect(SessionSpellCaster.Hero, kind, weapon, octant);
    }

    /// <summary>ARC-RENDER-2011 (the strike): the swing effect of an attack the session took (not rejected, no refusal such as out of ammunition), on a creature, an object or a wall alike, hit or miss.</summary>
    private void HeroSwingEffect(AttackGoal goal, GameSessionDisposition disposition, AttackRefusal? refusal, int? weapon)
    {
        if (disposition != GameSessionDisposition.Rejected && refusal is null or AttackRefusal.None) HeroWeaponEffect(WeaponHitEffectRules.Swing, goal.Octant, weapon);
    }

    /// <summary>ARC-COMBAT-005: the hero's attack on <paramref name="struck"/> as the session sees it now (its worn items, cell and the
    /// shown map for drops).</summary>
    private SessionAttack CritterAttack(AttackGoal struck, int distance, SessionLineOfFire? line, bool inBed = false)
    {
        var owner = _areaSession!;
        // ARC-COMBAT-008: the two sides' worn items with their durability values, so the attack wears them (ARC-COMBAT-007).
        return new(struck.Combat!)
        {
            // ARC-DEV-261 (GT198): the struck NPC's taking-damage script, with the hero as the attacker; the hero's own (a critical self-hit) has none.
            TakingDamage = recipient => recipient != Arcanum.Simulation.Combat.DamageRecipient.Target || TakingDamageGoesOn(struck.Entity, SessionSpellCaster.Hero),
            HitScripts = HeroHitScripts(struck.Entity),
            // ARC-SCRIPT-2828: the worn armour's critical-hit scripts of a critical damage step on the struck NPC (or on the hero on a critical self-hit).
            ArmourScripts = HeroArmourScripts(struck.Entity),
            Aim = struck.Aim, Distance = distance,
            // ARC-COMBAT-015: the bow and firearms skills read the line of fire's cost and blocker (SC8).
            LineOfFire = line,
            HeroWorn = AreaCombatHost.HeroWorn(owner, _areaKitDurability),
            TargetWorn = _combatHost!.WornItems(owner, struck.Entity),
            // ARC-COMBAT-009: a critical drops the NPC's items where it stands (ARC-WORLD-092: where the AI walked it).
            TargetCell = struck.Row.WorldX is not null && struck.Row.WorldY is not null && LiveWorldCell(struck.Row) is var (x, y)
                ? new(checked((int)x), checked((int)y)) : null,
            // ARC-WORLD-1149 (FR-LIGHT-011): the light at the target's cell, for the check's darkness penalty (0x4C8430, 0x4DCE10).
            TargetLight = AreaRowLightLevel(struck.Row),
            // ARC-COMBAT-010: the original's draws choose the cell a dropped item lands on, over the shown map.
            DropMap = AreaDropMapNow(),
            // ARC-MAGIC-060: the damage step's item events (ledger IC1-IC6): the hero's worn items fire on its hit (a cell weapon's Target_Hit, 0x4CBE70), the struck NPC's on being hit.
            ItemTriggers = ItemTriggersNow(),
            // ARC-COMBAT-1929: the target's facing and awareness of the hero decide a backstab (0x45F9D0).
            // ARC-COMBAT-1942 (0x4B2210 gates the bit on a PC or NPC target, built for the clicked target before 0x4B3170 retargets): a blow that pulled the occupant out of a bed is no backstab.
            Backstab = inBed ? null : _aiHost?.HeroBackstabFacts(struck.Entity),
        };
    }

    /// <summary>ARC-RENDER-1990: the prototype number of the weapon of the hero's attack (the context's weapon, 0x4B2210): the thrown item of a throw, else the weapon the hero wields; null for none, or an item whose kind the session cannot name.</summary>
    private int? HeroWeaponPrototype(GameSessionOwner owner, string? thrownItem)
    {
        var item = thrownItem ?? owner.QueryEquipment().Worn.FirstOrDefault(worn => worn.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon)?.Entity;
        return item is null ? null : (HeroItemKind(owner, item) ?? PlacedItemKind(owner, item) ?? RowlessItemKind(owner, item))?.Prototype;
    }

    /// <summary>What follows an attack on an NPC (at once, or when a projectile struck it): the sounds, the status line, a stun's
    /// end, the followers' levels, the death pose and the drawn bodies and inventory.</summary>
    private void FinishCritterHit(AttackGoal struck, SessionAttackResult result, bool aimed = true, bool selfHitReachesTaunt = false, string? thrownItem = null)
    {
        var owner = _areaSession!;
        _lastCritterAttackForSelfTest = result;
        // ARC-COMBAT-1720: a weapon the wear broke is replaced at once (0x4B5580 → 0x4B83E0), before anything else reads the hero's equipment.
        HeroWeaponWornOut(result.Wear, struck.Row, struck.Combat?.MagneticInversion == true);
        // ARC-COMBAT-1738 (0x4B3170 → 0x4B83E0): no ammunition for the attack, so the best weapon for the target is wielded.
        HeroOutOfAmmunition(result.Resolution?.Refusal, struck.Row, struck.Combat?.MagneticInversion == true);
        // ARC-DEV-292: a hit or a miss that ran the attack event gives the NPC victim its immediate AI pass (0x4B52FC, the miss paths 0x4B30F5 and 0x4B3948): after the attack event (the victim has its focus), before the sounds and bookkeeping.
        // ARC-DEV-303 (RS10): the hit effect (0x4B6930 → 0x459A30): a hit that reached an entangled NPC asks its save again, before its pass.
        // ARC-RENDER-1794: and the damage effect of a hit with damage plays the blood of the hit (0x433020) before that.
        // ARC-RENDER-1990: the weapon's own hit effect (0x4377C0) comes first and, when it plays, replaces both: the context's weapon is the thrown item for a throw, else the wielded weapon.
        if (AreaAiHost.HitReached(result)) AreaAiHost.AttackEnd(SpellCasterNow(), struck.Entity, result, HeroWeaponPrototype(owner, thrownItem));
        if (AreaAiHost.VictimReached(result)) _aiHost?.Struck(struck.Entity);
        PlayAttackResultSounds(result, struck.Row, struck.Entity);
        var life = owner.QueryLife(struck.Combat!.Target).View;
        _attackNotice = AreaCombatHost.Describe(result, life?.Status.HitPoints, life?.Status.MaxHitPoints);
        FloatCritterAttack(result, HeroFloater, struck.Entity);
        // ARC-AI-1527: the near-death line of a follower the hit brought low and the combat taunt of the hit's end (0x4AEAB0, 0x4B6B90).
        FollowerAttackComments(result, HeroFloater, struck.Entity, aimed, selfHitReachesTaunt);
        GD.Print($"ARC-COMBAT-005 attack-hit target={struck.Entity} disposition={result.Disposition} failure={result.Failure}"
            + $" outcome={result.Resolution?.Outcome} cause={result.Resolution?.MissCause} damage={result.Life?.HitPointDamage} events={result.Life?.Events}"
            + $" hp={life?.Status.HitPoints}/{life?.Status.MaxHitPoints} xp={result.HitAward?.Award}/{result.KillAward?.Award} step={result.StepFailure}"
            + $" wear={string.Join(",", result.Wear?.Steps.Select(s => $"{s.Kind}:{s.Entity}:{s.Amount}:{s.Skip}") ?? [])}"
            + $" crit={AreaCombatHost.Criticals(result.Resolution, result.Criticals)}");
        // ARC-DEV-137 (MIG13 S6): a stunned NPC's stun is its goal 57; only the hero's (hit back, S13) still ends at once.
        if (result.Life is { } took && took.Events.HasFlag(LifeEvents.Stunned) && result.Recipient != DamageRecipient.Target)
            HeroStunned(owner);
        LevelAreaFollowers(result.HitAward);
        LevelAreaFollowers(result.KillAward);
        if (result.Recipient == DamageRecipient.Target && result.Life is { } dealt && dealt.Events.HasFlag(LifeEvents.Died))
            _deathAnimations[(CurrentAreaMap, struck.Entity)] = DeathAnimationOf(dealt.Death);
        SyncAreaCombatBodies();
        SyncAreaInventory();
        RefreshAreaStatus();
    }

    /// <summary>
    /// ARC-WORLD-036: passes an award's follower step to the hero's followers and, by the rule setting (ARC-WORLD-047, owner decision
    /// D7), to its waiting followers, with their stored fields and effects (<see cref="AreaAdvancement.LevelFollowers"/>).
    /// </summary>
    private void SyncAreaAwards()
    {
        // ARC-UI-046: level-up entries queued while the texts were still loading.
        FlushLevelUps(TimeSpan.Zero);
        if (_conversationHost is { } talk)
            foreach (var award in talk.State.TakeAwards()) LevelAreaFollowers(award);
        // ARC-SCRIPT-2394: the awards an item move's script gave (a completed quest, give quest experience), taken in the frame the move was made in.
        if (_areaSession is { } items)
            foreach (var award in items.TakeItemScriptAwards()) LevelAreaFollowers(award);
    }

    /// <summary>
    /// ARC-SCRIPT-3567, ARC-SCRIPT-3586: applies what an item move's script left for the host through the shown map's use host. It runs in the frame list before the readings and fades are taken, and takes the
    /// sounds, schematic requests and creations itself, so the outputs do not wait in a host that a load or a map change may replace before the next frame.
    /// </summary>
    private void SyncItemScriptHandUps()
    {
        if (_areaSession is not { HasItemScriptHandUps: true } || _readyArea is not { } area || UseScriptHost(area.Snapshot) is not { } host) return;
        host.ApplyItemScriptHandUps();
        PostScriptLines(host.TakeItemHandUpLines());
        // ARC-SCRIPT-3597: a handed-up destroy runs the destroy point of its scenery or container, whose awards and float lines are a use run's.
        foreach (var award in host.TakeAwards()) LevelAreaFollowers(award);
        foreach (var line in host.TakeFloats()) _tileScriptFloats.Enqueue((line.Speaker == host.Pc ? HeroFloater : line.Speaker.Code, line.Text, ListenerOwner(line.Listener), line.Voice));
        QueueScriptSchematics(host.TakeSchematics());
        NoteScriptCreations(host.TakeCreations());
        // The sounds keep TickAudio's gate: nothing starts under a movie or the death screen (ARC-RENDER-1170, ARC-UI-026); they wait in the host.
        if (_readyMode == TerrainViewerMode.Area && !HeroDeathCovering && !MovieCovering) TickScriptSounds();
    }

    private void LevelAreaFollowers(SessionExperienceAward? award)
    {
        // ARC-UI-046: the hero's level-up messages come first, as the source posts them before passing the step on.
        ShowLevelUps(award);
        if (award?.Followers is null || _areaSession is null || _combatHost is null || _areaEffectRules is null) return;
        var session = _areaSession;
        var report = AreaAdvancement.LevelFollowers(session, award, AreaFollowerSheet, AreaWaitingPlace, AreaFollowerWield);
        foreach (var follower in report.Raised)
            GD.Print($"ARC-WORLD-036 follower-level entity={follower.Record!.Entity} level={follower.Record.Sheet.Level}"
                + $" points={follower.Level?.PointsGained} purchases={follower.Scheme?.Purchases.Length ?? 0} completed={follower.Scheme?.Completed}");
        foreach (var entity in report.Deferred) GD.Print($"ARC-WORLD-047 level step kept for entity={entity} (sheet not readable here)");
        foreach (var missed in report.MissedApplied)
            GD.Print($"ARC-WORLD-047 missed level steps applied entity={missed.Record!.Entity} level={missed.Record.Sheet.Level}");
        foreach (var result in report.MissedApplied.Concat(report.Raised)) ShowFollowerRewields(result);
    }

    // ARC-SCRIPT-4021: the context of the rewields a follower's auto-level runs, on the map shown now.
    private SessionNpcWieldScripts? AreaFollowerWield(string entity) =>
        _areaSession is { } session && _combatHost is not null ? AreaEvents.NpcWieldScripts(session.QueryActor().Map, entity) : null;

    // ARC-SCRIPT-4021: what a follower's rewields leave to show: their printed lines and eye candy; a rewield that could not run is logged.
    private void ShowFollowerRewields(SessionFollowerLevelResult result)
    {
        if (result.RewieldFailure != GameSessionFailure.None) GD.Print($"ARC-SCRIPT-4021 follower-rewield refused entity={result.Record!.Entity} failure={result.RewieldFailure}");
        PostScriptLines(result.Messages);
        QueueScriptEyeCandies(result.EyeCandies);
    }

    /// <summary>ARC-WORLD-047: a waiting follower's missed level steps, applied when its map data can be read (companions bind).</summary>
    private void ApplyMissedAreaLevels()
    {
        if (_areaSession is not { } session || _combatHost is null || _areaEffectRules is null) return;
        foreach (var applied in AreaAdvancement.ApplyMissed(session, AreaFollowerSheet, AreaFollowerWield))
        {
            GD.Print($"ARC-WORLD-047 missed level steps applied entity={applied.Record!.Entity} level={applied.Record.Sheet.Level}");
            ShowFollowerRewields(applied);
        }
    }

    // An NPC's loaded sheet and effects by identity (ARC-DEV-076, MIG3: the resolver's record, wherever it stands), or null without a record.
    private (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers)? AreaFollowerSheet(string entity) =>
        _combatHost is { } host && _areaEffectRules is { } effects && host.Fields(entity) is { } fields
            ? AreaAdvancement.Npc(entity, fields, effects) : null;

    // Where a waiting follower stands: dead by the session (its life record or any map's seed, wherever it waits); among the loaded
    // objects when it is a companion drawn on the current map, with its tile offset from the PC.
    private AreaWaitingPlace AreaWaitingPlace(string entity)
    {
        var dead = _areaSession?.QueryNpcDead(entity) == true;
        if (_areaCompanions?.Companions.FirstOrDefault(c => c.Entity == entity) is not { } companion || _worldActor.Session is not AreaGridSession pc)
            return new(dead, null);
        var (at, from) = (companion.Grid.State.CommittedCell, pc.State.CommittedCell);
        return new(dead, (at.X - from.X, at.Y - from.Y));
    }

    /// <summary>ARC-SCRIPT-016: an NPC's advancement as its home map stores it, for a script's scheme change; null without the combat
    /// host or the effect rules (no <c>--hero</c>), or for an object that gives no admissible NPC sheet.</summary>
    private SessionNpcAdvancement? AreaNpcAdvancement(string entity) =>
        _combatHost is { } host && _areaEffectRules is { } effects && host.Fields(entity) is { } fields
            ? AreaAdvancement.Npc(entity, fields, effects)?.Loaded : null;

    /// <summary>Stops the attack goal (a new click, the stick, a dialog, the map or the hero's state); <paramref name="why"/>
    /// goes to the status line.</summary>
    private void CancelAreaAttack(string? why)
    {
        // The hero's attack run on the table ends with it (its walk's route stops).
        try { _heroRunsHost?.EndAttack("ROUTE_STOPPED_BY_ATTACK_END"); }
        catch (ObjectDisposedException) { /* a replaced session */ }
        ClearAttack(why);
        EndHeroThrow(why ?? "cancelled");
    }

    /// <summary>ARC-RENDER-039: the animation the attack's target is drawn in when the session knocked it out (the fall, 7) or killed
    /// it (its dying animation); null for a standing NPC or an object (its placed art's).</summary>
    /// <summary>ARC-UI-1737 (OH2): the dying animation a kill keeps: the fall-down for every death with the violence filter on (<see cref="DyingAnimationRules.Chosen"/>), else the kill's own.</summary>
    private int DeathAnimationOf(DeathAnimation death) => DyingAnimationRules.Chosen(AreaFallenPoses.Animation(death), _gameSettings.ViolenceFilter);

    private int? LyingAnimation(AttackGoal goal)
    {
        if (goal.Combat is null || _areaSession?.QueryLife(goal.Combat.Target).View is not { } life) return null;
        return life.Status.IsDead ? _deathAnimations.GetValueOrDefault((CurrentAreaMap, goal.Entity), AreaFallenPoses.FallDown)
            : life.Status.IsUnconscious ? AreaFallenPoses.FallDown : null;
    }

    // The fallen bodies of the shown map (an NPC the session killed or knocked out, drawn in its pose in place of its T0 body; the
    // frame its animation shows, ARC-RENDER-040), the poses read so far, the dying animation each kill chose, and the frame repository
    // with the poses added.
    private Dictionary<AreaObjectKey, AreaDrawCommand> _fallenBodies = [];
    private readonly Dictionary<(int Map, string Entity, int Animation), AreaFallenLoad> _fallenPoses = [];
    private readonly Dictionary<(int Map, string Entity), int> _deathAnimations = [];
    private (AreaLoadResult Area, AreaFrameOverlay Frames, Dictionary<AreaObjectKey, AreaDrawCommand> Bodies, Dictionary<AreaVisualKey, AreaVisualRecord> Visuals)? _areaOverlay;
    private object? _fallenStamp;

    /// <summary>The shown map's frames with the fallen poses read so far (one instance per published map).</summary>
    private IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> AreaFrames()
    {
        var area = _readyArea ?? throw new InvalidOperationException("AREA_NOT_PUBLISHED");
        if (_areaOverlay is not { } overlay || !ReferenceEquals(overlay.Area, area))
        {
            _groundBodies = []; _groundOnly = []; _groundStamp = null; _extraVisuals = [];
            _areaOverlay = overlay = (area, new AreaFrameOverlay(area.Frames),
                area.Plan.Commands.Where(c => c.Identity is not null).GroupBy(c => c.Identity!.Value).ToDictionary(g => g.Key, g => g.First()),
                area.Snapshot.Visuals.ToDictionary(v => v.Key));
            _fallenBodies = []; _fallenStamp = null;
            RetireWornBodies();
            // ARC-WORLD-111: the move ARTs drawn into the old overlay go with it.
            ResetBodyMoves();
        }
        return overlay.Frames;
    }

    /// <summary>The poses added to the shown map's repository: they may be resident besides its own frames.</summary>
    private (int Frames, long Bytes) AreaOverlayExtra() => _areaOverlay is { } overlay && ReferenceEquals(overlay.Area, _readyArea)
        ? (overlay.Frames.AddedCount, overlay.Frames.AddedBytes) : (0, 0);

    /// <summary>The bodies drawn away from their T0 command: companions where they stand, then the fallen bodies (a companion's
    /// own command wins), then the portals on another frame.</summary>
    private IReadOnlyList<AreaDrawCommand>? AreaMovingCommands()
    {
        var companions = AreaCompanionCommands();
        // ARC-WORLD-092: the NPCs the AI walked, after the companions (a fallen body where it stands).
        if (AiMoverCommands() is { Count: > 0 } walked)
            companions = [.. companions ?? [], .. walked.Where(c => companions?.Any(o => o.Identity == c.Identity) != true)];
        if ((_fallenBodies.Count == 0 && _portalBodies.Count == 0 && _groundBodies.Count == 0 && _projectileBodies.Count == 0 && _eyeCandyBodies.Count == 0
            && _spellMissileBodies.Count == 0 && _sceneryBodies.Count == 0 && _traitBodies.Count == 0 && _wornBodies.Count == 0)
            || _readyArea is null || _areaOverlay?.Area != _readyArea) return companions;
        var moving = companions?.ToList() ?? [];
        var taken = moving.Select(c => c.Identity).ToHashSet();
        moving.AddRange(_fallenBodies.Values.Where(c => !taken.Contains(c.Identity)));
        // ARC-DEV-370: a fallen created critter hides its standing body (kept among the ground bodies).
        foreach (var down in _fallenBodies.Values) taken.Add(down.Identity);
        // ARC-MAGIC-046: the transformed NPCs that stand where the plan draws them, in their monster body (a fallen body or an AI mover of the same NPC wins).
        moving.AddRange(_traitBodies.Values.Where(c => !taken.Contains(c.Identity)));
        foreach (var monster in _traitBodies.Values) taken.Add(monster.Identity);
        // ARC-RENDER-4167: the redressed NPCs that stand where the plan draws them (a fallen, transformed or AI-moved body of the same NPC wins).
        moving.AddRange(_wornBodies.Values.Where(c => !taken.Contains(c.Identity)));
        foreach (var worn in _wornBodies.Values) taken.Add(worn.Identity);
        // ARC-WORLD-051: doors and windows off their T0 frame.
        moving.AddRange(_portalBodies.Values);
        // ARC-RENDER-035: animated scenery off its T0 frame (a busted scenery's ground body wins).
        moving.AddRange(_sceneryBodies.Values.Where(c => !_groundBodies.ContainsKey(c.Identity!.Value)));
        // ARC-RENDER-033: busted scenery and traps, and the items lying away from a T0 body.
        moving.AddRange(_groundBodies.Values.Where(c => !taken.Contains(c.Identity)));
        // ARC-COMBAT-016: projectiles in flight.
        moving.AddRange(_projectileBodies.Values);
        // ARC-MAGIC-017: spells' eye candy on their objects.
        moving.AddRange(_eyeCandyBodies.Values);
        // ARC-MAGIC-018: spell missiles in flight.
        moving.AddRange(_spellMissileBodies.Values);
        return moving;
    }

    /// <summary>The NPCs of the shown map the session killed or knocked out are drawn fallen: the dying animation the kill chose (the
    /// fall after a reload), or the fall-down animation while unconscious, played from the moment the view sees it and then held on its
    /// last frame (ARC-RENDER-040, <see cref="ObserveLying"/>). Recomputed when the session or the map changes or a played frame does;
    /// a pose that cannot be read leaves the T0 body and says why once.</summary>
    private void SyncAreaCombatBodies()
    {
        if (_readyArea is not { } area || _areaSession is not { } session || _combatHost is null || _inventoryHost is null
            || _inventoryHost.Maps.FirstOrDefault(m => m.RuntimeMap == area.Snapshot.RuntimeMap) is not { } map0)
        {
            if (_fallenBodies.Count > 0) _fallenBodies = [];
            return;
        }
        var frames = (AreaFrameOverlay)AreaFrames();
        var now = WorldMilliseconds();
        var framesStamp = LyingFramesStamp(now);
        var stamp = (area, session, session.Version.Revision, framesStamp);
        if (Equals(stamp, _fallenStamp)) return;
        _fallenStamp = stamp;
        _lyingFramesDrawn = framesStamp;
        var fallen = new Dictionary<AreaObjectKey, AreaDrawCommand>();
        // ARC-RENDER-040: the bodies lying when the map and session are first seen hold their last frame; the ones that stood up go.
        var firstSight = !Equals((area, session), _lyingBaseline);
        if (firstSight) { _lyingBaseline = (area, session); _lyingShows.Clear(); _dyingBarked.Clear(); }
        var lying = new HashSet<(int Map, string Entity)>();
        // ARC-DEV-370: the critters the session created on this map lie fallen like a map NPC (each has a one-row map of its own).
        var holders = map0.Seed.Holders.Select(h => (Map: map0, Holder: h)).Concat(CreatedCritterMaps().SelectMany(m => m.Seed.Holders.Select(h => (Map: m, Holder: h)))).ToArray();
        // ARC-RENDER-4167: first the bodies redressed for what their NPCs wear now, which the fallen poses are read from.
        SyncWornBodies(area, session, holders);
        foreach (var (map, holder) in holders)
        {
            if (holder.Kind != SessionHolderKind.Npc || holder.Dead || session.QueryLifeRecord(holder.Entity) is null) continue;
            if (_combatHost.Build(session, map.RuntimeMap, holder.Entity).Combat is not { } combat || session.QueryLife(combat.Target).View is not { } life) continue;
            int? animation = life.Status.IsDead ? _deathAnimations.GetValueOrDefault((map.RuntimeMap, holder.Entity), AreaFallenPoses.FallDown)
                : life.Status.IsUnconscious ? AreaFallenPoses.FallDown : null;
            // ARC-DEV-137 (MIG13 S6): what the critter-state goals show wins: the knock-down's fall (also of a conscious NPC), the get-up, the dying animation the kill chose.
            var art = AiArtOf(map.RuntimeMap, holder.Entity);
            if (art is { Animation: AreaFallenPoses.FallDown or AreaFallenPoses.GetUp or AreaFallenPoses.Stunned or >= AreaFallenPoses.Decapitation and <= AreaFallenPoses.SeveredLeg } shown) animation = shown.Animation;
            var row = map.Row(holder.Entity);
            if (animation is not { } anim || NpcT0Body(row.Key) is not { } command || !TryBodyVisual(command.Visual, out var visual)) continue;
            if (!_fallenPoses.TryGetValue((map.RuntimeMap, holder.Entity, anim), out var load))
            {
                load = AreaFallenPoses.Load(visual, area.ArtSources.GetValueOrDefault(visual.Entry.Source), anim);
                _fallenPoses[(map.RuntimeMap, holder.Entity, anim)] = load;
                GD.Print($"ARC-COMBAT-005 fallen-pose entity={holder.Entity} animation={anim} status={load.Status} used={load.Pose?.Animation} detail={load.Detail}");
            }
            if (load.Pose is null) continue;
            var deathMs = session.QueryLifeRecord(holder.Entity)?.DeathTimeMs;
            var show = ObserveLying((map.RuntimeMap, holder.Entity), anim, life.Status.IsDead, deathMs, load, now, firstSight,
                () => PlayDyingBark(holder.Entity, row, anim, deathMs));
            lying.Add((map.RuntimeMap, holder.Entity));
            // The frame the goal's step shows; a body no goal sets the art of keeps the show's own clock (a body first seen, a pose the goal's animation has left).
            var pose = show.Load.Frames[art is { } at && at.Animation == anim ? Math.Clamp(at.Frame, 0, show.Frames - 1) : show.FrameAt(now)];
            frames.Add(pose.Key, pose.Frame);
            fallen[row.Key] = AreaScenePlan.Repose(command, row, visual, pose.Key, pose.Frame.Width, pose.Frame.Height, pose.HotX, pose.HotY);
        }
        foreach (var key in _lyingShows.Keys.Where(k => k.Map == map0.RuntimeMap && !lying.Contains(k)).ToArray()) _lyingShows.Remove(key);
        // The shows this sync started are in the stamp, so the next frame does not draw the same frames again.
        _lyingFramesDrawn = LyingFramesStamp(now);
        _fallenStamp = (area, session, session.Version.Revision, _lyingFramesDrawn);
        _fallenBodies = fallen;
    }

    /// <summary>ARC-DEV-137: the art the AI host's critter-state goals set for the NPC on the shown map (null without a host on it, or none set).</summary>
    private (int Animation, int Frame)? AiArtOf(int runtimeMap, string entity) =>
        _aiHost is { } host && host.Scene.RuntimeMap == runtimeMap ? host.ArtOf(entity) : null;

    /// <summary>ARC-DEV-370: an NPC's row of the shown map with the one-row-or-whole map that holds it: a map NPC's from the inventory host's map, else a created critter's own.</summary>
    private (AreaInventoryMap Map, AreaObjectRecord Row)? NpcRowOf(AreaLoadResult area, string entity)
    {
        if (_inventoryHost?.Maps.FirstOrDefault(m => m.RuntimeMap == area.Snapshot.RuntimeMap) is { } map && map.TryGetRow(entity, out var row)) return (map, row);
        foreach (var made in CreatedCritterMaps()) if (made.TryGetRow(entity, out var own)) return (made, own);
        return null;
    }

    /// <summary>ARC-DEV-137: the ART clip of an NPC's fall, get-up or dying animation (frames and rate) for the critter-state goals' timing; null for any other animation (the stun's 23 is read
    /// since ARC-COMBAT-1741) or when the pose does not read.</summary>
    private Arcanum.Simulation.Ai.AiAnimationClip? NpcAnimationClip(string entity, int animation)
    {
        // ARC-COMBAT-1741: the hero's stunned ART is the clip the stun nodes read for the hero (the body's own; no ART, no clip: the stun ends at once).
        // ARC-COMBAT-3979: the timed random fidget plays the stand ART.
        if (animation == Arcanum.Simulation.Ai.TimedFidgetRules.StandAnimation) return FidgetStandClip(entity);
        if (entity == Arcanum.Simulation.Ai.AiSchedulerRules.Pc)
            return animation == AreaFallenPoses.Stunned && _worldActor.Profile.Stunned is { } stunned ? new(stunned.FramesPerGroup, stunned.RawFramesPerSecond) : null;
        if (animation is not (AreaFallenPoses.FallDown or AreaFallenPoses.GetUp or AreaFallenPoses.Stunned or (>= AreaFallenPoses.Decapitation and <= AreaFallenPoses.SeveredLeg))) return null;
        if (_readyArea is not { } area || NpcRowOf(area, entity) is not { } found || NpcT0Body(found.Row.Key) is not { } command || !TryBodyVisual(command.Visual, out var visual)) return null;
        var key = (found.Map.RuntimeMap, entity, animation);
        if (!_fallenPoses.TryGetValue(key, out var load))
        {
            load = AreaFallenPoses.Load(visual, area.ArtSources.GetValueOrDefault(visual.Entry.Source), animation);
            _fallenPoses[key] = load;
            GD.Print($"ARC-COMBAT-005 fallen-pose entity={entity} animation={animation} status={load.Status} used={load.Pose?.Animation} detail={load.Detail}");
        }
        return load.Pose is null ? null : new(load.Frames.Count, load.FramesPerSecond);
    }

    private string AttackStatus()
    {
        if (!AttackMapActive) return string.Empty;
        var state = _attack is null ? string.Empty : AttackApproaching ? " (walking to attack)" : _attack.Player is not null ? " (attacking)" : " (attack repeats)";
        return _attackNotice is null && _attack is null ? (HeroInCombatMode ? " | attack: left-click an NPC, Alt+click an object" : string.Empty)
            : $" | attack{state}: {_attackNotice ?? "-"}";
    }
}
