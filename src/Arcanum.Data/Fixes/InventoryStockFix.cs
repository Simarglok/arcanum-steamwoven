using Arcanum.Data.Characters;

namespace Arcanum.Data.Fixes;

/// <summary>
/// One line a stock list of <c>rules/InvenSource.mes</c> lacks: while the list <paramref name="Set"/> holds <paramref name="Beside"/> and not <paramref name="Added"/>, it is read with <paramref name="Added"/> at
/// the rate of <paramref name="Beside"/> as its last line. The numbers are base numbers (a prototype file's number less 20). Only a stock made from then on has it; the player's file is not changed.
/// </summary>
public sealed record InventoryStockFix(string LedgerId, int Set, int Beside, int Added)
{
    /// <summary>The ledger row of the Illuminated Decoy's paper, one of <see cref="DataFixProfile.BothModesRows"/>.</summary>
    public const string IlluminatedDecoyPaperRow = "DF10";

    /// <summary>The added lines, in both rule modes. DF10 (owner decision 2026-12-30, ledger R6636-9): the paper of schematic 5050 lies nowhere in the installed game; the inventors (7) and the multi-inventor (115) have it as often as the paper of 5040.</summary>
    public static IReadOnlyList<InventoryStockFix> Table { get; } = Array.AsReadOnly<InventoryStockFix>(
    [
        new(IlluminatedDecoyPaperRow, Set: 7, Beside: 14113, Added: 14114),
        new(IlluminatedDecoyPaperRow, Set: 115, Beside: 14113, Added: 14114),
    ]);

    /// <summary>The lines of a list with what it lacks; the same list when nothing is added (another list, one without the line beside, one that has it, one at its limit, no such prototype).</summary>
    public static IReadOnlyList<InventorySourceEntry> Apply(int set, IReadOnlyList<InventorySourceEntry> lines, Func<int, bool> prototypeExists)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(prototypeExists);
        if (Table.FirstOrDefault(fix => fix.Set == set) is not { } fix || lines.Count >= InventorySourceRules.MaxItems || lines.Any(line => line.BasicPrototype == fix.Added) || !prototypeExists(fix.Added)) return lines;
        foreach (var line in lines)
            if (line.BasicPrototype == fix.Beside) return Array.AsReadOnly<InventorySourceEntry>([.. lines, new(line.Rate, fix.Added)]);
        return lines;
    }
}
