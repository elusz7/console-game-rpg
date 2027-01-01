namespace ConsoleGameEntities.Models.Enums;

public partial class ModelEnums
{
    public enum ItemType
    {
        Weapon = 0,
        Armor = 1,
        Valuable = 2,
        Consumable = 3
    }
    
    public enum ArmorType
    {
        Head = 0,
        Chest = 1,
        Arms = 2,
        Legs = 3
    }
    
    public enum ConsumableType
    {
        Health = 0,
        Durability = 1,
        Resource = 2
    }
}