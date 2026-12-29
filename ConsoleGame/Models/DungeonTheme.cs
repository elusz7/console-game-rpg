using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Models;

public sealed record DungeonTheme(
    MythosType? Mythos,
    CreatureFamily? Family)
{
    public string DisplayName => Mythos.HasValue
        ? $"Mythos: {Mythos.Value}"
        : $"Creature Family: {Family}";
}