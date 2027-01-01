using System.Globalization;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rules;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameEntities.Models.Rules.ItemDefinitionRules;

namespace ConsoleGame.Helpers.CrudHelpers;

public class ItemManagement(IInputManager inputManager, IOutputManager outputManager, IItemDao itemDao)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IItemDao _itemDao = itemDao ?? throw new ArgumentNullException(nameof(itemDao));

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

        if (!ValidateItem(item, isNew: true))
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
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException or InventoryException)
        {
            _outputManager.WriteLine($"Item creation failed: {ex.Message}", ConsoleColor.Red);
        }
    }

    private Item? CreateItemByLevel(ItemType type)
    {
        var item = ReadCommonFields(type);
        if (item == null)
            return null;

        var level = ReadOptionalInt("Enter item required level", 1, GetMaximumGeneratedLevel(item));
        if (level == null)
            return null;

        if (!SelectSubtype(item))
            return null;

        if (GetGenerationError(item, level.Value) is { } error)
            throw new InvalidOperationException(error);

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
                var value = ReadOptionalDecimal("Enter item value", GetMaximumValuableValueForLevelInference());
                if (value == null)
                    return null;

                item.Value = value.Value;
                break;
        }

        // Level inference for these concrete types does not depend on durability.
        item.CalculateLevelByStats();

        // Initial condition belongs to the model, not to administrative input.
        // Valuable generation only assigns its level-dependent durability; it
        // does not change the manually supplied value.
        if (item is Valuable)
            item.CalculateStatsByLevel();
        else
            item.Durability = item is Consumable ? Consumable.MAX_USES : Item.MAX_DURABILITY;

        // Pricing must see both the final level and the initial durability.
        if (item is not Valuable)
            item.CalculateValue();

        item.Value = RoundStoredDecimal(item.Value);

        _outputManager.WriteLine("Required level inferred from the entered stats.");
        return item;
    }

    private Item? ReadCommonFields(ItemType type)
    {
        // The shared factory supplies the concrete type, discriminator and custom flag.
        Item item = ItemDefinitionRules.Create(type);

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
            DisplayDraft(draft, item.Durability);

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

                if (!ValidateItem(draft, isNew: false))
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
            ("Weight", () => EditField(() => ReadOptionalDecimal("Enter new weight"), value => draft.Weight = value))
        };

        switch (draft)
        {
            case Armor armor:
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
                fields.Add(("Attack power", () => EditField(() => ReadOptionalInt("Enter new attack power", 0),
                    value => weapon.AttackPower = value)));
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
            // Restore definition values only. Do not restore or overwrite runtime state.
            original.ApplyTo(item);

            if (ex is ArgumentException or InvalidOperationException or OverflowException or InventoryException)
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

        if (HasOwner(item))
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
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or InventoryException)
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

        if (item.IsCore)
        {
            _outputManager.WriteLine("Core game items cannot be modified.", ConsoleColor.Yellow);
            return null;
        }

        return item;
    }

    private void DisplayItem(Item item) =>
        _outputManager.WriteLine(ColorfulToStringHelper.ItemToString(item), ColorfulToStringHelper.GetItemColor(item));

    private void DisplayDraft(Item draft, int currentDurability)
    {
        _outputManager.WriteLine($"[{draft.Name}] : {draft.Description}");
        _outputManager.WriteLine($"Level: {draft.RequiredLevel}, Value: {draft.Value:0.00}, Weight: {draft.Weight:0.00}");

        switch (draft)
        {
            case Weapon weapon:
                _outputManager.WriteLine($"Durability: {currentDurability}/{Item.MAX_DURABILITY} (read-only)");
                _outputManager.WriteLine($"Attack power: {weapon.AttackPower}, Damage type: {weapon.DamageType}");
                break;
            case Armor armor:
                _outputManager.WriteLine($"Durability: {currentDurability}/{Item.MAX_DURABILITY} (read-only)");
                _outputManager.WriteLine($"Armor type: {armor.ArmorType}, Defense: {armor.DefensePower}, Resistance: {armor.Resistance}");
                break;
            case Consumable consumable:
                _outputManager.WriteLine($"Remaining uses: {currentDurability}/{Consumable.MAX_USES} (read-only)");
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
                value <= max && IsValidStoredDecimal(value))
                return value;

            _outputManager.WriteLine($"Invalid input. Enter a value between 0 and {max} with at most two decimal places.", ConsoleColor.Yellow);
        }
    }

    private bool ValidateItem(Item item, bool isNew)
    {
        var error = isNew
            ? GetCreationError(item, requireUsable: true)
            : GetDefinitionError(item);

        if (error == null)
            return true;

        _outputManager.WriteLine(error, ConsoleColor.Yellow);
        return false;
    }

    // Only editable scalar values cross the staging boundary. Durability is not
    // part of the record, equality comparison, save, or rollback.
    private sealed record EditableValues(string Name, string Description, int Level, decimal Value,
        decimal Weight, DamageType? DamageType, int? AttackPower, ArmorType? ArmorType, int? DefensePower,
        int? Resistance, int? Power)
    {
        public static EditableValues From(Item item) => new(
            item.Name, item.Description, item.RequiredLevel, item.Value, item.Weight,
            (item as Weapon)?.DamageType, (item as Weapon)?.AttackPower,
            (item as Armor)?.ArmorType, (item as Armor)?.DefensePower,
            (item as Armor)?.Resistance, (item as Consumable)?.Power);

        public void ApplyTo(Item item)
        {
            item.Name = Name;
            item.Description = Description;
            item.RequiredLevel = Level;
            item.Value = Value;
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