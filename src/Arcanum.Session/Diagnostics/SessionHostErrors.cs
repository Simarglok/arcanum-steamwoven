using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Arcanum.Session;

/// <summary>An error of a host the session caught and went on from: the hook that threw, the session's member that called it, the error, and the first method of this program on its way up (or the first method at all).</summary>
public sealed record SessionHostError(string Hook, string Caller, Exception Error, string At)
{
    /// <summary>The line of a log, which the log watchdog's rule <c>swallowed-host-error</c> reads: one line whatever the message holds.</summary>
    public string LogLine => $"ARC-DEV-5903 host-error hook={Hook} in={Caller} error={Error.GetType().Name} at={At} message={Error.Message.ReplaceLineEndings(" ")}";
}

/// <summary>
/// The one place where the session gives up an error of its host (a script, a sink or a notice the host attached): the session goes on with the
/// answer its caller names, and the error is told to <see cref="Report"/>, so a plain bug in a host does not look like a script that did nothing.
/// Used as the filter of the catch, <c>catch (Exception error) when (SessionHostErrors.Caught(error, nameof(Hook))) { the answer }</c>, so no
/// catch can take the error and forget to tell it. SessionHostErrorTests fails for a wide catch of the session written another way.
/// </summary>
public static class SessionHostErrors
{
    /// <summary>
    /// What to do with a caught error; null tells nobody. One for the process, set by the client at its start: the errors are not state and change no answer.
    /// It is called in the middle of the session's work and must not call the session. What it throws is dropped.
    /// </summary>
    public static Action<SessionHostError>? Report { get; set; }

    /// <summary>True, told to <see cref="Report"/>, for the kinds of error a host's refusal or plain bug raises; false for any other, which goes on up untold.</summary>
    internal static bool Caught(Exception error, string hook, [CallerMemberName] string caller = "") =>
        error is InvalidOperationException or ArgumentException or OverflowException && Tell(error, hook, caller);

    /// <summary>True, told to <see cref="Report"/>, for every error: for a notice after a commit, whose tail must run whatever the host throws.</summary>
    internal static bool CaughtAny(Exception error, string hook, [CallerMemberName] string caller = "") => Tell(error, hook, caller);

    private static bool Tell(Exception error, string hook, string caller)
    {
        if (Report is not { } report) return true;
        // A filter that throws counts as false and would let the host's error out: nothing leaves this method.
        try { report(new(hook, caller, error, ThrownAt(error))); }
        catch (Exception) { }
        return true;
    }

    private static string ThrownAt(Exception error)
    {
        string? first = null;
        foreach (var frame in new StackTrace(error, fNeedFileInfo: false).GetFrames())
        {
            if (frame.GetMethod() is not { } method) continue;
            var name = $"{method.DeclaringType?.Name}.{method.Name}";
            if (method.Module.Assembly.GetName().Name?.StartsWith("Arcanum.", StringComparison.Ordinal) == true) return name;
            first ??= name;
        }
        return first ?? "-";
    }
}
