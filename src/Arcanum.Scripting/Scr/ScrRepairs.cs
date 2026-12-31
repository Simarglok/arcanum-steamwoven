using System.Runtime.CompilerServices;
using Arcanum.Data.Scripts;

namespace Arcanum.Scripting.Scr;

/// <summary>One line of a repair: the action the installed script has there for a condition that holds, and the line that runs in its place.</summary>
internal sealed record ScrLineRepair(int Line, ScrClause Installed, ScrClause Condition, ScrClause OnTrue, ScrClause OnFalse)
{
    /// <summary>The installed condition of the line; null: the line always runs its action.</summary>
    public ScrClause? InstalledCondition { get; init; }
}

/// <summary>
/// The repair of one installed script. It applies while <paramref name="AsInstalled"/> is off and the script has <paramref name="Count"/> lines with the installed condition and action at each line of <paramref name="Lines"/>; another copy (a patch,
/// a mod) runs as it stands.
/// </summary>
/// <param name="AsInstalled">The switch: true keeps the installed script; a repair of both rule modes has none and is always on.</param>
internal sealed record ScrRepair(int Script, int Count, Func<ScrRuleProfile, bool> AsInstalled, params ScrLineRepair[] Lines)
{
    /// <summary>The dialog scripts this script's change script leaves in the dialog slot of whoever has them.</summary>
    public int[] KeptDialogs { get; init; } = [];
    /// <summary>The lines that follow the installed ones; a corrected line jumps to them.</summary>
    public ScrLine[] Added { get; init; } = [];
}

/// <summary>An installed script as it runs with its repair.</summary>
internal sealed record ScrRepaired(ScrProgram Program, ScrRepair Repair)
{
    /// <summary>Whether a change script of this run leaves the script <paramref name="held"/> at <paramref name="point"/>.</summary>
    internal bool Keeps(int point, int held) => point == ScrPoint.Dialog && Repair.KeptDialogs.Contains(held);
}

/// <summary>
/// The installed scripts that run with corrected lines where the rules say so (docs/formats/data-fixes.md, "Scripts"). The player's files are not changed, and nothing of a repair is saved. One row for a script; every reader of the files
/// themselves (a census, a tool) sees them as installed.
/// </summary>
internal static class ScrRepairs
{
    private const int NoLine = 30, Thanks = 34;
    private const int FirstSelf = 1324, LaterSelf = 1712;
    private const int DeadEmbittered = 1841, DeadLaterSelf = 1847, Dead = 1849;
    /// <summary>The flag of the Virgil who came back from Caladon.</summary>
    private const int CameBack = 2449;

    internal static IReadOnlyList<ScrRepair> Installed { get; } =
    [
        // Virgil dies in the party: his later self gets the words written for it.
        new(1801, 6, rules => rules.RaisedVirgilLosesHisWords,
            new ScrLineRepair(2, SetDialog(Dead), IsSet(CameBack), SetDialog(DeadLaterSelf), SetDialog(Dead))),
        // His talk after a raise. The dialog by the flag is for a later self that died before the row above was there, or under the Original rules.
        new(Dead, 12, rules => rules.RaisedVirgilLosesHisWords,
            new ScrLineRepair(9, Say(NoLine), Always, Say(Thanks), Nothing),
            new ScrLineRepair(10, SetDialog(FirstSelf), IsSet(CameBack), SetDialog(LaterSelf), SetDialog(FirstSelf))),
        // He enters combat and gets the dialog of his present self, which would end the talk after his raise before it was held.
        new(1997, 12, rules => rules.RaisedVirgilLosesHisWords) { KeptDialogs = [DeadEmbittered, DeadLaterSelf, Dead] },
        TestOfMastery,
    ];

