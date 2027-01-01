using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Models.Dungeons;

public sealed record DungeonTheme(
    MythosType? Mythos,
    CreatureFamily? Family)
{
    public string DisplayName => Mythos.HasValue
        ? $"Mythos: {Mythos.Value}"
        : $"Creature Family: {Family}";
}