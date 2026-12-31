using Arcanum.Simulation.Character;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Magic;

namespace Arcanum.Session;

/// <summary>
/// The names by which the host and the rest of the session reach the running spells and the maintain bar. Each only passes on to <see cref="SpellRunDomain"/>, which holds them and says what the
/// call does; the last three lines are what the runs ask back.
/// </summary>
public sealed partial class GameSessionOwner : ISpellRunPort
{
    // For the host.

    /// <inheritdoc cref="SpellRunDomain.QuerySpellRuns"/>
    public SpellRunTable QuerySpellRuns() => _spells.QuerySpellRuns();
    /// <inheritdoc cref="SpellRunDomain.QueryMaintainBar"/>
    public MaintainBar QueryMaintainBar() => _spells.QueryMaintainBar();
    /// <inheritdoc cref="SpellRunDomain.QueryMaintainBarOpenSlots"/>
    public int QueryMaintainBarOpenSlots() => _spells.QueryMaintainBarOpenSlots();
    /// <inheritdoc cref="SpellRunDomain.MaintainBarTakes"/>
    public bool MaintainBarTakes(SpellRun run) => _spells.MaintainBarTakes(run);
    /// <inheritdoc cref="SpellRunDomain.StopMaintainedSpell"/>
    public SessionSpellRunResult StopMaintainedSpell(GameSessionVersion expected, ISpellRunHost host, int slot) => _spells.StopMaintainedSpell(expected, host, slot);
    /// <inheritdoc cref="SpellRunDomain.StartSpellRun"/>
    public SessionSpellRunResult StartSpellRun(GameSessionVersion expected, SpellRunRequest request, SpellRunRecord record, ISpellInvocationWorld world,
        ISpellRollSource rolls, bool magicDisabled = false) => _spells.StartSpellRun(expected, request, record, world, rolls, magicDisabled);
    /// <inheritdoc cref="SpellRunDomain.ActOnSpellRun"/>
    public SessionSpellRunResult ActOnSpellRun(GameSessionVersion expected, ISpellRunHost host, SessionSpellRunAction action) => _spells.ActOnSpellRun(expected, host, action);

    // For the rest of the session.
    internal SpellRunTable LiveSpellRuns() => _spells.LiveSpellRuns();
    internal long SpellRunStarts => _spells.SpellRunStarts;
    internal int ProcessedSpellRun() => _spells.ProcessedSpellRun();
    private void RestoreSpellRuns(SpellRunTable runs, MaintainBar bar, int lastCost) => _spells.RestoreSpellRuns(runs, bar, lastCost);
    private void ReportSpellEvents(List<SessionSpellRunFiring> firings) => _spells.ReportSpellEvents(firings);
    private void StopReportingSpellEvents() => _spells.StopReportingSpellEvents();
    private void BeginRunRules(SpellRunSystem? system) => _spells.BeginRunRules(system);
    private void EndRunRules() => _spells.EndRunRules();
    internal bool SpellRulesActing => _spells.Busy;
    private GameEventHandlerOutcome FireSpellRun(GameEventFiring firing, ISpellRunHost? host) => _spells.FireSpellRun(firing, host);

    // What the runs ask back.
    int? ISpellRunPort.HeroEffectiveStat(CharacterStat stat) => HeroEffectiveStat(stat);
    GameEventClocks ISpellRunPort.EventClocks(long gameMs) => EventClocks(gameMs);
    void ISpellRunPort.DrainCritterStarts() => DrainCritterStarts();
}
