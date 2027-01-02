using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Objects;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Session.Launcher;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// A part of the stage "pad-turn": a man, a low beast and the largest creature of the module's prototypes stand beside the hero, and each style of a target and of a spell on one creature is drawn at their own pictures: right over the
    /// body and under what stands before it, without the ring, gone from the last one in the frame another is chosen. With a window the foil is seen to change no pixel beside the picture. With ARC_PAD_TURN_CAPTURE it saves every style on each
    /// creature from both sides, at rest and in the middle of its motion; ARC_PAD_TURN_TARGETS=few saves the man alone. They are gone afterwards.
    /// </summary>
    private async Task PadFightTargetsAsync(string look, GameSessionOwner session, Func<int, Task> go, Func<JoyButton, Task> press, Func<string, Task> picture, bool capture)
    {
        var (turn, world, canvas, settings, slot) = (_pad.Turn, _pad._world, _canvas!, _launcherSettings, session.QueryHotkeys().Entries[0]);
        var (hero, marker) = (ActorCell()!.Value, turn.Choice.Marker);
        var made = new List<(string What, bool Right, string Entity, AreaObjectKey Key)>();
        void Style(FightMark mark, string style) => _launcherSettings = _launcherSettings with { FightMarks = _launcherSettings.FightMarks.With(mark, style) };
        async Task Aim(AreaObjectKey key)
        {
            // frames: each round is one frame of the stage, in which the things in view are read anew
            for (var i = 0; i < 20 && world.Meant?.Thing.Key != key; i++)
            {
                if (world.Things.FirstOrDefault(thing => thing.Key == key) is { Name: not null } thing) world.Choose(thing, hero);
                await go(1);
            }
            PadTurnRequire(turn.View is { Marks.Target.Foe: true } && world.Meant?.Thing.Key == key, $"{look}: the creature is the target of a blow: {turn.View?.Marks.Target}, {world.Meant}");
        }
        void Over(AreaObjectKey key, string style, string when)
        {
            var (marks, item) = (turn.MarksForSelfTest!, canvas.DrawnBody(key));
            PadTurnRequire(marks.DrawnTarget == (style, string.Empty) && item is not null, $"{look}: {when} the target is drawn in {style}: {marks.DrawnTarget}");
            var bodies = marks.Bodies;
            PadTurnRequire(style switch
            {
                PadFightTargets.Foil or PadFightTargets.Tintype => bodies.AtBodies.Count == 1 && bodies.AtBodies[0].Over.Item == item && bodies.AtBodies[0].Node.GetIndex() == item!.GetIndex() + 1,
                PadFightTargets.Darkroom => bodies.Lit?.Item == item && bodies.Behind.Visible && bodies.Behind.GetIndex() == item!.GetIndex() - 1 && bodies.AtBodies.All(mark => mark.Node.GetIndex() == mark.Over.Item!.GetIndex() + 1),
                PadFightTargets.Burnt => bodies.AtBodies.Count == 0 && marks.Shadow.Visible && marks.Shadow.Position.IsEqualApprox(turn.Marks.Body(turn.Marks.NameOf(key))!.Foot),
                // It lies at the foot, or in the plate where the plate finds no place at its end.
                _ => bodies.AtBodies.Count == 0 && !bodies.Behind.Visible && (_pad.Layers.Top.Elements().Any(element => element.Picture == PadTargetPlate.BladePicture)
                    || bodies.Over.Visible && bodies.Over.Position.IsEqualApprox(turn.Marks.Body(turn.Marks.NameOf(key))!.Foot)),
            } && marks.Shadow.Visible == (style == PadFightTargets.Burnt), $"{look}: {when} the marks of {style} lie right at the body: {string.Join(", ", bodies.AtBodies.Select(mark => $"{mark.Node.Name} {mark.Node.GetIndex()} at {mark.Over.Item?.GetIndex()}"))}, body {item!.GetIndex()}, behind {bodies.Behind.GetIndex()}");
            PadTurnRequire(style != PadFightTargets.Burnt || turn.View!.Target.Shadow is { } lies && _pad.Layers.Top.Elements() is { Count: > 0 } plate && !plate.Any(element => PadPlate.Meet(element.Box, lies)),
                $"{look}: {when} the plate leaves the second shadow free: {Short(turn.View!.Target.Shadow)}, plate {string.Join(" ", _pad.Layers.Top.Elements().Select(element => Short(element.Box)))}, body {Short(turn.View.Target.Body)}, free {Short(world.Free)}, kept {string.Join(" ", world.KeepInView.Select(box => Short(box)))}");
            static string Short(PadBox? box) => box is { } at ? $"{at.X:0}:{at.Y:0}-{at.Right:0}:{at.Bottom:0}" : "none";
            PadTurnRequire(canvas.AreaRing is null && !_pad.Layers.Top.Elements().Any(element => element.Kind == PadElementKind.Ring), $"{look}: {when} no ring is drawn beside the style");
        }
        try
        {
            var few = System.Environment.GetEnvironmentVariable("ARC_PAD_TURN_TARGETS") == "few";
            foreach (var (what, number) in PadFightCreatures())
                foreach (var right in new[] { true, false })
                {
                    if (few && what != "man") continue;
                    // To the right on the screen is back along the first axis and on along the second.
                    AreaObjectKey? key = null;
                    string entity = string.Empty;
                    foreach (var (far, down) in what == "huge" ? new[] { (4, -2), (4, 2), (5, 0) } : what == "wolf" ? [(3, 0), (4, 0), (2, 0)] : [(2, -1), (3, -1), (2, -2)])
                    {
                        var side = right ? far : -far;
                        var cell = new CellCoord((int)hero.X - side + down, (int)hero.Y + side + down);
                        if (session.CreateObject(session.Version, SessionCreatedKind.Critter, number, new(CurrentAreaMap), cell).Object is not { } critter) continue;
                        await go(6);
                        entity = critter.Entity;
                        key = AreaAiHostNow()?.Scene.Npcs.FirstOrDefault(npc => npc.Entity == entity)?.Row.Key;
                        if (key is { } there && turn.Marks.Body(turn.Marks.NameOf(there)) is { Figure: not null }) break;
                        session.DestroyCreatedObject(session.Version, entity);
                        key = null;
                    }
                    PadTurnRequire(key is not null, $"{look}: a {what} of the prototype {number} stands beside the hero");
                    AreaAiHostNow()!.Face(entity, Arcanum.Simulation.Ai.AiSchedulerRules.Pc);
                    made.Add((what, right, entity, key!.Value));
                }
            await go(4);
            foreach (var (what, right, _, key) in made.Where(one => one.What == "wolf"))
                PadTurnRequire(turn.Marks.Body(turn.Marks.NameOf(key)) is { Figure.Low: true }, $"{look}: the wolf {(right ? "right" : "left")} of the hero is wider than tall: {turn.Marks.Body(turn.Marks.NameOf(key))?.Figure}");
            PadTurnRequire(turn.Acts, $"{look}: the turn is the hero's still");

            var (first, second) = (made[0].Key, made[1].Key);
            await Aim(first);
            if (DisplayServer.GetName() != "headless") await PadFightFoilPixelsAsync(look, first, second, go);
            foreach (var style in FightMarksChoice.StylesOf(FightMark.Target))
            {
                Style(FightMark.Target, style);
                // Each creature on each side, and from one to the next.
                await Aim(made[^1].Key); await go(2);
                var last = made[^1].Key;
                foreach (var (what, right, _, key) in made)
                {
                    world.Choose(world.Things.First(thing => thing.Key == key), hero);
                    await go(1);
                    Over(key, style, $"the {what} {(right ? "right" : "left")} of the hero, in the frame it is chosen,");
                    PadTurnRequire(turn.MarksForSelfTest!.Bodies.AtBodies.All(mark => mark.Over.Item != canvas.DrawnBody(last)) || style == PadFightTargets.Darkroom, $"{look}: nothing of {style} is left at the last one");
                    await go(1);
                    Over(key, style, $"the {what} {(right ? "right" : "left")} of the hero, at rest,");
                    last = key;
                }
            }
            Style(FightMark.Target, FightMarksChoice.Workshop[FightMark.Target]);

            // One that is meant while nothing draws it: the blade at its cell, and nothing of it once it is dropped.
            async Task NoBodyAsync()
            {
                var (marks, scene, cell) = (turn.MarksForSelfTest!, turn.Marks, world.ChartCell(hero));
                scene.HeldForSelfTest = true;
                marks.Clear();
                marks.Show(new() { Target = new("nobody", cell, Foe: true) }, FightMarksChoice.Workshop with { Motion = FightMarksMotion.Off }, PadThemes.Wood, ViewerPadWorld.Middle, 0, scene, PadBladeSide.Right);
                PadTurnRequire(marks.DrawnTarget == (PadFightTargets.Blade, PadFightTargets.NoPicture) && marks.Bodies.Over.Visible && marks.Bodies.Over.Position.IsEqualApprox(ViewerPadWorld.Middle(cell)),
                    $"{look}: without a body the blade points at the place: {marks.DrawnTarget}, {marks.Bodies.Over.Visible}, {marks.Bodies.Over.Position}");
                PadTurnRequire(!marks.Shadow.Holds && marks.Bodies.Paints.All(node => !node.Holds), $"{look}: what is not shown holds no picture");
                marks.DropTarget();
                PadTurnRequire(marks.DrawnTarget == (string.Empty, string.Empty) && !marks.Bodies.Over.Visible, $"{look}: nothing of a dropped target is drawn");
                // At rest, with the same reach and no way: the ground is lit again in the next picture.
                var (reach, dark) = (new PadFightReach(cell, new Dictionary<CellCoord, PadFightCell> { [cell] = new(0, false) }), FightMarksChoice.Workshop.With(FightMark.Target, PadFightTargets.Darkroom) with { Motion = FightMarksMotion.Off });
                void Lit(PadFightTarget? target, double wanted)
                {
                    marks.Show(new() { Reach = reach, Target = target }, dark, PadThemes.Wood, ViewerPadWorld.Middle, 0, scene);
                    PadTurnRequire(marks.LitForSelfTest == wanted, $"{look}: the reach has {wanted} of its light: {marks.LitForSelfTest}");
                }
                marks.Clear();
                for (var i = 0; i < 3; i++) Lit(new("nobody", cell, Foe: true), PadFightTable.Standard.LightUnderDarkroom);
                marks.DropTarget();
                Lit(null, 1);
                marks.Clear();
                scene.HeldForSelfTest = false;
                await go(2);
            }

            // He falls while he is the target: in the frame in which the pad lets him go his body has no mark.
            async Task FallAsync()
            {
                var (_, _, entity, key) = made[^1];
                await Aim(key); await go(2);
                Over(key, PadFightTargets.Foil, "before it falls");
                session.ApplyDamage(session.Version, _combatHost!.Build(session, CurrentAreaMap, entity).Combat!.Target, new Arcanum.Simulation.Combat.LifeDamage { HitPoints = 1000 });
                // frames: each round is one frame as it is drawn, until his mark is gone or he is meant no more, whichever is first: in that one all of it is gone.
                for (var i = 0; i < 20 && world.Meant?.Thing.Key == key && turn.MarksForSelfTest!.DrawnTarget.Style.Length > 0; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                PadTurnRequire(world.Target is null && _pad.MarkedTarget is null && canvas.AreaRing is null && turn.View is { OnGround: true, Attacks: false, Target.Name.Length: 0 } && _pad.Layers.Top.Elements().All(element => element.Kind != PadElementKind.Ring && element.Id is not ("name" or "picture")),
                    $"{look}: in the frame he is let go he has no ring and no plate: {world.Target}, {turn.View?.Target}, {string.Join(", ", _pad.Layers.Top.Elements().Select(element => element.Id))}");
                PadTurnRequire(world.Meant?.Thing.Key != key && turn.MarksForSelfTest!.Bodies.AtBodies.Count == 0 && turn.MarksForSelfTest.DrawnTarget.Style.Length == 0, $"{look}: nothing is drawn at one that fell: {turn.MarksForSelfTest!.DrawnTarget}");
            }

            // The spell with the slot, as the player opens it: harm for the first, strength for the hero and the man.
            const int harm = 33, strength = 15;
            async Task Spell(int spell, AreaObjectKey? at, Func<string, Task> then)
            {
                session.AssignHotkey(session.Version, 0, HotkeyEntry.ForSpell(spell));
                await go(2);
                ((IViewerPadSlotsPort)this).PressSlot(0); await go(3);
                PadTurnRequire(_pad.Layers.Top is PadChoicePage, $"{look}: the choice for the spell {spell} is open");
                // frames: each round is one step to another one that fits
                for (var i = 0; i < 30 && _pad._choice.AimForSelfTest.Thing?.Key != at; i++) { _pad._choice.Step(1); await go(1); }
                PadTurnRequire(_pad._choice.AimForSelfTest is { Thing: { } aimed } && aimed.Key == at, $"{look}: the spell {spell} is meant for him: {_pad._choice.AimForSelfTest}");
                foreach (var style in FightMarksChoice.StylesOf(FightMark.Spell)) { Style(FightMark.Spell, style); await go(4); await then(style); }
                await press(JoyButton.B); await go(4);
                Style(FightMark.Spell, FightMarksChoice.Workshop[FightMark.Spell]);
            }
            Task Seen(bool helps, bool self)
            {
                var (marks, shown) = (turn.MarksForSelfTest!, _pad._choice.View!.Marks);
                PadTurnRequire(shown is { Spell: { } cast } && cast.Friend == helps && (cast.Cell == cast.From) == self && (shown.Target is null) == helps && marks.Bodies.Over.Visible && canvas.AreaRing is null
                    && marks.Bodies.Over.GetIndex() > canvas.StandingBodies().Last().GetIndex(), $"{look}: the spell is drawn over all that stands: {shown?.Spell}");
                return Task.CompletedTask;
            }
            foreach (var (_, _, _, key) in made) await Spell(harm, key, _ => Seen(helps: false, self: false));
            await Spell(strength, first, _ => Seen(helps: true, self: false));
            await Spell(strength, null, _ => Seen(helps: true, self: true));

            await NoBodyAsync();
            if (!capture) { await FallAsync(); return; }
            foreach (var (what, right, _, key) in made)
            {
                var name = $"target-{what}-{(right ? "right" : "left")}";
                // The middle of the motion on one side is enough: the other is its mirror.
                async Task Both(string style, Func<Task> again)
                {
                    await go(10); await picture($"{name}-{style}");
                    if (!right) return;
                    turn.Marks.Drawer!.Clear();
                    // A frame of this stage is a twentieth of a second: the second one is in the middle of the motion.
                    // A longer one is there a frame later.
                    await go(style[..2] is PadFightTargets.Foil or "33" ? 3 : 2); await picture($"{name}-{style}-motion");
                    await again();
                }
                foreach (var style in FightMarksChoice.StylesOf(FightMark.Target)) { Style(FightMark.Target, style); await Aim(key); await Both(style, () => go(4)); }
                Style(FightMark.Target, FightMarksChoice.Workshop[FightMark.Target]);
                await Spell(harm, key, style => Both(style + "-harm", () => go(4)));
                if (what == "man") await Spell(strength, key, style => Both(style + "-help", () => go(4)));
            }
            if (System.Environment.GetEnvironmentVariable("ARC_PAD_TURN_COPY") == "1") await PadFightCopyCostAsync();
        }
        finally
        {
            session.AssignHotkey(session.Version, 0, slot);
            (_launcherSettings, turn.Marks.HeldForSelfTest) = (settings, false);
            world.Drop();
            foreach (var (_, _, entity, _) in made) session.DestroyCreatedObject(session.Version, entity);
            await go(6);
            // The fight of the stage goes on with the marker it had.
            turn.Choice.Marker = marker;
            await go(6);
        }
    }

    private (string What, int Number)[]? _padFightCreatures;

    // A man, a wolf and the largest picture of all that stand: by the prototypes' own pictures, so no number of the data stands here.
    private (string What, int Number)[] PadFightCreatures()
    {
        if (_padFightCreatures is { } known) return known;
        var (area, read, names) = (_readyArea!, _createdPrototypeRead!, ExtraArt()!);
        var all = new List<(int Number, uint Class, PadFightFigure Figure)>();
        foreach (var number in _createdPrototypeNumbers)
        {
            if (ObjectSoundReader.ReadPrototype(read, number).Fields is not { } fields || fields.Type != Arcanum.Data.Combat.CombatFieldReader.NpcType || fields.CurrentArt >> 28 is not (2 or 12)) continue;
            if (fields.BlitFlags != 0 || fields.CurrentArt >> 28 == 2 && all.Any(one => one.Class == 2)) continue;
            if (AreaCreatedCritterArt.Load(fields.CurrentArt, area.ArtSources, names.MappedName) is not { Status: AreaCreatedCritterArtStatus.Ready, Pose.Frame: { } frame }
                || CreatedObjectRows.Critter(read, number, "oid:critter:1", area.Snapshot.RuntimeMap, 1, 1).Row is null) continue;
            if (PadFightFigure.Of(frame.Rgba, frame.Width, (0, 0, frame.Width, frame.Height), default, (frame.Width / 2, frame.Height), (1, 1)) is { } figure) all.Add((number, fields.CurrentArt >> 28, figure));
        }
        bool Wolf(int number) => ObjectSoundReader.ReadPrototype(read, number).Fields is { } fields && fields.CurrentArt >> 28 == 12 && names.MappedName(AreaMappingRole.MonsterNames, (int)(fields.CurrentArt >> 23 & 31)) == "wlf";
        (string, int)[] chosen = [("man", all.First(one => one.Class == 2).Number), ("wolf", all.First(one => Wolf(one.Number)).Number), ("huge", all.MaxBy(one => one.Figure.Width * one.Figure.Height).Number)];
        GD.Print("pad-turn creatures: " + string.Join(", ", chosen.Select(one => $"{one.Item1} {one.Item2}")));
        return _padFightCreatures = chosen;
    }

    // The foil lies inside the picture of the creature, and the creature it leaves has its own pixels again.
    private async Task PadFightFoilPixelsAsync(string look, AreaObjectKey first, AreaObjectKey second, Func<int, Task> go)
    {
        var (marks, canvas, scene) = (_pad.Turn.MarksForSelfTest!, _canvas!, _pad.Turn.Marks);
        async Task<Image> Shot(AreaObjectKey? key)
        {
            marks.Show(key is { } target ? new() { Target = new(scene.NameOf(target), default, Foe: true) } : null, FightMarksChoice.Workshop with { Motion = FightMarksMotion.Off }, PadThemes.Wood, ViewerPadWorld.Middle, 0, scene);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return GetViewport().GetTexture().GetImage();
        }
        scene.HeldForSelfTest = true;
        marks.Clear();
        using var without = await Shot(null);
        using var one = await Shot(first);
        using var other = await Shot(second);
        scene.HeldForSelfTest = false;
        var (transform, scale) = (AreaDrawItem.RasterTransform(GetViewport()), without.GetWidth() / GetViewport().GetVisibleRect().Size.X);
        (int Inside, int Beside) Changed(Image image, AreaObjectKey key)
        {
            var body = canvas.DrawnBody(key)!.Command!;
            var box = (transform * new Rect2(body.Destination.X, body.Destination.Y, body.Destination.Width, body.Destination.Height)).Grow(12);
            var (inside, beside) = (0, 0);
            for (var y = (int)box.Position.Y; y < box.End.Y; y++)
                for (var x = (int)box.Position.X; x < box.End.X; x++)
                {
                    if (x < 0 || y < 0 || x * scale >= image.GetWidth() || y * scale >= image.GetHeight()) continue;
                    if (image.GetPixel((int)(x * scale), (int)(y * scale)).IsEqualApprox(without.GetPixel((int)(x * scale), (int)(y * scale)))) continue;
                    // A pixel of the edge may be taken from the next texel.
                    var own = Enumerable.Range(-1, 3).Any(i => Enumerable.Range(-1, 3).Any(j => ((IViewerPadWorldPort)this).AreaAlphaAt(body, transform, x + i, y + j) != 0));
                    if (own) inside++; else beside++;
                }
            return (inside, beside);
        }
        if (System.Environment.GetEnvironmentVariable("ARC_PAD_TURN_CAPTURE") is { Length: > 0 } prefix) one.SavePng(System.IO.Path.GetFullPath(prefix + "-target-pixels.png"));
        var (mine, left) = (Changed(one, first), Changed(other, first));
        PadTurnRequire(mine is { Inside: > 300, Beside: 0 }, $"{look}: the foil changes the creature and nothing beside it: {mine}");
        PadTurnRequire(left == (0, 0), $"{look}: with another target the first one has its own pixels: {left}");
        GD.Print($"pad-turn {look}: the foil changes {mine.Inside} pixels of the creature and none beside it");
        marks.Clear();
        await go(2);
    }

    // What one copy of the screen for the worn finish costs: the length of a frame without it, with two numbers of copies of the whole view and two of a part, in turns, so that other work on the machine falls on all alike.
    // By the clock and not by the graphics unit's own times, which this driver does not give. A frame waits for the screen, so only copies enough to go past that wait tell the cost: it is the difference between the two numbers.
    private async Task PadFightCopyCostAsync()
    {
        const int rounds = 6, frames = 20, copies = 600;
        var size = GetViewport().GetVisibleRect().Size;
        var kinds = new (string Name, int Copies, Vector2 Part)[] { ("none", 0, size), ("whole view", copies / 2, size), ("whole view", copies, size), ("400 x 250", copies / 2, new(400, 250)), ("400 x 250", copies, new(400, 250)) };
        var times = kinds.Select(_ => new List<double>()).ToArray();
        var shader = new Shader { Code = "shader_type canvas_item;\nrender_mode unshaded;\nuniform sampler2D ground : hint_screen_texture, filter_nearest;\nvoid fragment() { COLOR = vec4(texture(ground, SCREEN_UV).rgb, 1.0); }" };
        var layer = new CanvasLayer { Layer = 1 };
        var pairs = Enumerable.Range(0, copies).Select(_ => (Copy: new BackBufferCopy(), Reader: new ColorRect { Size = new(4, 4), Material = new ShaderMaterial { Shader = shader } })).ToArray();
        foreach (var (copy, reader) in pairs) { layer.AddChild(copy); layer.AddChild(reader); }
        AddChild(layer);
        var vsync = DisplayServer.WindowGetVsyncMode();
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        for (var round = 0; round < rounds; round++)
            for (var kind = 0; kind < kinds.Length; kind++)
            {
                for (var i = 0; i < copies; i++)
                {
                    var (copy, reader) = pairs[i];
                    (copy.CopyMode, copy.Rect) = (BackBufferCopy.CopyModeEnum.Rect, new(Vector2.Zero, kinds[kind].Part));
                    copy.Visible = reader.Visible = i < kinds[kind].Copies;
                }
                for (var i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (var i = 0; i < frames; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                times[kind].Add(clock.Elapsed.TotalMilliseconds / frames);
            }
        DisplayServer.WindowSetVsyncMode(vsync);
        layer.QueueFree();
        // The middle round, so that one hitch of the machine is not in it.
        var middle = times.Select(all => all.Order().ElementAt(rounds / 2)).ToArray();
        static string Ms(double of) => of.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture);
        GD.Print($"pad-turn copy of the screen at {size}: " + string.Join(", ", kinds.Select((kind, i) => $"{kind.Copies} of {kind.Name} {Ms(middle[i])} ms a frame"))
            + $"; one of the whole view {Ms((middle[2] - middle[1]) / (copies / 2))} ms, one of 400 x 250 {Ms((middle[4] - middle[3]) / (copies / 2))} ms");
    }
}
