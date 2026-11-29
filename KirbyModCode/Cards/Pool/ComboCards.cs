using KirbyMod.Characters;
using KirbyMod.Mechanics;
using KirbyMod.Powers;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;

namespace KirbyMod.Cards;

/// <summary>
/// 深度睡眠 (Deep Sleep): Uncommon power, 0. Gain 1 Slumber and add a Sleep Ability card to hand. Upgraded: the card is
/// Sleep Ability+ and you also gain 3 Ability Conservation (each one keeps Sleep through one unblocked hit).
/// </summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class DeepSleep() : KirbyCard(0, CardType.Power, CardRarity.Uncommon, TargetType.Self)
{
    private const int UpgradedConservation = 3;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => IsUpgraded
        ?
        [
            HoverTipFactory.FromPower<KirbySlumberPower>(), HoverTipFactory.FromPower<SweetDreamsPower>(),
            HoverTipFactory.FromCard<SleepAbility>(true), HoverTipFactory.FromPower<AbilityConservationPower>(),
        ]
        :
        [
            HoverTipFactory.FromPower<KirbySlumberPower>(), HoverTipFactory.FromPower<SweetDreamsPower>(),
            HoverTipFactory.FromCard<SleepAbility>(),
        ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        await PowerCmd.Apply<KirbySlumberPower>(ctx, Owner.Creature, 1, Owner.Creature, this);
        if (IsUpgraded)
            await PowerCmd.Apply<AbilityConservationPower>(ctx, Owner.Creature, UpgradedConservation, Owner.Creature,
                this);
        await CardPileCmd.AddGeneratedCardToCombat(KirbyMouth.CreateCard<SleepAbility>(Owner, IsUpgraded),
            PileType.Hand, Owner);
    }
}

/// <summary>
/// 捕捉光束 (Capture Beam): Common attack, 2. Deal the turn number x4(5) damage and apply the turn number x2 Clock, then
/// gain Block equal to the target's Clock points. Beam: Retain.
/// </summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class CaptureBeam() : KirbyCard(2, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy)
{
    public override IReadOnlyList<CopyAbilityKind> SynergyAbilities => [CopyAbilityKind.Beam];

    // Damage and Clock share CalculationBase (0): damage = ExtraDamage x round, Clock = CalculationExtra x round.
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(0), new ExtraDamageVar(4),
        new CalculatedDamageVar(ValueProp.Move).WithMultiplier(BeamClock.Round),
        new CalculationExtraVar(2), new CalculatedVar("Clock").WithMultiplier(BeamClock.Round),
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => BeamClock.ClockTips();

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        var target = cardPlay.Target!;
        var clock = BeamClock.Amount(this);

        KirbyFx.PlaySound(KirbyFx.BeamSound);
        await DamageCmd.Attack(DynamicVars.CalculatedDamage)
            .FromCard(this, cardPlay)
            .Targeting(target)
            .WithBeam(Owner.Creature, () => [target])
            .Execute(ctx);
        if (!target.IsAlive)
            return;

        await PowerCmd.Apply<ClockPower>(ctx, target, clock, Owner.Creature, this);
        var block = ClockPower.PointsOf(target);
        if (block > 0)
            await CreatureCmd.GainBlock(Owner.Creature, block, ValueProp.Unpowered, cardPlay);
    }

    protected override void OnUpgrade() => DynamicVars.ExtraDamage.UpgradeValueBy(1);
}

