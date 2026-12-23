using Arcanum.Data.Area;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>What the sleep window's flow reads and does in the shown game (ARC-DEV-4424): the viewer's side of <see cref="AreaRestFlow"/>.</summary>
public interface IAreaRestLive
{
    bool Active { get; }
    /// <summary>The shown session, compared by identity: a rest belongs to the session it opened in.</summary>
    object? Session { get; }
    bool WindowOpen { get; }
    /// <summary>The hero stands in a town sector whose town-map files are not read (or cannot be).</summary>
    bool TownMapUnread { get; }
    long NowMs { get; }
    /// <summary>The death cover freezes the frame.</summary>
    bool FrozenFrame { get; }

    SessionCombatExit CombatExit();
    AreaRestFacts Facts(SessionCombatExit exit, bool bed);
    /// <summary>Leaves combat mode; false when the hero is under attack.</summary>
    bool TryLeaveCombatMode(SessionCombatExit exit);
    /// <summary>Runs the bed's use script: null when the hero goes on to the seat.</summary>
    AreaBedRefusal? BedScript(AreaObjectKey bed);

    void Decided(AreaRestOpening opening, bool bed);
    void Notice(int message);
    void Status(string detail);
    void TownMapNotReadYet();
    /// <summary>Builds the panel and closes the other windows, before the rest exists.</summary>
    void PrepareWindow();
    /// <summary>Opens the sleep mode; false when the mode change is refused.</summary>
    bool OpenWindow(AreaRestRun run);
    void Opened(AreaRestRun run, AreaObjectKey? bed);
    void CloseWindow();

    /// <summary>Script event 29, leader sleeping, on the hero's direct followers.</summary>
    void LeaderSleeping();
    /// <summary>Ends the sleeper's maintained spells; false without a cast host.</summary>
    bool EndMaintainedSpells();
    void PressedButton(int button, AreaRestRun run, bool spellsEnded);

    /// <summary>Jumps the clocks, runs <paramref name="beforeEvents"/> (the rest of the step), then fires the events the jump made due (ARC-WORLD-5400).</summary>
    void Jump(long gameMs, Action beforeEvents);
    /// <summary>Heals in the session the step jumped, and reads its hour.</summary>
    AreaRestHealed Heal(object session, int kind, bool heal);
    int Hour(object session);
    void Stepped(int code, int hour, AreaRestHealed healed, AreaRestEnd end);

    /// <summary>The hourly light is applied again after a rest that darkened the screen.</summary>
    void ApplyLight();
    void SetFade(double alpha);
    void RestStopped();
    void RestEnded();
}

/// <summary>The bed script's refusal: a game message, or a detail the status line shows when the host does not model the run.</summary>
public readonly record struct AreaBedRefusal(int? Message, string? Detail);

/// <summary>
/// ARC-DEV-4424 (ARC-WORLD-1160, ARC-WORLD-1162): the sleep and wait window's order of work, out of the viewer: the open decision (0x57B180) and the bed's seat,
/// the press on a length, the hour steps and the stop. Ledger SWB1 to SWB16, TL27.
/// </summary>
public sealed class AreaRestFlow(IAreaRestLive live, AreaBedOccupancy occupancy)
{
    public const int LogLimit = 64;

    private readonly List<string> _log = [];

    public AreaRestRun? Run { get; private set; }
    /// <summary>The session the open window belongs to; settable so that a check can stand in for a replaced one.</summary>
    public object? Session { get; set; }
    public AreaObjectKey? Bed { get; private set; }
    /// <summary>Once per rest (flag 0x6834E0, SWB11): the screen faded and the hourly light apply switched off.</summary>
    public bool Dark { get; private set; }
    /// <summary>The presses of this window: a second press restarts the rest and runs its work again (issue #1511).</summary>
    public int Presses { get; private set; }
    public AreaRestFade Fade { get; } = new();
    public IReadOnlyList<string> Log => _log;

