using System.Globalization;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Helpers.CrudHelpers;

public class MonsterManagement(IOutputManager outputManager, IInputManager inputManager, IMonsterDao monsterDao)
{
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IMonsterDao _monsterDao = monsterDao ?? throw new ArgumentNullException(nameof(monsterDao));

    public void CreateMonster()
    {
        var draft = ReadNewMonster();

        if (draft == null)
        {
            CreationCancelled();
            return;
        }

        // The discriminator and concrete type are derived from the selected threat.
        // Runtime combat statistics, elements, and skills remain factory responsibilities.
        var monster = MonsterDefinitionRules.Create(draft.ThreatLevel);
        monster.Mythos = MythosType.Primordial;
        monster.IsCore = false;
        draft.ApplyTo(monster);

        if (!ValidateDefinition(monster, draft))
            return;

        _outputManager.WriteLine("\n=== Proposed Monster ===", ConsoleColor.Cyan);
        DisplayDraft(draft, monster);
        DisplayAvailabilityWarnings(draft);

        if (!_inputManager.ConfirmAction($"creation of monster [{draft.Name}]"))
        {
            CreationCancelled();
            return;
        }

        try
        {
            _monsterDao.AddMonster(monster);
            _outputManager.WriteLine($"Monster [{monster.Name}] created successfully.", ConsoleColor.Green);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            _outputManager.WriteLine($"Monster creation failed: {ex.Message}", ConsoleColor.Red);
        }
    }

    private EditableValues? ReadNewMonster()
    {
        var name = ReadUniqueName("Enter monster name");
        if (name == null)
            return null;

        var description = ReadRequiredText("Enter monster description");
        if (description == null)
            return null;

        var threat = _inputManager.GetOptionalEnumChoice<ThreatLevel>("Select monster threat level");
        if (threat == null)
            return null;

        var damage = _inputManager.GetOptionalEnumChoice<DamageType>("Select monster damage type");
        if (damage == null)
            return null;

        var family = _inputManager.GetOptionalEnumChoice<CreatureFamily>("Select monster creature family");
        if (family == null)
            return null;

        _outputManager.WriteLine("Mythos: Primordial (automatically assigned to custom monsters).");
        _outputManager.WriteLine("The minimum spawn level controls when a monster definition becomes eligible for generation.");

        var level = ReadOptionalLevel("Enter minimum spawn level");
        if (level == null)
            return null;

        // The normal enum-selection contract returns a defined value or null.
        // Defend against invalid values from alternate input implementations.
        if (!Enum.IsDefined(threat.Value) || !Enum.IsDefined(damage.Value) || !Enum.IsDefined(family.Value))
        {
            _outputManager.WriteLine("Invalid monster classification.", ConsoleColor.Yellow);
            return null;
        }

        return new EditableValues(name, description, level.Value, threat.Value, damage.Value, family.Value);
    }

