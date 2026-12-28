using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class EquipmentHelperTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private readonly Mock<ILogger<EquipmentHelper>> _loggerMock = new();
    private EquipmentHelper _helper = null!;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>(MockBehavior.Loose);
        _output = new Mock<IOutputManager>(MockBehavior.Loose);

        _input.Setup(x => x.ReadBoundedInt(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .Throws(new AssertFailedException("Unexpected legacy menu prompt."));

        _input.Setup(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>()))
            .Throws(new AssertFailedException("Unexpected legacy confirmation prompt."));

        _input.Setup(x => x.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()))
            .Throws(new AssertFailedException("Unexpected menu prompt."));

        _input.Setup(x => x.ConfirmAction(It.IsAny<string>()))
            .Throws(new AssertFailedException("Unexpected confirmation prompt."));

        _helper = new EquipmentHelper(_input.Object, _output.Object, _loggerMock.Object);
    }

    private void Menu(params int[] options)
    {
        var queue = new Queue<int>(options);

        _input.Setup(x => x.ReadMenuChoice(3, true))
            .Returns(() =>
            {
                Assert.IsTrue(queue.Count > 0, "Unexpected additional equipment menu.");

                var choice = queue.Dequeue();

                Assert.IsTrue(choice is >= 0 and <= 3,
                    $"Invalid scripted equipment menu choice: {choice}");

                return choice;
            });
    }

    private List<string> DisplayEquipment(Player player)
    {
        var start = _output.Invocations.Count;

        Menu(0);

        _helper.ManageEquipment(player);

        return _output.Invocations.Skip(start)
            .Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) &&
                        i.Arguments.Count > 0 &&
                        i.Arguments[0] is string)
            .Select(i => (string)i.Arguments[0])
            .ToList();
    }

    private void ConfirmRuneReplacement(bool confirmed)
    {
        _input.Setup(x => x.ConfirmAction(It.IsAny<string>()))
            .Returns(confirmed);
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

    private static InventoryRune GiveRune(Player player, int id, string name, int quantity = 1, int tier = 1,
        RarityLevel rarity = RarityLevel.Common, ElementType element = ElementType.Fire)
    {
        var rune = new WeaponRune
        {
            Id = id,
            Name = name,
            Power = 2,
            RuneType = "WeaponRune",
            Element = element,
            Rarity = rarity,
            Duration = 3
        };
        for (var copy = 0; copy < quantity; copy++)
            player.Inventory.AddRune(rune, tier);

        return player.Inventory.Runes.Single(r => r.RuneId == id && r.Tier == tier);
    }

    private static InventoryRune GiveArmorRune(Player player, int id, string name, int quantity = 1, int tier = 1,
        RarityLevel rarity = RarityLevel.Common, ElementType element = ElementType.Fire)
    {
        var rune = new ArmorRune
        {
            Id = id,
            Name = name,
            Power = 2,
            RuneType = "ArmorRune",
            Element = element,
            Rarity = rarity
        };
        for (var copy = 0; copy < quantity; copy++)
            player.Inventory.AddRune(rune, tier);

        return player.Inventory.Runes.Single(r => r.RuneId == id && r.Tier == tier);
    }

    private static Armor NewArmor(string name, ArmorType slot) => new()
    {
        Name = name, RequiredLevel = 1, Durability = 10, DefensePower = 5, Resistance = 3, ArmorType = slot
    };

    private void SelectRune(InventoryRune? selected)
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
        ConfirmRuneReplacement(false);

        _helper.EquipRune(player);

        Assert.AreSame(originalAttachment, sword.EquippedRune);
        Assert.AreEqual(1, oldRune.Quantity);
        Assert.AreEqual(1, oldRune.EquippedRunes.Count);
        Assert.AreEqual(1, newRune.Quantity);
        Assert.AreEqual(0, newRune.EquippedRunes.Count);
        
        _input.Verify(x => x.ConfirmAction(
            "replacing Original Rune with Replacement Rune on Test Sword"), Times.Once());

        _output.Verify(x => x.WriteLine(
            "\nReplacing an equipped rune will permanently destroy the existing rune.",
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(x => x.WriteLine(
            "\nRune replacement cancelled.",
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(x => x.WriteLine(
            It.IsAny<string>(),
            ConsoleColor.Green), Times.Never());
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
        ConfirmRuneReplacement(true);

        _helper.EquipRune(player);

        Assert.IsNotNull(sword.EquippedRune);
        Assert.AreSame(newRune, sword.EquippedRune.InventoryRune);
        Assert.AreEqual(0, oldRune.Quantity, "Replacing permanently destroys the old rune.");
        Assert.AreEqual(0, oldRune.EquippedRunes.Count);
        Assert.AreEqual(1, newRune.Quantity);
        Assert.AreEqual(1, newRune.EquippedRunes.Count);
        Assert.AreSame(sword.EquippedRune, newRune.EquippedRunes.Single());
        
        _input.Verify(x => x.ConfirmAction(
            "replacing Original Rune with Replacement Rune on Test Sword"), Times.Once());

        _output.Verify(x => x.WriteLine(
            "\nSuccessfully equipped Replacement Rune on Test Sword!",
            ConsoleColor.Green), Times.Once());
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
        var error = new InvalidOperationException("Console failed");
        _output.Setup(x => x.Display()).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _helper.EquipItem(player)));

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

    [TestMethod]
    public void ManageEquipment_DisplaysEquippedRunesAndNoneWhilePreservingEquipmentStats()
    {
        // Arrange
        var player = NewPlayer();
        var sword = NewWeapon("Runed Sword");

        var helmet = new Armor
        {
            Name = "Runed Helmet",
            RequiredLevel = 1,
            Durability = 10,
            DefensePower = 5,
            Resistance = 3,
            ArmorType = ArmorType.Head
        };

        var chest = new Armor
        {
            Name = "Un-runed Chest",
            RequiredLevel = 1,
            Durability = 10,
            DefensePower = 7,
            Resistance = 4,
            ArmorType = ArmorType.Chest
        };

        player.Inventory.AddItem(sword);
        player.Inventory.AddItem(helmet);
        player.Inventory.AddItem(chest);

        player.Equip(sword);
        player.Equip(helmet);
        player.Equip(chest);

        var weaponRune = GiveRune(player, 1101, "Ember Rune", tier: 3, rarity: RarityLevel.Rare);
        var armorRune = GiveArmorRune(player, 1102, "Frost Rune", tier: 2, element: ElementType.Ice);

        player.EquipRune(sword, weaponRune);
        player.EquipRune(helmet, armorRune);

        // Act
        var messages = DisplayEquipment(player);

        // Assert
        Assert.IsTrue(messages.Contains(
                $"\nCarrying Weight: {player.Inventory.GetCarryingWeight():0.00}/{player.Inventory.Capacity:0.00}"),
            "The equipment display should include inventory weight and capacity.");

        Assert.IsTrue(messages.Contains("\nCurrent Equipment"),
            "Equipped items should have a separate section heading.");

        Assert.IsTrue(messages.Any(message =>
                message.Contains("Runed Sword") &&
                message.Contains("[Weapon]") &&
                message.Contains("EQUIPPED") &&
                message.Contains("DUR: 10") &&
                message.Contains("ATK: 10") &&
                message.Contains($"DMG: {sword.DamageType}") &&
                message.Contains("Rune: Ember Rune (Rare, Fire, Tier 3)")),
            "The equipped weapon should display its category, status, statistics and rune.");

        Assert.IsTrue(messages.Any(message =>
                message.Contains("Runed Helmet (Head)") &&
                message.Contains("[Armor]") &&
                message.Contains("EQUIPPED") &&
                message.Contains("DUR: 10") &&
                message.Contains("DEF: 5") &&
                message.Contains("RES: 3") &&
                message.Contains("Rune: Frost Rune (Common, Ice, Tier 2)")),
            "The equipped helmet should display its category, status, statistics and rune.");

        Assert.IsTrue(messages.Any(message =>
                message.Contains("Un-runed Chest (Chest)") &&
                message.Contains("[Armor]") &&
                message.Contains("EQUIPPED") &&
                message.Contains("DUR: 10") &&
                message.Contains("DEF: 7") &&
                message.Contains("RES: 4") &&
                message.Contains("Rune: None")),
            "The equipped chest armor should display its statistics and indicate that no rune is equipped.");

        Assert.IsTrue(messages.Any(message =>
                message.Trim() == "Effective Rune Power: 6"),
            "The weapon rune should display its effective power.");

        Assert.IsTrue(messages.Any(message =>
                message.Trim() == "Effective Rune Power: 4"),
            "The armor rune should display its effective power.");

        Assert.AreEqual(2, messages.Count(message =>
            message.TrimStart().StartsWith("Effective Rune Power:")));

        Assert.IsFalse(messages.Any(message =>
                message.TrimStart().StartsWith("Rune:")),
            "Rune information should not be duplicated below the equipment summary.");
        
        _output.Verify(x => x.WriteLine(
            $"\nCarrying Weight: {player.Inventory.GetCarryingWeight():0.00}/{player.Inventory.Capacity:0.00}",
            ConsoleColor.Cyan), Times.Once());

        _output.Verify(x => x.WriteLine(
            "\nCurrent Equipment",
            ConsoleColor.Yellow), Times.Once());
    }

    [TestMethod]
    public void ManageEquipment_DisplaysAvailableRuneQuantitiesAndSortsEntries()
    {
        var player = NewPlayer();
        var sword = NewWeapon();
        var chest = new Armor
        {
            Name = "Zero-copy Armor",
            RequiredLevel = 1,
            Durability = 10,
            ArmorType = ArmorType.Chest
        };
        player.Inventory.AddItem(sword);
        player.Inventory.AddItem(chest);
        player.Equip(sword);
        player.Equip(chest);

        GiveArmorRune(player, 1201, "Mythic Armor", tier: 3, rarity: RarityLevel.Mythic);
        GiveArmorRune(player, 1202, "Rare Ice Armor", tier: 2, rarity: RarityLevel.Rare,
            element: ElementType.Ice);
        GiveArmorRune(player, 1203, "Rare Fire Armor", tier: 2, rarity: RarityLevel.Rare,
            element: ElementType.Fire);
        GiveArmorRune(player, 1207, "Rare Low-Tier Armor", tier: 1, rarity: RarityLevel.Rare,
            element: ElementType.Fire);
        var weaponRare = GiveRune(player, 1204, "Rare Weapon", quantity: 3, tier: 2, rarity: RarityLevel.Rare);
        GiveRune(player, 1205, "Common Weapon");
        var zeroCopies = GiveArmorRune(player, 1206, "Equipped Only", rarity: RarityLevel.Uncommon);
        player.EquipRune(sword, weaponRare);
        player.EquipRune(chest, zeroCopies);

        var messages = DisplayEquipment(player);
        var sectionStart = messages.FindIndex(message => message.Contains("Available Runes"));
        var optionsStart = messages.FindIndex(message => message == "1. Equip Item");
        var availableRows = messages.Skip(sectionStart + 1).Take(optionsStart - sectionStart - 1).ToList();

        Assert.IsTrue(sectionStart >= 0);
        Assert.IsTrue(optionsStart > sectionStart);
        var weaponColumns = availableRows.Single(message => message.Contains("Rare Weapon"))
            .Split('|').Select(column => column.Trim()).ToArray();
        var armorColumns = availableRows.Single(message => message.Contains("Mythic Armor"))
            .Split('|').Select(column => column.Trim()).ToArray();
        CollectionAssert.AreEqual(
            new[] { "Rare Weapon", "Rare", "2", "Weapon", "Fire", "4", "2" }, weaponColumns);
        CollectionAssert.AreEqual(
            new[] { "Mythic Armor", "Mythic", "3", "Armor", "Fire", "5", "1" }, armorColumns);
        Assert.IsFalse(availableRows.Any(message => message.Contains("Equipped Only")));
        Assert.IsTrue(availableRows.FindIndex(message => message.Contains("Mythic Armor")) <
                      availableRows.FindIndex(message => message.Contains("Rare Fire Armor")));
        Assert.IsTrue(availableRows.FindIndex(message => message.Contains("Rare Fire Armor")) <
                      availableRows.FindIndex(message => message.Contains("Rare Ice Armor")));
        Assert.IsTrue(availableRows.FindIndex(message => message.Contains("Rare Ice Armor")) <
                      availableRows.FindIndex(message => message.Contains("Rare Low-Tier Armor")));
        Assert.IsTrue(availableRows.FindIndex(message => message.Contains("Rare Weapon")) <
                      availableRows.FindIndex(message => message.Contains("Common Weapon")));
        Assert.IsTrue(availableRows.FindIndex(message => message.Contains("Rare Low-Tier Armor")) <
                      availableRows.FindIndex(message => message.Contains("Rare Weapon")));
    }

    [TestMethod]
    public void ManageEquipment_EmptyRuneInventory_DisplaysEmptyEquipmentAndRuneMessages()
    {
        var player = NewPlayer();

        var messages = DisplayEquipment(player);

        Assert.IsTrue(messages.Contains("\n=== Equipment Management ==="));
        Assert.IsTrue(messages.Contains("No items currently equipped."));
        Assert.IsTrue(messages.Any(message => message.Contains("Available Runes")));
        Assert.IsTrue(messages.Contains("No unequipped runes available."));
        Assert.IsTrue(messages.Contains("0. Back"));

        _output.Verify(x => x.WriteLine(
            "No items currently equipped.", ConsoleColor.Yellow), Times.Once());

        _output.Verify(x => x.WriteLine(
            "No unequipped runes available.", ConsoleColor.Yellow), Times.Once());
    }
    
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EquipItem_Selection_OffersOnlyEligibleEquipment(bool weaponsOnly)
    {
        var player = NewPlayer();
        var equipped = NewWeapon("Equipped Sword");
        var spare = NewWeapon("Spare Sword");
        var broken = NewWeapon("Broken Sword");
        broken.Durability = 0;
        var armor = NewArmor("Helmet", ArmorType.Head);
        var potion = new Consumable
            { Name = "Potion", RequiredLevel = 1, Durability = 1, Power = 5, ConsumableType = ConsumableType.Health };
        foreach (var item in new Item[] { equipped, spare, broken, armor, potion })
            player.Inventory.AddItem(item);

        player.Equip(equipped);
        player.ClearActionItems();
        SelectItem(null);

        Assert.IsFalse(_helper.EquipItem(player, weaponsOnly));

        var selection = _input.Invocations.Single(i => i.Method.Name == nameof(IInputManager.SelectItem));
        CollectionAssert.AreEquivalent(weaponsOnly ? new Item[] { spare } : new Item[] { spare, armor },
            (List<Item>)selection.Arguments[1]);
        Assert.AreSame(equipped, player.Equipment.Single());
        Assert.AreEqual(0, player.ActionItems.Count);
        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void EquipItem_NoEligibleItems_DoesNotPromptForSelection()
    {
        var player = NewPlayer();
        var broken = NewWeapon("Broken Sword");
        broken.Durability = 0;
        player.Inventory.AddItem(broken);
        player.Inventory.AddItem(new Consumable { Name = "Potion", Durability = 1, RequiredLevel = 1 });

        Assert.IsFalse(_helper.EquipItem(player));

        _input.Verify(x => x.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()), Times.Never);
        _output.Verify(x => x.WriteLine(
            "\nNo items available to equip.",
            ConsoleColor.Yellow), Times.Once());
        Assert.AreEqual(0, player.Equipment.Count);
    }

    [TestMethod]
    public void EquipItem_RequiredLevelTooHigh_PreservesExistingEquipment()
    {
        var player = NewPlayer();
        var original = NewWeapon("Original Sword");
        var replacement = NewWeapon("High Level Sword");
        replacement.RequiredLevel = player.Level + 1;
        player.Inventory.AddItem(original);
        player.Inventory.AddItem(replacement);
        player.Equip(original);
        player.ClearActionItems();
        SelectItem(replacement);

        Assert.IsFalse(_helper.EquipItem(player));

        Assert.AreSame(original, player.Equipment.Single());
        Assert.IsTrue(original.IsEquipped());
        Assert.IsFalse(replacement.IsEquipped());
        Assert.AreEqual(0, player.ActionItems.Count);
        _output.Verify(x => x.WriteLine(
            It.Is<string>(m => m.StartsWith("\nUnable to equip item:")),
            ConsoleColor.Red), Times.Once());
        _output.Verify(x => x.Display(), Times.Never);
    }

    [TestMethod]
    public void EquipItem_NonfatalCurse_EquipsAndConsumesCurse()
    {
        var player = NewPlayer();
        var weapon = NewWeapon("Cursed Sword");
        weapon.Curse();
        player.Inventory.AddItem(weapon);
        SelectItem(weapon);
        var maximumBefore = player.MaxHealth;
        var healthBefore = player.CurrentHealth;
        var deduction = Math.Max(1, (int)Math.Floor(maximumBefore * 0.1M));

        Assert.IsTrue(_helper.EquipItem(player));

        Assert.AreEqual(maximumBefore - deduction, player.MaxHealth);
        Assert.AreEqual(healthBefore - deduction, player.CurrentHealth);
        Assert.IsFalse(weapon.IsCursed());
        Assert.AreSame(weapon, player.Equipment.Single());
        Assert.AreEqual(0, player.ActionItems.Count);
        _output.Verify(x => x.Display(), Times.Once);
    }

    [TestMethod]
    public void EquipItem_ReplacesArmorInSameSlot_PreservesOtherSlotsAndOldRune()
    {
        var player = NewPlayer();
        var original = NewArmor("Old Helmet", ArmorType.Head);
        var replacement = NewArmor("New Helmet", ArmorType.Head);
        var chest = NewArmor("Chestplate", ArmorType.Chest);
        foreach (var item in new Item[] { original, replacement, chest })
            player.Inventory.AddItem(item);

        player.Equip(original);
        player.Equip(chest);
        var rune = GiveArmorRune(player, 1301, "Ward");
        player.EquipRune(original, rune);
        var attachment = original.EquippedRune;
        player.ClearActionItems();
        SelectItem(replacement);

        Assert.IsTrue(_helper.EquipItem(player));

        Assert.IsFalse(original.IsEquipped());
        Assert.IsTrue(replacement.IsEquipped());
        Assert.IsTrue(chest.IsEquipped());
        Assert.AreEqual(2, player.Equipment.Count);
        Assert.IsTrue(player.Inventory.Items.Contains(original));
        Assert.AreSame(attachment, original.EquippedRune);
        Assert.AreSame(attachment, rune.EquippedRunes.Single());
        Assert.AreEqual(1, rune.Quantity);
        Assert.IsNull(replacement.EquippedRune);
        Assert.AreEqual(0, player.ActionItems.Count);
        var actions = _output.Invocations
            .Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 1 &&
                        Equals(i.Arguments[1], ConsoleColor.Cyan)).Select(i => (string)i.Arguments[0]).ToArray();
        CollectionAssert.AreEqual(new[] { "You unequipped Old Helmet.", "You equipped New Helmet." }, actions);
    }

    [TestMethod]
    public void ManageEquipment_UnequipRunedWeapon_PreservesInventoryAndRune()
    {
        var player = NewPlayer();
        var sword = NewWeapon();
        var armor = NewArmor("Helmet", ArmorType.Head);
        var spare = NewWeapon("Spare Sword");
        foreach (var item in new Item[] { sword, armor, spare })
            player.Inventory.AddItem(item);
        player.Equip(sword);
        player.Equip(armor);
        var rune = GiveRune(player, 1302, "Flame");
        player.EquipRune(sword, rune);
        var attachment = sword.EquippedRune;
        player.ClearActionItems();
        SelectItem(sword);
        Menu(2, 0);

        _helper.ManageEquipment(player);

        var selection = _input.Invocations.Single(i => i.Method.Name == nameof(IInputManager.SelectItem));
        CollectionAssert.AreEquivalent(new Item[] { sword, armor }, (List<Item>)selection.Arguments[1]);
        Assert.AreSame(armor, player.Equipment.Single());
        Assert.IsFalse(sword.IsEquipped());
        Assert.IsTrue(player.Inventory.Items.Contains(sword));
        Assert.AreSame(attachment, sword.EquippedRune);
        Assert.AreSame(attachment, rune.EquippedRunes.Single());
        Assert.AreEqual(1, rune.Quantity);
        Assert.AreEqual(0, rune.GetNumberOfUnequippedCopies());
        Assert.AreEqual(0, player.ActionItems.Count);
        _output.Verify(x => x.WriteLine($"You unequipped {sword.Name}.", ConsoleColor.Cyan), Times.Once);
        _output.Verify(x => x.Display(), Times.Once);
    }

    [TestMethod]
    public void EquipRune_ArmorSelection_OffersOnlyAvailableArmorRunes()
    {
        var player = NewPlayer();
        var target = NewArmor("Helmet", ArmorType.Head);
        var other = NewArmor("Chestplate", ArmorType.Chest);
        player.Inventory.AddItem(target);
        player.Inventory.AddItem(other);
        var available = GiveArmorRune(player, 1303, "Available Ward", quantity: 2, tier: 2);
        var exhausted = GiveArmorRune(player, 1304, "Equipped Ward");
        GiveRune(player, 1305, "Weapon Rune");
        player.EquipRune(other, exhausted);
        SelectItem(target);
        SelectRune(available);

        _helper.EquipRune(player);

        var selection = _input.Invocations.Single(i => i.Method.Name == nameof(IInputManager.Selector));
        CollectionAssert.AreEqual(new[] { available }, (List<InventoryRune>)selection.Arguments[0]);
        Assert.AreSame(available, target.EquippedRune!.InventoryRune);
        Assert.AreSame(target, target.EquippedRune.Armor);
        Assert.AreEqual(2, target.EquippedRune.Tier);
        Assert.AreEqual(2, available.Quantity);
        Assert.AreEqual(1, available.GetNumberOfUnequippedCopies());
        Assert.IsFalse(target.IsEquipped());
        Assert.AreSame(exhausted, other.EquippedRune!.InventoryRune);
        _input.Verify(x => x.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public void EquipRune_RuneSelectionCancelled_PreservesExistingAttachment()
    {
        var player = NewPlayer();
        var sword = NewWeapon();
        player.Inventory.AddItem(sword);
        var original = GiveRune(player, 1306, "Original");
        var spare = GiveRune(player, 1307, "Spare");
        player.EquipRune(sword, original);
        var attachment = sword.EquippedRune;
        SelectItem(sword);
        SelectRune(null);

        _helper.EquipRune(player);

        Assert.AreSame(attachment, sword.EquippedRune);
        Assert.AreSame(attachment, original.EquippedRunes.Single());
        Assert.AreEqual(1, original.Quantity);
        Assert.AreEqual(1, spare.GetNumberOfUnequippedCopies());
        _input.Verify(x => x.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public void EquipRune_SameStackReplacement_DestroysExactlyOneCopy()
    {
        var player = NewPlayer();
        var sword = NewWeapon();
        player.Inventory.AddItem(sword);
        var rune = GiveRune(player, 1308, "Flame", quantity: 3, tier: 2);
        player.EquipRune(sword, rune);
        var attachment = sword.EquippedRune;
        SelectItem(sword);
        SelectRune(rune);
        ConfirmRuneReplacement(true);

        _helper.EquipRune(player);

        Assert.IsNotNull(sword.EquippedRune);
        Assert.AreNotSame(attachment, sword.EquippedRune);
        Assert.AreSame(rune, sword.EquippedRune.InventoryRune);
        Assert.AreSame(sword.EquippedRune, rune.EquippedRunes.Single());
        Assert.AreEqual(2, rune.Quantity);
        Assert.AreEqual(1, rune.GetNumberOfUnequippedCopies());
    }

    [TestMethod]
    public void EquipRune_Replacement_PreservesOtherAttachmentsInOriginalStack()
    {
        var player = NewPlayer();
        var first = NewWeapon("First Sword");
        var second = NewWeapon("Second Sword");
        player.Inventory.AddItem(first);
        player.Inventory.AddItem(second);
        var original = GiveRune(player, 1309, "Original", quantity: 3);
        var replacement = GiveRune(player, 1310, "Replacement");
        player.EquipRune(first, original);
        player.EquipRune(second, original);
        var otherAttachment = second.EquippedRune;
        SelectItem(first);
        SelectRune(replacement);
        ConfirmRuneReplacement(true);

        _helper.EquipRune(player);

        Assert.AreSame(replacement, first.EquippedRune!.InventoryRune);
        Assert.AreSame(otherAttachment, second.EquippedRune);
        Assert.AreSame(otherAttachment, original.EquippedRunes.Single());
        Assert.AreEqual(2, original.Quantity);
        Assert.AreEqual(1, original.GetNumberOfUnequippedCopies());
        Assert.AreSame(first.EquippedRune, replacement.EquippedRunes.Single());
        Assert.AreEqual(0, replacement.GetNumberOfUnequippedCopies());
    }

    [TestMethod]
    public void EquipRune_InvalidOriginalRelationship_LeavesReplacementUnused()
    {
        var player = NewPlayer();
        var sword = NewWeapon();
        player.Inventory.AddItem(sword);
        var original = GiveRune(player, 1311, "Original");
        var replacement = GiveRune(player, 1312, "Replacement");
        player.EquipRune(sword, original);
        var attachment = sword.EquippedRune;
        original.EquippedRunes.Clear(); // Simulate an inconsistent persisted relationship.
        SelectItem(sword);
        SelectRune(replacement);
        ConfirmRuneReplacement(true);

        _helper.EquipRune(player);

        Assert.AreSame(attachment, sword.EquippedRune);
        Assert.AreEqual(1, original.Quantity);
        Assert.AreEqual(1, replacement.Quantity);
        Assert.AreEqual(0, replacement.EquippedRunes.Count);
        _output.Verify(x => x.WriteLine(
            It.Is<string>(m => m.StartsWith("\nUnable to equip rune:")),
            ConsoleColor.Red), Times.Once());
        _output.Verify(x => x.WriteLine(It.IsAny<string>(), ConsoleColor.Green), Times.Never);
    }
    
    [TestMethod]
    public void ManageEquipment_Back_ReturnsWithoutModification()
    {
        // Arrange
        var player = NewPlayer();
        var sword = NewWeapon();

        player.Inventory.AddItem(sword);
        player.Equip(sword);

        var rune = GiveRune(player, 1401, "Equipped Rune");
        player.EquipRune(sword, rune);

        player.ClearActionItems();

        var originalInventory = player.Inventory;
        var originalAttachment = sword.EquippedRune;
        var originalGold = player.Inventory.Gold;

        Menu(0);

        // Act
        _helper.ManageEquipment(player);

        // Assert
        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(sword, player.Equipment.Single());
        Assert.AreSame(originalAttachment, sword.EquippedRune);

        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(1, player.Inventory.Items.Count);
        Assert.AreEqual(1, rune.Quantity);
        Assert.AreEqual(0, player.ActionItems.Count);

        var expectedOptions = new[]
        {
            "1. Equip Item",
            "2. Unequip Item",
            "3. Equip Rune",
            "0. Back"
        };

        foreach (var option in expectedOptions)
        {
            _output.Verify(x => x.WriteLine(
                option, ConsoleColor.Yellow), Times.Once());
        }

        _output.Verify(x => x.WriteLine(
            "\n=== Equipment Management ===",
            ConsoleColor.Cyan), Times.Once());

        _input.Verify(x => x.ReadMenuChoice(3, true), Times.Once());

        _input.Verify(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>()), Times.Never());

        _input.Verify(x => x.ConfirmAction(It.IsAny<string>()), Times.Never());

        _output.Verify(x => x.Display(), Times.Never());
    }
    
    [TestMethod]
    public void ManageEquipment_EmptyEquipment_DisplaysCarryingCapacity()
    {
        // Arrange
        var player = NewPlayer();

        var sword = NewWeapon();
        sword.Weight = 5M;

        player.Inventory.AddItem(sword);

        Assert.AreEqual(0, player.Equipment.Count);

        // Act
        DisplayEquipment(player);

        // Assert
        _output.Verify(x => x.WriteLine(
            $"\nCarrying Weight: {player.Inventory.GetCarryingWeight():0.00}/{player.Inventory.Capacity:0.00}",
            ConsoleColor.Cyan), Times.Once());

        _output.Verify(x => x.WriteLine(
            "\nCurrent Equipment", ConsoleColor.Yellow), Times.Once());

        _output.Verify(x => x.WriteLine(
            "No items currently equipped.", ConsoleColor.Yellow), Times.Once());

        Assert.AreEqual(5M, player.Inventory.GetCarryingWeight());
        Assert.IsFalse(sword.IsEquipped());
        Assert.IsTrue(player.Inventory.Items.Contains(sword));
    }
    
    [TestMethod]
    public void ManageEquipment_NoItemsToUnequip_DisplaysFeedbackAndReturnsToMenu()
    {
        // Arrange
        var player = NewPlayer();

        Menu(2, 0);

        // Act
        _helper.ManageEquipment(player);

        // Assert
        Assert.AreEqual(0, player.Equipment.Count);

        _output.Verify(x => x.WriteLine(
            "\nNo items available to unequip.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>()), Times.Never());

        _input.Verify(x => x.ReadMenuChoice(3, true), Times.Exactly(2));

        _output.Verify(x => x.WriteLine(
            "\n=== Equipment Management ===",
            ConsoleColor.Cyan), Times.Exactly(2));

        _output.Verify(x => x.Display(), Times.Never());
    }
    
    [TestMethod]
    public void ManageEquipment_UnequipCancelled_PreservesEquipment()
    {
        // Arrange
        var player = NewPlayer();
        var sword = NewWeapon();

        player.Inventory.AddItem(sword);
        player.Equip(sword);

        var rune = GiveRune(player, 1402, "Flame Rune");
        player.EquipRune(sword, rune);

        player.ClearActionItems();

        var originalAttachment = sword.EquippedRune;

        SelectItem(null);

        Menu(2, 0);

        // Act
        _helper.ManageEquipment(player);

        // Assert
        Assert.IsTrue(sword.IsEquipped());
        Assert.AreSame(sword, player.Equipment.Single());
        Assert.IsTrue(player.Inventory.Items.Contains(sword));

        Assert.AreSame(originalAttachment, sword.EquippedRune);
        Assert.AreSame(originalAttachment, rune.EquippedRunes.Single());

        Assert.AreEqual(1, rune.Quantity);
        Assert.AreEqual(0, player.ActionItems.Count);

        _input.Verify(x => x.SelectItem(
            "Select an item to unequip",
            It.Is<List<Item>>(items => items.Count == 1 && ReferenceEquals(items[0], sword)),
            null), Times.Once());

        _output.Verify(x => x.WriteLine(
            "\nItem unequip cancelled.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(x => x.ReadMenuChoice(3, true), Times.Exactly(2));

        _input.Verify(x => x.ConfirmAction(It.IsAny<string>()), Times.Never());

        _output.Verify(x => x.Display(), Times.Never());
    }
    
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EquipItem_SelectionCancelled_ReturnsFalseWithoutChangingEquipment(bool weaponsOnly)
    {
        // Arrange
        var player = NewPlayer();

        var original = NewWeapon("Original Sword");
        var replacement = NewWeapon("Replacement Sword");

        player.Inventory.AddItem(original);
        player.Inventory.AddItem(replacement);

        player.Equip(original);
        player.ClearActionItems();

        SelectItem(null);

        // Act
        var result = _helper.EquipItem(player, weaponsOnly);

        // Assert
        Assert.IsFalse(result);

        Assert.AreSame(original, player.Equipment.Single());
        Assert.IsTrue(original.IsEquipped());
        Assert.IsFalse(replacement.IsEquipped());

        Assert.AreEqual(2, player.Inventory.Items.Count);
        Assert.AreEqual(0, player.ActionItems.Count);

        _input.Verify(x => x.SelectItem(
            "Select an item to equip",
            It.Is<List<Item>>(items => items.Count == 1 && ReferenceEquals(items[0], replacement)),
            null), Times.Once());

        _output.Verify(x => x.WriteLine(
            "\nEquipment selection cancelled.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(x => x.ConfirmAction(It.IsAny<string>()), Times.Never());

        _output.Verify(x => x.Display(), Times.Never());
    }
    
    [TestMethod]
    public void EquipItem_WeaponsOnly_NoWeapons_DisplaysWeaponSpecificFeedback()
    {
        // Arrange
        var player = NewPlayer();

        var helmet = NewArmor("Helmet", ArmorType.Head);

        player.Inventory.AddItem(helmet);

        // Act
        var result = _helper.EquipItem(player, weaponsOnly: true);

        // Assert
        Assert.IsFalse(result);
        Assert.IsFalse(helmet.IsEquipped());

        Assert.AreEqual(0, player.Equipment.Count);

        _input.Verify(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>()), Times.Never());

        _output.Verify(x => x.WriteLine(
            "\nNo weapons available to equip.",
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(x => x.Display(), Times.Never());
    }
    
    [TestMethod]
    public void EquipRune_NoEquipment_DisplaysFeedbackWithoutPrompting()
    {
        // Arrange
        var player = NewPlayer();

        var rune = GiveRune(player, 1403, "Available Rune");

        // Act
        _helper.EquipRune(player);

        // Assert
        Assert.AreEqual(0, player.Inventory.Items.Count);
        Assert.AreEqual(1, rune.Quantity);
        Assert.AreEqual(0, rune.EquippedRunes.Count);

        _output.Verify(x => x.WriteLine(
            "\nNo equipment available for rune application.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>()), Times.Never());

        _input.Verify(x => x.Selector(
            It.IsAny<List<InventoryRune>>(),
            It.IsAny<Func<InventoryRune, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<InventoryRune, ConsoleColor>?>()), Times.Never());

        _input.Verify(x => x.ConfirmAction(It.IsAny<string>()), Times.Never());
    }
    
    [TestMethod]
    public void EquipRune_EquipmentSelectionCancelled_DoesNotPromptForRune()
    {
        // Arrange
        var player = NewPlayer();

        var sword = NewWeapon();
        player.Inventory.AddItem(sword);

        var rune = GiveRune(player, 1404, "Available Rune");

        SelectItem(null);

        // Act
        _helper.EquipRune(player);

        // Assert
        Assert.IsNull(sword.EquippedRune);

        Assert.AreEqual(1, rune.Quantity);
        Assert.AreEqual(0, rune.EquippedRunes.Count);

        _input.Verify(x => x.SelectItem(
            "Select an item to equip a rune on",
            It.IsAny<List<Item>>(),
            null), Times.Once());

        _output.Verify(x => x.WriteLine(
            "\nRune equipment cancelled.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(x => x.Selector(
            It.IsAny<List<InventoryRune>>(),
            It.IsAny<Func<InventoryRune, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<InventoryRune, ConsoleColor>?>()), Times.Never());

        _input.Verify(x => x.ConfirmAction(It.IsAny<string>()), Times.Never());
    }
    
    [TestMethod]
    public void EquipRune_CompatibleRunes_AreSortedConsistently()
    {
        // Arrange
        var player = NewPlayer();

        var target = NewWeapon("Target Sword");
        var other = NewWeapon("Other Sword");

        player.Inventory.AddItem(target);
        player.Inventory.AddItem(other);

        // Deliberately add runes in an unsorted order.
        var common = GiveRune(player, 1405, "Common Rune");

        var rareIce = GiveRune(
            player, 1406, "Rare Ice Rune",
            tier: 2, rarity: RarityLevel.Rare, element: ElementType.Ice);

        var rareLowTier = GiveRune(
            player, 1407, "Rare Low-Tier Rune",
            tier: 1, rarity: RarityLevel.Rare);

        var mythic = GiveRune(
            player, 1408, "Mythic Rune",
            tier: 3, rarity: RarityLevel.Mythic);

        var rareFire = GiveRune(
            player, 1409, "Rare Fire Rune",
            tier: 2, rarity: RarityLevel.Rare, element: ElementType.Fire);

        var exhausted = GiveRune(player, 1410, "Equipped Only");

        GiveArmorRune(player, 1411, "Incompatible Armor Rune");

        player.EquipRune(other, exhausted);

        SelectItem(target);
        SelectRune(null);

        // Act
        _helper.EquipRune(player);

        // Assert
        var selection = _input.Invocations.Single(
            i => i.Method.Name == nameof(IInputManager.Selector));

        var offeredRunes = (List<InventoryRune>)selection.Arguments[0];

        CollectionAssert.AreEqual(
            new[]
            {
                mythic,
                rareFire,
                rareIce,
                rareLowTier,
                common
            },
            offeredRunes);

        Assert.IsFalse(offeredRunes.Contains(exhausted));

        Assert.IsNull(target.EquippedRune);
        Assert.AreSame(exhausted, other.EquippedRune!.InventoryRune);

        _input.Verify(x => x.ConfirmAction(It.IsAny<string>()), Times.Never());

        _output.Verify(x => x.WriteLine(
            "\nRune selection cancelled.",
            ConsoleColor.Yellow), Times.Once());
    }
    
    [TestMethod]
    public void EquipRune_InitialApplication_DoesNotRequireConfirmation()
    {
        // Arrange
        var player = NewPlayer();

        var sword = NewWeapon();
        player.Inventory.AddItem(sword);

        var rune = GiveRune(player, 1412, "Flame Rune", quantity: 2);

        SelectItem(sword);
        SelectRune(rune);

        // Act
        _helper.EquipRune(player);

        // Assert
        Assert.IsNotNull(sword.EquippedRune);

        Assert.AreSame(rune, sword.EquippedRune.InventoryRune);
        Assert.AreSame(sword, sword.EquippedRune.Weapon);

        Assert.AreEqual(2, rune.Quantity);
        Assert.AreEqual(1, rune.EquippedRunes.Count);
        Assert.AreEqual(1, rune.GetNumberOfUnequippedCopies());

        _input.Verify(x => x.ConfirmAction(It.IsAny<string>()), Times.Never());

        _output.Verify(x => x.WriteLine(
            "\nSuccessfully equipped Flame Rune on Test Sword!",
            ConsoleColor.Green), Times.Once());

        _output.Verify(x => x.WriteLine(
            "\nReplacing an equipped rune will permanently destroy the existing rune.",
            ConsoleColor.Yellow), Times.Never());
    }
    
    [TestMethod]
    public void EquipItem_DisplayThrowsEquipmentException_PropagatesWithoutReportingEquipFailure()
    {
        // Arrange
        var player = NewPlayer();
        var sword = NewWeapon();

        player.Inventory.AddItem(sword);
        SelectItem(sword);

        var error = new EquipmentException("Equipment display failed.");

        _output.Setup(x => x.Display()).Throws(error);

        // Act
        var exception = Assert.ThrowsException<EquipmentException>(
            () => _helper.EquipItem(player));

        // Assert
        Assert.AreSame(error, exception);

        // The equipment operation succeeded before presentation failed.
        Assert.IsTrue(sword.IsEquipped());
        Assert.AreSame(sword, player.Equipment.Single());

        Assert.IsTrue(player.ActionItems.Values.Any(
            message => message.Contains("equipped", StringComparison.OrdinalIgnoreCase)));

        _output.Verify(x => x.WriteLine(
            It.Is<string>(message => message.Contains("Unable to equip item:")),
            ConsoleColor.Red), Times.Never());

        _output.Verify(x => x.Display(), Times.Once());
    }
    
    [TestMethod]
    public void ManageEquipment_DisplaysEquipmentInConsistentSlotOrder()
    {
        var player = NewPlayer();

        var arms = NewArmor("Sleeves", ArmorType.Arms);
        var legs = NewArmor("Leggings", ArmorType.Legs);
        var chest = NewArmor("Chestplate", ArmorType.Chest);
        var head = NewArmor("Helmet", ArmorType.Head);
        var weapon = NewWeapon("Sword");

        foreach (var item in new Item[] { arms, legs, chest, head, weapon })
        {
            player.Inventory.AddItem(item);
            player.Equip(item);
        }

        var messages = DisplayEquipment(player);

        var displayedEquipment = messages
            .Where(message => message.Contains("[EQUIPPED]"))
            .ToArray();

        Assert.AreEqual(5, displayedEquipment.Length);

        StringAssert.StartsWith(displayedEquipment[0], "Sword");
        StringAssert.StartsWith(displayedEquipment[1], "Helmet");
        StringAssert.StartsWith(displayedEquipment[2], "Chestplate");
        StringAssert.StartsWith(displayedEquipment[3], "Sleeves");
        StringAssert.StartsWith(displayedEquipment[4], "Leggings");
    }
    
    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void EquipRune_OnlyOffersCompatibleEquipment(bool armorRune)
    {
        var player = NewPlayer();

        var weapon = NewWeapon();
        var armor = NewArmor("Helmet", ArmorType.Head);

        player.Inventory.AddItem(weapon);
        player.Inventory.AddItem(armor);

        if (armorRune)
            GiveArmorRune(player, 1501, "Armor Rune");
        else
            GiveRune(player, 1502, "Weapon Rune");

        SelectItem(null);

        _helper.EquipRune(player);

        var selection = _input.Invocations.Single(invocation =>
            invocation.Method.Name == nameof(IInputManager.SelectItem));

        var offeredItems = (List<Item>)selection.Arguments[1];

        Assert.AreEqual(1, offeredItems.Count);
        Assert.AreSame(armorRune ? (Item)armor : weapon, offeredItems.Single());
    }[TestMethod]
    public void EquipRune_NoCompatibleEquipment_DoesNotPromptForSelection()
    {
        var player = NewPlayer();

        var weapon = NewWeapon();
        player.Inventory.AddItem(weapon);

        GiveArmorRune(player, 1503, "Armor Rune");

        _helper.EquipRune(player);

        _input.Verify(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>()), Times.Never());

        _output.Verify(x => x.WriteLine(
            "\nNone of your equipment is compatible with your available runes.",
            ConsoleColor.Yellow), Times.Once());

        Assert.IsNull(weapon.EquippedRune);
    }[TestMethod]
    public void EquipRune_NoUnequippedRunes_DoesNotPromptForEquipment()
    {
        var player = NewPlayer();

        var weapon = NewWeapon();
        player.Inventory.AddItem(weapon);

        var rune = GiveRune(player, 1504, "Exhausted Rune");

        player.EquipRune(weapon, rune);

        _helper.EquipRune(player);

        _input.Verify(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>()), Times.Never());

        _output.Verify(x => x.WriteLine(
            "\nNo unequipped runes available.",
            ConsoleColor.Yellow), Times.Once());

        Assert.AreEqual(0, rune.GetNumberOfUnequippedCopies());
        Assert.AreSame(rune, weapon.EquippedRune!.InventoryRune);
    }[TestMethod]
    public void EquipItem_ReplacesIdenticallyNamedWeapon_DisplaysStatComparison()
    {
        var player = NewPlayer();

        var original = NewWeapon("Sword");
        original.AttackPower = 10;

        var replacement = NewWeapon("Sword");
        replacement.AttackPower = 15;

        player.Inventory.AddItem(original);
        player.Inventory.AddItem(replacement);

        player.Equip(original);
        player.ClearActionItems();

        SelectItem(replacement);

        Assert.IsTrue(_helper.EquipItem(player));

        _output.Verify(x => x.WriteLine(
            It.Is<string>(message =>
                message.StartsWith("Previous: Sword") &&
                message.Contains("ATK: 10")),
            ConsoleColor.Gray), Times.Once());

        _output.Verify(x => x.WriteLine(
            It.Is<string>(message =>
                message.StartsWith("Current:  Sword") &&
                message.Contains("ATK: 15")),
            ConsoleColor.Green), Times.Once());

        Assert.IsFalse(original.IsEquipped());
        Assert.IsTrue(replacement.IsEquipped());
    }
}