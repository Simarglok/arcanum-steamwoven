using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Godot;

namespace Arcanum.TerrainViewer;

// A step of the native stage "item-aim" (ARC-MAGIC-5837): the spell's pointer finds a made item on the ground and a junk pile the session made, both drawn under keys of the view's own; Disintegrate takes the item and spares the pile.
public partial class ViewerToolsApp
{
    private async Task<string> DroppedAimStepAsync(GameSessionOwner session, SessionItemKind kind, Func<string> give, Func<CellCoord, Vector2> screenOf, Action<bool, string> require)
    {
        var palette = _hud!.Visible;
        _hud.Visible = false;
        try
        {
            var map = new SessionMapId(CurrentAreaMap);
            var caster = SpellCasterNow()!;
            var mask = SpellRecordsNow()![DisintegrateSpell]!.Areas[0].Targets;
            string Drop()
            {
                var thing = give();
                var facts = _inventoryHost!.GridMoveItem(session, thing, _areaKitGridMove);
                require(facts is not null, $"the item {thing} has grid facts");
                var dropped = session.DropHeroItem(session.Version, thing, facts!, _inventoryHost.ItemScripts(session), ItemTriggersNow());
                require(dropped.Disposition == GameSessionDisposition.Changed && dropped.DeclinedBy is null, $"the hero drops {thing}: {dropped.Disposition} {dropped.Failure}");
                return thing;
            }
            async Task Aim(string entity, CellCoord cell, bool passes)
            {
                SyncAreaInventory();
                PublishWorldSelection();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var key = _groundOnly.SingleOrDefault(pair => pair.Value.Entity == entity).Key;
                require(key != default, $"{entity} is drawn under a key of its own");
                var centre = screenOf(cell);
                Vector2? point = null;
                // The hero stands on the tile: the pointer looks past any other body.
                for (var y = -60; y <= 60 && point is null; y += 2)
                    for (var x = -60; x <= 60 && point is null; x += 2)
                        if (AreaObjectAtScreen(centre + new Vector2(x, y), roofs: false, spared: other => other != key, mask: 0) == key) point = centre + new Vector2(x, y);
                require(point is not null, $"a pixel of {entity} is picked");
                require(SpellPickId(key) == entity, $"the pointer names {entity}: {SpellPickId(key)}");
                var pick = caster.PickTarget(SessionSpellCaster.Hero, DisintegrateSpell, mask, entity, null);
                require(pick.Test.Passes == passes && (!passes || pick.Object?.Id == entity), $"Disintegrate at {entity}: {pick.Test} object={pick.Object?.Id}");
                // The tile and an area around it list it once, and the pointer's tile knows the body the view draws of it.
                var tile = new SpellLocation((uint)cell.X, (uint)cell.Y);
                require(_spellCastMap is { } listed && listed.ObjectsAt(tile, SpellUiRules.PickTileTypes).Count(o => o.Id == entity) == 1
                    && listed.ObjectsInSquare(tile, 1, SpellUiRules.PickTileTypes).Count(o => o.Id == entity) == 1 && listed.KeyOf(entity) == key, $"{entity} is an object of its tile once");
                require(EyeCandyCell(session, entity) == cell, $"an effect on {entity} plays on its cell");
            }

            // Beside the hero, whose tile may hold what an earlier step dropped.
            var near = HeroWorldCell()!.Value;
            var made = session.CreateGroundItem(session.Version, kind, map, new CellCoord(near.X + 1, near.Y + 1), AreaDropMapNow()!);
            require(made is { Disposition: GameSessionDisposition.Changed, Item: not null }, $"an item was made on the ground: {made.Disposition} {made.Failure}");
            var item = made.Item!;
            var lies = session.QueryPlacedItems().Single(placed => placed.Entity == item).Cell;
            await Aim(item, lies, true);
            require(caster.ApplyScriptDamage(item, 1, 0, unresistable: false).Applied, "damage reaches the item");
            FlushSpellLog(null);
            require(FloaterPlace(item) is { } over && over.X == lies.X && over.Y == lies.Y, $"its damage line stands over its cell: {FloaterPlace(item)}");
            require(caster.ApplyScriptDamage(item, 30000, 0, unresistable: true).Applied, "a heavy hit breaks it");
            FlushSpellLog(null);

            // Two items dropped on one tile gather in a pile (0x466EF0).
            Drop();
            var second = Drop();
            var pile = session.QueryJunkPiles().FirstOrDefault(stands => stands.Map == map && stands.Items.Any(thing => thing.Entity == second));
            require(pile is not null, "the items gathered in a junk pile");
            await Aim(pile!.Entity, pile.Cell, false);
            var held = pile.Items.Count;
            require(!caster.ApplyScriptDamage(pile.Entity, 500, 0, unresistable: true).Applied, "no damage reaches a pile");
            FlushSpellLog(null);
            require(session.QueryJunkPiles().Single(stands => stands.Entity == pile.Entity).Items.Count == held, "the pile keeps its things");
            return $"item={item} pile={pile.Entity} things={held}";
        }
        finally { _hud.Visible = palette; }
    }
}
