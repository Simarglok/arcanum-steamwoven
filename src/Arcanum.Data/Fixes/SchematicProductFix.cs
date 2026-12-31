namespace Arcanum.Data.Fixes;

/// <summary>
/// One correction of a product in <c>rules/schematic.mes</c>: while the product line of <paramref name="Schematic"/> names only <paramref name="Installed"/>, the record is read
/// with <paramref name="Corrected"/> instead. The numbers are base numbers (a prototype file's number less 20); a table that names anything else is read as it stands.
/// </summary>
public sealed record SchematicProductFix(string LedgerId, int Schematic, int Installed, int Corrected)
{
    /// <summary>The ledger row of the Medical Arachnid's schematic, one of <see cref="DataFixProfile.BothModesRows"/>.</summary>
    public const string MedicalArachnidRow = "DF8";

    /// <summary>The ledger row of the Illuminated Decoy's schematic, one of <see cref="DataFixProfile.BothModesRows"/>.</summary>
    public const string IlluminatedDecoyRow = "DF9";

    /// <summary>The corrections of the installed table. Each holds in both rule modes, so its row stands in <see cref="DataFixProfile.BothModesRows"/> and the reader asks no profile.
    /// DF8 (owner decision 2026-12-30, ledger R6636-8): schematic 5040 makes 15176, an item without a script that only lies on the ground; 15212 is the one that follows and heals.
    /// DF9 (owner decision 2026-12-30, ledger R6636-9): schematic 5050 makes the same 15176; its own item, the Illuminated Decoy, is 15170.</summary>
    public static IReadOnlyList<SchematicProductFix> Table { get; } = Array.AsReadOnly<SchematicProductFix>(
    [
        new(MedicalArachnidRow, Schematic: 5040, Installed: 15176, Corrected: 15212),
        new(IlluminatedDecoyRow, Schematic: 5050, Installed: 15176, Corrected: 15170),
    ]);

    /// <summary>The product bases of a schematic after the corrections; the same list when none applies.</summary>
    public static IReadOnlyList<int> Apply(int schematic, IReadOnlyList<int> product)
    {
        ArgumentNullException.ThrowIfNull(product);
        var fix = Table.FirstOrDefault(f => f.Schematic == schematic);
        return fix is null || product.Count == 0 || product.Any(b => b != fix.Installed) ? product : Array.AsReadOnly(product.Select(_ => fix.Corrected).ToArray());
    }
}
