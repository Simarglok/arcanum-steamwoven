using System.Globalization;
using Arcanum.Input;
using Arcanum.Presentation.Hud;

namespace Arcanum.Presentation.Pad;

/// <summary>The quantity box of the game: what the pile is and the count shown.</summary>
/// <param name="Each">The price of one in a trade; null where nothing is paid.</param>
public sealed record PadAmount(string Name, QuantityBar Count, int? Each = null);

/// <summary>What the quantity box asks of the game and orders it.</summary>
public interface IPadAmountPort
{
    /// <summary>What the game asks the count of now; null when it asks nothing.</summary>
    PadAmount? Amount { get; }
    /// <summary>The question takes no press now: another has the turn.</summary>
    bool Locked { get; }
    void Press(QuantityAction action);
    void Accept();
    void Cancel();
}

/// <summary>
/// The quantity box: the game's own question how many of a pile go (<see cref="QuantityBar"/>), from none to all of it. Left and right count by one, up and down by ten.
/// It lies over the page that asked.
/// </summary>
public sealed class PadAmountPage(IPadAmountPort game) : IPadPage
{
    public const string Take = "take", All = "all";
    private const string Count = "count";
    private const int Ten = 10;
    private const double Width = 860, Height = 340, X = (PadPicture.Width - Width) / 2, Y = (PadPicture.Height - Height) / 2 - 40, StepWidth = 150, CountWidth = 300;

    public PadLayer Layer { get; } = new("amount", PadLayer.Row(Take, "Accept", ControllerButtons.A), PadLayer.Row(All, "All", ControllerButtons.Y), PadLayer.Row(PadLayer.Back, "Cancel", ControllerButtons.B))
    {
        StopsWorld = true, MenuActs = false,
    };

    /// <summary>The game asks for a count now.</summary>
    public bool Asked => game.Amount is not null;

    public IReadOnlyList<PadElement> Elements()
    {
        if (game.Amount is not { } asked) return [];
        const double middle = X + Width / 2, row = Y + 92;
        PadElement Step(string id, double left, double top, double width, double height, ControllerButtons button, string text) => new(id, PadElementKind.Label, new(left, top, width, height), text, TextSize: 24) { Button = button };
        return
        [
            new("box", PadElementKind.Panel, new(X, Y, Width, Height)),
            new("title", PadElementKind.Title, new(X + 30, Y + 22, Width - 60, 50), asked.Name, 34) { Centred = true },
            Step("one less", X + 40, row, StepWidth, 90, ControllerButtons.DpadLeft, "−1"),
            new(Count, PadElementKind.Entry, new(middle - CountWidth / 2, row, CountWidth, 90), asked.Count.Count.ToString(CultureInfo.InvariantCulture), 34) { Centred = true, Grey = game.Locked },
            Step("one more", X + Width - 40 - StepWidth, row, StepWidth, 90, ControllerButtons.DpadRight, "+1"),
            new("of", PadElementKind.Label, new(X + 30, row + 104, Width - 60, 40), string.Create(CultureInfo.InvariantCulture, $"of {asked.Count.Maximum}{(asked.Each is { } each ? $", {each} each: {(long)each * asked.Count.Count} coins" : string.Empty)}"), 26) { Centred = true },
            Step("ten less", middle - 40 - StepWidth, row + 158, StepWidth, 56, ControllerButtons.DpadDown, "−10"),
            Step("ten more", middle + 40, row + 158, StepWidth, 56, ControllerButtons.DpadUp, "+10"),
        ];
    }

    public bool Can(string action, string? focus) => game.Amount is { } asked && !game.Locked && (action != All || asked.Count.Count < asked.Count.Maximum);

    public void Do(string action, string? focus)
    {
        if (action == All) game.Press(QuantityAction.All); else game.Accept();
    }

    public bool Move(PadDirection direction, bool again)
    {
        if (game.Locked) return true;
        var by = direction is PadDirection.Up or PadDirection.Down ? Ten : 1;
        var step = direction is PadDirection.Up or PadDirection.Right ? QuantityAction.Up : QuantityAction.Down;
        for (; by > 0; by--) game.Press(step);
        return true;
    }

    public bool GoBack() { if (!game.Locked) game.Cancel(); return true; }
}
