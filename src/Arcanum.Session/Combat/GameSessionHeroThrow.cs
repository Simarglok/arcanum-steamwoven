using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Randomness;

namespace Arcanum.Session;

/// <summary>
/// ARC-COMBAT-023: one throw of one of the hero's items at a location (<see cref="GameSessionOwner.ThrowHeroItem"/>), as the inventory
/// throws it: the item held on the game cursor and a left press in the game view (ledger TT rows). <see cref="Item"/> is a held item,
/// listed or worn; <see cref="Facts"/> its kind, no-drop flag and script points (a worn item's are the session's own worn record's);
/// <see cref="Target"/> the pressed tile, the throw goal's location. <see cref="Combat"/> is a listed weapon's combat facts (its weapon
/// block, or another item's facts for its uber flag; a worn item's are the session's) and <see cref="Throwable"/> its weapon flag 0x10, which keeps its own
/// damage (WB8). The critter the line of fire to the location names (TW4: a blocker before it, or the critter on its tile) is
/// <see cref="Struck"/> on <see cref="StruckCell"/>, with <see cref="LineOfFire"/> to it and its <see cref="StruckWorn"/> items;
/// without one the item flies to the location unchecked. <see cref="HeroWorn"/>, <see cref="DropMap"/> and <see cref="ItemTriggers"/>
/// are <see cref="SessionAttack"/>'s; the triggers also run the removal's spell steps.
/// </summary>
public sealed record SessionHeroThrow(string Item, SessionGridMoveItem Facts, CellCoord Target)
{
    /// <summary>ARC-UI-086: the units of an ammunition stack the throw splits off (the lift's quantity question, QW1, QW5); required for an
    /// ammunition <see cref="Item"/> (without it the throw is refused as before, <see cref="GameSessionFailure.AttackUnsupported"/>).</summary>
    public int? Count { get; init; }
    /// <summary>ARC-UI-086: the kind of the stack the split makes (the host names it, as <see cref="GameSessionOwner.DropHeroAmmo"/>'s).</summary>
    public SessionItemKind? SplitKind { get; init; }
    public EquipmentItem? Combat { get; init; }
    public bool Throwable { get; init; }
    /// <summary>ARC-SCRIPT-4478 (ledger IAT37): the throw is the press on an object (0x54ED30, which checks the hero before the lift and puts nothing back), not a press on a location or the default-throw click (0x54DE50, which puts the lifted item back when the lift left the hero down).</summary>
    public bool ObjectPress { get; init; }
    public SessionCritterCombat? Struck { get; init; }
    public CellCoord? StruckCell { get; init; }
    /// <summary>The object that is no critter the throw is launched at (pressed, or the line of fire's blocker): it is hit without a roll. Never with <see cref="Struck"/>.</summary>
    public SessionThrowObject? StruckObject { get; init; }
    public SessionLineOfFire? LineOfFire { get; init; }
    public IReadOnlyDictionary<EquipmentSlot, SessionWearItem>? HeroWorn { get; init; }
    public IReadOnlyDictionary<EquipmentSlot, SessionWearItem>? StruckWorn { get; init; }
    /// <summary>ARC-WORLD-1149: the light level 0..255 (255: full light) at the struck critter's cell (as <see cref="SessionAttack.TargetLight"/>); null: full light.</summary>
    public int? StruckLight { get; init; }
    /// <summary>ARC-COMBAT-2435 (ledger TW11): the light level 0..255 at the target tile of a throw that names no struck critter (the location throw's hit roll reads it, 0x4C7160); null: full light. The line of fire of such a throw is <see cref="LineOfFire"/> (its cost; a blocker would be the struck critter).</summary>
    public int? TargetLight { get; init; }
    public Arcanum.Simulation.Items.IDropMap? DropMap { get; init; }
    public ISessionItemTriggers? ItemTriggers { get; init; }
    /// <summary>ARC-SCRIPT-2828: as <see cref="SessionAttack.ArmourScripts"/>, for the hero's own critical self-hit (the only damage step a throw at a location has).</summary>
    public Action<SessionArmourCriticalEvent>? ArmourScripts { get; init; }
    /// <summary>ARC-COMBAT-1955 (0x466E00 → 0x467860, 0x4B3C00 → 0x441980): the host that runs the item's removal scripts (wield off 25 for a worn item, remove-item 28) and its throw script (point 6) before the throw; without it an
    /// item with any of them is refused (<see cref="GameSessionFailure.ItemScriptUnsupported"/>).</summary>
    public ISessionItemScriptHost? Scripts { get; init; }
}

/// <summary>
/// ARC-COMBAT-023: what <see cref="GameSessionOwner.ThrowHeroItem"/> did: the attack on the struck critter (its resolution, the shot in
/// flight, a miss's scatter; null when refused), or without a struck critter the shot alone (no resolution); <see cref="Destination"/>
/// is the tile a shot without a target flies to and ends on leaving (<see cref="ProjectileStrikeKind.DestinationEnd"/>: the location,
/// or a miss's scattered tile; null for a shot at its struck critter). <see cref="RemovalSpells"/> are the removal's spell steps with
/// <see cref="SessionHeroThrow.ItemTriggers"/> (a worn item's unwear, then the removal's, as the drop's).
/// </summary>
public sealed record SessionHeroThrowResult(GameSessionDisposition Disposition, GameSessionFailure Failure, SessionAttackResult? Attack,
    GameSessionVersion Version)
{
    public IReadOnlyList<SessionShot> Shots => Attack?.Shots ?? [];
    public CellCoord? Destination { get; init; }
    /// <summary>ARC-COMBAT-2435: the session threw the item at the location (a throw that named no struck critter, or one whose struck critter's attack was refused after the scripts ran): the host treats no critter as aimed at.</summary>
    public bool AtLocation { get; init; }
    private readonly IReadOnlyList<SessionItemTriggerResult>? _removalSpells;
    public IReadOnlyList<SessionItemTriggerResult> RemovalSpells { get => _removalSpells ?? []; init => _removalSpells = value; }
    /// <summary>ARC-COMBAT-1955 (0x4B3C00): the item's throw script (point 6) answered skip default, so nothing was thrown: the item is back in the hero's list unworn (the original puts it on the hero's tile and inserts it again, 0x4415C0,
    /// 0x4617F0), the removal's and the throw script's own changes kept. The result is <see cref="GameSessionDisposition.Changed"/> with no attack and no shot.</summary>
    public bool ScriptDeclined { get; init; }
    /// <summary>ARC-COMBAT-2415 (TW8, 0x4B65D0): the thrown weapon's ammunition check refused the throw (the hero carries fewer units of the weapon's ammunition type than its consumption): the item left the hero's list and lies on the hero's cell still switched off
    /// (<see cref="GameSessionOwner.QueryItemOff"/>, no flight, no give-back), no attack was made; the host plays the weapon's out-of-ammunition sound on the hero and runs the hero's auto switch (ARC-COMBAT-2698; the original's "message code 3" is that sound). The result is Changed with no attack and no shot.</summary>
    public bool AmmunitionShort { get; init; }
    /// <summary>ARC-COMBAT-1955: the lines the removal and throw scripts printed, in order, for the host to post as it posts any script's printed line.</summary>
    public IReadOnlyList<SessionScriptMessage> Messages { get; init; } = [];
    /// <summary>ARC-COMBAT-1955: the eye candy requests of those scripts, in order, for the host to play.</summary>
    public IReadOnlyList<Arcanum.Scripting.Scr.ScrEyeCandy> EyeCandies { get; init; } = [];
    /// <summary>ARC-COMBAT-1955: the script runs that were made (removal, then throw), as the dispatcher answered them.</summary>
    public IReadOnlyList<SessionItemScriptRun> Scripts { get; init; } = [];
}

