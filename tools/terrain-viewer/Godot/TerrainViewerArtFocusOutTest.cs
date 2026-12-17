using System.Reflection;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>ARC-UI-4794 (as ARC-UI-3690): a window that loses the focus during a press gets no release through <c>gui_input</c>, so each art view with its own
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
            var page = new AreaCharacterSheetPageView(); page.SkillPressed += (_, _) => activity++; page.TechPressed += (_, _) => activity++; page.SoundRequested += _ => activity++;
            var map = new AreaWorldMapArtView(); map.TravelRequested += () => activity++; map.TownTravelRequested += () => activity++; map.CloseRequested += () => activity++; map.SoundRequested += _ => activity++;
            foreach (var (view, field, none) in new (Control, string, object?)[] { (save, "_pressed", null), (menuView, "_pressed", -1), (page, "_pressed", null), (map, "_pressed", null) })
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
        }
        finally { layer.QueueFree(); }
    }
}
