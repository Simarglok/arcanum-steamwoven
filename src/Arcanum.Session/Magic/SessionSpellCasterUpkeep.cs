using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;

namespace Arcanum.Session;

/// <summary>What keeping one spell up takes from the hero: <paramref name="Cost"/> points of fatigue every <paramref name="Seconds"/> seconds of play. 0 where he pays nothing himself.</summary>
/// <param name="Run">The run in the bar of maintained spells.</param>
public readonly record struct SpellUpkeep(int Run, int Spell, int Cost, double Seconds)
{
    public double AMinute => Seconds > 0 ? Cost * 60 / Seconds : 0;
}

/// <summary>The maintained spells of the hero and what they take.</summary>
/// <param name="Lasts">The seconds of play until the first spell ends because the fatigue does not pay for it; null when it pays for <see cref="SessionSpellCaster.UpkeepLooksAhead"/> and longer.</param>
public sealed record SpellUpkeepForecast(IReadOnlyList<SpellUpkeep> Spells, double? Lasts)
{
    public static SpellUpkeepForecast None { get; } = new([], null);
    public double AMinute => Spells.Sum(spell => spell.AMinute);
}

public sealed partial class SessionSpellCaster
{
    /// <summary>A fatigue that pays for a whole hour of play is told as one that lasts.</summary>
    public static readonly TimeSpan UpkeepLooksAhead = TimeSpan.FromHours(1);

    // Game time runs eight times as fast as the play (SpellRunRules.MaintainTime), and an event of the queue has its deadline in it.
    private const double GameMsASecond = 8000;

    /// <summary>
    /// What the spells in the hero's bar take, and how long his fatigue pays for them. The time is found by playing the events of the queue ahead: each tick by the stage of the run itself
    /// (<see cref="SpellRunRules.Stage"/>, so a dwarf's double cost, the surcharge of a resisting target and worn mana stores count), the recovery of fatigue and the drain of a heavy load by their own rules. What the hero
    /// does meanwhile is not foreseen, nor the refill of a mana store. Nothing is spent or changed.
    /// </summary>
    public SpellUpkeepForecast ForecastUpkeep()
    {
        var runs = _owner.QuerySpellRuns();
        var kept = _owner.QueryMaintainBar().Slots.Where(slot => slot.State == MaintainSlotState.Shown && runs[slot.Run] is not null).Select(slot => runs[slot.Run]! with { Action = SpellRunAction.Maintain }).ToArray();
        if (kept.Length == 0 || RunObject(Hero) is not { } hero) return SpellUpkeepForecast.None;
        var asked = _cellsPayer;
        try
        {
            var payer = Payer(hero);
            var ticks = kept.Select(run => new Upkeep(run, Record(run.Spell), StageFacts(run), Period(run))).ToArray();
            return new([.. ticks.Select(tick => new SpellUpkeep(tick.Run.Id, tick.Run.Spell, CostOf(tick), tick.Every / GameMsASecond))], payer is null ? null : Lasts(ticks, payer));
        }
        finally { _cellsPayer = asked; }
    }

    private sealed record Upkeep(SpellRun Run, SpellRunRecord Record, SpellStageFacts Facts, long Every)
    {
        public bool HeroPays => Run.Source?.Id == Hero;
    }

    private sealed class NothingStacks : ISpellRunStacking
    {
        public static readonly NothingStacks Instance = new();
        public int? Blocking(SpellRun run, SpellRunObject target) => null;
        public void Cancel(SpellRun run) { }
    }

    private long Period(SpellRun run) => SpellRunRules.MaintainTime(Record(run.Spell).MaintainPeriod, run.Spell, TimeFacts(run));

    private SpellStageResult Tick(Upkeep tick, SpellPayer payer) =>
        SpellRunRules.Stage(tick.Run, tick.Record, tick.HeroPays ? tick.Facts with { SourcePayer = payer } : tick.Facts, NoCells.Instance, NothingStacks.Instance, Profile);

    // What a rested hero would be asked for, without the stores he wears.
    private int CostOf(Upkeep tick) => tick.HeroPays ? Tick(tick, new(SpellPayerKind.Critter, CurrentFatigue: LifeLimits.MaxDamage)).Payments.Sum(payment => payment.FatigueDamageAdded) : 0;

    private double? Lasts(IReadOnlyList<Upkeep> ticks, SpellPayer payer)
    {
        var (now, queue) = (_owner.QueryClockSnapshot().GameTimestampMs, new PriorityQueue<(Upkeep? Tick, long Every, bool Recovers), (long At, long Order)>());
        long order = 0;
        foreach (var due in _owner.QueryEvents())
        {
            (Upkeep?, long, bool)? next = due.Kind switch
            {
                SessionEventKinds.SpellRun when due.Payload.Values[2] == (long)SpellRunEventCode.Tick && ticks.FirstOrDefault(tick => tick.Run.Id == due.Payload.Values[1]) is { HeroPays: true } tick => (tick, tick.Every, false),
                SessionEventKinds.HeroFatigue => (null, SessionEventKinds.FatigueRecoveryDelayMs, true),
                SessionEventKinds.HeroEncumbrance when _owner.QueryHeroCarry() is { } carry && CarryRules.DrainIntervalMs(carry.Level) is { } every => (null, every, false),
                _ => null,
            };
            if (next is { } takes) queue.Enqueue(takes, (due.DeadlineMs, order++));
        }
        // A hero at his full strength has no recovery waiting; the first payment starts it.
        var recovering = queue.UnorderedItems.Any(item => item.Element.Recovers);
        var (stores, most, heals) = ((payer.WornManaStores ?? []).ToArray(), payer.CurrentFatigue + payer.FatigueDamage, _owner.HeroEffectiveStat(Arcanum.Simulation.Character.CharacterStat.HealRate) ?? 0);
        payer = payer with { WornManaStores = stores };
        var end = now + (long)(UpkeepLooksAhead.TotalSeconds * GameMsASecond);
        while (queue.TryDequeue(out var next, out var due) && due.At <= end)
        {
            var spent = 0;
            if (next.Tick is { } tick)
            {
                var stage = Tick(tick, payer);
                if (!stage.Proceeds) return Math.Max(0, due.At - now) / GameMsASecond;
                foreach (var payment in stage.Payments)
                {
                    foreach (var drain in payment.Drains) stores[drain.Slot] = drain.StoreAfter;
                    spent += payment.FatigueDamageAdded;
                }
            }
            else if (next.Recovers) spent = -Math.Min(heals, payer.FatigueDamage);
            else spent = CarryRules.Drain(payer.CurrentFatigue, 1);
            payer = payer with { FatigueDamage = payer.FatigueDamage + spent, CurrentFatigue = most - payer.FatigueDamage - spent };
            // Who faints keeps nothing up any more.
            if (payer.CurrentFatigue <= 0) return Math.Max(0, due.At - now) / GameMsASecond;
            if (next.Recovers) recovering = false; else queue.Enqueue(next, (due.At + next.Every, order++));
            if (recovering || payer.FatigueDamage <= 0) continue;
            queue.Enqueue((null, SessionEventKinds.FatigueRecoveryDelayMs, true), (due.At + SessionEventKinds.FatigueRecoveryDelayMs, order++));
            recovering = true;
        }
        return null;
    }
}
