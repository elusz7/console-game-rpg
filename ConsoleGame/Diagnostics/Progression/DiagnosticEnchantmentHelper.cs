using System.Collections.Concurrent;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;

namespace ConsoleGame.Diagnostics.Progression;

// The full paid distribution includes failure with zero gains. SuccessfulOutcomes is conditional
// on success. Decimal weights approximate rational probabilities without consuming game RNG.
public readonly record struct EnchantmentGainOutcome(int AttackGain, int DefenseGain, int ResistanceGain, decimal Probability)
{
    public int TotalGain => checked(AttackGain + DefenseGain + ResistanceGain);
}

public sealed class EnchantmentForecast
{
    public bool IsWeapon { get; }
    public int PreviousLevel { get; }
    public decimal FailureProbability { get; }
    public decimal SuccessProbability => 1M - FailureProbability;
    public IReadOnlyList<EnchantmentGainOutcome> SuccessfulOutcomes { get; }
    public decimal ExpectedAttackGain { get; }
    public decimal ExpectedDefenseGain { get; }
    public decimal ExpectedResistanceGain { get; }
    public decimal ExpectedTotalGain => ExpectedAttackGain + ExpectedDefenseGain + ExpectedResistanceGain;
    public int MinimumSuccessfulGain => SuccessfulOutcomes[0].TotalGain;
    public int MaximumSuccessfulGain => SuccessfulOutcomes[^1].TotalGain;
    public int SuccessfulLowerQuartile { get; }
    public int PaidLowerQuartile { get; }

    internal EnchantmentForecast(bool isWeapon, int previousLevel, decimal failureProbability, IEnumerable<EnchantmentGainOutcome> successfulOutcomes)
    {
        IsWeapon = isWeapon;
        PreviousLevel = previousLevel;
        FailureProbability = failureProbability;
        var outcomes = successfulOutcomes.OrderBy(x => x.TotalGain).ThenBy(x => x.DefenseGain).ThenBy(x => x.ResistanceGain).ToArray();
        var total = outcomes.Sum(x => x.Probability);
        if (total <= 0M) throw new InvalidOperationException("Missing enchantment outcomes.");
        SuccessfulOutcomes = Array.AsReadOnly(outcomes.Select(x => x with { Probability = x.Probability / total }).ToArray());
        ExpectedAttackGain = SuccessProbability * outcomes.Sum(x => x.AttackGain * x.Probability) / total;
        ExpectedDefenseGain = SuccessProbability * outcomes.Sum(x => x.DefenseGain * x.Probability) / total;
        ExpectedResistanceGain = SuccessProbability * outcomes.Sum(x => x.ResistanceGain * x.Probability) / total;
        SuccessfulLowerQuartile = SuccessfulQuantile(0.25M).TotalGain;
        PaidLowerQuartile = PaidGainQuantile(0.25M);
    }

    public EnchantmentGainOutcome SuccessfulQuantile(decimal probability)
    {
        using var profileForecastQuantile = DiagnosticProfiler.Measure(ProfileArea.ForecastQuantile);
        if (probability is < 0M or > 1M) throw new ArgumentOutOfRangeException(nameof(probability));
        var cumulative = 0M;
        foreach (var outcome in SuccessfulOutcomes)
        {
            cumulative += outcome.Probability;
            if (cumulative >= probability) return outcome;
        }
        return SuccessfulOutcomes[^1];
    }

    public int PaidGainQuantile(decimal probability)
    {
        if (probability is < 0M or > 1M) throw new ArgumentOutOfRangeException(nameof(probability));
        return probability <= FailureProbability ? 0 : SuccessfulQuantile((probability - FailureProbability) / SuccessProbability).TotalGain;
    }

    public decimal ProbabilityOfPaidGainAtMost(int gain)
    {
        if (gain < 0) return 0M;
        return Math.Min(1M, FailureProbability + SuccessProbability * SuccessfulOutcomes.Where(x => x.TotalGain <= gain).Sum(x => x.Probability));
    }

    public IEnumerable<EnchantmentGainOutcome> GetPaidOutcomes()
    {
        if (FailureProbability > 0M) yield return new EnchantmentGainOutcome(0, 0, 0, FailureProbability);
        foreach (var outcome in SuccessfulOutcomes) yield return outcome with { Probability = outcome.Probability * SuccessProbability };
    }

