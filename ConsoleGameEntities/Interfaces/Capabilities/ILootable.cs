namespace ConsoleGameEntities.Interfaces.Capabilities;

public interface ILootable
{
    bool TreasureLooted { get; set; }
    bool IngredientsLooted { get; set; }
}