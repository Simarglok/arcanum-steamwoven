using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// The game's own window of the schematics while an NPC builds in it: the tab of the page Character without points (<see cref="PadSchematicsTab"/>). The hero's sheets are that tab, so when the game opened the window for him, by a key or a script, the page leads there.
/// </summary>
/// <param name="builder">The name of the NPC who builds; null: the hero does.</param>
/// <param name="toTab">Shuts the window and opens the tab.</param>
/// <param name="leave">Shuts the window.</param>
public sealed class PadSchematicsPage(IPadSchematicsPort game, PadMeasure measure, Func<IPadLayers> layers, Func<PadLook> look, PadPageFrame frame, Func<string?> builder, Action toTab, Action leave) : IPadPage
{
    public static string Id { get; } = PadPages.Of(InterfaceMode.Schematic);

    private readonly PadSchematicsTab _tab = new(game, measure, () => look().Text, () => layers().Held(Id), id => layers().SetFocus(Id, id));

    public PadLayer Layer { get; } = new(Id, PadLayer.Row(PadCharacterPage.Enter, "To the sheets", ControllerButtons.A), PadLayer.Row(PadCharacterPage.Build, "Build it", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B)) { CoversWorld = true, StopsWorld = true };

    public IReadOnlyList<PadElement> Elements() =>
        [new("head", PadElementKind.Title, new(296, 54, 1328, 56), builder() is { } name ? $"{name} builds" : "Schematics", 34) { Centred = true }, .. _tab.Elements(null, PadCharacterLook.Panel)];

    public bool Can(string action, string? focus) => action switch { PadCharacterPage.Enter => PadSchematicsTab.Chooses(focus), PadCharacterPage.Build => _tab.Builds(focus), _ => true };

    public string Word(PromptEntry row, string? focus) { ArgumentNullException.ThrowIfNull(row); return row.Id == PadCharacterPage.Build && !_tab.CanBuild(focus) ? "Why not" : row.Text; }

    public void Do(string action, string? focus)
    {
        if (action == PadCharacterPage.Enter) _tab.Enter(Elements());
        else if (action == PadCharacterPage.Build) frame.Tell(_tab.Build(focus));
    }

    public bool Move(PadDirection direction, bool again)
    {
        if (_tab.Next(Elements(), direction, again) is { } to) layers().SetFocus(Id, to);
        return true;
    }

    public void Watch(PadFrame now, double seconds) { _tab.Watch(seconds); if (builder() is null) toTab(); }

    public bool GoBack() { leave(); return true; }
}
