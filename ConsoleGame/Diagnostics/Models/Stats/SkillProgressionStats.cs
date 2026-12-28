using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class SkillActivationStats
{
    private const decimal ValidationTolerance = 0.000001M;

    #region Counters and Measurements

    public long Activations, Targets, Dodges, Kills, AppliedTargets, Suppressed, Rejected;

    // One observation per successful activation.
    public readonly Metric ResourceSpent = new();

    // Damage measurements aggregate all targets of one activation.
    public readonly Metric RawDamage = new(), ResolvedDamage = new(), HpRemoved = new(), Overkill = new();

    public readonly Metric ExpectedSkill = new(), ExpectedBasic = new(), ExpectedAdvantage = new(), DamagePerResource = new();

    // Healing measurements aggregate all recipients of one activation.
    public readonly Metric HealingPower = new(), HealingRestored = new(), HealingPrevented = new(), Overhealing = new();
    public readonly Metric HealingRoundingAdjustment = new(), HealingPerResource = new();

    // Modifier measurements aggregate all recipients of one activation.
    public readonly Metric RequestedModifier = new(), ApplicableModifier = new(), AppliedModifier = new();

    // Duration is recorded per applied recipient.
    public readonly Metric ModifierDuration = new();

    public readonly Metric OutgoingBasicChange = new(), IncomingBasicChange = new();

    #endregion

    #region Calculated Activation Statistics

    public long Attempts => checked(Activations + Suppressed + Rejected);

    public long DamageActivations => RawDamage.Count;
    public long HealingActivations => HealingPower.Count;
    public long ModifierActivations => RequestedModifier.Count;

    public long NonDodgedTargets => Targets - Dodges;

    public decimal ActivationSuccessRate => SafeRatio(Activations, Attempts);
    public decimal RejectionRate => SafeRatio(Rejected, Attempts);
    public decimal SuppressionRate => SafeRatio(Suppressed, Attempts);

    public decimal DodgeRate => SafeRatio(Dodges, Targets);
    public decimal HitRate => SafeRatio(NonDodgedTargets, Targets);
    public decimal KillRate => SafeRatio(Kills, Targets);

    public decimal AverageTargetsPerDamageActivation => SafeRatio(Targets, DamageActivations);
    public decimal AverageKillsPerDamageActivation => SafeRatio(Kills, DamageActivations);

    public decimal AverageResourceSpentPerActivation => SafeRatio(ResourceSpent.Sum, Activations);

    #endregion

    #region Calculated Damage Statistics

    public decimal TotalRawDamage => RawDamage.Sum;
    public decimal TotalResolvedDamage => ResolvedDamage.Sum;
    public decimal TotalHPRemoved => HpRemoved.Sum;
    public decimal TotalOverkill => Overkill.Sum;

    public decimal OverkillRate => SafeRatio(TotalOverkill, TotalResolvedDamage);
    public decimal DamageEfficiency => SafeRatio(TotalHPRemoved, TotalResolvedDamage);

    public decimal DamageResolutionRatio => SafeRatio(TotalResolvedDamage, TotalRawDamage);

    public decimal AverageRawDamagePerTarget => SafeRatio(TotalRawDamage, Targets);
    public decimal AverageResolvedDamagePerTarget => SafeRatio(TotalResolvedDamage, Targets);
    public decimal AverageHPRemovedPerTarget => SafeRatio(TotalHPRemoved, Targets);

    public decimal AverageHPRemovedPerNonDodgedTarget => SafeRatio(TotalHPRemoved, NonDodgedTargets);

    public decimal AverageRawDamagePerActivation => SafeRatio(TotalRawDamage, DamageActivations);
    public decimal AverageResolvedDamagePerActivation => SafeRatio(TotalResolvedDamage, DamageActivations);
    public decimal AverageHPRemovedPerActivation => SafeRatio(TotalHPRemoved, DamageActivations);

    public decimal TotalExpectedSkillDamage => ExpectedSkill.Sum;
    public decimal TotalExpectedBasicDamage => ExpectedBasic.Sum;
    public decimal TotalExpectedAdvantage => ExpectedAdvantage.Sum;

    public decimal ExpectedSkillToBasicRatio => SafeRatio(TotalExpectedSkillDamage, TotalExpectedBasicDamage);

    public decimal ExpectedImprovementRatio => SafeRatio(TotalExpectedAdvantage, TotalExpectedBasicDamage);

    // ResourceSpent is appropriate for homogeneous damage-skill profiles.
    public decimal WeightedDamagePerResource => SafeRatio(TotalHPRemoved, ResourceSpent.Sum);

    #endregion

    #region Calculated Healing Statistics

    public decimal TotalHealingRequested => HealingPower.Sum;
    public decimal TotalHealingPrevented => HealingPrevented.Sum;
    public decimal TotalOverhealing => Overhealing.Sum;
    public decimal TotalHealingRounding => HealingRoundingAdjustment.Sum;
    public decimal TotalHealingRestored => HealingRestored.Sum;

    public decimal TotalHealingAfterPrevention => TotalHealingRequested - TotalHealingPrevented;

    public decimal TotalHealingWaste => TotalHealingPrevented + TotalOverhealing;

    public decimal TotalApplicableHealing => TotalHealingRequested - TotalHealingWaste;

    public decimal HealingPreventionRate => SafeRatio(TotalHealingPrevented, TotalHealingRequested);
    public decimal OverhealingRate => SafeRatio(TotalOverhealing, TotalHealingRequested);
    public decimal HealingWasteRate => SafeRatio(TotalHealingWaste, TotalHealingRequested);

    public decimal HealingApplicabilityRate => SafeRatio(TotalApplicableHealing, TotalHealingRequested);

    public decimal HealingEfficiency => SafeRatio(TotalHealingRestored, TotalHealingRequested);

    public decimal AverageRequestedHealing => SafeRatio(TotalHealingRequested, HealingActivations);
    public decimal AverageApplicableHealing => SafeRatio(TotalApplicableHealing, HealingActivations);
    public decimal AverageRestoredHealing => SafeRatio(TotalHealingRestored, HealingActivations);
    public decimal AverageWastedHealing => SafeRatio(TotalHealingWaste, HealingActivations);

    public decimal AverageHealingRounding => SafeRatio(TotalHealingRounding, HealingActivations);

    // ResourceSpent is appropriate for homogeneous healing-skill profiles.
    public decimal WeightedHealingPerResource => SafeRatio(TotalHealingRestored, ResourceSpent.Sum);

    #endregion

    #region Calculated Modifier Statistics

    public decimal TotalRequestedModifier => RequestedModifier.Sum;
    public decimal TotalApplicableModifier => ApplicableModifier.Sum;
    public decimal TotalAppliedModifier => AppliedModifier.Sum;

    public decimal TotalInapplicableModifier => TotalRequestedModifier - TotalApplicableModifier;

    public decimal TotalUnrealizedModifier => TotalApplicableModifier - TotalAppliedModifier;

    public decimal TotalUnappliedModifier => TotalRequestedModifier - TotalAppliedModifier;

    public decimal ModifierApplicabilityRatio => SafeRatio(TotalApplicableModifier, TotalRequestedModifier);

    public decimal ModifierApplicationEfficiency => SafeRatio(TotalAppliedModifier, TotalApplicableModifier);

    public decimal ModifierApplicationRatio => SafeRatio(TotalAppliedModifier, TotalRequestedModifier);

    public decimal AverageAppliedTargets => SafeRatio(AppliedTargets, ModifierActivations);

    public decimal AverageRequestedModifier => SafeRatio(TotalRequestedModifier, ModifierActivations);

    public decimal AverageAppliedModifier => SafeRatio(TotalAppliedModifier, ModifierActivations);

    public decimal AverageModifierPerAppliedTarget => SafeRatio(TotalAppliedModifier, AppliedTargets);

    public decimal AverageModifierDuration => SafeRatio(ModifierDuration.Sum, AppliedTargets);

    public decimal AverageOutgoingDamageChange => SafeRatio(OutgoingBasicChange.Sum, OutgoingBasicChange.Count);

    public decimal AverageIncomingDamageChange => SafeRatio(IncomingBasicChange.Sum, IncomingBasicChange.Count);

    // ResourceSpent is appropriate for homogeneous modifier-skill profiles.
    public decimal WeightedModifierPowerPerResource => SafeRatio(TotalAppliedModifier, ResourceSpent.Sum);

    #endregion

    #region Aggregation

    public void Merge(SkillActivationStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge skill activation statistics into themselves.", nameof(other));

        other.Validate();

        checked
        {
            Activations += other.Activations;
            Targets += other.Targets;
            Dodges += other.Dodges;
            Kills += other.Kills;
            AppliedTargets += other.AppliedTargets;
            Suppressed += other.Suppressed;
            Rejected += other.Rejected;
        }

        ResourceSpent.Merge(other.ResourceSpent);

        RawDamage.Merge(other.RawDamage);
        ResolvedDamage.Merge(other.ResolvedDamage);
        HpRemoved.Merge(other.HpRemoved);
        Overkill.Merge(other.Overkill);

        ExpectedSkill.Merge(other.ExpectedSkill);
        ExpectedBasic.Merge(other.ExpectedBasic);
        ExpectedAdvantage.Merge(other.ExpectedAdvantage);
        DamagePerResource.Merge(other.DamagePerResource);

        HealingPower.Merge(other.HealingPower);
        HealingRestored.Merge(other.HealingRestored);
        HealingPrevented.Merge(other.HealingPrevented);
        Overhealing.Merge(other.Overhealing);
        HealingRoundingAdjustment.Merge(other.HealingRoundingAdjustment);
        HealingPerResource.Merge(other.HealingPerResource);

        RequestedModifier.Merge(other.RequestedModifier);
        ApplicableModifier.Merge(other.ApplicableModifier);
        AppliedModifier.Merge(other.AppliedModifier);

        ModifierDuration.Merge(other.ModifierDuration);
        OutgoingBasicChange.Merge(other.OutgoingBasicChange);
        IncomingBasicChange.Merge(other.IncomingBasicChange);
    }

    #endregion

    #region Validation

    public void Validate()
    {
        ValidateCounters();
        ValidateActivationSamples();
        ValidateDamage();
        ValidateHealing();
        ValidateModifiers();
        ValidateEfficiency();
    }

    private void ValidateCounters()
    {
        if (Activations < 0 || Targets < 0 || Dodges < 0 || Kills < 0 ||
            AppliedTargets < 0 || Suppressed < 0 || Rejected < 0)
        {
            throw new InvalidOperationException("Negative skill activation counters.");
        }

        if (Dodges > Targets || Kills > Targets - Dodges)
            throw new InvalidOperationException("Skill dodge and kill counters do not reconcile.");

        if (DamageActivations == 0 && (Targets != 0 || Dodges != 0 || Kills != 0))
            throw new InvalidOperationException("Damage target observations recorded without damage activations.");

        if (DamageActivations > 0 && Targets < DamageActivations)
            throw new InvalidOperationException("Damage activations have insufficient target observations.");

        if (ModifierActivations == 0 && AppliedTargets != 0)
            throw new InvalidOperationException("Applied modifier targets recorded without modifier activations.");
    }

    private void ValidateActivationSamples()
    {
        if (ResourceSpent.Count != Activations ||
            DamageActivations + HealingActivations + ModifierActivations != Activations)
        {
            throw new InvalidOperationException("Skill activation samples do not reconcile.");
        }
    }

    private void ValidateDamage()
    {
        Metric[] damageMetrics =
        [
            ResolvedDamage,
            HpRemoved,
            Overkill,
            ExpectedSkill,
            ExpectedBasic,
            ExpectedAdvantage
        ];

        if (damageMetrics.Any(m => m.Count != RawDamage.Count))
            throw new InvalidOperationException("Damage skill metrics do not reconcile.");

        if (TotalResolvedDamage != TotalHPRemoved + TotalOverkill)
            throw new InvalidOperationException("Skill damage conservation failed.");

        ValidateEqual(TotalExpectedSkillDamage - TotalExpectedBasicDamage, TotalExpectedAdvantage,
            "Expected skill damage advantage does not reconcile.");

        if (NonDodgedTargets == 0 &&
            (TotalResolvedDamage != 0M || TotalHPRemoved != 0M || TotalOverkill != 0M))
        {
            throw new InvalidOperationException("Resolved skill damage recorded without non-dodged targets.");
        }

        if (TotalHPRemoved < Kills)
            throw new InvalidOperationException("Skill HP removal is below the number of defeated targets.");

        ValidateIntegralMetric(ResolvedDamage, "Resolved skill damage");
        ValidateIntegralMetric(HpRemoved, "Skill HP removal");
        ValidateIntegralMetric(Overkill, "Skill overkill");
    }

    private void ValidateHealing()
    {
        Metric[] healingMetrics =
        [
            HealingRestored,
            HealingPrevented,
            Overhealing,
            HealingRoundingAdjustment
        ];

        if (healingMetrics.Any(m => m.Count != HealingPower.Count))
            throw new InvalidOperationException("Healing skill metrics do not reconcile.");

        if (TotalHealingPrevented > TotalHealingRequested + ValidationTolerance)
            throw new InvalidOperationException("Healing prevention exceeds requested healing.");

        if (TotalHealingWaste > TotalHealingRequested + ValidationTolerance)
            throw new InvalidOperationException("Healing waste exceeds requested healing.");

        ValidateEqual(TotalApplicableHealing + TotalHealingRounding, TotalHealingRestored,
            "Skill healing conservation failed.");

        ValidateIntegralMetric(HealingRestored, "Actual skill healing");

        // The current healing scenarios are self-healing skills.
        // Each activation contains one independently rounded healing result.
        if (HealingRoundingAdjustment.Count > 0 &&
            (HealingRoundingAdjustment.Minimum < -0.5M - ValidationTolerance ||
             HealingRoundingAdjustment.Maximum > 0.5M + ValidationTolerance))
        {
            throw new InvalidOperationException("Skill healing rounding exceeds possible adjustment.");
        }
    }

    private void ValidateModifiers()
    {
        Metric[] modifierMetrics =
        [
            ApplicableModifier,
            AppliedModifier,
            OutgoingBasicChange,
            IncomingBasicChange
        ];

        if (modifierMetrics.Any(m => m.Count != RequestedModifier.Count))
            throw new InvalidOperationException("Support modifier samples do not reconcile.");

        if (TotalAppliedModifier > TotalApplicableModifier + ValidationTolerance ||
            TotalApplicableModifier > TotalRequestedModifier + ValidationTolerance)
        {
            throw new InvalidOperationException("Support modifier conservation failed.");
        }

        if (ModifierDuration.Count != AppliedTargets)
            throw new InvalidOperationException("Registered modifier durations do not reconcile with applied targets.");

        if (ModifierDuration is { Count: > 0, Minimum: <= 0M })
            throw new InvalidOperationException("Invalid support modifier duration.");

        if (AppliedTargets == 0 && TotalAppliedModifier != 0M)
            throw new InvalidOperationException("Applied modifier power recorded without applied targets.");

        ValidateIntegralMetric(ModifierDuration, "Registered modifier duration");
    }

    private void ValidateEfficiency()
    {
        if (DamagePerResource.Count > RawDamage.Count ||
            HealingPerResource.Count > HealingPower.Count)
        {
            throw new InvalidOperationException("Invalid skill efficiency sample counts.");
        }

        if (ResourceSpent.Sum == 0M &&
            (DamagePerResource.Count != 0 || HealingPerResource.Count != 0))
        {
            throw new InvalidOperationException("Resource efficiency observations recorded without resource expenditure.");
        }

        Metric[] nonnegativeMetrics =
        [
            ResourceSpent,
            RawDamage,
            ResolvedDamage,
            HpRemoved,
            Overkill,
            ExpectedSkill,
            ExpectedBasic,
            DamagePerResource,
            HealingPower,
            HealingRestored,
            HealingPrevented,
            Overhealing,
            HealingPerResource,
            RequestedModifier,
            ApplicableModifier,
            AppliedModifier,
            ModifierDuration
        ];

        if (nonnegativeMetrics.Any(m => m is { Count: > 0, Minimum: < 0M }))
            throw new InvalidOperationException("Invalid negative skill measurements.");

        // These measurements intentionally permit negative values:
        // ExpectedAdvantage
        // HealingRoundingAdjustment
        // OutgoingBasicChange
        // IncomingBasicChange
    }

    private static void ValidateIntegralMetric(Metric metric, string name)
    {
        if (metric.Count == 0)
            return;

        if (metric.Minimum != decimal.Truncate(metric.Minimum) ||
            metric.Maximum != decimal.Truncate(metric.Maximum) ||
            metric.Sum != decimal.Truncate(metric.Sum))
        {
            throw new InvalidOperationException($"{name} contains nonintegral measurements.");
        }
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

public sealed class SkillProgressionStats
{
    private const decimal ValidationTolerance = 0.000001M;

    #region Counters and Measurements

    public int Trials, NeverAffordable, OpeningReady, OpeningUsable, NoReady, NoActivation;

    public long Rounds, CooldownOnly, ResourceOnly, BothBlocked, ReadyAffordable;
    public long SuccessfulRounds, RejectedRounds, SuppressedRounds;

    public long CooldownProbes, ResourceProbes, DuplicateProbes, FullHealthProbes;

    public long ActiveTargetRounds, PossibleTargetRounds;

    public readonly Metric Pool = new(), Recovery = new(), CostPct = new();

    public readonly Metric FirstReadyRound = new(), FirstActivationRound = new(), ActivationInterval = new();

    public readonly Metric ActivationsPerTrial = new(), EndResource = new(), ResourceSpent = new();
    public readonly Metric ResourceRecovered = new(), RecoveryWasted = new();

    public readonly Metric DamagePerRound = new(), HealingPerRound = new(), UptimePct = new();

    public readonly SkillActivationStats Burst = new(), Sustained = new(), FrozenBurst = new();

    public long BurstUnaffordable;

    #endregion

    #region Calculated Trial Statistics

    public long AffordableTrials => (long)Trials - NeverAffordable;

    public long OpeningReadyButUnaffordable => (long)OpeningReady - OpeningUsable;

    public long TrialsWithReadiness => (long)Trials - NoReady;

    public long TrialsWithActivations => (long)Trials - NoActivation;

    public decimal AffordabilityRate => SafeRatio(AffordableTrials, Trials);
    public decimal NeverAffordableRate => SafeRatio(NeverAffordable, Trials);

    public decimal OpeningReadyRate => SafeRatio(OpeningReady, Trials);
    public decimal OpeningUsableRate => SafeRatio(OpeningUsable, Trials);

    public decimal ReadinessRate => SafeRatio(TrialsWithReadiness, Trials);
    public decimal TrialActivationRate => SafeRatio(TrialsWithActivations, Trials);

    public decimal NoReadyRate => SafeRatio(NoReady, Trials);
    public decimal NoActivationRate => SafeRatio(NoActivation, Trials);

    #endregion

    #region Calculated Timeline Statistics

    public long CooldownBlockedRounds => checked(CooldownOnly + BothBlocked);

    public long ResourceBlockedRounds => checked(ResourceOnly + BothBlocked);

    public long BlockedRounds => checked(CooldownOnly + ResourceOnly + BothBlocked);

    public long AttemptedRounds => checked(SuccessfulRounds + RejectedRounds + SuppressedRounds);

    public decimal CooldownOnlyRate => SafeRatio(CooldownOnly, Rounds);
    public decimal ResourceOnlyRate => SafeRatio(ResourceOnly, Rounds);
    public decimal BothBlockedRate => SafeRatio(BothBlocked, Rounds);

    public decimal CooldownBlockedRate => SafeRatio(CooldownBlockedRounds, Rounds);
    public decimal ResourceBlockedRate => SafeRatio(ResourceBlockedRounds, Rounds);

    public decimal ReadyAffordableRate => SafeRatio(ReadyAffordable, Rounds);
    public decimal SuccessfulRoundRate => SafeRatio(SuccessfulRounds, Rounds);

    public decimal RejectedRoundRate => SafeRatio(RejectedRounds, Rounds);
    public decimal SuppressedRoundRate => SafeRatio(SuppressedRounds, Rounds);

    public decimal ReadyAffordableSuccessRate => SafeRatio(SuccessfulRounds, ReadyAffordable);

    public decimal AverageActivationsPerTrial => SafeRatio(Sustained.Activations, Trials);

    public decimal AverageActivationsPerRound => SafeRatio(Sustained.Activations, Rounds);

    public decimal AverageFirstReadyRound => SafeRatio(FirstReadyRound.Sum, FirstReadyRound.Count);

    public decimal AverageFirstActivationRound => SafeRatio(FirstActivationRound.Sum, FirstActivationRound.Count);

    public decimal AverageActivationInterval => SafeRatio(ActivationInterval.Sum, ActivationInterval.Count);

    #endregion

    #region Calculated Burst Statistics

    public long BurstAttempts => Burst.Attempts;

    public long FrozenBurstAttempts => FrozenBurst.Attempts;

    public decimal BurstUnaffordableRate => SafeRatio(BurstUnaffordable, Trials);

    public decimal BurstSuccessRate => SafeRatio(Burst.Activations, BurstAttempts);

    public decimal BurstSuccessPerTrial => SafeRatio(Burst.Activations, Trials);

    public decimal FrozenBurstSuccessRate => SafeRatio(FrozenBurst.Activations, FrozenBurstAttempts);

    public decimal AverageBurstDamagePerTrial => SafeRatio(Burst.HpRemoved.Sum, Trials);

    public decimal AverageBurstHealingPerTrial => SafeRatio(Burst.HealingRestored.Sum, Trials);

    // This property is meaningful only for scheduled self-healing scenarios.
    public decimal AverageFrozenHealingPerTrial => SafeRatio(FrozenBurst.HealingRestored.Sum, Trials);

    public decimal FrozenHealingDifferencePerActivation =>
        FrozenBurst.AverageRestoredHealing - Burst.AverageRestoredHealing;

    #endregion

    #region Calculated Resource Statistics

    public decimal TotalResourceSpent => ResourceSpent.Sum;

    public decimal TotalResourceRecovered => ResourceRecovered.Sum;

    public decimal TotalWastedRecovery => RecoveryWasted.Sum;

    public decimal TotalPotentialRecovery => TotalResourceRecovered + TotalWastedRecovery;

    // Sustained skill trials begin with a full resource pool.
    public decimal TotalOpeningResource => Pool.Sum;

    public decimal TotalEndingResource => EndResource.Sum;

    public decimal NetResourceChange => TotalEndingResource - TotalOpeningResource;

    public decimal TotalEndingResourceDeficit => TotalOpeningResource - TotalEndingResource;

    public decimal AverageResourceSpentPerTrial => SafeRatio(TotalResourceSpent, Trials);

    public decimal AverageResourceSpentPerRound => SafeRatio(TotalResourceSpent, Rounds);

    public decimal AverageResourceRecoveredPerRound => SafeRatio(TotalResourceRecovered, Rounds);

    public decimal AverageWastedRecoveryPerRound => SafeRatio(TotalWastedRecovery, Rounds);

    public decimal RecoveryEfficiency => SafeRatio(TotalResourceRecovered, TotalPotentialRecovery);

    public decimal RecoveryWasteRate => SafeRatio(TotalWastedRecovery, TotalPotentialRecovery);

    public decimal RecoveryCoverage => SafeRatio(TotalResourceRecovered, TotalResourceSpent);

    public decimal EndingResourceRatio => SafeRatio(TotalEndingResource, TotalOpeningResource);

    #endregion

    #region Calculated Effectiveness Statistics

    public decimal PooledDamagePerRound => SafeRatio(Sustained.HpRemoved.Sum, Rounds);

    public decimal PooledHealingPerRound => SafeRatio(Sustained.HealingRestored.Sum, Rounds);

    public decimal PooledDamagePerTrial => SafeRatio(Sustained.HpRemoved.Sum, Trials);

    public decimal PooledHealingPerTrial => SafeRatio(Sustained.HealingRestored.Sum, Trials);

    public decimal WeightedDamagePerResource => SafeRatio(Sustained.HpRemoved.Sum, Sustained.ResourceSpent.Sum);

    public decimal WeightedHealingPerResource => SafeRatio(Sustained.HealingRestored.Sum, Sustained.ResourceSpent.Sum);

    public long InactiveTargetRounds => PossibleTargetRounds - ActiveTargetRounds;

    public decimal WeightedUptime => SafeRatio(ActiveTargetRounds, PossibleTargetRounds);

    public decimal WeightedInactiveShare => SafeRatio(InactiveTargetRounds, PossibleTargetRounds);

    public decimal ActiveTargetRoundsPerTrial => SafeRatio(ActiveTargetRounds, Trials);

    public decimal ActiveTargetRoundsPerActivation => SafeRatio(ActiveTargetRounds, Sustained.Activations);

    public decimal ActiveTargetRoundsPerResource => SafeRatio(ActiveTargetRounds, Sustained.ResourceSpent.Sum);

    #endregion

    #region Aggregation

    public void Merge(SkillProgressionStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge skill progression statistics into themselves.", nameof(other));

        // Full validation requires the caller's rounds-per-trial context.
        other.Burst.Validate();
        other.Sustained.Validate();
        other.FrozenBurst.Validate();

        checked
        {
            Trials += other.Trials;
            NeverAffordable += other.NeverAffordable;
            OpeningReady += other.OpeningReady;
            OpeningUsable += other.OpeningUsable;
            NoReady += other.NoReady;
            NoActivation += other.NoActivation;

            Rounds += other.Rounds;
            CooldownOnly += other.CooldownOnly;
            ResourceOnly += other.ResourceOnly;
            BothBlocked += other.BothBlocked;
            ReadyAffordable += other.ReadyAffordable;

            SuccessfulRounds += other.SuccessfulRounds;
            RejectedRounds += other.RejectedRounds;
            SuppressedRounds += other.SuppressedRounds;

            CooldownProbes += other.CooldownProbes;
            ResourceProbes += other.ResourceProbes;
            DuplicateProbes += other.DuplicateProbes;
            FullHealthProbes += other.FullHealthProbes;

            ActiveTargetRounds += other.ActiveTargetRounds;
            PossibleTargetRounds += other.PossibleTargetRounds;

            BurstUnaffordable += other.BurstUnaffordable;
        }

        Pool.Merge(other.Pool);
        Recovery.Merge(other.Recovery);
        CostPct.Merge(other.CostPct);

        FirstReadyRound.Merge(other.FirstReadyRound);
        FirstActivationRound.Merge(other.FirstActivationRound);
        ActivationInterval.Merge(other.ActivationInterval);

        ActivationsPerTrial.Merge(other.ActivationsPerTrial);
        EndResource.Merge(other.EndResource);
        ResourceSpent.Merge(other.ResourceSpent);
        ResourceRecovered.Merge(other.ResourceRecovered);
        RecoveryWasted.Merge(other.RecoveryWasted);

        DamagePerRound.Merge(other.DamagePerRound);
        HealingPerRound.Merge(other.HealingPerRound);
        UptimePct.Merge(other.UptimePct);

        Burst.Merge(other.Burst);
        Sustained.Merge(other.Sustained);
        FrozenBurst.Merge(other.FrozenBurst);
    }

    #endregion

    #region Validation

    public void Validate(int expected, int roundsPerTrial)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expected);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roundsPerTrial);

        Burst.Validate();
        Sustained.Validate();
        FrozenBurst.Validate();

        ValidateTrialCounts(expected);
        ValidateRoundCounts(expected, roundsPerTrial);
        ValidateReadiness();
        ValidateTimeline(expected, roundsPerTrial);
        ValidateBurst(expected);
        ValidateResources(expected, roundsPerTrial);
        ValidateUptime(expected);
        ValidateTiming(roundsPerTrial);
        ValidateProbes(expected);
        ValidateNonnegativeMeasurements();
    }

    private void ValidateTrialCounts(int expected)
    {
        if (Trials < 0 || Trials != expected ||
            NeverAffordable < 0 || OpeningReady < 0 || OpeningUsable < 0 ||
            NoReady < 0 || NoActivation < 0)
        {
            throw new InvalidOperationException("Invalid skill trial counters.");
        }

        if (NeverAffordable > Trials ||
            OpeningReady > Trials ||
            OpeningUsable > Trials ||
            NoReady > Trials ||
            NoActivation > Trials)
        {
            throw new InvalidOperationException("Skill trial observations exceed the trial population.");
        }

        if (Pool.Count != expected ||
            Recovery.Count != expected ||
            CostPct.Count > expected)
        {
            throw new InvalidOperationException("Skill trial measurements do not reconcile.");
        }
    }

    private void ValidateRoundCounts(int expected, int roundsPerTrial)
    {
        if (Rounds < 0 || CooldownOnly < 0 || ResourceOnly < 0 ||
            BothBlocked < 0 || ReadyAffordable < 0 ||
            SuccessfulRounds < 0 || RejectedRounds < 0 || SuppressedRounds < 0)
        {
            throw new InvalidOperationException("Negative skill round counters.");
        }

        var expectedRounds = checked((long)expected * roundsPerTrial);

        if (Rounds != expectedRounds ||
            Rounds != checked(CooldownOnly + ResourceOnly + BothBlocked + ReadyAffordable) ||
            ReadyAffordable != AttemptedRounds)
        {
            throw new InvalidOperationException("Skill round classifications do not reconcile.");
        }
    }

    private void ValidateReadiness()
    {
        if (OpeningUsable > OpeningReady ||
            OpeningUsable > AffordableTrials ||
            OpeningReady > TrialsWithReadiness ||
            NoReady > NoActivation ||
            NeverAffordable > NoActivation)
        {
            throw new InvalidOperationException("Skill readiness counters do not reconcile.");
        }

        if ((long)FirstReadyRound.Count + NoReady != Trials ||
            (long)FirstActivationRound.Count + NoActivation != Trials)
        {
            throw new InvalidOperationException("Skill readiness observations do not reconcile.");
        }

        if (TrialsWithActivations > SuccessfulRounds)
            throw new InvalidOperationException("Successful rounds are below the number of trials with activations.");

        if (TrialsWithReadiness == 0 && ReadyAffordable != 0)
            throw new InvalidOperationException("Ready-affordable rounds recorded without skill readiness.");

        if (AffordableTrials == 0 && ReadyAffordable != 0)
            throw new InvalidOperationException("Ready-affordable rounds recorded for permanently unaffordable skills.");
    }

    private void ValidateTimeline(int expected, int roundsPerTrial)
    {
        Metric[] trialMetrics =
        [
            ActivationsPerTrial,
            EndResource,
            ResourceSpent,
            ResourceRecovered,
            RecoveryWasted,
            DamagePerRound,
            HealingPerRound
        ];

        if (trialMetrics.Any(m => m.Count != expected) ||
            ActivationsPerTrial.Sum != SuccessfulRounds ||
            SuccessfulRounds != Sustained.Activations ||
            RejectedRounds != Sustained.Rejected ||
            SuppressedRounds != Sustained.Suppressed)
        {
            throw new InvalidOperationException("Skill timeline measurements do not reconcile.");
        }

        if (ActivationsPerTrial.Count > 0 &&
            (ActivationsPerTrial.Minimum < 0M ||
             ActivationsPerTrial.Maximum > roundsPerTrial))
        {
            throw new InvalidOperationException("Invalid activation count per trial.");
        }

        // A trial with N activations contributes N - 1 interval observations.
        var expectedIntervals = SuccessfulRounds - TrialsWithActivations;

        if (ActivationInterval.Count != expectedIntervals)
            throw new InvalidOperationException("Skill activation interval observations do not reconcile.");

        // Per-round metrics may contain repeating decimal fractions.
        // Scale the tolerance with the number of observations.
        var tolerance = ValidationTolerance * Math.Max(1, expected);

        if (Math.Abs(DamagePerRound.Sum - Sustained.HpRemoved.Sum / roundsPerTrial) > tolerance)
            throw new InvalidOperationException("Sustained damage-per-round measurements do not reconcile.");

        if (Math.Abs(HealingPerRound.Sum - Sustained.HealingRestored.Sum / roundsPerTrial) > tolerance)
            throw new InvalidOperationException("Sustained healing-per-round measurements do not reconcile.");
    }

    private void ValidateBurst(int expected)
    {
        if (BurstUnaffordable < 0 ||
            BurstUnaffordable > expected ||
            checked(Burst.Attempts + BurstUnaffordable) != expected ||
            BurstUnaffordable != NeverAffordable)
        {
            throw new InvalidOperationException("Full-charge probe count does not reconcile.");
        }

        // Scenario-specific Frozen coverage is validated externally.
        if (FrozenBurstAttempts > expected - BurstUnaffordable)
            throw new InvalidOperationException("Frozen burst attempts exceed affordable trial count.");
    }

    private void ValidateResources(int expected, int roundsPerTrial)
    {
        if (TotalResourceSpent != Sustained.ResourceSpent.Sum)
            throw new InvalidOperationException("Skill timeline resource expenditure does not reconcile.");

        if (TotalEndingResource > TotalOpeningResource + ValidationTolerance)
            throw new InvalidOperationException("Ending resource exceeds total resource capacity.");

        if (TotalResourceSpent > TotalOpeningResource + TotalResourceRecovered + ValidationTolerance)
            throw new InvalidOperationException("Skill resource expenditure exceeds available resources.");

        var expectedEnding = TotalOpeningResource + TotalResourceRecovered - TotalResourceSpent;

        if (Math.Abs(expectedEnding - TotalEndingResource) > ValidationTolerance)
            throw new InvalidOperationException("Skill trial resource conservation failed.");

        var potentialRecovery = Recovery.Sum * roundsPerTrial;

        if (Math.Abs(potentialRecovery - TotalPotentialRecovery) > ValidationTolerance)
            throw new InvalidOperationException("Skill trial natural recovery does not reconcile.");

        if (SuccessfulRounds == 0 && TotalResourceSpent != 0M)
            throw new InvalidOperationException("Resource expenditure recorded without successful activations.");

        if (expected == 0 &&
            (TotalResourceSpent != 0M || TotalResourceRecovered != 0M || TotalWastedRecovery != 0M))
        {
            throw new InvalidOperationException("Resource measurements recorded without skill trials.");
        }

        if (Pool.Count > 0 && EndResource.Maximum > Pool.Maximum + ValidationTolerance)
            throw new InvalidOperationException("Ending resource exceeds maximum observed capacity.");
    }

    private void ValidateUptime(int expected)
    {
        if (ActiveTargetRounds < 0 ||
            PossibleTargetRounds < 0 ||
            ActiveTargetRounds > PossibleTargetRounds ||
            UptimePct.Count > expected)
        {
            throw new InvalidOperationException("Invalid support uptime observations.");
        }

        if (UptimePct.Count > 0 &&
            (UptimePct.Minimum < 0M || UptimePct.Maximum > 100M))
        {
            throw new InvalidOperationException("Invalid support modifier uptime percentage.");
        }

        if (PossibleTargetRounds == 0 &&
            (ActiveTargetRounds != 0 || UptimePct.Count != 0))
        {
            throw new InvalidOperationException("Support uptime recorded without possible target rounds.");
        }

        if (ActiveTargetRounds > 0 && Sustained.ModifierActivations == 0)
            throw new InvalidOperationException("Support uptime recorded without modifier activations.");
    }

    private void ValidateTiming(int roundsPerTrial)
    {
        if ((FirstReadyRound.Count > 0 &&
             (FirstReadyRound.Minimum < 1M || FirstReadyRound.Maximum > roundsPerTrial)) ||
            (FirstActivationRound.Count > 0 &&
             (FirstActivationRound.Minimum < 1M || FirstActivationRound.Maximum > roundsPerTrial)) ||
            (ActivationInterval.Count > 0 &&
             (ActivationInterval.Minimum < 1M || ActivationInterval.Maximum >= roundsPerTrial)))
        {
            throw new InvalidOperationException("Invalid skill timing.");
        }

        if (FirstActivationRound.Count > 0 &&
            (FirstReadyRound.Count == 0 || FirstActivationRound.Minimum < FirstReadyRound.Minimum))
        {
            throw new InvalidOperationException("Skill activated before its first possible readiness round.");
        }

        ValidateIntegralMetric(FirstReadyRound, "First ready round");
        ValidateIntegralMetric(FirstActivationRound, "First activation round");
        ValidateIntegralMetric(ActivationInterval, "Activation interval");
        ValidateIntegralMetric(ActivationsPerTrial, "Activations per trial");
    }

    private void ValidateProbes(int expected)
    {
        long[] probes =
        [
            CooldownProbes,
            ResourceProbes,
            DuplicateProbes,
            FullHealthProbes
        ];

        if (probes.Any(count => count < 0 || count > expected))
            throw new InvalidOperationException("Invalid skill rejection probe counts.");
    }

    private void ValidateNonnegativeMeasurements()
    {
        Metric[] metrics =
        [
            Pool,
            Recovery,
            CostPct,
            FirstReadyRound,
            FirstActivationRound,
            ActivationInterval,
            ActivationsPerTrial,
            EndResource,
            ResourceSpent,
            ResourceRecovered,
            RecoveryWasted,
            DamagePerRound,
            HealingPerRound,
            UptimePct
        ];

        if (metrics.Any(m => m is { Count: > 0, Minimum: < 0M }))
            throw new InvalidOperationException("Negative skill progression measurements.");
    }

    private static void ValidateIntegralMetric(Metric metric, string name)
    {
        if (metric.Count == 0)
            return;

        if (metric.Minimum != decimal.Truncate(metric.Minimum) ||
            metric.Maximum != decimal.Truncate(metric.Maximum) ||
            metric.Sum != decimal.Truncate(metric.Sum))
        {
            throw new InvalidOperationException($"{name} contains nonintegral measurements.");
        }
    }

    #endregion
}

