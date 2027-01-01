using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers;

[TestClass]
public class CombatItemHelperTests
{
    private Mock<IInputManager> _equipmentInput = null!;
    private Mock<IInputManager> _consumableInput = null!;

    private Mock<IOutputManager> _equipmentOutput = null!;
    private Mock<IOutputManager> _consumableOutput = null!;

    private EquipmentHelper _equipmentHelper = null!;
    private CombatConsumableHelper _consumableHelper = null!;
    private CombatItemHelper _helper = null!;

    private Player _player = null!;

    [TestInitialize]
    public void Setup()
    {
        _equipmentInput = new Mock<IInputManager>(MockBehavior.Strict);
        _consumableInput = new Mock<IInputManager>(MockBehavior.Strict);

        _equipmentOutput = new Mock<IOutputManager>();
        _consumableOutput = new Mock<IOutputManager>();

        _equipmentInput.Setup(x => x.ConfirmAction(It.IsAny<string>()))
            .Returns(true);

        _equipmentHelper = new EquipmentHelper(
            _equipmentInput.Object,
            _equipmentOutput.Object,
            NullLogger<EquipmentHelper>.Instance);

        _consumableHelper = new CombatConsumableHelper(
            _consumableInput.Object,
            _consumableOutput.Object,
            NullLogger<CombatConsumableHelper>.Instance);

        _helper = new CombatItemHelper(_equipmentHelper, _consumableHelper);

        _player = new Player
        {
            Name = "Combat Item Test Hero",
            Archetype = CreateArchetype("Martial Tester", ArchetypeType.Martial)
        };

        _player.Initialize();
        _player.Inventory.Capacity = 1000m;
    }

    #region Constructor and Argument Validation

