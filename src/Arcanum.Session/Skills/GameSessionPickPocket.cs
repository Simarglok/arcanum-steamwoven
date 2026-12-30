using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Randomness;
using Arcanum.Simulation.Skills;

namespace Arcanum.Session;

/// <summary>
/// The victim of a pick-pocket attempt (ARC-SKILLS-010) as the host measures it: the NPC; its effective perception (the opponent of the
/// opposed check and the target of the perception die, 0x45F060); its effective alignment (the theft's alignment change, PP5); its state
/// for the check's awareness term (paralysed, unconscious, falling, stunned, asleep); whether it is unaware of the hero (not in combat
/// mode and it neither sees nor hears the hero at normal loudness, SC6); and whether the hero summoned it (spell flag 0x4000 with the
/// hero as the caster: no alignment change).
/// </summary>
public sealed record SessionPickPocketVictim(string Npc)
{
    public int Perception { get; init; }
    public int Alignment { get; init; }
    public SkillTargetConditions Conditions { get; init; }
    public bool Unaware { get; init; }
    public bool SummonedByHero { get; init; }
}

/// <summary>
/// One pick-pocket attempt (ARC-SKILLS-010): the disposition, the failure, the action-point charge of a turn-based round (null outside
/// one or without a world), the check, how much the success moved (coins, units or 1; 0 when nothing moved), the move's own result
/// (null when no move ran), the victim's perception die (null when not rolled), whether the failure was noticed (the host then runs the
/// caught thief's consequences, <see cref="PickPocketRules.Caught"/>), the hero's stored alignment after a theft that changed it (null
/// otherwise), whether the pick-pocket fate was used, and the version after the call.
/// </summary>
public sealed record SessionPickPocketResult(GameSessionDisposition Disposition, GameSessionFailure Failure, SessionCombatResult? Charge,
    SkillCheckResult? Check, int Moved, InventoryMutationResult? Move, int? PerceptionRoll, bool Noticed, int? Alignment, bool FateUsed,
    GameSessionVersion Version)
{
    /// <summary>How the attempt ended for the thief's goal: true when something moved; false for a lost check and for a won one whose move was refused (no room, a no-drop item: the original takes the success back, PP3);
    /// null when the check was not made.</summary>
    public bool? Succeeded => Disposition == GameSessionDisposition.Changed && Check is not null ? Moved > 0 : null;
}

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// The hero steals an item from a living NPC that stands on the actor's map (ARC-WORLD-5730: listed by its seed, or a companion carried here that its home map's seed lists), or plants one of its own on it (the steal-mode drags 0x575180 and
    /// 0x575100 → the use-skill goal → the shared check and the pick-pocket case of 0x4C7160, ledger PP2–PP8). In order:
    /// <list type="number">
    /// <item>With a world and a turn-based round, another's subturn or an inactive hero is refused
    /// (<see cref="GameSessionFailure.PickPocketOutOfTurn"/>); in the hero's subturn 4 action points are charged
    /// (<see cref="ConsumeActionPoints"/>, its own revision), and a charge the hero cannot pay ends its subturn and refuses the attempt
    /// (the same failure, with the charge).</item>
    /// <item>The check (<see cref="SkillCheckRules.Run"/>): the hero's pick-pocket level and training opposed by the victim's perception,
    /// the victim's awareness term, the item's worn slot and its size in inventory cells (SC11), the hero's injuries, the armed fate
    /// (which forces a critical success).</item>
    /// <item>On a success the item moves (PP3): coins min(quantity, 100) of an NPC's gold pile, ammunition units min(quantity, 20), any
    /// other item whole, through <see cref="TakeGoldFromNpc"/>, <see cref="TakeAmmoFromNpc"/>, <see cref="TakeItemFromNpc"/>,
    /// <see cref="GiveGoldToNpc"/>, <see cref="GiveAmmoToNpc"/> or <see cref="GiveItemToNpc"/>; a plant of coins names the hero's one pile, <see cref="SessionHeroGrid.GoldEntity"/> (R5776-1). A move the host's insert check refuses, or that an item script
    /// declines, is a failure that is never noticed. ARC-DEV-1338 (PP12): an item the victim wears is stolen too: the move takes it off its slot as the loot of a body does (<c>unwield</c>: the insert check sees it
    /// unwielded, wield-off 25 and remove-item 28 run with the victim as triggerer over <paramref name="npcWearer"/> when the host gives the victim's context, the victim's wear record drops it and it is marked to re-wield, flag 0x40). A theft that moved something lowers the hero's stored alignment
    /// (<see cref="PickPocketRules.AlignmentAfterTheft"/>, the followers armed as for any alignment change) unless the hero summoned the
    /// victim; a plant changes none.</item>
    /// <item>On a failed check nothing moves; the failure is noticed per <see cref="PickPocketRules.Detection"/>, an untrained hero's
    /// through the victim's <c>random(1, 20)</c> against its perception.</item>
    /// </list>
    /// The rolls come from the session generator (the check's two d100, then the die); the check, the move, the alignment and the fate
    /// share the move's revision (one of their own when nothing moved). Not modelled: the victim's "item stolen" mark (critter flags 2
    /// bit 0x01, PP6: its one reader found is a PC victim's own inventory window, and the session has no NPC thief), experience (none on any branch, PP6). Refused before anything is charged or rolled: no hero or a dead one (<see cref="GameSessionFailure.PickPocketUnavailable"/>), victim facts outside their bounds, a
    /// victim no attached map lists as an NPC, one that stands on another map or a dead one (<see cref="GameSessionFailure.InvalidPickPocketVictim"/>), the version, no
    /// seed for the actor's map (<see cref="GameSessionFailure.InventoryUnavailable"/>), an item the victim (steal) or the hero (plant) does
    /// not hold, or coins when it has none (<see cref="GameSessionFailure.ItemNotAvailable"/>), a gold pile with an insert-item script
    /// (<see cref="GameSessionFailure.ItemScriptUnsupported"/>), a key or key ring (<see cref="GameSessionFailure.ItemTypeUnsupported"/>),
    /// an ammunition move without an ammunition kind for a new stack (<see cref="GameSessionFailure.InvalidAmmo"/>), a plant of coins without a gold kind (<see cref="GameSessionFailure.InvalidItem"/>). A move refused for any reason but the insert check (a script the session does not
    /// run, a budget, the revision) refuses the attempt after the charge, with nothing rolled or moved.
    /// </summary>
    [Arcanum.Simulation.OriginalFunction(0x575180, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    [Arcanum.Simulation.OriginalFunction(0x575100, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    public SessionPickPocketResult PickPocket(GameSessionVersion expected, SessionPickPocketVictim victim, PickPocketDirection direction, string item,
        SessionItemKind newStackKind, SessionInsertCheck insertCheck, ISessionCombatWorld? world = null, ISessionItemScriptHost? scripts = null,
        ISessionItemTriggers? triggers = null, SessionNpcWieldScripts? npcWearer = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(victim);
        ArgumentNullException.ThrowIfNull(insertCheck);
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (_hero is null || _life.Hero is null || HeroDead()) return RejectPickPocket(GameSessionFailure.PickPocketUnavailable);
        if (PocketRefusal(victim, item) is var refusal && refusal != GameSessionFailure.None) return RejectPickPocket(refusal);
        if (!IsCurrent(expected)) return RejectPickPocket(GameSessionFailure.StaleVersion);
        var failure = FindPocketItem(victim, direction, item, out var pocketed);
        if (failure != GameSessionFailure.None) return RejectPickPocket(failure);
        if (pocketed.InsertScript && scripts is null) return RejectPickPocket(GameSessionFailure.ItemScriptUnsupported);
        var kind = pocketed.Kind;
        if (kind == PickPocketItemKind.Gold && direction == PickPocketDirection.Plant && newStackKind.Type != SessionItemType.Gold) return RejectPickPocket(GameSessionFailure.InvalidItem);
        if (kind == PickPocketItemKind.Ammunition && newStackKind.Type != SessionItemType.Ammo) return RejectPickPocket(GameSessionFailure.InvalidAmmo);

        SessionCombatResult? charge = null;
        if (world is not null && _combat.Round is not null)
        {
            // The goal needs the hero's turn (PP2): another's subturn or an inactive hero is refused before any charge.
            if (QueryCombatActionGate(SessionCombatant.Hero, TurnBasedRules.UseItemCost) is SessionCombatGate.NotTheirTurn or SessionCombatGate.Inactive)
                return RejectPickPocket(GameSessionFailure.PickPocketOutOfTurn);
            if (_revision >= long.MaxValue - 1) return RejectPickPocket(GameSessionFailure.RevisionExhausted);
            charge = ConsumeActionPoints(Version, SessionCombatant.Hero, TurnBasedRules.UseItemCost, world);
            if (charge.Disposition == GameSessionDisposition.Rejected) return RejectPickPocket(charge.Failure) with { Charge = charge };
            // Too few action points end the subturn and the check node does not run the check (0x42A359, PP11).
            if (charge.Charge == SessionActionPointUse.Refused) return RejectPickPocket(GameSessionFailure.PickPocketOutOfTurn) with { Charge = charge };
        }
        return PickPocketStep(victim, direction, item, pocketed, newStackKind, insertCheck, scripts, triggers, npcWearer) with { Charge = charge };
    }

    // An item as an attempt finds it: its kind and quantity, its location and size for the check, and whether coins run an insert-item script.
    private readonly record struct PocketItem(PickPocketItemKind Kind, int Quantity, int Location, int Width, int Height, bool InsertScript);

    private static GameSessionFailure PocketRefusal(SessionPickPocketVictim victim, string item) =>
        !SessionValidation.Entity(victim.Npc) || victim.Npc.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) ||
        victim.Perception is < -MaxPickPocketStat or > MaxPickPocketStat || victim.Alignment is < SessionHeroLimits.MinAlignment or > SessionHeroLimits.MaxAlignment ||
        (victim.Conditions & ~AllTargetConditions) != 0 ? GameSessionFailure.InvalidPickPocketVictim
        : !SessionValidation.Entity(item) ? GameSessionFailure.InvalidItem : GameSessionFailure.None;

    private GameSessionFailure FindPocketItem(SessionPickPocketVictim victim, PickPocketDirection direction, string item, out PocketItem found)
    {
        found = default;
        // ARC-WORLD-5730: the victim's list is the one of the attached map that lists it, the actor's first (a companion carried here lists on its home map's seed, as the moves below find it); one listed elsewhere must stand here.
        if (QueryNpcHolder(victim.Npc) is not var (home, holder))
            return _inventory.Seeds.ContainsKey(_actor.Map) ? GameSessionFailure.InvalidPickPocketVictim : GameSessionFailure.InventoryUnavailable;
        if (holder.Dead || home != _actor.Map && QueryMapChange(home, MapChangeKey.ForEntity(victim.Npc, EntityAwayProperty)) != _actor.Map.RuntimeMap)
            return GameSessionFailure.InvalidPickPocketVictim;

        PickPocketItemKind kind;
        int quantity, location, width, height;
        var insertScript = false;
        if (direction == PickPocketDirection.Steal)
        {
            if (holder.Items.FirstOrDefault(entry => entry.Entity == item) is not { } listed) return GameSessionFailure.ItemNotAvailable;
            var facts = listed.Facts;
            kind = facts.Kind.Type == SessionItemType.Gold ? PickPocketItemKind.Gold : facts.AmmoType is not null ? PickPocketItemKind.Ammunition : PickPocketItemKind.Item;
            insertScript = kind == PickPocketItemKind.Gold && facts.HasScript(SessionScriptPoint.InsertItem);
            // ARC-DEV-1338 (PP12): the original steals a worn item too (PP3, its slot only raises the difficulty); the move takes it off its slot.
            // Keys and key rings are not modelled here: the steal inserts the item itself, and a stolen key would fold into the ring (ARC-WORLD-123, KY2) as a taken one does.
            if (kind == PickPocketItemKind.Item && !InventoryDomain.Admitted(facts.Kind.Type)) return GameSessionFailure.ItemTypeUnsupported;
            quantity = kind == PickPocketItemKind.Ammunition ? QueryAmmo(item)?.Units ?? facts.Quantity ?? 0 : facts.Quantity ?? 1;
            location = facts.InventoryLocation;
            // ARC-UI-055: its inventory art's cells (0x461780) when the art source answers, else the seed's size.
            (width, height) = GridSize(item);
        }
        else
        {
            // The hero's coins are the counter's one pile (R5776-1).
            if ((item != SessionHeroGrid.GoldEntity ? HeldKind(item) : _inventory.Gold > 0 ? SessionHeroGrid.GoldKind : null) is not { } held) return GameSessionFailure.ItemNotAvailable;
            kind = held.Type switch { SessionItemType.Gold => PickPocketItemKind.Gold, SessionItemType.Ammo => PickPocketItemKind.Ammunition, _ => PickPocketItemKind.Item };
            quantity = kind switch { PickPocketItemKind.Gold => _inventory.Gold, PickPocketItemKind.Ammunition => QueryAmmo(item)?.Units ?? 0, _ => 1 };
            location = _equipment.SlotOf(item) is { } slot ? (int)slot : 0;
            // ARC-UI-055: its inventory art's cells (0x461780) when the art source answers, also for a worn or waiting item.
            (width, height) = ArtCells(item, SeedRow(item)) ?? (_inventory.Grid.TryGetValue(item, out var placed) ? (placed.Width, placed.Height) : GridSize(item));
        }
        found = new(kind, quantity, location, width, height, insertScript);
        return GameSessionFailure.None;
    }

    // The hero's check of one attempt on the item against the victim's perception.
    private SkillCheckRequest PocketRequest(SessionPickPocketVictim victim, PocketItem item)
    {
        var request = HeroSkillRequest(Skill.PickPocket, null);
        return request with
        {
            Effectiveness = request.Effectiveness with { OpponentValue = victim.Perception },
            Difficulty = request.Difficulty with
            {
                Target = true,
                TargetCritter = true,
                TargetConditions = victim.Conditions,
                TargetUnaware = victim.Unaware,
                ItemLocation = item.Location,
                // A size the art does not give (0x461780 wraps a 0-pixel side) is past any effectiveness; the check's bound is 64.
                ItemWidth = Math.Clamp(item.Width, 0, MaxPickPocketCells),
                ItemHeight = Math.Clamp(item.Height, 0, MaxPickPocketCells),
            },
        };
    }

    SessionAttemptCheck IActionChancePort.PickPocket(SessionPickPocketVictim victim, PickPocketDirection direction, string item)
    {
        if (_hero is null || _life.Hero is null || HeroDead()) return new(GameSessionFailure.PickPocketUnavailable);
        if (PocketRefusal(victim, item) is var refusal && refusal != GameSessionFailure.None) return new(refusal);
        return FindPocketItem(victim, direction, item, out var found) is var failure && failure != GameSessionFailure.None ? new(failure) : new(GameSessionFailure.None, PocketRequest(victim, found));
    }

    private SessionPickPocketResult PickPocketStep(SessionPickPocketVictim victim, PickPocketDirection direction, string item, PocketItem pocketed,
        SessionItemKind newStackKind, SessionInsertCheck insertCheck, ISessionItemScriptHost? scripts, ISessionItemTriggers? triggers, SessionNpcWieldScripts? npcWearer)
    {
        var (hero, kind) = (_hero!, pocketed.Kind);
        var request = PocketRequest(victim, pocketed);
        var rolls = new SkillRolls(new SeededRandom(_random.Seed, _random.Draws));
        SkillCheckResult check;
        int? die = null;
        var noticed = false;
        try
        {
            check = SkillCheckRules.Run(request, rolls, _rules.Combat.InvocationModifierCountedTwice);
            switch (PickPocketRules.Detection(direction, request.Training, check.Success, check.Critical))
            {
                case PickPocketDetection.Noticed: noticed = true; break;
                case PickPocketDetection.PerceptionRoll:
                    if (!rolls.Trial.TryNext(1, PickPocketRules.PerceptionDie, out var roll)) throw new SkillRolls.ExhaustedException();
                    die = roll;
                    noticed = PickPocketRules.NoticedByRoll(roll, victim.Perception);
                    break;
            }
        }
        catch (SkillRolls.ExhaustedException) { return RejectPickPocket(GameSessionFailure.RandomExhausted); }

        var amount = check.Success ? PickPocketRules.Amount(kind, pocketed.Quantity) : 0;
        // The check's draws are spent before the move, whose item scripts and triggers draw after them; a refused move puts them back
        // unless a host's call back into the owner committed state meanwhile (its draws then stay).
        var before = _random;
        var committed = _revision;
        _random = rolls.Trial;
        void PutBack() { if (_revision == committed) _random = before; }
        InventoryMutationResult? move = null;
        var moved = false;
        if (amount > 0)
        {
            var npc = victim.Npc;
            try
            {
                move = (direction, kind) switch
                {
                    (PickPocketDirection.Steal, PickPocketItemKind.Gold) => TakeGoldFromNpc(Version, npc, amount, item, scripts),
                    (PickPocketDirection.Steal, PickPocketItemKind.Ammunition) => TakeAmmoFromNpc(Version, npc, item, amount, newStackKind, insertCheck, scripts),
                    (PickPocketDirection.Steal, _) => TakeItemFromNpc(Version, npc, item, insertCheck, scripts, triggers, unwield: true, npcWearer: npcWearer),
                    (_, PickPocketItemKind.Gold) => GiveGoldToNpc(Version, npc, amount, newStackKind, insertCheck, scripts),
                    (_, PickPocketItemKind.Ammunition) => GiveAmmoToNpc(Version, npc, item, amount, newStackKind, insertCheck, scripts),
                    _ => GiveItemToNpc(Version, npc, item, insertCheck, triggers, scripts),
                };
            }
            catch { PutBack(); throw; }
            var result = move.Value;
            moved = result.Disposition == GameSessionDisposition.Changed && result.Item is not null;
            // A move the insertion refuses or a script declines is a failure that is never noticed (PP3); so is one the item's remove check
            // refuses (the no-drop flag, ARC-WORLD-1283: 0x461CA0 returns 0 with message 111 for the PC); any other refusal is one the
            // session cannot answer as the original does, so the attempt is refused with nothing rolled.
            if (result.Disposition == GameSessionDisposition.Rejected && result.Failure is not (GameSessionFailure.InsertRefused or GameSessionFailure.ItemNotDroppable))
            {
                PutBack();
                return RejectPickPocket(result.Failure) with { Move = result };
            }
            if (!moved) amount = 0;
        }
        if (move is not { Disposition: GameSessionDisposition.Changed } && _revision == long.MaxValue)
        {
            PutBack();
            return RejectPickPocket(GameSessionFailure.RevisionExhausted);
        }

        // After the move (it may refuse) the fate and the alignment join its revision.
        if (check.Fated && FateRules.Of(SkillCheckRules.Fate(Skill.PickPocket)) is { } fate) hero.Apply(hero.State.WithFate(FateRules.Use(hero.State.Fate, fate).After));
        int? alignment = null;
        if (moved && direction == PickPocketDirection.Steal && !victim.SummonedByHero &&
            PickPocketRules.AlignmentAfterTheft(victim.Alignment, HeroStepAlignment(), hero.State.Alignment) is { } next)
        {
            var clamped = Math.Clamp(next, SessionHeroLimits.MinAlignment, SessionHeroLimits.MaxAlignment);
            if (clamped != hero.State.Alignment) { SetHeroAlignment(clamped); alignment = clamped; }
        }
        if (move is not { Disposition: GameSessionDisposition.Changed }) Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, null, check, amount, move, die, noticed, alignment, check.Fated, Version);
    }

    /// <summary>The bound of a pick-pocket victim's perception (project policy, far past any stat).</summary>
    public const int MaxPickPocketStat = 1_000;
    private const int MaxPickPocketCells = 64;
    private const SkillTargetConditions AllTargetConditions = SkillTargetConditions.Paralyzed | SkillTargetConditions.Unconscious |
        SkillTargetConditions.FallingDown | SkillTargetConditions.Stunned | SkillTargetConditions.Sleeping;

    private SessionPickPocketResult RejectPickPocket(GameSessionFailure failure) =>
        new(GameSessionDisposition.Rejected, failure, null, null, 0, null, null, false, null, false, Version);
}
