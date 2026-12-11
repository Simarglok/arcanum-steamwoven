using System.Runtime.CompilerServices;

namespace Arcanum.Scripting.Scr;

/// <summary>
/// ARC-SCRIPT-4475: the explicit stack budget of nested script runs. A nested run (a call script, or a triggered script a line's effect fires through a host) keeps its frames on the
/// thread's stack: measured, the interpreter costs about 2.1 KB (Release) to 2.7 KB (Debug) per call level and a host-nested level about 25-29 KB, of which the interpreter's
/// <c>Action</c> frame is nearly all (docs/scripting/scr-dispatcher-runtime.md, stack budget). The depth bounds (<see cref="ScrRunOptions.MaxCallDepth"/>, the nesting policy's depth) refuse a chain before
/// this on every stack the game and the tests run on, but they count levels, not bytes; this budget refuses the next level when the runtime says too little stack is left for it (about
/// 128 KB on a 64-bit process, a margin of several levels), so a thread with a small stack ends a deep chain with the same refusal as the depth bound and never overflows (the original counts no depth and is bounded only by its own stack, [dispatcher runtime](../../../docs/scripting/scr-dispatcher-runtime.md); where it would crash the project refuses).
/// </summary>
public static class ScrStackBudget
{
    /// <summary>Whether the calling thread has stack left for one more nested run.</summary>
    public static bool HasRoom => RuntimeHelpers.TryEnsureSufficientExecutionStack();
}
