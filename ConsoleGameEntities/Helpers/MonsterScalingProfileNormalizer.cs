namespace ConsoleGameEntities.Helpers;

public static class MonsterScalingProfileNormalizer
{
    public static MonsterScalingProfile Normalize(MonsterScalingProfile individual, MonsterScalingProfile shared, decimal archetypeWeight)
    {
        ArgumentNullException.ThrowIfNull(individual);
        ArgumentNullException.ThrowIfNull(shared);

        individual.Validate();
        shared.Validate();

        if (archetypeWeight is < 0M or > 1M)
            throw new ArgumentOutOfRangeException(nameof(archetypeWeight));

        switch (archetypeWeight)
        {
            case 0M:
                return shared;
            case 1M:
                return individual;
        }

        var baseDamage = BlendCombatStat(individual.BaseDamage, shared.BaseDamage, archetypeWeight);
        var maxHealth = BlendIntegerStat(individual.MaxHealth, shared.MaxHealth, archetypeWeight);

        var profile = new MonsterScalingProfile(baseDamage, maxHealth);

        profile.Validate();

        return profile;
    }

    private static decimal BlendCombatStat(decimal individual, decimal shared, decimal archetypeWeight)
    {
        var blended = shared + (individual - shared) * archetypeWeight;

        return Math.Max(1M, blended);
    }

    private static int BlendIntegerStat(int individual, int shared, decimal archetypeWeight)
    {
        var blended = BlendCombatStat(individual, shared, archetypeWeight);

        return (int)Math.Round(blended, MidpointRounding.AwayFromZero);
    }
}