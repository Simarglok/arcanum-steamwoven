using System.Diagnostics;
using System.Runtime.CompilerServices;
using Arcanum.Presentation;
using Arcanum.World;
using Arcanum.Data.Hd;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-089: the HD interface art switch of the viewer. The active pack and the HD interface setting (ARC-UI-095, saved with the
/// game settings; since ARC-UI-2174 the same one HD value that switches the visual profile and the relit look) decide whether the interface textures draw their HD redraws; <see cref="HdInterfaceTexture"/> keeps its Legacy size and Legacy
/// pixels for everything that reads them, so a window's layout, hit tests and sizes never change. Off, or without a pack entry for a frame,
/// every texture draws exactly the Legacy pixels it drew before.
/// </summary>
public static class InterfaceHd
{
    private static readonly List<WeakReference<HdInterfaceTexture>> Textures = [];
    private static int _pruneAt = 1024;
    // ARC-DEV-369: HD frames a worker resolved ahead of their first draw, per Legacy frame, until the texture takes them or a warm-up drops them.
    private static readonly ConditionalWeakTable<AreaInterfaceFrame, PreparedHd> Prepared = new();
    private static readonly Queue<WeakReference<HdInterfaceTexture>> WarmQueue = new();

    /// <summary>The result of resolving one frame ahead of time: <see cref="Image"/> is the finished HD image (premultiplied when asked, with mipmaps) or null
    /// when the pack has no usable redraw for the frame (the texture then draws Legacy without asking the pack again).</summary>
    internal sealed record PreparedHd(HdPack Pack, bool Premultiplied, Image? Image);

    /// <summary>True while a warm-up builds textures: the textures it creates that have a prepared HD frame are queued for <see cref="WarmSlice"/>.</summary>
    internal static bool CollectForWarm { get; set; }

    /// <summary>The active pack, or null (no pack found or none opened).</summary>
    public static HdPack? Pack { get; private set; }

    /// <summary>True while the HD interface setting is on.</summary>
    public static bool Enabled { get; private set; }

    /// <summary>Raised on the main thread after <see cref="Pack"/> or <see cref="Enabled"/> changed; nodes that draw by hand redraw.</summary>
    public static event Action? Changed;

    /// <summary>Sets the pack and the profile; textures repaint only when one of them changed.</summary>
    public static bool Configure(HdPack? pack, bool enabled)
    {
        if (ReferenceEquals(pack, Pack) && enabled == Enabled) return false;
        Pack = pack; Enabled = enabled;
        DropDirectFrames();
        HdOptimizedStore.Attach(pack, enabled);
        RefreshTextures();
        Changed?.Invoke();
        GD.Print($"ARC-UI-089 interface HD enabled={enabled} pack={(pack is null ? "none" : $"{pack.Id} {pack.Scale}x item-pictures={pack.ItemPictureCount}")}");
        return true;
    }

    private static void RefreshTextures()
    {
        lock (Textures)
        {
            for (var i = Textures.Count - 1; i >= 0; i--)
                if (Textures[i].TryGetTarget(out var texture)) texture.Refresh(); else Textures.RemoveAt(i);
        }
    }

    // ---- ARC-RENDER-3002: direct pack frames at a fractional device scale, area-resampled once per scale on a worker ----

    /// <summary>One direct frame resampled to a device scale: straight RGBA of <see cref="Width"/> × <see cref="Height"/> (the Legacy size times the scale, rounded per edge).
    /// <see cref="Pixels"/> is null while a worker resamples it (<see cref="Failed"/> when the redraw is not usable or the work threw: the frame then draws as before).</summary>
    internal sealed class DirectFrameEntry(HdPack pack, double scale)
    {
        private byte[]? _pixels;
        public HdPack Pack { get; } = pack;
        /// <summary>Device pixels per Legacy pixel the frame is resampled to (rounded to 1/1000).</summary>
        public double Scale { get; } = scale;
        public int Width { get; set; }
        public int Height { get; set; }
        public byte[]? Pixels { get => Volatile.Read(ref _pixels); set => Volatile.Write(ref _pixels, value); }
        public volatile bool Failed;
        /// <summary>ARC-RENDER-3045: set (before <see cref="Failed"/>) when the pack has no usable redraw for the frame: no scale is worth another worker.</summary>
        public volatile bool Unusable;
        /// <summary>ARC-RENDER-3095: a texture took the copy for a draw (main thread); a copy made ahead (<see cref="DirectFrameWarm"/>) counts against its budget until then.</summary>
        public bool Drawn;
        /// <summary>An item's picture (<see cref="ItemPictures"/>): small, wanted by the dozen at once, and named in the log when the pack's file is damaged.</summary>
        public bool ItemPicture;
        /// <summary>Above 0: the copy is this level of the mip chain of the pack's frame, the one a screen of <see cref="Scale"/> samples (<see cref="MipLevel"/>), not an area resample. (ARC-RENDER-5636)</summary>
        public int Level;
        /// <summary>The level was made from the greyed frame (<see cref="Greyed(Texture2D)"/>).</summary>
        public bool Grey;
    }

    // ARC-RENDER-3095: what the main thread still did for a direct frame whose copy was not ready: draws of the mip chain in its place, and decodes of the pack's frame to build that chain.
    private static long _directChainDraws, _directMainDecodes;

    /// <summary>Draws of a mip chain while the area copy the window's scale asks for was not ready, since the start.</summary>
    internal static long DirectChainDraws => _directChainDraws;

    /// <summary>Pack frames decoded on the main thread for textures that claim a device scale, since the start: the copy that scale asks for was not ready, or the scale (or the draw) needs the
    /// whole mip chain.</summary>
    internal static long DirectMainDecodes => _directMainDecodes;

    private static readonly bool DirectLog = System.Environment.GetEnvironmentVariable("ARC_HD_DIRECT_LOG") == "1";

    internal static void NoteChainDraw() => _directChainDraws++;

    internal static void NoteMainDecode(AreaInterfaceFrame frame)
    {
        _directMainDecodes++;
        if (DirectLog) GD.Print($"ARC-RENDER-3095 main-thread decode {UiSourceArtNames.Of(frame)} {frame.Width}x{frame.Height}");
    }

    /// <summary>ARC-RENDER-3095: forgets one copy (a worker that has not started drops it).</summary>
    internal static void DropDirect(AreaInterfaceFrame frame, DirectFrameEntry entry)
    {
        lock (DirectFrames) if (DirectFrames.TryGetValue(frame, out var entries)) entries.Remove(entry);
    }

    // ARC-RENDER-3002: direct frames wait on their own gate (two workers), so a grid of icons at a new scale never queues ahead of the window's other work.
    private static readonly SemaphoreSlim DirectGate = new(Math.Max(1, Math.Min(2, System.Environment.ProcessorCount / 4)));

    // Item pictures have a gate of their own, so a window's grid never waits behind its big backgrounds.
    private static readonly SemaphoreSlim ItemGate = new(Math.Clamp(System.Environment.ProcessorCount / 2, 1, 4));

    /// <summary>ARC-DEV-3297: takes every free place of the direct workers' gate, so a resample queued now stays pending until the result is disposed (a self-test; main
    /// thread, with nothing pending).</summary>
    internal static IDisposable HoldDirectWorkers() => new DirectWorkerHold(DirectGate);

    /// <summary>The same for the workers of the item pictures. (ARC-UI-6513)</summary>
    internal static IDisposable HoldItemWorkers() => new DirectWorkerHold(ItemGate);

    private sealed class DirectWorkerHold(SemaphoreSlim gate) : IDisposable
    {
        private int _taken = TakeAll(gate);

        public void Dispose() { if (Interlocked.Exchange(ref _taken, 0) is var held and > 0) gate.Release(held); }

        private static int TakeAll(SemaphoreSlim gate)
        {
            var taken = 0;
            while (gate.Wait(0)) taken++;
            return taken;
        }
    }

    // Up to DirectKeep scales per frame, least recently asked for first out (a frame shared by views at up to four different scales does not resample again on every draw).
    private const int DirectKeep = 4;
    private static readonly ConditionalWeakTable<AreaInterfaceFrame, List<DirectFrameEntry>> DirectFrames = new();
    private static int _directPending;
    private static long _directTicks;

    /// <summary>Direct frames still being resampled on a worker (a self-test waits for 0).</summary>
    public static int DirectPending => Volatile.Read(ref _directPending);

    private static long _directRequests;

    /// <summary>How many direct frames were asked for since the start (a smoke waits for it to stand still).</summary>
    internal static long DirectRequests => Interlocked.Read(ref _directRequests);

    /// <summary>Totals of the resampled direct frames kept now (how many, their bytes as straight RGBA) and the worker time spent since the pack or the HD setting last changed.</summary>
    public static (long Frames, long Bytes, double Milliseconds) DirectTotals
    {
        get
        {
            long frames = 0, bytes = 0;
            lock (DirectFrames)
                foreach (var pair in DirectFrames)
                    foreach (var entry in pair.Value)
                        if (entry.Pixels is { } pixels) { frames++; bytes += pixels.Length; }
            return (frames, bytes, Interlocked.Read(ref _directTicks) * 1000.0 / Stopwatch.Frequency);
        }
    }

    /// <summary>The scale (rounded to 1/1000) the copy of a direct frame of a pack of <paramref name="packScale"/> is made for at the real device scale <paramref name="device"/>,
    /// or null when it draws from its whole mip chain: a scale at or above the pack's, and a whole scale that divides the pack's by something else than a power of two (2 for a 6× pack).
    /// ARC-RENDER-3045: a whole scale (within 0.01) counts as exactly that scale: one level of the chain where there is one (<see cref="MipLevel"/>; 1 and 2 for a 4× pack), else an area resample (3 for a 4× pack).</summary>
    internal static double? DirectScale(double device, int packScale)
    {
        if (!double.IsFinite(device) || device <= 0 || packScale < 2) return null;
        var scale = Math.Round(device, 3);
        if (scale <= 0 || scale >= packScale - 0.001) return null;
        var whole = Math.Round(scale);
        if (Math.Abs(scale - whole) >= 0.01) return scale;
        return whole >= 1 && (packScale % (int)whole != 0 || MipLevel(whole, packScale) > 0) ? whole : null;
    }

    /// <summary>The level of the mip chain of a frame of a pack of <paramref name="packScale"/> that is exactly the frame at <paramref name="scale"/> (for a 4× pack 1 at scale 2 and 2 at scale 1), or 0 when
    /// none below the full size is. (ARC-RENDER-5636)</summary>
    internal static int MipLevel(double scale, int packScale)
    {
        if (scale < 1 || scale >= packScale || scale != Math.Floor(scale) || packScale % (int)scale != 0) return 0;
        var ratio = packScale / (int)scale;
        return System.Numerics.BitOperations.IsPow2(ratio) ? System.Numerics.BitOperations.Log2((uint)ratio) : 0;
    }

    /// <summary>ARC-RENDER-3106: the scale (rounded to 1/1000) a frame of an <see cref="HdInterfaceTexture.AreaFirst"/> texture is resampled to on a worker for the device scale <paramref name="device"/>:
    /// the device scale itself, at most the pack's (a whole scale that divides the pack's and a scale at or above it included: decoding the redraw is the worker's job, never the main thread's, for the
    /// thousands of tiles of a town); null for a bad number or a pack that is not a redraw at 2× or more.</summary>
    internal static double? DirectScaleFirst(double device, int packScale)
    {
        if (!double.IsFinite(device) || device <= 0 || packScale < 2) return null;
        var scale = Math.Round(device, 3);
        return scale <= 0 ? null : Math.Min(scale, packScale);
    }

    /// <summary>ARC-RENDER-3106: forgets the resampled copies and queued resamples of <paramref name="frame"/> (its texture is gone): a worker that has not started drops its entry.</summary>
    internal static void ForgetDirect(AreaInterfaceFrame frame)
    {
        lock (DirectFrames) if (DirectFrames.TryGetValue(frame, out var entries)) entries.Clear();
    }

    /// <summary>The entry of <paramref name="frame"/> for <paramref name="pack"/> at <paramref name="scale"/> (<see cref="DirectScale"/>): <c>Pixels</c> are set when ready, <c>Failed</c>
    /// when the pack has no usable redraw, neither while a worker resamples it (this call starts the worker the first time). With <paramref name="areaFirst"/> it is an area resample at every scale; else a
    /// scale with a level of the mip chain gets that level, made from the greyed frame with <paramref name="grey"/>. Main thread.</summary>
    internal static DirectFrameEntry DirectFor(AreaInterfaceFrame frame, HdSpriteQuery query, HdPack pack, double scale, bool itemPicture = false, bool areaFirst = false, bool grey = false)
    {
        // Half a frame of an even size has a level too, the one below that of scale 1.
        var level = areaFirst || itemPicture ? 0 : scale == 0.5 && frame.Width % 2 == 0 && frame.Height % 2 == 0 && MipLevel(1, pack.Scale) is > 0 and var one ? one + 1 : MipLevel(scale, pack.Scale);
        grey &= level > 0;
        lock (DirectFrames)
        {
            var entries = DirectFrames.GetOrCreateValue(frame);
            entries.RemoveAll(e => !ReferenceEquals(e.Pack, pack));
            // ARC-RENDER-3045: a pack with no usable redraw for the frame has none at any scale; the failed entry answers every scale (no worker per new scale).
            var unusable = entries.Find(e => e.Unusable);
            if (unusable is not null) return unusable;
            var known = entries.Find(e => e.Scale == scale && e.Level == level && e.Grey == grey);
            if (known is not null)
            {
                // Least recently used: the scale asked for last is the last to go.
                if (entries[^1] != known) { entries.Remove(known); entries.Add(known); }
                return known;
            }
            // An item's picture keeps its one finished copy past the bound: it stands in while the window goes through many sizes. (ARC-UI-6513)
            if (entries.Count >= DirectKeep) entries.RemoveAt(itemPicture && entries[0].Pixels is not null && entries.Count(e => e.Pixels is not null) == 1 ? 1 : 0);
            var entry = new DirectFrameEntry(pack, scale) { ItemPicture = itemPicture, Level = level, Grey = grey };
            entries.Add(entry);
            Interlocked.Increment(ref _directPending);
            Interlocked.Increment(ref _directRequests);
            ViewerEngineTeardown.Work.Track(Task.Run(() => ResampleDirectAsync(entries, entry, frame, query)));
            return entry;
        }
    }

    private static async Task ResampleDirectAsync(List<DirectFrameEntry> entries, DirectFrameEntry entry, AreaInterfaceFrame frame, HdSpriteQuery query)
    {
        // Queued frames hold no pool thread; one whose entry went meanwhile (another scale, pack or setting) is not resampled at all.
        var gate = entry.ItemPicture ? ItemGate : DirectGate;
        await gate.WaitAsync();
        try
        {
            // ARC-DEV-3304: an app that is leaving drops what is still queued.
            if (ViewerEngineTeardown.Work.Closing) { entry.Failed = true; return; }
            lock (DirectFrames) if (!entries.Contains(entry)) { entry.Failed = true; return; }
            var clock = Stopwatch.StartNew();
            var pack = entry.Pack;
            if (entry.Level > 0 && !entry.Grey && HdOptimizedStore.TryLevel(pack, query, frame.Rgba, entry.Level) is { } level)
            {
                Finish(level);
                return;
            }
            var hd = pack.ResolveSprite(query, frame.Rgba);
            if (hd is not { Status: HdFrameStatus.Hd, Rgba: { } rgba } || hd.Width != frame.Width * pack.Scale || hd.Height != frame.Height * pack.Scale)
            {
                bool first;
                lock (DirectFrames) first = !entries.Exists(e => e.Unusable);
                if (first && entry.ItemPicture && hd.Status == HdFrameStatus.Invalid) GD.Print($"ARC-UI-6180 {UiSourceArtNames.Of(frame)}: the HD pack's picture is not usable ({hd.Invalid}), the original's is drawn");
                entry.Unusable = true; entry.Failed = true; return;
            }
            var (width, height) = InterfaceResample.PixelSize(frame.Width, frame.Height, entry.Scale);
            Finish(entry.Level > 0 ? ChainLevel(rgba, hd.Width, hd.Height, entry.Level, entry.Grey) : InterfaceResample.ResampleStraight(rgba, hd.Width, hd.Height, width, height));

            void Finish(byte[] pixels)
            {
                var size = InterfaceResample.PixelSize(frame.Width, frame.Height, entry.Scale);
                lock (DirectFrames) if (!entries.Contains(entry)) { entry.Failed = true; return; }
                (entry.Width, entry.Height) = size; entry.Pixels = pixels;
                Interlocked.Add(ref _directTicks, clock.ElapsedTicks);
                if ((long)size.Width * size.Height > 200_000)
                    GD.Print($"ARC-RENDER-3002 direct frame {frame.Width * pack.Scale}x{frame.Height * pack.Scale} -> {size.Width}x{size.Height} resampled off the main thread in {clock.ElapsedMilliseconds} ms (scale {entry.Scale})");
            }
        }
        catch (Exception e)
        {
            // Any failure (an out-of-memory at a big scale included) draws the frame with the mip chain as before. A pack that rejects the frame (a Legacy hash mismatch)
            // rejects it at every scale: no worker per scale (ARC-RENDER-3045).
            if (e is ArgumentException and not ArgumentOutOfRangeException) entry.Unusable = true; // out of range: a copy under one pixel at this scale only
            entry.Failed = true;
            GD.PrintErr($"ARC-RENDER-3002 direct interface frame resample failed: {e.GetType().Name}");
        }
        finally
        {
            gate.Release();
            // ARC-DEV-3698: the refresh is queued before the count drops, so a waiter that reads 0 has it ahead of its next frame.
            if (!ViewerEngineTeardown.Work.Closing) Callable.From(() => FrameReady(frame)).CallDeferred();
            Interlocked.Decrement(ref _directPending);
        }
    }

    /// <summary>The bytes of the copies made for a frame's place on the device, over all textures.</summary>
    internal static long PlacedBytes
    {
        get { lock (Textures) return Textures.Sum(t => t.TryGetTarget(out var texture) ? texture.PlacedBytes : 0); }
    }

    /// <summary>Lets go the copies for a place that were made for an earlier size of the window and not drawn since.</summary>
    internal static void DropPlacedOfEarlierSizes()
    {
        lock (Textures) foreach (var known in Textures) if (known.TryGetTarget(out var texture)) texture.DropPlacedOfEarlierSizes();
    }

    /// <summary>Runs work on the direct frames' workers, counted in <see cref="DirectPending"/>; <paramref name="done"/> follows on the main thread.</summary>
    internal static void OnDirectWorker(Action work, Action done)
    {
        Interlocked.Increment(ref _directPending);
        Interlocked.Increment(ref _directRequests);
        ViewerEngineTeardown.Work.Track(Task.Run(async () =>
        {
            await DirectGate.WaitAsync();
            try { if (!ViewerEngineTeardown.Work.Closing) work(); }
            finally
            {
                DirectGate.Release();
                if (!ViewerEngineTeardown.Work.Closing) Callable.From(done).CallDeferred();
                Interlocked.Decrement(ref _directPending);
            }
        }));
    }

    // One level of the mip chain a draw builds of the frame (HdInterfaceTexture.Active): the same steps, so the same bytes.
    internal static byte[] ChainLevel(byte[] rgba, int width, int height, int level, bool grey)
    {
        using var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, rgba);
        if (grey) GreyImage(image);
        image.GenerateMipmaps();
        return HdOptimizedCache.Level(image.GetData(), width, height, level);
    }

    /// <summary>Raised on the main thread when a worker has finished with a frame.</summary>
    internal static event Action<AreaInterfaceFrame>? CopyMade;

    /// <summary>The biggest finished copy of a frame in its own colours, at whatever scale; null when there is none.</summary>
    internal static DirectFrameEntry? ReadyCopy(AreaInterfaceFrame frame, HdPack pack)
    {
        lock (DirectFrames)
            return DirectFrames.TryGetValue(frame, out var entries) ? entries.Where(e => ReferenceEquals(e.Pack, pack) && !e.Failed && !e.Grey && e.Pixels is not null).MaxBy(e => e.Scale) : null;
    }

    /// <summary>Lets go a frame's finished copies of other scales than <paramref name="scales"/>; false, and nothing goes, while there is none of these. (ARC-UI-6513)</summary>
    internal static bool KeepCopies(AreaInterfaceFrame frame, IReadOnlySet<double> scales)
    {
        lock (DirectFrames)
        {
            if (!DirectFrames.TryGetValue(frame, out var entries) || !entries.Exists(e => e.Pixels is not null && scales.Contains(e.Scale))) return false;
            entries.RemoveAll(e => e.Pixels is not null && !scales.Contains(e.Scale));
            return true;
        }
    }

    /// <summary>The bytes of a frame's finished copies.</summary>
    internal static long CopyBytes(AreaInterfaceFrame frame)
    {
        lock (DirectFrames) return DirectFrames.TryGetValue(frame, out var entries) ? entries.Sum(e => e.Pixels?.LongLength ?? 0) : 0;
    }

    // Main thread: the textures of the resampled frame (and its greyed copies) take it at their next draw.
    private static void FrameReady(AreaInterfaceFrame frame)
    {
        CopyMade?.Invoke(frame);
        // Index loop: a texture's changed handler may add textures (as RefreshTextures).
        lock (Textures)
            for (var i = 0; i < Textures.Count; i++)
                if (Textures[i].TryGetTarget(out var texture) && texture.IsFrame(frame)) texture.Refresh();
    }

    // A new pack or HD setting forgets every resampled frame (a worker still running notices and drops its result).
    private static void DropDirectFrames()
    {
        lock (DirectFrames)
        {
            foreach (var pair in DirectFrames) pair.Value.Clear();
            Interlocked.Exchange(ref _directTicks, 0);
        }
    }

    /// <summary>Straight-alpha RGBA with each colour turned to its luma (the weights of <see cref="GreyImage"/>), a copy.</summary>
    internal static byte[] GreyBytes(byte[] rgba)
    {
        var grey = new byte[rgba.Length];
        for (var i = 0; i < rgba.Length; i += 4)
        {
            var luma = (byte)Math.Clamp((int)MathF.Round(rgba[i] * .299f + rgba[i + 1] * .587f + rgba[i + 2] * .114f), 0, 255);
            grey[i] = grey[i + 1] = grey[i + 2] = luma; grey[i + 3] = rgba[i + 3];
        }
        return grey;
    }

    /// <summary>Asks every canvas item under <paramref name="node"/> to draw again (views that draw interface textures in their own
    /// <c>_Draw</c> do not listen to a texture's change); called once after <see cref="Configure"/> changed something.</summary>
    public static void RedrawAll(Node node)
    {
        if (node is CanvasItem item) item.QueueRedraw();
        foreach (var child in node.GetChildren()) RedrawAll(child);
    }

    /// <summary>The Legacy pixels of an interface texture as an image (a scripted texture has no <c>GetImage</c> of its own).</summary>
    public static Image? LegacyImage(Texture2D texture) => texture is HdInterfaceTexture hd ? hd.LegacyImage() : texture.GetImage();

    /// <summary>A grey copy that keeps the active HD source, pack changes, alpha and Legacy layout size.</summary>
    public static Texture2D Greyed(Texture2D texture)
    {
        if (texture is not HdInterfaceTexture hd)
        {
            var plain = ImageTexture.CreateFromImage(GreyImage(texture.GetImage()));
            if (PlainArtOf(texture) is { } name) plain.SetMeta(PlainArtMeta, name);
            return plain;
        }
        var grey = hd.Greyed();
        lock (Textures) Textures.Add(new(grey));
        return grey;
    }

    internal static Image GreyImage(Image image)
    {
        for (var y = 0; y < image.GetHeight(); y++)
        for (var x = 0; x < image.GetWidth(); x++)
        {
            var c = image.GetPixel(x, y);
            var grey = c.R * .299f + c.G * .587f + c.B * .114f;
            image.SetPixel(x, y, new Color(grey, grey, grey, c.A));
        }
        return image;
    }

    private static readonly StringName PlainArtMeta = "arc_plain_art";

    /// <summary>ARC-UI-4215: the name of a texture made from a frame with no HD question, or null.</summary>
    internal static string? PlainArtOf(Texture2D texture) => texture is ImageTexture image && image.HasMeta(PlainArtMeta) ? image.GetMeta(PlainArtMeta).AsString() : null;

    /// <summary>The texture of an interface frame on an ordinary straight-alpha canvas, retaining Legacy size.</summary>
    public static Texture2D Texture(AreaInterfaceFrame frame) => Texture(frame, false);

    /// <summary>Set <paramref name="premultipliedAlpha"/> on art-font canvases prepared by <see cref="AreaArtTextDraw.Prepare"/>.</summary>
    public static Texture2D Texture(AreaInterfaceFrame frame, bool premultipliedAlpha)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var legacy = ImageTexture.CreateFromImage(Image.CreateFromData(frame.Width, frame.Height, false, Image.Format.Rgba8, frame.Rgba));
        // ARC-UI-4215: a frame with no HD question (an item's picture) is Legacy for good; the source overlay knows it by this name.
        if (frame.Hd is null) { legacy.SetMeta(PlainArtMeta, UiSourceArtNames.Of(frame)); return legacy; }
        var texture = new HdInterfaceTexture(legacy, frame, premultipliedAlpha: premultipliedAlpha);
        lock (Textures)
        {
            if (Textures.Count >= _pruneAt)
            {
                Textures.RemoveAll(reference => !reference.TryGetTarget(out _));
                _pruneAt = Math.Max(1024, Textures.Count * 2);
            }
            Textures.Add(new(texture));
        }
        if (CollectForWarm && Enabled && Pack is { } pack && Prepared.TryGetValue(frame, out var prepared) && ReferenceEquals(prepared.Pack, pack))
            lock (WarmQueue) WarmQueue.Enqueue(new(texture));
        return texture;
    }

    /// <summary>ARC-DEV-369: resolves the HD redraws of <paramref name="frames"/> (pack file read, SHA-256 of the Legacy pixels, PNG decode, size and mask checks, then
    /// the image with premultiplication and mipmaps as <see cref="HdInterfaceTexture"/> would build it) so the first draw only uploads. Runs on any thread;
    /// a frame whose redraw is refused is remembered as refused. Does nothing without a pack, with the HD interface off, or for a frame that has no HD
    /// question. Returns the number of frames prepared (refusals included).</summary>
    internal static int Prepare(IEnumerable<(AreaInterfaceFrame Frame, bool Premultiplied)> frames, HdPack? pack, int parallelism)
    {
        if (pack is null) return 0;
        // One question per frame object: records with equal pixels and query are still separate frames that each own a texture.
        var seen = new HashSet<AreaInterfaceFrame>(ReferenceEqualityComparer.Instance);
        var work = frames.Where(entry => entry.Frame.Hd is not null && seen.Add(entry.Frame)).ToArray();
        var count = 0;
        Parallel.ForEach(work, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, parallelism) }, entry =>
        {
            var (frame, premultiplied) = entry;
            if (ViewerEngineTeardown.Work.Closing) return; // ARC-DEV-3304: the app is leaving, nothing will draw it
            if (Prepared.TryGetValue(frame, out var known) && ReferenceEquals(known.Pack, pack) && known.Premultiplied == premultiplied) return;
            Image? image = null;
            try
            {
                // ARC-DEV-376: a plain frame the optimized cache holds is already decoded with its mip chain.
                image = premultiplied ? null : HdOptimizedStore.TryBind(pack, frame.Hd!, frame.Rgba);
                if (image is null && pack.ResolveSprite(frame.Hd!, frame.Rgba) is { Status: HdFrameStatus.Hd, Rgba: { } rgba } result)
                {
                    image = Image.CreateFromData(result.Width, result.Height, false, Image.Format.Rgba8, rgba);
                    if (premultiplied) image.PremultiplyAlpha();
                    image.GenerateMipmaps();
                }
            }
            // A frame that cannot be prepared draws as it does without a warm-up: the first draw asks the pack itself.
            catch (Exception error) when (error is not OutOfMemoryException) { return; }
            Prepared.AddOrUpdate(frame, new PreparedHd(pack, premultiplied, image));
            Interlocked.Increment(ref count);
        });
        return count;
    }

    /// <summary>The prepared HD frame of <paramref name="frame"/> for <paramref name="pack"/> with this premultiplication, taken out of the table (the caller owns its
    /// image); null when none matches (a stale one is dropped).</summary>
    internal static PreparedHd? TakePrepared(AreaInterfaceFrame frame, HdPack pack, bool premultiplied)
    {
        if (!Prepared.TryGetValue(frame, out var found)) return null;
        Prepared.Remove(frame);
        if (ReferenceEquals(found.Pack, pack) && found.Premultiplied == premultiplied) return found;
        found.Image?.Dispose();
        return null;
    }

    /// <summary>Drops whatever prepared HD frames of <paramref name="frames"/> no texture took (a window opened before its warm-up got to it, or the pack changed).</summary>
    internal static void DropPrepared(IEnumerable<AreaInterfaceFrame> frames)
    {
        foreach (var frame in frames)
            if (Prepared.TryGetValue(frame, out var found)) { Prepared.Remove(frame); found.Image?.Dispose(); }
    }

    /// <summary>Creates the HD textures of queued, prepared frames until <paramref name="budgetMilliseconds"/> is spent (at least one), so the upload is spread over
    /// frames; returns how many are still queued.</summary>
    internal static int WarmSlice(double budgetMilliseconds)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            HdInterfaceTexture? texture = null;
            lock (WarmQueue)
            {
                while (WarmQueue.Count > 0 && texture is null)
                    if (!WarmQueue.Dequeue().TryGetTarget(out texture)) texture = null;
                if (texture is null) return 0;
            }
            texture.Warm();
            if (clock.Elapsed.TotalMilliseconds >= budgetMilliseconds) break;
        }
        lock (WarmQueue) return WarmQueue.Count;
    }

    /// <summary>Frames that currently draw their HD redraw (for the self-test and the status line).</summary>
    public static int ActiveCount()
    {
        lock (Textures) return Textures.Count(t => t.TryGetTarget(out var texture) && texture.IsHd);
    }
}

