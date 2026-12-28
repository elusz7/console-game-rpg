namespace ConsoleGameEntities.Exceptions.Items;

public class ItemPurificationException : ItemException
{
    public ItemPurificationException() : base()
    {
    }

    public ItemPurificationException(string message) : base(message)
    {
    }
}