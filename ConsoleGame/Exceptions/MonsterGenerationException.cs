namespace ConsoleGame.Exceptions;

public class MonsterGenerationException : Exception
{
    public MonsterGenerationException() { }
    public MonsterGenerationException(string message) : base(message) { }
}