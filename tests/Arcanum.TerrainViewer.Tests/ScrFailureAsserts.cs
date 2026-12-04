using Arcanum.Scripting.Scr;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-3527: the first line of a dispatch that failed alone, in execution order.</summary>
internal static class ScrFailureAsserts
{
    public static ScrRefusal? FirstFailure(this ScrRunResult run) => run.LineFailures.Count > 0 ? run.LineFailures[0].Refusal : null;
}
