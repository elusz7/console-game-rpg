namespace ConsoleGame.Exceptions;

public class InvalidDungeonConfigurationException : Exception
{
    public InvalidDungeonConfigurationException() { }
    public InvalidDungeonConfigurationException(string message) : base(message) { }
}