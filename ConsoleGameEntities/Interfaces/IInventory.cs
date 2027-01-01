using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.PlayableCharacters;

namespace ConsoleGameEntities.Interfaces;

public interface IInventory
{
    int Id { get; set; }
    decimal Gold { get; set; }
    decimal Capacity { get; set; }
    Player Player { get; set; }
    List<Item> Items { get; set; }

    void AddItem(Item item);
    void RemoveItem(Item item);
}