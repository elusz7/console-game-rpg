using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using ConsoleGameEntities.Models.Skills;
using Microsoft.EntityFrameworkCore;

namespace ConsoleGame.GameDao;

public class SkillDao(GameContext context) : ISkillDao
{
    private readonly GameContext _context = context ?? throw new ArgumentNullException(nameof(context));

    #region Administrative Writes

    public void AddSkill(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        try
        {
            if (skill.Id != 0)
                throw new InvalidOperationException("AddSkill requires a new skill.");

            if (skill.IsCore)
                throw new InvalidOperationException("Core game skills cannot be created through administration.");

            // A missing discriminator is allowed on a new entity only.
            // An incorrect populated discriminator or category is never accepted.
            SkillDefinitionRules.ValidateForPersistence(skill, allowUnsetDiscriminator: true);
            EnsureUniqueName(skill.Name);

            var requested = GetRequestedOwner(skill);
            var owner = ResolvePersistedOwner(requested);
            SkillDefinitionRules.ValidateAdministrativeOwner(skill, owner.Archetype, owner.Monster);

            // Use canonical tracked owner references; never insert or update an
            // owner graph supplied by the caller.
            ApplyOwner(skill, requested);
            skill.SkillType = SkillDefinitionRules.GetDiscriminator(skill);

            _context.Entry(skill).State = EntityState.Added;

            SaveSkillChanges(skill, requested);
        }
        catch
        {
            // A later SaveChanges must not retry an unsuccessful administrative write.
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public void UpdateSkill(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        try
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(skill.Id);

            var persisted = GetPersistedSkill(skill.Id);

            if (persisted.IsCore)
                throw new InvalidOperationException("Core game skills cannot be modified.");

            if (skill.IsCore)
                throw new InvalidOperationException("Custom skills cannot be converted into core game skills.");

            if (persisted.Discriminator != SkillDefinitionRules.GetDiscriminator(skill))
                throw new InvalidOperationException("An existing skill cannot change its concrete entity type.");

            // SkillCategory and SkillType are derived from the concrete class.
            // Validate the submitted values rather than silently repairing them.
            SkillDefinitionRules.ValidateForPersistence(skill);

            var previous = new OwnerIds(persisted.ArchetypeId, persisted.MonsterId);
            var requested = GetRequestedOwner(skill);

            // Inspect the old owner as well as the proposed owner. Clearing a
            // navigation/FK must not allow an assignment to a core row to be removed.
            var oldOwner = ResolvePersistedOwner(previous);
            if (oldOwner.Archetype?.IsCore == true || oldOwner.Monster?.IsCore == true)
                throw new InvalidOperationException("Skills assigned to core definitions cannot be modified or unassigned.");

            if (previous.IsAssigned && requested.IsAssigned && previous != requested)
                throw new InvalidOperationException("Unassign the skill before assigning it to another definition.");

            var proposedOwner = previous == requested ? oldOwner : ResolvePersistedOwner(requested);
            SkillDefinitionRules.ValidateAdministrativeOwner(skill, proposedOwner.Archetype, proposedOwner.Monster);

            // Existing seed names can overlap; do not block edits that retain the
            // existing name. New names must be unique (case-insensitive).
            if (!string.Equals(persisted.Name?.Trim(), skill.Name.Trim(), StringComparison.OrdinalIgnoreCase))
                EnsureUniqueName(skill.Name, skill.Id);

            // Load the existing row rather than calling DbSet.Update on the
            // submitted graph. Detached callers may supply existing entity IDs
            // but must never be allowed to overwrite the owner definitions.
            var tracked = _context.Skills.Find(skill.Id)
                          ?? throw new InvalidOperationException($"Skill {skill.Id} could not be found.");

            if (SkillDefinitionRules.GetDiscriminator(tracked) != persisted.Discriminator ||
                tracked.IsCore)
                throw new InvalidOperationException("The tracked skill does not match the editable persisted definition.");

            if (!ReferenceEquals(tracked, skill))
                _context.Entry(tracked).CurrentValues.SetValues(skill);

            ApplyOwner(tracked, requested);

            SaveSkillChanges(tracked, requested);
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public void DeleteSkill(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        try
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(skill.Id);

            var persisted = GetPersistedSkill(skill.Id);

            if (persisted.IsCore || skill.IsCore)
                throw new InvalidOperationException("Core game skills cannot be deleted.");

            // Check persisted ownership, not merely the FKs on the supplied object.
            if (persisted.ArchetypeId.HasValue || persisted.MonsterId.HasValue)
                throw new InvalidOperationException("Assigned skills cannot be deleted. Unassign the skill first.");

            if (persisted.Discriminator != SkillDefinitionRules.GetDiscriminator(skill))
                throw new InvalidOperationException("The supplied skill does not match the persisted definition type.");

            var tracked = _context.Skills.Find(skill.Id)
                          ?? throw new InvalidOperationException($"Skill {skill.Id} could not be found.");

            if (tracked.IsCore || SkillDefinitionRules.GetDiscriminator(tracked) != persisted.Discriminator)
                throw new InvalidOperationException("The tracked skill does not match the editable persisted definition.");

            if (SkillDefinitionRules.HasOwner(tracked))
                throw new InvalidOperationException("The skill has a pending assignment. Discard or unassign it before deletion.");

            // Delete the existing tracked row; do not attach the caller's graph.
            // Deletion intentionally does not require its combat stats to be valid:
            // an unassigned invalid custom definition can still be removed.
            _context.Entry(tracked).State = EntityState.Deleted;

            SaveSkillChanges(tracked);
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    #endregion

    #region Administrative Write Helpers

    private PersistedSkill GetPersistedSkill(int id)
    {
        // A projection reads the actual database values even when the caller
        // has changed the IsCore flag, owner FKs or discriminator on a tracked entity.
        return _context.Skills.AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => new PersistedSkill(s.Name, s.SkillType, s.IsCore, s.ArchetypeId, s.MonsterId))
            .SingleOrDefault()
            ?? throw new InvalidOperationException($"Skill {id} could not be found.");
    }

    private static OwnerIds GetRequestedOwner(Skill skill)
    {
        var error = SkillDefinitionRules.GetOwnershipError(skill);
        if (error != null)
            throw new InvalidOperationException(error);

        return new OwnerIds(skill.ArchetypeId ?? skill.Archetype?.Id, skill.MonsterId ?? skill.Monster?.Id);
    }

    private PersistedOwner ResolvePersistedOwner(OwnerIds ids)
    {
        if (ids.ArchetypeId.HasValue && ids.MonsterId.HasValue)
            throw new InvalidOperationException("A skill cannot belong to both an archetype and a monster.");

        if (ids.ArchetypeId is <= 0 || ids.MonsterId is <= 0)
            throw new InvalidOperationException("Assigned skill owner IDs must be positive.");

        // Always query persisted owners without tracking. Caller-supplied
        // archetype/monster objects may be stale, detached or deliberately altered.
        if (ids.ArchetypeId is int archetypeId)
        {
            var archetype = _context.Archetypes.AsNoTracking().SingleOrDefault(a => a.Id == archetypeId)
                            ?? throw new InvalidOperationException($"Archetype {archetypeId} could not be found.");

            return new PersistedOwner(archetype, null);
        }

        if (ids.MonsterId is int monsterId)
        {
            var monster = _context.Monsters.AsNoTracking().SingleOrDefault(m => m.Id == monsterId)
                          ?? throw new InvalidOperationException($"Monster {monsterId} could not be found.");

            return new PersistedOwner(null, monster);
        }

        return new PersistedOwner(null, null);
    }

    private void ApplyOwner(Skill skill, OwnerIds ids)
    {
        // Find only returns/loads the existing principal, never the caller's
        // entire detached graph or an owner that needs to be created.
        Archetype? archetype = ids.ArchetypeId is int archetypeId
            ? _context.Archetypes.Find(archetypeId)
              ?? throw new InvalidOperationException($"Archetype {archetypeId} could not be found.")
            : null;

        Monster? monster = ids.MonsterId is int monsterId
            ? _context.Monsters.Find(monsterId)
              ?? throw new InvalidOperationException($"Monster {monsterId} could not be found.")
            : null;

        if (archetype?.IsCore == true || monster?.IsCore == true)
            throw new InvalidOperationException("Core definitions cannot receive skill assignment changes.");

        skill.Archetype = archetype;
        skill.ArchetypeId = ids.ArchetypeId;
        skill.Monster = monster;
        skill.MonsterId = ids.MonsterId;
    }

    private void EnsureUniqueName(string name, int? existingId = null)
    {
        var normalized = name.Trim();

        var query = _context.Skills.AsNoTracking();
        if (existingId is int id)
            query = query.Where(s => s.Id != id);

        bool duplicate = query.Select(s => s.Name)
            .AsEnumerable()
            .Any(existing => string.Equals(existing?.Trim(), normalized, StringComparison.OrdinalIgnoreCase));

        if (duplicate)
            throw new InvalidOperationException($"A skill named [{normalized}] already exists.");
    }

    private void SaveSkillChanges(Skill skill, OwnerIds? expectedOwner = null)
    {
        // One administration operation writes one skill definition. Relationship
        // fixup may update inverse collections, but must not modify principal rows.
        // Reject rather than flush pending changes to any other tracked entity.
        _context.ChangeTracker.DetectChanges();

        // Verify the final ownership after EF relationship fixup.
        if (expectedOwner != null)
        {
            if (skill.ArchetypeId != expectedOwner.ArchetypeId ||
                skill.MonsterId != expectedOwner.MonsterId)
                throw new InvalidOperationException("Relationship fixup changed the proposed skill assignment.");

            SkillDefinitionRules.ValidateForPersistence(skill);
            SkillDefinitionRules.ValidateAdministrativeOwner(skill, skill.Archetype, skill.Monster);
        }

        bool unrelatedChanges = _context.ChangeTracker.Entries().Any(entry =>
            !ReferenceEquals(entry.Entity, skill) &&
            entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);

        if (unrelatedChanges)
            throw new InvalidOperationException("A skill administration operation cannot save unrelated pending changes.");

        CoreDefinitionProtection.SaveChanges(_context);
    }

    private sealed record PersistedSkill(string Name, string Discriminator, bool IsCore, int? ArchetypeId, int? MonsterId);

    private sealed record OwnerIds(int? ArchetypeId, int? MonsterId)
    {
        public bool IsAssigned => ArchetypeId.HasValue || MonsterId.HasValue;
    }

    private sealed record PersistedOwner(Archetype? Archetype, Monster? Monster);

    #endregion

    #region Read Queries

    public List<Skill> GetAllSkills()
    {
        return [.. _context.Skills];
    }

    public List<Skill> GetSkillsByName(string name)
    {
        return [.. _context.Skills.Where(s => EF.Functions.Like(s.Name, $"%{name}%"))];
    }

    public List<Skill> GetAllNonCoreSkills()
    {
        return
        [
            .. _context.Skills
                .Where(s => !s.IsCore)
                .Include(s => s.Archetype)
                .Include(s => s.Monster)
        ];
    }

    public List<Archetype> GetArchetypes()
    {
        return
        [
            .. _context.Skills
                .Where(s => s.Archetype != null)
                .Select(s => s.Archetype!)
                .Distinct()
        ];
    }

    public List<Monster> GetMonsters()
    {
        return
        [
            .. _context.Skills
                .Where(s => s.Monster != null)
                .Select(s => s.Monster!)
                .Distinct()
        ];
    }

    public List<Skill> GetSkillsByLevel(int level)
    {
        return [.. _context.Skills.Where(s => s.RequiredLevel == level)];
    }

    public List<Skill> GetSkillsByArchetype(Archetype archetype)
    {
        ArgumentNullException.ThrowIfNull(archetype);

        return [.. _context.Skills.Where(s => s.ArchetypeId == archetype.Id)];
    }

    public List<Skill> GetSkillsByMonster(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return [.. _context.Skills.Where(s => s.MonsterId == monster.Id)];
    }

    public List<Skill> GetUnassignedSkills()
    {
        return [.. _context.Skills.Where(s => s.ArchetypeId == null && s.MonsterId == null)];
    }

    public List<Skill> GetUnassignedNonCoreSkills()
    {
        return
        [
            .. _context.Skills
                .Where(s => !s.IsCore)
                .Where(s => s.ArchetypeId == null && s.MonsterId == null)
        ];
    }

    public List<Skill> GetAllAssignedNonCoreSkills()
    {
        return
        [
            .. _context.Skills
                .Where(s => !s.IsCore)
                .Where(s => s.ArchetypeId != null || s.MonsterId != null)
                .Include(s => s.Archetype)
                .Include(s => s.Monster)
        ];
    }

    public List<Skill> GetUnassignedSkillsByMaxLevel(int level)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterSkillTemplateQuery);

        // Preserve gameplay query behavior. Core and custom unassigned definitions
        // are both eligible; the assignment service applies its own runtime rules.
        return
        [
            .. _context.Skills
                .Where(s => s.RequiredLevel <= level && s.ArchetypeId == null && s.MonsterId == null)
        ];
    }

    #endregion
}