    /// <summary>
    /// The end of the test for the mastery of a college (2698, on the last tiles of the sixteen test maps), in both rule modes (ARC-SCRIPT-6942, owner decision 2027-01-01). As installed it marks the test as passed, once in a game, for whoever
    /// comes there, and the mastery then asks for the five spells of the college. Now a college counts only when the hero has its medallion and its fifth spell; when none does, the hero goes back to Tulla with nothing marked and may repeat the test.
    /// </summary>
    private static ScrRepair TestOfMastery
    {
        get
        {
            const int Count = 53, Reputations = 18, Leave = 51, Colleges = 16, Lines = 3;
            const int Passed = 2615, FirstMastered = 2412, FirstMedallion = 2832, FirstReputation = 1026;
            ScrClause Go(int line) => Clause(ScrCatalogue.Action.Goto, (ScrValueKind.Number, line));
            ScrClause Set(int flag) => Clause(ScrCatalogue.Action.Assign, (ScrValueKind.GlobalFlag, flag), (ScrValueKind.Number, 1));
            ScrLineRepair Kept(int line, ScrClause? condition, ScrClause action) => new(line, action, condition ?? Always, action, Nothing) { InstalledCondition = condition };
            var added = new List<ScrLine>();
            for (var college = 0; college < Colleges; college++)
            {
                var at = Count + college * Lines; var next = at + Lines;
                added.Add(new(at, Clause(ScrCatalogue.Condition.HasItemNamed, Triggerer, (ScrValueKind.Number, FirstMedallion + college)), Nothing, Go(next)));
                added.Add(new(at + 1, Clause(ScrCatalogue.Condition.KnowsSpell, Triggerer, (ScrValueKind.Number, college * 5 + 4)), Set(FirstMastered + college), Go(next)));
                added.Add(new(at + 2, Always, Set(Passed), Nothing));
            }
            added.Add(new(Count + Colleges * Lines, IsSet(Passed), Go(Reputations), Go(Leave)));
            return new(2698, Count, _ => false,
                new ScrLineRepair(0, Set(Passed), Always, Go(Count), Nothing),
                Kept(Reputations, IsSet(FirstMastered), Clause(ScrCatalogue.Action.AddReputation, Triggerer, (ScrValueKind.Number, FirstReputation))),
                Kept(Leave, null, Clause(ScrCatalogue.Action.Teleport, Triggerer, (ScrValueKind.Number, 5031), (ScrValueKind.Number, 507), (ScrValueKind.Number, 221))))
            { Added = [.. added] };
        }
    }

    private static readonly Dictionary<int, ScrRepair> ByScript = Installed.ToDictionary(repair => repair.Script);
    // By the program read from the files: a content object keeps one program for a script, and a repair is always the same.
    private static readonly ConditionalWeakTable<ScrProgram, ScrRepaired> Made = new();

    /// <summary>How script <paramref name="number"/> runs under <paramref name="rules"/>; null: as stored.</summary>
    internal static ScrRepaired? Of(int number, ScrProgram program, ScrRuleProfile rules)
    {
        if (!ByScript.TryGetValue(number, out var repair) || repair.AsInstalled(rules)) return null;
        if (Made.TryGetValue(program, out var made) && made.Repair == repair) return made;
        if (!Fits(repair, program)) return null;
        made = new(program.WithLines(repair.Lines.Select(line => new ScrLine(line.Line, line.Condition, line.OnTrue, line.OnFalse)).Concat(repair.Added)), repair);
        Made.AddOrUpdate(program, made);
        return made;
    }

    /// <summary>Whether <paramref name="program"/> is the script <paramref name="repair"/> was written for.</summary>
    internal static bool Fits(ScrRepair repair, ScrProgram program) => program.Count == repair.Count &&
        repair.Lines.All(line => program.Lines[line.Line] is var stored && Same(ScrClauseSide.Condition, line.InstalledCondition ?? Always, stored.Condition)
            && Same(ScrClauseSide.OnTrue, line.Installed, stored.OnTrue));

    // An operand no type reads holds what the editor left there, and so does the value of an object operand.
    private static bool Same(ScrClauseSide side, ScrClause installed, ScrClause stored)
    {
        if (installed.Type != stored.Type) return false;
        var roles = ScrCatalogue.Signature(side, installed.Type);
        for (var i = 0; i < (roles?.Count ?? 0); i++)
            if (roles![i] != ScrOperandRole.Unused && (installed.Kind(i) != stored.Kind(i) || roles[i] == ScrOperandRole.Number && installed.Value(i) != stored.Value(i))) return false;
        return true;
    }

    private static ScrClause Always => Clause(ScrCatalogue.Condition.True);
    private static ScrClause Nothing => Clause(ScrCatalogue.Action.DoNothing);
    private static ScrClause IsSet(int flag) => Clause(ScrCatalogue.Condition.Equal, (ScrValueKind.GlobalFlag, flag), (ScrValueKind.Number, 1));
    /// <summary>The attachee gets the dialog script.</summary>
    private static ScrClause SetDialog(int script) => Clause(ScrCatalogue.Action.ChangeScript, Attachee, (ScrValueKind.Number, ScrPoint.Dialog), (ScrValueKind.Number, script));
    /// <summary>The attachee says the line of its dialog over its head.</summary>
    private static ScrClause Say(int line) => Clause(ScrCatalogue.Action.FloatLine, (ScrValueKind.Number, line), Attachee);

    private static (ScrValueKind Kind, int Value) Triggerer => ((ScrValueKind)(byte)ScrFocusKind.Triggerer, 0);
    private static (ScrValueKind Kind, int Value) Attachee => ((ScrValueKind)(byte)ScrFocusKind.Attachee, 0);

    private static ScrClause Clause(int type, params (ScrValueKind Kind, int Value)[] operands)
    {
        var kinds = new byte[ScrClause.Operands]; var values = new int[ScrClause.Operands];
        for (var i = 0; i < operands.Length; i++) (kinds[i], values[i]) = ((byte)operands[i].Kind, operands[i].Value);
        return new(type, kinds, values);
    }
}
