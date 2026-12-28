using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-RENDER-3095: makes the area-resampled copies (<see cref="InterfaceHd.DirectFor"/>) of frames a window will draw at the current device scale before their first draw, on the same workers a
/// draw uses, so the draw finds the copy and neither the mip chain nor a decode of the pack's frame on the main thread is needed. The caller names the pack, the scale and the frames in the order they
/// matter; <see cref="Pump"/> (once a frame, main thread) starts the next few only when no copy is being made, so a frame that a draw asks for waits for one batch at most. The copies made ahead
/// and not drawn yet are bounded by <see cref="BudgetBytes"/>; a frame that would pass it is left to its first draw. Main thread only.
/// </summary>
internal static class DirectFrameWarm
{
    /// <summary>The most bytes (straight RGBA) of copies made ahead and not drawn yet: at 3.6 (a 3840 x 2160 window) room for the item windows, the world map's background and continent picture and the
    /// tiles around the hero; at 2.4 and below nearly everything fits.</summary>
    internal const long BudgetBytes = 160L << 20;
    /// <summary>The copies started together are at most this big in sum (or one frame, when it alone is bigger).</summary>
    private const long BatchBytes = 4L << 20;

    private static readonly Queue<AreaInterfaceFrame> Waiting = new();
    private static readonly HashSet<AreaInterfaceFrame> Known = new(ReferenceEqualityComparer.Instance);
    private static readonly List<(AreaInterfaceFrame Frame, InterfaceHd.DirectFrameEntry Entry)> Ahead = [];
    private static HdPack? _pack;
    private static double _scale;
    private static long _budget = BudgetBytes;

    /// <summary>Frames made ready ahead or found ready, and frames left out because of the budget, for the target now.</summary>
    internal static int Warmed { get; private set; }
    internal static int OverBudget => LeftOut.Count;

    private static readonly HashSet<AreaInterfaceFrame> LeftOut = new(ReferenceEqualityComparer.Instance);

    /// <summary>True when the frame was left out because of the budget.</summary>
    internal static bool IsLeftOut(AreaInterfaceFrame frame) => LeftOut.Contains(frame);

    /// <summary>The bytes of the copies made (or being made) ahead that no draw has taken, and the most they were since the process started.</summary>
    internal static long AheadBytes => Ahead.Where(held => Counts(held.Entry)).Sum(held => Bytes(held.Frame, held.Entry.Scale));
    internal static long PeakAheadBytes { get; private set; }

    /// <summary>True when every frame named for the target has its copy, was refused or was left out.</summary>
    internal static bool Idle => Waiting.Count == 0 && InterfaceHd.DirectPending == 0;

    private static bool Counts(InterfaceHd.DirectFrameEntry entry) => !entry.Drawn && !entry.Failed;

    private static long Bytes(AreaInterfaceFrame frame, double scale)
    {
        var (width, height) = InterfaceResample.PixelSize(frame.Width, frame.Height, scale);
        return 4L * width * height;
    }

    /// <summary>Starts over for another pack or scale (null: nothing is made ahead): the copies made ahead for the last target that nothing has drawn are dropped.</summary>
    internal static void Target(HdPack? pack, double? scale)
    {
        foreach (var (frame, entry) in Ahead) if (Counts(entry)) InterfaceHd.DropDirect(frame, entry);
        Ahead.Clear(); Waiting.Clear(); Known.Clear(); LeftOut.Clear();
        Warmed = 0;
        _pack = scale is null ? null : pack;
        _scale = scale ?? 0;
    }

    /// <summary>Adds frames to the end of the queue; a frame already named for this target or with no HD question is passed over.</summary>
    internal static void Add(IEnumerable<AreaInterfaceFrame> frames)
    {
        if (_pack is null) return;
        foreach (var frame in frames) if (frame.Hd is not null && Known.Add(frame)) Waiting.Enqueue(frame);
    }

    /// <summary>Takes frames back: those not drawn lose their copies and may be named again in another order.</summary>
    internal static void Remove(IReadOnlyCollection<AreaInterfaceFrame> frames)
    {
        var gone = new HashSet<AreaInterfaceFrame>(frames, ReferenceEqualityComparer.Instance);
        foreach (var (frame, entry) in Ahead) if (gone.Contains(frame) && Counts(entry)) InterfaceHd.DropDirect(frame, entry);
        Ahead.RemoveAll(held => gone.Contains(held.Frame));
        Known.ExceptWith(gone); LeftOut.ExceptWith(gone);
        var waiting = Waiting.Where(frame => !gone.Contains(frame)).ToArray();
        Waiting.Clear();
        foreach (var frame in waiting) Waiting.Enqueue(frame);
    }

    /// <summary>Starts the next batch when no copy is being made.</summary>
    internal static void Pump()
    {
        if (_pack is not { } pack || Waiting.Count == 0 || InterfaceHd.DirectPending > 0) return;
        Ahead.RemoveAll(held => !Counts(held.Entry));
        long ahead = AheadBytes + InterfaceHd.PlacedBytes, batch = 0;
        while (Waiting.TryPeek(out var frame))
        {
            var bytes = Bytes(frame, _scale);
            if (batch > 0 && batch + bytes > BatchBytes) break;
            Waiting.Dequeue();
            if (ahead + bytes > _budget) { LeftOut.Add(frame); continue; }
            var entry = InterfaceHd.DirectFor(frame, frame.Hd!, pack, _scale);
            Warmed++;
            if (!Counts(entry)) continue;
            Ahead.Add((frame, entry));
            ahead += bytes; batch += bytes;
        }
        PeakAheadBytes = Math.Max(PeakAheadBytes, AheadBytes);
    }

    /// <summary>Room within the budget for a copy a control on the screen wants for its place: it goes before the copies made ahead, the last named of which are left to their first draw. False when there is none.</summary>
    internal static bool MakeRoom(long bytes)
    {
        var placed = InterfaceHd.PlacedBytes + bytes;
        if (placed > _budget) return false;
        for (var i = Ahead.Count - 1; i >= 0 && placed + AheadBytes > _budget; i--)
        {
            var (frame, entry) = Ahead[i];
            if (!Counts(entry)) continue;
            InterfaceHd.DropDirect(frame, entry);
            LeftOut.Add(frame);
            Ahead.RemoveAt(i);
        }
        return true;
    }

    /// <summary>A self-test's smaller budget; null restores <see cref="BudgetBytes"/>.</summary>
    internal static void BudgetForSelfTest(long? bytes) => _budget = bytes ?? BudgetBytes;
}
