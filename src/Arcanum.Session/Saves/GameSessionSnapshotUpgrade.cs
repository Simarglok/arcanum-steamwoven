using System.Text.Json;
using System.Text.Json.Nodes;

namespace Arcanum.Session;

/// <summary>
/// ARC-UI-037: older saves load in newer builds. A snapshot of a schema from <see cref="OldestReadableSchemaVersion"/> up to the
/// one before <see cref="GameSessionSnapshot.CurrentSchemaVersion"/> is upgraded one schema at a time, each step turning the text of
/// schema N into the text of schema N + 1 (the fields that schema added, with the value an older session means), and only then
/// decoded, with every check of the current schema. A step never guesses past what the older schema could hold: a field the older
/// schema cannot carry is <see cref="SnapshotDecodeFailure.UnknownField"/>, a section it must carry is missing or of the wrong type
/// as the strict decode reports it. Older schemas stay refused (<see cref="SnapshotDecodeFailure.UnsupportedSchema"/>), as do newer
/// ones. The save file itself is not rewritten; the next save of the loaded session writes the current schema.
/// A schema bump adds its step here (the session tests fail without one). The floor <see cref="OldestReadableSchemaVersion"/> moves only
/// at a point the owner names, and a floor move deletes the steps below it and their tests in one PR (owner decision 2026-11-26,
/// ARC-DEV-3409): until the package is released on GitHub the game does not need to read old save versions.
/// </summary>
public static partial class GameSessionSnapshotCodec
{
    /// <summary>The oldest schema this build loads: 106, the floor the owner set on 2026-11-26 (ARC-DEV-3409).</summary>
    public const int OldestReadableSchemaVersion = 106;

