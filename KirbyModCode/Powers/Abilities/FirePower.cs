using KirbyMod.Cards;
using KirbyMod.Mechanics;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using MegaCrit.Sts2.Core.Models.Cards;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace KirbyMod.Powers;

/// <summary>
/// 火: when gained, add 3 Burns to hand; at the start of each turn, add 1 Burn to hand (upgraded Fire: upgraded Burns).
/// While held, Burns can be played for free and deal 7 damage (upgraded Burns 10).
/// </summary>
[RegisterPower]
public sealed class FirePower : CopyAbilityPower
{
    public const int BurnsOnGain = 3;
    public const int BurnsPerTurn = 1;
    public const int BurnDamage = 7;
    public const int UpgradedBurnDamageBonus = 3;

    public override CopyAbilityKind Kind => CopyAbilityKind.Fire;

    public override PowerAssetProfile AssetProfile => KirbyPowerIcons.Placeholder("inferno_power");

    public override async Task OnGained(PlayerChoiceContext ctx, Player player)
    {
        var burns = KirbyMouth.LivePiles
            .SelectMany(pile => pile.GetPile(player).Cards)
            .OfType<Burn>()
            .ToList();
        foreach (var burn in burns)
            MakePlayable(burn);

        await AddBurns(player, BurnsOnGain * GainMultiplier);
    }

    public override Task AfterCardGeneratedForCombat(CardModel card, Player? creator)
    {
        if (card is Burn && card.Owner == Owner.Player)
            MakePlayable(card);
        return Task.CompletedTask;
    }

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        var applies = card is Burn && card.Owner == Owner.Player;
        modifiedCost = applies ? 0m : originalCost;
        return applies;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card is Burn && cardPlay.Card.Owner == Owner.Player && cardPlay.Target is { } target)
        {
            var damage = BurnDamage + (cardPlay.Card.IsUpgraded ? UpgradedBurnDamageBonus : 0)
                         + Owner.GetPowerAmount<BonfirePower>() + Owner.GetPowerAmount<BonfireTurnPower>();
            await DamageCmd.Attack(damage).FromCard(cardPlay.Card, cardPlay).Targeting(target)
                .WithBurnHit().Execute(choiceContext);
        }
    }

    public override async Task OnLost(PlayerChoiceContext ctx, Player player)
    {
        await base.OnLost(ctx, player);

        foreach (var burn in KirbyMouth.LivePiles
                     .SelectMany(pile => pile.GetPile(player).Cards)
                     .OfType<Burn>())
            burn.AddKeyword(CardKeyword.Unplayable);
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player)
            return;

        await AddBurns(player, BurnsPerTurn);
    }

    private async Task AddBurns(Player player, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var burn = CreateAbilityCard<Burn>(player);
            await CardPileCmd.AddGeneratedCardToCombat(burn, PileType.Hand, player);
            MakePlayable(burn);
        }
    }

    private static void MakePlayable(CardModel burn) => burn.RemoveKeyword(CardKeyword.Unplayable);
}
