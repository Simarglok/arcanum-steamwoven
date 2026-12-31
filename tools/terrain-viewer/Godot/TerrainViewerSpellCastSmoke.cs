using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (ARC-MAGIC-015, the first cast) with --hero, after the attack stage: the drawing and input half of a cast. The hero learns the first damaging rank-1
    // college spell (and, when that has no missile, a critter spell that has one), stands three cells from the living NPC with the fewest hit points, opens the spell pane
    // with M, presses the spell, sees the cursor's art, hovers the NPC, clicks it, sees the spell's cast eye candy and missile drawn, closes the cursor with a right click
    // and hides the pane. ARC-UI-016: then the wielded kit weapon's pane (it is lent the spells of a weapon prototype), its slot's cursor and click, its hotkey and the pane
    // leaving and returning with the unwield and wield. Then the inventory-item cast, the hotkeys, the maintain bar and the hotkey bar stages. A map without a living NPC that
    // has combat values reports that and passes nothing. The game state of the casts (the turn, the eye candy's timing, the fatigue paid, the damage or resist, the queued
    // cast, the script cast by the PC, the item triggers and NPC items, the weapon's charge, the missile and the casts saved and loaded) is the headless
    // QuestScenarioCastRealDataTests (ARC-DEV-4773).

    // A native smoke does not tick the animation clock; the runs on it (a spell missile, since ARC-DEV-140 a projectile) need it.
    private void SpellSmokeTick()
    {
        if (_spellSmokeHostMs == 0) { _spellSmokeHostMs = 80_000_000L; TickAreaClock(_spellSmokeHostMs); }
        TickAreaClock(_spellSmokeHostMs += 50);
    }

    private async Task RunAreaCastSmokeAsync(TerrainLoadResult? mapMode = null)
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is null || _readyArea is not { } area)
        { GD.Print("ARC-MAGIC-015 native-smoke cast SKIP (needs --hero, an area session and its combat host)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-MAGIC-015 cast smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_CAST_SMOKE_FAILED");
        }
        for (long until = 0; SpellRecordsNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(_spellRecords is not null, "spell data " + _spellData?.Status + " " + _spellData?.Detail);
        var records = _spellRecords!;
        var map = mapMode is { Area: { } loaded, AreaStepSnapshot: { } mapSteps }
            ? new AreaMapRuntime(loaded.Snapshot, mapSteps, loaded.Plan.Chart) : _areaTransitions!.Current;
        var inventory = _inventoryHost!.Maps.Single(m => m.RuntimeMap == map.RuntimeMap);
        var commands = area.Plan.Commands.Where(c => c.Identity is not null).ToDictionary(c => c.Identity!.Value);
        var candidates = session.QueryMapInventory(new(map.RuntimeMap))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (Holder: h, Row: inventory.Row(h.Entity), Build: _combatHost.Build(session, map.RuntimeMap, h.Entity)))
            .Where(c => c.Build.Combat is not null && commands.ContainsKey(c.Row.Key) && c.Row.Scope == AreaScope.Core)
            .OrderBy(c => LifeRules.MaxHitPoints(c.Build.Combat!.Facts, 0)).ThenBy(c => c.Holder.Entity, StringComparer.Ordinal).ToArray();
        if (candidates.Length == 0) { GD.Print($"ARC-MAGIC-015 native-smoke cast NO-TARGET map={map.RuntimeMap}"); return; }

        // College spells that damage a critter at BEGIN, need a target and cost fatigue (from the data: no spell is named); learned through the shared smoke helpers.
        bool Damaging(SessionSpellRecord r) => DamagingSmokeSpell(r);
        SessionSpellRecord? Learn(Func<SessionSpellRecord, bool> wanted) => LearnSmokeSpell(session, records, wanted, Require);
        var spell = Learn(Damaging);
        Require(spell is not null, "the hero knows a damaging spell");

        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        // ARC-DEV-133: the search places the hero, and the safety gate opens only under focus. The smoke owns the focus from here on, as every
        // smoke does before its first placement, not the window's own, which a run behind another window does not have.
        _worldFocused = true; SelectSimulatedPadForSelfTest();
        // ARC-DEV-089: the first NPC (weakest first) the hero can stand three cells from, see from there and cast at: the spell asks for a line of fire (0x456BC0).
        var seen = 0;
        bool Line(AreaObjectRecord row)
        {
            seen++;
            if (AreaLineOfFireNow() is not { } lines || HeroWorldCell() is not { } hero) return false;
            var (x, y) = LiveWorldCell(row);
            var trace = LineOfFireRules.Trace(hero, 0, 0, new(checked((int)x), checked((int)y)), lines, session.Rules.Combat);
            return !trace.LineFailed && trace.Cost < SpellInvocationRules.NoLineOfFire && (trace.Blocker is null || trace.Blocker.Key == row.Key);
        }
        var chosen = await AttackSmokeTarget.FirstAsync(candidates,
            c => AreaSmokeFightableStartAsync(map, commands[c.Row.Key], map.Chart.ToChart(new(c.Row.WorldX!.Value, c.Row.WorldY!.Value)), 3, 2, false), c => Line(c.Row));
        // Seen but none with a line: the line of fire itself may be broken, so that is no missing target.
        Require(chosen is not null || seen == 0, $"no line of fire to any of the {seen} NPCs the hero sees");
        if (chosen is not (var target, var castStart))
        {
            GD.Print($"ARC-MAGIC-015 native-smoke cast NO-TARGET map={map.RuntimeMap} (no NPC the hero can stand near and see)");
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime); return;
        }
        var npc = target.Build.Combat!.Target;
        var npcStart = session.QueryLife(npc).View!.Status.HitPoints;
        var scaled = false;
        var lastPressed = -1;

        // One cast at the NPC through the pane, the cursor and the click, played to its end (and its missile's arrival); the NPC and
        // the hero's fatigue are restored first and the hero turned back, so a second cast finds them as the first did.
        async Task<object> CastOnce(SessionSpellRecord spell)
        {
            lastPressed = spell.Data.Number;
            if (session.QueryLife(npc).View?.Status is { } was && (was.HitPoints != npcStart || was.IsDead))
                session.Heal(session.Version, npc, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
            _worldActor.TurnedFacing = null;

            // M opens the pane with the spell; pressing it opens the cursor (or, for a spell cast at once, would cast).
            InventoryKey(Key.M);
            Require(_spellPane is { Shown: true } && _spellPane._shown.Any(c => c.Spell == spell.Data.Number), "M shows the pane with the spell: " + _spellNotice);
            _spellPane!.PressForSelfTest(spell.Data.Number);
            Require(_spellTargeting?.Spell == spell.Data.Number, "the spell opened the targeting cursor: " + _spellNotice);
            // ARC-DEV-110 (MIG16 S3): the cursor is interface mode 1 on the stack, over the base, and the cursor mode reads it.
            Require(_interfaceWindows.Stack.Current == InterfaceMode.SpellTarget && _interfaceWindows.Stack.Depth == 2 && TargetsMatchStack && !AnyWindowOpen
                && CursorMode == AreaCursorMode.SpellTarget, $"the targeting cursor is mode 1 on the stack: {StackText()}");
            // ARC-UI-056: the targeting cursor shows spellcur.art, stepping its frames at its rate (CU1, CU5).
            SyncCursorArt(); SetCursorClockForSelfTest(1_000, restart: true); SyncCursorArt();
            Require(CursorShownForSelfTest == (AreaCursorArt.Spell, 0), $"the spell cursor's first frame: {CursorShownForSelfTest}");
            SetCursorClockForSelfTest(1_100); SyncCursorArt();
            Require(CursorShownForSelfTest == (AreaCursorArt.Spell, 1), $"the spell cursor's second frame after 100 ms: {CursorShownForSelfTest}");
            SetCursorClockForSelfTest(null);

            var point = await HoverPointAsync(this, commands[target.Row.Key]) ?? throw new InvalidOperationException("ARC-MAGIC-015 smoke: target not visible");
            HoverAtForSelfTest(point);
            var hover = HoverActionForSelfTest;
            Require(hover == AreaHoverAction.Cast && _hoverCursor == Godot.Input.CursorShape.Cross, $"cast hover {hover} cursor {_hoverCursor}");

            var casts = _spellCasts;
            _eyeCandyDrawnForSelfTest.Clear(); _spellMissilesDrawnForSelfTest.Clear(); _eyeCandySoundsForSelfTest.Clear();
            var logStart = _spellCaster!.Log.Count;
            if (!scaled) { _areaSmokeTime *= 20; scaled = true; }
            _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            var heroCell = HeroWorldCell()!.Value;
            AreaSmokeClick(point);
            Require(_spellCasts == casts + 1, "the click cast: " + _spellNotice);
            // The targeting cursor stays open after a cast (SU9), and so does its art.
            SyncCursorArt();
            Require(_spellTargeting is not null && CursorShownForSelfTest?.Art == AreaCursorArt.Spell, $"the spell cursor stays after the cast: {CursorShownForSelfTest}");
            Require(TargetModeOpen(InterfaceMode.SpellTarget) && TargetsMatchStack, $"mode 1 stays on the stack after the cast: {StackText()}");
            Require(_spellGoal is not null, "the casting goal plays: " + _spellNotice);
            var timed = false;
            var frames = PlayOut(() => timed |= _spellGoal is { Played: true });
            Require(timed, "the viewer's cast eye candy times the casting goal");

            // The cast eye candy was drawn on the hero, and a component's on its target.
            var castEntry = SpellEyeCandyRules.EntryIndex(spell.Data.Number, SpellEyeCandyRules.Cast);
            Require(_eyeCandyDrawnForSelfTest.Contains(castEntry), "the cast eye candy was drawn on the hero");
            // ARC-MAGIC-5457 (ES1, ES5): the cast entry's sound was asked for once on the hero, and the missile's once.
            var castSound = EyeCandyTable!.At(castEntry).Sound;
            Require(_eyeCandySoundsForSelfTest.Count(s => s == (SessionSpellCaster.Hero, castEntry, castSound, false)) == (castSound < 0 ? 0 : 1),
                $"the cast sound {castSound} was asked for once: {string.Join(";", _eyeCandySoundsForSelfTest)}");
            var missileSound = SpellMissileArt(spell.Data.Number) is null ? -1 : EyeCandyTable.Entry(spell.Data.Number, SpellEyeCandyTable.Projectile).Sound;
            Require(_eyeCandySoundsForSelfTest.Count(s => s.Owner == "missile") == (missileSound < 0 ? 0 : 1) && (missileSound < 0 || _eyeCandySoundsForSelfTest.Contains(("missile", -1, missileSound, false))),
                $"the missile sound {missileSound} was asked for once: {string.Join(";", _eyeCandySoundsForSelfTest)}");
            GD.Print($"ARC-MAGIC-5457 cast-sounds spell={spell.Data.Number} cast={castSound} missile={missileSound} asked={string.Join(";", _eyeCandySoundsForSelfTest)}");
            foreach (var added in _spellCaster!.Log.Skip(logStart).Where(e => e.Kind == SpellCastEventKind.EyeCandyAdded))
                if (EyeCandyTable?.At(added.Value) is { Art: { } } shown && SpellEyeCandyRules.Plays((shown.Flags & SpellEyeCandyFlags.Animates) != 0, PartsOf(shown.Flags)))
                    Require(_eyeCandyDrawnForSelfTest.Contains(added.Value), $"the component's eye candy {added.Value} was drawn on {added.Object}");
            if (SpellMissileArt(spell.Data.Number) is { } missileArt)
            {
                var npcCell = new CellCoord(checked((int)target.Row.WorldX!.Value), checked((int)target.Row.WorldY!.Value));
                var faced = ProjectileRules.FacedArt(missileArt, ProjectileRules.Direction(heroCell, npcCell));
                Require(faced is { } f && _spellMissilesDrawnForSelfTest.Contains(f), $"the missile was drawn faced toward the NPC: 0x{faced:X8}");
            }
            RefreshAreaStatus();
            Require(GetSelfTestSnapshot().Hud.Contains("M spells", StringComparison.Ordinal), "the status line shows the spell state");

            _UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = point });
            Require(_spellTargeting is null && !TargetModeOpen(InterfaceMode.SpellTarget) && _interfaceWindows.Stack.Depth == 1 && TargetsMatchStack,
                $"a right click closes the cursor and leaves mode 1: {StackText()}");
            InventoryKey(Key.M);
            Require(_spellPane is { Shown: false }, "M hides the pane");
            HoverReleaseForSelfTest();
            return new { Spell = spell.Data.Number, Frames = frames, Hover = hover.ToString(), Drawn = string.Join("/", _eyeCandyDrawnForSelfTest.Order()) };
        }

        // The casting goal, then its missile.
        int PlayOut(Action? each = null)
        {
            var frames = 0;
            for (; frames < 800 && (_spellGoal is not null || _spellMissiles.Count > 0); frames++)
            {
                _areaSmokeTime++;
                // ARC-DEV-143: the component's eye candy is a run of the table, which steps on the animation clock.
                SpellSmokeTick();
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                each?.Invoke();
            }
            Require(_spellGoal is null && _spellMissiles.Count == 0, $"the cast ended after {frames} frames");
            return frames;
        }

        // ARC-UI-016: the weapon's spell pane, cast at the NPC through it with the weapon as the source.
        async Task<object?> WeaponPaneCastAsync()
        {
            if (session.QueryEquipment().Worn.FirstOrDefault(w => w.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon) is not { Item.Weapon: not null } wielded
                || session.QueryHeroKit().Where(k => k.Entity == wielded.Entity).Select(k => (SessionKitItem?)k).FirstOrDefault() is not { } kit)
            { GD.Print("ARC-UI-016 native-smoke item-pane SKIP (the hero wields no kit weapon)"); return null; }
            bool Castable(int value) => value is >= 0 and < SpellRecord.Count && records[value] is { } r && !r.Data.IsTechnology && r.Data.ItemTriggers == 0
                && r.Data.Enabled && r.Areas.Length > 0 && (r.Areas[0].Targets & 0x40) != 0 && !SpellUiRules.CastsAtOnce(r.Areas[0].Targets)
                && !SpellUiRules.TargetsInventory(r.Areas[0].Targets) && (r.Areas[0].Targets & SpellUiRules.DamagedBit) == 0;
            var lent = LentWeaponSpells(wielded.Entity, Castable);
            Require(lent is not null, "a weapon prototype with a castable critter spell: " + _lentItemSpellsDetail);
            _lentItemSpellsForSelfTest = lent; _weaponPaneCache = null;
            try
            {
                var slot = Enumerable.Range(0, lent!.Spells.Count).First(i => Castable(lent.Spells[i]));
                var spellNumber = lent.Spells[slot];
                session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
                if (session.QueryLife(npc).View?.Status is { } was && (was.HitPoints != npcStart || was.IsDead))
                    session.Heal(session.Version, npc, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
                InventoryKey(Key.M);
                Require(_spellPane?._weaponShown is { ButtonShown: true, Open: false } shut && shut.Item == wielded.Entity,
                    "M shows the weapon button: " + _spellPane?._weaponShown);
                _spellPane!.PressWeaponForSelfTest();
                var pane = _spellPane._weaponShown;
                Require(pane is { Open: true } && pane.Buttons.Any(b => b.Slot == slot && b.Spell == spellNumber && b.Activates),
                    $"the weapon button opens the weapon's pane with slot {slot}: {pane?.Gauge} [{string.Join(",", pane?.Buttons.Select(b => $"{b.Slot}:{b.Spell}:{b.Activates}") ?? [])}]");
                _spellPane.PressItemForSelfTest(slot);
                Require(_spellTargeting is { Item: { } source } && source == wielded.Entity && _spellTargeting.Spell == spellNumber,
                    "the slot opened the cursor with the weapon as the source: " + _spellNotice);
                var point = await HoverPointAsync(this, commands[target.Row.Key]) ?? throw new InvalidOperationException("ARC-UI-016 smoke: target not visible");
                HoverAtForSelfTest(point);
                var casts = _spellCasts;
                AreaSmokeClick(point);
                Require(_spellCasts == casts + 1 && _spellGoal is not null, "the click cast from the weapon: " + _spellNotice);
                var frames = PlayOut();
                _UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = point });
                Require(_spellTargeting is null, "a right click closes the weapon's cursor");
                // ARC-UI-022: the weapon's spell on entry 1 (key 2): the wielded weapon goes straight to the activation (0x57C080).
                Require(session.AssignHotkey(session.Version, 1, HotkeyEntry.ForItemSpell(wielded.Entity, spellNumber)).Disposition == GameSessionDisposition.Changed,
                    "the weapon's spell is put on entry 1");
                HotkeyKey(Key.Key2);
                Require(_spellTargeting is { Item: { } hotkeySource } && hotkeySource == wielded.Entity && _spellTargeting.Spell == spellNumber,
                    "the key 2 opened the weapon's cursor: " + _hotkeyNotice);
                CancelSpellTargeting(null);
                Require(session.ClearHotkey(session.Version, 1).Disposition == GameSessionDisposition.Changed, "entry 1 emptied");
                // Unwielding the weapon returns the bar to the spell list (0x5570D0), wielding it again shows the button (0x556EF0).
                // The weapon's run still has it as the source (a run with a duration): its moves need the trigger host (ARC-MAGIC-020).
                var host = new SessionItemTriggers(SpellCasterNow()!, CombatWorldOrNull() ?? NoSpellCombat.Instance);
                var off = session.Unequip(session.Version, Arcanum.Simulation.Equipment.EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted, triggers: host);
                Require(off.Disposition == GameSessionDisposition.Changed, $"the weapon is taken off: {off.Failure} {off.Refusal}");
                ProcessAreaSpells();
                Require(_itemPaneItem is null && _spellPane._weaponShown is null, "the pane left the weapon's spells when it was taken off");
                Require(session.Equip(session.Version, wielded.Entity, Arcanum.Simulation.Equipment.EquipmentSlot.Weapon, new(kit.Kind, [], false, wielded.Item),
                    (_, _) => true, _ => SessionInsertVerdict.Accepted, triggers: host).Disposition == GameSessionDisposition.Changed, "the weapon is wielded again");
                ProcessAreaSpells();
                Require(_spellPane._weaponShown is { ButtonShown: true, Open: false }, "the weapon button is back, the pane on the spell list");
                InventoryKey(Key.M);
                Require(_spellPane is { Shown: false }, "M hides the pane");
                HoverReleaseForSelfTest();
                GD.Print($"ARC-UI-016 native-smoke item-pane PASS weapon={wielded.Entity} lent={_lentItemSpellsDetail} slot={slot} spell={spellNumber} "
                    + $"frames={frames}");
                return new { Lent = _lentItemSpellsDetail, Slot = slot, Spell = spellNumber, Frames = frames };
            }
            finally
            {
                // The later stages wear and take off the kit weapon without a trigger host: no run keeps it as its source (its saved
                // spent charge stays, and without the lent facts it shows no weapon button).
                if (SpellCasterNow() is { } caster)
                    foreach (var run in session.QuerySpellRuns().Runs.Where(r => r.Source?.Id == wielded.Entity).Select(r => r.Id).ToArray())
                    {
                        caster.Act(new(SessionSpellRunActionKind.Free, run));
                        // Its component eye candy (drawn on the NPC until the run ends) goes with it.
                        ShownEyeCandyHost?.EndTagged(run);
                    }
                Require(session.QuerySpellRuns().Runs.All(r => r.Source?.Id != wielded.Entity), "no run keeps the weapon as its source");
                _lentItemSpellsForSelfTest = null; _itemPaneItem = null; _weaponPaneCache = null;
            }
        }

        try
        {
            if (HeroInCombatMode) ToggleCombatMode();
            // The hero stands where the search saw the NPC from (three cells off) for both casts (placed once: the smoke's clock then runs on).
            AreaSmokePlace(map, castStart);
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            PublishWorldSelection();
            var first = await CastOnce(spell!);
            // ARC-MAGIC-018: a hero whose damaging spell has no missile also casts one that has (learned when it knows none).
            object? second = null;
            if (SpellMissileArt(spell!.Data.Number) is null)
            {
                // The installed ones learnable at rank 1 target critters but do no damage (a missile spell is not chosen by name).
                var missile = Learn(r => r.Data.Number < SpellRecord.CollegeSpells && r.Data.Cost > 0 && r.Data.Enabled && r.Areas.Length > 0
                    && (r.Areas[0].Targets & 0x40) != 0 && !SpellUiRules.CastsAtOnce(r.Areas[0].Targets) && SpellMissileArt(r.Data.Number) is not null);
                Require(missile is not null, "the hero knows a critter spell with a missile");
                second = await CastOnce(missile!);
            }
            var weaponCast = await WeaponPaneCastAsync();
            // ARC-MAGIC-1128: a spell on an inventory item (spell 9) casts through the inventory window.
            await InventoryItemCastSmokeAsync(session, records);
            // ARC-UI-022: the pane's last press is the latest recent action; Ctrl+1 puts it on entry 0, the keys 1 and A activate it, Ctrl+Shift+1
            // empties the entry and an empty entry does nothing.
            var latest = session.QueryHotkeys().Recent[0];
            Require(latest.Kind == HotkeyKind.Spell && latest.Index == lastPressed, $"the pane's press is the latest recent action: {latest} (pressed {lastPressed})");
            CancelSpellTargeting(null);
            HotkeyKey(Key.Key1, ctrl: true);
            Require(session.QueryHotkeys().Entries[0] == latest, "Ctrl+1 put the latest recent action on entry 0: " + _hotkeyNotice);
            var activations = _hotkeyActivations;
            HotkeyKey(Key.Key1);
            Require(_spellTargeting?.Spell == latest.Index && _hotkeyActivations == activations + 1, "the key 1 opened the spell's cursor: " + _hotkeyNotice);
            CancelSpellTargeting(null);
            HotkeyKey(Key.A);
            Require(_spellTargeting?.Spell == latest.Index && _hotkeyActivations == activations + 2, "A opened the latest action's cursor: " + _hotkeyNotice);
            CancelSpellTargeting(null);
            HotkeyKey(Key.Key1, ctrl: true, shift: true);
            Require(session.QueryHotkeys().Entries[0].IsEmpty, "Ctrl+Shift+1 emptied entry 0: " + _hotkeyNotice);
            HotkeyKey(Key.Key1);
            Require(_spellTargeting is null && _hotkeyActivations == activations + 2, "an empty entry does nothing: " + _hotkeyNotice);
            GD.Print($"ARC-UI-022 native-smoke hotkeys PASS spell={latest.Index} weapon-entry={(weaponCast is null ? "skipped" : "activated")} activations={_hotkeyActivations - activations}");
            // ARC-MAGIC-026: the top strip's maintain bar shows a maintained spell and a click on its slot ends it.
            await RunAreaMaintainBarSmokeAsync(session, target.Holder.Entity);
            // ARC-UI-027: the bar's art, its clicks and its right-button drag.
            await RunAreaHotkeyBarSmokeAsync(session, latest.Index);
            GD.Print("ARC-MAGIC-015 native-smoke cast PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                map.RuntimeMap, Target = target.Row.PrototypeNumber, Cast = first, MissileCast = second, WeaponCast = weaponCast,
                Parity = "NOT_VERIFIED (spell UI read in the original executable; no original-runtime run)" }));
        }
        finally
        {
            CancelSpellCast(null); _spellPane?.HidePane(); _lentItemSpellsForSelfTest = null; _itemPaneItem = null; SetCursorClockForSelfTest(null);
            // ARC-MAGIC-018: a missile still flying is lost; the later stages see the hero unturned.
            ClearSpellMissiles("the smoke ended"); _worldActor.TurnedFacing = null;
            // The later stages see the map and the hero as they were (the learned spells and the experience stay).
            var npcNow = session.QueryLife(npc).View?.Status;
            if (npcNow is { } now && (now.HitPoints != npcStart || now.IsDead))
                session.Heal(session.Version, npc, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
            PublishWorldSelection();
            if (scaled) _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
    }

    // ARC-UI-022 smoke: a key down and up through the WORLD keyboard route, with Ctrl or Shift held.
    private void HotkeyKey(Key key, bool ctrl = false, bool shift = false)
    {
        var unicode = key == Key.A ? 'a' : 0;
        InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = unicode, CtrlPressed = ctrl, ShiftPressed = shift, Pressed = true });
        InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = unicode, CtrlPressed = ctrl, ShiftPressed = shift, Pressed = false });
    }
    private string _lentItemSpellsDetail = "none";

    /// <summary>The spell facts of the first weapon prototype (in number order) with a positive complexity, charges and a slot
    /// <paramref name="castable"/> accepts, under <paramref name="entity"/> and marked identified; null when none reads.</summary>
    private SessionItemSpells? LentWeaponSpells(string entity, Func<int, bool> castable)
    {
        if (_arguments?.ModulePath is not { } module) { _lentItemSpellsDetail = "no module"; return null; }
        var found = AreaContentRoot.Discover(module);
        if (found.Status != AreaContentRootStatus.Ready) { _lentItemSpellsDetail = "content root " + found.Status; return null; }
        var opened = Arcanum.Data.Content.ContentStack.Open(found.Plan!);
        if (opened.Stack is not { } stack) { _lentItemSpellsDetail = "stack " + opened.Status; return null; }
        using (stack)
        {
            var prototypes = Arcanum.Data.Content.ContentPrototypes.Open(stack);
            foreach (var number in prototypes.Numbers.Order())
            {
                if (Arcanum.Data.Combat.CombatFieldReader.ReadPrototype(prototypes.Read, number).Fields is not { Item: { } item, Weapon: not null } fields
                    || item.MagickTechComplexity <= 0 || item.SpellManaStore == 0 || !item.Spells.Any(castable)) continue;
                _lentItemSpellsDetail = $"prototype {number}";
                return SessionItemSpells.FromCombatFields(entity, SessionSpellCaster.Hero, fields)! with { Flags = item.Flags | ItemSpellPaneRules.IdentifiedFlag };
            }
        }
        _lentItemSpellsDetail = "no weapon prototype";
        return null;
    }
}
