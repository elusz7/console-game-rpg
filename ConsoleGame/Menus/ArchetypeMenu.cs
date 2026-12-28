using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;

namespace ConsoleGame.Menus;

public class ArchetypeMenu(IInputManager inputManager, IOutputManager outputManager,
    ArchetypeManagement archetypeManagement, IArchetypeDao archetypeDao)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly ArchetypeManagement _archetypeManagement = archetypeManagement ?? throw new ArgumentNullException(nameof(archetypeManagement));
    private readonly IArchetypeDao _archetypeDao = archetypeDao ?? throw new ArgumentNullException(nameof(archetypeDao));

    public void ArchetypeMainMenu()
    {
        _outputManager.Clear();

        while (true)
        {
            _outputManager.WriteLine("\n=== Archetype Management ===", ConsoleColor.Cyan);
            _outputManager.WriteLine("1. Browse Archetypes"
                                     + "\n2. Create Archetype"
                                     + "\n3. Edit Archetype"
                                     + "\n4. Delete Archetype"
                                     + "\n0. Back");

            switch (_inputManager.ReadMenuChoice(4, allowBack: true))
            {
                case 1:
                    BrowseArchetypes();
                    break;
                case 2:
                    _archetypeManagement.CreateArchetype();
                    break;
                case 3:
                    _archetypeManagement.EditArchetype();
                    break;
                case 4:
                    _archetypeManagement.DeleteArchetype();
                    break;
                case 0:
                    _outputManager.Clear();
                    return;
            }
        }
    }

    private void BrowseArchetypes()
    {
        _outputManager.WriteLine("\n=== Archetypes ===", ConsoleColor.Cyan);

        var archetypes = _archetypeDao.GetAllArchetypes();

        if (archetypes.Count == 0)
        {
            _outputManager.WriteLine("No archetypes found.", ConsoleColor.Yellow);
            return;
        }

        _outputManager.WriteLine($"Archetypes found: {archetypes.Count}");

        _inputManager.Viewer(
            archetypes,
            ColorfulToStringHelper.ArchetypeDefinitionToString,
            "",
            ColorfulToStringHelper.GetArchetypeColor);
    }
}