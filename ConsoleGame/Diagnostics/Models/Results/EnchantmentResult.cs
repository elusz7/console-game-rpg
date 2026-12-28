namespace ConsoleGame.Diagnostics.Models.Results;

public readonly record struct EnchantmentResult(
    bool Succeeded,
    decimal GoldSpent,
    int PreviousLevel,
    int CurrentLevel,
    int PreviousPower,
    int CurrentPower)
{
    public int LevelsGained => CurrentLevel - PreviousLevel;
    public int PowerGained => CurrentPower - PreviousPower;

    public void Validate()
    {
        if (GoldSpent < 0)
            throw new InvalidOperationException("Invalid enchantment expenditure.");

        if (Succeeded)
        {
            if (LevelsGained != 1 || PowerGained <= 0)
                throw new InvalidOperationException("Successful enchantment did not improve equipment.");
        }
        else
        {
            if (LevelsGained != 0 || PowerGained != 0)
                throw new InvalidOperationException("Failed enchantment modified equipment progression.");
        }
    }
}