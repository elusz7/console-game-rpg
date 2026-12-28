using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models.Results;

public sealed class RuneProgressionResult
{
    public Rune? CraftedRune { get; private set; }

    public int IngredientsConsumed { get; private set; }
    public int EssenceTransmutations { get; private set; }

    public readonly Dictionary<RarityLevel, int> FusedRunesByRarity = new();

    public int RunesCrafted => CraftedRune == null ? 0 : 1;
    public int RunesFused => FusedRunesByRarity.Values.Sum();

    public bool AssistedByTransmutation => EssenceTransmutations > 0;

    public void RecordTransmutation()
    {
        EssenceTransmutations++;
    }

    public void RecordCraft(Rune rune, int ingredientsConsumed)
    {
        ArgumentNullException.ThrowIfNull(rune);
        ArgumentOutOfRangeException.ThrowIfNegative(ingredientsConsumed);

        if (CraftedRune != null)
            throw new InvalidOperationException("Multiple crafts recorded in a single progression operation.");

        CraftedRune = rune;
        IngredientsConsumed = ingredientsConsumed;
    }

    public void RecordFusion(RarityLevel resultingRarity)
    {
        FusedRunesByRarity[resultingRarity] = checked(FusedRunesByRarity.GetValueOrDefault(resultingRarity) + 1);
    }

    public void Validate()
    {
        if (IngredientsConsumed < 0 || EssenceTransmutations < 0)
            throw new InvalidOperationException("Invalid rune progression quantities.");

        if (CraftedRune == null && (IngredientsConsumed > 0 || EssenceTransmutations > 0))
            throw new InvalidOperationException("Crafting expenditure recorded without a crafted rune.");

        if (FusedRunesByRarity.Any(x => !Enum.IsDefined(x.Key) || x.Value <= 0))
            throw new InvalidOperationException("Invalid rune fusion observations.");
    }
}