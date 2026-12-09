namespace Arcanum.TerrainViewer.Core.Scenario;

/// <summary>
/// ARC-SCRIPT-4149: one step of a scenario: what the hero does (<see cref="Act"/>) and the key events it must leave in the log, in order, by ids (<see cref="Expect"/>). Only the kinds the expected list
/// names are compared, so a step lists what it cares about and a new kind of event elsewhere breaks nothing. <see cref="KnownDefect"/> is the issue number of a defect this step meets on main today: the
/// step must then still differ from its expectation (a step that starts to pass fails until the marker is removed).
/// </summary>
public sealed record QuestStep(string Name, Action<QuestWorld> Act, IReadOnlyList<QuestEvent> Expect, int? KnownDefect = null);

public sealed record QuestStepResult(QuestStep Step, IReadOnlyList<QuestEvent> Actual, bool Matches)
{
    public bool Failed => Step.KnownDefect is null ? !Matches : Matches;

    public override string ToString() =>
        $"{(Failed ? "FAIL" : "ok  ")} {Step.Name}{(Step.KnownDefect is { } issue ? $" (known defect #{issue}{(Matches ? ", but it now matches: remove the marker" : "")})" : "")}"
        + (Matches ? "" : $"\n     expected: {string.Join("; ", Step.Expect)}\n     actual:   {string.Join("; ", Actual)}");
}

public static class QuestRunner
{
    /// <summary>Runs the steps in order over the world and compares each step's events with its expectation.</summary>
    public static IReadOnlyList<QuestStepResult> Run(QuestWorld world, IEnumerable<QuestStep> steps)
    {
        var results = new List<QuestStepResult>();
        foreach (var step in steps)
        {
            var from = world.Log.Events.Count;
            step.Act(world);
            results.Add(Compare(step, world.Log.Events.Skip(from).Select(e => e.Event)));
        }
        return results;
    }

    /// <summary>Compares the events a step left with its expectation. An expected event whose kind starts with '!' says that no event of that kind may appear in the step; only the kinds the
    /// expected list names are compared.</summary>
    public static QuestStepResult Compare(QuestStep step, IEnumerable<QuestEvent> events)
    {
        var forbidden = step.Expect.Where(e => e.Kind.StartsWith('!')).Select(e => e.Kind[1..]).ToHashSet();
        var wanted = step.Expect.Where(e => !e.Kind.StartsWith('!')).ToArray();
        var kinds = wanted.Select(e => e.Kind).Concat(forbidden).ToHashSet();
        var actual = events.Where(e => kinds.Contains(e.Kind)).ToArray();
        return new(step, actual, actual.Where(e => !forbidden.Contains(e.Kind)).SequenceEqual(wanted) && !actual.Any(e => forbidden.Contains(e.Kind)));
    }

    public static string Report(IEnumerable<QuestStepResult> results) => string.Join("\n", results.Select(r => r.ToString()));
}
