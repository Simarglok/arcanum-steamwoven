namespace Arcanum.Session.Tests;

/// <summary>Collects the host errors the session catches while a test runs, in place of the test run's own printer (<see cref="SessionHostErrors.Report"/> is one for the process, and these tests run one after another).</summary>
internal sealed class HostErrorWatch : IDisposable
{
    private readonly Action<SessionHostError>? _before = SessionHostErrors.Report;

    public List<SessionHostError> Told { get; } = [];

    public HostErrorWatch() => SessionHostErrors.Report = Told.Add;

    /// <summary>The errors told so far, as "hook in caller".</summary>
    public string[] Places => [.. Told.Select(error => $"{error.Hook} in {error.Caller}")];

    public void Dispose() => SessionHostErrors.Report = _before;
}
