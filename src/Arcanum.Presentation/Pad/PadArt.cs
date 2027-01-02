using System.Globalization;
using Arcanum.Presentation.Hud;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>The names of the game's own pictures a page draws that are no thing of his: an art of the interface by its number, a thing by its prototype, and the drawing of a schematic on its paper.</summary>
public static class PadArt
{
    private const string Interface = "spell icon ", Paper = "drawing ", Kind = "prototype ";

    /// <summary>The picture of the interface with this number.</summary>
    public static string Of(int art) => Interface + art.ToString(CultureInfo.InvariantCulture);
    /// <summary>The number a name of <see cref="Of"/> stands for; null for the name of something else.</summary>
    public static int? Read(string name) => Number(name, Interface);

    // The pane shows no spell that is technological.
    /// <summary>The square picture of a spell.</summary>
    public static string Spell(int spell) => Of(MagickWeaponPaneRules.SpellIcon(spell, technological: false));
    /// <summary>The round sign of a college and of a craft, as the sheet of the original has them.</summary>
    public static string College(int college) => Of(AreaCharacterSheetSpellsLayout.CollegeArt(college));
    public static string Craft(int craft) => Of(AreaCharacterSheetPagesLayout.DisciplineArtBase + craft);

    /// <summary>The picture in the bag of a thing of this prototype, for one that is not there yet.</summary>
    public static string Prototype(int number) => Kind + number.ToString(CultureInfo.InvariantCulture);
    public static int? ReadPrototype(string name) => Number(name, Kind);

    /// <summary>The drawing of a schematic with its paper and ruling, made for a box of this size in units (<see cref="PadDrawing"/>).</summary>
    public static string Drawing(int art, double width, double height) => string.Create(CultureInfo.InvariantCulture, $"{Paper}{art} {width:0} {height:0}");
    public static (int Art, int Width, int Height)? ReadDrawing(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.StartsWith(Paper, StringComparison.Ordinal) && name[Paper.Length..].Split(' ') is [var art, var width, var height]
            && int.TryParse(art, CultureInfo.InvariantCulture, out var number) && int.TryParse(width, CultureInfo.InvariantCulture, out var wide) && int.TryParse(height, CultureInfo.InvariantCulture, out var high) ? (number, wide, high) : null;
    }

    private static int? Number(string name, string kind) { ArgumentNullException.ThrowIfNull(name); return name.StartsWith(kind, StringComparison.Ordinal) && int.TryParse(name.AsSpan(kind.Length), CultureInfo.InvariantCulture, out var number) ? number : null; }
}