/// <summary>
/// A texture that reports its Legacy size and draws its HD redraw (<see cref="InterfaceHd.Pack"/>'s <c>interface</c> entry for the frame,
/// bound by <see cref="HdPack.ResolveSprite"/> against the Legacy pixels) when the HD profile is on. Source rectangles stay in Legacy texels
/// and are scaled by the pack's factor; tiling uses the Legacy texture. The HD image is decoded on first draw, once per pack, and dropped
/// when the switch goes off. Its RID is empty: only <c>Draw*</c> calls (a TextureRect, <c>DrawTextureRect</c>) can use it, not a NinePatch
/// or a polygon that takes the raw RID.
/// <para>ARC-UI-112: the HD image is drawn through its own <see cref="CanvasTexture"/> with trilinear mip sampling
/// (<see cref="CanvasItem.TextureFilterEnum.LinearWithMipmaps"/>; a canvas texture's filter overrides the canvas item's), so a 4× redraw shown
/// at a zoom below 4× (200 % of 800 × 600 is 2×) is filtered down instead of sampled nearest, whatever the parent node's filter. The Legacy
/// texture, the tile case and the bitmap fonts keep the parent's Nearest. The mip chain costs about a third more memory per decoded HD frame, and
/// a magnification above 4× would now be soft rather than nearest.</para>
/// <para>At a whole scale that is a level of the chain (1 and 2 of a 4× pack) a worker makes that one level the same way and it draws alone, byte for byte what the chain
/// showed; a texture drawn at half its size has a copy for that (<see cref="HalfSize"/>). (ARC-RENDER-5636, ARC-RENDER-3085)</para>
/// <para>At a fractional scale a resting frame of the strips and the item windows draws from a copy made for its place on the device (<see cref="Placed"/>). (ARC-RENDER-3085)</para>
/// <para>ARC-RENDER-3002: at a fractional device scale below the pack's (a view's claimed scale source) a plain frame is resampled once per
/// scale with the area filter on a worker (<see cref="InterfaceHd.DirectFor"/>) and drawn 1:1 from that copy; the mip chain it replaces is freed. Other whole scales, scales
/// from the pack's up, art-font canvases and textures with no claimed scale keep the trilinear draw.</para>
/// </summary>
public partial class HdInterfaceTexture : Texture2D
{
    private readonly ImageTexture _legacy = null!;
    private readonly AreaInterfaceFrame _frame = null!;
    private ImageTexture? _hd;
    private CanvasTexture? _hdCanvas;
    private HdPack? _hdFor;
    private bool _failed;
    private readonly bool _greyscale;
    private readonly bool _premultipliedAlpha;
    // ARC-RENDER-3002: the pack frame area-resampled to the device scale (straight RGBA, drawn 1:1) instead of the mip chain.
    private ImageTexture? _area;
    private CanvasTexture? _areaCanvas;
    private InterfaceHd.DirectFrameEntry? _areaFrom;
    private int _activeScale = 1;
    // ARC-UI-148: device pixels per Legacy pixel of what draws, for a region draw (a pack frame resampled to a fractional scale is not a whole multiple).
    private float _activeRatio = 1;
    /// <summary>ARC-UI-148: the device scale of the window this texture is drawn in (the window view that draws it claims it); null: the bars' whole scale.</summary>
    internal Func<float>? ScaleSource { get; set; }

