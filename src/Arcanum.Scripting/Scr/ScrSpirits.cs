using Arcanum.Data.Scripts;
using static Arcanum.Scripting.Scr.ScrRepairs;

namespace Arcanum.Scripting.Scr;

/// <summary>One installed dialog script with words for its dead speaker and no death speech flag: its count of lines and the lines that lead to those words. Another copy (a patch, a mod) has only the flag of its own file.</summary>
internal sealed record ScrSpirit(int Script, int Count, params (int Line, ScrClause Condition, ScrClause Action)[] Words);

/// <summary>
/// Who may speak when dead (0x4449B0: the death speech flag of the dialog script's file). Where <see cref="ScrRuleProfile.SpiritWordsUnheard"/> is off, the scripts named here count as having the flag (docs/formats/data-fixes.md, "Scripts").
/// They count so in a talk with the spirit only: a script that calls a line of such a script on the dead one is still refused, else he could say the thanks for a raise or give the living dialog back.
/// </summary>
internal static class ScrSpirits
{
    /// <summary>The 13 companions with a script for their raise, all of one pattern; then Dr. Tristan Fenwick and Elder Joachim, whose script <see cref="ScrRepairs"/> corrects as well.</summary>
    internal static IReadOnlyList<ScrSpirit> Installed { get; } =
    [
        .. new[] { 1839, 1855, 1858, 1874, 1886, 2265, 2275, 2277, 2835, 2871, 2872, 2887, 3095 }.Select(script => new ScrSpirit(script, 12, (0, IsDead, Goto(7)), (7, Always, Say(16)))),
        new(1072, 4, (0, IsDead, Open(178))),
        new(1863, 40, (32, IsDead, Goto(35)), (36, Always, Open(60))),
    ];

    private static readonly Dictionary<int, ScrSpirit> ByScript = Installed.ToDictionary(spirit => spirit.Script);

    /// <summary>Whether a dead NPC with the dialog script <paramref name="number"/> says its words under <paramref name="rules"/>.</summary>
    internal static bool Speaks(int number, ScrProgram program, ScrRuleProfile rules) => (program.FileFlags & ScrCatalogue.FileFlag.DeathSpeech) != 0
        || !rules.SpiritWordsUnheard && ByScript.TryGetValue(number, out var spirit) && Fits(spirit, program);

    /// <summary>Whether <paramref name="program"/> is the script <paramref name="spirit"/> was written for.</summary>
    internal static bool Fits(ScrSpirit spirit, ScrProgram program) => program.Count == spirit.Count &&
        spirit.Words.All(word => program.Lines[word.Line] is var stored && Same(ScrClauseSide.Condition, word.Condition, stored.Condition) && Same(ScrClauseSide.OnTrue, word.Action, stored.OnTrue));
}
