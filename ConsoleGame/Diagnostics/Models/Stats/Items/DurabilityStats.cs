using Metric = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats;

public readonly record struct MaintenanceResult(int Capacity, int Demand, int Ending, int Breaks, int Charges, long RawRepair, long Restored, long Waste, decimal RepairCost, decimal ReplacementCost, decimal Salvage, int FirstBreak, int CriticalSteps)
{
    public decimal NetCost => RepairCost + ReplacementCost - Salvage;
    public void Validate(int? chargeLimit)
    {
        if (Capacity <= 0 || Demand < 0 || Ending <= 0 || Ending > Capacity || Breaks < 0 || Charges < 0 || CriticalSteps < 0 || CriticalSteps > Demand || (chargeLimit.HasValue && Charges > chargeLimit.Value))
            throw new InvalidOperationException("Invalid maintenance state.");
        if (RawRepair < 0 || Restored < 0 || Waste < 0 || RawRepair != Restored + Waste || (long)Capacity * (Breaks + 1L) + Restored - Demand != Ending)
            throw new InvalidOperationException("Durability conservation failed.");
        if (RepairCost < 0 || ReplacementCost < 0 || Salvage < 0 || (Breaks == 0 && (ReplacementCost != 0 || Salvage != 0 || FirstBreak != 0)) || (Breaks > 0 && (FirstBreak < 1 || FirstBreak > Demand)))
            throw new InvalidOperationException("Invalid maintenance expenditure or break state.");
    }
}

public sealed class MaintenanceStats
{
    public int Samples, WithBreak;
    public readonly Metric Capacity = new(), Demand = new(), Ending = new(), Breaks = new(), Charges = new(), RawRepair = new(), Restored = new(), Waste = new(), RepairCost = new(), ReplacementCost = new(), Salvage = new(), NetCost = new(), FirstBreak = new(), CriticalSteps = new(), ItemLevel = new();
    public void Add(MaintenanceResult r, int itemLevel, int? chargeLimit)
    {
        r.Validate(chargeLimit);
        Samples++;
        Capacity.Add(r.Capacity); Demand.Add(r.Demand); Ending.Add(r.Ending); Breaks.Add(r.Breaks); Charges.Add(r.Charges);
        RawRepair.Add(r.RawRepair); Restored.Add(r.Restored); Waste.Add(r.Waste); RepairCost.Add(r.RepairCost); ReplacementCost.Add(r.ReplacementCost); Salvage.Add(r.Salvage); NetCost.Add(r.NetCost); CriticalSteps.Add(r.CriticalSteps); ItemLevel.Add(itemLevel);
        if (r.Breaks > 0) { WithBreak++; FirstBreak.Add(r.FirstBreak); }
    }
    public void Validate(int expected)
    {
        Metric[] metrics = [Capacity, Demand, Ending, Breaks, Charges, RawRepair, Restored, Waste, RepairCost, ReplacementCost, Salvage, NetCost, CriticalSteps, ItemLevel];
        if (Samples != expected || metrics.Any(m => m.Count != Samples) || WithBreak < 0 || WithBreak > Samples || FirstBreak.Count != WithBreak || RawRepair.Sum != Restored.Sum + Waste.Sum)
            throw new InvalidOperationException("Maintenance statistics do not reconcile.");
    }
}

public sealed class DurabilityWearStats
{
    public int Samples, Dodged, Broken, Unequipped;
    public readonly Metric Wear = new(), ResolvedDamage = new();
    public void Add(bool dodged, int wear, bool broken, bool unequipped, long damage)
    {
        if (wear is < 0 or > 1 || damage < 0 || (broken && !unequipped)) throw new InvalidOperationException("Unexpected combat wear.");
        Samples++; if (dodged) Dodged++; if (broken) Broken++; if (unequipped) Unequipped++;
        Wear.Add(wear); ResolvedDamage.Add(damage);
    }
    public void Validate(int expected)
    {
        if (Samples != expected || Wear.Count != Samples || ResolvedDamage.Count != Samples || Dodged > Samples || Broken > Samples || Unequipped != Broken)
            throw new InvalidOperationException("Wear statistics do not reconcile.");
    }
}

public sealed class LifecycleStats
{
    public int Samples, Success, PaidFailure, FreeFailure;
    public readonly Metric Cost = new(), LevelDelta = new(), PowerDelta = new(), DefenseDelta = new(), ResistanceDelta = new(), DurabilityDelta = new(), ValueDelta = new(), HealthLoss = new();
    public void Add(bool success, decimal cost, int level, int power, int defense, int resistance, int durability, decimal value, int healthLoss = 0)
    {
        if (cost < 0 || healthLoss < 0) throw new InvalidOperationException("Invalid lifecycle result.");
        Samples++; if (success) Success++; else if (cost > 0) PaidFailure++; else FreeFailure++;
        Cost.Add(cost); LevelDelta.Add(level); PowerDelta.Add(power); DefenseDelta.Add(defense); ResistanceDelta.Add(resistance); DurabilityDelta.Add(durability); ValueDelta.Add(value); HealthLoss.Add(healthLoss);
    }
    public void Validate(int expected)
    {
        Metric[] metrics = [Cost, LevelDelta, PowerDelta, DefenseDelta, ResistanceDelta, DurabilityDelta, ValueDelta, HealthLoss];
        if (Samples != expected || Success + PaidFailure + FreeFailure != Samples || metrics.Any(m => m.Count != Samples)) throw new InvalidOperationException("Lifecycle statistics do not reconcile.");
    }
}
