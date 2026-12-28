namespace ConsoleGame.Diagnostics.Models;

public static class DiagnosticStatisticsHelper
{
    #region Collection Helpers

    public static TValue Get<TKey, TValue>(Dictionary<TKey, TValue> rows, TKey key)
        where TKey : notnull where TValue : new()
    {
        ArgumentNullException.ThrowIfNull(rows);

        if (!rows.TryGetValue(key, out var row))
            rows[key] = row = new TValue();

        return row;
    }

    public static void AddMax(DiagnosticMetric metric, IEnumerable<decimal> values)
    {
        ArgumentNullException.ThrowIfNull(metric);
        ArgumentNullException.ThrowIfNull(values);

        var maximum = values.Select(v => (decimal?)v).Max();

        if (maximum.HasValue)
            metric.Add(maximum.Value);
    }

    #endregion

    #region Distribution Counters

    public static void Increment<TKey>(Dictionary<TKey, int> values, TKey key, int amount = 1)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(values);

        values[key] = checked(values.GetValueOrDefault(key) + amount);
    }

    public static void Increment<TKey>(Dictionary<TKey, long> values, TKey key, long amount = 1)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(values);

        values[key] = checked(values.GetValueOrDefault(key) + amount);
    }

    public static void Increment<TKey>(Dictionary<TKey, decimal> values, TKey key, decimal amount = 1M)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(values);

        values[key] = checked(values.GetValueOrDefault(key) + amount);
    }

    public static void MergeCounts<TKey>(Dictionary<TKey, int> destination, Dictionary<TKey, int> source)
        where TKey : notnull
    {
        ValidateMerge(destination, source);

        foreach (var (key, count) in source)
            Increment(destination, key, count);
    }

    public static void MergeCounts<TKey>(Dictionary<TKey, long> destination, Dictionary<TKey, long> source)
        where TKey : notnull
    {
        ValidateMerge(destination, source);

        foreach (var (key, count) in source)
            Increment(destination, key, count);
    }

    public static void MergeCounts<TKey>(Dictionary<TKey, decimal> destination, Dictionary<TKey, decimal> source)
        where TKey : notnull
    {
        ValidateMerge(destination, source);

        foreach (var (key, count) in source)
            Increment(destination, key, count);
    }

    private static void ValidateMerge<TKey, TValue>(Dictionary<TKey, TValue> destination, Dictionary<TKey, TValue> source)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(source);

        if (ReferenceEquals(destination, source))
            throw new ArgumentException("Cannot merge a distribution into itself.", nameof(source));
    }

    #endregion

    #region Numerical Calculations

    public static decimal Average(decimal total, decimal count)
    {
        return SafeRatio(total, count);
    }

    public static decimal SafeRatio(decimal numerator, decimal denominator)
    {
        return denominator == 0M ? 0M : numerator / denominator;
    }

    public static decimal PercentageValue(decimal numerator, decimal denominator)
    {
        return 100M * SafeRatio(numerator, denominator);
    }

    #endregion

    #region Metric Formatting

    public static string Mean(DiagnosticMetric metric, string format = "F2")
    {
        ArgumentNullException.ThrowIfNull(metric);

        return metric.Count == 0 ? "-" : metric.Mean.ToString(format);
    }

    public static string Mean(DiagnosticDecimalMetric metric, string format = "F1")
    {
        ArgumentNullException.ThrowIfNull(metric);

        return metric.Count == 0 ? "-" : metric.Mean.ToString(format);
    }

    public static string Ratio(decimal numerator, decimal denominator, string format = "F2")
    {
        return denominator == 0M ? "-" : (numerator / denominator).ToString(format);
    }

    public static string Pct(long numerator, long denominator, string format = "F2")
    {
        return Pct((decimal)numerator, denominator, format);
    }

    public static string Pct(decimal numerator, decimal denominator, string format = "F2")
    {
        return denominator == 0M ? "-" : PercentageValue(numerator, denominator).ToString(format);
    }

    public static string PctWithCount(long numerator, long denominator, string format = "F2")
    {
        return denominator == 0
            ? "-"
            : $"{Pct(numerator, denominator, format)}% ({numerator:N0}/{denominator:N0})";
    }

    public static string Percentage(decimal ratio, string format = "F1")
    {
        return $"{(100M * ratio).ToString(format)}%";
    }

    #endregion

    #region Distribution Formatting

    public static string Format<TKey>(Dictionary<TKey, int> values)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(values);

        return values.Count == 0
            ? "-"
            : string.Join(", ", values.OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}"));
    }

    public static string FormatDistribution<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> values,
        string decimalFormat = "N2")
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(values);

        if (values.Count == 0)
            return "-";

        return string.Join(", ", values
            .OrderBy(x => x.Key.ToString(), StringComparer.Ordinal)
            .Select(x => $"{x.Key}={FormatDistributionValue(x.Value, decimalFormat)}"));
    }

    private static string FormatDistributionValue<T>(T value, string decimalFormat)
    {
        return value switch
        {
            decimal number => number.ToString(decimalFormat),
            long number => number.ToString("N0"),
            int number => number.ToString("N0"),
            null => "-",
            _ => value.ToString() ?? "-"
        };
    }

    #endregion

    #region Percentiles

    public static int Percentile(IReadOnlyList<int> sorted, decimal fraction)
    {
        ArgumentNullException.ThrowIfNull(sorted);

        if (fraction is <= 0M or > 1M)
            throw new ArgumentOutOfRangeException(nameof(fraction));

        if (sorted.Count == 0)
            throw new ArgumentException("Cannot calculate a percentile without observations.", nameof(sorted));

        var index = checked((int)Math.Ceiling(fraction * sorted.Count) - 1);

        return sorted[index];
    }

    public static T Percentile<T>(SortedDictionary<T, int> histogram, decimal fraction)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(histogram);

        if (fraction is <= 0M or > 1M)
            throw new ArgumentOutOfRangeException(nameof(fraction));

        if (histogram.Count == 0)
            throw new ArgumentException("Cannot calculate a percentile from an empty histogram.", nameof(histogram));

        if (histogram.Values.Any(count => count <= 0))
            throw new InvalidOperationException("Histogram contains invalid observation counts.");

        var total = histogram.Values.Sum(count => (long)count);
        var target = Math.Ceiling(total * fraction);

        long cumulative = 0;

        foreach (var (value, count) in histogram)
        {
            cumulative = checked(cumulative + count);

            if (cumulative >= target)
                return value;
        }

        throw new InvalidOperationException("Invalid histogram.");
    }

    #endregion
}