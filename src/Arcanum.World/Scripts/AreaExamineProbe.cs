// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
namespace Arcanum.World;

/// <summary>ARC-DEV-3728: <see cref="AreaUseScriptHost.ProbeExamine"/>'s answer: the examine script's number, whether the dispatcher's answer is "skip default", whether a run would change nothing in the game (no draw and no effect
/// but printed lines) and whether the script drew from the generator. <paramref name="Skips"/> is what <see cref="AreaUseScriptHost.RunExamine"/> then answers only for a run that changes nothing: a draw may turn the answer, and
/// the run of a script with effects may be rejected (the object is then described).</summary>
public sealed record AreaExamineProbe(int Script, bool Skips, bool ChangesNothing, bool Drew)
{
    /// <summary>ARC-DEV-3728, ARC-DEV-3782: the check's choice for the body; <paramref name="scriptRun"/> says that a hover already ran <see cref="Script"/> to a skip default.
    /// A script that drew is passed over whatever the probe answered: the real draw may turn the answer, and it moves the generator.</summary>
    public AreaExamineChoice Choose(bool scriptRun) => Drew || Skips && !ChangesNothing ? AreaExamineChoice.PassedOver
        : Skips && scriptRun ? AreaExamineChoice.Skipping : AreaExamineChoice.Hover;
}
