namespace ConsoleGame.Managers.Interfaces;

public interface IIoManager
{
    public IInputManager InputManager { get; }
    public IOutputManager OutputManager { get; }
}