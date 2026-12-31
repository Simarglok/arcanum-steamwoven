using Arcanum.Data.Area;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Party;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadCompanions"/> asks of the client.</summary>
internal interface IViewerPadCompanionsHost
{
    AreaCompanionGroup? Companions { get; }
    string CompanionName(AreaCompanion companion);
    AreaLife? CompanionLife(AreaCompanion companion);
    /// <summary>What the original's menu of a follower draws grey.</summary>
    (bool MindControlled, bool CanOpenInventory) FollowerMenuFacts(string entity);
    AreaFollowerMenuTexts FollowerMenuTexts { get; }
    /// <summary>The keys F1 to F6 would give an order now.</summary>
    bool OrderInputOpen { get; }
    /// <summary>An entry of a follower's menu would act now, in another's turn too.</summary>
    bool FollowerRowsOpen { get; }
    /// <summary>A press on an entry of a follower's menu.</summary>
    void OrderFollower(string entity, FollowerMenuItem item);
    /// <summary>The order of a key F1 to F6 (0 to 5); one that needs a target opens the choice of it.</summary>
    void OrderEveryone(int preset);
}

/// <summary>The page of the companions against the running game: who follows, what each hears by the game's own rule (<see cref="CompanionOrderRules"/>), and the orders, which go the way of the original's menu and of its keys.</summary>
internal sealed class ViewerPadCompanions(ViewerScene scene, IViewerPadCompanionsHost client, IViewerPadSlotsPort hero, IViewerPadWorldPort world, ViewerPad pad) : IPadCompanionsPort
{
    // Lives, places and the turn change without a revision that says so.
    private const double AskAgain = .25;

    private (object Session, long Revision, long Asked)? _stamp;
    private IReadOnlyList<PadCompanion> _companions = [];
    private CompanionOrderCandidate[] _near = [];
    private readonly Dictionary<string, PadCompanionFacts> _facts = new(StringComparer.Ordinal);

    public IReadOnlyList<PadCompanion> Companions { get { Fresh(); return _companions; } }
    public int Waiting { get { Fresh(); return field; } private set; }

    /// <summary>There is somebody to give an order to.</summary>
    public bool Any => Companions.Count > 0 || Waiting > 0;

    /// <summary>The companion this body is; null for anybody else.</summary>
    public string? EntityOf(AreaObjectKey key) =>
        client.Companions?.Companions.FirstOrDefault(one => one.Key == key) is { } found && Companions.Any(one => one.Entity == found.Entity) ? found.Entity : null;

    private void Fresh()
    {
        if (scene.Session is not { } session || client.Companions is not { } group || scene.Actor.Session is not AreaGridSession grid) { (_stamp, _companions, _near, Waiting) = (null, [], [], 0); _facts.Clear(); return; }
        var stamp = (ObjectMark.Of(session), session.Version.Revision, (long)(pad.ControllerNow / AskAgain));
        if (_stamp == stamp) return;
        _stamp = stamp;
        _facts.Clear();
        CompanionOrderCandidate Candidate(AreaCompanion one) => new(one.Entity, client.CompanionName(one), FollowDistanceRules.Distance(one.Grid.State.CommittedCell, grid.State.CommittedCell));
        AreaCompanion[] party = [.. session.QueryParty().Followers.Select(follower => group.Companions.FirstOrDefault(one => one.Entity == follower.Entity)).OfType<AreaCompanion>()];
        _near = [.. party.Select(Candidate)];
        var hear = CompanionOrderRules.AllInReach(_near);
        _companions = [.. party.Select((one, i) => new PadCompanion(one.Entity, _near[i].KnownName, client.CompanionLife(one), !hear.Contains(one.Entity)))];
        // The rule of the order: those who wait come with it where it reaches them.
        Waiting = !Follows(session) || session.Rules.Orders.FollowOrderNeverUnwaits ? 0
            : CompanionOrderRules.AllInReach(group.Companions.Where(one => session.QueryCompanion(one.Entity).Standing == CompanionStanding.Waiting).Select(Candidate)).Count;
    }

    private static bool Follows(GameSessionOwner session) => CompanionOrderRules.Preset(CompanionOrderRules.Presets - 1, session.Rules.Orders).All;

    public PadCompanionFacts Facts(string? who)
    {
        Fresh();
        if (_facts.TryGetValue(who ?? string.Empty, out var known)) return known;
        var (words, rules) = (client.FollowerMenuTexts, scene.ActiveRules.Orders);
        var facts = new PadCompanionFacts(who is null, words) { Held = PadCompanionFacts.HeldBy(who is null, world.AnotherHasTheTurn, client.OrderInputOpen, client.FollowerRowsOpen), HeroDown = hero.HeroDown is { Dead: true } or { Unconscious: true } };
        if (who is null)
        {
            var hears = CompanionOrderRules.AllInReach(_near).Count > 0;
            facts = facts with { Hears = hears, FollowHears = scene.Session is { } session && Follows(session) ? hears || Waiting > 0 : null };
        }
        else
        {
            var (mind, opens) = client.FollowerMenuFacts(who);
            var label = AreaCompanionOrders.OrderLabel(FollowerMenuItem.StayClose, words) ?? string.Empty;
            facts = facts with { MindHeld = mind, Opens = opens, Hears = CompanionOrderRules.PortraitReceiver(_near, who, CompanionOrderType.StayClose, label, rules) is not null };
        }
        return _facts[who ?? string.Empty] = facts;
    }

    public void Order(PadCompanionOrder order, string? who)
    {
        _stamp = null;
        Godot.GD.Print($"Pad order: {order.Id} to {who ?? "everyone"}");
        if (who is null) { if (order.Preset is { } preset) client.OrderEveryone(preset); }
        else if (order.Item is { } item) client.OrderFollower(who, item);
    }

    public void Tell(string text) => pad.Tell(text);
}
