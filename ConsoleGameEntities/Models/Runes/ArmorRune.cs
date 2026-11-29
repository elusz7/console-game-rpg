using System.ComponentModel.DataAnnotations.Schema;

namespace ConsoleGameEntities.Models.Runes;

public class ArmorRune : Rune
{
    [NotMapped]
    public virtual EquippedRune? EquippedRune { get; set; }
    
    public override int Use(int tier)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tier);
        ArgumentOutOfRangeException.ThrowIfNegative(Power);

        return checked(Power + tier);
    }
}