using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Rules;

[TestClass]
public class ItemDefinitionRulesTests
{
    #region Factory and Identity

    [TestMethod]
    [DataRow(ItemType.Weapon, typeof(Weapon))]
    [DataRow(ItemType.Armor, typeof(Armor))]
    [DataRow(ItemType.Valuable, typeof(Valuable))]
    [DataRow(ItemType.Consumable, typeof(Consumable))]
    public void Create_ReturnsCorrectConcreteCustomDraft(ItemType type, Type expectedType)
    {
        var item = ItemDefinitionRules.Create(type);

        Assert.AreEqual(expectedType, item.GetType());
        Assert.AreEqual(type, ItemDefinitionRules.GetItemType(item));
        Assert.AreEqual(expectedType.Name, item.ItemType);
        Assert.AreEqual(item.ItemType, ItemDefinitionRules.GetDiscriminator(item));
        Assert.IsFalse(item.IsCore);
        Assert.AreEqual(0, item.Id);
        Assert.IsFalse(ItemDefinitionRules.HasOwner(item));
        Assert.IsNotNull(ItemDefinitionRules.GetDefinitionError(item), "A factory draft still requires definition values.");

        if (item is IEquippable equipment)
        {
            Assert.IsFalse(equipment.IsEquipped());
            Assert.IsNull(equipment.EquippedRune);
        }

        if (item is ICursable cursable)
            Assert.IsFalse(cursable.IsCursed());
    }