    public HdInterfaceTexture() { }

    internal HdInterfaceTexture(ImageTexture legacy, AreaInterfaceFrame frame, bool greyscale = false, bool premultipliedAlpha = false) { _legacy = legacy; _frame = frame; _greyscale = greyscale; _premultipliedAlpha = premultipliedAlpha; }

    internal HdInterfaceTexture Greyed() => new(ImageTexture.CreateFromImage(InterfaceHd.GreyImage(_legacy.GetImage())), _frame, true, _premultipliedAlpha) { ScaleSource = ScaleSource };

    /// <summary>ARC-RENDER-3106: what a <c>DrawPolygon</c> takes as its texture: the canvas texture that draws now (HD redraw or area copy) or the Legacy texture. This texture's own RID is empty
    /// (only its <c>Draw*</c> calls work), so a polygon (the faded tile of a town map) draws this instead.</summary>
    internal Texture2D DrawSource() => Source();

    /// <summary>ARC-RENDER-3106: set on a texture of thousands (a town-map tile): while the area copy for its window's device scale is being resampled on a worker the Legacy pixels draw,
    /// and the mip chain (a PNG decode and mip generation on the main thread per tile) is not built. The copy is made at every device scale up to the pack's own
    /// (<see cref="InterfaceHd.DirectScaleFirst"/>); the mip chain draws only where a view claims no scale or the pack has no usable redraw.</summary>
    internal bool AreaFirst { get; set; }
    private bool _areaPending;
    private bool _released;

