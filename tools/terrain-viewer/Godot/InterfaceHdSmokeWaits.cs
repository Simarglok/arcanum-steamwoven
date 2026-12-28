namespace Arcanum.TerrainViewer;

internal static class InterfaceHdSmokeWaits
{
    /// <summary>ARC-DEV-3698: waits until the drawn direct frames are those of the scales claimed now: no resample pends, and the frames a control needs to come to rest (<see cref="HdFramePlaces.RestFrames"/>) start no new one. One
    /// read of <see cref="InterfaceHd.DirectPending"/> is not enough: a draw after it may ask for a new scale, whose earlier copy keeps drawing meanwhile. The resample runs on a
    /// worker, so the wait gives up by the clock (<c>SmokeWaiting</c>, #3671; main thread; the native smoke and a self-test).</summary>
    internal static async Task WaitDirectDrawnAsync(Func<int, Task> frames)
    {
        for (long until = 0; ViewerToolsApp.SmokeWaiting(ref until);)
        {
            while (InterfaceHd.DirectPending > 0 && ViewerToolsApp.SmokeWaiting(ref until)) await frames(1);
            var asked = InterfaceHd.DirectRequests;
            await frames(HdFramePlaces.RestFrames + 3);
            if (InterfaceHd.DirectPending == 0 && InterfaceHd.DirectRequests == asked) return;
        }
    }
}
