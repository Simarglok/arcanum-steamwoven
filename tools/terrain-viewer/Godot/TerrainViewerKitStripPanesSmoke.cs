using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The counter's look with the picture <paramref name="icon"/>.</summary>
    private AreaBarCounterLook StripCounter(int icon) => new(Art(icon), "1234", null, _barCountersView!._counter3.Face, icon);

    /// <summary>
    /// The bottom strip's parts over the kit: each of the seven panes lays its kit panel over its art's rectangle and casts no shared shadow, its background keeps its place and its pointer area, the buttons of the quantity and the map note's pane stand on one
    /// whole ring in every state, and without the panel or the ring the pane is its own art; the counter's pictures, the lamp and the empty slots are the kit's. (ARC-UI-5803, ARC-UI-5939, ARC-UI-5941, ARC-UI-5890, ARC-UI-5928)
    /// </summary>
    private async Task CheckStripPanesAsync(string tag, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        for (long until = 0; Art(MapNoteEntry.BackgroundArt) is null && SmokeWaiting(ref until);) await frames(1);
        string MissingOf(int art) => string.Join(", ", StripPaneParts.Required(art).Where(part => AreaGameBarPanel.ColumnMenuPlan(GetViewport().GetVisibleRect().Size) is not { } plan || SteamwovenKitStore.SetFor(plan.Layout.Step) is not { } set || SteamwovenKitComposer.Overlay(set, part) is null).Select(part => part.Part));
        async Task Pane(string name, int art, AreaKitPane kit, TextureRect background, Action redraw)
        {
            redraw();
            await frames(2);
            var place = new Rect2(background.Position, background.Texture!.GetSize());
            bool Laid() => kit.Shown && kit._panel._items is [var item] && item.Rect == place && SteamwovenKitStore.PartOf(item.Texture) == AreaKitPanels.Panes[art].Part && background.SelfModulate.A == 0 && background.Visible;
            require(Laid(), $"[{tag}] the pane {name} is {AreaKitPanels.Panes[art].Part} over its art's rectangle {place} (shown {kit.Shown}, {kit._panel._items.Length} panel items, missing {MissingOf(art)})");
            require(kit.GetChildCount() == 1, $"[{tag}] the pane {name} casts no shared shadow");
            // The quantity box's plus and minus are parts of their own, so they go with its panel here. (ARC-UI-5986)
            int[] parts = name == "quantity" ? [art, 804, 805] : [art];
            AreaKitFlatFaces.SuppressedForSelfTest.UnionWith(parts);
            try { redraw(); require(!kit.Shown && kit._panel._items.Length == 0 && kit._facesLayer is null or { _items.Length: 0 } && background.SelfModulate.A == 1, $"[{tag}] without the kit's part the pane {name} is its own art"); }
            finally { AreaKitFlatFaces.SuppressedForSelfTest.ExceptWith(parts); redraw(); }
            require(Laid(), $"[{tag}] the pane {name} is the kit's again");
        }
        var log = panel.MessageLog;
        await Pane("log", AreaMessageLayout.BackgroundArt, log._kit, log._background, log.Render);
        foreach (var (name, art, view, bind, buttons) in StripPanes())
        {
            panel.AddPart(AreaBarStrip.Bottom, view);
            try
            {
                bind();
                var (kit, background) = view switch
                {
                    AreaSkillBarView shown => (shown._kit, shown._background), AreaSpellBarView shown => (shown._kit, shown._background), AreaOrderLineView shown => (shown._kit, shown._background), AreaWeaponBarView shown => (shown._kit, shown._background),
                    AreaQuantityPaneView shown => (shown._kit, shown._background), AreaMapNoteEntryView shown => (shown._kit, shown._background), _ => throw new InvalidOperationException(name),
                };
                await Pane(name, art, kit, background, bind);
                RequireIconsSeated(tag, name, view, require);
                foreach (var (button, rect, number) in buttons())
                    foreach (var (hover, held, look) in new[] { (false, false, 0), (true, false, button == "marker" ? 0 : 2), (true, true, 1) })
                    {
                        PoseStripButton(rect, hover, held);
                        var wanted = StripPaneParts.Button(number, rect.Position.X, rect.Position.Y, look).Select(part => part.Part).ToArray();
                        // The plus and the minus are flat faces in the arts' own places: one face a state. (ARC-UI-5986)
                        if (SteamwovenKitTable.FlatFaces.TryGetValue(number, out var flat))
                        {
                            wanted = [flat.Part + look switch { 1 => "_pressed", 2 => "_hover", _ => "" }];
                            require(kit.Faces._items.Count(item => item.Art == number && item.Rect == rect.GetRect()) == 1, $"[{tag}] {name} {button} (frame {look}) fills its art's place {rect.GetRect()}");
                        }
                        var laid = kit.Faces._items.Where(item => item.Art == number && item.Rect.Intersects(rect.GetRect())).Select(item => SteamwovenKitStore.PartOf(item.Texture)).ToArray();
                        require(laid.SequenceEqual(wanted), $"[{tag}] {name} {button} (frame {look}) is laid of {string.Join(", ", wanted)} (got {string.Join(", ", laid)})");
                        require(rect.SelfModulate.A == 0 && rect.Visible && rect.MouseFilter == Control.MouseFilterEnum.Stop, $"[{tag}] {name} {button} keeps its control for the pointer");
                        PoseStripButton(rect, false, false);
                    }
            }
            finally { view.QueueFree(); await frames(2); }
        }
        foreach (var icon in new[] { BarCounterRules.GoldIcon, 250, 251, 252, 253 })
        {
            _barCountersView!.Bind(StripCounter(icon));
            require(_barCountersView._kitFaces._items is [var face] && SteamwovenKitStore.PartOf(face.Texture) == SteamwovenKitTable.FlatFaces[icon].Part && face.Rect == _barCountersView._icon.GetRect() && _barCountersView._icon.SelfModulate.A == 0,
                $"[{tag}] the counter's picture {icon} is {SteamwovenKitTable.FlatFaces[icon].Part}");
            AreaKitFlatFaces.SuppressedForSelfTest.Add(icon);
            try { _barCountersView.ShowIconFace(); require(_barCountersView._kitFaces._items.Length == 0 && _barCountersView._icon.SelfModulate.A == 1, $"[{tag}] without the part the counter's picture {icon} is its own frame"); }
            finally { AreaKitFlatFaces.SuppressedForSelfTest.Remove(icon); _barCountersView.ShowIconFace(); }
        }
        var bar = _hotkeyBarView!;
        var frame = Art(HotkeyBarRules.SlotArt)?[0];
        bar.Bind(new(frame, [.. Enumerable.Range(0, HotkeyBarRules.Entries).Select(i => new AreaHotkeySlotLook(i == 1 ? frame : null, null, null, false))], [null, null], Art(HotkeyBarRules.LightArt)?[0], Art(HotkeyBarRules.LitLightArt)?[0]));
        require(Enumerable.Range(0, HotkeyBarRules.Entries).All(i => bar._slots[i].Texture == (i == 1 ? frame : null)), $"[{tag}] an empty slot draws no art {HotkeyBarRules.SlotArt} over the strip's well, a filled one does");
        bar.ShowLamp(HotkeyBarRules.LightArt, null);
        require(bar._slots.All(slot => slot.Texture == frame), $"[{tag}] without the kit's strip every slot draws art {HotkeyBarRules.SlotArt}");
        await frames(2);
        await RequireRecentIconsSeatedAsync(tag, bar, frames, require);
        GD.Print($"ARC-UI-5803 native-smoke strip-panes PASS {tag}");
    }

    /// <summary>The icons of the spells and of the skills are drawn at the original's places in the wells the panel has for them (the outer squares of <c>PANES</c> in <c>tools/steamwoven_ui/strips/strip_panes.py</c>): a spell's in the middle, a skill's square 1 unit right of it, so that its plate, 30 units wide beside its own 2 units of shadow, is in the middle; and their buttons keep the original's places. (ARC-UI-6386)</summary>
    private static void RequireIconsSeated(string tag, string name, Control view, Action<bool, string> require)
    {
        var (kit, buttons, wells) = view switch
        {
            AreaSpellBarView spells => (spells._kit, spells._spells, new[] { 86, 136, 186, 237, 287 }.Select(x => new Rect2(x, 34, 36, 36))),
            AreaSkillBarView skills => (skills._kit, skills._buttons, new[] { 85, 148, 211, 274 }.Select(x => new Rect2(x + 1, 16, 44, 44))),
            _ => (null, [], []),
        };
        if (kit is null) return;
        var panel = kit._panel._items[0].Rect;
        var middles = kit.Faces._items.Where(item => item.Art == 0).Select(item => item.Rect.GetCenter() - panel.Position).ToArray();
        require(middles.Length == buttons.Length && middles.Zip(wells).All(pair => pair.First.DistanceTo(pair.Second.GetCenter()) <= 0.05f), $"[{tag}] the {name} icons stand at their places in their wells: {string.Join(" ", middles)}");
        require(buttons.All(button => button.SelfModulate.A == 0 && button.Visible && button.MouseFilter == Control.MouseFilterEnum.Stop), $"[{tag}] the {name} buttons keep their places for the pointer");
    }

    /// <summary>The two recent-action icons stand in the middle of the places the kit's board has for them. (ARC-UI-6386)</summary>
    private async Task RequireRecentIconsSeatedAsync(string tag, AreaHotkeyBarView bar, Func<int, Task> frames, Action<bool, string> require)
    {
        var icon = Art(SkillPaneRules.ButtonArt(0)!.Value)!;
        bar.Bind(bar._look! with { Recent = [icon, icon] });
        await frames(2);
        var laid = bar._kitFaces._items.Where(item => item.Texture == icon[0]).ToArray();
        require(laid.Length == 2 && bar._recent.All(button => button.SelfModulate.A == 0), $"[{tag}] both recent-action icons are laid on the kit's board ({laid.Length})");
        var strip = AreaGameBarPanel.ColumnMenuPlan(GetViewport().GetVisibleRect().Size)!.Layout.Column.BottomStrip;
        for (var i = 0; i < 2; i++)
        {
            var (x, y) = IconSeats.Recent(i, strip);
            require((bar.GetGlobalTransformWithCanvas() * laid[i].Rect.GetCenter()).DistanceTo(new((float)x, (float)y)) < 0.05f, $"[{tag}] the recent-action icon {i} stands at {x:0.00}, {y:0.00}");
        }
        bar.Bind(bar._look! with { Recent = [null, null] });
        await frames(1);
    }
}
