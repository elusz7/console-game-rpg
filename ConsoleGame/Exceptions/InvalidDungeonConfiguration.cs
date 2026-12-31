namespace ConsoleGame.Exceptions;

public class InvalidDungeonConfiguration : Exception
{
    public InvalidDungeonConfiguration() { }
    public InvalidDungeonConfiguration(string message) : base(message) { }
}