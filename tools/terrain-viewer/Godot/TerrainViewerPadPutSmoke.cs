using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The part of the stage "pad-slots" that lays things on the slots with the pad, in both looks and rule modes: a thing from the bag leaves the grid and comes back, another of its kind and a worn one are refused with the
    /// reason, a spell from its page goes on a slot with LT held and changes places with what lies on another, a skill comes by the entry the page Character uses. No press reaches the page or the world below.
    /// </summary>
    private async Task PadPutAsync(string look, string thing, string alike, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<JoyButton, bool, Task> button, Func<float, Task> left)
    {
        var (session, layers, casts) = (_areaSession!, _pad.Layers, _spellCasts);
        HotkeyEntry At(int place) => session.QueryHotkeys().Entries[place];
        bool InGrid(string item) => session.QueryHeroGrid().Items.Any(placed => placed.Entity == item);
        string State() => $"{StackText()} top '{layers.Top.Layer.Id}' focus '{layers.Focus}' notice '{layers.Notice?.Invoke()}' entries {string.Join(", ", session.QueryHotkeys().Entries)}";
        bool Told(string words) => layers.Notice?.Invoke()?.Contains(words, StringComparison.Ordinal) == true;
        async Task Go(string id) { layers.SetFocus(id); await frames(2); require(layers.Focus == id, $"{look}: the focus is on {id}: {State()}"); }
        async Task Empty() { await button(JoyButton.X, true); await frames(30); await button(JoyButton.X, false); }

        var free = Enumerable.Range(0, PadSlots.All).First(place => At(place).IsEmpty);
        await PadGoToAsync(PadTab.Inventory, require, press); await frames(2);
        await Go("bag " + thing);
        await press(JoyButton.Y);
        require(layers.Top is PadPutPage && layers.Focus == PadSlots.IdOf(free), $"{look}: Y asks for the button, on the first empty one: {State()}");
        require(!_pad.Canvas!.Marks.Any(mark => mark.Kind == PadMarkKind.Text && mark.Text.EndsWith('…')), $"{look}: no name is cut: " + string.Join(" | ", _pad.Canvas.Marks.Where(mark => mark.Kind == PadMarkKind.Text).Select(mark => mark.Text)));
        await press(JoyButton.A);
        require(At(free) == HotkeyEntry.ForItem(thing) && !InGrid(thing) && layers.Top is PadBagPage && Told(PadSlots.NameOf(free, _pad._bar.Family)), $"{look}: A lays the thing there and it leaves the grid: {State()}");
        require(layers.Top.Elements().All(element => element.Id != "bag " + thing), $"{look}: the open bag shows it no more");

        var before = session.QueryHotkeys().Entries.ToArray();
        await Go("bag " + alike); await press(JoyButton.Y); await press(JoyButton.X);
        require(layers.Top is PadPutPage && Told("One of its kind") && session.QueryHotkeys().Entries.SequenceEqual(before) && InGrid(alike), $"{look}: another of the kind is refused with the reason: {State()}");
        await Empty();
        require(At(free).IsEmpty && InGrid(thing) && layers.Top is PadPutPage, $"{look}: X held empties the place in focus and the thing comes back: {State()}");
        await press(JoyButton.B);
        require(layers.Top is PadBagPage && layers.Top.Elements().Any(element => element.Id == "bag " + thing), $"{look}: B leads back to the bag, where it lies: {State()}");
        require(session.QueryEquipment().Worn.Any(worn => worn.Slot == EquipmentSlot.Weapon), $"{look}: the hero holds a weapon");
        await Go("worn Weapon"); await press(JoyButton.Y);
        require(layers.Top is PadBagPage && Told("Take it off first"), $"{look}: a worn thing is refused with the reason: {State()}");
        _pad.Put.Open(HotkeyEntry.ForSkill(SkillBarButton.Repair)); await frames(2); await press(JoyButton.A);
        require(At(free) == HotkeyEntry.ForSkill(SkillBarButton.Repair), $"{look}: a skill goes there as well: {State()}");

        var known = PadSmokeSpell(session, require);
        _spellCollege = known / SpellBookRules.Ranks;
        await PadGoToAsync(PadTab.Spells, require, press);
        for (var place = 0; place < PadSlots.All; place++) if (At(place) == HotkeyEntry.ForSpell(known)) session.ClearHotkey(session.Version, place);
        await Go($"spell {known}"); await press(JoyButton.Y);
        await left(1); await frames(30); await press(JoyButton.X); await left(0);
        require(At(4) == HotkeyEntry.ForSpell(known) && PadPageShown() == PadTab.Spells && layers.Top is PadSpellsPage, $"{look}: LT and X is slot 5: {State()}");
        var other = At(1);
        await press(JoyButton.Y); await press(JoyButton.Y);
        require(At(1) == HotkeyEntry.ForSpell(known) && At(4) == other && layers.Top is PadSpellsPage, $"{look}: with Y it changes places with {other}: {State()}");
        await press(JoyButton.B);
        require(PadWorldShown() && _spellCasts == casts && _spellTargeting is null && _itemAiming is null, $"{look}: nothing was used meanwhile: {State()}");
        session.ClearHotkey(session.Version, free); // the next look begins without the skill
    }

    // The choice of a button from the bag, plain and with LT, for the image archive.
    private async Task PadPutPicturesAsync(string thing, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<float, Task> left, Func<string, Task> picture)
    {
        await PadGoToAsync(PadTab.Inventory, require, press);
        _pad.Layers.SetFocus("bag " + thing); await frames(2);
        await picture("put-bag");
        await press(JoyButton.Y); await picture("put");
        _pad.Layers.SetFocus(PadSlots.IdOf(1)); await picture("put-taken");
        await left(1); await picture("put-lt"); await left(0);
        await press(JoyButton.B); await press(JoyButton.B);
    }
}
