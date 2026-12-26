using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;

namespace ConsoleGame.Diagnostics.Models.Results;

public sealed record ArchetypeSimulationResult(
    int MeasuredTurns,
    decimal TotalDamage,
    int SkillUses,
    int BasicAttacks,
    int UltimateUses,
    int ResourceStarvedTurns,
    int ResourceLimitedTurns,
    int StrategicBasicAttacks,
    decimal WastedResource,
    decimal AverageResource,
    decimal MinimumResource,
    decimal EndingResource,
    Dictionary<int, int> SkillUsage)
{
    private const decimal ValidationTolerance = 0.000001M;

    #region Extended Resource Accounting

    // Resource available immediately before the measured horizon,
    // after any applicable warmup.
    public decimal OpeningResource { get; init; }

    // Measured-horizon expenditure and recovery only.
    public decimal ResourceSpent { get; init; }
    public decimal ResourceRecovered { get; init; }

    #endregion

    #region Extended Damage Accounting

    public decimal BasicAttackDamageDealt { get; init; }
    public decimal SkillDamageDealt { get; init; }

    // Subset of SkillDamageDealt, not an additional damage source.
    public decimal UltimateDamageDealt { get; init; }

    public Dictionary<int, decimal> DamageBySkill { get; init; } = new();

    #endregion

    #region Action Statistics

    public int TotalActions => checked(SkillUses + BasicAttacks);

    public int NonUltimateSkillUses => SkillUses - UltimateUses;

    public int NonStrategicBasicAttacks => BasicAttacks - StrategicBasicAttacks;

    public int UniqueSkillsUsed => SkillUsage.Count(pair => pair.Value > 0);

    public decimal SkillUseRate => SafeRatio(SkillUses, MeasuredTurns);

    public decimal BasicAttackRate => SafeRatio(BasicAttacks, MeasuredTurns);

    public decimal UltimateUseRate => SafeRatio(UltimateUses, MeasuredTurns);

    public decimal StrategicBasicRate => SafeRatio(StrategicBasicAttacks, MeasuredTurns);

    public decimal UltimateShareOfSkillUses => SafeRatio(UltimateUses, SkillUses);

    public decimal StrategicShareOfBasicAttacks => SafeRatio(StrategicBasicAttacks, BasicAttacks);

    public decimal ResourceStarvationRate => SafeRatio(ResourceStarvedTurns, MeasuredTurns);

    public decimal ResourceLimitationRate => SafeRatio(ResourceLimitedTurns, MeasuredTurns);

    #endregion

    #region Damage Statistics

    public decimal DamagePerTurn => SafeRatio(TotalDamage, MeasuredTurns);

    public decimal DamagePerAction => SafeRatio(TotalDamage, TotalActions);

    public decimal NonUltimateSkillDamageDealt => SkillDamageDealt - UltimateDamageDealt;

    public decimal BasicDamagePerTurn => SafeRatio(BasicAttackDamageDealt, MeasuredTurns);

    public decimal SkillDamagePerTurn => SafeRatio(SkillDamageDealt, MeasuredTurns);

    public decimal UltimateDamagePerTurn => SafeRatio(UltimateDamageDealt, MeasuredTurns);

    public decimal NonUltimateSkillDamagePerTurn => SafeRatio(NonUltimateSkillDamageDealt, MeasuredTurns);

    public decimal AverageBasicAttackDamage => SafeRatio(BasicAttackDamageDealt, BasicAttacks);

    public decimal AverageSkillDamage => SafeRatio(SkillDamageDealt, SkillUses);

    public decimal AverageUltimateDamage => SafeRatio(UltimateDamageDealt, UltimateUses);

    public decimal AverageNonUltimateSkillDamage => SafeRatio(NonUltimateSkillDamageDealt, NonUltimateSkillUses);

    public decimal BasicDamageShare => SafeRatio(BasicAttackDamageDealt, TotalDamage);

    public decimal SkillDamageShare => SafeRatio(SkillDamageDealt, TotalDamage);

    public decimal UltimateDamageShare => SafeRatio(UltimateDamageDealt, TotalDamage);

    public decimal UltimateShareOfSkillDamage => SafeRatio(UltimateDamageDealt, SkillDamageDealt);

    public decimal NonUltimateSkillDamageShare => SafeRatio(NonUltimateSkillDamageDealt, TotalDamage);

    public decimal DamagePerEnemyPerTurn(int enemyCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(enemyCount);

        return DamagePerTurn / enemyCount;
    }

    #endregion

    #region Resource Statistics

    public decimal PotentialResourceRecovery => ResourceRecovered + WastedResource;

    public decimal NetResourceChange => EndingResource - OpeningResource;

    public decimal NetResourceConsumption => OpeningResource - EndingResource;

    public decimal ResourceBalance => ResourceRecovered - ResourceSpent;

    public decimal ResourceSpentPerTurn => SafeRatio(ResourceSpent, MeasuredTurns);

    public decimal ResourceRecoveredPerTurn => SafeRatio(ResourceRecovered, MeasuredTurns);

    public decimal PotentialRecoveryPerTurn => SafeRatio(PotentialResourceRecovery, MeasuredTurns);

    public decimal WastedRecoveryPerTurn => SafeRatio(WastedResource, MeasuredTurns);

    public decimal AverageResourceCostPerSkill => SafeRatio(ResourceSpent, SkillUses);

    public decimal RecoveryEfficiency => SafeRatio(ResourceRecovered, PotentialResourceRecovery);

    public decimal RecoveryWasteRate => SafeRatio(WastedResource, PotentialResourceRecovery);

    public decimal RecoveryCoverage => SafeRatio(ResourceRecovered, ResourceSpent);

    public decimal NetResourceConsumptionPerTurn => SafeRatio(NetResourceConsumption, MeasuredTurns);

    public decimal DamagePerResource => SafeRatio(TotalDamage, ResourceSpent);

    public decimal SkillDamagePerResource => SafeRatio(SkillDamageDealt, ResourceSpent);

    #endregion

    #region Basic Attack Comparisons

    public decimal BasicAttackBenchmarkDamage(decimal basicAttackDamage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(basicAttackDamage);

        return basicAttackDamage * MeasuredTurns;
    }

    public decimal IncrementalDamage(decimal basicAttackDamage)
        => TotalDamage - BasicAttackBenchmarkDamage(basicAttackDamage);

    public decimal IncrementalDamagePerTurn(decimal basicAttackDamage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(basicAttackDamage);

        return DamagePerTurn - basicAttackDamage;
    }

    public decimal DamageImprovementRatio(decimal basicAttackDamage)
    {
        var benchmark = BasicAttackBenchmarkDamage(basicAttackDamage);

        return SafeRatio(TotalDamage - benchmark, benchmark);
    }

    public decimal IncrementalSkillDamage(decimal basicAttackDamage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(basicAttackDamage);

        return SkillDamageDealt - basicAttackDamage * SkillUses;
    }

    public decimal IncrementalDamagePerResource(decimal basicAttackDamage)
        => SafeRatio(IncrementalDamage(basicAttackDamage), ResourceSpent);

    public decimal IncrementalSkillDamagePerResource(decimal basicAttackDamage)
        => SafeRatio(IncrementalSkillDamage(basicAttackDamage), ResourceSpent);

    #endregion

    #region Normalized Resource Statistics

    public decimal OpeningResourceRatio(decimal maximumResource)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumResource);

        return SafeRatio(OpeningResource, maximumResource);
    }

    public decimal MinimumResourceRatio(decimal maximumResource)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumResource);

        return SafeRatio(MinimumResource, maximumResource);
    }

    public decimal AverageResourceRatio(decimal maximumResource)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumResource);

        return SafeRatio(AverageResource, maximumResource);
    }

    public decimal EndingResourceRatio(decimal maximumResource)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumResource);

        return SafeRatio(EndingResource, maximumResource);
    }

    public decimal EndingResourceDeficit(decimal maximumResource)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumResource);

        return Math.Max(0M, maximumResource - EndingResource);
    }

    public decimal EndingResourceDeficitRatio(decimal maximumResource)
        => SafeRatio(EndingResourceDeficit(maximumResource), maximumResource);

    public decimal? RecoveryTurnsToFull(decimal maximumResource, decimal recoveryPerTurn)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumResource);
        ArgumentOutOfRangeException.ThrowIfNegative(recoveryPerTurn);

        var deficit = EndingResourceDeficit(maximumResource);

        if (deficit == 0M)
            return 0M;

        if (recoveryPerTurn == 0M)
            return null;

        return Math.Ceiling(deficit / recoveryPerTurn);
    }

    #endregion

    #region Individual Skill Statistics

    public int GetSkillUses(int skillId)
        => SkillUsage.GetValueOrDefault(skillId);

    public decimal GetSkillDamage(int skillId)
        => DamageBySkill.GetValueOrDefault(skillId);

    public decimal GetSkillUsageRate(int skillId)
        => SafeRatio(GetSkillUses(skillId), MeasuredTurns);

    public decimal GetSkillActivationShare(int skillId)
        => SafeRatio(GetSkillUses(skillId), SkillUses);

    public decimal GetSkillDamageShare(int skillId)
        => SafeRatio(GetSkillDamage(skillId), TotalDamage);

    public decimal GetSkillDamageShareOfSkillDamage(int skillId)
        => SafeRatio(GetSkillDamage(skillId), SkillDamageDealt);

    public decimal GetAverageSkillDamage(int skillId)
        => SafeRatio(GetSkillDamage(skillId), GetSkillUses(skillId));

    public decimal GetSkillDamagePerTurn(int skillId)
        => SafeRatio(GetSkillDamage(skillId), MeasuredTurns);

    #endregion

    #region Validation

    public void Validate()
    {
        ValidateActionAccounting();
        ValidateSkillUsage();
        ValidateDamageAccounting();
        ValidateResourceAccounting();
    }

    public void Validate(decimal maximumResource, decimal recoveryPerTurn, decimal basicAttackDamage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumResource);
        ArgumentOutOfRangeException.ThrowIfNegative(recoveryPerTurn);
        ArgumentOutOfRangeException.ThrowIfNegative(basicAttackDamage);

        Validate();

        ValidateResourceCapacity(maximumResource);
        ValidateNaturalRecovery(recoveryPerTurn);
        ValidateBasicAttackDamage(basicAttackDamage);
    }

    private void ValidateActionAccounting()
    {
        if (MeasuredTurns <= 0)
            throw new InvalidOperationException("Archetype simulation requires positive measured turns.");

        if (SkillUses < 0 || BasicAttacks < 0 || UltimateUses < 0 ||
            StrategicBasicAttacks < 0 || ResourceStarvedTurns < 0 || ResourceLimitedTurns < 0)
        {
            throw new InvalidOperationException("Archetype simulation contains negative action counters.");
        }

        if ((long)SkillUses + BasicAttacks != MeasuredTurns)
            throw new InvalidOperationException("Archetype simulation actions do not reconcile with measured turns.");

        if (UltimateUses > SkillUses)
            throw new InvalidOperationException("Ultimate activations exceed total skill activations.");

        if (StrategicBasicAttacks > BasicAttacks)
            throw new InvalidOperationException("Strategic basic attacks exceed total basic attacks.");

        if (ResourceStarvedTurns > MeasuredTurns || ResourceLimitedTurns > MeasuredTurns)
            throw new InvalidOperationException("Resource restriction observations exceed measured turns.");
    }

    private void ValidateSkillUsage()
    {
        ArgumentNullException.ThrowIfNull(SkillUsage);

        if (SkillUsage.Any(pair => pair.Value < 0))
            throw new InvalidOperationException("Archetype simulation contains negative skill usage counts.");

        var recordedSkillUses = SkillUsage.Values.Sum(count => (long)count);

        if (recordedSkillUses != SkillUses)
        {
            throw new InvalidOperationException(
                $"Skill usage distribution does not reconcile. Expected={SkillUses}, recorded={recordedSkillUses}.");
        }
    }

    private void ValidateDamageAccounting()
    {
        ArgumentNullException.ThrowIfNull(DamageBySkill);

        if (TotalDamage < 0M || BasicAttackDamageDealt < 0M ||
            SkillDamageDealt < 0M || UltimateDamageDealt < 0M)
        {
            throw new InvalidOperationException("Archetype simulation contains negative damage measurements.");
        }

        if (UltimateDamageDealt > SkillDamageDealt + ValidationTolerance)
            throw new InvalidOperationException("Ultimate damage exceeds total skill damage.");

        if (DamageBySkill.Any(pair => pair.Value < 0M))
            throw new InvalidOperationException("Archetype simulation contains negative individual skill damage.");

        ValidateEqual(TotalDamage, BasicAttackDamageDealt + SkillDamageDealt,
            "Basic and skill damage do not reconcile with total damage.");

        ValidateEqual(SkillDamageDealt, DamageBySkill.Values.Sum(),
            "Individual skill damage does not reconcile with total skill damage.");

        if (BasicAttacks == 0 && BasicAttackDamageDealt != 0M)
            throw new InvalidOperationException("Basic damage recorded without basic attacks.");

        if (SkillUses == 0 && SkillDamageDealt != 0M)
            throw new InvalidOperationException("Skill damage recorded without skill activations.");

        if (UltimateUses == 0 && UltimateDamageDealt != 0M)
            throw new InvalidOperationException("Ultimate damage recorded without ultimate activations.");

        if (NonUltimateSkillUses == 0)
        {
            ValidateEqual(SkillDamageDealt, UltimateDamageDealt,
                "Non-ultimate damage recorded without non-ultimate skill activations.");
        }

        foreach (var (skillId, damage) in DamageBySkill)
        {
            if (damage > 0M && GetSkillUses(skillId) == 0)
            {
                throw new InvalidOperationException(
                    $"Damage recorded for skill {skillId} without corresponding activations.");
            }
        }

        foreach (var (skillId, count) in SkillUsage)
        {
            if (count > 0 && !DamageBySkill.ContainsKey(skillId))
                throw new InvalidOperationException($"Missing damage accounting for activated skill {skillId}.");
        }
    }

    private void ValidateResourceAccounting()
    {
        if (OpeningResource < 0M || EndingResource < 0M ||
            MinimumResource < 0M || AverageResource < 0M ||
            ResourceSpent < 0M || ResourceRecovered < 0M ||
            WastedResource < 0M)
        {
            throw new InvalidOperationException("Archetype simulation contains negative resource measurements.");
        }

        if (MinimumResource > AverageResource + ValidationTolerance ||
            MinimumResource > EndingResource + ValidationTolerance)
        {
            throw new InvalidOperationException("Archetype resource pool observations do not reconcile.");
        }

        ValidateEqual(EndingResource, OpeningResource + ResourceRecovered - ResourceSpent,
            "Archetype simulation resource conservation failed.");

        if (SkillUses == 0 && ResourceSpent != 0M)
            throw new InvalidOperationException("Resource expenditure recorded without skill activations.");
    }

    private void ValidateResourceCapacity(decimal maximumResource)
    {
        if (OpeningResource > maximumResource + ValidationTolerance ||
            EndingResource > maximumResource + ValidationTolerance ||
            MinimumResource > maximumResource + ValidationTolerance ||
            AverageResource > maximumResource + ValidationTolerance)
        {
            throw new InvalidOperationException("Archetype simulation resource observations exceed maximum capacity.");
        }
    }

    private void ValidateNaturalRecovery(decimal recoveryPerTurn)
    {
        var expectedRecovery = recoveryPerTurn * MeasuredTurns;

        ValidateEqual(expectedRecovery, PotentialResourceRecovery,
            "Archetype simulation natural recovery does not reconcile.");
    }

    private void ValidateBasicAttackDamage(decimal basicAttackDamage)
    {
        var expectedDamage = basicAttackDamage * BasicAttacks;

        ValidateEqual(expectedDamage, BasicAttackDamageDealt,
            "Archetype simulation basic attack damage does not reconcile.");
    }

    private static void ValidateEqual(decimal expected, decimal observed, string message)
    {
        if (Math.Abs(expected - observed) > ValidationTolerance)
        {
            throw new InvalidOperationException(
                $"{message} Expected={expected}, observed={observed}.");
        }
    }

    #endregion
}