using Arcanum.Data.Technology;
using Arcanum.Presentation;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-3352: the schematic window's two list tabs (art 6), its assemble button's dome (357) and the button's wells (358 to 360), from the kit together or not at all (SteamwovenKitTable.SchematicButtonArts, SchematicWellArts).

    /// <summary>The window's three round buttons: a name, the art and the art's place.</summary>
    private static IEnumerable<(string Name, int Art, (int X, int Y) Place)> SchematicRounds() =>
    [
        ("learned", AreaSchematicWindowLayout.ListTabArt, AreaSchematicWindowLayout.ListTab(false)), ("found", AreaSchematicWindowLayout.ListTabArt, AreaSchematicWindowLayout.ListTab(true)),
        ("assemble", AreaSchematicWindowLayout.AssembleArt, AreaSchematicWindowLayout.Assemble),
    ];

    /// <summary>
    /// ARC-UI-3352: the schematic window over the synthetic kit: the tabs and the dome are the kit's in every look at the arts' places (the arts have no hover frame, so a hovered button keeps its rest face), the tabs alone cast the shadow, and each
    /// state of the assemble button draws its wells, 359 and 360 through the point-sampled layer. With <paramref name="withoutPart"/> (a set lacking the named part) every one of them is the art's own frame; <paramref name="restore"/> brings the set back.
    /// </summary>
    private async Task CheckKitSchematicControlsAsync(string tag, Action<string> withoutPart, Action restore, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        OpenSchematics(); await frames(6);
        require(SchematicsOpen && _schematicsPanel?.View is not null, $"[{tag}] the schematic window opens for the check of its controls");
        var window = _schematicsPanel!._artView;
        var view = _schematicsPanel.View!;
        async Task<Color> PixelAsync(float x, float y)
        {
            window.QueueRedraw();
            await frames(3);
            using var shot = GetViewport().GetTexture().GetImage();
            var at = window.PointForSelfTest(x, y) * (new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size);
            return shot.GetPixel(Math.Clamp((int)at.X, 0, shot.GetWidth() - 1), Math.Clamp((int)at.Y, 0, shot.GetHeight() - 1));
        }
        var rounds = SchematicRounds().ToArray();
        var away = new Vector2(300, 200);
        window._GuiInput(BigMotion(away));
        await frames(3);
        var parts = window._rings.PartsForSelfTest();
        require(window._kitControls && parts.Select(part => part.Art).SequenceEqual(rounds.Select(round => round.Art)), $"[{tag}] the list tabs and the assemble dome are the kit's (got {string.Join(",", parts.Select(part => part.Art))})");
        require(!window.OwnFaceArtsForSelfTest().Intersect(SteamwovenKitTable.SchematicButtonArts).Any(), $"[{tag}] no list tab and no dome is drawn from its art");
        for (var i = 0; i < rounds.Length; i++)
        {
            var part = AreaKitRoundParts.Of(rounds[i].Art)!.Value;
            var reach = rounds[i].Art == AreaSchematicWindowLayout.ListTabArt ? AreaSchematicWindowView.TabReach : 0;
            require(parts[i].Rect.IsEqualApprox(new Rect2(rounds[i].Place.X - reach, rounds[i].Place.Y - reach, part.Width, part.Height)), $"[{tag}] the {rounds[i].Name} button stands at its art's place (got {parts[i].Rect})");
        }
        require(window._rings.ShadowsForSelfTest().Select(shadow => shadow.Art).SequenceEqual([AreaSchematicWindowLayout.ListTabArt, AreaSchematicWindowLayout.ListTabArt]), $"[{tag}] the two list tabs alone cast a shadow");
        foreach (var (name, art, place) in rounds)
        {
            var part = AreaKitRoundParts.Of(art)!.Value;
            var middle = new Vector2(place.X + part.Cx, place.Y + part.Cy);
            foreach (var look in new[] { "idle", "hover", "pressed" })
            {
                window._GuiInput(BigMotion(look == "idle" ? away : middle));
                if (look == "pressed")
                {
                    // A list tab acts on its press and the window renders again, with the hover of the real pointer: the motion puts the check's pointer back.
                    window._GuiInput(BigClick(middle, true));
                    await frames(2);
                    window._GuiInput(BigMotion(middle));
                }
                // The synthetic picture of the wells is flat over its whole band, the dome's middle too: the dome is read above the band.
                var got = await PixelAsync(middle.X, middle.Y - (art == AreaSchematicWindowLayout.AssembleArt ? 17 : 0));
                require(KitLookCapture || Near(got, look == "pressed" ? KitRingPressed : KitRing), $"[{tag}] the {name} button in the look {look} is the kit's face (got {got})");
            }
            window._GuiInput(BigMotion(away));
            window._GuiInput(BigClick(away, false));
        }
        foreach (var button in Enum.GetValues<AssemblyButton>())
        {
            window.Render(view with { Button = button });
            var well = AreaSchematicWindowLayout.FaceArt(button);
            // The middle of the left well.
            var got = await PixelAsync(AreaSchematicWindowLayout.AssembleFaceAt.X + 11, AreaSchematicWindowLayout.AssembleFaceAt.Y + 11);
            var (cells, faces) = (window._kitCells.ShownForSelfTest(), window.KitFacesForSelfTest().Where(face => SteamwovenKitTable.SchematicWellArts.Contains(face.Art)).ToList());
            var item = cells.Concat(faces).ToList();
            require(item.Count == 1 && item[0].Art == well && cells.Count == (SteamwovenKitTable.IsPointSampled(well) ? 1 : 0), $"[{tag}] the wells of {button} are art {well}'s kit face in the layer of its filter (got {string.Join(",", item.Select(face => face.Art))}, point-sampled {cells.Count})");
            require(item[0].Rect == new Rect2(AreaSchematicWindowLayout.AssembleFaceAt.X, AreaSchematicWindowLayout.AssembleFaceAt.Y, 117, 22), $"[{tag}] the wells of {button} stand at the art's place (got {item[0].Rect})");
            require(KitLookCapture || Near(got, KitFace), $"[{tag}] the wells of {button} are the kit part's colour (got {got})");
        }
        require(window._kitCells.TextureFilter == CanvasItem.TextureFilterEnum.Nearest && window._kitFaces.TextureFilter == CanvasItem.TextureFilterEnum.Linear, $"[{tag}] the cells are point-sampled, the other faces linear");
        foreach (var gone in new[] { "plate.bgrn_but", "plate.bgrn_but_pressed", "plate.combinebutt_pressed", "picture.combineindicator1", "picture.combineindicator3" })
        {
            withoutPart(gone);
            window.Render(view with { Button = AssemblyButton.ItemMissing });
            var got = await PixelAsync(AreaSchematicWindowLayout.Assemble.X + 25.5f, AreaSchematicWindowLayout.Assemble.Y + 8.5f);
            require(!window._kitControls && window._rings.PartsForSelfTest().Count == 0 && window._kitCells.ShownForSelfTest().Count == 0 && !Near(got, KitRing)
                && SteamwovenKitTable.SchematicButtonArts.All(window.OwnFaceArtsForSelfTest().Contains), $"[{tag}] without {gone} the window draws the arts of all its controls (dome {got})");
        }
        restore();
        await PixelAsync(0, 0);
        require(window._kitControls, $"[{tag}] the whole set back, the controls are the kit's again");
        await CheckKitComponentOverlaysAsync(tag, window, view, withoutPart, restore, panel, frames, PixelAsync, require);
        CloseSchematicsByPlayer(); await frames(4);
        GD.Print($"ARC-UI-3352 steamwoven {tag} schematic controls checked");
    }

    /// <summary>The page with its first component in the pack or not (<paramref name="first"/>) and its second (<paramref name="second"/>), both within the crafter's expertise; a page without components gets two without a picture.</summary>
    private static AreaSchematicsView WithComponents(AreaSchematicsView view, bool first, bool second) => view with
    {
        Component1 = (view.Component1 ?? new AreaSchematicSlot(0, 0, false, true, 0, 0)) with { Found = first, ExpertiseOk = true },
        Component2 = (view.Component2 ?? new AreaSchematicSlot(0, 0, false, true, 0, 0)) with { Found = second, ExpertiseOk = true },
    };

    /// <summary>How dark the inner line stands at the left, right, top and bottom of each component box: the least blue (0 to 255, averaged along the side) from just inside the box to one unit outside it.</summary>
    private double[] ComponentBoxLines(AreaSchematicWindowView view)
    {
        using var shot = GetViewport().GetTexture().GetImage();
        var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
        Vector2 At(float x, float y) => view.PointForSelfTest(x, y) * ratio;
        double Least(float from, float to, float start, float end, bool row)
        {
            var (a, b) = (row ? At(start, from) : At(from, start), row ? At(end, to) : At(to, end));
            var across = row ? (From: (int)MathF.Floor(a.Y), To: (int)MathF.Floor(b.Y)) : (From: (int)MathF.Floor(a.X), To: (int)MathF.Floor(b.X));
            var along = row ? (From: (int)a.X, To: (int)b.X) : (From: (int)a.Y, To: (int)b.Y);
            return Enumerable.Range(across.From, across.To - across.From + 1).Min(i => Enumerable.Range(along.From, along.To - along.From).Average(j => 255.0 * (row ? shot.GetPixel(j, i) : shot.GetPixel(i, j)).B));
        }
        return [.. new[] { 0, 1 }.SelectMany(slot =>
        {
            var corner = AreaSchematicWindowLayout.Slot(slot);
            var (x, y, width, height) = SteamwovenKitTable.ComponentOverlayPlace(corner.X, corner.Y);
            const float In = .2f, Out = 1f, End = 8;
            return new[]
            {
                Least(x - Out, x + In, y + End, y + height - End, false), Least(x + width - In, x + width + Out, y + End, y + height - End, false),
                Least(y - Out, y + In, x + End, x + width - End, true), Least(y + height - In, y + height + Out, x + End, x + width - End, true),
            };
        })];
    }

    /// <summary>The page with the catalogue's first record: its picture, texts and its two components with their items, whatever the hero has learned.</summary>
    private AreaSchematicsView RecordPage(AreaSchematicsView view)
    {
        if (_schematicData?.Data is not { } data || data.Catalog.Records.Count == 0) throw new InvalidOperationException("the schematic catalogue has no record to show");
        var record = data.Catalog.Records[0];
        AreaSchematicSlot Slot(SchematicAlternatives alternatives)
        {
            var prototype = alternatives.Bases[0] + SchematicAlternatives.PrototypeOffset;
            var facts = data.Facts(prototype);
            return new(prototype, data.Kind(prototype)?.Description ?? 0, false, true, facts?.Complexity ?? 0, facts?.Discipline ?? -1);
        }
        return view with
        {
            RecordArt = record.Art, Name = AreaSchematics.CatalogText(data, record.NameText, AreaHoverIndex.TextProfile), Description = AreaSchematics.CatalogText(data, record.DescriptionText, AreaHoverIndex.TextProfile),
            Component1 = Slot(record.Component1), Component2 = Slot(record.Component2), Product = Slot(record.Product),
        };
    }

    /// <summary>
    /// The red and the green sheet of the two component boxes over the synthetic kit: both are the kit's parts between the lines of the drawn box; with one of the two parts missing both are the arts at the slot's corner, and a component beyond
    /// the crafter's expertise has neither.
    /// </summary>
    private async Task CheckKitComponentOverlaysAsync(string tag, AreaSchematicWindowView window, AreaSchematicsView view, Action<string> withoutPart, Action restore, AreaGameBarPanel panel, Func<int, Task> frames, Func<float, float, Task<Color>> pixel, Action<bool, string> require)
    {
        async Task CheckAsync(bool kit, string set)
        {
            panel.Relayout();
            window.Render(WithComponents(view, false, true));
            await frames(3);
            var got = await pixel(579 + 1.5f, 181 + 65.5f);
            var drawn = window._overlaysDrawn.ToArray();
            require(drawn.Select(sheet => sheet.Art).SequenceEqual([AreaSchematicWindowLayout.MissingOverlayArt, AreaSchematicWindowLayout.FoundOverlayArt]) && drawn.All(sheet => sheet.Kit == kit),
                $"[{tag}] the two component boxes draw the missing and the found sheet from the {(kit ? "kit" : "arts")} ({set}; got {string.Join(", ", drawn)})");
            for (var slot = 0; slot < 2; slot++)
            {
                var corner = AreaSchematicWindowLayout.Slot(slot);
                var place = SteamwovenKitTable.ComponentOverlayPlace(corner.X, corner.Y);
                var wanted = kit ? new Rect2(place.X, place.Y, place.Width, place.Height) : new Rect2(corner.X, corner.Y, corner.Width, corner.Height);
                require(drawn[slot].Rect.IsEqualApprox(wanted), $"[{tag}] the sheet of box {slot} lies at {wanted} ({set}; got {drawn[slot].Rect})");
            }
            require(KitLookCapture || Near(got, KitHardware) == kit, $"[{tag}] the first box is {(kit ? "" : "not ")}the kit part's colour ({set}; got {got})");
        }
        await CheckAsync(true, "the whole set");
        window.Render(WithComponents(view, true, true) with { Component1 = new AreaSchematicSlot(0, 0, true, false, 0, 0) });
        await frames(3);
        require(window._overlaysDrawn.Count == 1, $"[{tag}] a component beyond the crafter's expertise has no sheet (got {window._overlaysDrawn.Count})");
        foreach (var gone in SteamwovenKitTable.ComponentOverlays.Values)
        {
            withoutPart(gone);
            await CheckAsync(false, "without " + gone);
        }
        restore();
        await CheckAsync(true, "the whole set back");
    }

    /// <summary>
    /// The variant "schematic" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS), with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE: the list tabs and the assemble dome in the three states and the three pictures of the wells and the two component boxes with both components missing and with both found at each size
    /// of ARC_STEAMWOVEN_SIZES, "now" = the arts' own frames; the look "shadow" of the dome is the kit's with the round-part shadow of the rule, which the table leaves out, and the look "smooth" of the wells 359 and 360 is the linear filter. Whole windows with the wells.
    /// </summary>
    private async Task CaptureSchematicControlsAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(BigButtonsOn && _areaSession is not null, "the variant schematic needs ARC_STEAMWOVEN_BIGBUTTONS=1 and a session");
        var hudWasShown = _hud?.Visible ?? false;
        if (_hud is not null) _hud.Visible = false;
        try
        {
            foreach (var size in SteamwovenSizes())
            {
                window.ContentScaleSize = size;
                await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                panel.Relayout();
                OpenSchematics(); await frames(6);
                require(SchematicsOpen && _schematicsPanel?.View is not null, "the schematic window opened");
                var view = _schematicsPanel!._artView;
                var shown = _schematicsPanel.View! with { Page = 1, Pages = 3 };
                BigButtonTarget Target(string name, int art, Rect2 units, string[] looks) =>
                    new("schematic", name, art, units, point => view.GetGlobalTransformWithCanvas() * point, at => view._GuiInput(BigMotion(at)), (at, on) => { view._GuiInput(BigClick(at, on)); view._GuiInput(BigMotion(at)); }, () => { view.Place(); view.QueueRedraw(); })
                    {
                        Looks = looks, Margin = 14,
                        Posed = async look =>
                        {
                            if (look == "original") { view._kitCells.TextureFilter = CanvasItem.TextureFilterEnum.Nearest; return; }
                            require(view._kitControls == (look != "now"), $"the schematic window's controls are {(look == "now" ? "the arts' own frames" : "the kit's")} in the look {look}");
                            // The look "smooth": the point-sampled wells with the linear filter of the other faces.
                            view._kitCells.TextureFilter = look == "smooth" ? CanvasItem.TextureFilterEnum.Linear : CanvasItem.TextureFilterEnum.Nearest;
                            if (look == "smooth") await frames(2);
                            if (look != "shadow") return;
                            bool Cast() => view._rings.ShadowsForSelfTest().Any(shadow => shadow.Art == art);
                            async Task PutAsync() { view._rings.CastShadowsForSelfTest([art]); await frames(2); }
                            await PutAsync();
                            for (long until = 0; !Cast() && SmokeWaiting(ref until);) await PutAsync();
                            require(Cast(), "the dome casts the shadow of the choice");
                        },
                    };
                string[] three = ["after", "now", "original"];
                // Rendered once a target: a render finds the part under the real pointer again and would drop the hover and the press of the picture.
                view.Render(shown with { Button = AssemblyButton.CanAssemble });
                foreach (var (name, art, place) in SchematicRounds())
                {
                    var part = AreaKitRoundParts.Of(art)!.Value;
                    await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, panel, Target(name, art, new Rect2(place.X, place.Y, part.Width, part.Height), name == "assemble" ? ["after", "shadow", "now", "original"] : three), frames, require);
                }
                foreach (var button in Enum.GetValues<AssemblyButton>())
                {
                    var art = AreaSchematicWindowLayout.FaceArt(button);
                    var units = new Rect2(AreaSchematicWindowLayout.AssembleFaceAt.X, AreaSchematicWindowLayout.AssembleFaceAt.Y, 117, 22);
                    view.Render(shown with { Button = button });
                    await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, panel, Target($"wells{art}", art, units, SteamwovenKitTable.IsPointSampled(art) ? ["after", "smooth", "now", "original"] : three), frames, require, ["idle"], whole: true);
                }
                foreach (var found in new[] { false, true })
                {
                    var corner = AreaSchematicWindowLayout.Slot(0);
                    double[]? lines = null;
                    view.Render(WithComponents(RecordPage(shown), found, found) with { Button = found ? AssemblyButton.CanAssemble : AssemblyButton.ItemMissing });
                    await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, panel, new("schematic", found ? "boxes-found" : "boxes-missing", 0, new Rect2(corner.X, corner.Y, corner.Width, 96 + corner.Height), point => view.GetGlobalTransformWithCanvas() * point, _ => { }, (_, _) => { }, () => { view.Place(); view.QueueRedraw(); })
                    {
                        Posed = async look =>
                        {
                            // "now": the kit without the two sheets, as a set that lacks them publishes.
                            if (look == "now") foreach (var id in SteamwovenKitTable.ComponentOverlays.Values) AreaKitFixtures.Held.Remove(id);
                            view.QueueRedraw();
                            await frames(3);
                            require(view._overlaysDrawn.Count == 2 && view._overlaysDrawn.All(sheet => sheet.Kit == (look == "after")), $"the component boxes of the look {look} are the {(look == "after" ? "kit's" : "arts' own")} sheets (got {string.Join(", ", view._overlaysDrawn)})");
                            if (found || look == "original") return;
                            // Without the two sheets the arts lie there, which reach at most a fifth of a unit into the line; the sheet may not cover more of it.
                            var seen = ComponentBoxLines(view);
                            if (look == "after") { lines = seen; return; }
                            GD.Print($"{size} component box lines, blue of 255 (left, right, top, bottom of box 1, then box 2): under the sheets {string.Join(" ", lines!.Select(line => line.ToString("F0")))}, without them {string.Join(" ", seen.Select(line => line.ToString("F0")))}");
                            require(lines!.Zip(seen).All(pair => pair.First <= pair.Second + 25), $"the red sheets leave the inner line of both boxes at {size} (blue with them {string.Join(" ", lines!.Select(line => line.ToString("F0")))}, without {string.Join(" ", seen.Select(line => line.ToString("F0")))})");
                        },
                    }, frames, require, ["idle"], whole: true);
                }
                await CaptureSchematicRecordsAsync(size, panel, view, shown, frames, require);
                CloseSchematicsByPlayer();
                await frames(3);
                await CaptureMapNoteLooksAsync(size, panel, frames, require);
            }
        }
        finally { if (_hud is not null) _hud.Visible = hudWasShown; }
    }
}
