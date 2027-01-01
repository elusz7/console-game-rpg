using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.DungeonHelpers;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.GameDao;

public class MonsterDao(GameContext context) : IMonsterDao
{
    private readonly GameContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public void AddMonster(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);

        try
        {
            if (monster.IsCore)
                throw new InvalidOperationException(
                    "Core game monsters cannot be created through administration.");

            MonsterDefinitionRules.ValidateForPersistence(monster);

            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(monster.Level);

            _context.Monsters.Add(monster);

            CoreDefinitionProtection.SaveChanges(_context);
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public List<Monster> GetAllMonsters()
    {
        return [.. _context.Monsters.Include(m => m.Skills)];
    }

    public List<Monster> GetMonstersByName(string name)
    {
        return
        [
            .. _context.Monsters
                .Include(m => m.Skills)
                .Where(m => EF.Functions.Like(m.Name, $"%{name}%"))
        ];
    }

    public void UpdateMonster(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(monster.Id);

        try
        {
            var persisted = _context.Monsters
                .AsNoTracking()
                .Where(m => m.Id == monster.Id)
                .Select(m => new
                {
                    m.MonsterType,
                    m.IsCore
                })
                .SingleOrDefault();

            if (persisted == null)
                throw new InvalidOperationException(
                    $"Monster {monster.Id} could not be found.");

            if (persisted.IsCore)
                throw new InvalidOperationException(
                    "Core game monsters cannot be modified.");

            if (monster.IsCore)
                throw new InvalidOperationException(
                    "Custom monsters cannot be converted into core game monsters.");

            MonsterDefinitionRules.ValidateForPersistence(monster);

            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(monster.Level);

            // Reject attempts to replace an existing TPH row with another CLR subtype.
            if (persisted.MonsterType != MonsterDefinitionRules.GetDiscriminator(monster))
                throw new InvalidOperationException(
                    "An existing monster cannot change its concrete entity type.");

            _context.Monsters.Update(monster);

            CoreDefinitionProtection.SaveChanges(_context);
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public void DeleteMonster(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(monster.Id);

        try
        {
            bool? isCore = _context.Monsters
                .AsNoTracking()
                .Where(m => m.Id == monster.Id)
                .Select(m => (bool?)m.IsCore)
                .SingleOrDefault();

            if (!isCore.HasValue)
                throw new InvalidOperationException(
                    $"Monster {monster.Id} could not be found.");

            if (isCore.Value)
                throw new InvalidOperationException(
                    "Core game monsters cannot be deleted.");

            var dbMonster = _context.Monsters.Find(monster.Id)
                            ?? throw new InvalidOperationException(
                                $"Monster {monster.Id} could not be found.");

            if (dbMonster.IsCore)
                throw new InvalidOperationException(
                    "Core game monsters cannot be deleted.");

            // Check persisted relationships, regardless of navigation loading.
            if (_context.Skills.Any(skill =>
                    skill.MonsterId == dbMonster.Id && skill.IsCore))
            {
                throw new InvalidOperationException(
                    "Monsters with assigned core skills cannot be deleted.");
            }

            if (_context.Items.Any(item =>
                    item.MonsterId == dbMonster.Id && item.IsCore))
            {
                throw new InvalidOperationException(
                    "Monsters with assigned core treasure cannot be deleted.");
            }

            // EF Core manages the configured relationship behavior.
            // Do not manually delete associated skills, treasure, or rooms.
            _context.Monsters.Remove(dbMonster);

            CoreDefinitionProtection.SaveChanges(_context);
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public List<Monster> GetAllNonCoreMonsters()
    {
        return
        [
            .. _context.Monsters
                .Where(m => !m.IsCore)
                .Include(m => m.Skills)
                .Include(m => m.Room)
                .Include(m => m.Treasure)
        ];
    }

    public List<Monster> GetMonstersByThreatLevel(ThreatLevel threatLevel)
    {
        return [.. _context.Monsters.Where(m => m.ThreatLevel == threatLevel)];
    }

    public List<Monster> GetMonstersByDamageType(DamageType damageType)
    {
        return [.. _context.Monsters.Where(m => m.DamageType == damageType)];
    }

    public List<Monster> GetNonBossMonstersByMaxLevel(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterNonBossTemplateQuery);

        return [.. _context.Monsters.AsNoTracking().Where(m => m.Level <= level && m.ThreatLevel != ThreatLevel.Boss)];
    }

    public List<Monster> GetMonstersByMaxLevelAndThreatLevel(int level, ThreatLevel threatLevel)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterThreatTemplateQuery);

        return [.. _context.Monsters.AsNoTracking().Where(m => m.Level <= level && m.ThreatLevel == threatLevel)];
    }
    
    public List<Monster> GetMonstersByMaxLevelAndFamily(int level, CreatureFamily family)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, DungeonRules.MinimumLevel);
        
        if (!Enum.IsDefined(family))
            throw new ArgumentOutOfRangeException(nameof(family));

        return [.. _context.Monsters.AsNoTracking().Where(m => m.Level <= level && m.CreatureFamily == family)];
    }
    
    public List<Monster> GetMonstersByMaxLevelAndMythos(int level, MythosType mythos)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, DungeonRules.MinimumLevel);
        
        if (!Enum.IsDefined(mythos))
            throw new ArgumentOutOfRangeException(nameof(mythos));

        return [.. _context.Monsters.AsNoTracking().Where(m => m.Level <= level && m.Mythos == mythos)];
    }
    
    public List<MythosType> GetEligibleDungeonMythos(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, DungeonRules.MinimumLevel);

        return [.. _context.Monsters
            .AsNoTracking()
            .Where(m => m.Level <= level)
            .GroupBy(m => m.Mythos)
            .Where(group =>
                group.Any(m => m.ThreatLevel == ThreatLevel.Low) &&
                group.Any(m => m.ThreatLevel == ThreatLevel.Medium) &&
                group.Any(m => m.ThreatLevel == ThreatLevel.High) &&
                group.Any(m => m.ThreatLevel == ThreatLevel.Elite) &&
                group.Any(m => m.ThreatLevel == ThreatLevel.Boss))
            .Select(group => group.Key)
            .OrderBy(mythos => mythos)];
    }
    public List<CreatureFamily> GetEligibleDungeonFamilies(int level)
    { 
        ArgumentOutOfRangeException.ThrowIfLessThan(level, DungeonRules.MinimumLevel);
        
        return [.. _context.Monsters
            .AsNoTracking()
            .Where(m => m.Level <= level)
            .GroupBy(m => m.CreatureFamily)
            .Where(group =>
                group.Any(m => m.ThreatLevel == ThreatLevel.Low) &&
                group.Any(m => m.ThreatLevel == ThreatLevel.Medium) &&
                group.Any(m => m.ThreatLevel == ThreatLevel.High) &&
                group.Any(m => m.ThreatLevel == ThreatLevel.Elite) &&
                group.Any(m => m.ThreatLevel == ThreatLevel.Boss))
            .Select(group => group.Key)
            .OrderBy(family => family)];
    }
}
