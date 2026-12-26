using System.Runtime.CompilerServices;

namespace Arcanum.World;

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
/// Remembers one value worked out from an object (a map's door rows, the host of a session's flights), and gives it back for that object only.
/// It keeps neither: the value goes with its object, also when the value leads back to it, and a replaced or cleared value goes at once. A value must not hold another map or session than
/// the one it is kept for: the leak guards of the smoke look into it as long as something holds that object.
/// </summary>
public sealed class KeptWith<TOwner, TValue> where TOwner : class where TValue : class
{
    private readonly ConditionalWeakTable<TOwner, TValue> _kept = new();
    private readonly WeakReference<TOwner?> _owner = new(null);
    private readonly WeakReference<TValue?> _last = new(null);

    /// <summary>The value set last, if it was set for <paramref name="owner"/> (the very object, not an equal one); else null.</summary>
    public TValue? Of(TOwner? owner) => owner is not null && _kept.TryGetValue(owner, out var value) ? value : null;

    /// <summary>Remembers <paramref name="value"/> for <paramref name="owner"/> in place of the last one, and returns it.</summary>
    public TValue Set(TOwner owner, TValue value)
    {
        Drop();
        _kept.Add(owner, value);
        _owner.SetTarget(owner);
        _last.SetTarget(value);
        return value;
    }

    /// <summary>Remembers nothing any more.</summary>
    public void Clear()
    {
        Drop();
        _last.SetTarget(null);
    }

    // Not _kept.Clear(): it leaves the entries to the finalizer of the table's old storage, so with an owner that lives on (the session) every replaced
    // value, and the map it leads to, stayed for two collections of the oldest generation (ARC-DEV-6224). Remove lets go of the value here.
    private void Drop()
    {
        if (_owner.TryGetTarget(out var owner)) _kept.Remove(owner);
        _owner.SetTarget(null);
    }

    /// <summary>The value set last, whoever it was set for, to end what it still has under way. Once its owner is gone it may be null at any moment, so nothing may depend on it then.</summary>
    public TValue? Last => _last.TryGetTarget(out var value) ? value : null;
}
