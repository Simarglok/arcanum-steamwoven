using Arcanum.Data.Area;
using Arcanum.Data.Messages;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The "hover" stage's part for the things without a row of map data (ARC-WORLD-6672): the hero drops an item that was made, then another on the same tile, which makes a junk pile; the pointer rests on each and the
    /// message window names it as the game's description table does. Before them a magickal item lies there: the pointer gives its unknown description until it is marked identified, then its own, in the message window and in the text area of the open skills pane, as the text lines do. All are destroyed again. Returns the summary, or "none" without a hero.</summary>
    private async Task<string> GroundHoverStageAsync(GameSessionOwner session, Action<bool, string> require, string? capture)
    {
        if (session.QueryHero() is null || !InventoryActive || _readyArea is not { } area || _inventoryHost is not { } inventory || _worldActor.Session is not AreaGridSession grid) return "none (no hero)";
        const int First = 15195, Second = 15100, Magickal = 6062;
        var data = await TechSmokeDataAsync();
        var given = new List<string>();
        string Expected(int description) => HoverIndex()!.Catalog!.Find(description).Message is { } message ? MesText.Decode(message, AreaHoverIndex.TextProfile).Text ?? "" : "";
        string Drop(int prototype)
        {
            var thing = TechSmokeGive(data, prototype, PrototypeItems()?.Item(prototype)?.Kind);
            given.Add(thing);
            require(inventory.GridMoveItem(session, thing, _areaKitGridMove) is { } facts
                && session.DropHeroItem(session.Version, thing, facts, inventory.ItemScripts(session), ItemTriggersNow()) is { Disposition: GameSessionDisposition.Changed, DeclinedBy: null }, $"ground: the hero drops {thing}");
            SyncAreaInventory(); PublishWorldSelection();
            return thing;
        }
        async Task<string> Hover(string entity, AreaHoverWindowKind kind, string expected, string? shown = null)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var (key, lying) = _groundOnly.SingleOrDefault(pair => pair.Value.Entity == entity);
            require(lying.Row is not null && _groundBodies.ContainsKey(key), $"ground: {entity} is drawn under a key of its own");
            var body = _groundBodies[key].Destination;
            _camera!.ResetWorld(new Vec2(body.X + body.Width / 2d, body.Y + body.Height / 2d), WorldViewport, 1);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var rect = (AreaDrawItem.RasterTransform(GetViewport()) * new Rect2(body.X, body.Y, body.Width, body.Height)).Grow(2);
            Vector2? point = null;
            for (var y = rect.Position.Y; y < rect.End.Y && point is null; y++)
                for (var x = rect.Position.X; x < rect.End.X && point is null; x++)
                    if (AreaObjectAtScreen(new Vector2(x, y), mask: 0) == key) point = new Vector2(x, y);
            require(point is not null, $"ground: a pixel of {entity} is picked: body {body} on the screen {rect}, at its middle roof {AreaRoofHit(rect.GetCenter())}, "
                + $"without roofs {(AreaObjectAtScreen(rect.GetCenter(), roofs: false) is { } front ? HoverIndex()!.Name(front) : "nothing")}, commands {AreaMovingCommands()?.Count(c => c.Identity == key)}, in the index {HoverIndex()!.Contains(key)}");
            HoverAtForSelfTest(null);
            HoverAtForSelfTest(point);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (!string.IsNullOrWhiteSpace(capture))
            {
                using var shot = GetViewport().GetTexture().GetImage();
                require(shot.SavePng($"{capture}-ground-{shown ?? kind.ToString()}.png") == Error.Ok, "ground: capture saved");
            }
            var name = HoverIndex()!.Name(key);
            GD.Print($"ARC-WORLD-6672 ground-hover entity={entity} type={lying.Row!.Type} prototype={lying.Row.PrototypeNumber} name='{name}' window='{HoverWindowForSelfTest?.Title}' lock='{HoverWindowForSelfTest?.Line}'");
            require(expected.Length > 0 && name == expected && AreaHoverWindow.Kind(lying.Row.Type) == kind, $"ground: {entity} is named '{name}', the table says '{expected}'");
            require(HoverKeyForSelfTest == key && (_messageLog.PaneMode ? _messageLog.PaneName?.Name : HoverWindowForSelfTest?.Title) == expected, $"ground: the window names {entity}: {HoverWindowForSelfTest} {_messageLog.PaneName}");
            HoverAtForSelfTest(null);
            return name!;
        }
        // The hero goes to an open tile where nothing lies and nobody stands before it, so that no other body covers what he drops.
        var here = HeroWorldCell()!.Value;
        var map = _areaTransitions?.Current ?? new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var bodies = HoverIndex()!.Bodies.Concat(AreaMovingCommands() ?? []).Where(body => body.Phase > 3).Select(body => (body.MapX, body.MapY)).ToHashSet();
        var closed = new Dictionary<string, int>();
        CellCoord? Open(CellCoord cell)
        {
            if (bodies.Any(body => Math.Max(Math.Abs(body.MapX - cell.X), Math.Abs(body.MapY - cell.Y)) <= 3)) { closed["body"] = closed.GetValueOrDefault("body") + 1; return null; }
            try { return AreaSmokeStandable(map, map.Chart.ToChart(new(cell.X, cell.Y)), 1); }
            catch (InvalidOperationException error) { closed[error.Message.Split(" near ")[0]] = closed.GetValueOrDefault(error.Message.Split(" near ")[0]) + 1; return null; }
        }
        if (Enumerable.Range(0, 41 * 41).Select(step => new CellCoord(here.X + step % 41 - 20, here.Y + step / 41 - 20))
            .OrderBy(cell => Math.Max(Math.Abs(cell.X - here.X), Math.Abs(cell.Y - here.Y))).Select(Open).FirstOrDefault(cell => cell is not null) is not { } open) return $"none (no open tile near the hero {here}: {string.Join(", ", closed)})";
        AreaSmokePlace(map, open);
        try
        {
            var magickal = Drop(Magickal);
            var fields = PrototypeItems()!.Fields(Magickal)!;
            var (unknown, own) = (Expected(fields.Item!.UnknownDescription), Expected(fields.Object.Description));
            require(unknown != own, $"ground: prototype {Magickal} has a name of its own once it is identified");
            async Task Named(string expected, string state)
            {
                await Hover(magickal, AreaHoverWindowKind.Item, expected, state);
                require(inventory.ItemName(session, magickal, _hoverNames?.Catalog) == expected, $"ground: a text line names the item {state} as the pointer does");
                ToggleSkillsPane();
                for (long until = 0; !_messageLog.PaneMode && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                require(_messageLog.PaneMode, "ground: the skills pane is open");
                try { await Hover(magickal, AreaHoverWindowKind.Item, expected, state + "-pane"); }
                finally { ToggleSkillsPane(); }
                for (long until = 0; _messageLog.PaneMode && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            await Named(unknown, "unidentified");
            require(session.MarkItemIdentified(session.Version, magickal).Disposition == GameSessionDisposition.Changed, "ground: the item is identified where it lies");
            await Named(own, "identified");
            require(session.PickUpItem(session.Version, magickal, inventory.InsertCheck, inventory.ItemScripts(session), ItemTriggersNow()).Disposition == GameSessionDisposition.Changed, "ground: the hero takes the item");
            require(session.DestroyItem(session.Version, magickal, new ItemCondition(20, 0, 0, false)).Disposition == GameSessionDisposition.Changed, "ground: the item is gone");
            SyncAreaInventory(); PublishWorldSelection();
            var item = Drop(First);
            var one = await Hover(item, AreaHoverWindowKind.Item, Expected(data.Kind(First)!.Value.Description));
            Drop(Second);
            var pile = session.QueryJunkPiles().Single(p => p.Items.Any(entry => entry.Entity == item));
            var two = await Hover(pile.Entity, AreaHoverWindowKind.Container, Expected(JunkPileRules.Description));
            require(HoverIndex()!.Row(PlacedKey(area.Snapshot.RuntimeMap, pile.Entity)).Type == ContainerType, "ground: a pile is a container");
            return $"ground='{one}','{two}'";
        }
        finally
        {
            HoverAtForSelfTest(null);
            foreach (var thing in given) session.DestroyUsedItemWithLines(session.Version, thing);
            SyncAreaInventory(); PublishWorldSelection();
        }
    }
}
