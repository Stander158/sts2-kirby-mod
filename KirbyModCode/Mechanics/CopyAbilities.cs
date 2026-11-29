using System.Runtime.CompilerServices;
using KirbyMod.Cards;
using KirbyMod.Powers;
using KirbyMod.Relics;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;

namespace KirbyMod.Mechanics;

public enum CopyAbilityKind
{
    Sword,
    Boomerang,
    Stone,
    Fighter,
    Ice,
    Fire,
    Sleep,
    Plasma,
    Car,
    StarRod,
    Galaxia,
    Doctor,
    Wheel,
    Beam,

    /// <summary>Only from the V-O-I-D card; never random.</summary>
    Void,
}

/// <summary>How a given Inhale can succeed, decided from the target's intent when Inhale is played.</summary>
public enum InhaleOutcome
{
    /// <summary>The target attacks: its first attack on Kirby gives Mouthful equal to the damage of all its hits (they still land).</summary>
    FirstHit,

    /// <summary>The target adds status cards: the first one it gives Kirby is removed.</summary>
    BlockFirstStatusCard,

    /// <summary>Anything else: Inhale resolves with the fallback Mouthful at the start of Kirby's next turn.</summary>
    Fallback,

    /// <summary>The target is about to escape: it is stunned, then the inhale resolves like Fallback (Wheel in the mouth).</summary>
    Escape,
}

/// <summary>Inhale, Gooey Inhale and Scan: they start an inhale and count as "Inhale" for other effects.</summary>
public interface IInhaleCard;

/// <summary>Marks cards that gain Retain (and usually a bonus) while Kirby holds one of <see cref="SynergyAbilities" />.</summary>
public interface IAbilitySynergyCard
{
    IReadOnlyList<CopyAbilityKind> SynergyAbilities { get; }
}

public static class CopyAbilities
{
    /// <summary>Every ability you can inhale or roll at random (all but Void).</summary>
    public static readonly IReadOnlyList<CopyAbilityKind> All =
        Enum.GetValues<CopyAbilityKind>().Where(kind => kind != CopyAbilityKind.Void).ToList();

    /// <summary>
    /// Cards an ability hands out when gained: its Common and Rare ones, plus Frost for Ice and Fireball for Fire. Ice
    /// Blocks and Burns are not Ice's or Fire's cards. An upgraded ability hands out the card upgraded.
    /// </summary>
    private static readonly Dictionary<CopyAbilityKind, Type[]> AbilityCardTypes = new()
    {
        [CopyAbilityKind.Sword] = [typeof(Slash), typeof(RisingSlash), typeof(MachTornado)],
        [CopyAbilityKind.Boomerang] = [typeof(BoomerangThrow), typeof(RisingSlash)],
        [CopyAbilityKind.Stone] = [typeof(StonePunch)],
        [CopyAbilityKind.Fighter] = [typeof(ForceBlast), typeof(VacuumStrike)],
        [CopyAbilityKind.Ice] = [typeof(IceBreath), typeof(Frost)],
        [CopyAbilityKind.Fire] = [typeof(IceBreath), typeof(KirbyFireball)],
        [CopyAbilityKind.Sleep] = [],
        [CopyAbilityKind.Plasma] = [typeof(PlasmaCannon)],
        [CopyAbilityKind.Car] = [],
        [CopyAbilityKind.StarRod] = [],
        [CopyAbilityKind.Galaxia] = [],
        [CopyAbilityKind.Doctor] = [typeof(PillThrow), typeof(Experiment)],
        [CopyAbilityKind.Wheel] = [typeof(WheelCrush), typeof(HardTurn)],
        [CopyAbilityKind.Beam] = [typeof(BeamAttack), typeof(TimeChargeBeam)],
        [CopyAbilityKind.Void] = [],
    };