public sealed class SkillStackingStats
{
    private const decimal ValidationTolerance = 0.000001M;

    #region Counters and Measurements

    public int Trials, Unaffordable, FirstRejected, SecondRejected, BothApplied;

    // One observation per second-modifier attempt after the first modifier succeeds.
    // Rejected second attempts remain part of this measurement population.
    public readonly Metric RequestedSecond = new(), ApplicableSecond = new(), AppliedSecond = new();

    public readonly Metric CombinedModifier = new();

    #endregion

    #region Calculated Outcome Statistics

    public long AffordableTrials => (long)Trials - Unaffordable;

    public long FirstApplied => checked((long)SecondRejected + BothApplied);

    public long SecondAttempts => FirstApplied;

    public decimal AffordabilityRate => SafeRatio(AffordableTrials, Trials);
    public decimal UnaffordableRate => SafeRatio(Unaffordable, Trials);

    public decimal FirstRejectionRate => SafeRatio(FirstRejected, AffordableTrials);
    public decimal FirstApplicationRate => SafeRatio(FirstApplied, AffordableTrials);

    public decimal SecondRejectionRate => SafeRatio(SecondRejected, SecondAttempts);
    public decimal SecondApplicationRate => SafeRatio(BothApplied, SecondAttempts);

    public decimal BothAppliedRate => SafeRatio(BothApplied, Trials);

