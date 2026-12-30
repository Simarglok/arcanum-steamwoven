using Arcanum.Session;
using Arcanum.Simulation.Technology;

namespace Arcanum.World;

/// <summary>What the session answered to one act in the open window of the bag or in one with two sides, for one who tells the player of it in words of its own.</summary>
public sealed class AreaMoveAnswers
{
    private readonly List<string> _printed = [];
    // Holds the window's game, so it is kept no longer than the question.
    private Func<string>? _telling;

    /// <summary>The lines the scripts of the things printed, in their order.</summary>
    public IReadOnlyList<string> Printed => _printed;

    /// <summary>A new pile found no place with its receiver and lies on the ground.</summary>
    public bool OnTile { get; private set; }

    /// <summary>A move between the sides was refused, by the session or by a script.</summary>
    public bool Refused { get; private set; }

    /// <summary>The answer to the last thing that was to change hands or be dropped; null when none was asked.</summary>
    public InventoryMutationResult? Moved { get; private set; }

    /// <summary>The answer to the last thing that was to be worn, taken off or moved in the bag; null when none was asked.</summary>
    public EquipmentMutationResult? Placed { get; private set; }

    /// <summary>The answer to a repair with the skill; null when none was asked.</summary>
    public SessionRepairResult? Repaired { get; private set; }

    /// <summary>What came of putting the bag in order; null when that was not asked.</summary>
    public SessionGridArrangement? Arranged { get; private set; }

    /// <summary>What came of the last use of a thing; null when none was asked or it did not get that far.</summary>
    public AreaUseAnswer? Used { get; private set; }

    /// <summary>What became of the last thing that was chosen; null when none was, or when the use that asked for it answers.</summary>
    public AreaChoiceEnd? Chosen { get; private set; }

    /// <summary>The act asked how many go, and what came of it was not told yet.</summary>
    public bool Asked { get; private set; }

    /// <summary>Until when a message of the game counts as the answer to the act; 0 when none is awaited.</summary>
    public double AwaitedUntil { get; private set; }

    /// <summary>A new act begins, or a window opens: what was made in the one before, answered or not, is told in no other.</summary>
    public void Begin()
    {
        _printed.Clear();
        (Asked, _telling, AwaitedUntil) = (false, null, 0);
        (OnTile, Refused, Moved, Placed, Repaired, Arranged, Used, Chosen) = (false, false, null, null, null, null, null, null);
    }

    /// <summary>The act was made in its window.</summary>
    /// <param name="asks">The question how many stands there now.</param>
    /// <param name="words">What is told once it is answered; null for the window's own line.</param>
    public void Acted(bool asks, Func<string>? words, double awaitedUntil) => (Asked, _telling, AwaitedUntil) = (asks, asks ? words : null, awaitedUntil);

    /// <summary>The question how many is gone.</summary>
    /// <returns>What tells of the act; null for the window's own line.</returns>
    public Func<string>? Settle(double awaitedUntil)
    {
        var telling = _telling;
        (Asked, _telling, AwaitedUntil) = (false, null, awaitedUntil);
        return telling;
    }

    /// <summary>What was told is the answer: no message of the game is awaited.</summary>
    public void AwaitNothing() => AwaitedUntil = 0;

    public void Note(InventoryMutationResult result)
    {
        Print(result.Messages);
        Moved = result;
        OnTile |= result.OnTile;
        Refused |= result.Disposition == GameSessionDisposition.Rejected || result.DeclinedBy is not null && !result.OnTile;
    }

    public void Note(EquipmentMutationResult result)
    {
        Print(result.Messages);
        Placed = result;
    }

    public void Note(SessionRepairResult result) => Repaired = result;

    public void Note(SessionGridArrangement result) => Arranged = result;

    public void Note(AreaUseAnswer answer) => Used = answer;

    public void Note(AreaChoiceEnd end) => Chosen = end;

    /// <summary>The thing that is read was a schematic.</summary>
    /// <param name="said">What the game says of it in the words of its files; null when they are not read.</param>
    public void NoteSchematic(SchematicReading? reading, string? said)
    {
        if (Used is { } used && reading is SchematicReading.Registered or SchematicReading.AlreadyKnown)
            Used = used with { End = reading == SchematicReading.Registered ? AreaUseEnd.SchematicLearned : AreaUseEnd.SchematicKnown, Said = said };
    }

    /// <summary>The lines of a use script.</summary>
    public void Note(AreaScriptedUse ran) => Print(ran.Printed.Select(line => line.Text));

    /// <summary>Lines the scripts of a thing printed.</summary>
    public void Print(IEnumerable<SessionScriptMessage> lines) => Print(lines.Select(line => line.Text));

    private void Print(IEnumerable<string> lines) => _printed.AddRange(lines.Select(line => line.Trim()).Where(text => text.Length > 0));
}
