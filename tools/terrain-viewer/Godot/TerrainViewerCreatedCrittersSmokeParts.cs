using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Objects;
using Arcanum.Presentation;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerCreatedCritters.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>A creature a check made because the map may have none for it; its end takes it out of the game again.</summary>
    private sealed class SmokeCritter(string entity, AreaObjectRecord row, Action end) : IDisposable
    {
        private Action? _end = end;
        public string Entity => entity;
        public AreaObjectRecord Row => row;
        public void Dispose() { var ending = _end; _end = null; ending?.Invoke(); }
    }

    /// <summary>Makes a creature (28464, the snapping twig's) within three tiles of the hero, as a script does, and gives it to the AI host, so that it has a sheet and stands in a round. The AI host runs until its end: a check that lets frames go by meanwhile lets the map's creatures act.</summary>
    private SmokeCritter MakeCritterForSmoke(GameSessionOwner session, Action<bool, string> require)
    {
        const int prototype = 28464;
        var hero = HeroPoolPlace();
        var drop = AreaDropMapNow();
        require(hero is not null && drop is not null, "a place for a creature of the check: the hero has a cell and the map takes things");
        require(ScriptCritterPrototype(prototype - AreaPrototypeItems.PrototypeOffset), $"the prototypes are read and {prototype} is a creature");
        var aiBefore = _aiForSmoke;
        string? entity = null;
        void End()
        {
            if (entity is not null && session.DestroyCreatedObject(session.Version, entity) is { Disposition: not GameSessionDisposition.Changed } kept)
                GD.Print($"ARC-DEV-7099 smoke creature {entity} FAIL: it stays on the map for the later stages: {kept.Failure}");
            _aiForSmoke = aiBefore;
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
        try
        {
            _aiForSmoke = true;
            var made = session.CreateCritterNear(session.Version, prototype, new(CurrentAreaMap), new(hero!.Value.Cell.X, hero.Value.Cell.Y), drop!);
            entity = made.Object?.Entity;
            require(entity is not null, $"a creature is made beside the hero: {made.Failure}");
            require(AreaAiHostNow()?.Scene.Npcs.Any(npc => npc.Entity == entity) == true, "the AI host holds the creature of the check");
            var row = CreatedCrittersRow(entity!);
            require(row is not null, "the creature of the check has its row");
            return new(entity!, row!, End);
        }
        catch { End(); throw; }
    }

    /// <summary>
    /// ARC-DEV-370 (E1-c2) native observation (stage "created-critter", only when named, with --hero, on a map window with the inventory active): the session creates a critter by prototype next to the hero
    /// (the first critter prototype of the module's data whose art is a human, monster or unique NPC body that reads from the window's archives and whose row builds); the AI host holds it, its body is drawn
    /// at its cell from its art, picked (the hover index holds its row and the pick over its pixels is its key), moved by the AI's movers with a walk frame (a mover step is given the host directly: no AI
    /// plan is asked for), and gone from the picture once the session destroys it. The map's own state is left as it was.
    /// </summary>
    private async Task RunAreaCreatedCritterStageAsync()
    {
        for (long until = 0; _areaSession?.QueryHero() is not null && (ExtraArt() is null || _createdPrototypeRead is null || !InventoryActive) && SmokeWaiting(ref until);)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || !InventoryActive || ExtraArt() is not { } extra || _createdPrototypeRead is not { } read)
        { GD.Print("ARC-DEV-370 native-smoke created-critter SKIP (needs --hero, an area session, the inventory and the module's content)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-DEV-370 created-critter smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_CREATED_CRITTER_SMOKE_FAILED");
        }
        var map = new SessionMapId(CurrentAreaMap);
        // The first critter prototype with a body that reads: a human body (class 2) first, any other class when the data has no such prototype.
        (int Number, uint Art)? chosen = null;
        foreach (var wantClass in new uint[] { 2, 12, 13 })
        {
            foreach (var number in _createdPrototypeNumbers)
            {
                if (ObjectSoundReader.ReadPrototype(read, number).Fields is not { } fields || fields.Type != Arcanum.Data.Combat.CombatFieldReader.NpcType || fields.CurrentArt >> 28 != wantClass) continue;
                if (AreaCreatedCritterArt.Load(fields.CurrentArt, area.ArtSources, extra.MappedName).Status != AreaCreatedCritterArtStatus.Ready) continue;
                if (CreatedObjectRows.Critter(read, number, "oid:critter:1", area.Snapshot.RuntimeMap, 1, 1).Row is null) continue;
                chosen = (number, fields.CurrentArt); break;
            }
            if (chosen is not null) break;
        }
        if (chosen is not { } found) { GD.Print("ARC-DEV-370 native-smoke created-critter NONE (the module's data holds no critter prototype whose body reads from the window's archives)"); return; }
        if (HeroPoolPlace() is not { } hero) { GD.Print("ARC-DEV-370 native-smoke created-critter SKIP (the hero has no committed cell)"); return; }

        var aiBefore = _aiForSmoke;
        _aiForSmoke = true;
        // ARC-DEV-394: a stage run earlier in the process can leave the world's test time set (RestoreWorldTestTime keeps it at the session's time), and then ProcessWorld does not run in a
        // native smoke, so the frame never reaches ProcessAreaAi, which hands the session's created critters to the AI host (SyncCreatedCritters). The frames of this stage ask for the host
        // themselves, which is that same sync, so the stage does not depend on what ran before it.
        // ARC-DEV-1919: these frames only ask for the host (the creation sync); no frame here touches the view or steps the host's runs, so no route is planned and nothing waits on the chart (a host build or rebind asks the chart once, but nothing here plans a route).
        async Task Settle(int frames = 3)
        {
            for (var i = 0; i < frames; i++) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AreaAiHostNow(); SyncAreaInventory(); }
        }
        SessionCreatedObject? made = null;
        try
        {
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(AreaAiHostNow() is { } host, "the AI host is built");
            host = AreaAiHostNow()!;
            var cell = new CellCoord(hero.Cell.X + 2, hero.Cell.Y);
            made = session.CreateObject(session.Version, SessionCreatedKind.Critter, found.Number, map, cell).Object;
            Require(made is not null, "the session created a critter");
            await Settle(6);
            var npc = host.Scene.Npcs.FirstOrDefault(n => n.Entity == made!.Entity);
            Require(npc is not null, "the AI host holds the created critter");
            var key = npc!.Row.Key;
            GD.Print($"ARC-DEV-370 created-critter entity={made!.Entity} prototype={found.Number} art=0x{found.Art:X8} cell={cell.X},{cell.Y} art-status={_createdCritterArt.GetValueOrDefault(found.Art)?.Status}");
            Require(_groundBodies.TryGetValue(key, out var body) && body.MapX == cell.X && body.MapY == cell.Y, "the critter is drawn at its cell");
            Require(body!.Identity == key && body.ArtClass == (int)(found.Art >> 28) && AreaFrames().ContainsKey(body.Frame), "its body command is its row's, of its art class, with its frame in the map's repository");
            Require(TryBodyVisual(body.Visual, out var visual) && visual.RawArt == found.Art && !visual.Mirrored, "its visual is the prototype's art");
            Require(_groundOnly.TryGetValue(key, out var picked) && picked.Entity == made.Entity && picked.Row.PrototypeNumber == found.Number, "the critter is pickable under its row");
            Require(HoverIndex() is { } index && index.Contains(key), "the hover index holds its row");
            Require(AreaInventoryTargetOf(key) is null, "a click on the critter is no pickup");
            Require(AreaMovingCommands()?.Count(c => c.Identity == key) == 1, "one moving command draws the critter");
            var point = await HoverPointAsync(this, body);
            Require(point is { } at && AreaObjectAtScreen(at) == key, "the pick over the critter's own pixels is its key");
            Require(AreaTargetOf(key) is { } target && target.Build.Combat is not null, "the combat host reads the critter as a target");
            // ARC-MAGIC-5630 (TT6): a press on it with an item on the cursor throws at it, not at the tile behind the pixel.
            Require(_worldActor.Session is AreaGridSession thrower && HeldThrowPressAt(point!.Value, thrower) == (cell, key), "a held item's press on the critter names it at its cell");

            // The movers: one step to the next cell is drawn with a walk frame and the critter's cell (no AI plan is asked for: the step is given to the host's movers).
            var walkBefore = _bodyWalkDraws;
            var next = new CellCoord(cell.X + 1, cell.Y);
            host.Movers.Step(made.Entity, key, npc.Origin, next, host.NowMs, 4000);
            var walked = AiMoverCommands().FirstOrDefault(c => c.Identity == key);
            // ARC-RENDER-5143: the tile changes when the anchor passes the border, half way along the step.
            Require(walked is not null && walked.MapX == cell.X && walked.MapY == cell.Y, "the mover draws the critter at the cell it leaves in the first half of the step");
            // ARC-UI-5699: a created critter has its text over its body too.
            using (WithTextClockHeld())
            {
                var hot = walked!.Hot ?? (0, 0);
                var off = TextOffBody(made.Entity, walked.Destination.X + hot.X, walked.Destination.Y + hot.Y);
                Require(off is null, off ?? "");
            }
            host.Movers.Remove(made.Entity);
            host.Movers.Step(made.Entity, key, npc.Origin, next, host.NowMs - 3000, 4000);
            walked = AiMoverCommands().FirstOrDefault(c => c.Identity == key);
            Require(walked is not null && walked.MapX == next.X && walked.MapY == next.Y, "the mover draws the critter at its next cell in the second half of the step");
            Require(_bodyWalkDraws > walkBefore, "the critter's step is drawn with a walk frame");
            Require(AreaMovingCommands()?.Count(c => c.Identity == key) == 1 && AreaMovingCommands()!.First(c => c.Identity == key).Frame != body.Frame, "the walk frame replaces the stand frame");
            host.Movers.Remove(made.Entity);
            Require(AreaMovingCommands()!.First(c => c.Identity == key).Frame == body.Frame, "the stand frame is drawn again once the mover is gone");

            Require(session.DestroyCreatedObject(session.Version, made.Entity).Disposition == GameSessionDisposition.Changed, "the critter is destroyed");
            await Settle(6);
            Require(!_groundBodies.ContainsKey(key) && !_groundOnly.ContainsKey(key) && AreaMovingCommands()?.Any(c => c.Identity == key) != true, "it is neither drawn nor picked once destroyed");
            Require(host.Scene.Npcs.All(n => n.Entity != made.Entity), "the AI host dropped it");

            // ARC-RENDER-5610 (0x443170): a created fire, water or air elemental is drawn with its prototype's additive blit flag, standing and walking. ARC_AREA_CREATED_CRITTER_CAPTURE=PREFIX saves the
            // window as PREFIX-elemental-SPECIES.png and, walking, PREFIX-elemental-SPECIES-walk.png (a local, ignored path).
            foreach (var species in new uint[] { 26, 27, 28 })
            {
                var number = _createdPrototypeNumbers.FirstOrDefault(n => ObjectSoundReader.ReadPrototype(read, n).Fields is { } fields && fields.Type == Arcanum.Data.Combat.CombatFieldReader.NpcType
                    && fields.CurrentArt >> 28 == 12 && (fields.CurrentArt >> 23 & 31) == species && (fields.BlitFlags & AreaBodyStyleRules.AdditiveBlit) != 0
                    && AreaCreatedCritterArt.Load(fields.CurrentArt, area.ArtSources, extra.MappedName).Status == AreaCreatedCritterArtStatus.Ready);
                // ARC-RENDER-5618 (MA1): the air elemental (28) has no stand with weapon part 0 and stands on the one the missing-art repair names, so every one of the three reads.
                Require(number != 0, $"an additive prototype of species {species} reads its body");
                made = session.CreateObject(session.Version, SessionCreatedKind.Critter, number, map, cell).Object;
                Require(made is not null, $"the session created an elemental of species {species}");
                await Settle(6);
                var elemental = host.Scene.Npcs.FirstOrDefault(n => n.Entity == made!.Entity);
                Require(elemental is not null && _groundBodies.TryGetValue(elemental.Row.Key, out var burning) && burning is { Additive: true, Unlit: true, Alpha: 255, ArtClass: 12 }, $"species {species} (prototype {number}) is drawn additive and unlit");
                var burningKey = elemental!.Row.Key;
                host.Movers.Step(made!.Entity, burningKey, elemental.Origin, next, host.NowMs, 4000);
                Require(AiMoverCommands().FirstOrDefault(c => c.Identity == burningKey) is { Additive: true, Unlit: true }, $"species {species} walks additive");
                await CaptureElemental("-walk");
                host.Movers.Remove(made.Entity);
                var burningPoint = await HoverPointAsync(this, _groundBodies[burningKey]);
                Require(burningPoint is { } over && AreaObjectAtScreen(over) == burningKey, $"species {species}: the pick over its pixels is its key");
                Require(TryBodyVisual(_groundBodies[burningKey].Visual, out var elementalBody), $"species {species}: its body has a visual");
                var fall = AreaFallenPoses.Load(elementalBody, area.ArtSources.GetValueOrDefault(elementalBody.Entry.Source), AreaFallenPoses.FallDown);
                Require(fall.Status == AreaFallenStatus.Ready, $"species {species}: its fall reads beside its stand ({fall.Detail})");
                await CaptureElemental("");
                async Task CaptureElemental(string pose)
                {
                    if (System.Environment.GetEnvironmentVariable("ARC_AREA_CREATED_CRITTER_CAPTURE") is not { Length: > 0 } prefix) return;
                    await Settle(2);
                    for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = GetViewport().GetTexture().GetImage();
                    Require(image.SavePng($"{prefix}-elemental-{species}{pose}.png") == Error.Ok, "the capture was saved");
                }
                GD.Print($"ARC-RENDER-5610 created-critter species={species} prototype={number} additive standing and walking, picked");
                Require(session.DestroyCreatedObject(session.Version, made.Entity).Disposition == GameSessionDisposition.Changed, "the elemental is destroyed");
                await Settle(6);
            }

            // ARC-WORLD-1158 (E2-b, PO10): a second critter is killed; its Decay Dead Bodies event is queued one game day on; a day later the pass removes it: its body leaves the picture and the AI host.
            var second = session.CreateObject(session.Version, SessionCreatedKind.Critter, found.Number, map, cell).Object;
            Require(second is not null, "the session created a second critter");
            await Settle(6);
            var npc2 = host.Scene.Npcs.FirstOrDefault(n => n.Entity == second!.Entity);
            Require(npc2 is not null, "the AI host holds the second critter");
            var key2 = npc2!.Row.Key;
            var target2 = AreaTargetOf(key2);
            Require(target2?.Build.Combat is not null, "the combat host reads the second critter as a target");
            var killed = session.Kill(session.Version, target2!.Build.Combat!.Target);
            Require(killed.Outcome is { } died && died.Events.HasFlag(Arcanum.Simulation.Combat.LifeEvents.Died), $"the second critter died: {killed.Disposition} {killed.Failure}");
            // Its body lies in its own fallen picture, like a map NPC's (ledger R6309).
            await Settle(6);
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_CREATED_CRITTER_CAPTURE") is { Length: > 0 } deadPrefix)
            {
                await Settle(900); // the fall has played out
                for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = GetViewport().GetTexture().GetImage();
                Require(image.SavePng(deadPrefix + "-dead.png") == Error.Ok, "the capture was saved");
            }
            Require(_fallenBodies.ContainsKey(key2), "the dead critter is drawn fallen");
            var deadline = session.QueryBodyDecays().Where(e => e.Entity == second!.Entity).Select(e => (long?)e.DeadlineMs).FirstOrDefault();
            Require(deadline == session.QueryClockSnapshot().GameTimestampMs + 86_400_000L, "its body's decay event is queued one game day on");
            Require(session.ProcessEvents(AreaEvents).BodyDecays.All(f => f.Entity != second!.Entity), "the event is not due before its day");
            var advanced = session.JumpClocks(session.QueryClockSnapshot().Token, 86_400_000L);
            Require(advanced.Disposition == Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, "a game day passes");
            // The day's pass also runs every other event that came due in the day (the map's AI ticks, which a pass answers a few hundred at a time): pass until the body's event has fired.
            SessionBodyDecayFiring? removed = null;
            string passes = "";
            for (var pass = 0; pass < 40 && removed is null && session.QueryBodyDecays().Any(e => e.Entity == second!.Entity); pass++)
            {
                var result = session.ProcessEvents(AreaEvents);
                removed = result.BodyDecays.FirstOrDefault(f => f.Entity == second!.Entity);
                passes += $"[{result.Failure} fired={result.Pass?.Fired}/dropped={result.Pass?.Dropped}: {string.Join(",", result.Pass?.Outcomes.Where(o => o.Kind != Arcanum.Simulation.Events.GameEventOutcomeKind.Fired).Select(o => $"{o.Kind}:{o.Event.Kind}") ?? [])}]";
            }
            Require(removed is { Outcome: SessionBodyDecayOutcome.Removed }, $"the day's pass removes the body: {removed?.Outcome} {passes}");
            await Settle(6);
            Require(session.QueryCreatedObject(second!.Entity) is null && session.QueryBodyDecays().All(e => e.Entity != second.Entity), "the session no longer holds the critter or its event");
            Require(!_groundBodies.ContainsKey(key2) && !_groundOnly.ContainsKey(key2) && AreaMovingCommands()?.Any(c => c.Identity == key2) != true, "its body is neither drawn nor picked");
            Require(host.Scene.Npcs.All(n => n.Entity != second.Entity), "the AI host dropped the body");
            GD.Print($"ARC-WORLD-1158 body-decay entity={second.Entity} dropped={removed!.Dropped} destroyed={removed.Destroyed}");
            // ARC-DEV-4552 (from the retired creature-item stage; the throw, the script and the follow are QuestScenarioCreatureItemRealDataTests'): a created critter in the party is a companion drawn by one command.
            // Its own critter, at the end of the stage: the party's join changes what the AI host holds.
            made = session.CreateObject(session.Version, SessionCreatedKind.Critter, found.Number, map, cell).Object;
            Require(made is not null, "the session created a critter for the party");
            await Settle(6);
            await CreatedCritterJoinsInPlaceAsync(session, made!, () => Settle(6), Require);
            Require(session.ForceJoinParty(session.Version, made!.Entity).Disposition != GameSessionDisposition.Rejected, "the critter joins the party");
            await Settle();
            SyncCreatedCompanions(session);
            var pet = _areaCompanions?.Companions.FirstOrDefault(c => c.Entity == made.Entity);
            Require(pet is { Template.Created: true } && AreaMovingCommands()?.Count(c => c.Identity == pet.Key) == 1, "one moving command draws the critter as a companion");
            Require(session.LeaveParty(session.Version, made.Entity, new PartyLeave(true)).Disposition != GameSessionDisposition.Rejected, "the critter leaves the party");
            // ARC-DEV-4755: each party change builds the AI host anew, so "host" above is retired: only the standing one is asked, and it must hold the released critter before the destroy.
            SyncCreatedCompanions(session);
            await Settle(6);
            Require(AreaAiHostNow() is { } released && released.Scene.Npcs.Any(n => n.Entity == made.Entity), "the released critter is an NPC of the standing AI host");
            Require(session.DestroyCreatedObject(session.Version, made.Entity).Disposition == GameSessionDisposition.Changed, "the released critter is destroyed");
            await Settle(6);
            Require(AreaAiHostNow() is { } standing && !standing.Knows(made.Entity) && !standing.RunCompanions.Contains(made.Entity) && standing.Scene.Npcs.All(n => n.Entity != made.Entity), "the standing AI host dropped it");
            await CreatedCritterSizeAsync(session, cell, read, extra, area, () => Settle(6), Require);
            await CreatedCritterArrowAsync(session, new(hero.Cell.X, hero.Cell.Y), read, () => Settle(6), Require);
            await ExplosiveDecoyGoesOffAsync(session, new(hero.Cell.X, hero.Cell.Y), found.Number, () => Settle(6), Require);
            await IlluminatedDecoyShinesAsync(session, new(hero.Cell.X, hero.Cell.Y), () => Settle(6), Require);
            GD.Print("ARC-DEV-370 native-smoke created-critter PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = area.Snapshot.RuntimeMap, Prototype = found.Number, Art = $"0x{found.Art:X8}" }));
        }
        finally
        {
            if (made is not null && session.QueryCreatedObject(made.Entity) is not null) session.DestroyCreatedObject(session.Version, made.Entity);
            foreach (var left in session.QueryCreatedObjects(map).Where(o => o.Kind == SessionCreatedKind.Critter && o.Prototype == found.Number).ToArray()) session.DestroyCreatedObject(session.Version, left.Entity);
            if (AreaAiHostNow() is { } after) after.Movers.Remove(made?.Entity ?? "");
            SyncAreaInventory();
            _aiForSmoke = aiBefore;
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
        // Last: it loads saves, so the session above is gone after it.
        _aiForSmoke = true;
        try { await CreatedCritterLoadAsync(found, hero.Cell, read, extra, area, () => Settle(6), Require); }
        finally { _aiForSmoke = aiBefore; if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; } }
    }

    /// <summary>
    /// Part of the stage "created-critter": a load on the shown map can give a created critter's number to another critter. A game with a dead critter is loaded over one in which a critter of another
    /// prototype has its number: at once, before any further frame, the body is read by its own row and lies in the last frame of its own art, without falling again.
    /// </summary>
    private async Task CreatedCritterLoadAsync((int Number, uint Art) first, CellCoord hero, Func<int, Arcanum.Data.Characters.PrototypeFile> read, AreaExtraArt extra, AreaLoadResult area, Func<Task> settle, Action<bool, string> require)
    {
        var map = new SessionMapId(CurrentAreaMap);
        var cell = new CellCoord(hero.X + 2, hero.Y);
        var other = _createdPrototypeNumbers.FirstOrDefault(number => ObjectSoundReader.ReadPrototype(read, number).Fields is { } fields && fields.Type == Arcanum.Data.Combat.CombatFieldReader.NpcType && fields.CurrentArt >> 28 == 12
            && fields.CurrentArt != first.Art && AreaCreatedCritterArt.Load(fields.CurrentArt, area.ArtSources, extra.MappedName).Status == AreaCreatedCritterArtStatus.Ready);
        require(other != 0, "a second prototype with another body reads");
        var folder = System.IO.Path.GetDirectoryName(SaveLibrary.AutoSlot.Path)!;
        GameSessionSaveSlot before = new(System.IO.Path.Combine(folder, "arc-script-6309-before.json")), dead = new(System.IO.Path.Combine(folder, "arc-script-6309-dead.json"));
        SessionCreatedObject Make(int number, CellCoord at) => _areaSession!.CreateObject(_areaSession.Version, SessionCreatedKind.Critter, number, map, at).Object ?? throw new InvalidOperationException("AREA_CREATED_CRITTER_SMOKE_FAILED");
        int? HitPoints(string entity) => _combatHost!.Build(_areaSession!, map.RuntimeMap, entity).Combat is { } combat ? _areaSession!.QueryLife(combat.Target).View?.Status.MaxHitPoints : null;
        try
        {
            require(before.Write(_areaSession!.Capture()).Saved, "the game before the critter is saved");
            var corpse = Make(first.Number, cell);
            await settle();
            var key = _combatHost!.RowKey(map.RuntimeMap, corpse.Entity)!.Value;
            require(TryBodyVisual(_groundBodies[key].Visual, out var visual), "the critter's body has a visual");
            var points = HitPoints(corpse.Entity);
            require(_areaSession!.Kill(_areaSession.Version, _combatHost.Build(_areaSession, map.RuntimeMap, corpse.Entity).Combat!.Target).Outcome is not null, "the critter is killed");
            await settle();
            require(_lyingShows.ContainsKey((map.RuntimeMap, corpse.Entity)), "the critter lies dead");
            require(dead.Write(_areaSession.Capture()).Saved, "the game with the dead critter is saved");

            require(LoadGame(before, "Smoke load "), "the game before the critter loads: " + _quickSaveStatus);
            var second = Make(other, new(cell.X + 1, cell.Y));
            require(second.Entity == corpse.Entity, $"the number is given again: {second.Entity}");
            await settle();
            require(TryBodyVisual(_groundBodies[key].Visual, out var otherVisual) && otherVisual.RawArt != visual.RawArt && HitPoints(second.Entity) != points, "the other critter has its own body and hit points");
            // As a companion of the hero, away from the cell it was made on, it is of the group the load replaces, which records no cell in the loaded game.
            require(_areaSession!.ApplyChanges(_areaSession.Version, null, [new(map, AreaCompanionPlacement.Key(second.Entity), AreaCompanionPlacement.Encode(new(cell.X + 1, cell.Y + 1), NeighborDirection.XPlus))]).Disposition
                == GameSessionDisposition.Changed, "the other critter stands away from its first cell");
            require(_areaSession.ForceJoinParty(_areaSession.Version, second.Entity).Disposition != GameSessionDisposition.Rejected, "the other critter joins the party");
            await settle();
            SyncCreatedCompanions(_areaSession);
            require(_areaCompanions?.Companions.Any(c => c.Entity == second.Entity) == true, "the other critter is a companion of the group");

            require(LoadGame(dead, "Smoke load "), "the game with the dead critter loads: " + _quickSaveStatus);
            Lies("at the load");
            await settle();
            Lies("after the load");
            GD.Print($"ARC-SCRIPT-6309 created-critter-load PASS entity={corpse.Entity} prototypes={first.Number},{other} hit-points={points}");

            void Lies(string when)
            {
                require(_areaSession!.QueryMapChange(map, AreaCompanionPlacement.Key(corpse.Entity)) is null, $"{when}: no cell of the replaced game's companion is recorded for the dead critter");
                require(HitPoints(corpse.Entity) == points, $"{when}: the hit points are the dead critter's own ({HitPoints(corpse.Entity)}, not {points})");
                require(_lyingShows.TryGetValue((map.RuntimeMap, corpse.Entity), out var show) && show is { Dead: true, StartMs: null }, $"{when}: the dead critter lies, it does not fall again");
                require(show!.Load.Pose is { } pose && ReadFallenPose(area, visual, pose.Animation, show.Load.Facing).Pose?.Key == pose.Key, $"{when}: it lies in its own art");
            }
        }
        finally
        {
            LoadGame(before, "Smoke load ");
            System.IO.File.Delete(before.Path); System.IO.File.Delete(dead.Path);
        }
    }

    // ARC-RENDER-5700: a created critter whose prototype has an object scale of its own stands at that size before its first animation, as a map NPC's T0 body does. Each scale is taken once, from the first prototype that
    // stores it (the ailing wolf and the small spider first, which a player meets on the world map). The stand is compared with the mover's frame at the start of a step: the drawn size over the frame's own size and the
    // place of the hotspot are the same. ARC_AREA_CREATED_CRITTER_CAPTURE=PREFIX saves the window as PREFIX-size-NUMBER-stand.png and PREFIX-size-NUMBER-first.png.
    private async Task CreatedCritterSizeAsync(GameSessionOwner session, CellCoord cell, Func<int, Arcanum.Data.Characters.PrototypeFile> read, AreaExtraArt extra, AreaLoadResult area, Func<Task> settle, Action<bool, string> require)
    {
        const int scaleSlot = 11;
        var map = new SessionMapId(CurrentAreaMap);
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_CREATED_CRITTER_CAPTURE");
        var chosen = new SortedDictionary<int, int>();
        foreach (var number in new[] { 28359, 28365 }.Where(_createdPrototypeNumbers.Contains).Concat(_createdPrototypeNumbers))
        {
            if (CreatedObjectRows.Critter(read, number, "oid:critter:1", area.Snapshot.RuntimeMap, 1, 1).Row is not { } row || Number(row, scaleSlot) is not { } scale || scale == 100 || chosen.ContainsKey((int)scale)) continue;
            if (Number(row, CurrentArtSlot) is { } art && AreaCreatedCritterArt.Load(art, area.ArtSources, extra.MappedName).Status == AreaCreatedCritterArtStatus.Ready) chosen[(int)scale] = number;
        }
        require(chosen.Count > 1, $"the module holds critter prototypes of several scales ({string.Join(",", chosen.Keys)})");
        foreach (var (scale, number) in chosen)
        {
            var name = $"prototype {number} of scale {scale}";
            SessionCreatedObject? made = null;
            try
            {
                made = session.CreateObject(session.Version, SessionCreatedKind.Critter, number, map, cell).Object;
                require(made is not null, $"the session created {name}");
                await settle();
                var host = AreaAiHostNow()!;
                var npc = host.Scene.Npcs.FirstOrDefault(n => n.Entity == made!.Entity);
                require(npc is not null, $"the AI host holds {name}");
                var key = npc!.Row.Key;
                require(_groundBodies.TryGetValue(key, out var stand), $"{name} is drawn");
                var photographed = capture is { Length: > 0 } && number is 28359 or 28365;
                if (photographed) await Capture("stand");
                // The first step begins this moment, so the frame stands where the stand does; a capture is taken as the step begins.
                host.Movers.Step(made!.Entity, key, npc.Origin, new(cell.X + 1, cell.Y), host.NowMs, 4000);
                var first = AiMoverCommands().FirstOrDefault(c => c.Identity == key);
                if (photographed) await Capture("first");
                host.Movers.Remove(made.Entity);
                require(first is not null && first.Frame != stand!.Frame, $"{name} is drawn with a frame of its walk");
                foreach (var (body, when) in new[] { (stand!, "stands"), (first!, "walks") })
                    require(Scaled(body.Source.Width, body.Destination.Width) && Scaled(body.Source.Height, body.Destination.Height), $"{name} {when} at its scale ({body.Destination.Width}x{body.Destination.Height} of {body.Source.Width}x{body.Source.Height})");
                var (from, to) = (Foot(stand!), Foot(first!));
                require(Math.Abs(from.X - to.X) <= 2 && Math.Abs(from.Y - to.Y) <= 2, $"{name} does not jump at its first frame ({from} to {to})");
                var point = await HoverPointAsync(this, stand!);
                require(point is { } at && AreaObjectAtScreen(at) == key, $"the pick over the pixels of {name} is its key");
                GD.Print($"ARC-RENDER-5700 created-critter-size prototype={number} scale={scale} stand={stand!.Destination.Width}x{stand.Destination.Height} of {stand.Source.Width}x{stand.Source.Height} foot={from.X},{from.Y} first={to.X},{to.Y}");
            }
            finally
            {
                if (made is not null)
                {
                    AreaAiHostNow()?.Movers.Remove(made.Entity);
                    if (session.QueryCreatedObject(made.Entity) is not null) session.DestroyCreatedObject(session.Version, made.Entity);
                }
                await settle();
            }

            bool Scaled(int own, int drawn) => drawn == Math.Max(1, AreaBodyStyleRules.Sized(own, scale, false));
            static (int X, int Y) Foot(AreaDrawCommand body) => (body.Destination.X + body.Hot!.Value.X, body.Destination.Y + body.Hot!.Value.Y);
            async Task Capture(string what)
            {
                _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                PublishWorldSelection();
                for (var i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = GetViewport().GetTexture().GetImage();
                require(image.SavePng($"{capture}-size-{number}-{what}.png") == Error.Ok, "the size capture was saved");
            }
        }
    }

    // ARC-MAGIC-5631 (0x4B39B0, 0x4B24F0; ledger PF1, PF2): the arrow of a created critter at the hero is launched and drawn as a map NPC's. The archer is the first critter prototype whose own generated inventory gives it a
    // weapon with a projectile art; its attack step is asked of the AI host. ARC_AREA_CREATED_CRITTER_CAPTURE=PREFIX saves the window as PREFIX-flight.png with the arrow on its way.
    private async Task CreatedCritterArrowAsync(GameSessionOwner session, CellCoord hero, Func<int, Arcanum.Data.Characters.PrototypeFile> read, Func<Task> settle, Action<bool, string> require)
    {
        var map = new SessionMapId(CurrentAreaMap);
        var cell = new CellCoord(hero.X + 6, hero.Y);
        var before = session.QueryHeroLife()!.Record.State;
        SessionCreatedObject? archer = null;
        string[] Ground() => [.. session.QueryMapInventory(map)!.Ground.Select(lying => lying.Item.Entity).Order(StringComparer.Ordinal)];
        var ground = Ground();
        try
        {
            var tried = 0;
            foreach (var number in _createdPrototypeNumbers)
            {
                if (ObjectSoundReader.ReadPrototype(read, number).Fields is not { } fields || fields.Type != Arcanum.Data.Combat.CombatFieldReader.NpcType) continue;
                if (session.CreateObject(session.Version, SessionCreatedKind.Critter, number, map, cell).Object is not { } made) continue;
                archer = made; tried++;
                AreaAiHostNow();
                QueueCreatedInventory(made.Entity);
                for (long until = 0; _createdInventoryPending.Contains(made.Entity) && SmokeWaiting(ref until);)
                {
                    ProcessAreaAi();
                    if (_createdInventoryPending.Contains(made.Entity)) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                if (_combatHost!.WornItems(session, CurrentAreaMap, made.Entity)?.GetValueOrDefault(EquipmentSlot.Weapon)?.MissileArt is not null) break;
                session.DestroyCreatedObject(session.Version, made.Entity);
                archer = null;
            }
            require(archer is not null, $"one of the {tried} critter prototypes gets a weapon with a projectile art from its own inventory");
            await settle();
            var launches = Flights.NpcShotLaunches.Count;
            AreaAiHostNow()!.Hit(archer!.Entity, Arcanum.Simulation.Ai.AiSchedulerRules.Pc);
            var hit = AreaAiHostNow()!.TraceOf(archer.Entity)?.Hit;
            var arrows = _projectiles.Where(p => p.Shooter is { } by && AreaUseScriptHost.EntityId(by) == archer.Entity).Select(p => p.Shot).ToHashSet();
            var drawn = _projectileBodies.Count;
            var hostMs = 40_000_000L;
            TickAreaClock(hostMs);
            var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_CREATED_CRITTER_CAPTURE");
            // frames: ticks of the stage's own clock (20 ms each, given here), no wait on real time.
            for (var tick = 0; tick < 400 && (_projectiles.Any(p => arrows.Contains(p.Shot)) || tick < 8); tick++)
            {
                TickAreaClock(hostMs += 20);
                if (tick != 7 || capture is not { Length: > 0 }) continue;
                await CaptureArrowAsync(capture);
                capture = null;
            }
            require(Flights.NpcShotLaunches.Count > launches && arrows.Count > 0 && drawn > 0, $"the created archer's arrow is launched ({arrows.Count}) and drawn in flight ({drawn}); prototype {archer.Prototype}, the attack: {hit}");
            require(!session.QueryShotsInFlight().Any(arrows.Contains), "its flight ended");
            GD.Print($"ARC-MAGIC-5631 created-critter-arrow PASS archer={archer.Entity} prototype={archer.Prototype} tried={tried} from={cell.X},{cell.Y} to={hero.X},{hero.Y} ends={string.Join(",", Flights.Ends.Where(e => arrows.Contains(e.Shot)).Select(e => e.Strike))}");
        }
        finally
        {
            ClearAreaProjectiles("the arrow part ended");
            RestoreHeroForSmoke(session, before);
            if (archer is not null && session.QueryCreatedObject(archer.Entity) is not null) session.DestroyCreatedObject(session.Version, archer.Entity);
            await settle();
        }
        require(Ground().SequenceEqual(ground), $"nothing of the tried critters is left on the ground: {string.Join(",", Ground().Except(ground))}");

        async Task CaptureArrowAsync(string prefix)
        {
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            PublishWorldSelection();
            for (var i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            require(image.SavePng($"{prefix}-flight.png") == Error.Ok, "the flight capture was saved");
        }
    }

    // The installed "snapping twig" tile script (130 tiles of the start map): it creates eight critters of one prototype next to the PC (docs/world/template-sector-plants-runtime.md).
    private const int SnappingTwigScript = 1629;

    /// <summary>
    /// ARC-DEV-371 (E1-c3) native observation (stage "script-critters", only when named, with --hero, on a map window with the inventory active): the installed tile script 1629 (the snapping twig, which
    /// creates critters next to the PC through the script action create object) runs for the hero as a tile's script does, through the map's own placed-script runner. The stage checks that each critter it made is
    /// a created critter of the session next to the hero (within three tiles, PG12), carries the encounter flag 0x20000 (PG1), is held by the AI host with its row, and that the tile notification of its creation
    /// ran (nothing is left queued), then destroys them. NONE when the run made no critter (the script's own conditions).
    /// </summary>
    private async Task RunAreaScriptCrittersStageAsync()
    {
        for (long until = 0; _areaSession?.QueryHero() is not null && (ExtraArt() is null || _createdPrototypeRead is null || !InventoryActive) && SmokeWaiting(ref until);)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || !InventoryActive || _createdPrototypeRead is null || _mapTransfers is null)
        { GD.Print("ARC-DEV-371 native-smoke script-critters SKIP (needs --hero, an area session, the inventory, the map's transfers and the module's content)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-DEV-371 script-critters smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_SCRIPT_CRITTERS_SMOKE_FAILED");
        }
        if (HeroPoolPlace() is not { } hero) { GD.Print("ARC-DEV-371 native-smoke script-critters SKIP (the hero has no committed cell)"); return; }
        var map = new SessionMapId(CurrentAreaMap);
        var aiBefore = _aiForSmoke;
        _aiForSmoke = true;
        // ARC-DEV-405: as in the created-critter stage (ARC-DEV-394), a stage run earlier in the process can leave the world's test time set, and then ProcessWorld does not run in a native smoke: the frame
        // never reaches ProcessAreaAi, which hands the created critters to the AI host and runs the tile notifications of their creation (RunNpcTilePending). The frames of this stage run that AI pass
        // themselves, so the stage does not depend on what ran before it.
        async Task Settle(int frames = 3)
        {
            for (var i = 0; i < frames; i++) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); ProcessAreaAi(); Require(SettleSectorChartForSmoke(), "the sector chart's background read did not finish: " + SectorChartState()); SyncAreaInventory(); }
        }
        var before = session.QueryCreatedObjects(map).Select(o => o.Entity).ToHashSet(StringComparer.Ordinal);
        try
        {
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(AreaAiHostNow() is not null, "the AI host is built");
            // ARC-SCRIPT-3618: the three save paths apply a queued item hand-up before they capture.
            CheckSaveHandUps(session, Require);
            // Where the map's own snapping-twig tiles are (for the owner's re-check): the nearest ones to the hero.
            var twigs = _mapTransfers.ScriptTiles.Where(cell => _mapTransfers.TileScript(cell) is { Script: SnappingTwigScript })
                .OrderBy(cell => Math.Abs(cell.X - hero.Cell.X) + Math.Abs(cell.Y - hero.Cell.Y)).ToArray();
            GD.Print($"ARC-DEV-371 script-critters twig-tiles={twigs.Length} hero={hero.Cell.X},{hero.Cell.Y} nearest={string.Join(";", twigs.Take(5).Select(c => $"{c.X},{c.Y}"))}");
            for (long until = 0; RestockHostNow() is null && SmokeWaiting(ref until);) await Settle(1);
            Require(RestockHostNow() is not null, "the restock host is ready (the barter data loaded)");
            var placed = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(0, 0), -1, new(hero.Cell.X, hero.Cell.Y), 0, 0, SnappingTwigScript);
            var ran = _mapTransfers.PlacedRunner?.Invoke(placed, _ => "a teleport is not part of this stage");
            Require(ran is not null, "the map has a placed-script runner");
            GD.Print($"ARC-DEV-371 script-critters run outcome={ran!.Outcome} detail={ran.Detail}");
            var critters = session.QueryCreatedObjects(map).Where(o => o.Kind == SessionCreatedKind.Critter && !before.Contains(o.Entity)).ToArray();
            if (critters.Length == 0) { GD.Print($"ARC-DEV-371 native-smoke script-critters NONE (script {SnappingTwigScript} made no critter here: {ran.Outcome} {ran.Detail})"); return; }
            Require(ran.Outcome == AreaScriptedUseOutcome.NoTeleport, "the run applied");
            Require(critters.Select(c => c.Prototype).Distinct().Count() == 1 && ScriptCritterPrototype(critters[0].Prototype - AreaPrototypeItems.PrototypeOffset), "the critters are of one critter prototype");
            Require(critters.All(c => Math.Abs(c.Cell.X - hero.Cell.X) <= 3 && Math.Abs(c.Cell.Y - hero.Cell.Y) <= 3), "each critter is within three tiles of the hero (PG12)");
            Require(critters.All(c => session.QueryObjectFlags(c.Entity).CritterSet == SessionCreatedObject.EncounterCritterFlag), "each carries the encounter flag 0x20000 (PG1)");
            // ARC-SCRIPT-3613: a save right after the creating run, before any frame, first generates the critters' inventories and runs their tile notices.
            Require(_npcTilePending.Pending.Count(n => n.Held) >= critters.Length && _createdInventoryPending.Count >= critters.Length, "the creations wait for the frame");
            var saveFolder = ViewerAutomatedStorage.TempFolder("arc-script-3613-");
            var library = _saveLibraryForSelfTest;
            try
            {
                _saveLibraryForSelfTest = new(saveFolder);
                var savedName = SaveGame(null, "script critters", null, "self-test ");
                Require(savedName is not null, $"saved right after the run: {_quickSaveStatus}");
                Require(_createdInventoryPending.Count == 0 && _npcTilePending.Count == 0, "the save left nothing of the creations waiting");
                var held = session.QueryMapInventory(map);
                Require(critters.All(c => held?.Holders.Any(h => h.Entity == c.Entity && h.Kind == SessionHolderKind.Npc) == true), "the saved session holds each critter's inventory");
                GD.Print($"ARC-SCRIPT-3613 script-critters saved-after-run name={savedName} critters={critters.Length}");
            }
            finally { _saveLibraryForSelfTest = library; System.IO.Directory.Delete(saveFolder, recursive: true); }
            await Settle(6);
            var host = AreaAiHostNow()!;
            Require(critters.All(c => host.Scene.Npcs.Any(n => n.Entity == c.Entity) && host.IsEncounterCreature(c.Entity)), "the AI host holds each as an encounter creature");
            Require(critters.All(c => CreatedCrittersRow(c.Entity) is not null), "each has its row");
            // ARC-SCRIPT-3613: a save right after a script's teleport of one of them makes it first (the request waits for a frame in the host's queue).
            var mover = critters[0].Entity;
            var target = Enumerable.Range(-4, 9).SelectMany(dx => Enumerable.Range(-4, 9).Select(dy => new CellCoord(hero.Cell.X + dx, hero.Cell.Y + dy)))
                .First(cell => cell != host.Tile(mover) && host.ScriptTeleportRefusal(mover, cell) is null && critters.All(c => host.Tile(c.Entity) != cell) && cell != new CellCoord(hero.Cell.X, hero.Cell.Y));
            Require(host.RequestScriptTeleport(mover, target, Arcanum.Simulation.ChangeOfPlace.ChangeOfPlaceFlags.None, 0) == "queued" && host.PendingScriptTeleports.Count == 1, "the teleport waits");
            saveFolder = ViewerAutomatedStorage.TempFolder("arc-script-3613-");
            try
            {
                _saveLibraryForSelfTest = new(saveFolder);
                var savedName = SaveGame(null, "script teleport", null, "self-test ");
                Require(savedName is not null, $"saved right after the teleport: {_quickSaveStatus}");
                Require(host.PendingScriptTeleports.Count == 0 && session.QueryNpcPlace(mover)?.World == target, $"the saved session holds the critter on {target.X},{target.Y}: {session.QueryNpcPlace(mover)?.World}");
                GD.Print($"ARC-SCRIPT-3613 script-critters saved-after-teleport name={savedName} critter={mover} cell={target.X},{target.Y}");
            }
            finally { _saveLibraryForSelfTest = library; System.IO.Directory.Delete(saveFolder, recursive: true); }
            Require(_npcTilePending.Count == 0, "the tile notifications of the creations ran");
            // ARC-DEV-386 (E1-c4): each is a holder of the map's seed and its inventory was generated by the creation's restock body (the frame takes it once the barter data is loaded).
            for (long until = 0; _createdInventoryPending.Count > 0 && SmokeWaiting(ref until);) await Settle(1);
            Require(_createdInventoryPending.Count == 0, "the inventories of the created critters were taken (the restock host is ready)");
            var current = session.QueryMapInventory(map);
            Require(critters.All(c => current?.Holders.Any(h => h.Entity == c.Entity && h.Kind == SessionHolderKind.Npc) == true), "each is an NPC holder of the map's seed");
            Require(_createdInventoryDone.Values.All(r => r.Disposition != GameSessionDisposition.Rejected), "no restock body was refused");
            var goods = critters.Select(c => $"{c.Entity}:source={(CreatedCrittersRow(c.Entity) is { } row ? Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields?.Critter?.InventorySource ?? -1 : -2)}" +
                $",outcome={(_createdInventoryDone.TryGetValue(c.Entity, out var r) ? r.Regeneration?.Outcome.ToString() ?? "-" : "none")},items={current!.Holders.First(h => h.Entity == c.Entity).Items.Count}").ToArray();
            GD.Print($"ARC-DEV-386 script-critters inventories {string.Join(" ", goods)}");
            // The twig's critters have no inventory source; the first critter prototype of the module that has one is made next to the hero, as a script's create object makes it, and its goods are checked.
            var withSource = Enumerable.Range(1, 40000).Select(n => (Number: n, Row: CreatedObjectRows.Critter(_createdPrototypeRead, n + AreaPrototypeItems.PrototypeOffset, SessionCreatedObject.CritterPrefix + "1", CurrentAreaMap, 0, 0).Row))
                .Where(pair => pair.Row is not null && (Arcanum.Data.Combat.CombatFieldReader.Read(pair.Row).Fields?.Critter?.InventorySource ?? 0) != 0).Cast<(int Number, AreaObjectRecord? Row)>().FirstOrDefault();
            if (withSource.Row is null) GD.Print("ARC-DEV-386 script-critters no critter prototype with an inventory source was found");
            else
            {
                var source = Arcanum.Data.Combat.CombatFieldReader.Read(withSource.Row).Fields!.Critter!.InventorySource;
                var made = session.CreateCritterNear(session.Version, withSource.Number + AreaPrototypeItems.PrototypeOffset, map, new(hero.Cell.X, hero.Cell.Y), AreaDropMapNow()!);
                Require(made.Object is not null, "a critter with an inventory source is made");
                var stocked = made.Object!;
                QueueCreatedInventory(stocked.Entity);
                for (long until = 0; _createdInventoryPending.Count > 0 && SmokeWaiting(ref until);) await Settle(1);
                _createdInventoryDone.TryGetValue(stocked.Entity, out var stock);
                Require(_createdInventoryPending.Count == 0 && stock is not null && stock.Disposition == GameSessionDisposition.Changed, "its restock body ran");
                var items = session.QueryMapInventory(map)!.Holders.First(h => h.Entity == stocked.Entity).Items;
                GD.Print($"ARC-DEV-386 script-critters stocked prototype={withSource.Number} source={source} outcome={stock!.Regeneration?.Outcome} coins={stock.Regeneration?.Coins} items={items.Count} wield-steps={stock.Regeneration?.Wield?.Steps.Count ?? 0}");
                Require(session.DestroyCreatedObject(session.Version, stocked.Entity).Disposition == GameSessionDisposition.Changed, "the stocked critter is destroyed");
                Require(session.QueryMapInventory(map)!.Holders.All(h => h.Entity != stocked.Entity) && session.QueryNpcGold(stocked.Entity) is null, "its holder and its goods went with it");
            }
            GD.Print($"ARC-DEV-371 script-critters made={critters.Length} prototype={critters[0].Prototype} cells={string.Join(";", critters.Select(c => $"{c.Cell.X},{c.Cell.Y}"))} tile-runs={_npcTileRuns.Count(r => critters.Any(c => c.Entity == r.Npc))}");
            foreach (var critter in critters) Require(session.DestroyCreatedObject(session.Version, critter.Entity).Disposition == GameSessionDisposition.Changed, "a critter is destroyed");
            await Settle(6);
            Require(critters.All(c => host.Scene.Npcs.All(n => n.Entity != c.Entity)) && session.QueryAllObjectFlags().All(f => critters.All(c => c.Entity != f.Entity)), "the host dropped them and their flags went");
            GD.Print("ARC-DEV-371 native-smoke script-critters PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = area.Snapshot.RuntimeMap, Script = SnappingTwigScript, Made = critters.Length, Prototype = critters[0].Prototype }));
        }
        finally
        {
            foreach (var made in session.QueryCreatedObjects(map).Where(o => o.Kind == SessionCreatedKind.Critter && !before.Contains(o.Entity)).ToArray()) session.DestroyCreatedObject(session.Version, made.Entity);
            SyncAreaInventory();
            _aiForSmoke = aiBefore;
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
    }
}
