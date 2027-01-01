using ConsoleGameEntities.Models.PlayableCharacters;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Helpers;

public sealed record MonsterScalingProfile(decimal BaseDamage, int MaxHealth)
{
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(BaseDamage);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxHealth);
    }
}