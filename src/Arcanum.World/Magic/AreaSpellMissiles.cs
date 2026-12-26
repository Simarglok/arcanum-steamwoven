using Arcanum.Data.Magic;
using Arcanum.Session;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>ARC-DEV-4766: what the shared lifecycle of a spell's missiles asks of the viewer or the headless quest kit.</summary>
public interface IAreaSpellMissileLive
{
    GameSessionOwner? Session { get; }
    /// <summary>The runtime map that is shown.</summary>
    int Map { get; }
    /// <summary>The cells of the shown map for a missile that flies on it, null when the missile cannot go on (another map or session, no line of fire).</summary>
    Func<CellCoord, bool>? Lines(SpellMissile missile);
    CellCoord? CellOf(GameSessionOwner session, string id);
    /// <summary>The cast host of the shown map, null while it cannot be built.</summary>
    SessionSpellCaster? Caster();
    /// <summary>The spell data or the map is still loading, so a cast host may come: restored missiles wait for it.</summary>
    bool CasterPending { get; }
    /// <summary>The spell's projectile entry of the eye candy table.</summary>
    SpellEyeCandyEntry ProjectileEntry(int spell);
    int? FramesPerSecond(uint art);
    /// <summary>The secondary cast eye candy on the caster (0x456E00).</summary>
    void PlayLaunchEyeCandy(string casterObject, int spell, int run);
    /// <summary>ARC-MAGIC-5457 (0x458C00, ledger ES5): the projectile entry's sound (−1: none), once, where the missile leaves; it neither follows the missile nor stops with it.</summary>
    void PlayMissileSound(int sound, CellCoord at);
    void Log(string line);
    /// <summary>The missiles in flight changed (the viewer draws them again).</summary>
    void Changed();
    /// <summary>A missile ended, after the host acted.</summary>
    void Finished(MissileFinished end);
    /// <summary>The caster's log lines of an end (<paramref name="mark"/>: the caster's log length before it), led by <paramref name="lead"/>.</summary>
    void FlushLog(SpellMissile missile, int mark, string? lead);
    /// <summary>After the frame's goal steps: an NPC's missile took hold (the AI's notice).</summary>
    void NpcSpellTook();
    /// <summary>After the frame's goal steps: the hero's missile arrived (the status line).</summary>
    void HeroSpellArrived();
}

/// <summary>
/// The lifecycle of a spell's missiles (ARC-MAGIC-018, ARC-WORLD-105, ARC-DEV-139, ARC-DEV-289; goals 28 and 78), for the viewer and the headless quest kit: the
/// <see cref="AreaMissileHost"/> of the shown session, the launch (0x429C40, 0x4248A0), the adoption of a restored session's missiles in flight and what an end does.
/// </summary>
public sealed class AreaSpellMissiles
{
    private readonly IAreaSpellMissileLive _live;
    private readonly Queue<Action> _afterEnds = new();
    // Kept with the session it was built for.
    private readonly KeptWith<object, AreaMissileHost> _host = new();
    private int _seenSteps;

    public AreaSpellMissiles(IAreaSpellMissileLive live) => _live = live ?? throw new ArgumentNullException(nameof(live));

    /// <summary>The missile host as far as it belongs to the shown session; null when there is none or when it still belongs to a replaced session (a quick load, a carried session: its session is disposed).</summary>
    public AreaMissileHost? Shown => _host.Of(_live.Session);

    /// <summary>The missiles in flight now (the shown session's host, in the order they left); none without one (ARC-DEV-240: a host of a replaced session shows none).</summary>
    public IReadOnlyList<SpellMissile> Missiles => Shown?.Missiles ?? [];

    /// <summary>The missile host of the shown session: a new session (a reload, a carried session) loses the old host's missiles first.</summary>
    public AreaMissileHost Host()
    {
        var session = _live.Session ?? throw new InvalidOperationException("AREA_SPELL_MISSILE_NO_SESSION");
        if (_host.Of(session) is { } host) return host;
        _host.Last?.LoseAll("the session changed");
        _seenSteps = 0;
        _afterEnds.Clear();
        var made = _host.Set(session, new(session, _live.Lines, id => _live.CellOf(session, id), OnFinished));
        // ARC-DEV-289: a restored session's missiles in flight join the new host before their runs step.
        AdoptRestored(made);
        return made;
    }