    /// <summary>The "gain copy ability X" card of each ability.</summary>
    private static readonly Dictionary<CopyAbilityKind, Type> AbilityCards = new()
    {
        [CopyAbilityKind.Sword] = typeof(SwordAbility),
        [CopyAbilityKind.Boomerang] = typeof(BoomerangAbility),
        [CopyAbilityKind.Stone] = typeof(StoneAbility),
        [CopyAbilityKind.Fighter] = typeof(FighterAbility),
        [CopyAbilityKind.Ice] = typeof(IceAbility),
        [CopyAbilityKind.Fire] = typeof(FireAbility),
        [CopyAbilityKind.Sleep] = typeof(SleepAbility),
        [CopyAbilityKind.Plasma] = typeof(PlasmaAbility),
        [CopyAbilityKind.Car] = typeof(CarKirby),
        [CopyAbilityKind.StarRod] = typeof(StarRodAbility),
        [CopyAbilityKind.Galaxia] = typeof(GalaxiaAbility),
        [CopyAbilityKind.Doctor] = typeof(DoctorAbility),
        [CopyAbilityKind.Wheel] = typeof(WheelieRider),
        [CopyAbilityKind.Beam] = typeof(BeamAbility),
    };

    private static readonly Dictionary<CopyAbilityKind, Type> AbilityPowers = new()
    {
        [CopyAbilityKind.Sword] = typeof(SwordPower),
        [CopyAbilityKind.Boomerang] = typeof(BoomerangPower),
        [CopyAbilityKind.Stone] = typeof(StonePower),
        [CopyAbilityKind.Fighter] = typeof(FighterPower),
        [CopyAbilityKind.Ice] = typeof(IcePower),
        [CopyAbilityKind.Fire] = typeof(FirePower),
        [CopyAbilityKind.Sleep] = typeof(SleepPower),
        [CopyAbilityKind.Plasma] = typeof(PlasmaPower),
        [CopyAbilityKind.Car] = typeof(CarPower),
        [CopyAbilityKind.StarRod] = typeof(StarRodPower),
        [CopyAbilityKind.Galaxia] = typeof(GalaxiaPower),
        [CopyAbilityKind.Doctor] = typeof(DoctorPower),
        [CopyAbilityKind.Wheel] = typeof(WheelPower),
        [CopyAbilityKind.Beam] = typeof(BeamPower),
        [CopyAbilityKind.Void] = typeof(VoidPower),
    };

    public const int GalaxiaRawDamage = 30;
    public const int StarRodHits = 5;

    // Base-game moves that give Burn. A Burn actually stopped by Inhale also switches the ability to Fire.
    private static readonly HashSet<string> BurnMoves = ["FLAMETHROWER_MOVE", "BURNING_GROWL_MOVE"];

    // Aeonglass's move that shuffles Wither into your deck.
    private static readonly HashSet<string> BeamMoves = ["INCREASING_INTENSITY_MOVE"];

