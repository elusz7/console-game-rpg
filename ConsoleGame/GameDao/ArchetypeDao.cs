using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Entities;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.GameDao;

public class ArchetypeDao(GameContext context) : IArchetypeDao
{
    private readonly GameContext _context = context
                                            ?? throw new ArgumentNullException(nameof(context));

    public void AddArchetype(Archetype archetype)
    {
        ArgumentNullException.ThrowIfNull(archetype);

        try
        {
            if (archetype.IsCore)
                throw new InvalidOperationException(
                    "Core archetypes cannot be created through administration.");

            _context.Archetypes.Add(archetype);

            CoreDefinitionProtection.SaveChanges(_context);
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public void UpdateArchetype(Archetype archetype)
    {
        ArgumentNullException.ThrowIfNull(archetype);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(archetype.Id);

        try
        {
            EnsureArchetypeIsNotCore(archetype.Id, "modified");

            if (archetype.IsCore)
                throw new InvalidOperationException(
                    "Custom archetypes cannot be converted into core archetypes.");

            _context.Archetypes.Update(archetype);

            CoreDefinitionProtection.SaveChanges(_context);
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }
    
    private void EnsureArchetypeIsNotCore(int archetypeId, string action)
    {
        bool? isCore = _context.Archetypes
            .AsNoTracking()
            .Where(archetype => archetype.Id == archetypeId)
            .Select(archetype => (bool?)archetype.IsCore)
            .SingleOrDefault();

        if (!isCore.HasValue)
            throw new InvalidOperationException(
                $"Archetype {archetypeId} could not be found.");

        if (isCore.Value)
            throw new InvalidOperationException(
                $"Core archetypes cannot be {action}.");
    }

    public void DeleteArchetype(Archetype archetype)
    {
        ArgumentNullException.ThrowIfNull(archetype);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(archetype.Id);

        try
        {
            EnsureArchetypeIsNotCore(archetype.Id, "deleted");

            var dbArchetype = _context.Archetypes.Find(archetype.Id)
                              ?? throw new InvalidOperationException(
                                  $"Archetype {archetype.Id} could not be found.");

            if (dbArchetype.IsCore)
                throw new InvalidOperationException(
                    "Core archetypes cannot be deleted.");

            if (_context.Players.Any(p => p.ArchetypeId == dbArchetype.Id))
                throw new InvalidOperationException(
                    "An archetype assigned to a player cannot be deleted.");

            // Check persisted skill assignments even if the navigation is not loaded.
            if (_context.Skills.Any(skill =>
                    skill.ArchetypeId == dbArchetype.Id && skill.IsCore))
            {
                throw new InvalidOperationException(
                    "Archetypes with assigned core skills cannot be deleted.");
            }

            _context.Archetypes.Remove(dbArchetype);

            CoreDefinitionProtection.SaveChanges(_context);
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }
    
    public List<Archetype> GetArchetypesByType(ArchetypeType archetypeType)
    {
        return _context.Archetypes
            .Include(a => a.Skills)
            .Where(a => a.ArchetypeType == archetypeType)
            .ToList();
    }

    public List<Archetype> GetAllArchetypes()
    {
        return _context.Archetypes
            .Include(a => a.Skills)
            .ToList();
    }

    public List<Archetype> GetAllNonCoreArchetypes()
    {
        return _context.Archetypes
            .Include(a => a.Skills)
            .Where(a => !a.IsCore)
            .ToList();
    }
}