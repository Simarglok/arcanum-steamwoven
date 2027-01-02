using System.Globalization;
using Arcanum.Simulation.Equipment;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>The names of the pictures of things that are not those of the bag: a thing as it looks when it is worn, the shape of what an empty place of the body takes, and the signs of money and ammunition.</summary>
public static class PadThingNames
{
    private const string OfWorn = "worn:", OfPlace = "place:", OfSum = "sum:";

    public static string Worn(string item) => OfWorn + item;
    public static string Place(EquipmentSlot slot) => OfPlace + ((int)slot).ToString(CultureInfo.InvariantCulture);
    /// <param name="ammo">The kind of ammunition; null: gold.</param>
    public static string Sum(int? ammo) => OfSum + (ammo ?? -1).ToString(CultureInfo.InvariantCulture);

    /// <summary>The thing that is shown as worn; null for another picture.</summary>
    public static string? WornOf(string picture) => After(picture, OfWorn);
    /// <summary>The place whose shape it is, as its picture in the window of the original.</summary>
    public static int? PlaceOf(string picture) => After(picture, OfPlace) is { } slot && int.TryParse(slot, NumberStyles.None, CultureInfo.InvariantCulture, out var at) && AreaInventoryArtLayout.Covers.TryGetValue((EquipmentSlot)at, out var art) ? art : null;
    /// <summary>The ammunition whose sign it is, −1 for gold; null for another picture.</summary>
    public static int? SumOf(string picture) => After(picture, OfSum) is { } sum && int.TryParse(sum, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ammo) ? ammo : null;

    private static string? After(string picture, string kind)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return picture.StartsWith(kind, StringComparison.Ordinal) ? picture[kind.Length..] : null;
    }
}
