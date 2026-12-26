using System.Globalization;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Helpers.CrudHelpers;

public class ItemManagement(IInputManager inputManager, IOutputManager outputManager, IItemDao itemDao)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IItemDao _itemDao = itemDao ?? throw new ArgumentNullException(nameof(itemDao));

    // GameContext stores Weight and Value as decimal(18,2).
    private const decimal MaximumStoredDecimal = 9999999999999999.99M;

    public void CreateItem()
    {
        var type = _inputManager.GetOptionalEnumChoice<ItemType>("Select item type to create");
        if (type == null)
        {
            CreationCancelled();
            return;
        }

        _outputManager.WriteLine("\n1. Generate Stats Automatically By Level"
                                 + "\n2. Manually Enter Stats"
                                 + "\n0. Back");

        int choice = _inputManager.ReadMenuChoice(2, allowBack: true);
        if (choice == 0)
        {
            CreationCancelled();
            return;
        }

        Item? item;
        try
        {
            item = choice == 1 ? CreateItemByLevel(type.Value) : CreateItemByStats(type.Value);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            _outputManager.WriteLine($"Item creation failed: {ex.Message}", ConsoleColor.Red);
            return;
        }

        if (item == null)
        {
            CreationCancelled();
            return;
        }

        if (!ValidateItem(item))
            return;

        _outputManager.WriteLine("\n=== Proposed Item ===", ConsoleColor.Cyan);
        DisplayItem(item);

        if (!_inputManager.ConfirmAction($"creation of item [{item.Name}]"))
        {
            CreationCancelled();
            return;
        }

        try
        {
            _itemDao.AddItem(item);
            _outputManager.WriteLine($"Item [{item.Name}] created successfully.", ConsoleColor.Green);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            _outputManager.WriteLine($"Item creation failed: {ex.Message}", ConsoleColor.Red);
        }
    }

    private Item? CreateItemByLevel(ItemType type)
    {
        var item = ReadCommonFields(type);
        if (item == null)
            return null;

        var level = ReadOptionalInt("Enter item required level", 1, MaximumGeneratedLevel(item));
        if (level == null)
            return null;

        if (!SelectSubtype(item))
            return null;

        item.RequiredLevel = level.Value;
        item.CalculateStatsByLevel();
        item.CalculateValue();
        item.Value = RoundStoredDecimal(item.Value);

        _outputManager.WriteLine("Stats generated from the selected level.");
        return item;
    }

    private Item? CreateItemByStats(ItemType type)
    {
        var item = ReadCommonFields(type);
        if (item == null || !SelectSubtype(item))
            return null;

        switch (item)
        {
            case Weapon weapon:
                var attack = ReadOptionalInt("Enter item attack power", 0);
                if (attack == null)
                    return null;

                weapon.AttackPower = attack.Value;
                break;

            case Armor armor:
                // Reforge uses checked(total + 1), so the sum must leave room for one.
                var defense = ReadOptionalInt("Enter item defense power", 0, int.MaxValue - 1);
                if (defense == null)
                    return null;

                var resistance = ReadOptionalInt("Enter item resistance", 0, int.MaxValue - 1 - defense.Value);
                if (resistance == null)
                    return null;

                armor.DefensePower = defense.Value;
                armor.Resistance = resistance.Value;
                break;

            case Consumable consumable:
                var power = ReadOptionalInt("Enter item power", 0);
                if (power == null)
                    return null;

                consumable.Power = power.Value;
                break;

            case Valuable:
                // Conservative bound derived from the existing valuable curve. This keeps
                // the inverse level calculation within the Int32 range.
                var value = ReadOptionalDecimal("Enter item value", Math.Min(MaximumStoredDecimal,
                    Valuable.CalculateMinimumValue(int.MaxValue)));
                if (value == null)
                    return null;

                item.Value = value.Value;
                break;
        }

        var durability = ReadOptionalInt("Enter item durability", 0, Item.MAX_DURABILITY);
        if (durability == null)
            return null;

        item.Durability = durability.Value;

        // Infer the level before calculating value, so the pricing formula uses the correct level.
        item.CalculateLevelByStats();

        if (item is not Valuable)
            item.CalculateValue();

        item.Value = RoundStoredDecimal(item.Value);

        _outputManager.WriteLine("Required level inferred from the entered stats.");
        return item;
    }

    private Item? ReadCommonFields(ItemType type)
    {
        Item item = type switch
        {
            ItemType.Weapon => new Weapon(),
            ItemType.Armor => new Armor(),
            ItemType.Valuable => new Valuable(),
            ItemType.Consumable => new Consumable(),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        // Items created through administration are always custom content.
        item.IsCore = false;

        var name = _inputManager.ReadOptionalString("Enter item name");
        if (name == null)
            return null;

        var description = _inputManager.ReadOptionalString("Enter item description");
        if (description == null)
            return null;

        var weight = ReadOptionalDecimal("Enter item weight");
        if (weight == null)
            return null;

        item.Name = name;
        item.Description = description;
        item.Weight = weight.Value;

        return item;
    }

    private bool SelectSubtype(Item item)
    {
        switch (item)
        {
            case Weapon weapon:
                var damage = _inputManager.GetOptionalEnumChoice<DamageType>("Select item damage type");
                if (damage == null)
                    return false;

                weapon.DamageType = damage.Value;
                break;

            case Armor armor:
                var armorType = _inputManager.GetOptionalEnumChoice<ArmorType>("Select item armor type");
                if (armorType == null)
                    return false;

                armor.ArmorType = armorType.Value;
                break;

            case Consumable consumable:
                var consumableType = _inputManager.GetOptionalEnumChoice<ConsumableType>("Select item consumable type");
                if (consumableType == null)
                    return false;

                consumable.ConsumableType = consumableType.Value;
                break;
        }

        return true;
    }

    public void EditItem()
    {
        var item = SelectItem("edit");
        if (item == null)
            return;

        // Clone is for staging only. It is never attached or passed to the DAO.
        var draft = item.Clone();
        var original = EditableValues.From(item);
        var fields = BuildEditFields(item, draft);

        while (true)
        {
            _outputManager.WriteLine($"\n=== Editing item [{original.Name}] (ID: {item.Id}) ===", ConsoleColor.Cyan);
            _outputManager.WriteLine("Staged values (not saved):");
            DisplayDraft(draft);

            for (int i = 0; i < fields.Count; i++)
                _outputManager.WriteLine($"{i + 1}. {fields[i].Label}");

            int saveChoice = fields.Count + 1;
            _outputManager.WriteLine($"{saveChoice}. Save Changes\n0. Back");

            int choice = _inputManager.ReadMenuChoice(saveChoice, allowBack: true);
            var staged = EditableValues.From(draft);

            if (choice == 0)
            {
                if (staged == original || _inputManager.ConfirmAction($"discarding unsaved changes to [{original.Name}]"))
                    return;

                continue;
            }

            if (choice == saveChoice)
            {
                if (staged == original)
                {
                    _outputManager.WriteLine("No changes to save.");
                    continue;
                }

                if (!ValidateItem(draft))
                    continue;

                if (!_inputManager.ConfirmAction($"saving changes to item [{original.Name}] (ID: {item.Id})"))
                    continue;

                SaveChanges(item, original, staged);
                return;
            }

            fields[choice - 1].Edit();
        }
    }

    private List<(string Label, Action Edit)> BuildEditFields(Item original, Item draft)
    {
        var fields = new List<(string Label, Action Edit)>
        {
            ("Name", () => EditText("Enter new name", value => draft.Name = value)),
            ("Description", () => EditText("Enter new description", value => draft.Description = value)),
            ("Level", () => EditField(() => ReadOptionalInt("Enter new level", 1), value => draft.RequiredLevel = value)),
            ("Value", () => EditField(() => ReadOptionalDecimal("Enter new value"), value => draft.Value = value)),
            ("Durability", () => EditField(() => ReadOptionalInt("Enter new durability", 0, Item.MAX_DURABILITY), value => draft.Durability = value)),
            ("Weight", () => EditField(() => ReadOptionalDecimal("Enter new weight"), value => draft.Weight = value))
        };

        switch (draft)
        {
            case Armor armor:
                // Changing an equipped slot would invalidate the player's runtime equipment mapping.
                // Preserve the original slot for equipped armor.
                fields.Add(("Armor type", () =>
                {
                    if (((Armor)original).IsEquipped())
                    {
                        _outputManager.WriteLine("Unequip this armor before changing its armor type.", ConsoleColor.Yellow);
                        return;
                    }

                    EditField(() => _inputManager.GetOptionalEnumChoice<ArmorType>("Select new armor type"), value => armor.ArmorType = value);
                }));
                fields.Add(("Defense power", () => EditField(() => ReadOptionalInt("Enter new defense power", 0,
                    int.MaxValue - 1 - Math.Max(0, armor.Resistance)), value => armor.DefensePower = value)));
                fields.Add(("Resistance", () => EditField(() => ReadOptionalInt("Enter new resistance", 0,
                    int.MaxValue - 1 - Math.Max(0, armor.DefensePower)), value => armor.Resistance = value)));
                break;

            case Weapon weapon:
                fields.Add(("Damage type", () => EditField(() => _inputManager.GetOptionalEnumChoice<DamageType>("Select new damage type"),
                    value => weapon.DamageType = value)));
                fields.Add(("Attack power", () => EditField(() => ReadOptionalInt("Enter new attack power", 0), value => weapon.AttackPower = value)));
                break;

            case Consumable consumable:
                fields.Add(("Power", () => EditField(() => ReadOptionalInt("Enter new power", 0), value => consumable.Power = value)));
                break;
        }

        return fields;
    }

    private void SaveChanges(Item item, EditableValues original, EditableValues staged)
    {
        try
        {
            staged.ApplyTo(item);
            _itemDao.UpdateItem(item);
        }
        catch (Exception ex)
        {
            // Restore the original object even if the DAO cleared its change tracker.
            original.ApplyTo(item);

            if (ex is ArgumentException or InvalidOperationException or OverflowException)
            {
                _outputManager.WriteLine($"Item update failed: {ex.Message}", ConsoleColor.Red);
                return;
            }

            throw;
        }

        _outputManager.WriteLine($"Item [{item.Name}] updated successfully.", ConsoleColor.Green);
    }

    public void DeleteItem()
    {
        var item = SelectItem("delete");
        if (item == null)
            return;

        DisplayItem(item);

        if (item.InventoryId.HasValue || item.Inventory != null || item.MonsterId.HasValue || item.Monster != null)
            _outputManager.WriteLine("Warning: This item belongs to a player or monster.", ConsoleColor.Yellow);

        if (item is Weapon or Armor)
            _outputManager.WriteLine("Deleting equipment also destroys any attached rune.", ConsoleColor.Yellow);

        if (!_inputManager.ConfirmAction($"deletion of item [{item.Name}] (ID: {item.Id})"))
        {
            _outputManager.WriteLine("Item deletion cancelled. No item was deleted.");
            return;
        }

        try
        {
            _itemDao.DeleteItem(item);
            _outputManager.WriteLine($"Item [{item.Name}] deleted successfully.", ConsoleColor.Green);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            _outputManager.WriteLine($"Item deletion failed: {ex.Message}", ConsoleColor.Red);
        }
    }

    private Item? SelectItem(string action)
    {
        var items = _itemDao.GetAllNonCoreItems();

        if (items.Count == 0)
        {
            _outputManager.WriteLine($"No items available to {action}.", ConsoleColor.Yellow);
            return null;
        }

        var item = _inputManager.Selector(items, i => ColorfulToStringHelper.ItemToString(i),
            $"Select item to {action}", ColorfulToStringHelper.GetItemColor);

        if (item == null)
        {
            _outputManager.WriteLine("Item selection cancelled.");
            return null;
        }

        // The query already excludes core items; keep the guard at the UI boundary.
        if (item.IsCore)
        {
            _outputManager.WriteLine("Core game items cannot be modified.", ConsoleColor.Yellow);
            return null;
        }

        return item;
    }

    private void DisplayItem(Item item) =>
        _outputManager.WriteLine(ColorfulToStringHelper.ItemToString(item), ColorfulToStringHelper.GetItemColor(item));

    private void DisplayDraft(Item draft)
    {
        // Clones do not carry ownership, equipped state or rune attachments.
        // Show only editable definition values, not misleading runtime status.
        _outputManager.WriteLine($"[{draft.Name}] : {draft.Description}");
        _outputManager.WriteLine($"Level: {draft.RequiredLevel}, Value: {draft.Value:0.00}, Durability: {draft.Durability}, Weight: {draft.Weight:0.00}");

        switch (draft)
        {
            case Weapon weapon:
                _outputManager.WriteLine($"Attack power: {weapon.AttackPower}, Damage type: {weapon.DamageType}");
                break;
            case Armor armor:
                _outputManager.WriteLine($"Armor type: {armor.ArmorType}, Defense: {armor.DefensePower}, Resistance: {armor.Resistance}");
                break;
            case Consumable consumable:
                _outputManager.WriteLine($"Power: {consumable.Power}, Consumable type: {consumable.ConsumableType}");
                break;
        }
    }

    private void CreationCancelled() =>
        _outputManager.WriteLine("Item creation cancelled. No item was created.");

    private void EditText(string prompt, Action<string> apply)
    {
        var value = _inputManager.ReadOptionalString(prompt);
        if (value == null)
            _outputManager.WriteLine("Field edit cancelled. Previous value retained.");
        else
            apply(value);
    }

    private void EditField<T>(Func<T?> read, Action<T> apply) where T : struct
    {
        var value = read();
        if (value.HasValue)
            apply(value.Value);
        else
            _outputManager.WriteLine("Field edit cancelled. Previous value retained.");
    }

    private int? ReadOptionalInt(string prompt, int min, int max = int.MaxValue)
    {
        if (max < min)
        {
            _outputManager.WriteLine("Other staged statistics must be corrected before editing this field.", ConsoleColor.Yellow);
            return null;
        }

        while (true)
        {
            var text = _inputManager.ReadOptionalString(prompt);
            if (text == null)
                return null;

            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var value) && value >= min && value <= max)
                return value;

            _outputManager.WriteLine($"Invalid input. Enter an integer between {min} and {max}.", ConsoleColor.Yellow);
        }
    }

    private decimal? ReadOptionalDecimal(string prompt, decimal max = MaximumStoredDecimal)
    {
        while (true)
        {
            var text = _inputManager.ReadOptionalString(prompt);
            if (text == null)
                return null;

            if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out var value) &&
                value >= 0M && value <= max && value == RoundStoredDecimal(value))
                return value;

            _outputManager.WriteLine($"Invalid input. Enter a value between 0 and {max} with at most two decimal places.", ConsoleColor.Yellow);
        }
    }

    private static decimal RoundStoredDecimal(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static int MaximumGeneratedLevel(Item item) => item switch
    {
        Weapon => int.MaxValue / 9,
        Armor => (int.MaxValue - 1) / 8,
        Consumable => int.MaxValue / 5,
        _ => int.MaxValue
    };

    private bool ValidateItem(Item item)
    {
        string? error = item switch
        {
            { Name: var name } when string.IsNullOrWhiteSpace(name) => "Item name cannot be empty.",
            { Description: var description } when string.IsNullOrWhiteSpace(description) => "Item description cannot be empty.",
            { RequiredLevel: < 1 } => "Required level must be at least 1.",
            { Durability: < 0 or > Item.MAX_DURABILITY } => $"Durability must be between 0 and {Item.MAX_DURABILITY}.",
            _ when !ValidStoredDecimal(item.Weight) => "Weight must be nonnegative and fit the database column.",
            _ when !ValidStoredDecimal(item.Value) => "Value must be nonnegative and fit the database column.",
            Weapon weapon when weapon.AttackPower < 0 || !Enum.IsDefined(weapon.DamageType) => "Invalid weapon statistics.",
            Armor armor when armor.DefensePower < 0 || armor.Resistance < 0 ||
                (long)armor.DefensePower + armor.Resistance >= int.MaxValue || !Enum.IsDefined(armor.ArmorType) => "Invalid armor statistics.",
            Consumable consumable when consumable.Power < 0 || !Enum.IsDefined(consumable.ConsumableType) => "Invalid consumable statistics.",
            _ => null
        };

        if (error == null)
            return true;

        _outputManager.WriteLine(error, ConsoleColor.Yellow);
        return false;
    }

    private static bool ValidStoredDecimal(decimal value) =>
        value >= 0M && value <= MaximumStoredDecimal && value == RoundStoredDecimal(value);

    // Only editable scalar values cross the staging boundary. Never copy identity, ownership,
    // discriminator, core flag, equipment state, curses, or rune navigation properties.
    private sealed record EditableValues(string Name, string Description, int Level, decimal Value, int Durability,
        decimal Weight, DamageType? DamageType, int? AttackPower, ArmorType? ArmorType, int? DefensePower,
        int? Resistance, int? Power)
    {
        public static EditableValues From(Item item) => new(
            item.Name, item.Description, item.RequiredLevel, item.Value, item.Durability, item.Weight,
            (item as Weapon)?.DamageType, (item as Weapon)?.AttackPower,
            (item as Armor)?.ArmorType, (item as Armor)?.DefensePower, (item as Armor)?.Resistance,
            (item as Consumable)?.Power);

        public void ApplyTo(Item item)
        {
            item.Name = Name;
            item.Description = Description;
            item.RequiredLevel = Level;
            item.Value = Value;
            item.Durability = Durability;
            item.Weight = Weight;

            switch (item)
            {
                case Weapon weapon:
                    weapon.DamageType = DamageType!.Value;
                    weapon.AttackPower = AttackPower!.Value;
                    break;

                case Armor armor:
                    armor.ArmorType = ArmorType!.Value;
                    armor.DefensePower = DefensePower!.Value;
                    armor.Resistance = Resistance!.Value;
                    break;

                case Consumable consumable:
                    consumable.Power = Power!.Value;
                    break;
            }
        }
    }
}