using System.Text.RegularExpressions;

namespace Arcanum.Presentation;

/// <summary>
/// ARC-WORLD-6380: what the log says of an exception that ended a scene's publication, in the player's build as well: its type, its message and the methods it came through. The type name alone hid which lookup had failed. The folders of
/// a path in the message are left out (a player's log goes into a bug report); the frames are methods only, never source files.
/// </summary>
public static partial class PublicationFault
{
    private const int MaxMessage = 400;

    public static string Describe(Exception error, int frames = 8)
    {
        ArgumentNullException.ThrowIfNull(error);
        var message = Folders().Replace(error.Message.ReplaceLineEndings(" "), "<path>/");
        if (message.Length > MaxMessage) message = message[..MaxMessage] + "...";
        var methods = new System.Diagnostics.StackTrace(error, false).GetFrames().Take(frames)
            .Select(frame => frame.GetMethod() is { } method ? $"{method.DeclaringType?.FullName}.{method.Name}" : "?");
        return $"{error.GetType().Name}: {message} | at {string.Join(" <- ", methods)}";
    }

    // An absolute path up to its last separator: /a/b/ or C:\a\b\. A folder's name may hold blanks, so all between the first separator and the last one before a quote or the end goes.
    [GeneratedRegex("""(?<![\w.])(?:[A-Za-z]:[\\/]|/|\\\\)(?:[^'"\r\n]*[\\/])?""")]
    private static partial Regex Folders();
}
