namespace ConsoleGameEntities.Exceptions.Items;

public class ItemException : Exception
{
    public ItemException() : base() { }

    public ItemException(string message) : base(message) { }
    
    public ItemException(string message, Exception ex) : base(message, ex) { }
}