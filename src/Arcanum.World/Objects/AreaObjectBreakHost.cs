using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-260: what the host ran for one object break (<see cref="AreaObjectBreakHost.Run"/>): the trap's meeting (a native run's effect, or an
/// ordinary script's fired outcome), the ordinary trap script's run (null for a native trap or none), and the BUST script's run. Null parts did not run.
/// </summary>
public sealed record AreaObjectBreakRun(string Entity, AreaTrapMeeting? Trap, AreaScriptedUse? TrapScript, AreaScriptedUse? Bust)
{
    /// <summary>Whether anything ran.</summary>
    public bool Any => Trap is not null || TrapScript is not null || Bust is not null;

    /// <summary>Identifiers, outcomes and numbers only.</summary>
    public string Describe()
    {
        var parts = new List<string>();
        if (Trap is { } trap) parts.Add("trap " + trap.Describe());
        if (TrapScript is { Run: not null } script) parts.Add($"trap script {script.Run.Script} {script.Outcome}");
        if (Bust is { Run: not null } bust) parts.Add($"bust script {bust.Run.Script} {bust.Run.Outcome}");
        else if (Bust is { } refused) parts.Add($"bust script not run ({refused.Detail})");
        return string.Join("; ", parts);
    }
}

/// <summary>
/// ARC-DEV-260 (ledger OD4, OD15): the host's side of an object break. The session reports what the host owes after a hit that brought an
/// object to 0 hit points (<see cref="SessionObjectHostSteps.TrapFires"/>, <see cref="SessionObjectHostSteps.BustScript"/>); this runs it for the
/// hero's attack and for damage with no attacker alike. The original runs the trap (0x4BCB00: the hero as the triggerer for a melee attack,
/// none for a ranged attack or a damage with no attacker), then the break (0x43F1C0), whose BUST script (point 30) runs with the breaker as the
/// triggerer (the hero for any attack of the hero, none without an attacker) and whose answer is ignored. Here the session applies the break in
/// one revision first, so the trap runs after it; the one script that sees the order is a respawning scenery's BUST, which the original runs before
/// the object is switched off.
/// </summary>
public static class AreaObjectBreakHost
{
    /// <summary>ARC-SCRIPT-2620 (ledger OD7–OD11, BS3c): the break destroyed a scenery, trap or container (the break calls the object destroy), so the host ends the object's goal runs and tells its spell runs as a script's destroy does (ledger BS3c).</summary>
    public static bool EndsRuns(SessionObjectHostSteps steps) => (steps & SessionObjectHostSteps.ObjectDestroyed) != 0;

    /// <summary>ARC-SCRIPT-2646 (ledger OD7, 0x43F1C0 → 0x424070): the break interrupts the object's goal runs at level 5 first, before the dispatch that runs the BUST script and the destroy.</summary>
    public static bool Interrupts(SessionObjectHostSteps steps) => (steps & SessionObjectHostSteps.ObjectBroken) != 0;

    /// <summary>Runs the trap, then the break's interrupt of the object's runs (<paramref name="interrupt"/>, when <paramref name="steps"/> name it), then the BUST script that <paramref name="steps"/> name for <paramref name="row"/>.</summary>
    /// <param name="interrupt">ARC-SCRIPT-2646: the host's interrupt of the object's goal runs; it runs after the trap and before the BUST script, as the original's break does, so a run the BUST script starts is not interrupted. Null runs none.</param>
    /// <param name="traps">The shown map's trap host; null runs no trap.</param>
    /// <param name="byHero">The hero's attack broke the object (it is the BUST breaker).</param>
    /// <param name="ranged">The attack was ranged (it fires the trap with no triggerer).</param>
    /// <param name="breaker">ARC-TECHNOLOGY-1760, ARC-SCRIPT-4265 (OD15): the attacker of a hit that is no attack of the hero (a spell's caster, the hero included; a trap's shot: the shooter object), named by its script entity (<see cref="AreaObjectHit.Breaker"/>); it is the
    /// BUST breaker when <paramref name="byHero"/> is false and does not reach the trap unless <paramref name="struck"/>. Null: no attacker.</param>
    /// <param name="struck">The <paramref name="breaker"/> is an NPC whose own attack broke the object (ledger R5766): a melee one is the trap's triggerer too, a ranged one is not (OD4).</param>
    public static AreaObjectBreakRun Run(AreaUseScriptHost host, AreaTraps? traps, AreaObjectRecord row, SessionObjectHostSteps steps, bool byHero, bool ranged,
        ScrRuleProfile rules, string? breaker = null, Action? interrupt = null, bool struck = false)
    {
        ArgumentNullException.ThrowIfNull(host); ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        var entity = AreaUseScriptHost.EntityId(row);
        AreaTrapMeeting? trap = null;
        AreaScriptedUse? trapScript = null, bust = null;
        if (steps.HasFlag(SessionObjectHostSteps.TrapFires) && traps is not null)
        {
            var triggerByHero = byHero && !ranged;
            var triggerer = struck && !byHero && !ranged ? breaker : null;
            trap = triggerer is null ? traps.Attack(row, triggerByHero) : traps.AttackByNpc(row, triggerer);
            if (trap is { Outcome: SessionTrapOutcome.Fired, Result.Run: null })
                trapScript = host.RunTrapScript(row, triggerByHero ? host.Pc : triggerer is null ? null : host.BreakerRef(triggerer), rules);
        }
        if (Interrupts(steps)) interrupt?.Invoke();
        if (steps.HasFlag(SessionObjectHostSteps.BustScript)) bust = host.RunBust(entity, byHero ? host.Pc : breaker is null ? null : host.BreakerRef(breaker), rules);
        // ARC-TECHNOLOGY-5471: a laid trap marker the break destroyed is no object any more (the trap above still asked where it stood).
        if (EndsRuns(steps)) traps?.EndBroken(row);
        return new(entity, trap, trapScript, bust);
    }
}
