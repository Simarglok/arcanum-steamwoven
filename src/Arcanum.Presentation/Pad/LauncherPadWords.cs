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
        : steamOpen ? LauncherStep.CloseSteam : page > 0 ? LauncherStep.FirstPage : onLast ? LauncherStep.None : LauncherStep.ToQuit;

    /// <summary>The line of prompts.</summary>
    /// <param name="listOpen">A drop-down list is open.</param>
    /// <param name="systemWindow">The focused button opens a window of the system, which takes no pad.</param>
    /// <param name="found">Folders the launcher found by itself are offered.</param>
    public static string Line(GlyphFamily family, LauncherStep back, bool pages, bool listOpen, bool systemWindow, bool found)
    {
        string Sign(ControllerButtons button) => PromptStrip.PadInputLabel(family, PadLayer.Row("sign", "", button));
        if (listOpen) return $"{Sign(ControllerButtons.A)} Choose   {Sign(ControllerButtons.B)} Close";
        if (systemWindow)
            return $"{Sign(ControllerButtons.A)} opens a window of the system, which takes no gamepad: use the touch screen or a mouse there"
                   + (found ? ", or choose a folder found above." : ".");
        var line = $"{Sign(ControllerButtons.A)} Choose";
        if (back != LauncherStep.None) line += $"   {Sign(ControllerButtons.B)} " + back switch { LauncherStep.ToQuit => "To Quit", LauncherStep.ToCancel => "To Cancel", _ => "Back" };
        return pages ? line + $"   {Sign(ControllerButtons.LB)} {Sign(ControllerButtons.RB)} Pages" : line;
    }
}
