using Arcanum.Presentation.Hud;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The launcher's tab "HD effects": the glow of the bottom strip with a live sample beside its rows, the light of the world, and the button that puts this tab back to its defaults. The host keeps the
/// settings; the page shows them and asks for others. (ARC-UI-6538)
/// </summary>
public partial class LauncherHdEffectsPage : VBoxContainer
{
    private const int LabelWidth = 220, ShortButton = 74, LongButton = 150, GroupGap = 2;
    private static readonly Color Dark = new(.15f, .1f, .05f), Grey = new(.3f, .3f, .3f);
    private static readonly string[] OffOn = ["Off", "On"], Looks = ["A: near original", "B: softer", "C: brighter"];

    private readonly List<(HBoxContainer Row, Func<HdEffects, int> Chosen, bool OfGlow)> _rows = [];
    private HdEffects _shown = HdEffects.Defaults;
    private readonly Button _defaults;

    /// <summary>The player chose other settings of this page.</summary>
    public event Action<HdEffects>? Chosen;

    private readonly HBoxContainer _glowRow;

    /// <summary>The live sample of the strip, made when the page first shows it and hidden while there is nothing to draw it from.</summary>
    internal LauncherStripSample? Sample { get; private set; }

    public LauncherHdEffectsPage()
    {
        Name = "HdEffectsPage";
        var glow = _glowRow = new HBoxContainer { Name = "Glow" };
        glow.AddThemeConstantOverride("separation", 24);
        AddChild(glow);
        var rows = new VBoxContainer { Name = "GlowRows" };
        glow.AddChild(rows);
        rows.AddChild(Heading("Glow of the bottom strip"));
        Row(rows, "Glow", "Glow of lamps and columns:", OffOn, ShortButton, false, effects => effects.Glow ? 1 : 0, (effects, at) => effects with { Glow = at == 1 });
        Row(rows, "Strength", "Strength:", Enum.GetNames<StripGlowStrength>(), ShortButton, true, effects => (int)effects.Strength, (effects, at) => effects with { Strength = (StripGlowStrength)at });
        Row(rows, "Lamps", "Experience lamps:", OffOn, ShortButton, true, effects => effects.Lamps ? 1 : 0, (effects, at) => effects with { Lamps = at == 1 });
        Row(rows, "Health", "Health column:", OffOn, ShortButton, true, effects => effects.HealthColumn ? 1 : 0, (effects, at) => effects with { HealthColumn = at == 1 });
        Row(rows, "Fatigue", "Fatigue column:", OffOn, ShortButton, true, effects => effects.FatigueColumn ? 1 : 0, (effects, at) => effects with { FatigueColumn = at == 1 });
        Row(rows, "Smooth", "Levels change smoothly:", OffOn, ShortButton, true, effects => effects.SmoothLevels ? 1 : 0, (effects, at) => effects with { SmoothLevels = at == 1 });
        AddChild(new Control { CustomMinimumSize = new Vector2(0, GroupGap) });
        AddChild(Heading("Light of the world"));
        Row(this, "GroundLight", "Ground and floors:", Looks, LongButton, false, effects => (int)effects.GroundLight, (effects, at) => effects with { GroundLight = (RelitLook)at });
        Row(this, "ObjectLight", "Walls, things and roofs:", Looks, LongButton, false, effects => (int)effects.ObjectLight, (effects, at) => effects with { ObjectLight = (RelitLook)at });
        Row(this, "PeopleLight", "People and light sources:", Looks, LongButton, false, effects => (int)effects.PeopleLight, (effects, at) => effects with { PeopleLight = (RelitLook)at });
        AddChild(new Control { CustomMinimumSize = new Vector2(0, GroupGap) });
        var last = new HBoxContainer { Name = "DefaultsRow" };
        last.AddThemeConstantOverride("separation", 16);
        _defaults = LauncherPanel.MakeButton("EffectsDefaults", "Back to defaults", () => Chosen?.Invoke(HdEffects.Defaults));
        _defaults.CustomMinimumSize = new Vector2(LongButton, 30);
        last.AddChild(_defaults);
        last.AddChild(new Label { Text = "Resets this tab only. Choices are saved at once and used from this start on.", Modulate = Grey });
        AddChild(last);
    }

    private static Label Heading(string text) => new() { Text = text, Modulate = Dark, ThemeTypeVariation = "HeaderSmall" };

    private void Row(Container into, string name, string label, string[] choices, int width, bool ofGlow, Func<HdEffects, int> chosen, Func<HdEffects, int, HdEffects> choose)
    {
        var row = LauncherPanel.MakeChoiceRow(name, label, Dark, choices, at => Chosen?.Invoke(choose(_shown, at)), LabelWidth, width);
        _rows.Add((row, chosen, ofGlow));
        into.AddChild(row);
    }

    /// <summary>The sample with the art of the game folder of <paramref name="module"/>.</summary>
    internal void ShowSample(string? module)
    {
        if (Sample is null) _glowRow.AddChild(Sample = new LauncherStripSample { SizeFlagsHorizontal = SizeFlags.ExpandFill | SizeFlags.ShrinkEnd, SizeFlagsVertical = SizeFlags.ShrinkCenter });
        Sample.Show(module);
    }

    /// <summary>The screen closed: the sample goes with its picture, art and handlers.</summary>
    internal void DropSample()
    {
        if (Sample is not { } sample) return;
        Sample = null;
        _glowRow.RemoveChild(sample);
        sample.QueueFree();
    }

    /// <summary>Shows the settings; the rows of a glow that is off, and everything while <paramref name="busy"/>, take no choice.</summary>
    public void Set(HdEffects effects, bool busy)
    {
        _shown = effects;
        foreach (var (row, chosen, ofGlow) in _rows) LauncherPanel.MarkChoice(row, chosen(effects), busy || ofGlow && !effects.Glow);
        _defaults.Disabled = busy;
    }
}