    /// <summary>
    /// Reads the enemy's current intents (DESIGN.md, 意图对应表). Mouthful prefers damage; the ability goes by
    /// priority: raw hit ≥ 30 (Galaxia) &gt; 5+ hits (Star Rod) &gt; Burn &gt; Wither (Beam) &gt; summon (Plasma) &gt; defend &gt; buff
    /// &gt; debuff &gt; attack &gt; Sleep.
    /// </summary>
    /// <summary>The ability and outcome for inhaling <paramref name="enemy" />; a null ability means a random one (unknown intent).</summary>
    public static (CopyAbilityKind? Kind, InhaleOutcome Outcome) ReadIntent(Creature enemy)
    {
        var move = enemy.Monster?.NextMove;
        var intents = move?.Intents ?? [];

        var attacks = intents.OfType<AttackIntent>().ToList();
        var attack = attacks.Count > 0;
        var multiAttack = attacks.Any(i => i is MultiAttackIntent);
        var maxHits = attack ? attacks.Max(i => i.Repeats) : 0;
        var maxRawDamage = attack ? attacks.Max(i => i.DamageCalc?.Invoke() ?? 0m) : 0m;
        var defend = intents.Any(i => i is DefendIntent);
        var buff = intents.Any(i => i is BuffIntent);
        var summon = intents.Any(i => i is SummonIntent);
        var status = intents.Any(i => i is StatusIntent);
        var debuff = intents.Any(i => i is DebuffIntent or CardDebuffIntent);
        var burn = status && move != null && BurnMoves.Contains(move.Id);
        var beam = status && move != null && BeamMoves.Contains(move.Id);
        var unknown = intents.Any(i => i is UnknownIntent or HiddenIntent);

        if (intents.Any(i => i is EscapeIntent))
            return (CopyAbilityKind.Wheel, InhaleOutcome.Escape);

        CopyAbilityKind? kind = maxRawDamage >= GalaxiaRawDamage ? CopyAbilityKind.Galaxia
            : maxHits >= StarRodHits ? CopyAbilityKind.StarRod
            : burn ? CopyAbilityKind.Fire
            : beam ? CopyAbilityKind.Beam
            : summon ? CopyAbilityKind.Plasma
            : defend ? CopyAbilityKind.Stone
            : buff ? CopyAbilityKind.Fighter
            : status ? CopyAbilityKind.Ice
            : debuff ? CopyAbilityKind.Doctor
            : attack ? multiAttack ? CopyAbilityKind.Boomerang : CopyAbilityKind.Sword
            : unknown ? null
            : CopyAbilityKind.Sleep;

        var outcome = attack ? InhaleOutcome.FirstHit
            : status ? InhaleOutcome.BlockFirstStatusCard
            : InhaleOutcome.Fallback;

        return (kind, outcome);
    }

    private sealed class RoundDamage
    {
        public int Round = -1;
        public int Total;
    }

    private static readonly ConditionalWeakTable<Player, RoundDamage> DamageThisRound = new();

    /// <summary>
    /// Adds damage Kirby took from enemies this round; true once the round's total reaches the threshold (the total
    /// then starts over, so a further threshold's worth triggers again).
    /// </summary>
    public static bool AddRoundDamage(Player player, int damage)
    {
        var round = player.Creature.CombatState?.RoundNumber ?? 0;
        var entry = DamageThisRound.GetOrCreateValue(player);
        if (entry.Round != round)
        {
            entry.Round = round;
            entry.Total = 0;
        }

        entry.Total += damage;
        if (entry.Total < HeavyHitThreshold(player))
            return false;

        entry.Total = 0;
        return true;
    }

    /// <summary>Damage within one round that makes Kirby lose his abilities without Copy Essence Deluxe.</summary>
    public const int DefaultHeavyHit = 6;

    /// <summary>Damage within one round that makes Kirby lose his abilities (12 with Copy Essence Deluxe).</summary>
    public static int HeavyHitThreshold(Player player) =>
        player.GetRelic<CopyEssenceDeluxe>() != null ? CopyEssenceDeluxe.HeavyHit : DefaultHeavyHit;

    /// <summary>
    /// Enough damage this round: every held ability that can be lost this way is lost (its cards exhausted), or 1
    /// Ability Conservation is spent instead. The starter relic then returns Inhale.
    /// </summary>
    public static async Task OnHeavyHit(PlayerChoiceContext ctx, Player player, DamageResult? hit = null)
    {
        var losing = Held(player).Where(power => power.LostToHeavyHits).ToList();
        if (losing.Count == 0)
            return;

        if (await SpendConservation(player.Creature, hit))
            return;

        foreach (var power in losing)
            await KirbyMouth.LoseAbility(ctx, player, power);
        await AfterAbilityLost(player);
    }

    private static readonly ConditionalWeakTable<DamageResult, object> ConservedHits = new();

