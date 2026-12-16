using Arcanum.Data;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerHeroBody.cs; the game names none of them.
public partial class ViewerToolsApp
{
    // Native observation in the hero smoke: the actor, its plan and the drawn frame use the session hero's body (its race and
    // gender's art id bits on every action), the frame's texture is uploaded, and the steps take that body's gait timing.
    private void RunHeroBodySmoke(Arcanum.Session.SessionHeroState hero)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-039 hero body smoke: " + why); }
        SyncHeroBody();
        // ARC-WORLD-112: the body wears the hero's body armour (the pre-made start wields the kit's best items).
        var body = WantedHeroBody();
        var bare = HeroBody.For(hero.Race, hero.Gender) ?? HeroBody.HumanFemale;
        Require(bare.Wearing(_areaSession is { } session ? WornBodyArmorUseArt(session) : null) is not { } worn || worn == body with { Weapon = 0, Shield = 0 },
            $"the worn body armour's body is drawn: {_heroBodyStatus}");
        var profile = _worldActor.Profile;
        Require(!_heroBodyFailures.ContainsKey(body) && (body != HeroBody.HumanFemale || _heroWomanFailure is null),
            "the body did not load: " + (_heroWomanFailure ?? _heroBodyStatus));
        Require(ReferenceEquals(_readyActorPlan?.Profile, profile), "the plan draws the actor's profile");
        Require(profile.Actions.All(action => body.Candidates(ActorDiagnosticProfile.HumanSelector(action)).Contains(profile.Resource(action).Selector)),
            $"{hero.Race} {hero.Gender}: every action is the {body.Label} body");
        // ARC-COMBAT-021: the body reads its fall-down and get-up ARTs.
        Require(profile.FallDown is not null && profile.GetUp is not null, $"{body.Label}: the fall-down and get-up ARTs read");
        Require(_readyActor is { } drawn && (drawn.TextureKey.Selector & 0x0FF00030u) == body.BodyBits && _cache.TryGet(drawn.TextureKey, out _),
            "the drawn frame is the body's and uploaded: " + _readyActor?.TextureKey);
        Require(_worldActor.AreaGaitTiming is { } timing && timing.RateBonus == body.GaitRateBonus
            && (_worldActor.Session as AreaGridSession)?.Timing == timing, "the steps take the body's gait timing");
        // ARC-RENDER-2539: the stealth walk ART (animation 3) is read when the body has it, its stride is the timing's, else the walk's goes at the stealth rate.
        Require(profile.Sneak is { } sneakArt ? _worldActor.AreaGaitTiming!.Sneak == sneakArt.Stride && ((sneakArt.Selector >> 6) & 31) == 3 : _worldActor.AreaGaitTiming!.Sneak == profile.Walk.Stride,
            $"{body.Label}: the stealth walk's stride");
        GD.Print($"ARC-RENDER-2539 hero body sneak art={(profile.Sneak is { } art ? $"0x{art.Selector:x8} frames={art.FramesPerGroup} fps={art.RawFramesPerSecond} stride={art.Stride}" : "none (walk drawn)")} sneakRate={_worldActor.AreaGaitTiming!.ArtRate(MovementGait.Sneak)}");
        GD.Print($"ARC-UI-039 native-smoke hero body PASS race={hero.Race} gender={hero.Gender} body={body.Label} armor={body.Armor} palette={body.Palette} profile={profile.Id} "
            + $"idle=0x{profile.Idle.Selector:x8} walkRate={_worldActor.AreaGaitTiming!.ArtRate(MovementGait.Walk)}");
        RunBodyArmorSmoke(bare, body);
    }

    // ARC-WORLD-112 native observation: taking the worn body armour off draws the bare body (underwear), wearing it again draws the
    // armour's body; each change reaches the drawn frame at the next sync. A hero without worn body armour reports it and checks nothing.
    private void RunBodyArmorSmoke(HeroBody bare, HeroBody dressed)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-WORLD-112 body armour smoke: " + why); }
        var session = _areaSession!;
        if (session.QueryEquipment().Worn.FirstOrDefault(worn => worn.Slot == EquipmentSlot.Armor) is not { } armor)
        { GD.Print($"ARC-WORLD-112 native-smoke body armour SKIP no worn body armour body={bare.Label}"); return; }
        if (dressed == bare) { GD.Print($"ARC-WORLD-112 native-smoke body armour SKIP {armor.Entity} draws the bare body={bare.Label}"); return; }
        void Drawn(HeroBody body, string when)
        {
            SyncHeroBody();
            Require(WantedHeroBody() == body && !_heroBodyFailures.ContainsKey(body), $"{when}: {body.Label} armour {body.Armor} is wanted: {_heroBodyStatus}");
            Require(_readyActor is { } drawn && (drawn.TextureKey.Selector & 0x0FF00030u) == body.BodyBits && _cache.TryGet(drawn.TextureKey, out _),
                $"{when}: the drawn frame is {body.Label} armour {body.Armor}: {_readyActor?.TextureKey}");
        }
        var triggers = ItemTriggersNow();
        var off = session.Unequip(session.Version, EquipmentSlot.Armor, _inventoryHost!.InsertCheck, _inventoryHost.ItemScripts(session), triggers);
        Require(off.Disposition == GameSessionDisposition.Changed, $"take-off {off.Disposition} {off.Failure} {off.Refusal}");
        Drawn(bare, "taken off");
        var wearable = _inventoryHost.Wearable(session, armor.Entity, _areaKitWear);
        Require(wearable is not null, "the armour's wear facts");
        var on = session.Equip(session.Version, armor.Entity, EquipmentSlot.Armor, wearable!, (_, _) => true, _inventoryHost.InsertCheck,
            _inventoryHost.ItemScripts(session), ItemTriggersNow());
        Require(on.Disposition == GameSessionDisposition.Changed && session.QueryEquipment().Worn.Any(worn => worn.Slot == EquipmentSlot.Armor && worn.Entity == armor.Entity),
            $"wear {on.Disposition} {on.Failure} {on.Refusal}: the armour is back in its slot");
        Drawn(dressed, "worn again");
        GD.Print($"ARC-WORLD-112 native-smoke body armour PASS item={armor.Entity} use=0x{wearable!.UseArt:x8} bare={bare.Label} "
            + $"worn={dressed.Label} armor={dressed.Armor} palette={dressed.Palette}");
    }
}
