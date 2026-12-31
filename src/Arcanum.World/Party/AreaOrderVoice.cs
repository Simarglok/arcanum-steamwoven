using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Party;

namespace Arcanum.World;

/// <summary>An order as the hero says it: the request to send and the text the hero is heard to say, or why nothing goes out (<see cref="Request"/> is null).</summary>
/// <param name="Text">What the bubble over the hero shows; empty when the player's files have no text for the order (then there is no bubble).</param>
public sealed record AreaSpokenOrder(CompanionOrderRequest? Request, string Text, string Refusal = "");

/// <summary>
/// The one entry of the hero's orders (0x4C2F00 into the head of 0x4C31A0): a typed line, a key's preset and a portrait menu's row are all one text, which passes the sleeping
/// speech filter (<see cref="SleepSpeechFilter"/>) and is said by the hero before anybody reads it. An awake hero's preset or row goes on as it came, with its text only said. An unconscious or sleeping hero's preset or row becomes the text
/// the original would send and is read as a typed one, so a preset (its <c>#</c> stays) gives each follower in reach an order of no type, and a row's text names nobody.
/// Holds the player's order words and the filter with its one counter, both read at the first need and kept for the module; used from the host's own thread only.
/// </summary>
public sealed class AreaOrderVoice
{
    private readonly Func<string, (AreaBroadcastKeywordsStatus Status, BroadcastKeywords? Keywords, string Detail)> _loadKeywords;
    private readonly Func<string, (AreaSleepFilterStatus Status, SleepSpeechFilter? Filter, string Detail)> _loadFilter;
    private readonly Action<string>? _log;
    private (string Module, (AreaBroadcastKeywordsStatus Status, BroadcastKeywords? Keywords, string Detail) Read)? _keywords;
    private (string Module, (AreaSleepFilterStatus Status, SleepSpeechFilter? Filter, string Detail) Read)? _filter;

    /// <param name="keywords">The order words of a module; none: <see cref="AreaBroadcastKeywords.Load"/>.</param>
    /// <param name="filter">The sleeping filter of a module; none: <see cref="AreaSleepSpeechFilter.Load"/>.</param>
    /// <param name="log">Told the status of each file read.</param>
    public AreaOrderVoice(Func<string, (AreaBroadcastKeywordsStatus Status, BroadcastKeywords? Keywords, string Detail)>? keywords = null,
        Func<string, (AreaSleepFilterStatus Status, SleepSpeechFilter? Filter, string Detail)>? filter = null, Action<string>? log = null)
    {
        _loadKeywords = keywords ?? AreaBroadcastKeywords.Load;
        _loadFilter = filter ?? AreaSleepSpeechFilter.Load;
        _log = log;
    }

    /// <summary>The order words of <paramref name="module"/>.</summary>
    public (AreaBroadcastKeywordsStatus Status, BroadcastKeywords? Keywords, string Detail) Keywords(string? module)
    {
        if (module is null) return (AreaBroadcastKeywordsStatus.ModuleOutsideGameRoot, null, "no module");
        if (_keywords is { } known && known.Module == module) return known.Read;
        var read = _loadKeywords(module);
        _keywords = (module, read);
        _log?.Invoke($"ARC-UI-2305 order words {read.Status} {read.Detail}");
        return read;
    }

    private (AreaSleepFilterStatus Status, SleepSpeechFilter? Filter, string Detail) Filter(string? module)
    {
        if (module is null) return (AreaSleepFilterStatus.ModuleOutsideGameRoot, null, "no module");
        if (_filter is { } known && known.Module == module) return known.Read;
        var read = _loadFilter(module);
        _filter = (module, read);
        _log?.Invoke($"ARC-WORLD-2310 sleep speech words {read.Status} {read.Detail}");
        return read;
    }

    /// <summary>The order as the hero, unconscious or sleeping or neither, says it.</summary>
    /// <param name="profile">The rules in force: whether the hero is heard to say the <c>#</c>.</param>
    /// <param name="name">The name the hero knows a follower by (a portrait's text begins with it).</param>
    public AreaSpokenOrder Speak(string? module, CompanionOrderRequest request, bool unconscious, bool sleeping, CompanionOrderRuleProfile profile, Func<string, string?> name)
    {
        ArgumentNullException.ThrowIfNull(request); ArgumentNullException.ThrowIfNull(profile); ArgumentNullException.ThrowIfNull(name);
        // F6 of the Original rules is an order to everybody of no type: only its text says that it names nobody.
        var byText = request.Addressing == CompanionOrderAddressing.Text || request is { Addressing: CompanionOrderAddressing.All, Type: CompanionOrderType.None };
        var filtered = SleepSpeechFilter.Applies(unconscious, sleeping);
        var (status, keywords, detail) = Keywords(module);
        var text = request.Addressing switch
        {
            CompanionOrderAddressing.Text => request.Text ?? "",
            CompanionOrderAddressing.Portrait => CompanionOrderRules.PortraitText(request.Clicked is { } clicked ? name(clicked) ?? "" : "", request.Label),
            _ => keywords?.EverybodyText(request.Type) ?? "",
        };
        if (!byText && !filtered) return new(request, CompanionOrderRules.SaidText(text, profile));
        if (keywords is null) return new(null, "", $"order words {status}: {detail}");
        if (filtered)
        {
            var (filterStatus, filter, filterDetail) = Filter(module);
            if (filter is null) return new(null, "", $"sleep speech words {filterStatus}: {filterDetail}");
            text = filter.Speech(text, unconscious, sleeping);
        }
        return new(request with { Type = CompanionOrderType.None, Addressing = CompanionOrderAddressing.Text, Clicked = null, Label = "", Text = text, Keywords = keywords }, CompanionOrderRules.SaidText(text, profile));
    }
}
