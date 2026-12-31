using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The pictures of the bottom strip (the variant "panels" with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE, at each size of ARC_STEAMWOVEN_SIZES): the whole strip with each of the seven panes open, the buttons of the quantity and the map
    /// note's pane and the four big round buttons in their states, the lamp unlit and lit, filled and empty slots and the counter with gold and each ammunition. Looks "original" (HD off) and "after" (the kit the run was given); the spell pane also "now": the kit's panel with the pack's college buttons (ARC-UI-6404). It draws only through what
    /// the views had before their panes came from the kit, so the same file takes the picture of an older version. The panes are views of the check's own, bound as the game binds them. (ARC-UI-5803)
    /// </summary>
    private async Task CaptureStripLooksAsync(string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        if (!BigButtonsOn) return;
        string[] looks = ["original", "after"];
        for (long until = 0; Art(MapNoteEntry.BackgroundArt) is null && SmokeWaiting(ref until);) await frames(1);
        var strip = new Rect2(0, 0, AreaGameBarLayout.ScreenWidth, AreaGameBarLayout.BottomHeight);
        var root = panel._strips[AreaBarStrip.Bottom];
        // A button is let go beside it, so no picture is a click.
        BigButtonTarget Target(string name, int art, Rect2 units, Action redraw, Action<bool, bool>? state = null)
        {
            var (hover, held) = (false, false);
            return new("strip", name, art, units, point => root.GetGlobalTransformWithCanvas() * point, at => { hover = units.HasPoint(at); state?.Invoke(hover, held); }, (at, on) => { held = on; hover &= on; state?.Invoke(hover, held); }, redraw)
                { Looks = name.StartsWith("spells", StringComparison.Ordinal) ? ["original", "now", "after"] : looks, OtherArts = name == "spells" ? [.. Enumerable.Range(0, SpellPaneRules.Colleges).Select(college => SpellPaneRules.CollegeButtonArt(college)!.Value)] : [], Margin = units == strip ? 0 : 6 };
        }
        var bar = _hotkeyBarView!;
        var slot = Art(HotkeyBarRules.SlotArt)?[0];
        // Slots 1 and 6 hold a skill, slot 0 and the two recent-action places a spell and a skill.
        AreaHotkeySlotLook Entry(int i) => i is 0 or 1 or 6 ? new(Art(i == 0 ? HotkeyBarRules.SpellIcon(60)!.Value : SkillPaneRules.ButtonArt(i == 1 ? 0 : 3)!.Value)?[0], null, null, false) : new(null, null, null, false);
        void Slots() => bar.Bind(new(slot, [.. Enumerable.Range(0, HotkeyBarRules.Entries).Select(Entry)], [Art(HotkeyBarRules.SpellIcon(60)!.Value), Art(SkillPaneRules.ButtonArt(0)!.Value)],
            Art(HotkeyBarRules.LightArt)?[0], Art(HotkeyBarRules.LitLightArt)?[0]));
        foreach (var (name, art, view, bind, buttons) in StripPanes())
        {
            panel.AddPart(AreaBarStrip.Bottom, view);
            try
            {
                bind();
                await frames(3);
                await CaptureBigButtonStatesAsync(tag, size, panel, Target(name, name == "spells" ? 0 : art, strip, () => { bind(); Slots(); _barCountersView!.Bind(StripCounter(BarCounterRules.GoldIcon)); }), frames, require, ["idle"]);
                // Known colleges beside empty sockets.
                if (view is AreaSpellBarView spells)
                    await CaptureBigButtonStatesAsync(tag, size, panel, Target("spells-mixed", 0, strip, () => { bind(); spells.Bind(spells._look! with { Colleges = [.. spells._look.Colleges.Where(college => college.Number % 3 != 2)] }); }) with
                        { OtherArts = [.. Enumerable.Range(0, SpellPaneRules.Colleges).Select(college => SpellPaneRules.CollegeButtonArt(college)!.Value)] }, frames, require, ["idle"]);
                bind();
                foreach (var (button, rect, number) in buttons())
                    await CaptureBigButtonStatesAsync(tag, size, panel, Target($"{name}-{button}", number, rect.GetRect(), bind, (hover, held) => PoseStripButton(rect, hover, held)), frames, require);
            }
            finally { view.QueueFree(); await frames(2); }
        }
        await CaptureBigButtonStatesAsync(tag, size, panel, Target("log", AreaMessageLayout.BackgroundArt, strip, () => { Slots(); _barCountersView!.Bind(StripCounter(BarCounterRules.GoldIcon)); }), frames, require, ["idle"]);
        await CaptureBigButtonStatesAsync(tag, size, panel, Target("slots", HotkeyBarRules.SlotArt, new Rect2(160, 0, 190, 50), Slots), frames, require, ["idle"]);
        foreach (var lit in new[] { false, true })
        {
            StripShift(lit);
            try { await CaptureBigButtonStatesAsync(tag, size, panel, Target(lit ? "lamp-lit" : "lamp-off", HotkeyBarRules.LightArt, new Rect2(600, 0, 46, 44), () => { }), frames, require, ["idle"]); }
            finally { StripShift(false); }
        }
        foreach (var (button, x, y) in new[] { (AreaBarButton.Combat, 86, 16), (AreaBarButton.Skills, 693, 15), (AreaBarButton.Spells, 649, 53), (AreaBarButton.Schematics, 693, 98) })
        {
            var node = panel._buttons[button];
            // Skills and Spells are switches: a press turns them on, the next one off again.
            var (toggle, on) = (AreaGameBarLayout.Spec(button).Kind == AreaBarButtonKind.Toggle, false);
            void Pose(bool hover, bool held)
            {
                if (!toggle || held != on) PoseStripButton(node, hover, toggle || held);
                else node.EmitSignal(hover ? Control.SignalName.MouseEntered : Control.SignalName.MouseExited);
                on = held;
            }
            await CaptureBigButtonStatesAsync(tag, size, panel, Target("round-" + button.ToString().ToLowerInvariant(), 470, new Rect2(x, y, 39, 39), () => { }, Pose), frames, require);
        }
        foreach (var (name, icon) in new (string, int)[] { ("gold", BarCounterRules.GoldIcon), ("arrows", 250), ("bullets", 251), ("charges", 252), ("fuel", 253) })
            await CaptureBigButtonStatesAsync(tag, size, panel, Target("counter-" + name, icon, new Rect2(54, 62, 106, 36), () => _barCountersView!.Bind(StripCounter(icon))), frames, require, ["idle"]);
        GD.Print($"ARC-UI-5803 strip-looks PASS {tag}");
    }

    private static void StripShift(bool down)
    {
        Godot.Input.ParseInputEvent(new InputEventKey { Device = AutomatedPointerGate.TestDevice, Keycode = Key.Shift, PhysicalKeycode = Key.Shift, Pressed = down, ShiftPressed = down });
        Godot.Input.FlushBufferedEvents();
    }

    // The pointer's events as Godot sends them to the button's control.
    private static void PoseStripButton(Control rect, bool hover, bool held)
    {
        var at = rect.Size / 2;
        rect.EmitSignal(hover ? Control.SignalName.MouseEntered : Control.SignalName.MouseExited);
        rect.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseMotion { Position = hover ? at : new Vector2(-500, -500) });
        rect.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = held, Position = hover ? at : new Vector2(-500, -500) });
    }

    /// <summary>The six panes the strip opens over the message window: the name, the art, a view of the check's own, how it is bound, and its buttons (name, control, art) once it stands in the tree.</summary>
    private IEnumerable<(string Name, int Art, Control View, Action Bind, Func<IReadOnlyList<(string Name, TextureRect Rect, int Art)>> Buttons)> StripPanes()
    {
        var fonts = TextFonts()!;
        Texture2D? One(int art) => Art(art) is { Length: > 0 } shown ? shown[0] : null;
        var skills = new AreaSkillBarView();
        yield return ("skills", SkillPaneRules.BackgroundArt, skills, () => skills.Bind(new(One(SkillPaneRules.BackgroundArt), [.. Enumerable.Range(0, SkillPaneRules.Buttons).Select(b => Art(SkillPaneRules.ButtonArt(b)!.Value))])), () => []);
        var spells = new AreaSpellBarView();
        yield return ("spells", SpellPaneRules.BackgroundArt, spells, () => spells.Bind(new(One(SpellPaneRules.BackgroundArt), [.. Enumerable.Range(0, SpellPaneRules.Colleges).Select(college => new AreaSpellBarButton(college, Art(SpellPaneRules.CollegeButtonArt(college)!.Value)!))],
            [.. Enumerable.Range(60, SpellPaneRules.Ranks).Select(spell => new AreaSpellBarButton(spell, Art(HotkeyBarRules.SpellIcon(spell)!.Value)!, false))])),
            () => [.. Enumerable.Range(0, SpellPaneRules.Colleges).Select(college => ($"college{college}", spells._colleges[college], SpellPaneRules.CollegeButtonArt(college)!.Value))]);
        var order = new AreaOrderLineView();
        yield return ("order", OrderLine.BackgroundArt, order, () => { order.Bind(new(One(OrderLine.BackgroundArt), fonts.Text)); order.SetText("wait here"); }, () => []);
        var weapon = new AreaWeaponBarView();
        yield return ("weapon", MagickWeaponPaneRules.BackgroundArt, weapon, () => weapon.Bind(new(Art(MagickWeaponPaneRules.ButtonArt), true, One(MagickWeaponPaneRules.BackgroundArt), true, [])), () => []);
        var quantity = new AreaQuantityPaneView();
        yield return ("quantity", QuantityPaneRules.BackgroundArt, quantity,
            () => { quantity.Bind(new(One(QuantityPaneRules.BackgroundArt), [.. QuantityPaneRules.Buttons.Select(button => Art(button.Art))], fonts.Roller)); quantity.SetState(125, null); },
            () => [("all", quantity._buttons[0], 299), ("plus", quantity._buttons[1], 805), ("minus", quantity._buttons[2], 804), ("accept", quantity._buttons[3], 33), ("cancel", quantity._buttons[4], 32)]);
        var note = new AreaMapNoteEntryView();
        yield return ("note", MapNoteEntry.BackgroundArt, note,
            () => { note.Bind(new(One(MapNoteEntry.BackgroundArt), [.. MapNoteEntry.Buttons.Select(b => Art(b.Art))], [.. MapNoteEntry.Markers.Select(m => Art(m.Art))], fonts.Text)); note.SetState("Old mine", MapNoteEntry.Markers[1].Type); },
            () => [("done", note._buttons[0], 203), ("clear", note._buttons[1], 201), ("cancel", note._buttons[2], 202), ("marker", note._markers[0], MapNoteEntry.Markers[0].Art)]);
    }
}