public sealed partial class GameSessionOwner
{
    // ARC-COMBAT-023: a pack item's throw for the critter attack: the item, the throw's location and the hero as it throws.
    private sealed record PackThrow(string Item, CellCoord Target, SessionHeroAttack Hero)
    {
        /// <summary>ARC-UI-086: the units and kind of the ammunition split the throw makes at the moment the item leaves.</summary>
        public (int Count, SessionItemKind Kind)? Split { get; init; }
        /// <summary>ARC-COMBAT-2415 (ledger TW8): the ammunition type and units a thrown weapon with an ammunition type takes from the hero's stack when it leaves (the check passed); null for any other item.</summary>
        public (int Type, int Count)? Ammo { get; init; }
    }

    /// <summary>ARC-UI-086 (QW5, 0x4658E0, 0x465A40): the refusal of a split of <paramref name="count"/> units off the hero's ammunition stack
    /// <paramref name="stack"/> into a new stack of <paramref name="kind"/> in the hero's list, as <see cref="DropHeroAmmo"/> checks it, or None.</summary>
    private GameSessionFailure SplitAmmoRefusal(string stack, int count, SessionItemKind? kind)
    {
        if (kind is not { Type: SessionItemType.Ammo } || count <= 0) return GameSessionFailure.InvalidAmmo;
        if (!_inventory.Ammo.TryGetValue(stack, out var source)) return GameSessionFailure.ItemNotAvailable;
        if (source.Units < count) return GameSessionFailure.AmmoShort;
        var emptied = source.Units == count;
        if (emptied && !_durability.Records.ContainsKey(source.Entity) && _durability.Count >= _limits.MaxDurabilityRecords) return GameSessionFailure.BudgetExceeded;
        var freed = emptied ? 1 : 0;
        if (AmmoRecordCount - freed + 1 > _limits.MaxAmmoRecords || _inventory.Held - freed + 1 > _limits.MaxPcItems) return GameSessionFailure.BudgetExceeded;
        return NextObjectEntity(SessionObjectOrigin.Made) is null ? GameSessionFailure.BudgetExceeded : GameSessionFailure.None;
    }

    /// <summary>ARC-UI-086: the split itself (checked by <see cref="SplitAmmoRefusal"/>): the units leave the stack (exactly the count deletes
    /// it, with no remove-item event: the stack path never reaches 0x461A70, QW5) and a new made stack of <paramref name="kind"/> carries them in
    /// the hero's list; the caller then throws it. Returns its entity.</summary>
    private string SplitAmmoForThrow(string stack, int count, SessionItemKind kind)
    {
        var source = _inventory.Ammo[stack];
        var entity = NextObjectEntity(SessionObjectOrigin.Made)!;
        if (source.Units == count) DestroyObject(source.Entity);
        else _inventory.TakeUnits(source, count);
        var item = CreateMadeItem(new(entity, kind, SessionCreatePlace.HeroList, CreatedWeight(kind.Prototype)));
        _inventory.AddStack(new(item.Entity, source.AmmoType, count));
        return item.Entity;
    }

    /// <summary>ARC-UI-094 (QW1, QW5, IW18): the refusal of a split of <paramref name="count"/> coins off the hero's gold pile into a new made gold
    /// item of <paramref name="kind"/> in the hero's list, as <see cref="DropHeroGold"/> checks it, or None.</summary>
    private GameSessionFailure SplitGoldRefusal(int count, SessionItemKind? kind)
    {
        if (kind is not { Type: SessionItemType.Gold } || count <= 0) return GameSessionFailure.InvalidItem;
        if (_inventory.Gold < count) return GameSessionFailure.GoldShort;
        if (GoldRecordCount >= _limits.MaxGoldRecords || _inventory.Held + 1 > _limits.MaxPcItems) return GameSessionFailure.BudgetExceeded;
        return NextObjectEntity(SessionObjectOrigin.Made) is null ? GameSessionFailure.BudgetExceeded : GameSessionFailure.None;
    }

    /// <summary>ARC-UI-094: the split itself (checked by <see cref="SplitGoldRefusal"/>): the coins leave the counter (the last coin takes the pile
    /// with it, HG1) and a new made gold item of <paramref name="kind"/> carries them in the hero's list; the caller then throws it. Returns its entity.</summary>
    private string SplitGoldForThrow(int count, SessionItemKind kind)
    {
        var entity = NextObjectEntity(SessionObjectOrigin.Made)!;
        var weight = CreatedWeight(kind.Prototype);
        _inventory.LoseGold(count);
        var item = CreateMadeItem(new(entity, kind, SessionCreatePlace.HeroList, weight));
        _inventory.AddPile(item.Entity, count);
        return item.Entity;
    }

    // The split a throw makes when the item leaves: an ammunition stack's units or the gold pile's coins.
    private string SplitForThrow(string item, int count, SessionItemKind kind) =>
        _liftedThrow is { } lifted && lifted.Source == item ? lifted.Entity : item == SessionHeroGrid.GoldEntity ? SplitGoldForThrow(count, kind) : SplitAmmoForThrow(item, count, kind);

