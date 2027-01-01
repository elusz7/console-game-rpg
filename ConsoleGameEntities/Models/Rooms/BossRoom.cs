using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Rooms;

public class BossRoom : Room
{
    public MythosType? Mythos { get; set; }
    public CreatureFamily? Family { get; set; }

    public BossRoom()
    {
        RoomType = nameof(BossRoom);
    }

    public BossRoom(string name, string description) : base(name, description)
    {
        RoomType = nameof(BossRoom);
    }

    public override BossRoom Clone()
    {
        return new BossRoom
        {
            Id = Id,
            Name = Name,
            Description = Description,
            IsCore = IsCore,
            Mythos = Mythos,
            Family = Family
        };
    }
}