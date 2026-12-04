namespace ConsoleGameEntities.Exceptions.Inventory;

public class ConsumableCapacityException : InventoryException
{
    public ConsumableCapacityException() : base()
    {
    }

    public ConsumableCapacityException(string message) : base(message)
    {
    }
}