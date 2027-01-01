using Arcanum.Data.Characters;
using Arcanum.Data.Lighting;

namespace Arcanum.Data.Objects;

/// <summary>An installed item that has no behaviour of its own and is given that of another installed item: it takes the scripts, the item flags and the generic flags of <see cref="ActsAs"/>, and where the script it took makes the
/// creature <see cref="ScriptMakes"/> it makes <see cref="Creature"/> instead (prototype file numbers all).</summary>
public sealed record OwnItemRow(int Number, int ActsAs, int ScriptMakes, int Creature);

/// <summary>An item of our own, made from the installed item <see cref="Model"/> as the map data make one of theirs: it has its own name, description and pictures, is identified and of the complexity given. It has no worth, so no merchant pays for it.</summary>
public sealed record OwnNamedItemRow(int Number, int Model, int Name, int Description, int Complexity, long GroundArt, long InventoryArt, long WornArt);

/// <summary>A creature of our own: the installed creature <see cref="Model"/> under the number <see cref="Number"/>, shown with the description of the item <see cref="NamedAs"/>. <see cref="DeathCharge"/> is the item that goes off on its tile
/// when it dies, as one the hero threw there, and <see cref="Spent"/> the creature it is from then on (both null: its death is an ordinary one).</summary>
public sealed record OwnCreatureRow(int Number, int Model, int NamedAs, int? DeathCharge = null, int? Spent = null)
{
    /// <summary>The installed following creature that says how this one behaves: its internal name, scripts, AI values and Speed; null: all of them are the model's.</summary>
    public int? FollowsAs { get; init; }

    /// <summary>The installed item whose worn light the creature gives off, as a critter's saved light; null: the light of the model.</summary>
    public int? LitBy { get; init; }

    /// <summary>It never fights and never runs away: NPC flag NO_ATTACK and critter flag NO_FLEE.</summary>
    public bool NeverFights { get; init; }
}

/// <summary>
/// The table of our own prototypes: what the game adds to the installed ones, each row derived from installed prototypes when it is read (docs/formats/own-prototypes.md). It holds numbers only and reads no file of its own; the rows of a
/// mod would go here. A row is applied where a prototype record is read (<see cref="PrototypeRecords"/>), so the throw, the art, the AI, the name and the save treat it as any prototype and no rule tests a number.
/// The player's data goes first: a number of our range that an installed file holds stays that file's (<see cref="Clashes"/>), and an item that has a script of its own keeps it; what depends on the row is then not there.
/// </summary>
public static class OwnPrototypes
{
    /// <summary>The numbers of our own creatures and named items (the highest thousand but nine of the six-digit numbers, where no installed file is).</summary>
    public const int FirstNumber = 990_000, LastNumber = 990_999;

    /// <summary>The Explosive Decoy: the item schematic 5060 makes, the creature it becomes where it lands and that creature after its blast.</summary>
    public const int ExplosiveDecoyItem = 15191, ExplosiveDecoy = 990_191, ExplosiveDecoySpent = 990_192;

    /// <summary>The Illuminated Decoy: the item schematic 5050 makes and the lit creature that follows the hero.</summary>
    public const int IlluminatedDecoyItem = 15190, IlluminatedDecoy = 990_193;

    /// <summary>The medallion a master in Tulla gives again for a lost one, by college: the first number, the others follow.</summary>
    public const int FirstMedallion = 990_100;

    private const int ClockworkDecoyItem = 15136, ClockworkDecoy = 27411, ExplosiveGrenade = 15152, MechanizedArachnidItem = 15086, MechanizedArachnid = 28480, ElectricLight = 15090;

    public static IReadOnlyList<OwnItemRow> Items { get; } = Array.AsReadOnly<OwnItemRow>(
    [
        new(ExplosiveDecoyItem, ClockworkDecoyItem, ClockworkDecoy, ExplosiveDecoy),
        new(IlluminatedDecoyItem, MechanizedArachnidItem, MechanizedArachnid, IlluminatedDecoy),
    ]);

    public static IReadOnlyList<OwnCreatureRow> Creatures { get; } = Array.AsReadOnly<OwnCreatureRow>(
    [
        new(ExplosiveDecoy, ClockworkDecoy, ExplosiveDecoyItem, ExplosiveGrenade, ExplosiveDecoySpent),
        new(ExplosiveDecoySpent, ClockworkDecoy, ExplosiveDecoyItem),
        new(IlluminatedDecoy, ClockworkDecoy, IlluminatedDecoyItem) { FollowsAs = MechanizedArachnid, LitBy = ElectricLight, NeverFights = true },
    ]);

    // The place of each college's medallion in the order of the pictures.
    private static ReadOnlySpan<byte> MedallionPictures => [0, 1, 15, 2, 3, 14, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13];

