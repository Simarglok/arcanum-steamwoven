using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-MAGIC-045 (ledger OD1–OD6): the bodies a spell's object-flag writes hide, shrink or make translucent. The session keeps the flags a run wrote over the value the map data stores
// (invisible, translucent, shrunk, don't-draw); the draw-list builder, the blit set-up and the frame rectangle of the original read them (AreaBodyStyleRules). The scene plan already places a
// body the data hides or shrinks; ARC-RENDER-5610: nor does it know the additive blit flag Body of Air, Fire and Water write (0x452B00). This applies the change since, by body, to the final view (the canvas drops an undrawn body; the pointer refuses a don't-draw one, AreaPointerPick).
internal sealed partial class ViewerBodies
{
    internal object? _bodyStyleStamp;
    private int _bodyStyleCount;

    /// <summary>Recomputes the body styles when the session changed: for each critter standing on the shown map (<see cref="AreaBodyStyleChanges"/>) that carries written object flags, the style its flags now ask
    /// for, less what the map data's own flags already did to its T0 body (<see cref="AreaBodyStyleRules.Delta"/>); and the hero's. The local player sees invisible objects when its spell flags hold
    /// detects-invisible or its perception is extraordinary (0x458A80, 0x4B0EE0).</summary>
    internal void SyncAreaBodyStyles()
    {
        if (_client.Canvas is null) return;
        _client.Canvas.FlatWadingLowestRows = _scene.ActiveRules.Scene.FlatWadingShowsLowestRowsOnly;
        if (_scene.Area is not { } area || _scene.Session is not { } session || _client.CombatHost is null || _client.InventoryHost is not { } inventory
            || !inventory.Covers(area.Snapshot.RuntimeMap))
        {
            if (_bodyStyleCount > 0 || _bodyStyleStamp is not null) { _client.Canvas.SetAreaBodyStyles(null, null); _bodyStyleCount = 0; _bodyStyleStamp = null; }
            return;
        }
        var stamp = (ObjectMark.Of(area), ObjectMark.Of(session), session.Version.Revision);
        if (Equals(stamp, _bodyStyleStamp)) return;
        _bodyStyleStamp = stamp;
        var hero = session.QueryObjectFlags(SessionSpellCaster.Hero);
        // 0x458A80 with the mask 0x200: the player's spell flags hold detects-invisible, or (0x4B0EE0, stat 5) its perception is extraordinary (20 or more).
        var sees = (hero.Spell(0) & AreaBodyStyleRules.DetectsInvisibleSpell) != 0 || session.QueryHeroStats(new(0))?.Snapshot?.IsExtraordinary(CharacterStat.Perception) == true;
        // ARC-WORLD-5877: every critter standing here, a companion carried from another map too.
        var styles = AreaBodyStyleChanges.Of(session, inventory.Known(session, _scene.CurrentMap), entity => _client.CombatHost.Fields(entity)?.Object.Flags, sees);
        // The hero has no data flags and is never made invisible (OB1 skips the local player): its translucent bit, its don't-draw and the additive blit of Body of Air, Fire and Water are what the spells wrote.
        var heroStyle = AreaBodyStyleRules.Of(hero.Object(0), hero.Blit(0), true);
        var count = styles.Count + (heroStyle == AreaBodyStyle.Plain ? 0 : 1);
        // Said once per change of the styled set (the session's revision moves with every clock tick, the styles seldom do).
        var previous = _client.Canvas.AreaBodyStyles;
        var same = previous is null ? styles.Count == 0 : previous.Count == styles.Count && styles.All(p => previous.TryGetValue(p.Key, out var o) && o == p.Value);
        if (!same || count != _bodyStyleCount) GD.Print($"ARC-MAGIC-045 body-styles count={styles.Count} hero={heroStyle}");
        _bodyStyleCount = count;
        _client.Canvas.SetAreaBodyStyles(styles, heroStyle);
    }
}
