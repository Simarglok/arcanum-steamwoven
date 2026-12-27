using Arcanum.Input;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// The focus layer in the running game: the inventory window walked through, an item lifted, taken back and put on another cell by the pad's reduced input, with the ring where the window draws the
// place; no ring and no step while the mouse is in hand. An automated run reads no pad of the machine and selects none, so the pulses go in behind the reducer (its part is in FocusMapTests).
public partial class ViewerToolsApp
{
    private static IntentFrame PadPulse(int down = 0, int side = 0, bool confirm = false, bool cancel = false, bool previous = false, bool next = false) =>
        new(default, default, confirm, cancel, false, previous, next, false, false, down, 0, InputMethod.Gamepad, true, "pad focus smoke") { MenuSide = side, SourceDeviceId = SimulatedPadId };

    /// <summary>One press and its release: a direction not let go would be one hold.</summary>
    private void PadTap(IntentFrame pulse) { HandleWorldPulse(pulse, false); HandleWorldPulse(PadPulse(), false); }

    /// <summary>Puts the simulated pad (or the mouse) in hand and lets the device's hysteresis pass on the test's clock.</summary>
    private async Task TakeInHandAsync(bool pad, Func<int, Task> frames)
    {
        var clock = (_controllerClockForSelfTest?.Invoke() ?? 1000.0) + 5;
        _controllerClockForSelfTest = () => clock;
        ObserveControllerInput(pad ? new InputEventJoypadButton { Device = SimulatedPadId, ButtonIndex = JoyButton.A, Pressed = true }
            : new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = new(5, 5) });
        await frames(2);
        clock += 1;
        await frames(3);
    }

    /// <summary>The own inventory window is open with at least two items in the pack.</summary>
    private async Task RunPadFocusStepsAsync(List<string> steps, Func<int, Task> frames, Action<bool, string> require)
    {
        var (panel, session) = (_inventoryPanel!, _areaSession!);
        require(panel.ArtMode, "the pad's places need the original look of the inventory");
        string At() => $"at {_focus.CurrentForSelfTest?.Id ?? "none"}, ring {_focus.RingForSelfTest?.ToString() ?? "none"}, held {panel.Held?.Entity ?? "nothing"}";
        try
        {
            await TakeInHandAsync(pad: false, frames);
            PadTap(PadPulse(side: 1));
            await frames(2);
            require(_focus.RingForSelfTest is null && _focus.CurrentForSelfTest is null, "with the mouse in hand there is no ring and no step: " + At());

            await TakeInHandAsync(pad: true, frames);
            require(_focus.RingForSelfTest is not null && _focus.CurrentForSelfTest is { Section: "right" }, "the pad starts in the pack: " + At());
            var place = _focus.CurrentForSelfTest!;
            var corner = panel._area.GetGlobalTransformWithCanvas() * (new Vector2((float)place.Rect.X, (float)place.Rect.Y) * panel._area._scale);
            require(corner.DistanceTo(_focus.RingForSelfTest!.Value.Position) < .01f, $"the ring stands on the place the window draws: {corner}, " + At());

            PadTap(PadPulse(previous: true));
            require(_focus.CurrentForSelfTest is { Section: "left" }, "LB goes to the doll: " + At());
            PadTap(PadPulse(next: true));
            require(_focus.CurrentForSelfTest?.Id == place.Id, "RB comes back to the place left: " + At());

            var item = session.QueryHeroGrid().Items.First(entry => place.Id == "hero:item:" + entry.Entity);
            PadTap(PadPulse(confirm: true));
            await frames(2);
            require(panel.Held?.Entity == item.Entity && _focus.CurrentForSelfTest?.Id == $"hero:cell:{item.Slot}", "A lifts the item: " + At());
            PadTap(PadPulse(cancel: true));
            await frames(2);
            require(InventoryOpen && panel.Held is null && session.QueryHeroGrid().Items.Any(entry => entry == item), "B puts the item back and keeps the window: " + At());

            // To the pack's last free place of the item's size, by steps.
            var target = Enumerable.Range(0, 120).Reverse().FirstOrDefault(cell => cell % 10 + item.Width <= 10 && cell / 10 + item.Height <= 12
                && Enumerable.Range(0, item.Width * item.Height).All(i => AreaInventoryDrag.ItemAt(panel.ViewForSelfTest!.Grid, cell + i % item.Width + i / item.Width * 10) is null), -1);
            require(target >= 0, "the pack has room for the item at another place");
            require(_focus.CurrentForSelfTest?.Id == place.Id, "the pad stands on the item again: " + At());
            PadTap(PadPulse(confirm: true));
            await frames(2);
            for (var down = target / 10 - item.Slot / 10; down != 0; down -= Math.Sign(down)) PadTap(PadPulse(down: Math.Sign(down)));
            for (var side = target % 10 - item.Slot % 10; side != 0; side -= Math.Sign(side)) PadTap(PadPulse(side: Math.Sign(side)));
            require(_focus.CurrentForSelfTest?.Id == $"hero:cell:{target}", $"the steps lead from cell {item.Slot} to {target}: " + At());
            PadTap(PadPulse(confirm: true));
            await frames(3);
            require(panel.Held is null && session.QueryHeroGrid().Items.Any(entry => entry.Entity == item.Entity && entry.Slot == target), $"A puts the item on cell {target}: " + At());
            require(_focus.CurrentForSelfTest?.Id == place.Id, "the pad stands on the item it put down: " + At());

            await TakeInHandAsync(pad: false, frames);
            require(_focus.RingForSelfTest is null && InventoryOpen, "a click takes the ring away and leaves the window: " + At());
            steps.Add("the pad walks through the inventory, lifts and places an item");
        }
        finally { ResetControllersForSelfTest(); }
    }

    /// <summary>The pictures of a capture run (--windows focus): the ring in the inventory on an item, on a worn one and with an item in hand, and in a conversation.</summary>
    private async Task CapturePadFocusAsync(string tag, Func<int, Task> frames, Action<bool, string> require)
    {
        try
        {
            OpenInventory(); await frames(6);
            require(InventoryOpen, $"[{tag}] the inventory opens");
            await CaptureHudAsync($"steamwoven-{tag}-focus-inventory-mouse", frames);
            await TakeInHandAsync(pad: true, frames);
            require(_focus.RingForSelfTest is not null, $"[{tag}] the ring shows");
            await CaptureHudAsync($"steamwoven-{tag}-focus-inventory-pack", frames);
            PadTap(PadPulse(previous: true)); await frames(3);
            await CaptureHudAsync($"steamwoven-{tag}-focus-inventory-doll", frames);
            PadTap(PadPulse(confirm: true)); await frames(3);
            PadTap(PadPulse(next: true)); PadTap(PadPulse(down: 1)); await frames(3);
            await CaptureHudAsync($"steamwoven-{tag}-focus-inventory-held", frames);
            PadTap(PadPulse(cancel: true)); await frames(3);
            EndInventory(); await frames(3);
            foreach (var speaker in _conversationHost?.Speakers ?? [])
            {
                BeginConversation(speaker); await frames(6);
                if (!ConversationOpen) continue;
                if (_conversationPanel!._buttons.Count(button => !button.Disabled) >= 2) break;
                EndConversation(); await frames(3);
            }
            require(ConversationOpen, $"[{tag}] the map has a speaker with two replies");
            await CaptureHudAsync($"steamwoven-{tag}-focus-dialog-pad-open", frames);
            PadTap(PadPulse(down: 1)); await frames(3);
            await CaptureHudAsync($"steamwoven-{tag}-focus-dialog-second", frames);
            await TakeInHandAsync(pad: false, frames);
            await CaptureHudAsync($"steamwoven-{tag}-focus-dialog-mouse", frames);
            EndConversation(); await frames(3);
        }
        finally { ResetControllersForSelfTest(); }
    }
}
