namespace ConsoleGameEntities.Exceptions.Inventory;

public class OverweightException : InventoryException
{
    public OverweightException() : base()
    {
    }

    public OverweightException(string message) : base(message)
    {
    }
}