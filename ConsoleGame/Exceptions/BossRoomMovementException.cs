namespace ConsoleGame.Exceptions;

public class BossRoomMovementException : Exception
{
    public BossRoomMovementException()
        : base("Boss room entry requires defeating all non-boss monsters.")
    {
    }

    public BossRoomMovementException(string message)
        : base(message)
    {
    }

    public BossRoomMovementException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}