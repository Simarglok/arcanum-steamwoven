using Arcanum.Simulation.Sound;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The item sounds asked for since the last call, in order ("lift" the pickup sound, "drop" the drop sound), are exactly <paramref name="expected"/>; they count without a sound output too (ledger ARC-UI-6260).</summary>
    private void RequireItemSounds(string what, params string[] expected)
    {
        var asked = _itemSounds.Select(sound => $"{(sound.Action == ItemSoundAction.Pickup ? "lift" : "drop")} {sound.Item}").ToArray();
        _itemSounds.Clear();
        if (!asked.SequenceEqual(expected)) throw new InvalidOperationException($"ARC-UI-6260 item sounds, {what}: [{string.Join(", ", asked)}], expected [{string.Join(", ", expected)}]");
    }
}
