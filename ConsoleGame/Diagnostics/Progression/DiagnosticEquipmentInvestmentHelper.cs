using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Progression;

public enum EquipmentInvestmentType
{
    Purchase,
    Enchant,
    Reforge // Reserved for a future policy; never offered/executed by this batch.
}

// Historical samples must come from encounters already observed. The fallback is a public
// progression profile, not a preview of the generated monsters on the next floor.
public sealed record EquipmentCombatSample(decimal EnemyHealth, decimal EnemyDefense, decimal EnemyResistance,
    decimal EnemyStandardDamage, DamageType EnemyDamageType, decimal EnemyActsFirstProbability, decimal Weight = 1M,
    decimal EnemyElementalDamage = 0M, ElementType? EnemyElement = null, ElementType? EnemyResilience = null, ElementType? EnemyVulnerability = null, bool IsImmediate = true)
{
    public void Validate()
    {
        if (EnemyHealth <= 0M || EnemyDefense < 0M || EnemyResistance < 0M || EnemyStandardDamage < 0M ||
            EnemyElementalDamage < 0M || Weight <= 0M || EnemyActsFirstProbability is < 0M or > 1M || !Enum.IsDefined(EnemyDamageType))
            throw new ArgumentException("Invalid equipment planning sample.");
        // Null element with positive elemental damage denotes an unknown, uniformly distributed affinity.
        if ((EnemyElement.HasValue && !Enum.IsDefined(EnemyElement.Value)) ||
            (EnemyResilience.HasValue && !Enum.IsDefined(EnemyResilience.Value)) ||
            (EnemyVulnerability.HasValue && !Enum.IsDefined(EnemyVulnerability.Value)))
            throw new ArgumentException("Invalid element in equipment planning sample.");
    }
}

public sealed class EquipmentInvestmentContext
{
    public IReadOnlyList<EquipmentCombatSample> Samples { get; }
    public string Source { get; }
    public decimal TotalWeight { get; }
    public bool HasImmediateSamples { get; }

    public EquipmentInvestmentContext(IEnumerable<EquipmentCombatSample> samples, string source)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("A planning source is required.", nameof(source));
        var snapshot = samples.ToArray();
        if (snapshot.Length == 0) throw new ArgumentException("At least one planning sample is required.", nameof(samples));
        foreach (var sample in snapshot) sample.Validate();
        Samples = Array.AsReadOnly(snapshot);
        Source = source;
        TotalWeight = snapshot.Sum(x => x.Weight);
        HasImmediateSamples = snapshot.Any(x => x.IsImmediate);
    }

    public static EquipmentInvestmentContext CreateDefault(Player player, int? expectedFloor = null, bool preparingForBoss = false)
    {
        ArgumentNullException.ThrowIfNull(player);
        var planningLevel = Math.Max(player.Level, expectedFloor ?? player.Level);
        var samples = new List<EquipmentCombatSample>();
        // Current/next public progression envelopes. The future samples contribute to permanent
        // investment value, but cannot by themselves trigger an immediate health emergency.
        // Threat weights and initiative probabilities are provisional, not measured frequencies.
        AddLevel(planningLevel, 0.75M, true, preparingForBoss);
        if (planningLevel < 30) AddLevel(planningLevel + 1, 0.25M, false, false);
        return new EquipmentInvestmentContext(samples, $"Public archetype scaling, floor {planningLevel}; balanced damage types and one-floor horizon");

        void AddLevel(int level, decimal horizonWeight, bool immediate, bool boss)
        {
            var profile = MonsterScalingProfileHelper.FromPlayerAtLevel(player, level);
            var bands = new List<(decimal Hits, decimal AttackRatio, decimal MitigationPerLevel, decimal Weight, decimal Speed, bool Elemental)>
                { (2M, 0.225M, 1.5M, 0.50M, 3M, false) };
            if (level >= 2) bands.Add((3M, 0.35M, 2.25M, 0.30M, 4M, true));
            if (level >= 3) bands.Add((4.5M, 0.475M, 3M, 0.20M, 5M, true));
            if (level >= 6) bands.Add((6M, 0.60M, 4M, 0.10M, 6M, true));
            if (boss) bands.Add((10M, 0.75M, 5M, 0.50M, 7M, true));
            var bandWeight = bands.Sum(b => b.Weight);
            foreach (var type in new[] { DamageType.Martial, DamageType.Magical })
            {
                foreach (var band in bands)
                {
                    var totalMitigation = level * band.MitigationPerLevel;
                    var dominant = totalMitigation * 0.75M;
                    var secondary = totalMitigation - dominant;
                    var defense = type == DamageType.Martial ? dominant : secondary;
                    var resistance = type == DamageType.Magical ? dominant : secondary;
                    var actsFirst = Math.Clamp((band.Speed + 1M - player.GetBaseStat(StatType.Speed)) / 2M, 0M, 1M);
                    var attack = Math.Max(1M, profile.MaxHealth * band.AttackRatio);
                    var elemental = band.Elemental ? Math.Max(1M, Math.Round(attack * 0.15M, MidpointRounding.AwayFromZero)) : 0M;
                    samples.Add(new EquipmentCombatSample(Math.Max(1M, profile.BaseDamage * band.Hits), defense, resistance, attack,
                        type, actsFirst, horizonWeight * band.Weight / bandWeight / 2M, elemental, IsImmediate: immediate));
                }
            }
        }
    }
}

