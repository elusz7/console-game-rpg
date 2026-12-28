namespace ConsoleGameEntities.Exceptions.Items;

public class ItemDurabilityException : ItemException
{
    public ItemDurabilityException() : base()
    {
    }

    public ItemDurabilityException(string message) : base(message)
    {
    }
}