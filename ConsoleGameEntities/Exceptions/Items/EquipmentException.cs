namespace ConsoleGameEntities.Exceptions.Items;

public class EquipmentException : ItemException
{
    public EquipmentException() : base()
    {
    }

    public EquipmentException(string message) : base(message)
    {
    }
}