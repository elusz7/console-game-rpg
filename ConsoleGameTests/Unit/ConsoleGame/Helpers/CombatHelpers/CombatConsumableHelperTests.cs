using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging.Abstractions;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers;

public class CombatConsumableHelperTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private CombatConsumableHelper _helper = null!;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>(MockBehavior.Loose);
        _output = new Mock<IOutputManager>(MockBehavior.Loose);
        _helper = new CombatConsumableHelper(_input.Object, _output.Object, NullLogger<CombatConsumableHelper>.Instance);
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
}