using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging.Abstractions;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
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
        _helper = new CombatConsumableHelper(_input.Object, _output.Object,
            NullLogger<CombatConsumableHelper>.Instance);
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
        var frozen = new ActiveEffect(ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen), 3, 3, sourceCaster: Mock.Of<ITargetable>());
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
        _output.Verify(x => x.WriteLine($"\nNo items available to use {potion.Name} on.", ConsoleColor.Red),
            Times.Once);
        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_DurabilityPotion_OffersOnlyDamagedRepairableEquipment()
    {
        var player = NewPlayer();
        var potion = NewConsumable(ConsumableType.Durability);
        var sword = NewWeapon();
        var armor = new Armor
        {
            Name = "Test Armor", RequiredLevel = 1, Durability = Item.MAX_DURABILITY - 2, ArmorType = ArmorType.Chest
        };
        var broken = NewWeapon("Broken Sword");
        broken.Durability = 0;
        var pristine = NewWeapon("Pristine Sword");
        pristine.Durability = Item.MAX_DURABILITY;
        foreach (var item in new Item[]
                     { potion, sword, armor, broken, pristine, NewConsumable(ConsumableType.Health) })
            player.Inventory.AddItem(item);

        _input.Setup(x => x.SelectItem("Select a consumable to use", It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(potion);
        _input.Setup(x =>
                x.SelectItem("Select an item to increase durability", It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(armor);

        Assert.IsTrue(_helper.UseConsumable(player));

        var targetSelection = _input.Invocations.Single(i =>
            i.Method.Name == nameof(IInputManager.SelectItem) &&
            Equals(i.Arguments[0], "Select an item to increase durability"));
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
        _input.Setup(x => x.SelectItem("Select a consumable to use", It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(potion);
        _input.Setup(x =>
                x.SelectItem("Select an item to increase durability", It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(sword);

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
            .Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) &&
                        i.Arguments.Count >= 2 &&
                        Equals(i.Arguments[1], ConsoleColor.Cyan))
            .Select(i => (string)i.Arguments[0])
            .ToArray();

        CollectionAssert.AreEqual(new[]
        {
            "\n=== Use Consumable ===",
            "\n=== Combat Results ===",
            "Previous combat action.",
            $"You healed for 5 health! [{player.CurrentHealth} / {player.MaxHealth}]",
            $"{potion.Name} has been used up."
        }, messages);

        _output.Verify(x => x.Display(), Times.Once);

        Assert.AreEqual(0, player.ActionItems.Count);
    }

    #region Argument Validation

    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatConsumableHelper(null!, _output.Object, NullLogger<CombatConsumableHelper>.Instance));

        Assert.AreEqual("inputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatConsumableHelper(_input.Object, null!, NullLogger<CombatConsumableHelper>.Instance));

        Assert.AreEqual("outputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatConsumableHelper(_input.Object, _output.Object, null!));

        Assert.AreEqual("logger", exception.ParamName);
    }

    [TestMethod]
    public void UseConsumable_NullPlayer_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.UseConsumable(null!));

        Assert.AreEqual("player", exception.ParamName);

        _input.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
    }

    #endregion

    #region Consumable Menu Presentation

    [TestMethod]
    public void UseConsumable_AvailableConsumables_DisplaysStandardHeading()
    {
        var player = NewPlayer();

        player.Inventory.AddItem(NewConsumable(ConsumableType.Health));

        SelectItem(null);

        Assert.IsFalse(_helper.UseConsumable(player));

        _output.Verify(x => x.WriteLine(
            "\n=== Use Consumable ===",
            ConsoleColor.Cyan), Times.Once);
    }

    [TestMethod]
    public void UseConsumable_NoConsumables_DoesNotDisplaySelectionHeading()
    {
        var player = NewPlayer();

        Assert.IsFalse(_helper.UseConsumable(player));

        _output.Verify(x => x.WriteLine(
            "\n=== Use Consumable ===",
            ConsoleColor.Cyan), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_CancelledSelection_DisplaysCancellationFeedback()
    {
        var player = NewPlayer();

        var potion = NewConsumable(ConsumableType.Health);

        player.Inventory.AddItem(potion);
        SelectItem(null);

        Assert.IsFalse(_helper.UseConsumable(player));

        _output.Verify(x => x.WriteLine(
            "Consumable selection cancelled.",
            ConsoleColor.Yellow), Times.Once);

        _output.Verify(x => x.WriteLine(
            "\n=== Combat Results ===",
            ConsoleColor.Cyan), Times.Never);

        Assert.AreEqual(2, potion.Durability);
    }

    [TestMethod]
    public void UseConsumable_DurabilityConsumable_DisplaysRepairHeading()
    {
        var player = NewPlayer();

        var potion = NewConsumable(ConsumableType.Durability);
        var sword = NewWeapon();

        player.Inventory.AddItem(potion);
        player.Inventory.AddItem(sword);

        _input.Setup(x => x.SelectItem(
            "Select a consumable to use",
            It.IsAny<List<Item>>(),
            It.IsAny<string?>())).Returns(potion);

        _input.Setup(x => x.SelectItem(
            "Select an item to increase durability",
            It.IsAny<List<Item>>(),
            It.IsAny<string?>())).Returns((Item?)null);

        Assert.IsFalse(_helper.UseConsumable(player));

        _output.Verify(x => x.WriteLine(
            "\n=== Repair Equipment ===",
            ConsoleColor.Cyan), Times.Once);
    }

    [TestMethod]
    public void UseConsumable_CancelledRepairTarget_DisplaysCancellationFeedback()
    {
        var player = NewPlayer();

        var potion = NewConsumable(ConsumableType.Durability);
        var sword = NewWeapon();

        player.Inventory.AddItem(potion);
        player.Inventory.AddItem(sword);

        _input.SetupSequence(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(potion)
            .Returns((Item?)null);

        Assert.IsFalse(_helper.UseConsumable(player));

        _output.Verify(x => x.WriteLine(
            "Repair target selection cancelled.",
            ConsoleColor.Yellow), Times.Once);

        _output.Verify(x => x.Display(), Times.Never);

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(10, sword.Durability);
    }

    [TestMethod]
    public void UseConsumable_CancelledSelection_PreservesPendingCombatActions()
    {
        var player = NewPlayer();

        player.AddActionItem("Previous combat action.");

        var originalActions = player.ActionItems.ToArray();

        player.Inventory.AddItem(NewConsumable(ConsumableType.Health));

        SelectItem(null);

        Assert.IsFalse(_helper.UseConsumable(player));

        CollectionAssert.AreEqual(
            originalActions, player.ActionItems.ToArray());

        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_CancelledThenRetried_ConsumesItemOnlyOnSuccessfulSelection()
    {
        var player = NewPlayer();

        player.CurrentHealth = player.MaxHealth - 10;

        var potion = NewConsumable(ConsumableType.Health);

        player.Inventory.AddItem(potion);

        _input.SetupSequence(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns((Item?)null)
            .Returns(potion);

        Assert.IsFalse(_helper.UseConsumable(player));

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(player.MaxHealth - 10, player.CurrentHealth);

        Assert.IsTrue(_helper.UseConsumable(player));

        Assert.AreEqual(1, potion.Durability);
        Assert.AreEqual(player.MaxHealth - 5, player.CurrentHealth);

        _output.Verify(x => x.Display(), Times.Once);
    }

    #endregion

    #region Consumable Selection Safety

    [TestMethod]
    public void UseConsumable_NonConsumableSelection_ReturnsFalseWithoutExecutingAction()
    {
        var player = NewPlayer();

        var potion = NewConsumable(ConsumableType.Health);
        var sword = NewWeapon();

        player.Inventory.AddItem(potion);
        player.Inventory.AddItem(sword);

        var healthBefore = player.CurrentHealth;
        var resourceBefore = player.Archetype.CurrentResource;

        SelectItem(sword);

        Assert.IsFalse(_helper.UseConsumable(player));

        Assert.AreEqual(healthBefore, player.CurrentHealth);
        Assert.AreEqual(resourceBefore, player.Archetype.CurrentResource);

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(10, sword.Durability);

        Assert.IsTrue(player.Inventory.Items.Contains(potion));
        Assert.IsTrue(player.Inventory.Items.Contains(sword));

        _output.Verify(x => x.WriteLine(
            $"{sword.Name} is not available for use.",
            ConsoleColor.Red), Times.Once);

        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_UnownedConsumable_ReturnsFalseWithoutConsumingItem()
    {
        var player = NewPlayer();

        player.CurrentHealth = player.MaxHealth - 10;

        var owned = NewConsumable(ConsumableType.Health);
        var unowned = NewConsumable(ConsumableType.Health);

        owned.Id = 42;
        unowned.Id = 42;

        player.Inventory.AddItem(owned);

        SelectItem(unowned);

        Assert.IsFalse(_helper.UseConsumable(player));

        Assert.AreEqual(player.MaxHealth - 10, player.CurrentHealth);

        Assert.AreEqual(2, owned.Durability);
        Assert.AreEqual(2, unowned.Durability);

        Assert.AreSame(owned, player.Inventory.Items.Single());

        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_ConsumableRemovedDuringSelection_RejectsStaleSelection()
    {
        var player = NewPlayer();

        player.CurrentHealth = player.MaxHealth - 10;

        var potion = NewConsumable(ConsumableType.Health);

        player.Inventory.AddItem(potion);

        _input.Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(() =>
            {
                player.Inventory.RemoveItem(potion);

                return potion;
            });

        Assert.IsFalse(_helper.UseConsumable(player));

        Assert.AreEqual(player.MaxHealth - 10, player.CurrentHealth);
        Assert.AreEqual(2, potion.Durability);

        Assert.IsFalse(player.Inventory.Items.Contains(potion));
        Assert.IsNull(potion.Inventory);

        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_NewConsumableAddedDuringSelection_RejectsItemNotOriginallyOffered()
    {
        var player = NewPlayer();

        player.CurrentHealth = player.MaxHealth - 10;

        var original = NewConsumable(ConsumableType.Health);
        var newlyAdded = NewConsumable(ConsumableType.Health);

        player.Inventory.AddItem(original);

        _input.Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(() =>
            {
                player.Inventory.AddItem(newlyAdded);

                return newlyAdded;
            });

        Assert.IsFalse(_helper.UseConsumable(player));

        Assert.AreEqual(player.MaxHealth - 10, player.CurrentHealth);

        Assert.AreEqual(2, original.Durability);
        Assert.AreEqual(2, newlyAdded.Durability);

        Assert.IsTrue(player.Inventory.Items.Contains(original));
        Assert.IsTrue(player.Inventory.Items.Contains(newlyAdded));

        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_RejectedSelection_DoesNotClearPendingCombatActions()
    {
        var player = NewPlayer();

        player.AddActionItem("Previous combat action.");

        var originalActions = player.ActionItems.ToArray();

        player.Inventory.AddItem(NewConsumable(ConsumableType.Health));

        var unowned = NewConsumable(ConsumableType.Health);

        SelectItem(unowned);

        Assert.IsFalse(_helper.UseConsumable(player));

        CollectionAssert.AreEqual(
            originalActions, player.ActionItems.ToArray());
    }

    #endregion

    #region Durability Target Selection Safety

    [TestMethod]
    public void UseConsumable_UnownedRepairTarget_DoesNotConsumePotionOrRepairEquipment()
    {
        var player = NewPlayer();

        var potion = NewConsumable(ConsumableType.Durability);
        var owned = NewWeapon();
        var unowned = NewWeapon();

        owned.Id = 42;
        unowned.Id = 42;

        player.Inventory.AddItem(potion);
        player.Inventory.AddItem(owned);

        _input.SetupSequence(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(potion)
            .Returns(unowned);

        Assert.IsFalse(_helper.UseConsumable(player));

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(10, owned.Durability);
        Assert.AreEqual(10, unowned.Durability);

        Assert.IsTrue(player.Inventory.Items.Contains(potion));

        _output.Verify(x => x.WriteLine(
            $"{unowned.Name} is not available for repair.",
            ConsoleColor.Red), Times.Once);

        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_IneligibleRepairTarget_DoesNotConsumePotion()
    {
        var player = NewPlayer();

        var potion = NewConsumable(ConsumableType.Durability);
        var healthPotion = NewConsumable(ConsumableType.Health);
        var sword = NewWeapon();

        player.Inventory.AddItem(potion);
        player.Inventory.AddItem(healthPotion);
        player.Inventory.AddItem(sword);

        _input.SetupSequence(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(potion)
            .Returns(healthPotion);

        Assert.IsFalse(_helper.UseConsumable(player));

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(2, healthPotion.Durability);
        Assert.AreEqual(10, sword.Durability);

        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_RepairTargetRemovedDuringSelection_RejectsStaleTarget()
    {
        var player = NewPlayer();

        var potion = NewConsumable(ConsumableType.Durability);
        var sword = NewWeapon();

        player.Inventory.AddItem(potion);
        player.Inventory.AddItem(sword);

        _input.Setup(x => x.SelectItem(
            "Select a consumable to use",
            It.IsAny<List<Item>>(),
            It.IsAny<string?>())).Returns(potion);

        _input.Setup(x => x.SelectItem(
                "Select an item to increase durability",
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(() =>
            {
                player.Inventory.RemoveItem(sword);

                return sword;
            });

        Assert.IsFalse(_helper.UseConsumable(player));

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(10, sword.Durability);

        Assert.IsTrue(player.Inventory.Items.Contains(potion));
        Assert.IsFalse(player.Inventory.Items.Contains(sword));

        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_DurabilityPotionRemovedDuringTargetSelection_DoesNotRepairEquipment()
    {
        var player = NewPlayer();

        var potion = NewConsumable(ConsumableType.Durability);
        var sword = NewWeapon();

        player.Inventory.AddItem(potion);
        player.Inventory.AddItem(sword);

        _input.Setup(x => x.SelectItem(
            "Select a consumable to use",
            It.IsAny<List<Item>>(),
            It.IsAny<string?>())).Returns(potion);

        _input.Setup(x => x.SelectItem(
                "Select an item to increase durability",
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(() =>
            {
                player.Inventory.RemoveItem(potion);

                return sword;
            });

        Assert.IsFalse(_helper.UseConsumable(player));

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(10, sword.Durability);
        Assert.IsNull(potion.Inventory);

        _output.Verify(x => x.Display(), Times.Never);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(Item.MAX_DURABILITY)]
    public void UseConsumable_RepairTargetBecomesIneligibleDuringSelection_DoesNotConsumePotion(int durability)
    {
        var player = NewPlayer();

        var potion = NewConsumable(ConsumableType.Durability);
        var sword = NewWeapon();

        player.Inventory.AddItem(potion);
        player.Inventory.AddItem(sword);

        _input.Setup(x => x.SelectItem(
            "Select a consumable to use",
            It.IsAny<List<Item>>(),
            It.IsAny<string?>())).Returns(potion);

        _input.Setup(x => x.SelectItem(
                "Select an item to increase durability",
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(() =>
            {
                sword.Durability = durability;

                return sword;
            });

        Assert.IsFalse(_helper.UseConsumable(player));

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(durability, sword.Durability);

        Assert.IsTrue(player.Inventory.Items.Contains(potion));

        _output.Verify(x => x.WriteLine(
            $"{sword.Name} is not available for repair.",
            ConsoleColor.Red), Times.Once);

        _output.Verify(x => x.Display(), Times.Never);
    }

    #endregion

    #region Existing Consumable Behavior

    [TestMethod]
    public void UseConsumable_HealthAlreadyAtMaximum_PreservesExistingConsumptionBehavior()
    {
        var player = NewPlayer();

        player.CurrentHealth = player.MaxHealth;

        var potion = NewConsumable(ConsumableType.Health);

        player.Inventory.AddItem(potion);
        SelectItem(potion);

        Assert.IsTrue(_helper.UseConsumable(player));

        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(1, potion.Durability);
    }

    [TestMethod]
    public void UseConsumable_ResourcesAlreadyAtMaximum_PreservesExistingConsumptionBehavior()
    {
        var player = NewPlayer();

        player.Archetype.RecoverResource(player.Archetype.MaxResource);

        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);

        var potion = NewConsumable(ConsumableType.Resource);

        player.Inventory.AddItem(potion);
        SelectItem(potion);

        Assert.IsTrue(_helper.UseConsumable(player));

        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.AreEqual(1, potion.Durability);
    }

    [TestMethod]
    public void UseConsumable_FrozenStatusFullyPreventsHealing_PreservesExistingConsumptionBehavior()
    {
        var player = NewPlayer();

        player.CurrentHealth = player.MaxHealth - 10;

        var healthBefore = player.CurrentHealth;

        var frozen = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen),
            7, 3, sourceCaster: Mock.Of<ITargetable>());

        player.ActiveEffectManager.Register(frozen);

        var potion = NewConsumable(ConsumableType.Health, power: 5);

        player.Inventory.AddItem(potion);
        SelectItem(potion);

        Assert.IsTrue(_helper.UseConsumable(player));

        Assert.AreEqual(healthBefore, player.CurrentHealth);
        Assert.AreEqual(1, potion.Durability);
    }

    #endregion

    #region Exception Safety

    [TestMethod]
    public void UseConsumable_SelectionThrows_PropagatesExceptionWithoutConsumingItem()
    {
        var player = NewPlayer();

        player.CurrentHealth = player.MaxHealth - 10;

        var potion = NewConsumable(ConsumableType.Health);

        player.Inventory.AddItem(potion);

        var error = new InvalidOperationException("Consumable selection failed.");

        _input.Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                _helper.UseConsumable(player)));

        Assert.AreEqual(player.MaxHealth - 10, player.CurrentHealth);
        Assert.AreEqual(2, potion.Durability);

        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_TargetSelectionThrows_PropagatesExceptionWithoutConsumingItem()
    {
        var player = NewPlayer();

        var potion = NewConsumable(ConsumableType.Durability);
        var sword = NewWeapon();

        player.Inventory.AddItem(potion);
        player.Inventory.AddItem(sword);

        var error = new InvalidOperationException("Repair target selection failed.");

        _input.SetupSequence(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(potion)
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                _helper.UseConsumable(player)));

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(10, sword.Durability);

        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_ActionOutputThrows_PreservesSuccessfulConsumptionAndPendingMessages()
    {
        var player = NewPlayer();

        player.CurrentHealth = player.MaxHealth - 10;

        player.AddActionItem("Previous combat action.");

        var potion = NewConsumable(ConsumableType.Health);

        player.Inventory.AddItem(potion);
        SelectItem(potion);

        var error = new InvalidOperationException("Unable to write combat results.");

        _output.Setup(x => x.WriteLine(
                "Previous combat action.",
                ConsoleColor.Cyan))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                _helper.UseConsumable(player)));

        // The consumable was successfully applied before output failed.
        Assert.AreEqual(player.MaxHealth - 5, player.CurrentHealth);
        Assert.AreEqual(1, potion.Durability);

        Assert.AreEqual(2, player.ActionItems.Count);

        CollectionAssert.Contains(
            player.ActionItems.Values.ToArray(),
            "Previous combat action.");

        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_DisplayThrows_PreservesSuccessfulConsumptionAndPendingMessages()
    {
        var player = NewPlayer();

        player.CurrentHealth = player.MaxHealth - 10;

        var potion = NewConsumable(ConsumableType.Health);

        player.Inventory.AddItem(potion);
        SelectItem(potion);

        var error = new InvalidOperationException("Unable to display combat results.");

        _output.Setup(x => x.Display()).Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                _helper.UseConsumable(player)));

        Assert.AreEqual(player.MaxHealth - 5, player.CurrentHealth);
        Assert.AreEqual(1, potion.Durability);

        Assert.IsTrue(player.Inventory.Items.Contains(potion));
        Assert.IsTrue(player.ActionItems.Count > 0);
    }

    [TestMethod]
    public void UseConsumable_Success_ClearsMessagesOnlyAfterDisplayCompletes()
    {
        var player = NewPlayer();

        player.CurrentHealth = player.MaxHealth - 10;

        var potion = NewConsumable(ConsumableType.Health);

        player.Inventory.AddItem(potion);
        SelectItem(potion);

        _output.Setup(x => x.Display())
            .Callback(() =>
            {
                Assert.IsTrue(player.ActionItems.Count > 0);

                Assert.AreEqual(player.MaxHealth - 5, player.CurrentHealth);
                Assert.AreEqual(1, potion.Durability);
            });

        Assert.IsTrue(_helper.UseConsumable(player));

        Assert.AreEqual(0, player.ActionItems.Count);

        _output.Verify(x => x.Display(), Times.Once);
    }

    #endregion

    [TestMethod]
    public void UseConsumable_ResourcePotionCappedAtMaximum_DisplaysActualRecovery()
    {
        var player = NewPlayer();

        player.Archetype.ResourceName = "Mana";
        player.Archetype.UseResource(2);

        var potion = NewConsumable(ConsumableType.Resource, power: 5);

        player.Inventory.AddItem(potion);
        SelectItem(potion);

        Assert.IsTrue(_helper.UseConsumable(player));

        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.AreEqual(1, potion.Durability);

        _output.Verify(x => x.WriteLine(
            "You recover 2 Mana!",
            ConsoleColor.Cyan), Times.Once);

        _output.Verify(x => x.WriteLine(
            "You recover 5 Mana!",
            ConsoleColor.Cyan), Times.Never);
    }
}