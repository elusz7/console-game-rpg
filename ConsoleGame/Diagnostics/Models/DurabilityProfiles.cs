using ConsoleGameEntities.Models.Items;

namespace ConsoleGame.Diagnostics.Models;

public enum DurabilityProfile { Fixed, Conservative, Moderate, Aggressive, Differentiated }
public enum DurabilityRepairPolicy { Early, Moderate, Current, Emergency, Percent20, None }

public static class DurabilityProfiles
{
    public static int Capacity(Item item, DurabilityProfile profile)
    {
        if (item is not (Weapon or Armor) || item.RequiredLevel < 1)
            throw new ArgumentException("Expected leveled equipment.", nameof(item));
        var growth = profile switch
        {
            DurabilityProfile.Fixed => 0,
            DurabilityProfile.Conservative => 1,
            DurabilityProfile.Moderate => 2,
            DurabilityProfile.Aggressive => 3,
            DurabilityProfile.Differentiated => item is Weapon ? 2 : 1,
            _ => throw new ArgumentOutOfRangeException(nameof(profile))
        };
        return checked(Item.MAX_DURABILITY + growth * (item.RequiredLevel - 1));
    }

    public static int Threshold(DurabilityRepairPolicy policy, int capacity) => policy switch
    {
        DurabilityRepairPolicy.Early => 25,
        DurabilityRepairPolicy.Moderate => 15,
        DurabilityRepairPolicy.Current => 10,
        DurabilityRepairPolicy.Emergency => 5,
        DurabilityRepairPolicy.Percent20 => Math.Max(1, capacity / 5),
        DurabilityRepairPolicy.None => 0,
        _ => throw new ArgumentOutOfRangeException(nameof(policy))
    };
}
