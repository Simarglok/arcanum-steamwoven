using Arcanum.Simulation.Equipment;

namespace Arcanum.Session;

/// <summary>What happened to one slot of a best-items call while it is being decided (<see cref="SessionEquipBestStep"/> when it is over).</summary>
internal sealed class EquipBestStepRecord(EquipmentSlot slot)
{
    internal string? TakenOff { get; set; }
    internal string? Wielded { get; set; }
    internal EquipmentRefusal Refusal { get; set; }
    internal SessionInsertVerdict? Verdict { get; set; }
    internal string? Unsupported { get; set; }
    internal GameSessionFailure Failure { get; set; }
    internal bool Happened => TakenOff is not null || Wielded is not null || Refusal != EquipmentRefusal.None || Verdict is not null || Unsupported is not null;
    internal SessionEquipBestStep Capture() => new(slot, TakenOff, Wielded, Refusal, Verdict) { Unsupported = Unsupported, Failure = Failure };
}
