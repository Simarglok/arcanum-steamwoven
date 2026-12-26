using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3335: the panel of a pop-up from the kit (<see cref="AreaKitPanels"/>): a child of the window's view, drawn behind what the view draws itself (its text, its buttons), holding the shared soft shadow and over it the part, stretched to the art's
/// rectangle. The view asks <see cref="Show"/> in its draw and draws the art's own frame when the answer is false: the Original look, or a set without the part. The view's size and pointer area stay the art's; the shadow takes no pointer.
/// </summary>
internal sealed partial class AreaKitPanelLayer : Control
{
    private static Shader? _shader;
    internal readonly AreaKitFaceLayer _face = new() { Name = "Panel" };
    internal readonly ColorRect _shadow = new() { Name = "Shadow", MouseFilter = MouseFilterEnum.Ignore };
    private readonly ShaderMaterial _material = new();

    internal AreaKitPanelLayer()
    {
        Name = "KitPanel";
        MouseFilter = MouseFilterEnum.Ignore;
        ShowBehindParent = true;
        Visible = false;
        _material.Shader = _shader ??= new Shader { Code = AreaKitPanels.Shader };
        _shadow.Material = _material;
        AddChild(_shadow); AddChild(_face);
    }

    /// <summary>Shows the kit's panel for <paramref name="art"/> over (0, 0, <paramref name="size"/>) of the view with its shadow; false (and nothing shown) when the art's own frame stays.</summary>
    internal bool Show(int art, Vector2 size)
    {
        if (Texture(art) is not { } texture) { Visible = false; return false; }
        _face.Show([new AreaKitFaceLayer.Item(art, texture, new Rect2(Vector2.Zero, size))]);
        var reach = AreaKitPanels.ShadowReach;
        _shadow.Position = new Vector2(-reach, -reach);
        _shadow.Size = size + new Vector2(2 * reach, 2 * reach);
        _material.SetShaderParameter("panel", size);
        _material.SetShaderParameter("reach", (float)reach);
        _material.SetShaderParameter("shadow", new Vector3(AreaKitPanels.ShadowOffset, AreaKitPanels.ShadowSigma, AreaKitPanels.ShadowStrength));
        Visible = true;
        return true;
    }

    // The set is the one of the strips' step, as for the flat faces (the kit holds one step in memory, SWI-RUN-5).
    private Texture2D? Texture(int art) =>
        !AreaKitFlatFaces.SuppressedForSelfTest.Contains(art) && IsInsideTree() && AreaGameBarPanel.ColumnMenuPlan(GetViewportRect().Size) is { } plan && SteamwovenKitStore.SetFor(plan.Layout.Step) is { } set
        && SteamwovenKitComposer.Panel(set, art) is { } part ? SteamwovenKitStore.Texture(set, part.Id) : null;
}
