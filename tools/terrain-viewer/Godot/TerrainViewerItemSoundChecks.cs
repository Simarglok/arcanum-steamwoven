using Arcanum.Simulation.Sound;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The item sounds asked for since the last call, in order ("lift" the pickup sound, "drop" the drop sound), are exactly <paramref name="expected"/>; they count without a sound output too (ledger ARC-UI-6260).</summary>
    private void RequireItemSounds(string what, params string[] expected) => CompareItemSounds(what, false, expected);

    /// <summary>The same, over the player's data: each of them also names a sound that plays.</summary>
    private void RequireHeardItemSounds(string what, params string[] expected) => CompareItemSounds(what, true, expected);

    private void CompareItemSounds(string what, bool heard, string[] expected)
    {
        var mute = heard ? _itemSounds.Where(sound => sound.Id is null).Select(sound => sound.Item).ToArray() : [];
        var asked = _itemSounds.Select(sound => $"{(sound.Action == ItemSoundAction.Pickup ? "lift" : "drop")} {sound.Item}").ToArray();
        _itemSounds.Clear();
        if (mute.Length > 0) throw new InvalidOperationException($"ARC-UI-6260 item sounds, {what}: no sound id for {string.Join(", ", mute)}");
        if (!asked.SequenceEqual(expected)) throw new InvalidOperationException($"ARC-UI-6260 item sounds, {what}: [{string.Join(", ", asked)}], expected [{string.Join(", ", expected)}]");
    }
}
