using System.Globalization;
using Arcanum.Session;
using Arcanum.Simulation.Skills;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the player is told before an attempt at a pocket and after it.</summary>
public static class PadPocketWords
{
    /// <summary>The text of the question before an attempt.</summary>
    /// <param name="chance">Null where the rules tell nothing ahead.</param>
    /// <param name="units">How much of coins or ammunition lies there.</param>
    /// <param name="points">What the attempt costs in a round; null outside of one.</param>
    public static string Question(SessionActionChance? chance, PickPocketItemKind kind, int units, int? points)
    {
        List<string> lines = ["One attempt."];
        if (kind != PickPocketItemKind.Item && PickPocketRules.Amount(kind, Math.Max(0, units)) is var most && most < units) lines[0] = string.Create(CultureInfo.InvariantCulture, $"One attempt, for {most} of {units}.");
        if (points is { } cost) lines[0] += string.Create(CultureInfo.InvariantCulture, $" It takes {cost} points, the way there more.");
        if (chance?.Chance is { } success) lines.Add($"The chance: {PadChanceWords.Of(success)}");
        if (chance?.Noticed is { } noticed) lines.Add($"To be noticed: {PadChanceWords.Of(noticed)}");
        if (chance?.Noticed is not { Word: ActionChanceWord.Never }) lines.Add("If it is noticed, it may come to a fight.");
        return string.Join("\n", lines);
    }

    /// <summary>What came of an attempt; null: it was not made, because the hero could not reach the victim, one of the two is dead or he turned to something else.</summary>
    /// <param name="victim">The name of the one whose pocket it is.</param>
    public static string Outcome(SessionPickPocketResult? result, bool plant, string name, string victim)
    {
        if (result is null) return $"The attempt was not made: {name} {Stays(plant)}";
        if (result.Disposition == GameSessionDisposition.Rejected) return result.Failure switch
        {
            GameSessionFailure.PickPocketOutOfTurn when result.Charge is not null => "Too few points: nothing was tried, and your turn is over",
            GameSessionFailure.PickPocketOutOfTurn => "It is not your turn: nothing was tried",
            GameSessionFailure.ItemNotAvailable => $"{name} is no longer there",
            GameSessionFailure.InvalidPickPocketVictim or GameSessionFailure.PickPocketUnavailable => Outcome(null, plant, name, victim),
            _ => $"{name} cannot change hands",
        };
        var what = result.Moved > 1 ? string.Create(CultureInfo.InvariantCulture, $"{name} ({result.Moved})") : name;
        var words = result switch
        {
            { Noticed: true } => $"{victim} noticed it: {name} {Stays(plant)}",
            { Moved: > 0 } => (plant ? $"Nobody noticed: you planted {what}" : $"Nobody noticed: you took {what}") + (result.Move is { OnTile: true } ? ". It lies on the ground" : string.Empty),
            // The skill did it, but the thing had nowhere to go or did not let itself be moved.
            { Check.Success: true } => $"Nobody noticed, but {name} {Stays(plant)}: {Why(result.Move)}",
            _ => $"It did not work, and nobody noticed: {name} {Stays(plant)}",
        };
        return result.Move is { } move ? PadExchangeWords.WithPrinted(words, Noted(move)) : words;
    }

    private static string Stays(bool plant) => plant ? "stays with you" : "stays there";

    private static string Why(InventoryMutationResult? move) => move?.Verdict switch
    {
        SessionInsertVerdict.TooHeavy => "too heavy",
        SessionInsertVerdict.NoRoom => "no room",
        _ => "it cannot change hands",
    };

    private static AreaMoveAnswers Noted(InventoryMutationResult move)
    {
        var answers = new AreaMoveAnswers();
        answers.Note(move);
        return answers;
    }
}