public sealed record EquipmentCombatProjection(decimal ExpectedBasicDamage, decimal ExpectedRounds, decimal ExpectedHealthLoss,
    decimal WorstSampleHealthLoss, decimal EffectiveDefense, decimal EffectiveResistance, int PrimaryDurability,
    int BackupDurability, decimal DurabilityUtility)
{
    public long CarriedDurability => (long)PrimaryDurability + BackupDurability;
}

public sealed record EquipmentInvestmentCandidate(Item Item, Item? DisplacedItem, EquipmentInvestmentType InvestmentType,
    decimal GrossCost, decimal ExpectedSaleRevenue, bool SellDisplaced, decimal ExpectedAttackGain,
    decimal ExpectedDefenseGain, decimal ExpectedResistanceGain, decimal ExpectedEffectiveDefenseGain, decimal ExpectedEffectiveResistanceGain,
    int PrimaryDurabilityDelta, int ProjectedPrimaryDurability, int ProjectedBackupDurability,
    decimal ExpectedUtilityGain, decimal LowerQuartileUtilityGain, decimal RiskAdjustedUtilityGain)
{
    public decimal NetCost => GrossCost - ExpectedSaleRevenue;
    public decimal PriorityScore => RiskAdjustedUtilityGain / (decimal)Math.Sqrt((double)Math.Max(1M, NetCost));
}

public static class DiagnosticEquipmentInvestmentHelper
{
    internal static readonly ElementType[] Elements = Enum.GetValues<ElementType>();
    internal static readonly int ArmorSlotCount = Enum.GetValues<ArmorType>().Length;
    internal sealed record WeaponProjection(Weapon Item, int Attack, int RunePower, ElementType? Element, DamageType Type, int Durability);
    internal sealed record ArmorProjection(Armor Item, int Defense, int Resistance, int RunePower, ElementType? Element, int Durability);
    internal sealed record Loadout(WeaponProjection? Weapon, IReadOnlyList<ArmorProjection> Armor, int BackupDurability);

    internal static WeaponProjection Project(Weapon w, int attackGain = 0) => new(w, checked(w.AttackPower + attackGain),
        w.GetEquippedRuneElementalPower(), w.EquippedRune?.InventoryRune.Rune.Element, w.DamageType, w.Durability);
    internal static ArmorProjection Project(Armor a, int defenseGain = 0, int resistanceGain = 0) => new(a,
        checked(a.DefensePower + defenseGain), checked(a.Resistance + resistanceGain), a.GetEquippedRuneElementalPower(),
        a.EquippedRune?.InventoryRune.Rune.Element, a.Durability);

    internal static decimal GetIntrinsicWeaponAttackBonus(Archetype archetype, DamageType weaponDamageType)
    {
        ArgumentNullException.ThrowIfNull(archetype);

        if (!Enum.IsDefined(weaponDamageType))
            throw new ArgumentOutOfRangeException(nameof(weaponDamageType));

        return archetype.ArchetypeType switch
        {
            ArchetypeType.Martial => archetype.AttackBonus,

            ArchetypeType.Magical => archetype.MagicBonus,

            ArchetypeType.Hybrid => weaponDamageType switch
            {
                DamageType.Martial => archetype.AttackBonus,
                DamageType.Magical => archetype.MagicBonus,
                DamageType.Hybrid => (archetype.AttackBonus + archetype.MagicBonus) / 2M,
                _ => throw new ArgumentOutOfRangeException(nameof(weaponDamageType))
            },

            _ => throw new ArgumentOutOfRangeException(nameof(archetype.ArchetypeType))
        };
    }

