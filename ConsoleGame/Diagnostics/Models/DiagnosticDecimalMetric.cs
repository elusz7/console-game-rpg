namespace ConsoleGame.Diagnostics.Models;

public sealed class DiagnosticDecimalMetric
{
    private decimal _min = decimal.MaxValue;
    private decimal _max = decimal.MinValue;
    private decimal _sum;

    public int Count { get; private set; }

    public decimal Sum => _sum;
    public decimal Mean => Count == 0 ? 0M : _sum / Count;
    public decimal Minimum => Count == 0 ? 0M : _min;
    public decimal Maximum => Count == 0 ? 0M : _max;

    public bool HasSamples => Count > 0;

    public decimal Range => Count == 0 ? 0M : Maximum - Minimum;

    public void Add(decimal value)
    {
        var sum = checked(_sum + value);
        var count = checked(Count + 1);

        _min = Math.Min(_min, value);
        _max = Math.Max(_max, value);

        _sum = sum;
        Count = count;
    }

    public void AddRange(IEnumerable<decimal> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        foreach (var value in values)
            Add(value);
    }

    public void Merge(DiagnosticDecimalMetric other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge a diagnostic metric into itself.", nameof(other));

        if (other.Count == 0)
            return;

        var count = checked(Count + other.Count);
        var sum = checked(_sum + other.Sum);

        _min = Math.Min(_min, other.Minimum);
        _max = Math.Max(_max, other.Maximum);

        _sum = sum;
        Count = count;
    }

    public string Format(string format = "F1")
    {
        return Count == 0 ? "-" : $"{Minimum.ToString(format)}/{Mean.ToString(format)}/{Maximum.ToString(format)}";
    }

    public override string ToString() => Format();
}