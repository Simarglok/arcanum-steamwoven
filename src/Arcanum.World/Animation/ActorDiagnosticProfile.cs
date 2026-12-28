using System.Buffers.Binary;
using System.Security.Cryptography;
using Arcanum.Data;

namespace Arcanum.World;

public enum ActorDiagnosticProfileId { HumanFixed, HeroBody }
public sealed record ActorDiagnosticResource(ActorDiagnosticAction Action, uint Selector, int Ordinal, int Palette,
    int PhysicalGroups, int FramesPerGroup, int RawFramesPerSecond)
{
    /// <summary>ARC-WORLD-020: the ART stride of a walk or run resource (research ARC-RES-047 L7); the frame offsets it
    /// restates are covered by the original metadata commitment.</summary>
    public GaitStride? Stride { get; init; }
    /// <summary>ARC-COMBAT-005: the ART's action frame (the attack's hit, the window jump's change of tile), restated from the metadata commitment.</summary>
    public int ActionFrame { get; init; }
}
public readonly record struct ActorDiagnosticFacing(int ProjectOctant, int SourceFacing, int PhysicalGroup, bool FlipX);

/// <summary>
/// Closed, immutable, one-layer actor profiles. Numeric identities only; not
/// an appearance resolver, equipment compositor or original scheduler.
/// Human metadata commitments cover all physical rows, not just frame zero.
/// Archive identity is authenticated separately by the production admission.
/// </summary>
public sealed class ActorDiagnosticProfile
{
    private ActorDiagnosticProfile(ActorDiagnosticProfileId id,
        ActorDiagnosticResource idle, ActorDiagnosticResource walk, ActorDiagnosticResource? run, ActorDiagnosticResource? vault,
        ActorDiagnosticResource? attack, int coverage, long? rgbaBytes, ActorDiagnosticResource? fallDown = null, ActorDiagnosticResource? getUp = null,
        ActorDiagnosticResource? lowAttack = null, ActorDiagnosticResource? @throw = null, ActorDiagnosticResource? stunned = null,
        ActorDiagnosticResource? decapitation = null, ActorDiagnosticResource? blownOutChunk = null, ActorDiagnosticResource? severedLeg = null,
        ActorDiagnosticResource? sneak = null, ActorDiagnosticResource? skill = null, ActorDiagnosticResource? crouch = null)
    {
        Sneak = sneak; Skill = skill; Crouch = crouch;
        Id = id; Idle = idle; Walk = walk; Run = run; Vault = vault; Attack = attack; FallDown = fallDown; GetUp = getUp;
        LowAttack = lowAttack; Throw = @throw; Stunned = stunned;
        Decapitation = decapitation; BlownOutChunk = blownOutChunk; SeveredLeg = severedLeg;
        DistinctKeys = coverage; OriginalRgbaBytes = rgbaBytes;
        var actions = new List<ActorDiagnosticAction> { ActorDiagnosticAction.Idle, ActorDiagnosticAction.Walk };
        if (run is not null) actions.Add(ActorDiagnosticAction.Run);
        if (run is not null && vault is not null) actions.Add(ActorDiagnosticAction.Vault);
        if (run is not null && vault is not null && attack is not null)
        {
            actions.Add(ActorDiagnosticAction.Attack);
            if (fallDown is not null) actions.AddRange([ActorDiagnosticAction.FallDown, ActorDiagnosticAction.GetUp]);
            if (lowAttack is not null) actions.Add(ActorDiagnosticAction.LowAttack);
            if (@throw is not null) actions.Add(ActorDiagnosticAction.Throw);
            if (stunned is not null) actions.Add(ActorDiagnosticAction.Stunned);
            if (decapitation is not null) actions.Add(ActorDiagnosticAction.Decapitation);
            if (blownOutChunk is not null) actions.Add(ActorDiagnosticAction.BlownOutChunk);
            if (severedLeg is not null) actions.Add(ActorDiagnosticAction.SeveredLeg);
            if (sneak is not null) actions.Add(ActorDiagnosticAction.Sneak);
            if (skill is not null) actions.Add(ActorDiagnosticAction.Skill);
            if (crouch is not null) actions.Add(ActorDiagnosticAction.Crouch);
        }
        Actions = actions.AsReadOnly();
    }

