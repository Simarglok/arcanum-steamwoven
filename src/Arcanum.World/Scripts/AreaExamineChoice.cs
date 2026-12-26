// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
namespace Arcanum.World;

/// <summary>ARC-DEV-3782: what the hover-window check does with a probed body (<see cref="AreaExamineProbe.Choose"/>): <see cref="Hover"/> it; leave it as <see cref="Skipping"/> (it answers skip default and its script was already run once);
/// or leave it <see cref="PassedOver"/>, its real answer not known and its script not run for it (the run would draw, or has effects besides printed lines).</summary>
public enum AreaExamineChoice { Hover, Skipping, PassedOver }
