namespace Arcanum.World;

/// <summary>
/// The layers a view of the world is drawn in, from the lowest up, each with its number of commands: the ground, the black masks of covered tiles, what lies under all, the low ring, the bodies that lie flat, the shadows, then the standing
/// bodies with the trees and walls among them, the lit second draw of the hovered thing, the low ring where it is raised, the ring over all bodies, and the roofs. The marks of a fight lie right over the shadows
/// (<see cref="Marks"/>): what stands covers them, and so do the roofs.
/// </summary>
public readonly record struct AreaDrawLayers(int Terrain, int Masks, int Underlays, int RingLow, int Lying, int Shadows, int Standing, int Highlight, int RingHigh, int RingOver, int Roofs)
{
    public int MaskStart => Terrain;
    public int MaskEnd => Terrain + Masks;
    public int ShadowStart => MaskEnd + Underlays + RingLow + Lying;
    public int ShadowEnd => ShadowStart + Shadows;
    /// <summary>How many commands are drawn before the marks on the ground.</summary>
    public int Marks => ShadowEnd;
    public int RoofStart => ShadowEnd + Standing + Highlight + RingHigh + RingOver;
    public int Count => RoofStart + Roofs;

    /// <summary>The places of the single commands; -1 for one that is not drawn.</summary>
    public int HighlightIndex => Highlight == 0 ? -1 : ShadowEnd + Standing;
    public int RingUnderIndex => RingLow > 0 ? MaskEnd + Underlays : RingHigh > 0 ? ShadowEnd + Standing + Highlight : -1;
    public int RingOverIndex => RingOver == 0 ? -1 : RoofStart - 1;
}
