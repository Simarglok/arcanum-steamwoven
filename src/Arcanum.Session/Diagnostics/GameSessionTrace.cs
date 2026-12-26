namespace Arcanum.Session;

/// <summary>
/// Tells a recorder of the tests about every session that starts and ends (ARC-DEV-5901, docs/workflow/session-trace.md). <see cref="Recorder"/>
/// is null in the game and in a normal test run, so a session costs one check at <see cref="GameSessionOwner.Create"/> or
/// <see cref="GameSessionOwner.Restore"/> and one at <see cref="GameSessionOwner.Dispose"/>, and none in between.
/// </summary>
internal static class GameSessionTrace
{
    internal static IGameSessionRecorder? Recorder { get; set; }
}

internal interface IGameSessionRecorder
{
    /// <summary>A new session, complete, before its caller gets it.</summary>
    void Opened(GameSessionOwner session, bool restored);

    /// <summary>The first <see cref="GameSessionOwner.Dispose"/>: the session still answers.</summary>
    void Closing(GameSessionOwner session);
}