    private static readonly ActorDiagnosticResource HumanIdle = new(ActorDiagnosticAction.Idle, 0x20000000, 2667, 0, 8, 1, 6);
    // ARC-WORLD-020: walk and run strides from research ARC-RES-047 L7 (per-cycle frame offsets on an axis and a
    // diagonal step); the offsets they restate are part of the metadata commitment below.
    private static readonly ActorDiagnosticResource HumanWalk = new(ActorDiagnosticAction.Walk, 0x20000040, 2668, 0, 8, 10, 17) { Stride = new(10, 17, 42, 22, 60) };
    private static readonly ActorDiagnosticResource HumanRun = new(ActorDiagnosticAction.Run, 0x20000180, 2671, 0, 8, 10, 20) { Stride = new(10, 20, 119, 60, 170) };
    // ARC-WORLD-021: the window vault (animation 13), 9 frames at 8 fps, action frame 2 (research ARC-RES-047 W4/W5).
    private static readonly ActorDiagnosticResource HumanVault = new(ActorDiagnosticAction.Vault, 0x20000340, 2677, 0, 8, 9, 8) { ActionFrame = 2 };
    // ARC-COMBAT-005: the bare-handed attack (animation 20, weapon slot 1), 9 frames at 15 fps, action frame 6.
    private static readonly ActorDiagnosticResource HumanAttack = new(ActorDiagnosticAction.Attack, 0x20000501, 2683, 0, 8, 9, 15) { ActionFrame = 6 };
    /// <summary>ARC-COMBAT-021: the fixed human's selectors of the fall-down (animation 7) and get-up (animation 8) ARTs, without a
    /// weapon; only a hero body reads them (<see cref="HeroBodyArt"/>), the fixed human's profiles have neither.</summary>
    public const uint HumanFallDownSelector = 0x200001C0, HumanGetUpSelector = 0x20000200;
    /// <summary>ARC-RENDER-039: the fixed human's selectors of the bare-handed low attack (animation 21, weapon 1) and the throw
    /// (animation 14, no weapon); only a hero body reads them, the fixed human's profiles have neither.</summary>
    public const uint HumanLowAttackSelector = 0x20000541, HumanThrowSelector = 0x20000380;
    /// <summary>ARC-COMBAT-1741: the fixed human's selector of the stunned ART (animation 23, weapon 1: N1 forces the unarmed letter and no shield); only a hero body reads it.</summary>
    public const uint HumanStunnedSelector = 0x200005C1;
    /// <summary>ARC-RENDER-2539: the fixed human's selector of the stealth walk ART (animation 3, which keeps the weapon and shield like the stand); only a hero body reads it.</summary>
    public const uint HumanSneakSelector = 0x200000C0;
    /// <summary>The fixed human's selector of the skill ART (animation 12, no weapon); only a hero body reads it.</summary>
    public const uint HumanSkillSelector = 0x20000300;
    /// <summary>The fixed human's selector of the crouch ART (animation 5, which keeps the weapon and shield like the stand); only a hero body reads it.</summary>
    public const uint HumanCrouchSelector = 0x20000140;
    /// <summary>ARC-COMBAT-1793: the fixed human's selectors of the bloody dying ARTs (animations 17 decapitation, 18 blown-out chunk, 19 severed leg, weapon part 0 like the fall); only a hero body reads them.</summary>
    public const uint HumanDecapitationSelector = 0x20000440, HumanBlownOutChunkSelector = 0x20000480, HumanSeveredLegSelector = 0x200004C0;
    /// <summary>The fixed human's selector of an action (a hero body's selectors are its body bits over these).</summary>
    public static uint HumanSelector(ActorDiagnosticAction action) => action switch
    {
        ActorDiagnosticAction.FallDown => HumanFallDownSelector,
        ActorDiagnosticAction.GetUp => HumanGetUpSelector,
        ActorDiagnosticAction.LowAttack => HumanLowAttackSelector,
        ActorDiagnosticAction.Throw => HumanThrowSelector,
        ActorDiagnosticAction.Stunned => HumanStunnedSelector,
        ActorDiagnosticAction.Decapitation => HumanDecapitationSelector,
        ActorDiagnosticAction.BlownOutChunk => HumanBlownOutChunkSelector,
        ActorDiagnosticAction.SeveredLeg => HumanSeveredLegSelector,
        ActorDiagnosticAction.Sneak => HumanSneakSelector,
        ActorDiagnosticAction.Skill => HumanSkillSelector,
        ActorDiagnosticAction.Crouch => HumanCrouchSelector,
        _ => HumanFixedArea.Resource(action).Selector,
    };
    public static ActorDiagnosticProfile HumanFixed { get; } = new(ActorDiagnosticProfileId.HumanFixed,
        HumanIdle, HumanWalk, null, null, null, 55, 457676);
    /// <summary>ARC-WORLD-020/021: the same human with its run ART (animation 6, resource1 ordinal 2671) and window vault
    /// (animation 13, ordinal 2677), and since ARC-COMBAT-005 its bare-handed attack (animation 20, ordinal 2683), loaded by
    /// the AREA game view only. The WORLD diagnostic and its sealed human validation keep the 55-key <see cref="HumanFixed"/>.</summary>
    public static ActorDiagnosticProfile HumanFixedArea { get; } = new(ActorDiagnosticProfileId.HumanFixed,
        HumanIdle, HumanWalk, HumanRun, HumanVault, HumanAttack, 195, 1705144);
    /// <summary>ARC-UI-039: the AREA hero drawn with its own body (<see cref="HeroBodyArt"/>): the same five actions and facing table as
    /// <see cref="HumanFixedArea"/>, resources read from the body's ART headers, with no metadata commitment (the archive identity is
    /// authenticated by the load).</summary>
    /// <remarks>ARC-COMBAT-021: with the body's fall-down and get-up ARTs when both read (null both otherwise). ARC-RENDER-039: with its
    /// low attack and throw ARTs when they read (each null otherwise).</remarks>
    internal static ActorDiagnosticProfile ForHeroBody(ActorDiagnosticResource idle, ActorDiagnosticResource walk, ActorDiagnosticResource run,
        ActorDiagnosticResource vault, ActorDiagnosticResource attack, int keys, ActorDiagnosticResource? fallDown = null, ActorDiagnosticResource? getUp = null,
        ActorDiagnosticResource? lowAttack = null, ActorDiagnosticResource? @throw = null, ActorDiagnosticResource? stunned = null,
        ActorDiagnosticResource? decapitation = null, ActorDiagnosticResource? blownOutChunk = null, ActorDiagnosticResource? severedLeg = null,
        ActorDiagnosticResource? sneak = null, ActorDiagnosticResource? skill = null, ActorDiagnosticResource? crouch = null) =>
        new(ActorDiagnosticProfileId.HeroBody, idle, walk, run, vault, attack, keys, null,
            fallDown is not null && getUp is not null ? fallDown : null, fallDown is not null && getUp is not null ? getUp : null, lowAttack, @throw, stunned,
            decapitation, blownOutChunk, severedLeg, sneak, skill, crouch);
    public ActorDiagnosticProfileId Id { get; }
    public ActorDiagnosticResource Idle { get; }
    public ActorDiagnosticResource Walk { get; }
    /// <summary>The run resource, or null when the profile has none.</summary>
    public ActorDiagnosticResource? Run { get; }
    /// <summary>The window vault resource, or null when the profile has none.</summary>
    public ActorDiagnosticResource? Vault { get; }
    /// <summary>ARC-COMBAT-005: the bare-handed attack resource, or null when the profile has none.</summary>
    public ActorDiagnosticResource? Attack { get; }
    /// <summary>ARC-COMBAT-021: the fall-down ART (animation 7) a hero body plays when the hero goes unconscious, or null.</summary>
    public ActorDiagnosticResource? FallDown { get; }
    /// <summary>ARC-COMBAT-021: the get-up ART (animation 8) a hero body plays when it comes round, or null (present with
    /// <see cref="FallDown"/> only).</summary>
    public ActorDiagnosticResource? GetUp { get; }
    /// <summary>ARC-RENDER-039: the low attack ART (animation 21) a hero body attacks a shrunk, falling, lying or short target with, or
    /// null (missing, or left out over the key cap; a missing one is the attack's, ledger MA1).</summary>
    public ActorDiagnosticResource? LowAttack { get; }
    /// <summary>ARC-RENDER-039: the throw ART (animation 14) a hero body attacks with a returning weapon (a boomerang), or null.</summary>
    public ActorDiagnosticResource? Throw { get; }
    /// <summary>ARC-COMBAT-1741: the stunned ART (animation 23) a hero body plays while its stun goal (57) runs, or null (missing, or left out over the key cap: <see cref="StunArt"/>).</summary>
    public ActorDiagnosticResource? Stunned { get; }
    /// <summary>ARC-COMBAT-1793: the bloody dying ARTs (animations 17, 18, 19) a hero body plays when the killing blow names one, or null each (missing, or left out over the key cap: the hero then falls plain, animation 7).</summary>
    public ActorDiagnosticResource? Decapitation { get; }
    public ActorDiagnosticResource? BlownOutChunk { get; }
    public ActorDiagnosticResource? SeveredLeg { get; }
    /// <summary>ARC-RENDER-2539: the stealth walk ART (animation 3) a hero body draws a concealed step below prowling expert with, or null (missing, or left out over the key cap: the step then draws the walk ART at the stealth rate, the repair of ledger MA1).</summary>
    public ActorDiagnosticResource? Sneak { get; }
    /// <summary>The skill ART (animation 12) of a hero body, or null (missing, or left out over the key cap: the action then shows no clip; the original has no other ART for it).</summary>
    public ActorDiagnosticResource? Skill { get; }
    /// <summary>The crouch ART (animation 5) a concealed hero stands in, or null (missing, or left out over the key cap: the stand is drawn; the original has no other ART for it, ledger R6478-3).</summary>
    public ActorDiagnosticResource? Crouch { get; }

