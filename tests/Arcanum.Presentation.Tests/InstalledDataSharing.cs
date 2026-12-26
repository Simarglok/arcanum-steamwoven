using Arcanum.Data.Content;
using Arcanum.Tests.Shared;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// ARC-DEV-5510: the opt-in checks of one test process read the installed game through one index of its archives, as the viewer does from its start (<see cref="ContentStack.EnableSharing"/>, ARC-DEV-372), in place of a new index for
/// every reader of every opened world. The index and the facts kept with it are immutable, and it is opened again when an archive changes; no session, world or host is shared, so nothing one test does reaches another.
/// Without <c>DAT_ROOT</c> (the synthetic tests) nothing is shared.
/// </summary>
[TestClass]
public sealed class InstalledDataSharing
{
    [AssemblyInitialize]
    public static void Share(TestContext _)
    {
        SessionTraceRecorder.Start();
        HostErrorOutput.Start();
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 }) ContentStack.EnableSharing();
    }

    [AssemblyCleanup]
    public static void Release()
    {
        ContentStack.EnableSharing(false);
        SessionTraceRecorder.Finish(typeof(InstalledDataSharing).Assembly.GetName().Name!);
    }
}