    [TestMethod]
    public void Constructor_NullEquipmentHelper_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatItemHelper(null!, _consumableHelper));

        Assert.AreEqual("equipmentHelper", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullConsumableHelper_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatItemHelper(_equipmentHelper, null!));

        Assert.AreEqual("consumableHelper", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_ValidDependencies_DoesNotProduceOutputOrRequestInput()
    {
        var helper = new CombatItemHelper(_equipmentHelper, _consumableHelper);

        Assert.IsNotNull(helper);

        _equipmentInput.VerifyNoOtherCalls();
        _consumableInput.VerifyNoOtherCalls();

        _equipmentOutput.VerifyNoOtherCalls();
        _consumableOutput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EquipWeapon_NullPlayer_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.EquipWeapon(null!));

        Assert.AreEqual("player", exception.ParamName);

        _equipmentInput.VerifyNoOtherCalls();
        _consumableInput.VerifyNoOtherCalls();

        _equipmentOutput.VerifyNoOtherCalls();
        _consumableOutput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void UseConsumable_NullPlayer_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.UseConsumable(null!));

        Assert.AreEqual("player", exception.ParamName);

        _equipmentInput.VerifyNoOtherCalls();
        _consumableInput.VerifyNoOtherCalls();

        _equipmentOutput.VerifyNoOtherCalls();
        _consumableOutput.VerifyNoOtherCalls();
    }

    #endregion

    #region Weapon Selection and Delegation

    [TestMethod]
    public void EquipWeapon_NoWeapons_ReturnsFalseWithoutRequestingSelection()
    {
        AddArmor();
        AddConsumable();

        Assert.IsFalse(_helper.EquipWeapon(_player));

        Assert.AreEqual(0, _player.Equipment.Count);

        _equipmentInput.Verify(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>()), Times.Never);

        _consumableInput.VerifyNoOtherCalls();
        _consumableOutput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EquipWeapon_MixedInventory_OffersOnlyEligibleWeapons()
    {
        var firstWeapon = AddWeapon(11, "Iron Sword");
        var secondWeapon = AddWeapon(12, "Steel Sword");

        var brokenWeapon = AddWeapon(13, "Broken Sword", durability: 0);

        AddArmor();
        AddConsumable();

        List<Item>? offeredItems = null;

        _equipmentInput.Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Callback<string, List<Item>, string?>((_, items, _) =>
            {
                offeredItems = items.ToList();
            })
            .Returns((Item?)null);

        Assert.IsFalse(_helper.EquipWeapon(_player));

        Assert.IsNotNull(offeredItems);

        CollectionAssert.AreEquivalent(
            new Item[] { firstWeapon, secondWeapon },
            offeredItems);

        CollectionAssert.DoesNotContain(offeredItems, brokenWeapon);

        Assert.AreEqual(0, _player.Equipment.Count);

        _consumableInput.VerifyNoOtherCalls();
        _consumableOutput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EquipWeapon_AlreadyEquippedWeapon_DoesNotOfferItAgain()
    {
        var equipped = AddWeapon(11, "Equipped Sword");
        var replacement = AddWeapon(12, "Replacement Sword");

        _player.Equip(equipped);
        _player.ClearActionItems();

        List<Item>? offeredItems = null;

        _equipmentInput.Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Callback<string, List<Item>, string?>((_, items, _) =>
            {
                offeredItems = items.ToList();
            })
            .Returns((Item?)null);

        Assert.IsFalse(_helper.EquipWeapon(_player));

        Assert.IsNotNull(offeredItems);

        CollectionAssert.AreEqual(
            new Item[] { replacement },
            offeredItems);

        Assert.AreSame(equipped, _player.Equipment.Single());
    }

    [TestMethod]
    public void EquipWeapon_SelectionCancelled_ReturnsFalseWithoutChangingEquipment()
    {
        var equipped = AddWeapon(11, "Equipped Sword");
        var replacement = AddWeapon(12, "Replacement Sword");

        _player.Equip(equipped);
        _player.ClearActionItems();

        var originalHealth = _player.CurrentHealth;
        var originalResource = _player.Archetype.CurrentResource;

        SelectWeapon(null);

        Assert.IsFalse(_helper.EquipWeapon(_player));

        Assert.AreSame(equipped, _player.Equipment.Single());

        Assert.AreEqual(originalHealth, _player.CurrentHealth);
        Assert.AreEqual(originalResource, _player.Archetype.CurrentResource);

        Assert.AreEqual(10, equipped.Durability);
        Assert.AreEqual(10, replacement.Durability);

        CollectionAssert.AreEquivalent(
            new Item[] { equipped, replacement },
            _player.Inventory.Items);

        _consumableInput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EquipWeapon_ValidSelection_ReturnsTrueAndEquipsWeapon()
    {
        var weapon = AddWeapon();

        SelectWeapon(weapon);

        Assert.IsTrue(_helper.EquipWeapon(_player));

        Assert.AreSame(weapon, _player.Equipment.Single());

        Assert.IsTrue(_player.Inventory.Items.Contains(weapon));
        Assert.AreSame(_player.Inventory, weapon.Inventory);

        Assert.AreEqual(10, weapon.Durability);

        _consumableInput.VerifyNoOtherCalls();
        _consumableOutput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EquipWeapon_ReplacementWeapon_ReturnsTrueAndPreservesPreviousWeapon()
    {
        var previous = AddWeapon(11, "Previous Sword");
        var replacement = AddWeapon(12, "Replacement Sword");

        _player.Equip(previous);
        _player.ClearActionItems();

        SelectWeapon(replacement);

        Assert.IsTrue(_helper.EquipWeapon(_player));

        Assert.AreSame(replacement, _player.Equipment.Single());

        Assert.IsTrue(_player.Inventory.Items.Contains(previous));
        Assert.IsTrue(_player.Inventory.Items.Contains(replacement));

        Assert.AreSame(_player.Inventory, previous.Inventory);
        Assert.AreSame(_player.Inventory, replacement.Inventory);

        Assert.AreEqual(10, previous.Durability);
        Assert.AreEqual(10, replacement.Durability);
    }

    #endregion

    #region Consumable Selection and Delegation

    [TestMethod]
    public void UseConsumable_NoConsumables_ReturnsFalse()
    {
        AddWeapon();
        AddArmor();

        Assert.IsFalse(_helper.UseConsumable(_player));

        _consumableInput.Verify(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>()), Times.Never);

        _equipmentInput.VerifyNoOtherCalls();
        _equipmentOutput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void UseConsumable_SelectionCancelled_ReturnsFalseWithoutConsumingItem()
    {
        var potion = AddConsumable();

        _player.CurrentHealth = _player.MaxHealth - 10;

        var originalHealth = _player.CurrentHealth;
        var originalResource = _player.Archetype.CurrentResource;

        SelectConsumable(null);

        Assert.IsFalse(_helper.UseConsumable(_player));

        Assert.AreEqual(originalHealth, _player.CurrentHealth);
        Assert.AreEqual(originalResource, _player.Archetype.CurrentResource);

        Assert.AreEqual(2, potion.Durability);
        Assert.IsTrue(_player.Inventory.Items.Contains(potion));

        _equipmentInput.VerifyNoOtherCalls();
        _equipmentOutput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void UseConsumable_HealthPotion_ReturnsTrueAndAppliesHealing()
    {
        var potion = AddConsumable();

        _player.CurrentHealth = _player.MaxHealth - 10;

        var originalHealth = _player.CurrentHealth;

        SelectConsumable(potion);

        Assert.IsTrue(_helper.UseConsumable(_player));

        Assert.AreEqual(originalHealth + 5, _player.CurrentHealth);

        Assert.AreEqual(1, potion.Durability);
        Assert.IsTrue(_player.Inventory.Items.Contains(potion));

        _consumableOutput.Verify(x => x.Display(), Times.Once);

        _equipmentInput.VerifyNoOtherCalls();
        _equipmentOutput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void UseConsumable_LastUse_ReturnsTrueAndRemovesConsumable()
    {
        var potion = AddConsumable(durability: 1);

        _player.CurrentHealth = _player.MaxHealth - 10;

        SelectConsumable(potion);

        Assert.IsTrue(_helper.UseConsumable(_player));

        Assert.AreEqual(0, potion.Durability);

        Assert.IsFalse(_player.Inventory.Items.Contains(potion));
        Assert.IsNull(potion.Inventory);
        Assert.IsNull(potion.InventoryId);
    }

    [TestMethod]
    public void UseConsumable_DurabilityTargetCancelled_ReturnsFalseWithoutRepairingEquipment()
    {
        var potion = AddConsumable(ConsumableType.Durability);
        var weapon = AddWeapon();

        _consumableInput.SetupSequence(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(potion)
            .Returns((Item?)null);

        Assert.IsFalse(_helper.UseConsumable(_player));

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(10, weapon.Durability);

        Assert.IsTrue(_player.Inventory.Items.Contains(potion));
        Assert.IsTrue(_player.Inventory.Items.Contains(weapon));

        _equipmentInput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void UseConsumable_DurabilityTargetSelected_ReturnsTrueAndRepairsEquipment()
    {
        var potion = AddConsumable(ConsumableType.Durability);
        var weapon = AddWeapon();

        _consumableInput.SetupSequence(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(potion)
            .Returns(weapon);

        Assert.IsTrue(_helper.UseConsumable(_player));

        Assert.AreEqual(1, potion.Durability);
        Assert.AreEqual(15, weapon.Durability);

        Assert.AreEqual(0, _player.Equipment.Count);

        _equipmentInput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void UseConsumable_InvalidSelection_ReturnsFalseWithoutConsumingItem()
    {
        var potion = AddConsumable();
        var weapon = AddWeapon();

        SelectConsumable(weapon);

        Assert.IsFalse(_helper.UseConsumable(_player));

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(10, weapon.Durability);

        _consumableOutput.Verify(x => x.Display(), Times.Never);
        _equipmentInput.VerifyNoOtherCalls();
    }

    #endregion

    #region Exception Propagation

    [TestMethod]
    public void EquipWeapon_SelectionThrows_PropagatesOriginalException()
    {
        var weapon = AddWeapon();

        var error = new InvalidOperationException("Weapon selection failed.");

        _equipmentInput.Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                _helper.EquipWeapon(_player)));

        Assert.AreEqual(0, _player.Equipment.Count);
        Assert.AreEqual(10, weapon.Durability);

        Assert.IsTrue(_player.Inventory.Items.Contains(weapon));

        _consumableInput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void UseConsumable_SelectionThrows_PropagatesOriginalException()
    {
        var potion = AddConsumable();

        var error = new InvalidOperationException("Consumable selection failed.");

        _consumableInput.Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                _helper.UseConsumable(_player)));

        Assert.AreEqual(2, potion.Durability);
        Assert.IsTrue(_player.Inventory.Items.Contains(potion));

        _equipmentInput.VerifyNoOtherCalls();
    }

    #endregion

    #region Combined Item Action Regression Tests

    [TestMethod]
    public void EquipWeapon_CancelledThenRetried_ReturnsCorrectResultForEachAttempt()
    {
        var weapon = AddWeapon();

        _equipmentInput.SetupSequence(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns((Item?)null)
            .Returns(weapon);

        Assert.IsFalse(_helper.EquipWeapon(_player));
        Assert.AreEqual(0, _player.Equipment.Count);

        Assert.IsTrue(_helper.EquipWeapon(_player));
        Assert.AreSame(weapon, _player.Equipment.Single());

        _consumableInput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void UseConsumable_CancelledThenRetried_ReturnsCorrectResultForEachAttempt()
    {
        var potion = AddConsumable();

        _player.CurrentHealth = _player.MaxHealth - 10;

        _consumableInput.SetupSequence(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns((Item?)null)
            .Returns(potion);

        Assert.IsFalse(_helper.UseConsumable(_player));

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(_player.MaxHealth - 10, _player.CurrentHealth);

        Assert.IsTrue(_helper.UseConsumable(_player));

        Assert.AreEqual(1, potion.Durability);
        Assert.AreEqual(_player.MaxHealth - 5, _player.CurrentHealth);

        _consumableOutput.Verify(x => x.Display(), Times.Once);
        _equipmentInput.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EquipWeapon_ThenUseConsumable_DelegatesBothActionsIndependently()
    {
        var weapon = AddWeapon();
        var potion = AddConsumable();

        _player.CurrentHealth = _player.MaxHealth - 10;

        SelectWeapon(weapon);
        SelectConsumable(potion);

        Assert.IsTrue(_helper.EquipWeapon(_player));
        Assert.IsTrue(_helper.UseConsumable(_player));

        Assert.AreSame(weapon, _player.Equipment.Single());

        Assert.AreEqual(10, weapon.Durability);
        Assert.AreEqual(1, potion.Durability);

        Assert.AreEqual(_player.MaxHealth - 5, _player.CurrentHealth);

        _equipmentInput.Verify(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>()), Times.Once);

        _consumableInput.Verify(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>()), Times.Once);
    }

    #endregion

    #region Test Helpers

    private Weapon AddWeapon(
        int id = 11,
        string name = "Test Sword",
        int durability = 10)
    {
        var weapon = new Weapon
        {
            Id = id,
            Name = name,
            RequiredLevel = 1,
            Durability = durability,
            AttackPower = 10,
            DamageType = DamageType.Martial,
            Weight = 1m
        };

        _player.Inventory.AddItem(weapon);

        return weapon;
    }

    private Armor AddArmor()
    {
        var armor = new Armor
        {
            Id = 21,
            Name = "Test Armor",
            RequiredLevel = 1,
            Durability = 10,
            DefensePower = 5,
            Resistance = 3,
            ArmorType = ArmorType.Chest,
            Weight = 1m
        };

        _player.Inventory.AddItem(armor);

        return armor;
    }

    private Consumable AddConsumable(
        ConsumableType type = ConsumableType.Health,
        int durability = 2,
        int power = 5)
    {
        var potion = new Consumable
        {
            Id = 31,
            Name = "Test Potion",
            RequiredLevel = 1,
            ConsumableType = type,
            Durability = durability,
            Power = power
        };

        _player.Inventory.AddItem(potion);

        return potion;
    }

    private void SelectWeapon(Item? item)
    {
        _equipmentInput.Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(item);
    }

    private void SelectConsumable(Item? item)
    {
        _consumableInput.Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(item);
    }

    #endregion
}