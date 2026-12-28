using Arcanum.Presentation.Hud;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The launcher's tab "HD effects", with HD On: every row saves its own setting at once and shows it, the rows of a glow that is off take no choice, the defaults button resets this tab alone, nothing
    /// is cut at 1280x800, the keys, the gamepad's cross and the mouse reach every control, and HD Off takes the tab away. Without a kit the sample is left out. (ARC-UI-6538)
    /// </summary>
    private async Task LauncherEffectsForSelfTest(string settingsPath, Action<bool, string> require)
    {
        var panel = _launcherPanel!; var (pages, page) = (panel._pages, panel._effects);
        HdEffects Stored() => new GameSettingsStore(false).Load().HdEffects;
        Button Named(string name) => (Button)panel._contents.FindChild(name, true, false);
        async Task Press(string name) { Named(name).EmitSignal(BaseButton.SignalName.Pressed); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        require(Named("TabSettings").IsVisibleInTree() && Named("TabHdEffects").IsVisibleInTree() && pages.Shown == 0 && !page.Visible, "HD On offers the tab, the settings page shows");
        require(Stored() == HdEffects.Defaults, "the effects are at their defaults");
        await Press("TabHdEffects");
        require(pages.Shown == 1 && page.IsVisibleInTree() && !panel._rules.IsVisibleInTree() && Named("Play").IsVisibleInTree(), "the tab turns the page, Play stays");
        require(!page.Sample.Visible && Named("Strength1").Disabled && Named("Smooth0").Disabled && !Named("GroundLight1").Disabled, "no sample without a kit; the rows of a glow that is off take no choice");
        await Press("Glow1");
        require(Stored() == HdEffects.Defaults with { Glow = true } && StripGlow.On && !Named("Strength1").Disabled && Named("Strength1").ButtonPressed, "the glow is on at Medium");
        var expected = HdEffects.Defaults with { Glow = true };
        foreach (var (name, next) in new (string, Func<HdEffects, HdEffects>)[]
                 {
                     ("Strength2", e => e with { Strength = StripGlowStrength.Strong }), ("Lamps0", e => e with { Lamps = false }), ("Health0", e => e with { HealthColumn = false }),
                     ("Fatigue0", e => e with { FatigueColumn = false }), ("Smooth0", e => e with { SmoothLevels = false }), ("GroundLight1", e => e with { GroundLight = RelitLook.Softer }),
                     ("ObjectLight2", e => e with { ObjectLight = RelitLook.Brighter }), ("PeopleLight1", e => e with { PeopleLight = RelitLook.Softer }),
                 })
        {
            await Press(name); expected = next(expected);
            require(Stored() == expected && Named(name).ButtonPressed && StripGlow.Effects == expected, $"{name} is saved at once and shown: {Stored()}");
        }
        require(System.IO.File.ReadAllText(settingsPath).Contains("strip glow strength=strong", StringComparison.Ordinal), "the lines are in the one settings file");
        await LauncherReachForSelfTest(require);
        var others = new GameSettingsStore(false).Load() with { HdEffects = HdEffects.Defaults };
        await Press("EffectsDefaults");
        require(new GameSettingsStore(false).Load() == others, "Back to defaults resets this tab alone");
        await Press("Glow1");
        panel.HdForSelfTest(false);
        require(pages.Shown == 0 && !Named("TabHdEffects").IsVisibleInTree() && !Named("TabSettings").IsVisibleInTree() && panel._rules.IsVisibleInTree(), "HD Off takes the tab away and shows the settings");
        require(!StripGlow.On && !InterfaceHd.Enabled && InterfaceHd.Pack is null && Stored().Glow, "and turns the glow off without losing the setting");
        panel.HdForSelfTest(true);
        await Press("TabHdEffects"); await Press("EffectsDefaults"); await Press("TabSettings");
        GD.Print("ARC-UI-6538 self-test launcher tab PASS rows saved, defaults, reach, HD Off");
    }

    /// <summary>At 1280x800 nothing of the shown page is cut, and from the tab every control on the screen that takes a choice is reached with the arrows (the gamepad's cross) and with Tab, and lies under its own pointer.</summary>
    private async Task LauncherReachForSelfTest(Action<bool, string> require)
    {
        var (panel, viewport) = (_launcherPanel!, (SubViewport)GetViewport());
        var was = viewport.Size;
        viewport.Size = new(1280, 800);
        for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var layout = panel.LayoutForSelfTest();
        require(layout.Content.X <= layout.View.X && layout.Content.Y <= layout.View.Y, $"the page is not cut at 1280x800: lines {layout.Content}, shown {layout.View}");
        var controls = panel._contents.FindChildren("*", "BaseButton", true, false).OfType<BaseButton>().Where(control => control.IsVisibleInTree() && !control.Disabled).ToHashSet<Control>();
        foreach (var arrows in new[] { true, false })
        {
            var (seen, open) = (new HashSet<Control>(), new Queue<Control>([controls.Single(control => control.Name == "TabHdEffects")]));
            while (open.TryDequeue(out var at))
            {
                if (!seen.Add(at)) continue;
                Control?[] next = arrows ? [at.FindValidFocusNeighbor(Side.Left), at.FindValidFocusNeighbor(Side.Top), at.FindValidFocusNeighbor(Side.Right), at.FindValidFocusNeighbor(Side.Bottom)] : [at.FindNextValidFocus()];
                foreach (var control in next) if (control is not null) open.Enqueue(control);
            }
            require(controls.IsSubsetOf(seen), (arrows ? "the arrows" : "Tab") + " do not reach " + string.Join(", ", controls.Except(seen).Select(control => control.Name)));
        }
        foreach (var control in controls)
        {
            var middle = control.GetGlobalRect().GetCenter();
            viewport.PushInput(new InputEventMouseMotion { Position = middle, GlobalPosition = middle }, true);
            require(viewport.GuiGetHoveredControl() == control, $"the pointer reaches {control.Name}, not {viewport.GuiGetHoveredControl()?.Name}");
        }
        viewport.Size = was;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
