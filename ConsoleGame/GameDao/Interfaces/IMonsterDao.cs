using ConsoleGameEntities.Models.Monsters;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.GameDao.Interfaces;

public interface IMonsterDao
{
    void AddMonster(Monster monster);

    List<Monster> GetAllMonsters();

    List<Monster> GetMonstersByName(string name);

    void UpdateMonster(Monster monster);

    void DeleteMonster(Monster monster);

    List<Monster> GetAllNonCoreMonsters();

    List<Monster> GetMonstersByThreatLevel(ThreatLevel threatLevel);

    List<Monster> GetMonstersByDamageType(DamageType damageType);

    List<Monster> GetNonBossMonstersByMaxLevel(int level);

    List<Monster> GetMonstersByMaxLevelAndThreatLevel(int level, ThreatLevel threatLevel);

    List<Monster> GetMonstersByMaxLevelAndFamily(int level, CreatureFamily family);
    List<Monster> GetMonstersByMaxLevelAndMythos(int level, MythosType mythos);
    
    List<MythosType> GetEligibleDungeonMythos(int level);
    List<CreatureFamily> GetEligibleDungeonFamilies(int level);
}