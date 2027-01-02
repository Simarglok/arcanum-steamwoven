using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>The hours while they pass, over the page of the rest: the clock runs, health and fatigue follow, and only B acts. <see cref="PadRestPage"/> lays it there for as long as the game rests.</summary>
public sealed class PadRestPassing(PadRestPage page) : IPadPage
{
    public const string Id = "rest passing";
    private const double X = 960, Y = 420, Radius = 250, BarsY = 716, BarsWidth = 600;

    /// <summary>The time goes on under it: the rest is the passing of time.</summary>
    public PadLayer Layer { get; } = new(Id, PadLayer.Row(PadLayer.Back, "Stop", ControllerButtons.B));

    /// <summary>Its places hold the largest text.</summary>
    public bool FitsText => true;

    public IReadOnlyList<PadElement> Elements()
    {
        if (page.Passing is not var (rest, done, left)) return [];
        var says = left is { } more ? $"{done} of {PadRestPage.Hours(done + more)}" : PadRestPage.Hours(done);
        var dial = new PadDial(PadRestPage.HourOf(rest.GameMs) + rest.Coming, Math.Max(0, (left ?? 0) - rest.Coming));
        return
        [
            // As dark as the prototype: its own .84 over the veil of a layer. Over the strips above and below a page of 16:10 too.
            new("dark", PadElementKind.Block, new(0, -60, PadPicture.Width, PadPicture.Height + 120)) { Colour = new(0, 0, 0, 240) },
            .. PadRestClock.Elements(X, Y, Radius, dial, PadRestPage.Time(rest, 0), says), .. PadRestPage.Bars(rest.Life, X - BarsWidth / 2, BarsY, BarsWidth),
        ];
    }

    public bool Can(string action, string? focus) => action == PadLayer.Back;
    public void Do(string action, string? focus) { }
    public void Watch(PadFrame frame, double seconds) => page.Watch(frame, seconds);
    public bool GoBack() => page.GoBack();
}
