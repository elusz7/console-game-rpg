using System.ComponentModel.DataAnnotations.Schema;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Monsters;

namespace ConsoleGameEntities.Models.Rooms;

public class Room : IRoom
{
    public const int MaxNameLength = 100;

    public int Id { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public string RoomType { get; protected set; } = nameof(Room);
    public bool IsCore { get; set; }

    public int? NorthId { get; set; }
    public virtual Room? North { get; set; }

    public int? SouthId { get; set; }
    public virtual Room? South { get; set; }

    public int? WestId { get; set; }
    public virtual Room? West { get; set; }

    public int? EastId { get; set; }
    public virtual Room? East { get; set; }

    public virtual List<Monster> Monsters { get; set; } = [];

    [NotMapped] private bool _hasBeenVisited;

    public Room()
    {
    }

    public Room(string name, string description)
    {
        Name = name;
        Description = description;
    }

    public bool Visited() => _hasBeenVisited;

    public void Visit()
    {
        _hasBeenVisited = true;
    }

    public virtual Room Clone()
    {
        return new Room
        {
            Id = Id,
            Name = Name,
            Description = Description,
            IsCore = IsCore
        };
    }

    public Dictionary<string, Room> GetConnections()
    {
        var connections = new Dictionary<string, Room>();

        if (North != null) connections.Add("North", North);
        if (South != null) connections.Add("South", South);
        if (East != null) connections.Add("East", East);
        if (West != null) connections.Add("West", West);

        return connections;
    }
}