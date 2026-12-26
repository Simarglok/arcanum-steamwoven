using System.Runtime.CompilerServices;

namespace Arcanum.Presentation;

/// <summary>
/// Stands for an object where only "is it still the same one" is asked, and does not keep it. Each object has one mark for as long as it
/// lives, no two objects share one, and a new object never gets the mark of one that is gone. So a stamp that remembers the mark of a map
/// answers as a stamp with the map in it does (by identity), without a reset when the map goes.
/// </summary>
public sealed class ObjectMark
{
    private static readonly ConditionalWeakTable<object, ObjectMark> Marks = new();

    private ObjectMark() { }

    /// <summary>The mark of <paramref name="value"/>, the same at every call; null for null.</summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(value))]
    public static ObjectMark? Of(object? value) => value is null ? null : Marks.GetValue(value, static _ => new());
}

/// <summary>
/// Remembers one value worked out from an object (a map's door rows, its frames with the bodies added), and gives it back for that object only.
/// It keeps neither: the value goes with its object, also when the value leads back to it. The leak guards of the smoke do not see into it,
/// so a value must not hold another map or session than the one it is kept for.
/// </summary>
public sealed class KeptWith<TOwner, TValue> where TOwner : class where TValue : class
{
    private readonly ConditionalWeakTable<TOwner, TValue> _kept = new();

    /// <summary>The value set last, if it was set for <paramref name="owner"/> (the very object, not an equal one); else null.</summary>
    public TValue? Of(TOwner? owner) => owner is not null && _kept.TryGetValue(owner, out var value) ? value : null;

    /// <summary>Remembers <paramref name="value"/> for <paramref name="owner"/> in place of the last one, and returns it.</summary>
    public TValue Set(TOwner owner, TValue value)
    {
        _kept.Clear();
        _kept.Add(owner, value);
        return value;
    }
}
