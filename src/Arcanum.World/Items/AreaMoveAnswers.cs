using Arcanum.Session;

namespace Arcanum.World;

/// <summary>What the session answered to the moves of one act in an open window with two sides, for one who tells the player of it in words of its own.</summary>
public sealed class AreaMoveAnswers
{
    private readonly List<string> _printed = [];

    /// <summary>The lines the scripts of the things printed, in their order.</summary>
    public IReadOnlyList<string> Printed => _printed;

    /// <summary>A new pile found no place with its receiver and lies on the ground.</summary>
    public bool OnTile { get; private set; }

    /// <summary>A move between the sides was refused, by the session or by a script.</summary>
    public bool Refused { get; private set; }

    /// <summary>The bag was to be put in order and stayed as it was.</summary>
    public bool NotArranged { get; private set; }

    /// <summary>A new act begins.</summary>
    public void Begin()
    {
        _printed.Clear();
        (OnTile, Refused, NotArranged) = (false, false, false);
    }

    public void Note(InventoryMutationResult result)
    {
        Print(result.Messages);
        OnTile |= result.OnTile;
        Refused |= result.Disposition == GameSessionDisposition.Rejected || result.DeclinedBy is not null && !result.OnTile;
    }

    public void Note(EquipmentMutationResult result) => Print(result.Messages);

    public void NoteArranged(bool done) => NotArranged = !done;

    private void Print(IEnumerable<SessionScriptMessage> lines) => _printed.AddRange(lines.Select(line => line.Text.Trim()).Where(text => text.Length > 0));
}
