using System.Collections.Immutable;
using Arcanum.Simulation.Character;

namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-4036 (ledger IV107–IV109; 0x4B0980 cases 22 and 23, then 0x465530): the rewields of the hero after the magick and tech point writes of its auto-level scheme and of its character sheet's purchases and refunds,
/// through the rewield of the TraitIdx write (<see cref="PlanHeroRewield"/>). Contract: docs/world/inventory-runtime.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    /// <summary>ARC-SCRIPT-4036: told of a rewield after a point write that could not run (no standing item script host with a worn wield script, a script the session cannot apply, no revision left); the write stands.</summary>
    public Action<GameSessionFailure>? HeroRewieldRefused { get; set; }

    // One rewield after each write, in order, planned over the hero's sheet as that write left it and applied over the hero as it is: the runs' item script host is the standing one (StandingItemScripts) and their lines and eye
    // candy go to ItemRunOutput. A hero with no worn wield script runs nothing. The caller takes its own revision after this.
    private void RewieldHeroPointWrites(ImmutableArray<AdvancementSheet> writes)
    {
        if (writes.IsDefaultOrEmpty || _hero is not { } hero || HeroRewieldReady()) return;
        foreach (var sheet in writes)
        {
            // The swap, the runs' changes and the caller's own revision.
            if (_revision > long.MaxValue - 4 - EquipmentMoveRevisions) { RefuseHeroRewield(GameSessionFailure.RevisionExhausted); return; }
            var now = hero.State;
            hero.Apply(AdvancementDomain.WithSheet(now, sheet, now.Experience));
            Revise();
            var applying = ResolveItemScripts(null, out var applyingStanding);
            if (applying?.AppliesAtLine(_actor.Map.RuntimeMap) == true)
            {
                // ARC-SCRIPT-4395 (IAT23): the runs apply at their line over the hero as this write left it; the later writes of the scheme are laid back after them (AdvancementDomain.LayBack).
                (GameSessionFailure Failure, ItemScriptRuns? Runs) ran;
                var intermediate = AdvancementDomain.HeroSheet(hero.State);
                try { ran = RewieldHeroAtLine(applying); }
                finally
                {
                    // What a run wrote to the hero's sheet (an award at its line, a stat) stays unless a later write of the scheme changes the same value.
                    var after = hero.State;
                    hero.Apply(AdvancementDomain.WithSheet(after, AdvancementDomain.LayBack(intermediate, AdvancementDomain.HeroSheet(after), AdvancementDomain.HeroSheet(now)), after.Experience));
                }
                Revise();
                if (ran.Failure != GameSessionFailure.None) RefuseHeroRewield(ran.Failure);
                if (applyingStanding) DeliverStanding(ran.Runs);
                continue;
            }
            (GameSessionFailure Failure, ItemScriptRuns? Runs) planned;
            bool standing;
            try { planned = PlanHeroRewield(hero.State.Stats, ResolveItemScripts(null, out standing)); }
            finally { hero.Apply(now); }
            Revise();
            if (planned.Failure != GameSessionFailure.None) { RefuseHeroRewield(planned.Failure); continue; }
            CommitRewield(planned.Runs);
            if (standing) DeliverStanding(planned.Runs);
        }
    }

    private void RefuseHeroRewield(GameSessionFailure failure)
    {
        try { HeroRewieldRefused?.Invoke(failure); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException) { }
    }
}
