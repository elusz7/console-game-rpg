using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.Runes;

namespace ConsoleGameEntities.Models.Entities.Inventories;

public class InventoryRune
{
    public int InventoryId { get; set; }
    public virtual Inventory Inventory { get; set; } = null!;

    public int RuneId { get; set; }
    public virtual Rune Rune { get; set; } = null!;

    public int Tier { get; set; }
    public int Quantity { get; set; }
    
    public virtual List<EquippedRune> EquippedRunes { get; set; } = [];

    public void AddEquippedRune(EquippedRune rune)
    {
        ValidateEquippedRune(rune);
        EquippedRunes.Add(rune);
    }
    
    public void RemoveEquippedRune(EquippedRune rune)
    {
        if (!EquippedRunes.Remove(rune))
            throw new RuneNotFoundException("The equipped rune does not exist in this inventory!");

        Quantity--;
    }
    
    public int GetNumberOfUnequippedCopies()
    {
        return Quantity - EquippedRunes.Count;
    }
    
    public void ValidateEquippedRune(EquippedRune rune)
    {
        ArgumentNullException.ThrowIfNull(rune);

        if (!ReferenceEquals(rune.InventoryRune, this))
            throw new InventoryException(
                "This rune belongs to a different inventory rune!");

        if (EquippedRunes.Contains(rune))
            throw new EquippedRuneException(
                "This rune is already equipped!");

        if (GetNumberOfUnequippedCopies() < 1)
            throw new InventoryException(
                "You don't have enough copies of this rune to equip it!");
    }
}