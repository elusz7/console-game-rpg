using ConsoleGame.Diagnostics.Models.Results;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Merchant;

public sealed class MerchantRestockStats
{
    public int Attempts, Replaced, SameNeed, SameName;
    public int DuplicateName, Top, Older, Newer, EqualTier, OutOfRange;

    public readonly Metric Tier = new(), Price = new(), Delta = new();

    public void Add(MerchantRestockResult result, MerchantNeed need, int level, int highestTier)
    {
        Attempts++;

        if (result.Replacement is not { } replacement)
            return;

        Replaced++;

        var matches = need.Matches(replacement);

        if (matches) SameNeed++;
        if (result.SameName) SameName++;
        if (result.DuplicateName) DuplicateName++;

        if (matches && replacement.RequiredLevel == highestTier)
            Top++;

        if (result.TierDelta < 0) Older++;
        else if (result.TierDelta > 0) Newer++;
        else EqualTier++;

        if (replacement.RequiredLevel > level || replacement.RequiredLevel < 1)
            OutOfRange++;

        Tier.Add(replacement.RequiredLevel);
        Price.Add(replacement.GetBuyPrice());
        Delta.Add(result.TierDelta);
    }

    public void Validate(int maximumAttempts)
    {
        if (Attempts < 0 || Attempts > maximumAttempts ||
            Replaced < 0 || Replaced > Attempts)
            throw new InvalidOperationException("Invalid merchant restock attempts.");

        int[] conditional = [SameNeed, SameName, DuplicateName, Top, Older, Newer, EqualTier, OutOfRange];

        if (conditional.Any(n => n < 0 || n > Replaced))
            throw new InvalidOperationException("Invalid conditional merchant restock counters.");

        if ((long)Older + Newer + EqualTier != Replaced)
            throw new InvalidOperationException("Merchant restock tier outcomes do not reconcile.");

        if (Top > SameNeed)
            throw new InvalidOperationException("Top-tier replacements exceed matching replacements.");

        if (Tier.Count != Replaced || Price.Count != Replaced || Delta.Count != Replaced)
            throw new InvalidOperationException("Merchant replacement observations do not reconcile.");

        if (Price.Count > 0 && Price.Minimum < 0)
            throw new InvalidOperationException("Negative merchant replacement price.");
    }
}