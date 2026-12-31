using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-RENDER-5716 native observation (in the follower-home stage, after the visitor's death there): the corpse of a companion away from its home map lies in the art of what it wears (AreaNpcWornArt, ledger BA7): in its map
    // data's armour, bare once that is looted, and, raised, given another armour and killed again, it falls and lies in that one; each time the same after a save and a load on the map. ARC_VISITOR_WORN_CAPTURE (a path prefix) saves views; they stay local.
    private async Task CheckVisitorWornBodySmokeAsync(string entity, AreaObjectKey key, Action<bool, string> require)
    {
        if (_combatHost is null || _canvas is null || _readyArea is not { } area || PrototypeItems() is not { } prototypes) { GD.Print("ARC-RENDER-5716 native-smoke visitor-worn NONE (no combat host or item prototypes)"); return; }
        var template = _companionTemplates.Single(t => t.Entity == entity);
        var stored = AreaCompanionBodies.BodyOf(template)!.Value.Visual.RawArt;
        var (aiBefore, focused, hudWas, library) = (_aiForSmoke, _worldFocused, _hud?.Visible ?? false, _saveLibraryForSelfTest);
        var capture = System.Environment.GetEnvironmentVariable("ARC_VISITOR_WORN_CAPTURE");
        using var archives = new AreaArtArchives();
        var saves = ViewerAutomatedStorage.TempFolder("arc-render-5716-");
        // The quick save the transfer stage loads after this one stays as it is.
        _saveLibraryForSelfTest = new(saves);
        _worldFocused = false; _aiForSmoke = true;
        uint Wanted() => AreaNpcWornArt.Changed(template.Speaker.Row, entity, _areaSession!, item => _combatHost!.HeldItemFields(_areaSession!, entity, item)?.Item?.UseArtFragment) ?? stored;
        async Task Settle()
        {
            TickAreaClock(_talkSmokeHostMs += 50);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SyncAreaInventory(); FlushSpellLog(null); ProcessAreaAi(); ProcessHeroKnockdown();
        }
        // The body drawn on the canvas is a frame of a dying animation of the art `aid` (just after the kill the get-up of the raise may still show).
        async Task Lies(uint aid, string name, int settle = 4, bool falling = false)
        {
            for (var step = 0; step < settle; step++) await Settle();
            var drawn = _canvas!.AreaVisibleCommands.FirstOrDefault(c => c.Identity == key);
            if (capture is { Length: > 0 } && drawn is not null)
            {
                _camera!.ResetWorld(new GamepadLab.Core.Vec2(drawn.Destination.X + drawn.Destination.Width / 2d, drawn.Destination.Y + drawn.Destination.Height / 2d), WorldViewport, 2);
                if (_hud is not null) _hud.Visible = false;
                _canvas.SetActorVisibilityForReadback(false); // the hero stands on the body after the loot walk
                for (var i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = GetViewport().GetTexture().GetImage();
                if (_hud is not null) _hud.Visible = hudWas;
                _canvas.SetActorVisibilityForReadback(true);
                require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
            }
            var visual = drawn is null ? null : template.Visuals.GetValueOrDefault(drawn.Visual) ?? (TryBodyVisual(drawn.Visual, out var shown) ? shown : null);
            var art = visual?.RawArt;
            int? animation = visual is null ? null : new[] { AreaFallenPoses.FallDown, AreaFallenPoses.Decapitation, AreaFallenPoses.BlownOutChunk, AreaFallenPoses.SeveredLeg, AreaFallenPoses.GetUp }
                .Where(one => AreaFallenPoses.Load(visual, area.ArtSources.GetValueOrDefault(visual.Entry.Source), one, archives, AreaBodyFacing.Of(_aiHost, _areaSession!, CurrentAreaMap, entity)).Frames.Any(f => f.Key == drawn!.Frame)).Select(one => (int?)one).FirstOrDefault();
            GD.Print($"ARC-RENDER-5716 visitor-worn {name} art=0x{art ?? 0:X8} wanted=0x{aid:X8} animation={animation} frame={drawn?.Frame.Entry.Ordinal}#{drawn?.Frame.Frame}");
            require(Wanted() == aid, $"{name}: the rule gives the art 0x{aid:X8}, not 0x{Wanted():X8}");
            require(art == aid, $"{name}: the body drawn is of the art 0x{aid:X8}, not 0x{art ?? 0:X8}");
            require(animation is not null && (falling || animation != AreaFallenPoses.GetUp), $"{name}: its frame is one of a dying animation of that art, not {animation}");
        }
        async Task Reload(uint aid, string name)
        {
            var before = _areaSession;
            QuickSave(); QuickLoad();
            require(_areaSession is { } loaded && !ReferenceEquals(loaded, before), "the quick load gave a new session: " + _quickSaveStatus);
            // The frame's ProcessWorld builds the cast host of the loaded session; Settle does not run it.
            require(SpellCasterNow() is not null, "the loaded session has its cast host");
            await Lies(aid, name);
        }
        try
        {
            var armour = _areaSession!.QueryNpcHolder(entity)?.Holder.Items.FirstOrDefault(item => item.Facts.InventoryLocation == (int)EquipmentSlot.Armor);
            require(armour is not null && Wanted() == stored, $"the dead visitor wears its map data's armour ({armour?.Entity ?? "none"})");
            await Lies(stored, "own");
            var looted = _inventoryHost!.Loot(_areaSession, entity, armour!.Entity);
            require(AreaInventoryHost.Moved(looted), $"the armour was looted from the body: {looted.Failure}");
            var bare = Wanted();
            require(bare != stored, "the armour taken changes the art");
            await Lies(bare, "looted");
            await Reload(bare, "looted-loaded");
            var raised = _areaSession!.Heal(_areaSession.Version, _combatHost.Build(_areaSession, entity).Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            require(raised.Disposition == GameSessionDisposition.Changed, $"the visitor was raised: {raised.Failure}");
            for (var step = 0; step < 4; step++) await Settle();
            require(_areaCompanions?.Companions.Any(c => c.Entity == entity) == true, "the raised visitor is a companion of the group again");
            // Another body armour than its map data's, given and put on as the follower's gate does: the first of the installed items whose art differs from both.
            foreach (var number in Enumerable.Range(8000, 400))
            {
                if (Wanted() != bare && Wanted() != stored) break;
                if (prototypes.Item(number) is not { } item || item.Kind.Type != SessionItemType.Armor || prototypes.Fields(number)?.Item is null) continue;
                var made = _areaSession.CreateItemForHero(_areaSession.Version, item.Kind, _ => SessionInsertVerdict.Accepted, AreaEvents.ItemScriptHost);
                if (made is not { Failure: GameSessionFailure.None, Item: { } given }) continue;
                if (_areaSession.GiveItemToNpc(_areaSession.Version, entity, given, _ => SessionInsertVerdict.Accepted, scripts: AreaEvents.ItemScriptHost).Failure == GameSessionFailure.None)
                    _areaSession.RewieldNpc(_areaSession.Version, entity, true, AreaEvents);
            }
            var other = Wanted();
            require(other != bare && other != stored, "the raised visitor wears another body armour than its map data's");
            var killed = _areaSession.ApplyDamage(_areaSession.Version, _combatHost.Build(_areaSession, entity).Combat!.Target, new LifeDamage { HitPoints = 1000 });
            require(killed.Outcome?.Events.HasFlag(LifeEvents.Died) == true, $"the kill landed: {killed.Disposition} {killed.Failure}");
            await Lies(other, "died-falling", settle: 3, falling: true);
            await Lies(other, "died", settle: 40);
            await CheckVisitorPoolSmokeAsync(entity, key, "died", require);
            await Reload(other, "died-loaded");
            await CheckVisitorPoolSmokeAsync(entity, key, "loaded", require);
            GD.Print($"ARC-RENDER-5824 native-smoke visitor-pool PASS visitor={entity} map={CurrentAreaMap}");
            GD.Print($"ARC-RENDER-5716 native-smoke visitor-worn PASS visitor={entity} map={CurrentAreaMap} own=0x{stored:X8} bare=0x{bare:X8} other=0x{other:X8}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            _saveLibraryForSelfTest = library; _aiForSmoke = aiBefore; _worldFocused = focused;
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
            try { System.IO.Directory.Delete(saves, recursive: true); } catch (System.IO.IOException) { }
        }
    }
}
