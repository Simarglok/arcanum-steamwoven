namespace Arcanum.Scripting.Scr;

/// <summary>
/// ARC-SCRIPT-4093 (ledger IAT6, IAT10): the script engine is entered from one thread, the frame thread of the game. A run applies its effects to the live world as its lines run, so a
/// call from another thread would write the world while the frame reads it. The viewer binds its main thread once at start; every dispatcher entry (<see cref="ScrDispatcher"/>'s
/// object, tile, sector and call runs, which the AI host's heartbeats, the sector cache's new-sector pass, the tile and sector steps, the slide and dialog hosts all go through) asserts it.
/// With no thread bound (tools, tests that bind none) nothing is asserted.
/// </summary>
public static class ScrEngineThread
{
    private static int _bound;

    /// <summary>Binds the calling thread as the engine's frame thread; returns a scope that unbinds it.</summary>
    public static IDisposable BindCurrent()
    {
        var before = Volatile.Read(ref _bound);
        Volatile.Write(ref _bound, Environment.CurrentManagedThreadId);
        return new Scope(before);
    }

    /// <summary>Whether a frame thread is bound.</summary>
    public static bool IsBound => Volatile.Read(ref _bound) != 0;

    /// <summary>Throws when a thread is bound and the caller is another one.</summary>
    internal static void Assert(string entry)
    {
        var bound = Volatile.Read(ref _bound);
        if (bound != 0 && bound != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException($"The script engine ({entry}) is entered off the frame thread (bound {bound}, caller {Environment.CurrentManagedThreadId}).");
    }

    private sealed class Scope(int before) : IDisposable
    {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) Volatile.Write(ref _bound, before); }
    }
}