    public static int GetSlot(Item item) => item switch { Weapon => 0, Armor a => 1 + (int)a.ArmorType, _ => throw new ArgumentException("Equipment required.", nameof(item)) };

    public static bool IsUsable(Player player, Item item) => item switch
    {
        Weapon w => Compatible(player, w),
        Armor a => a.Durability > 0 && a.RequiredLevel <= player.Level,
        _ => false
    };

    internal static Loadout Capture(Player p, Item? replacement = null, Item? removeFromInventory = null, Item? enchant = null, EnchantmentGainOutcome gain = default)
    {
        using var profileLoadoutCapture = DiagnosticProfiler.Measure(ProfileArea.LoadoutCapture);
        var current = GetEquippedWeapon(p);
        var primary = replacement as Weapon ?? current;
        var projectedWeapon = primary == null ? null : Project(primary, ReferenceEquals(primary, enchant) ? gain.AttackGain : 0);
        var armor = GetEquippedArmor(p).Where(a => replacement is not Armor r || a.ArmorType != r.ArmorType).ToList();
        if (replacement is Armor added) armor.Add(added);
        var projectedArmor = armor.Select(a => Project(a, ReferenceEquals(a, enchant) ? gain.DefenseGain : 0,
            ReferenceEquals(a, enchant) ? gain.ResistanceGain : 0)).ToArray();
        var backupDurability = p.Inventory.Items.OfType<Weapon>().Where(w => !ReferenceEquals(w, primary) && !ReferenceEquals(w, removeFromInventory) && Compatible(p, w))
            .Select(w => w.Durability).DefaultIfEmpty(0).Max();
        return new Loadout(projectedWeapon, projectedArmor, backupDurability);
    }

    internal static (decimal Defense, decimal Resistance) EffectiveMitigation(Player p, IReadOnlyList<ArmorProjection> armor) =>
        (Math.Max(0M, p.Archetype.DefenseBonus + ArmorContributionCalculator.CalculateArmorContribution(armor.Select(a => a.Defense))),
         Math.Max(0M, p.Archetype.ResistanceBonus + ArmorContributionCalculator.CalculateArmorContribution(armor.Select(a => a.Resistance))));

    internal static decimal Outgoing(Player p, WeaponProjection? weapon, EquipmentCombatSample sample)
    {
        if (weapon == null)
            return 0M;

        var bonus = GetIntrinsicWeaponAttackBonus(p.Archetype, weapon.Type);

        var standard = DamageCalculator.CalculateStandardDamage(
            Math.Max(0M, bonus + weapon.Attack),
            weapon.Type,
            sample.EnemyDefense,
            sample.EnemyResistance);

        var elemental = weapon.Element.HasValue && weapon.RunePower > 0
            ? DamageCalculator.CalculateMonsterPrimordialDamage(
                weapon.RunePower, weapon.Element.Value,
                sample.EnemyResilience, sample.EnemyVulnerability)
            : 0M;

        return (decimal)DamageCalculator.RoundFinalDamage(standard)
               + DamageCalculator.RoundFinalDamage(elemental);
    }

    // Shared production mitigation/rounding primitive. Rune utility retains its own
    // per-affinity marginal averaging; do not substitute whole-loadout averages.
    internal static int GetRoundedPlayerElementalDamage(decimal damage, int resilience) =>
        DamageCalculator.RoundFinalDamage(DamageCalculator.CalculatePlayerPrimordialDamage(damage, resilience));

    internal static decimal GetRoundedStandardIncoming(EquipmentCombatSample sample, decimal defense, decimal resistance) =>
        DamageCalculator.RoundFinalDamage(DamageCalculator.CalculateStandardDamage(sample.EnemyStandardDamage, sample.EnemyDamageType, defense, resistance));

    internal static Dictionary<ElementType, int> BuildElementalRunePowers(IReadOnlyList<ArmorProjection> armor)
    {
        var powers = Elements.ToDictionary(element => element, _ => 0);
        foreach (var piece in armor)
            if (piece.Element.HasValue && powers.TryGetValue(piece.Element.Value, out var current))
                powers[piece.Element.Value] = checked(current + piece.RunePower);
        return powers;
    }

