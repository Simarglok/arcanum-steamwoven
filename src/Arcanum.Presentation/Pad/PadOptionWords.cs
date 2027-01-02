namespace Arcanum.Presentation.Pad;

/// <summary>What each line of the options does, in one sentence, as in the prototype.</summary>
internal static class PadOptionWords
{
    public static string Of(AreaOption option) => option switch
    {
        AreaOption.Difficulty => "How hard foes strike and how much they bear.",
        AreaOption.ViolenceFilter => "Less blood.",
        AreaOption.DefaultCombatMode => "How a fight begins. It can be changed in the fight.",
        AreaOption.AutoAttack => "The hero goes on striking until the foe is down.",
        AreaOption.AutoSwitchWeapons => "Takes the next weapon when one breaks or has no shots left.",
        AreaOption.AlwaysRun => "The hero runs without the stick at its end.",
        AreaOption.FollowerSkills => "A companion who is better at it picks the lock for you.",
        AreaOption.Rules => "Steamwoven mends what was broken in the original; Original keeps it as it was.",
        AreaOption.Brightness => "Of the whole picture.",
        AreaOption.TextDuration => "How long words stay over a head.",
        AreaOption.Floats => "What rises over a head in a fight.",
        AreaOption.FloatSpeed => "How fast it rises.",
        AreaOption.CombatTaunts => "What fighters call to each other.",
        AreaOption.Effects => "Steps, blows and doors.",
        AreaOption.Voice => "What people say aloud.",
        AreaOption.Music => "The string quartet.",
        AreaOption.EvidenceLog => "Writes down what the pad does, for a test.",
        AreaOption.ControlScheme => "What a pad in the hand plays with.",
        AreaOption.PromptStyle => "The signs of the buttons.",
        AreaOption.PadPause => "The world stands still under a page.",
        AreaOption.PadHolds => "LT held, or pressed once to open and once to close.",
        AreaOption.LeftDeadzone => "How far the left stick leans before it counts.",
        AreaOption.RightDeadzone => "How far the right stick leans before it counts.",
        AreaOption.LeftSensitivity or AreaOption.RightSensitivity => "How fast it answers.",
        AreaOption.PadText => "The size of all words of this interface.",
        AreaOption.PadMargin => "Keeps the edge free, where a television hides it.",
        AreaOption.PadGait => "The hero runs when the stick is at its end, or after it was pressed.",
        AreaOption.AnswersWait => "For so long after a new line no answer is taken.",
        AreaOption.NearSlots => "When the four slots are on the screen.",
        AreaOption.EmptySlots => "How long a slot or a place for an active spell with nothing in it is seen.",
        AreaOption.StickWay => "The eight ways of the original, or wherever the stick points.",
        AreaOption.PadTheme => "The look of these pages.",
        _ => string.Empty,
    };
}
