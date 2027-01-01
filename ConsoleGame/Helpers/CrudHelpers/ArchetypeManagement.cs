using System.Globalization;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Helpers.CrudHelpers;

public class ArchetypeManagement(IInputManager inputManager, IOutputManager outputManager, IArchetypeDao archetypeDao)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IArchetypeDao _archetypeDao = archetypeDao ?? throw new ArgumentNullException(nameof(archetypeDao));

    // HealthProgressionCalculator initially calculates Round(HealthBase * 1.5) + 10.
    private const int MaximumHealthBase = (int)(((long)int.MaxValue - 10) * 2 / 3);

    // GameContext maps combat bonuses and speed to decimal(5,2).
    private const decimal MaximumBaseStat = 999.99M;

    private enum GrowthPriority
    {
        Damage,
        Defense,
        Resistance,
        Speed,
        ResourceCapacity,
        ResourceRecovery
    }

    public void CreateArchetype()
    {
        var type = _inputManager.GetOptionalEnumChoice<ArchetypeType>("Select archetype type to create");

        if (type == null)
        {
            CreationCancelled();
            return;
        }

        var draft = ReadNewArchetype(type.Value);

        if (draft == null)
        {
            CreationCancelled();
            return;
        }

        _outputManager.WriteLine("\n=== Proposed Archetype ===", ConsoleColor.Cyan);
        DisplayDraft(draft, type.Value);
        DisplayWarnings(draft, assignedSkillCount: 0);

        if (!_inputManager.ConfirmAction($"creation of archetype [{draft.Name}]"))
        {
            CreationCancelled();
            return;
        }

        var archetype = new Archetype(draft.MaxResource, draft.RecoveryRate)
        {
            ArchetypeType = type.Value,
            IsCore = false
        };

        draft.ApplyTo(archetype);

        try
        {
            _archetypeDao.AddArchetype(archetype);
            _outputManager.WriteLine($"Archetype [{archetype.Name}] created successfully.", ConsoleColor.Green);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            _outputManager.WriteLine($"Archetype creation failed: {ex.Message}", ConsoleColor.Red);
        }
    }

    private EditableValues? ReadNewArchetype(ArchetypeType type)
    {
        var name = ReadUniqueName("Enter archetype name");
        if (name == null)
            return null;

        var description = ReadRequiredText("Enter archetype description");
        if (description == null)
            return null;

        var suggestedResourceName = type switch
        {
            ArchetypeType.Martial => "Stamina",
            ArchetypeType.Magical => "Mana",
            ArchetypeType.Hybrid => "Energy",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        _outputManager.WriteLine($"Suggested resource name: {suggestedResourceName}. You may enter a custom name.");

        var resourceName = ReadRequiredText("Enter resource name");
        if (resourceName == null)
            return null;

        _outputManager.WriteLine("\n=== Starting Attributes ===", ConsoleColor.Cyan);

        var health = ReadOptionalInt("Enter health base", 2, MaximumHealthBase);
        if (health == null)
            return null;

        decimal attackBonus = 0M;
        decimal magicBonus = 0M;

        if (type is ArchetypeType.Martial or ArchetypeType.Hybrid)
        {
            var attack = ReadOptionalStat("Enter attack bonus");
            if (attack == null)
                return null;

            attackBonus = attack.Value;
        }

        if (type is ArchetypeType.Magical or ArchetypeType.Hybrid)
        {
            var magic = ReadOptionalStat("Enter magic bonus");
            if (magic == null)
                return null;

            magicBonus = magic.Value;
        }

        var defense = ReadOptionalStat("Enter defense bonus");
        if (defense == null)
            return null;

        var resistance = ReadOptionalStat("Enter resistance bonus");
        if (resistance == null)
            return null;

        var speed = ReadOptionalStat("Enter speed");
        if (speed == null)
            return null;

        _outputManager.WriteLine("\n=== Starting Resources ===", ConsoleColor.Cyan);

        var maxResource = ReadOptionalInt("Enter max resource capacity", 0);
        if (maxResource == null)
            return null;

        var recovery = ReadOptionalInt("Enter resource recovery", 0);
        if (recovery == null)
            return null;

        var priorities = GetStatPriorities();
        if (priorities == null)
            return null;

        var draft = new EditableValues(
            name, description, resourceName, health.Value,
            attackBonus, magicBonus, defense.Value, resistance.Value, speed.Value,
            maxResource.Value, recovery.Value,
            AttackMultiplier: 0M, MagicMultiplier: 0M, DefenseMultiplier: 0M,
            ResistanceMultiplier: 0M, SpeedMultiplier: 0M, ResourceMultiplier: 0M, RecoveryGrowth: 0M);

        return ApplyPriorities(draft, type, priorities);
    }

    public void EditArchetype()
    {
        var archetype = SelectArchetype("edit");
        if (archetype == null)
            return;

        // Stage only editable definition values. The tracked archetype and its
        // skill relationships remain unchanged until saving is confirmed.
        var original = EditableValues.From(archetype);
        var draft = original;

        var fields = new List<(string Label, Action Edit)>
        {
            ("Name", () => EditText(() => ReadUniqueName("Enter new name", archetype.Id),
                value => draft = draft with { Name = value })),
            ("Description", () => EditText(() => ReadRequiredText("Enter new description"),
                value => draft = draft with { Description = value })),
            ("Resource name", () => EditText(() => ReadRequiredText("Enter new resource name"),
                value => draft = draft with { ResourceName = value })),
            ("Health base", () => EditField(() => ReadOptionalInt("Enter new health base", 2, MaximumHealthBase),
                value => draft = draft with { HealthBase = value })),
            ("Speed", () => EditField(() => ReadOptionalStat("Enter new speed"),
                value => draft = draft with { Speed = value }))
        };

        if (archetype.ArchetypeType is ArchetypeType.Martial or ArchetypeType.Hybrid)
            fields.Add(("Attack bonus", () => EditField(() => ReadOptionalStat("Enter new attack bonus"),
                value => draft = draft with { AttackBonus = value })));

        if (archetype.ArchetypeType is ArchetypeType.Magical or ArchetypeType.Hybrid)
            fields.Add(("Magic bonus", () => EditField(() => ReadOptionalStat("Enter new magic bonus"),
                value => draft = draft with { MagicBonus = value })));

        fields.AddRange(
        [
            ("Defense bonus", () => EditField(() => ReadOptionalStat("Enter new defense bonus"),
                value => draft = draft with { DefenseBonus = value })),
            ("Resistance bonus", () => EditField(() => ReadOptionalStat("Enter new resistance bonus"),
                value => draft = draft with { ResistanceBonus = value })),
            ("Max resource", () => EditField(() => ReadOptionalInt("Enter new max resource", 0),
                value => draft = draft with { MaxResource = value })),
            ("Resource recovery", () => EditField(() => ReadOptionalInt("Enter new resource recovery", 0),
                value => draft = draft with { RecoveryRate = value })),
            ("Stat growth priorities", () =>
            {
                var priorities = GetStatPriorities();

                if (priorities == null)
                {
                    FieldCancelled();
                    return;
                }

                draft = ApplyPriorities(draft, archetype.ArchetypeType, priorities);
            })
        ]);

        while (true)
        {
            _outputManager.WriteLine($"\n=== Editing archetype [{original.Name}] (ID: {archetype.Id}) ===", ConsoleColor.Cyan);
            _outputManager.WriteLine("Staged values (not saved):");
            DisplayDraft(draft, archetype.ArchetypeType);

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

                DisplayWarnings(draft, archetype.Skills.Count);

                if (!_inputManager.ConfirmAction($"saving changes to archetype [{original.Name}] (ID: {archetype.Id})"))
                    continue;

                SaveChanges(archetype, original, draft);
                return;
            }

            fields[choice - 1].Edit();
        }
    }

    private void SaveChanges(Archetype archetype, EditableValues original, EditableValues draft)
    {
        // SetMaxResource can clamp CurrentResource even though it is not persisted.
        int originalCurrentResource = archetype.CurrentResource;

        try
        {
            draft.ApplyTo(archetype);
            _archetypeDao.UpdateArchetype(archetype);
        }
        catch (Exception ex)
        {
            original.ApplyTo(archetype);

            // Restore the exact runtime resource value after restoring its original capacity.
            archetype.InitializeResource();
            archetype.UseResource(archetype.MaxResource - originalCurrentResource);

            if (ex is ArgumentException or InvalidOperationException or OverflowException)
            {
                _outputManager.WriteLine($"Archetype update failed: {ex.Message}", ConsoleColor.Red);
                return;
            }

            throw;
        }

        _outputManager.WriteLine($"Archetype [{archetype.Name}] updated successfully.", ConsoleColor.Green);
    }

    public void DeleteArchetype()
    {
        var archetype = SelectArchetype("delete");
        if (archetype == null)
            return;

        _outputManager.WriteLine(
            ColorfulToStringHelper.ArchetypeToString(archetype),
            ColorfulToStringHelper.GetArchetypeColor(archetype));

        // Deleting this archetype would indirectly modify protected skill definitions.
        if (archetype.Skills.Any(skill => skill.IsCore))
        {
            _outputManager.WriteLine(
                "Archetypes with assigned core skills cannot be deleted.",
                ConsoleColor.Yellow);

            return;
        }

        _outputManager.WriteLine(
            "Archetypes assigned to players cannot be deleted.",
            ConsoleColor.Yellow);

        if (archetype.Skills.Count > 0)
            _outputManager.WriteLine(
                $"Warning: {archetype.Skills.Count} assigned skill(s) will become unassigned if deletion succeeds.",
                ConsoleColor.Yellow);

        if (!_inputManager.ConfirmAction($"deletion of archetype [{archetype.Name}] (ID: {archetype.Id})"))
        {
            _outputManager.WriteLine("Archetype deletion cancelled. No archetype was deleted.");
            return;
        }

        try
        {
            // The DAO and configured relationship behavior enforce Step 15.
            // Do not remove player references or skills in the management layer.
            _archetypeDao.DeleteArchetype(archetype);

            _outputManager.WriteLine(
                $"Archetype [{archetype.Name}] deleted successfully.",
                ConsoleColor.Green);
        }
        catch (InvalidOperationException ex)
        {
            _outputManager.WriteLine(
                $"Archetype deletion failed: {ex.Message}",
                ConsoleColor.Red);
        }
    }

    private Archetype? SelectArchetype(string action)
    {
        var archetypes = _archetypeDao.GetAllNonCoreArchetypes();

        if (archetypes.Count == 0)
        {
            _outputManager.WriteLine($"No archetypes available to {action}.", ConsoleColor.Yellow);
            return null;
        }

        var archetype = _inputManager.Selector(archetypes, ColorfulToStringHelper.ArchetypeToString,
            $"Select an archetype to {action}", ColorfulToStringHelper.GetArchetypeColor);

        if (archetype == null)
        {
            _outputManager.WriteLine("Archetype selection cancelled.");
            return null;
        }

        if (archetype.IsCore)
        {
            _outputManager.WriteLine("Core archetypes cannot be modified.", ConsoleColor.Yellow);
            return null;
        }

        return archetype;
    }

    private GrowthPriority[]? GetStatPriorities()
    {
        var remaining = Enum.GetValues<GrowthPriority>().ToList();
        var selected = new List<GrowthPriority>(remaining.Count);
        int total = remaining.Count;

        _outputManager.WriteLine("\n=== Stat Growth Priorities ===", ConsoleColor.Cyan);
        _outputManager.WriteLine("Rank growth attributes from most important to least important.");
        _outputManager.WriteLine("The highest priority receives 0.6 growth and the lowest receives 0.1.");
        _outputManager.WriteLine("Starting resource recovery is configured independently.");

        while (remaining.Count > 0)
        {
            _outputManager.WriteLine($"\nSelect priority {selected.Count + 1} of {total} (most important first).", ConsoleColor.Cyan);

            if (selected.Count > 0)
                _outputManager.WriteLine($"Selected: {string.Join(" > ", selected.Select(GetPriorityLabel))}");

            for (int i = 0; i < remaining.Count; i++)
                _outputManager.WriteLine($"{i + 1}. {GetPriorityLabel(remaining[i])}");

            _outputManager.WriteLine("0. Cancel");

            int choice = _inputManager.ReadMenuChoice(remaining.Count, allowBack: true);
            if (choice == 0)
                return null;

            // Remove each selected category. It cannot be selected again.
            int index = choice - 1;
            selected.Add(remaining[index]);
            remaining.RemoveAt(index);
        }

        return selected.ToArray();
    }

    private static string GetPriorityLabel(GrowthPriority priority) => priority switch
    {
        GrowthPriority.Damage => "Damage growth",
        GrowthPriority.Defense => "Defense growth",
        GrowthPriority.Resistance => "Resistance growth",
        GrowthPriority.Speed => "Speed growth",
        GrowthPriority.ResourceCapacity => "Resource capacity growth",
        GrowthPriority.ResourceRecovery => "Resource recovery growth",
        _ => throw new ArgumentOutOfRangeException(nameof(priority), priority, null)
    };

    private static EditableValues ApplyPriorities(EditableValues draft, ArchetypeType type, GrowthPriority[] priorities)
    {
        // The ranking is complete before any staged values change. Independent
        // resource capacity and recovery growth use the same 0.1?0.6 scale.
        // Never alter the separately entered starting RecoveryRate here.
        for (int i = 0; i < priorities.Length; i++)
        {
            decimal multiplier = (priorities.Length - i) / 10M;

            draft = priorities[i] switch
            {
                GrowthPriority.Damage => type switch
                {
                    ArchetypeType.Martial => draft with { AttackMultiplier = multiplier },
                    ArchetypeType.Magical => draft with { MagicMultiplier = multiplier },
                    ArchetypeType.Hybrid => draft with { AttackMultiplier = multiplier, MagicMultiplier = multiplier },
                    _ => throw new InvalidOperationException($"Unsupported archetype type: {type}.")
                },
                GrowthPriority.Defense => draft with { DefenseMultiplier = multiplier },
                GrowthPriority.Resistance => draft with { ResistanceMultiplier = multiplier },
                GrowthPriority.Speed => draft with { SpeedMultiplier = multiplier },
                GrowthPriority.ResourceCapacity => draft with { ResourceMultiplier = multiplier },
                GrowthPriority.ResourceRecovery => draft with { RecoveryGrowth = multiplier },
                _ => throw new InvalidOperationException("Invalid stat growth priority.")
            };
        }

        return draft;
    }

    private string? ReadUniqueName(string prompt, int? existingArchetypeId = null)
    {
        while (true)
        {
            var name = ReadRequiredText(prompt);
            if (name == null)
                return null;

            // Include core archetypes in the duplicate check. When editing, the
            // selected archetype may retain its own name (including a case-only change).
            bool duplicate = _archetypeDao.GetAllArchetypes().Any(archetype =>
                archetype.Id != existingArchetypeId &&
                string.Equals(archetype.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase));

            if (!duplicate)
                return name;

            _outputManager.WriteLine($"An archetype named [{name}] already exists. Please enter a different name.", ConsoleColor.Yellow);
        }
    }

    private void DisplayDraft(EditableValues draft, ArchetypeType type)
    {
        _outputManager.WriteLine($"[{draft.Name}] ({type}) - {draft.Description}");

        _outputManager.WriteLine("\nStarting attributes:", ConsoleColor.Cyan);
        _outputManager.WriteLine($"Health base: {draft.HealthBase}");
        _outputManager.WriteLine($"Attack: {draft.AttackBonus:0.00}, Magic: {draft.MagicBonus:0.00}");
        _outputManager.WriteLine($"Defense: {draft.DefenseBonus:0.00}, Resistance: {draft.ResistanceBonus:0.00}, Speed: {draft.Speed:0.00}");

        _outputManager.WriteLine("\nStarting resources:", ConsoleColor.Cyan);
        _outputManager.WriteLine($"{draft.ResourceName} capacity: {draft.MaxResource}");
        _outputManager.WriteLine($"{draft.ResourceName} recovery: {draft.RecoveryRate}");

        _outputManager.WriteLine("\nGrowth multipliers:", ConsoleColor.Cyan);
        _outputManager.WriteLine($"Attack: {draft.AttackMultiplier:0.00}, Magic: {draft.MagicMultiplier:0.00}");
        _outputManager.WriteLine($"Defense: {draft.DefenseMultiplier:0.00}, Resistance: {draft.ResistanceMultiplier:0.00}, Speed: {draft.SpeedMultiplier:0.00}");
        _outputManager.WriteLine($"{draft.ResourceName} capacity: {draft.ResourceMultiplier:0.00}, {draft.ResourceName} recovery: {draft.RecoveryGrowth:0.00}");
    }

    private void DisplayWarnings(EditableValues draft, int assignedSkillCount)
    {
        if (draft.MaxResource == 0)
            _outputManager.WriteLine("Warning: Maximum resource is zero. Skills with a resource cost cannot be used initially.", ConsoleColor.Yellow);

        if (draft.RecoveryRate > draft.MaxResource)
            _outputManager.WriteLine("Warning: Starting resource recovery exceeds maximum resource capacity.", ConsoleColor.Yellow);

        if (draft.RecoveryRate > draft.MaxResource / 3)
            _outputManager.WriteLine("Warning: Level-up caps recovery at one-third of the new maximum resource capacity.", ConsoleColor.Yellow);

        if (assignedSkillCount == 0)
            _outputManager.WriteLine("Warning: No skills have been assigned to this archetype. Skills can be assigned through skill administration.", ConsoleColor.Yellow);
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

    private int? ReadOptionalInt(string prompt, int min, int max = int.MaxValue)
    {
        while (true)
        {
            var input = _inputManager.ReadOptionalString(prompt);
            if (input == null)
                return null;

            if (int.TryParse(input, NumberStyles.Integer, CultureInfo.CurrentCulture, out int value) && value >= min && value <= max)
                return value;

            _outputManager.WriteLine($"Invalid input. Enter an integer between {min} and {max}.", ConsoleColor.Yellow);
        }
    }

    private decimal? ReadOptionalStat(string prompt)
    {
        while (true)
        {
            var input = _inputManager.ReadOptionalString(prompt);
            if (input == null)
                return null;

            if (decimal.TryParse(input, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal value) &&
                value >= 0M && value <= MaximumBaseStat && value == Math.Round(value, 2))
                return value;

            _outputManager.WriteLine($"Invalid input. Enter a nonnegative value up to {MaximumBaseStat} with at most two decimal places.", ConsoleColor.Yellow);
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

    private void EditField<T>(Func<T?> read, Action<T> apply) where T : struct
    {
        var value = read();

        if (value.HasValue)
            apply(value.Value);
        else
            FieldCancelled();
    }

    private void FieldCancelled() =>
        _outputManager.WriteLine("Field edit cancelled. Previous value retained.");

    private void CreationCancelled() =>
        _outputManager.WriteLine("Archetype creation cancelled. No archetype was created.");

    private sealed record EditableValues(string Name, string Description, string ResourceName, int HealthBase, decimal AttackBonus,
        decimal MagicBonus, decimal DefenseBonus, decimal ResistanceBonus, decimal Speed, int MaxResource,
        int RecoveryRate, decimal AttackMultiplier, decimal MagicMultiplier, decimal DefenseMultiplier,
        decimal ResistanceMultiplier, decimal SpeedMultiplier, decimal ResourceMultiplier, decimal RecoveryGrowth)
    {
        public static EditableValues From(Archetype archetype) => new(
            archetype.Name, archetype.Description, archetype.ResourceName, archetype.HealthBase, archetype.AttackBonus,
            archetype.MagicBonus, archetype.DefenseBonus, archetype.ResistanceBonus, archetype.Speed,
            archetype.MaxResource, archetype.RecoveryRate, archetype.AttackMultiplier, archetype.MagicMultiplier,
            archetype.DefenseMultiplier, archetype.ResistanceMultiplier, archetype.SpeedMultiplier,
            archetype.ResourceMultiplier, archetype.RecoveryGrowth);

        public void ApplyTo(Archetype archetype)
        {
            archetype.Name = Name;
            archetype.Description = Description;
            archetype.ResourceName = ResourceName;
            archetype.HealthBase = HealthBase;
            archetype.AttackBonus = AttackBonus;
            archetype.MagicBonus = MagicBonus;
            archetype.DefenseBonus = DefenseBonus;
            archetype.ResistanceBonus = ResistanceBonus;
            archetype.Speed = Speed;
            archetype.SetMaxResource(MaxResource);
            archetype.SetRecoveryRate(RecoveryRate);
            archetype.AttackMultiplier = AttackMultiplier;
            archetype.MagicMultiplier = MagicMultiplier;
            archetype.DefenseMultiplier = DefenseMultiplier;
            archetype.ResistanceMultiplier = ResistanceMultiplier;
            archetype.SpeedMultiplier = SpeedMultiplier;
            archetype.ResourceMultiplier = ResourceMultiplier;
            archetype.RecoveryGrowth = RecoveryGrowth;
        }
    }
}