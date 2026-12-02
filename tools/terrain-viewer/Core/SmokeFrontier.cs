namespace Arcanum.TerrainViewer.Core;

/// <summary>
/// ARC-DEV-1900: the token of the `ARC-RENDER-007 frontier=` line. A viewer fault names itself by a leading `AREA_` code; many add
/// details after it (`AREA_WALL_FADE_NOT_OBSERVED unstable=7200 ...`). The whole message once had to be the code, so such a fault printed
/// only its exception type and the failure lost its name. Only the code is taken (the details stay with the smoke's fault line), so the
/// token never carries a path or other free text.
/// </summary>
public static class SmokeFrontier
{
    private const int MaxCode = 96;

    /// <summary>The message's leading `AREA_` code (ending the message or before a space or a colon), else <paramref name="typeName"/>.</summary>
    public static string Of(string message, string typeName)
    {
        if (!message.StartsWith("AREA_", StringComparison.Ordinal)) return typeName;
        var end = 0;
        while (end < message.Length && (char.IsAsciiLetterOrDigit(message[end]) || message[end] == '_')) end++;
        return end <= MaxCode && (end == message.Length || message[end] is ' ' or ':') ? message[..end] : typeName;
    }
}
