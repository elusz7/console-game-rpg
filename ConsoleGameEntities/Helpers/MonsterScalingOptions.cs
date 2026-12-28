namespace ConsoleGameEntities.Helpers;

public sealed record MonsterScalingOptions(decimal ArchetypeWeight = 0.50M)
{
    public void Validate()
    {
        if (ArchetypeWeight is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(ArchetypeWeight), "Archetype weight must be between 0 and 1.");
    }
}