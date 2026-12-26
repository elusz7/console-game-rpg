using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions;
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
        _input.Setup(x => x.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()))
            .Throws(new InvalidOperationException("Unexpected menu prompt."));
        _helper = new EquipmentHelper(_input.Object, _output.Object, _loggerMock.Object);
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

    private void Menu(params int[] options)
    {
        var queue = new Queue<int>(options);
        _input.Setup(x => x.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()))
            .Returns(() => queue.Dequeue());
    }

    private List<string> DisplayEquipment(Player player)
    {
        var start = _output.Invocations.Count;
        Menu(4);
        _helper.ManageEquipment(player);

        return _output.Invocations.Skip(start)
            .Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0 &&
                        i.Arguments[0] is string)
            .Select(i => (string)i.Arguments[0]).ToList();
    }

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
            Name = "Unruned Chest",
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
        Assert.IsTrue(messages.Any(message =>
                message.Contains(
                    $"Current Equipment [{player.Inventory.GetCarryingWeight()}/{player.Inventory.Capacity}]")),
            "The equipment display should include inventory weight and capacity.");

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
                message.Contains("Unruned Chest (Chest)") &&
                message.Contains("[Armor]") &&
                message.Contains("EQUIPPED") &&
                message.Contains("DUR: 10") &&
                message.Contains("DEF: 7") &&
                message.Contains("RES: 4") &&
                message.Contains("Rune: None")),
            "The equipped chest armor should display its statistics and indicate that no rune is equipped.");

        Assert.IsTrue(messages.Any(message =>
                message.Contains("Rune: [Ember Rune] - Weapon")),
            "The detailed weapon rune display should be preserved.");

        Assert.IsTrue(messages.Any(message =>
                message.Contains("Rarity: Rare | Element: Fire | Tier: 3 | Effective Power: 6")),
            "The weapon rune should display its effective power and attributes.");

        Assert.IsTrue(messages.Any(message =>
                message.Contains("Rune: [Frost Rune] - Armor")),
            "The detailed armor rune display should be preserved.");

        Assert.IsTrue(messages.Any(message =>
                message.Contains("Rarity: Common | Element: Ice | Tier: 2 | Effective Power: 4")),
            "The armor rune should display its effective power and attributes.");

        Assert.IsTrue(messages.Any(message =>
                message.Trim() == "Rune: None"),
            "The detailed display should indicate when no rune is equipped.");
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
        var optionsStart = messages.FindIndex(message => message.Contains("1. Equip an item"));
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
        var messages = DisplayEquipment(NewPlayer());

        Assert.IsTrue(messages.Any(message => message.Contains("No items currently equipped.")));
        Assert.IsTrue(messages.Any(message => message.Contains("Available Runes")));
        Assert.IsTrue(messages.Any(message => message.Contains("No unequipped runes available.")));
        Assert.IsTrue(messages.Any(message => message.Contains("4. Exit")));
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
        _output.Verify(
            x => x.WriteLine(It.Is<string>(m => m.Contains("No items available for equipping")), ConsoleColor.Red),
            Times.Once);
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
        _output.Verify(
            x => x.WriteLine(It.Is<string>(m => m.Contains("error occurred while equipping")), ConsoleColor.Red),
            Times.Once);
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
        Menu(2, 4);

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
        _input.Verify(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>()), Times.Never);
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
        _input.Verify(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>()), Times.Never);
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
        _input.Setup(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("Y");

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
        _input.Setup(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("y");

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
        _input.Setup(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("y");

        _helper.EquipRune(player);

        Assert.AreSame(attachment, sword.EquippedRune);
        Assert.AreEqual(1, original.Quantity);
        Assert.AreEqual(1, replacement.Quantity);
        Assert.AreEqual(0, replacement.EquippedRunes.Count);
        _output.Verify(x => x.WriteLine(It.Is<string>(m => m.Contains("issue equipping the rune")), ConsoleColor.Red),
            Times.Once);
        _output.Verify(x => x.WriteLine(It.IsAny<string>(), ConsoleColor.Green), Times.Never);
    }
}