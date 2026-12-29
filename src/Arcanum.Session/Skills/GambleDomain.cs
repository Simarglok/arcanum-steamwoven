using Arcanum.Simulation.Character;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Randomness;
using Arcanum.Simulation.Skills;

namespace Arcanum.Session;

/// <summary>What a bet asks the rest of the session: the hero's skill check, whether it lives, and the merchant's coins it won.</summary>
internal interface IGamblePort
{
    /// <summary>The shared check of a hero's skill, without an item.</summary>
    SkillCheckRequest HeroSkillRequest(Skill skill);
    /// <summary>Whether the hero is dead by its life.</summary>
    bool HeroDead();
    /// <summary>Coins of the named pile of the NPC go to the hero.</summary>
    InventoryMutationResult TakeGold(string npc, int count, string pile, ISessionItemScriptHost? scripts);
}

/// <summary>The bets of the barter window and the saved roll that decides the next one. Contract: docs/world/barter-runtime.md.</summary>
internal sealed class GambleDomain(SessionCore core, HeroDomain? hero, LifeDomain life, InventoryDomain inventory, BarterTrades trades, IGamblePort session)
{
    private readonly SessionCore _core = core;
    private readonly HeroDomain? _hero = hero;
    private readonly LifeDomain _life = life;
    private readonly InventoryDomain _inventory = inventory;
    private readonly BarterTrades _trades = trades;
    private readonly IGamblePort _session = session;

    /// <summary>The roll the next gambling check of anyone uses, or null before the first one.</summary>
    internal int? Roll => _roll;
    /// <summary>Puts the saved roll of a loaded game, or the one an NPC's check threw for the next, in its place.</summary>
    internal void Keep(int? roll) => _roll = roll;

    // ARC-UI-1740 (schema 101): the skill module's pre-thrown gambling roll 1..100, or null before the first one (SR12, PS14).
    private int? _roll;

    /// <summary>ARC-UI-1740: the saved gambling roll the next bet's check will use, or null when none was thrown yet.</summary>
    internal int? QueryGamblingRoll() { _core.ThrowIfDisposed(); return _roll; }

