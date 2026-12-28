using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;

namespace ConsoleGame.Menus;

public class RoomMenu(IInputManager inputManager, IOutputManager outputManager,
    IMapManager mapManager, IRoomDao roomDao, RoomManagement roomManagement,
    RoomConnectionManagement roomConnectionManagement)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IMapManager _mapManager = mapManager ?? throw new ArgumentNullException(nameof(mapManager));
    private readonly IRoomDao _roomDao = roomDao ?? throw new ArgumentNullException(nameof(roomDao));
    private readonly RoomManagement _roomManagement = roomManagement ?? throw new ArgumentNullException(nameof(roomManagement));
    private readonly RoomConnectionManagement _roomConnectionManagement = roomConnectionManagement ?? throw new ArgumentNullException(nameof(roomConnectionManagement));

    public void RoomMainMenu()
    {
        _outputManager.Clear();

        while (true)
        {
            _outputManager.WriteLine("\n=== Room Management ===", ConsoleColor.Cyan);
            _outputManager.WriteLine("1. Browse Rooms"
                                     + "\n2. View Map"
                                     + "\n3. Manage Rooms"
                                     + "\n4. Manage Room Connections"
                                     + "\n0. Back");

            switch (_inputManager.ReadMenuChoice(4, allowBack: true))
            {
                case 1:
                    BrowseRooms();
                    break;

                case 2:
                    ViewMap();
                    break;

                case 3:
                    _roomManagement.Menu();
                    break;

                case 4:
                    _roomConnectionManagement.Menu();
                    break;

                case 0:
                    _outputManager.Clear();
                    return;
            }
        }
    }

    private void BrowseRooms()
    {
        _outputManager.WriteLine("\n=== All Rooms ===", ConsoleColor.Cyan);

        var rooms = _roomDao.GetRoomsForAdministration();

        if (rooms.Count == 0)
        {
            _outputManager.WriteLine("No rooms found.", ConsoleColor.Yellow);
            return;
        }

        _outputManager.WriteLine($"Rooms found: {rooms.Count}");

        _inputManager.Viewer(
            rooms,
            ColorfulToStringHelper.RoomToString,
            "");
    }

    private void ViewMap()
    {
        try
        {
            var entrance = _roomDao.GetEntrance();

            _outputManager.WriteLine("\n=== Room Map ===", ConsoleColor.Cyan);

            _mapManager.TraverseMap(entrance);
        }
        catch (InvalidOperationException ex)
        {
            _outputManager.WriteLine($"Unable to display map: {ex.Message}", ConsoleColor.Red);
        }
    }
}