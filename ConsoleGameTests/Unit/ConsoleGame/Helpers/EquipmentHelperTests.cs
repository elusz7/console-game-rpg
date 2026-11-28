using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class EquipmentHelperTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private EquipmentHelper _helper = null!;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>(MockBehavior.Loose);
        _output = new Mock<IOutputManager>(MockBehavior.Loose);
        _helper = new EquipmentHelper(_input.Object, _output.Object);
    }

    private static Player NewPlayer()
    {
        var player = new Player
        {
            Name = "Equipment helper test player",
            Archetype = CreateArchetype("Martial Tester", ArchetypeType.Martial)
        };
        player.Initialize();
        player.Inventory.Capacity = 1000m;
        return player;
    }

    private void SelectItem(Item item)
    {
        _input.Setup(x => x.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(item);
    }

    private static Weapon NewWeapon(string name = "Test Sword") => new()
    {
        Name = name,
        RequiredLevel = 1,
        Durability = 10,
        AttackPower = 10,
        DamageType = DamageType.Martial
    };

    private static Consumable NewConsumable(ConsumableType type, int power = 5, int durability = 2)
        => new()
        {
            Name = "Test Potion",
            ConsumableType = type,
            Power = power,
            Durability = durability,
            RequiredLevel = 1
        };

    private static InventoryRune GiveRune(Player player, int id, string name)
    {
        var rune = new WeaponRune
        {
            Id = id,
            Name = name,
            Power = 2,
            Element = ElementType.Fire,
            Rarity = RarityLevel.Common,
            Duration = 3
        };
        player.Inventory.AddRune(rune, tier: 1);
        return player.Inventory.Runes.Single(r => r.RuneId == id && r.Tier == 1);
    }

    private void SelectRune(InventoryRune selected)
    {
        _input.Setup(x => x.Selector(
                It.IsAny<List<InventoryRune>>(),
                It.IsAny<Func<InventoryRune, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<InventoryRune, ConsoleColor>>()))
            .Returns(selected);
    }

    [TestMethod]
    public void EquipItem_CursedItemCausesDeath_PropagatesPlayerDeathException()
    {
        var player = NewPlayer();
        player.CurrentHealth = 1;
        var weapon = NewWeapon("Cursed Sword");
        weapon.Curse();
        player.Inventory.AddItem(weapon);
        SelectItem(weapon);

        Assert.ThrowsException<PlayerDeathException>(() => _helper.EquipItem(player));

        Assert.IsTrue(weapon.IsEquipped(), "The fatal curse happens after equipping.");
        Assert.IsTrue(player.Equipment.Contains(weapon));
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.IsFalse(weapon.IsCursed(), "The curse is consumed by the model.");
    }

    [TestMethod]
    public void UseConsumable_ExhaustedConsumable_DisplaysErrorAndReturnsFalse()
    {
        var player = NewPlayer();
        var consumable = NewConsumable(ConsumableType.Health, durability: 0);
        player.Inventory.AddItem(consumable);
        SelectItem(consumable);
        var originalHealth = player.CurrentHealth;

        var result = _helper.UseConsumable(player);

        Assert.IsFalse(result);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(0, consumable.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(consumable));
        _output.Verify(x => x.WriteLine(
            It.Is<string>(s => s.Contains("used up", StringComparison.OrdinalIgnoreCase)),
            ConsoleColor.Red), Times.Once);
    }

    [TestMethod]
    public void UseConsumable_InvalidTarget_DisplaysErrorAndReturnsFalse()
    {
        // The helper routes all valid consumable types to their compatible target.
        // An unsupported enum value is needed to reach Consumable.UseOn(Player)'s
        // InvalidTargetException through this public helper method.
        var player = NewPlayer();
        var consumable = NewConsumable((ConsumableType)999);
        player.Inventory.AddItem(consumable);
        SelectItem(consumable);
        var originalHealth = player.CurrentHealth;

        var result = _helper.UseConsumable(player);

        Assert.IsFalse(result);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(2, consumable.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(consumable));
        _output.Verify(x => x.WriteLine(
            It.Is<string>(s => s.Contains("cannot be used", StringComparison.OrdinalIgnoreCase)),
            ConsoleColor.Red), Times.Once);
    }

    [TestMethod]
    public void UseConsumable_NegativePower_PropagatesValidationException()
    {
        var player = NewPlayer();
        var consumable = NewConsumable(ConsumableType.Health, power: -1);
        player.Inventory.AddItem(consumable);
        SelectItem(consumable);
        var originalHealth = player.CurrentHealth;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _helper.UseConsumable(player));

        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(2, consumable.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(consumable));
    }

    [TestMethod]
    public void UseConsumable_CancelledTarget_DoesNotConsumeItem()
    {
        var player = NewPlayer();
        var consumable = NewConsumable(ConsumableType.Durability);
        var sword = NewWeapon();
        player.Inventory.AddItem(consumable);
        player.Inventory.AddItem(sword);
        var calls = 0;
        _input.Setup(x => x.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(() => ++calls == 1 ? consumable : null);
        var originalDurability = sword.Durability;

        var result = _helper.UseConsumable(player);

        Assert.IsFalse(result);
        Assert.AreEqual(2, calls, "Expected consumable selection followed by target cancellation.");
        Assert.AreEqual(2, consumable.Durability);
        Assert.AreEqual(originalDurability, sword.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(consumable));
    }

    [TestMethod]
    public void EquipRune_ReplacementDeclined_PreservesExistingRune()
    {
        var player = NewPlayer();
        var sword = NewWeapon();
        player.Inventory.AddItem(sword);
        var oldRune = GiveRune(player, 1001, "Original Rune");
        var newRune = GiveRune(player, 1002, "Replacement Rune");
        player.EquipRune(sword, oldRune);
        var originalAttachment = sword.EquippedRune;
        SelectItem(sword);
        SelectRune(newRune);
        _input.Setup(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>()))
            .Returns("n");

        _helper.EquipRune(player);

        Assert.AreSame(originalAttachment, sword.EquippedRune);
        Assert.AreEqual(1, oldRune.Quantity);
        Assert.AreEqual(1, oldRune.EquippedRunes.Count);
        Assert.AreEqual(1, newRune.Quantity);
        Assert.AreEqual(0, newRune.EquippedRunes.Count);
        _input.Verify(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>()), Times.Once);
    }

    [TestMethod]
    public void EquipRune_ReplacementAccepted_UpdatesRuneOwnership()
    {
        var player = NewPlayer();
        var sword = NewWeapon();
        player.Inventory.AddItem(sword);
        var oldRune = GiveRune(player, 1001, "Original Rune");
        var newRune = GiveRune(player, 1002, "Replacement Rune");
        player.EquipRune(sword, oldRune);
        SelectItem(sword);
        SelectRune(newRune);
        _input.Setup(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>()))
            .Returns("y");

        _helper.EquipRune(player);

        Assert.IsNotNull(sword.EquippedRune);
        Assert.AreSame(newRune, sword.EquippedRune.InventoryRune);
        Assert.AreEqual(0, oldRune.Quantity, "Replacing permanently destroys the old rune.");
        Assert.AreEqual(0, oldRune.EquippedRunes.Count);
        Assert.AreEqual(1, newRune.Quantity);
        Assert.AreEqual(1, newRune.EquippedRunes.Count);
        Assert.AreSame(sword.EquippedRune, newRune.EquippedRunes.Single());
    }

    [TestMethod]
    public void OutputActionItems_DisplayThrows_PreservesPendingMessages()
    {
        // OutputActionItems is private; EquipItem exercises it through the public API.
        var player = NewPlayer();
        var sword = NewWeapon();
        player.Inventory.AddItem(sword);
        player.AddActionItem("Before display");
        SelectItem(sword);
        _output.Setup(x => x.Display()).Throws(new InvalidOperationException("Console failed"));

        Assert.ThrowsException<InvalidOperationException>(() => _helper.EquipItem(player));

        Assert.IsTrue(sword.IsEquipped(), "The equip already succeeded before output failed.");
        Assert.IsTrue(player.ActionItems.Values.Contains("Before display"));
        Assert.IsTrue(player.ActionItems.Values.Any(x => x.Contains("equipped", StringComparison.OrdinalIgnoreCase)));
    }


    [TestMethod]
    public void EquipItem_ValidWeapon_EquipsSuccessfully()
    {
        var player = NewPlayer();
        var sword = NewWeapon();
        player.Inventory.AddItem(sword);
        SelectItem(sword);

        var result = _helper.EquipItem(player);

        Assert.IsTrue(result);
        Assert.IsTrue(sword.IsEquipped());
        Assert.IsTrue(player.Equipment.Contains(sword));
        Assert.IsTrue(player.Inventory.Items.Contains(sword));
        Assert.AreEqual(0, player.ActionItems.Count);

        _output.Verify(x => x.Display(), Times.Once);
    }

    [TestMethod]
    public void EquipItem_IncompatibleWeapon_ReturnsFalseWithoutChangingEquipment()
    {
        var player = NewPlayer();
        var original = NewWeapon("Original Sword");
        var incompatible = NewWeapon("Magic Sword");
        incompatible.DamageType = DamageType.Magical;

        player.Inventory.AddItem(original);
        player.Inventory.AddItem(incompatible);
        player.Equip(original);
        player.ClearActionItems();

        SelectItem(incompatible);

        var result = _helper.EquipItem(player);

        Assert.IsFalse(result);
        Assert.IsTrue(original.IsEquipped());
        Assert.IsFalse(incompatible.IsEquipped());
        Assert.AreEqual(1, player.Equipment.Count);
        Assert.IsTrue(player.Equipment.Contains(original));
        Assert.AreEqual(0, player.ActionItems.Count);
    }

    [TestMethod]
    public void UseConsumable_HealthPotion_HealsAndDecrementsDurability()
    {
        var player = NewPlayer();
        player.CurrentHealth = player.MaxHealth - 10;

        var potion = NewConsumable(
            ConsumableType.Health,
            power: 5,
            durability: 2);

        player.Inventory.AddItem(potion);
        SelectItem(potion);

        var originalHealth = player.CurrentHealth;

        var result = _helper.UseConsumable(player);

        Assert.IsTrue(result);
        Assert.AreEqual(originalHealth + 5, player.CurrentHealth);
        Assert.AreEqual(1, potion.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(potion));

        _output.Verify(x => x.Display(), Times.Once);
    }

    [TestMethod]
    public void UseConsumable_LastUse_RemovesConsumableFromInventory()
    {
        var player = NewPlayer();
        player.CurrentHealth = player.MaxHealth - 10;

        var potion = NewConsumable(
            ConsumableType.Health,
            power: 5,
            durability: 1);

        player.Inventory.AddItem(potion);
        SelectItem(potion);

        var result = _helper.UseConsumable(player);

        Assert.IsTrue(result);
        Assert.AreEqual(0, potion.Durability);
        Assert.IsFalse(player.Inventory.Items.Contains(potion));
        Assert.IsNull(potion.Inventory);
        Assert.AreEqual(player.MaxHealth - 5, player.CurrentHealth);
    }

    [TestMethod]
    public void UseConsumable_DurabilityPotion_RepairsSelectedEquipment()
    {
        var player = NewPlayer();

        var sword = NewWeapon();
        sword.Durability = 10;

        var potion = NewConsumable(
            ConsumableType.Durability,
            power: 5,
            durability: 2);

        player.Inventory.AddItem(sword);
        player.Inventory.AddItem(potion);

        var calls = 0;
        _input.Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(() => ++calls == 1 ? potion : sword);

        var result = _helper.UseConsumable(player);

        Assert.IsTrue(result);
        Assert.AreEqual(2, calls);
        Assert.AreEqual(15, sword.Durability);
        Assert.AreEqual(1, potion.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(potion));
    }

    [TestMethod]
    public void EquipRune_NoCompatibleRunes_DoesNotChangeEquipment()
    {
        var player = NewPlayer();
        var sword = NewWeapon();

        player.Inventory.AddItem(sword);
        SelectItem(sword);

        _helper.EquipRune(player);

        Assert.IsNull(sword.EquippedRune);
        Assert.AreEqual(0, player.Inventory.Runes.Count);

        _input.Verify(x => x.Selector(
                It.IsAny<List<InventoryRune>>(),
                It.IsAny<Func<InventoryRune, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<InventoryRune, ConsoleColor>>()),
            Times.Never);
    }

    [TestMethod]
    public void EquipRune_NoAvailableCopies_DoesNotOfferEquippedRunes()
    {
        var player = NewPlayer();

        var firstSword = NewWeapon("First Sword");
        var secondSword = NewWeapon("Second Sword");

        player.Inventory.AddItem(firstSword);
        player.Inventory.AddItem(secondSword);

        var rune = GiveRune(player, 1001, "Only Rune");

        player.EquipRune(firstSword, rune);
        var originalAttachment = firstSword.EquippedRune;

        SelectItem(secondSword);

        _helper.EquipRune(player);

        Assert.AreSame(originalAttachment, firstSword.EquippedRune);
        Assert.IsNull(secondSword.EquippedRune);
        Assert.AreEqual(1, rune.Quantity);
        Assert.AreEqual(1, rune.EquippedRunes.Count);
        Assert.AreEqual(0, rune.GetNumberOfUnequippedCopies());

        _input.Verify(x => x.Selector(
                It.IsAny<List<InventoryRune>>(),
                It.IsAny<Func<InventoryRune, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<InventoryRune, ConsoleColor>>()),
            Times.Never);
    }
}