    // Each step upgrades a root of schema `key` to schema `key + 1`; the caller then sets its schemaVersion. A step reaches its
    // sections through Section and adds through AddField (or drops rows of a list it checked), so a damaged older save gets its typed failure and path; the
    // node tree's own exceptions are mapped below as damaged text. A step keeps its own frozen copy of any vocabulary it moves, so a
    // later field of the current vocabulary does not change it.
    private static readonly IReadOnlyDictionary<int, Action<JsonObject>> UpgradeSteps = new Dictionary<int, Action<JsonObject>>
    {
        // ARC-DEV-3605 (schema 107): the hero's timed-effect END event kind is gone. A pending one is dropped; the effect entries it
        // would have removed stay. No game flow of any build scheduled one.
        [106] = root =>
        {
            var events = Section(root, "events");
            if (!events.TryGetPropertyValue("pending", out var node)) throw new DecodeException(SnapshotDecodeFailure.MissingField, "$.events.pending");
            if (node is not JsonArray pending) throw new DecodeException(SnapshotDecodeFailure.WrongType, "$.events.pending");
            for (var i = pending.Count - 1; i >= 0; i--)
                if (pending[i] is JsonObject row && row["kind"] is JsonValue kind && kind.TryGetValue<string>(out var name) && name == "effect.hero.end")
                    pending.RemoveAt(i);
        },
        // ARC-COMBAT-3848 (schema 108): an NPC's shot in flight says whether it is a boomerang's and turned back; no older save holds one (an NPC attack with a boomerang was refused).
        [107] = root =>
        {
            var flights = Section(root, "flights");
            if (!flights.TryGetPropertyValue("npcArrows", out var node)) throw new DecodeException(SnapshotDecodeFailure.MissingField, "$.flights.npcArrows");
            if (node is not JsonArray arrows) throw new DecodeException(SnapshotDecodeFailure.WrongType, "$.flights.npcArrows");
            for (var i = 0; i < arrows.Count; i++)
            {
                var at = $"$.flights.npcArrows[{i}]";
                if (arrows[i] is not JsonObject row) throw new DecodeException(SnapshotDecodeFailure.WrongType, at);
                AddField(row, at, "boomerang", false);
                AddField(row, at, "returning", false);
            }
        },
        // ARC-WORLD-4191 (schema 109): a weight row says whether the item is hexed and its unknown description number; an older save kept neither (0, the value a host that does not say gives).
        [108] = root =>
        {
            var inventory = Section(root, "inventory");
            if (!inventory.TryGetPropertyValue("weights", out var node)) throw new DecodeException(SnapshotDecodeFailure.MissingField, "$.inventory.weights");
            if (node is not JsonArray rows) throw new DecodeException(SnapshotDecodeFailure.WrongType, "$.inventory.weights");
            for (var i = 0; i < rows.Count; i++)
            {
                var at = $"$.inventory.weights[{i}]";
                if (rows[i] is not JsonObject row) throw new DecodeException(SnapshotDecodeFailure.WrongType, at);
                AddField(row, at, "hexed", false);
                AddField(row, at, "unknownDescription", 0);
            }
        },
        // ARC-RENDER-4176 (schema 110): the NPCs whose body art the wield hooks wrote; an older save holds none (it kept no history of the slot, the map art stood).
        [109] = root => AddField(Section(root, "inventory"), "$.inventory", "npcBodyArt", new JsonArray()),
        // ARC-MAGIC-1834 (schema 111): a weight row keeps the item's spell flags and item flags (the summon's mark); an older save kept none (0, no flag set).
        [110] = root =>
        {
            var inventory = Section(root, "inventory");
            if (!inventory.TryGetPropertyValue("weights", out var node)) throw new DecodeException(SnapshotDecodeFailure.MissingField, "$.inventory.weights");
            if (node is not JsonArray rows) throw new DecodeException(SnapshotDecodeFailure.WrongType, "$.inventory.weights");
            for (var i = 0; i < rows.Count; i++)
            {
                var at = $"$.inventory.weights[{i}]";
                if (rows[i] is not JsonObject row) throw new DecodeException(SnapshotDecodeFailure.WrongType, at);
                AddField(row, at, "spellFlags", 0);
                AddField(row, at, "itemFlags", 0);
            }
        },
        // ARC-AI-5088 (schema 112): the hero says whether its critter flags 2 bit 0x01 ("item stolen", ledger PP6) is set; an older save kept none (false, the value a hero never robbed has). A save without a hero has nothing to add.
        [111] = root =>
        {
            if (!root.TryGetPropertyValue("hero", out var node)) throw new DecodeException(SnapshotDecodeFailure.MissingField, "$.hero");
            if (node is null) return;
            if (node is not JsonObject hero) throw new DecodeException(SnapshotDecodeFailure.WrongType, "$.hero");
            AddField(hero, "$.hero", "itemStolen", false);
        },
        // ARC-RENDER-5384 (schema 113): the object field npc.offset, an NPC's pixel offset. An older save holds none, which means what it meant then (the map data's offset on the map data's cell, none elsewhere).
        [112] = _ => { },
        // ARC-MAGIC-5785 (schema 114): the spell pane's chosen college. An older save did not keep it: college 0, the one the original starts on.
        [113] = root => AddField(root, "$", "spellCollege", 0),
        // ARC-WORLD-5697: a save without the hero's pixel offset stands the hero on its tile's centre, as it did.
        [114] = root => AddField(root, "$", "heroOffset", null),
        // The NPCs that wore a light item. An older save kept no such history: none, so the light of the map data stands as it did (ARC-RENDER-6242, schema 116).
        [115] = root => AddField(Section(root, "inventory"), "$.inventory", "npcWornLight", new JsonArray()),
        // Schema 117: the hero's key list becomes a key ring item (ARC-WORLD-6249). The ring is a new made item of the installation's one ring prototype with the same numbers in the same order; without a grid row it takes the first free place of
        // the bag at the restore, and waits outside it while there is none (its keys open and are listed all the same). Its weight comes with the prototype weights. A list without a key becomes nothing: that hero holds no ring yet, as in the original.
        [116] = root =>
        {
            if (Take(Section(root, "story"), "$.story", "heroKeys") is not JsonArray keys) throw new DecodeException(SnapshotDecodeFailure.WrongType, "$.story.heroKeys");
            var inventory = Section(root, "inventory");
            if (!inventory.TryGetPropertyValue("weights", out var node)) throw new DecodeException(SnapshotDecodeFailure.MissingField, "$.inventory.weights");
            if (node is not JsonArray rows) throw new DecodeException(SnapshotDecodeFailure.WrongType, "$.inventory.weights");
            for (var i = 0; i < rows.Count; i++) AddField(rows[i] as JsonObject ?? throw new DecodeException(SnapshotDecodeFailure.WrongType, $"$.inventory.weights[{i}]"), $"$.inventory.weights[{i}]", "keyId", null);
            var rings = new JsonArray();
            if (keys.Count > 0)
            {
                if (!inventory.TryGetPropertyValue("made", out var madeNode)) throw new DecodeException(SnapshotDecodeFailure.MissingField, "$.inventory.made");
                if (madeNode is not JsonArray made) throw new DecodeException(SnapshotDecodeFailure.WrongType, "$.inventory.made");
                var ring = SessionMadeItem.EntityOf(UnusedMadeNumber(root, inventory));
                made.Add(new JsonObject { ["entity"] = ring, ["type"] = "KeyRing", ["prototype"] = 13081, ["name"] = 4800, ["description"] = 13061, ["complexity"] = 0 });
                rings.Add(new JsonObject { ["entity"] = ring, ["keys"] = keys });
            }
            AddField(inventory, "$.inventory", "keyRings", rings);
        },
    };

