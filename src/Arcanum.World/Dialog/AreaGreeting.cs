using Arcanum.Data;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Data.Reputations;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Reaction;
using Arcanum.Simulation.Reputation;

namespace Arcanum.World;

public enum AreaGreetingTextsStatus { Ready, StackFailed, FilesFailed, ReputationsFailed }

/// <summary>The texts every greeting of a module reads, or why they could not be read (the greeting then stays a frontier).</summary>
public sealed record AreaGreetingTexts(AreaGreetingTextsStatus Status, GeneratedDialogFiles? Files, IReadOnlyList<MesFile?> ReputationLines, string Detail,
    SkillTexts? Skills = null, IReadOnlyList<MesFile?>? RumorLines = null, QuestReplyTable? QuestReplies = null, WorldAreaTable? Areas = null, Arcanum.Data.Written.WrittenTexts? Written = null)
{
    /// <summary>ARC-SCRIPT-1150: a skill's name for the trainer's menu (<c>skill.mes</c> message 0..11 basic, 12..15 tech), or null when the file is not loaded
    /// or does not hold it.</summary>
    public string? SkillName(int skill)
    {
        if (Skills is null || skill is < 0 or >= SkillTexts.BasicSkills + SkillTexts.TechSkills) return null;
        var message = skill < SkillTexts.BasicSkills ? Skills.BasicName(skill) : Skills.TechName(skill - SkillTexts.BasicSkills);
        if (message is null) return null;
        var decoded = MesText.Decode(message, AreaHoverIndex.TextProfile);
        return decoded.Status == MesDecodeStatus.Decoded ? decoded.Text : null;
    }

    /// <summary>
    /// ARC-WORLD-058: the module's generated-dialog files (<see cref="GeneratedDialogFiles.Load"/>) and its four reputation
    /// greeting files (<see cref="ReputationTable.Load"/>, which reads them only after the reputation rules and names) through
    /// the content stack of <paramref name="plan"/>, the one the area's scripts are read from. Universal: any module.
    /// </summary>
    public static AreaGreetingTexts Load(ContentMountPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var opened = ContentStack.OpenShared(plan);
        if (opened.Status != ContentStackStatus.Ready) return new(AreaGreetingTextsStatus.StackFailed, null, [], opened.Status.ToString());
        using var stack = opened.Stack!;
        var files = GeneratedDialogFiles.Load(stack);
        if (files.Files is null) return new(AreaGreetingTextsStatus.FilesFailed, null, [], $"{files.Status} {files.Path} {files.Read} {files.Parse?.Status}");
        var reputations = ReputationTable.Load(stack);
        if (reputations.Table is null)
            return new(AreaGreetingTextsStatus.ReputationsFailed, null, [], $"{reputations.Status} {reputations.Path} {reputations.Read} {reputations.Parse?.Status}");
        // ARC-SCRIPT-1150: the skill names of the trainer's menu; a file that does not load only leaves the t: reply blocked.
        var skills = SkillTexts.Load(stack);
        // ARC-SCRIPT-1304: the four rumor files of the r: reply's tale; a file that is absent or unusable leaves its rumors without a text.
        var rumors = RumorSpeechTexts.Load(stack);
        // ARC-SCRIPT-1533: the area table of the d: and x: replies (names and locations, 0x4CAE90, 0x4CAED0); a table that does not load only leaves those replies blocked.
        var areas = WorldAreaTable.Open(stack);
        // ARC-UI-1739: the newspaper file's headlines of the vendor's p: reply; a file that does not load only leaves headlines empty (the texts of the other written kinds are the reading window's).
        var written = Arcanum.Data.Written.WrittenTexts.Open(stack);
        // ARC-SCRIPT-1532: the module's quest rules table of the q: reply (read at module load, as the quest experience levels are); a table that is absent or unusable only leaves the q: reply a frontier.
        var questFile = AreaStartingHero.Table(stack, AreaStartingHero.QuestLevelsPath, ContentLoadPhase.ModuleLoaded, required: false, out _);
        var questReplies = questFile is null ? null : QuestReplyTable.Read(questFile).Table;
        return new(AreaGreetingTextsStatus.Ready, files.Files, reputations.Table.Greetings,
            $"{GeneratedDialogFiles.Count - files.Files.Absent.Count} generated-dialog files, {reputations.Table.Greetings.Count(file => file is not null)} reputation greeting files, "
            + $"{rumors.Files.Count(file => file is not null)} rumor files{(rumors.Failures.Count == 0 ? string.Empty : $" ({rumors.Failures.Count} unusable)")}",
            skills.Texts, rumors.Files, questReplies, areas.Status == WorldAreaTableStatus.Read ? areas.Table : null, written);
    }
}

