using KirbyMod.Characters;
using KirbyMod.Mechanics;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace KirbyMod.Relics;

/// <summary>
/// Kirby's starter relic and its Touch of Orobas upgrade. Whenever Kirby loses a copy ability to damage
/// (<see cref="CopyAbilities.OnHeavyHit" />) or drops it, Inhale returns from the exhaust pile to hand.
/// (Innate moved to upgraded Inhale itself on 2026-11-28.)
/// </summary>
public abstract class CopyAbilityRelicBase : ModRelicTemplate
{
    public override RelicAssetProfile AssetProfile => KirbyArt.Relic("ability_essence");

    public override RelicRarity Rarity => RelicRarity.Starter;

    public async Task AfterAbilityLost()
    {
        if (await KirbyMouth.PutInhaleIntoHand(Owner))
            Flash();
    }
}

/// <summary>复制能力 (starter).</summary>
[RegisterRelic(typeof(KirbyRelicPool))]
[RegisterCharacterStarterRelic(typeof(Kirby), Order = 0)]
[RegisterTouchOfOrobasRefinement(typeof(CopyEssenceDeluxe))]
public sealed class CopyAbility : CopyAbilityRelicBase;

/// <summary>豪华复制精华 (Touch of Orobas upgrade of Copy Ability): abilities are only lost after 12 or more damage in a round.</summary>
[RegisterRelic(typeof(KirbyRelicPool))]
public sealed class CopyEssenceDeluxe : CopyAbilityRelicBase
{
    public const int HeavyHit = 12;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("HpLoss", HeavyHit)];
}
