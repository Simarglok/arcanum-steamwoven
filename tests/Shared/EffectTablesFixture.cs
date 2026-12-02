using Arcanum.Data.Messages;

namespace Arcanum.Data.Characters;

/// <summary>
/// Reads effect <c>number</c> as the source's tables hold it after the module is loaded (ARC-WORLD-035): 0..49 from the
/// module's <c>rules\gameeffect.mes</c> (<c>module</c>; null when the module has none), 50..399 from <c>effects</c>. A number
/// with no entry has no changes, as in the source. For the real-data checks.
/// </summary>
internal static class EffectTablesFixture
{
    public static EffectRuleRead ReadAny(MesFile effects, MesFile? module, int number)
    {
        ArgumentNullException.ThrowIfNull(effects);
        if (number is < 0 or > EffectRules.LastNumber) return new(EffectRuleStatus.OutOfRange, null);
        if (number >= EffectRules.FirstNumber) return EffectRules.Read(effects, number);
        if (module?.Find(number) is not { } message) return new(EffectRuleStatus.Parsed, new(number, false, []));
        var status = EffectRules.Parse(message.Bytes.Span, out var changes);
        return status == EffectRuleStatus.Parsed ? new(status, new(number, true, changes)) : new(status, null);
    }
}