    internal static decimal GetRoundedElementalIncoming(EquipmentCombatSample sample, IReadOnlyDictionary<ElementType, int> powers)
    {
        if (sample.EnemyElementalDamage <= 0M) return 0M;
        if (sample.EnemyElement.HasValue) return GetRoundedPlayerElementalDamage(sample.EnemyElementalDamage, powers[sample.EnemyElement.Value]);
        decimal sum = 0M;
        foreach (var element in Elements) sum += GetRoundedPlayerElementalDamage(sample.EnemyElementalDamage, powers[element]);
        return sum / Elements.Length;
    }

    // Retain the independent reference path for standalone assessments and score equivalence tests.
    private static decimal Incoming(IReadOnlyList<ArmorProjection> armor, decimal defense, decimal resistance, EquipmentCombatSample sample)
    {
        var standard = DamageCalculator.CalculateStandardDamage(sample.EnemyStandardDamage, sample.EnemyDamageType, defense, resistance);
        if (sample.EnemyElementalDamage <= 0M) return DamageCalculator.RoundFinalDamage(standard);
        decimal Elemental(ElementType element) => GetRoundedPlayerElementalDamage(sample.EnemyElementalDamage,
            armor.Where(a => a.Element == element).Sum(a => a.RunePower));
        var elemental = sample.EnemyElement.HasValue ? Elemental(sample.EnemyElement.Value) : Elements.Average(Elemental);
        return DamageCalculator.RoundFinalDamage(standard) + elemental;
    }

    private static EquipmentCombatProjection Assess(Player p, Loadout loadout, EquipmentInvestmentContext context, int targetDurability)
    {
        using var profileLoadoutAssessment = DiagnosticProfiler.Measure(ProfileArea.LoadoutAssessment);
        DiagnosticProfiler.Add(ProfileCount.ContextSamples, context.Samples.Count);
        var (defense, resistance) = EffectiveMitigation(p, loadout.Armor);
        var weight = context.TotalWeight;
        decimal damage = 0M, rounds = 0M, healthLoss = 0M, worstLoss = 0M;
        var hasImmediate = context.HasImmediateSamples;
        foreach (var sample in context.Samples)
        {
            var hit = Outgoing(p, loadout.Weapon, sample);
            // Basic-attack proxy only. Blend integer kill thresholds with a fractional term so
            // a useful gain toward a future threshold is not always valued at zero.
            var fractional = hit <= 0M ? 100M : Math.Clamp(sample.EnemyHealth / hit, 1M, 100M);
            var turns = 0.65M * Math.Ceiling(fractional) + 0.35M * fractional;
            var enemyActions = Math.Max(0M, turns - 1M + sample.EnemyActsFirstProbability);
            var loss = enemyActions * Incoming(loadout.Armor, defense, resistance, sample);
            damage += hit * sample.Weight;
            rounds += turns * sample.Weight;
            healthLoss += loss * sample.Weight;
            if (sample.IsImmediate || !hasImmediate) worstLoss = Math.Max(worstLoss, loss);
        }
        var primary = loadout.Weapon?.Durability ?? 0;
        var carried = (long)primary + loadout.BackupDurability;
        var coverage = Math.Min(1M, carried / (decimal)Math.Max(1, targetDurability));
        var armorDurability = loadout.Armor.Sum(a => (decimal)a.Durability) / (ArmorSlotCount * Item.MAX_DURABILITY);
        var durability = 0.60M * coverage + 0.25M * primary / Item.MAX_DURABILITY + 0.15M * armorDurability;
        return new EquipmentCombatProjection(damage / weight, rounds / weight, healthLoss / weight, worstLoss, defense, resistance,
            primary, loadout.BackupDurability, durability);
    }

    public static EquipmentCombatProjection AssessCurrent(Player p, EquipmentInvestmentContext context, int targetDurability)
    {
        using var profileBaselineAssessment = DiagnosticProfiler.Measure(ProfileArea.BaselineAssessment);
        return Assess(p, Capture(p), context, targetDurability);
    }

    // These scores evaluate the actual marginal contribution to the whole current loadout.
    // The unweighted helpers remain available for Benchmark and ReserveFirst controls.
    public static decimal GetContextualArmorScore(Player p, Armor candidate, EquipmentInvestmentContext context)
    {
        using var profileArmorScore = DiagnosticProfiler.Measure(ProfileArea.ArmorScore);
        var without = GetEquippedArmor(p).Where(a => a.ArmorType != candidate.ArmorType).Select(a => Project(a)).ToArray();
        var including = without.Append(Project(candidate)).ToArray();
        var (d0, r0) = EffectiveMitigation(p, without);
        var (d1, r1) = EffectiveMitigation(p, including);
        var gain = context.Samples.Sum(s => s.Weight * (Incoming(without, d0, r0, s) - Incoming(including, d1, r1, s))) / context.TotalWeight;
        // A small tie-break preserves progression value when current low-threat samples already
        // hit the minimum damage floor; the investment utility itself uses actual damage savings.
        return gain + 0.01M * (d1 - d0 + r1 - r0);
    }

