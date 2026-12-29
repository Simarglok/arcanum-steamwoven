using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private Dictionary<string, string>? _padBagThings;

    // Things of the game for the bag: one of each sort the page treats in its own way, by the facts of the prototypes.
    private Dictionary<string, string> PadBagThings(Action<bool, string> require)
    {
        var session = _areaSession!;
        if (_padBagThings is { } known && known.Values.All(item => session.QueryMadeItems().Any(made => made.Entity == item))) return known;
        var (data, found) = (_barterData!.Value.Data!, new Dictionary<string, string>());
        (string Name, SessionItemType Type, Func<string, bool> Is)[] wanted =
        [
            ("weapon", SessionItemType.Weapon, item => Slots(item).Count == 1), ("ring", SessionItemType.Armor, item => Slots(item).Count == 2), ("boots", SessionItemType.Armor, item => Slots(item) is [EquipmentSlot.Boots]),
            ("food", SessionItemType.Food, Uses), ("scroll", SessionItemType.Scroll, AsksForThing), ("picks", SessionItemType.Generic, item => _inventoryHost!.UseFacts(session, item, _areaKitUse) is { Lockpick: true }),
        ];
        IReadOnlyList<EquipmentSlot> Slots(string item) => AreaInventoryHost.WearSlots(_inventoryHost!.Wearable(session, item, _areaKitWear));
        bool Uses(string item) => _inventoryHost!.UseFacts(session, item, _areaKitUse) is { CanUseBox: true, UseIsThrow: false };
        // The first spell of the item takes a thing of the bag, so its cursor stays over the window.
        bool AsksForThing(string item) => HeroItemSpells(item) is { Spells: [var spell, ..] } && spell >= 0 && SpellRecordsNow() is { } records && spell < records.Length
            && records[spell].Areas is [{ Targets: var mask }, ..] && SpellUiRules.TargetsInventory(mask);
        for (var number = 1; number < 20000 && found.Count < wanted.Length; number++)
        {
            if (data.Prototype(number) is not { Object: { } row } || !wanted.Any(want => (int)want.Type == row.Type && !found.ContainsKey(want.Name))) continue;
            if (session.CreateItemForHero(session.Version, new((SessionItemType)row.Type, number, row.Name, row.Description), AreaInventoryHost.DiagnosticInsertCheck, AreaEvents.ItemScriptHost).Item is not { } item) continue;
            var sort = wanted.FirstOrDefault(want => (int)want.Type == row.Type && !found.ContainsKey(want.Name) && want.Is(item));
            if (sort.Name is not null && session.QueryHeroGrid().Items.Any(placed => placed.Entity == item)) found[sort.Name] = item;
            else session.DestroyItem(session.Version, item, new ItemCondition(20, 0, 0, false));
        }
        require(found.Count == wanted.Length, "the bag has one of each sort: " + string.Join(",", found.Keys));
        return _padBagThings = found;
    }

    private string PadBagState() => string.Join(" ", _areaSession!.QueryHeroGrid().Items.Select(item => $"{item.Entity}@{item.Slot}")) + "|" + string.Join(" ", _areaSession.QueryEquipment().Worn.Select(worn => $"{worn.Entity}@{worn.Slot}"));

    // Nine places and the cells of the game; the filters; taking off, wearing, using, a refusal in the game's words, the menu; the choice of a thing for a spell.
    private async Task PadBagAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<bool> drawn, Func<Task> twice)
    {
        var session = _areaSession!;
        var (things, atStart) = (PadBagThings(require), session.QueryEquipment().Worn.ToArray());
        await PadGoToAsync(PadTab.Inventory, require, press); await frames(2);
        var (canvas, layers) = (_pad.Canvas!, _pad.Layers);
        PadElement The(string id) => layers.Top.Elements().Single(element => element.Id == id);
        async Task Go(string id) { layers.SetFocus(id); await frames(2); require(layers.Focus == id, $"{look}: the focus is on {id}: {layers.Focus}"); }
        void Shown()
        {
            var grid = The("grid").Box;
            var placed = session.QueryHeroGrid().Items.Select(item => ("bag " + item.Entity, grid.X + item.Slot % 10 * grid.Width / 10 + 1, grid.Y + item.Slot / 10 * grid.Height / 12 + 1)).Order().ToArray();
            var shown = layers.Top.Elements().Where(element => element.Id.StartsWith("bag ", StringComparison.Ordinal)).Select(element => (element.Id, element.Box.X, element.Box.Y)).Order().ToArray();
            require(placed.SequenceEqual(shown), $"{look}: the page has the things and places of the game: {string.Join(" ", placed)} / {string.Join(" ", shown)}");
            foreach (var worn in session.QueryEquipment().Worn) require(The("worn " + worn.Slot).Picture == worn.Entity, $"{look}: {worn.Slot} shows {worn.Entity}");
        }
        Shown();
        // What the script of a thing prints is told while the focus is on it.
        (string Id, string Words)? said = null;
        var empty = layers.Top.Elements().First(element => element.Id.StartsWith("worn ", StringComparison.Ordinal) && element.Picture is null).Id;
        await Go(empty);
        foreach (var id in layers.Top.Elements().Where(element => element.Id.StartsWith("bag ", StringComparison.Ordinal)).Select(element => element.Id).ToArray())
        {
            var (last, posted) = (layers.Notice!(), _messageLog.LastPosted);
            await Go(id);
            require(last is not { Length: > 0 } || layers.Notice!() != last || !ReferenceEquals(posted, _messageLog.LastPosted), $"{look}: the words of a thing go with the focus: {id} '{last}'");
            if (!ReferenceEquals(posted, _messageLog.LastPosted) && layers.Notice!() is { Length: > 0 } words) said ??= (id, words);
        }
        require(said is not null, $"{look}: one of the things has words");
        await Go(said!.Value.Id);
        require(layers.Notice!() == said.Value.Words, $"{look}: the thing tells its words again: '{layers.Notice!()}'");
        await Go(empty);
        require(layers.Notice!() is not { Length: > 0 }, $"{look}: no words on an empty place: '{layers.Notice!()}'");
        require(canvas.Marks.Where(mark => mark.Kind == PadMarkKind.Picture).All(mark => canvas.Picture(mark.Text) is not null), $"{look}: every thing has its picture");
        require(!canvas.Marks.Any(mark => mark.Kind == PadMarkKind.Text && mark.Text.EndsWith('…')), $"{look}: no text is cut: " + string.Join(" / ", canvas.Marks.Where(mark => mark.Text.EndsWith('…')).Select(mark => mark.Text)));
        await PadTriggerAsync(JoyAxis.TriggerRight, frames);
        require(layers.Top.Elements().Where(element => element.Id.StartsWith("bag ", StringComparison.Ordinal)).All(element => element.TakesFocus == InventoryItemKind(session, element.Id[4..]) is { Type: SessionItemType.Weapon or SessionItemType.Ammo }),
            $"{look}: the first filter lights weapons and ammunition alone");
        await PadTriggerAsync(JoyAxis.TriggerLeft, frames);

        // The same as with the mouse: the way there and back by the pad, then by the window's own functions.
        var states = new List<string>();
        var before = PadBagState();
        await Go("bag " + things["weapon"]);
        require(The("name").Text.Length > 0 && The("lines").Text.Length > 0, $"{look}: the thing has its name and lines: '{The("name").Text}'");
        await press(JoyButton.A);
        states.Add(PadBagState());
        require(session.QueryEquipment().Worn.Any(worn => worn.Entity == things["weapon"] && worn.Slot == EquipmentSlot.Weapon) && _inventoryPanel!.Held is null, $"{look}: A wears the weapon: {_inventoryStatus}");
        require(layers.Focus!.StartsWith("bag ", StringComparison.Ordinal), $"{look}: the focus goes to the next thing: {layers.Focus}");
        await Go("worn Weapon"); await press(JoyButton.A);
        states.Add(PadBagState());
        require(session.QueryEquipment().Worn.All(worn => worn.Slot != EquipmentSlot.Weapon), $"{look}: A takes it off: {_inventoryStatus}");
        // An act, then the focus on a thing with words: the answer stays, the words come after it.
        var answer = layers.Notice!();
        await Go("bag " + things["weapon"]); await Go(said!.Value.Id);
        require(answer is { Length: > 0 } && answer != said.Value.Words && layers.Notice!() == answer, $"{look}: the answer to an act stays: '{answer}' '{layers.Notice!()}'");
        // frames: the clock of this smoke steps with each press, so the presses count its seconds; the right stick does nothing here
        for (var i = 0; i < 20 && layers.Notice!() == answer; i++) await press(JoyButton.RightStick);
        await frames(2);
        require(layers.Focus == said.Value.Id && layers.Notice!() == said.Value.Words, $"{look}: then the thing has its words: {layers.Focus} '{layers.Notice!()}'");
        Shown();
        var old = before.Split('|')[1].Split(' ').FirstOrDefault(worn => worn.EndsWith("@Weapon", StringComparison.Ordinal))?.Split('@')[0];
        if (old is not null) WearItem(old, EquipmentSlot.Weapon);
        WearItem(things["weapon"], EquipmentSlot.Weapon); states.Add(PadBagState());
        TakeOffItem(EquipmentSlot.Weapon); states.Add(PadBagState());
        require(states[2].Split('|')[1] == states[0].Split('|')[1] && states[3].Split('|')[1] == states[1].Split('|')[1] && states[3].Split('|')[0].Split(' ').Length == states[1].Split('|')[0].Split(' ').Length,
            $"{look}: the window's own functions lead to the same: {string.Join(" // ", states)}");

        await Go("bag " + things["ring"]); await press(JoyButton.A);
        require(layers.Top is PadChoicePage && layers.Top.Elements().Count(element => element.List is not null) == 2, $"{look}: a ring asks which hand");
        await press(JoyButton.DpadDown); await press(JoyButton.A);
        require(session.QueryEquipment().Worn.Any(worn => worn.Entity == things["ring"] && worn.Slot == EquipmentSlot.Ring2), $"{look}: the second hand wears the ring: {_inventoryStatus}");
        await Go("worn Ring2"); await press(JoyButton.A);
        var tookOff = layers.Notice!();
        require(tookOff is { Length: > 0 }, $"{look}: the window's line tells of the taking off");
        // Two quick presses are one, also when the player wants no wait in a talk: the second would spend the scroll on what has the focus in the choice.
        var preferences = _gameSettings.PadPreferences;
        _gameSettings = _gameSettings with { PadPreferences = preferences with { AnswersWait = PadAnswersWait.Off } }; ConfigureControllers();
        await Go("bag " + things["scroll"]); await twice();
        _gameSettings = _gameSettings with { PadPreferences = preferences }; ConfigureControllers();
        require(_itemAiming?.Item == things["scroll"] && layers.Top.Layer.Id == PadPages.BagChoice && layers.Notice!() != tookOff,
            $"{look}: a scroll for a thing asks for it and tells nothing old: {_itemAiming} {StackText()} '{layers.Notice!()}'");
        await press(JoyButton.B);
        require(_itemAiming is null && PadPageShown() == PadTab.Inventory, $"{look}: B leads back to the bag: {StackText()}");
        await Go("bag " + things["food"]); await press(JoyButton.A);
        require(_lastItemUse is { } used && used.Item == things["food"] && used.Gate == AreaItemUseGate.Use, $"{look}: A uses the food: {_lastItemUse}");

        // Damaged: the menu mends it, and only the Steamwoven rules tell how much. Broken: the wear is refused in the game's own words.
        var baseline = _inventoryHost!.RepairBaseline(session, things["boots"], _areaKitDurability)!.Value;
        session.DamageItem(session.Version, things["boots"], baseline, 1);
        SyncAreaInventory(); _inventoryPanel!.Render(InventoryView(null), "");
        await Go("bag " + things["boots"]); await press(JoyButton.X);
        var repair = layers.Top.Elements().FirstOrDefault(element => element.Text == "Repair");
        require(repair is not null && repair.Detail.Length > 0 != session.Rules.Interface.ActionChancesHidden, $"{look}: the menu tells of the repair: {repair}");
        layers.SetFocus(repair!.Id); await frames(2); await press(JoyButton.A);
        require(_lastRepair is { Disposition: GameSessionDisposition.Changed }, $"{look}: the menu repairs: {_lastRepair} {_inventoryStatus}");
        for (var i = 0; i < 20 && session.QueryItemCondition(things["boots"], baseline) is not { Broken: true }; i++) session.DamageItem(session.Version, things["boots"], baseline, ItemDurabilityLimits.MaxDamageStep);
        _inventoryPanel.Render(InventoryView(null), "");
        await Go("bag " + things["boots"]); await press(JoyButton.A); await frames(4);
        require(session.QueryEquipment().Worn.All(worn => worn.Entity != things["boots"]) && _messageLog.LastPosted is { } told && layers.Notice!() == told.Title && The("kind").Text.EndsWith("broken", StringComparison.Ordinal),
            $"{look}: the game's own words refuse a broken thing: '{layers.Notice!()}' '{_messageLog.LastPosted?.Title}' '{The("kind").Text}'");
        _padBagThings = null;

        var (marks, focus) = (canvas.Marks, layers.Focus);
        await mouse();
        require(!drawn() && _inventoryPanel.Visible, $"{look}: with the mouse the original's bag stands there");
        await press(JoyButton.LeftStick);
        require(drawn() && layers.Focus == focus, $"{look}: with the pad the page is back");
        PadWearAgain(atStart, require);
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B leaves the bag: {StackText()}");
        await PadGoToAsync(PadTab.Inventory, require, press); await frames(2);
        await Go("bag " + things["picks"]); await press(JoyButton.A);
        require(_lockpickArmed == things["picks"], $"{look}: A takes the lockpicks: {_lockpickArmed} {_inventoryStatus}");
        CancelTargetModes("pad smoke"); await frames(2);
        foreach (var item in things.Values) if (session.QueryMadeItems().Any(made => made.Entity == item)) session.DestroyItem(session.Version, item, new ItemCondition(20, 0, 0, false));
        await PadBagChoiceAsync(look, require, frames, press);
    }

    // What the hero wore at the start goes back on, by the open window's own function.
    private void PadWearAgain(IReadOnlyList<SessionWornItem> atStart, Action<bool, string> require)
    {
        var session = _areaSession!;
        foreach (var worn in atStart) if (session.QueryEquipment().Worn.All(now => now.Entity != worn.Entity)) WearItem(worn.Entity, worn.Slot);
        require(atStart.All(worn => session.QueryEquipment().Worn.Any(now => now.Entity == worn.Entity && now.Slot == worn.Slot)), $"the hero wears what it wore: {_inventoryStatus}");
    }

    // The spell that identifies, as a wand gives it: the bag opens with what it takes, A casts, B drops the choice.
    private async Task PadBagChoiceAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press)
    {
        var session = _areaSession!;
        await PadLendWandAsync(async wand =>
        {
            ActivateSpell(9, wand); await frames(3);
            var layers = _pad.Layers;
            require(layers.Top.Layer.Id == PadPages.BagChoice && _pad.Canvas is { Visible: true }, $"{look}: the bag asks for a thing: {StackText()} {_spellNotice}");
            var lit = layers.Top.Elements().Where(element => element.TakesFocus).Select(element => element.Picture!).ToArray();
            var fits = _inventoryPanel!.CurrentView!.Grid.Select(thing => thing.Entity).Concat(session.QueryEquipment().Worn.Select(worn => worn.Entity))
                .Where(item => SpellCasterNow()!.PickTarget(SessionSpellCaster.Hero, 9, _spellTargeting!.Mask, item, null).Test.Passes).ToArray();
            require(lit.Length > 0 && lit.Order().SequenceEqual(fits.Order()), $"{look}: what fits is lit: {string.Join(",", lit)} / {string.Join(",", fits)}");
            var casts = _spellCasts;
            await press(JoyButton.A);
            require(_spellCasts == casts + 1, $"{look}: A gives the thing to the spell: {_spellNotice}");
            CancelSpellCast("pad smoke"); await frames(2);
            if (!AnyWindowOpen) { ActivateSpell(9, wand); await frames(3); }
            await press(JoyButton.B);
            require(_spellTargeting is null && !AnyWindowOpen && layers.Top.Layer.Id == PadLayer.World, $"{look}: B drops the choice: {StackText()}");
        }, require);
    }

    // A worn thing gives the spell that identifies while the act runs.
    private async Task PadLendWandAsync(Func<string, Task> act, Action<bool, string> require)
    {
        var worn = _areaSession!.QueryEquipment().Worn.FirstOrDefault();
        require(worn is not null, "a worn thing to be the wand");
        var complexity = Math.Clamp(2 - (SpellCasterNow()?.Facts(SessionSpellCaster.Hero)?.Aptitude ?? 0), 2, EquipmentLimits.MaxMagnitude);
        _lentItemSpellsForSelfTest = new(worn!.Entity, SessionSpellCaster.Hero, 14, [9, 10000, 10000, 10000, 10000], -1, complexity, ItemSpellPaneRules.IdentifiedFlag); _weaponPaneCache = null;
        try { await act(worn.Entity); }
        finally { _lentItemSpellsForSelfTest = null; _weaponPaneCache = null; }
    }

    // The bag for the image archive.
    private async Task PadBagCapturesAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<string, Task> save)
    {
        var (session, layers, things) = (_areaSession!, _pad.Layers, PadBagThings(require));
        async Task Go(string id) { layers.SetFocus(id); await frames(2); }
        var atStart = session.QueryEquipment().Worn.ToArray();
        await PadGoToAsync(PadTab.Inventory, require, press);
        // frames: the pictures of the pack are decoded off the main thread
        await frames(120);
        // Another weapon is worn, for the lines side by side.
        if (_inventoryPanel!.CurrentView!.Pc.FirstOrDefault(line => line.WearSlots is [EquipmentSlot.Weapon] && line.Entity != things["weapon"]) is { } other) WearItem(other.Entity, EquipmentSlot.Weapon);
        await Go("bag " + things["weapon"]); await save("bag");
        await PadTriggerAsync(JoyAxis.TriggerRight, frames); await PadTriggerAsync(JoyAxis.TriggerRight, frames);
        await Go("bag " + things["ring"]); await save("bag-filter");
        await press(JoyButton.A); await save("bag-hand"); await press(JoyButton.B);
        await PadTriggerAsync(JoyAxis.TriggerLeft, frames); await PadTriggerAsync(JoyAxis.TriggerLeft, frames);
        var baseline = _inventoryHost!.RepairBaseline(session, things["weapon"], _areaKitDurability)!.Value;
        session.DamageItem(session.Version, things["weapon"], baseline, 1); _inventoryPanel.Render(InventoryView(null), "");
        await Go("bag " + things["weapon"]); await press(JoyButton.X); await save("bag-menu"); await press(JoyButton.B);
        await Go("worn Armor"); await save("bag-body");
        await mouse(); await frames(2); await save("bag-mouse");
        PadWearAgain(atStart, require);
        await press(JoyButton.LeftStick); await press(JoyButton.B);
        await PadLendWandAsync(async wand => { ActivateSpell(9, wand); await frames(3); await save("bag-choice"); await press(JoyButton.B); }, require);
        foreach (var item in things.Values) session.DestroyItem(session.Version, item, new ItemCondition(20, 0, 0, false));
        _padBagThings = null;
    }
}
