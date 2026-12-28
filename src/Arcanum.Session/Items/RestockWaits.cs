namespace Arcanum.Session;

/// <summary>
/// The waiting restock events (by sequence) already asked against the attached inventory lists of one generation (ARC-WORLD-6231). Derived: a load asks each once more. A pass reads it for every held event, so it is keyed by the number.
/// </summary>
internal sealed class RestockWaits
{
    private readonly HashSet<long> _asked = [];
    private long _generation = -1;

    /// <summary>Whether the event was asked since the lists last changed.</summary>
    internal bool Asked(long sequence, long generation) => _generation == generation && _asked.Contains(sequence);

    /// <summary>Remembers the event as asked; a new generation forgets the ones of the last.</summary>
    internal void Add(long sequence, long generation)
    {
        if (_generation != generation) _asked.Clear();
        _generation = generation;
        _asked.Add(sequence);
    }
}
