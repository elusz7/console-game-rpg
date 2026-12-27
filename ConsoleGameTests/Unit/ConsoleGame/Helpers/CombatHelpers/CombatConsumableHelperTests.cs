using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging.Abstractions;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers;

[TestClass]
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
            Name = "Combat consumable test player",
            Archetype = CreateArchetype("Martial Tester", ArchetypeType.Martial)
        };
        player.Initialize();
        player.Inventory.Capacity = 1000m;
        return player;
    }

    private void SelectItem(Item? item)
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
        // Arrange
        var player = NewPlayer();
        var consumable = NewConsumable(ConsumableType.Health);
        player.Inventory.AddItem(consumable);

        // Simulate invalid runtime state after inventory validation.
        consumable.ConsumableType = (ConsumableType)999;

        SelectItem(consumable);

        var originalHealth = player.CurrentHealth;
        var originalDurability = consumable.Durability;

        // Act
        var result = _helper.UseConsumable(player);

        // Assert
        Assert.IsFalse(result);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalDurability, consumable.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(consumable));
        Assert.AreSame(player.Inventory, consumable.Inventory);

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
        Assert.AreEqual(0, player.ActionItems.Count);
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
        Assert.IsNull(potion.InventoryId);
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
    public void UseConsumable_NoConsumables_DisplaysErrorWithoutPrompting()
    {
        var player = NewPlayer();
        player.Inventory.AddItem(NewWeapon());

        Assert.IsFalse(_helper.UseConsumable(player));

        _input.Verify(x => x.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()), Times.Never);
        _output.Verify(x => x.WriteLine("No consumables available for use.", ConsoleColor.Red), Times.Once);
        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_CancelledSelection_DoesNotConsumeItem()
    {
        var player = NewPlayer();
        var potion = NewConsumable(ConsumableType.Health);
        player.Inventory.AddItem(potion);
        player.CurrentHealth = player.MaxHealth - 10;
        var healthBefore = player.CurrentHealth;
        SelectItem(null);

        Assert.IsFalse(_helper.UseConsumable(player));

        Assert.AreEqual(healthBefore, player.CurrentHealth);
        Assert.AreEqual(2, potion.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(potion));
        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_Selection_OffersOnlyConsumables()
    {
        var player = NewPlayer();
        var healthPotion = NewConsumable(ConsumableType.Health);
        var resourcePotion = NewConsumable(ConsumableType.Resource);
        player.Inventory.AddItem(healthPotion);
        player.Inventory.AddItem(resourcePotion);
        player.Inventory.AddItem(NewWeapon());
        SelectItem(null);

        Assert.IsFalse(_helper.UseConsumable(player));

        var selection = _input.Invocations.Single(i => i.Method.Name == nameof(IInputManager.SelectItem));
        var offeredItems = (List<Item>)selection.Arguments[1];
        CollectionAssert.AreEquivalent(new Item[] { healthPotion, resourcePotion }, offeredItems);
    }

    [TestMethod]
    public void UseConsumable_ResourcePotion_CapsRecoveryAtMaximumResource()
    {
        var player = NewPlayer();
        player.Archetype.UseResource(2);
        var healthBefore = player.CurrentHealth;
        var potion = NewConsumable(ConsumableType.Resource, power: 5);
        player.Inventory.AddItem(potion);
        SelectItem(potion);

        Assert.IsTrue(_helper.UseConsumable(player));

        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.AreEqual(healthBefore, player.CurrentHealth);
        Assert.AreEqual(1, potion.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(potion));
    }

    [TestMethod]
    public void UseConsumable_HealthPotion_CapsHealingAtMaximumHealth()
    {
        var player = NewPlayer();
        player.CurrentHealth = player.MaxHealth - 2;
        var potion = NewConsumable(ConsumableType.Health, power: 5);
        player.Inventory.AddItem(potion);
        SelectItem(potion);

        Assert.IsTrue(_helper.UseConsumable(player));

        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(1, potion.Durability);
    }

    [TestMethod]
    public void UseConsumable_HealthPotionWithFrozenStatus_AppliesHealingReduction()
    {
        var player = NewPlayer();
        player.CurrentHealth = player.MaxHealth - 10;
        var healthBefore = player.CurrentHealth;
        var frozen = new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen), 3, 3, sourceCaster: Mock.Of<ITargetable>());
        player.ActiveEffectManager.Register(frozen);
        var potion = NewConsumable(ConsumableType.Health, power: 5);
        player.Inventory.AddItem(potion);
        SelectItem(potion);

        Assert.IsTrue(_helper.UseConsumable(player));

        Assert.AreEqual(healthBefore + 2, player.CurrentHealth);
        Assert.AreEqual(1, potion.Durability);
    }

    [TestMethod]
    public void UseConsumable_DurabilityPotionWithoutEligibleTargets_DoesNotConsumeItem()
    {
        var player = NewPlayer();
        var potion = NewConsumable(ConsumableType.Durability);
        var broken = NewWeapon("Broken Sword");
        broken.Durability = 0;
        var pristine = NewWeapon("Pristine Sword");
        pristine.Durability = Item.MAX_DURABILITY;
        player.Inventory.AddItem(potion);
        player.Inventory.AddItem(broken);
        player.Inventory.AddItem(pristine);
        SelectItem(potion);

        Assert.IsFalse(_helper.UseConsumable(player));

        Assert.AreEqual(2, potion.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(potion));
        Assert.AreEqual(0, broken.Durability);
        Assert.AreEqual(Item.MAX_DURABILITY, pristine.Durability);
        _input.Verify(x => x.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()), Times.Once);
        _output.Verify(x => x.WriteLine($"\nNo items available to use {potion.Name} on.", ConsoleColor.Red), Times.Once);
        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_DurabilityPotion_OffersOnlyDamagedRepairableEquipment()
    {
        var player = NewPlayer();
        var potion = NewConsumable(ConsumableType.Durability);
        var sword = NewWeapon();
        var armor = new Armor { Name = "Test Armor", RequiredLevel = 1, Durability = Item.MAX_DURABILITY - 2, ArmorType = ArmorType.Chest };
        var broken = NewWeapon("Broken Sword");
        broken.Durability = 0;
        var pristine = NewWeapon("Pristine Sword");
        pristine.Durability = Item.MAX_DURABILITY;
        foreach (var item in new Item[] { potion, sword, armor, broken, pristine, NewConsumable(ConsumableType.Health) })
            player.Inventory.AddItem(item);

        _input.Setup(x => x.SelectItem("Select a consumable to use", It.IsAny<List<Item>>(), It.IsAny<string?>())).Returns(potion);
        _input.Setup(x => x.SelectItem("Select an item to increase durability", It.IsAny<List<Item>>(), It.IsAny<string?>())).Returns(armor);

        Assert.IsTrue(_helper.UseConsumable(player));

        var targetSelection = _input.Invocations.Single(i => i.Method.Name == nameof(IInputManager.SelectItem) && Equals(i.Arguments[0], "Select an item to increase durability"));
        var offeredTargets = (List<Item>)targetSelection.Arguments[1];
        CollectionAssert.AreEquivalent(new Item[] { sword, armor }, offeredTargets);
        Assert.AreEqual(Item.MAX_DURABILITY, armor.Durability);
        Assert.AreEqual(10, sword.Durability);
        Assert.AreEqual(0, broken.Durability);
        Assert.AreEqual(Item.MAX_DURABILITY, pristine.Durability);
        Assert.AreEqual(1, potion.Durability);
    }

    [TestMethod]
    public void UseConsumable_DurabilityPotionLastUse_RemovesConsumableFromInventory()
    {
        var player = NewPlayer();
        var potion = NewConsumable(ConsumableType.Durability, durability: 1);
        var sword = NewWeapon();
        player.Inventory.AddItem(potion);
        player.Inventory.AddItem(sword);
        _input.Setup(x => x.SelectItem("Select a consumable to use", It.IsAny<List<Item>>(), It.IsAny<string?>())).Returns(potion);
        _input.Setup(x => x.SelectItem("Select an item to increase durability", It.IsAny<List<Item>>(), It.IsAny<string?>())).Returns(sword);

        Assert.IsTrue(_helper.UseConsumable(player));

        Assert.AreEqual(15, sword.Durability);
        Assert.AreEqual(0, potion.Durability);
        Assert.IsFalse(player.Inventory.Items.Contains(potion));
        Assert.IsNull(potion.Inventory);
        Assert.IsNull(potion.InventoryId);
        Assert.IsTrue(player.Inventory.Items.Contains(sword));
    }

    [TestMethod]
    public void UseConsumable_Success_DisplaysActionItemsInOrderAndClearsThem()
    {
        var player = NewPlayer();
        player.CurrentHealth = player.MaxHealth - 10;
        player.AddActionItem("Previous combat action.");
        var potion = NewConsumable(ConsumableType.Health, durability: 1);
        player.Inventory.AddItem(potion);
        SelectItem(potion);
        Assert.IsTrue(_helper.UseConsumable(player));

        var messages = _output.Invocations
            .Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count >= 2 && Equals(i.Arguments[1], ConsoleColor.Cyan))
            .Select(i => (string)i.Arguments[0])
            .ToArray();

        CollectionAssert.AreEqual(new[]
        {
            "Previous combat action.",
            $"You healed for 5 health! [{player.CurrentHealth} / {player.MaxHealth}]",
            $"{potion.Name} has been used up."
        }, messages);
        _output.Verify(x => x.Display(), Times.Once);
        Assert.AreEqual(0, player.ActionItems.Count);
    }
}