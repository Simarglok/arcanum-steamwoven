using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerLevelMessages.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-046 native observation on the original installation: the level texts load with every file, and an award built
    /// here (no session change: one points level, one scheme level naming a stat, a degree and the completion) goes through the
    /// production display path. The entries read the player's title, level and points formats and purchase names, not the project's
    /// labels, and each plays the level-up sound. Counts and checks only; no text is printed.</summary>
    private async Task RunAreaLevelMessageSmokeAsync()
    {
        static void Require(bool value, string why) { if (value) return; GD.Print("ARC-UI-046 level message smoke FAIL: " + why); throw new InvalidOperationException("ARC-UI-046 level message smoke: " + why); }
        var texts = LevelTexts(TimeSpan.FromSeconds(60)) ?? AreaLevelTexts.None;
        Require(texts.Missing.Count == 0, "level texts missing: " + string.Join(", ", texts.Missing));
        var scheme = new SessionLevelUpScheme(true, [new(Arcanum.Simulation.Character.AdvancementTrack.Stat, 0, 9),
            new(Arcanum.Simulation.Character.AdvancementTrack.TechDiscipline, 0, 1)], Completed: true);
        var award = new SessionExperienceAward(0, 2, 3, null, null, [new(7, 9, null), new(8, 0, scheme)]);
        await FreeVoicesAsync(2);
        var (posted, played) = (_levelMessagesPosted, _interfaceSoundsPlayed);
        ShowLevelUps(award);
        Require(_levelMessagesPosted == posted + 2, "two entries posted");
        var history = _messageLog.History;
        var (points, schemed) = (history[^2], history[^1]);
        string Text(string path, int number) => texts.Text(path, number) ?? throw new InvalidOperationException($"ARC-UI-046 level message smoke: {path} {number} missing");
        Require(points.Title == Text(AreaLevelTexts.InterfacePath, AreaLevelMessages.TitleMessage)
            && points.Line == AreaLevelMessages.Format(Text(AreaLevelTexts.InterfacePath, AreaLevelMessages.LevelMessage), 7)
            && points.Detail == AreaLevelMessages.Format(Text(AreaLevelTexts.InterfacePath, AreaLevelMessages.PointsMessage), 9)
            && !points.Line.Contains("%d") && !points.Detail.Contains("%d"), "the points entry reads the player's title and formats");
        Require(schemed.Detail.StartsWith(Text(AreaLevelTexts.LevelPath, AreaLevelMessages.SchemeMessage), StringComparison.Ordinal)
            && schemed.Detail.Contains(Text(AreaLevelTexts.StatPath, 0) + " 9, ", StringComparison.Ordinal)
            && schemed.Detail.Contains(Text(AreaLevelTexts.TechPath, 0) + " " + Text(AreaLevelTexts.TechPath, AreaLevelMessages.FirstDegreeName + 1), StringComparison.Ordinal)
            && schemed.Detail.EndsWith(" " + Text(AreaLevelTexts.LevelPath, AreaLevelMessages.CompletedMessage), StringComparison.Ordinal)
            && _messageLog.Shown == schemed && schemed.Scheme, "the scheme entry names the player's texts and is shown");
        Require(_audio is null || _interfaceSoundsPlayed == played + 2, "each entry played the level-up sound: " + _cueNotice + BusyVoices());
        // The entries were built here: the window empties so later stages see none of them.
        var shownHistory = history.Count;
        ClearLevelMessages();
        GD.Print("ARC-UI-046 native-smoke level message PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            Entries = 2, Missing = texts.Missing.Count, Sounds = _interfaceSoundsPlayed - played, History = shownHistory, Parity = "NOT_VERIFIED" }));
        await RunAreaEncumbranceSmokeAsync(texts);
    }

    /// <summary>ARC-WORLD-087 native observation: the hero's effect tables hold effect 158 as a rule the session admits with a speed change
    /// (stat 11), each level's message (<c>mes\critter.mes</c> 11..17) is the player's text, and an entry goes through the production
    /// window path. Counts and checks only; no text is printed.</summary>
    private async Task RunAreaEncumbranceSmokeAsync(AreaLevelTexts texts)
    {
        static void Require(bool value, string why) { if (value) return; GD.Print("ARC-WORLD-087 encumbrance smoke FAIL: " + why); throw new InvalidOperationException("ARC-WORLD-087 encumbrance smoke: " + why); }
        if (_areaEffectRules is null || _areaSession is null) { GD.Print("ARC-WORLD-087 native-smoke encumbrance SKIP no hero tables or session"); return; }
        var rule = _areaEffectRules(Arcanum.Simulation.Items.CarryRules.EffectNumber);
        Require(rule is not null, "effect 158 missing");
        var definition = SessionEffectDefinition.FromRule(rule!);
        Require(definition.Changes.Any(c => c.Kind == Arcanum.Data.Characters.EffectAttributeKind.Stat && c.Attribute == 11), "effect 158 changes the speed");
        _areaSession!.AttachEncumbranceEffect(definition);
        // ARC-WORLD-5360: the session has the tables' rules for the effects NPCs store.
        Require(_areaSession.NpcEffectRules?.Invoke(definition.Number) is { } stored && stored.SameAs(definition), "the session holds the rules of the NPCs' stored effects");
        var lines = Enumerable.Range(0, Arcanum.Simulation.Items.CarryRules.Levels).Count(level => texts.Text(AreaLevelTexts.CritterPath, AreaLevelMessages.EncumbranceMessage + level) is not null);
        Require(lines == Arcanum.Simulation.Items.CarryRules.Levels, $"critter.mes level lines {lines}/7");
        await FreeVoicesAsync();
        var played = _interfaceSoundsPlayed;
        PostMessage(AreaLevelMessages.Encumbrance(4, texts), "encumbrance");
        Require(_messageLog.Shown is { Kind: AreaMessageKind.Message } shown && shown.Title == texts.Text(AreaLevelTexts.CritterPath, AreaLevelMessages.EncumbranceMessage + 4),
            "the level-4 entry is shown");
        Require(_audio is null || _interfaceSoundsPlayed == played + 1, "the message entry played its sound (3004): " + _cueNotice + BusyVoices());
        ClearLevelMessages();
        GD.Print("ARC-WORLD-087 native-smoke encumbrance PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            Changes = definition.Changes.Length, Lines = lines, Level = _areaSession.QueryHeroCarry()?.Level, Parity = "NOT_VERIFIED" }));
    }
}
