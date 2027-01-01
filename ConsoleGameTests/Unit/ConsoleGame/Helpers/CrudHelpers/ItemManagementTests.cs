using System.Globalization;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class ItemManagementTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IItemDao> _dao = null!;
    private ItemManagement _management = null!;
    private Item? _created;

    [TestInitialize]
    public void Initialize()
    {
        _input = new(MockBehavior.Strict);
        _output = new();
        _dao = new(MockBehavior.Strict);
        _management = new ItemManagement(_input.Object, _output.Object, _dao.Object);
        _created = null;
    }

    #region Constructor Tests

    [TestMethod]
    [DataRow("inputManager")]
    [DataRow("outputManager")]
    [DataRow("itemDao")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new ItemManagement(
            parameter == "inputManager" ? null! : _input.Object,
            parameter == "outputManager" ? null! : _output.Object,
            parameter == "itemDao" ? null! : _dao.Object));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    #endregion

    #region Creation by Level

    [TestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    [DataRow(ItemType.Valuable)]
    public void CreateItem_ByLevel_Confirmed_CreatesCorrectTypeAndGeneratedStats(ItemType type)
    {
        SetupCreation(type, 1);
        SetupText("Enter item required level", "5");
        SetupSubtype(type);
        SetupAdd();

        _management.CreateItem();

        var item = AssertCreated(type);
        Assert.AreEqual(5, item.RequiredLevel);
        Assert.IsTrue(item.Value > 0M);
        Assert.AreEqual(Math.Round(item.Value, 2), item.Value);

        switch (item)
        {
            case Weapon weapon:
                Assert.AreEqual(DamageType.Magical, weapon.DamageType);
                Assert.IsTrue(weapon.AttackPower >= 30 && weapon.AttackPower < 45);
                Assert.AreEqual(Item.MAX_DURABILITY, weapon.Durability);
                break;

            case Armor armor:
                Assert.AreEqual(ArmorType.Chest, armor.ArmorType);
                Assert.IsTrue(armor.DefensePower >= 0 && armor.Resistance >= 0);
                Assert.IsTrue(armor.DefensePower + armor.Resistance >= 25 && armor.DefensePower + armor.Resistance < 40);
                Assert.AreEqual(Item.MAX_DURABILITY, armor.Durability);
                break;

            case Consumable consumable:
                Assert.AreEqual(ConsumableType.Health, consumable.ConsumableType);
                Assert.IsTrue(consumable.Power >= 15 && consumable.Power < 25);
                Assert.AreEqual(Consumable.MAX_USES, consumable.Durability);
                break;

            case Valuable:
                Assert.AreEqual(2, item.Durability);
                break;
        }

        _input.Verify(i => i.ReadOptionalString("Enter item durability", null), Times.Never);
    }

    [TestMethod]
    public void CreateItem_ByLevel_InvalidLevelAndOverflowRisk_Retry()
    {
        SetupCreation(ItemType.Weapon, 1);
        SetupTextSequence("Enter item required level", "-1", "0", "abc", int.MaxValue.ToString(CultureInfo.CurrentCulture), "5");
        SetupSubtype(ItemType.Weapon);
        SetupAdd();

        _management.CreateItem();

        Assert.AreEqual(5, AssertCreated(ItemType.Weapon).RequiredLevel);
        _input.Verify(i => i.ReadOptionalString("Enter item required level", null), Times.Exactly(5));
        VerifyMessage("Invalid input.");
    }

    #endregion

    #region Creation by Explicit Statistics

    [TestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    [DataRow(ItemType.Valuable)]
    public void CreateItem_ByStats_Confirmed_PreservesEnteredStatsAndInfersLevel(ItemType type)
    {
        SetupManualCreation(type);
        SetupAdd();

        _management.CreateItem();

        var item = AssertCreated(type);

        var expectedDurability = type switch
        {
            ItemType.Weapon or ItemType.Armor => Item.MAX_DURABILITY,
            ItemType.Consumable => Consumable.MAX_USES,
            ItemType.Valuable => item.RequiredLevel % 2 + 1,
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        Assert.AreEqual(expectedDurability, item.Durability);
        _input.Verify(i => i.ReadOptionalString("Enter item durability", null), Times.Never);
        Assert.IsTrue(item.RequiredLevel >= 1);

        switch (item)
        {
            case Weapon weapon:
                Assert.AreEqual(30, weapon.AttackPower);
                Assert.AreEqual(DamageType.Magical, weapon.DamageType);
                Assert.AreEqual(4, weapon.RequiredLevel);
                Assert.IsTrue(weapon.Value > 0M);
                break;

            case Armor armor:
                Assert.AreEqual(0, armor.DefensePower);
                Assert.AreEqual(26, armor.Resistance);
                Assert.AreEqual(ArmorType.Chest, armor.ArmorType);
                Assert.AreEqual(4, armor.RequiredLevel);
                Assert.IsTrue(armor.Value > 0M);
                break;

            case Consumable consumable:
                Assert.AreEqual(20, consumable.Power);
                Assert.AreEqual(ConsumableType.Health, consumable.ConsumableType);
                Assert.AreEqual(5, consumable.RequiredLevel);
                Assert.IsTrue(consumable.Value > 0M);
                break;

            case Valuable:
                Assert.AreEqual(100M, item.Value, "An explicitly entered valuable price must not be randomized.");
                Assert.IsTrue(item.RequiredLevel > 1);
                break;
        }
    }

    [TestMethod]
    public void CreateItem_ByStats_WeaponValueUsesInferredRequiredLevel()
    {
        SetupManualCreation(ItemType.Weapon);
        SetupText("Enter item attack power", "750");
        SetupAdd();

        _management.CreateItem();

        var weapon = (Weapon)AssertCreated(ItemType.Weapon);
        Assert.AreEqual(100, weapon.RequiredLevel);
        Assert.AreEqual(Item.MAX_DURABILITY, weapon.Durability);

        // The current pricing formula uses a 0.9–1.1 variance.
        // Check a conservative minimum, not a specific randomized price.
        decimal normalizedDurability = 5.5M;
        decimal baseValue = (decimal)Math.Pow(100, 1.15) * 1.5M;
        decimal minimumValue = (baseValue + normalizedDurability * 1.5M + 750 * 1.2M) * 0.9M
                               + 750 * 0.5M + normalizedDurability * 0.2M + 100 * 0.5M;

        Assert.IsTrue(weapon.Value >= minimumValue - 0.02M,
            "Value must be calculated after RequiredLevel is inferred, not at level zero.");
    }

    [TestMethod]
    [DataRow("0", "26", 0, 26)]
    [DataRow("26", "0", 26, 0)]
    [DataRow("0", "0", 0, 0)]
    public void CreateItem_ByStats_Armor_AllowsZeroDefenseOrResistance(string defense, string resistance, int expectedDefense, int expectedResistance)
    {
        SetupManualCreation(ItemType.Armor);
        SetupText("Enter item defense power", defense);
        SetupText("Enter item resistance", resistance);
        SetupAdd();

        _management.CreateItem();

        var armor = (Armor)AssertCreated(ItemType.Armor);
        Assert.AreEqual(expectedDefense, armor.DefensePower);
        Assert.AreEqual(expectedResistance, armor.Resistance);
        Assert.IsTrue(armor.RequiredLevel >= 1);
    }

    [TestMethod]
    public void CreateItem_ByStats_Armor_ReforgeSumOverflow_RetriesResistance()
    {
        SetupManualCreation(ItemType.Armor);
        SetupText("Enter item defense power", "10");
        SetupTextSequence("Enter item resistance", int.MaxValue.ToString(CultureInfo.CurrentCulture), "16");
        SetupAdd();

        _management.CreateItem();

        var armor = (Armor)AssertCreated(ItemType.Armor);
        Assert.AreEqual(10, armor.DefensePower);
        Assert.AreEqual(16, armor.Resistance);
        _input.Verify(i => i.ReadOptionalString("Enter item resistance", null), Times.Exactly(2));
    }

    [TestMethod]
    [DataRow(ItemType.Weapon, "Enter item attack power")]
    [DataRow(ItemType.Consumable, "Enter item power")]
    public void CreateItem_ByStats_NegativePowerRejected_ZeroAccepted(ItemType type, string prompt)
    {
        SetupManualCreation(type);
        SetupTextSequence(prompt, "-1", "0");
        SetupAdd();

        _management.CreateItem();

        var item = AssertCreated(type);
        Assert.AreEqual(0, item is Weapon weapon ? weapon.AttackPower : ((Consumable)item).Power);
        _input.Verify(i => i.ReadOptionalString(prompt, null), Times.Exactly(2));
    }

    [TestMethod]
    [DataRow("9", 1, 2)]
    [DataRow("14", 2, 1)]
    public void CreateItem_ByStats_Valuable_DurabilityMatchesInferredLevel(string value, int level, int durability)
    {
        SetupManualCreation(ItemType.Valuable);
        SetupText("Enter item value", value);
        SetupAdd();

        _management.CreateItem();

        var valuable = AssertCreated(ItemType.Valuable);

        Assert.AreEqual(decimal.Parse(value, CultureInfo.CurrentCulture), valuable.Value);
        Assert.AreEqual(level, valuable.RequiredLevel);
        Assert.AreEqual(durability, valuable.Durability);
        _input.Verify(i => i.ReadOptionalString("Enter item durability", null), Times.Never);
    }

    [TestMethod]
    public void CreateItem_WeightValidation_RejectsNegativePrecisionAndOverflow()
    {
        SetupManualCreation(ItemType.Weapon);
        SetupTextSequence("Enter item weight", "-1", Format(0.001M), "10000000000000000", "0");
        SetupAdd();

        _management.CreateItem();

        Assert.AreEqual(0M, AssertCreated(ItemType.Weapon, 0M).Weight);
        _input.Verify(i => i.ReadOptionalString("Enter item weight", null), Times.Exactly(4));
    }

    [TestMethod]
    public void CreateItem_ValuableValueValidation_RejectsInvalidAndAcceptsZero()
    {
        SetupManualCreation(ItemType.Valuable);
        SetupTextSequence("Enter item value", "-1", Format(0.001M), "10000000000000000", "0");
        SetupAdd();

        _management.CreateItem();

        var valuable = AssertCreated(ItemType.Valuable);
        Assert.AreEqual(0M, valuable.Value);
        Assert.AreEqual(1, valuable.RequiredLevel);
        _input.Verify(i => i.ReadOptionalString("Enter item value", null), Times.Exactly(4));
    }

    #endregion

    #region Creation Cancellation and Failures

    [TestMethod]
    public void CreateItem_TypeCancelled_DoesNotWrite()
    {
        _input.Setup(i => i.GetOptionalEnumChoice<ItemType>("Select item type to create")).Returns((ItemType?)null);

        _management.CreateItem();

        VerifyMessage("Item creation cancelled.");
        VerifyNoWrites();
        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
    }

    [TestMethod]
    public void CreateItem_MethodCancelled_DoesNotWrite()
    {
        _input.Setup(i => i.GetOptionalEnumChoice<ItemType>("Select item type to create")).Returns(ItemType.Weapon);
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(0);

        _management.CreateItem();

        VerifyMessage("Item creation cancelled.");
        VerifyNoWrites();
        _input.Verify(i => i.ReadOptionalString(It.IsAny<string>(), null), Times.Never);
    }

    [TestMethod]
    [DataRow("Enter item name")]
    [DataRow("Enter item description")]
    [DataRow("Enter item weight")]
    [DataRow("Enter item required level")]
    public void CreateItem_ByLevel_FieldCancelled_DoesNotWrite(string prompt)
    {
        SetupCreation(ItemType.Weapon, 1);
        SetupText("Enter item required level", "5");
        SetupSubtype(ItemType.Weapon);
        SetupText(prompt, null);

        _management.CreateItem();

        VerifyMessage("Item creation cancelled.");
        VerifyNoWrites();
        _input.Verify(i => i.ReadOptionalString(prompt, null), Times.Once);
        VerifyNoConfirmation();
    }

    [TestMethod]
    [DataRow(ItemType.Weapon, "Enter item attack power")]
    [DataRow(ItemType.Armor, "Enter item defense power")]
    [DataRow(ItemType.Armor, "Enter item resistance")]
    [DataRow(ItemType.Consumable, "Enter item power")]
    [DataRow(ItemType.Valuable, "Enter item value")]
    public void CreateItem_ByStats_FieldCancelled_DoesNotWrite(ItemType type, string prompt)
    {
        SetupManualCreation(type);
        SetupText(prompt, null);

        _management.CreateItem();

        VerifyMessage("Item creation cancelled.");
        VerifyNoWrites();
        _input.Verify(i => i.ReadOptionalString(prompt, null), Times.Once);
        VerifyNoConfirmation();
    }

    [TestMethod]
    [DataRow(ItemType.Weapon, 1)]
    [DataRow(ItemType.Armor, 2)]
    [DataRow(ItemType.Consumable, 2)]
    public void CreateItem_SubtypeCancelled_DoesNotWrite(ItemType type, int method)
    {
        SetupCreation(type, method);

        if (method == 1)
            SetupText("Enter item required level", "5");

        switch (type)
        {
            case ItemType.Weapon:
                _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select item damage type")).Returns((DamageType?)null);
                break;

            case ItemType.Armor:
                _input.Setup(i => i.GetOptionalEnumChoice<ArmorType>("Select item armor type")).Returns((ArmorType?)null);
                break;

            case ItemType.Consumable:
                _input.Setup(i => i.GetOptionalEnumChoice<ConsumableType>("Select item consumable type")).Returns((ConsumableType?)null);
                break;
        }

        _management.CreateItem();

        VerifyMessage("Item creation cancelled.");
        VerifyNoWrites();
        VerifyNoConfirmation();
    }

    [TestMethod]
    public void CreateItem_ConfirmationDeclined_DoesNotWrite()
    {
        SetupManualCreation(ItemType.Weapon);
        Confirm("creation of item [Test Item]", false);

        _management.CreateItem();

        VerifyMessage("Item creation cancelled.");
        _input.Verify(i => i.ConfirmAction("creation of item [Test Item]"), Times.Once);
        VerifyNoWrites();
    }

    [TestMethod]
    public void CreateItem_DaoRejection_DisplaysFailure()
    {
        SetupManualCreation(ItemType.Weapon);
        Confirm("creation of item [Test Item]", true);
        _dao.Setup(d => d.AddItem(It.IsAny<Item>())).Throws(new InvalidOperationException("Injected creation rejection"));

        _management.CreateItem();

        VerifyMessage("Item creation failed: Injected creation rejection");
        _dao.Verify(d => d.AddItem(It.IsAny<Item>()), Times.Once);
    }

    #endregion

    #region Editing

    [TestMethod]
    public void EditItem_NoItems_DoesNotPromptOrWrite()
    {
        _dao.Setup(d => d.GetAllNonCoreItems()).Returns([]);

        _management.EditItem();

        VerifyMessage("No items available to edit.");
        _input.VerifyNoOtherCalls();
        VerifyNoWrites();
    }

    [TestMethod]
    public void EditItem_SelectionCancelled_DoesNotWrite()
    {
        SetupSelection(NewWeapon(), "edit", null);

        _management.EditItem();

        VerifyMessage("Item selection cancelled.");
        VerifyNoWrites();
    }

    [TestMethod]
    public void EditItem_CoreItemRejected_DoesNotWrite()
    {
        var weapon = NewWeapon();
        weapon.IsCore = true;
        SetupSelection(weapon, "edit", weapon);

        _management.EditItem();

        VerifyMessage("Core game items cannot be modified.");
        VerifyNoWrites();
        VerifyNoConfirmation();
    }

    [TestMethod]
    public void EditItem_ConfirmedSave_AppliesStagedWeaponFieldsOnlyAfterConfirmation()
    {
        var weapon = NewWeapon();
        var original = Snapshot(weapon);

        SetupEdit(weapon, 8, 1, 2, 3, 4, 5, 6, 7, 8);
        SetupWeaponEdits();

        _input.Setup(i => i.ConfirmAction(SavePrompt(weapon))).Returns(() =>
        {
            Assert.AreEqual(original, Snapshot(weapon));
            return true;
        });

        _dao.Setup(d => d.UpdateItem(weapon)).Callback<Item>(item =>
        {
            Assert.AreSame(weapon, item);
            AssertEditedWeapon(weapon);
        });

        _management.EditItem();

        AssertEditedWeapon(weapon);
        _dao.Verify(d => d.UpdateItem(weapon), Times.Once);
    }

    [TestMethod]
    public void EditItem_Armor_UsesExpectedSaveChoiceAndAllowsZeroDefense()
    {
        var armor = NewArmor();
        SetupEdit(armor, 9, 6, 7, 8, 9);

        _input.Setup(i => i.GetOptionalEnumChoice<ArmorType>("Select new armor type")).Returns(ArmorType.Arms);
        SetupText("Enter new defense power", "0");
        SetupText("Enter new resistance", "25");
        Confirm(SavePrompt(armor), true);
        _dao.Setup(d => d.UpdateItem(armor));

        _management.EditItem();

        Assert.AreEqual(ArmorType.Arms, armor.ArmorType);
        Assert.AreEqual(0, armor.DefensePower);
        Assert.AreEqual(25, armor.Resistance);
        Assert.AreEqual(40, armor.Durability);

        VerifyMessage($"Durability: 40/{Item.MAX_DURABILITY} (read-only)");

        _dao.Verify(d => d.UpdateItem(armor), Times.Once);
        _input.Verify(i => i.ReadMenuChoice(9, true), Times.Exactly(4));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(Consumable.MAX_USES)]
    public void EditItem_Consumable_ZeroPower_PreservesRemainingUses(int remainingUses)
    {
        var item = new Consumable
        {
            Id = 20,
            Name = "Potion",
            Description = "Test",
            RequiredLevel = 1,
            Value = 10M,
            Weight = 0M,
            Durability = remainingUses,
            Power = 5,
            ConsumableType = ConsumableType.Health
        };

        SetupEdit(item, 7, 6, 7);
        SetupText("Enter new power", "0");
        Confirm(SavePrompt(item), true);
        _dao.Setup(d => d.UpdateItem(item));

        _management.EditItem();

        Assert.AreEqual(remainingUses, item.Durability);
        Assert.AreEqual(0, item.Power);
        Assert.AreEqual(ConsumableType.Health, item.ConsumableType);

        VerifyMessage($"Remaining uses: {remainingUses}/{Consumable.MAX_USES} (read-only)");

        _dao.Verify(d => d.UpdateItem(item), Times.Once);
    }

    [TestMethod]
    public void EditItem_Valuable_ZeroValueAndLevelChange_PreserveDurability()
    {
        var item = new Valuable
        {
            Id = 20,
            Name = "Ruby",
            Description = "Test",
            RequiredLevel = 1,
            Value = 10M,
            Weight = 0M,
            Durability = 2
        };

        SetupEdit(item, 6, 3, 4, 6);
        SetupText("Enter new level", "2");
        SetupText("Enter new value", "0");
        Confirm(SavePrompt(item), true);
        _dao.Setup(d => d.UpdateItem(item));

        _management.EditItem();

        Assert.AreEqual(0M, item.Value);
        Assert.AreEqual(2, item.RequiredLevel);
        Assert.AreEqual(2, item.Durability);
        _dao.Verify(d => d.UpdateItem(item), Times.Once);
    }

    [TestMethod]
    [DataRow(1, "Enter new name")]
    [DataRow(2, "Enter new description")]
    [DataRow(3, "Enter new level")]
    [DataRow(4, "Enter new value")]
    [DataRow(5, "Enter new weight")]
    [DataRow(7, "Enter new attack power")]
    public void EditItem_CancelledField_RetainsOriginalValue(int choice, string prompt)
    {
        var weapon = NewWeapon();
        var original = Snapshot(weapon);

        SetupEdit(weapon, 8, choice, 8, 0);
        SetupText(prompt, null);

        _management.EditItem();

        Assert.AreEqual(original, Snapshot(weapon));
        VerifyMessage("Field edit cancelled.");
        VerifyMessage("No changes to save.");
        VerifyNoWrites();
        VerifyNoConfirmation();
    }

    [TestMethod]
    public void EditItem_CancelledEnum_RetainsOriginalValue()
    {
        var weapon = NewWeapon();
        var original = Snapshot(weapon);

        SetupEdit(weapon, 8, 6, 8, 0);
        _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select new damage type")).Returns((DamageType?)null);

        _management.EditItem();

        Assert.AreEqual(original, Snapshot(weapon));
        VerifyNoWrites();
        VerifyNoConfirmation();
    }

    [TestMethod]
    public void EditItem_NoChanges_DoesNotSaveOrConfirm()
    {
        var weapon = NewWeapon();
        SetupEdit(weapon, 8, 8, 0);

        _management.EditItem();

        VerifyMessage("No changes to save.");
        VerifyNoWrites();
        VerifyNoConfirmation();
    }

    [TestMethod]
    public void EditItem_DiscardAllChanges_DoesNotMutateOriginal()
    {
        var weapon = NewWeapon();
        var original = Snapshot(weapon);

        SetupEdit(weapon, 8, 1, 2, 3, 4, 5, 6, 7, 0);
        SetupWeaponEdits();

        _input.Setup(i => i.ConfirmAction(DiscardPrompt(weapon))).Returns(() =>
        {
            Assert.AreEqual(original, Snapshot(weapon));
            return true;
        });

        _management.EditItem();

        Assert.AreEqual(original, Snapshot(weapon));
        VerifyNoWrites();
    }

    [TestMethod]
    public void EditItem_SaveDeclined_ThenDiscarded_DoesNotMutateOriginal()
    {
        var weapon = NewWeapon();
        var original = Snapshot(weapon);

        SetupEdit(weapon, 8, 1, 8, 0);
        SetupText("Enter new name", "Changed Sword");
        Confirm(SavePrompt(weapon), false);
        Confirm(DiscardPrompt(weapon), true);

        _management.EditItem();

        Assert.AreEqual(original, Snapshot(weapon));
        VerifyNoWrites();

        _input.Verify(i => i.ConfirmAction(SavePrompt(weapon)), Times.Once);
        _input.Verify(i => i.ConfirmAction(DiscardPrompt(weapon)), Times.Once);
    }

    [TestMethod]
    public void EditItem_SaveDeclined_ThenConfirmed_RetainsStagedValues()
    {
        var weapon = NewWeapon();

        SetupEdit(weapon, 8, 1, 8, 8);
        SetupText("Enter new name", "Changed Sword");
        _input.SetupSequence(i => i.ConfirmAction(SavePrompt(weapon))).Returns(false).Returns(true);
        _dao.Setup(d => d.UpdateItem(weapon));

        _management.EditItem();

        Assert.AreEqual("Changed Sword", weapon.Name);
        _dao.Verify(d => d.UpdateItem(weapon), Times.Once);
        _input.Verify(i => i.ReadOptionalString("Enter new name", null), Times.Once);
    }

    [TestMethod]
    public void EditItem_DiscardDeclined_ThenSaved_RetainsStagedValues()
    {
        var weapon = NewWeapon();

        SetupEdit(weapon, 8, 1, 0, 8);
        SetupText("Enter new name", "Changed Sword");
        Confirm(DiscardPrompt(weapon), false);
        Confirm(SavePrompt(weapon), true);
        _dao.Setup(d => d.UpdateItem(weapon));

        _management.EditItem();

        Assert.AreEqual("Changed Sword", weapon.Name);
        _dao.Verify(d => d.UpdateItem(weapon), Times.Once);
    }

    [TestMethod]
    public void EditItem_EquippedArmor_CannotChangeSlot()
    {
        var armor = NewArmor();
        armor.Equip();

        SetupEdit(armor, 9, 6, 0);

        _management.EditItem();

        Assert.AreEqual(ArmorType.Head, armor.ArmorType);
        Assert.IsTrue(armor.IsEquipped());

        VerifyMessage("Unequip this armor");
        _input.Verify(i => i.GetOptionalEnumChoice<ArmorType>(It.IsAny<string>()), Times.Never);
        VerifyNoWrites();
    }

    [TestMethod]
    public void EditItem_OwnedRunedWeapon_PreservesIdentityOwnershipAndRuntimeState()
    {
        var weapon = NewWeapon();
        var player = CreatePlayer("Hero", CreateArchetype("Warrior", ArchetypeType.Martial), CreateInventory(100));

        player.Id = 1;
        player.Inventory.Id = 2;
        player.Inventory.AddItem(weapon);

        weapon.Equip();
        weapon.Curse();

        var rune = CreateRune("Test Rune", 3, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon);
        rune.Id = 30;

        var stack = new InventoryRune
        {
            InventoryId = player.Inventory.Id,
            Inventory = player.Inventory,
            RuneId = rune.Id,
            Rune = rune,
            Tier = 1,
            Quantity = 1
        };

        player.Inventory.Runes.Add(stack);
        player.EquipRune(weapon, stack);

        var attachment = weapon.EquippedRune;
        Assert.IsNotNull(attachment);

        SetupEdit(weapon, 8, 1, 7, 8);
        SetupText("Enter new name", "Changed Sword");
        SetupText("Enter new attack power", "40");
        Confirm(SavePrompt(weapon), true);
        _dao.Setup(d => d.UpdateItem(weapon));

        _management.EditItem();

        Assert.AreEqual(20, weapon.Id);
        Assert.AreEqual("Changed Sword", weapon.Name);
        Assert.AreEqual(40, weapon.AttackPower);
        Assert.AreEqual(40, weapon.Durability);
        Assert.AreEqual((int?)player.Inventory.Id, weapon.InventoryId);

        Assert.AreSame(player.Inventory, weapon.Inventory);
        Assert.AreSame(attachment, weapon.EquippedRune);

        Assert.AreEqual(1, stack.Quantity);
        Assert.IsTrue(weapon.IsEquipped());
        Assert.IsTrue(weapon.IsCursed());

        _dao.Verify(d => d.UpdateItem(weapon), Times.Once);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(40)]
    [DataRow(Item.MAX_DURABILITY)]
    public void EditItem_Weapon_PreservesExistingDurability(int durability)
    {
        var weapon = NewWeapon();
        weapon.Durability = durability;

        SetupEdit(weapon, 8, 7, 8);
        SetupText("Enter new attack power", "40");
        Confirm(SavePrompt(weapon), true);

        _dao.Setup(d => d.UpdateItem(weapon))
            .Callback<Item>(item => Assert.AreEqual(durability, item.Durability));

        _management.EditItem();

        Assert.AreEqual(durability, weapon.Durability);
        Assert.AreEqual(40, weapon.AttackPower);

        VerifyMessage($"Durability: {durability}/{Item.MAX_DURABILITY} (read-only)");

        _input.Verify(i => i.ReadOptionalString("Enter new durability", null), Times.Never);
        _dao.Verify(d => d.UpdateItem(weapon), Times.Once);
    }

    [TestMethod]
    public void EditItem_ConditionChangesDuringConfirmation_DoesNotOverwriteCurrentDurability()
    {
        var weapon = NewWeapon();

        SetupEdit(weapon, 8, 7, 8);
        SetupText("Enter new attack power", "40");

        _input.Setup(i => i.ConfirmAction(SavePrompt(weapon))).Returns(() =>
        {
            weapon.Durability = 37;
            return true;
        });

        _dao.Setup(d => d.UpdateItem(weapon))
            .Callback<Item>(item => Assert.AreEqual(37, item.Durability));

        _management.EditItem();

        Assert.AreEqual(37, weapon.Durability);
        Assert.AreEqual(40, weapon.AttackPower);
        _dao.Verify(d => d.UpdateItem(weapon), Times.Once);
    }

    [TestMethod]
    public void EditItem_InventoryRejection_RestoresDefinitionWithoutChangingCondition()
    {
        var weapon = NewWeapon();
        var original = Snapshot(weapon);

        SetupEdit(weapon, 8, 5, 8);
        SetupText("Enter new weight", "2");
        Confirm(SavePrompt(weapon), true);

        _dao.Setup(d => d.UpdateItem(weapon))
            .Throws(new InventoryException("Capacity exceeded."));

        _management.EditItem();

        Assert.AreEqual(original, Snapshot(weapon));

        VerifyMessage("Item update failed: Capacity exceeded.");

        _dao.Verify(d => d.UpdateItem(weapon), Times.Once);
    }

    [TestMethod]
    public void EditItem_ExpectedUpdateFailure_RestoresOriginalValues()
    {
        var weapon = NewWeapon();
        var original = Snapshot(weapon);

        SetupEdit(weapon, 8, 1, 2, 3, 4, 5, 6, 7, 8);
        SetupWeaponEdits();
        Confirm(SavePrompt(weapon), true);

        _dao.Setup(d => d.UpdateItem(weapon))
            .Throws(new InvalidOperationException("Injected update rejection"));

        _management.EditItem();

        Assert.AreEqual(original, Snapshot(weapon));

        VerifyMessage("Item update failed: Injected update rejection");

        _dao.Verify(d => d.UpdateItem(weapon), Times.Once);
    }

    [TestMethod]
    public void EditItem_UnexpectedUpdateFailure_RestoresValuesAndPropagates()
    {
        var weapon = NewWeapon();
        var original = Snapshot(weapon);

        SetupEdit(weapon, 8, 1, 7, 8);
        SetupText("Enter new name", "Changed Sword");
        SetupText("Enter new attack power", "40");
        Confirm(SavePrompt(weapon), true);

        var expected = new ApplicationException("Unexpected failure");
        _dao.Setup(d => d.UpdateItem(weapon)).Throws(expected);

        var actual = Assert.ThrowsException<ApplicationException>(() => _management.EditItem());

        Assert.AreSame(expected, actual);
        Assert.AreEqual(original, Snapshot(weapon));
    }

    #endregion

    #region Deletion

    [TestMethod]
    public void DeleteItem_NoItems_DoesNotPromptOrWrite()
    {
        _dao.Setup(d => d.GetAllNonCoreItems()).Returns([]);

        _management.DeleteItem();

        VerifyMessage("No items available to delete.");
        _input.VerifyNoOtherCalls();
        VerifyNoWrites();
    }

    [TestMethod]
    public void DeleteItem_SelectionCancelled_DoesNotWrite()
    {
        SetupSelection(NewWeapon(), "delete", null);

        _management.DeleteItem();

        VerifyMessage("Item selection cancelled.");
        VerifyNoWrites();
        VerifyNoConfirmation();
    }

    [TestMethod]
    public void DeleteItem_CoreItemRejected_DoesNotWrite()
    {
        var item = NewWeapon();
        item.IsCore = true;

        SetupSelection(item, "delete", item);

        _management.DeleteItem();

        VerifyMessage("Core game items cannot be modified.");
        VerifyNoWrites();
        VerifyNoConfirmation();
    }

    [TestMethod]
    public void DeleteItem_Confirmed_DeletesSelectedItem()
    {
        var item = NewWeapon();

        SetupSelection(item, "delete", item);
        Confirm(DeletePrompt(item), true);
        _dao.Setup(d => d.DeleteItem(item));

        _management.DeleteItem();

        _dao.Verify(d => d.DeleteItem(item), Times.Once);
        VerifyMessage("deleted successfully.");
    }

    [TestMethod]
    public void DeleteItem_OwnedEquipment_Declined_WarnsWithoutDeleting()
    {
        var weapon = NewWeapon();
        weapon.InventoryId = 5;

        SetupSelection(weapon, "delete", weapon);
        Confirm(DeletePrompt(weapon), false);

        _management.DeleteItem();

        VerifyMessage("Warning: This item belongs to a player or monster.");
        VerifyMessage("Deleting equipment also destroys any attached rune.");
        VerifyMessage("Item deletion cancelled.");
        VerifyNoWrites();
    }

    [TestMethod]
    public void DeleteItem_DaoRejection_DisplaysFailure()
    {
        var item = NewWeapon();

        SetupSelection(item, "delete", item);
        Confirm(DeletePrompt(item), true);

        _dao.Setup(d => d.DeleteItem(item))
            .Throws(new InvalidOperationException("Injected deletion rejection"));

        _management.DeleteItem();

        VerifyMessage("Item deletion failed: Injected deletion rejection");

        _dao.Verify(d => d.DeleteItem(item), Times.Once);
    }

    #endregion

    #region Helpers

    private static string Format(decimal value) =>
        value.ToString(CultureInfo.CurrentCulture);

    private void SetupText(string prompt, string? value) =>
        _input.Setup(i => i.ReadOptionalString(prompt, null)).Returns(value);

    private void SetupTextSequence(string prompt, params string?[] values)
    {
        var sequence = _input.SetupSequence(i => i.ReadOptionalString(prompt, null));

        foreach (var value in values)
            sequence.Returns(value);

        sequence.Throws(new ApplicationException("Unexpected additional input."));
    }

    private void Confirm(string prompt, bool value) =>
        _input.Setup(i => i.ConfirmAction(prompt)).Returns(value);

    private void SetupCreation(ItemType type, int method)
    {
        _input.Setup(i => i.GetOptionalEnumChoice<ItemType>("Select item type to create")).Returns(type);
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(method);

        SetupText("Enter item name", "Test Item");
        SetupText("Enter item description", "Test description");
        SetupText("Enter item weight", Format(1.25M));
    }

    private void SetupSubtype(ItemType type)
    {
        switch (type)
        {
            case ItemType.Weapon:
                _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select item damage type")).Returns(DamageType.Magical);
                break;

            case ItemType.Armor:
                _input.Setup(i => i.GetOptionalEnumChoice<ArmorType>("Select item armor type")).Returns(ArmorType.Chest);
                break;

            case ItemType.Consumable:
                _input.Setup(i => i.GetOptionalEnumChoice<ConsumableType>("Select item consumable type")).Returns(ConsumableType.Health);
                break;
        }
    }

    private void SetupManualCreation(ItemType type)
    {
        SetupCreation(type, 2);
        SetupSubtype(type);

        switch (type)
        {
            case ItemType.Weapon:
                SetupText("Enter item attack power", "30");
                break;

            case ItemType.Armor:
                SetupText("Enter item defense power", "0");
                SetupText("Enter item resistance", "26");
                break;

            case ItemType.Consumable:
                SetupText("Enter item power", "20");
                break;

            case ItemType.Valuable:
                SetupText("Enter item value", "100");
                break;
        }
    }

    private void SetupAdd()
    {
        Confirm("creation of item [Test Item]", true);
        _dao.Setup(d => d.AddItem(It.IsAny<Item>())).Callback<Item>(item => _created = item);
    }

    private Item AssertCreated(ItemType type, decimal weight = 1.25M)
    {
        Assert.IsNotNull(_created);

        Assert.AreEqual(type.ToString(), _created.GetType().Name);
        Assert.AreEqual(type.ToString(), _created.ItemType);
        Assert.AreEqual("Test Item", _created.Name);
        Assert.AreEqual("Test description", _created.Description);
        Assert.AreEqual(weight, _created.Weight);

        Assert.IsFalse(_created.IsCore);
        Assert.IsNull(_created.InventoryId);
        Assert.IsNull(_created.MonsterId);

        _dao.Verify(d => d.AddItem(It.IsAny<Item>()), Times.Once);
        _input.Verify(i => i.ConfirmAction("creation of item [Test Item]"), Times.Once);

        return _created;
    }

    private static Weapon NewWeapon() => new()
    {
        Id = 20,
        Name = "Sword",
        Description = "Original description",
        RequiredLevel = 2,
        Value = 20M,
        Weight = 1M,
        Durability = 40,
        AttackPower = 15,
        DamageType = DamageType.Martial
    };

    private static Armor NewArmor() => new()
    {
        Id = 20,
        Name = "Helmet",
        Description = "Original description",
        RequiredLevel = 2,
        Value = 20M,
        Weight = 1M,
        Durability = 40,
        DefensePower = 10,
        Resistance = 3,
        ArmorType = ArmorType.Head
    };

    private void SetupSelection(Item item, string action, Item? selected)
    {
        _dao.Setup(d => d.GetAllNonCoreItems()).Returns([item]);

        _input.Setup(i => i.Selector(
            It.IsAny<List<Item>>(),
            It.IsAny<Func<Item, string>>(),
            $"Select item to {action}",
            It.IsAny<Func<Item, ConsoleColor>?>())).Returns(selected);
    }

    private void SetupEdit(Item item, int max, params int[] choices)
    {
        SetupSelection(item, "edit", item);

        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(max, true));

        foreach (var choice in choices)
            sequence.Returns(choice);

        sequence.Throws(new ApplicationException("Unexpected additional edit input."));
    }

    private static string SavePrompt(Item item) =>
        $"saving changes to item [{item.Name}] (ID: {item.Id})";

    private static string DiscardPrompt(Item item) =>
        $"discarding unsaved changes to [{item.Name}]";

    private static string DeletePrompt(Item item) =>
        $"deletion of item [{item.Name}] (ID: {item.Id})";

    private void SetupWeaponEdits()
    {
        SetupText("Enter new name", "Changed Sword");
        SetupText("Enter new description", "Changed description");
        SetupText("Enter new level", "5");
        SetupText("Enter new value", "100");
        SetupText("Enter new weight", "2");

        _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select new damage type")).Returns(DamageType.Hybrid);

        SetupText("Enter new attack power", "40");
    }

    private static void AssertEditedWeapon(Weapon weapon)
    {
        Assert.AreEqual("Changed Sword", weapon.Name);
        Assert.AreEqual("Changed description", weapon.Description);
        Assert.AreEqual(5, weapon.RequiredLevel);
        Assert.AreEqual(100M, weapon.Value);
        Assert.AreEqual(40, weapon.Durability);
        Assert.AreEqual(2M, weapon.Weight);
        Assert.AreEqual(DamageType.Hybrid, weapon.DamageType);
        Assert.AreEqual(40, weapon.AttackPower);
    }

    private static (string Name, string Description, int Level, decimal Value, int Durability,
        decimal Weight, int Attack, DamageType Damage) Snapshot(Weapon weapon) =>
        (weapon.Name, weapon.Description, weapon.RequiredLevel, weapon.Value, weapon.Durability,
            weapon.Weight, weapon.AttackPower, weapon.DamageType);

    private void VerifyNoWrites()
    {
        _dao.Verify(d => d.AddItem(It.IsAny<Item>()), Times.Never);
        _dao.Verify(d => d.UpdateItem(It.IsAny<Item>()), Times.Never);
        _dao.Verify(d => d.DeleteItem(It.IsAny<Item>()), Times.Never);
    }

    private void VerifyNoConfirmation() =>
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);

    private void VerifyMessage(string expected) =>
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains(expected)),
            It.IsAny<ConsoleColor>()), Times.AtLeastOnce);

    #endregion
}