    /// <summary>
    /// ARC-UI-1740 (0x4C5BD0 draws the first roll when the skill module starts): throws the roll the next bet will use, so that it is saved
    /// before anyone can bet. The original draws it at the module's start, the first draw after the clock seed; the viewer's own session starts draw it first
    /// (ARC-UI-1807, <c>AreaTransitionCoordinator.CreateSession</c>), and a session that holds none (tests, smokes, a save of schema 100 or lower)
    /// draws it at the first barter window (<c>AreaBarter.Open</c>). One draw <c>random(1, 100)</c> of the session generator, one revision. A roll
    /// already thrown is no change.
    /// </summary>
    [Arcanum.Simulation.OriginalFunction(0x4C5BD0, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    internal GameSessionMutationResult EnsureGamblingRoll(GameSessionVersion expected)
    {
        _core.ThrowIfDisposed();
        if (!_core.IsCurrent(expected)) return _core.Reject(GameSessionFailure.StaleVersion);
        if (_roll is not null) return _core.NoChange();
        if (_core.Revision == long.MaxValue) return _core.Reject(GameSessionFailure.RevisionExhausted);
        var trial = new SeededRandom(_core.Random.Seed, _core.Random.Draws);
        if (!trial.TryNext(1, 100, out var roll)) return _core.Reject(GameSessionFailure.RandomExhausted);
        _core.Random = trial;
        _roll = roll;
        _core.Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, _core.Version);
    }

    /// <summary>
    /// ARC-UI-1740 (0x579B60, ledger BT6): the hero bets the merchant's item. In order: the Gambling check of the hero against the merchant's
    /// Gambling level on the saved roll (<see cref="SkillCheckRules.Run"/>: the roll the check uses is the one saved, the check's own draw replaces
    /// it for the next bet, its critical draw is spent as for any check, an armed gambling fate point makes the check a success and is used); a win
    /// moves the item to the hero for nothing (the original's flags 9: the barter buy at price 0), a loss only charges the unit price × count (flags 0x11:
    /// the move block of 0x578EA0 is skipped, the item stays with the merchant, ARC-UI-2215). The reaction of the merchant is the caller's (a win costs it the item's worth, <see cref="GamblingRules.WonReaction"/>;
    /// a loss is an ordinary buy's, <see cref="Arcanum.Simulation.Items.TradeRules.GiftAmount"/>). The gate (<see cref="GamblingRules.Gate"/>) is the
    /// caller's too. A saved roll that does not exist yet is thrown first (<see cref="EnsureGamblingRoll"/>'s draw, in this call's revision).
    /// <para>The roll, the draws, the fate and the move are one revision: a move or payment that is refused without changing anything (no room for the won item, a script, a budget, the hero's
    /// coins for a lost stack) leaves the saved roll, the generator and the fate as they were, so a refused bet never rerolls. Refused before any
    /// effect: no living hero (<see cref="GameSessionFailure.GamblingUnavailable"/>), a merchant level outside 0..20, the version, and
    /// coins below the unit price × count whatever the roll would say (<see cref="GameSessionFailure.GoldShort"/>, 0x578FAE), and
    /// <see cref="BarterTrades.BarterBuy"/>'s own refusals on a win and the payment's on a loss (<c>PayForStakedItem</c>: an item the merchant does not list, too few units, too few coins).</para>
    /// <para>With <paramref name="thrown"/> the roll was thrown before (<see cref="ThrowGamblingBet"/>): it decides, and a refusal leaves it used up, as the original's does (ledger R6496-1).</para>
    /// </summary>
    [Arcanum.Simulation.OriginalFunction(0x579B60, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    internal SessionGambleResult Gamble(GameSessionVersion expected, SessionGambleBet bet, SessionInsertCheck heroInsert, SessionInsertCheck npcInsert,
        ISessionItemScriptHost? scripts = null, SessionGambleThrow? thrown = null)
    {
        _core.ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(bet);
        ArgumentNullException.ThrowIfNull(heroInsert);
        ArgumentNullException.ThrowIfNull(npcInsert);
        if (_hero is null || _life.Hero is null || _session.HeroDead()) return RejectGamble(GameSessionFailure.GamblingUnavailable);
        if (bet.MerchantLevel is < 0 or > SkillRules.MaxLevel || bet.UnitPrice < 0 || bet.Count < 1 || (bet.WornItem && bet.Container is not null)) return RejectGamble(GameSessionFailure.InvalidItem);
        if (!_core.IsCurrent(expected)) return RejectGamble(GameSessionFailure.StaleVersion);
        if (_core.Revision == long.MaxValue) return RejectGamble(GameSessionFailure.RevisionExhausted);
        if ((long)bet.UnitPrice * bet.Count > _inventory.Gold) return RejectGamble(GameSessionFailure.GoldShort);

        // The draws and the new roll stand while the move runs (its item scripts draw after them); a refused move puts them back.
        var (before, beforeRoll, committed) = (_core.Random, _roll, _core.Revision);
        if ((thrown is null ? ThrowBet(bet.MerchantLevel) : thrown.Check) is not { } check) return RejectGamble(GameSessionFailure.RandomExhausted);
        var won = check.Success;
        void PutBack() { if (_core.Revision == committed) { _core.Random = before; _roll = beforeRoll; } }
        InventoryMutationResult move;
        try
        {
            // ARC-UI-2215: a lost bet (flags 0x11) skips the move block of 0x578EA0 and only pays; the item stays with the merchant.
            // The merchant's coins are no ware: a win takes the count from the pile named (0x464830).
            move = won && bet.NewStackKind.Type == SessionItemType.Gold ? _session.TakeGold(bet.Npc, bet.Count, bet.Item, scripts)
                : won ? _trades.BarterBuy(_core.Version, bet.Npc, bet.Item, bet.Count, 0, bet.NewStackKind, bet.PileKind, heroInsert, npcInsert, scripts, bet.Container,
                wornItem: bet.WornItem, npcWearer: bet.NpcWearer)
                : _trades.PayForStakedItem(bet.Npc, bet.Item, bet.Count, bet.UnitPrice, bet.PileKind, npcInsert, bet.Container);
        }
        catch { PutBack(); throw; }
        if (move.Disposition != GameSessionDisposition.Changed)
        {
            PutBack();
            return RejectGamble(move.Failure) with { Check = check, Won = won, Move = move };
        }
        // After the move (it may refuse) the fate joins its revision.
        var fateUsed = thrown?.FateUsed ?? UseBetFate(check);
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, check, won, move, won ? 0 : checked(bet.UnitPrice * bet.Count), fateUsed, _core.Version);
    }

    /// <summary>
    /// The original's order (ledger R6496-1): the check of a bet is thrown at the release, before the quantity question and the coins are asked, in one revision of its own. The saved roll and an
    /// armed gambling fate point are used up whatever becomes of the bet; <see cref="Gamble"/> settles it with the result.
    /// </summary>
    internal SessionGambleThrow ThrowGamblingBet(GameSessionVersion expected, int merchantLevel)
    {
        _core.ThrowIfDisposed();
        if (_hero is null || _life.Hero is null || _session.HeroDead()) return new(GameSessionFailure.GamblingUnavailable, null, false);
        if (merchantLevel is < 0 or > SkillRules.MaxLevel) return new(GameSessionFailure.InvalidItem, null, false);
        if (!_core.IsCurrent(expected)) return new(GameSessionFailure.StaleVersion, null, false);
        if (_core.Revision == long.MaxValue) return new(GameSessionFailure.RevisionExhausted, null, false);
        if (ThrowBet(merchantLevel) is not { } check) return new(GameSessionFailure.RandomExhausted, null, false);
        var fateUsed = UseBetFate(check);
        _core.Revise();
        return new(GameSessionFailure.None, check, fateUsed);
    }

    /// <summary>The hero's Gambling check against a merchant's level, as a bet makes it; <paramref name="roll"/> is the roll thrown before.</summary>
    internal SkillCheckRequest StakeRequest(int merchantLevel, int? roll) => SessionGambleBet.Against(_session.HeroSkillRequest(Skill.Gambling), merchantLevel, roll);

    // The hero's Gambling check on the saved roll, its draws and the next roll taken; null, with nothing drawn, when the generator is exhausted.
    private SkillCheckResult? ThrowBet(int merchantLevel)
    {
        var rolls = new GameSessionOwner.SkillRolls(new SeededRandom(_core.Random.Seed, _core.Random.Draws));
        try
        {
            // A session that threw no roll draws it now, before the check's own draws.
            var stored = _roll ?? rolls.D100(SkillCheckRoll.Check);
            var check = SkillCheckRules.Run(StakeRequest(merchantLevel, stored), rolls, _core.Rules.Combat.InvocationModifierCountedTwice);
            (_core.Random, _roll) = (rolls.Trial, check.NextGamblingRoll);
            return check;
        }
        catch (GameSessionOwner.SkillRolls.ExhaustedException) { return null; }
    }

    private bool UseBetFate(SkillCheckResult check)
    {
        if (!check.Fated || FateRules.Of(SkillCheckRules.Fate(Skill.Gambling)) is not { } fate) return false;
        _hero!.Apply(_hero.State.WithFate(FateRules.Use(_hero.State.Fate, fate).After));
        return true;
    }

    private SessionGambleResult RejectGamble(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, null, false, null, 0, false, _core.Version);
}
