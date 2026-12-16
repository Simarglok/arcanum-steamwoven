using Arcanum.Scripting.Scr;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-3527: the first line of a dispatch that failed alone, in execution order.</summary>
internal static class ScrFailureAsserts
{
    public static ScrRefusal? FirstFailure(this ScrRunResult run) => run.LineFailures.Count > 0 ? run.LineFailures[0].Refusal : null;

    /// <summary>ARC-SCRIPT-4058: whether a line of the dispatch failed because the host left its question unanswered.</summary>
    public static bool Unanswered(this ScrRunResult run) => run.LineFailures.Any(failure => failure.Refusal.Code == ScrRefusalCode.QuestionUnanswered);
}
