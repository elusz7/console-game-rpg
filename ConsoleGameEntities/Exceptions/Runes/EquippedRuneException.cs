namespace ConsoleGameEntities.Exceptions.Runes;

public class EquippedRuneException : RuneException
{
    public EquippedRuneException() : base() { }
    public EquippedRuneException(string message) : base(message) { }
}