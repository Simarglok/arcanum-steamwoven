using Arcanum.Data.Combat;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Locks;

namespace Arcanum.World;

/// <summary>What a container's loot open did (ARC-WORLD-101): the window opens, or why it does not.</summary>
public enum AreaContainerOpenOutcome
{
    /// <summary>Admitted: the window opens on the container.</summary>
    Opened,
    /// <summary>ARC-UI-4260 (ledger BU1): a dead NPC that holds no item (field 0xED is 0): no window and no script; the caller prints line 2000 of <c>mes\intgame.mes</c> (0x57CB10 through 0x557670).</summary>
    EmptyBody,
    /// <summary>ARC-UI-4260 (ledger BU1): a stoned body (spell flag 0x10000): the window hook does nothing, no window and no message.</summary>
    StonedBody,
    /// <summary>The hero does not see the body the pick pocket cursor was pressed on (0x4AF260 in 0x572370): no window and no message.</summary>
    UnseenBody,
    /// <summary>The open attempt (0x4AED80) found it locked and the party holds no fitting key (the hero's key list, ARC-WORLD-123).</summary>
    Locked,
    Jammed,
    MagicallyHeld,
    /// <summary>The container has an unlock script (SAP 3), which the original's attempt runs, and the viewer could not run it to its end (no script host, or the dispatcher refused the run, which then applied nothing): the open is refused (Not ready).</summary>
    UnlockScriptUnsupported,
    /// <summary>ARC-SCRIPT-2860 (TQ11): the container's unlock script (SAP 3) ran before the lock test and answered 0: the attempt answers 4 and the open is refused with the locked sound.</summary>
    UnlockScriptRefused,
    /// <summary>The container's use script (SAP 1), run after the attempt, ended with skip default: the original refuses the open with the
    /// locked sound.</summary>
    UseScriptStopped,
    /// <summary>The container's use script is a native trap script (30000..30007, ScrStop.TrapScript) and the viewer met no trap (no
    /// cast host): the open is refused, the trap untouched.</summary>
    TrapScriptUnsupported,
    /// <summary>ARC-WORLD-110: the PC spotted the container's trap now (TT3, TT4): the use is cancelled and the open refused.</summary>
    TrapSpotted,
    /// <summary>ARC-WORLD-110: the container's native trap went off on the use (TT8, its effect applied by the cast host): the trap code
    /// answers skip default, so the open is refused.</summary>
    TrapFired,
    /// <summary>ARC-WORLD-110: the session refused the trap meeting (a full budget, an old version): nothing happened and the open is
    /// refused.</summary>
    TrapRefused,
    /// <summary>The container has a use script that the viewer could not run (no script host, or the dispatcher refused the run, which
    /// then applied nothing): the open is refused (Not ready).</summary>
    UseScriptUnsupported,
    /// <summary>The object is no container of the map's seed, it broke, or its fields do not read.</summary>
    Unavailable,
    /// <summary>The session refused the generation of a container with flag 0x200 (<see cref="GameSessionOwner.GenerateContainerOnce"/>:
    /// the restock host not ready yet, a full budget), so the window does not open on a list the generation would replace.</summary>
    GenerationRefused,
}

/// <summary>A container's loot open: the outcome, the use script's run (null when none ran), the session's generation (null unless the container has flag 0x200 at T0 and the session
/// had not generated it), whether the container was closed and
/// opened now (its open sound plays) and a detail (identifiers and statuses only).</summary>
public sealed record AreaContainerOpen(AreaContainerOpenOutcome Outcome, SessionGenerateOnceResult? Generation, bool Opening, string Detail)
{
    public AreaScriptedUse? UseScript { get; init; }
    /// <summary>ARC-SCRIPT-2860: the unlock script's run (null when none ran).</summary>
    public AreaScriptedUse? UnlockScript { get; init; }
    /// <summary>The refusals the original answers with the container's locked sound (0x572370): the attempt's, with the inventory window's
    /// message (<c>mes\inven_ui.mes</c>, the attempt's code), and the use script's skip default.</summary>
    public bool LockedSound => !Body && Outcome is AreaContainerOpenOutcome.Locked or AreaContainerOpenOutcome.Jammed or AreaContainerOpenOutcome.MagicallyHeld
        or AreaContainerOpenOutcome.UseScriptStopped or AreaContainerOpenOutcome.UnlockScriptRefused;
    /// <summary>ARC-SCRIPT-4205: the open is of a dead NPC (<see cref="AreaContainerLoot.Body"/>), which has no sound.</summary>
    public bool Body { get; init; }
}