/// <summary>
/// 光束机关枪 (Beam Blast): Uncommon attack, 1. Three times: apply 2(3) Clock, then deal damage equal to the target's
/// Clock points. Beam: Retain.
/// </summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class BeamGatling() : KirbyCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
{
    private const int Hits = 3;

    public override IReadOnlyList<CopyAbilityKind> SynergyAbilities => [CopyAbilityKind.Beam];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Clock", 2)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => BeamClock.ClockTips();

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        var target = cardPlay.Target!;

        KirbyFx.PlaySound(KirbyFx.BeamSound);
        for (var i = 0; i < Hits && target.IsAlive; i++)
        {
            await PowerCmd.Apply<ClockPower>(ctx, target, DynamicVars["Clock"].BaseValue, Owner.Creature, this);
            var points = ClockPower.PointsOf(target);
            if (points <= 0 || !target.IsAlive)
                continue;

            await DamageCmd.Attack(points)
                .FromCard(this, cardPlay)
                .Targeting(target)
                .WithBeam(Owner.Creature, () => [target])
                .Execute(ctx);
        }
    }

    protected override void OnUpgrade() => DynamicVars["Clock"].UpgradeValueBy(1);
}

/// <summary>火箭起步 (Rocket Start): Rare power, 2(1). Double your Dexterity. Wheel: Retain, gain 1 Block.</summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class RocketStart() : KirbyCard(2, CardType.Power, CardRarity.Rare, TargetType.Self)
{
    public override IReadOnlyList<CopyAbilityKind> SynergyAbilities => [CopyAbilityKind.Wheel];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(1, ValueProp.Move)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [HoverTipFactory.FromPower<DexterityPower>()];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        var synergy = SynergyActive;
        var kirby = Owner.Creature;
        var dex = kirby.GetPowerAmount<DexterityPower>();
        if (dex != 0)
            await PowerCmd.Apply<DexterityPower>(ctx, kirby, dex, kirby, this);
        if (synergy)
            await CreatureCmd.GainBlock(kirby, DynamicVars.Block, cardPlay);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

/// <summary>
/// 篝火 (Bonfire): Common skill, 1. Exhaust a card in hand and gain energy equal to its current cost (X cost: your
/// energy; unplayable: 0). Upgraded: then draw 1. Fire: Retain; this turn (upgraded: this combat), Burns played deal 4
/// more damage.
/// </summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class Bonfire() : KirbyCard(1, CardType.Skill, CardRarity.Common, TargetType.Self)
{
    private const int UpgradedDraw = 1;

    public override IReadOnlyList<CopyAbilityKind> SynergyAbilities => [CopyAbilityKind.Fire];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("BurnBonus", 4)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromCard<Burn>(), HoverTipFactory.FromPower(CopyAbilities.CanonicalPower(CopyAbilityKind.Fire))];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        var synergy = SynergyActive;

        if (PileType.Hand.GetPile(Owner).Cards.Count > 0)
        {
            var chosen = await CardSelectCmd.FromHand(ctx, Owner,
                new CardSelectorPrefs(CardSelectorPrefs.ExhaustSelectionPrompt, 1), null, this);
            foreach (var card in chosen.ToList())
            {
                var energy = card.EnergyCost.GetAmountToSpend();
                await CardCmd.Exhaust(ctx, card);
                if (energy > 0)
                    await PlayerCmd.GainEnergy(energy, Owner);
            }
        }

        if (IsUpgraded)
            await CardPileCmd.Draw(ctx, UpgradedDraw, Owner);

        if (!synergy)
            return;

        var bonus = DynamicVars["BurnBonus"].BaseValue;
        if (IsUpgraded)
            await PowerCmd.Apply<BonfirePower>(ctx, Owner.Creature, bonus, Owner.Creature, this);
        else
            await PowerCmd.Apply<BonfireTurnPower>(ctx, Owner.Creature, bonus, Owner.Creature, this);
    }
}

/// <summary>火焰缠身 (Flame Mantle): Uncommon power, 2(1). Whenever a Status enters your discard pile, draw 1. Fire: Retain.</summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class FlameMantle() : KirbyCard(2, CardType.Power, CardRarity.Uncommon, TargetType.Self)
{
    public override IReadOnlyList<CopyAbilityKind> SynergyAbilities => [CopyAbilityKind.Fire];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new CardsVar(1)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay) =>
        await PowerCmd.Apply<FlameMantlePower>(ctx, Owner.Creature, DynamicVars.Cards.BaseValue, Owner.Creature, this);

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

