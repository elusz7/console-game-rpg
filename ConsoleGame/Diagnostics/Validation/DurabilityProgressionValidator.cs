using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;

namespace ConsoleGame.Diagnostics.Validation;

public static class DurabilityProgressionValidator
{
    public static void Validate(int iterations, int level, Dictionary<string, MaintenanceStats> maintenance, Dictionary<string, DurabilityWearStats> wear, Dictionary<string, LifecycleStats> lifecycle, Dictionary<string, DiagnosticDecimalMetric> resale, Dictionary<string, DiagnosticDecimalMetric> populations, HashSet<string> expectedMaintenance, HashSet<string> expectedWear, HashSet<string> expectedLifecycle, HashSet<string> expectedResale)
    {
        if (!expectedMaintenance.SetEquals(maintenance.Keys) || !expectedWear.SetEquals(wear.Keys) || !expectedLifecycle.SetEquals(lifecycle.Keys) || !expectedResale.SetEquals(resale.Keys)) throw new InvalidOperationException($"Level {level}: missing diagnostic rows.");
        foreach (var row in maintenance.Values) row.Validate(iterations);
        foreach (var row in wear.Values) row.Validate(iterations);
        foreach (var row in lifecycle.Values) row.Validate(iterations);
        foreach (var metric in resale.Values) if (metric.Count != iterations || metric.Minimum < 0) throw new InvalidOperationException("Invalid sale observations.");
        var modes = level <= 20 ? new[] { "Campaign", "Adventure" } : new[] { "Adventure" };
        if (!populations.Keys.ToHashSet().SetEquals(modes) || populations.Values.Any(m => m.Count != iterations || m.Minimum <= 0)) throw new InvalidOperationException("Invalid population observations.");
        // All capacity profiles must face identical wear demand and select the same equipment tier.
        foreach (var group in maintenance.GroupBy(x => string.Join("/", x.Key.Split('/').Take(3))))
        {
            var first = group.First().Value;
            if (group.Any(x => x.Value.Demand.Sum != first.Demand.Sum || x.Value.ItemLevel.Sum != first.ItemLevel.Sum)) throw new InvalidOperationException("Paired maintenance populations differ.");
        }
    }
}
