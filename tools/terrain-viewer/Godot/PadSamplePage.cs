using Arcanum.Input;
using Arcanum.Presentation.Pad;

namespace Arcanum.TerrainViewer;

/// <summary>A page that belongs to no screen of the game: every kind of element once, for the smoke stage and the pictures of the canvas. It writes down what its buttons did.</summary>
internal sealed class PadSamplePage(PadLayer layer, IReadOnlyList<PadElement> elements) : IPadPage
{
    public List<string> Done { get; } = [];
    public PadLayer Layer { get; } = layer;
    public IReadOnlyList<PadElement> Elements() => elements;
    public bool Can(string action, string? focus) => action != "sell" || focus != "row 3";
    public void Do(string action, string? focus) => Done.Add(action + " " + focus);

    /// <summary>A list beside a text, over the whole screen.</summary>
    /// <param name="pictures">The things whose pictures stand before the rows; without any the list keeps no room for them.</param>
    public static PadSamplePage List(params IReadOnlyList<string> pictures)
    {
        (string Name, string Detail)[] rows = [("Boarding axe", "120"), ("Oilskin coat", "60"), ("Red tonic", "3 x 25"), ("Sealed letter", "he will not buy it"), ("Coil rifle", "320"), ("Clear spirits", "11"), ("Bitter root", "2 x 4")];
        string[] tabs = ["Inventory", "Character", "Spells", "Schematics", "Logbook", "Map"];
        return new(new("sample list", PadLayer.Row("use", "Use", ControllerButtons.A, "drop", "Drop"), PadLayer.Row("sort", "Sort", ControllerButtons.X), PadLayer.Row("sell", "Sell", ControllerButtons.Y)) { CoversWorld = true, StopsWorld = true, FirstFocus = "row 1" },
        [
            new("previous", PadElementKind.Label, new(96, 54, 60, 56), TextSize: 22) { Button = ControllerButtons.LB },
            .. tabs.Select((tab, i) => new PadElement("tab " + i, i == 0 ? PadElementKind.Title : PadElementKind.Label, new(200 + i * 250, 54, 240, 56), tab, i == 0 ? 34 : 24) { Centred = true }),
            new("next", PadElementKind.Label, new(1764, 54, 60, 56), TextSize: 22) { Button = ControllerButtons.RB },
            .. rows.Select((row, i) => new PadElement("row " + i, PadElementKind.Entry, new(112, 150 + i * 78, 840, 60), row.Name, 24, "rows") { Detail = row.Detail, Grey = i == 3, Picture = pictures.Count == 0 ? null : pictures.ElementAtOrDefault(i) ?? "" }),
            new("panel", PadElementKind.Panel, new(1000, 142, 824, 560)),
            new("name", PadElementKind.Title, new(1024, 162, 776, 50), "Oilskin coat", 34) { Detail = "Weight 120" },
            new("text", PadElementKind.Reading, new(1024, 236, 776, 340), "Keeps the rain out and the smell in. The left pocket was sewn shut by somebody who knew what was in it, and the lining has been turned twice.\nWorn over the armour it takes nothing from it.", 26),
            new("smallest", PadElementKind.Label, new(1024, 640, 776, 40), "The smallest text a page may have: 18 units.", 18),
            new("sum", PadElementKind.Label, new(112, 740, 840, 44), "Carried", 24) { Detail = "412 of 1500" },
        ]);
    }

    /// <summary>A question over what is open.</summary>
    public static PadSamplePage Question() => new(new("sample question", PadLayer.Row("answer", "Choose", ControllerButtons.A)) { StopsWorld = true, FirstFocus = "no" },
    [
        new("box", PadElementKind.Panel, new(530, 380, 860, 300)),
        new("title", PadElementKind.Title, new(560, 402, 800, 50), "Drop the coat?", 34) { Centred = true },
        new("why", PadElementKind.Reading, new(570, 470, 780, 80), "It will lie here for anybody to take, and the rain has not stopped yet.", 26) { Centred = true },
        new("yes", PadElementKind.Entry, new(560, 580, 392, 80), "Drop it", 26, "answers") { Centred = true },
        new("no", PadElementKind.Entry, new(968, 580, 392, 80), "Keep it", 26, "answers") { Centred = true },
    ]);

    /// <summary>A name with its button and an entry, over the world.</summary>
    public static PadSamplePage OverWorld() => new(new("sample target", PadLayer.Row("talk", "Talk", ControllerButtons.A, "menu", "Menu")) { StickMovesFocus = false },
    [
        new("target", PadElementKind.Label, new(760, 330, 300, 48), "Harbour master", 24) { Centred = true },
        new("verb", PadElementKind.Label, new(1068, 330, 150, 48), "Talk", 22) { Button = ControllerButtons.A },
        new("orders", PadElementKind.Entry, new(760, 400, 458, 56), "Orders", 24) { Button = ControllerButtons.DpadDown },
    ]);
}
