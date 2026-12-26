using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Tests.Shared;

/// <summary>Starts and ends <see cref="SessionTraceRecorder"/>, and starts <see cref="HostErrorOutput"/>, with the test run of a project that has no other assembly hooks.</summary>
[TestClass]
public sealed class SessionTraceRun
{
    [AssemblyInitialize]
    public static void Start(TestContext _)
    {
        SessionTraceRecorder.Start();
        HostErrorOutput.Start();
    }

    [AssemblyCleanup]
    public static void Finish() => SessionTraceRecorder.Finish(typeof(SessionTraceRun).Assembly.GetName().Name!);
}
