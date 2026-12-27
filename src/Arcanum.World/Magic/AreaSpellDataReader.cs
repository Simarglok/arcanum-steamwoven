using Arcanum.Data.Fixes;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// The spell data the game holds, read for one module under the data rules of the session's rule mode (data fix DF4). A read runs on a task. The data is read
/// again when the module changes (what was held is dropped at once) and at the first <see cref="Take"/> after the data rules changed, as a rule mode switched
/// in play does: the data held before serves until the new read is done, so nothing waits and no cast is refused. A read that fails after a rule change
/// keeps the data held before. For one thread: only the read itself runs elsewhere.
/// </summary>
public sealed class AreaSpellDataReader(Func<string, DataFixProfile, AreaSpellDataLoad>? read = null)
{
    private readonly Func<string, DataFixProfile, AreaSpellDataLoad> _read = read ?? AreaSpellsPage.LoadData;
    private string? _module;
    private DataFixProfile? _fixes;
    private Task<AreaSpellDataLoad>? _reading;

    /// <summary>The data held, or null before the first read is taken.</summary>
    public AreaSpellDataLoad? Current { get; private set; }

    /// <summary>The records of <see cref="Current"/> in the rules' types; null without data.</summary>
    public SessionSpellRecord[]? Records { get; private set; }

    /// <summary>The running read while no data is held yet; null when something is held or nothing is read.</summary>
    public Task<AreaSpellDataLoad>? FirstReading => Current is null ? _reading : null;

    /// <summary>The record of a spell now, or null: a cast host asks here, so it follows a new read.</summary>
    public SessionSpellRecord? Record(int spell) => Records is { } records && spell >= 0 && spell < records.Length ? records[spell] : null;

    /// <summary>Starts reading the module's data under the data rules, unless it is the module bound already.</summary>
    public void Bind(string module, DataFixProfile fixes)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(fixes);
        if (_module == module) return;
        _module = module; Current = null; Records = null;
        Start(module, fixes);
    }

    /// <summary>Starts a new read when the data rules are not the ones last read under, and takes a finished read. Returns the load it took, else null.</summary>
    public AreaSpellDataLoad? Take(DataFixProfile fixes)
    {
        ArgumentNullException.ThrowIfNull(fixes);
        if (_module is not { } module) return null;
        if (_fixes != fixes) Start(module, fixes);
        if (_reading is not { IsCompleted: true } done) return null;
        _reading = null;
        var load = done.IsCompletedSuccessfully ? done.Result
            : new(AreaSpellDataStatus.DataFailed, null, "load threw " + (done.Exception?.GetBaseException().GetType().Name ?? "cancelled"));
        if (load.Data is null && Current is not null) return load;
        Current = load;
        Records = load.Data is { } data ? AreaSpellCasting.Records(data) : null;
        return load;
    }

    /// <summary>The data of the module under the data rules, waited for: for a caller without frames.</summary>
    public AreaSpellDataLoad? Now(string module, DataFixProfile fixes)
    {
        Bind(module, fixes);
        if (_fixes != fixes) Start(module, fixes);
        if (_reading is { } reading) ((IAsyncResult)reading).AsyncWaitHandle.WaitOne();
        Take(fixes);
        return Current;
    }

    private void Start(string module, DataFixProfile fixes)
    {
        _fixes = fixes;
        _reading = Task.Run(() => _read(module, fixes));
    }
}
