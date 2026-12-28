using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The quantity question of a bet (ledger R6496-1) in the production app over the synthetic AREA owner: a stack released on the bet box asks how many units are staked, Cancel and 0 bet nothing, the chosen units
// are staked, and what an unsettled bet does to the saved roll is the rule mode's.
public partial class ViewerToolsApp
{
    private async Task<string> AreaBarterBetQuestionForSelfTestAsync(SessionMapInventorySeed seed, AreaBarterData data, AreaBarterMerchant merchant)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-6516 barter bet question: " + why); }
        var report = new List<string>();
        foreach (var original in new[] { false, true })
        {
            var tag = original ? "original" : "steamwoven";
            var basic = new int[12];
            basic[(int)Skill.Gambling] = 5;
            var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [20, 20, 20, 20, 20, 20, 20, 20, 0, 0], 1, 5, 0, null, null, 1000, [],
                Advancement: SessionHeroAdvancement.None with { BasicSkills = [.. basic] });
            var actor = _areaSession!.QueryActor();
            var owner = AreaTransitionCoordinator.CreateSession(_areaSession.QueryClockSnapshot().ProfileBinding, Guid.NewGuid(), Guid.NewGuid(), new(actor.Cell.X, actor.Cell.Y), actor.Map.RuntimeMap,
                new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic")).Owner ?? throw new InvalidOperationException("ARC-UI-6516 barter bet question: session");
            ReplaceAreaSession(owner, AreaRuntimes(), actor.Map.RuntimeMap, _conversationHost?.Rebind(owner));
            Require(owner.AttachMapInventory(actor.Map, seed).Failure == GameSessionFailure.None, "the merchant's seed attached");
            owner.SelectRules(original ? RuleMode.Original : RuleMode.Steamwoven);
            OpenBarterWindow(new AreaBarter(owner, _inventoryHost ?? new AreaInventoryHost([]), data, merchant, () => 50, _ => true, (entity, _) => entity,
                merchantGambling: () => new(Skill.Gambling, 3, 3, 0, SkillTraining.None), npcLine: category => category is 4 or 8 or 1 ? $"line{category} %d" : $"line{category}"));
            var panel = _barterPanel!;
            int Units() => owner.QueryNpcHolder("merchant")!.Value.Holder.Items.Where(item => item.Entity == "bolts").Sum(item => item.Facts.Quantity ?? 0);
            var price = panel.View!.Wares.Single(line => line.Entity == "bolts").Quote.Price;
            async Task Ask()
            {
                BarterDrop(new(AreaInventoryDropKind.Gamble, new("bolts", null, 0)));
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(panel.Asking && panel.Quantity == new QuantityBar(0, 20) && _quantityMove is { BarterSell: false, Bet: not null } && _interfaceWindows.Stack.Contains(InterfaceMode.QuantityPicker),
                    $"[{tag}] the stack on the bet box asks: {panel.MessageForSelfTest()}");
            }
            foreach (var cancel in new[] { true, false })
            {
                var (revision, gold) = (owner.Version.Revision, owner.QueryGold());
                await Ask();
                if (cancel) { panel.PressQuantity(QuantityAction.All); panel.CancelQuantity(); } else panel.AcceptQuantity();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(!panel.Asking && _quantityMove is null && Units() == 20 && owner.QueryGold() == gold, $"[{tag}] {(cancel ? "Cancel" : "0")} bets nothing: {panel.MessageForSelfTest()}");
                Require(owner.Version.Revision == revision + (original ? 1 : 0), $"[{tag}] the throw of an unsettled bet: revision {revision} to {owner.Version.Revision}");
            }
            var coins = owner.QueryGold();
            await Ask();
            for (var i = 0; i < 3; i++) panel.PressQuantity(QuantityAction.Up);
            panel.AcceptQuantity();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var won = Units() == 17;
            Require(!panel.Asking && (won ? owner.QueryGold() == coins && panel.View!.Hero.Single(line => line.Stack).Count == 3 : Units() == 20 && owner.QueryGold() == coins - 3 * price),
                $"[{tag}] three units are staked at {price} each: {coins} to {owner.QueryGold()}, {Units()} left, {panel.MessageForSelfTest()}");
            Require(_barterText.Quote == (won ? "line0" : $"line1 {3 * price}"), $"[{tag}] the merchant says the outcome: {_barterText.Quote}");
            report.Add($"{tag} bet {(won ? "won" : "lost")} 3 of 20");
            EndBarter();
        }
        return string.Join(", ", report);
    }
}