    /// <summary>
    /// ARC-COMBAT-023 (ledger TT rows, TW rows, WB8): the hero throws one of its items at <see cref="SessionHeroThrow.Target"/>. In the
    /// original the item leaves the hero when the inventory lifts it onto the game cursor (0x5788C0 → its message 0x51: the remove check
    /// 0x466DA0, then the removal 0x466E00 with its wield-off and remove-item events), and the left press in the game view starts the
    /// throw goal 37 (0x54E033 → 0x434F80) whose throw (0x4B3C00) leaves a PC's item where it is, so the session takes it out at the
    /// throw itself. The throw checks with the throwing skill's level and training (skill 3) and the item's thrown range
    /// (<see cref="ThrowRules.Range"/> of its weight under the hero's effective strength, the session's weight row with the hero as holder,
    /// 0x461370); there is no reach test (the press throws at any tile). With a struck critter it is <see cref="AttackCritter"/>'s attack
    /// at the struck critter's distance with the line of fire's cover, a flight (<see cref="SessionAttack.Flight"/>) whose item strikes
    /// with <see cref="ThrowRules.ThrownWeapon"/> (WB8: a throwable weapon its own damage, anything else the damage of its weight), a
    /// missed throw scattering from the location (RH2); no ammunition of a wielded weapon is spent and a wielded boomerang still away does
    /// not refuse it. Without one the item flies to the location: nothing is rolled (NOT READY: the original's dispatcher still runs the
    /// shared check without a target, 0x4B34B9, so a failed throw at an empty tile scatters, TT3). Either way the item leaves its list or
    /// slot in a revision of its own and lies hidden on the hero's cell (0x4415C0, no decay) until the host lands it
    /// (<see cref="LandThrownItem"/>) or gives the flight up (<see cref="EndShot"/>). No action points here: the turn-based host charges
    /// <see cref="TurnBasedRules.ThrowActionCost"/>. ARC-UI-086: an ammunition stack throws the <see cref="SessionHeroThrow.Count"/> units the
    /// lift asked for (QW1, QW5): at the moment the item leaves they are split off into a new made stack of <see cref="SessionHeroThrow.SplitKind"/>
    /// (the stack path runs no remove check and no remove-item event, so the no-drop flag and the remove-item script do not refuse it), and that stack
    /// is the thrown item (its weight, range and damage are those of its units); no count refuses as before. ARC-UI-094: the hero's gold pile (<see cref="SessionHeroGrid.GoldEntity"/>) throws the same way: the coins
    /// split off into a new made gold item of <see cref="SessionHeroThrow.SplitKind"/> (a coin weighs nothing, HG1), and the item lands as the pile to
    /// pick up (<see cref="TakePlaced"/>). ARC-COMBAT-1955 (TT1, TT8, TW3): with <see cref="SessionHeroThrow.Scripts"/> the removal's wield-off script (25, a worn item) and remove-item script (28), then the item's throw script (point 6, the
    /// hero as the triggerer, no other object) run first (<see cref="RunHeroThrowScripts"/>); a throw script that answers skip default throws nothing and puts the item back in the hero's list unworn
    /// (<see cref="SessionHeroThrowResult.ScriptDeclined"/>). ARC-COMBAT-2182 (TW3, QW5): a split stack's throw script runs for the stack the split would make (no removal script: the stack path runs none), before anything is split; an answer of skip default throws
    /// nothing and the units stay in the stack, the run's flag, store and message changes kept. ARC-COMBAT-2413: for the whole ammunition stack the source is destroyed and the made stack stays in its place (the lift's new object, merged into nothing, <see cref="GameSessionOwner.RemakeWholeAmmoStack"/>), keeping the slots and calls the runs left on it. NOT READY: a split stack's throw script together with an insert-item script (refused,
    /// <see cref="GameSessionFailure.ItemScriptUnsupported"/>; so is any of the scripts without the host),
    /// the struck critter's alert and the landing's item event (PF10). Steamwoven differences: the item leaves
    /// at the throw, not at the lift, so a worn item's own values (its armour, its effects on the hero's strength) still count for the
    /// throw's range and check; a critical miss's weapon and ammunition steps read the weapon the hero still wields (as CW3; not read for
    /// a pack throw). A struck critter that is dead is thrown at like a living one (ARC-COMBAT-2392, TW8: the roll is against the corpse, no dodge, no damage). ARC-COMBAT-2390: once item scripts ran, a struck critter whose attack is refused (a refusal the scripts' runs brought about) is thrown at as the location by the session itself, so the scripts do not run twice.
    /// Refused before any effect, in order: no hero (<see cref="GameSessionFailure.AttackUnavailable"/>), invalid item facts
    /// (<see cref="GameSessionFailure.InvalidItem"/>), a location or struck cell outside 0 .. 2^24 − 1, a struck critter without its cell
    /// or the reverse, a line-of-fire cost outside 0 .. 100,000 (<see cref="GameSessionFailure.InvalidAttack"/>), an item the hero does not
    /// hold (<see cref="GameSessionFailure.ItemNotAvailable"/>), a kind other than the saved one (<see cref="GameSessionFailure.InventoryMismatch"/>),
    /// invalid combat facts (<see cref="GameSessionFailure.InvalidItem"/>: a weapon without its weapon block, a weapon block on another
    /// kind), or gold or ammunition without a count (<see cref="GameSessionFailure.AttackUnsupported"/>), a worn ammunition stack
    /// (<see cref="GameSessionFailure.InvalidItem"/>), a bad count or split kind (<see cref="GameSessionFailure.InvalidAmmo"/>, gold: <see cref="GameSessionFailure.InvalidItem"/>), fewer units or coins
    /// (<see cref="GameSessionFailure.AmmoShort"/>, <see cref="GameSessionFailure.GoldShort"/>), the budgets of the split (<see cref="GameSessionFailure.BudgetExceeded"/>), the scripts above
    /// (<see cref="GameSessionFailure.ItemScriptUnsupported"/>, and a run the session cannot apply), the no-drop flag (the remove check: <see cref="GameSessionFailure.ItemNotDroppable"/>),
    /// an item that is the source of a spell run or a worn item with the item spells mark without triggers
    /// (<see cref="GameSessionFailure.ItemEffectUnsupported"/>), a wielded boomerang whose shot is away (<see cref="GameSessionFailure.WeaponInFlight"/>),
    /// then <see cref="AttackCritter"/>'s refusals (with a struck critter) or the hero's worn items, the flight budget, the version and the
    /// revision. An inactive hero throws nothing (NoChange; the original puts the item back, 0x575770).
    /// </summary>
    public SessionHeroThrowResult ThrowHeroItem(GameSessionVersion expected, SessionHeroThrow request)
    {
        try { return ThrowHeroItemRun(expected, request); }
        finally { _liftedThrow = null; }
    }

