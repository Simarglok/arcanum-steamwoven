using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The bodies the marks of a fight are drawn at: those of the running game, or of a scene made by hand.</summary>
internal interface IPadFightScene
{
    /// <summary>The body that is drawn now of who the picture names; null while none is.</summary>
    PadFightBody? Body(string name);
    /// <summary>The bodies that are drawn after this one and reach into the box.</summary>
    IReadOnlyList<PadFightBody> Before(PadFightBody body, Rect2 box);
    /// <summary>Something that does not move stands close at its left, where a second shadow would fall.</summary>
    bool Crowded(PadFightBody body);
    /// <summary>Puts the nodes to their bodies in the order of drawing.</summary>
    void Place(PadFightBodies marks);
}

/// <summary>
/// The nodes of the marks that lie among the bodies. What changes a body comes right after it, so whatever stands before it covers that too; the darkness lies under the body and on each picture before it; signs and blade are over all that stands.
/// The scene puts them there. A node that is not asked for between <see cref="Begin"/> and <see cref="End"/> is hidden and lets its picture go, so nothing of the last target is left.
/// </summary>
internal sealed class PadFightBodies
{
    private readonly PadFightFoil _foil = new() { Name = "FightFoil" };
    private readonly PadFightGlaze _light = new(adds: true) { Name = "FightLight" }, _tint = new(adds: false) { Name = "FightTint" };
    private readonly List<PadFightDark> _masks = [];
    private readonly List<(Node2D Node, PadFightBody Over)> _over = [];
    private readonly HashSet<Node2D> _asked = [];

    /// <summary>The signs of a spell and the blade, over all that stands.</summary>
    public PadFightStamps Over { get; } = new() { Name = "FightOver", Visible = false };
    /// <summary>The darkness over the ground, its marks and the bodies behind the target.</summary>
    public PadFightDark Behind { get; } = new(masked: false) { Name = "FightBehind" };
    /// <summary>The target the darkness lies under; null: there is none.</summary>
    public PadFightBody? Lit { get; private set; }
    /// <summary>What lies over a body, each right after it; of two at one body the first is the lower one.</summary>
    public IReadOnlyList<(Node2D Node, PadFightBody Over)> AtBodies => _over;
    /// <summary>Every node there is.</summary>
    public IEnumerable<Node2D> All => [.. Paints, Over];
    /// <summary>Those that paint by the picture of a body.</summary>
    internal IEnumerable<PadFightPaint> Paints => [_foil, _light, _tint, Behind, .. _masks];

    public void Begin() { _asked.Clear(); _over.Clear(); Lit = null; }

    public void End() { foreach (var node in Paints) if (!_asked.Contains(node)) node.Rest(); }

    private void Ask(Node2D node, PadFightBody body) { if (_asked.Add(node)) _over.Add((node, body)); }

    public void Foil(PadFightBody body, PadFoilLook look, Func<string, Vector3> colour, PadFightPhase phase, double opacity) { Ask(_foil, body); _foil.Show(body, look, colour, phase, opacity); }

    /// <summary>Adds so much of the body's picture, in the light it stands in, to itself; in the dark at least in half a light, or it would not come up.</summary>
    public void Brighten(PadFightBody body, double part)
    {
        Ask(_light, body);
        _light.Show(body, new(Math.Max(.5f, body.Light.R), Math.Max(.5f, body.Light.G), Math.Max(.5f, body.Light.B)), part);
    }

    public void Tint(PadFightBody body, Vector3 colour, double opacity) { Ask(_tint, body); _tint.Show(body, colour, opacity); }

    /// <param name="before">What stands before the target: it is darkened by its own picture, so the target stays as it is.</param>
    public void Darken(PadFightBody body, PadFightDarkness dark, double part, IReadOnlyList<PadFightBody> before)
    {
        Lit = body;
        _asked.Add(Behind);
        Behind.Show(dark, part);
        while (_masks.Count < before.Count) _masks.Add(new(masked: true) { Name = "FightMask" });
        for (var i = 0; i < before.Count; i++) { Ask(_masks[i], before[i]); _masks[i].Show(dark, part, before[i]); }
    }
}