    /// <summary>The medallions of the sixteen colleges, as the installed ones in the Tulla interior are made.</summary>
    public static IReadOnlyList<OwnNamedItemRow> NamedItems { get; } = Array.AsReadOnly(Enumerable.Range(0, Fixes.MasteryTestFix.Colleges).Select(college =>
    {
        const long First = 1611370498, Step = 0x20000, Use = 0x1000;
        var picture = First + MedallionPictures[college] * Step;
        return new OwnNamedItemRow(FirstMedallion + college, 8075, Fixes.MasteryTestFix.FirstMedallion + college, 30567 + college, 50, picture - Use, picture, picture + Use);
    }).ToArray());

    private static readonly Dictionary<int, OwnNamedItemRow> NamedByNumber = NamedItems.ToDictionary(row => row.Number);
    private static readonly Dictionary<int, OwnItemRow> ItemByNumber = Items.ToDictionary(row => row.Number);
    private static readonly Dictionary<int, OwnCreatureRow> CreatureByNumber = Creatures.ToDictionary(row => row.Number);

    /// <summary>The numbers of the table an installed prototype file holds, ascending: that file is read and our row is not there.</summary>
    public static IReadOnlyList<int> Clashes(Func<int, PrototypeFile> lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        return Array.AsReadOnly(Creatures.Select(row => row.Number).Concat(NamedItems.Select(row => row.Number)).Where(number => !Free(lookup, number)).Order().ToArray());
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

    /// <summary>The item a creature of prototype file <paramref name="creature"/> becomes when its talk script names <paramref name="item"/> (prototype file numbers): the way back of <see cref="Made"/>, the row's own item for a creature of ours
    /// where the script names the item ours acts as, else the one the script names.</summary>
    public static int TakenBack(Func<int, PrototypeFile> lookup, int creature, int item)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        return Creature(lookup, creature) is not null && Items.FirstOrDefault(row => row.Creature == creature && row.ActsAs == item) is { } row && Made(lookup, row.Number, row.ScriptMakes) == creature
            ? row.Number : item;
    }

    // What PrototypeRecords.Read answers for a number of the table; null when the row does not apply and the installed file (or its absence) stands.
    internal static ObjectWireRecord? Read(Func<int, PrototypeFile> lookup, int number)
    {
        if (ItemByNumber.TryGetValue(number, out var item))
            return PrototypeRecords.ReadFile(lookup, number, out var file) == PrototypeFileStatus.Found ? Derived(lookup, item, file!) : null;
        if (NamedByNumber.TryGetValue(number, out var named)) return Free(lookup, number) ? Derived(lookup, named) : null;
        return Creature(lookup, number) is { } creature ? Derived(lookup, creature) : null;
    }

    private static bool Free(Func<int, PrototypeFile> lookup, int number) => lookup(number) is null or { Status: PrototypeFileStatus.Missing };

    private const int NameSlot = 21, DescriptionSlot = 22, ScriptsSlot = 31, ItemFlagsSlot = 36, UnknownDescriptionSlot = 58, GenericFlagsSlot = 59;
    private const int CurrentArtSlot = 0, ArtSlot = 23, WorthSlot = 40, InventoryArtSlot = 42, UseArtSlot = 44, ComplexitySlot = 45, ItemUnknownDescriptionSlot = 47, WornArtSlot = 60;
    private const long Identified = 1;
    private const int CritterFlagsSlot = 36, StatsSlot = 38, SpeedStat = 17, NpcFlagsSlot = 69, AiDataSlot = 71;
    private const long NoFlee = 0x8000000, NoAttack = 0x20000000;

    private static ObjectWireRecord? Derived(Func<int, PrototypeFile> lookup, OwnItemRow row, ObjectWireRecord file)
    {
        // An item with a script (a patched installation) keeps its own; without our creature the item would make nothing.
        if (file.Fields.TryGetValue(ScriptsSlot, out var scripts) && scripts.Elements.Count > 0) return null;
        if (Creature(lookup, row.Creature) is not { } creature || Derived(lookup, creature) is null) return null;
        if (PrototypeRecords.ReadFile(lookup, row.ActsAs, out var model) != PrototypeFileStatus.Found || model!.Type != file.Type) return null;
        return file with { Fields = With(file.Fields, new[] { ScriptsSlot, ItemFlagsSlot, GenericFlagsSlot }.Where(model.Fields.ContainsKey).Select(slot => (slot, model.Fields[slot]))) };
    }

