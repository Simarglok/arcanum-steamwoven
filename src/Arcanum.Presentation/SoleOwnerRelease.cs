namespace Arcanum.Presentation;

/// <summary>ARC-DEV-5686: releases a shared engine object only when nobody else holds it. <see cref="Release"/> disposes an object
/// whose only owner is the caller at once and keeps any other one until a later <see cref="Release"/> or <see cref="Drain"/> finds the
/// other owners gone. The caller must not use an object after it handed it over.</summary>
public sealed class SoleOwnerRelease<T>(Func<T, bool> soleOwner, Action<T> dispose) where T : class
{
    private readonly object _gate = new();
    private readonly List<T> _pending = [];

    /// <summary>The objects that wait for another owner.</summary>
    public int Pending { get { lock (_gate) return _pending.Count; } }

    /// <summary>Hands <paramref name="item"/> over.</summary>
    public void Release(T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_gate)
        {
            DrainPending();
            if (soleOwner(item)) dispose(item);
            else _pending.Add(item);
        }
    }

    /// <summary>Disposes the waiting objects nobody else holds any more; returns how many still wait.</summary>
    public int Drain()
    {
        lock (_gate) { DrainPending(); return _pending.Count; }
    }

    private void DrainPending()
    {
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var item = _pending[i];
            if (!soleOwner(item)) continue;
            _pending.RemoveAt(i);
            dispose(item);
        }
    }
}