    /// <summary>Set on an item's picture (<see cref="ItemPictures"/>): only the copy a worker makes for its size is ever drawn, on a premultiplied canvas too, or the original's pixels; a copy of another
    /// size stands in until the right one is made.</summary>
    internal bool ItemPicture { get; set; }

    /// <summary>An item's picture: the way from the drawing control's units to device pixels, null when it is on no screen. Its copy is drawn on whole device pixels, so it is not filtered a second time.</summary>
    internal Func<Transform2D?>? DeviceSource { get; set; }

    /// <summary>Set for a draw at half the size its window claims: where that scale has a level of the mip chain of its own (1 and 2 of a 4× pack) the copy is made for the half of it, the picture the whole chain
    /// showed there; elsewhere the claimed scale's copy draws as before. (ARC-RENDER-3085)</summary>
    internal bool HalfSize { get; set; }

    /// <summary>True while a worker makes the copy the last draw asked for and nothing in HD draws yet.</summary>
    internal bool CopyPending => _areaPending;

    /// <summary>Lets the copy go; the next draw asks for it again.</summary>
    internal void DropCopy() { DropArea(); EmitChanged(); }

    /// <summary>ARC-RENDER-3106: the owner is done with this texture (a town-map tile of a town that is gone): it stops answering <see cref="Refresh"/>, frees the images it owns (the HD image, its
    /// area copy and the Legacy texture) at once, and its queued area copy is forgotten (a worker that has not started drops it). It is not drawn again.</summary>
    internal void Release()
    {
        _released = true;
        InterfaceHd.ForgetDirect(_frame);
        _hdCanvas = null; _areaCanvas = null; _hdFor = null; _areaFrom = null;
        var owned = new Resource?[] { _hd, _area, _legacy };
        _hd = null; _area = null;
        DropPlaced();
        foreach (var resource in owned) resource?.Dispose();
    }