/// <summary>
/// ARC-WORLD-058: the greeting seam of one AREA speaker over the game session. The NPC's facts are its stored fields
/// (<see cref="CombatFieldReader"/>: base stats gender 26, race 27 and intelligence 4 for the dumb test, social class); the
/// PC's are the conversation's PC facts; the category is the speaker's effective reaction (<see cref="ReactionRules.Category"/>)
/// and met before the session's. The states are "NPC down" (the session's dead test, <see cref="GameSessionOwner.QueryNpcDeadByLife"/>, 0x45D8D0), "surrendered" (its danger state, 0x4AF210) and the
/// player's (<see cref="PlayerStates"/>). The NPC is led by the PC
/// (the barter phrase, ARC-SCRIPT-043) when it follows the PC (<see cref="AreaConversationState.Follows"/>). The override dialog is
/// the DLG of the script at the speaker's SAP key 31 (<see cref="ScriptContent.Dialog"/>). Rolls are the session's
/// labelled rolls (<c>dialog.greeting.line</c>, <c>dialog.greeting.reputation</c>, <c>dialog.greeting.pick</c>, and
/// <c>dialog.phrase.line</c> for a Player option's phrase) and the
/// rules the session's current dialog profile.
/// </summary>
public sealed class AreaGreeting : IDialogGreetingPort
{
    /// <summary>The NPC's override script point (the original reads element 31 of the scripts field, 0x418870).</summary>
    public const int OverrideScriptPoint = 31;

    private readonly GameSessionOwner _session;
    private readonly AreaSpeaker _speaker;
    private readonly AreaConversationState _state;
    private readonly DialogPcSource _pc;
    private readonly DialogGreetingSources _sources;