    /// <summary>ARC-COMBAT-5605: the action and ART a stun of this body plays: its stunned ART, else its stand (the missing-art repair of ledger MA1, pair 23 to 0).</summary>
    public (ActorDiagnosticAction Action, ActorDiagnosticResource Resource) StunArt => Stunned is { } art ? (ActorDiagnosticAction.Stunned, art) : (ActorDiagnosticAction.Idle, Idle);

    /// <summary>ARC-COMBAT-1793: the action and ART a hero body shows for the dying animation the dying goal (31) names (7, 17, 18 or 19): the bloody one when this body loaded it, else the plain fall (null when the body has no fall either).</summary>
    public (ActorDiagnosticAction Action, ActorDiagnosticResource Resource)? DyingArt(int animation) => animation switch
    {
        17 when Decapitation is { } art => (ActorDiagnosticAction.Decapitation, art),
        18 when BlownOutChunk is { } art => (ActorDiagnosticAction.BlownOutChunk, art),
        19 when SeveredLeg is { } art => (ActorDiagnosticAction.SeveredLeg, art),
        _ => FallDown is { } fall ? (ActorDiagnosticAction.FallDown, fall) : null,
    };
    /// <summary>The actions this profile decodes, in load order.</summary>
    public IReadOnlyList<ActorDiagnosticAction> Actions { get; }
    public int DistinctKeys { get; }
    public long? OriginalRgbaBytes { get; }
    public string Provenance => Id switch
    {
        ActorDiagnosticProfileId.HumanFixed => "mapping-only type2/body0 female fixed underwear0 single-layer",
        // ARC-MAGIC-1219 (L6): a hero's monster body (class 12) names its species and palette; the human fields do not apply to it.
        ActorDiagnosticProfileId.HeroBody when (Idle.Selector >> 28) == 12 => $"hero monster body species{(Idle.Selector >> 23) & 31} palette{(Idle.Selector >> 4) & 3} single-layer",
        _ => $"hero body type2/body{(Idle.Selector >> 24) & 7} {(((Idle.Selector >> 27) & 1) != 0 ? "male" : "female")} armour{(Idle.Selector >> 20) & 15} palette{(Idle.Selector >> 4) & 3} single-layer",
    };

