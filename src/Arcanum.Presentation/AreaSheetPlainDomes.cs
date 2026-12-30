namespace Arcanum.Presentation;

/// <summary>
/// ARC-UI-5500 (ledger CHW24): the eight plain domes (brass ring, olive dome, no sign) the original's skills page art 29 paints where the + and − of the four rows stand. The read-only sheet of an NPC has no + and −, so the original shows
/// them there; the kit's page sheet (<c>sheet.skills_window</c>) holds black sockets instead. The viewer cuts the domes out of the page's own art and puts each on its socket: no picture of its own in the kit. Everything is in the page's units
/// (235 x 325, the page's top left = 0, 0). Godot-free.
/// </summary>
public static class AreaSheetPlainDomes
{
    public const int PageWidth = 235, PageHeight = 325;

    /// <summary>The radius of the cut round a dome's centre: the brass ring's outer edge (15.1 to 15.6 units on the HD pack's page) at the socket's place; the socket's black disc (14.4) is covered whole.</summary>
    public const float CutRadius = 15.5f;

    /// <summary>One dome to draw: a square of <see cref="Size"/> units at (<see cref="X"/>, <see cref="Y"/>), taken from the page's art at (<see cref="SourceX"/>, <see cref="SourceY"/>) and cut to the circle <see cref="Cut"/> (the page art's units).</summary>
    public readonly record struct Dome(float X, float Y, float SourceX, float SourceY, float Size, AreaKitRoundParts.Part Cut);

    // The sockets' centres of the page master in row 0, − and + (tools/steamwoven_ui/sheet/sheet_backdrop.py, SKILL_DISC_X; the domes' centres of the original's art); the rows are 66 units apart.
    private static readonly (float X, float Y)[] Sockets = [(31.99f, 98.35f), (205.75f, 98.57f)];
    private const int Rows = 4, RowStep = 66;

    // The centres of the domes in the HD pack's redraw of the page, row by row, − and +: an ellipse fitted to the dark groove between dome and ring (residual 0.03 to 0.05 unit). The redraw's domes stand up to 0.9 unit off the original's.
    private static readonly (float X, float Y)[] Redrawn =
    [
        (32.41f, 99.10f), (205.43f, 99.12f),
        (32.38f, 165.13f), (205.54f, 165.12f),
        (32.39f, 231.08f), (205.49f, 231.04f),
        (32.42f, 296.78f), (205.55f, 296.76f),
    ];

    /// <summary>The centre of the socket of row <paramref name="row"/>'s − or +.</summary>
    public static (float X, float Y) Socket(int row, bool plus) => (Sockets[plus ? 1 : 0].X, Sockets[plus ? 1 : 0].Y + RowStep * row);

    /// <summary>The eight domes, row by row, − before +: from the HD pack's redraw of the page (<paramref name="redrawn"/>) or from the original's own art, whose domes stand on the sockets.</summary>
    public static IReadOnlyList<Dome> Of(bool redrawn)
    {
        const float half = CutRadius + 0.5f; // the cut's soft edge lies inside the square
        var domes = new Dome[2 * Rows];
        for (var i = 0; i < domes.Length; i++)
        {
            var socket = Socket(i / 2, plus: i % 2 == 1);
            var from = redrawn ? Redrawn[i] : socket;
            domes[i] = new(socket.X - half, socket.Y - half, from.X - half, from.Y - half, 2 * half,
                new(PageWidth, PageHeight, from.X, from.Y, CutRadius - AreaKitRoundParts.Trim, Shadowless: true));
        }
        return domes;
    }
}
