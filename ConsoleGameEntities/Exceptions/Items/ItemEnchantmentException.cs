namespace ConsoleGameEntities.Exceptions.Items;

public class ItemEnchantmentException : ItemException
{
    public ItemEnchantmentException() : base()
    {
    }

    public ItemEnchantmentException(string message) : base(message)
    {
    }
}