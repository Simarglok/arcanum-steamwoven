using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private const int ShieldOfProtectionSpell = 30;

    /// <summary>
    /// ARC-MAGIC-045 (E4-a2) native observation (stage "body-styles", only when named, with --hero, on a map window with the inventory active): the object flags a spell writes change how the first living NPC the
    /// AI host holds is drawn (<see cref="AreaBodyStyleRules"/>). Translucent (0x40) draws its body at constant alpha 128, shrunk (0x80) at half size about its hotspot and picked there only (ARC-INPUT-5724), don't-draw (0x100) not at all,
    /// invisible (0x200) not at all unless the hero detects invisible, then at alpha 128; clearing the flag draws it as before. Shield of Protection (spell 30) cast at it and a hit that reaches it plays the
    /// run spell's hit eye candy (entry 6 × 30 + 5, 0x459A30) through the eye-candy host. The flags are written through the session as a run's ObjFlag component does (the spell path is the cast stage's). The
    /// map's own state is left as it was. ARC_AREA_BODY_STYLES_CAPTURE=PREFIX saves the window plain, translucent, shrunk and hidden as PREFIX-plain.png, -translucent.png, -shrunk.png and -hidden.png,
    /// and the translucent body at night standing and moved as -night-standing.png and -night-moving.png.
    /// </summary>
    private async Task RunAreaBodyStylesStageAsync()
    {
        for (long until = 0; _areaSession?.QueryHero() is not null && (ExtraArt() is null || !InventoryActive) && SmokeWaiting(ref until);)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || !InventoryActive)
        { GD.Print("ARC-MAGIC-045 native-smoke body-styles SKIP (needs --hero, an area session and the inventory)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-MAGIC-045 body-styles smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_BODY_STYLES_SMOKE_FAILED");
        }
        if (HeroPoolPlace() is null) { GD.Print("ARC-MAGIC-045 native-smoke body-styles SKIP (the hero has no committed cell)"); return; }

        var aiBefore = _aiForSmoke;
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        _aiForSmoke = true;
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_BODY_STYLES_CAPTURE");
        async Task Settle(int frames = 3)
        {
            for (var i = 0; i < frames; i++)
            {
                TickAreaClock(_talkSmokeHostMs += 100);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                SyncAreaInventory(); FlushSpellLog(null); SyncAreaBodyStyles();
            }
        }
        async Task Shot(string name)
        {
            await Settle(3);
            if (capture is not { Length: > 0 }) return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (image is null || image.SavePng($"{capture}-{name}.png") != Error.Ok) throw new InvalidOperationException("AREA_BODY_STYLES_CAPTURE_FAILED " + name);
        }
        string? entity = null;
        var runs = new List<int>();
        var written = new List<(string Entity, SessionObjectFlagField Field, int Mask)>();
        void Write(string who, SessionObjectFlagField field, int mask, bool on)
        {
            var result = session.WriteObjectFlag(session.Version, who, field, mask, on);
            Require(result.Disposition is GameSessionDisposition.Changed or GameSessionDisposition.NoChange, $"the session wrote {field} 0x{mask:X} {(on ? "on" : "off")} on {who}: {result.Failure}");
            if (on) written.Add((who, field, mask));
        }
        try
        {
            for (long until = 0; (AreaAiHostNow() is null || SpellCasterNow() is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(AreaAiHostNow() is { } && SpellCasterNow() is not null, "the AI host and the cast host are built");
            var host = AreaAiHostNow()!;
            var candidates = host.Scene.Npcs.Where(n => n.Row.WorldX is not null && !session.QueryNpcDead(n.Entity)).Take(16).ToArray();
            // The hero is set beside the first of them that stands where it can be seen, drawn plain (or, when asked, plain but for the water it wades in).
            async Task<(AreaAiNpc Npc, AreaDrawCommand Body)?> Beside(IEnumerable<AreaAiNpc> from, bool wading)
            {
                if (_worldActor.Session is not AreaGridSession grid) return null;
                foreach (var candidate in from)
                {
                    var npcCell = LiveWorldCell(candidate.Row);
                    var place = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
                    try { AreaSmokePlace(place, AreaSmokeStandable(place, new(checked((int)(npcCell.X - grid.Chart.OriginX)), checked((int)(npcCell.Y - grid.Chart.OriginY))), 2)); }
                    catch (InvalidOperationException) { continue; }
                    PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                    await Settle(30);
                    if (session.QueryNpcDead(candidate.Entity)) continue;
                    var shown = _canvas!.AreaVisibleCommands.FirstOrDefault(c => c.Identity == candidate.Row.Key);
                    if (shown is null || shown.Hot is null || (wading ? shown.WadeRows == 0 || (shown with { WadeRows = 0 }).Blended : shown.Blended)) continue;
                    return (candidate, shown);
                }
                return null;
            }
            var (npc, plain) = await Beside(candidates, false) is { } found ? (found.Npc, found.Body) : ((AreaAiNpc?)null, (AreaDrawCommand?)null);
            if (npc is null || plain is null) { GD.Print($"ARC-MAGIC-045 native-smoke body-styles NONE (none of {candidates.Length} hosted NPCs is drawn plain with a hotspot beside the hero)"); return; }
            entity = npc.Entity;
            var key = npc.Row.Key;
            AreaDrawCommand? Drawn() => _canvas!.AreaVisibleCommands.FirstOrDefault(c => c.Identity == key);
            // The NPC idles, so its frame (and rectangle) changes between looks: sizes are compared as the drawn width over the frame's own width.
            static double Ratio(AreaDrawCommand c) => (double)c.Destination.Width / Math.Max(1, c.Source.Width);
            var plainRatio = Ratio(plain);
            GD.Print($"ARC-MAGIC-045 body-styles target={entity} key={key} size={plain.Destination.Width}x{plain.Destination.Height} hot={plain.Hot}");
            await Shot("plain");

            // Translucent: constant alpha, same rectangle.
            Write(entity, SessionObjectFlagField.Object, AreaBodyStyleRules.Translucent, true);
            await Settle(3);
            var translucent = Drawn();
            Require(translucent is { Alpha: AreaBodyStyleRules.TranslucentAlpha } && Math.Abs(Ratio(translucent) - plainRatio) < 0.05, $"translucent draws alpha 128 at the same scale ({translucent?.Alpha} {translucent?.Destination})");
            await Shot("translucent");
            Write(entity, SessionObjectFlagField.Object, AreaBodyStyleRules.Translucent, false);
            await Settle(3);
            Require(Drawn() is { Alpha: 255 } back && Math.Abs(Ratio(back) - plainRatio) < 0.05, "clearing translucent draws the body plain again");

            // ARC-INPUT-5724: over the opaque pixels of the full-size body, how many the pick answers for it outside and inside the half-size rectangle.
            (int Outside, int Inside, int Opaque, Vector2? Point) Picks(ulong mask = 0)
            {
                if ((AreaMovingCommands()?.FirstOrDefault(c => c.Identity == key) ?? HoverIndex()!.Bodies.FirstOrDefault(c => c.Identity == key)) is not { } whole) return default;
                var transform = AreaDrawItem.RasterTransform(GetViewport()); var size = GetViewport().GetVisibleRect().Size; var half = AreaBodyStyleRules.Shrink(whole);
                int outside = 0, inside = 0, opaque = 0; Vector2? point = null;
                for (var y = Math.Max(0, (int)(transform.Origin.Y + transform.Y.Y * whole.Destination.Y)); y < Math.Min(size.Y, transform.Origin.Y + transform.Y.Y * (whole.Destination.Y + whole.Destination.Height)); y++)
                for (var x = Math.Max(0, (int)(transform.Origin.X + transform.X.X * whole.Destination.X)); x < Math.Min(size.X, transform.Origin.X + transform.X.X * (whole.Destination.X + whole.Destination.Width)); x++)
                {
                    var p = new Vector2(x + .5f, y + .5f);
                    var hit = _hud?.Rect.HasPoint(p) != true && AreaObjectAtScreen(p, mask: mask) == key;
                    if (AreaAlphaAt(half, AreaFrames(), transform, x, y) != 0) { if (hit) inside++; continue; }
                    if (AreaAlphaAt(whole, AreaFrames(), transform, x, y) == 0) { Require(!hit, $"the pick finds the body at {p}, where neither size has a pixel"); continue; }
                    opaque++;
                    if (hit) { outside++; point ??= p; }
                }
                return (outside, inside, opaque, point);
            }
            // A point at which the screen pick finds the body now.
            Vector2? PointOf()
            {
                if ((AreaMovingCommands()?.FirstOrDefault(c => c.Identity == key) ?? HoverIndex()!.Bodies.FirstOrDefault(c => c.Identity == key)) is not { } whole) return null;
                var transform = AreaDrawItem.RasterTransform(GetViewport()); var at = transform.Origin + new Vector2(transform.X.X * whole.Destination.X, transform.Y.Y * whole.Destination.Y);
                for (var y = 0; y < transform.Y.Y * whole.Destination.Height; y++)
                for (var x = 0; x < transform.X.X * whole.Destination.Width; x++)
                    if (at + new Vector2(x + .5f, y + .5f) is var p && _hud?.Rect.HasPoint(p) != true && AreaObjectAtScreen(p, mask: 0) == key) return p;
                return null;
            }
            // What the hover names with the pointer at a point.
            AreaObjectKey? HoverOver(Vector2 p)
            {
                var before = (_hoverPointerForSelfTest, _hoverOverGuiForSelfTest, _pointerInWindow, _worldFocused);
                (_hoverPointerForSelfTest, _hoverOverGuiForSelfTest, _pointerInWindow, _worldFocused, _hoverStamp) = (p, false, true, true, null);
                UpdateAreaHover();
                var named = _hoverKey;
                ((_hoverPointerForSelfTest, _hoverOverGuiForSelfTest, _pointerInWindow, _worldFocused), _hoverStamp) = (before, null);
                return named;
            }
            Require(HoverOver(PointOf() ?? default) == key, "the hover names the drawn body");
            var fullPicks = Picks();
            Require(fullPicks is { Outside: > 0, Inside: > 0 }, $"the full-size body is picked inside and outside its half-size pixels ({fullPicks})");

            // Shrunk: half the frame about the hotspot.
            Write(entity, SessionObjectFlagField.Object, AreaBodyStyleRules.Shrunk, true);
            await Settle(3);
            var shrunk = Drawn();
            Require(shrunk is not null && Math.Abs(Ratio(shrunk) - plainRatio / 2) < 0.05, $"shrunk draws half the frame ({shrunk?.Destination} of {shrunk?.Source})");
            // The pick follows the drawn size (0x43D9F0, 0x43DFD0): the pixels only the full-size body has find something else or nothing.
            var shrunkPicks = Picks();
            Require(shrunkPicks is { Outside: 0, Inside: > 0, Opaque: > 0 }, $"the shrunk body is picked where it is drawn and not beside it ({shrunkPicks})");
            GD.Print($"ARC-INPUT-5724 body-styles pick full={fullPicks} shrunk={shrunkPicks}");
            await Shot("shrunk");
            Write(entity, SessionObjectFlagField.Object, AreaBodyStyleRules.Shrunk, false);
            await Settle(3);
            Require(Drawn() is { } full && Math.Abs(Ratio(full) - plainRatio) < 0.05, "clearing shrunk draws the body full size again");
            Require(Picks() is { Outside: > 0, Inside: > 0 }, "and picks it at its full size again");

            // Don't-draw: no body (the eye candy and overlays stay).
            Write(entity, SessionObjectFlagField.Object, AreaBodyStyleRules.DontDraw, true);
            await Settle(3);
            Require(Drawn() is null, "don't-draw draws no body");
            // The screen pick still finds the hidden body; the pointer's target test (0x4F2D20) refuses it for the hover and every press, unless it sleeps (as in a bed).
            var over = PointOf() ?? new Vector2(-1, -1);
            Require(over.X >= 0, "the screen pick finds the hidden body by its pixels");
            Require(Picks(AreaPointerPick.PressMask) is { Outside: 0, Inside: 0, Opaque: > 0 }, $"the target test refuses the hidden body everywhere ({Picks(AreaPointerPick.PressMask)})");
            Require(HoverOver(over) != key, "the hover does not name it");
            Write(entity, SessionObjectFlagField.Critter, SpellTargetObject.Sleeping, true);
            Require(AreaObjectAtScreen(over) == key && HoverOver(over) == key, "a hidden sleeper is pressed and named");
            Write(entity, SessionObjectFlagField.Critter, SpellTargetObject.Sleeping, false);
            Require(AreaObjectAtScreen(over) != key && HoverOver(over) != key, "awake again it is neither");
            GD.Print($"ARC-INPUT-5830 body-styles hidden body refused at {over}, the tile gives {AreaObjectAtScreen(over)?.ToString() ?? "nothing"}");
            await Shot("hidden");
            Write(entity, SessionObjectFlagField.Object, AreaBodyStyleRules.DontDraw, false);
            await Settle(3);
            Require(Drawn() is not null, "clearing don't-draw draws the body again");

            // Invisible: not drawn unless the hero detects invisible, then translucent.
            Write(entity, SessionObjectFlagField.Object, AreaBodyStyleRules.Invisible, true);
            await Settle(3);
            Require(Drawn() is null, "an invisible body is not drawn to a hero that cannot see invisible");
            Write(SessionSpellCaster.Hero, SessionObjectFlagField.Spell, AreaBodyStyleRules.DetectsInvisibleSpell, true);
            await Settle(3);
            Require(Drawn() is { Alpha: AreaBodyStyleRules.TranslucentAlpha }, "an invisible body is drawn translucent to a hero that detects invisible");
            Write(SessionSpellCaster.Hero, SessionObjectFlagField.Spell, AreaBodyStyleRules.DetectsInvisibleSpell, false);
            Write(entity, SessionObjectFlagField.Object, AreaBodyStyleRules.Invisible, false);
            await Settle(3);
            Require(Drawn() is { Alpha: 255 }, "the body is plain again once invisible and the detection are gone");

            // The hit eye candy (0x459A30, SFR3): Shield of Protection on the critter, then a hit that reaches it.
            var caster = SpellCasterNow()!;
            var attempt = caster.CastByScript(null, ShieldOfProtectionSpell, entity, free: true, unresistable: true);
            Require(attempt.Outcome == SpellCastAttemptOutcome.Started && attempt.RunId is not null, $"the script cast of spell {ShieldOfProtectionSpell} started: {attempt.Outcome}");
            runs.Add(attempt.RunId!.Value);
            bool Shielded() => (session.QueryObjectFlags(entity!).Spell(0) & SessionSpellCaster.ShieldedSpellFlag) != 0;
            // frames: each iteration steps the synthetic world clock
            for (var i = 0; i < 120 && !Shielded(); i++) await Settle(1);
            Require(Shielded(), "the BEGIN of Shield of Protection set the shielded spell flag on the critter");
            var from = caster.Log.Count;
            caster.CritterHit(entity);
            FlushSpellLog(null);
            await Settle(2);
            var eye = caster.Log.Skip(from).Where(e => e.Kind == SpellCastEventKind.EyeCandyAdded && e.Object == entity).ToArray();
            Require(eye.Length == 1 && eye[0].Value == SpellEyeCandyRules.EntryIndex(ShieldOfProtectionSpell, SpellEyeCandyRules.Hit) && eye[0].Run == attempt.RunId && eye[0].Detail == 0,
                $"a hit on the shielded critter logs the spell's hit eye candy: {string.Join(",", eye.Select(e => $"{e.Value}@{e.Run}"))}");
            Require(ShownEyeCandyHost?.Shown().Any(o => o.Owner == entity && o.Eye.Entry == eye[0].Value) == true, "the eye candy host started the hit eye candy on the critter");
            GD.Print($"ARC-MAGIC-045 body-styles hit-eye-candy entry={eye[0].Value} run={eye[0].Run} overlays={ShownEyeCandyHost?.Shown().Count() ?? 0}");

            // ARC-MAGIC-5550 (0x45A520, SPM2): a target that resists plays the resisted effect on itself once, with no text, and the canvas draws it: the critter, and the nearest portal or container (a refused unlock, LM2).
            // The shield's run ends first: its own looping eye candy would stand in the picture.
            caster.Act(new(SessionSpellRunActionKind.ForceEnd, attempt.RunId!.Value));
            FlushSpellLog(null);
            // frames: the shield's eye candy leaves on the smoke's own clock
            for (var i = 0; i < 100 && ShownEyeCandyHost?.Shown().Any(o => o.Owner == entity) == true; i++) { TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            Require(ShownEyeCandyHost?.Shown().Any(o => o.Owner == entity) != true, "the shield's eye candy left the critter with its run");
            await ResistedAsync(entity, "resisted");
            var here = HeroWorldCell()!.Value;
            var openable = area.Snapshot.Objects.Where(o => o.Type is 1 or 2 && o.WorldX is not null && o.WorldY is not null)
                .OrderBy(o => Math.Max(Math.Abs(o.WorldX!.Value - here.X), Math.Abs(o.WorldY!.Value - here.Y))).Select(o => (Row: o, Id: _spellCastMap!.IdOf(o.Key))).FirstOrDefault(o => o.Id is not null);
            // The hero beside it, so that the picture shows it; a place that cannot be stood on leaves the hero where it is.
            if (openable.Id is not null && _worldActor.Session is AreaGridSession near)
            {
                var place = new AreaMapRuntime(area.Snapshot, near.Snapshot, near.Chart);
                try { AreaSmokePlace(place, AreaSmokeStandable(place, new(checked((int)(openable.Row.WorldX!.Value - near.Chart.OriginX)), checked((int)(openable.Row.WorldY!.Value - near.Chart.OriginY))), 2)); }
                catch (InvalidOperationException) { }
                PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            }
            if (openable.Id is null) GD.Print("ARC-MAGIC-5550 resisted-effect NONE (no portal or container in the window)");
            else await ResistedAsync(openable.Id, "resisted-openable");
            async Task ResistedAsync(string target, string shot)
            {
                const int entry = SessionSpellCaster.ResistedEyeCandyEntry;
                bool Shown() => ShownEyeCandyHost?.Shown().Any(o => o.Owner == target && o.Eye.Entry == entry) == true;
                // The cast host is built again when the hero was placed elsewhere.
                var live = SpellCasterNow()!;
                var from = live.Log.Count;
                _eyeCandyDrawnForSelfTest.Clear();
                live.Apply([new SpellRunNote(SpellRunNoteKind.Resisted, attempt.RunId!.Value, Target: new(live.RunObject(target), SpellLocation.None))], id => session.QuerySpellRuns()[id]);
                FlushSpellLog(null);
                // frames: each one steps the overlay run on the smoke's own clock; some more after the first drawn one, so the picture is well begun
                for (int i = 0, drawn = 0; i < 40 && drawn < 5; i++)
                {
                    TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame();
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    if (_eyeCandyDrawnForSelfTest.Contains(entry)) drawn++;
                }
                if (capture is { Length: > 0 })
                {
                    var hudShown = _hud!.Visible; _hud.Visible = false;
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = GetViewport().GetTexture().GetImage();
                    _hud.Visible = hudShown;
                    if (image is null || image.SavePng($"{capture}-{shot}.png") != Error.Ok) throw new InvalidOperationException("AREA_BODY_STYLES_CAPTURE_FAILED " + shot);
                }
                var logged = live.Log.Skip(from).ToArray();
                Require(logged.Count(e => e is { Kind: SpellCastEventKind.EyeCandyAdded, Value: entry, Run: -1 } && e.Object == target) == 1 && logged.All(e => e.Kind != SpellCastEventKind.Message),
                    $"a resisted spell logs the resisted effect once on {target} and no message");
                Require(_eyeCandyDrawnForSelfTest.Contains(entry), $"the resisted effect was drawn on {target}");
                // frames: the effect ends by itself
                for (var i = 0; i < 200 && Shown(); i++) { TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                Require(!Shown(), $"the resisted effect on {target} ends by itself");
                GD.Print($"ARC-MAGIC-5550 resisted-effect entry={entry} sound={EyeCandyTable?.At(entry).Sound} shot={shot} target={target}");
            }
            // Whole world frames run here, in which a hostile critter goes on fighting the hero and may die, so it comes after what needs the critter alive; the hero is put back beside it.
            if (_worldActor.Session is AreaGridSession beside)
            {
                var npcCell = LiveWorldCell(npc.Row); var place = new AreaMapRuntime(area.Snapshot, beside.Snapshot, beside.Chart);
                AreaSmokePlace(place, AreaSmokeStandable(place, new(checked((int)(npcCell.X - beside.Chart.OriginX)), checked((int)(npcCell.Y - beside.Chart.OriginY))), 2));
                PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                await Settle(3);
            }
            Require(!session.QueryNpcDead(entity), "the critter lives for the shrunk eye candy");
            await BodyStylesShrunkEyeCandyAsync(entity, key, AreaScenePlan.ScaleOf(npc.Row), Write, Settle, capture, Require);
            // A critter whose map data stores the wading flag (the sewers have such): its eye candy is lower with no flag written.
            var waders = host.Scene.Npcs.Where(n => n.Row.WorldX is not null && !session.QueryNpcDead(n.Entity) && AreaOverlayPartRules.Wades(AreaObjectFlags.Of(session, n.Entity, n.Row))).Take(16).ToArray();
            if (await Beside(waders, true) is { } wader) await BodyStylesShrunkEyeCandyAsync(wader.Npc.Entity, wader.Npc.Row.Key, AreaScenePlan.ScaleOf(wader.Npc.Row), Write, Settle, capture, Require, storedWading: true);
            else GD.Print($"ARC-RENDER-6240 body-styles stored-wading NONE (none of {waders.Length} wading NPCs is drawn beside the hero)");
            // A critter with a scale of its own: its overlays have that size too, its underlay has not. The smallest or largest first.
            var sized = host.Scene.Npcs.Where(n => n.Row.WorldX is not null && !session.QueryNpcDead(n.Entity) && AreaScenePlan.ScaleOf(n.Row) != 100)
                .OrderByDescending(n => Math.Abs(AreaScenePlan.ScaleOf(n.Row) - 100)).Take(16).ToArray();
            if (await Beside(sized, false) is { } scaled) await BodyStylesShrunkEyeCandyAsync(scaled.Npc.Entity, scaled.Npc.Row.Key, AreaScenePlan.ScaleOf(scaled.Npc.Row), Write, Settle, capture, Require, scaledOnly: true);
            else GD.Print($"ARC-RENDER-6238 body-styles scaled NONE (none of {sized.Length} scaled NPCs is drawn beside the hero)");
            await BodyStylesNightLightAsync(AreaAiHostNow()!, Write, Require, capture);
            GD.Print("ARC-MAGIC-045 native-smoke body-styles PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = area.Snapshot.RuntimeMap, Width = plain.Destination.Width, Height = plain.Destination.Height }));
        }
        finally
        {
            foreach (var run in runs) if (session.QuerySpellRuns()[run] is not null) SpellCasterNow()?.Act(new(SessionSpellRunActionKind.ForceEnd, run));
            foreach (var (who, field, mask) in written) session.WriteObjectFlag(session.Version, who, field, mask, false);
            FlushSpellLog(null);
            SyncAreaInventory();
            _aiForSmoke = aiBefore;
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
    }

    // Part of stage "body-styles" (ARC-RENDER-5832, ledger R5832-1 to R5832-3): the eye candy of a critter and of the hero, a foreground with a background (the cast effect of Shrink) and an underlay (script eye candy 30, what the trap scripts play),
    // is drawn at full size, then at half size about the body's own anchor once the shrunk flag is written; under the Original rules the underlay is the cut quarter. The hero's body halves with them. With the wading flag (ledger R6240-1) all of them stand 15 pixels
    // lower, at half size too, and with the flag of walking on water at the anchor again; a critter whose map data stores the wading flag has them lower from the start.
    private async Task BodyStylesShrunkEyeCandyAsync(string npc, AreaObjectKey npcKey, int npcScale, Action<string, SessionObjectFlagField, int, bool> write, Func<int, Task> settle, string? capture, Action<bool, string> require,
        bool storedWading = false, bool scaledOnly = false)
    {
        const int ShrinkSpell = 47, ScriptUnderlay = 30;
        var session = _areaSession!; var rules = session.Rules.Mode;
        var overlay = SpellEyeCandyRules.EntryIndex(ShrinkSpell, SpellEyeCandyRules.Cast);
        var underlay = EyeCandyEntryRef.Make(EyeCandyList.Script, ScriptUnderlay) ?? throw new InvalidOperationException("AREA_BODY_STYLES_UNDERLAY_ENTRY");
        AreaDrawCommand? Body(string who) => who == SessionSpellCaster.Hero
            ? _canvas!.GetChildren().OfType<AreaDrawItem>().FirstOrDefault(i => i.Visible && i.Actor is not null)?.Command
            : _canvas!.AreaVisibleCommands.FirstOrDefault(c => c.Identity == npcKey);
        // The parts drawn on the object now, by variant.
        Dictionary<int, AreaDrawCommand> Parts(string who, int entry)
        {
            var labels = (ShownEyeCandyHost?.Shown() ?? []).Where(o => o.Owner == who && o.Eye.Entry == entry).Select(o => $"r{o.Handle.Slot}.{o.Handle.RunId}:").ToArray();
            return _eyeCandyBodies.Where(b => labels.Any(l => b.Key.ObjectIdSha256.StartsWith(l, StringComparison.Ordinal)))
                .GroupBy(b => int.Parse(b.Key.ObjectIdSha256.Split(':')[^1], System.Globalization.CultureInfo.InvariantCulture)).ToDictionary(g => g.Key, g => g.First().Value);
        }
        // What the drawn command says of the whole frame it is made from: its size and hotspot before the shrink.
        (int Width, int Height, int HotX, int HotY) Whole(string of, AreaDrawCommand part)
        {
            var art = ((IEyeCandyPort)this).ExtraVisuals[part.Visual]; var aid = art.RawArt;
            var percent = EyeCandyArt.Variant(aid) == EyeCandyVariant.Underlay ? 100 : EyeCandyArt.DrawScales[EyeCandyArt.Scale(aid)];
            percent = AreaOverlayPartRules.Percent(of == npc ? npcScale : 100, percent, EyeCandyArt.Variant(aid) == EyeCandyVariant.Underlay);
            int At(int value) => AreaOverlayPartRules.Scaled(value, percent);
            return (At(art.Width), At(art.Height), At(art.HotX), At(art.HotY));
        }
        async Task Step()
        {
            TickAreaClock(_talkSmokeHostMs += 40); AreaSmokeFrame(); SyncAreaBodyStyles();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        // The window as it is drawn now, no clock step between it and the checks.
        async Task Picture(string name)
        {
            if (capture is not { Length: > 0 }) return;
            var hudShown = _hud!.Visible; _hud.Visible = false;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            _hud.Visible = hudShown;
            if (image is null || image.SavePng($"{capture}-{name}.png") != Error.Ok) throw new InvalidOperationException("AREA_BODY_STYLES_CAPTURE_FAILED " + name);
        }
        async Task Check(string who, bool shrunk, bool crops, string name, int? drop = null)
        {
            foreach (var (entry, variants) in new[] { (overlay, new[] { (int)EyeCandyVariant.Foreground, (int)EyeCandyVariant.Background }), (underlay, new[] { (int)EyeCandyVariant.Underlay }) })
            {
                ShownEyeCandyHost?.Remove(who, entry, -1, true);
                require(EyeCandyHostNow()?.Play(who, entry, 0, -1) == true, $"the eye candy {entry} plays on {who}");
                // frames: the overlay run steps on the smoke's own clock; some more after the first drawn one, so the picture is well begun
                for (int i = 0, drawn = 0; i < 100 && drawn < 4; i++) { await Step(); if (Parts(who, entry).Count > 0) drawn++; }
                var parts = Parts(who, entry); var body = Body(who);
                await Picture($"eye-{(entry == overlay ? "overlay" : "underlay")}-{name}");
                require(body?.Hot is not null && variants.All(parts.ContainsKey), $"the body and the parts {string.Join(",", variants)} of {entry} are drawn on {who} ({name}: {string.Join(",", parts.Keys)})");
                foreach (var variant in variants)
                {
                    var part = parts[variant]; var (width, height, hotX, hotY) = Whole(who, part); var at = part.Destination; var by = shrunk ? 1 : 0;
                    // The body's own rectangle holds the drop, so the parts stand at its anchor, in the water or not.
                    var lower = body!.Sunk ? 15 : 0; var seat = body.Destination.Y + body.Hot!.Value.Y;
                    require(drop is null || drop == lower, $"{name}: the body of {who} stands {lower} pixels lower, not {drop}");
                    require((at.Width, at.Height) == (Math.Max(1, width >> by), Math.Max(1, height >> by)), $"{name}: part {variant} of {entry} on {who} is drawn {at.Width}x{at.Height} of {width}x{height}");
                    require(at.X + (hotX >> by) == body.Destination.X + body.Hot!.Value.X && at.Y + (hotY >> by) == seat, $"{name}: part {variant} of {entry} on {who} stands at the body's anchor ({at}, body {body.Destination} {body.Hot})");
                    var cut = crops && variant == (int)EyeCandyVariant.Underlay;
                    require((part.Source.Width, part.Source.Height) == (cut ? (at.Width, at.Height) : (((IEyeCandyPort)this).ExtraVisuals[part.Visual].Width, ((IEyeCandyPort)this).ExtraVisuals[part.Visual].Height)), $"{name}: part {variant} of {entry} on {who} takes {part.Source}");
                    GD.Print($"ARC-RENDER-5832 body-styles eye-candy {name} object={who} entry={entry} part={variant} full={width}x{height} drawn={at.Width}x{at.Height} source={part.Source.Width}x{part.Source.Height} lower={lower}");
                }
                ShownEyeCandyHost?.Remove(who, entry, -1, true);
                await settle(1);
            }
        }
        try
        {
            if (storedWading)
            {
                await Check(npc, false, false, "npc-stored-wading", 15);
                GD.Print($"ARC-RENDER-6240 body-styles stored-wading checked {npc}");
                return;
            }
            if (scaledOnly)
            {
                session.SelectRules(RuleMode.Steamwoven);
                await Check(npc, false, false, "npc-scaled");
                write(npc, SessionObjectFlagField.Object, AreaBodyStyleRules.Shrunk, true);
                await settle(3);
                await Check(npc, true, false, "npc-scaled-shrunk");
                write(npc, SessionObjectFlagField.Object, AreaBodyStyleRules.Shrunk, false);
                GD.Print($"ARC-RENDER-6238 body-styles scaled checked {npc} scale={npcScale}");
                return;
            }
            foreach (var (who, tag) in new[] { (npc, "npc"), (SessionSpellCaster.Hero, "hero") })
            {
                session.SelectRules(RuleMode.Steamwoven);
                await Check(who, false, false, tag + "-full");
                var whole = Body(who)!;
                var ratio = (double)whole.Destination.Width / BodyFrameWidth(whole);
                write(who, SessionObjectFlagField.Object, AreaBodyStyleRules.Shrunk, true);
                await settle(3);
                var half = Body(who)!;
                require(Math.Abs((double)half.Destination.Width / BodyFrameWidth(half) - ratio / 2) < 0.05, $"the body of {who} is half as large ({half.Destination})");
                await Check(who, true, false, tag + "-shrunk");
                write(who, SessionObjectFlagField.Object, unchecked((int)AreaOverlayPartRules.Wading), true);
                await Check(who, true, false, tag + "-shrunk-wading", 15);
                write(who, SessionObjectFlagField.Object, unchecked((int)AreaOverlayPartRules.WalksOnWater), true);
                await Check(who, true, false, tag + "-shrunk-on-water", 0);
                write(who, SessionObjectFlagField.Object, unchecked((int)(AreaOverlayPartRules.Wading | AreaOverlayPartRules.WalksOnWater)), false);
                session.SelectRules(RuleMode.Original);
                await Check(who, true, true, tag + "-shrunk-original");
                write(who, SessionObjectFlagField.Object, AreaBodyStyleRules.Shrunk, false);
                await settle(3);
                require(Math.Abs((double)Body(who)!.Destination.Width / BodyFrameWidth(Body(who)!) - ratio) < 0.05, $"the body of {who} is full size again");
                write(who, SessionObjectFlagField.Object, unchecked((int)AreaOverlayPartRules.Wading), true);
                await Check(who, false, false, tag + "-wading", 15);
                write(who, SessionObjectFlagField.Object, unchecked((int)AreaOverlayPartRules.Wading), false);
            }
            GD.Print("ARC-RENDER-5832 body-styles shrunk and wading eye-candy checked npc and hero");
        }
        finally
        {
            session.SelectRules(rules);
            foreach (var who in new[] { npc, SessionSpellCaster.Hero }) foreach (var entry in new[] { overlay, underlay }) ShownEyeCandyHost?.Remove(who, entry, -1, true);
        }
        // The hero's marker carries no source of its own: its frame is the actor plan's.
        int BodyFrameWidth(AreaDrawCommand command) => Math.Max(1, command.Source.Width > 0 ? command.Source.Width : _canvas!.GetChildren().OfType<AreaDrawItem>().First(i => i.Visible && i.Actor is not null).Actor!.Destination.Width);
    }

    // ARC-RENDER-5619 (part of stage "body-styles", ledger OD3): at night a translucent body takes the light of its cell alike from the map's plan (standing) and from the mover's moving command.
    private async Task BodyStylesNightLightAsync(AreaAiHost host, Action<string, SessionObjectFlagField, int, bool> write, Action<bool, string> require, string? capture)
    {
        if (_areaAmbient is not { } driver || _readyArea is not { Lighting.Local: { } all })
        { GD.Print("ARC-RENDER-5619 body-styles night-light NONE (needs a lit map)"); return; }
        var wasEnabled = driver.Enabled; var hudWas = _hud!.Visible;
        AreaAiNpc? target = null;
        try
        {
            driver.Enabled = true;
            for (var hours = 0; hours < 24 && Math.Max(driver.Effective.Outdoor.R, Math.Max(driver.Effective.Outdoor.G, driver.Effective.Outdoor.B)) > 140; hours++)
            { driver.AdvanceHours(1, AmbientSector()); LogAreaEvents(driver); }
            PushAreaAmbient();
            void Centre(AreaDrawCommand body)
            {
                var tile = TerrainGeometry.Project(checked((int)(body.MapX - all.Chart.OriginX)), checked((int)(body.MapY - all.Chart.OriginY)));
                _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 1);
            }
            async Task<(AreaDrawCommand Command, Color Light)> Look(AreaObjectKey key, string name)
            {
                Centre(NpcT0Body(key)!);
                _hud!.Visible = false;
                _canvas!.SetAreaMovingBodies(AreaMovingCommands());
                for (var i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (capture is { Length: > 0 })
                {
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = GetViewport().GetTexture().GetImage();
                    if (image is null || image.SavePng($"{capture}-{name}.png") != Error.Ok) throw new InvalidOperationException("AREA_BODY_STYLES_CAPTURE_FAILED " + name);
                }
                var command = _canvas!.AreaVisibleCommands.FirstOrDefault(c => c.Identity == key);
                require(command is { Alpha: AreaBodyStyleRules.TranslucentAlpha, Additive: false, Multiply: false }, $"the body is drawn translucent at night ({name})");
                return (command!, _canvas.AreaBodyColorForSmoke(command!).Left);
            }
            await WithAreaSmokeCameraHeld(async () =>
            {
                // An NPC the AI never moved and that the map's plan still draws, plain (a re-wielded one is a moving command even while it stands).
                foreach (var candidate in host.Scene.Npcs.Take(300))
                {
                    if (host.Movers.Of(candidate.Entity) is not null || _areaSession!.QueryNpcDead(candidate.Entity) || NpcT0Body(candidate.Row.Key) is not { Hot: not null } body
                        || !all.HasTile(body.MapX, body.MapY) || AreaMovingCommands()?.Any(c => c.Identity == candidate.Row.Key) == true) continue;
                    Centre(body);
                    for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    if (_canvas!.AreaVisibleCommands.FirstOrDefault(c => c.Identity == candidate.Row.Key) is not { Blended: false }) continue;
                    target = candidate; break;
                }
                require(target is not null, "a living NPC the map's plan draws is in the window");
                var npc = target!; var key = npc.Row.Key;
                write(npc.Entity, SessionObjectFlagField.Object, AreaBodyStyleRules.Translucent, true);
                SyncAreaBodyStyles();
                // Standing: no mover, so the plan's own command; moved: the mover's command on the same cell, so the light is the same.
                require(AreaMovingCommands()?.Any(c => c.Identity == key) != true, "the standing NPC is drawn from the map's plan");
                var standing = await Look(key, "night-standing");
                host.Movers.Restore(npc.Entity, key, npc.Origin, npc.Origin, host.Movers.FacingOf(npc.Entity, Arcanum.Simulation.Movement.NeighborDirection.XPlus));
                require(AreaMovingCommands()?.Any(c => c.Identity == key) == true, "the moved NPC is drawn from a moving command");
                var moving = await Look(key, "night-moving");
                GD.Print($"ARC-RENDER-5619 body-styles night-light standing={standing.Light} moving={moving.Light} hour={driver.Clock.Hour}");
                static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) < 0.01f && Math.Abs(a.G - b.G) < 0.01f && Math.Abs(a.B - b.B) < 0.01f;
                require(!Near(standing.Light, Colors.White), "the standing translucent body takes the night's light");
                require(Near(standing.Light, moving.Light), $"a moved translucent body is lit as the standing one ({standing.Light} {moving.Light})");
                return true;
            });
        }
        finally
        {
            _hud!.Visible = hudWas;
            if (target is not null)
            {
                write(target.Entity, SessionObjectFlagField.Object, AreaBodyStyleRules.Translucent, false);
                host.Movers.Remove(target.Entity);
            }
            // The clock stays at the night hour (no setter): the stage boundary reset loads the baseline back (ARC-DEV-5001).
            driver.Enabled = wasEnabled; PushAreaAmbient(); SyncAreaBodyStyles();
            _canvas!.SetAreaMovingBodies(AreaMovingCommands());
        }
    }
}