    /// <summary>True when the next draw uses the HD redraw.</summary>
    public bool IsHd => Active() is not null;

    /// <summary>ARC-RENDER-3002: true when what draws is the pack frame area-resampled to the device scale (a self-test reads it).</summary>
    internal bool IsAreaResampled => Active() is { } active && ReferenceEquals(active, _areaCanvas);

    /// <summary>ARC-DEV-3297: the scale the uploaded area-resampled copy was made for (null while none is uploaded). While a new scale pends, the earlier scale's copy
    /// keeps drawing, so a self-test that waits for a scale compares this, not only <see cref="IsAreaResampled"/>.</summary>
    internal double? AreaScale => _areaCanvas is null ? null : _areaFrom?.Scale;

    /// <summary>ARC-RENDER-3002: the pixel size of the uploaded area-resampled copy (zero while none is uploaded; a self-test reads it).</summary>
    internal Vector2I AreaPixelSize => _area is { } image && _areaCanvas is not null ? new(image.GetWidth(), image.GetHeight()) : default;

    /// <summary>ARC-RENDER-3002: the uploaded area-resampled copy as straight RGBA bytes (null while none is uploaded; a self-test compares it).</summary>
    internal byte[]? AreaImageBytes() => _area?.GetImage()?.GetData();

    /// <summary>What a draw shows now, as an object that stays the same while the picture does: the pack's redraw, its copy for the window's scale or the art's own frame; null while a worker still makes the copy. (ARC-UI-5953)</summary>
    internal object? DrawnSource() => Active() is not { } active ? _areaPending ? null : _frame : ReferenceEquals(active, _areaCanvas) ? _areaFrom : _areaPending ? null : _hd;

