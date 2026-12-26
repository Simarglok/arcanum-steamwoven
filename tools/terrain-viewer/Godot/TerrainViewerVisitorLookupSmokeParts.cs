using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The path prefix of the views ARC-WORLD-5877 saves (they stay local), or null.</summary>
    private static string? VisitorLookupCapture => System.Environment.GetEnvironmentVariable("ARC_VISITOR_LOOKUP_CAPTURE") is { Length: > 0 } path ? path : null;

    private async Task VisitorLookupShotAsync(AreaObjectKey key, string name, Action<bool, string> require)
    {
        if (VisitorLookupCapture is not { } capture || _canvas!.AreaVisibleCommands.FirstOrDefault(c => c.Identity == key) is not { } drawn) return;
        var hudWas = _hud?.Visible ?? false;
        _camera!.ResetWorld(new GamepadLab.Core.Vec2(drawn.Destination.X + drawn.Destination.Width / 2d, drawn.Destination.Y + drawn.Destination.Height / 2d), WorldViewport, 2);
        if (_hud is not null) _hud.Visible = false;
        _canvas.SetActorVisibilityForReadback(false);
        for (var i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        if (_hud is not null) _hud.Visible = hudWas;
        _canvas.SetActorVisibilityForReadback(true);
        require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
    }

    // ARC-WORLD-5877 native observation (in the follower-home stage): the carried companion, which has no row on the shown map, has its name in the round's list, is the target of an attack order under the pointer
    // and is drawn in the style its written flags ask for.
    private async Task CheckVisitorLookupSmokeAsync(AreaCompanion companion, GameSessionOwner session, Action<bool, string> require)
    {
        var (entity, key) = (companion.Entity, companion.Key);
        SyncAreaInventory();
        require(_inventoryHost!.Map(CurrentAreaMap)?.TryGetRow(entity, out _) == false, "the shown map has no row for the visitor");
        var name = HoverIndex()?.Name(key);
        require(name is { Length: > 0 } && ParticipantName(SessionCombatant.Critter(entity)) == name, "the round's list names the visitor as the hover does");
        require(OrderTarget(key) == SessionCombatant.Critter(entity), "an attack order takes the visitor under the pointer");
        require(Flights.CritterRow(session, entity)?.Key == key && Flights.RowEntity(companion.Speaker.Row) == entity, "a flight of or at the visitor finds its row, and a save its entity (ARC-COMBAT-5823)");
        await VisitorLookupShotAsync(key, "plain", require);
        void Translucent(bool on) => require(session.WriteObjectFlag(session.Version, entity, SessionObjectFlagField.Object, AreaBodyStyleRules.Translucent, on, false).Disposition == GameSessionDisposition.Changed, "the flag was written");
        Translucent(true);
        SyncAreaBodyStyles();
        require(_canvas!.AreaBodyStyles is { } styles && styles.TryGetValue(key, out var style) && style.Alpha == AreaBodyStyleRules.TranslucentAlpha, "the translucent visitor is drawn at half strength");
        await VisitorLookupShotAsync(key, "translucent", require);
        Translucent(false);
        SyncAreaBodyStyles();
        require(_canvas.AreaBodyStyles?.ContainsKey(key) != true, "and plain again without the flag");
        if (VisitorLookupCapture is not null) _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
        GD.Print($"ARC-WORLD-5877 native-smoke visitor-known PASS visitor={entity} map={CurrentAreaMap} home={companion.Template.Home.RuntimeMap}");
    }

    // ARC-RENDER-5824 native observation (after the visitor's last death there and again after a load): its death left one pool of blood on the cell it fell on.
    private async Task CheckVisitorPoolSmokeAsync(string entity, AreaObjectKey key, string when, Action<bool, string> require)
    {
        var session = _areaSession!;
        var death = session.QueryLifeRecord(entity)?.DeathTimeMs;
        var pools = session.QueryBloodPools(new SessionMapId(CurrentAreaMap)).Where(p => p.Critter == entity && p.DeathTimeMs == death).ToArray();
        var place = NpcPoolPlace(entity);
        GD.Print($"ARC-RENDER-5824 visitor-pool {when} pools={pools.Length} cell={pools.FirstOrDefault()?.Cell} body={place?.Cell} death={death}");
        require(death is not null && pools.Length == 1 && pools[0].Cell == place?.Cell, $"the visitor's death left one pool where it lies ({when})");
        require(_groundBodies.ContainsKey(PlacedKey(CurrentAreaMap, pools[0].Entity)), $"the pool is drawn ({when})");
        await VisitorLookupShotAsync(key, "pool-" + when, require);
    }
}