    public static decimal GetContextualWeaponScore(Player p, Weapon candidate, EquipmentInvestmentContext context)
    {
        using var profileWeaponScore = DiagnosticProfiler.Measure(ProfileArea.WeaponScore);
        var weapon = Project(candidate);
        return context.Samples.Sum(s => s.Weight * Outgoing(p, weapon, s)) / context.TotalWeight;
    }

    private static decimal Utility(Player p, EquipmentCombatProjection before, EquipmentCombatProjection after, AdaptiveProgressionOptions options)
    {
        var roundGain = (before.ExpectedRounds - after.ExpectedRounds) / Math.Max(1M, before.ExpectedRounds);
        // Small damage headroom credit avoids treating every improvement beyond a current
        // one-hit threshold as worthless. The main signal remains projected encounter exposure.
        var damageGain = Math.Clamp((after.ExpectedBasicDamage - before.ExpectedBasicDamage) / Math.Max(1M, before.ExpectedBasicDamage), -1M, 1M);
        var offensive = 0.85M * roundGain + 0.15M * damageGain;
        var survival = Math.Clamp((before.ExpectedHealthLoss - after.ExpectedHealthLoss) / Math.Max(1M, p.MaxHealth), -2M, 2M);
        var durability = after.DurabilityUtility - before.DurabilityUtility;
        return options.OffensiveInvestmentWeight * offensive + options.SurvivalInvestmentWeight * survival + options.DurabilityInvestmentWeight * durability;
    }

    public static EquipmentInvestmentCandidate? EvaluatePurchase(Player p, Item item, EquipmentInvestmentContext context,
        CombatPolicy policy, AdaptiveProgressionOptions options, int targetDurability) =>
        EvaluatePurchase(p, item, context, policy, options, targetDurability, null);

    public static EquipmentInvestmentCandidate? EvaluatePurchase(Player p, Item item, EquipmentInvestmentContext context,
        CombatPolicy policy, AdaptiveProgressionOptions options, int targetDurability, DiagnosticLoadoutAssessmentContext? assessment)
    {
        using var profilePurchaseEvaluation = DiagnosticProfiler.Measure(ProfileArea.PurchaseEvaluation, allocations: true);
        if (!IsUsable(p, item) || item.Inventory != null || item.Monster != null || item.GetBuyPrice() < 0M) return null;
        var previous = p.Equipment.OfType<Item>().FirstOrDefault(i => (i is Weapon or Armor) && GetSlot(i) == GetSlot(item));
        assessment ??= new DiagnosticLoadoutAssessmentContext(p, context, targetDurability);
        assessment.Validate(p, context, targetDurability);
        var before = assessment.GetBaseline();
        var sell = previous != null && options.ConsiderEquipmentResaleRevenue &&
            !ShouldRetainDisplacedEquipment(p, previous, item, context, policy, options, targetDurability, assessment.ScoreContext);
        var after = assessment.ProjectReplacement(item, sell ? previous : null);
        // Do not make a weapon readiness gap worse in exchange for a superficially cheap upgrade.
        if (item is Weapon && Math.Min(after.CarriedDurability, targetDurability) < Math.Min(before.CarriedDurability, targetDurability)) return null;
        var previousUsable = previous != null && IsUsable(p, previous);
        var attackGain = item is Weapon w ? w.AttackPower - (previousUsable ? ((Weapon)previous!).AttackPower : 0) : 0;
        var defenseGain = item is Armor a ? a.DefensePower - (previousUsable ? ((Armor)previous!).DefensePower : 0) : 0;
        var resistanceGain = item is Armor b ? b.Resistance - (previousUsable ? ((Armor)previous!).Resistance : 0) : 0;
        var combatImproved = after.ExpectedRounds < before.ExpectedRounds || after.ExpectedHealthLoss < before.ExpectedHealthLoss || after.ExpectedBasicDamage > before.ExpectedBasicDamage;
        var readinessImproved = item is Weapon && Math.Min(after.CarriedDurability, targetDurability) > Math.Min(before.CarriedDurability, targetDurability) ||
            previousUsable && previous!.Durability <= options.RepairThreshold && item.Durability > previous.Durability;
        // In particular, do not purchase a weak weapon merely to trigger a targeted restock.
        if (!combatImproved && !readinessImproved) return null;
        if (item is Weapon && previousUsable && previous!.Durability > options.RepairThreshold && after.ExpectedBasicDamage < before.ExpectedBasicDamage) return null;
        var utility = Utility(p, before, after, options);
        if (utility < options.MinimumInvestmentBenefit) return null;
        var sale = sell ? previous!.GetSellPrice() : 0M;
        if (sale < 0M) throw new InvalidOperationException("Invalid projected resale value.");
        return new EquipmentInvestmentCandidate(item, previous, EquipmentInvestmentType.Purchase, item.GetBuyPrice(), sale, sell,
            attackGain, defenseGain, resistanceGain, after.EffectiveDefense - before.EffectiveDefense, after.EffectiveResistance - before.EffectiveResistance,
            after.PrimaryDurability - before.PrimaryDurability, after.PrimaryDurability, after.BackupDurability, utility, utility, utility);
    }