    /// <summary>The straight RGBA pixels of what a draw shows now, with their size: the pack's redraw at the window's scale or the art's own frame; null while a worker still makes the copy for this scale (its arrival raises <c>Changed</c>). (ARC-UI-5953)</summary>
    internal (byte[] Rgba, int Width, int Height)? DrawnPixels()
    {
        var source = DrawnSource();
        if (ReferenceEquals(source, _frame)) return (_frame.Rgba, _frame.Width, _frame.Height);
        if (source is InterfaceHd.DirectFrameEntry from) return from.Pixels is { } copy ? (copy, from.Width, from.Height) : null;
        if (source is null || _hd?.GetImage() is not { } read) return null;
        using HeldImage image = read;
        if (image.Value.IsCompressed()) image.Value.Decompress();
        image.Value.ClearMipmaps();
        image.Value.Convert(Image.Format.Rgba8);
        return (image.Value.GetData(), image.Value.GetWidth(), image.Value.GetHeight());
    }

    /// <summary>ARC-UI-141: true when this texture (or a greyed copy of it) is made from <paramref name="frame"/>.</summary>
    internal bool IsFrame(AreaInterfaceFrame frame) => ReferenceEquals(_frame, frame);

    /// <summary>ARC-DEV-369: builds the HD texture now (the warm-up spreads these over frames) instead of at the first draw.</summary>
    internal void Warm() => Active();

    internal int HdScale => _activeScale;

    /// <summary>ARC-UI-2452: the Legacy frame behind the texture (its RGBA and art identity), null before it is bound.</summary>
    internal AreaInterfaceFrame? FrameForBoard => _frame;

    /// <summary>True when the HD image is premultiplied for an art-font (PremultAlpha) canvas.</summary>
    internal bool Premultiplied => _premultipliedAlpha;

    /// <summary>Legacy pixels as a new image (the texture is a script object, so <c>Texture2D.GetImage</c> has nothing to return).</summary>
    internal Image? LegacyImage() => _legacy?.GetImage();

    // The HD image is kept only while HD draws, so a switch back to Legacy frees what the windows decoded.
    internal void Refresh()
    {
        if (_released) return;
        if (!InterfaceHd.Enabled) { _hd = null; _hdCanvas = null; _hdFor = null; _failed = false; DropArea(); DropPlaced(); }
        EmitChanged();
    }

