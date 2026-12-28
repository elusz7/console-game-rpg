using ConsoleGameEntities.Models.Entities;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Helpers;

public sealed record MonsterScalingProfile(decimal BaseDamage, int MaxHealth)
{
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(BaseDamage);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxHealth);
    }
}