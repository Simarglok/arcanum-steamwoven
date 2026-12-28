using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The step of the native stage "wading" for the effects on what only lies on a tile (ledger R6441-1): one on an item that is pushed from the shore into the water while it plays, one on a junk pile in the water, and the one of Fireflash on its strike,
// on the shore and in the water.
public partial class ViewerToolsApp
{
    private async Task<string> EffectWadingStepAsync(GameSessionOwner session, CellCoord shore, CellCoord water, int entry, Action frame, Action<bool, string> require, Func<string, Task> picture)
    {
        var map = new SessionMapId(CurrentAreaMap);
        var open = OpenWaterFrom(water);
        AreaDrawCommand[] Parts(string entity)
        {
            var labels = (ShownEyeCandyHost?.Shown() ?? []).Where(o => o.Owner == entity).Select(o => $"r{o.Handle.Slot}.{o.Handle.RunId}:").ToArray();
            return [.. _eyeCandyBodies.Where(b => labels.Any(l => b.Key.ObjectIdSha256.StartsWith(l, StringComparison.Ordinal))).Select(b => b.Value)];
        }
        static int Anchor(AreaDrawCommand command) => command.Destination.Y + command.Hot!.Value.Y;
        // One frame of the game, and in it the parts beside the body they play on: how many there are.
        async Task<int> Beside(string entity, bool wet, string name)
        {
            frame();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var parts = Parts(entity);
            if (parts.Length == 0) return 0;
            var key = PlacedKey(CurrentAreaMap, entity);
            require(_groundBodies.TryGetValue(key, out var body) && body.Hot is not null, $"{name} {entity} is drawn");
            require(body!.Sunk == wet, $"{name} is drawn sunk={body.Sunk} on a tile with water={wet}");
            require(parts.All(p => p.PartOwner == key && Math.Abs(Anchor(p) - Anchor(body)) <= 1), $"{name} (water={wet}): the effect stands at {string.Join(", ", parts.Select(Anchor))}, the body at {Anchor(body)}");
            return parts.Length;
        }
        async Task Plays(string entity, CellCoord cell, bool wet, string name)
        {
            await LookAtCellAsync(cell);
            var seen = 0;
            // frames: the overlay run begins at the next step of the stage's own clock, and the picture is of the effect once it is full
            for (var i = 0; i < 40 && seen < 5; i++)
            {
                if (await Beside(entity, wet, name) > 0) seen++;
                else if (seen > 0) break;
            }
            require(seen > 0, $"{name}: the effect is drawn");
            if (Parts(entity).Length == 0) return;
            await picture($"{name}-{(wet ? "water" : "shore")}");
            if (!wet) return;
            // The same effect as it was drawn above the water, for the comparison only.
            var parts = Parts(entity);
            _canvas!.SetAreaMovingBodies([.. (AreaMovingCommands() ?? []).Select(c => !parts.Contains(c) ? c
                : c with { Destination = new(c.Destination.X, c.Destination.Y - AreaOverlayPartRules.WadingShift, c.Destination.Width, c.Destination.Height) })]);
            await picture(name + "-water-before");
            _canvas!.SetAreaMovingBodies(AreaMovingCommands());
        }

        // An item, pushed while its effect plays.
        var kind = PrototypeItems()?.Item(WadingWeapon)?.Kind;
        require(kind is not null, "the weapon's prototype reads");
        var item = session.CreateGroundItem(session.Version, kind!.Value, map, shore, AreaDropMapNow()!, DropOwner.PcSide).Item;
        require(item is not null, "an item was made on the ground");
        SyncAreaInventory();
        foreach (var (cell, wet) in new[] { (shore, false), (open, true) })
        {
            require(session.MoveGroundItem(session.Version, item!, cell).Disposition != GameSessionDisposition.Rejected, $"the item is pushed to {cell}");
            require(EyeCandyHostNow()?.Play(item!, entry, 0, -1) == true, "the effect plays on the item");
            await Plays(item!, cell, wet, "effect-item");
            ShownEyeCandyHost?.Remove(item!, entry, -1, true);
        }
        require(EyeCandyHostNow()?.Play(item!, entry, 0, -1) == true, "the effect plays on the item again");
        // frames: until the run has begun
        for (var i = 0; i < 40 && Parts(item!).Length == 0; i++) await Beside(item!, true, "the item to push");
        require(session.MoveGroundItem(session.Version, item!, shore).Disposition == GameSessionDisposition.Changed, "the item is pushed out of the water");
        require(await Beside(item!, false, "the pushed item") > 0, "its effect goes on in the frame of the push");
        ShownEyeCandyHost?.Remove(item!, entry, -1, true);

        // The junk pile the items' step left in the water.
        var pile = session.QueryJunkPiles().FirstOrDefault(p => p.Map == map);
        require(pile is not null, "the junk pile lies in the water");
        require(EyeCandyHostNow()?.Play(pile!.Entity, entry, 0, -1) == true, "the effect plays on the pile");
        await Plays(pile!.Entity, pile.Cell, true, "effect-pile");
        ShownEyeCandyHost?.Remove(pile.Entity, entry, -1, true);

        // Fireflash: its run makes the strike and plays the effect on it.
        var record = SpellRecordsNow()?.ElementAtOrDefault(SummonFlashSpell);
        var caster = SpellCasterNow();
        require(record is not null && caster is not null, "the spell's record reads");
        foreach (var (cell, wet) in new[] { (shore, false), (open, true) })
        {
            var started = session.StartSpellRun(session.Version, new(new(SummonFlashSpell, caster!.Facts(SessionSpellCaster.Hero)!, null, null, new((uint)cell.X, (uint)cell.Y)), Free: true), record!.Run, caster.InvocationWorld(), session.SpellRolls);
            require(started.Creation?.Run is not null, $"Fireflash starts: {started.Failure} {started.Creation?.Status}");
            var run = started.Creation!.Run!.Id;
            require(caster.Act(new(SessionSpellRunActionKind.Begin, run)).Disposition == GameSessionDisposition.Changed, "Fireflash begins");
            FlushSpellLog(null);
            var strike = session.QueryCreatedObjects(map).SingleOrDefault(o => o.Run == run);
            require(strike is { Prototype: SummonFlashFile } && strike.Cell == cell, $"the strike of Fireflash is at {cell}");
            await Plays(strike!.Entity, cell, wet, "effect-flash");
            if (session.QueryCreatedObject(strike.Entity) is not null) session.DestroyCreatedObject(session.Version, strike.Entity);
        }
        SyncAreaInventory();
        return $"item={item} pile={pile.Entity} flash=2";
    }
}
