using Arcanum.Input;

namespace Arcanum.Presentation.Launcher;

/// <summary>A prompt: the signs of the buttons or keys, and what they do now.</summary>
public sealed record LauncherPrompt(IReadOnlyList<string> Signs, string Text);

/// <summary>The prompts at the bottom: what A does now, where B leads, and the pages, for the device in hand only. One that does nothing is left out; with a mouse or a finger there are none. (ARC-UI-6743)</summary>
public static class LauncherPrompts
{
    public static IReadOnlyList<LauncherPrompt> Of(LauncherPageView page, LauncherState state, LauncherWay way, LauncherFocus focus, LauncherQuestion? question = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(way);
        if (Signs(state) is not { } signs) return [];
        var prompts = new List<LauncherPrompt>();
        if (Does(page, state, focus, question) is { Length: > 0 } does) prompts.Add(new([signs.Accept], does));
        if (way.Back(state, focus, question) is { Text.Length: > 0 } back) prompts.Add(new([signs.Back], back.Text));
        if (question is null && LauncherModel.Work(state) is null)
        {
            string[] turns = [.. new[] { (By: -1, Sign: signs.Before), (By: 1, Sign: signs.After) }.Where(turn => way.Turns(turn.By)).Select(turn => turn.Sign)];
            if (turns.Length > 0) prompts.Add(new(turns, way.Page == LauncherPage.Folders ? "Ten rows" : "Pages"));
        }
        return prompts;
    }

    /// <summary>What stands at the two ends of the row of pages; null with a mouse or a finger, and while an installation has the screen. In the list of folders the buttons go ten rows, so neither leads to a page.</summary>
    public static LauncherSides? Sides(LauncherState state, LauncherWay way)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(way);
        if (Signs(state) is not { } signs || LauncherModel.Work(state) is not null) return null;
        var pages = way.Page != LauncherPage.Folders;
        return new(signs.Before, pages && way.Turns(-1), signs.After, pages && way.Turns(1));
    }

    private static (string Accept, string Back, string Before, string After)? Signs(LauncherState state)
    {
        string Sign(ControllerButtons button) => ControllerGlyphs.Label(state.Pad, button);
        return state.Hand switch
        {
            LauncherHand.Pad => (Sign(ControllerButtons.A), Sign(ControllerButtons.B), Sign(ControllerButtons.LB), Sign(ControllerButtons.RB)),
            LauncherHand.Keys => ("Enter", "Esc", "Q", "E"),
            _ => null,
        };
    }

    /// <summary>What A does with the thing in focus; empty when it does nothing.</summary>
    public static string Does(LauncherPageView page, LauncherState state, LauncherFocus focus, LauncherQuestion? question = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(state);
        if (question is not null) return focus.Spot == LauncherSpot.Do ? question.Do : question.Keep;
        var line = page.Line(focus.Line);
        return focus.Spot switch
        {
            LauncherSpot.Play => LauncherModel.Work(state) is { } under ? under.PlayStays && state.Screen.CanPlay ? "Play" : "" : page.CanPlay ? "Play" : "",
            LauncherSpot.Quit => "Quit",
            LauncherSpot.Cancel => LauncherModel.Work(state) is { CanStop: true } ? "Cancel" : "",
            LauncherSpot.Tab => (LauncherPage)focus.At == page.Page ? "" : "Open",
            LauncherSpot.Sentence => Plain(page.Sentences.ElementAtOrDefault(focus.At)?.Action?.Text),
            _ when line is null or { Refused.Length: > 0 } => "",
            LauncherSpot.Choice => line.Choices.ElementAtOrDefault(focus.At) is { Refused.Length: 0 } choice ? choice.Asks ? "Open" : focus.At == line.Chosen && !line.StandsIn ? "" : "Choose" : "",
            LauncherSpot.Action => Plain(line.Actions.ElementAtOrDefault(focus.At)?.Text),
            LauncherSpot.Line => line.Choices.Count > 0 ? "Choices" : line.Opens is not null ? "Open" : line.Actions.Count == 1 ? Plain(line.Actions[0].Text) : line.Actions.Count > 1 ? "Choices" : "",
            _ => "",
        };
    }

    private static string Plain(string? text) => text?.Replace("…", "", StringComparison.Ordinal) ?? "";
}