    public ActorDiagnosticResource Resource(ActorDiagnosticAction action) => action switch
    {
        ActorDiagnosticAction.Idle => Idle, ActorDiagnosticAction.Walk => Walk, ActorDiagnosticAction.Run => Run ?? throw MetadataFailure(),
        ActorDiagnosticAction.Vault => Vault ?? throw MetadataFailure(),
        ActorDiagnosticAction.Attack => Attack ?? throw MetadataFailure(),
        ActorDiagnosticAction.FallDown => FallDown ?? throw MetadataFailure(),
        ActorDiagnosticAction.GetUp => GetUp ?? throw MetadataFailure(),
        ActorDiagnosticAction.LowAttack => LowAttack ?? throw MetadataFailure(),
        ActorDiagnosticAction.Throw => Throw ?? throw MetadataFailure(),
        ActorDiagnosticAction.Stunned => Stunned ?? throw MetadataFailure(),
        ActorDiagnosticAction.Decapitation => Decapitation ?? throw MetadataFailure(),
        ActorDiagnosticAction.BlownOutChunk => BlownOutChunk ?? throw MetadataFailure(),
        ActorDiagnosticAction.SeveredLeg => SeveredLeg ?? throw MetadataFailure(),
        // ARC-RENDER-2539: a body without the stealth ART draws the walk ART (the repair of ledger MA1, pair 3 to 1).
        ActorDiagnosticAction.Sneak => Sneak ?? Walk,
        ActorDiagnosticAction.Skill => Skill ?? throw MetadataFailure(),
        ActorDiagnosticAction.Crouch => Crouch ?? throw MetadataFailure(),
        _ => throw MetadataFailure()
    };
    public ActorDiagnosticAction ActionFor(uint selector) => selector == Idle.Selector ? ActorDiagnosticAction.Idle
        : selector == Walk.Selector ? ActorDiagnosticAction.Walk : Run is not null && selector == Run.Selector ? ActorDiagnosticAction.Run
        : Vault is not null && selector == Vault.Selector ? ActorDiagnosticAction.Vault
        : Attack is not null && selector == Attack.Selector ? ActorDiagnosticAction.Attack
        : FallDown is not null && selector == FallDown.Selector ? ActorDiagnosticAction.FallDown
        : GetUp is not null && selector == GetUp.Selector ? ActorDiagnosticAction.GetUp
        : LowAttack is not null && selector == LowAttack.Selector ? ActorDiagnosticAction.LowAttack
        : Throw is not null && selector == Throw.Selector ? ActorDiagnosticAction.Throw
        : Stunned is not null && selector == Stunned.Selector ? ActorDiagnosticAction.Stunned
        : Decapitation is not null && selector == Decapitation.Selector ? ActorDiagnosticAction.Decapitation
        : BlownOutChunk is not null && selector == BlownOutChunk.Selector ? ActorDiagnosticAction.BlownOutChunk
        : SeveredLeg is not null && selector == SeveredLeg.Selector ? ActorDiagnosticAction.SeveredLeg
        : Sneak is not null && selector == Sneak.Selector ? ActorDiagnosticAction.Sneak
        : Skill is not null && selector == Skill.Selector ? ActorDiagnosticAction.Skill
        : Crouch is not null && selector == Crouch.Selector ? ActorDiagnosticAction.Crouch : throw MetadataFailure();

