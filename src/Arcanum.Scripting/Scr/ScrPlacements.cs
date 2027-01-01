using Arcanum.Data.Scripts;
using static Arcanum.Scripting.Scr.ScrRepairs;

namespace Arcanum.Scripting.Scr;

/// <summary>
/// An attachment point of one installed NPC that runs another script than the one that stands there.
/// </summary>
/// <param name="Point">The point, dying or raise.</param>
/// <param name="Stands">The script that stands there; 0: none.</param>
/// <param name="Beside">What tells the NPC: another point of it and the script there.</param>
/// <param name="Runs">The script that runs in its place; 0: none.</param>
/// <param name="Count">The count of lines of the installed script <paramref name="Runs"/>, or of <paramref name="Stands"/> where nothing runs.</param>
/// <param name="Line">A line of that script that always runs <paramref name="Action"/>.</param>
internal sealed record ScrPlacement(int Point, int Stands, (int Point, int Script) Beside, int Runs, int Count, int Line, ScrClause Action);

/// <summary>
/// The scripts for a raise that the installed data has at a wrong point or at none (docs/formats/data-fixes.md, "Scripts"). Where <see cref="ScrRuleProfile.RaiseScriptsMisplaced"/> is off, the dispatcher reads the point as a row has it.
/// Nothing is written into the NPC's slot, so a save holds the installed scripts, and one made before the repair has it too. Another copy of the script (a patch, a mod) leaves the point as it stands.
/// </summary>
internal static class ScrPlacements
{
    internal static IReadOnlyList<ScrPlacement> Installed { get; } =
    [
        // Vollinger: the talk after his raise, which his dying script gives him, stands at the raise point as well. There he is still dead, and its answer to a dead one refuses the raise.
        new(ScrPoint.Raise, DeadVollinger, (ScrPoint.Dying, 2274), 0, 12, 7, Say(16)),
        // Sogg Mead Mug: his dying script gives him the talk after a raise, as those of the others do.
        new(ScrPoint.Dying, 0, (ScrPoint.Dialog, Sogg), 2272, 3, 1, SetDialog(DeadSogg)),
        // Gilbert Bates: his line at his raise. His dying script tells him, since his dialog script changes with the story.
        new(ScrPoint.Raise, 0, (ScrPoint.Dying, 1037), RaisedBates, 4, 2, ResetPitFights),
    ];

    /// <summary>The slot of <paramref name="obj"/> at <paramref name="point"/> as it runs under <paramref name="rules"/>.</summary>
    internal static ScrSlot? SlotOf(IScrHost host, ScrObjectRef obj, int point, ScrRuleProfile rules)
    {
        var slot = host.Slot(obj, point);
        if (point is not (ScrPoint.Dying or ScrPoint.Raise) || rules.RaiseScriptsMisplaced) return slot;
        foreach (var row in Installed)
            if (row.Point == point && row.Stands == (slot?.Script ?? 0) && host.Slot(obj, row.Beside.Point)?.Script == row.Beside.Script
                && host.Script(row.Runs != 0 ? row.Runs : row.Stands).Program is { } program && Fits(row, program))
                return row.Runs == 0 ? null : new(row.Runs, program.InitialLocalFlags, program.InitialCounters);
        return slot;
    }

    /// <summary>Whether <paramref name="program"/> is the script <paramref name="row"/> was written for.</summary>
    internal static bool Fits(ScrPlacement row, ScrProgram program) => program.Count == row.Count && Same(ScrClauseSide.Condition, Always, program.Lines[row.Line].Condition)
        && Same(ScrClauseSide.OnTrue, row.Action, program.Lines[row.Line].OnTrue);
}
