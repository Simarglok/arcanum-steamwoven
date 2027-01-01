using System.Runtime.CompilerServices;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// True while a smoke wait on real time or on a background read may go on: such a wait is bounded by the clock, never by a count of frames
    /// (#3464, #3466), because native smokes run uncapped and a count of frames then runs out before the time it waits for has passed. The first
    /// call with <paramref name="giveUpAt"/> 0 starts the bound; the bound only ends a wait that will not end, and the caller's check after the
    /// loop then fails the stage. A wait that must stay a count of frames (the synthetic world clock steps once per iteration, or the loop counts
    /// attempts) says so in a <c>// frames:</c> comment on the line above; tools/local_dev/test_smoke_waits.py fails any other counted wait
    /// (#3671). A wait its bound of 5 s or more ended (a shorter one may be a pause on purpose) prints <c>ARC-DEV-7091 wait ran out FILE:LINE after N ms</c>, which the smoke's summary repeats: two waits whose caller checked
    /// nothing after them took 60 seconds each of every full set, and nothing said so.
    /// </summary>
    internal static bool SmokeWaiting(ref long giveUpAt, long boundMs = 60_000, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var now = (long)Time.GetTicksMsec();
        if (giveUpAt == 0) giveUpAt = now + boundMs;
        if (now < giveUpAt) return true;
        if (boundMs >= 5_000) GD.Print($"ARC-DEV-7091 wait ran out {System.IO.Path.GetFileName(file)}:{line} after {boundMs} ms");
        return false;
    }

    /// <summary>
    /// Runs a stage whose frames are drawn and never presented, as the synthetic self-test's (ARC-DEV-3803): each presented frame of a smoke's window takes at least about 8.3 ms on the Metal renderer, whatever the
    /// vsync mode, and a stage that lets thousands of frames pass reads the viewport, never the screen (ARC-DEV-7091). Not for a stage that measures frame times.
    /// </summary>
    private async Task UnpresentedAsync(Func<Task> stage)
    {
        var keeper = System.Environment.GetEnvironmentVariable(HiddenWindowDrawKeeper.PresentVariable) == "1" ? null : GetNodeOrNull<HiddenWindowDrawKeeper>(HiddenWindowDrawKeeper.NodeName);
        keeper?.StopPresenting();
        try { await stage(); }
        finally { keeper?.StartPresenting(); }
    }

    /// <summary>
    /// Waits until <paramref name="needed"/> voices of the sound output are free; a check that counts started sounds calls it before what it asks for. The smokes open windows, post messages and
    /// drop items faster than a player can, so their one-shots can hold every voice and the next sound is refused (<see cref="ViewerAudioStatus.VoiceLimit"/>). The wait only ends early by its bound: voices that never end
    /// still fail the caller's check, which names them with <see cref="BusyVoices"/> (ARC-DEV-6119, ARC-DEV-6308). False when the bound ended it: a check that waits before every step of a loop then waits no more (ARC-DEV-6590).
    /// </summary>
    private async Task<bool> FreeVoicesAsync(int needed = 1)
    {
        bool Busy() => _audio is { } audio && ViewerAudioBackend.MaxVoices - audio.ActiveVoices < needed;
        for (long until = 0; Busy() && SmokeWaiting(ref until, 10_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        return !Busy();
    }

    /// <summary>The voices of the sound output busy now, grouped by bus and length: how many, whether they loop and how far they have played.</summary>
    private string BusyVoices()
    {
        var players = GetTree().Root.Descendants<AudioStreamPlayer>().Where(player => player.Stream is not null).ToArray();
        return $"; {_audio?.ActiveVoices} of {ViewerAudioBackend.MaxVoices} voices busy: " + string.Join("; ", players
            .GroupBy(player => $"{player.Bus} {player.Stream.GetLength():0.00} s{(player.Stream is AudioStreamWav { LoopMode: not AudioStreamWav.LoopModeEnum.Disabled } or AudioStreamMP3 { Loop: true } ? " loop" : "")}")
            .Select(group => $"{group.Count()} x {group.Key} at {string.Join(", ", group.Select(player => player.GetPlaybackPosition().ToString("0.00")))}"));
    }
}