    public ActorDiagnosticFacing Facing(ActorDiagnosticAction action, int projectOctant)
    {
        _ = Resource(action);
        // Both action tables were independently ratified for HumanFixed; this is not compass parity.
        // ARC-WORLD-020/021, ARC-COMBAT-005: Run, Vault and Attack reuse the same table; their rows are not independently verified
        // (nor are ARC-COMBAT-021's FallDown and GetUp, or ARC-RENDER-039's LowAttack and Throw).
        return projectOctant switch
        {
            0 => new(0, 0, 0, false), 1 => new(1, 1, 7, true), 2 => new(2, 2, 6, true), 3 => new(3, 3, 5, true),
            4 => new(4, 4, 4, false), 5 => new(5, 5, 5, false), 6 => new(6, 6, 6, false), 7 => new(7, 7, 7, false),
            _ => throw new TerrainViewerException(new(TerrainViewerErrorCode.ActorFacing, Stage: TerrainViewerFailureStage.ActorFacing))
        };
    }
    internal IEnumerable<int> UsedGroups(ActorDiagnosticAction action)
        => Enumerable.Range(0, 8).Select(slot => Facing(action, slot).PhysicalGroup).Distinct().Order();

    internal void ValidateFrame(ActorDiagnosticFrame frame)
    {
        var descriptor = Resource(ActionFor(frame.TextureKey.Selector));
        var key = frame.TextureKey;
        if (key.ResourceOrdinal != descriptor.Ordinal || key.Palette != descriptor.Palette
            || !UsedGroups(descriptor.Action).Contains(key.PhysicalGroup) || key.Frame < 0 || key.Frame >= descriptor.FramesPerGroup
            || frame.FramesPerAction != descriptor.FramesPerGroup || frame.RawFramesPerSecond != descriptor.RawFramesPerSecond
            || frame.Width <= 0 || frame.Height <= 0) throw MetadataFailure();
    }