    private static ObjectWireRecord? Derived(Func<int, PrototypeFile> lookup, OwnNamedItemRow row)
    {
        if (PrototypeRecords.ReadFile(lookup, row.Model, out var model) != PrototypeFileStatus.Found) return null;
        return model! with { Own = model.Own with { Number = row.Number }, Fields = With(model.Fields, new (int, long)[]
        {
            (NameSlot, row.Name), (DescriptionSlot, row.Description), (ItemUnknownDescriptionSlot, row.Description), (ItemFlagsSlot, (model.Fields.GetValueOrDefault(ItemFlagsSlot)?.Number ?? 0) | Identified),
            (WorthSlot, 0), (ComplexitySlot, row.Complexity), (CurrentArtSlot, row.GroundArt), (ArtSlot, row.GroundArt), (InventoryArtSlot, row.InventoryArt), (UseArtSlot, row.InventoryArt), (WornArtSlot, row.WornArt),
        }.Select(field => (field.Item1, Number(field.Item2)))) };
    }

    private static ObjectWireRecord? Derived(Func<int, PrototypeFile> lookup, OwnCreatureRow row)
    {
        if (row.Spent is { } spent && !Free(lookup, spent)) return null;
        if (PrototypeRecords.ReadFile(lookup, row.Model, out var model) != PrototypeFileStatus.Found || PrototypeRecords.ReadFile(lookup, row.NamedAs, out var named) != PrototypeFileStatus.Found
            || !named!.Fields.TryGetValue(DescriptionSlot, out var description)) return null;
        var changed = new List<(int, ObjectWireValue)> { (DescriptionSlot, description), (UnknownDescriptionSlot, description) };
        if (row.FollowsAs is { } follower && !AddFollower(lookup, follower, model!, changed)) return null;
        if (row.LitBy is { } lamp && !AddLight(lookup, lamp, changed)) return null;
        if (row.NeverFights)
            foreach (var (slot, flag) in new[] { (CritterFlagsSlot, NoFlee), (NpcFlagsSlot, NoAttack) }) changed.Add((slot, Number((model!.Fields.GetValueOrDefault(slot)?.Number ?? 0) | flag)));
        return model! with { Own = model!.Own with { Number = row.Number }, Fields = With(model.Fields, changed) };
    }

    private static ObjectWireValue Number(long value) => new(ObjectWirePresence.Value, value, []);

    private static bool AddFollower(Func<int, PrototypeFile> lookup, int number, ObjectWireRecord model, List<(int, ObjectWireValue)> changed)
    {
        if (PrototypeRecords.ReadFile(lookup, number, out var follower) != PrototypeFileStatus.Found || follower!.Type != model.Type) return false;
        if (!model.Fields.TryGetValue(StatsSlot, out var stats) || !follower.Fields.TryGetValue(StatsSlot, out var its) || its.Elements.FirstOrDefault(stat => stat.Key == SpeedStat) is not { } speed) return false;
        foreach (var slot in new[] { NameSlot, ScriptsSlot, AiDataSlot })
            if (follower.Fields.TryGetValue(slot, out var value)) changed.Add((slot, value)); else return false;
        changed.Add((StatsSlot, stats with { Elements = [.. stats.Elements.Where(stat => stat.Key != SpeedStat).Append(speed).OrderBy(stat => stat.Key)] }));
        return true;
    }

    // The light a wearer of the lamp gives off at full power (0x467E80), as the original saves it in a critter's own light fields; false for an item without a light.
    private static bool AddLight(Func<int, PrototypeFile> lookup, int number, List<(int, ObjectWireValue)> changed)
    {
        if (PrototypeRecords.ReadFile(lookup, number, out var lamp) != PrototypeFileStatus.Found) return false;
        var flags = (lamp!.Fields.GetValueOrDefault(ItemFlagsSlot)?.Number ?? 0) >> 9 & 0xF;
        var size = (flags & 8) != 0 ? CarriedLightSize.ExtraLarge : (flags & 4) != 0 ? CarriedLightSize.Large : (flags & 2) != 0 ? CarriedLightSize.Medium : (flags & 1) != 0 ? CarriedLightSize.Small : CarriedLightSize.None;
        if (size == CarriedLightSize.None) return false;
        var color = CarriedLightRules.Color(size);
        changed.AddRange([(ObjectLightReader.FlagsSlot, Number(0)), (ObjectLightReader.ArtSlot, Number(CarriedLightRules.ArtId)), (ObjectLightReader.ColorSlot, Number((long)color.R << 16 | (long)color.G << 8 | color.B))]);
        return true;
    }

    private static Dictionary<int, ObjectWireValue> With(IReadOnlyDictionary<int, ObjectWireValue> fields, IEnumerable<(int Slot, ObjectWireValue Value)> changed)
    {
        var own = new Dictionary<int, ObjectWireValue>(fields);
        foreach (var (slot, value) in changed) own[slot] = value;
        return own;
    }
}
