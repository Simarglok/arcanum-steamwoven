using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-4495 (ledger IAT38): what a best-wield of the hero (<see cref="EquipBestResult"/>, the auto-switch and the monster body's item choice) leaves for the
/// host to show: the printed lines of the item scripts its moves ran as the message window posts any script's printed line, and their eye candy requests, both in
/// the order the moves ran them. The same two things a follower's rewield leaves.
/// </summary>
public sealed record AreaEquipBestShow(IReadOnlyList<AreaMessageEntry> Lines, IReadOnlyList<AreaScriptEyeCandy> EyeCandies)
{
    /// <summary>The lines and eye candy requests of <paramref name="result"/>.</summary>
    public static AreaEquipBestShow Of(EquipBestResult result) => new(
        AreaScriptMessages.Entries(result.Messages.Select(message => new AreaPrintedLine(message.Kind, message.Text))),
        [.. AreaScriptEyeCandy.Of(result.EyeCandies)]);
}