    private SessionHeroThrowResult ThrowHeroItemRun(GameSessionVersion expected, SessionHeroThrow request)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Facts);
        // ARC-COMBAT-1955: the scripts the throw ran (null: none): a refusal after they took effect (the location throw's own checks) is a changed session with the failure named, a refusal before that carries the runs only.
        ItemScriptRuns? runs = null;
        var applied = false;
        SessionHeroThrowResult Refused(GameSessionFailure failure)
        {
            // ARC-COMBAT-2182: the slots and deferred calls a split stack's throw script left on an item the throw then never made (the stack still holds its units) go.
            if (runs is not null && applied && NextObjectEntity(SessionObjectOrigin.Made) is { } stray) ForgetNeverMadeThrowItem(stray);
            return runs is null ? new(GameSessionDisposition.Rejected, failure, null, Version)
                : With(new(applied ? GameSessionDisposition.Changed : GameSessionDisposition.Rejected, failure, null, Version));
        }
        SessionHeroThrowResult With(SessionHeroThrowResult made) => runs is null ? made
            : made with { Scripts = runs.Runs, Messages = applied || made.Disposition != GameSessionDisposition.Rejected ? runs.Messages : [], EyeCandies = applied || made.Disposition != GameSessionDisposition.Rejected ? runs.EyeCandies : [] };
        if (_hero is null) return Refused(GameSessionFailure.AttackUnavailable);
        var facts = request.Facts;
        var struck = request.Struck is not null;
        var gold = request.Item == SessionHeroGrid.GoldEntity;
        var found = FindThrownItem(request, out var kind, out var worn, out var combat);
        if (found != GameSessionFailure.None) return Refused(found);
        var weapon = kind.Type == SessionItemType.Weapon;
        var ammoSplit = kind.Type == SessionItemType.Ammo;
        var split = ammoSplit || gold;
        var points = worn?.ScriptPoints ?? facts.ScriptPoints;
        // ARC-COMBAT-1955: the removal's scripts (0x467860: wield off for a worn item, then remove-item; the stack path of the split runs none, QW5) and the throw script (point 6) run under the host. ARC-COMBAT-2182: the throw script of a split
        // stack runs for the stack the split makes (its entity is planned before the scripts, RunHeroThrowScripts). ARC-COMBAT-2183: a throw script that refuses gives the item back (0x4617F0), which runs its insert-item script after the throw script. ARC-SCRIPT-2855: a split stack (ammunition, gold) whose throw script refuses gives its units back by a merge, which runs the insert-item script (21) on the incoming stack before it is destroyed.
        // ARC-SCRIPT-2900 (exe read 0x578EA0 → 0x464830/0x4658E0 → 0x43CCA0 → 0x466E00 → 0x467860): the lift of the WHOLE gold pile or ammunition stack destroys the source and makes the new object that is thrown, so the source's remove-item script (28) runs at the lift with the hero as the
        // triggerer (the destroy script, point 2, first and not run: #2759); a part of a stack lowers its count and runs none.
        var wholeStack = split && request.Count is { } thrownCount && (gold ? thrownCount == _inventory.Gold : _inventory.Ammo.TryGetValue(request.Item, out var held) && held.Units == thrownCount);
        var removal = worn is not null && points.Contains(SessionScriptPoint.WieldOff) || (!split ? points.Contains(SessionScriptPoint.RemoveItem) : wholeStack && StackRemovesOnLift(request.Item, points));
        // A worn item's own record keeps only the wear events' points (21, 24, 25, 28), so the throw and insert-item points are read from the host's facts too.
        var throwScript = points.Contains(SessionScriptPoint.Throw) || facts.ScriptPoints.Contains(SessionScriptPoint.Throw);
        if ((removal || throwScript) && request.Scripts is null) return Refused(GameSessionFailure.ItemScriptUnsupported);
        if (!split && (facts.NoDrop || worn?.Item.NoDrop == true)) return Refused(GameSessionFailure.ItemNotDroppable);
        var triggers = request.ItemTriggers;
        if (triggers is null && (worn?.ItemSpells == true || HasItemRuns(request.Item))) return Refused(GameSessionFailure.ItemEffectUnsupported);
        // A wielded boomerang away on its own shot is not in the hand to throw (its shot still names it).
        if (ThrownAway(request.Item)) return Refused(GameSessionFailure.WeaponInFlight);

        if (removal || throwScript)
        {
            // ARC-COMBAT-2176: with a struck critter the scripts run only when the attack on it would not refuse the throw, judged on the hero as it is before them.
            var scripted = RunHeroThrowScripts(expected, request, worn, points, split, throwScript,
                struck ? ThrownHero(request, ammoSplit, weapon, combat, out _) : null);
            if (scripted.Done is { } done) return done;
            (runs, applied) = (scripted.Runs, scripted.Applied);
            if (applied) expected = Version;
            // ARC-SCRIPT-4450: a lift that ran at its lines took the worn item out of its place already, so the hero's worn items the throw's checks compare (the host read them before the lift) no longer name it.
            if (_liftedThrow is { } lifted && request.HeroWorn is { } wornNow)
                request = request with { HeroWorn = wornNow.Where(pair => pair.Value.Entity != lifted.Source).ToDictionary(pair => pair.Key, pair => pair.Value) };
        }

        var hero = ThrownHero(request, ammoSplit, weapon, combat, out var range);
        var wornBefore = worn is not null;
        SessionHeroThrowResult? result = null;
        // ARC-COMBAT-2415 (TW8, 0x4B65D0): a thrown weapon with an ammunition type is checked by the dispatcher before any roll: the hero's units of that type against the weapon's consumption (field 126). Enough: they are spent at the throw (the attack's spend, in
        // order with its rolls), and the throw goes on; fewer: nothing is thrown and the item stays on the hero's tile switched off.
        (int Type, int Count)? ammo = null;
        if (weapon && combat?.Weapon is { AmmoType: { } ammoType } ammoWeapon)
        {
            if (ThrownUnitsShort(combat))
            {
                var left = ThrowRefusedForAmmunition(expected, request);
                if (left.Failure != GameSessionFailure.None) return Refused(left.Failure);
                if (left.Result!.Disposition == GameSessionDisposition.NoChange) return With(left.Result);
                result = left.Result;
                struck = false;
            }
            else if (ammoWeapon.AmmoConsumption > 0) ammo = (ammoType, ammoWeapon.AmmoConsumption);
        }
        if (struck)
        {
            // ARC-DEV-261: no TakingDamage here: the throw always flies and its hit is deferred, so the script is asked at the landing (LandShot with the host's SessionAttack).
            var attack = HeroThrowAttack(request, triggers);
            var attacked = CritterAttack(expected, attack, null, new PackThrow(request.Item, request.Target, hero) { Split = split ? (request.Count!.Value, request.SplitKind!.Value) : null, Ammo = ammo });
            // ARC-COMBAT-1955: a struck critter that is dead no longer refuses the attack (ARC-COMBAT-2392); the host would throw again without it, but the scripts ran already and must not run twice, so after them the session throws at the location itself.
            // ARC-COMBAT-2390: so does any other refusal of the attack that only the scripts' runs could bring about (the preflight judged the throw before them): the original's throw flies in any case (its hit is
            // deferred, ARC-DEV-261), so the item is thrown at the location below, whose own checks (worn items, an inactive hero, the budget, the version, the revision) refuse what binds a throw of any kind.
            var late = runs is not null && attacked.Disposition is GameSessionDisposition.NoChange or GameSessionDisposition.Rejected;
            if (attacked.Disposition == GameSessionDisposition.Rejected && runs is null) return Refused(attacked.Failure);
            if (late) struck = false;
            else
            {
                result = new(attacked.Disposition, GameSessionFailure.None, attacked, Version) { Destination = attacked.Scatter };
                if (attacked.Shots.Count == 0) return With(result);
            }
        }
        if (result is null)
        {
            // The hero's own checks, as the attack's: its worn items; an inactive hero throws nothing (the press puts it back, 0x54E021).
            if (!ValidWear(new SessionWearSide { Life = SessionLifeTarget.Hero, Worn = request.HeroWorn }, new SessionWearSide(), targetBroken: false, wear: null))
                return Refused(GameSessionFailure.InvalidWear);
            var life = _life.Hero!.Value.State;
            if (!LifeRules.Evaluate(life, HeroLifeFacts(life)).IsActive) return With(new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, Version));
            if (ShotsInFlight > MaxShotsInFlight - 1) return Refused(GameSessionFailure.BudgetExceeded);
            if (!IsCurrent(expected)) return Refused(GameSessionFailure.StaleVersion);
            if (_revision == long.MaxValue) return Refused(GameSessionFailure.RevisionExhausted);
            var located = ThrowAtLocation(request, hero, range, split, ammo);
            if (located.Failure != GameSessionFailure.None) return Refused(located.Failure);
            result = located.Result!;
        }
        if (triggers is null || split) return With(result);
        return With(result with { RemovalSpells = RemovalSpellSteps(triggers, request.Item, wornBefore), Version = Version });
    }

    /// <summary>
    /// ARC-COMBAT-2435 (ledger TW11, 0x4C7160 with no defender, 0x4B39B0): the hero's throw that names no struck critter (a tile press, the default-throw click, a clear line of fire) rolls as a throw at a location: the hit location, the technology
    /// failure and magick cancel rolls (they cannot succeed for a throw), the hit and the critical (<see cref="AttackRequest.NoDefender"/>: only the distance, the line of fire's cost, the light at the tile and the thrower's own flags count, no dodge),
    /// the critical miss's own rolls and, for any miss, the scatter direction. A hit flies to the tile and lands striking nothing; a miss flies toward its scattered tile and strikes the critters it passes (the shot's landing); a critical miss turns
    /// on the hero as for any attack (its damage step and the item steps after it).
    /// A throw launched at an object that is no critter (<see cref="SessionHeroThrow.StruckObject"/>) is a hit without the skill roll: no light, cover, range or scatter; the shot carries the object and strikes it where it leaves its tile
    /// (<see cref="LandShotOnObject"/>), so the result names no <see cref="SessionHeroThrowResult.Destination"/>.
    /// </summary>
    private (GameSessionFailure Failure, SessionHeroThrowResult? Result) ThrowAtLocation(SessionHeroThrow request, SessionHeroAttack hero, int range, bool split, (int Type, int Count)? ammo = null)
    {
        // The hero's own checks, as the attack's: its worn items; an inactive hero throws nothing (the press puts it back, 0x54E021).
        var heroSide = new SessionWearSide { Life = SessionLifeTarget.Hero, Worn = request.HeroWorn };
        if (!ValidWear(heroSide, new SessionWearSide(), targetBroken: false, wear: null)) return (GameSessionFailure.InvalidWear, null);
        var life = _life.Hero!.Value.State;
        if (!LifeRules.Evaluate(life, HeroLifeFacts(life)).IsActive) return (GameSessionFailure.None, new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, Version));
        if (ShotsInFlight > MaxShotsInFlight - 1) return (GameSessionFailure.BudgetExceeded, null);
        // A location throw may take three revisions before the damage (the fate, the item leaving the hand, the self-hit).
        if (_revision >= long.MaxValue - 2) return (GameSessionFailure.RevisionExhausted, null);
        var distance = ProjectileRules.Distance(_actor.Cell, request.Target);
        if (distance < 0) return (GameSessionFailure.InvalidAttack, null);
        var thing = request.StruckObject?.Defender(o => StruckDefender(o.Target, o.Item, o.ItemFacts, decided: false, out _));
        var check = LocationThrow(request, hero, thing);
        var rolls = new TrialCombatRolls(new SeededRandom(_random.Seed, _random.Draws));
        AttackResolution? resolved = null;
        int? scatterRotation = null;
        try
        {
            resolved = AttackResolver.Resolve(check, rolls, OriginalCriticalEffects.Instance, _rules.Combat);
            // 0x4B39B0 (0x4CEF00(0, 7)): a missed throw's direction follows the dispatcher's decisions.
            if (resolved.Refusal == AttackRefusal.None && resolved.Outcome == AttackOutcome.Miss)
                scatterRotation = rolls.Roll(CombatRollPurpose.ThrowScatter, 0, ThrowRules.ScatterDirections - 1);
        }
        // The project's random stream is bounded and the original's is not: a throw whose rolls the stream cannot give flies to its tile unrolled (a thrown item is never refused for it once a script ran).
        catch (TrialCombatRolls.ExhaustedException) { resolved = null; scatterRotation = null; }
        catch (ArgumentException) { return (GameSessionFailure.InvalidAttack, null); }
        if (resolved is null)
        {
            var legacyItem = split ? SplitForThrow(request.Item, request.Count!.Value, request.SplitKind!.Value) : request.Item;
            Throw(legacyItem, null);
            // ARC-COMBAT-2415: the ammunition a thrown weapon takes goes at the throw whether or not its rolls could be drawn.
            SessionAmmoUse? unrolledAmmo = ammo is { } unrolled ? SpendAmmo(Version, SessionAmmoHolder.Hero, unrolled.Type, unrolled.Count) : null;
            if (unrolledAmmo is { Disposition: GameSessionDisposition.Rejected } unrolledRefused)
                return (GameSessionFailure.None, new(GameSessionDisposition.Changed, GameSessionFailure.None,
                    new(GameSessionDisposition.Changed, GameSessionFailure.None, null, null, null, null, null, unrolledRefused.Failure, Version) { Ammunition = unrolledRefused }, Version) { AtLocation = true });
            var flying = Launch(new FlightDomain.PendingShot(FlightDomain.ShotFacts.Of(hero), AttackResolver.ForcedHit(false), false, null, null)
                { Thrown = new SessionThrownShot(legacyItem, range), WeaponItem = legacyItem }, 1);
            return (GameSessionFailure.None, new(GameSessionDisposition.Changed, GameSessionFailure.None,
                new(GameSessionDisposition.Changed, GameSessionFailure.None, null, null, null, null, null, GameSessionFailure.None, Version) { Shots = flying, Ammunition = unrolledAmmo }, Version) { Destination = request.Target, AtLocation = true });
        }
        var resolution = resolved;
        if (resolution.Refusal != AttackRefusal.None) return (GameSessionFailure.InvalidAttack, null);
        _random = rolls.Trial;
        // The fate the resolver used (FT6) is cleared at once, in a revision of its own before the item leaves.
        if (resolution.Fate != FateUse.None)
        {
            ClearUsedAttackFate(resolution.Fate);
            Revise();
        }
        var thrownItem = split ? SplitForThrow(request.Item, request.Count!.Value, request.SplitKind!.Value) : request.Item;
        heroSide = heroSide with { Worn = Throw(thrownItem, request.HeroWorn) };
        // ARC-COMBAT-2415 (TW8, 0x4B65D0): a thrown weapon's ammunition goes for a hit or a miss, before the item flies (the attack's order).
        SessionAmmoUse? ammunition = ammo is { } use ? SpendAmmo(Version, SessionAmmoHolder.Hero, use.Type, use.Count) : null;
        if (ammunition is { Disposition: GameSessionDisposition.Rejected } refusedSpend)
            return (GameSessionFailure.None, new(GameSessionDisposition.Changed, GameSessionFailure.None,
                new(GameSessionDisposition.Changed, GameSessionFailure.None, resolution, null, null, null, null, refusedSpend.Failure, Version) { Ammunition = refusedSpend }, Version) { AtLocation = true });
        var scatter = scatterRotation is { } rotation ? ScatterThrow(request.Target, hero.SkillLevel, rotation, request.DropMap) : (CellCoord?)null;
        var hit = resolution.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit;
        var shots = Launch(new FlightDomain.PendingShot(FlightDomain.ShotFacts.Of(hero), resolution, hit, null, thing is null ? null : ShotObjectKey(request.StruckObject!.Attack))
            { Thrown = new SessionThrownShot(thrownItem, range), WeaponItem = thrownItem }, 1);
        CellCoord? destination = thing is null ? scatter ?? request.Target : null;
        // ARC-COMBAT-2979: nothing is applied at the throw: a hit waits for the strike and a critical miss hurts nobody.
        return (GameSessionFailure.None, new(GameSessionDisposition.Changed, GameSessionFailure.None,
            new(GameSessionDisposition.Changed, GameSessionFailure.None, resolution, null, null, null, null, GameSessionFailure.None, Version) { Shots = shots, Scatter = scatter, Ammunition = ammunition }, Version) { Destination = destination, AtLocation = thing is null });
    }

    /// <summary>
    /// ARC-COMBAT-2415 (ledger TW8): the hero's throw of a weapon with an ammunition type whose units the hero lacks. The dispatcher refuses before any roll: nothing is rolled or spent, and the thrown item, which the
    /// original took out of the hero's list at the lift, is not given back: it stays on the hero's tile switched off (object flag 0x2, the field a script's toggle writes, so <see cref="QueryItemOff"/> reads it and no window lists it), in two revisions
    /// (the item leaving its list, the off flag), after the hit-location roll the dispatcher draws first (<see cref="DrawHitLocationBeforeAmmunitionRefusal"/>). An inactive hero throws nothing (NoChange, as <see cref="ThrowAtLocation"/>). The host plays the out-of-ammunition sound on the hero (<see cref="SessionHeroThrowResult.AmmunitionShort"/>). The refusal's sound and the hero's auto switch
    /// (ARC-COMBAT-2698) belong to the host; the session itself reaches neither.
    /// </summary>
    private (GameSessionFailure Failure, SessionHeroThrowResult? Result) ThrowRefusedForAmmunition(GameSessionVersion expected, SessionHeroThrow request)
    {
        if (!ValidWear(new SessionWearSide { Life = SessionLifeTarget.Hero, Worn = request.HeroWorn }, new SessionWearSide(), targetBroken: false, wear: null)) return (GameSessionFailure.InvalidWear, null);
        var life = _life.Hero!.Value.State;
        if (!LifeRules.Evaluate(life, HeroLifeFacts(life)).IsActive) return (GameSessionFailure.None, new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, Version));
        if (!IsCurrent(expected)) return (GameSessionFailure.StaleVersion, null);
        if (_revision >= long.MaxValue - 1) return (GameSessionFailure.RevisionExhausted, null);
        DrawHitLocationBeforeAmmunitionRefusal();
        Throw(request.Item, request.HeroWorn);
        var off = ApplyChanges(Version, null, [new(_actor.Map, SessionItemOff.Key(request.Item), 1)]);
        return (GameSessionFailure.None, new(GameSessionDisposition.Changed, off.Disposition == GameSessionDisposition.Rejected ? off.Failure : GameSessionFailure.None, null, Version) { AmmunitionShort = true });
    }

    // ARC-COMBAT-2415 (0x4B3170, the shared check's order, ARC-COMBAT-012): the dispatcher rolls the hit location (d100) before its ammunition check, so a refused throw has drawn that one roll from the project's stream, as the resolver's own refusal does. A stream that
    // cannot give it (the bounded project stream) draws nothing: the refusal does not depend on it.
    private void DrawHitLocationBeforeAmmunitionRefusal()
    {
        var rolls = new TrialCombatRolls(new SeededRandom(_random.Seed, _random.Draws));
        try { rolls.Roll(CombatRollPurpose.HitLocation, 1, 100); }
        catch (TrialCombatRolls.ExhaustedException) { return; }
        _random = rolls.Trial;
    }

    // The item a throw takes: held and switched on, of the kind the host names, and its units when a stack is split; with its worn record and its weapon facts.
    private GameSessionFailure FindThrownItem(SessionHeroThrow request, out SessionItemKind kind, out SessionWornItem? worn, out EquipmentItem? combat)
    {
        var facts = request.Facts;
        (kind, worn, combat) = (default, null, null);
        if (!SessionValidation.Entity(request.Item) || facts.ScriptPoints is null || !Enum.IsDefined(facts.Kind.Type) ||
            facts.ScriptPoints.Any(point => point is < 0 or > SessionScriptPoint.Last)) return GameSessionFailure.InvalidItem;
        var struck = request.Struck is not null;
        if (!DropCellFits(request.Target) || struck != request.StruckCell.HasValue || struck && request.StruckObject is not null || request.StruckCell is { } at && !DropCellFits(at) ||
            request.LineOfFire is { Cost: < 0 or > AttackResolver.MaxMagnitude } || request.TargetLight is < 0 or > AttackRules.MaxLightLevel) return GameSessionFailure.InvalidAttack;
        var gold = request.Item == SessionHeroGrid.GoldEntity;
        if ((gold ? _inventory.Gold > 0 ? SessionHeroGrid.GoldKind : (SessionItemKind?)null : HeldKind(request.Item)) is not { } held) return GameSessionFailure.ItemNotAvailable;
        kind = held;
        if (kind != facts.Kind) return GameSessionFailure.InventoryMismatch;
        // ARC-SCRIPT-2386 (IV15, throw node 0x42AB90): an item that is switched off (a script's toggle; the map data's own bit is not read here) is not thrown; the window does not offer it either.
        if (!gold && QueryItemOff(_actor.Map, request.Item, dataOff: false)) return GameSessionFailure.ItemNotAvailable;
        worn = _equipment.SlotOf(request.Item) is { } slot ? _equipment.Worn[slot] : null;
        combat = worn?.Item ?? request.Combat;
        var weapon = kind.Type == SessionItemType.Weapon;
        if (worn is null && request.Combat is not null && !EquipmentRules.IsValid(request.Combat) ||
            weapon != (combat is { Kind: EquipmentItemKind.Weapon, Weapon: not null })) return GameSessionFailure.InvalidItem;
        // The lift's quantity split (0x4658E0) takes gold and ammunition another way: the hero's gold pile (ARC-UI-090) and an ammunition stack split off
        // the count the lift asked for (ARC-UI-094, ARC-UI-086), another stack is thrown whole.
        var ammoSplit = kind.Type == SessionItemType.Ammo;
        var split = ammoSplit || gold;
        if (split && request.Count is null) return GameSessionFailure.AttackUnsupported;
        if (ammoSplit && worn is not null) return GameSessionFailure.InvalidItem;
        if (split && (gold ? SplitGoldRefusal(request.Count!.Value, request.SplitKind) : SplitAmmoRefusal(request.Item, request.Count!.Value, request.SplitKind)) is var splitFailure
            && splitFailure != GameSessionFailure.None) return splitFailure;
        return GameSessionFailure.None;
    }

    SessionAttemptStrike? IActionChancePort.Throw(SessionHeroThrow request)
    {
        if (request.StruckObject is not null) return null;
        if (_hero is null || !HeroActs()) return new(GameSessionFailure.AttackUnavailable);
        if (FindThrownItem(request, out var kind, out var worn, out var combat) is var failure && failure != GameSessionFailure.None) return new(failure);
        if (kind.Type is not (SessionItemType.Ammo or SessionItemType.Gold) && (request.Facts.NoDrop || worn?.Item.NoDrop == true)) return new(GameSessionFailure.ItemNotDroppable);
        if (ThrownAway(request.Item)) return new(GameSessionFailure.WeaponInFlight);
        var weapon = kind.Type == SessionItemType.Weapon;
        if (weapon && ThrownUnitsShort(combat)) return new(GameSessionFailure.AmmoShort);
        var hero = ThrownHero(request, kind.Type == SessionItemType.Ammo, weapon, combat, out _);
        if (request.Struck is not { } target) return new(GameSessionFailure.None, LocationThrow(request, hero, null));
        if (Resolve(target.Target, out var record, out var facts, out _) is var resolved && resolved != GameSessionFailure.None) return new(resolved);
        var attack = HeroThrowAttack(request, null);
        if (attack.TargetLight is < 0 or > AttackRules.MaxLightLevel || StrikeDefender(attack, target, record, facts!) is not { } defender) return new(GameSessionFailure.InvalidAttack);
        return new(GameSessionFailure.None, StrikeRequest(attack, hero, defender, null, new PackThrow(request.Item, request.Target, hero), request.Item));
    }

    private bool ThrownAway(string item) => _flights.Shots.Values.Any(pending => pending.Boomerang && pending.WeaponItem == item);

    // Whether the hero carries fewer units than a thrown weapon with an ammunition type takes.
    private bool ThrownUnitsShort(EquipmentItem? combat) => combat?.Weapon is { AmmoType: { } type } weapon &&
        (type is >= 0 and < SessionAmmoRecord.AmmoTypes && HeroStackOfType(type) is { } carried ? carried.Units : 0) < weapon.AmmoConsumption;

    // The check of a throw that names no struck critter: at the tile, or at a thing on it.
    private AttackRequest LocationThrow(SessionHeroThrow request, SessionHeroAttack hero, (Combatant Combatant, AttackTargetKind Kind)? thing)
    {
        // A throw whose struck critter's attack was refused after the scripts ran flies to the location: the line carried is the struck critter's, not the location's, so it counts for nothing.
        var line = request.Struck is null ? request.LineOfFire : null;
        return new()
        {
            Attacker = hero.Combatant, Target = thing?.Combatant ?? hero.Combatant with { LightLevel = request.TargetLight ?? AttackRules.MaxLightLevel }, TargetKind = thing?.Kind ?? AttackTargetKind.Critter,
            Weapon = hero.Weapon, Skill = hero.Skill, SkillLevel = hero.SkillLevel, Training = hero.Training,
            Distance = ProjectileRules.Distance(_actor.Cell, request.Target), CoverRating = line?.Cost ?? 0, LineOfFireBlocked = line?.Blocked ?? false,
            Difficulty = _difficulty, DeferHit = true, NoDefender = thing is null,
        };
    }

    // The hero as it throws: the throwing skill, the item's thrown range (the check's and the flight's, PF9) and, as the attack's weapon range (0x465E30: a weapon's range field and magic adjustment, anything else 1), its reach.
    private SessionHeroAttack ThrownHero(SessionHeroThrow request, bool ammoSplit, bool weapon, EquipmentItem? combat, out int range)
    {
        var kind = request.Facts.Kind;
        var carry = HeroCarryFacts();
        var weight = carry is { } held ? Math.Clamp(CarryDomain.HeroItemWeight(held, ammoSplit ? CarriedUnits(_liftedThrow?.Entity ?? request.Item, request.Count!.Value) : Carried(request.Item, kind.Type)), 0, ThrowRules.MaxWeight) : 0;
        var hero = QueryHeroAttack()!;
        var throwing = HeroSkills()[Arcanum.Simulation.Skills.Skill.Throwing];
        range = ThrowRules.Range(hero.Combatant.Strength, throwing.Training, weight);
        var aptitude = HeroAptitude();
        var reach = weapon ? EquipmentRules.Weapon(new Dictionary<EquipmentSlot, EquipmentItem> { [EquipmentSlot.Weapon] = combat! }, aptitude).Range : 1;
        return hero with
        {
            Weapon = ThrowRules.ThrownWeapon(combat, request.Throwable, weight, aptitude, range), Skill = CombatSkill.Throwing,
            SkillLevel = throwing.Level, Training = throwing.Training, Range = reach, Supported = true,
        };
    }

    // The attack on the struck critter that the throw makes (ARC-DEV-261: no TakingDamage here: the throw always flies and its hit is deferred, so the script is asked at the landing, LandShot with the host's SessionAttack).
    private SessionAttack HeroThrowAttack(SessionHeroThrow request, ISessionItemTriggers? triggers) => new(request.Struck!)
    {
        Flight = true,
        Distance = ProjectileRules.Distance(_actor.Cell, request.StruckCell!.Value),
        LineOfFire = request.LineOfFire,
        HeroWorn = request.HeroWorn,
        TargetWorn = request.StruckWorn,
        TargetCell = request.StruckCell,
        TargetLight = request.StruckLight,
        DropMap = request.DropMap,
        ItemTriggers = triggers,
    };

    // The removal's spell steps of a hero's item leaving its list or slot (ARC-COMBAT-023): a worn item's unwear executor, then the removal's.
    private static IReadOnlyList<SessionItemTriggerResult> RemovalSpellSteps(ISessionItemTriggers triggers, string item, bool worn)
    {
        var spells = new List<SessionItemTriggerResult>();
        if (worn) spells.Add(triggers.Withdraw(ItemSpellTriggerRules.Unwear, item, SessionEventKinds.PlayerEntity));
        spells.Add(triggers.Remove(item, SessionSpellCaster.Hero));
        return spells.AsReadOnly();
    }

    /// <summary>ARC-COMBAT-023: the thrown range of one of the hero's items now (<see cref="ThrowRules.Range"/>: its weight with the hero as
    /// holder under the hero's effective strength and throwing training), for the host's cursor and the flight's end; null without a hero
    /// or for an item the hero does not hold.</summary>
    public int? QueryHeroThrowRange(string item, int? units = null)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(item)) throw new ArgumentException("Invalid entity id.", nameof(item));
        if (_hero is null || (item == SessionHeroGrid.GoldEntity ? _inventory.Gold > 0 ? SessionHeroGrid.GoldKind : (SessionItemKind?)null : HeldKind(item)) is not { } kind) return null;
        // ARC-UI-086: of an ammunition stack only the units the throw would split off count.
        var weight = HeroCarryFacts() is { } held ? Math.Clamp(CarryDomain.HeroItemWeight(held, units is { } n && kind.Type == SessionItemType.Ammo ? CarriedUnits(item, Math.Max(0, n)) : Carried(item, kind.Type)), 0, ThrowRules.MaxWeight) : 0;
        return ThrowRules.Range(QueryHeroAttack()!.Combatant.Strength, HeroSkills()[Arcanum.Simulation.Skills.Skill.Throwing].Training, weight);
    }

    /// <summary>ARC-COMBAT-023: what a throw costs the hero in a round under the session's rule mode (<see cref="TurnBasedRules.ThrowActionCost"/>).</summary>
    public int QueryHeroThrowCost()
    {
        ThrowIfDisposed();
        return TurnBasedRules.ThrowActionCost(localPc: true, _rules.Combat);
    }

    /// <summary>
    /// ARC-COMBAT-017 (ledger RH2, TW rows): the hero's attack with a wielded weapon the host names as "default throws" (<paramref name="requested"/>) becomes a throw: the throwing skill's level
    /// and training, and the weapon's range the thrown range of its weight under the hero's effective strength (<see cref="ThrowRules.Range"/>); the reach test before it stays the weapon's (RH1). A
    /// weapon the remove check refuses (no drop, 0x466DA0) stays in the hand and attacks as without the flag (0x434B00). Refused (<see cref="GameSessionFailure.InvalidAttack"/>): a throw that does
    /// not fly, a weight outside 0..<see cref="ThrowRules.MaxWeight"/>, no wielded weapon, or one whose skill is not melee (the only installed "default throws" weapon, the throwing dagger 6072, is
    /// a melee weapon; a bow's ammunition or a boomerang's return would follow other rules, TW7). ARC-SCRIPT-042: a weapon worn with item event scripts is refused
    /// (<see cref="GameSessionFailure.ItemScriptUnsupported"/>): the throw's removal would run them. ARC-COMBAT-1947 (0x462930): the item thrown is the first other item of the wielded weapon's
    /// prototype the hero holds (<see cref="SameKindSpare"/>), the wielded one only when there is none; the hand keeps its weapon while spares last.
    /// </summary>
    private GameSessionFailure ThrowingHero(ref SessionHeroAttack hero, SessionThrow? requested, bool flight, out string? thrown)
    {
        thrown = null;
        if (requested is null) return GameSessionFailure.None;
        if (!flight || requested.Weight is < 0 or > ThrowRules.MaxWeight || hero.Weapon.Kind != WeaponKind.Weapon || hero.Skill != CombatSkill.Melee
            || !_equipment.Worn.TryGetValue(EquipmentSlot.Weapon, out var wielded)) return GameSessionFailure.InvalidAttack;
        if (EquipmentRules.CheckRemove(wielded.Item) != EquipmentRefusal.None) return GameSessionFailure.None;
        // ARC-COMBAT-1947 (0x54ED30 → 0x462930): the item thrown is the first other item of the wielded weapon's prototype the hero holds, else the wielded one.
        var spare = SameKindSpare(wielded.Entity, requested);
        if (spare is not null)
        {
            // The same checks as for the wielded weapon, on the item that leaves the hero's list (a pack item: it is not worn, so no wear spells or wield scripts).
            if (QueryItemOff(_actor.Map, spare, dataOff: false)) return GameSessionFailure.None;
            if (HasItemRuns(spare)) return GameSessionFailure.ItemEffectUnsupported;
            if (SpareScriptPoints(spare, requested).Count > 0) return GameSessionFailure.ItemScriptUnsupported;
        }
        else
        {
            // ARC-SCRIPT-2386 (IV15, throw node 0x42AB90): an item that is switched off (object flag 0x2, a script's toggle) is not thrown: the weapon stays in the hand and attacks as without the flag.
            // Only the session's record is read (the map data's own bit of a worn weapon is not).
            if (QueryItemOff(_actor.Map, wielded.Entity, dataOff: false)) return GameSessionFailure.None;
            // ARC-SCRIPT-042: the throw's removal (0x466E00) would run the weapon's wield-off and remove-item scripts, which this path does not.
            if (wielded.ScriptPoints.Count > 0) return GameSessionFailure.ItemScriptUnsupported;
            // ARC-MAGIC-022: nor does it run a marked weapon's unwear (0x4CBFC0).
            if (wielded.ItemSpells) return GameSessionFailure.ItemEffectUnsupported;
        }
        var throwing = HeroSkills()[Arcanum.Simulation.Skills.Skill.Throwing];
        var range = ThrowRules.Range(hero.Combatant.Strength, throwing.Training, requested.Weight);
        hero = hero with
        {
            Weapon = hero.Weapon with { Range = range }, Skill = CombatSkill.Throwing, SkillLevel = throwing.Level, Training = throwing.Training,
            Supported = true,
        };
        thrown = spare ?? wielded.Entity;
        return GameSessionFailure.None;
    }

    // ARC-COMBAT-1947: the prototype 15085, which 0x49B290 numbers 0x3AD9: 0x462930 looks for no other item of it.
    internal const int NoSpareLookupPrototype = 15085;

    /// <summary>
    /// ARC-COMBAT-1947 (the same-prototype finder of the hero's attack click): the first other item the hero holds with the wielded weapon's prototype, in the hero's list order (kit, taken, made), or null
    /// (none, or the prototype 15085). The session keeps no script points of a pack item, so a spare that is not a kit item (which carries none) is looked at only when the host
    /// names its points (ARC-COMBAT-2547: the viewer and the quest kit do) (<see cref="SessionThrow.SpareScripts"/>); otherwise the wielded weapon is thrown as before.
    /// </summary>
    private string? SameKindSpare(string wielded, SessionThrow requested)
    {
        if (HeldKind(wielded) is not { } kind || kind.Prototype == NoSpareLookupPrototype) return null;
        var first = HeroHeld().FirstOrDefault(held => held.Entity != wielded && held.Kind.Prototype == kind.Prototype);
        return first.Entity is { } spare && (HeroDomain.KitNumber(spare) is not null || requested.SpareScripts?.Invoke(spare) is not null) ? spare : null;
    }

    /// <summary>
    /// ARC-COMBAT-2524 (ledger RH2, TW1, TW11): the item a click on a critter throws when the hero's wielded weapon "default throws" (<paramref name="requested"/>, the host's facts of it): the attack start builds the throw
    /// goal 37 with the item and the target's location, never the critter, so the host starts the location throw (<see cref="ThrowHeroItem"/> with no struck critter) with this item instead of the attack goal. The item is the first other
    /// item of the wielded weapon's prototype the hero holds (<see cref="SameKindSpare"/>), else the wielded one. Null (nothing is thrown and the weapon stays in the hand; the attack goal starts only if the host did not take the default-throw branch, ARC-COMBAT-3981): no hero or
    /// no wielded weapon, a weight outside 0..<see cref="ThrowRules.MaxWeight"/>, a wielded item that is no melee weapon (the session's own limit, TW7), a weapon the remove check refuses, or an item switched off.
    /// </summary>
    public string? QueryDefaultThrowItem(SessionThrow requested) => DefaultThrowItem(requested, spare: true);

    /// <summary>
    /// ARC-COMBAT-3982 (ledger TA2, TW1; exe 0x434B00): the item the attack starter throws, which the attacked hero's response and the returned boomerang's go through: the item in the weapon slot
    /// itself, never a spare (0x462930 is the click's, <see cref="QueryDefaultThrowItem"/>). Null on the same conditions as the click's.
    /// </summary>
    public string? QueryAttackStartThrowItem(SessionThrow requested) => DefaultThrowItem(requested, spare: false);

    private string? DefaultThrowItem(SessionThrow requested, bool spare)
    {
        ArgumentNullException.ThrowIfNull(requested);
        if (QueryHeroAttack() is not { } hero || requested.Weight is < 0 or > ThrowRules.MaxWeight || hero.Weapon.Kind != WeaponKind.Weapon || hero.Skill != CombatSkill.Melee
            || !_equipment.Worn.TryGetValue(EquipmentSlot.Weapon, out var wielded)
            || EquipmentRules.CheckRemove(wielded.Item) != EquipmentRefusal.None) return null;
        var item = (spare ? SameKindSpare(wielded.Entity, requested) : null) ?? wielded.Entity;
        return QueryItemOff(_actor.Map, item, dataOff: false) ? null : item;
    }

    private static IReadOnlyList<int> SpareScriptPoints(string spare, SessionThrow requested) =>
        HeroDomain.KitNumber(spare) is not null ? [] : requested.SpareScripts?.Invoke(spare) ?? [];

    /// <summary>
    /// ARC-COMBAT-019 (ledger RH4, BR rows): a wielded boomerang (the throwing skill, 0x465D80) is checked with the thrown range of its
    /// own weight under the hero's effective strength and throwing training (<see cref="ThrowRules.Range"/>: the shared check reads
    /// 0x4622A0 for skill 3, SC8), the weight 0x461370 from the session's row with the hero as holder (none: 0); its reach before it
    /// and its flight's range end (PF9) stay the weapon's range. Any other weapon is left as it is.
    /// </summary>
    private void BoomerangHero(ref SessionHeroAttack hero)
    {
        if (hero.Skill != CombatSkill.Throwing || hero.Weapon.Kind != WeaponKind.Weapon || HeroCarryFacts() is not { } facts
            || !_equipment.Worn.TryGetValue(EquipmentSlot.Weapon, out var wielded)) return;
        var weight = Math.Clamp(CarryDomain.HeroItemWeight(facts, Carried(wielded.Entity, SessionItemType.Weapon)), 0, ThrowRules.MaxWeight);
        hero = hero with { Weapon = hero.Weapon with { Range = ThrowRules.Range(hero.Combatant.Strength, hero.Training, weight) } };
    }

    /// <summary>ARC-COMBAT-019: a shot of <paramref name="hero"/> is a boomerang's when it attacks with the throwing skill and nothing
    /// leaves the hand (0x4B24F0: weapon flag 0x40 sets attack flag 0x1000).</summary>
    private static bool Boomerang(SessionHeroAttack hero, string? thrown) => hero.Skill == CombatSkill.Throwing && thrown is null;

    /// <summary>ARC-COMBAT-017: the thrown weapon leaves the hero's hand and lies hidden on the hero's cell while it flies (0x434B00 →
    /// 0x466E00, then 0x4B3C00 → 0x4415C0, which schedules no decay), one revision; the hero's worn items for the attack's later steps
    /// lose the weapon slot (the critical miss's weapon effects find the hand empty, CW3). ARC-COMBAT-023: a thrown pack item leaves
    /// its list (or the slot it was worn in) the same way; a weapon the hero wields meanwhile stays in the hand.</summary>
    private IReadOnlyDictionary<EquipmentSlot, SessionWearItem>? Throw(string item, IReadOnlyDictionary<EquipmentSlot, SessionWearItem>? worn)
    {
        // ARC-SCRIPT-4450: a lift that ran its scripts at their lines placed the item already.
        if (_inventory.PlacedItem(item) is null) PlaceHeroItem(item, _actor.Cell, decays: false);
        return worn?.Where(pair => pair.Value.Entity != item).ToDictionary(pair => pair.Key, pair => pair.Value);
    }

    /// <summary>ARC-COMBAT-018: the projectiles a shot of <paramref name="hero"/> flies as (<see cref="ProjectileRules.Projectiles"/>).</summary>
    private static int ShotProjectiles(SessionHeroAttack hero) => ProjectileRules.Projectiles(hero.Skill, hero.Training);

    /// <summary>
    /// ARC-COMBAT-018 (0x4B39B0, ledger RH2 and PS rows): where a missed throw flies: from its target location
    /// <paramref name="origin"/>, <see cref="ThrowRules.ScatterTiles"/> tiles (the thrower's throwing level, at most its distance from
    /// the hero's cell; ARC-WORLD-113: from the NPC thrower's <paramref name="thrower"/> cell) in <paramref name="rotation"/>, each step
    /// the map's (<paramref name="map"/>; without one any cell in 0 .. 2^24 − 1). The shot loses its target and flies free from the start.
    /// </summary>
    private CellCoord ScatterThrow(CellCoord origin, int throwingLevel, int rotation, Arcanum.Simulation.Items.IDropMap? map, CellCoord? thrower = null)
    {
        var tiles = ThrowRules.ScatterTiles(throwingLevel, ProjectileRules.Distance(thrower ?? _actor.Cell, origin));
        return ThrowRules.Scatter(origin, rotation, tiles, map is not null ? map.Step
            : (cell, r) => Arcanum.Simulation.Navigation.OriginalPathRequest.Neighbor(cell, r) is var next && DropCellFits(next) ? next : null);
    }

    /// <summary>
    /// ARC-COMBAT-017: the thrown item of <paramref name="shot"/> lands on <paramref name="cell"/> of the map it was thrown on (the projectile's end 0x4B2690, flag 0x40: the item moves to the
    /// projectile's tile through 0x4EDF20 and is shown again; no decay is scheduled, ledger TW rows), and the shot ends. The host calls it when the shot has struck (the struck object's tile) or
    /// flown beyond its thrown range or off the map (the last tile). One revision. Refused: a shot not in flight or not thrown, or a cell outside 0 .. 2^24 − 1
    /// (<see cref="GameSessionFailure.InvalidAttack"/>), the version, the revision. NoChange when the item no longer lies where it was thrown (the shot still ends).
    /// </summary>
    [OriginalFunction(0x4B2690, OriginalFunctionScope.Partial)]
    public GameSessionMutationResult LandThrownItem(GameSessionVersion expected, SessionShot shot, CellCoord cell)
    {
        ThrowIfDisposed();
        // ARC-DEV-258: an NPC's thrown item lies on the cell where the flight ends (its own item by the map change a throw writes, any other by its ground record, ARC-MAGIC-5723), in one revision.
        if (_flights.NpcShots.TryGetValue(shot, out var npcShot))
        {
            if (!DropCellFits(cell)) return Reject(GameSessionFailure.InvalidAttack);
            if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
            if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
            // A thrown weapon's check ends with its landing, struck or not (ARC-COMBAT-1717).
            EndShot(shot);
            var landed = LandNpcItem(npcShot.Thrower, npcShot.Thrown.Item, cell);
            return landed == GameSessionFailure.None ? new(GameSessionDisposition.Changed, GameSessionFailure.None, Version) : Reject(landed);
        }
        if (!_flights.Shots.TryGetValue(shot, out var pending) || pending.Thrown is not { } thrown || !DropCellFits(cell))
            return Reject(GameSessionFailure.InvalidAttack);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        EndShot(shot);
        if (_inventory.PlacedItem(thrown.Item) is not { } placed || placed.Cell == cell) return NoChange();
        _inventory.MoveOnGround(placed, cell);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }
}
