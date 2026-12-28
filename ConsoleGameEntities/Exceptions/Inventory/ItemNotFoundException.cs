namespace ConsoleGameEntities.Exceptions.Inventory;

public class ItemNotFoundException : InventoryException
{
    public ItemNotFoundException() : base()
    {
    }

    public ItemNotFoundException(string message) : base(message)
    {
    }
}