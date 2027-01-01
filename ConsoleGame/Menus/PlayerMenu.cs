using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;

namespace ConsoleGame.Menus;

public class PlayerMenu(IInputManager inputManager, IOutputManager outputManager,
    PlayerManagement playerManagementMenu, IPlayerDao playerDao)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly PlayerManagement _playerManagementMenu = playerManagementMenu ?? throw new ArgumentNullException(nameof(playerManagementMenu));
    private readonly IPlayerDao _playerDao = playerDao ?? throw new ArgumentNullException(nameof(playerDao));

    public void PlayerMainMenu()
    {
        _outputManager.Clear();

        while (true)
        {
            _outputManager.WriteLine("\n=== Player Management ===", ConsoleColor.Cyan);
            _outputManager.WriteLine("1. Browse Players"
                                     + "\n2. Search by Name"
                                     + "\n3. Create Player"
                                     + "\n4. Edit Player"
                                     + "\n5. Delete Player"
                                     + "\n0. Back");

            switch (_inputManager.ReadMenuChoice(5, allowBack: true))
            {
                case 1:
                    BrowsePlayers();
                    break;

                case 2:
                    SearchByName();
                    break;

                case 3:
                    _playerManagementMenu.CreatePlayer();
                    break;

                case 4:
                    _playerManagementMenu.EditPlayer();
                    break;

                case 5:
                    _playerManagementMenu.DeletePlayer();
                    break;

                case 0:
                    _outputManager.Clear();
                    return;
            }
        }
    }

    private void BrowsePlayers()
    {
        DisplayPlayers(_playerDao.GetAllPlayers(), "All Players");
    }

    private void SearchByName()
    {
        var name = _inputManager.ReadOptionalString("Enter player name to find", null);

        if (name == null)
        {
            _outputManager.WriteLine("Player search cancelled.");
            return;
        }

        DisplayPlayers(_playerDao.GetAllPlayers(name), $"Players Matching [{name}]");
    }

    private void DisplayPlayers(List<Player> players, string heading)
    {
        _outputManager.WriteLine($"\n=== {heading} ===", ConsoleColor.Cyan);

        if (players.Count == 0)
        {
            _outputManager.WriteLine("No players found.", ConsoleColor.Yellow);
            return;
        }

        _outputManager.WriteLine($"Players found: {players.Count}");

        _inputManager.Viewer(players,
            ColorfulToStringHelper.PlayerToString, "",
            p => ColorfulToStringHelper.GetArchetypeColor(p.Archetype));
    }
}