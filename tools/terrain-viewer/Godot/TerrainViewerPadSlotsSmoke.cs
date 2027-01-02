using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private static void PadSlotsRequire(bool value, string why)
    {
        if (value) return;
        GD.Print("pad-slots smoke FAIL: " + why);
        throw new InvalidOperationException("PAD_SLOTS_SMOKE_FAILED");
    }

    /// <summary>
    /// The native stage "pad-slots" (only when named, with a hero, on a whole map): the ten entries of the hotkey bar and the two last actions with a simulated pad, in both looks and both rule modes. A slot is pressed in
    /// the world, with LT held and after a tap; a spell opens its choice and the same button casts; a potion is used once; an empty slot says how it is filled; a slot that cannot act is grey with the reason; the option
    /// takes the near ones away outside a fight. ARC_PAD_SLOTS_CAPTURE=PREFIX (with a window) saves the pictures of the sizes of the handhelds, with ARC_PAD_SLOTS_PICTURES=active those of the play screen and the active spells alone.
    /// </summary>
    private async Task RunPadSlotsStageAsync()
    {
        for (long until = 0; _areaSession?.QueryHero() is not null && !TalkMapActive && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (long until = 0; (SpellRecordsNow() is null || CombatPrototype(10094) is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || !TalkMapActive || SpellCasterNow() is not { } caster || SpellRecordsNow() is null || _readyArea is not { } area
            || _worldActor.Session is not AreaGridSession grid || _inventoryHost is null || _combatHost is not { } combat)
        { GD.Print($"native-smoke pad-slots NONE map={_readyMapName} (needs a hero, a whole map with its hosts and the spell data)"); return; }
        var data = await TechSmokeDataAsync();
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var (focused, simulated, testTime, turnBased, ai, settings) = (_worldFocused, _worldFocusSimulationForSelfTest, _worldTestTime, _turnBasedSetting, _aiForSmoke, _gameSettings);
        var (bars, palette, suspended, window, rules) = (_gameBarForSelfTest, _hud?.Visible ?? false, SteamwovenHud.Suspended, GetWindow(), session.Rules);
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var kept = session.QueryHotkeys().Entries.ToArray();
        var capture = System.Environment.GetEnvironmentVariable("ARC_PAD_SLOTS_CAPTURE");
        var clock = 7000.0; const int pad = SimulatedPadId; var done = new List<string>(); var sized = false;
        async Task Frames(int count) { for (var i = 0; i < count; i++) { clock += .02; await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); } }
        async Task Send(InputEvent input, double after = .3) { GetViewport().PushInput(input); clock += after; await Frames(2); }
        Task Button(JoyButton button, bool down) => Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = pad });
        async Task Press(JoyButton button) { await Button(button, true); await Button(button, false); }
        Task Pull(JoyAxis axis, float value, double after = .3) => Send(new InputEventJoypadMotion { Axis = axis, AxisValue = value, Device = pad }, after);
        async Task Hold() { await Pull(JoyAxis.TriggerLeft, 1, 0); await Frames(30); }
        async Task Release() => await Pull(JoyAxis.TriggerLeft, 0);
        async Task Tap() { await Pull(JoyAxis.TriggerLeft, 1, 0); await Pull(JoyAxis.TriggerLeft, 0); }
        // The buttons of the slots 1 to 6 and of the last actions: the triggers are axes.
        async Task Slot(int place)
        {
            if (place % 6 != 3) { await Press(place switch { 0 or 4 => JoyButton.X, 1 or 5 => JoyButton.Y, 2 or 6 => JoyButton.RightShoulder, 8 => JoyButton.A, 10 => JoyButton.DpadLeft, 11 => JoyButton.DpadRight, _ => JoyButton.B }); return; }
            await Pull(JoyAxis.TriggerRight, 1); await Pull(JoyAxis.TriggerRight, 0);
        }
        var six = "slots";
        bool SixOpen() => _pad.Layers.Top.Layer.Id == six;
        IEnumerable<string> Texts() => _pad.Canvas is { Visible: true } canvas ? canvas.Marks.Where(mark => mark.Kind == PadMarkKind.Text).Select(mark => mark.Text) : [];
        PadElement? Near(string id) => _pad.Hud.Elements.FirstOrDefault(element => element.Id == id);
        string State() => $"screen {_pad.Layers.Top.Layer.Id}, plays {_pad.Plays}, notice {_hotkeyNotice}; HUD {PadHudTexts}; canvas {string.Join(" | ", Texts())}";
        void Put(int place, HotkeyEntry entry)
        {
            var result = entry.IsEmpty ? session.ClearHotkey(session.Version, place) : session.AssignHotkey(session.Version, place, entry);
            PadSlotsRequire(result.Disposition != GameSessionDisposition.Rejected, $"entry {place} takes {entry}: {result.Failure}");
        }
        void Rest() => session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1 });
        void Tire() { Rest(); session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = session.QueryHeroLife()!.Status.MaxFatigue - 1 }); }
        void Settle()
        {
            CancelTargetModes("the stage goes on"); PutBackGameCursorItem("the stage goes on"); CancelSpellCast(null); CancelAreaAttack(null); HeroRunsHost()?.LoseAll("SMOKE_PAD_SLOTS");
            for (var i = 0; i < 5; i++) AreaSmokeFrame();
        }
        async Task World() { for (var i = 0; i < 40 && !_worldGate.IsOpen; i++) AreaSmokeFrame(); await Frames(16); }
        async Task Picture(string name)
        {
            await Frames(20); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var path = System.IO.Path.GetFullPath($"{capture}-{name}.png");
            PadSlotsRequire(image.SavePng(path) == Error.Ok, "saved " + path);
            GD.Print("pad-slots capture " + path);
        }
        // The empty ones always stand in view, but where the stage looks at the choice itself.
        var usual = PadPreferences.Default with { EmptySlots = PadEmptySlots.Always };
        const int harm = 33, strength = 15, dagger = 6072;
        try
        {
            ResetControllersForSelfTest();
            (_controllerClockForSelfTest, _worldFocusSimulationForSelfTest, _worldFocused, _turnBasedSetting, _aiForSmoke) = (() => clock, true, true, false, true);
            SelectSimulatedPadForSelfTest();
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = usual }; ConfigureControllers();
            _gameBarForSelfTest = true;
            for (long until = 0; _gameBarPanel is not { Visible: true } && SmokeWaiting(ref until);) await Frames(1);
            for (long until = 0; (_hoverNames is null || AreaAiHostNow() is null) && SmokeWaiting(ref until);) { await Frames(1); AdoptHoverNames(); }
            if (InventoryOpen) EndInventory();
            var light = caster.AiLists[AiActionList.HealingLight];
            var number = Enumerable.Range(6049, 15213 - 6029).FirstOrDefault(n => CombatPrototype(n) is { Object.Type: SessionItemSpells.FoodType, Item: { SpellManaStore: not 0 } item }
                && (item.Flags & AreaItemUseFacts.CanUseBoxFlag) != 0 && light.Contains(item.Spells[0]));
            PadSlotsRequire(number != 0, "an installed healing potion");
            var dear = Enumerable.Range(0, 80).MaxBy(spell => ((IViewerPadSlotsPort)this).SpellCost(spell) ?? 0);
            var atOnce = SpellRecordsNow()!.First(r => r.Data is { Enabled: true, Cost: >= 5, Number: < SpellRecord.CollegeSpells } && r.Areas.Length > 0
                && SpellUiRules.CastsAtOnce(r.Areas[0].Targets) && !SpellUiRules.TargetsInventory(r.Areas[0].Targets)
                && !r.Of(SpellRunAction.Begin).Any(c => c.Type is SpellComponentType.Movement or SpellComponentType.Summon or SpellComponentType.Destroy or SpellComponentType.Damage or SpellComponentType.EnvFlag)).Data.Number;
            var kind = new SessionItemKind(SessionItemType.Food, number, CombatPrototype(number)!.Object.Name, CombatPrototype(number)!.Object.Description);
            // Beside a person, whom the spell that harms finds.
            var stands = false;
            foreach (var row in area.Snapshot.Objects.Where(o => o.Scope == AreaScope.Core && o.Type == AreaHoverIndex.NpcType && o is { WorldX: not null, WorldY: not null } && ((IObjectPressPort)this).Stands(o.Key)
                && combat.Target(session, o.Key) is { Dead: false, Follower: false, Build.Combat: not null }))
            {
                try { AreaSmokePlace(map, AreaSmokeStandable(map, SmokeChartCellOf(row), 3)); stands = true; break; } catch (InvalidOperationException) { }
            }
            PadSlotsRequire(stands, "a person to stand beside");
            ResetAreaRoofs(); PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            await Press(JoyButton.Misc1); await World();

            foreach (var (hd, by) in new[] { (true, RuleMode.Steamwoven), (false, RuleMode.Original), (true, RuleMode.Original), (false, RuleMode.Steamwoven) })
            {
                var look = $"{(hd ? "HD" : "Original look")}, rules {by}";
                _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd();
                PadSlotsRequire(session.SelectRules(by) != GameSessionDisposition.Rejected, $"the rules {by} are chosen");
                Rest();
                var potions = Enumerable.Range(0, 3).Select(_ => TechSmokeGive(data, number, kind)).ToArray();
                for (var i = 0; i < PadSlots.All; i++) Put(i, HotkeyEntry.Empty);
                Put(0, HotkeyEntry.ForSpell(strength)); Put(1, HotkeyEntry.ForItem(potions[0])); Put(2, HotkeyEntry.ForSkill(SkillBarButton.Prowling));
                Put(4, HotkeyEntry.ForSpell(harm)); Put(5, HotkeyEntry.ForSkill(SkillBarButton.PickPocket)); Put(9, HotkeyEntry.ForSpell(strength));
                await World();
                PadSlotsRequire(_pad.Layers.Top is PadWorldPage && _pad.Hud.Stands, $"{look}: the world with the HUD: {State()}");
                if (System.Environment.GetEnvironmentVariable("ARC_PAD_KIT") is not { Length: > 0 }) PadKitDrawn(look, PadSlotsRequire);

                // The same records in the same order as the keys, the near four in view as pictures with their signs, and how many there are in the corner.
                PadSlot Kept(int number) => ((IPadSlotsPort)_pad._bar).Slots[number - 1];
                var count = session.QueryHotkeyCount(1) ?? 0;
                PadSlotsRequire(Kept(1) is { Name.Length: > 0 } spell && spell.Note.EndsWith("fatigue", StringComparison.Ordinal) && Near("slot 1 picture") is { Picture.Length: > 0 } && Near("slot 1 count") is null, $"{look}: slot 1 has the picture of the spell: {State()}");
                PadSlotsRequire(Near("slot 2 count")?.Text == $"{count}" && Near("slot 2 picture") is { Picture.Length: > 0 }, $"{look}: slot 2 has the thing and {count}: {State()}");
                PadSlotsRequire(Near("slot 3 picture") is { Grey: false } && Near("slot 4") is { Grey: true } && Near("slot 4 picture") is null && Near("slot 4 sign") is { Trigger: PromptTrigger.Right }, $"{look}: slot 3 is a skill, slot 4 is empty: {State()}");
                PadSlotsRequire(!_pad.Hud.Elements.Any(element => element.Text.Length > 0 && element.Id.StartsWith("slot", StringComparison.Ordinal) && !element.Id.EndsWith("count", StringComparison.Ordinal)), $"{look}: no words on the slots: {State()}");
                PadSlotsRequire(!_pad.Hud.Elements.Any(element => element.Id == "slot 5"), $"{look}: the others wait for LT");
                var (slots, others) = (_pad.Hud.Elements.Where(element => element.Id.StartsWith("slot", StringComparison.Ordinal)).ToArray(), _pad.Hud.Values);
                PadSlotsRequire(slots.Length > 8 && slots.All(slot => others.All(other => !PadSlotsMeet(slot.Box, other.Box))), $"{look}: no slot lies on another part of the HUD");

                await PadSlotPicturesAsync(look, PadSlotsRequire, Frames);

                // A spell: the choice opens, the slot's own button casts.
                var casts = _spellCasts;
                await Slot(0);
                PadSlotsRequire(_pad.Layers.Top is PadChoicePage && _spellTargeting is not null && _spellCasts == casts, $"{look}: slot 1 opens the choice and casts nothing: {State()}");
                var concealed = HeroConcealed;
                await Slot(2); await Slot(2);
                PadSlotsRequire(HeroConcealed == concealed && _spellCasts == casts && _pad.Layers.Top is PadChoicePage, $"{look}: prowling and its end leave the choice open and cast nothing: {State()}");
                await Slot(0);
                PadSlotsRequire(_spellCasts == casts + 1, $"{look}: its own button casts: {State()}");
                await Press(JoyButton.B);
                PadSlotsRequire(_spellTargeting is null && _pad.Layers.Top is PadWorldPage, $"{look}: B leaves: {State()}");
                Settle(); Rest(); await World();

                // A thing that takes a target: the same button again uses it, once.
                session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = session.QueryHeroLife()!.Status.MaxHitPoints / 2 }); await World();
                await Slot(1);
                PadSlotsRequire(_pad.Layers.Top is PadChoicePage && _itemAiming is not null && session.QueryHotkeyCount(1) == count, $"{look}: slot 2 opens the choice for the thing and uses nothing: {State()}");
                _lastItemUse = null; await Slot(1);
                PadSlotsRequire(LastItemUseForSelfTest is { Gate: AreaItemUseGate.Use } && session.QueryHotkeyCount(1) == count - 1, $"{look}: slot 2 uses one of {count}: {LastItemUseForSelfTest?.Gate}, {session.QueryHotkeyCount(1)} left; {State()}");
                await World();
                PadSlotsRequire(Near("slot 2 count")?.Text == $"{count - 1}", $"{look}: and the slot says so: {State()}");
                Settle(); await World();

                // Lockpicks that were taken from elsewhere: their slot takes the choice over.
                var picks = TechSmokeGive(data, 15101); Put(3, HotkeyEntry.ForItem(picks));
                ((IViewerPadSlotsPort)this).PressSlot(3); await Frames(3);
                PadSlotsRequire(_pad._choice.OpenForSelfTest?.For == PadChoiceFor.Lock && _pad._bar.Own is null, $"{look}: the lockpicks are in hand, by no slot: {State()}");
                await Slot(3);
                PadSlotsRequire(_pad._bar.Own == 3, $"{look}: slot 4 has the choice now: {_pad._bar.Own}, {State()}");
                await Press(JoyButton.B); Put(3, HotkeyEntry.Empty); Settle(); await World();

                // The spell of the weapon in the hand is on one slot, a second weapon of its kind on another. That slot puts it into the hand and opens nothing, so it takes no choice over and two presses cast nothing.
                var wore = session.QueryEquipment().Worn.FirstOrDefault(worn => worn.Slot == EquipmentSlot.Weapon)?.Entity;
                var knife = new SessionItemKind(SessionItemType.Weapon, dagger, CombatPrototype(dagger)!.Object.Name, CombatPrototype(dagger)!.Object.Description);
                var (first, second) = (TechSmokeGive(data, dagger, knife), TechSmokeGive(data, dagger, knife));
                PadSlotsRequire(WearFromHotkey(session, first, EquipmentSlot.Weapon) is null, $"{look}: the first dagger is in the hand: {_hotkeyNotice}");
                var complexity = Math.Clamp(2 - (caster.Facts(SessionSpellCaster.Hero)?.Aptitude ?? 0), 2, EquipmentLimits.MaxMagnitude);
                (_lentItemSpellsForSelfTest, _weaponPaneCache) = (new(first, SessionSpellCaster.Hero, HotkeyRules.WeaponType, [harm, 10000, 10000, 10000, 10000], 7, complexity, ItemSpellPaneRules.IdentifiedFlag), null);
                try
                {
                    Put(2, HotkeyEntry.ForItem(second)); Put(3, HotkeyEntry.ForItemSpell(first, harm)); await World();
                    casts = _spellCasts;
                    await Slot(3);
                    PadSlotsRequire(_spellTargeting is { Spell: harm } aims && aims.Item == first && _pad._bar.Own == 3 && !_pad._choice.AimForSelfTest.None, $"{look}: slot 4 opens the choice for the dagger's spell: {State()}");
                    await Slot(2);
                    PadSlotsRequire(session.QueryEquipment().Worn.Any(worn => worn.Slot == EquipmentSlot.Weapon && worn.Entity == second) && _spellTargeting is not null, $"{look}: slot 3 puts the second dagger into the hand and leaves the choice: {State()}");
                    PadSlotsRequire(_pad._bar.Own != 2, $"{look}: and does not take the choice over: {_pad._bar.Own}, {State()}");
                    await Slot(2);
                    PadSlotsRequire(_spellCasts == casts, $"{look}: slot 3 again casts nothing: {State()}");
                }
                finally { (_lentItemSpellsForSelfTest, _weaponPaneCache) = (null, null); }
                CancelTargetModes("the stage goes on"); Settle(); Rest();
                if (wore is not null) PadSlotsRequire(WearFromHotkey(session, wore, EquipmentSlot.Weapon) is null, $"{look}: the hero's own weapon is back: {_hotkeyNotice}");
                Put(2, HotkeyEntry.ForSkill(SkillBarButton.Prowling)); Put(3, HotkeyEntry.Empty); await World();

                await PadSlotsTwiceAsync(look, atOnce, session, Put, Rest, Settle, World, Send, Frames, Slot);
                Put(0, HotkeyEntry.ForSpell(strength)); Put(4, HotkeyEntry.ForSpell(harm)); Settle(); Rest(); await World();

                // A skill without a target, and an empty slot.
                var prowls = HeroConcealed;
                await Slot(2);
                PadSlotsRequire(HeroConcealed != prowls, $"{look}: slot 3 prowls: {_skillBarOutcome}");
                await World();
                PadSlotsRequire(Kept(3).Note == (prowls ? "skill" : "on"), $"{look}: and is on: {State()}");
                await Slot(2);
                PadSlotsRequire(HeroConcealed == prowls, $"{look}: and ends it");
                var revision = session.Version.Revision;
                await Slot(3);
                PadSlotsRequire(Texts().Concat(_pad.Hud.Elements.Select(element => element.Text)).Any(text => PadSlots.HowToFill(_pad._bar.Family).StartsWith(text, StringComparison.Ordinal) && text.Length > 10) && session.Version.Revision == revision,
                    $"{look}: slot 4 says how it is filled and changes nothing: {State()}");

                // LT held: the six others, and the world goes on under them.
                await World(); await Hold();
                PadSlotsRequire(SixOpen() && Texts().Contains("Open while held") && Near("slot 1") is null, $"{look}: LT held brings the others: {State()}");
                PadSlotsRequire(!PadPauseHeld && _worldGate.IsOpen, $"{look}: the world goes on");
                await Slot(4);
                PadSlotsRequire(_pad.Layers.Top is PadChoicePage && _spellTargeting is not null, $"{look}: LT and X is slot 5: {State()}");
                casts = _spellCasts;
                if (!_pad._choice.AimForSelfTest.None)
                {
                    await Slot(4);
                    PadSlotsRequire(_spellCasts == casts + 1, $"{look}: with LT still held its own button casts: {State()}");
                }
                await Slot(5);
                PadSlotsRequire(_spellTargeting is null && TargetModeOpen(InterfaceMode.SkillTarget), $"{look}: another slot takes the place of the choice: {State()}");
                await Release(); await Press(JoyButton.B); Settle(); await World();
                PadSlotsRequire(_pad.Layers.Top is PadWorldPage, $"{look}: B leaves the choice and nothing stays open: {State()}");
                await Hold(); await Release();
                PadSlotsRequire(!SixOpen(), $"{look}: LT let go takes them away: {State()}");

                // A tap keeps them open, a second closes them; the last actions stand there.
                if (done.Count == 0)
                {
                    await Hold();
                    bool Hollow(int place) => _pad.Layers.Top.Elements().Any(element => element.Id == PadSlots.IdOf(place)) && !_pad.Layers.Top.Elements().Any(element => element.Id == PadSlots.IdOf(place) + " picture");
                    PadSlotsRequire(Enumerable.Range(PadSlots.All, 2).Count(Hollow) == session.QueryHotkeys().Recent.Count(entry => entry.IsEmpty), $"{look}: without a last action its place is empty: {State()}");
                    await Release();
                }
                UseSkillPane(SkillBarButton.PickPocket); Settle(); PressPaneSpell(strength); Settle(); await World();
                var recent = session.QueryHotkeys().Recent;
                PadSlotsRequire(recent.All(entry => !entry.IsEmpty), $"{look}: two last actions: {string.Join(", ", recent)}");
                await Tap(); await Frames(20);
                PadSlotsRequire(SixOpen() && Texts().Contains("Again closes"), $"{look}: a tap keeps them open: {State()}");
                await Tap();
                PadSlotsRequire(!SixOpen(), $"{look}: the second closes them: {State()}");
                await Tap(); await Slot(4);
                PadSlotsRequire(_spellTargeting?.Spell == harm && !SixOpen(), $"{look}: after a tap X is slot 5: {State()}");
                casts = _spellCasts; var meant = !_pad._choice.AimForSelfTest.None;
                await Slot(2); await Slot(2);
                await Slot(4);
                PadSlotsRequire(_spellTargeting?.Spell == harm && _spellCasts == casts + (meant ? 1 : 0), $"{look}: and X alone casts it, and is not slot 1: {State()}");
                CancelTargetModes("the stage goes on"); Settle(); Rest(); await World();
                await Tap();
                await Slot(10);
                PadSlotsRequire(!SixOpen() && (recent[0].Kind == HotkeyKind.Spell ? _spellTargeting is not null : TargetModeOpen(InterfaceMode.SkillTarget) || HeroConcealed != prowls), $"{look}: the last action {recent[0]} again: {State()}");
                Settle(); if (HeroConcealed != prowls) await Slot(2);
                if (_pad.Layers.Top is not PadWorldPage) await Press(JoyButton.B);
                await World();

                // Too tired: the rules of Steamwoven tell it beforehand, the original's tell nothing. The game lets the hero go 15 under nothing, so only a dear spell is refused.
                Put(3, HotkeyEntry.ForSpell(dear));
                Tire();
                await World();
                var grey = Kept(4).Why?.ToString();
                PadSlotsRequire(Near("slot 4") is { } tired && tired.Grey == (by == RuleMode.Steamwoven) && Near("slot 4 picture")?.Grey == tired.Grey && (grey is not null) == tired.Grey, $"{look}: with no strength left slot 4 says '{grey}': {State()}");
                PadSlotsRequire(Near("slot 1") is { Grey: false }, $"{look}: the cheap one can still act: {State()}");
                Rest(); Put(3, HotkeyEntry.Empty); Settle(); await World();

                // The option.
                _gameSettings = _gameSettings with { PadPreferences = _gameSettings.PadPreferences with { NearSlots = PadNearSlots.Fight } }; ConfigureControllers(); await Frames(20);
                PadSlotsRequire(Near("slot 1") is null, $"{look}: outside a fight the option takes them away: {State()}");
                var fought = HeroInCombatMode;
                if (!fought) session.SetCombatMode(session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
                await Frames(20);
                PadSlotsRequire(Near("slot 1") is not null, $"{look}: and brings them in a fight: {State()}");
                if (!fought) session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
                _gameSettings = _gameSettings with { PadPreferences = usual }; ConfigureControllers(); await World();
                await PadEmptySlotsAsync(look, usual, PadSlotsRequire, Frames, Hold, Release, Slot, Put);
                await PadActiveWorldAsync(look, usual, PadSlotsRequire, Frames, Button); Settle(); Rest();
                await World(); done.Add(look);
            }

            // Things laid on the slots with the pad. After the looks above: the person they aim at walks on while the pages are read.
            foreach (var (hd, by) in new[] { (true, RuleMode.Steamwoven), (false, RuleMode.Original), (true, RuleMode.Original), (false, RuleMode.Steamwoven) })
            {
                _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd(); session.SelectRules(by); await World();
                var alike = Enumerable.Range(0, 2).Select(_ => TechSmokeGive(data, 15101)).ToArray();
                await PadPutAsync($"{(hd ? "HD" : "Original look")}, rules {by}", alike[0], alike[1], PadSlotsRequire, Frames, Press, value => Pull(JoyAxis.TriggerLeft, value, 0));
                foreach (var item in alike) session.DestroyItem(session.Version, item, new Arcanum.Simulation.Items.ItemCondition(20, 0, 0, false));
            }
            done.Add("put on a button"); await World();

            // The mouse in hand: the bar of the original, no slot of the pad; its entries are the same records.
            await Tap();
            PadSlotsRequire(SixOpen(), "the six are open: " + State());
            clock += 2.5; await Send(new InputEventMouseMotion { Position = new(400, 300), GlobalPosition = new(400, 300), Relative = new(40, 0) });
            PadSlotsRequire(!SixOpen() && !_pad.Hud.Stands && _gameBarPanel is { Visible: true }, "the mouse brings the game's own bar: " + State());
            done.Add("mouse");

            if (!string.IsNullOrEmpty(capture))
            {
                await Press(JoyButton.Misc1); session.SelectRules(RuleMode.Steamwoven);
                if (_hud is not null) _hud.Visible = false;
                sized = true;
                // A thing to drink and one to wear stand beside the spells and the skills.
                var (drunk, worn) = (TechSmokeGive(data, number, kind), TechSmokeGive(data, dagger, new(SessionItemType.Weapon, dagger, CombatPrototype(dagger)!.Object.Name, CombatPrototype(dagger)!.Object.Description)));
                for (var i = 0; i < PadSlots.All; i++) Put(i, HotkeyEntry.Empty);
                Put(0, HotkeyEntry.ForSpell(strength)); Put(1, HotkeyEntry.ForItem(drunk)); Put(2, HotkeyEntry.ForSkill(SkillBarButton.Prowling));
                Put(4, HotkeyEntry.ForSpell(harm)); Put(5, HotkeyEntry.ForSkill(SkillBarButton.PickPocket)); Put(6, HotkeyEntry.ForItem(worn)); Put(9, HotkeyEntry.ForSpell(strength));
                // Some lamps of the way to the next level are lit, and one in part.
                void Experienced() { if (session.QueryHeroExperience() is { Progress: < 600, ToNextLevel: > 9 and var next }) session.AwardHeroExperience(session.Version, next * 64 / 100); }
                Experienced();
                foreach (var size in new[] { new Vector2I(1920, 1080), new Vector2I(1280, 800) })
                {
                    await HdScreenAsync(_gameBarPanel!, Frames, PadSlotsRequire, size, HdScreen.Full, true);
                    var name = $"{size.X}x{size.Y}";
                    clock += 60; await World(); await Picture(name + "-near");
                    await PadActivePicturesAsync(PadSlotsRequire, Frames, Button, what => Picture($"{name}-{what}")); Settle(); Rest(); await World();
                    if (System.Environment.GetEnvironmentVariable("ARC_PAD_SLOTS_PICTURES") == "active") { await Hold(); await Picture(name + "-held"); await Release(); await World(); continue; }
                    // A gain that lights the next lamp, a picture about every 0.3 seconds.
                    PadStripGlow(true); await Frames(2);
                    if (session.QueryHeroExperience()?.ToNextLevel is > 9 and var left) session.AwardHeroExperience(session.Version, left / 4);
                    for (var i = 1; i <= 8; i++)
                    {
                        for (var from = Time.GetTicksMsec(); Time.GetTicksMsec() - from < 300;) await Frames(1);
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var image = GetViewport().GetTexture().GetImage();
                        PadSlotsRequire(image.SavePng(System.IO.Path.GetFullPath($"{capture}-{name}-gain-{i}.png")) == Error.Ok, "saved the gain");
                    }
                    // And one that brings a level.
                    session.AwardHeroExperience(session.Version, session.QueryHeroExperience()!.ToNextLevel ?? 0);
                    // A gain of many lamps tells its sum first and the level when the last run ends.
                    bool Told() => _pad.Hud.Elements.Any(element => element.Id == "gain" && element.Text.StartsWith("New level: ", StringComparison.Ordinal));
                    for (long until = 0; !Told() && SmokeWaiting(ref until);) await Frames(1);
                    PadSlotsRequire(Told(), "the new level is told");
                    await Picture(name + "-level");
                    PadStripGlow(false);
                    Experienced(); await Frames(2);
                    await Hold(); await Picture(name + "-held"); await Release();
                    await PadEmptySlotsPicturesAsync(name, usual, Frames, Hold, Release, Picture); await World();
                    _gameSettings = _gameSettings with { PadPreferences = usual with { NearSlots = PadNearSlots.Fight } }; ConfigureControllers(); await Picture(name + "-hidden");
                    _gameSettings = _gameSettings with { PadPreferences = usual }; ConfigureControllers();
                    await Slot(0); await Picture(name + "-choice"); await Press(JoyButton.B); Settle(); await World();
                    await Slot(3); await Picture(name + "-empty"); clock += 60; await World();
                    Put(3, HotkeyEntry.ForSpell(dear)); Tire();
                    await World(); await Picture(name + "-tired"); Put(3, HotkeyEntry.Empty);
                    Rest(); await World();
                    await PadKitPicturesAsync(name, PadSlotsRequire, Frames, Hold, Release, Press, Picture); await World();
                    var shown = TechSmokeGive(data, 15101);
                    await PadPutPicturesAsync(shown, PadSlotsRequire, Frames, Press, value => Pull(JoyAxis.TriggerLeft, value, 0), what => Picture($"{name}-{what}"));
                    session.DestroyItem(session.Version, shown, new Arcanum.Simulation.Items.ItemCondition(20, 0, 0, false)); await World();
                    await PadHudCapturesAsync(capture, name, Frames, Press, () => { clock += 2.5; return Send(new InputEventMouseMotion { Position = new(400, 300), GlobalPosition = new(400, 300), Relative = new(40, 0) }); }, PadSlotsRequire);
                    Settle(); Rest(); await World();
                }
                foreach (var item in new[] { drunk, worn }) session.DestroyItem(session.Version, item, new Arcanum.Simulation.Items.ItemCondition(20, 0, 0, false));
            }
            GD.Print("native-smoke pad-slots PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Done = done }));
        }
        finally
        {
            Settle();
            for (var i = 0; i < kept.Length; i++) { if (kept[i].IsEmpty) session.ClearHotkey(session.Version, i); else session.AssignHotkey(session.Version, i, kept[i]); }
            session.SelectRules(rules);
            _gameBarForSelfTest = bars;
            if (_hud is not null) _hud.Visible = palette;
            if (sized && _gameBarPanel is { } panel) await RestoreHdScreenAsync(panel, Frames, settings, suspended, mode, aspect, content, factor);
            _pad.LeaveMap(windowMove: false);
            _turnBasedSetting = turnBased; _aiForSmoke = ai; RetireAiHost(); _aiHostStamp = null;
            _gameSettings = settings; SyncInterfaceHd();
            ReleaseSimulatedPadForSelfTest(); ResetControllersForSelfTest(); _worldFocusSimulationForSelfTest = simulated; _worldFocused = focused; RestoreWorldTestTime(testTime);
            await Frames(1);
        }
    }

    // A spell that needs no target casts at the press: two quick presses of its button cast it once, also when the first closed the six others and the button is another slot by then.
    private async Task PadSlotsTwiceAsync(string look, int spell, GameSessionOwner session, Action<int, HotkeyEntry> put, Action rest, Action settle, Func<Task> world, Func<InputEvent, double, Task> send, Func<int, Task> frames, Func<int, Task> slot)
    {
        async Task Quick(JoyButton button)
        {
            await send(new InputEventJoypadButton { ButtonIndex = button, Pressed = true, Device = SimulatedPadId }, 0);
            await send(new InputEventJoypadButton { ButtonIndex = button, Pressed = false, Device = SimulatedPadId }, 0);
        }
        // A spell that is kept up refuses the same one.
        void End()
        {
            foreach (var kept in session.QueryMaintainBar().Slots.Where(kept => kept.State != MaintainSlotState.Empty).ToArray())
                if (session.QueryMaintainBar().SlotOf(kept.Run) is { } place) SpellCasterNow()!.StopMaintainedSpell(place);
        }
        async Task<(int Casts, int Fatigue)> Spent(Func<Task> presses)
        {
            End(); settle(); rest(); await world();
            var (casts, fatigue) = (_spellCasts, session.QueryHeroLife()!.Status.Fatigue);
            await presses();
            // the casts that began or wait play to their end, where their fatigue is paid
            for (long until = 0; HeroCast.Playing is not null && SmokeWaiting(ref until);) { AreaSmokeFrame(); await frames(1); }
            PadSlotsRequire(HeroCast.Playing is null, "the cast ends");
            return (_spellCasts - casts, fatigue - session.QueryHeroLife()!.Status.Fatigue);
        }
        put(0, HotkeyEntry.ForSpell(spell)); put(4, HotkeyEntry.ForSpell(spell));
        var once = await Spent(() => Quick(JoyButton.X));
        PadSlotsRequire(once is { Casts: 1, Fatigue: > 0 }, $"{look}: slot 1 casts the spell {spell} at once: {once}, {_hotkeyNotice}, {_spellNotice}");
        var twice = await Spent(async () => { await Quick(JoyButton.X); await Quick(JoyButton.X); });
        PadSlotsRequire(twice == once, $"{look}: two quick presses are one: {twice}, one is {once}");
        var six = await Spent(async () =>
        {
            foreach (var pull in new[] { 1f, 0f }) await send(new InputEventJoypadMotion { Axis = JoyAxis.TriggerLeft, AxisValue = pull, Device = SimulatedPadId }, 0);
            await Quick(JoyButton.X); await Quick(JoyButton.X);
        });
        PadSlotsRequire(six == once, $"{look}: after a tap of LT the second X is not slot 1: {six}, one is {once}");
        var later = await Spent(async () => { await Quick(JoyButton.X); await slot(0); await slot(0); });
        PadSlotsRequire(later.Casts >= 2, $"{look}: after the wait the button works again: {later}");
        End();
    }

    private static bool PadSlotsMeet(PadBox a, PadBox b) => a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;
}
