using System.Globalization;
using Arcanum.Data.Area;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadFaces"/> asks of the client.</summary>
internal interface IViewerPadFacesPort
{
    /// <summary>The portrait the game shows of the hero or of a companion; null for everybody else and where there is none.</summary>
    Texture2D? PortraitOf(SessionCombatant who);
    /// <summary>A portrait by its number.</summary>
    Texture2D? Portrait(int number);
    /// <summary>He goes with the hero: the HUD shows his frame, so the order hides nothing of him.</summary>
    bool Accompanies(SessionCombatant who);
    /// <summary>The creature as it stands, always turned the same way; null where its body has no such frame or the map is not ready.</summary>
    BodyFigure? StandingOf(SessionCombatant who);
    /// <summary>The object on the map somebody in the round is; null while nothing is known of it.</summary>
    AreaObjectKey? KeyOf(SessionCombatant who);
}

/// <summary>
/// The pictures of those who have a turn: the portrait of the hero and of a companion, else one made from the creature's own sprite (<see cref="PadFaces"/>). Each is made once in a fight, at the pixels it is drawn at, and again
/// when the window or the theme changed.
/// </summary>
internal sealed class ViewerPadFaces(IViewerPadFacesPort client, ViewerPadWorld world)
{
    private const string Hero = "hero", Npc = "npc ", Number = "portrait ";
    // A portrait or a body may be read later, so one without a picture is looked for again after so many seconds.
    private const double LookAgain = .5;

    private sealed class Made { public Texture2D? Texture; public int Pixels; public bool Portrait; public string Theme = ""; public double At = double.NegativeInfinity; }

    private readonly Dictionary<string, Made> _made = new(StringComparer.Ordinal);
    private double _now, _scale = 1;

    internal static string NameOf(SessionCombatant who) => PadFaces.Of(who.IsHero ? Hero : Npc + who.Entity);

    /// <summary>The picture of nobody in the game yet: the portrait with this number.</summary>
    internal static string NameOf(int portrait) => PadFaces.Of(Number + portrait.ToString(CultureInfo.InvariantCulture));

    // To the left and a little to the player: the head of a man and the whole of a beast are best told from there.
    private const int Turned = 5;

    /// <summary>The first frame of a body that stands.</summary>
    internal static BodyFigure? Standing(AreaBodyArt? art)
    {
        try { return art?.Pose(Turned, 0) is { Frame: var frame } pose ? BodyFigure.Of(frame, new(0, 0, frame.Width, frame.Height), pose.FlipX) : null; }
        catch (Exception error) when (error is Arcanum.Data.ArtException or ArgumentException) { return null; }
    }

    /// <summary>A fight begins, before any picture of it is drawn.</summary>
    public void Clear() => _made.Clear();

    /// <summary>Once a frame.</summary>
    /// <param name="scale">The pixels of the screen for one unit.</param>
    public void Step(double now, double scale) => (_now, _scale) = (now, scale);

    /// <summary>The picture of a name of this class; null while there is none, and for every other name.</summary>
    public Texture2D? Picture(string name)
    {
        if (PadFaces.Read(name) is not { } asked) return null;
        if (!_made.TryGetValue(name, out var made)) _made[name] = made = new();
        var (pixels, theme) = (Math.Max(1, (int)Math.Round(asked.Units * _scale)), PadKitFiles.Theme);
        var same = made.Pixels == pixels && made.Theme == theme;
        if (same && (made.Portrait || Math.Abs(_now - made.At) < LookAgain)) return made.Texture;
        (made.At, made.Pixels, made.Theme) = (_now, pixels, theme);
        if (asked.Who.StartsWith(Number, StringComparison.Ordinal))
        {
            made.Texture = client.Portrait(int.Parse(asked.Who.AsSpan(Number.Length), CultureInfo.InvariantCulture));
            made.Portrait = made.Texture is not null;
            return made.Texture;
        }
        var who = asked.Who == Hero ? SessionCombatant.Hero : SessionCombatant.Critter(asked.Who[Npc.Length..]);
        if (client.PortraitOf(who) is { } portrait) { (made.Texture, made.Portrait) = (portrait, true); return portrait; }
        if (same && made.Texture is not null) return made.Texture;
        if ((client.StandingOf(who) ?? ((who.IsHero ? TerrainCanvas.ActorSentinel : client.KeyOf(who)) is { } body ? world.FigureOf(body) : null)) is { } figure
            && PadFaces.Paint(figure.Rgba, figure.Width, figure.Height, pixels, theme) is { } painted)
        {
            using HeldImage image = Image.CreateFromData(pixels, pixels, false, Image.Format.Rgba8, painted);
            made.Texture = ImageTexture.CreateFromImage(image);
        }
        return made.Texture;
    }
}
