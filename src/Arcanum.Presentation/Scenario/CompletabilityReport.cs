namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-SCRIPT-5362 (epic #4341, layer 2): what one generated completability check found on the installed data, by identifiers and counts only (never game text).
/// <see cref="PinLines"/> is the stable form a test pins: one <c>key|value</c> line per count and per finding, so a new finding, a lost one and a changed count all differ.
/// </summary>
/// <param name="Counts">What the check covered, in a stable order.</param>
/// <param name="Rows">The full generated list, for a reader; not pinned.</param>
/// <param name="Findings">What the check objects to, in a stable order.</param>
public sealed record CompletabilityReport(IReadOnlyList<CompletabilityCount> Counts, IReadOnlyList<string> Rows, IReadOnlyList<CompletabilityFinding> Findings)
{
    public IReadOnlyList<string> PinLines() => [.. Counts.Select(c => $"count {c.Name}|{c.Value}"), .. Findings.Select(f => $"{f.Kind} {f.Subject}|{f.Detail}")];
}

public sealed record CompletabilityCount(string Name, int Value);

/// <summary>One named finding: its kind (<c>quest-state-unreachable</c>), the subject's identifiers (<c>1036:2</c>) and what was found there; the kind and the subject together are unique.</summary>
public sealed record CompletabilityFinding(string Kind, string Subject, string Detail);