    public AreaGreeting(GameSessionOwner session, AreaSpeaker speaker, AreaConversationState state, DialogPcSource pc, AreaGreetingTexts texts,
        DlgDocument? overrides)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _speaker = speaker ?? throw new ArgumentNullException(nameof(speaker));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _pc = pc ?? throw new ArgumentNullException(nameof(pc));
        ArgumentNullException.ThrowIfNull(texts);
        if (texts.Files is null) throw new ArgumentException("The greeting texts did not load.", nameof(texts));
        _sources = new(texts.Files, texts.ReputationLines, overrides, texts.RumorLines);
        OverrideScriptNumber = overrides is null ? null : OverrideScript(speaker);
    }

    /// <summary>Whether the PC leads a summoned creature that is no familiar and no animal (<see cref="AreaUseScriptHost.HasBadAssociates"/>, the one test the scripts ask too); null, or a null answer, reads as none.</summary>
    public Func<bool?>? BadAssociates { get; init; }

    /// <summary>The armour part of the art the PC is shown with (<see cref="AreaHeroWearArt.ArmorPart"/>); null, or a null answer, reads as neither of the two parts the greeting asks for.</summary>
    public Func<int?>? PcArtCode { get; init; }

    /// <summary>The NPC's override dialog, or null without one.</summary>
    public DlgDocument? Overrides => _sources.Overrides;

    /// <summary>The script number of <see cref="Overrides"/> (its voices are numbered by it), or null.</summary>
    public int? OverrideScriptNumber { get; }

    /// <summary>
    /// ARC-AI-1640 (VB4-1/-2/-4): the voice identity a line of <paramref name="origin"/> carries: an override line speaks with its own record's voice (the script number and the number of the record's condition
    /// field), every other origin, a record this dialog lacks and a missing line have none (-1), as the comment builders write their voice id beside the text.
    /// </summary>
    public int OverrideVoice(DialogLineOrigin? origin) => origin is { Kind: DialogLineOriginKind.Override } line && Overrides is { } overrides && OverrideScriptNumber is { } script
        && overrides.TryGetRecord(line.Number, out var own) && own is not null
        ? Arcanum.Data.Audio.SoundCatalog.SpeechIdentity(script, Arcanum.Data.Audio.SoundCatalog.SpeechConditionField(own.Condition.Bytes)) : -1;

    /// <summary>The override script of a speaker: its SAP key 31 attachment's script number, or null without one.</summary>
    public static int? OverrideScript(AreaSpeaker speaker)
    {
        ArgumentNullException.ThrowIfNull(speaker);
        var scripts = speaker.Row.EffectiveFields.SingleOrDefault(field => field.Slot == 31);
        var element = scripts?.Elements.SingleOrDefault(candidate => candidate.Key == OverrideScriptPoint);
        return element is { Words.Count: 3 } && element.Words[2] is > 0 and <= 99999 ? (int)element.Words[2] : null;
    }

    public DialogRuleProfile Rules => _session.Rules.Dialog;

    public DialogGreetingFacts? Facts(DialogReactionQuery query)
    {
        var entity = AreaConversationState.EntityId(_speaker.Row);
        // The direct leader (0x45DE00) is the barter phrase's and the directions'; the top of the chain (0x45DDA0) the generic greeting's.
        var direct = _state.Follows(_speaker.Index);
        // ARC-MAGIC-1551: the base stats a TraitIdx spell wrote into the NPC (gender, intelligence, race) lie over its stored ones.
        var fields = AreaWrittenCritterFields.Read(_session, _speaker.Row);
        return FactsFor(fields, AreaWrittenCritterFields.Intelligence(_session, _speaker.Row, fields), _pc.Now, _state.Reaction(_speaker.Index), _state.MetBefore(_speaker.Index),
            _session.QueryNpcDeadByLife(entity)) is { } facts
            ? facts with { NpcLedByPc = direct, NpcChainEndsAtPc = direct || _session.QueryPcLeader(entity) is not null, States = facts.States | PlayerStates(_session, BadAssociates?.Invoke(), PcArtCode?.Invoke()) | (_session.QueryDanger(entity).State == Arcanum.Simulation.Ai.DangerState.Surrender ? DialogGreetingStates.NpcSurrendered : DialogGreetingStates.None) } : null;
    }

    /// <summary>
    /// The states of the player the greeting builder 0x419260 asks for: a bad associate (0x45F460), the spell flags of the PC (object field 0x14: invisible 0x1, one of the four elemental bodies 0x3C,
    /// polymorphed 0x20000, shrunk 0x80000), whoever cast the spell, and the armour part of its current art (0x504030: 0 bare, 7 the barbarian's). The order and the lines are the builder's (<see cref="DialogGreeting"/>).
    /// </summary>
    public static DialogGreetingStates PlayerStates(GameSessionOwner session, bool? badAssociates, int? artCode)
    {
        ArgumentNullException.ThrowIfNull(session);
        var spell = session.QueryObjectFlags(SessionSpellCaster.Hero).Spell(0);
        DialogGreetingStates Flag(int bits, DialogGreetingStates state) => (spell & bits) != 0 ? state : DialogGreetingStates.None;
        return (badAssociates == true ? DialogGreetingStates.BadAssociates : DialogGreetingStates.None)
            | Flag(SessionSpellCaster.InvisibleSpellFlag, DialogGreetingStates.PcInvisible)
            | Flag(WalkPaces.ElementalBodySpellFlags, DialogGreetingStates.PcElementalBody)
            | Flag(SessionSpellCaster.PolymorphedSpellFlag, DialogGreetingStates.PcPolymorphed)
            | Flag(SessionSpellCaster.ShrunkSpellFlag, DialogGreetingStates.PcShrunk)
            | artCode switch { 0 => DialogGreetingStates.PcArtCodeZero, 7 => DialogGreetingStates.PcArtCodeSeven, _ => DialogGreetingStates.None };
    }

    /// <summary>The greeting facts of an NPC's stored fields (null when they are not an NPC's), its effective intelligence now
    /// (<see cref="AreaWrittenCritterFields.Intelligence"/>; dumb at 4 or less, 0x45FC00), the PC's facts, the NPC's effective
    /// reaction, met before and whether it is dead: base stats gender 26 (1 male) and race 27, and the social class.</summary>
    public static DialogGreetingFacts? FactsFor(CombatFields? fields, int? intelligence, DialogPcFacts pc, int reaction, bool metBefore, bool dead)
    {
        ArgumentNullException.ThrowIfNull(pc);
        if (intelligence is not { } now || fields is not { Critter: { } critter, Npc: { } npc } || critter.BaseStats.Count != CombatFieldReader.BaseStats) return null;
        var stats = critter.BaseStats;
        return new(stats[GenderStat] == (int)Arcanum.Simulation.Character.CharacterGender.Male, pc.Gender == DialogPcGender.Male,
            now <= DumbIntelligence, npc.SocialClass, stats[RaceStat], pc.Race, (DialogReactionCategory)ReactionRules.Category(reaction),
            metBefore, dead ? DialogGreetingStates.NpcDown : DialogGreetingStates.None);
    }

    private const int IntelligenceStat = 4, GenderStat = 26, RaceStat = 27, DumbIntelligence = 4;

    /// <summary>
    /// ARC-AI-2114: the listener's facts of a line whose listener is an NPC (the guard witness's shout is said to the actor, which can be a follower of the PC): its gender (stat 26), race (27) and intelligence (4) from its
    /// fields, as the plain NPC line generator reads the listener's gender (stat 26 of the listener object, never the PC's). Null when the fields are not an NPC's critter stats.
    /// </summary>
    /// <remarks>The generator is 0x418780. No generated line of an NPC asks for its listener's intelligence (0x418480 and 0x4185F0 ask the dumb test on the speaker), so the stored one stands here.</remarks>
    public static DialogPcFacts? ListenerFacts(CombatFields? fields)
    {
        if (fields?.Critter is not { } critter || critter.BaseStats.Count != CombatFieldReader.BaseStats) return null;
        var stats = critter.BaseStats;
        return new(stats[GenderStat] == (int)Arcanum.Simulation.Character.CharacterGender.Male ? DialogPcGender.Male : DialogPcGender.Female, stats[IntelligenceStat],
            stats[IntelligenceStat] <= DumbIntelligence, stats[RaceStat]);
    }

    public DialogGreetingSources Sources(DialogReactionQuery query) => _sources;

    public IReadOnlyList<int> ReputationCandidates(DialogReactionQuery query, DialogReactionCategory category)
    {
        var (origin, faction) = AreaConversationHost.Scope(_speaker.Row, _session);
        return ReputationRules.GreetingCandidates(_session.HeldReputations(), _session.Reputations, origin, faction, (ReactionCategory)category);
    }

    public int? Roll(DialogGreetingRoll roll, int min, int max) => _session.Roll(roll switch
    {
        DialogGreetingRoll.Line => "dialog.greeting.line",
        DialogGreetingRoll.ReputationChance => "dialog.greeting.reputation",
        DialogGreetingRoll.Phrase => "dialog.phrase.line",
        DialogGreetingRoll.Rumor => "dialog.rumor.pick",
        _ => "dialog.greeting.pick",
    }, min, max).Roll?.Value;
}
