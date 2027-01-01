using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Helpers;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using ConsoleGameEntities.Models.Monsters;

namespace ConsoleGame.Factories.Interfaces;

public interface IMonsterFactory
{
    List<Monster> GenerateMonsters(int level, bool campaign, int roomCount, MonsterScalingProfile profile);
    Monster GenerateMonsterByThreat(int level, ThreatLevel threat, MonsterScalingProfile profile);
    List<Monster> GenerateMonstersForDungeon(int level, DungeonSize size, DungeonBalance balance, MonsterScalingProfile profile, MythosType? mythos, CreatureFamily? family);
    List<MythosType> GetEligibleDungeonMythos(int level);
    List<CreatureFamily> GetEligibleDungeonFamilies(int level);
}