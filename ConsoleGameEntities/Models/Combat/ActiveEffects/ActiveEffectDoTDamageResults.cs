namespace ConsoleGameEntities.Models.Combat.ActiveEffects;

public record ActiveEffectDoTDamageResults(
    List<DoTEffectResult> EffectResults,
    List<ActiveEffect> ProcessedEffects,
    List<ActiveEffect> ExpiredEffects)
{
    public int TickCount => EffectResults.Count;

    public int DamagingTicks => EffectResults.Count(result => result.FinalDamage > 0);

    public int ZeroDamageTicks => EffectResults.Count(result => result.FinalDamage == 0);

    public decimal TotalInitialDamage => EffectResults.Sum(result => result.InitialDamage);

    public decimal TotalMitigatedDamage => EffectResults.Sum(result => result.MitigatedDamage);

    public long TotalFinalDamage => EffectResults.Sum(result => (long)result.FinalDamage);

    public decimal TotalDamagePrevented => EffectResults.Sum(result => result.DamagePrevented);

    public decimal TotalDamageAmplified => EffectResults.Sum(result => result.DamageAmplified);

    public decimal TotalRoundingAdjustment => EffectResults.Sum(result => result.RoundingAdjustment);

    public long TotalActualHealthRemoved => EffectResults.Sum(result => (long)result.ActualHealthRemoved);

    public long TotalOverkill => EffectResults.Sum(result => (long)result.Overkill);

    public bool HasCompleteHealthAccounting => EffectResults.All(result => result.HasHealthAccounting);

    public bool TargetDied => EffectResults.Any(result => result.TargetDied);

    public DoTEffectResult? LethalTick => EffectResults.FirstOrDefault(result => result.TargetDied);
}