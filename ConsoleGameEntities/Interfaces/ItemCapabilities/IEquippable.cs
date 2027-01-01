using ConsoleGameEntities.Models.Runes;

namespace ConsoleGameEntities.Interfaces.ItemCapabilities;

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