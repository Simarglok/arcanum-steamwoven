using Arcanum.Presentation.Hud;

namespace Arcanum.Presentation;

/// <summary>
/// ARC-UI-3335: the panels of the pop-ups that stand over the world or a window with no kit window of their own, drawn whole from the kit: the part of the art's rectangle and, outside it, the kit's shared soft shadow (#3249: 13 px down and right,
/// sigma 16 px, strength 0.7 of a master 3.6 px to the unit, the numbers of <see cref="AreaKitRoundParts"/>). The numbers are the panel's own scale: a panel is a large part, so they do not grow with it as a round button's do. Godot-free: the table and
/// the function the shader mirrors. The panes of the bottom strip's message window are <see cref="Panes"/>; arts 7, 288, 290, 328, 642 and 842 are drawn by no window of the viewer.
/// </summary>
public static class AreaKitPanels
{
    /// <summary>The panel arts and their kit parts: the Fate window, the Sleep window, the dialog box and the follower's order menu.</summary>
    public static IReadOnlyDictionary<int, SteamwovenKitFlatSpec> Table { get; } = new Dictionary<int, SteamwovenKitFlatSpec>
    {
        [AreaFateLayout.BackgroundArt] = new("hardware.fate_base", 900, 852),
        [AreaSleepLayout.BackgroundArt] = new("hardware.sleep_base", 816, 546),
        [AreaDialogBoxLayout.BackgroundArt] = new("hardware.dialoguebox", 1170, 492),
        [AreaFollowerPanelRules.MenuArt] = new("hardware.follwercomandmenu", 492, 534),
    };

    /// <summary>
    /// The panes of the bottom strip's message window and their kit parts: the message window, the spells, the skills, the order line, the magick weapon, the quantity and the map note. They lie in the strip's own window, where the original paints a black seam round
    /// them and no shadow, so the shared shadow is not cast. (ARC-UI-5803)
    /// </summary>
    public static IReadOnlyDictionary<int, SteamwovenKitFlatSpec> Panes { get; } = new Dictionary<int, SteamwovenKitFlatSpec>
    {
        [AreaMessageLayout.BackgroundArt] = new("hardware.dialoguewindow", 1476, 384),
        [SpellPaneRules.BackgroundArt] = new("plate.spell_ro", 1476, 384),
        [SkillPaneRules.BackgroundArt] = new("hardware.skill_rot", 1476, 384),
        [OrderLine.BackgroundArt] = new("hardware.broadcast_rot", 1476, 384),
        [MagickWeaponPaneRules.BackgroundArt] = new("hardware.magickweapon_rot", 1476, 384),
        [QuantityPaneRules.BackgroundArt] = new("hardware.multimove_base", 1500, 402),
        [MapNoteEntry.BackgroundArt] = new("hardware.mpwt_rot", 1476, 384),
    };

    public const float ShadowOffset = AreaKitRoundParts.BaseShadowOffset, ShadowSigma = AreaKitRoundParts.BaseShadowSigma, ShadowStrength = AreaKitRoundParts.ShadowStrength;

    /// <summary>How far the shadow's node reaches beyond the panel on every side, in whole units: the offset and three sigma.</summary>
    public static int ShadowReach { get; } = (int)MathF.Ceiling(ShadowOffset + 3f * ShadowSigma);

    /// <summary>
    /// The opacity of the shadow's black at the point (<paramref name="x"/>, <paramref name="y"/>) of a panel of <paramref name="width"/> x <paramref name="height"/> units: the rectangle moved by <see cref="ShadowOffset"/> and blurred (each edge the logistic
    /// of <see cref="AreaKitRoundParts.ShadowAt"/>), times the strength, and nothing on the panel's own rectangle, so no shadow shows through an opening of the panel (the Fate window's button places).
    /// </summary>
    public static float ShadowAt(float width, float height, float x, float y)
    {
        if (x >= 0 && x < width && y >= 0 && y < height) return 0f;
        return ShadowStrength * Along(x - ShadowOffset, width) * Along(y - ShadowOffset, height);
    }

    private static float Along(float at, float length) => Edge(at) - Edge(at - length);

    private static float Edge(float distance) => 1f / (1f + MathF.Exp(-1.702f * distance / ShadowSigma));

    /// <summary>The canvas shader of the shadow: the node is the panel's rectangle grown by <c>reach</c> units on every side; the numbers are those of <see cref="ShadowAt"/>.</summary>
    public const string Shader = """
        shader_type canvas_item;
        render_mode blend_premul_alpha;
        uniform vec2 panel = vec2(1.0);
        uniform float reach = 0.0;
        uniform vec3 shadow = vec3(0.0, 1.0, 0.0);
        vec2 edge(vec2 d) { return 1.0 / (1.0 + exp(-1.702 * d / shadow.y)); }
        void fragment() {
            vec2 p = UV * (panel + 2.0 * reach) - reach;
            vec2 at = p - shadow.x;
            vec2 along = edge(at) - edge(at - panel);
            bool inside = p.x >= 0.0 && p.y >= 0.0 && p.x < panel.x && p.y < panel.y;
            COLOR = vec4(0.0, 0.0, 0.0, inside ? 0.0 : shadow.z * along.x * along.y);
        }
        """;
}
