using KirbyMod.Characters;
using KirbyMod.Mechanics;
using KirbyMod.Powers;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;

namespace KirbyMod.Cards;

/// <summary>霜冻: turn up to 1(2) cards in hand into Ice Blocks. Ice: Retain, and this turn Ice Blocks deal +4(6) damage and give +3(5) Block.</summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class Frost() : KirbyCard(0, CardType.Skill, CardRarity.Uncommon, TargetType.None)
{
    public override IReadOnlyList<CopyAbilityKind> SynergyAbilities => [CopyAbilityKind.Ice];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new CardsVar(1), new DynamicVar("IceDamageBonus", 4), new DynamicVar("IceBlockBonus", 3)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [HoverTipFactory.FromCard<IceBlock>()];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        var candidates = PileType.Hand.GetPile(Owner).Cards.Count(card => card is not IceBlock);
        if (candidates > 0)
        {
            var chosen = await CardSelectCmd.FromHand(ctx, Owner,
                new CardSelectorPrefs(SelectionScreenPrompt, 0, Math.Min(candidates, DynamicVars.Cards.IntValue)),
                card => card is not IceBlock, this);
            foreach (var card in chosen.ToList())
                await CardCmd.Transform(card, KirbyMouth.CreateCard<IceBlock>(Owner, false));
        }

        if (!SynergyActive)
            return;

        await PowerCmd.Apply<FrostDamagePower>(ctx, Owner.Creature, DynamicVars["IceDamageBonus"].BaseValue,
            Owner.Creature, this);
        await PowerCmd.Apply<FrostBlockPower>(ctx, Owner.Creature, DynamicVars["IceBlockBonus"].BaseValue,
            Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Cards.UpgradeValueBy(1);
        DynamicVars["IceDamageBonus"].UpgradeValueBy(2);
        DynamicVars["IceBlockBonus"].UpgradeValueBy(2);
    }
}

/// <summary>火球 (attack): deal 15(21), add 1 Burn to hand. Fire: Retain.</summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class KirbyFireball() : KirbyCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
{
    public override IReadOnlyList<CopyAbilityKind> SynergyAbilities => [CopyAbilityKind.Fire];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(15, ValueProp.Move), new CardsVar(1)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [HoverTipFactory.FromCard<Burn>()];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target!)
            .WithHitFx("vfx/vfx_fire_burst", KirbyFx.FireSfx).Execute(ctx);

        for (var i = 0; i < DynamicVars.Cards.IntValue; i++)
            await CardPileCmd.AddGeneratedCardToCombat(KirbyMouth.CreateCard<Burn>(Owner, false), PileType.Hand, Owner);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(6);
}

/// <summary>究极剑斩: Exhaust. Deal 17(24); Vigor affects this card 3(5) times; then gain Sword if not held. Sword: Retain, Replay 1.</summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class UltraSword() : KirbyCard(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy)
{
    public override IReadOnlyList<CopyAbilityKind> SynergyAbilities => [CopyAbilityKind.Sword];

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(17, ValueProp.Move), new DynamicVar("VigorTimes", 3)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromPower<VigorPower>(), HoverTipFactory.FromPower<SwordPower>()];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        KirbyFx.PlaySuperAbilitySound();
        await UltraKnockout.During(Owner.Creature, () => DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay).Targeting(cardPlay.Target!)
            .WithHitFx("vfx/vfx_giant_horizontal_slash").Execute(ctx));

        if (!CopyAbilities.Has(Owner, [CopyAbilityKind.Sword]))
            await CopyAbilities.Gain(ctx, Owner, CopyAbilityKind.Sword, upgraded: false, this);
    }

    // Vigor itself adds its amount once; this adds the remaining (times - 1) copies.
#if STS2_V111
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
#else
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer,
        CardModel? cardSource)
#endif
    {
        if (cardSource != this || !IsMutable || dealer != Owner.Creature || !props.IsPoweredAttack())
            return 0m;
        return dealer.GetPowerAmount<VigorPower>() * (DynamicVars["VigorTimes"].BaseValue - 1);
    }

    public override int ModifyCardPlayCount(CardModel card, Creature? target, int playCount) =>
        card == this && SynergyActive ? playCount + 1 : playCount;

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(7);
        DynamicVars["VigorTimes"].UpgradeValueBy(2);
    }
}

/// <summary>究极火龙 (Monster Flame, 3 cost): Exhaust. Gain the Fire copy ability, then deal 5(7) damage for each Burn you have. Fire: Retain; afterwards move Burns from the discard pile to hand until it is full. The hit lands as the fire dragon flies in (KirbyFx.MonsterFlame).</summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class DragonStorm() : KirbyCard(3, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy)
{
    public override IReadOnlyList<CopyAbilityKind> SynergyAbilities => [CopyAbilityKind.Fire];

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(0),
        new ExtraDamageVar(5),
        new CalculatedDamageVar(ValueProp.Move).WithMultiplier((card, _) => card.IsMutable ? BurnCount(card.Owner) : 0),
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromPower<FirePower>(), HoverTipFactory.FromCard<Burn>()];

    private static int BurnCount(Player player) =>
        KirbyMouth.LivePiles.SelectMany(pile => pile.GetPile(player).Cards).Count(card => card is Burn);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        KirbyFx.PlaySuperAbilitySound();
        await CopyAbilities.Gain(ctx, Owner, CopyAbilityKind.Fire, upgraded: false, this);

        await KirbyFx.MonsterFlame(cardPlay.Target!);
        await UltraKnockout.During(Owner.Creature, () => DamageCmd.Attack(DynamicVars.CalculatedDamage)
            .FromCard(this, cardPlay).Targeting(cardPlay.Target!)
            .WithHitFx("vfx/vfx_fire_burst", KirbyFx.FireSfx).Execute(ctx));

        if (!SynergyActive)
            return;

        var hand = PileType.Hand.GetPile(Owner);
        foreach (var burn in PileType.Discard.GetPile(Owner).Cards.OfType<Burn>().ToList())
        {
            if (hand.Cards.Count >= CardPile.MaxCardsInHand)
                break;
            await CardPileCmd.Add(burn, PileType.Hand);
        }
    }

    protected override void OnUpgrade() => DynamicVars.ExtraDamage.UpgradeValueBy(2);
}

