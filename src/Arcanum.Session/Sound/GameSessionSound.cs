using Arcanum.Simulation;

namespace Arcanum.Session;

/// <summary>
/// The saved music and ambient state (ARC-WORLD-040; the original's sound save, docs/research/audio-evidence.md SN18): the
/// scheme in each of the two slots (0 = empty), whether a finished transition song still has to restore the pair it
/// replaced and that pair, and whether combat music plays with the world pair it will restore. What plays from these
/// identities, and when within their hours, is the player's (ARC-UI-041).
/// </summary>
public sealed record SessionSoundState(int Slot0, int Slot1, bool RestorePending, int Restore0, int Restore1,
    bool CombatMusic, int PreCombat0, int PreCombat1)
{
    public static SessionSoundState Empty { get; } = new(0, 0, false, 0, 0, false, 0, 0);
}

/// <summary>The live sound view: the saved state, the movie lock depth and a counter of combat-music starts (neither is
/// saved, as in the original; a player starts the combat stinger when the counter moves, so a load never replays it).</summary>
public sealed record SessionSoundView(SessionSoundState State, int LockDepth, long CombatStarts, bool CombatStreams);

/// <summary>What the session needs to know of a scheme id from the module's catalogue: whether loading it fills its slot
/// (an id without a list base, such as "No Sound", leaves the slot empty) and whether it starts a transition song.</summary>
public interface ISessionSoundSchemes
{
    bool Loads(int schemeId);
    bool StartsTransition(int schemeId);
}

/// <summary>A map's default music and ambient pair (its map info's <c>SoundScheme</c> line).</summary>
public readonly record struct SessionMapSound(int Music, int Ambient);

/// <summary>A sound call's disposition and the version after it.</summary>
public sealed record SessionSoundResult(GameSessionDisposition Disposition, GameSessionFailure Failure, GameSessionVersion Version);

public sealed partial class GameSessionOwner
{
    private SoundDomain _sound = new();
    private ISessionSoundSchemes? _soundSchemes;

    /// <summary>The scheme facts of the module's catalogue, attached by the host after it opens the catalogue (not saved).
    /// Without them every non-zero id fills its slot and none starts a transition.</summary>
    public void AttachSoundSchemes(ISessionSoundSchemes? schemes) { ThrowIfDisposed(); _soundSchemes = schemes; }

    public SessionSoundView QuerySound() { ThrowIfDisposed(); return new(_sound.Capture(), _sound.LockDepth, _sound.CombatStarts, _sound.CombatStreams); }

    /// <summary>A map opened in play (a transition or a reload of the area, not a game load: <see cref="Restore"/> takes the
    /// loaded map's default through <see cref="GameSessionRestoreOptions.SoundMapDefault"/>): every sound stops and the map's
    /// default pair (null when its map info has no <c>SoundScheme</c> line) plays. The landing of a journey on the map it began on
    /// (<paramref name="journeyLanding"/>) opens no map in the original and asks for nothing (<see cref="SoundRuleProfile.JourneyLosesSchemes"/>).</summary>
    public SessionSoundResult EnterMapSound(GameSessionVersion expected, SessionMapSound? mapDefault, bool journeyLanding = false) =>
        SoundChange(expected, mapDefault is { } pair && (pair.Music < 0 || pair.Ambient < 0), sound => { if (!journeyLanding || !Rules.Sound.JourneyLosesSchemes) sound.EnterMap(mapDefault, _soundSchemes); });

    /// <summary>A journey over the world map starts: the slots empty for its music, which is the player's.</summary>
    public SessionSoundResult StartJourneySound(GameSessionVersion expected) => SoundChange(expected, false, sound => sound.StartJourney());

    /// <summary>The local PC was placed in another sector: the sector's pair plays unless both ids are 0.</summary>
    public SessionSoundResult EnterSectorSound(GameSessionVersion expected, int music, int ambient) =>
        SoundChange(expected, music < 0 || ambient < 0, sound => { if (music != 0 || ambient != 0) sound.Play(music, ambient, _soundSchemes); });

    /// <summary>A script's scheme request (<c>play_sound_scheme</c>), unchanged.</summary>
    public SessionSoundResult PlaySoundScheme(GameSessionVersion expected, int music, int ambient) =>
        SoundChange(expected, music < 0 || ambient < 0, sound => sound.Play(music, ambient, _soundSchemes));

    /// <summary>The player reports that a transition song ended.</summary>
    public SessionSoundResult FinishSoundTransition(GameSessionVersion expected) =>
        SoundChange(expected, false, sound => sound.FinishTransition(_soundSchemes));

    /// <summary>A movie starts (the lock nests): the slots stop and every scheme request is dropped until the last unlock. The viewer's movie playback calls it and the unlock.</summary>
    public SessionSoundResult LockSound(GameSessionVersion expected) => SoundChange(expected, false, sound => sound.Lock());

    public SessionSoundResult UnlockSound(GameSessionVersion expected) => SoundChange(expected, false, sound => sound.Unlock(_soundSchemes, Rules.Sound));

    // The change runs on a copy: NoChange when the copy equals the state, a revision only for a real change.
    private SessionSoundResult SoundChange(GameSessionVersion expected, bool invalid, Action<SoundDomain> change)
    {
        ThrowIfDisposed();
        if (invalid) return new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidSound, Version);
        if (!IsCurrent(expected)) return new(GameSessionDisposition.Rejected, GameSessionFailure.StaleVersion, Version);
        var next = _sound.Clone();
        change(next);
        if (next.SameAs(_sound)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        if (_revision == long.MaxValue) return new(GameSessionDisposition.Rejected, GameSessionFailure.RevisionExhausted, Version);
        _sound = next;
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    internal static GameSessionFailure ImportSound(SessionSoundState? saved, SoundRuleProfile rules, SessionMapSound? mapDefault, out SoundDomain sound)
    {
        sound = new();
        if (saved is null) return GameSessionFailure.InvalidSnapshot;
        if (!SoundDomain.Valid(saved) || mapDefault is { } pair && (pair.Music < 0 || pair.Ambient < 0)) return GameSessionFailure.InvalidSound;
        sound = SoundDomain.Import(saved, rules, mapDefault);
        return GameSessionFailure.None;
    }
}
