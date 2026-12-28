namespace ConsoleGameEntities.Models.Combat.Messages;

public static class InventoryActionMessages
{
    public static string PlayerLootsItem(string itemName, string monsterName)
        => $"You found {itemName} on {monsterName}!";
}