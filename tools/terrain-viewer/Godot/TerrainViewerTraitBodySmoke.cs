using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// ARC-MAGIC-046 (MA-8 second slice) native observation (stage "trait-body", only when named, with --hero, on a map window with the inventory active): Polymorph (spell 49) cast by a script with no caster
    /// on the first NPC the AI host holds with a human body draws the NPC as a monster body of the species the spell's Trait component chose (class 12, the record's species and palette, its
    /// own cell and facing), through the moving bodies the canvas draws; the END's restore draws its own body again. The hero is drawn with a monster body and, under the four body spells, with the elemental's (the rules
    /// around them are headless, QuestScenarioTraitRulesRealDataTests, ARC-DEV-4766). ARC_AREA_TRAIT_CAPTURE=PREFIX saves the window before, polymorphed and restored as PREFIX-before.png, -after.png and -restored.png (a local, ignored path).
    /// </summary>
    private async Task RunAreaTraitBodyStageAsync()
    {
        for (long until = 0; _areaSession?.QueryHero() is not null && (ExtraArt() is null || _createdPrototypeRead is null || !InventoryActive) && SmokeWaiting(ref until);)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || !InventoryActive || ExtraArt() is not { } extra || _createdPrototypeRead is not { } read)
        { GD.Print("ARC-MAGIC-046 native-smoke trait-body SKIP (needs --hero, an area session, the inventory and the module's content)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-MAGIC-046 trait-body smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_TRAIT_BODY_SMOKE_FAILED");
        }
        var map = new SessionMapId(CurrentAreaMap);
        if (HeroPoolPlace() is null) { GD.Print("ARC-MAGIC-046 native-smoke trait-body SKIP (the hero has no committed cell)"); return; }

        var aiBefore = _aiForSmoke;
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        _aiForSmoke = true;
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_TRAIT_CAPTURE");
        // Real frames, with the area clock ticked by hand (a native smoke's viewer does not tick it itself; a script's cast with no caster begins at an event of the session's queue).
        // The smoke's own world frames are not mixed in: they run on another clock than the real ones and the grid's observations would arrive out of order.
        async Task Settle(int frames = 3)
        {
            for (var i = 0; i < frames; i++)
            {
                TickAreaClock(_talkSmokeHostMs += 100);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                SyncAreaInventory(); FlushSpellLog(null);
            }
        }
        async Task Shot(string name)
        {
            await Settle(3);
            if (capture is not { Length: > 0 }) return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (image is null || image.SavePng($"{capture}-{name}.png") != Error.Ok) throw new InvalidOperationException("AREA_TRAIT_CAPTURE_FAILED " + name);
        }
        string? entity = null;
        var runs = new List<int>();
        try
        {
            for (long until = 0; (AreaAiHostNow() is null || SpellCasterNow() is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(AreaAiHostNow() is { } && SpellCasterNow() is not null, "the AI host and the cast host are built");
            var host = AreaAiHostNow()!;
            // Polymorph's own target mask decides which critter a cast may take (no animals, say): the one chosen is a critter the BEGIN area accepts.
            bool Polymorphable(string id)
            {
                var caster = SpellCasterNow()!;
                return caster.Facts(id) is { } facts && caster.InvocationWorld().TargetMatchesBeginArea(new Arcanum.Simulation.Magic.SpellInvocation(49, null, null, facts, Arcanum.Simulation.Magic.SpellLocation.None));
            }
            // Living hosted NPCs with a human body whose monster body (Polymorph's species 20) reads from the window's archives. The map's opening script kills some NPCs at their first heartbeat, which comes
            // when the hero's window reaches them, so each candidate gets the hero beside it and some frames, and the first one still alive is the target.
            var candidates = host.Scene.Npcs.Where(n => Number(n.Row, CurrentArtSlot) is { } own && own >> 28 is 2 or 14 && n.Row.WorldX is not null && !session.QueryNpcDead(n.Entity)
                && AreaCreatedCritterArt.Load(TraitArtId(own, new(20, 0)), area.ArtSources, extra.MappedName).Status == AreaCreatedCritterArtStatus.Ready)
                // A unique NPC art (class 14) keeps its rotation in other bits than a critter art (0x502880), so those candidates go first when the map has them.
                .OrderBy(n => Number(n.Row, CurrentArtSlot) >> 28 == 14 ? 0 : 1).Take(16).ToArray();
            AreaAiNpc? npc = null;
            if (_worldActor.Session is AreaGridSession grid)
            {
                foreach (var candidate in candidates)
                {
                    var npcCell = LiveWorldCell(candidate.Row);
                    var place = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
                    try { AreaSmokePlace(place, AreaSmokeStandable(place, new(checked((int)(npcCell.X - grid.Chart.OriginX)), checked((int)(npcCell.Y - grid.Chart.OriginY))), 2)); }
                    catch (InvalidOperationException) { continue; }
                    PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                    await Settle(30);
                    if (session.QueryNpcDead(candidate.Entity) || !Polymorphable(candidate.Entity)) continue;
                    npc = candidate; break;
                }
            }
            if (npc is null) { GD.Print($"ARC-MAGIC-046 native-smoke trait-body NONE (none of {candidates.Length} hosted NPCs with a human body and a readable monster body stays alive and takes Polymorph beside the hero)"); return; }
            entity = npc.Entity;
            var key = npc.Row.Key;
            // ARC-RENDER-5618: Body of Air's body (species 28, palette 1) reads too, on the stand the missing-art repair names.
            var air = AreaCreatedCritterArt.Load(TraitArtId(Number(npc.Row, CurrentArtSlot) ?? 0, new(28, 1)), area.ArtSources, extra.MappedName);
            Require(air.Status == AreaCreatedCritterArtStatus.Ready, $"the air elemental's body reads for a transformed critter ({air.Status} {air.Detail})");
            var before = AreaMovingCommands()?.FirstOrDefault(c => c.Identity == key);
            // A standing NPC is a static body of the map's canvas (no moving command) until it moves; a moving one is drawn as its own human body.
            Require(before is null || before.ArtClass is 2 or 14, $"the critter is first drawn as its own human body (class {before?.ArtClass})");
            GD.Print($"ARC-MAGIC-046 trait-body target={npc.Entity} key={key} own-class={Number(npc.Row, CurrentArtSlot) >> 28} before-moving={(before is null ? "static" : "class " + before.ArtClass)}");
            await Shot("before");
            GD.Print($"ARC-MAGIC-046 trait-body target-dead-after-shot={session.QueryNpcDead(entity)}");

            // A script's cast with no caster at the critter: its BEGIN is an event the next frames fire.
            int Cast(int spell, string target)
            {
                var caster = SpellCasterNow() ?? throw new InvalidOperationException("AREA_TRAIT_BODY_NO_CAST_HOST");
                var attempt = caster.CastByScript(null, spell, target, free: true, unresistable: true);
                if (attempt.Outcome != SpellCastAttemptOutcome.Started)
                {
                    var facts = caster.Facts(target);
                    var probe = facts is null ? null : new Arcanum.Simulation.Magic.SpellInvocation(spell, null, null, facts, Arcanum.Simulation.Magic.SpellLocation.None);
                    GD.Print($"ARC-MAGIC-046 trait-body refused spell={spell} target={target} facts={(facts is null ? "none" : $"type={facts.Type} flags={facts.ObjectFlags:X}/{facts.SpellFlags:X}/{facts.CritterFlags:X}")} begin-area={(probe is null ? "?" : caster.InvocationWorld().TargetMatchesBeginArea(probe))} dead={session.QueryNpcDead(target)}");
                }
                Require(attempt.Outcome == SpellCastAttemptOutcome.Started && attempt.RunId is not null, $"the script cast of spell {spell} started: {attempt.Outcome} {attempt.Run?.Creation?.Status} {attempt.Run?.Creation?.Check}");
                runs.Add(attempt.RunId!.Value);
                return attempt.RunId.Value;
            }
            async Task Until(Func<bool> done, string why)
            {
                // frames: each iteration steps the synthetic world clock
                for (var i = 0; i < 120 && !done(); i++) await Settle(1);
                Require(done(), why);
            }
            var polymorph = Cast(49, entity!);
            await Until(() => session.QueryTraitArt(entity!) is not null, $"the BEGIN of Polymorph put a monster body on the critter (log {string.Join(",", (SpellCasterNow()?.Log ?? []).TakeLast(10).Select(e => $"{e.Kind}:{e.Value}"))})");
            var art = session.QueryTraitArt(entity!)!.Value;
            await Settle(4);
            var monster = AreaMovingCommands()?.FirstOrDefault(c => c.Identity == key);
            GD.Print($"ARC-MAGIC-046 trait-body entity={entity!} species={art.Species} palette={art.Palette} drawn-class={monster?.ArtClass} traitBodies={_traitBodies.Count}");
            Require(monster is not null && monster.ArtClass == 12, "the critter is drawn with a monster body (art class 12)");
            Require(TryBodyVisual(monster!.Visual, out var visual) && visual.RawArt >> 28 == 12 && (visual.RawArt >> 23 & 31) == art.Species && (visual.RawArt >> 4 & 3) == art.Palette, "its visual is the record's species and palette");
            Require(AreaFrames().ContainsKey(monster.Frame), "its frame is in the map's repository");
            Require(AreaMovingCommands()!.Count(c => c.Identity == key) == 1, "one command draws the critter");
            await Shot("after");

            // The END: the restore draws the critter's own body again.
            SpellCasterNow()!.Act(new(SessionSpellRunActionKind.ForceEnd, polymorph));
            FlushSpellLog(null);
            await Until(() => session.QueryTraitArt(entity!) is null, "the END of Polymorph took the monster body off");
            await Settle(4);
            var restored = AreaMovingCommands()?.FirstOrDefault(c => c.Identity == key);
            Require(restored is null || restored.ArtClass is 2 or 14, "the critter is drawn as its own human body again");
            Require(_traitBodies.Count == 0, "no monster body is kept");
            await Shot("restored");

            // ARC-MAGIC-052: the hero polymorphed into a monster is drawn with that body's profile (class 12, the record's species), and with its own body again at the END.
            await Shot("hero-before");
            var heroPoly = Cast(49, SessionSpellCaster.Hero);
            await Until(() => session.QueryTraitArt(SessionSpellCaster.Hero) is not null, "the BEGIN of Polymorph put a monster body on the hero");
            var heroArt = session.QueryTraitArt(SessionSpellCaster.Hero)!.Value;
            await Until(() => WantedHeroBody().IsMonster && _worldActor.Profile.Idle.Selector >> 28 == 12, $"the hero is drawn with a monster profile ({_heroBodyStatus})");
            var monsterProfile = _worldActor.Profile;
            GD.Print($"ARC-MAGIC-052 trait-body hero-monster species={heroArt.Species} status={_heroBodyStatus} idle=0x{monsterProfile.Idle.Selector:X8} walk=0x{monsterProfile.Walk.Selector:X8} run=0x{monsterProfile.Run!.Selector:X8} "
                + $"vault=0x{monsterProfile.Vault!.Selector:X8} attack=0x{monsterProfile.Attack!.Selector:X8} fall={(monsterProfile.FallDown is null ? "none" : "yes")} timing-walk={_worldActor.AreaGaitTiming?.ArtRate(MovementGait.Walk)}");
            Require((monsterProfile.Idle.Selector >> 23 & 31) == heroArt.Species && ReferenceEquals(_readyActorPlan?.Profile, monsterProfile), "the plan draws the monster profile of the record's species");
            Require(_readyActor is { } drawnHero && drawnHero.TextureKey.Selector >> 28 == 12 && _cache.TryGet(drawnHero.TextureKey, out _), "the drawn hero frame is a monster frame and uploaded: " + _readyActor?.TextureKey);
            await Shot("hero-after");
            // Ledger ST1, R6478-3: this shape has no crouch ART, so the hero does not start to sneak under the Original rules and does under Steamwoven.
            Require(!_bodies.HeroHasCrouchArt(), $"the shape of species {heroArt.Species} has no crouch ART");
            var rules = session.Rules.Mode;
            foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
            {
                session.SelectRules(mode);
                session.ToggleHeroConcealment(session.Version);
                Require(session.IsConcealed(SessionCombatant.Hero) == (mode == RuleMode.Steamwoven), $"the shaped hero sneaks under Steamwoven only: {mode}");
            }
            session.ToggleHeroConcealment(session.Version);
            session.SelectRules(rules);
            Require(!session.IsConcealed(SessionCombatant.Hero), "the shaped hero stands up");
            GD.Print($"trait-body hero-sneak species={heroArt.Species} crouch=none original=refused steamwoven=sneaks");
            SpellCasterNow()!.Act(new(SessionSpellRunActionKind.ForceEnd, heroPoly));
            FlushSpellLog(null);
            await Until(() => session.QueryTraitArt(SessionSpellCaster.Hero) is null && !WantedHeroBody().IsMonster && _worldActor.Profile.Idle.Selector >> 28 != 12, "the END of Polymorph gave the hero its own body back");
            await Shot("hero-restored");

            // ARC-COMBAT-1943: the refused attack of a hero in Body of Air shows line 25 in the message bar (the decision is QuestScenarioTraitRulesRealDataTests').
            {
                var bodyAir = Cast(13, SessionSpellCaster.Hero);
                await Until(() => HeroClickSpells().BodyOfAir, "the BEGIN of Body of Air wrote spell flag 0x4 on the hero");
                Require(HeroRequests.ClickGoalOf("atk:smoke", false, false) == HeroClickGoal.None, "a hero in Body of Air builds no attack goal");
                Require(RefuseAttackInBodyOfAir() && !string.IsNullOrEmpty(_bodyOfAirLine), "the message bar was given line 25 (text kind 6)");
                GD.Print($"ARC-COMBAT-1943 trait-body hero-air refused line=\"{_bodyOfAirLine}\"");
                SpellCasterNow()!.Act(new(SessionSpellRunActionKind.ForceEnd, bodyAir));
                FlushSpellLog(null);
                await Until(() => !HeroClickSpells().BodyOfAir && session.QueryTraitArt(SessionSpellCaster.Hero) is null, "the END of Body of Air cleared spell flag 0x4");
            }

            // ARC-MAGIC-1219 (owner D1, D3): the four body spells (air, fire, water, earth) put their elemental body on the hero: its weapon part follows combat mode, an attack plays an ART of its own (not the stand
            // pose), the elementals' palette 1 is read as palette 0 (their ARTs hold no other), and the END takes the body off (the worn items and the END orders are QuestScenarioTraitRulesRealDataTests').
            var seen = new HashSet<int>();
            async Task StunFrame()
            {
                // One host frame of 50 ms with the goal and the knock-down steps, which Settle leaves out.
                TickAreaClock(_talkSmokeHostMs += 50);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                SyncAreaInventory(); FlushSpellLog(null); ProcessAreaAi(); ProcessHeroKnockdown();
            }
            async Task RequireBlend(int species, string pose)
            {
                SyncAreaBodyStyles();
                // A changed style holds the last submission until the canvas's next frame.
                for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var drawn = _canvas!.HeroDrawnForSelfTest();
                Require(drawn is { } hero && hero.Command.Additive == species is 26 or 27 or 28 && (!hero.Command.Additive || hero.Command is { Unlit: true, Alpha: 255 } && hero.Light == Colors.White),
                    $"species {species} {pose}: the fire, water and air bodies are drawn additive and unlit, the earth body is not: additive={drawn?.Command.Additive} light={drawn?.Light}");
            }
            // ARC-RENDER-5610: the capture of the blend (local, ignored): at each cell of ARC_AREA_TRAIT_PLACES ("dx,dy;dx,dy", cells from the hero's place) the hero's elemental body standing and stunned, drawn opaque as before the
            // change (no body style, the one difference) and as now, from one frame. Files PREFIX-blend-SPECIES-PLACE-stand|stun-before|after.png.
            var blendFrom = HeroPoolPlace()!.Value.Cell;
            async Task BlendShots(int species)
            {
                if (capture is not { Length: > 0 } || System.Environment.GetEnvironmentVariable("ARC_AREA_TRAIT_PLACES") is not { Length: > 0 } listed || _worldActor.Session is not AreaGridSession at) return;
                var hud = _hud?.Visible ?? false;
                if (_hud is not null) _hud.Visible = false;
                async Task Pair(string name)
                {
                    foreach (var after in new[] { false, true })
                    {
                        if (after) { _bodyStyleStamp = null; SyncAreaBodyStyles(); } else { SyncAreaBodyStyles(); _canvas!.SetAreaBodyStyles(null, null); }
                        for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var image = GetViewport().GetTexture().GetImage();
                        Require(image.SavePng($"{capture}-blend-{species}-{name}-{(after ? "after" : "before")}.png") == Error.Ok, "the capture was saved");
                    }
                }
                var index = 0; var from = blendFrom;
                foreach (var cell in listed.Split(';').Select(part => part.Split(',').Select(int.Parse).ToArray()))
                {
                    var runtime = new AreaMapRuntime(area.Snapshot, at.Snapshot, at.Chart);
                    AreaSmokePlace(runtime, AreaSmokeStandable(runtime, new(checked((int)(from.X + cell[0] - at.Chart.OriginX)), checked((int)(from.Y + cell[1] - at.Chart.OriginY))), 2));
                    PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                    await Settle(4);
                    await Pair($"{index}-stand");
                    session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new Arcanum.Simulation.Combat.LifeDamage { Effects = Arcanum.Simulation.Combat.CriticalHitEffects.Stun });
                    // frames: each iteration steps the synthetic world clock
                    for (var i = 0; i < 40 && _worldActor.DownPose is not { Action: ActorDiagnosticAction.Stunned, Frame: >= 8 }; i++) await StunFrame();
                    await Pair($"{index}-stun");
                    HeroRunsHost()?.LoseAll("SMOKE_STUN_CUT");
                    // frames: each iteration steps the synthetic world clock
                    for (var i = 0; i < 40 && _worldActor.DownPose is not null; i++) await StunFrame();
                    index++;
                }
                if (_hud is not null) _hud.Visible = hud;
            }
            foreach (var spell in new[] { 13, 18, 23, 28 })
            {
                try
                {
                    var run = Cast(spell, SessionSpellCaster.Hero);
                    await Until(() => session.QueryTraitArt(SessionSpellCaster.Hero) is not null, $"the BEGIN of spell {spell} put a body on the hero");
                    var body = session.QueryTraitArt(SessionSpellCaster.Hero)!.Value;
                    Require(body.Species is 3 or 26 or 27 or 28, $"spell {spell} is an elemental body (species {body.Species})");
                    seen.Add(body.Species);
                    Require(_bodies.HeroHasCrouchArt(), $"the elemental body of species {body.Species} has a crouch ART");
                    await Until(() => WantedHeroBody() is { IsMonster: true, MonsterSpecies: var species } && species == body.Species && _worldActor.Profile.Idle.Selector >> 28 == 12
                        && (_worldActor.Profile.Idle.Selector >> 23 & 31) == body.Species, $"spell {spell}: the hero is drawn as species {body.Species} ({_heroBodyStatus})");
                    Require(!_heroBodyFailures.Keys.Any(f => f.IsMonster), $"spell {spell}: the elemental body read (palette {body.Palette} asked): {string.Join("; ", _heroBodyFailures.Select(f => f.Key.Label + " " + f.Value))}");
                    var calm = _worldActor.Profile;
                    // PR5: the elementals' ARTs hold palette 0 only, so palette 1 is drawn as 0; the earth elemental holds the palette.
                    var expectedPalette = body.Species is 26 or 27 or 28 ? 0 : body.Palette;
                    Require(calm.Actions.All(a => calm.Resource(a).Palette == expectedPalette), $"spell {spell}: the frames are palette {expectedPalette}");
                    Require(calm.Provenance.StartsWith($"hero monster body species{body.Species} "), "the provenance names the monster body: " + calm.Provenance);
                    Require(_readyActor is { } calmFrame && calmFrame.TextureKey.Selector >> 28 == 12 && _cache.TryGet(calmFrame.TextureKey, out _), "the drawn frame is the elemental's and uploaded");

                    // ARC-RENDER-5610 (0x452B00, 0x443170).
                    await RequireBlend(body.Species, "standing");
                    if (body.Species is 26 or 27 or 28) await BlendShots(body.Species);

                    // ARC-COMBAT-5562: the air elemental's stunned ART (over 1 MiB) is read, so a stun of a hero in Body of Air plays that body's own animation 23.
                    if (body.Species == 28)
                    {
                        // The saved views leave the diagnostic panel out.
                        var hudShown = _hud?.Visible ?? false;
                        if (_hud is not null) _hud.Visible = false;
                        await Shot("hero-air");
                        var stun = session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new Arcanum.Simulation.Combat.LifeDamage { Effects = Arcanum.Simulation.Combat.CriticalHitEffects.Stun });
                        Require(stun.Outcome?.Events.HasFlag(Arcanum.Simulation.Combat.LifeEvents.Stunned) == true, $"the stun landed on the hero in Body of Air: {stun.Disposition} {stun.Failure}");
                        // frames: each iteration steps the synthetic world clock
                        for (var i = 0; i < 40 && _worldActor.DownPose is not { Action: ActorDiagnosticAction.Stunned, Frame: >= 8 }; i++) await StunFrame();
                        var stunnedPose = _worldActor.DownPose; var stunnedKey = _readyActor?.TextureKey;
                        await RequireBlend(body.Species, "stunned");
                        await Shot("hero-air-stunned");
                        if (_hud is not null) _hud.Visible = hudShown;
                        Require(stunnedPose is { Action: ActorDiagnosticAction.Stunned } && calm.Stunned is { } own && (own.Selector >> 6 & 31) == 23 && stunnedKey?.Selector == own.Selector && _cache.TryGet(stunnedKey.Value, out _),
                            $"the hero in Body of Air is drawn with that body's stunned ART: pose {stunnedPose} key {stunnedKey}");
                        GD.Print($"ARC-COMBAT-5562 trait-body hero-air stunned frame={stunnedKey!.Value.Frame}/{calm.Stunned!.FramesPerGroup} selector=0x{calm.Stunned.Selector:X8} keys={_heroBodies[WantedHeroBody()].Textures.Count}");
                        HeroRunsHost()?.LoseAll("SMOKE_STUN_CUT");
                        // frames: each iteration steps the synthetic world clock
                        for (var i = 0; i < 40 && _worldActor.DownPose is not null; i++) await StunFrame();
                        Require(session.QueryHeroLife()?.Status.IsActive == true && _worldActor.DownPose is null, "the cut stun's end stands the hero");
                    }

                    // Combat mode: the weapon part 1, the attack ART of its own (a stand-in would play the stand pose), the fire elemental's low attack.
                    if (!HeroInCombatMode) ToggleCombatMode();
                    await Until(() => HeroInCombatMode && WantedHeroBody() is { Weapon: 1 } armedBody && _heroBodies.TryGetValue(armedBody, out var armedLoad) && ReferenceEquals(armedLoad.Profile, _worldActor.Profile) && ReferenceEquals(_readyActorPlan?.Profile, _worldActor.Profile),
                        $"spell {spell}: combat mode draws the weapon part 1 body ({_heroBodyStatus}; {_combatModeNotice})");
                    var armed = _worldActor.Profile; var load = _heroBodies[WantedHeroBody()];
                    Require((armed.Attack!.Selector & 15) == 1 && armed.Attack.Ordinal != armed.Idle.Ordinal, $"spell {spell}: the attack is an ART of its own, not the stand: 0x{armed.Attack.Selector:X8} 0x{armed.Idle.Selector:X8}");
                    Require((body.Species == 26) == (armed.LowAttack is not null), $"spell {spell}: the fire elemental alone has its own low attack");
                    Require(armed.Throw is null, "the throw ART is not loaded");
                    var placement = _worldActor.Placement();
                    var stand = load.Textures[load.Plan(placement with { Action = ActorDiagnosticAction.Idle, Frame = 0 }).Current.TextureKey];
                    var strike = load.Textures[load.Plan(placement with { Action = ActorDiagnosticAction.Attack, Frame = armed.Attack.ActionFrame }).Current.TextureKey];
                    Require(!stand.Rgba.AsSpan().SequenceEqual(strike.Rgba), $"spell {spell}: the attack frame differs from the stand pose");
                    GD.Print($"ARC-MAGIC-1219 trait-body spell={spell} species={body.Species} palette-asked={body.Palette} palette-read={expectedPalette} "
                        + $"calm idle=0x{calm.Idle.Selector:X8} walk=0x{calm.Walk.Selector:X8} armed idle=0x{armed.Idle.Selector:X8} attack=0x{armed.Attack.Selector:X8} low={(armed.LowAttack is null ? "none" : "own")} keys={load.Textures.Count}");
                    if (HeroInCombatMode) ToggleCombatMode();
                    await Until(() => !HeroInCombatMode && WantedHeroBody() is { Weapon: 0 } calmBody && _heroBodies.TryGetValue(calmBody, out var calmLoad) && ReferenceEquals(calmLoad.Profile, _worldActor.Profile), $"spell {spell}: leaving combat mode draws the weapon part 0 body");

                    // The END: the hero's own body and no trait record.
                    SpellCasterNow()!.Act(new(SessionSpellRunActionKind.ForceEnd, run));
                    FlushSpellLog(null);
                    await Until(() => session.QueryTraitArt(SessionSpellCaster.Hero) is null && !WantedHeroBody().IsMonster && _worldActor.Profile.Idle.Selector >> 28 != 12,
                        $"spell {spell}: the END gave the hero its own body back");
                    await RequireBlend(-1, "restored");
                }
                finally { if (HeroInCombatMode) ToggleCombatMode(); }
            }
            Require(seen.SetEquals([3, 26, 27, 28]), $"the four body spells made the four elementals (saw {string.Join(",", seen.Order())})");
            GD.Print("ARC-RENDER-5610 trait-body blend: species 26, 27 and 28 additive and unlit, 3 and the restored body opaque");
        }
        finally
        {
            foreach (var run in runs) if (session.QuerySpellRuns()[run] is not null) SpellCasterNow()?.Act(new(SessionSpellRunActionKind.ForceEnd, run));
            FlushSpellLog(null);
            SyncAreaInventory();
            _aiForSmoke = aiBefore;
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
        // Last: it loads saves, so the session above is gone after it.
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; _aiForSmoke = true;
        try { await TraitCorpseAsync(entity!, Settle, Shot, Require); }
        finally
        {
            _aiForSmoke = aiBefore; _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
        GD.Print("ARC-MAGIC-046 native-smoke trait-body PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = map.RuntimeMap }));
    }
}
