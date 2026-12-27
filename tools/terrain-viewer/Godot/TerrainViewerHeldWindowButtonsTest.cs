using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// ARC-UI-5614 (IW48, IW49, CHW29) over the synthetic art set, a window of its own with no app behind it: the arrange, Take all and cycle buttons (340, 808, 757, 758) play the press sound at the press and at each due
    /// repeat over them and act once, on the release over them; a press begun on an empty place or on an item presses the button dragged onto at the next due repeat under the Original rules, and never in
    /// Steamwoven (ARC-UI-5667); the item goes back to its place before the action and is lifted again by the next press; a press begun on a button lifts no item, and released over the round view it closes the window as any release there does (IW34, ARC-UI-5650). Returns a line for the log.
    /// </summary>
    private async Task<string> HeldWindowButtonsForSelfTestAsync(AreaBarterFrame barter)
    {
        const int ItemSlot = 55, EmptySlot = 77;
        var layer = new CanvasLayer();
        AddChild(layer);
        try
        {
            var area = new AreaInventoryGridArea();
            layer.AddChild(area);
            area.SetLook(SyntheticBarterLook());
            var item = new AreaGridItem("syn:held", ItemSlot, 1, 1, "held");
            var own = new AreaInventoryView([], null, null, []) { Grid = [item] };
            var other = new AreaInventoryView([], "syn:holder", "holder", []) { LootGrid = [new(item.Entity, ItemSlot, 1, 1, "held", default)] };
            var (sounds, acts, drops) = (new List<int>(), new List<string>(), new List<AreaInventoryDrop>());
            area.SoundRequested += sounds.Add;
            area.ArrangeRequested += () => acts.Add("Arrange");
            area.TakeAllRequested += () => acts.Add("TakeAll");
            area.CycleRequested += direction => acts.Add(direction == 0 ? "CycleLeft" : "CycleRight");
            area.DropRequested += drops.Add;
            var closes = 0;
            area.HoleReleased += () => closes++;
            // The app's side of an action sees an empty hand: the item is back in its place already.
            var handAtAction = 0;
            void Hand() { if (area.Held is not null) handAtAction++; }
            area.ArrangeRequested += Hand; area.TakeAllRequested += Hand; area.CycleRequested += _ => Hand();

            static Vector2 OwnCell(int slot) => AreaInventoryGridArea.CellCentre(slot);
            static Vector2 LootCell(int slot) => AreaLootArtLayout.ItemRect(new AreaLootGridItem("syn:cell", slot, 1, 1, "", default), 0) is { } rect ? new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f)
                : throw new InvalidOperationException("the loot window's cell is shown");
            static Vector2 BarterCell(int slot) => new(AreaBarterArtLayout.GridX + (slot % 10 + .5f) * AreaBarterArtLayout.CellPixels, AreaBarterArtLayout.GridY + (slot / 10 + .5f) * AreaBarterArtLayout.CellPixels);

            foreach (var rules in InterfaceRuleProfile.All)
            {
                // The cycle buttons' silence has its own check below: here every button clicks.
                var strays = rules.HeldListPressRepeats;
                area.InterfaceRules = () => rules with { FollowerCycleButtonsSilent = false };
                await Run("own", strays, own, null, OwnCell, AreaWindowButton.Arrange);
                await Run("loot", strays, other, null, LootCell, AreaWindowButton.TakeAll, AreaWindowButton.Arrange);
                await Run("barter", strays, other, barter with { Background = AreaBarterArtLayout.FollowerArt }, BarterCell, AreaWindowButton.CycleLeft, AreaWindowButton.CycleRight, AreaWindowButton.Arrange);
            }
            // The Original rules (FollowerCycleButtonsSilent): the cycle buttons act the same without a sound; the arrange button keeps its sounds.
            area.InterfaceRules = () => InterfaceRuleProfile.Original;
            foreach (var button in new[] { AreaWindowButton.CycleLeft, AreaWindowButton.CycleRight, AreaWindowButton.Arrange })
            {
                sounds.Clear(); acts.Clear();
                var centre = area.ButtonCentreForSelfTest(button);
                area.PressAt(centre); area.PollHeld((long)Time.GetTicksMsec() + 1000); area.ReleaseAt(centre);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (sounds.Count != (button == AreaWindowButton.Arrange ? 3 : 0) || !acts.SequenceEqual([button.ToString()]))
                    throw new InvalidOperationException($"ARC-UI-5614 Original rules, {button}: sounds [{string.Join(',', sounds)}] acts [{string.Join(',', acts)}]");
            }
            // The other buttons of the window: a pair changes on the press, a stat hot spot acts on it.
            area.SetBarter(null); area.ResetLoot(); area.Render(other);
            // The doll button's left edge and the bag button's right end: the synthetic buttons overlap.
            var bagWidth = area.Look!.Art[AreaLootArtLayout.BagButtonArt].GetWidth();
            foreach (var (doll, point) in new[] { (true, new Vector2(AreaHeroDollToggle.DollButton.X + 2, AreaHeroDollToggle.DollButton.Y + 2)), (false, new Vector2(AreaHeroDollToggle.BagButton.X + bagWidth - 2, AreaHeroDollToggle.BagButton.Y + 2)) })
            {
                if (area.HeroToggleAt(point) != doll) throw new InvalidOperationException("ARC-UI-5650: the point lies on the pair's button");
                await CloseOverView("loot", doll ? "doll" : "bag", point, LootCell(EmptySlot));
            }
            area.Render(own);
            var (statX, statY, statWidth, statHeight) = AreaStatHotSpots.HeroSpot(area.LookMode, weapon: true);
            var stat = new Vector2(statX + statWidth / 2f, statY + statHeight / 2f);
            if (area.StatAt(stat) is null) throw new InvalidOperationException("ARC-UI-5650: the point lies on the hero's weapon hot spot");
            await CloseOverView("own", "stat hot spot", stat, OwnCell(EmptySlot));
            return "PASS own, loot, barter in both rule modes, silent cycle";

            // A press begun on the button at `from`: released on an empty place it does nothing, released over the round view it closes the window once; the button does not act.
            async Task CloseOverView(string window, string button, Vector2 from, Vector2 empty)
            {
                var (x, y) = AreaInventoryHole.Corner(area.LookMode);
                foreach (var (to, expected) in new[] { (empty, 0), (new Vector2(x + AreaInventoryHole.Side / 2f, y + AreaInventoryHole.Side / 2f), 1) })
                {
                    closes = 0;
                    acts.Clear(); drops.Clear();
                    area.PressAt(from); area.MoveAt(to); area.ReleaseAt(to);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    if (closes != expected || acts.Count != 0 || drops.Count != 0 || area._press.Down)
                        throw new InvalidOperationException($"ARC-UI-5650 ({window}, {button}): released at {to} the window closed {closes} times, expected {expected}; acts [{string.Join(',', acts)}] drops {drops.Count}");
                }
            }

            async Task Run(string window, bool strays, AreaInventoryView view, AreaBarterFrame? frame, Func<int, Vector2> cell, params AreaWindowButton[] buttons)
            {
                area.SetBarter(frame);
                area.ResetLoot();
                area.Render(view);
                var (onItem, empty) = (cell(ItemSlot), cell(EmptySlot));
                foreach (var button in buttons)
                {
                    void Require(bool value, string why)
                    {
                        if (!value) throw new InvalidOperationException($"ARC-UI-5614 held buttons ({window}, {button}, strays {strays}): {why}; sounds [{string.Join(',', sounds)}] acts [{string.Join(',', acts)}] held {area.Held?.Entity ?? "-"}");
                    }
                    async Task Flush() { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                    void Clear() { sounds.Clear(); acts.Clear(); drops.Clear(); }
                    var (press, release) = (AreaGameBarLayout.PressSound, AreaGameBarLayout.ReleaseSound);
                    var centre = area.ButtonCentreForSelfTest(button);
                    Require(area.PushButtonAt(centre) == button && area.PushButtonAt(onItem) is null && area.PushButtonAt(empty) is null, "the points lie on the button, an item and an empty cell");
                    long Due() => (long)Time.GetTicksMsec() + 1000;

                    // A held press: the sound at each due repeat over the button, the action once at the end.
                    Clear();
                    var due = Due();
                    area.PressAt(centre); area.PollHeld(due); area.PollHeld(due + 250); area.PollHeld(due + 251);
                    await Flush();
                    Require(sounds.SequenceEqual([press, press, press]) && acts.Count == 0, "the press and two due repeats sound and do nothing else");
                    area.MoveAt(empty); area.PollHeld(due + 502);
                    Require(sounds.Count == 3 && area.ButtonFrame(button) == 0, "off the button a repeat presses nothing");
                    area.MoveAt(centre); area.PollHeld(due + 753);
                    Require(sounds.Count == 4 && area.ButtonFrame(button) == 1, "back on it the next one presses it again");
                    area.ReleaseAt(centre); area.PollHeld(due + 5000); area.ReleaseAt(centre);
                    await Flush();
                    Require(sounds.SequenceEqual([press, press, press, press, release]) && acts.SequenceEqual([button.ToString()]), "the release acts once with its sound");

                    // Released elsewhere: nothing; over an item no repeat lifts it.
                    Clear();
                    due = Due();
                    area.PressAt(centre); area.MoveAt(onItem); area.PollHeld(due);
                    Require(area.Held is null, "a press begun on a button lifts no item");
                    area.ReleaseAt(onItem);
                    await Flush();
                    Require(sounds.SequenceEqual([press]) && acts.Count == 0 && drops.Count == 0, "a release elsewhere does nothing");

                    await CloseOverView(window, button.ToString(), centre, empty);

                    // Begun on an empty place.
                    Clear();
                    due = Due();
                    area.PressAt(empty); area.MoveAt(centre);
                    Require(sounds.Count == 0 && area.ButtonFrame(button) != 1, "dragging onto the button presses nothing by itself");
                    area.PollHeld(due); area.PollHeld(due + 251);
                    if (strays) Require(sounds.SequenceEqual([press, press]) && area.ButtonFrame(button) == 1, "the due repeat presses it");
                    else Require(sounds.Count == 0 && area.ButtonFrame(button) != 1, "in Steamwoven no repeat presses it");
                    area.ReleaseAt(centre);
                    await Flush();
                    if (strays) Require(sounds.SequenceEqual([press, press, release]) && acts.SequenceEqual([button.ToString()]), "and the release acts once");
                    else Require(sounds.Count == 0 && acts.Count == 0, "in Steamwoven the release over it does nothing");
                    Clear();
                    area.PressAt(empty); area.ReleaseAt(centre);
                    await Flush();
                    Require(sounds.Count == 0 && acts.Count == 0, "without a due repeat the release over it does nothing");

                    // Begun on an item: it goes back to its place, then the action; the next press lifts it again.
                    Clear();
                    due = Due();
                    area.PressAt(onItem);
                    Require(area.Held?.Entity == item.Entity, "the press lifts the item");
                    area.MoveAt(centre); area.PollHeld(due);
                    if (strays) Require(sounds.SequenceEqual([press]) && area.Held is not null, "the due repeat presses the button with the item in hand");
                    else Require(sounds.Count == 0 && area.Held is not null && area.ButtonFrame(button) != 1, "in Steamwoven the item in hand presses no button");
                    area.ReleaseAt(centre);
                    Require(area.Held is null, "the release puts the item back");
                    await Flush();
                    if (strays) Require(acts.SequenceEqual([button.ToString()]) && drops.Count == 0 && handAtAction == 0, "one action with an empty hand and no drop");
                    else Require(sounds.Count == 0 && acts.Count == 0 && drops is [{ Kind: AreaInventoryDropKind.PutBack }], "in Steamwoven the button does not act and the item goes back");
                    Clear();
                    area.PressAt(onItem);
                    Require(area.Held?.Entity == item.Entity, "the next press lifts the item again");
                    // Pressed by a repeat, released elsewhere: the ordinary drop.
                    area.MoveAt(centre); area.PollHeld(Due()); area.ReleaseAt(onItem);
                    await Flush();
                    Require(area.Held is null && acts.Count == 0 && drops.Count == 1, "released elsewhere the item is dropped there and the button does not act");
                    // Begun on another button of the window, which stays the held one.
                    if (button != AreaWindowButton.Arrange)
                    {
                        Clear();
                        var arrange = area.ButtonCentreForSelfTest(AreaWindowButton.Arrange);
                        area.PressAt(arrange); area.MoveAt(centre); area.PollHeld(Due()); area.ReleaseAt(centre);
                        await Flush();
                        Require(sounds.SequenceEqual([press]) && acts.Count == 0, "a press begun on another push button presses this one in neither mode");
                    }
                    // The window closes or changes its holder during the press: nothing is held any more and nothing acts.
                    Clear();
                    area.PressAt(centre); area.ResetLoot(); area.ReleaseAt(centre);
                    await Flush();
                    Require(acts.Count == 0 && !area._press.Down, "a window opened anew forgets the press");
                    area.Render(view);
                }
            }
        }
        finally { layer.QueueFree(); }
    }
}