    public void EditMonster()
    {
        var monster = SelectMonster("edit");
        if (monster == null)
            return;

        // Stage scalar definition values only. Never clone or modify relationships,
        // runtime combat attributes, core status, Mythos, or the discriminator.
        var original = EditableValues.From(monster);
        var draft = original;

        var fields = new List<(string Label, Action Edit)>
        {
            ("Name", () => EditText(() => ReadUniqueName("Enter new name", monster.Id),
                value => draft = draft with { Name = value })),
            ("Description", () => EditText(() => ReadRequiredText("Enter new description"),
                value => draft = draft with { Description = value })),
            ("Minimum spawn level", () => EditField(() => ReadOptionalLevel("Enter new minimum spawn level"),
                value => draft = draft with { Level = value }))
        };

        var availableThreats = Enum.GetValues<ThreatLevel>()
            .Where(threat => MonsterDefinitionRules.SupportsThreatLevel(monster, threat))
            .ToArray();

        // Regular monsters can change between Low, Medium, and High.
        // Elite and Boss definitions have fixed threat levels.
        if (availableThreats.Length > 1)
        {
            fields.Add(("Threat level", () => EditField(() => SelectThreatLevel(availableThreats),
                value => draft = draft with { ThreatLevel = value })));
        }

        fields.AddRange(
        [
            ("Damage type", () => EditField(
                () => _inputManager.GetOptionalEnumChoice<DamageType>("Select new damage type"),
                value => draft = draft with { DamageType = value })),
            ("Creature family", () => EditField(
                () => _inputManager.GetOptionalEnumChoice<CreatureFamily>("Select new creature family"),
                value => draft = draft with { CreatureFamily = value }))
        ]);

        while (true)
        {
            _outputManager.WriteLine($"\n=== Editing monster [{original.Name}] (ID: {monster.Id}) ===", ConsoleColor.Cyan);
            _outputManager.WriteLine("Staged values (not saved):");
            DisplayDraft(draft, monster);

            if (availableThreats.Length == 1)
                _outputManager.WriteLine("Threat level is fixed for this monster type.");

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

                if (!ValidateDefinition(monster, draft))
                    continue;

                DisplayAvailabilityWarnings(draft);

                if (!_inputManager.ConfirmAction($"saving changes to monster [{original.Name}] (ID: {monster.Id})"))
                    continue;

                SaveChanges(monster, original, draft);
                return;
            }

            fields[choice - 1].Edit();
        }
    }

    private void SaveChanges(Monster monster, EditableValues original, EditableValues draft)
    {
        try
        {
            draft.ApplyTo(monster);
            _monsterDao.UpdateMonster(monster);
        }
        catch (Exception ex)
        {
            // Restore the original object even if the DAO cleared its change tracker.
            original.ApplyTo(monster);

            if (ex is ArgumentException or InvalidOperationException or OverflowException)
            {
                _outputManager.WriteLine($"Monster update failed: {ex.Message}", ConsoleColor.Red);
                return;
            }

            throw;
        }

        _outputManager.WriteLine($"Monster [{monster.Name}] updated successfully.", ConsoleColor.Green);
    }

    public void DeleteMonster()
    {
        var monster = SelectMonster("delete");
        if (monster == null)
            return;

        DisplayDraft(EditableValues.From(monster), monster);
        _outputManager.WriteLine($"Monster ID: {monster.Id}");

        // Management provides early feedback when relationships are loaded.
        // The DAO must also verify persisted core dependencies, including unloaded ones.
        if (monster.Skills.Any(skill => skill.IsCore))
        {
            _outputManager.WriteLine("Monsters with assigned core skills cannot be deleted.", ConsoleColor.Yellow);
            return;
        }

        if (monster.Treasure?.IsCore == true)
        {
            _outputManager.WriteLine("Monsters with assigned core treasure cannot be deleted.", ConsoleColor.Yellow);
            return;
        }

        if (monster.Skills.Count > 0)
            _outputManager.WriteLine($"Warning: {monster.Skills.Count} assigned skill(s) will become unassigned if deletion succeeds.", ConsoleColor.Yellow);

        if (monster.RoomId.HasValue)
        {
            string room = monster.Room?.Name ?? $"ID: {monster.RoomId.Value}";
            _outputManager.WriteLine($"Warning: This monster will be removed from room [{room}].", ConsoleColor.Yellow);
        }

        if (monster.Treasure != null)
            _outputManager.WriteLine($"Warning: Treasure [{monster.Treasure.Name}] will become unassigned if deletion succeeds.", ConsoleColor.Yellow);

        if (!_inputManager.ConfirmAction($"deletion of monster [{monster.Name}] (ID: {monster.Id})"))
        {
            _outputManager.WriteLine("Monster deletion cancelled. No monster was deleted.");
            return;
        }

        try
        {
            // Preserve Step 15 set-null behavior. Never manually remove skills,
            // treasure, or room references from the management layer.
            _monsterDao.DeleteMonster(monster);
            _outputManager.WriteLine($"Monster [{monster.Name}] deleted successfully.", ConsoleColor.Green);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            _outputManager.WriteLine($"Monster deletion failed: {ex.Message}", ConsoleColor.Red);
        }
    }

    private Monster? SelectMonster(string action)
    {
        var monsters = _monsterDao.GetAllNonCoreMonsters();

        if (monsters.Count == 0)
        {
            _outputManager.WriteLine($"No monsters available to {action}.", ConsoleColor.Yellow);
            return null;
        }

        var monster = _inputManager.Selector(monsters, ColorfulToStringHelper.MonsterToString,
            $"Select a monster to {action}", ColorfulToStringHelper.GetMonsterColor);

        if (monster == null)
        {
            _outputManager.WriteLine("Monster selection cancelled.");
            return null;
        }

        if (monster.IsCore)
        {
            _outputManager.WriteLine("Core game monsters cannot be modified.", ConsoleColor.Yellow);
            return null;
        }

        return monster;
    }

    private ThreatLevel? SelectThreatLevel(IReadOnlyList<ThreatLevel> threats)
    {
        _outputManager.WriteLine("\nSelect new threat level", ConsoleColor.Cyan);

        for (int i = 0; i < threats.Count; i++)
            _outputManager.WriteLine($"{i + 1}. {threats[i]}");

        _outputManager.WriteLine("0. Cancel");

        int choice = _inputManager.ReadMenuChoice(threats.Count, allowBack: true);
        return choice == 0 ? null : threats[choice - 1];
    }

    private bool ValidateDefinition(Monster monster, EditableValues draft)
    {
        string? error = draft switch
        {
            { Name: var name } when string.IsNullOrWhiteSpace(name) => "Monster name cannot be empty.",
            { Description: var description } when string.IsNullOrWhiteSpace(description) => "Monster description cannot be empty.",
            { Level: < 1 } => "Minimum spawn level must be at least 1.",
            _ when !Enum.IsDefined(draft.ThreatLevel) || !MonsterDefinitionRules.SupportsThreatLevel(monster, draft.ThreatLevel)
                => "Changing the monster's concrete type is not supported. Create a new definition instead.",
            _ when !Enum.IsDefined(draft.DamageType) => "Invalid damage type.",
            _ when !Enum.IsDefined(draft.CreatureFamily) => "Invalid creature family.",
            _ => null
        };

        if (error == null)
            return true;

        _outputManager.WriteLine(error, ConsoleColor.Yellow);
        return false;
    }

    private void DisplayDraft(EditableValues draft, Monster monster)
    {
        _outputManager.WriteLine($"[{draft.Name}] - {draft.Description}");
        _outputManager.WriteLine($"Minimum spawn level: {draft.Level}");
        _outputManager.WriteLine($"Threat: {draft.ThreatLevel}, Damage type: {draft.DamageType}, Creature family: {draft.CreatureFamily}");
        _outputManager.WriteLine($"Mythos: {monster.Mythos} (read-only)");
        _outputManager.WriteLine($"Definition type: {MonsterDefinitionRules.GetDiscriminator(monster)} (read-only)");
        _outputManager.WriteLine(monster.IsCore ? "Core definition (read-only)" : "Custom definition");
    }

    private void DisplayAvailabilityWarnings(EditableValues draft)
    {
        // These describe the current generation rules; they are warnings, not
        // additional validation rules. Do not change the factory or its pools.
        int earliestCampaignFloor = draft.ThreatLevel switch
        {
            ThreatLevel.Low => 1,
            ThreatLevel.Medium => 2,
            ThreatLevel.High => 3,
            ThreatLevel.Elite => 11,
            ThreatLevel.Boss => 10,
            _ => throw new ArgumentOutOfRangeException(nameof(draft))
        };

        if (draft.Level > 20)
            _outputManager.WriteLine("Warning: The minimum spawn level exceeds the current maximum campaign floor (20).", ConsoleColor.Yellow);
        else if (draft.Level < earliestCampaignFloor)
            _outputManager.WriteLine($"Warning: {draft.ThreatLevel} monsters first become eligible in campaign floor {earliestCampaignFloor}.", ConsoleColor.Yellow);

        if (draft.ThreatLevel == ThreatLevel.Boss)
        {
            _outputManager.WriteLine("Warning: Boss monsters are not included in standard random adventure generation.", ConsoleColor.Yellow);
        }
        else
        {
            int earliestAdventureFloor = draft.ThreatLevel switch
            {
                ThreatLevel.Low => 1,
                ThreatLevel.Medium => 3,
                ThreatLevel.High => 5,
                ThreatLevel.Elite => 7,
                _ => throw new ArgumentOutOfRangeException(nameof(draft))
            };

            if (draft.Level < earliestAdventureFloor)
                _outputManager.WriteLine($"Warning: {draft.ThreatLevel} monsters first become eligible in standard random adventure floor {earliestAdventureFloor}.", ConsoleColor.Yellow);
        }

        if (draft.CreatureFamily == CreatureFamily.Unclassified)
            _outputManager.WriteLine("Warning: This monster has no specific creature family.", ConsoleColor.Yellow);
    }

    private string? ReadUniqueName(string prompt, int? existingMonsterId = null)
    {
        while (true)
        {
            var name = ReadRequiredText(prompt);
            if (name == null)
                return null;

            // Check all templates, including core definitions, not only editable ones.
            bool duplicate = _monsterDao.GetAllMonsters().Any(monster =>
                monster.Id != existingMonsterId &&
                string.Equals(monster.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase));

            if (!duplicate)
                return name;

            _outputManager.WriteLine($"A monster named [{name}] already exists. Please enter a different name.", ConsoleColor.Yellow);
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

    private int? ReadOptionalLevel(string prompt)
    {
        while (true)
        {
            var input = _inputManager.ReadOptionalString(prompt);
            if (input == null)
                return null;

            if (int.TryParse(input, NumberStyles.Integer, CultureInfo.CurrentCulture, out int value) && value >= 1)
                return value;

            _outputManager.WriteLine($"Invalid input. Enter a minimum spawn level between 1 and {int.MaxValue}.", ConsoleColor.Yellow);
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
        _outputManager.WriteLine("Monster creation cancelled. No monster was created.");

    // No core flag, Mythos, discriminator, ownership, or runtime state crosses this boundary.
    private sealed record EditableValues(string Name, string Description, int Level, ThreatLevel ThreatLevel,
        DamageType DamageType, CreatureFamily CreatureFamily)
    {
        public static EditableValues From(Monster monster) =>
            new(monster.Name, monster.Description, monster.Level, monster.ThreatLevel,
                monster.DamageType, monster.CreatureFamily);

        public void ApplyTo(Monster monster)
        {
            monster.Name = Name;
            monster.Description = Description;
            monster.Level = Level;
            monster.ThreatLevel = ThreatLevel;
            monster.DamageType = DamageType;
            monster.CreatureFamily = CreatureFamily;
        }
    }
}