    // The canvas texture of the HD image (null while Legacy draws); built with the image, so the two are dropped together.
    private CanvasTexture? Active()
    {
        if (_released) return null;
        _activeScale = InterfaceHd.Pack?.Scale ?? 1;
        _activeRatio = _activeScale;
        if (!InterfaceHd.Enabled || InterfaceHd.Pack is not { } pack || _frame?.Hd is not { } query) return null;
        ForPack(pack);
        if (ItemPicture)
        {
            if (AreaCanvas(pack, query) is { } picture) return picture;
            _activeScale = 1; _activeRatio = 1;
            return null;
        }
        // ARC-RENDER-3002: a plain frame at a fractional device scale below the pack's draws from its area-resampled copy once a worker has it (the mip chain is freed then).
        if (!_premultipliedAlpha && AreaCanvas(pack, query) is { } area) return area;
        // ARC-RENDER-3106: a copy is being made for this window's scale and no earlier one draws: the Legacy pixels draw meanwhile (the copy's arrival refreshes the texture).
        if (AreaFirst && _areaPending && _hdCanvas is null) { _activeScale = 1; _activeRatio = 1; return null; }
        // The chain went when a copy for the frame's place came: another such copy stands in while one is made or the frame moves.
        if (_hdCanvas is null && !_failed && StandIn(pack) is { } other) return other;
        if (_hdCanvas is null && !_failed)
        {
            // ARC-DEV-369: a worker may have resolved this frame already; only the upload is left.
            if (!_greyscale && InterfaceHd.TakePrepared(_frame, pack, _premultipliedAlpha) is { } prepared)
            {
                if (prepared.Image is { } ready)
                {
                    using (HeldImage held = ready) _hd = ImageTexture.CreateFromImage(held);
                    _hdCanvas = new CanvasTexture { DiffuseTexture = _hd, TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps };
                }
                else _failed = true;
                return _hdCanvas;
            }
            // ARC-DEV-376: a plain frame comes ready-made (decoded, with its mip chain) from the optimized cache when the cache holds its PNG.
            var cached = !_greyscale && !_premultipliedAlpha ? HdOptimizedStore.TryBind(pack, query, _frame.Rgba) : null;
            if (cached is not null)
            {
                if (_areaPending || !_premultipliedAlpha && ScaleSource is not null) InterfaceHd.NoteMainDecode(_frame); // the cache's file is read and checked here, on the main thread
                using (HeldImage held = cached) _hd = ImageTexture.CreateFromImage(held);
                _hdCanvas = new CanvasTexture { DiffuseTexture = _hd, TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps };
                return _hdCanvas;
            }
            if (_areaPending || !_premultipliedAlpha && ScaleSource is not null) InterfaceHd.NoteMainDecode(_frame);
            var result = pack.ResolveSprite(query, _frame.Rgba);
            if (result.Status == HdFrameStatus.Hd && result.Rgba is { } rgba)
            {
                using HeldImage image = Image.CreateFromData(result.Width, result.Height, false, Image.Format.Rgba8, rgba);
                if (_greyscale) InterfaceHd.GreyImage(image);
                // Art-font canvases use PremultAlpha; straight RGB in transparent texels would add a square background.
                if (_premultipliedAlpha) image.Value.PremultiplyAlpha();
                image.Value.GenerateMipmaps();
                _hd = ImageTexture.CreateFromImage(image);
                _hdCanvas = new CanvasTexture { DiffuseTexture = _hd, TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps };
            }
            else _failed = true;
        }
        return _hdCanvas;
    }

    // Forgets what was made from another pack.
    private void ForPack(HdPack pack)
    {
        if (ReferenceEquals(_hdFor, pack)) return;
        _hdFor = pack; _hd = null; _hdCanvas = null; _failed = false; DropArea(); DropPlaced();
    }

    private void DropArea() { _area = null; _areaCanvas = null; _areaFrom = null; }

    // ARC-RENDER-3002: the area-resampled frame for the device scale this texture is drawn at (its scale source); null while the scale is whole
    // or at least the pack's, the pack has no usable redraw, or nothing is ready yet and no earlier scale draws (the mip chain draws then, as before).
    private CanvasTexture? AreaCanvas(HdPack pack, HdSpriteQuery query)
    {
        _areaPending = false;
        // Only a view that claims its device scale: a texture with no claim may be drawn at any scale, and a copy for the wrong one is blurrier than the mip chain.
        if (ScaleSource is not { } source || (AreaFirst ? InterfaceHd.DirectScaleFirst(source(), pack.Scale) : InterfaceHd.DirectScale(source(), pack.Scale)) is not { } scale) { DropArea(); return null; }
        var real = (double)source();
        if (HalfSize && !AreaFirst && InterfaceHd.MipLevel(scale, pack.Scale) > 0) (scale, real) = (scale / 2, real / 2);
        // Settled: the copy of this pack and scale is uploaded, so the draw takes no lock and no lookup.
        if (_areaCanvas is not null && _areaFrom is { } held && ReferenceEquals(held.Pack, pack) && held.Scale == scale && !held.Failed)
        {
            _activeRatio = (float)(_area?.GetWidth() ?? 1) / Math.Max(1, _frame.Width);
            _activeScale = Math.Max(1, (int)MathF.Round(_activeRatio));
            return _areaCanvas;
        }
        var entry = InterfaceHd.DirectFor(_frame, query, pack, scale, ItemPicture, AreaFirst, _greyscale);
        if (entry.Failed) { DropArea(); return null; }
        entry.Drawn = true;
        if (entry.Pixels is not { } pixels)
        {
            // Still resampling: an earlier scale's copy keeps drawing, stretched into the same Legacy rectangle, until the new one is ready.
            if (_areaCanvas is null)
            {
                if (!(ItemPicture || HalfSize) || InterfaceHd.ReadyCopy(_frame, pack) is not { } other) { _areaPending = true; return null; }
                Take(other, exact: false);
            }
        }
        else if (!ReferenceEquals(_areaFrom, entry) || _areaCanvas is null)
        {
            // One texel per device pixel (Nearest) only when the copy is exactly what the view shows; otherwise Linear on an almost 1:1 sample. A level of the mip chain is sampled as the chain was (Linear).
            Take(entry, entry.Level == 0 && Math.Abs(real - scale) < 0.001 && Math.Abs(_frame.Width * scale - entry.Width) < 0.001 && Math.Abs(_frame.Height * scale - entry.Height) < 0.001);
            _hd = null; _hdCanvas = null; _failed = false;
        }
        _activeRatio = (float)(_area?.GetWidth() ?? 1) / Math.Max(1, _frame.Width);
        _activeScale = Math.Max(1, (int)MathF.Round(_activeRatio));
        return _areaCanvas;
    }

