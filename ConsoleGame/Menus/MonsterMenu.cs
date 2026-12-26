using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGameEntities.Models.Monsters;

namespace ConsoleGame.Menus;

public class MonsterMenu(
    IInputManager inputManager,
    IOutputManager outputManager,
    MonsterManagement monsterManagement, IMonsterDao monsterDao)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly MonsterManagement _monsterManagement = monsterManagement ?? throw new ArgumentNullException(nameof(monsterManagement));
    private readonly IMonsterDao _monsterDao = monsterDao ?? throw new ArgumentNullException(nameof(monsterDao));

    public void MonsterMainMenu()
    {
        _outputManager.Clear();

        while (true)
        {
            _outputManager.WriteLine("\n=== Monster Management ===", ConsoleColor.Cyan);

            _outputManager.WriteLine("1. Browse Monsters"
                                     + "\n2. Search by Name"
                                     + "\n3. Create Monster"
                                     + "\n4. Edit Monster"
                                     + "\n5. Delete Monster"
                                     + "\n0. Back");

            switch (_inputManager.ReadMenuChoice(5, allowBack: true))
            {
                case 1:
                    BrowseMonsters();
                    break;
                case 2:
                    SearchByName();
                    break;
                case 3:
                    _monsterManagement.CreateMonster();
                    break;
                case 4:
                    _monsterManagement.EditMonster();
                    break;
                case 5:
                    _monsterManagement.DeleteMonster();
                    break;
                case 0:
                    _outputManager.Clear();
                    return;
            }
        }
    }
    
    private void BrowseMonsters()
    {
        DisplayMonsters(_monsterDao.GetAllMonsters(), "All Monsters");
    }

    private void SearchByName()
    {
        var name = _inputManager.ReadOptionalString("Enter monster name to find", null);

        if (name == null)
        {
            _outputManager.WriteLine("Monster search cancelled.");
            return;
        }

        DisplayMonsters(_monsterDao.GetMonstersByName(name), $"Monsters Matching [{name}]");
    }

    private void DisplayMonsters(List<Monster> monsters, string heading)
    {
        _outputManager.WriteLine($"\n=== {heading} ===", ConsoleColor.Cyan);

        if (monsters.Count == 0)
        {
            _outputManager.WriteLine("No monsters found.", ConsoleColor.Yellow);
            return;
        }

        _outputManager.WriteLine($"Monsters found: {monsters.Count}");

        _inputManager.Viewer(
            monsters,
            ColorfulToStringHelper.MonsterDefinitionToString,
            "",
            ColorfulToStringHelper.GetMonsterColor);
    }
}