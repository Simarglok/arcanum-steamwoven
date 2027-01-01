using System.Runtime.CompilerServices;
using Arcanum.Data.Scripts;

namespace Arcanum.Scripting.Scr;

/// <summary>One line of a repair: the action the installed script has there for a condition that holds, and the line that runs in its place.</summary>
internal sealed record ScrLineRepair(int Line, ScrClause Installed, ScrClause Condition, ScrClause OnTrue, ScrClause OnFalse)
{
    /// <summary>The installed condition of the line; null: the line always runs its action.</summary>
    public ScrClause? InstalledCondition { get; init; }
    /// <summary>What the installed line runs when its condition fails; null: nothing. It counts only with <see cref="InstalledCondition"/>.</summary>
    public ScrClause? InstalledOnFalse { get; init; }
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
    private const int Dante = 1013, DeadDante = 2461, DeadWaromon = 2277, DeadTorian = 1844, Joachim = 1863, JoachimOfVirgil = 1912;
    internal const int DeadVollinger = 2273, Sogg = 1644, DeadSogg = 2271, RaisedBates = 1051;
    private const int Jyheirad = 2715, RaisedJyheirad = 2717;
    /// <summary>The flag of Gilbert Bates's death, which his dying script sets. The global variable of the same number counts the fights won in the Pit of the Isle of Despair.</summary>
    private const int BatesDead = 1009;
    /// <summary>The flag of Loghaire's death, which his dying script sets and the slides of the Wheel Clan ask.</summary>
    private const int LoghaireDead = 2690;
    /// <summary>The local flag of one that was asked to come back; the dialog script is replaced later, its flags stay with the slot.</summary>
    private const int Asked = 30;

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
        // Dante takes the offer: the reply after it leads to line 6, which opened the offer again. It now goes the way of one that follows, and the flag of the offer, which his living dialog reads as "he has settled at home", goes off before
        // he has that dialog.
        new(DeadDante, 12, rules => rules.RaisedCompanionOfferSlips,
            new ScrLineRepair(4, SetDialog(Dante), Always, Clause(ScrCatalogue.Action.ClearLocalFlag, Number(Asked)), Nothing),
            new ScrLineRepair(5, Clause(ScrCatalogue.Action.ReturnSkipDefault), Always, Goto(10), Nothing),
            new ScrLineRepair(6, Open(25), Follows, Goto(4), Nothing) { InstalledCondition = IsAsked, InstalledOnFalse = Goto(8) },
            new ScrLineRepair(7, Clause(ScrCatalogue.Action.ReturnSkipDefault), IsAsked, Open(25), Open(1)),
            new ScrLineRepair(8, Open(1), Always, Clause(ScrCatalogue.Action.ReturnSkipDefault), Nothing)),
        // Waromon is asked whether he follows, not whether he has met the hero, so one who stayed behind has his offer.
        new(DeadWaromon, 12, rules => rules.RaisedCompanionOfferSlips,
            new ScrLineRepair(1, Goto(9), Follows, Goto(9), Nothing) { InstalledCondition = Clause(ScrCatalogue.Condition.MetPcBefore, Attachee, Hero) }),
        // Torian Kel's thanks float over him alone.
        new(DeadTorian, 12, rules => rules.RaisedCompanionOfferSlips,
            new ScrLineRepair(3, Clause(ScrCatalogue.Action.FloatLine, Number(Thanks), (Focus(ScrFocusKind.AnyoneInVicinity), 0)), Always, Say(Thanks), Nothing)),
        TestOfMastery,
        // Loghaire's raise takes the flag of his death off, as the raise scripts of the others do.
        new(3054, 2, rules => rules.RaisedLoghaireCountsAsDead,
            new ScrLineRepair(0, SetFlag(LoghaireDead, 1), Always, SetFlag(LoghaireDead, 0), Nothing)),
        // Elder Joachim's spirit has said its words once: the line after them is a reply of the hero's, his own is the one his twin 1912 has there.
        new(Joachim, 40, rules => rules.SpiritWordsUnheard,
            new ScrLineRepair(38, Say(65), Always, Say(69), Nothing)),
        // The spirit of his twin says its last line and is silent: no return followed the line, so the run went on into the talk of the living. Line 22 stays as it is, the living man comes to it from line 17.
        new(JoachimOfVirgil, 23, rules => rules.SpokenOutJoachimGreetsAsAlive,
            new ScrLineRepair(21, Say(59), Always, Goto(23), Nothing))
        { Added = [new(23, Always, Say(59), Nothing), new(24, Always, Skip, Nothing)] },
        // A fight that begins gives Vollinger his living dialog; the talk after his raise stays until it is held, as Virgil's does.
        new(2007, 2, rules => rules.RaiseScriptsMisplaced) { KeptDialogs = [DeadVollinger] },
        // Sogg's talk after a raise, which no installed NPC has: it did not ask whether he follows, had its thanks (8) out of reach, and gave him the dialog of Perriman Smythe. The reply after the join leads to line 10.
        // It holds in both modes: a game under the Original rules from its start never gives him the script, and one that goes on under them must not leave him in it.
        new(DeadSogg, 11, _ => false,
            new ScrLineRepair(1, Goto(4), Follows, Goto(8), Goto(12)) { InstalledCondition = IsAsked },
            new ScrLineRepair(9, ChangeThis(1646), Always, Goto(10), Nothing),
            new ScrLineRepair(10, Skip, Always, ChangeThis(Sogg), Nothing))
        { Added = [new(11, Always, Skip, Nothing), new(12, IsAsked, Goto(4), Goto(2))] },
        // Jyheirad's raise asks for his thanks while he is still dead: now a second later, when he lives.
        new(RaisedJyheirad, 4, rules => rules.RaiseScriptsMisplaced,
            new ScrLineRepair(2, CallThanks, Always, Clause(ScrCatalogue.Action.CallScriptIn, Number(RaisedJyheirad), Number(4), Hero, Attachee, Number(1)), Nothing))
        { Added = [new(4, Always, CallThanks, Nothing), new(5, Always, Skip, Nothing)] },
        // His thanks are due (flag 6) from that call until he has said them (flag 5, set by the reply), so a fight or another talk at that moment does not lose them. As installed flag 5 would open them at every talk.
        // It holds in both modes, for the same reason: under the Original rules nothing sets either flag.
        new(Jyheirad, 11, _ => false,
            new ScrLineRepair(0, Goto(9), Clause(ScrCatalogue.Condition.LocalFlag, Number(5)), Goto(2), Goto(12)) { InstalledCondition = Clause(ScrCatalogue.Condition.LocalFlag, Number(5)), InstalledOnFalse = Goto(2) },
            new ScrLineRepair(9, Open(230), Always, Clause(ScrCatalogue.Action.SetLocalFlag, Number(6)), Nothing),
            new ScrLineRepair(10, Skip, Always, Open(230), Nothing))
        { Added = [new(11, Always, Skip, Nothing), new(12, Clause(ScrCatalogue.Condition.LocalFlag, Number(6)), Goto(10), Goto(2))] },
        // Bates's raise takes the flag of his death off. As installed it resets the count of the Pit fights, which has the flag's number.
        new(RaisedBates, 4, rules => rules.RaiseScriptsMisplaced,
            new ScrLineRepair(2, ResetPitFights, Always, SetFlag(BatesDead, 0), Nothing)),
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
            && Same(ScrClauseSide.OnTrue, line.Installed, stored.OnTrue) && (line.InstalledCondition is null || Same(ScrClauseSide.OnFalse, line.InstalledOnFalse ?? Nothing, stored.OnFalse)));

    // An operand no type reads holds what the editor left there, and so does the value of an object operand.
    internal static bool Same(ScrClauseSide side, ScrClause installed, ScrClause stored)
    {
        if (installed.Type != stored.Type) return false;
        var roles = ScrCatalogue.Signature(side, installed.Type);
        for (var i = 0; i < (roles?.Count ?? 0); i++)
            if (roles![i] != ScrOperandRole.Unused && (installed.Kind(i) != stored.Kind(i) || roles[i] == ScrOperandRole.Number && installed.Value(i) != stored.Value(i))) return false;
        return true;
    }

    internal static ScrClause Always => Clause(ScrCatalogue.Condition.True);
    private static ScrClause Skip => Clause(ScrCatalogue.Action.ReturnSkipDefault);
    private static ScrClause Nothing => Clause(ScrCatalogue.Action.DoNothing);
    private static ScrClause IsSet(int flag) => Clause(ScrCatalogue.Condition.Equal, (ScrValueKind.GlobalFlag, flag), (ScrValueKind.Number, 1));
    private static ScrClause SetFlag(int flag, int value) => Clause(ScrCatalogue.Action.Assign, (ScrValueKind.GlobalFlag, flag), Number(value));
    /// <summary>The attachee gets the dialog script.</summary>
    internal static ScrClause SetDialog(int script) => Clause(ScrCatalogue.Action.ChangeScript, Attachee, (ScrValueKind.Number, ScrPoint.Dialog), (ScrValueKind.Number, script));
    private static ScrClause ChangeThis(int script) => Clause(ScrCatalogue.Action.ChangeThisScript, Number(script));
    /// <summary>The hero gets the line of thanks of the attachee's own dialog script.</summary>
    private static ScrClause CallThanks => Clause(ScrCatalogue.Action.CallScriptEx, Attachee, Number(ScrPoint.Dialog), Number(9), Hero);
    internal static ScrClause ResetPitFights => Clause(ScrCatalogue.Action.Assign, (ScrValueKind.GlobalVariable, BatesDead), Number(0));
    /// <summary>The attachee says the line of its dialog over its head.</summary>
    internal static ScrClause Say(int line) => Clause(ScrCatalogue.Action.FloatLine, (ScrValueKind.Number, line), Attachee);

    internal static ScrClause Goto(int line) => Clause(ScrCatalogue.Action.Goto, Number(line));
    /// <summary>The attachee's dialog window opens at the node.</summary>
    internal static ScrClause Open(int node) => Clause(ScrCatalogue.Action.Dialog, Number(node));
    internal static ScrClause IsDead => Clause(ScrCatalogue.Condition.IsDead, Attachee);
    private static ScrClause IsAsked => Clause(ScrCatalogue.Condition.LocalFlag, Number(Asked));
    private static ScrClause Follows => Clause(ScrCatalogue.Condition.FollowingPc, Attachee, Hero);

    private static (ScrValueKind Kind, int Value) Number(int value) => (ScrValueKind.Number, value);
    private static (ScrValueKind Kind, int Value) Attachee => (Focus(ScrFocusKind.Attachee), 0);
    private static (ScrValueKind Kind, int Value) Triggerer => (Focus(ScrFocusKind.Triggerer), 0);
    private static (ScrValueKind Kind, int Value) Hero => (Focus(ScrFocusKind.Player), 0);
    private static ScrValueKind Focus(ScrFocusKind kind) => (ScrValueKind)(byte)kind;

    private static ScrClause Clause(int type, params (ScrValueKind Kind, int Value)[] operands)
    {
        var kinds = new byte[ScrClause.Operands]; var values = new int[ScrClause.Operands];
        for (var i = 0; i < operands.Length; i++) (kinds[i], values[i]) = ((byte)operands[i].Kind, operands[i].Value);
        return new(type, kinds, values);
    }
}
