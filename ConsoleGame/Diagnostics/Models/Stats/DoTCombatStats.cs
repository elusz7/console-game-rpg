using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class DoTCombatStats
{
    private const decimal ValidationTolerance = 0.000001M;

    public long Ticks;
    public long DamagingTicks;
    public long ZeroDamageTicks;
    public long LethalTicks;
    public long BossPhaseTransitions;

    public decimal RawDamage;
    public decimal MitigatedDamage;
    public long FinalDamage;

    public decimal DamagePrevented;
    public decimal DamageAmplified;
    public decimal RoundingAdjustment;

    public long ActualHealthRemoved;
    public long Overkill;
    public long HealthAccountedDamage;
    public long HealthAccountedTicks;

    public readonly Dictionary<ElementType, long> TicksByElement = new();
    public readonly Dictionary<ElementType, decimal> DamageByElement = new();
    public readonly Dictionary<ElementType, long> KillsByElement = new();

    public long UnaccountedTicks => Ticks - HealthAccountedTicks;

    public decimal UnaccountedDamage => FinalDamage - HealthAccountedDamage;

    public decimal AverageRawDamagePerTick => Ratio(RawDamage, Ticks);

    public decimal AverageMitigatedDamagePerTick => Ratio(MitigatedDamage, Ticks);

    public decimal AverageFinalDamagePerTick => Ratio(FinalDamage, Ticks);

    public decimal AverageDamagingTickDamage => Ratio(FinalDamage, DamagingTicks);

    public decimal AverageHealthRemovedPerAccountedTick => Ratio(ActualHealthRemoved, HealthAccountedTicks);

    public decimal DamagingTickRate => Ratio(DamagingTicks, Ticks);

    public decimal ZeroDamageTickRate => Ratio(ZeroDamageTicks, Ticks);

    public decimal LethalTickRate => Ratio(LethalTicks, Ticks);

    public decimal PhaseTransitionRate => Ratio(BossPhaseTransitions, Ticks);

    public decimal PreventionRate => Ratio(DamagePrevented, RawDamage);

    public decimal AmplificationRate => Ratio(DamageAmplified, RawDamage);

    public decimal OverkillRate => Ratio(Overkill, HealthAccountedDamage);

    public decimal HealthRemovalEfficiency => Ratio(ActualHealthRemoved, HealthAccountedDamage);

    public decimal HealthAccountingCoverage => Ratio(HealthAccountedTicks, Ticks);

    public bool HasCompleteHealthAccounting =>
        HealthAccountedTicks == Ticks && HealthAccountedDamage == FinalDamage;

    private static decimal Ratio(decimal numerator, decimal denominator)
        => denominator == 0M ? 0M : numerator / denominator;
    
    public void Add(ActiveEffectDoTDamageResults results)
    {
        ArgumentNullException.ThrowIfNull(results);

        foreach (var result in results.EffectResults)
            Add(result);
    }

    public void Add(DoTEffectResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.InitialDamage < 0M || result.MitigatedDamage < 0M || result.FinalDamage < 0)
            throw new InvalidOperationException("Negative DoT damage recorded.");

        Ticks++;

        RawDamage += result.InitialDamage;
        MitigatedDamage += result.MitigatedDamage;
        FinalDamage += result.FinalDamage;

        DamagePrevented += result.DamagePrevented;
        DamageAmplified += result.DamageAmplified;
        RoundingAdjustment += result.RoundingAdjustment;

        if (result.HasHealthAccounting)
        {
            HealthAccountedTicks++;
            HealthAccountedDamage += result.FinalDamage;
            ActualHealthRemoved += result.ActualHealthRemoved;
            Overkill += result.Overkill;
        }

        if (result.FinalDamage > 0)
            DamagingTicks++;
        else
            ZeroDamageTicks++;

        Increment(TicksByElement, result.Element);
        Increment(DamageByElement, result.Element, result.FinalDamage);

        if (result.TargetDied)
        {
            LethalTicks++;
            Increment(KillsByElement, result.Element);
        }

        if (result.BossPhaseTransitioned)
            BossPhaseTransitions++;
    }

    public void Merge(DoTCombatStats other)
    {
        ArgumentNullException.ThrowIfNull(other);
        
        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge DoT combat statistics into themselves.", nameof(other));

        checked
        {
            Ticks += other.Ticks;
            DamagingTicks += other.DamagingTicks;
            ZeroDamageTicks += other.ZeroDamageTicks;
            LethalTicks += other.LethalTicks;
            BossPhaseTransitions += other.BossPhaseTransitions;

            RawDamage += other.RawDamage;
            MitigatedDamage += other.MitigatedDamage;
            FinalDamage += other.FinalDamage;

            DamagePrevented += other.DamagePrevented;
            DamageAmplified += other.DamageAmplified;
            RoundingAdjustment += other.RoundingAdjustment;

            HealthAccountedTicks += other.HealthAccountedTicks;
            HealthAccountedDamage += other.HealthAccountedDamage;
            ActualHealthRemoved += other.ActualHealthRemoved;
            Overkill += other.Overkill;
        }

        foreach (var (element, count) in other.TicksByElement)
            Increment(TicksByElement, element, count);

        foreach (var (element, damage) in other.DamageByElement)
            Increment(DamageByElement, element, damage);

        foreach (var (element, count) in other.KillsByElement)
            Increment(KillsByElement, element, count);
    }

    public void Validate()
    {
        ValidateCounters();
        ValidateDamage();
        ValidateHealthAccounting();
        ValidateElementDistribution();
    }

    private void ValidateCounters()
    {
        if (Ticks < 0 || DamagingTicks < 0 || ZeroDamageTicks < 0 ||
            LethalTicks < 0 || BossPhaseTransitions < 0)
        {
            throw new InvalidOperationException("Negative DoT counters.");
        }

        if (Ticks != DamagingTicks + ZeroDamageTicks)
            throw new InvalidOperationException("DoT tick outcomes do not reconcile.");

        if (LethalTicks + BossPhaseTransitions > DamagingTicks)
            throw new InvalidOperationException("Lethal or phase-ending DoT ticks exceed damaging ticks.");
    }

    private void ValidateDamage()
    {
        if (RawDamage < 0M || MitigatedDamage < 0M || FinalDamage < 0 ||
            DamagePrevented < 0M || DamageAmplified < 0M)
        {
            throw new InvalidOperationException("Negative DoT damage totals.");
        }

        if (Math.Abs(MitigatedDamage - (RawDamage - DamagePrevented + DamageAmplified)) > ValidationTolerance)
            throw new InvalidOperationException("DoT mitigation conservation failed.");

        if (Math.Abs(FinalDamage - (MitigatedDamage + RoundingAdjustment)) > ValidationTolerance)
            throw new InvalidOperationException("DoT rounding conservation failed.");

        if (DamagingTicks == 0 && FinalDamage != 0)
            throw new InvalidOperationException("DoT damage recorded without damaging ticks.");
        
        if (DamagePrevented > RawDamage + ValidationTolerance)
            throw new InvalidOperationException("Prevented DoT damage exceeds raw damage.");

        if (FinalDamage < DamagingTicks)
            throw new InvalidOperationException("Final DoT damage is below the number of damaging ticks.");

        if (Ticks == 0 &&
            (RawDamage != 0M || MitigatedDamage != 0M ||
             FinalDamage != 0 || DamagePrevented != 0M ||
             DamageAmplified != 0M || RoundingAdjustment != 0M))
        {
            throw new InvalidOperationException("DoT damage recorded without tick observations.");
        }
    }

    private void ValidateHealthAccounting()
    {
        if (HealthAccountedTicks < 0 || HealthAccountedTicks > Ticks ||
            HealthAccountedDamage < 0 || HealthAccountedDamage > FinalDamage ||
            ActualHealthRemoved < 0 || Overkill < 0)
        {
            throw new InvalidOperationException("Invalid DoT health accounting.");
        }

        if (ActualHealthRemoved + Overkill != HealthAccountedDamage)
            throw new InvalidOperationException("DoT health removal and overkill do not reconcile.");

        if (HealthAccountedTicks == Ticks && HealthAccountedDamage != FinalDamage)
            throw new InvalidOperationException("Complete DoT health accounting does not reconcile.");
        
        if (HealthAccountedTicks == 0 && HealthAccountedDamage != 0)
            throw new InvalidOperationException("Accounted DoT damage recorded without accounted ticks.");

        if (UnaccountedDamage < 0)
            throw new InvalidOperationException("Invalid unaccounted DoT damage.");
    }
    
    public void ValidateCompleteHealthAccounting()
    {
        Validate();

        if (!HasCompleteHealthAccounting)
            throw new InvalidOperationException("DoT health accounting is incomplete.");
    }

    private void ValidateElementDistribution()
    {
        if (TicksByElement.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value <= 0) ||
            DamageByElement.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value < 0) ||
            KillsByElement.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value <= 0))
        {
            throw new InvalidOperationException("Invalid DoT elemental observations.");
        }

        if (TicksByElement.Values.Sum() != Ticks)
            throw new InvalidOperationException("DoT elemental tick counts do not reconcile.");

        if (DamageByElement.Values.Sum() != FinalDamage)
            throw new InvalidOperationException("DoT elemental damage totals do not reconcile.");

        if (KillsByElement.Values.Sum() != LethalTicks)
            throw new InvalidOperationException("DoT elemental kill counts do not reconcile.");

        foreach (var (element, damage) in DamageByElement)
        {
            if (!TicksByElement.ContainsKey(element))
                throw new InvalidOperationException($"DoT damage recorded without ticks for {element}.");
        }

        foreach (var (element, kills) in KillsByElement)
        {
            if (kills > TicksByElement.GetValueOrDefault(element))
                throw new InvalidOperationException($"DoT kills exceed ticks for {element}.");

            if (kills > DamageByElement.GetValueOrDefault(element))
                throw new InvalidOperationException($"DoT kills exceed final damage for {element}.");
        }
    }
}