    [TestMethod]
    public void Create_InvalidEnum_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => ItemDefinitionRules.Create((ItemType)999));
    }

    [TestMethod]
    public void Create_RepeatedCalls_ReturnIndependentObjects()
    {
        var first = ItemDefinitionRules.Create(ItemType.Weapon);
        var second = ItemDefinitionRules.Create(ItemType.Weapon);

        first.Name = "First";

        Assert.AreNotSame(first, second);
        Assert.AreNotEqual(first.Name, second.Name);
    }

    [TestMethod]
    public void GetDiscriminator_BaseItem_ReturnsMappedBaseDiscriminator()
    {
        var item = new Item { ItemType = nameof(Item) };

        Assert.AreEqual(nameof(Item), ItemDefinitionRules.GetDiscriminator(item));
        Assert.IsNull(ItemDefinitionRules.GetIdentityError(item));
        Assert.ThrowsException<InvalidOperationException>(() => ItemDefinitionRules.GetItemType(item));
    }

    [TestMethod]
    public void GetDiscriminator_DerivedWeapon_UsesMappedWeaponClassification()
    {
        var weapon = new DerivedWeapon { ItemType = nameof(Weapon) };

        Assert.AreEqual(nameof(Weapon), ItemDefinitionRules.GetDiscriminator(weapon));
        Assert.AreEqual(ItemType.Weapon, ItemDefinitionRules.GetItemType(weapon));
        Assert.IsNull(ItemDefinitionRules.GetIdentityError(weapon));
    }

    [TestMethod]
    public void GetIdentityError_UnsupportedItemSubclass_ReturnsError()
    {
        var item = new UnsupportedItem { ItemType = nameof(Item) };

        StringAssert.Contains(ItemDefinitionRules.GetIdentityError(item)!, "Unsupported");
        Assert.ThrowsException<InvalidOperationException>(() => ItemDefinitionRules.GetDiscriminator(item));
    }

    [TestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    [DataRow(ItemType.Valuable)]
    public void GetIdentityError_CorrectDiscriminator_ReturnsNull(ItemType type)
    {
        Assert.IsNull(ItemDefinitionRules.GetIdentityError(NewItem(type)));
    }

    [TestMethod]
    [DataRow("Armor")]
    [DataRow("Item")]
    [DataRow("weapon")]
    [DataRow("Weapon ")]
    [DataRow("Unknown")]
    public void GetIdentityError_IncorrectDiscriminator_IsRejectedEvenWithAllowance(string discriminator)
    {
        var item = NewItem();
        item.ItemType = discriminator;

        StringAssert.Contains(ItemDefinitionRules.GetIdentityError(item, allowUnsetDiscriminator: true)!, "discriminator");
        Assert.ThrowsException<InvalidOperationException>(() => ItemDefinitionRules.ValidateForPersistence(item, allowUnsetDiscriminator: true));
        Assert.AreEqual(discriminator, item.ItemType, "Validation must not silently repair the discriminator.");
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void GetIdentityError_UnsetDiscriminator_OnlyAllowedForNewItem(string? discriminator)
    {
        var item = NewItem();
        item.ItemType = discriminator!;

        Assert.IsNotNull(ItemDefinitionRules.GetIdentityError(item));
        Assert.IsNull(ItemDefinitionRules.GetIdentityError(item, allowUnsetDiscriminator: true));
        ItemDefinitionRules.ValidateForPersistence(item, allowUnsetDiscriminator: true);

        item.Id = 10;
        Assert.IsNotNull(ItemDefinitionRules.GetIdentityError(item, allowUnsetDiscriminator: true));
    }

    [TestMethod]
    public void GetIdentityError_NegativeItemId_IsRejected()
    {
        var item = NewItem();
        item.Id = -1;

        StringAssert.Contains(ItemDefinitionRules.GetIdentityError(item)!, "ID");
    }

    #endregion

    #region Storage and Calculation Bounds

    [TestMethod]
    public void IsValidStoredDecimal_EnforcesDecimal18Scale2()
    {
        decimal max = ItemDefinitionRules.MaximumStoredDecimal;

        Assert.AreEqual(9999999999999999.99M, max);
        foreach (var value in new[] { 0M, 0.01M, 1.2300M, 123.45M, max })
            Assert.IsTrue(ItemDefinitionRules.IsValidStoredDecimal(value), value.ToString());

        foreach (var value in new[] { -0.01M, 0.001M, 1.235M, max + 0.01M, decimal.MaxValue })
            Assert.IsFalse(ItemDefinitionRules.IsValidStoredDecimal(value), value.ToString());
    }

    [TestMethod]
    public void RoundStoredDecimal_UsesTwoDecimalPlacesAndAwayFromZeroMidpoints()
    {
        Assert.AreEqual(1.23M, ItemDefinitionRules.RoundStoredDecimal(1.234M));
        Assert.AreEqual(1.24M, ItemDefinitionRules.RoundStoredDecimal(1.235M));
        Assert.AreEqual(-1.24M, ItemDefinitionRules.RoundStoredDecimal(-1.235M));
        Assert.AreEqual(0M, ItemDefinitionRules.RoundStoredDecimal(0M));
        Assert.AreEqual(ItemDefinitionRules.MaximumStoredDecimal,
            ItemDefinitionRules.RoundStoredDecimal(ItemDefinitionRules.MaximumStoredDecimal));
    }

    [TestMethod]
    [DataRow(ItemType.Weapon, int.MaxValue / 9)]
    [DataRow(ItemType.Armor, (int.MaxValue - 1) / 8)]
    [DataRow(ItemType.Consumable, int.MaxValue / 5)]
    [DataRow(ItemType.Valuable, int.MaxValue)]
    public void GetMaximumGeneratedLevel_MatchesExistingFormulaLimits(ItemType type, int expected)
    {
        var item = NewItem(type);

        Assert.AreEqual(expected, ItemDefinitionRules.GetMaximumGeneratedLevel(item));
        Assert.IsNull(ItemDefinitionRules.GetGenerationError(item, expected));
        Assert.IsNull(ItemDefinitionRules.GetGenerationError(item, 1));

        if (expected < int.MaxValue)
            Assert.IsNotNull(ItemDefinitionRules.GetGenerationError(item, expected + 1));
    }

    [TestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    [DataRow(ItemType.Valuable)]
    public void GetGenerationError_NonpositiveLevels_AreRejected(ItemType type)
    {
        var item = NewItem(type);

        Assert.IsNotNull(ItemDefinitionRules.GetGenerationError(item, 0));
        Assert.IsNotNull(ItemDefinitionRules.GetGenerationError(item, -1));
    }

    [TestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    [DataRow(ItemType.Valuable)]
    public void GetGenerationError_MaximumAcceptedLevel_CanGenerateWithoutArithmeticOverflow(ItemType type)
    {
        var item = NewItem(type);
        item.RequiredLevel = ItemDefinitionRules.GetMaximumGeneratedLevel(item);

        Assert.IsNull(ItemDefinitionRules.GetGenerationError(item, item.RequiredLevel));

        // This uses the existing model methods, not a new generation formula.
        item.CalculateStatsByLevel();

        Assert.IsTrue(item.Durability > 0);
        Assert.IsTrue(item.Durability <= Item.MAX_DURABILITY);

        item.CalculateValue();
        item.Value = ItemDefinitionRules.RoundStoredDecimal(item.Value);

        Assert.IsTrue(ItemDefinitionRules.IsValidStoredDecimal(item.Value));
        Assert.IsNull(ItemDefinitionRules.GetDefinitionError(item));
    }

    [TestMethod]
    [DataRow(ConsumableType.Health)]
    [DataRow(ConsumableType.Durability)]
    [DataRow(ConsumableType.Resource)]
    public void GetGenerationError_ConsumableSubtypes_SafeUpperLevelCanGenerate(ConsumableType type)
    {
        var item = (Consumable)NewItem(ItemType.Consumable);
        item.ConsumableType = type;
        item.RequiredLevel = ItemDefinitionRules.GetMaximumGeneratedLevel(item);

        Assert.IsNull(ItemDefinitionRules.GetGenerationError(item, item.RequiredLevel));
        item.CalculateStatsByLevel();
        Assert.IsTrue(item.Power > 0);
        Assert.AreEqual(3, item.Durability);
    }

    [TestMethod]
    public void GetGenerationError_InvalidSubtype_IsRejectedBeforeGeneration()
    {
        var weapon = (Weapon)NewItem();
        weapon.DamageType = (DamageType)999;
        Assert.IsNotNull(ItemDefinitionRules.GetGenerationError(weapon, 1));

        var armor = (Armor)NewItem(ItemType.Armor);
        armor.ArmorType = (ArmorType)999;
        Assert.IsNotNull(ItemDefinitionRules.GetGenerationError(armor, 1));

        var consumable = (Consumable)NewItem(ItemType.Consumable);
        consumable.ConsumableType = (ConsumableType)999;
        Assert.IsNotNull(ItemDefinitionRules.GetGenerationError(consumable, 1));
    }

    [TestMethod]
    public void GetMaximumValuableValueForLevelInference_UsesConservativeExistingCurve()
    {
        var max = ItemDefinitionRules.GetMaximumValuableValueForLevelInference();

        Assert.AreEqual(Math.Min(ItemDefinitionRules.MaximumStoredDecimal, Valuable.CalculateMinimumValue(int.MaxValue)), max);
        Assert.IsTrue(max > 0);
        Assert.IsTrue(ItemDefinitionRules.IsValidStoredDecimal(max));

        var valuable = (Valuable)NewItem(ItemType.Valuable);
        valuable.Value = max;
        valuable.CalculateLevelByStats();

        Assert.IsTrue(valuable.RequiredLevel > 1);
    }

    [TestMethod]
    public void GetDefinitionError_LevelAboveGenerationLimit_IsNotAutomaticallyInvalid()
    {
        var weapon = NewItem();
        weapon.RequiredLevel = ItemDefinitionRules.GetMaximumGeneratedLevel(weapon) + 1;

        Assert.IsNotNull(ItemDefinitionRules.GetGenerationError(weapon, weapon.RequiredLevel));
        Assert.IsNull(ItemDefinitionRules.GetDefinitionError(weapon),
            "Generation safety and persisted definition validity are distinct rules.");
    }

    #endregion

    #region Common Definition Properties

    [TestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    [DataRow(ItemType.Valuable)]
    public void GetDefinitionError_CompleteDefinition_ReturnsNull(ItemType type)
    {
        var item = NewItem(type);

        Assert.IsNull(ItemDefinitionRules.GetDefinitionError(item));
        ItemDefinitionRules.ValidateForPersistence(item);
        ItemDefinitionRules.ValidateForCreation(item);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\t\r\n")]
    public void GetDefinitionError_EmptyName_IsRejected(string? text)
    {
        var item = NewItem();
        item.Name = text!;

        StringAssert.Contains(ItemDefinitionRules.GetDefinitionError(item)!, "name");
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\t\r\n")]
    public void GetDefinitionError_EmptyDescription_IsRejected(string? text)
    {
        var item = NewItem();
        item.Description = text!;

        StringAssert.Contains(ItemDefinitionRules.GetDefinitionError(item)!, "description");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void GetDefinitionError_NonpositiveRequiredLevel_IsRejected(int level)
    {
        var item = NewItem();
        item.RequiredLevel = level;

        StringAssert.Contains(ItemDefinitionRules.GetDefinitionError(item)!, "level");
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(Item.MAX_DURABILITY + 1)]
    [DataRow(int.MaxValue)]
    public void GetDefinitionError_InvalidDurability_IsRejected(int durability)
    {
        var item = NewItem();
        item.Durability = durability;

        StringAssert.Contains(ItemDefinitionRules.GetDefinitionError(item)!, "Durability");
    }

    [TestMethod]
    [DataRow(ItemType.Weapon, 0)]
    [DataRow(ItemType.Armor, 0)]
    [DataRow(ItemType.Consumable, 0)]
    [DataRow(ItemType.Valuable, 0)]
    [DataRow(ItemType.Weapon, Item.MAX_DURABILITY)]
    [DataRow(ItemType.Armor, Item.MAX_DURABILITY)]
    [DataRow(ItemType.Consumable, Item.MAX_DURABILITY)]
    [DataRow(ItemType.Valuable, Item.MAX_DURABILITY)]
    public void GetDefinitionError_DurabilityBoundary_IsValid(ItemType type, int durability)
    {
        var item = NewItem(type);
        item.Durability = durability;

        Assert.IsNull(ItemDefinitionRules.GetDefinitionError(item));
    }

    [TestMethod]
    public void GetDefinitionError_InvalidWeightOrValue_IsRejected()
    {
        foreach (var value in new[] { -0.01M, 1.235M, ItemDefinitionRules.MaximumStoredDecimal + 0.01M })
        {
            var item = NewItem();
            item.Weight = value;
            StringAssert.Contains(ItemDefinitionRules.GetDefinitionError(item)!, "Weight");

            item.Weight = 1M;
            item.Value = value;
            StringAssert.Contains(ItemDefinitionRules.GetDefinitionError(item)!, "Value");
        }
    }

    [TestMethod]
    public void GetDefinitionError_ZeroAndMaximumStoredValues_AreValid()
    {
        var item = NewItem();
        item.Weight = 0M;
        item.Value = 0M;

        Assert.IsNull(ItemDefinitionRules.GetDefinitionError(item));

        item.Weight = ItemDefinitionRules.MaximumStoredDecimal;
        item.Value = ItemDefinitionRules.MaximumStoredDecimal;
        Assert.IsNull(ItemDefinitionRules.GetDefinitionError(item));
    }

    #endregion

    #region Category-Specific Properties

    [TestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void GetDefinitionError_Weapon_AllSupportedDamageTypesAreValid(DamageType type)
    {
        var weapon = (Weapon)NewItem();
        weapon.DamageType = type;

        Assert.IsNull(ItemDefinitionRules.GetDefinitionError(weapon));
    }

    [TestMethod]
    public void GetDefinitionError_Weapon_InvalidDamageType_IsRejected()
    {
        var weapon = (Weapon)NewItem();
        weapon.DamageType = (DamageType)999;

        StringAssert.Contains(ItemDefinitionRules.GetDefinitionError(weapon)!, "damage type");
    }

    [TestMethod]
    [DataRow(-1, false)]
    [DataRow(0, true)]
    [DataRow(int.MaxValue, true)]
    public void GetDefinitionError_Weapon_AttackPowerBoundaries(int power, bool valid)
    {
        var weapon = (Weapon)NewItem();
        weapon.AttackPower = power;

        Assert.AreEqual(valid, ItemDefinitionRules.GetDefinitionError(weapon) == null);
    }

    [TestMethod]
    [DataRow(ArmorType.Head)]
    [DataRow(ArmorType.Chest)]
    [DataRow(ArmorType.Arms)]
    [DataRow(ArmorType.Legs)]
    public void GetDefinitionError_Armor_AllSupportedSlotsAreValid(ArmorType type)
    {
        var armor = (Armor)NewItem(ItemType.Armor);
        armor.ArmorType = type;
        Assert.IsNull(ItemDefinitionRules.GetDefinitionError(armor));
    }

    [TestMethod]
    public void GetDefinitionError_Armor_InvalidSlot_IsRejected()
    {
        var armor = (Armor)NewItem(ItemType.Armor);
        armor.ArmorType = (ArmorType)999;

        StringAssert.Contains(ItemDefinitionRules.GetDefinitionError(armor)!, "armor type");
    }

    [TestMethod]
    [DataRow(-1, 0, false)]
    [DataRow(0, -1, false)]
    [DataRow(0, 0, true)]
    [DataRow(int.MaxValue - 1, 0, true)]
    [DataRow(0, int.MaxValue - 1, true)]
    [DataRow(int.MaxValue - 2, 1, true)]
    [DataRow(int.MaxValue - 1, 1, false)]
    [DataRow(int.MaxValue, int.MaxValue, false)]
    public void GetDefinitionError_Armor_CombinedStatisticsStayWithinReforgeBoundary(int defense, int resistance, bool valid)
    {
        var armor = (Armor)NewItem(ItemType.Armor);
        armor.DefensePower = defense;
        armor.Resistance = resistance;

        Assert.AreEqual(valid, ItemDefinitionRules.GetDefinitionError(armor) == null);
    }

    [TestMethod]
    [DataRow(ConsumableType.Health)]
    [DataRow(ConsumableType.Durability)]
    [DataRow(ConsumableType.Resource)]
    public void GetDefinitionError_Consumable_AllSupportedSubtypesAreValid(ConsumableType type)
    {
        var consumable = (Consumable)NewItem(ItemType.Consumable);
        consumable.ConsumableType = type;

        Assert.IsNull(ItemDefinitionRules.GetDefinitionError(consumable));
    }

    [TestMethod]
    public void GetDefinitionError_Consumable_InvalidSubtype_IsRejected()
    {
        var consumable = (Consumable)NewItem(ItemType.Consumable);
        consumable.ConsumableType = (ConsumableType)999;

        StringAssert.Contains(ItemDefinitionRules.GetDefinitionError(consumable)!, "consumable type");
    }

    [TestMethod]
    [DataRow(-1, false)]
    [DataRow(0, true)]
    [DataRow(int.MaxValue, true)]
    public void GetDefinitionError_Consumable_PowerBoundaries(int power, bool valid)
    {
        var consumable = (Consumable)NewItem(ItemType.Consumable);
        consumable.Power = power;

        Assert.AreEqual(valid, ItemDefinitionRules.GetDefinitionError(consumable) == null);
    }

    #endregion

    #region Ownership

    [TestMethod]
    public void GetOwnershipError_UnownedItem_IsValid()
    {
        var item = NewItem();

        Assert.IsFalse(ItemDefinitionRules.HasOwner(item));
        Assert.IsNull(ItemDefinitionRules.GetOwnershipError(item));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GetOwnershipError_PositiveOwnerForeignKeyWithoutNavigation_IsValid(bool inventoryOwner)
    {
        var item = NewItem();

        if (inventoryOwner)
            item.InventoryId = 12;
        else
            item.MonsterId = 12;

        Assert.IsTrue(ItemDefinitionRules.HasOwner(item));
        Assert.IsNull(ItemDefinitionRules.GetOwnershipError(item));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GetOwnershipError_PersistedOwnerNavigationWithoutForeignKey_IsValid(bool inventoryOwner)
    {
        var item = NewItem();

        if (inventoryOwner)
            item.Inventory = new Inventory { Id = 12 };
        else
            item.Monster = new Monster { Id = 12 };

        Assert.IsTrue(ItemDefinitionRules.HasOwner(item));
        Assert.IsNull(ItemDefinitionRules.GetOwnershipError(item));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GetOwnershipError_MatchingOwnerForeignKeyAndNavigation_IsValid(bool inventoryOwner)
    {
        var item = NewItem();

        if (inventoryOwner)
        {
            item.InventoryId = 12;
            item.Inventory = new Inventory { Id = 12 };
        }
        else
        {
            item.MonsterId = 12;
            item.Monster = new Monster { Id = 12 };
        }

        Assert.IsNull(ItemDefinitionRules.GetOwnershipError(item));
        ItemDefinitionRules.ValidateForPersistence(item);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void GetOwnershipError_InventoryAndMonsterOwners_AreRejectedRegardlessOfRepresentation(bool inventoryNavigation, bool monsterNavigation)
    {
        var item = NewItem();

        if (inventoryNavigation)
            item.Inventory = new Inventory { Id = 12 };
        else
            item.InventoryId = 12;

        if (monsterNavigation)
            item.Monster = new Monster { Id = 15 };
        else
            item.MonsterId = 15;

        StringAssert.Contains(ItemDefinitionRules.GetOwnershipError(item)!, "both");
        Assert.ThrowsException<InvalidOperationException>(() => ItemDefinitionRules.ValidateForPersistence(item));
    }

    [TestMethod]
    [DataRow(true, 0)]
    [DataRow(true, -1)]
    [DataRow(false, 0)]
    [DataRow(false, -1)]
    public void GetOwnershipError_NonpositiveForeignKeyWithoutNavigation_IsRejected(bool inventoryOwner, int id)
    {
        var item = NewItem();

        if (inventoryOwner)
            item.InventoryId = id;
        else
            item.MonsterId = id;

        Assert.IsTrue(ItemDefinitionRules.HasOwner(item));
        Assert.IsNotNull(ItemDefinitionRules.GetOwnershipError(item));
        Assert.IsNotNull(ItemDefinitionRules.GetOwnershipError(item, allowNewOwner: true));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GetOwnershipError_MismatchedOwnerReferenceAndForeignKey_IsRejected(bool inventoryOwner)
    {
        var item = NewItem();

        if (inventoryOwner)
        {
            item.InventoryId = 10;
            item.Inventory = new Inventory { Id = 20 };
        }
        else
        {
            item.MonsterId = 10;
            item.Monster = new Monster { Id = 20 };
        }

        StringAssert.Contains(ItemDefinitionRules.GetOwnershipError(item)!, "does not match");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GetOwnershipError_UnsavedOwner_RequiresExplicitAllowanceAndNewItem(bool inventoryOwner)
    {
        var item = NewItem();

        if (inventoryOwner)
            item.Inventory = new Inventory();
        else
            item.Monster = new Monster();

        Assert.IsNotNull(ItemDefinitionRules.GetOwnershipError(item));
        Assert.IsNull(ItemDefinitionRules.GetOwnershipError(item, allowNewOwner: true));

        // Zero is allowed only when its matching unsaved navigation is present.
        if (inventoryOwner)
            item.InventoryId = 0;
        else
            item.MonsterId = 0;

        Assert.IsNull(ItemDefinitionRules.GetOwnershipError(item, allowNewOwner: true));
        ItemDefinitionRules.ValidateForPersistence(item, allowNewOwner: true);

        item.Id = 25;
        Assert.IsNotNull(ItemDefinitionRules.GetOwnershipError(item, allowNewOwner: true));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GetOwnershipError_NegativeNavigationIdentity_IsNeverAllowed(bool inventoryOwner)
    {
        var item = NewItem();

        if (inventoryOwner)
            item.Inventory = new Inventory { Id = -12 };
        else
            item.Monster = new Monster { Id = -12 };

        Assert.IsNotNull(ItemDefinitionRules.GetOwnershipError(item, allowNewOwner: true));
    }

    #endregion

    #region Creation vs Persistence

    [TestMethod]
    public void GetCreationError_BaseItem_IsNotAnAdministrativeCreationCategory()
    {
        var item = new Item
        {
            Name = "Legacy item", Description = "Base definition.", ItemType = nameof(Item),
            RequiredLevel = 1, Value = 1M, Weight = 1M, Durability = 1
        };

        ItemDefinitionRules.ValidateForPersistence(item);
        StringAssert.Contains(ItemDefinitionRules.GetCreationError(item)!, "concrete item category");
    }

    [TestMethod]
    public void GetCreationError_ExistingItem_IsRejected()
    {
        var item = NewItem();
        item.Id = 15;

        StringAssert.Contains(ItemDefinitionRules.GetCreationError(item)!, "new item");
        ItemDefinitionRules.ValidateForPersistence(item);
    }

    [TestMethod]
    public void GetCreationError_CoreItem_IsRejectedButSeededDefinitionCanBeValidated()
    {
        var item = NewItem();
        item.IsCore = true;

        StringAssert.Contains(ItemDefinitionRules.GetCreationError(item)!, "core");
        Assert.ThrowsException<InvalidOperationException>(() => ItemDefinitionRules.ValidateForCreation(item));
        ItemDefinitionRules.ValidateForPersistence(item);

        Assert.IsTrue(item.IsCore);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GetCreationError_OwnedItem_IsRejectedButPersistenceRemainsValid(bool inventoryOwner)
    {
        var item = NewItem();

        if (inventoryOwner)
            item.InventoryId = 5;
        else
            item.MonsterId = 5;

        StringAssert.Contains(ItemDefinitionRules.GetCreationError(item)!, "unowned");
        ItemDefinitionRules.ValidateForPersistence(item);
    }

    [TestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    public void GetCreationError_EquippedItem_IsRejectedButExistingStateIsAllowed(ItemType type)
    {
        var item = NewItem(type);
        var equipment = (IEquippable)item;
        equipment.Equip();

        StringAssert.Contains(ItemDefinitionRules.GetCreationError(item)!, "equipped");
        ItemDefinitionRules.ValidateForPersistence(item);

        Assert.IsTrue(equipment.IsEquipped());
    }

    [TestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    public void GetCreationError_CursedItem_IsRejectedButPersistedCurseIsAllowed(ItemType type)
    {
        var item = NewItem(type);
        var cursed = (ICursable)item;
        cursed.Curse();

        StringAssert.Contains(ItemDefinitionRules.GetCreationError(item)!, "cursed");
        ItemDefinitionRules.ValidateForPersistence(item);

        Assert.IsTrue(cursed.IsCursed());
    }

    [TestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    public void GetCreationError_AttachedRune_IsRejectedWithoutRemovingAttachment(ItemType type)
    {
        var item = NewItem(type);
        var equipment = (IEquippable)item;
        var rune = AttachRune(item);

        StringAssert.Contains(ItemDefinitionRules.GetCreationError(item)!, "attached rune");
        Assert.AreSame(rune, equipment.EquippedRune);
    }

    [TestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    public void ValidateForCreation_ZeroDurability_AllowedForCustomButRejectedWhenUsableRequired(ItemType type)
    {
        var item = NewItem(type);
        item.Durability = 0;

        ItemDefinitionRules.ValidateForPersistence(item);
        ItemDefinitionRules.ValidateForCreation(item);

        StringAssert.Contains(ItemDefinitionRules.GetCreationError(item, requireUsable: true)!, "positive durability");
        Assert.ThrowsException<InvalidOperationException>(() => ItemDefinitionRules.ValidateForCreation(item, requireUsable: true));

        Assert.AreEqual(0, item.Durability);
    }

    [TestMethod]
    public void ValidateForCreation_ValuableWithZeroDurability_IsNotSubjectToUsabilityCheck()
    {
        var valuable = NewItem(ItemType.Valuable);
        valuable.Durability = 0;

        ItemDefinitionRules.ValidateForCreation(valuable, requireUsable: true);
    }

    [TestMethod]
    public void ValidateForCreation_ValidUsableCustomItem_Succeeds()
    {
        ItemDefinitionRules.ValidateForCreation(NewItem(), requireUsable: true);
    }

    [TestMethod]
    public void ValidateForPersistence_ExistingRunedEquipment_DoesNotModifyRelationshipsOrState()
    {
        var weapon = (Weapon)NewItem();
        weapon.Id = 25;
        weapon.InventoryId = 5;
        weapon.Inventory = new Inventory { Id = 5 };
        weapon.Inventory.Items.Add(weapon);
        weapon.Equip();
        weapon.Curse();

        var attachment = AttachRune(weapon);
        var owner = weapon.Inventory;
        var initialDurability = weapon.Durability;
        var initialValue = weapon.Value;

        ItemDefinitionRules.ValidateForPersistence(weapon);

        Assert.AreEqual(25, weapon.Id);
        Assert.AreEqual(5, weapon.InventoryId);
        Assert.AreSame(owner, weapon.Inventory);
        Assert.AreSame(weapon, owner.Items.Single());
        Assert.AreSame(attachment, weapon.EquippedRune);
        Assert.AreEqual(1, attachment.InventoryRune.Quantity);
        Assert.IsTrue(weapon.IsEquipped());
        Assert.IsTrue(weapon.IsCursed());
        Assert.AreEqual(initialDurability, weapon.Durability);
        Assert.AreEqual(initialValue, weapon.Value);
    }

    [TestMethod]
    public void ValidateForPersistence_InvalidDefinition_DoesNotNormalizeOrMutateValues()
    {
        var item = NewItem();
        item.Value = 5.555M;
        item.Weight = 2.25M;
        item.Name = "  Test  ";

        Assert.ThrowsException<InvalidOperationException>(() => ItemDefinitionRules.ValidateForPersistence(item));

        Assert.AreEqual(5.555M, item.Value);
        Assert.AreEqual(2.25M, item.Weight);
        Assert.AreEqual("  Test  ", item.Name);
    }

    [TestMethod]
    public void PublicItemRules_NullItem_ThrowsArgumentNullException()
    {
        Action[] calls =
        [
            () => ItemDefinitionRules.GetItemType(null!),
            () => ItemDefinitionRules.GetDiscriminator(null!),
            () => ItemDefinitionRules.GetIdentityError(null!),
            () => ItemDefinitionRules.GetMaximumGeneratedLevel(null!),
            () => ItemDefinitionRules.GetGenerationError(null!, 1),
            () => ItemDefinitionRules.GetDefinitionError(null!),
            () => ItemDefinitionRules.HasOwner(null!),
            () => ItemDefinitionRules.GetOwnershipError(null!),
            () => ItemDefinitionRules.GetPersistenceError(null!),
            () => ItemDefinitionRules.ValidateForPersistence(null!),
            () => ItemDefinitionRules.GetCreationError(null!),
            () => ItemDefinitionRules.ValidateForCreation(null!)
        ];

        foreach (var call in calls)
            Assert.ThrowsException<ArgumentNullException>(call);
    }

    #endregion

    #region Helpers

    private static Item NewItem(ItemType type = ItemType.Weapon)
    {
        var item = ItemDefinitionRules.Create(type);
        item.Name = "Test item";
        item.Description = "An item definition used for validation.";
        item.RequiredLevel = 2;
        item.Durability = 3;
        item.Weight = 2.25M;
        item.Value = 10.50M;

        switch (item)
        {
            case Weapon weapon:
                weapon.AttackPower = 10;
                weapon.DamageType = DamageType.Martial;
                break;

            case Armor armor:
                armor.DefensePower = 8;
                armor.Resistance = 4;
                armor.ArmorType = ArmorType.Head;
                break;

            case Consumable consumable:
                consumable.Power = 6;
                consumable.ConsumableType = ConsumableType.Health;
                break;
        }

        return item;
    }

    private static EquippedRune AttachRune(Item item)
    {
        Rune rune = item is Weapon ? new WeaponRune() : new ArmorRune();
        rune.Id = 3;
        rune.Name = "Test rune";
        rune.Power = 2;
        rune.Element = ElementType.Fire;
        rune.Rarity = RarityLevel.Common;

        var stack = new InventoryRune
        {
            InventoryId = item.InventoryId ?? 0,
            RuneId = rune.Id,
            Rune = rune,
            Tier = 1,
            Quantity = 1
        };

        if (item.Inventory != null)
        {
            stack.Inventory = item.Inventory;
            item.Inventory.Runes.Add(stack);
        }

        var attachment = new EquippedRune
        {
            InventoryId = stack.InventoryId,
            InventoryRune = stack,
            RuneId = rune.Id,
            Tier = 1,
            Weapon = item as Weapon,
            Armor = item as Armor,
            WeaponId = item is Weapon && item.Id > 0 ? item.Id : null,
            ArmorId = item is Armor && item.Id > 0 ? item.Id : null
        };

        stack.EquippedRunes.Add(attachment);
        ((IEquippable)item).EquipRune(attachment);

        return attachment;
    }

    private sealed class DerivedWeapon : Weapon { }
    private sealed class UnsupportedItem : Item { }

    #endregion
}