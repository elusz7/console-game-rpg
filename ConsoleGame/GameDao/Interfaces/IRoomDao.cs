using ConsoleGame.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.EntityFrameworkCore;

namespace ConsoleGame.GameDao.Interfaces;

public interface IRoomDao
{
    public void AddRoom(Room room);
    public void UpdateRoom(Room room);
    public void UpdateAllRooms(List<Room> rooms);
    public List<Room> DeleteRoom(Room room);
    public List<Room> GetAllRooms();
    public Room? FindRoomByName(string name);
    public bool RoomExists(string name);
    public Room GetEntrance();
    public List<Room> GetAllEditableRooms();
    public List<Room> GetAllDeletableRooms();
    public List<Room> GetAllRoomsMaxConnections(int maxConnections);
    List<Room> GetRoomsForAdministration();
    void CreateConnectedRoom(string name, string description, int parentId, string direction, IReadOnlyList<RoomMapState> expected);
    void UpdateRoomDescription(int roomId, string expectedDescription, string description);
    void DeleteRoomForAdministration(int roomId, IReadOnlyList<RoomMapState> expected);
    void MoveRoom(int roomId, int parentId, string direction, IReadOnlyList<RoomMapState> expected);
    void LinkRooms(int fromId, int toId, string direction, IReadOnlyList<RoomMapState> expected);
    void UnlinkRooms(int fromId, int toId, string direction, IReadOnlyList<RoomMapState> expected);
}