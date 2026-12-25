using Arcanum.Data.Area;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>ARC-MAGIC-045, ARC-WORLD-5877: the bodies of the shown map whose object flags a spell or a script wrote, by the key each is drawn under, with the change against what its map data already asks for.</summary>
public static class AreaBodyStyleChanges
{
    private const int BlitFlagsSlot = 8;

    /// <summary>Every critter standing here with written flags, a companion carried from another map among them (the original's draw, <see cref="AreaBodyStyleRules"/>, reads the flags of the object itself, whatever map it came from).</summary>
    /// <param name="storedFlags">The object flags the critter's data stores.</param>
    /// <param name="seesInvisible">Whether the local player sees invisible objects.</param>
    public static Dictionary<AreaObjectKey, AreaBodyStyle> Of(GameSessionOwner session, IAreaKnownObjects known, Func<string, long?> storedFlags, bool seesInvisible)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(known); ArgumentNullException.ThrowIfNull(storedFlags);
        var styles = new Dictionary<AreaObjectKey, AreaBodyStyle>();
        foreach (var record in session.QueryAllObjectFlags())
        {
            if (record.Entity == SessionSpellCaster.Hero || (record.Flags.ObjectSet | record.Flags.ObjectCleared | record.Flags.BlitSet | record.Flags.BlitCleared) == 0) continue;
            if (known.Critter(record.Entity) is not { } row || !known.StandsHere(record.Entity)) continue;
            var stored = unchecked((int)(storedFlags(record.Entity) ?? 0));
            // ARC-RENDER-5610: with the blit flags the row stores, so a body that blends by its data keeps that and one an elemental body spell made additive becomes so.
            var storedBlit = unchecked((int)AreaLineOfFire.Flags(row, BlitFlagsSlot));
            var data = AreaBodyStyleRules.Of(stored, storedBlit, true);
            var delta = AreaBodyStyleRules.Delta(data, AreaBodyStyleRules.Of(record.Flags.Object(stored), record.Flags.Blit(storedBlit), seesInvisible));
            // A body the data hides (don't-draw, or invisible with no observer) is not in the plan: nothing to take away, and a style that would show it again is not applied.
            if (delta != AreaBodyStyle.Plain && data.Drawn) styles[row.Key] = delta;
        }
        return styles;
    }
}
