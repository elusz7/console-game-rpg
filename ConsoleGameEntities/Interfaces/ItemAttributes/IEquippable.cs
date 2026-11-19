using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Interfaces.ItemAttributes;

public interface IEquippable
{
    void Equip();
    void Unequip();
    bool IsEquipped();

    bool RuneEquipped() => EquippedRune is not null;
    void EquipRune(EquippedRune rune);
    EquippedRune? RemoveRune();
    EquippedRune ReplaceRune(EquippedRune rune);
    
    EquippedRune? EquippedRune { get; }
    int GetEquippedRuneElementalPower();
}