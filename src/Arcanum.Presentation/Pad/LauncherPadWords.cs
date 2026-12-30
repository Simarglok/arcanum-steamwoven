using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>Where B leads on the launcher screen.</summary>
public enum LauncherStep { CloseSteam, FirstPage, ToCancel, ToQuit, None }

/// <summary>The gamepad on the launcher screen: where B leads, and the line that names the buttons. The launcher has no layers of the pad; its focus is the window's own.</summary>
public static class LauncherPadWords
{
    /// <summary>One step back; it never ends the program by itself.</summary>
    /// <param name="busy">An installation or a copy runs, which only its Cancel ends.</param>
    /// <param name="onLast">The focus is already on the button B would lead to.</param>
    public static LauncherStep Back(bool busy, bool steamOpen, int page, bool onLast) =>
        busy ? onLast ? LauncherStep.None : LauncherStep.ToCancel
        : page > 0 ? LauncherStep.FirstPage : steamOpen ? LauncherStep.CloseSteam : onLast ? LauncherStep.None : LauncherStep.ToQuit;

    /// <summary>The line of prompts.</summary>
    /// <param name="listOpen">A drop-down list is open.</param>
    public static string Line(GlyphFamily family, LauncherStep back, bool pages, bool listOpen)
    {
        string Sign(ControllerButtons button) => LauncherPadWords.Sign(family, button);
        if (listOpen) return $"{Sign(ControllerButtons.A)} Choose   {Sign(ControllerButtons.B)} Close";
        var line = $"{Sign(ControllerButtons.A)} Choose";
        if (back != LauncherStep.None) line += $"   {Sign(ControllerButtons.B)} " + back switch { LauncherStep.ToQuit => "To Quit", LauncherStep.ToCancel => "To Cancel", _ => "Back" };
        return pages ? line + $"   {Sign(ControllerButtons.LB)} {Sign(ControllerButtons.RB)} Pages" : line;
    }

    /// <summary>The line of prompts under the launcher's own list of folders.</summary>
    /// <param name="top">The places are shown, from which B closes the list.</param>
    public static string FolderLine(GlyphFamily family, bool top) =>
        $"{Sign(family, ControllerButtons.A)} Choose   {Sign(family, ControllerButtons.B)} {(top ? "Close" : "Up")}   {Sign(family, ControllerButtons.LB)} {Sign(family, ControllerButtons.RB)} Ten rows";

    /// <summary>The line of prompts under a question: A does what has the focus, B keeps everything as it is.</summary>
    public static string QuestionLine(GlyphFamily family, string does, string keep) => $"{Sign(family, ControllerButtons.A)} {does}   {Sign(family, ControllerButtons.B)} {keep}";

    private static string Sign(GlyphFamily family, ControllerButtons button) => PromptStrip.PadInputLabel(family, PadLayer.Row("sign", "", button));
}
