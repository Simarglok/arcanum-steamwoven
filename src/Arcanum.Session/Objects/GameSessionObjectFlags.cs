using System.Collections.Immutable;
using Arcanum.Data.Lighting;

namespace Arcanum.Session;

/// <summary>
/// The names by which the host and the rest of the session reach the flags and changed looks that spells and scripts wrote on objects. Each only passes on to <see cref="ObjectFlagDomain"/>,
/// which holds them and says what the call does.
/// </summary>
public sealed partial class GameSessionOwner
{
    // For the host.

    /// <inheritdoc cref="ObjectFlagDomain.MaxObjectFlagCritters"/>
    public const int MaxObjectFlagCritters = ObjectFlagDomain.MaxObjectFlagCritters;
    /// <inheritdoc cref="ObjectFlagDomain.MaxTraitArtCritters"/>
    public const int MaxTraitArtCritters = ObjectFlagDomain.MaxTraitArtCritters;

    /// <inheritdoc cref="ObjectFlagDomain.QueryObjectFlags"/>
    public SessionObjectFlags QueryObjectFlags(string entity) => _writtenFlags.QueryObjectFlags(entity);
    /// <inheritdoc cref="ObjectFlagDomain.QueryAllObjectFlags"/>
    public IReadOnlyList<SessionObjectFlagRecord> QueryAllObjectFlags() => _writtenFlags.QueryAllObjectFlags();
    /// <inheritdoc cref="ObjectFlagDomain.WriteObjectFlag"/>
    public GameSessionMutationResult WriteObjectFlag(GameSessionVersion expected, string entity, SessionObjectFlagField field, int mask, bool on, bool? dataHas = null) =>
        _writtenFlags.WriteObjectFlag(expected, entity, field, mask, on, dataHas);
    /// <inheritdoc cref="ObjectFlagDomain.AssignObjectFlag"/>
    public GameSessionMutationResult AssignObjectFlag(GameSessionVersion expected, string entity, SessionObjectFlagField field, int value) =>
        _writtenFlags.AssignObjectFlag(expected, entity, field, value);

    /// <inheritdoc cref="ObjectFlagDomain.QueryTraitArt"/>
    public SessionTraitArt? QueryTraitArt(string entity) => _writtenFlags.QueryTraitArt(entity);
    /// <inheritdoc cref="ObjectFlagDomain.QueryAllTraitArt"/>
    public IReadOnlyList<SessionTraitArtRecord> QueryAllTraitArt() => _writtenFlags.QueryAllTraitArt();
    /// <inheritdoc cref="ObjectFlagDomain.WriteTraitArt"/>
    public GameSessionMutationResult WriteTraitArt(GameSessionVersion expected, string entity, SessionTraitArt? art) => _writtenFlags.WriteTraitArt(expected, entity, art);

    /// <inheritdoc cref="ObjectFlagDomain.ObjectStandingProperties"/>
    public static IReadOnlyList<string> ObjectStandingProperties => ObjectFlagDomain.ObjectStandingProperties;
    /// <inheritdoc cref="ObjectFlagDomain.ObjectStandingStamp"/>
    public SessionObjectStandingStamp ObjectStandingStamp => _writtenFlags.ObjectStandingStamp(NightSceneryDay);
    /// <summary>Whether the clock stands in the hours 6 to 17, in which night scenery on an outdoor tile is off (<see cref="NightScenery.Off"/>).</summary>
    public bool NightSceneryDay => NightScenery.Off(outdoorTile: true, QueryClockSnapshot().Hour);

    // For the rest of the session.
    internal bool TraitArtFull(string entity) => _writtenFlags.TraitArtFull(entity);
    private void PutObjectFlags(string entity, SessionObjectFlags flags) => _writtenFlags.PutObjectFlags(entity, flags);
    private void DropObjectFlags(string entity) => _writtenFlags.DropObjectFlags(entity);
    private void DropTraitArt(string entity) => _writtenFlags.DropTraitArt(entity);

    // For a save.
    private void RestoreObjectFlags(ImmutableSortedDictionary<string, SessionObjectFlags> flags) => _writtenFlags.RestoreObjectFlags(flags);
    private void RestoreTraitArt(ImmutableSortedDictionary<string, SessionTraitArt> art) => _writtenFlags.RestoreTraitArt(art);
    private IReadOnlyList<SessionObjectFlagRecord> CaptureObjectFlags() => _writtenFlags.CaptureObjectFlags();
    private IReadOnlyList<SessionTraitArtRecord> CaptureTraitArt() => _writtenFlags.CaptureTraitArt();
}
