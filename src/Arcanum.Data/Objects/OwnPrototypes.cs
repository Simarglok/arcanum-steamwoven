using Arcanum.Data.Characters;

namespace Arcanum.Data.Objects;

/// <summary>An installed item that has no behaviour of its own and is given that of another installed item: it takes the scripts, the item flags and the generic flags of <see cref="ActsAs"/>, and where the script it took makes the
/// creature <see cref="ScriptMakes"/> it makes <see cref="Creature"/> instead (prototype file numbers all).</summary>
public sealed record OwnItemRow(int Number, int ActsAs, int ScriptMakes, int Creature);

/// <summary>A creature of our own: the installed creature <see cref="Model"/> under the number <see cref="Number"/>, shown with the description of the item <see cref="NamedAs"/>. <see cref="DeathCharge"/> is the item that goes off on its tile
/// when it dies, as one the hero threw there, and <see cref="Spent"/> the creature it is from then on (both null: its death is an ordinary one).</summary>
public sealed record OwnCreatureRow(int Number, int Model, int NamedAs, int? DeathCharge = null, int? Spent = null);

/// <summary>
/// The table of our own prototypes: what the game adds to the installed ones, each row derived from installed prototypes when it is read (docs/formats/own-prototypes.md). It holds numbers only and reads no file of its own; the rows of a
/// mod would go here. A row is applied where a prototype record is read (<see cref="PrototypeRecords"/>), so the throw, the art, the AI, the name and the save treat it as any prototype and no rule tests a number.
/// The player's data goes first: a number of our range that an installed file holds stays that file's (<see cref="Clashes"/>), and an item that has a script of its own keeps it; what depends on the row is then not there.
/// </summary>
public static class OwnPrototypes
{
    /// <summary>The numbers of our own creatures (the highest thousand but nine of the six-digit numbers, where no installed file is).</summary>
    public const int FirstNumber = 990_000, LastNumber = 990_999;

    /// <summary>The Explosive Decoy: the item schematic 5060 makes, the creature it becomes where it lands and that creature after its blast.</summary>
    public const int ExplosiveDecoyItem = 15191, ExplosiveDecoy = 990_191, ExplosiveDecoySpent = 990_192;

    private const int ClockworkDecoyItem = 15136, ClockworkDecoy = 27411, ExplosiveGrenade = 15152;

    public static IReadOnlyList<OwnItemRow> Items { get; } = Array.AsReadOnly<OwnItemRow>([new(ExplosiveDecoyItem, ClockworkDecoyItem, ClockworkDecoy, ExplosiveDecoy)]);

    public static IReadOnlyList<OwnCreatureRow> Creatures { get; } = Array.AsReadOnly<OwnCreatureRow>(
    [
        new(ExplosiveDecoy, ClockworkDecoy, ExplosiveDecoyItem, ExplosiveGrenade, ExplosiveDecoySpent),
        new(ExplosiveDecoySpent, ClockworkDecoy, ExplosiveDecoyItem),
    ]);

    private static readonly Dictionary<int, OwnItemRow> ItemByNumber = Items.ToDictionary(row => row.Number);
    private static readonly Dictionary<int, OwnCreatureRow> CreatureByNumber = Creatures.ToDictionary(row => row.Number);

    /// <summary>The numbers of the table an installed prototype file holds, ascending: that file is read and our row is not there.</summary>
    public static IReadOnlyList<int> Clashes(Func<int, PrototypeFile> lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        return Array.AsReadOnly(Creatures.Select(row => row.Number).Where(number => !Free(lookup, number)).Order().ToArray());
    }

    /// <summary>The creature row of <paramref name="prototype"/> when it is ours in this data; null for any other prototype and for a number an installed file holds.</summary>
    public static OwnCreatureRow? Creature(Func<int, PrototypeFile> lookup, int prototype)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        return CreatureByNumber.TryGetValue(prototype, out var row) && Free(lookup, prototype) ? row : null;
    }

    /// <summary>The creature the script of item <paramref name="item"/> makes when it names <paramref name="creature"/> (prototype file numbers): the row's own for an item that took the script from the table, else the one the script names.</summary>
    public static int Made(Func<int, PrototypeFile> lookup, int item, int creature)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        return ItemByNumber.TryGetValue(item, out var row) && row.ScriptMakes == creature && PrototypeRecords.ReadFile(lookup, item, out var file) == PrototypeFileStatus.Found && Derived(lookup, row, file!) is not null
            ? row.Creature : creature;
    }

    // What PrototypeRecords.Read answers for a number of the table; null when the row does not apply and the installed file (or its absence) stands.
    internal static ObjectWireRecord? Read(Func<int, PrototypeFile> lookup, int number)
    {
        if (ItemByNumber.TryGetValue(number, out var item))
            return PrototypeRecords.ReadFile(lookup, number, out var file) == PrototypeFileStatus.Found ? Derived(lookup, item, file!) : null;
        return Creature(lookup, number) is { } creature ? Derived(lookup, creature) : null;
    }

    private static bool Free(Func<int, PrototypeFile> lookup, int number) => lookup(number) is null or { Status: PrototypeFileStatus.Missing };

    private const int DescriptionSlot = 22, ScriptsSlot = 31, ItemFlagsSlot = 36, UnknownDescriptionSlot = 58, GenericFlagsSlot = 59;

    private static ObjectWireRecord? Derived(Func<int, PrototypeFile> lookup, OwnItemRow row, ObjectWireRecord file)
    {
        // An item with a script (a patched installation) keeps its own; without our creature the item would make nothing.
        if (file.Fields.TryGetValue(ScriptsSlot, out var scripts) && scripts.Elements.Count > 0) return null;
        if (Creature(lookup, row.Creature) is not { } creature || Derived(lookup, creature) is null) return null;
        if (PrototypeRecords.ReadFile(lookup, row.ActsAs, out var model) != PrototypeFileStatus.Found || model!.Type != file.Type) return null;
        return file with { Fields = With(file.Fields, new[] { ScriptsSlot, ItemFlagsSlot, GenericFlagsSlot }.Where(model.Fields.ContainsKey).Select(slot => (slot, model.Fields[slot]))) };
    }

    private static ObjectWireRecord? Derived(Func<int, PrototypeFile> lookup, OwnCreatureRow row)
    {
        if (row.Spent is { } spent && !Free(lookup, spent)) return null;
        if (PrototypeRecords.ReadFile(lookup, row.Model, out var model) != PrototypeFileStatus.Found || PrototypeRecords.ReadFile(lookup, row.NamedAs, out var named) != PrototypeFileStatus.Found
            || !named!.Fields.TryGetValue(DescriptionSlot, out var description)) return null;
        return model! with { Own = model!.Own with { Number = row.Number }, Fields = With(model.Fields, [(DescriptionSlot, description), (UnknownDescriptionSlot, description)]) };
    }

    private static Dictionary<int, ObjectWireValue> With(IReadOnlyDictionary<int, ObjectWireValue> fields, IEnumerable<(int Slot, ObjectWireValue Value)> changed)
    {
        var own = new Dictionary<int, ObjectWireValue>(fields);
        foreach (var (slot, value) in changed) own[slot] = value;
        return own;
    }
}
