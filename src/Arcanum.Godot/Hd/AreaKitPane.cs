using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// A pane of the bottom strip's message window from the kit (<see cref="AreaKitPanels.Panes"/>): the panel behind what the pane's view shows, and <see cref="Faces"/>, the layer of the rings and domes over it, which the view adds after its own parts. Both
/// draw in the view's own coordinates, so the panel's wells and the rings keep one middle, and the faces the original's place in them, at every scale. The background's control keeps its texture, its place and its pointer area and draws nothing while the kit's panel shows. All or nothing: with
/// one part missing or not loading the pane keeps its own arts whole. (ARC-UI-5803, ARC-UI-5939)
/// </summary>
internal sealed partial class AreaKitPane : Control
{
    private readonly Action _changed;
    internal readonly AreaKitFaceLayer _panel = new() { Name = "Panel" };
    internal AreaKitFaceLayer? _facesLayer;
    private readonly List<AreaKitFaceLayer.Item> _faces = [];
    private SteamwovenKitSet? _set;

    /// <param name="changed">Draws the view again: the look, or the window's size and with it the kit's step, changed.</param>
    internal AreaKitPane(Action changed)
    {
        _changed = changed;
        Name = "KitPane";
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_panel);
    }

    /// <summary>The layer of the rings and domes; made when a view with such buttons asks for it to add it.</summary>
    internal AreaKitFaceLayer Faces => _facesLayer ??= new() { Name = "KitPaneFaces" };

    /// <summary>The strip under the view has the pane's frame in it already: neither the kit's panel nor the art is drawn. (ARC-UI-5803)</summary>
    internal bool FrameBelow { get; set; }

    /// <summary>The kit draws the pane now.</summary>
    internal bool Shown => _set is not null;

    public override void _EnterTree()
    {
        InterfaceHd.Changed += Changed;
        GetViewport().SizeChanged += Changed;
    }

    public override void _ExitTree()
    {
        InterfaceHd.Changed -= Changed;
        GetViewport().SizeChanged -= Changed;
    }

    private void Changed()
    {
        if (IsNodeReady()) _changed();
    }

    /// <summary>Lays the panel of <paramref name="art"/> over the place of <paramref name="background"/>, which is hidden or shows the art; false (and nothing laid) when the art's own frame stays. The faces of the last draw are taken away.</summary>
    internal bool Show(int art, TextureRect background)
    {
        _faces.Clear();
        _set = !FrameBelow && background.Visible && background.Texture is not null ? SetWith(art) : null;
        if (_set is { } set) _panel.Show([new(art, SteamwovenKitStore.Texture(set, AreaKitPanels.Panes[art].Part)!, new Rect2(background.Position, background.Texture!.GetSize()))]);
        else _panel.Show([]);
        background.SelfModulate = Shown || FrameBelow ? new Color(1, 1, 1, 0) : Colors.White;
        return Shown;
    }

    /// <summary>Lays the button <paramref name="art"/>, which <paramref name="rect"/> shows in frame <paramref name="frame"/>, on its well; false when the button draws itself (no kit pane, or a button that stands in no well).</summary>
    internal bool Lay(TextureRect rect, int art, int frame)
    {
        if (_set is not { } set || !rect.Visible) return false;
        var parts = StripPaneParts.Button(art, rect.Position.X, rect.Position.Y, frame);
        if (parts.Count == 0) return false;
        _faces.AddRange(parts.Select(part => new AreaKitFaceLayer.Item(art, SteamwovenKitStore.Texture(set, part.Part)!, new Rect2((float)part.X, (float)part.Y, (float)part.Width, (float)part.Height))));
        rect.SelfModulate = new Color(1, 1, 1, 0);
        return true;
    }

    /// <summary>Lays the flat kit faces of <paramref name="buttons"/> (each button's rect, art and frame) in the arts' own places, over the kit's panel or the pane's own art; false (nothing laid, each draws itself) unless the set holds all of them in every state. (ARC-UI-5986)</summary>
    internal bool LayFlat(IReadOnlyList<(TextureRect Rect, int Art, int Frame)> buttons)
    {
        if (!IsInsideTree()) return false;
        var items = buttons.Where(button => button.Rect.Visible).Select(button => AreaKitFlatFaces.Item(button.Art, button.Frame, button.Rect.GetRect(), this)).ToArray();
        if (items.Length < buttons.Count || items.Any(item => item is null)) return false;
        _faces.AddRange(items.Select(item => item!.Value));
        foreach (var button in buttons) button.Rect.SelfModulate = new Color(1, 1, 1, 0);
        return true;
    }

    /// <summary>Draws the icon of <paramref name="rect"/> with the faces, <paramref name="shift"/> units from the button's place and between device pixels like the panel, so it stands in the middle of its well; false when the button draws itself
    /// (no kit pane). The button keeps its place for the pointer. (ARC-UI-6386)</summary>
    internal bool LayIcon(TextureRect rect, Vector2 shift = default)
    {
        rect.SelfModulate = Colors.White;
        if (!Shown || !rect.Visible || rect.Texture is null) return false;
        _faces.Add(new(0, rect.Texture, new Rect2(rect.Position + shift, rect.Size)));
        rect.SelfModulate = new Color(1, 1, 1, 0);
        return true;
    }

    /// <summary>Shows the faces laid since <see cref="Show"/>.</summary>
    internal void ShowFaces() => Faces.Show(_faces);

    // The set of the strips' step (the kit holds one step in memory, SWI-RUN-5) when it holds every part of the pane and all of them load.
    private SteamwovenKitSet? SetWith(int art) =>
        !AreaKitFlatFaces.SuppressedForSelfTest.Contains(art) && IsInsideTree() && AreaGameBarPanel.ColumnMenuPlan(GetViewportRect().Size) is { } plan && SteamwovenKitStore.SetFor(plan.Layout.Step) is { } set
        && StripPaneParts.Required(art) is { Count: > 0 } parts && parts.All(part => SteamwovenKitComposer.Overlay(set, part) is not null && SteamwovenKitStore.Texture(set, part.Part) is not null) ? set : null;
}
