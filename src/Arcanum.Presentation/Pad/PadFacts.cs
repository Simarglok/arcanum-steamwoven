namespace Arcanum.Presentation.Pad;

/// <summary>A row of a panel that tells one fact: the quiet name at the left, the heavy value at the right, a thin line under both.</summary>
internal static class PadFacts
{
    /// <summary>The role of a value: heavy and in the ink of a heading.</summary>
    public const string Value = "heading";

    /// <summary>The row; its value is the element <paramref name="id"/>. It is as high as a line of the text and 2 more.</summary>
    /// <param name="ink">The colour of the value where it tells something.</param>
    public static IEnumerable<PadElement> Row(string id, string name, string value, double x, double y, double width, double size, PadColour? ink = null)
    {
        var box = new PadBox(x, y, width, size * PadPicture.LinePitch + 2);
        yield return new(id + " name", PadElementKind.Label, box, name, size) { Ink = PadPicture.Dim };
        yield return new(id, PadElementKind.Label, box, string.Empty, size) { Detail = value, Strong = true, Ink = ink, Role = ink is null ? Value : null };
        yield return new(id + " rule", PadElementKind.Panel, new(x, box.Bottom - 2, width, 6)) { Role = "rule" };
    }
}