/// <summary>
/// ARC-WORLD-101: the AREA viewer's loot window on a container (the inventory open 0x572240 in loot mode 2, ledger LW1–LW4 of
/// docs/world/barter-runtime.md): the window's admission (0x572370: the player's open attempt, then the container's use script), the
/// partner setup (0x572640: a closed container opens one ART frame with its open sound, then a container with flag 0x200 is generated
/// once, RK12) and the close (0x573440: a container on frame 1 without flag 0x100 closes with its close sound). The restock schedule
/// after the setup (RK2) and the window are the caller's. It holds no state: every answer reads the session.
/// </summary>
public static class AreaContainerLoot
{
    /// <summary>The container flag that keeps an open container open when its window closes (field 0x38, flag 0x100; its name was not
    /// read).</summary>
    public const int StaysOpenFlag = 0x100;

    /// <summary>
    /// The admission and partner setup of a loot open on <paramref name="container"/> of <paramref name="map"/>, in the original's order
    /// but for the generation, which runs before the frame write so that a refusal changes nothing (the two do not read each other). The
    /// open attempt is the session's at its hour with the container's T0 lock baseline and its recorded lock state; then the container's
    /// use script runs through <paramref name="useScript"/> (the viewer's use-script host, with the PC as the triggerer): skip default
    /// refuses the open, and so do a trap the host's trap meeting spotted, fired or could not record (ARC-WORLD-110), a native trap
    /// script the host met no trap for, a run the host refuses (it applies nothing) and no host; then, for a container with flag 0x200 the session has not generated, <see cref="GameSessionOwner.GenerateContainerOnce"/>
    /// through <paramref name="world"/>; then a container on
    /// frame 0 steps to its next frame (the ART's <paramref name="frameCount"/>, wrapping to 0 past the last: an ART of one frame keeps
    /// frame 0) and <see cref="AreaContainerOpen.Opening"/> asks for the open sound.
    /// </summary>
    public static AreaContainerOpen Open(GameSessionOwner session, AreaInventoryMap map, string container, int frameCount, ISessionRestockWorld world,
        Func<Arcanum.Data.Area.AreaObjectRecord, AreaScriptedUse>? useScript = null, Func<Arcanum.Data.Area.AreaObjectRecord, AreaScriptedUse>? unlockScript = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(world);
        if (Facts(session, map, container) is not { } facts) return new(AreaContainerOpenOutcome.Unavailable, null, false, "not a standing container of the map's seed");
        var (openable, baseline, row, holder) = facts;
        // ARC-SCRIPT-2860 (TQ11, UL1): the open attempt (0x4AED80) runs the unlock script before the lock test, so also for an unlocked container; a junk pile and a busted container (they open before it) never ask it.
        AreaScriptedUse? unlocked = null;
        if (AreaStepInspector.HasUnlockScript(row) && !baseline.JunkPile && (session.QueryOpenable(openable, baseline).Flags & LockRules.BustedBit) == 0)
        {
            if (unlockScript is null) return new(AreaContainerOpenOutcome.UnlockScriptUnsupported, null, false, "unlock script: no script host");
            unlocked = unlockScript(row);
            switch (AreaUseScriptHost.UnlockRefused(unlocked))
            {
                case true: return new(AreaContainerOpenOutcome.UnlockScriptRefused, null, false, "unlock script: skip default") { UnlockScript = unlocked };
                case null: return new(AreaContainerOpenOutcome.UnlockScriptUnsupported, null, false, $"unlock script {unlocked.Outcome}: {unlocked.Detail}") { UnlockScript = unlocked };
            }
        }
        var attempt = session.AttemptOpen(openable, baseline, scriptRefused: false);
        switch (attempt)
        {
            case OpenAttempt.Locked: return new(AreaContainerOpenOutcome.Locked, null, false, "attempt=Locked") { UnlockScript = unlocked };
            case OpenAttempt.Jammed: return new(AreaContainerOpenOutcome.Jammed, null, false, "attempt=Jammed") { UnlockScript = unlocked };
            case OpenAttempt.MagicallyHeld: return new(AreaContainerOpenOutcome.MagicallyHeld, null, false, "attempt=MagicallyHeld") { UnlockScript = unlocked };
            case not OpenAttempt.Opens: return new(AreaContainerOpenOutcome.Unavailable, null, false, $"attempt={attempt}") { UnlockScript = unlocked };
        }
        // A container to generate needs the restock host; while it loads, the open is refused before the use script runs, so a retry does
        // not run the script twice.
        var generate = (map.RestockSeed(container).ContainerFlags & Arcanum.Simulation.Items.RestockRules.GeneratedOnceFlag) != 0 &&
            !session.QueryContainerGenerated(openable.Map, container);
        if (generate && !world.RestockReady) return new(AreaContainerOpenOutcome.GenerationRefused, null, false, "generation: the restock host is not ready") { UnlockScript = unlocked };
        var (ran, stopped) = LootUseScript(row, holder.ScriptPoints.Contains(SessionScriptPoint.Use), useScript);
        if (stopped is not null) return stopped with { UnlockScript = unlocked };
        // Only a container with flag 0x200 (its T0 field 0x38) the session has not generated asks the session: any other opens while the
        // restock host still loads.
        SessionGenerateOnceResult? generation = null;
        if (generate)
        {
            generation = session.GenerateContainerOnce(session.Version, container, world);
            if (generation.Disposition == GameSessionDisposition.Rejected)
                return new(AreaContainerOpenOutcome.GenerationRefused, generation, false, $"generation={generation.Failure}") { UseScript = ran, UnlockScript = unlocked };
        }
        var frame = session.QueryOpenable(openable, baseline).Frame;
        var opening = frame == 0;
        var next = opening && frameCount > 1 ? 1 : frame;
        var detail = $"generation={generation?.Disposition.ToString() ?? "none"}/{generation?.Regeneration?.Outcome.ToString() ?? "none"} frame={frame}";
        if (next != frame)
        {
            var written = session.SetOpenableFrame(session.Version, openable, baseline, next);
            detail += $"->{next} write={written.Disposition}/{written.Failure}";
        }
        return new(AreaContainerOpenOutcome.Opened, generation, opening, detail + (ran is null ? "" : " use-script=run-default")) { UseScript = ran, UnlockScript = unlocked };
    }