    /// <summary>The S key, the bar's Sleep button and a click on a bed (SWB1 to SWB6). Other windows stay open when it refuses, and are closed once it opens.</summary>
    public void Open(AreaObjectKey? bed = null)
    {
        if (!live.Active) return;
        // The town-map files decide a town sector (SWB3, a call without a bed); while they are not read the key answers that, not message 20.
        if (bed is null && !live.WindowOpen && live.TownMapUnread) { live.TownMapNotReadYet(); return; }
        var exit = live.CombatExit();
        var opening = AreaRestRules.Decide(live.Facts(exit, bed is not null));
        live.Decided(opening, bed is not null);
        switch (opening.Outcome)
        {
            case AreaRestOpenOutcome.Nothing: return;
            case AreaRestOpenOutcome.Close: End(); return;
            case AreaRestOpenOutcome.Refused: live.Notice(opening.Message!.Value); return;
        }
        var session = live.Session;
        // The hero leaves combat mode at once, before the window or another refusal can follow.
        if (opening.LeavesCombatMode && !live.TryLeaveCombatMode(exit)) { live.Notice(AreaRestMessages.CombatRefused); return; }
        // SWB5, SWB15: a bed's use script answers first, with the hero already out of combat mode; then the seat (an occupied bed refuses).
        if (bed is { } usedBed)
        {
            if (live.BedScript(usedBed) is { } refused)
            {
                if (refused.Message is { } message) live.Notice(message); else live.Status(refused.Detail!);
                return;
            }
            if (!occupancy.Seat(usedBed, AreaScriptHost.PcCode)) { live.Notice(AreaRestMessages.BedOccupied); return; }
        }
        live.PrepareWindow();
        var run = new AreaRestRun(opening.Wait);
        Run = run; Session = session; _log.Clear(); Presses = 0; Bed = bed;
        if (!live.OpenWindow(run))
        {
            // A refused mode change takes the hero out of the bed again (SWB6).
            if (bed is { } seated) occupancy.Unseat(seated, AreaScriptHost.PcCode);
            Run = null; Session = null; Bed = null;
            return;
        }
        live.Opened(run, bed);
    }

    /// <summary>A click on a length (SWB8): the first step is due 50 ms later, but not before the screen is black (ARC-UI-5434, VJ8); the screen fades out once per rest; event 29 runs on the followers, then the sleeper's maintained spells end (UE6).</summary>
    public void Press(int button)
    {
        if (!live.WindowOpen || Run is not { } run || live.Session is not { } session || !ReferenceEquals(Session, session)) return;
        if (!run.Press(button, live.NowMs)) return;
        Presses++;
        if (!Dark) { Dark = true; Fade.Out(live.NowMs); }
        if (Fade.EndMs is { } black) run.HoldUntil(black);
        live.LeaderSleeping();
        var spellsEnded = live.EndMaintainedSpells();
        live.PressedButton(button, run, spellsEnded);
    }

    /// <summary>One frame on the host clock: a due step jumps an hour, heals and tests the end (SWB9), and only then the events of that hour fire, also when the step ended the rest (0x45B370, ledger VH16); the cover follows the fade.</summary>
    public void Tick()
    {
        var now = live.NowMs;
        Fade.Tick(now);
        // The death cover freezes the frame (TL25): no hour is jumped under it; the pending step waits.
        if (Run is { } run && !live.FrozenFrame && run.TakeDue(now) && live.Session is { } session && ReferenceEquals(Session, session))
        {
            try { live.Jump(AreaRestRules.StepGameMs, () => Step(run, session, now)); }
            catch { End(); throw; } // a rejected jump must not leave the window dark and stuck
        }
        live.SetFade(Fade.Alpha(now));
    }

    // The step's work between the jump and the hour's events: the heal, the end tests and the stop or the next step.
    private void Step(AreaRestRun run, object session, long now)
    {
        var healed = live.Heal(session, AreaRestRules.HealKind(Bed is not null), !run.Wait);
        var hour = live.Hour(session);
        var code = run.Code;
        var end = run.Finish(now, hour, healed.SleeperDead, healed.SleeperHasHitPointDamage);
        if (_log.Count < LogLimit) _log.Add($"code={code} hour={hour} healed={healed.Healed} damage={healed.SleeperHasHitPointDamage} end={end}");
        live.Stepped(code, hour, healed, end);
        if (end != AreaRestEnd.Continue) End();
    }

    /// <summary>The stop (SWB11) and the close (SWB12).</summary>
    public void End()
    {
        if (!live.WindowOpen && Run is null) return;
        // Closing the window runs the stack's leave step, which stops the rest; a leave that did not run still stops it here.
        if (live.WindowOpen) live.CloseWindow();
        Stop();
        live.RestEnded();
    }

    /// <summary>The rest's end, once: the pending step is removed, the hero leaves his bed, the screen fades in and the hourly light applies (issue #1548).</summary>
    public void Stop()
    {
        if (Run is not { } run) return;
        run.Clear(); Presses = 0;
        if (Bed is { } bed) { occupancy.Unseat(bed, AreaScriptHost.PcCode); Bed = null; }
        if (Dark)
        {
            Dark = false;
            Fade.In(live.NowMs);
            live.ApplyLight();
        }
        live.RestStopped();
        Run = null; Session = null;
    }

    /// <summary>A map transition drops the cover at once.</summary>
    public void ResetCover() { Dark = false; Fade.Reset(); }

    /// <summary>Per frame: a replaced session, or one that cannot show the window, closes it and clears the cover at once.</summary>
    public void Sync()
    {
        if (Run is null || live.Active && ReferenceEquals(Session, live.Session)) return;
        ResetCover();
        End();
        live.SetFade(0);
    }
}