    // Uploads a finished copy and draws from it.
    private void Take(InterfaceHd.DirectFrameEntry entry, bool exact)
    {
        using HeldImage image = Image.CreateFromData(entry.Width, entry.Height, false, Image.Format.Rgba8, _greyscale && !entry.Grey ? InterfaceHd.GreyBytes(entry.Pixels!) : entry.Pixels!);
        if (_premultipliedAlpha) image.Value.PremultiplyAlpha();
        _area = ImageTexture.CreateFromImage(image);
        _areaFrom = entry;
        _areaCanvas = new CanvasTexture { DiffuseTexture = _area, TextureFilter = exact ? CanvasItem.TextureFilterEnum.Nearest : CanvasItem.TextureFilterEnum.Linear };
    }

    private Texture2D Source() => Active() is { } hd ? hd : _legacy;

    // ARC-RENDER-3095: after Active(): the mip chain draws in place of a copy that is not ready.
    private void NoteDraw() { if (_areaPending && _hdCanvas is not null) InterfaceHd.NoteChainDraw(); }

    public override int _GetWidth() => _frame?.Width ?? 1;
    public override int _GetHeight() => _frame?.Height ?? 1;
    public override bool _HasAlpha() => true;
    public override bool _IsPixelOpaque(int x, int y) => _frame is not null && x >= 0 && y >= 0 && x < _frame.Width && y < _frame.Height && _frame.Rgba[(y * _frame.Width + x) * 4 + 3] > 0;

    public override void _Draw(Rid toCanvasItem, Vector2 pos, Color modulate, bool transpose)
    {
        if (Placed(toCanvasItem, new Rect2(pos, new Vector2(_frame.Width, _frame.Height)), new Rect2(0, 0, _frame.Width, _frame.Height), transpose) is { } placed) AddPlaced(toCanvasItem, placed, modulate);
        else if (!transpose && Active() is { } other && StandInPart(other, new Rect2(0, 0, _frame.Width, _frame.Height)) is { } pixels)
            RenderingServer.CanvasItemAddTextureRectRegion(toCanvasItem, new Rect2(pos, new Vector2(_frame.Width, _frame.Height)), Shown(toCanvasItem, other).GetRid(), pixels, modulate);
        else RenderingServer.CanvasItemAddTextureRect(toCanvasItem, new Rect2(pos, new Vector2(_frame.Width, _frame.Height)), Shown(toCanvasItem, Source()).GetRid(), false, modulate, transpose);
        NoteDraw();
        if (AreaSourceProbe.On) AreaSourceProbe.Art(toCanvasItem, new Rect2(pos, new Vector2(_frame.Width, _frame.Height)), _frame, Active() is not null, modulate);
    }

    public override void _DrawRect(Rid toCanvasItem, Rect2 rect, bool tile, Color modulate, bool transpose)
    {
        if (Placed(toCanvasItem, rect, new Rect2(0, 0, _frame.Width, _frame.Height), tile || transpose) is { } placed) AddPlaced(toCanvasItem, placed, modulate);
        else if (!tile && !transpose && Active() is { } hd && OnWholePixels(rect, new Rect2(0, 0, _frame.Width, _frame.Height)) is { } whole)
            RenderingServer.CanvasItemAddTextureRectRegion(toCanvasItem, whole.Rect, hd.GetRid(), whole.Source, modulate);
        else if (!tile && !transpose && Active() is { } other && StandInPart(other, new Rect2(0, 0, _frame.Width, _frame.Height)) is { } pixels)
            RenderingServer.CanvasItemAddTextureRectRegion(toCanvasItem, rect, Shown(toCanvasItem, other).GetRid(), pixels, modulate);
        else RenderingServer.CanvasItemAddTextureRect(toCanvasItem, rect, (tile ? _legacy : Shown(toCanvasItem, Source())).GetRid(), tile, modulate, transpose);
        if (!tile) NoteDraw();
        if (AreaSourceProbe.On) AreaSourceProbe.Art(toCanvasItem, rect, _frame, !tile && Active() is not null, modulate);
    }

    // The place on whole device pixels of the part of the picture (in the original's units) that goes to a rectangle, and the copy's pixels for it; null when the copy is not of the drawn size.
    private (Rect2 Rect, Rect2 Source)? OnWholePixels(Rect2 rect, Rect2 part)
    {
        if (!ItemPicture || _area is null || DeviceSource?.Invoke() is not { } device || device.X.Y != 0 || device.Y.X != 0 || device.X.X <= 0 || device.Y.Y <= 0) return null;
        var at = device * rect.Position;
        if (InterfaceResample.WholePixels(at.X, rect.Size.X * device.X.X, part.Position.X, part.Size.X, _frame.Width, _area.GetWidth()) is not { } x
            || InterfaceResample.WholePixels(at.Y, rect.Size.Y * device.Y.Y, part.Position.Y, part.Size.Y, _frame.Height, _area.GetHeight()) is not { } y) return null;
        var place = new Vector2((x.At - device.Origin.X) / device.X.X, (y.At - device.Origin.Y) / device.Y.Y);
        return (new(place, new Vector2(x.Count / device.X.X, y.Count / device.Y.Y)), new(x.From, y.From, x.Count, y.Count));
    }

    public override void _DrawRectRegion(Rid toCanvasItem, Rect2 rect, Rect2 srcRect, Color modulate, bool transpose, bool clipUv)
    {
        if (Placed(toCanvasItem, rect, srcRect, transpose) is { } placed)
        {
            AddPlaced(toCanvasItem, placed, modulate);
            if (AreaSourceProbe.On) AreaSourceProbe.Art(toCanvasItem, rect, _frame, true, modulate);
            return;
        }
        var hd = Active();
        NoteDraw();
        var source = hd is null ? srcRect : new Rect2(srcRect.Position * _activeRatio, srcRect.Size * _activeRatio);
        if (hd is not null && _area is { } copy && ReferenceEquals(hd, _areaCanvas))
        {
            var (x, width) = InterfaceResample.CopyPart(srcRect.Position.X, srcRect.Size.X, _frame.Width, copy.GetWidth());
            var (y, height) = InterfaceResample.CopyPart(srcRect.Position.Y, srcRect.Size.Y, _frame.Height, copy.GetHeight());
            source = new((float)x, (float)y, (float)width, (float)height);
        }
        if (StandInPart(hd, srcRect) is { } pixels) source = pixels;
        var drawn = rect;
        // The clip ends half a texel inside the part. In the 4× chain that is an eighth of a pixel and bound nothing; in one level it is the middle of the last pixel, which its rounding moves.
        var level = _areaFrom is { Level: > 0 } && ReferenceEquals(hd, _areaCanvas);
        if (hd is not null && !transpose && OnWholePixels(rect, srcRect) is { } whole) (drawn, source) = whole;
        RenderingServer.CanvasItemAddTextureRectRegion(toCanvasItem, drawn, Shown(toCanvasItem, hd is null ? _legacy : hd).GetRid(), source, modulate, transpose, clipUv && !level);
        if (AreaSourceProbe.On) AreaSourceProbe.Art(toCanvasItem, rect, _frame, hd is not null, modulate);
    }
}
