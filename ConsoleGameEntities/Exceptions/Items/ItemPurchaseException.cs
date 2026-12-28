namespace ConsoleGameEntities.Exceptions.Items;

public class ItemPurchaseException : ItemException
{
    public ItemPurchaseException() : base()
    {
    }

    public ItemPurchaseException(string message) : base(message)
    {
    }
}