    public decimal AffordableStackingSuccessRate => SafeRatio(BothApplied, AffordableTrials);

    #endregion

    #region Calculated Modifier Statistics

    public decimal TotalRequestedSecond => RequestedSecond.Sum;
    public decimal TotalApplicableSecond => ApplicableSecond.Sum;
    public decimal TotalAppliedSecond => AppliedSecond.Sum;

    public decimal TotalInapplicableSecond => TotalRequestedSecond - TotalApplicableSecond;

    public decimal TotalUnrealizedSecond => TotalApplicableSecond - TotalAppliedSecond;

    public decimal TotalUnappliedSecond => TotalRequestedSecond - TotalAppliedSecond;

    public decimal SecondApplicabilityRate => SafeRatio(TotalApplicableSecond, TotalRequestedSecond);

    public decimal SecondApplicationEfficiency => SafeRatio(TotalAppliedSecond, TotalApplicableSecond);

    public decimal SecondApplicationRatio => SafeRatio(TotalAppliedSecond, TotalRequestedSecond);

    public decimal AverageRequestedSecond => SafeRatio(TotalRequestedSecond, SecondAttempts);

    public decimal AverageApplicableSecond => SafeRatio(TotalApplicableSecond, SecondAttempts);

    public decimal AverageAppliedSecond => SafeRatio(TotalAppliedSecond, SecondAttempts);

