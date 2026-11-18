namespace ConsoleGameEntities.Exceptions.Items;

public class TreasureException : ItemException
{
    public TreasureException() : base()
    {
    }

    public TreasureException(string message) : base(message)
    {
    }
    
    public TreasureException(string message, Exception ex) : base(message, ex) { }
}