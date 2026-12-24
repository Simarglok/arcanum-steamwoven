using System.Reflection;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>ARC-UI-4794, ARC-UI-4836 (as ARC-UI-3690): a window that loses the focus during a press gets no release through <c>gui_input</c>, so each art view with its own
    /// press state lets the press go on the focus-out notification and activates nothing; a release after it acts on nothing.
    /// The weapon bar and the quantity pane are pressed through their controls' GUI input; the other four (their art is not needed for the notification) hold a press set
    /// in the state field itself.</summary>
    private static async Task AssertArtFocusOutAsync(Node host)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-4794 art focus-out self-test: " + why); }
        const int FocusOut = (int)Node.NotificationWMWindowFocusOut;
        static InputEventMouseButton Click(bool pressed) => new() { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = new Vector2(2, 2), GlobalPosition = new Vector2(2, 2) };
        var layer = new CanvasLayer();
        host.AddChild(layer);
        try
        {
            // The weapon bar: the press is let go once, as a release over nothing (the owner's release path decides nothing from it).
            var bar = new AreaWeaponBarView();
            layer.AddChild(bar);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            var (presses, releases, overs) = (0, 0, new List<bool>());
            bar.ButtonPressed += () => presses++;
            bar.ButtonReleased += over => { releases++; overs.Add(over); };
            bar._button.EmitSignal(Control.SignalName.GuiInput, Click(true));
            Require(presses == 1 && releases == 0, "the weapon button press arrives");
            bar._Notification(FocusOut);
            Require(releases == 1 && overs[0] == false, "the focus-out lets the weapon button go over nothing");
            bar._Notification(FocusOut);
            bar._button.EmitSignal(Control.SignalName.GuiInput, Click(false));
            Require(overs.All(over => !over), "nothing is held after the focus-out: a later release is never over the button");

            var (slotPresses, slotReleases, slotOvers) = (0, 0, new List<bool>());
            bar.SlotPressed += _ => slotPresses++;
            bar.SlotReleased += (_, over) => { slotReleases++; slotOvers.Add(over); };
            bar._slots[0].EmitSignal(Control.SignalName.GuiInput, Click(true));
            Require(slotPresses == 1 && slotReleases == 0, "the slot press arrives");
            bar._Notification(FocusOut);
            Require(slotReleases == 1 && slotOvers[0] == false, "the focus-out lets the slot go over nothing");
            bar._Notification(FocusOut);
            Require(slotReleases == 1, "a second focus-out holds nothing (slot)");

            // The quantity pane.
            var pane = new AreaQuantityPaneView();
            layer.AddChild(pane);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            var action = Arcanum.Presentation.Hud.QuantityPaneRules.Buttons[0].Action;
            var rect = pane.GetNode<Control>("Quantity" + action);
            (presses, releases) = (0, 0); overs.Clear();
            pane.ButtonPressed += _ => presses++;
            pane.ButtonReleased += (_, over) => { releases++; overs.Add(over); };
            rect.EmitSignal(Control.SignalName.GuiInput, Click(true));
            Require(presses == 1 && releases == 0, "the quantity button press arrives");
            pane._Notification(FocusOut);
            Require(releases == 1 && overs[0] == false, "the focus-out lets the quantity button go over nothing");
            pane._Notification(FocusOut);
            rect.EmitSignal(Control.SignalName.GuiInput, Click(false));
            Require(overs.All(over => !over), "nothing is held after the focus-out: a later release is never over the button (quantity)");

            // The views that keep a press in a state field and activate through events: the press goes, nothing is raised.
            static object? Held(Control view, string field) => view.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(view);
            static void Hold(Control view, string field)
            {
                var info = view.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
                var type = Nullable.GetUnderlyingType(info.FieldType) ?? info.FieldType;
                info.SetValue(view, Activator.CreateInstance(type));
            }
            var activity = 0;
            var save = new AreaSaveListArtView(); save.RowPressed += _ => activity++; save.ButtonPressed += _ => activity++; save.SoundRequested += _ => activity++;
            var menuView = new AreaMenuArtView(); menuView.ButtonPressed += _ => activity++; menuView.ArrowPressed += (_, _) => activity++; menuView.SoundRequested += _ => activity++;
            var map = new AreaWorldMapArtView(); map.TravelRequested += () => activity++; map.TownTravelRequested += () => activity++; map.CloseRequested += () => activity++; map.SoundRequested += _ => activity++;
            foreach (var (view, field, none) in new (Control, string, object?)[] { (save, "_pressed", null), (menuView, "_pressed", -1), (map, "_pressed", null) })
            {
                layer.AddChild(view);
                Hold(view, field);
                Require(!Equals(Held(view, field), none), $"{view.GetType().Name} holds the press before the focus-out");
                view._Notification(FocusOut);
                Require(Equals(Held(view, field), none), $"{view.GetType().Name} holds nothing after the focus-out");
                Require(activity == 0, $"{view.GetType().Name} activated nothing on the focus-out");
            }
            // The town map: a waypoint press disarms the town flag, and the focus-out that eats the release gives it back, as the release does (WM86).
            map._townArmed = false;
            map._Notification(FocusOut);
            Require(!map._townArmed, "no town map is open: the flag is left alone");
            map._town = (AreaTownMapShow)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(AreaTownMapShow));
            map._townArmed = false;
            map._Notification(FocusOut);
            Require(map._townArmed, "the focus-out re-arms the town flag as the release does");
            map._town = null;
            menuView.GetType().GetField("_arrowHeld", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(menuView, 1);
            menuView._Notification(FocusOut);
            Require((int)Held(menuView, "_arrowHeld")! == -1, "the menu holds no arrow after the focus-out");
            Require(activity == 0, "the menu activated nothing on the arrow's focus-out");

            // ARC-UI-4836: the other art views that keep a press in a state field; every event they raise is counted, and none fires.
            var more = 0;
            var schemes = new AreaCharacterSheetSchemesView(); schemes.SchemeChosen += _ => more++; schemes.SoundRequested += _ => more++;
            // The sheet's views with + and − keep their press in AreaHeldPress: AssertSheetHeldPressAsync (ARC-UI-5430).
            var maintain = new AreaMaintainBarView(); maintain.SlotPressed += _ => more++; maintain.SlotReleased += (_, _) => more++;
            var log = new AreaMessageLogView();
            var created = new AreaNewCharacterArtView(); created.ButtonPressed += _ => more++; created.NameClicked += () => more++; created.SoundRequested += _ => more++;
            var premade = new AreaPremadeBrowserArtView(); premade.ButtonPressed += _ => more++; premade.SoundRequested += _ => more++;
            var schematic = new AreaSchematicWindowView(); schematic.TabRequested += _ => more++; schematic.DisciplineRequested += _ => more++; schematic.PageRequested += _ => more++;
            schematic.AssembleRequested += () => more++; schematic.CloseRequested += () => more++; schematic.SoundRequested += _ => more++;
            var shop = new AreaShopArtView(); shop.ButtonPressed += _ => more++; shop.SoundRequested += _ => more++;
            var skills = new AreaSkillBarView(); skills.ButtonPressed += _ => more++; skills.ButtonReleased += (_, _) => more++;
            foreach (var (view, field, none) in new (Control, string, object?)[]
            {
                (schemes, "_pressedRow", -1), (maintain, "_held", null), (log, "_pressed", null),
                (created, "_pressed", null), (premade, "_pressed", null), (schematic, "_pressed", null), (shop, "_pressed", null), (skills, "_held", null),
            })
            {
                layer.AddChild(view);
                Hold(view, field);
                Require(!Equals(Held(view, field), none), $"{view.GetType().Name} holds the press before the focus-out");
                var made = Held(view, field) as Node;
                view._Notification(FocusOut);
                made?.Free();
                Require(Equals(Held(view, field), none), $"{view.GetType().Name} holds nothing after the focus-out");
                view._Notification(FocusOut);
                Require(more == 0, $"{view.GetType().Name} raised nothing on the focus-out");
            }
            // The fields that are not a nullable press: the scroll bar's pressed arrow and the new-character name button.
            var partField = typeof(AreaCharacterSheetSchemesView).GetField("_pressedPart", BindingFlags.Instance | BindingFlags.NonPublic)!;
            partField.SetValue(schemes, Enum.GetValues(partField.FieldType).Cast<object>().First(v => v.ToString() == "Up"));
            schemes._Notification(FocusOut);
            Require(partField.GetValue(schemes)!.ToString() == "None", "the schemes view lets the pressed arrow go");
            // A scroll-bar thumb drag alone (no arrow or row press) ends too.
            schemes._bar = new Arcanum.Presentation.AreaSheetScrollBar(0, 0, 10, 100, 0, 10, 1, 0, new Arcanum.Presentation.AreaScrollArrows(10, 10, 10, 10), (0, 0, 0, 0));
            schemes._bar.BeginDrag(15);
            Require(schemes._bar.Dragging, "the scroll thumb drag started");
            schemes._Notification(FocusOut);
            Require(!schemes._bar.Dragging, "the focus-out ends the thumb drag");
            schemes._bar = null;
            var nameField = typeof(AreaNewCharacterArtView).GetField("_pressedName", BindingFlags.Instance | BindingFlags.NonPublic)!;
            nameField.SetValue(created, true);
            created._Notification(FocusOut);
            Require(!(bool)nameField.GetValue(created)!, "the new-character view lets the name press go");
            Require(more == 0, "the arrow and name focus-outs raised nothing");

            // ARC-UI-4844: the next views that keep a press; every event they raise is counted, and none fires. Reflection sets the press into the state field.
            var third = 0;
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            static void SetField(object view, string field, object value) => view.GetType().GetField(field, Any)!.SetValue(view, value);
            static object? GetField(object view, string field) => view.GetType().GetField(field, Any)!.GetValue(view);
            var spellBar = new AreaSpellBarView(); spellBar.CollegePressed += _ => third++; spellBar.CollegeReleased += (_, _) => third++; spellBar.SpellPressed += _ => third++; spellBar.SpellReleased += (_, _) => third++;
            var noteEntry = new AreaMapNoteEntryView(); noteEntry.ButtonPressed += _ => third++; noteEntry.ButtonReleased += (_, _) => third++; noteEntry.MarkerPressed += _ => third++; noteEntry.MarkerReleased += (_, _) => third++;
            var dialogBox = new AreaDialogBoxView(); dialogBox.AnswerRequested += _ => third++;
            var combatHud = new AreaCombatHud(); combatHud.EndTurnPressed += () => third++; combatHud.EndTurnReleased += _ => third++;
            var logbook = new AreaLogbookArtView(); logbook.TabRequested += _ => third++; logbook.CloseRequested += () => third++; logbook.SoundRequested += _ => third++;
            var reading = new AreaReadingArtView(); reading.CloseRequested += () => third++; reading.PageRequested += _ => third++;
            var hotkeys = new AreaHotkeyBarView(); hotkeys.RecentPressed += _ => third++; hotkeys.RecentReleased += (_, _) => third++; hotkeys.SlotClicked += _ => third++; hotkeys.ItemReleased += _ => third++; hotkeys.DragReleased += (_, _) => third++;
            var grid = new AreaInventoryGridArea();
            grid.SoundRequested += _ => third++; grid.CycleRequested += _ => third++; grid.StatRequested += _ => third++; grid.ArrangeRequested += () => third++; grid.TakeAllRequested += () => third++; grid.DropRequested += _ => third++;
            foreach (var (view, field, held, none) in new (Control, string, object, object?)[]
            {
                (spellBar, "_held", (true, 0), null), (noteEntry, "_held", (true, 0), null), (dialogBox, "_pressed", 0, -1), (hotkeys, "_recentHeld", 0, null),
                (reading, "_pressedPage", 0, -2),
            })
            {
                if (view.GetParent() is null) layer.AddChild(view);
                SetField(view, field, held);
                Require(!Equals(GetField(view, field), none), $"{view.GetType().Name}.{field} holds the press before the focus-out");
                view._Notification(FocusOut);
                Require(Equals(GetField(view, field), none), $"{view.GetType().Name}.{field} holds nothing after the focus-out");
                view._Notification(FocusOut);
                Require(third == 0, $"{view.GetType().Name} raised nothing on the focus-out ({field})");
            }
            // ARC-UI-4289, ARC-UI-5614: the inventory window keeps every press in AreaHeldPress.
            layer.AddChild(grid);
            foreach (var held in new AreaInventoryGridArea.PressButton[] { new(new(Arcanum.World.AreaStatTarget.HeroWeapon, true), default), new(null, AreaWindowButton.Arrange), new(null, AreaWindowButton.CycleRight), new(null, AreaWindowButton.TakeAll) })
            {
                grid._press.Press(held, 0);
                Require(grid._press is { Down: true, Held: not null }, "the inventory window holds the press before the focus-out");
                grid._Notification(FocusOut);
                Require(grid._press is { Down: false, Held: null } && third == 0, "the inventory window holds no press after the focus-out and raised nothing");
            }
            SetField(hotkeys, "_leftOnSlot", 2);
            hotkeys._Notification(FocusOut);
            Require(GetField(hotkeys, "_leftOnSlot") is null, "the hotkey bar lets the slot press go");
            Require(third == 0, "the slot press focus-out raised nothing");
            // The logbook holds a tab press and a page press; the combat HUD's end-turn button holds a bool that its release reads.
            layer.AddChild(logbook); layer.AddChild(combatHud);
            SetField(logbook, "_pressedTab", 1);
            logbook._Notification(FocusOut);
            Require((int)GetField(logbook, "_pressedTab")! == -1 && (int)GetField(logbook, "_pressedPage")! == -2, "the logbook holds no tab press after the focus-out");
            SetField(logbook, "_pressedPage", 0);
            logbook._Notification(FocusOut);
            Require((int)GetField(logbook, "_pressedPage")! == -2, "the logbook holds no page press after the focus-out");
            combatHud._endTurnHeld = true;
            combatHud._Notification(FocusOut);
            Require(!combatHud._endTurnHeld, "the combat HUD holds no end-turn press after the focus-out");
            // A release after the focus-out acts on nothing: the held flag is gone, so the HUD's release raises no event.
            combatHud.EndTurnInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = new Vector2(1, 1) });
            Require(third == 0, "the focus-outs and a late release raised nothing (ARC-UI-4844 views)");
        }
        finally { layer.QueueFree(); }
    }
}