    // A weak successful enchantment can leave equipment below ordinary generated quality at
    // its new level. This is conditional on success, separate from the paid failure probability.
    public decimal ProbabilityOfSuccessfulBelowGeneratedRange(int currentTotalPower)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(currentTotalPower);
        var generatedMinimum = (long)(PreviousLevel + 1) * (IsWeapon ? 6 : 5);
        return Math.Min(1M, SuccessfulOutcomes.Where(x => (long)currentTotalPower + x.TotalGain < generatedMinimum).Sum(x => x.Probability));
    }

    // A deterministic bounded quadrature for nonlinear combat utility. The stat expectations
    // and lower-tail probabilities above always use the complete distribution.
    private readonly ConcurrentDictionary<int, IReadOnlyList<EnchantmentGainOutcome>> _projectionSequences = new();

    public IEnumerable<EnchantmentGainOutcome> GetProjectionOutcomes(int maximumSuccessfulOutcomes)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.ProjectionEnumeration);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumSuccessfulOutcomes);
        // Normalize limits above the complete distribution to avoid redundant cache entries.
        var limit = Math.Min(maximumSuccessfulOutcomes, SuccessfulOutcomes.Count);
        if (_projectionSequences.TryGetValue(limit, out var outcomes)) DiagnosticProfiler.Add(ProfileCount.ProjectionOutcomeCacheHits);
        else
        {
            DiagnosticProfiler.Add(ProfileCount.ProjectionOutcomeCacheMisses);
            outcomes = _projectionSequences.GetOrAdd(limit, n => Array.AsReadOnly(BuildProjectionOutcomes(n).ToArray()));
        }
        foreach (var outcome in outcomes)
        {
            DiagnosticProfiler.Add(ProfileCount.ProjectionOutcomes);
            yield return outcome;
        }
    }

    private IEnumerable<EnchantmentGainOutcome> BuildProjectionOutcomes(int maximumSuccessfulOutcomes)
    {
        using var profileProjectionEnumeration = DiagnosticProfiler.Measure(ProfileArea.ProjectionOutcomeBuild);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumSuccessfulOutcomes);
        if (FailureProbability > 0M)
        {
            yield return new EnchantmentGainOutcome(0, 0, 0, FailureProbability);
        }
        if (SuccessfulOutcomes.Count <= maximumSuccessfulOutcomes)
        {
            foreach (var outcome in SuccessfulOutcomes)
            {
                yield return outcome with { Probability = outcome.Probability * SuccessProbability };
            }
            yield break;
        }
        for (var i = 0; i < maximumSuccessfulOutcomes; i++)
        {
            yield return SuccessfulQuantile((i + 0.5M) / maximumSuccessfulOutcomes) with { Probability = SuccessProbability / maximumSuccessfulOutcomes };
        }
    }
}

public readonly record struct ArmorEnchantmentResult(bool Succeeded, decimal GoldSpent, int PreviousLevel, int CurrentLevel,
    int PreviousDefense, int CurrentDefense, int PreviousResistance, int CurrentResistance)
{
    public int DefenseGained => CurrentDefense - PreviousDefense;
    public int ResistanceGained => CurrentResistance - PreviousResistance;
}

