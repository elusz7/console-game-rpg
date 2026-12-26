using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Entities;

namespace ConsoleGame.Services.Interfaces;

public interface IMonsterScalingProfileService
{
    MonsterScalingProfile CreateProfile(Player player);

    MonsterScalingProfile CreateProfileAtLevel(Player player, int targetLevel);

    MonsterScalingProfile CreateProfileFromTemplate(Archetype archetype, int targetLevel);

    MonsterScalingProfile CreateSharedProfile(int targetLevel);
}