    /// <summary>
    /// ARC-SCRIPT-4205 (ledger BU1–BU5): the admission of a loot open on a dead NPC (mode 2 of 0x572370, reached through 0x57CB10): no lock, unlock script, frame or generation, only the body's use script through the same step as a
    /// container's, with the PC as the triggerer and the body as the attachee. A body that holds no item runs no script and opens no window (0x57CB10, <see cref="AreaContainerOpenOutcome.EmptyBody"/>; ARC-UI-4260) (formerly Steamwoven showed its empty window). A skip default
    /// refuses the open silently (<see cref="AreaContainerOpen.LockedSound"/> is false for a body).
    /// </summary>
    /// <param name="seen">Turns the hero to the body and tells whether he sees it, asked of a body with items before its script; null for a hero who walked up to it.</param>
    [OriginalFunction(0x572370, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x57CB10, OriginalFunctionScope.Partial)]
    public static AreaContainerOpen Body(GameSessionOwner session, int runtimeMap, string body, Arcanum.Data.Area.AreaObjectRecord row,
        Func<Arcanum.Data.Area.AreaObjectRecord, AreaScriptedUse>? useScript, bool stoned = false, Func<bool>? seen = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(row);
        // ARC-WORLD-5729: a companion that died on a map of another number lies here with its list on its home map's seed.
        if (AreaInventoryHost.HolderOn(session, runtimeMap, body) is not { Kind: SessionHolderKind.Npc, Dead: true } holder)
            return new(AreaContainerOpenOutcome.Unavailable, null, false, "not a dead NPC of the map") { Body = true };
        // ARC-UI-4260 (BU1, 0x57CB10): a stoned target first (nothing at all), then an empty one (line 2000, no window, no script).
        if (stoned) return new(AreaContainerOpenOutcome.StonedBody, null, false, "stoned body: nothing") { Body = true };
        if (holder.Items.Count == 0) return new(AreaContainerOpenOutcome.EmptyBody, null, false, "empty body: line 2000, no window, no use script") { Body = true };
        if (seen?.Invoke() == false) return new(AreaContainerOpenOutcome.UnseenBody, null, false, "the hero does not see the body: nothing") { Body = true };
        var (ran, stopped) = LootUseScript(row, HasUseScript(row), useScript);
        return stopped is not null ? stopped with { Body = true }
            : new(AreaContainerOpenOutcome.Opened, null, false, ran is null ? "no use script" : "use-script=run-default") { Body = true, UseScript = ran };
    }

