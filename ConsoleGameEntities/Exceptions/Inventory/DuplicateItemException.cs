namespace ConsoleGameEntities.Exceptions.Inventory;

public class DuplicateItemException : InventoryException
{
    public DuplicateItemException() : base()
    {
    }

    public DuplicateItemException(string message) : base(message)
    {
    }
}