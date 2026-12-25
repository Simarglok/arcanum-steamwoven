using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-5686: an <see cref="Image"/> that is given to a texture and then let go. Use it as <c>using HeldImage image = ...</c>
/// wherever the image goes to <c>ImageTexture.CreateFromImage</c> or <c>ImageTexture.Update</c>; never dispose such an image directly.
/// With the separate rendering thread the engine's command queue holds the image until that thread has run the upload. Godot
/// 4.7.2 drops the wrapper's reference in <c>godotsharp_internal_refcounted_disposed</c> and then still reads the object, so a
/// <c>Dispose</c> while the queue holds it races the rendering thread's own release: the object is gone in between and the process
/// aborts ("mutex lock failed: Invalid argument") or its heap is damaged. With a count of one the wrapper's
/// release is the last: it takes the engine's delete branch, which reads nothing afterwards and first waits until the other thread has
/// left <c>RefCounted::unreference</c>, so a count read while that thread is still inside is safe too.</summary>
internal readonly struct HeldImage(Image value) : IDisposable
{
    private static readonly SoleOwnerRelease<Image> Owners = new(static image => image.GetReferenceCount() <= 1, static image => image.Dispose());

    public Image Value { get; } = value;

    public static implicit operator HeldImage(Image value) => new(value);
    public static implicit operator Image(HeldImage held) => held.Value;

    /// <summary>Lets the image go: now when only this wrapper holds it, else once the rendering thread has.</summary>
    public void Dispose() => Owners.Release(Value);

    /// <summary>Once a frame, main thread: lets go of the images the rendering thread has finished with.</summary>
    internal static int Drain() => Owners.Drain();

    /// <summary>At the end of the app: runs the queued uploads, so no image waits when the engine is torn down.</summary>
    internal static int Finish()
    {
        if (Owners.Pending > 0) RenderingServer.ForceSync();
        return Owners.Drain();
    }
}
