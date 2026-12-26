namespace ConsoleGameEntities.Helpers;

public static class ArmorContributionCalculator
{
    private const decimal AdditionalArmorContribution = 0.25M;

    public static decimal CalculateArmorContribution(IEnumerable<int> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var stats = values.ToList();

        if (stats.Count == 0)
            return 0M;

        var highest = stats.Max();
        var remaining = stats.Sum(v => (decimal)v) - highest;

        return highest + remaining * AdditionalArmorContribution;
    }
}