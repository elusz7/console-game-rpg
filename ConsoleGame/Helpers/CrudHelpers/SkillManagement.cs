using System.Globalization;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Helpers.CrudHelpers;

public class SkillManagement(IInputManager inputManager, IOutputManager outputManager, ISkillDao skillDao,
    IMonsterDao monsterDao, IArchetypeDao archetypeDao)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly ISkillDao _skillDao = skillDao ?? throw new ArgumentNullException(nameof(skillDao));
    private readonly IMonsterDao _monsterDao = monsterDao ?? throw new ArgumentNullException(nameof(monsterDao));
    private readonly IArchetypeDao _archetypeDao = archetypeDao ?? throw new ArgumentNullException(nameof(archetypeDao));

    #region Creation

    public void CreateSkill()
    {
        var type = Choose("Select the type of skill to create", Enum.GetValues<SkillType>());
        if (!type.HasValue)
        {
            CreationCancelled();
            return;
        }

        var draft = ReadNewSkill(type.Value);
        if (draft == null)
        {
            CreationCancelled();
            return;
        }

        if (!ValidateDefinition(type.Value, draft))
            return;

        _outputManager.WriteLine("\n=== Proposed Skill ===", ConsoleColor.Cyan);
        DisplayDraft(type.Value, draft, Owner.None);
        DisplayWarnings(type.Value, draft, Owner.None);

        if (!_inputManager.ConfirmAction($"creation of skill [{draft.Name}]"))
        {
            CreationCancelled();
            return;
        }

        try
        {
            Skill skill = draft.ToSkill(type.Value);

            _skillDao.AddSkill(skill);
            _outputManager.WriteLine($"Skill [{skill.Name}] created successfully.", ConsoleColor.Green);
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _outputManager.WriteLine($"Skill creation failed: {ex.Message}", ConsoleColor.Red);
        }
    }

    private EditableValues? ReadNewSkill(SkillType type)
    {
        var name = ReadUniqueName("Enter skill name");
        if (name == null)
            return null;

        var description = ReadRequiredText("Enter skill description");
        if (description == null)
            return null;

        var target = ReadTarget(type);
        if (!target.HasValue)
            return null;

        StatType? stat = null;
        DamageType? damage = null;

        if (type == SkillType.SupportSkill)
        {
            stat = ReadSupportStat(target.Value);
            if (!stat.HasValue)
                return null;
        }
        else
        {
            damage = ReadDamage(type);
            if (!damage.HasValue)
                return null;
        }

        var threat = ReadThreatRestriction(type, target.Value);
        if (threat == null)
            return null;

        _outputManager.WriteLine("\n=== Skill Statistics ===", ConsoleColor.Cyan);
        ExplainPower(type, stat);

        var power = ReadInt("Enter skill power (%)", 1);
        if (!power.HasValue)
            return null;

        var level = ReadInt("Enter required level", 1);
        if (!level.HasValue)
            return null;

        _outputManager.WriteLine("Resource cost applies to players; monsters do not consume player resources.");
        var cost = ReadInt("Enter resource cost", 0);
        if (!cost.HasValue)
            return null;

        var cooldown = ReadInt("Enter cooldown", SkillDefinitionRules.GetMinimumCooldown(type, stat));
        if (!cooldown.HasValue)
            return null;

        int duration = 0;
        if (type == SkillType.SupportSkill && stat != StatType.Health)
        {
            var value = ReadInt("Enter support duration", 1, cooldown.Value - 1);
            if (!value.HasValue)
                return null;

            duration = value.Value;
        }

        return new EditableValues(name, description, level.Value, power.Value, cost.Value, cooldown.Value,
            target.Value, threat.Value, damage, stat,
            type == SkillType.SupportSkill ? SkillDefinitionRules.GetSupportEffect(target.Value) : null, duration);
    }

    #endregion

    #region Editing

    public void EditSkill()
    {
        var skill = SelectSkill(_skillDao.GetAllNonCoreSkills(), "edit");
        if (skill == null || !TryResolveOwner(skill, out var owner))
            return;

        if (owner.IsCore)
        {
            _outputManager.WriteLine("Skills assigned to core definitions cannot be modified.", ConsoleColor.Yellow);
            return;
        }

        SkillType type = SkillDefinitionRules.GetSkillType(skill);
        var original = EditableValues.From(skill);
        var draft = original;

        // Older custom boss definitions may predate the mandatory boss targeting
        // and threat restriction. Stage a repair without touching the entity.
        if (type == SkillType.BossSkill &&
            (draft.Target != TargetType.SingleEnemy || draft.MinimumThreat != ThreatLevel.Boss))
        {
            draft = draft with { Target = TargetType.SingleEnemy, MinimumThreat = ThreatLevel.Boss };
            _outputManager.WriteLine("Legacy boss targeting and threat restriction corrected in the draft. Save to apply.", ConsoleColor.Yellow);
        }

        var fields = new List<(string Label, Action Edit)>
        {
            ("Name", () => EditText(() => ReadUniqueName("Enter new skill name", skill), v => draft = draft with { Name = v })),
            ("Description", () => EditText(() => ReadRequiredText("Enter new skill description"), v => draft = draft with { Description = v })),
            ("Power (%)", () => EditValue(() => ReadInt("Enter new skill power (%)", 1), v => draft = draft with { Power = v })),
            ("Required level", () => EditValue(() => ReadInt("Enter new required level", 1), v => draft = draft with { RequiredLevel = v })),
            ("Resource cost", () => EditValue(() => ReadInt("Enter new resource cost", 0), v => draft = draft with { Cost = v })),
            ("Cooldown", () =>
            {
                int minimum = SkillDefinitionRules.GetMinimumCooldown(type, draft.StatAffected);
                // Duration must remain strictly below cooldown.
                if (type == SkillType.SupportSkill && draft.StatAffected != StatType.Health)
                {
                    if (draft.Duration == int.MaxValue)
                    {
                        _outputManager.WriteLine("Correct the support duration before changing cooldown.", ConsoleColor.Yellow);
                        return;
                    }
                    minimum = Math.Max(minimum, draft.Duration + 1);
                }
                EditValue(() => ReadInt("Enter new cooldown", minimum), v => draft = draft with { Cooldown = v });
            })
        };

        // Target and support stat form one atomic edit because their compatibility,
        // effect direction, duration and threat restriction depend on each other.
        if (type == SkillType.SupportSkill)
        {
            fields.Add(("Support effect and target", () =>
            {
                var changed = ReadTargetEdit(type, draft);
                if (changed == null)
                    FieldCancelled();
                else
                    draft = changed;
            }));
            fields.Add(("Support duration", () =>
            {
                if (draft.StatAffected == StatType.Health)
                {
                    _outputManager.WriteLine("Healing is instant and has no duration.", ConsoleColor.Yellow);
                    return;
                }

                if (draft.Cooldown < 2)
                {
                    _outputManager.WriteLine("Set cooldown to at least 2 before editing duration.", ConsoleColor.Yellow);
                    return;
                }

                EditValue(() => ReadInt("Enter new support duration", 1, draft.Cooldown - 1), v => draft = draft with { Duration = v });
            }));
        }
        else if (type != SkillType.BossSkill)
        {
            fields.Add(("Target", () =>
            {
                var changed = ReadTargetEdit(type, draft);
                if (changed == null)
                    FieldCancelled();
                else
                    draft = changed;
            }));
        }

        if (type != SkillType.SupportSkill && (SkillDefinitionRules.GetAllowedDamageTypes(type).Length > 1 ||
            !original.DamageType.HasValue || !SkillDefinitionRules.GetAllowedDamageTypes(type).Contains(original.DamageType.Value)))
            fields.Add(("Damage type", () => EditValue(
                () => ReadDamage(type, "Select new damage type"), v => draft = draft with { DamageType = v })));

        if (type != SkillType.BossSkill)
        {
            fields.Add(("Minimum monster threat / caster restriction", () =>
            {
                if (!SkillDefinitionRules.GetAllowedTargets(type).Contains(draft.Target))
                {
                    _outputManager.WriteLine("Correct the target before editing the threat restriction.", ConsoleColor.Yellow);
                    return;
                }

                var restriction = ReadThreatRestriction(type, draft.Target);
                if (restriction == null)
                    FieldCancelled();
                else
                    draft = draft with { MinimumThreat = restriction.Value };
            }));
        }

        while (true)
        {
            _outputManager.WriteLine($"\n=== Editing skill [{original.Name}] (ID: {skill.Id}) ===", ConsoleColor.Cyan);
            _outputManager.WriteLine("Staged values (not saved):");
            DisplayDraft(type, draft, owner);

            for (int i = 0; i < fields.Count; i++)
                _outputManager.WriteLine($"{i + 1}. {fields[i].Label}");

            int saveChoice = fields.Count + 1;
            _outputManager.WriteLine($"{saveChoice}. Save Changes\n0. Back");
            int choice = _inputManager.ReadMenuChoice(saveChoice, allowBack: true);

            if (choice == 0)
            {
                if (draft == original || _inputManager.ConfirmAction($"discarding unsaved changes to [{original.Name}]"))
                    return;
                continue;
            }

            if (choice == saveChoice)
            {
                if (draft == original)
                {
                    _outputManager.WriteLine("No changes to save.");
                    continue;
                }

                // The CLR type, category/discriminator, ownership and runtime state
                // cannot change in this menu. Existing invalid identity must be repaired separately.
                if (!ValidateIdentity(skill) || !ValidateDefinition(type, draft) || !ValidateOwner(type, draft, owner))
                    continue;

                DisplayWarnings(type, draft, owner);

                if (!_inputManager.ConfirmAction($"saving changes to skill [{original.Name}] (ID: {skill.Id})"))
                    continue;

                SaveDefinition(skill, original, draft);
                return;
            }

            fields[choice - 1].Edit();
        }
    }

    private EditableValues? ReadTargetEdit(SkillType type, EditableValues draft)
    {
        var target = ReadTarget(type);
        if (!target.HasValue)
            return null;

        var stat = draft.StatAffected;
        int cooldown = draft.Cooldown;
        int duration = draft.Duration;
        SupportEffectType? effect = draft.SupportEffect;

        if (type == SkillType.SupportSkill)
        {
            stat = ReadSupportStat(target.Value);
            if (!stat.HasValue)
                return null;

            effect = SkillDefinitionRules.GetSupportEffect(target.Value);

            if (stat == StatType.Health)
                duration = 0;
            else
            {
                if (cooldown < 2)
                {
                    var value = ReadInt("Enter cooldown for a timed support effect", 2);
                    if (!value.HasValue)
                        return null;
                    cooldown = value.Value;
                }

                // Preserve the previous duration if still valid; otherwise ask.
                if (duration <= 0 || duration >= cooldown)
                {
                    var value = ReadInt("Enter support duration", 1, cooldown - 1);
                    if (!value.HasValue)
                        return null;
                    duration = value.Value;
                }
            }
        }

        // Preserve an existing restriction where possible, but enforce the target's
        // minimum and clear monster-only restrictions for player-only AoE.
        var previousThreat = draft.MinimumThreat;
        if (previousThreat.HasValue && !Enum.IsDefined(previousThreat.Value))
            previousThreat = null;

        var threat = SkillDefinitionRules.NormalizeThreat(type, target.Value, previousThreat);
        if (threat != draft.MinimumThreat)
            _outputManager.WriteLine($"Minimum monster threat adjusted to {threat?.ToString() ?? "None"} for the selected target.");

        return draft with
        {
            Target = target.Value, StatAffected = stat, SupportEffect = effect,
            Cooldown = cooldown, Duration = duration, MinimumThreat = threat
        };
    }

    private void SaveDefinition(Skill skill, EditableValues original, EditableValues draft)
    {
        try
        {
            draft.ApplyTo(skill);
            _skillDao.UpdateSkill(skill);
        }
        catch (Exception ex)
        {
            // Restore scalar attributes even if the DAO detached the failed entity.
            original.ApplyTo(skill);
            if (!IsExpectedFailure(ex))
                throw;

            _outputManager.WriteLine($"Skill update failed: {ex.Message}", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine($"Skill [{skill.Name}] updated successfully.", ConsoleColor.Green);
    }

    #endregion

    #region Assignment and Unassignment

    public void AssignSkill()
    {
        var skill = SelectSkill(_skillDao.GetUnassignedNonCoreSkills(), "assign");
        if (skill == null)
            return;

        if (SkillDefinitionRules.HasOwner(skill))
        {
            _outputManager.WriteLine("This skill is already assigned. Unassign it before assigning it elsewhere.", ConsoleColor.Yellow);
            return;
        }

        SkillType type = SkillDefinitionRules.GetSkillType(skill);
        var draft = EditableValues.From(skill);
        if (!ValidateIdentity(skill) || !ValidateDefinition(type, draft))
            return;

        // Offer only owner categories that can actually use this definition.
        var kinds = new List<OwnerKind>();
        if (SkillDefinitionRules.CanBePlayerSkill(skill))
            kinds.Add(OwnerKind.Archetype);
        if (SkillDefinitionRules.CanBeMonsterSkill(skill))
            kinds.Add(OwnerKind.Monster);

        var kind = Choose("Assign skill to", kinds.ToArray());
        if (!kind.HasValue)
        {
            AssignmentCancelled();
            return;
        }

        Owner? owner = kind.Value == OwnerKind.Archetype
            ? SelectArchetypeOwner(type, draft)
            : SelectMonsterOwner(type, draft);

        if (owner == null)
        {
            AssignmentCancelled();
            return;
        }

        if (!ValidateOwner(type, draft, owner))
            return;

        _outputManager.WriteLine("\n=== Proposed Assignment ===", ConsoleColor.Cyan);
        DisplayDraft(type, draft, owner);
        DisplayWarnings(type, draft, owner);

        if (!_inputManager.ConfirmAction($"assignment of skill [{skill.Name}] (ID: {skill.Id}) to {owner.Label}"))
        {
            AssignmentCancelled();
            return;
        }

        if (SaveOwner(skill, Owner.None, owner, "assignment"))
            _outputManager.WriteLine($"Skill [{skill.Name}] assigned successfully to {owner.Label}.", ConsoleColor.Green);
    }

    public void UnassignSkill()
    {
        var skill = SelectSkill(_skillDao.GetAllAssignedNonCoreSkills(), "unassign");
        if (skill == null || !TryResolveOwner(skill, out var owner))
            return;

        if (!owner.IsAssigned)
        {
            _outputManager.WriteLine("This skill is already unassigned.", ConsoleColor.Yellow);
            return;
        }

        if (owner.IsCore)
        {
            _outputManager.WriteLine("Skills cannot be removed from core definitions.", ConsoleColor.Yellow);
            return;
        }

        if (!ValidateIdentity(skill) || !ValidateDefinition(SkillDefinitionRules.GetSkillType(skill), EditableValues.From(skill)))
            return;

        _outputManager.WriteLine($"Skill [{skill.Name}] (ID: {skill.Id}) is assigned to {owner.Label}.");
        if (SkillDefinitionRules.CanBeMonsterSkill(skill))
            _outputManager.WriteLine("Warning: Unassigned skills may become eligible for random monster skill generation.", ConsoleColor.Yellow);

        if (!_inputManager.ConfirmAction($"unassignment of skill [{skill.Name}] (ID: {skill.Id}) from {owner.Label}"))
        {
            _outputManager.WriteLine("Skill unassignment cancelled. Assignment retained.");
            return;
        }

        if (SaveOwner(skill, owner, Owner.None, "unassignment"))
            _outputManager.WriteLine($"Skill [{skill.Name}] unassigned successfully.", ConsoleColor.Green);
    }

    private Owner? SelectArchetypeOwner(SkillType type, EditableValues draft)
    {
        var archetypes = _archetypeDao.GetAllNonCoreArchetypes()
            .Where(a => a is { IsCore: false, Id: > 0 } && OwnerError(type, draft, new Owner(a, null)) == null)
            .ToList();

        if (archetypes.Count == 0)
        {
            _outputManager.WriteLine("No compatible custom archetypes available.", ConsoleColor.Yellow);
            return null;
        }

        var selected = _inputManager.Selector(archetypes, ColorfulToStringHelper.ArchetypeToString,
            $"Select an archetype for [{draft.Name}]", ColorfulToStringHelper.GetArchetypeColor);

        if (selected == null)
            return null;

        if (selected.IsCore || !archetypes.Any(a => ReferenceEquals(a, selected)))
        {
            _outputManager.WriteLine("The selected archetype is not eligible for assignment.", ConsoleColor.Yellow);
            return null;
        }

        return new Owner(selected, null);
    }

    private Owner? SelectMonsterOwner(SkillType type, EditableValues draft)
    {
        var monsters = _monsterDao.GetAllNonCoreMonsters()
            .Where(m => m is { IsCore: false, Id: > 0 } && OwnerError(type, draft, new Owner(null, m)) == null)
            .ToList();

        if (monsters.Count == 0)
        {
            _outputManager.WriteLine("No compatible custom monsters available.", ConsoleColor.Yellow);
            return null;
        }

        var selected = _inputManager.Selector(monsters, ColorfulToStringHelper.MonsterToString,
            $"Select a monster for [{draft.Name}]", ColorfulToStringHelper.GetMonsterColor);

        if (selected == null)
            return null;

        if (selected.IsCore || !monsters.Any(m => ReferenceEquals(m, selected)))
        {
            _outputManager.WriteLine("The selected monster is not eligible for assignment.", ConsoleColor.Yellow);
            return null;
        }

        return new Owner(null, selected);
    }

    private bool SaveOwner(Skill skill, Owner original, Owner proposed, string action)
    {
        // Keep FK and navigation changes together. EF handles inverse fixup on
        // successful writes. Capture membership in case fixup runs before a failure.
        int? archetypeId = skill.ArchetypeId;
        int? monsterId = skill.MonsterId;
        var archetype = skill.Archetype;
        var monster = skill.Monster;

        var affectedCollections = new ICollection<Skill>?[] { original.Archetype?.Skills, original.Monster?.Skills,
            proposed.Archetype?.Skills, proposed.Monster?.Skills }
            .OfType<ICollection<Skill>>().Distinct<ICollection<Skill>>(ReferenceEqualityComparer.Instance)
            .Select(collection => (Collection: collection,
                Index: collection.ToList().FindIndex(s => ReferenceEquals(s, skill))))
            .ToArray();

        try
        {
            skill.Archetype = proposed.Archetype;
            skill.ArchetypeId = proposed.Archetype?.Id;
            skill.Monster = proposed.Monster;
            skill.MonsterId = proposed.Monster?.Id;
            _skillDao.UpdateSkill(skill);
            return true;
        }
        catch (Exception ex)
        {
            skill.Archetype = archetype;
            skill.ArchetypeId = archetypeId;
            skill.Monster = monster;
            skill.MonsterId = monsterId;

            foreach (var (collection, index) in affectedCollections)
            {
                var existing = collection.FirstOrDefault(s => ReferenceEquals(s, skill));
                if (existing != null)
                    collection.Remove(existing);

                if (index >= 0)
                {
                    if (collection is IList<Skill> list)
                        list.Insert(Math.Min(index, list.Count), skill);
                    else
                        collection.Add(skill);
                }
            }

            if (!IsExpectedFailure(ex))
                throw;

            _outputManager.WriteLine($"Skill {action} failed: {ex.Message}", ConsoleColor.Red);
            return false;
        }
    }

    #endregion

    #region Deletion

    public void DeleteSkill()
    {
        var skill = SelectSkill(_skillDao.GetAllNonCoreSkills(), "delete");
        if (skill == null)
            return;

        if (SkillDefinitionRules.HasOwner(skill))
        {
            _outputManager.WriteLine("Assigned skills cannot be deleted. Unassign this skill first.", ConsoleColor.Yellow);
            return;
        }

        _outputManager.WriteLine(ColorfulToStringHelper.SkillToString(skill), ColorfulToStringHelper.GetSkillColor(skill));
        _outputManager.WriteLine($"Skill ID: {skill.Id}");

        if (!_inputManager.ConfirmAction($"deletion of skill [{skill.Name}] (ID: {skill.Id})"))
        {
            _outputManager.WriteLine("Skill deletion cancelled. No skill was deleted.");
            return;
        }

        try
        {
            _skillDao.DeleteSkill(skill);
            _outputManager.WriteLine($"Skill [{skill.Name}] deleted successfully.", ConsoleColor.Green);
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _outputManager.WriteLine($"Skill deletion failed: {ex.Message}", ConsoleColor.Red);
        }
    }

    #endregion

    #region Selection and Ownership Validation

    private Skill? SelectSkill(List<Skill> skills, string action)
    {
        var available = skills.Where(s => !s.IsCore).ToList();
        if (available.Count == 0)
        {
            _outputManager.WriteLine($"No skills available to {action}.", ConsoleColor.Yellow);
            return null;
        }

        var skill = _inputManager.Selector(available, ColorfulToStringHelper.SkillToString,
            $"Select a skill to {action}", ColorfulToStringHelper.GetSkillColor);

        if (skill == null)
        {
            _outputManager.WriteLine("Skill selection cancelled.");
            return null;
        }

        if (skill.IsCore)
        {
            _outputManager.WriteLine("Core game skills cannot be modified.", ConsoleColor.Yellow);
            return null;
        }

        if (skill.Id <= 0 || !available.Any(s => ReferenceEquals(s, skill)))
        {
            _outputManager.WriteLine("The selected skill is not an eligible persisted definition.", ConsoleColor.Yellow);
            return null;
        }

        return skill;
    }

    private bool TryResolveOwner(Skill skill, out Owner owner)
    {
        owner = Owner.None;
        var error = SkillDefinitionRules.GetOwnershipError(skill);

        if (error != null)
        {
            _outputManager.WriteLine(error, ConsoleColor.Yellow);
            return false;
        }

        // Resolve the owner by ID, including core rows, even if the
        // navigation was not loaded with the skill.
        if ((skill.ArchetypeId ?? skill.Archetype?.Id) is int archetypeId)
        {
            var archetype = _archetypeDao.GetAllArchetypes().SingleOrDefault(a => a.Id == archetypeId);
            if (archetype == null)
                return InvalidOwner();

            owner = new Owner(archetype, null);
        }
        else if ((skill.MonsterId ?? skill.Monster?.Id) is int monsterId)
        {
            var monster = _monsterDao.GetAllMonsters().SingleOrDefault(m => m.Id == monsterId);
            if (monster == null)
                return InvalidOwner();

            owner = new Owner(null, monster);
        }

        return true;
    }

    private bool InvalidOwner()
    {
        _outputManager.WriteLine("The existing skill assignment could not be resolved. No changes were made.", ConsoleColor.Yellow);
        return false;
    }

    private bool ValidateOwner(SkillType type, EditableValues draft, Owner owner)
    {
        var error = OwnerError(type, draft, owner);
        if (error == null)
            return true;

        _outputManager.WriteLine(error, ConsoleColor.Yellow);
        return false;
    }

    private static string? OwnerError(SkillType type, EditableValues draft, Owner owner) =>
        SkillDefinitionRules.GetAdministrativeOwnerError(draft.ToSkill(type), owner.Archetype, owner.Monster);

    #endregion

    #region Definition Rules

    private bool ValidateIdentity(Skill skill)
    {
        var error = SkillDefinitionRules.GetIdentityError(skill);
        if (error == null)
            return true;

        _outputManager.WriteLine(error, ConsoleColor.Yellow);
        return false;
    }

    private bool ValidateDefinition(SkillType type, EditableValues draft)
    {
        var error = SkillDefinitionRules.GetDefinitionError(draft.ToSkill(type));
        if (error == null)
            return true;

        _outputManager.WriteLine(error, ConsoleColor.Yellow);
        return false;
    }

    private DamageType? ReadDamage(SkillType type, string prompt = "Select skill damage type")
    {
        var options = SkillDefinitionRules.GetAllowedDamageTypes(type);
        if (options.Length == 1)
        {
            _outputManager.WriteLine($"Damage type: {options[0]} (fixed for this skill class).");
            return options[0];
        }

        return Choose(prompt, options);
    }

    private TargetType? ReadTarget(SkillType type)
    {
        var options = SkillDefinitionRules.GetAllowedTargets(type);
        if (type == SkillType.BossSkill)
        {
            _outputManager.WriteLine("Boss skills always target a single enemy.");
            return options.Single();
        }

        return Choose("Select skill target", options);
    }

    private StatType? ReadSupportStat(TargetType target) =>
        Choose("Select support stat", SkillDefinitionRules.GetAllowedSupportStats(target));

    private ThreatSelection? ReadThreatRestriction(SkillType type, TargetType target)
    {
        var options = SkillDefinitionRules.GetAllowedThreatRestrictions(type, target);

        if (type == SkillType.BossSkill)
        {
            _outputManager.WriteLine("Boss skills are restricted to Boss threat.");
            return new ThreatSelection(options.Single());
        }

        if (target == TargetType.AllEnemies)
        {
            _outputManager.WriteLine("All-enemy skills are player-only in the current single-player combat system.");
            return new ThreatSelection(options.Single());
        }

        _outputManager.WriteLine("\nSelect caster restriction / minimum monster threat", ConsoleColor.Cyan);
        for (int i = 0; i < options.Length; i++)
            _outputManager.WriteLine($"{i + 1}. {(options[i].HasValue ? $"Monster only: {options[i]} or higher" : "No monster threat restriction")}");
        _outputManager.WriteLine("0. Cancel");

        int choice = _inputManager.ReadMenuChoice(options.Length, allowBack: true);
        return choice == 0 ? null : new ThreatSelection(options[choice - 1]);
    }

    #endregion

    #region Display and Input

    private void ExplainPower(SkillType type, StatType? stat)
    {
        var meaning = type != SkillType.SupportSkill ? "percentage of the caster's offensive stat (100% = base offensive stat)." :
            stat == StatType.Health ? "percentage of the target's maximum health restored." :
            "percentage of the target's base stat modified.";
        _outputManager.WriteLine($"Power is a {meaning}");
        _outputManager.WriteLine("Level, cost and cooldown are configured independently; changing power does not recalculate them.");
    }

    private void DisplayDraft(SkillType type, EditableValues draft, Owner owner)
    {
        _outputManager.WriteLine($"[{draft.Name}] - {draft.Description}");
        _outputManager.WriteLine($"Type: {type} (read-only), Category: {SkillDefinitionRules.GetCategory(type)} (read-only)");
        _outputManager.WriteLine($"Required level: {draft.RequiredLevel}, Power: {draft.Power}%, Resource cost: {draft.Cost}, Cooldown: {draft.Cooldown}");
        _outputManager.WriteLine($"Target: {draft.Target}, Minimum monster threat: {draft.MinimumThreat?.ToString() ?? "None"}");
        _outputManager.WriteLine(type == SkillType.SupportSkill
            ? $"Stat: {draft.StatAffected}, Effect: {draft.SupportEffect}, Duration: {draft.Duration}"
            : $"Damage type: {draft.DamageType}");

        _outputManager.WriteLine($"Assignment: {owner.Label}");
    }

    private void DisplayWarnings(SkillType type, EditableValues draft, Owner owner)
    {
        if (draft.RequiredLevel > 20)
            _outputManager.WriteLine("Warning: Required level exceeds the current maximum campaign level (20).", ConsoleColor.Yellow);

        if (draft.Cooldown == 0)
            _outputManager.WriteLine("Warning: This skill has no cooldown.", ConsoleColor.Yellow);

        if (type == SkillType.SupportSkill && draft.Power > 100)
            _outputManager.WriteLine("Warning: Support power exceeds 100%. Healing and stat modifiers are still limited by combat rules.", ConsoleColor.Yellow);

        if (owner.Archetype is { } archetype && draft.Cost > archetype.MaxResource)
            _outputManager.WriteLine("Warning: Resource cost exceeds the archetype's starting capacity. It may become usable after progression.", ConsoleColor.Yellow);

        if (owner.Monster is { } monster && draft.RequiredLevel > monster.Level)
            _outputManager.WriteLine("Warning: The skill's required level exceeds the monster's minimum spawn level. It is only eligible at a sufficient generated level.", ConsoleColor.Yellow);

        if (!owner.IsAssigned && SkillDefinitionRules.CanBeMonsterSkill(draft.ToSkill(type)))
            _outputManager.WriteLine("Warning: Unassigned skills may become eligible for random monster skill generation. Assign skills intended only for a player archetype as soon as possible.", ConsoleColor.Yellow);
    }

    private T? Choose<T>(string prompt, IReadOnlyList<T> options) where T : struct, Enum
    {
        if (options.Count == 0)
            return null;

        _outputManager.WriteLine($"\n{prompt}", ConsoleColor.Cyan);
        for (int i = 0; i < options.Count; i++)
            _outputManager.WriteLine($"{i + 1}. {options[i]}");
        _outputManager.WriteLine("0. Cancel");

        int choice = _inputManager.ReadMenuChoice(options.Count, allowBack: true);
        return choice == 0 ? null : options[choice - 1];
    }

    private int? ReadInt(string prompt, int min, int max = int.MaxValue)
    {
        while (true)
        {
            var input = _inputManager.ReadOptionalString(prompt);
            if (input == null)
                return null;
            if (int.TryParse(input, NumberStyles.Integer, CultureInfo.CurrentCulture, out int value) &&
                value >= min && value <= max)
                return value;

            _outputManager.WriteLine($"Invalid input. Enter an integer between {min} and {max}.", ConsoleColor.Yellow);
        }
    }

    private string? ReadUniqueName(string prompt, Skill? selected = null)
    {
        while (true)
        {
            var name = ReadRequiredText(prompt);
            if (name == null)
                return null;

            // Existing seeded names may overlap. Retaining one's own name is allowed.
            if (selected != null && string.Equals(selected.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase))
                return name;

            bool duplicate = _skillDao.GetAllSkills().Any(s => s.Id != selected?.Id &&
                string.Equals(s.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase));
            if (!duplicate)
                return name;

            _outputManager.WriteLine($"A skill named [{name}] already exists. Please enter a different name.", ConsoleColor.Yellow);
        }
    }

    private string? ReadRequiredText(string prompt)
    {
        while (true)
        {
            var input = _inputManager.ReadOptionalString(prompt);
            if (input == null)
                return null;

            var value = input.Trim();
            if (value.Length > 0)
                return value;

            _outputManager.WriteLine("Invalid input. Enter nonempty text.", ConsoleColor.Yellow);
        }
    }

    private void EditText(Func<string?> read, Action<string> apply)
    {
        var value = read();
        if (value == null)
            FieldCancelled();
        else
            apply(value);
    }

    private void EditValue<T>(Func<T?> read, Action<T> apply) where T : struct
    {
        var value = read();
        if (value.HasValue)
            apply(value.Value);
        else
            FieldCancelled();
    }

    private static bool IsExpectedFailure(Exception ex) =>
        ex is ArgumentException or InvalidOperationException or OverflowException;

    private void FieldCancelled() => _outputManager.WriteLine("Field edit cancelled. Previous value retained.");
    private void CreationCancelled() => _outputManager.WriteLine("Skill creation cancelled. No skill was created.");
    private void AssignmentCancelled() => _outputManager.WriteLine("Skill assignment cancelled. No assignment was made.");

    #endregion

    #region Staged Values

    private enum OwnerKind { Archetype, Monster }

    private sealed record ThreatSelection(ThreatLevel? Value);

    private sealed record Owner(Archetype? Archetype, Monster? Monster)
    {
        public static Owner None { get; } = new(null, null);
        public bool IsAssigned => Archetype != null || Monster != null;
        public bool IsCore => Archetype?.IsCore == true || Monster?.IsCore == true;
        public string Label => Archetype != null ? $"archetype [{Archetype.Name}] (ID: {Archetype.Id})" :
            Monster != null ? $"monster [{Monster.Name}] (ID: {Monster.Id})" : "Unassigned";
    }

    // Only user-editable definition values cross the staging boundary. Do not
    // copy identity, type, category, core flag, owner, cooldown state or boss phase.
    private sealed record EditableValues(string Name, string Description, int RequiredLevel,
        int Power, int Cost, int Cooldown, TargetType Target, ThreatLevel? MinimumThreat,
        DamageType? DamageType, StatType? StatAffected, SupportEffectType? SupportEffect, int Duration)
    {
        public static EditableValues From(Skill skill) => new(skill.Name, skill.Description, skill.RequiredLevel,
            skill.Power, skill.Cost, skill.Cooldown, skill.TargetType, skill.MinimumThreatLevel,
            (skill as DamageSkill)?.DamageType, (skill as SupportSkill)?.StatAffected,
            (skill as SupportSkill)?.SupportEffect, (skill as SupportSkill)?.Duration ?? 0);

        // Build an untracked, ownerless definition for shared validation and creation.
        public Skill ToSkill(SkillType type)
        {
            var skill = SkillDefinitionRules.Create(type);
            ApplyTo(skill);
            return skill;
        }

        public void ApplyTo(Skill skill)
        {
            skill.Name = Name;
            skill.Description = Description;
            skill.RequiredLevel = RequiredLevel;
            skill.Power = Power;
            skill.Cost = Cost;
            skill.Cooldown = Cooldown;
            skill.TargetType = Target;
            skill.MinimumThreatLevel = MinimumThreat;

            if (skill is DamageSkill damage)
                damage.DamageType = DamageType!.Value;
            if (skill is SupportSkill support)
            {
                support.StatAffected = StatAffected!.Value;
                support.SupportEffect = SupportEffect!.Value;
                support.Duration = Duration;
            }
        }
    }

    #endregion
}