    public decimal AverageCombinedModifier => SafeRatio(CombinedModifier.Sum, CombinedModifier.Count);

    #endregion

    #region Aggregation

    public void Merge(SkillStackingStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge skill stacking statistics into themselves.", nameof(other));

        other.Validate(other.Trials);

        checked
        {
            Trials += other.Trials;
            Unaffordable += other.Unaffordable;
            FirstRejected += other.FirstRejected;
            SecondRejected += other.SecondRejected;
            BothApplied += other.BothApplied;
        }

        RequestedSecond.Merge(other.RequestedSecond);
        ApplicableSecond.Merge(other.ApplicableSecond);
        AppliedSecond.Merge(other.AppliedSecond);
        CombinedModifier.Merge(other.CombinedModifier);
    }

    #endregion

    #region Validation

    public void Validate(int expected)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expected);

        ValidateCounters(expected);
        ValidateSamples();
        ValidateModifiers();
    }

    private void ValidateCounters(int expected)
    {
        if (Trials < 0 || Unaffordable < 0 ||
            FirstRejected < 0 || SecondRejected < 0 || BothApplied < 0)
        {
            throw new InvalidOperationException("Negative support stacking counters.");
        }

        if (Trials != expected ||
            Trials != (long)Unaffordable + FirstRejected + SecondRejected + BothApplied)
        {
            throw new InvalidOperationException("Support stacking outcomes do not reconcile.");
        }

        if (FirstApplied > AffordableTrials || BothApplied > SecondAttempts)
            throw new InvalidOperationException("Support stacking activation outcomes do not reconcile.");
    }

    private void ValidateSamples()
    {
        if (RequestedSecond.Count != SecondAttempts ||
            ApplicableSecond.Count != RequestedSecond.Count ||
            AppliedSecond.Count != RequestedSecond.Count ||
            CombinedModifier.Count != RequestedSecond.Count)
        {
            throw new InvalidOperationException("Support stacking measurement samples do not reconcile.");
        }
    }

    private void ValidateModifiers()
    {
        Metric[] metrics =
        [
            RequestedSecond,
            ApplicableSecond,
            AppliedSecond,
            CombinedModifier
        ];

        if (metrics.Any(m => m is { Count: > 0, Minimum: < 0M }))
            throw new InvalidOperationException("Invalid negative support stacking measurements.");

        if (TotalAppliedSecond > TotalApplicableSecond + ValidationTolerance ||
            TotalApplicableSecond > TotalRequestedSecond + ValidationTolerance)
        {
            throw new InvalidOperationException("Support stacking modifier conservation failed.");
        }

        if (BothApplied == 0 && TotalAppliedSecond != 0M)
            throw new InvalidOperationException("Second modifier power recorded without successful second activations.");

        if (SecondAttempts == 0 && metrics.Any(m => m.Sum != 0M))
            throw new InvalidOperationException("Support stacking measurements recorded without second attempts.");
    }

    #endregion
}