    /// <summary>ARC-DEV-289: the missile host the goal-step router hands a missile's run to: the shown one, or for a restored session that holds missiles in flight the new host that
    /// adopts them (<see cref="Host"/>), once the shown map is the session's; null when there is no session, its map is not shown yet or nothing flies.</summary>
    public AreaMissileHost? StepHost()
    {
        if (Shown is { } shown)
        {
            // A restored missile still waiting for the cast host (the spell data loads after the load) is adopted once it can be.
            if (shown.Expected.Count > 0) AdoptRestored(shown);
            return shown;
        }
        return _live.Session is { } owner && owner.QueryActor().Map.RuntimeMap == _live.Map && owner.QueryMissiles().Count > 0 ? Host() : null;
    }

    /// <summary>
    /// ARC-DEV-289 (saved-runs.md §3.5): the missiles the restored session brought (their objects, runs and spell runs came back with the save) are rebuilt for the host from their
    /// saved flights, for the shown map's cast host (whose release and missile marks are rebuilt from the session's missiles); the target is found again by entity at each leg's end,
    /// as before the save. A missile whose run did not survive the restore is given up as a missile whose map was left (MG44: its run freed unpaid); while the cast host cannot be
    /// built yet (the spell data or the map still loading) the missiles wait (<see cref="AreaMissileHost.Expect"/>), and with none to come their objects and runs go.
    /// </summary>
    private void AdoptRestored(AreaMissileHost host)
    {
        var owner = host.Session;
        foreach (var saved in owner.QueryMissiles())
            if (saved.Flight is not null && !host.Owns(saved.Entity)) host.Expect(saved.Entity);
        var caster = _live.Caster();
        // The spell data loads in the background after a cold load: the missiles wait for it.
        if (caster is null && _live.CasterPending) return;
        foreach (var saved in owner.QueryMissiles())
        {
            if (saved.Flight is not { } flight || host.Owns(saved.Entity)) continue;
            var running = owner.QueryGoals().RunsOf(saved.Entity).Any(run => !run.Done);
            if (caster is not null && ReferenceEquals(caster.Owner, owner) && SpellMissile.Rebuild(saved, caster) is { } missile)
            {
                if (running && saved.Map.RuntimeMap == _live.Map && host.Adopt(missile))
                {
                    _live.Log($"ARC-DEV-289 missile-restored run={flight.Run} spell={flight.Spell} caster={flight.Caster} entity={saved.Entity} at={saved.Cell.X},{saved.Cell.Y}"
                        + $" line={flight.LineStart.X},{flight.LineStart.Y}->{flight.LineEnd.X},{flight.LineEnd.Y} steps={flight.Steps} legs={flight.Legs}");
                    continue;
                }
                host.GiveUpRestored(missile, running ? "its map is not the shown one" : "its run did not survive the restore");
            }
            else
            {
                // No cast host to free its run through: the object and its run go; the spell run keeps its slot (no magic plays on this map).
                host.Forget(saved.Entity);
                owner.KillGoals(saved.Entity);
                owner.DestroyMissile(saved.Entity);
            }
            _live.Log($"ARC-DEV-289 missile-not-restored run={flight.Run} entity={saved.Entity} caster={(caster is null ? "none" : "here")}");
        }
        _live.Changed();
    }

    /// <summary>
    /// The release frame of the hero's spell with a missile (0x429C40): the run is marked released without a BEGIN, the secondary cast eye candy plays on the hero (0x456E00) and
    /// the missile leaves the hero's cell for the target's (0x4248A0, goal 28). False when there is no cell or the run could not launch (released or begun already): the goal then ends.
    /// </summary>
    public bool LaunchHero(SessionSpellCaster caster, CellCoord? heroCell, int run, int spell, string? targetObject, SpellLocation targetTile, uint art)
    {
        ArgumentNullException.ThrowIfNull(caster);
        if (_live.Session is null || heroCell is not { } start || !caster.LaunchMissile(run)) return false;
        Fly(caster, SessionSpellCaster.Hero, start, run, spell, targetObject, targetTile, art);
        return true;
    }

