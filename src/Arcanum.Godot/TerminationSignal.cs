using System.Runtime.InteropServices;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-DEV-3429: SIGTERM ends the game from its own main loop. Left to the .NET runtime, its signal thread calls exit()
/// while the engine still runs, the engine's static destructors race the loop and the process hangs (macOS package).
/// Quit sends no close request, so no quit question is asked and nothing is saved that the player did not ask for. The
/// exit code stays 128 + 15, so a run stopped by its queue never reads as passed. A relaunched process registers its own.
/// </summary>
internal static class TerminationSignal
{
    private const int ExitCode = 128 + 15;

    // Held for the whole process and never disposed: a second SIGTERM during shutdown must not reach exit() either.
    private static PosixSignalRegistration? _registration;

    public static void QuitOnSigterm(SceneTree tree)
    {
        if (OperatingSystem.IsWindows() || _registration is not null) return;
        _registration = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
        {
            context.Cancel = true;
            // A signal late in the shutdown: the tree is gone and the process is ending already.
            if (!GodotObject.IsInstanceValid(tree)) return;
            // The handler runs on a .NET thread: only a deferred call may reach the engine from it.
            Callable.From(() =>
            {
                if (!GodotObject.IsInstanceValid(tree)) return;
                OS.SetRestartOnExit(false); // a pending restart (render thread) must not start a new game after a stop
                tree.Quit(ExitCode);
            }).CallDeferred();
        });
    }
}
