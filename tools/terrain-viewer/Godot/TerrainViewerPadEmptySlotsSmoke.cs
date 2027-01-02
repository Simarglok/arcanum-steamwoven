using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Hotkeys;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private void PadEmptySlotsChoose(PadPreferences preferences) { _gameSettings = _gameSettings with { PadPreferences = preferences }; ConfigureControllers(); }

    // The part of the stage "pad-slots" on the three choices of Empty Slots. The slots 1 to 3 hold something and 4 nothing. The stage's clock goes .02 a frame and some more with a press.
    private async Task PadEmptySlotsAsync(string look, PadPreferences usual, Action<bool, string> require, Func<int, Task> frames, Func<Task> hold, Func<Task> release, Func<int, Task> slot, Action<int, HotkeyEntry> put)
    {
        PadElement[] Group() => [.. _pad.Hud.Elements.Where(element => element.Id.StartsWith("slot", StringComparison.Ordinal))];
        bool Empty() => Group().Any(element => element.Id == "slot 4");
        string State() => $"strength {_pad._bar.Empty.Strength:0.00}, screen {_pad.Layers.Screen}, {string.Join(" | ", Group().Select(element => element.Id))}";
        var (entries, session) = (_areaSession!.QueryHotkeys().Entries.ToArray(), _areaSession!);

        PadEmptySlotsChoose(usual); await frames(200);
        require(Empty() && Group().Length > 8, $"{look}: Always keeps the empty slot: {State()}");
        var places = Group().Where(element => !element.Fades).ToArray();

        PadEmptySlotsChoose(PadPreferences.Default); await frames(2);
        require(!Empty() && Group().SequenceEqual(places), $"{look}: Briefly takes it away at once, and the filled ones keep their places: {State()}");
        // The bag, and the way back from it.
        OpenInventory(); await frames(5);
        require(_pad.Layers.Screen != PadLayer.World, $"{look}: the bag is open: {State()}");
        EndInventory(); await frames(10);
        require(Empty() && _pad._bar.Empty.Strength == 1, $"{look}: back from the bag the empty slot stands there: {State()}");
        await frames(120);
        require(Empty() && _pad._bar.Empty.Strength == 1, $"{look}: for 3 seconds: {State()}");
        // frames: the stage's own clock goes .02 a frame, and the fading is to be met in its middle.
        for (var i = 0; i < 60 && _pad._bar.Empty.Strength == 1; i++) await frames(1);
        await frames(8);
        require(Empty() && _pad._bar.Empty.Strength is > 0 and < 1, $"{look}: then it fades: {State()}");
        await frames(30);
        require(!Empty() && Group().SequenceEqual(places), $"{look}: and is gone: {State()}");
        put(2, HotkeyEntry.Empty); await frames(3);
        require(Empty(), $"{look}: a slot that lost its contents brings them: {State()}");
        put(2, entries[2]); await frames(200);
        require(!Empty(), $"{look}: and they go again: {State()}");

        PadEmptySlotsChoose(PadPreferences.Default with { EmptySlots = PadEmptySlots.Never }); await frames(2);
        OpenInventory(); await frames(5); EndInventory(); await frames(10);
        require(!Empty() && Group().SequenceEqual(places), $"{look}: Never shows none after the bag: {State()}");
        // Near Slots goes first: in peace nothing stands there, and the time waits for the fight.
        if (!HeroInCombatMode)
        {
            PadEmptySlotsChoose(PadPreferences.Default with { NearSlots = PadNearSlots.Fight }); await frames(2);
            OpenInventory(); await frames(5); EndInventory(); await frames(200);
            require(Group().Length == 0, $"{look}: in peace Near Slots hides all of them: {State()}");
            session.SetCombatMode(session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime); await frames(20);
            require(Empty(), $"{look}: the fight brings the empty one too: {State()}");
            await frames(200);
            require(!Empty() && Group().Length > 0, $"{look}: for its time: {State()}");
            session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
            PadEmptySlotsChoose(PadPreferences.Default with { EmptySlots = PadEmptySlots.Never }); await frames(5);
        }
        var revision = session.Version.Revision;
        await slot(3); await frames(2);
        require(Empty() && session.Version.Revision == revision, $"{look}: a press of the empty slot shows it in Never too: {State()}");
        await frames(200);
        require(!Empty(), $"{look}: for its time: {State()}");
        await hold();
        require(_pad.Layers.Top.Elements().Any(element => element is { Kind: PadElementKind.Panel, Grey: true }), $"{look}: LT shows its empty slots in Never: {State()}");
        await release();
        for (var i = 0; i < entries.Length; i++) put(i, HotkeyEntry.Empty);
        await frames(5);
        require(Group().Length == 0, $"{look}: with no slot filled nothing of the group stands there: {State()}");
        for (var i = 0; i < entries.Length; i++) put(i, entries[i]);
        PadEmptySlotsChoose(usual); await frames(5);
    }

    private async Task PadEmptySlotsPicturesAsync(string name, PadPreferences usual, Func<int, Task> frames, Func<Task> hold, Func<Task> release, Func<string, Task> picture)
    {
        await picture(name + "-empty-today");
        PadEmptySlotsChoose(PadPreferences.Default); _pad._bar.ShowEmpty(); await picture(name + "-empty-briefly");
        await frames(200); await picture(name + "-empty-after");
        PadEmptySlotsChoose(PadPreferences.Default with { EmptySlots = PadEmptySlots.Never }); await picture(name + "-empty-never");
        await hold(); await picture(name + "-empty-held"); await release();
        PadEmptySlotsChoose(usual);
    }
}