/// <summary>
/// 药瓶 (Medicine Bottle): Uncommon skill, 1, Exhaust. Apply 6(9) Doom, 2(4) Poison, 1 Frail; it loses 1(2) Strength
/// this turn. Gain Block equal to the number of different powers on it. Doctor: Retain, Replay 1.
/// </summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class MedicineBottle() : KirbyCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.AnyEnemy)
{
    public override IReadOnlyList<CopyAbilityKind> SynergyAbilities => [CopyAbilityKind.Doctor];

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<DoomPower>(6), new PowerVar<PoisonPower>(2), new PowerVar<FrailPower>(1),
        new DynamicVar("StrengthLoss", 1),
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromPower<DoomPower>(), HoverTipFactory.FromPower<PoisonPower>(),
        HoverTipFactory.FromPower<FrailPower>(), HoverTipFactory.FromPower<StrengthPower>(),
    ];

    public override int ModifyCardPlayCount(CardModel card, Creature? target, int playCount) =>
        card == this && SynergyActive ? playCount + 1 : playCount;

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        var target = cardPlay.Target!;
        var kirby = Owner.Creature;

        await PowerCmd.Apply<DoomPower>(ctx, target, DynamicVars[nameof(DoomPower)].BaseValue, kirby, this);
        await PowerCmd.Apply<PoisonPower>(ctx, target, DynamicVars[nameof(PoisonPower)].BaseValue, kirby, this);
        await PowerCmd.Apply<FrailPower>(ctx, target, DynamicVars[nameof(FrailPower)].BaseValue, kirby, this);

        // The Strength comes back at the end of its turn, as much as was actually lost (Artifact may block it).
        var before = target.GetPowerAmount<StrengthPower>();
        await PowerCmd.Apply<StrengthPower>(ctx, target, -DynamicVars["StrengthLoss"].BaseValue, kirby, this);
        var lost = before - target.GetPowerAmount<StrengthPower>();
        if (lost > 0)
            await PowerCmd.Apply<MedicineBottlePower>(ctx, target, lost, kirby, this);

        var kinds = target.Powers.Count(power => power.IsVisible);
        if (kinds > 0)
            await CreatureCmd.GainBlock(kirby, kinds, ValueProp.Unpowered, cardPlay);
    }

    protected override void OnUpgrade()
    {
        DynamicVars[nameof(DoomPower)].UpgradeValueBy(3);
        DynamicVars[nameof(PoisonPower)].UpgradeValueBy(2);
        DynamicVars["StrengthLoss"].UpgradeValueBy(1);
    }
}

/// <summary>
/// 巨石 (Boulder): Rare skill, 2. Lose 5 Dexterity, gain 4(5) Buffer. Stone: Retain; at the end of your turn, if it is in
/// your hand, gain 1 Buffer.
/// </summary>
[RegisterCard(typeof(KirbyCardPool))]
public sealed class Boulder() : KirbyCard(2, CardType.Skill, CardRarity.Rare, TargetType.Self)
{
    public override IReadOnlyList<CopyAbilityKind> SynergyAbilities => [CopyAbilityKind.Stone];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("DexLoss", 5), new PowerVar<BufferPower>(4)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromPower<DexterityPower>(), HoverTipFactory.FromPower<BufferPower>()];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        await PowerCmd.Apply<DexterityPower>(ctx, Owner.Creature, -DynamicVars["DexLoss"].BaseValue, Owner.Creature, this);
        await PowerCmd.Apply<BufferPower>(ctx, Owner.Creature, DynamicVars[nameof(BufferPower)].BaseValue, Owner.Creature,
            this);
    }

    // Not HasTurnEndInHandEffect: the game would move the card through the play pile to the discard pile, losing Retain.
    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || Pile?.Type != PileType.Hand || !SynergyActive || !Owner.Creature.IsAlive)
            return;

        await PowerCmd.Apply<BufferPower>(choiceContext, Owner.Creature, 1, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars[nameof(BufferPower)].UpgradeValueBy(1);
}