    /// <summary>
    /// Ability Conservation saves the abilities <paramref name="hit" /> would take: true if it did. One hit spends at
    /// most 1, even when it both reaches the round threshold and hits Sleep (Smash Bros. Kirby).
    /// </summary>
    public static async Task<bool> SpendConservation(Creature kirby, DamageResult? hit)
    {
        if (hit != null && ConservedHits.TryGetValue(hit, out _))
            return true;
        if (kirby.GetPower<AbilityConservationPower>() is not { } conservation)
            return false;

        await PowerCmd.Decrement(conservation);
        if (hit != null)
            ConservedHits.AddOrUpdate(hit, new object());
        return true;
    }

    /// <summary>The starter relic's "an ability was lost" effect (returns Inhale), after damage or a deliberate drop.</summary>
    public static async Task AfterAbilityLost(Player player)
    {
        foreach (var relic in player.Relics.OfType<CopyAbilityRelicBase>().ToList())
            await relic.AfterAbilityLost();
    }

    /// <summary>Kirby's current copy abilities: one, or several with Smash Bros. Kirby.</summary>
    public static IReadOnlyList<CopyAbilityPower> Held(Player player) =>
        player.Creature.Powers.OfType<CopyAbilityPower>().ToList();

    public static bool Has(Player? player, IReadOnlyList<CopyAbilityKind> kinds) =>
        player != null && Held(player).Any(power => power.CountsAs.Any(kinds.Contains));

    public static bool HasAny(Player player) => Held(player).Count > 0;

    /// <summary>
    /// Gives Kirby the copy ability <paramref name="kind" />. Without Smash Bros. Kirby the previous abilities are lost
    /// first (their cards exhausted); with it they stay, and regaining a held ability repeats its on-gain effect.
    /// Under Super Ability its on-gain effects are doubled (tripled under Super Ability+): the ability's own effect and
    /// the cards it hands out, not Drop Ability or the "whenever you gain a copy ability" effects (Galaxy Wish, Enhanced Inhale).
    /// Void is not affected by Super Ability and does not use it up. While Kirby holds Void nothing else can be gained:
    /// he gets Ability Lock instead.
    /// </summary>
    public static async Task Gain(PlayerChoiceContext ctx, Player player, CopyAbilityKind kind, bool upgraded,
        CardModel? source, PileType dropAbilityPile = PileType.Hand, bool keepOthers = false, bool allowEndTurn = true)
    {
        var kirby = player.Creature;

        if (kind != CopyAbilityKind.Void && await KirbyMouth.BlockedByVoid(ctx, player))
            return;

        // Sleep has its own sound (SleepPower).
        if (kind != CopyAbilityKind.Sleep)
            KirbyFx.PlaySound(KirbyFx.AbilityGainSound);

        // Void ignores Super Ability: no bonus, and the stack is kept.
        var times = 1;
        if (kind == CopyAbilityKind.Void)
        {
        }
        else if (kirby.GetPower<SuperAbilityPlusPower>() is { } superPlus)
        {
            times = 3;
            await PowerCmd.Decrement(superPlus);
        }
        else if (kirby.GetPower<SuperAbilityPower>() is { } super)
        {
            times = 2;
            await PowerCmd.Decrement(super);
        }

        if (!keepOthers && !kirby.HasPower<SmashBrosPower>())
            await KirbyMouth.LoseCopyAbility(ctx, player);

        var power = await GainOnce(ctx, player, kind, upgraded, source, dropAbilityPile, times);

        // Last: Sleep ends the turn.
        if (allowEndTurn && power.EndsTurnOnGain)
            PlayerCmd.EndTurn(player, canBackOut: false);
    }