    /// <summary>Whether the row's data attaches a use script (point 1).</summary>
    public static bool HasUseScript(Arcanum.Data.Area.AreaObjectRecord row) => AreaUseScriptHost.LoadedSlot(row, Arcanum.Scripting.Scr.ScrPoint.Use) is { Script: > 0 };

    /// <summary>
    /// The use script (point 1) of a loot open, one step for a container and a body (ledger BU2): the run, and the refusal when the window must not open (null: it goes on). Skip default refuses, and so do a
    /// trap the host's trap meeting spotted, fired or could not record (ARC-WORLD-110), a native trap script the host met no trap for, a run the host refuses (it applies nothing) and no host.
    /// </summary>
    private static (AreaScriptedUse? Ran, AreaContainerOpen? Stopped) LootUseScript(Arcanum.Data.Area.AreaObjectRecord row, bool attached,
        Func<Arcanum.Data.Area.AreaObjectRecord, AreaScriptedUse>? useScript)
    {
        if (!attached) return (null, null);
        if (useScript is null) return (null, new(AreaContainerOpenOutcome.UseScriptUnsupported, null, false, "use script: no script host"));
        var ran = useScript(row);
        return (ran, UseScriptRefusal(ran));
    }

    /// <summary>The refusal a loot use script's run makes, or null when the open goes on.</summary>
    public static AreaContainerOpen? UseScriptRefusal(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        // ARC-WORLD-110: the trap meeting before the use script (the object entry point's E2 and trap run).
        if (ran.Trap is { Cancels: true } trap)
            return new(trap.Rejected ? AreaContainerOpenOutcome.TrapRefused : trap.Outcome == SessionTrapOutcome.Spotted
                ? AreaContainerOpenOutcome.TrapSpotted : AreaContainerOpenOutcome.TrapFired, null, false, "trap: " + trap.Describe()) { UseScript = ran };
        if (!AreaUseScriptHost.AnswerStands(ran))
            return new(AreaContainerOpenOutcome.UseScriptUnsupported, null, false, $"use script {ran.Outcome}: {ran.Detail}") { UseScript = ran };
        if (ran.Run?.Stop == Arcanum.Scripting.Scr.ScrStop.TrapScript)
            return new(AreaContainerOpenOutcome.TrapScriptUnsupported, null, false, "use script: a native trap script") { UseScript = ran };
        if (ran.Run?.Outcome == Arcanum.Scripting.Scr.ScrOutcome.SkipDefault)
            return new(AreaContainerOpenOutcome.UseScriptStopped, null, false, "use script: skip default") { UseScript = ran };
        return null;
    }