public static class DiagnosticEnchantmentHelper
{
    // Receives the original, stably sorted outcome array. Preserve its summation order,
    // duplicate entries and lower-quartile semantics. The merchant caches the completed
    // quote, not a risk statistic detached from its loadout and options.
    internal static (decimal Total, decimal Mean, decimal Quartile, decimal Adjusted) SummarizeInvestmentOutcomes(
        (decimal Benefit, decimal Probability, decimal Defense, decimal Resistance)[] outcomes, decimal downsideWeight)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.EnchantmentOutcomeAggregation);
        var total = outcomes.Sum(x => x.Probability);
        var mean = outcomes.Sum(x => x.Benefit * x.Probability) / total;
        var cumulative = 0M;
        var quartile = outcomes[^1].Benefit;
        foreach (var outcome in outcomes)
        {
            cumulative += outcome.Probability;
            if (cumulative >= total * 0.25M) { quartile = outcome.Benefit; break; }
        }
        var adjusted = mean - downsideWeight * Math.Max(0M, mean - quartile);
        return (total, mean, quartile, adjusted);
    }

    private static readonly ConcurrentDictionary<(bool Weapon, int Level), EnchantmentForecast> Forecasts = new();

    public static EnchantmentForecast GetForecast(Item item)
    {
        using var profileForecastLookup = DiagnosticProfiler.Measure(ProfileArea.ForecastLookup);
        ArgumentNullException.ThrowIfNull(item);
        if (item is not (Weapon or Armor)) throw new ArgumentException("Only equipment can be enchanted.", nameof(item));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(item.RequiredLevel);
        var forecastKey = (Weapon: item is Weapon, Level: item.RequiredLevel);
        if (DiagnosticProfiler.IsEnabled)
            DiagnosticProfiler.Add(Forecasts.ContainsKey(forecastKey) ? ProfileCount.ForecastCacheHits : ProfileCount.ForecastCacheMisses);
        return Forecasts.GetOrAdd(forecastKey, key => CreateForecast(key.Weapon, key.Level));
    }

    private static EnchantmentForecast CreateForecast(bool weapon, int level)
    {
        using var profileForecastBuild = DiagnosticProfiler.Measure(ProfileArea.ForecastBuild);
        var nextLevel = checked(level + 1);
        // Use the same double arithmetic as production, including the floor of max * 0.33.
        var failure = (decimal)Math.Min(0.02 * level, 0.6);
        var outcomes = new Dictionary<(int Attack, int Defense, int Resistance), decimal>();
        void Add(int attack, int defense, int resistance, decimal probability)
        {
            var key = (attack, defense, resistance);
            outcomes[key] = outcomes.GetValueOrDefault(key) + probability;
        }
        if (weapon)
        {
            var minMaximum = checked(nextLevel * 3);
            var maxMaximum = checked(nextLevel * 6);
            for (var maximum = minMaximum; maximum <= maxMaximum; maximum++)
            {
                var minimum = (int)Math.Max(1, Math.Floor(maximum * 0.33));
                var probability = 1M / (maxMaximum - minMaximum + 1) / (maximum - minimum);
                for (var attack = minimum; attack < maximum; attack++) Add(attack, 0, 0, probability);
            }
        }
        else
        {
            for (var roll = nextLevel; roll <= checked(nextLevel * 2); roll++)
            {
                var total = Math.Max(2, roll);
                var probability = 1M / (nextLevel + 1) / (total - 1);
                for (var defense = 1; defense < total; defense++) Add(0, defense, total - defense, probability);
            }
        }
        return new EnchantmentForecast(weapon, level, failure, outcomes.Select(x => new EnchantmentGainOutcome(x.Key.Attack, x.Key.Defense, x.Key.Resistance, x.Value)));
    }

    public static bool TryEnchantWeapon(Player p, CombatEnduranceStats s, HashSet<Weapon> enchantedWeapons, bool traceCombat)
    {
        if (p.CurrentHealth <= 0) return false;

        var weapon = GetEquippedWeapon(p);

        if (weapon == null || weapon.RequiredLevel >= p.Level) return false;

        if (weapon.Durability <= CRITICAL_DURABILITY)
        {
            s.EnchantmentLowDurability++;
            return false;
        }

        var price = weapon.GetEnchantmentPrice();

        if (price > p.AvailableGold())
        {
            s.EnchantmentUnaffordable++;
            return false;
        }

        s.EnchantmentAttempts++;
        
        var forecast = GetForecast(weapon);
        var result = ExecuteWeaponEnchantment(weapon, p.Inventory);
        s.RecordEnchantmentForecast(forecast, result.Succeeded, result.PowerGained, 0, 0);
        if (traceCombat) Console.WriteLine($"WEAPON ENCHANT FORECAST: expected {forecast.ExpectedAttackGain:F2}, paid lower quartile {forecast.PaidLowerQuartile}, actual {result.PowerGained}, failure risk {forecast.FailureProbability:P1}");

        if (result.Succeeded)
        {
            s.EnchantmentSuccesses++;
            s.EnchantmentAttackGained += result.PowerGained;
            s.EnchantmentLevelsGained += result.LevelsGained;

            enchantedWeapons.Add(weapon);

            if (traceCombat)
                Console.WriteLine($"ENCHANT SUCCESS: {weapon.Name} | Level {result.PreviousLevel} -> {result.CurrentLevel} | Attack {result.PreviousPower} -> {result.CurrentPower} | Cost {result.GoldSpent:F2} G");
        }
        else
        {
            s.EnchantmentFailures++;
            s.FailedEnchantmentCost += result.GoldSpent;

            if (traceCombat)
                Console.WriteLine($"ENCHANT FAILED: {weapon.Name} | Level {result.PreviousLevel} | Attack {result.PreviousPower} | Lost {result.GoldSpent:F2} G");
        }

        s.EnchantmentCost += result.GoldSpent;

        return true;
    }
    
    public static EnchantmentResult ExecuteWeaponEnchantment(Weapon weapon, Inventory inventory)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(inventory);

        if (!inventory.Items.Any(i => ReferenceEquals(i, weapon)))
            throw new InvalidOperationException("Weapon is not owned by the supplied inventory.");

        var price = weapon.GetEnchantmentPrice();

        if (inventory.Gold < price)
            throw new InvalidOperationException("Insufficient gold for enchantment.");

        var previousGold = inventory.Gold;
        var previousLevel = weapon.RequiredLevel;
        var previousPower = weapon.AttackPower;
        var previousDurability = weapon.Durability;
        var previousValue = weapon.Value;
        var previousRune = weapon.EquippedRune;

        var succeeded = true;

        try
        {
            using var sharedEvent = CombatEnduranceRunState.Current?.BeginEnchantment(weapon);
            weapon.Enchant();
        }
        catch (ItemEnchantmentException) when (
            previousGold - inventory.Gold == price &&
            price > 0 &&
            weapon.RequiredLevel == previousLevel &&
            weapon.AttackPower == previousPower && weapon.Value == previousValue && weapon.Durability == previousDurability && ReferenceEquals(weapon.EquippedRune, previousRune))
        {
            succeeded = false;
        }

        var result = new EnchantmentResult(
            succeeded,
            previousGold - inventory.Gold,
            previousLevel,
            weapon.RequiredLevel,
            previousPower,
            weapon.AttackPower);

        result.Validate();

        if (weapon.Durability != previousDurability || !ReferenceEquals(weapon.EquippedRune, previousRune))
            throw new InvalidOperationException("Enchantment modified weapon durability or rune ownership.");
        if (result.GoldSpent != price)
            throw new InvalidOperationException("Enchantment expenditure does not match its quoted price.");

        return result;
    }

    public static ArmorEnchantmentResult ExecuteArmorEnchantment(Armor armor, Inventory inventory)
    {
        ArgumentNullException.ThrowIfNull(armor);
        ArgumentNullException.ThrowIfNull(inventory);
        if (!inventory.Items.Any(i => ReferenceEquals(i, armor))) throw new InvalidOperationException("Armor is not owned by the supplied inventory.");
        var price = armor.GetEnchantmentPrice();
        if (price <= 0M || inventory.Gold < price) throw new InvalidOperationException("Invalid or unaffordable armor enchantment price.");
        var gold = inventory.Gold;
        var level = armor.RequiredLevel;
        var defense = armor.DefensePower;
        var resistance = armor.Resistance;
        var durability = armor.Durability;
        var value = armor.Value;
        var rune = armor.EquippedRune;
        var succeeded = true;
        try
        {
            using var sharedEvent = CombatEnduranceRunState.Current?.BeginEnchantment(armor);
            armor.Enchant();
        }
        catch (ItemEnchantmentException) when (gold - inventory.Gold == price && armor.RequiredLevel == level &&
            armor.DefensePower == defense && armor.Resistance == resistance && armor.Value == value &&
            armor.Durability == durability && ReferenceEquals(armor.EquippedRune, rune))
        {
            succeeded = false;
        }
        var result = new ArmorEnchantmentResult(succeeded, gold - inventory.Gold, level, armor.RequiredLevel, defense, armor.DefensePower, resistance, armor.Resistance);
        if (result.GoldSpent != price || armor.Durability != durability || !ReferenceEquals(armor.EquippedRune, rune) ||
            (succeeded ? result.CurrentLevel != level + 1 || result.DefenseGained <= 0 || result.ResistanceGained <= 0 :
                result.CurrentLevel != level || result.DefenseGained != 0 || result.ResistanceGained != 0))
            throw new InvalidOperationException("Armor enchantment did not reconcile with its production contract.");
        return result;
    }
}
