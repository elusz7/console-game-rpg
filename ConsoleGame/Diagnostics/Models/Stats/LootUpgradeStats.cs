namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class LootUpgradeStats
{
    public int Samples, WithEquipment, LootAvailable;
    public int HigherTier, BetterScore, Replacement;
    public int HigherTierAndBetterScore;

    public int Opportunity => BetterScore + Replacement;

    public void Add(bool hasEquipment, bool lootAvailable, bool higherTier, bool betterScore)
    {
        if ((higherTier || betterScore) && (!hasEquipment || !lootAvailable))
            throw new InvalidOperationException("Invalid loot upgrade observation.");

        Samples++;

        if (hasEquipment) WithEquipment++;
        if (lootAvailable) LootAvailable++;

        if (higherTier) HigherTier++;
        if (betterScore) BetterScore++;
        if (higherTier && betterScore) HigherTierAndBetterScore++;

        if (!hasEquipment && lootAvailable)
            Replacement++;
    }

    public void Validate(int expectedSamples)
    {
        if (Samples != expectedSamples)
            throw new InvalidOperationException("Loot upgrade samples do not reconcile.");

        if (WithEquipment < 0 || WithEquipment > Samples ||
            LootAvailable < 0 || LootAvailable > Samples)
            throw new InvalidOperationException("Invalid equipment availability observations.");

        if (HigherTier < 0 || HigherTier > WithEquipment ||
            BetterScore < 0 || BetterScore > WithEquipment)
            throw new InvalidOperationException("Invalid equipment upgrade observations.");

        if (HigherTier > LootAvailable || BetterScore > LootAvailable)
            throw new InvalidOperationException("Upgrade observations exceed available loot.");

        if (Replacement < 0 || Replacement > Samples - WithEquipment)
            throw new InvalidOperationException("Invalid empty-slot replacement observations.");

        if (HigherTierAndBetterScore < 0 ||
            HigherTierAndBetterScore > Math.Min(HigherTier, BetterScore))
            throw new InvalidOperationException("Invalid combined upgrade observations.");

        if (Opportunity > LootAvailable)
            throw new InvalidOperationException("Equipment opportunities exceed available loot.");
    }
}