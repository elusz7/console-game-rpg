using ConsoleGame.Managers.Interfaces;

namespace ConsoleGame.Menus;

public class AdminMenu(IInputManager inputManager, IOutputManager outputManager,
    PlayerMenu playerMenu, InventoryMenu inventoryMenu, RoomMenu roomMenu,
    MonsterMenu monsterMenu, ArchetypeMenu archetypeMenu, SkillMenu skillMenu)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly PlayerMenu _playerMenu = playerMenu ?? throw new ArgumentNullException(nameof(playerMenu));
    private readonly InventoryMenu _inventoryMenu = inventoryMenu ?? throw new ArgumentNullException(nameof(inventoryMenu));
    private readonly RoomMenu _roomMenu = roomMenu ?? throw new ArgumentNullException(nameof(roomMenu));
    private readonly MonsterMenu _monsterMenu = monsterMenu ?? throw new ArgumentNullException(nameof(monsterMenu));
    private readonly ArchetypeMenu _archetypeMenu = archetypeMenu ?? throw new ArgumentNullException(nameof(archetypeMenu));
    private readonly SkillMenu _skillMenu = skillMenu ?? throw new ArgumentNullException(nameof(skillMenu));

    public void AdminMainMenu()
    {
        _outputManager.Clear();

        while (true)
        {
            _outputManager.WriteLine("\n=== Administration Menu ===", ConsoleColor.Cyan);
            _outputManager.WriteLine("1. Player Management"
                                     + "\n2. Item and Inventory Management"
                                     + "\n3. Room Management"
                                     + "\n4. Monster Management"
                                     + "\n5. Archetype Management"
                                     + "\n6. Skill Management"
                                     + "\n0. Return to Main Menu");

            switch (_inputManager.ReadMenuChoice(6, allowBack: true))
            {
                case 1:
                    _playerMenu.PlayerMainMenu();
                    break;

                case 2:
                    _inventoryMenu.InventoryMainMenu();
                    break;

                case 3:
                    _roomMenu.RoomMainMenu();
                    break;

                case 4:
                    _monsterMenu.MonsterMainMenu();
                    break;

                case 5:
                    _archetypeMenu.ArchetypeMainMenu();
                    break;

                case 6:
                    _skillMenu.SkillMainMenu();
                    break;

                case 0:
                    _outputManager.Clear();
                    return;
            }
        }
    }
}