/// <summary>
/// 究极冰球 (2 cost, Exhaust): transform any number of chosen cards in your hand into Ice Blocks (Ice Block+ when
/// upgraded; the upgraded card can also pick un-upgraded Ice Blocks), then gain the Ice copy ability; if you already
/// held Ice, it is kept as is. Ice (held when played): Retain, and for the rest of
/// combat Ice Blocks deal damage AND give Block.
/// </summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class SnowBowl() : KirbyCard(2, CardType.Skill, CardRarity.Rare, TargetType.None)
{
    public override IReadOnlyList<CopyAbilityKind> SynergyAbilities => [CopyAbilityKind.Ice];

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromPower<IcePower>(), HoverTipFactory.FromCard<IceBlock>(IsUpgraded)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        KirbyFx.PlaySuperAbilitySound();
        var heldIce = SynergyActive;

        bool CanFreeze(CardModel card) => card is not IceBlock || (IsUpgraded && !card.IsUpgraded);
        var candidates = PileType.Hand.GetPile(Owner).Cards.Count(card => card != this && CanFreeze(card));
        if (candidates > 0)
        {
            var chosen = await CardSelectCmd.FromHand(ctx, Owner,
                new CardSelectorPrefs(SelectionScreenPrompt, 0, candidates), CanFreeze, this);
            foreach (var card in chosen.ToList())
                await CardCmd.Transform(card, KirbyMouth.CreateCard<IceBlock>(Owner, IsUpgraded));
        }

        if (heldIce)
            await PowerCmd.Apply<SnowBowlPower>(ctx, Owner.Creature, 1, Owner.Creature, this);
        else
            await CopyAbilities.Gain(ctx, Owner, CopyAbilityKind.Ice, upgraded: false, this);
    }
}

/// <summary>冰壶 (0 cost): you or an ally loses all Block and gains 1 Buffer per 10(8) Block lost. Exhaust. Stone: Retain, and it is not exhausted.</summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class CurlingStone() : KirbyCard(0, CardType.Skill, CardRarity.Uncommon, TargetType.AnyPlayer)
{
    public override IReadOnlyList<CopyAbilityKind> SynergyAbilities => [CopyAbilityKind.Stone];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("BlockPerBuffer", 10)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [HoverTipFactory.FromPower<BufferPower>()];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        // Single player has no target selection for AnyPlayer.
        var target = cardPlay.Target ?? Owner.Creature;
        var block = target.Block;
        if (block <= 0)
            return;

#if STS2_V111
        await CreatureCmd.LoseBlock(ctx, target, block, Owner.Creature);
#else
        await CreatureCmd.LoseBlock(target, block);
#endif
        var buffers = block / DynamicVars["BlockPerBuffer"].IntValue;
        if (buffers > 0)
            await PowerCmd.Apply<BufferPower>(ctx, target, buffers, Owner.Creature, this);
    }

    // Exhaust is written in the text instead of being a keyword, since Stone turns it off.
    protected override PileType ResultPile(PileType basePile) => SynergyActive ? basePile : PileType.Exhaust;

    protected override void OnUpgrade() => DynamicVars["BlockPerBuffer"].UpgradeValueBy(-2);
}

/// <summary>粉红恶魔: apply 1(2) Vulnerable and 1 Weak. If you have a copy ability, draw 1(2).</summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class PinkDemon() : KirbyCard(1, CardType.Skill, CardRarity.Common, TargetType.AnyEnemy)
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new PowerVar<VulnerablePower>(1), new PowerVar<WeakPower>(1), new CardsVar(1)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromPower<VulnerablePower>(), HoverTipFactory.FromPower<WeakPower>()];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        var target = cardPlay.Target!;
        await PowerCmd.Apply<VulnerablePower>(ctx, target, DynamicVars[nameof(VulnerablePower)].BaseValue, Owner.Creature, this);
        await PowerCmd.Apply<WeakPower>(ctx, target, DynamicVars[nameof(WeakPower)].BaseValue, Owner.Creature, this);
        if (CopyAbilities.HasAny(Owner))
            await CardPileCmd.Draw(ctx, DynamicVars.Cards.BaseValue, Owner);
    }

    protected override void OnUpgrade()
    {
        DynamicVars[nameof(VulnerablePower)].UpgradeValueBy(1);
        DynamicVars.Cards.UpgradeValueBy(1);
    }
}
