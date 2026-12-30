using Arcanum.Data.Scripts;

namespace Arcanum.Scripting.Scr;

/// <summary>ARC-SCRIPT-6787: how a dialog script hands the word on. The installed scripts loop over everyone in the vicinity, test each for one name and run the dialog script of the one who has it.</summary>
public static class ScrNextSpeaker
{
    /// <summary>
    /// The name the loop at line <paramref name="loopFor"/> looks for to give them the word; null for any other loop. The line after the loop for asks whether the current looped object has a name given as a number, and a line of the
    /// loop calls a script for that object: its own dialog point, or a script with it as the attachee.
    /// </summary>
    public static int? LookedFor(ScrProgram program, int loopFor)
    {
        ArgumentNullException.ThrowIfNull(program);
        if (loopFor < 0 || loopFor + 1 >= program.Count) return null;
        var test = program.Lines[loopFor + 1].Condition;
        if (test.Type != ScrCatalogue.Condition.IsNamed || !Looped(test, 0) || (ScrValueKind)test.Kind(1) != ScrValueKind.Number) return null;
        for (var at = loopFor + 1; at < program.Count; at++)
        {
            var row = program.Lines[at];
            if (HandsOn(row.OnTrue)) return test.Value(1);
            // The pass is over. A loop end for those of another name stands on the test's own line in some scripts, and the lines of the one with the name follow it.
            if (row.Condition.Type == ScrCatalogue.Condition.True && row.OnTrue.Type is ScrCatalogue.Action.LoopEnd or ScrCatalogue.Action.LoopFor
                or ScrCatalogue.Action.ReturnSkipDefault or ScrCatalogue.Action.ReturnRunDefault) return null;
        }
        return null;
    }

    private static bool HandsOn(ScrClause action) => action.Type switch
    {
        ScrCatalogue.Action.CallScriptEx => Looped(action, 0) && (ScrValueKind)action.Kind(1) == ScrValueKind.Number && action.Value(1) == ScrPoint.Dialog,
        ScrCatalogue.Action.CallScript => Looped(action, 3),
        _ => false,
    };

    private static bool Looped(ScrClause clause, int slot) => (ScrFocusKind)clause.Kind(slot) == ScrFocusKind.CurrentLoopedObject;
}