    // One past every made number the save names anywhere (an item, a destroyed one, a record or a discarded one).
    private static int UnusedMadeNumber(JsonObject root, JsonObject inventory)
    {
        var highest = inventory["lastDiscardedMade"] is JsonValue kept && kept.TryGetValue<int>(out var discarded) ? discarded : 0;
        void Look(string? text) { if (text is not null && SessionMadeItem.Number(text) is { } number) highest = Math.Max(highest, number); }
        void Walk(JsonNode? node)
        {
            if (node is JsonArray list) foreach (var item in list) Walk(item);
            else if (node is JsonObject row) foreach (var (name, value) in row) { Look(name); Walk(value); }
            else if (node is JsonValue leaf && leaf.TryGetValue<string>(out var text)) Look(text);
        }
        Walk(root);
        return highest == int.MaxValue ? throw new DecodeException(SnapshotDecodeFailure.OutOfRange, "$.inventory.made") : highest + 1;
    }

    /// <summary>The schemas with an upgrade step to the next one, ascending: every schema from
    /// <see cref="OldestReadableSchemaVersion"/> up to the one before the current.</summary>
    internal static IReadOnlyList<int> UpgradableSchemaVersions => UpgradeSteps.Keys.Order().ToArray();

    // The schema of a snapshot this build upgrades, or null (the current schema, or a text the strict decode refuses as it is).
    private static int? UpgradableVersion(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object &&
        root.TryGetProperty("format", out var format) && format.ValueKind == JsonValueKind.String && format.ValueEquals(Format) &&
        root.TryGetProperty("schemaVersion", out var schema) && schema.ValueKind == JsonValueKind.Number &&
        schema.TryGetInt32(out var version) && version >= OldestReadableSchemaVersion && version < GameSessionSnapshot.CurrentSchemaVersion
            ? version : null;

    // The text of `version` upgraded to the current schema, or the failure that stops it.
    private static string Upgrade(string text, int version)
    {
        JsonObject root;
        try
        {
            root = JsonNode.Parse(text, null, new JsonDocumentOptions
            {
                MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow,
            }) as JsonObject ?? throw new DecodeException(SnapshotDecodeFailure.WrongType, "$");
            for (var from = version; from < GameSessionSnapshot.CurrentSchemaVersion; from++)
            {
                if (!UpgradeSteps.TryGetValue(from, out var step)) throw new DecodeException(SnapshotDecodeFailure.UnsupportedSchema, "$.schemaVersion");
                step(root);
                root["schemaVersion"] = from + 1;
            }
            return root.ToJsonString();
        }
        // A lone UTF-16 surrogate escaped in a string has no string value to write back.
        catch (Exception e) when (e is JsonException or InvalidOperationException) { throw new DecodeException(SnapshotDecodeFailure.MalformedJson, "$"); }
        // The document parsed already, so this is a repeated property name in an object a step unpacked (the root or a section it
        // extends, or a row whose fields it reads), which the node tree refuses as it is built; a repeat elsewhere passes through to the strict decode and its path.
        catch (ArgumentException) { throw new DecodeException(SnapshotDecodeFailure.DuplicateField, "$"); }
    }

    private static JsonObject Section(JsonObject root, string name)
    {
        if (!root.TryGetPropertyValue(name, out var section)) throw new DecodeException(SnapshotDecodeFailure.MissingField, "$." + name);
        return section as JsonObject ?? throw new DecodeException(SnapshotDecodeFailure.WrongType, "$." + name);
    }

    // Removes a field the older schema must carry and hands it back, detached, for a step that moves it.
    private static JsonNode? Take(JsonObject section, string path, string name)
    {
        if (!section.TryGetPropertyValue(name, out var value)) throw new DecodeException(SnapshotDecodeFailure.MissingField, $"{path}.{name}");
        section.Remove(name);
        return value;
    }

    private static void AddField(JsonObject section, string path, string name, JsonNode? value)
    {
        if (section.ContainsKey(name)) throw new DecodeException(SnapshotDecodeFailure.UnknownField, $"{path}.{name}");
        section.Add(name, value);
    }
}
