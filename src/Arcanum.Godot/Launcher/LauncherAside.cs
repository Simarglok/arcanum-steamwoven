using Arcanum.Presentation.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// What stays in sight above the details of a page, however long they are: the live sample of the HD effects, the sample of the font in focus, and on the page "Install from Steam" the stages with the present one in words. A
/// sample without its art or its letters is left out. (ARC-UI-6745)
/// </summary>
public partial class LauncherAside : MarginContainer
{
    private readonly VBoxContainer _parts = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly HFlowContainer _stages = new() { Name = "Stages", MouseFilter = MouseFilterEnum.Ignore };
    internal readonly Label _status = new() { Name = "Status", AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore };
    private readonly CenterContainer _stripPlace = new() { Name = "StripPlace", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
    internal readonly LauncherFontSample _font = new();
    private (LauncherLook, int, bool)? _stagesDrawn;
    private bool _ofEffects;

    /// <summary>The live sample of the strip, made when its page first shows it and hidden while there is nothing to draw it from.</summary>
    internal LauncherStripSample? Strip { get; private set; }

    public LauncherAside()
    {
        (Name, Visible, MouseFilter) = ("Aside", false, MouseFilterEnum.Ignore);
        AddChild(_parts);
        foreach (var part in new Control[] { _stripPlace, _font, _stages, _status }) _parts.AddChild(part);
    }

    /// <param name="font">The sample of the page of the fonts; null on the others.</param>
    internal void Show(LauncherLook look, LauncherPageView page, LauncherFontLook? font)
    {
        _ofEffects = page.Page == LauncherPage.HdEffects;
        var (left, top, right) = look.Inside(34, 28);
        foreach (var (side, room) in new[] { ("margin_left", left), ("margin_right", right), ("margin_top", top), ("margin_bottom", 0) }) AddThemeConstantOverride(side, (int)Math.Round(room));
        _parts.AddThemeConstantOverride("separation", (int)look.Px(14));
        _font.Show(font, look);
        var waits = page.Lines.FirstOrDefault(line => line.Steps.Count > 0);
        _stages.Visible = _status.Visible = waits is not null;
        if (waits is not null) DrawStages(look, waits);
        Follow();
    }

    /// <summary>The sample of the strip comes and goes with its art.</summary>
    internal void Follow()
    {
        _stripPlace.Visible = _ofEffects && Strip is { Visible: true };
        Visible = _stripPlace.Visible || _font.Visible || _status.Visible;
    }

    private void DrawStages(LauncherLook look, LauncherLine waits)
    {
        _status.Text = LauncherRow.Breaking(waits.Status);
        look.Dress(_status, LauncherLook.Label, waits.Problem ? LauncherLook.Red : LauncherLook.Light);
        if (_stagesDrawn == (look, waits.StepAt, waits.Problem)) return;
        _stagesDrawn = (look, waits.StepAt, waits.Problem);
        foreach (var old in _stages.ChildList()) { _stages.RemoveChild(old); old.QueueFree(); }
        foreach (var side in new[] { "h_separation", "v_separation" }) _stages.AddThemeConstantOverride(side, (int)look.Px(8));
        for (var at = 0; at < waits.Steps.Count; at++)
        {
            var now = at == waits.StepAt;
            var name = new Label { Name = "Stage" + waits.Steps[at], Text = waits.Steps[at], MouseFilter = MouseFilterEnum.Ignore };
            look.Dress(name, LauncherLook.Prompt, !now ? LauncherLook.Dim : waits.Problem ? LauncherLook.Red : LauncherLook.Light, now);
            var plate = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
            plate.AddThemeStyleboxOverride("panel", look.Box(now ? LauncherLook.Marked : Colors.Transparent, now ? LauncherLook.Light : LauncherLook.Border, radius: 6));
            plate.AddChild(LauncherLook.Margins(look.Px(12), look.Px(4), name));
            _stages.AddChild(plate);
        }
    }

    /// <summary>The sample with the art of the game folder of <paramref name="module"/>.</summary>
    internal void ShowStrip(string? module)
    {
        if (Strip is null) _stripPlace.AddChild(Strip = new LauncherStripSample());
        Strip.Show(module);
    }

    /// <summary>The screen closed: the sample goes with its picture, art and handlers.</summary>
    internal void DropStrip()
    {
        if (Strip is not { } strip) return;
        Strip = null;
        _stripPlace.RemoveChild(strip);
        strip.QueueFree();
    }
}
