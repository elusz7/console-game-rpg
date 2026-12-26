using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class ElementalCombatStats
{
    private const decimal ValidationTolerance = 0.000001M;

    #region Counters

    public int Samples, Dodges, EligibleHits, StatusApplications, DotApplications, Deaths;

    public long Ticks, ZeroTicks, LethalTicks, BossPhaseTransitions;

    public long DotHealthRemoved, DotOverkill, DotHealthAccountedDamage, DotHealthAccountedTicks;

    #endregion

    #region Measurements

    // One observation per initial attack sample.
    public readonly DiagnosticMetric RawDirect = new(), Direct = new(), Dot = new(), TotalElemental = new();
    public readonly DiagnosticMetric HpRemoved = new(), TickCount = new();

    // One observation per processed DoT tick.
    public readonly DiagnosticMetric RawDot = new(), MitigatedDot = new(), FinalDot = new();
    public readonly DiagnosticMetric Prevented = new(), Amplified = new(), DotRoundingAdjustment = new();

    // One observation per tick with complete health metadata.
    public readonly DiagnosticMetric ActualDotDamage = new(), OverkillDotDamage = new();

    // One observation per successful effect application.
    public readonly DiagnosticMetric DotPower = new(), DotDuration = new();
    public readonly DiagnosticMetric StatusPower = new(), StatusDuration = new();
    public readonly DiagnosticMetric StatusBenefit = new();

    // Conditional damage measurements by ordinal processed tick.
    public readonly Dictionary<int, DiagnosticMetric> DamageByTurn = new();

    #endregion

    #region Calculated Attack Statistics

    public int LandedHits => Samples - Dodges;
    public int IneligibleLandedHits => LandedHits - EligibleHits;

    public int HitsWithoutDot => EligibleHits - DotApplications;
    public int HitsWithoutStatus => EligibleHits - StatusApplications;

    public long DirectDeaths => Deaths - LethalTicks;

    public decimal DodgeRate => Ratio(Dodges, Samples);
    public decimal HitRate => Ratio(LandedHits, Samples);

    public decimal EligibleHitRate => Ratio(EligibleHits, Samples);
    public decimal LandedEligibilityRate => Ratio(EligibleHits, LandedHits);

    public decimal DotApplicationRate => Ratio(DotApplications, EligibleHits);
    public decimal StatusApplicationRate => Ratio(StatusApplications, EligibleHits);

    public decimal OverallDotApplicationRate => Ratio(DotApplications, Samples);
    public decimal OverallStatusApplicationRate => Ratio(StatusApplications, Samples);

    public decimal DeathRate => Ratio(Deaths, Samples);
    public decimal DirectDeathRate => Ratio(DirectDeaths, Samples);
    public decimal DotDeathRate => Ratio(LethalTicks, Samples);

    #endregion

    #region Calculated Damage Statistics

    public decimal TotalRawDirectDamage => RawDirect.Sum;
    public decimal TotalDirectElementalDamage => Direct.Sum;
    public decimal TotalResolvedDotDamage => FinalDot.Sum;
    public decimal TotalResolvedElementalDamage => TotalElemental.Sum;
    public decimal TotalHPRemoved => HpRemoved.Sum;

    public decimal AverageRawDirectDamage => Ratio(RawDirect.Sum, Samples);
    public decimal AverageDirectElementalDamage => Ratio(Direct.Sum, Samples);
    public decimal AverageDotDamage => Ratio(Dot.Sum, Samples);
    public decimal AverageTotalElementalDamage => Ratio(TotalElemental.Sum, Samples);
    public decimal AverageHPRemoved => Ratio(HpRemoved.Sum, Samples);

    public decimal DirectElementalDamageShare => Ratio(Direct.Sum, TotalElemental.Sum);
    public decimal DotDamageShare => Ratio(FinalDot.Sum, TotalElemental.Sum);

    public decimal DirectResolutionRatio => Ratio(Direct.Sum, RawDirect.Sum);
    public decimal DotToDirectDamageRatio => Ratio(FinalDot.Sum, Direct.Sum);

    #endregion

    #region Calculated DoT Statistics

    public long DamagingTicks => Ticks - ZeroTicks;

    public decimal TotalRawDotDamage => RawDot.Sum;
    public decimal TotalMitigatedDotDamage => MitigatedDot.Sum;

    public decimal TotalDotDamagePrevented => Prevented.Sum;
    public decimal TotalDotDamageAmplified => Amplified.Sum;

    public decimal TotalDotRoundingAdjustment => DotRoundingAdjustment.Sum;

    public decimal NetDotDamagePrevented => Prevented.Sum - Amplified.Sum;

    public decimal ZeroTickRate => Ratio(ZeroTicks, Ticks);
    public decimal DamagingTickRate => Ratio(DamagingTicks, Ticks);

    public decimal LethalTickRate => Ratio(LethalTicks, Ticks);
    public decimal LethalDamagingTickRate => Ratio(LethalTicks, DamagingTicks);

    public decimal LethalTicksPerApplication => Ratio(LethalTicks, DotApplications);

    public decimal AverageTicksPerSample => Ratio(Ticks, Samples);
    public decimal AverageTicksPerApplication => Ratio(Ticks, DotApplications);

    public decimal AverageRawDotPerTick => Ratio(RawDot.Sum, Ticks);
    public decimal AverageMitigatedDotPerTick => Ratio(MitigatedDot.Sum, Ticks);
    public decimal AverageFinalDotPerTick => Ratio(FinalDot.Sum, Ticks);

    public decimal AverageFinalDotPerDamagingTick => Ratio(FinalDot.Sum, DamagingTicks);
    public decimal AverageDotDamagePerApplication => Ratio(FinalDot.Sum, DotApplications);

    public decimal AverageDotRoundingPerTick => Ratio(DotRoundingAdjustment.Sum, Ticks);

    public decimal DotPreventionRate => Ratio(Prevented.Sum, RawDot.Sum);
    public decimal DotAmplificationRate => Ratio(Amplified.Sum, RawDot.Sum);
    public decimal DotNetMitigationRate => Ratio(NetDotDamagePrevented, RawDot.Sum);

    public decimal DotMitigationRatio => Ratio(MitigatedDot.Sum, RawDot.Sum);
    public decimal DotResolutionRatio => Ratio(FinalDot.Sum, RawDot.Sum);

    #endregion

    #region Calculated Health Accounting

    // Reporter-compatible aliases for the existing health counters.
    public long HealthAccountedTicks => DotHealthAccountedTicks;
    public long HealthAccountedDamage => DotHealthAccountedDamage;
    public long DotHPRemoved => DotHealthRemoved;

    public long UnaccountedDotTicks => Ticks - DotHealthAccountedTicks;
    public decimal UnaccountedDotDamage => FinalDot.Sum - DotHealthAccountedDamage;

    public bool HasCompleteHealthAccounting =>
        DotHealthAccountedTicks == Ticks &&
        DotHealthAccountedDamage == FinalDot.Sum;

    public decimal DotOverkillRate => Ratio(DotOverkill, DotHealthAccountedDamage);

    public decimal DotHealthRemovalEfficiency => Ratio(DotHealthRemoved, DotHealthAccountedDamage);

    public decimal DotHealthAccountingCoverage => Ratio(DotHealthAccountedTicks, Ticks);

    public decimal DotDamageAccountingCoverage => Ratio(DotHealthAccountedDamage, FinalDot.Sum);

    public decimal AverageActualDotDamagePerAccountedTick => Ratio(DotHealthRemoved, DotHealthAccountedTicks);

    public decimal AverageDotOverkillPerAccountedTick => Ratio(DotOverkill, DotHealthAccountedTicks);

    public decimal AverageActualDotDamagePerSample => Ratio(DotHealthRemoved, Samples);

    public decimal AverageActualDotDamagePerApplication => Ratio(DotHealthRemoved, DotApplications);

    #endregion

    #region Calculated Status Statistics

    public decimal AverageDotPower => Ratio(DotPower.Sum, DotApplications);
    public decimal AverageDotDuration => Ratio(DotDuration.Sum, DotApplications);

    public decimal AverageStatusPower => Ratio(StatusPower.Sum, StatusApplications);
    public decimal AverageStatusDuration => Ratio(StatusDuration.Sum, StatusApplications);

    public decimal AverageObservedStatusBenefit => Ratio(StatusBenefit.Sum, StatusBenefit.Count);

    public decimal StatusBenefitObservationCoverage => Ratio(StatusBenefit.Count, StatusApplications);

    public decimal StatusPowerPerEligibleHit => Ratio(StatusPower.Sum, EligibleHits);
    public decimal ObservedStatusBenefitPerEligibleHit => Ratio(StatusBenefit.Sum, EligibleHits);

    public decimal StatusPowerPerSample => Ratio(StatusPower.Sum, Samples);
    public decimal ObservedStatusBenefitPerSample => Ratio(StatusBenefit.Sum, Samples);

    #endregion

    #region Sample Recording

    public void Add(AttackResolutionResult hit, ActiveEffect? dot, ActiveEffect? status, IReadOnlyList<DoTEffectResult> ticks,
        int hpRemoved, decimal? statusBenefit, bool died)
    {
        ArgumentNullException.ThrowIfNull(hit);
        ArgumentNullException.ThrowIfNull(ticks);
        ArgumentOutOfRangeException.ThrowIfNegative(hpRemoved);

        ValidateSample(hit, dot, status, ticks, hpRemoved, statusBenefit, died);

        var eligible = !hit.IsDodged && hit.FinalElementalDamage > 0;

        checked
        {
            Samples++;

            if (hit.IsDodged)
                Dodges++;

            if (eligible)
                EligibleHits++;

            if (dot != null)
                DotApplications++;

            if (status != null)
                StatusApplications++;

            if (died)
                Deaths++;
        }

        RecordApplications(dot, status, statusBenefit);

        RawDirect.Add(hit.IncomingElementalDamage);
        Direct.Add(hit.FinalElementalDamage);

        long totalDot = 0;

        for (var i = 0; i < ticks.Count; i++)
        {
            var tick = ticks[i];

            RecordTick(tick, i + 1);

            totalDot = checked(totalDot + tick.FinalDamage);
        }

        Dot.Add(totalDot);
        TotalElemental.Add((decimal)totalDot + hit.FinalElementalDamage);

        HpRemoved.Add(hpRemoved);
        TickCount.Add(ticks.Count);
    }

    private void RecordApplications(ActiveEffect? dot, ActiveEffect? status, decimal? statusBenefit)
    {
        if (dot != null)
        {
            DotPower.Add(dot.Power);
            DotDuration.Add(dot.Duration);
        }

        if (status != null)
        {
            StatusPower.Add(status.Power);
            StatusDuration.Add(status.Duration);

            if (statusBenefit.HasValue)
                StatusBenefit.Add(statusBenefit.Value);
        }
    }

    private void RecordTick(DoTEffectResult tick, int position)
    {
        checked
        {
            Ticks++;

            if (tick.FinalDamage == 0)
                ZeroTicks++;

            if (tick.TargetDied)
                LethalTicks++;

            if (tick.BossPhaseTransitioned)
                BossPhaseTransitions++;
        }

        RawDot.Add(tick.InitialDamage);
        MitigatedDot.Add(tick.MitigatedDamage);
        FinalDot.Add(tick.FinalDamage);

        Prevented.Add(tick.DamagePrevented);
        Amplified.Add(tick.DamageAmplified);
        DotRoundingAdjustment.Add(tick.RoundingAdjustment);

        if (tick.HasHealthAccounting)
        {
            checked
            {
                DotHealthAccountedTicks++;
                DotHealthAccountedDamage += tick.FinalDamage;
                DotHealthRemoved += tick.ActualHealthRemoved;
                DotOverkill += tick.Overkill;
            }

            ActualDotDamage.Add(tick.ActualHealthRemoved);
            OverkillDotDamage.Add(tick.Overkill);
        }

        if (!DamageByTurn.TryGetValue(position, out var row))
            DamageByTurn[position] = row = new DiagnosticMetric();

        row.Add(tick.FinalDamage);
    }

    #endregion

    #region Sample Validation

    private static void ValidateSample(AttackResolutionResult hit, ActiveEffect? dot, ActiveEffect? status,
        IReadOnlyList<DoTEffectResult> ticks, int hpRemoved, decimal? statusBenefit, bool died)
    {
        if (hit.IncomingStandardDamage < 0M ||
            hit.IncomingElementalDamage < 0M ||
            hit.FinalStandardDamage < 0 ||
            hit.FinalElementalDamage < 0)
        {
            throw new InvalidOperationException("Negative initial attack damage.");
        }

        var directDamage = (long)hit.FinalStandardDamage + hit.FinalElementalDamage;

        if (hit.IsDodged && directDamage != 0)
            throw new InvalidOperationException("Dodged elemental attack resolved positive direct damage.");

        var eligible = !hit.IsDodged && hit.FinalElementalDamage > 0;

        if ((dot != null) != eligible)
            throw new InvalidOperationException("Elemental DoT application does not match attack eligibility.");

        if (status != null && !eligible)
            throw new InvalidOperationException("Elemental status applied without an eligible hit.");

        if (statusBenefit.HasValue && status == null)
            throw new InvalidOperationException("Status benefit recorded without status application.");

        if (dot == null && ticks.Count != 0)
            throw new InvalidOperationException("DoT ticks recorded without a DoT application.");

        ValidateEffect(dot, "DoT");
        ValidateEffect(status, "Status");

        long totalDotDamage = 0;
        long actualDotDamage = 0;

        var lethalTickObserved = false;

        foreach (var tick in ticks)
        {
            if (lethalTickObserved)
                throw new InvalidOperationException("DoT processing continued after a lethal tick.");

            ValidateTick(tick);

            totalDotDamage = checked(totalDotDamage + tick.FinalDamage);

            if (tick.HasHealthAccounting)
                actualDotDamage = checked(actualDotDamage + tick.ActualHealthRemoved);

            lethalTickObserved = tick.TargetDied;
        }

        if (lethalTickObserved && !died)
            throw new InvalidOperationException("Lethal DoT tick recorded without a target death.");

        if (hpRemoved > (decimal)directDamage + totalDotDamage)
            throw new InvalidOperationException("Actual HP removal exceeds total resolved damage.");

        if (actualDotDamage > hpRemoved)
            throw new InvalidOperationException("Actual DoT HP removal exceeds total observed HP removal.");
    }

    private static void ValidateEffect(ActiveEffect? effect, string category)
    {
        if (effect == null)
            return;

        if (effect.Power < 0M)
            throw new InvalidOperationException($"{category} effect has negative power.");

        if (effect.Duration <= 0)
            throw new InvalidOperationException($"{category} effect has an invalid registered duration.");
    }

    private static void ValidateTick(DoTEffectResult tick)
    {
        ArgumentNullException.ThrowIfNull(tick);

        if (tick.InitialDamage < 0M ||
            tick.MitigatedDamage < 0M ||
            tick.FinalDamage < 0 ||
            tick.DamagePrevented < 0M ||
            tick.DamageAmplified < 0M)
        {
            throw new InvalidOperationException("Negative elemental DoT damage measurements.");
        }

        if (tick.DamagePrevented > tick.InitialDamage + ValidationTolerance)
            throw new InvalidOperationException("Prevented DoT damage exceeds raw damage.");

        if (tick.DamagePrevented > 0M && tick.DamageAmplified > 0M)
            throw new InvalidOperationException("DoT tick contains simultaneous prevention and amplification.");

        var expectedMitigated = tick.InitialDamage - tick.DamagePrevented + tick.DamageAmplified;

        if (Math.Abs(tick.MitigatedDamage - expectedMitigated) > ValidationTolerance)
            throw new InvalidOperationException("DoT tick mitigation conservation failed.");

        if (Math.Abs(tick.MitigatedDamage + tick.RoundingAdjustment - tick.FinalDamage) > ValidationTolerance)
            throw new InvalidOperationException("DoT tick rounding conservation failed.");

        if (Math.Abs(tick.RoundingAdjustment) > 0.5M + ValidationTolerance)
            throw new InvalidOperationException("DoT tick rounding adjustment exceeds possible rounding.");

        if (tick.TargetDied && tick.FinalDamage == 0)
            throw new InvalidOperationException("Zero-damage DoT tick classified as lethal.");

        if (tick.BossPhaseTransitioned && tick.FinalDamage == 0)
            throw new InvalidOperationException("Zero-damage DoT tick caused a boss phase transition.");

        if (tick.TargetDied && tick.BossPhaseTransitioned)
            throw new InvalidOperationException("DoT tick classified as both lethal and phase-ending.");

        if (tick.HasHealthAccounting)
            ValidateTickHealthAccounting(tick);
    }

    private static void ValidateTickHealthAccounting(DoTEffectResult tick)
    {
        if (tick.ActualHealthRemoved < 0 || tick.Overkill < 0)
            throw new InvalidOperationException("Negative DoT health accounting measurements.");

        if ((decimal)tick.ActualHealthRemoved + tick.Overkill != tick.FinalDamage)
            throw new InvalidOperationException("DoT tick health conservation failed.");

        if (tick.ActualHealthRemoved > tick.FinalDamage)
            throw new InvalidOperationException("Actual DoT HP removal exceeds resolved tick damage.");
    }

    #endregion

    #region Aggregation

    public void Merge(ElementalCombatStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge elemental combat statistics into themselves.", nameof(other));

        other.Validate();

        checked
        {
            Samples += other.Samples;
            Dodges += other.Dodges;
            EligibleHits += other.EligibleHits;

            StatusApplications += other.StatusApplications;
            DotApplications += other.DotApplications;

            Deaths += other.Deaths;

            Ticks += other.Ticks;
            ZeroTicks += other.ZeroTicks;
            LethalTicks += other.LethalTicks;
            BossPhaseTransitions += other.BossPhaseTransitions;

            DotHealthRemoved += other.DotHealthRemoved;
            DotOverkill += other.DotOverkill;

            DotHealthAccountedDamage += other.DotHealthAccountedDamage;
            DotHealthAccountedTicks += other.DotHealthAccountedTicks;
        }

        MergeAttackMeasurements(other);
        MergeTickMeasurements(other);
        MergeEffectMeasurements(other);
        MergeTurnDistribution(other);
    }

    private void MergeAttackMeasurements(ElementalCombatStats other)
    {
        RawDirect.Merge(other.RawDirect);
        Direct.Merge(other.Direct);
        Dot.Merge(other.Dot);
        TotalElemental.Merge(other.TotalElemental);

        HpRemoved.Merge(other.HpRemoved);
        TickCount.Merge(other.TickCount);
    }

    private void MergeTickMeasurements(ElementalCombatStats other)
    {
        RawDot.Merge(other.RawDot);
        MitigatedDot.Merge(other.MitigatedDot);
        FinalDot.Merge(other.FinalDot);

        Prevented.Merge(other.Prevented);
        Amplified.Merge(other.Amplified);
        DotRoundingAdjustment.Merge(other.DotRoundingAdjustment);

        ActualDotDamage.Merge(other.ActualDotDamage);
        OverkillDotDamage.Merge(other.OverkillDotDamage);
    }

    private void MergeEffectMeasurements(ElementalCombatStats other)
    {
        DotPower.Merge(other.DotPower);
        DotDuration.Merge(other.DotDuration);

        StatusPower.Merge(other.StatusPower);
        StatusDuration.Merge(other.StatusDuration);
        StatusBenefit.Merge(other.StatusBenefit);
    }

    private void MergeTurnDistribution(ElementalCombatStats other)
    {
        foreach (var (turn, metric) in other.DamageByTurn)
        {
            if (!DamageByTurn.TryGetValue(turn, out var existing))
                DamageByTurn[turn] = existing = new DiagnosticMetric();

            existing.Merge(metric);
        }
    }

    #endregion

    #region Aggregate Validation

    public void Validate(int expected)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expected);

        if (Samples != expected)
            throw new InvalidOperationException("Elemental trial sample count does not reconcile.");

        Validate();
    }

    public void Validate()
    {
        ValidateSamples();
        ValidateApplications();
        ValidateTickMeasurements();
        ValidateDamage();
        ValidateHealthAccounting();
        ValidateTurnDistribution();
    }

    private void ValidateSamples()
    {
        if (Samples < 0 || Deaths < 0 || Deaths > Samples)
            throw new InvalidOperationException("Invalid elemental trial counters.");

        DiagnosticMetric[] required =
        [
            RawDirect,
            Direct,
            Dot,
            TotalElemental,
            HpRemoved,
            TickCount
        ];

        if (required.Any(metric => metric.Count != Samples))
            throw new InvalidOperationException("Elemental trial sample counts do not reconcile.");

        if (required.Any(metric => metric is { Count: > 0, Minimum: < 0M }))
            throw new InvalidOperationException("Negative elemental trial measurements.");

        if (Samples == 0 && required.Any(metric => metric.Sum != 0M))
            throw new InvalidOperationException("Elemental measurements recorded without trial samples.");

        ValidateIntegralMetric(Direct, "Direct elemental damage");
        ValidateIntegralMetric(Dot, "Resolved DoT damage per sample");
        ValidateIntegralMetric(TotalElemental, "Total elemental damage");
        ValidateIntegralMetric(HpRemoved, "Actual HP removed");
        ValidateIntegralMetric(TickCount, "Tick count");
    }

    private void ValidateApplications()
    {
        if (Dodges < 0 ||
            EligibleHits < 0 ||
            DotApplications < 0 ||
            StatusApplications < 0)
        {
            throw new InvalidOperationException("Negative elemental application counters.");
        }

        if ((long)Dodges + EligibleHits > Samples)
            throw new InvalidOperationException("Elemental attack eligibility does not reconcile.");

        if (DotApplications != EligibleHits)
            throw new InvalidOperationException("Eligible elemental hits do not reconcile with DoT applications.");

        if (StatusApplications > EligibleHits)
            throw new InvalidOperationException("Status applications exceed eligible elemental hits.");

        if (DotPower.Count != DotApplications ||
            DotDuration.Count != DotApplications ||
            StatusPower.Count != StatusApplications ||
            StatusDuration.Count != StatusApplications)
        {
            throw new InvalidOperationException("Elemental effect application measurements do not reconcile.");
        }

        if (StatusBenefit.Count > StatusApplications)
            throw new InvalidOperationException("Status benefit observations exceed status applications.");

        DiagnosticMetric[] effectMetrics =
        [
            DotPower,
            DotDuration,
            StatusPower,
            StatusDuration
        ];

        if (effectMetrics.Any(metric => metric is { Count: > 0, Minimum: < 0M }))
            throw new InvalidOperationException("Negative elemental effect measurements.");

        if (DotDuration is { Count: > 0, Minimum: <= 0M } ||
            StatusDuration is { Count: > 0, Minimum: <= 0M })
        {
            throw new InvalidOperationException("Invalid elemental effect durations.");
        }

        ValidateIntegralMetric(DotDuration, "DoT duration");
        ValidateIntegralMetric(StatusDuration, "Status duration");

        if (DotApplications == 0 && Ticks != 0)
            throw new InvalidOperationException("DoT ticks recorded without DoT applications.");

        if (EligibleHits == 0 && Direct.Sum != 0M)
            throw new InvalidOperationException("Positive elemental damage recorded without eligible hits.");

        if (Direct.Sum < EligibleHits)
            throw new InvalidOperationException("Resolved elemental damage is below the eligible hit count.");

        if (DotApplications == 0 &&
            (DotPower.Sum != 0M || DotDuration.Sum != 0M))
        {
            throw new InvalidOperationException("DoT power or duration recorded without applications.");
        }

        if (StatusApplications == 0 &&
            (StatusPower.Sum != 0M || StatusDuration.Sum != 0M || StatusBenefit.Sum != 0M))
        {
            throw new InvalidOperationException("Status measurements recorded without applications.");
        }
    }

    private void ValidateTickMeasurements()
    {
        if (Ticks < 0 ||
            ZeroTicks < 0 ||
            LethalTicks < 0 ||
            BossPhaseTransitions < 0 ||
            ZeroTicks > Ticks)
        {
            throw new InvalidOperationException("Invalid elemental DoT counters.");
        }

        if ((decimal)LethalTicks + BossPhaseTransitions > DamagingTicks)
            throw new InvalidOperationException("Lethal and phase-ending ticks exceed damaging ticks.");

        if (LethalTicks > Deaths || LethalTicks > DotApplications)
            throw new InvalidOperationException("Elemental lethal tick observations do not reconcile.");

        DiagnosticMetric[] tickMetrics =
        [
            RawDot,
            MitigatedDot,
            FinalDot,
            Prevented,
            Amplified,
            DotRoundingAdjustment
        ];

        if (tickMetrics.Any(metric => metric.Count != Ticks))
            throw new InvalidOperationException("Elemental DoT tick measurement counts do not reconcile.");

        DiagnosticMetric[] nonnegativeMetrics =
        [
            RawDot,
            MitigatedDot,
            FinalDot,
            Prevented,
            Amplified
        ];

        if (nonnegativeMetrics.Any(metric => metric is { Count: > 0, Minimum: < 0M }))
            throw new InvalidOperationException("Negative elemental DoT damage observations.");

        if (Ticks == 0 && tickMetrics.Any(metric => metric.Sum != 0M))
            throw new InvalidOperationException("Elemental DoT measurements recorded without processed ticks.");

        ValidateIntegralMetric(FinalDot, "Final resolved DoT damage");

        if (DotRoundingAdjustment.Count > 0 &&
            (DotRoundingAdjustment.Minimum < -0.5M - ValidationTolerance ||
             DotRoundingAdjustment.Maximum > 0.5M + ValidationTolerance))
        {
            throw new InvalidOperationException("Elemental DoT rounding observations exceed possible adjustment.");
        }

        if (Math.Abs(DotRoundingAdjustment.Sum) > 0.5M * Ticks + ValidationTolerance)
            throw new InvalidOperationException("Aggregate elemental DoT rounding exceeds possible adjustment.");
    }

    private void ValidateDamage()
    {
        var raw = RawDot.Sum;
        var mitigated = MitigatedDot.Sum;
        var final = FinalDot.Sum;

        var prevented = Prevented.Sum;
        var amplified = Amplified.Sum;
        var rounding = DotRoundingAdjustment.Sum;

        if (raw < 0M ||
            mitigated < 0M ||
            final < 0M ||
            prevented < 0M ||
            amplified < 0M)
        {
            throw new InvalidOperationException("Negative elemental DoT damage totals.");
        }

        if (prevented > raw + ValidationTolerance)
            throw new InvalidOperationException("Prevented elemental DoT damage exceeds raw damage.");

        if (Ticks != TickCount.Sum)
            throw new InvalidOperationException("Per-sample DoT tick counts do not reconcile.");

        if (final != Dot.Sum)
            throw new InvalidOperationException("Per-sample and per-tick DoT damage totals do not reconcile.");

        if (TotalElemental.Sum != Direct.Sum + Dot.Sum)
            throw new InvalidOperationException("Total elemental damage conservation failed.");

        if (final < DamagingTicks)
            throw new InvalidOperationException("Final DoT damage is below the damaging tick count.");

        if (DamagingTicks == 0 && final != 0M)
            throw new InvalidOperationException("Elemental DoT damage recorded without damaging ticks.");

        if (FinalDot.Count > 0)
        {
            if (ZeroTicks > 0 && FinalDot.Minimum != 0M)
                throw new InvalidOperationException("Zero-damage tick observations do not reconcile.");

            if (ZeroTicks == 0 && FinalDot.Minimum < 1M)
                throw new InvalidOperationException("Damaging tick has invalid resolved damage.");

            if (ZeroTicks == Ticks && FinalDot.Maximum != 0M)
                throw new InvalidOperationException("Positive damage recorded in an entirely zero-damage tick population.");
        }

        if (Math.Abs(mitigated - (raw - prevented + amplified)) > ValidationTolerance)
            throw new InvalidOperationException("Elemental DoT mitigation conservation failed.");

        if (Math.Abs(final - (mitigated + rounding)) > ValidationTolerance)
            throw new InvalidOperationException("Elemental DoT rounding conservation failed.");
    }

    private void ValidateHealthAccounting()
    {
        if (DotHealthAccountedTicks < 0 ||
            DotHealthAccountedTicks > Ticks ||
            DotHealthAccountedDamage < 0 ||
            DotHealthAccountedDamage > FinalDot.Sum ||
            DotHealthRemoved < 0 ||
            DotOverkill < 0)
        {
            throw new InvalidOperationException("Invalid elemental DoT health accounting.");
        }

        if ((decimal)DotHealthRemoved + DotOverkill != DotHealthAccountedDamage)
            throw new InvalidOperationException("Elemental DoT health conservation failed.");

        if (ActualDotDamage.Count != DotHealthAccountedTicks ||
            OverkillDotDamage.Count != DotHealthAccountedTicks)
        {
            throw new InvalidOperationException("Elemental DoT health measurement counts do not reconcile.");
        }

        if (ActualDotDamage.Sum != DotHealthRemoved ||
            OverkillDotDamage.Sum != DotOverkill)
        {
            throw new InvalidOperationException("Elemental DoT health measurement totals do not reconcile.");
        }

        if (ActualDotDamage is { Count: > 0, Minimum: < 0M } ||
            OverkillDotDamage is { Count: > 0, Minimum: < 0M })
        {
            throw new InvalidOperationException("Negative elemental DoT health measurements.");
        }

        ValidateIntegralMetric(ActualDotDamage, "Actual DoT HP removal");
        ValidateIntegralMetric(OverkillDotDamage, "DoT overkill");

        if (DotHealthRemoved > HpRemoved.Sum)
            throw new InvalidOperationException("Actual DoT damage exceeds total observed HP removal.");

        if (DotHealthAccountedTicks == Ticks && DotHealthAccountedDamage != FinalDot.Sum)
            throw new InvalidOperationException("Complete elemental DoT health accounting failed.");

        if (DotHealthAccountedTicks == 0 &&
            (DotHealthAccountedDamage != 0 ||
             DotHealthRemoved != 0 ||
             DotOverkill != 0))
        {
            throw new InvalidOperationException("Elemental DoT health damage recorded without accounted ticks.");
        }
    }

    public void ValidateCompleteHealthAccounting()
    {
        ValidateHealthAccounting();

        if (!HasCompleteHealthAccounting)
            throw new InvalidOperationException("Elemental DoT health accounting is incomplete.");
    }

    private void ValidateTurnDistribution()
    {
        if (DamageByTurn.Values.Sum(metric => (long)metric.Count) != Ticks ||
            DamageByTurn.Values.Sum(metric => metric.Sum) != FinalDot.Sum)
        {
            throw new InvalidOperationException("DoT tick-position distribution does not reconcile.");
        }

        if (Ticks == 0)
        {
            if (DamageByTurn.Count != 0)
                throw new InvalidOperationException("DoT tick-position observations recorded without processed ticks.");

            return;
        }

        var previousCount = DotApplications;
        var expectedTurn = 1;

        foreach (var (turn, metric) in DamageByTurn.OrderBy(pair => pair.Key))
        {
            if (turn != expectedTurn ||
                metric.Count <= 0 ||
                metric.Count > previousCount ||
                metric.Minimum < 0M)
            {
                throw new InvalidOperationException("Invalid elemental DoT tick-position distribution.");
            }

            ValidateIntegralMetric(metric, $"DoT tick position {turn}");

            previousCount = metric.Count;
            expectedTurn++;
        }

        if (TickCount.Maximum != DamageByTurn.Keys.Max())
            throw new InvalidOperationException("Maximum tick count does not reconcile with tick positions.");

        if (TickCount.Minimum > 0M && DamageByTurn[1].Count != Samples)
            throw new InvalidOperationException("Opening tick-position observations do not reconcile.");
    }

    private static void ValidateIntegralMetric(DiagnosticMetric metric, string name)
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

    #region Helpers

    private static decimal Ratio(decimal numerator, decimal denominator)
        => denominator == 0M ? 0M : numerator / denominator;

    #endregion
}