    public static EquipmentInvestmentCandidate? EvaluateEnchantment(Player p, Item item, EquipmentInvestmentContext context,
        AdaptiveProgressionOptions options, int targetDurability) => EvaluateEnchantment(p, item, context, options, targetDurability, null);

    public static EquipmentInvestmentCandidate? EvaluateEnchantment(Player p, Item item, EquipmentInvestmentContext context,
        AdaptiveProgressionOptions options, int targetDurability, DiagnosticLoadoutAssessmentContext? assessment)
    {
        using var profileEnchantmentEvaluation = DiagnosticProfiler.Measure(ProfileArea.EnchantmentEvaluation, allocations: true);
        if (item is not IEnchantable enchantable || !IsUsable(p, item) || !p.Equipment.OfType<Item>().Any(e => ReferenceEquals(e, item)) ||
            item.RequiredLevel >= p.Level || enchantable.GetEnchantmentPrice() <= 0M) return null;
        var forecast = DiagnosticEnchantmentHelper.GetForecast(item);
        assessment ??= new DiagnosticLoadoutAssessmentContext(p, context, targetDurability);
        assessment.Validate(p, context, targetDurability);
        var before = assessment.GetBaseline();
        // A paid enchantment improves stats but never repairs gear. Discount speculative
        // combat value when the currently remaining lifetime is shorter than the planning target.
        // Do not add uncommitted repair charges to the lifetime estimate.
        var lifetimeTarget = item is Weapon ? Math.Clamp(targetDurability, options.RepairThreshold + 1, Item.MAX_DURABILITY) : options.RepairThreshold + 1;
        var lifetimeFactor = Math.Clamp(item.Durability / (decimal)lifetimeTarget, 0M, 1M);
        var outcomes = forecast.GetProjectionOutcomes(options.MaxEnchantmentProjectionOutcomes).Select(gain =>
        {
            var after = gain.TotalGain == 0 ? before : assessment.ProjectEnchantment(item, gain);
            return (Benefit: Utility(p, before, after, options) * lifetimeFactor, gain.Probability,
                Defense: after.EffectiveDefense - before.EffectiveDefense, Resistance: after.EffectiveResistance - before.EffectiveResistance);
        }).OrderBy(x => x.Benefit).ToArray();
        var total = outcomes.Sum(x => x.Probability);
        var mean = outcomes.Sum(x => x.Benefit * x.Probability) / total;
        var cumulative = 0M;
        var quartile = outcomes[^1].Benefit;
        foreach (var outcome in outcomes)
        {
            cumulative += outcome.Probability;
            if (cumulative >= total * 0.25M) { quartile = outcome.Benefit; break; }
        }
        var adjusted = mean - options.EnchantmentDownsideWeight * Math.Max(0M, mean - quartile);
        if (adjusted < options.MinimumInvestmentBenefit) return null;
        return new EquipmentInvestmentCandidate(item, null, EquipmentInvestmentType.Enchant, enchantable.GetEnchantmentPrice(), 0M, false,
            forecast.ExpectedAttackGain, forecast.ExpectedDefenseGain, forecast.ExpectedResistanceGain,
            outcomes.Sum(x => x.Defense * x.Probability) / total, outcomes.Sum(x => x.Resistance * x.Probability) / total,
            0, before.PrimaryDurability, before.BackupDurability, mean, quartile, adjusted);
    }
}
