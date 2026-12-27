using Arcanum.Simulation;

namespace Arcanum.World;

/// <summary>
/// ARC-UI-3623 (ledger IB1–IB6): whether the player has hidden the interface bar (the original's word 0x64C67C) and the window modes
/// and, ARC-UI-3741, the spells and skills pane keys that bring it back while they are open (0x551F20, 0x551F40 from the mode change 0x551A80; one remembered word, 0x64C6DC). Not saved,
/// as in the original: it lives as long as the program. The original lets F10 hide the bar only when started with <c>-fullscreen</c>
/// (0x5578D0); the viewer toggles in every run, in both rule modes (baseline choice of #3623). Technical fix in both rule modes: the
/// original keeps the remembered word set when F10 hid the bar inside a window mode, so a later window hid a bar the player had shown;
/// every leave that would hide the bar again forgets it here. Godot-free, one thread.
/// </summary>
public sealed class InterfaceBarVisibility
{
    private bool _hideAgain;

    /// <summary>True while the bar is not shown.</summary>
    public bool Hidden { get; private set; }

    /// <summary>F10 (0x5578E0): the hidden bar shows, the shown bar hides.</summary>
    [OriginalFunction(0x5578E0, OriginalFunctionScope.Partial)]
    public void Toggle() => Hidden = !Hidden;

    /// <summary>One leave or enter case of a mode change, in the stack's order.</summary>
    public void Step(InterfaceModeStep step)
    {
        if (!InterfaceModes.RestoresHiddenBar(step.Mode)) return;
        if (!step.Leave) ShowForWindow();
        else if (!InterfaceModes.LeaveKeepsRestoredBar(step.Mode, step.Other)) HideAfterWindow();
    }

    /// <summary>ARC-UI-3741 (ledger IB6): the M or K key opened (<paramref name="opened"/>) or closed its pane (0x54DBF0). An open shows
    /// a hidden bar, the same key's close hides it again, with the window modes' remembered word. A pane closed any other way (its
    /// button, the pointer, a window) calls nothing here.</summary>
    [OriginalFunction(0x54DBF0, OriginalFunctionScope.Partial)]
    public void PaneKey(bool opened)
    {
        if (opened) ShowForWindow();
        else HideAfterWindow();
    }

    /// <summary>The quantity question brings a bar hidden inside its window back (Steamwoven; ledger R6394-2); the window's close hides it again.</summary>
    public void QuantityAsked() => ShowForWindow();

    [OriginalFunction(0x551F20, OriginalFunctionScope.Full)]
    private void ShowForWindow()
    {
        if (!Hidden) return;
        Hidden = false;
        _hideAgain = true;
    }

    [OriginalFunction(0x551F40, OriginalFunctionScope.Partial)]
    private void HideAfterWindow()
    {
        if (_hideAgain) Hidden = true;
        _hideAgain = false;
    }
}
