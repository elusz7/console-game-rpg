using ConsoleGame.Managers.Interfaces;

namespace ConsoleGame.Managers;

public class IoManager(IInputManager inputManager, IOutputManager outputManager) : IIoManager
{
    public IInputManager InputManager { get; } = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    public IOutputManager OutputManager { get; } = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
}