namespace ConsoleGameEntities.Models.Combat.Messages;

public static class EquipmentActionMessages
{
    public static string PlayerEquips(string itemName)
        => $"You equipped {itemName}.";

    public static string PlayerUnequips(string itemName)
        => $"You unequipped {itemName}.";

    public static string EquipmentBreaks(string itemName)
        => $"Your {itemName} broke and can't be used anymore.";

    public static string PlayerCursed(int healthLost)
        => $"You have been cursed! Your max health has been lowered by {healthLost}!";
}