    /// <summary>
    /// ARC-RES-1327 (ledger XR3, LW1, LW2, XR16): the admission and setup of the window See Contents opens on <paramref name="container"/> in mode 4. Mode 4 is admitted with <b>no test</b>: no open
    /// attempt (a locked, jammed or magically held container shows its items), no use script, no unlock script, no sight test and no turn to face it; the setup does not open a closed container (no
    /// frame write, no open sound) and only generates a container with flag 0x200 the session has not generated, through <paramref name="world"/>. A refused generation (the restock host not ready,
    /// a full budget) refuses the open, as the loot open does. <see cref="AreaContainerOpen.Opening"/> is always false.
    /// </summary>
    public static AreaContainerOpen Contents(GameSessionOwner session, AreaInventoryMap map, string container, ISessionRestockWorld world)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(world);
        if (Facts(session, map, container) is not { } facts) return new(AreaContainerOpenOutcome.Unavailable, null, false, "not a standing container of the map's seed");
        var generate = (map.RestockSeed(container).ContainerFlags & Arcanum.Simulation.Items.RestockRules.GeneratedOnceFlag) != 0 &&
            !session.QueryContainerGenerated(facts.Openable.Map, container);
        if (!generate) return new(AreaContainerOpenOutcome.Opened, null, false, "generation=none no test");
        if (!world.RestockReady) return new(AreaContainerOpenOutcome.GenerationRefused, null, false, "generation: the restock host is not ready");
        var generation = session.GenerateContainerOnce(session.Version, container, world);
        return generation.Disposition == GameSessionDisposition.Rejected
            ? new(AreaContainerOpenOutcome.GenerationRefused, generation, false, $"generation={generation.Failure}")
            : new(AreaContainerOpenOutcome.Opened, generation, false, $"generation={generation.Disposition}/{generation.Regeneration?.Outcome.ToString() ?? "none"} no test");
    }

    /// <summary>The container field slot of its lock level (field 57: the lock's difficulty, slot 37 as a portal's field 47).</summary>
    private const int LockLevelSlot = 37;

    /// <summary>
    /// ARC-UI-1127 (E8-g): the hero picks the lock of <paramref name="container"/> of <paramref name="map"/> with <paramref name="lockpick"/> (null: no lockpicks), at the light <paramref name="light"/> of the container's cell: the
    /// session's pick (<see cref="GameSessionOwner.PickLock"/>, ARC-SKILLS-006) on the container's lock identity, its T0 baseline and its lock level (field 57), as <see cref="AreaPortals.Pick"/> does for a door. Null when the
    /// container is not a standing one of the map's seed (a broken container has no lock to pick); nothing opens (the window's admission does that).
    /// </summary>
    public static SessionPickLockResult? Pick(GameSessionOwner session, AreaInventoryMap map, string container, SessionLockpick? lockpick, int light = SessionPickLockTarget.FullLight,
        ISessionCombatWorld? world = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(container);
        return PickTarget(session, map, container, light) is { } target ? session.PickLock(session.Version, target, lockpick, world) : null;
    }

    /// <summary>ARC-COMBAT-1776: the session's pick-locks target of a standing <paramref name="container"/> of the map (its lock identity, T0 baseline and lock level, field 57) at the light <paramref name="light"/>; null when it is not a standing one of the map's seed.
    /// The hero's <see cref="Pick"/> and an NPC's <see cref="GameSessionOwner.PickLockByNpc"/> read the same.</summary>
    public static SessionPickLockTarget? PickTarget(GameSessionOwner session, AreaInventoryMap map, string container, int light = SessionPickLockTarget.FullLight)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(container);
        if (Facts(session, map, container) is not { } facts) return null;
        var level = facts.Row.EffectiveFields.FirstOrDefault(f => f.Slot == LockLevelSlot && f.Presence == Arcanum.Data.Area.AreaPresence.Value)?.Number ?? 0;
        var difficulty = (int)Math.Clamp(level, -GameSessionOwner.MaxLockDifficulty, GameSessionOwner.MaxLockDifficulty);
        return new(facts.Openable, facts.Baseline, difficulty, light);
    }

    /// <summary>
    /// The close of a container's loot window (0x573440 in mode 2): a container on frame 1 whose recorded flags lack
    /// <see cref="StaysOpenFlag"/> steps back to frame 0 (one revision); true when it did (its close sound plays). Anything else changes
    /// nothing.
    /// </summary>
    public static bool Close(GameSessionOwner session, AreaInventoryMap map, string container)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(container);
        if (Facts(session, map, container) is not { } facts) return false;
        var state = session.QueryOpenable(facts.Openable, facts.Baseline);
        if (state.Frame != 1 || (state.Flags & StaysOpenFlag) != 0) return false;
        return session.SetOpenableFrame(session.Version, facts.Openable, facts.Baseline, 0).Disposition == GameSessionDisposition.Changed;
    }

    /// <summary>
    /// ARC-DEV-310 (B04, ledger JP4, JP5): the dissolve check of a container's loot window closing when the container is a junk pile of the
    /// map's data (prototype 3043, such as the pile of the Crash Site cave): a pile left with no item is removed, one left with one item
    /// is removed and the item dropped again on its cell (<see cref="GameSessionOwner.CloseMapJunkPile"/>). Null when the container is no
    /// standing junk pile of the map's seed (any other container stays as it is); else the session's answer.
    /// </summary>
    public static GameSessionMutationResult? DissolveJunkPile(GameSessionOwner session, AreaInventoryMap map, string container)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(container);
        return MapJunkPile(session, map, container) is { } found ? session.CloseMapJunkPile(session.Version, found.Target) : null;
    }

    /// <summary>
    /// ARC-AI-1486: a junk pile of the map's data that still stands (a container holder of the map's seed of prototype 3043 that has not broken or dissolved, see <see cref="Lootable"/>), with the target
    /// the session names it by and its cell; null for any other container, a pile with no cell or fields that do not read.
    /// </summary>
    public static (SessionObjectTarget Target, Arcanum.Simulation.Movement.CellCoord Cell)? MapJunkPile(GameSessionOwner session, AreaInventoryMap map, string container)
    {
        if (!Lootable(session, map, container) || !map.TryGetRow(container, out var row) || row is not { WorldX: { } x, WorldY: { } y } ||
            CombatFieldReader.ReadBreakable(row).Fields is not { } fields) return null;
        var openable = AreaObjectTargets.ContainerBaseline(row, fields);
        if (!openable.JunkPile) return null;
        var cell = new Arcanum.Simulation.Movement.CellCoord(checked((int)x), checked((int)y));
        var baseline = SessionObjectFacts.FromCombatFields(fields, cell, openable, false);
        return baseline is null ? null : (new SessionObjectTarget(new(map.RuntimeMap), container, baseline), cell);
    }

    /// <summary>Whether a left press on the object opens a container's loot window: a container holder of the map's seed that has not
    /// broken (a broken one spilled its items, ARC-COMBAT-008).</summary>
    public static bool Lootable(GameSessionOwner session, AreaInventoryMap map, string entity) =>
        map.Seed.Holders.Any(holder => holder.Entity == entity && holder.Kind == SessionHolderKind.Container) &&
        session.QueryObjectCondition(new(map.RuntimeMap), entity, Arcanum.Simulation.Combat.DamageableObjectKind.Container) is not
            (SessionObjectCondition.Destroyed or SessionObjectCondition.Off);

    private static (SessionOpenable Openable, SessionOpenableBaseline Baseline, Arcanum.Data.Area.AreaObjectRecord Row, SessionSeedHolder Holder)? Facts(
        GameSessionOwner session, AreaInventoryMap map, string container)
    {
        if (!Lootable(session, map, container) || !map.TryGetRow(container, out var row) || CombatFieldReader.ReadBreakable(row).Fields is not { } fields) return null;
        var holder = map.Seed.Holders.First(h => h.Entity == container);
        return (new(new(map.RuntimeMap), container), AreaObjectTargets.ContainerBaseline(row, fields), row, holder);
    }
}