    /// <summary>
    /// One gain of <paramref name="kind" />: apply the power (or reuse the held one), hand out its card and Drop
    /// Ability, fire the "whenever you gain a copy ability" effects, then its own on-gain effect. Super Ability's
    /// <paramref name="multiplier" /> scales the ability's cards and on-gain effect only.
    /// </summary>
    private static async Task<CopyAbilityPower> GainOnce(PlayerChoiceContext ctx, Player player, CopyAbilityKind kind,
        bool upgraded, CardModel? source, PileType dropAbilityPile, int multiplier)
    {
        var kirby = player.Creature;

        var power = Held(player).FirstOrDefault(held => held.Kind == kind);
        if (power == null)
        {
            power = (CopyAbilityPower)CanonicalPower(kind).ToMutable();
            power.Upgraded = upgraded;
            await PowerCmd.Apply(ctx, power, kirby, 1, kirby, source);
        }
        else
        {
            power.Upgraded |= upgraded;
        }

        for (var i = 0; i < multiplier; i++)
            await GrantAbilityCard(player, kind, upgraded);
        if (dropAbilityPile == PileType.Hand)
            await KirbyMouth.AddToHandIfMissing<DropAbility>(player);
        else if (!KirbyMouth.LivePiles.SelectMany(pile => pile.GetPile(player).Cards).Any(card => card is DropAbility))
            await CardPileCmd.AddGeneratedCardToCombat(KirbyMouth.CreateCard<DropAbility>(player, false),
                dropAbilityPile, player, CardPilePosition.Random);

        if (kirby.GetPower<GalaxyWishPower>() is { } wish)
            await PlayerCmd.GainEnergy(wish.Amount, player);
        if (kirby.HasPower<EnhancedInhalePower>())
            await KirbyMouth.PutInhaleIntoHand(player, includeLivePiles: true);

        power.GainMultiplier = multiplier;
        try
        {
            await power.OnGained(ctx, player);
        }
        finally
        {
            power.GainMultiplier = 1;
        }

        return power;
    }

    /// <summary>
    /// Puts 1 random card of <paramref name="kind" /> into hand (upgraded if the ability is), Ethereal and Exhaust.
    /// Losing the ability leaves it where it is.
    /// </summary>
    private static async Task GrantAbilityCard(Player player, CopyAbilityKind kind, bool upgraded)
    {
        var candidates = AbilityCardTypes[kind];
        if (candidates.Length == 0)
            return;

        var type = player.RunState.Rng.CombatCardGeneration.NextItem(candidates.ToList())!;
        var card = await GrantCard(player, type);
        if (card != null && upgraded && card.IsUpgradable)
            CardCmd.Upgrade(card);
    }

    /// <summary>Creates a card of <paramref name="type" /> in hand for a copy ability: Ethereal and Exhaust.</summary>
    public static async Task<CardModel?> GrantCard(Player player, Type type)
    {
        var combatState = player.Creature.CombatState;
        if (combatState == null)
            return null;

        var card = combatState.CreateCard(ModelDb.GetById<CardModel>(ModelDb.GetId(type)), player);
        card.AddKeyword(CardKeyword.Ethereal);
        card.AddKeyword(CardKeyword.Exhaust);
        await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Hand, player);
        return card;
    }

    /// <summary>The cards <paramref name="kind" /> hands out (Galaxia uses Sword's).</summary>
    public static IReadOnlyList<Type> CardsOf(CopyAbilityKind kind) => AbilityCardTypes[kind];

    /// <summary>Whether <paramref name="kind" /> has a "gain copy ability X" card (Void has none).</summary>
    public static bool HasAbilityCard(CopyAbilityKind kind) => AbilityCards.ContainsKey(kind);

    public static CardModel CreateAbilityCard(Player player, CopyAbilityKind kind)
    {
        var combatState = player.Creature.CombatState
                          ?? throw new InvalidOperationException("Copy ability cards are only created in combat.");
        var card = combatState.CreateCard(ModelDb.GetById<CardModel>(ModelDb.GetId(AbilityCards[kind])), player);

        if (player.Creature.HasPower<GalaxyWishRecyclePower>())
            card.RemoveKeyword(CardKeyword.Exhaust);
        return card;
    }

    /// <summary>The canonical power of an ability (for hover tips; use ToMutable to apply it).</summary>
    public static PowerModel CanonicalPower(CopyAbilityKind kind) =>
        ModelDb.GetById<PowerModel>(ModelDb.GetId(AbilityPowers[kind]));
}
