using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerWornCompanion.cs; the game names none of them.
public partial class ViewerToolsApp
{
    // The smoke step: the body armour of a following companion is taken by the hero; the body drawn is of the art the rule gives (the stand pose, read from the worn art), and again after a quick save and load.
    private async Task<string> WornCompanionStepAsync(GameSessionOwner session, string entity, Action<bool, string> require)
    {
        if (_inventoryHost is not { } inventory || session.QueryNpcHolder(entity) is not { } holder
            || holder.Holder.Items.FirstOrDefault(item => item.Facts.InventoryLocation == (int)Arcanum.Simulation.Equipment.EquipmentSlot.Armor) is not { } armour)
        {
            require(false, "the follow stage's companion wears body armour in his map data (the real data's Virgil does)");
            return "";
        }
        uint? Wanted(GameSessionOwner now) => _areaCompanions?.Companions.FirstOrDefault(c => c.Entity == entity) is { } companion && _combatHost is { } combat
            ? AreaNpcWornArt.Changed(companion.Speaker.Row, entity, now, item => combat.HeldItemFields(now, entity, item)?.Item?.UseArtFragment) : null;
        require(Wanted(session) is null, "he wears what his map data wears: the template draws him");
        var taken = session.TakeItemFromNpc(session.Version, entity, armour.Entity, inventory.InsertCheck, inventory.ItemScripts(session), unwield: true);
        require(taken.Failure == GameSessionFailure.None, $"the hero took his body armour: {taken.Failure}");
        var aid = Wanted(session) ?? 0u;
        require(aid != 0, "the armour taken changed his art");
        async Task DrawnAsync()
        {
            for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var companion = _areaCompanions!.Companions.First(c => c.Entity == entity);
            require(AreaCompanionCommands()?.FirstOrDefault(command => command.Identity == companion.Key) is { } drawn
                && TryBodyVisual(drawn.Visual, out var shown) && shown.RawArt == aid, $"his body drawn is of the art 0x{aid:X8}");
        }
        await DrawnAsync();
        // Observation for the image archive (ARC-RENDER-4174): his stand frame as the template draws it (<path>.before.png) and in the art he wears now (<path>); never committed.
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_FOLLOW_CAPTURE_WORN") is { Length: > 0 } capture && _wornCompanions.GetValueOrDefault(entity) is { } worn
            && _areaCompanions!.Companions.First(c => c.Entity == entity).Template.Commands.FirstOrDefault() is { } stand && AreaFrames().TryGetValue(stand.Frame, out var was))
        {
            static Error Save(DecodedAreaFrame frame, bool flip, string path)
            {
                var image = Image.CreateFromData(frame.Width, frame.Height, false, Image.Format.Rgba8, frame.Rgba);
                if (flip) image.FlipX();
                return image.SavePng(path);
            }
            var templated = _areaCompanions!.Companions.First(c => c.Entity == entity).Template.Visuals[stand.Visual];
            require(Save(worn.Pose.Frame, stand.FlipX ^ templated.Mirrored ^ worn.Visual.Mirrored, capture) == Error.Ok && Save(was, stand.FlipX, capture + ".before.png") == Error.Ok, "the worn captures were saved");
        }
        QuickSave();
        QuickLoad();
        for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(_areaSession is { } loaded && !ReferenceEquals(loaded, session), "the quick load gave a new session");
        require(Wanted(_areaSession!) == aid, "the loaded session derives the same art");
        await DrawnAsync();
        return $"worn-companion entity={entity} art=0x{aid:X8} drawn, also after a quick save and load";
    }
}