    internal void ValidateOriginalMetadata(ActorDiagnosticAction action, ArtMetadata metadata)
    {
        if (Id != ActorDiagnosticProfileId.HumanFixed) return;
        // Independent research numeric serialization: 10 little-endian int32
        // header values followed by width,height,encodedLength,hotX,hotY,offsetX,
        // offsetY for every physical row in group-major order. No asset/pixel hash.
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> value = stackalloc byte[4];
        var h = metadata.Header;
        foreach (var number in new[] { checked((int)h.Flags), h.FramesPerSecond, h.BitsPerPixel, h.ActionFrame, h.PhysicalGroupCount, h.FramesPerGroup }
            .Concat(h.PalettePresenceWords.Select(word => checked((int)word))))
        { BinaryPrimitives.WriteInt32LittleEndian(value, number); hash.AppendData(value); }
        foreach (var row in metadata.Frames)
        foreach (var number in new[] { row.Width, row.Height, row.EncodedPayloadLength, row.HotX, row.HotY, row.OffsetX, row.OffsetY })
        { BinaryPrimitives.WriteInt32LittleEndian(value, number); hash.AppendData(value); }
        var expected = action switch
        {
            ActorDiagnosticAction.Idle => "45c4311499073a0a1ed47fa70ca02d21fce062cc4b556e65fc6e0156a91b999d",
            ActorDiagnosticAction.Walk => "be57d502d80fd7e178c646b5b639b212b6f018e2ef284355bd2f98d94a827c78",
            ActorDiagnosticAction.Run => "39f2a93d0a7d667d6811b18ba4dbe4806991d596607f1c822f5785c0f70a5578",
            ActorDiagnosticAction.Vault => "e4f5ddecd90ae61b132229fe0da35494b989f23ebb92d89ec84388ba918817b0",
            ActorDiagnosticAction.Attack => "a311084c0098607d2bf09e0547cff9fa008daae367b28389034a38ba998caec8",
            _ => throw MetadataFailure(),
        };
        if (!string.Equals(Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant(), expected, StringComparison.Ordinal)) throw MetadataFailure();
    }
    private static TerrainViewerException MetadataFailure() => new(new(TerrainViewerErrorCode.ActorMetadata, Stage: TerrainViewerFailureStage.ActorMetadata));
}