    /// <summary>
    /// ARC-WORLD-105: an NPC's launch, which the AI host's casting goal made at its play's action frame: the missile flies from the NPC's live tile as the hero's does
    /// (<see cref="AreaSpellLaunch.Npc"/>); one that cannot fly here (no cell, no art, a run gone) is lost at once (MG44: its run freed unpaid).
    /// </summary>
    public bool LaunchNpc(AreaAiNotice notice, Func<int, uint?> art)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var session = _live.Session;
        var launched = false;
        if (!AreaSpellLaunch.Npc(session, notice, id => _live.CellOf(session!, id), art,
                (caster, start, run, missile) => launched = Fly(caster, notice.Npc, start, notice.Run, notice.Spell, run.Target?.Id, run.TargetTile, missile), out var freed))
            _live.Log($"ARC-WORLD-105 missile-not-flown npc={notice.Npc} run={notice.Run} spell={notice.Spell} freed={freed?.Disposition.ToString() ?? "nothing"}");
        return launched;
    }

    /// <summary>The launch after the session's (0x429C40): the secondary cast eye candy on the caster (0x456E00) and the missile from the caster's tile to its target's
    /// (0x4248A0, goal 28): the missile host creates the object and starts its run.</summary>
    public bool Fly(SessionSpellCaster caster, string casterObject, CellCoord start, int run, int spell, string? targetObject, SpellLocation targetTile, uint art)
    {
        ArgumentNullException.ThrowIfNull(caster);
        var owner = caster.Owner;
        _live.PlayLaunchEyeCandy(casterObject, spell, run);
        var entry = _live.ProjectileEntry(spell);
        var flight = AreaSpellLaunch.Plan(start, targetObject, targetTile, id => _live.CellOf(owner, id), art, entry, _live.FramesPerSecond);
        _live.Log($"ARC-MAGIC-018 missile-launch run={run} spell={spell} caster={casterObject} from={start.X},{start.Y} to={flight.Destination.X},{flight.Destination.Y}"
            + $" target={targetObject ?? "tile"} direction={flight.Direction} art=0x{flight.Art:X8} speed={entry.ProjectileSpeed} leg={flight.Leg.Kind}");
        var launched = Host().Launch(caster, casterObject, _live.Map, start, flight.Destination, run, spell, targetObject, flight.Art, flight.StepsPerTick, flight.PaceMs);
        if (!launched) return false;
        if (entry.Sound >= 0) _live.PlayMissileSound(entry.Sound, start);
        _live.Changed();
        return true;
    }

    /// <summary>Per frame: what an arrival does to the world (the AI's notice, the status line) waits for here, because the end came inside a goal step, which must not be
    /// disturbed by an interrupt or a kill the notice may make. True when a tick ran since the last call (the bodies are then drawn again).</summary>
    public bool Process()
    {
        while (_afterEnds.Count > 0) _afterEnds.Dequeue()();
        if (_host.Last is not { } host || host.Steps == _seenSteps) return false;
        _seenSteps = host.Steps;
        return true;
    }

    // The end nodes of a missile's run the session ended by itself (an interrupt, a map's close): the shown missile host's (ARC-DEV-240).
    public void EndNodes(GoalRunEnd end) => StepHost()?.EndNodes(end);

    /// <summary>Every missile is lost (a map change, a quick load, a replaced session).</summary>
    public void LoseAll(string why) => _host.Last?.LoseAll(why);

    private void OnFinished(MissileFinished end)
    {
        var missile = end.Missile;
        _live.Finished(end);
        switch (end.Outcome)
        {
            case MissileOutcome.Arrived:
                _live.FlushLog(missile, end.LogMark, end.Begun is null ? "the target is no longer valid" : null);
                // ARC-WORLD-105: an NPC's missile hits as its release would.
                if (missile.CasterObject != SessionSpellCaster.Hero && end.Begun is not null) _afterEnds.Enqueue(_live.NpcSpellTook);
                else _afterEnds.Enqueue(_live.HeroSpellArrived);
                break;
            case MissileOutcome.Lost:
                _live.FlushLog(missile, end.LogMark, "the missile was lost: " + end.Why);
                break;
        }
    }
}
