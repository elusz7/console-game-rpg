using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.PlayableCharacters.PlayerTests;

[TestClass]
public class EquipRuneTests
{
    private static Player CreatePlayer()
    {
        var player = new Player();

        var inventory = new Inventory
        {
            Id = 1,
            Player = player
        };

        player.Inventory = inventory;

        return player;
    }

    private static Weapon CreateWeapon(Player player)
    {
        var weapon = new Weapon
        {
            Name = "Test Weapon",
            AttackPower = 10,
            Durability = 10,
            Inventory = player.Inventory
        };

        player.Inventory.Items.Add(weapon);

        return weapon;
    }

    private static Armor CreateArmor(Player player)
    {
        var armor = new Armor
        {
            Name = "Test Armor",
            DefensePower = 10,
            Resistance = 10,
            Durability = 10,
            Inventory = player.Inventory
        };

        player.Inventory.Items.Add(armor);

        return armor;
    }

    private static InventoryRune CreateInventoryRune(
        Player player,
        bool weaponRune = true,
        int quantity = 2)
    {
        Rune rune = weaponRune
            ? new WeaponRune
            {
                Name = "Test Weapon Rune",
                Element = ElementType.Fire,
                Power = 5,
                Rarity = RarityLevel.Rare
            }
            : new ArmorRune
            {
                Name = "Test Armor Rune",
                Element = ElementType.Ice,
                Power = 5,
                Rarity = RarityLevel.Rare
            };

        var inventoryRune = new InventoryRune
        {
            Inventory = player.Inventory,
            InventoryId = player.Inventory.Id,
            Rune = rune,
            Tier = 2,
            Quantity = quantity
        };

        player.Inventory.Runes.Add(inventoryRune);

        return inventoryRune;
    }

    [TestMethod]
    public void EquipRune_ValidWeaponRune_EquipsAndRegistersRune()
    {
        // Arrange
        var player = CreatePlayer();
        var weapon = CreateWeapon(player);
        var rune = CreateInventoryRune(player);

        // Act
        player.EquipRune(weapon, rune);

        // Assert
        Assert.IsNotNull(weapon.EquippedRune);
        Assert.AreSame(rune, weapon.EquippedRune.InventoryRune);
        Assert.AreSame(weapon, weapon.EquippedRune.Weapon);

        Assert.AreEqual(1, rune.EquippedRunes.Count);
        Assert.AreSame(
            weapon.EquippedRune,
            rune.EquippedRunes.Single());

        Assert.AreEqual(2, rune.Quantity);
        Assert.AreEqual(1, rune.GetNumberOfUnequippedCopies());
    }

    [TestMethod]
    public void EquipRune_ValidArmorRune_EquipsAndRegistersRune()
    {
        // Arrange
        var player = CreatePlayer();
        var armor = CreateArmor(player);
        var rune = CreateInventoryRune(
            player,
            weaponRune: false);

        // Act
        player.EquipRune(armor, rune);

        // Assert
        Assert.IsNotNull(armor.EquippedRune);
        Assert.AreSame(rune, armor.EquippedRune.InventoryRune);
        Assert.AreSame(armor, armor.EquippedRune.Armor);

        Assert.AreEqual(1, rune.EquippedRunes.Count);
        Assert.AreSame(
            armor.EquippedRune,
            rune.EquippedRunes.Single());

        Assert.AreEqual(2, rune.Quantity);
        Assert.AreEqual(1, rune.GetNumberOfUnequippedCopies());
    }

    [TestMethod]
    public void EquipRune_ReplaceExistingRune_DestroysOldRune()
    {
        // Arrange
        var player = CreatePlayer();
        var weapon = CreateWeapon(player);

        var oldRune = CreateInventoryRune(
            player,
            quantity: 1);

        var newRune = CreateInventoryRune(
            player,
            quantity: 2);

        player.EquipRune(weapon, oldRune);

        var originalEquippedRune = weapon.EquippedRune;

        // Act
        player.EquipRune(weapon, newRune);

        // Assert
        Assert.IsNotNull(weapon.EquippedRune);
        Assert.AreNotSame(
            originalEquippedRune,
            weapon.EquippedRune);

        Assert.AreSame(
            newRune,
            weapon.EquippedRune.InventoryRune);

        Assert.AreEqual(0, oldRune.Quantity);
        Assert.AreEqual(0, oldRune.EquippedRunes.Count);

        Assert.AreEqual(2, newRune.Quantity);
        Assert.AreEqual(1, newRune.EquippedRunes.Count);
        Assert.AreEqual(
            1,
            newRune.GetNumberOfUnequippedCopies());
    }

    [TestMethod]
    public void EquipRune_ReplaceSameRuneType_UpdatesQuantityCorrectly()
    {
        // Arrange
        var player = CreatePlayer();
        var weapon = CreateWeapon(player);

        var rune = CreateInventoryRune(
            player,
            quantity: 2);

        player.EquipRune(weapon, rune);

        var originalEquippedRune = weapon.EquippedRune;

        // Act
        player.EquipRune(weapon, rune);

        // Assert
        Assert.IsNotNull(weapon.EquippedRune);
        Assert.AreNotSame(
            originalEquippedRune,
            weapon.EquippedRune);

        Assert.AreEqual(1, rune.Quantity);
        Assert.AreEqual(1, rune.EquippedRunes.Count);
        Assert.AreEqual(
            0,
            rune.GetNumberOfUnequippedCopies());

        CollectionAssert.DoesNotContain(
            rune.EquippedRunes,
            originalEquippedRune);

        CollectionAssert.Contains(
            rune.EquippedRunes,
            weapon.EquippedRune);
    }

    [TestMethod]
    public void EquipRune_NoAvailableCopies_DoesNotModifyEquipment()
    {
        // Arrange
        var player = CreatePlayer();
        var firstWeapon = CreateWeapon(player);
        var secondWeapon = CreateWeapon(player);

        var rune = CreateInventoryRune(
            player,
            quantity: 1);

        player.EquipRune(firstWeapon, rune);

        // Act
        Assert.ThrowsException<InventoryException>(
            () => player.EquipRune(secondWeapon, rune));

        // Assert
        Assert.IsNull(secondWeapon.EquippedRune);
        Assert.IsNotNull(firstWeapon.EquippedRune);

        Assert.AreEqual(1, rune.Quantity);
        Assert.AreEqual(1, rune.EquippedRunes.Count);
        Assert.AreEqual(
            0,
            rune.GetNumberOfUnequippedCopies());
    }

    [TestMethod]
    public void EquipRune_IncompatibleRune_DoesNotModifyInventory()
    {
        // Arrange
        var player = CreatePlayer();
        var weapon = CreateWeapon(player);

        var armorRune = CreateInventoryRune(
            player,
            weaponRune: false);

        // Act
        Assert.ThrowsException<EquippedRuneException>(
            () => player.EquipRune(weapon, armorRune));

        // Assert
        Assert.IsNull(weapon.EquippedRune);
        Assert.AreEqual(2, armorRune.Quantity);
        Assert.AreEqual(0, armorRune.EquippedRunes.Count);
        Assert.AreEqual(
            2,
            armorRune.GetNumberOfUnequippedCopies());
    }

    [TestMethod]
    public void EquipRune_OldRuneNotRegistered_DoesNotModifyEquipment()
    {
        // Arrange
        var player = CreatePlayer();
        var weapon = CreateWeapon(player);

        var oldRune = CreateInventoryRune(player);
        var newRune = CreateInventoryRune(player);

        player.EquipRune(weapon, oldRune);

        var originalEquippedRune = weapon.EquippedRune;

        // Simulate inconsistent inventory data.
        oldRune.EquippedRunes.Clear();

        // Act
        Assert.ThrowsException<RuneNotFoundException>(
            () => player.EquipRune(weapon, newRune));

        // Assert
        Assert.AreSame(
            originalEquippedRune,
            weapon.EquippedRune);

        Assert.AreEqual(2, newRune.Quantity);
        Assert.AreEqual(0, newRune.EquippedRunes.Count);
        Assert.AreEqual(2, oldRune.Quantity);
    }

    [TestMethod]
    public void EquipRune_EquipmentNotOwned_ThrowsEquipmentException()
    {
        // Arrange
        var player = CreatePlayer();
        var weapon = new Weapon
        {
            Name = "Unowned Weapon"
        };

        var rune = CreateInventoryRune(player);

        // Act
        Assert.ThrowsException<EquipmentException>(
            () => player.EquipRune(weapon, rune));

        // Assert
        Assert.IsNull(weapon.EquippedRune);
        Assert.AreEqual(2, rune.Quantity);
        Assert.AreEqual(0, rune.EquippedRunes.Count);
    }

    [TestMethod]
    public void EquipRune_RuneNotOwned_ThrowsInventoryException()
    {
        // Arrange
        var player = CreatePlayer();
        var weapon = CreateWeapon(player);

        var unownedRune = new InventoryRune
        {
            Rune = new WeaponRune
            {
                Name = "Unowned Rune"
            },
            Quantity = 2,
            Tier = 1
        };

        // Act
        Assert.ThrowsException<InventoryException>(
            () => player.EquipRune(weapon, unownedRune));

        // Assert
        Assert.IsNull(weapon.EquippedRune);
        Assert.AreEqual(2, unownedRune.Quantity);
        Assert.AreEqual(0, unownedRune.EquippedRunes.Count);
    }

    [TestMethod]
    public void EquipRune_NullItem_ThrowsArgumentNullException()
    {
        // Arrange
        var player = CreatePlayer();
        var rune = CreateInventoryRune(player);

        // Act
        Assert.ThrowsException<ArgumentNullException>(
            () => player.EquipRune(null!, rune));

        // Assert
        Assert.AreEqual(2, rune.Quantity);
        Assert.AreEqual(0, rune.EquippedRunes.Count);
    }

    [TestMethod]
    public void EquipRune_NullRune_ThrowsArgumentNullException()
    {
        // Arrange
        var player = CreatePlayer();
        var weapon = CreateWeapon(player);

        // Act
        Assert.ThrowsException<ArgumentNullException>(
            () => player.EquipRune(weapon, null!));

        // Assert
        Assert.IsNull(weapon.EquippedRune);
    }

    [TestMethod]
    public void EquipRune_PreservesInventoryRuneIdentityAndTier()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon(player);
        var rune = CreateInventoryRune(player);
        rune.RuneId = 42;
        rune.Rune.Id = 42;

        player.EquipRune(weapon, rune);

        var equipped = weapon.EquippedRune!;
        Assert.AreEqual(player.Inventory.Id, equipped.InventoryId);
        Assert.AreEqual(rune.RuneId, equipped.RuneId);
        Assert.AreEqual(rune.Tier, equipped.Tier);
        Assert.AreSame(rune, equipped.InventoryRune);
        Assert.IsNull(equipped.Armor);
    }

    [TestMethod]
    public void EquipRune_TwoAvailableCopies_RegistersDifferentEquipmentRelationships()
    {
        var player = CreatePlayer();
        var first = CreateWeapon(player);
        var second = CreateWeapon(player);
        var rune = CreateInventoryRune(player);

        player.EquipRune(first, rune);
        player.EquipRune(second, rune);

        Assert.AreNotSame(first.EquippedRune, second.EquippedRune);
        Assert.AreSame(first, first.EquippedRune!.Weapon);
        Assert.AreSame(second, second.EquippedRune!.Weapon);
        CollectionAssert.AreEquivalent(new[] { first.EquippedRune, second.EquippedRune }, rune.EquippedRunes);
        Assert.AreEqual(2, rune.Quantity);
        Assert.AreEqual(0, rune.GetNumberOfUnequippedCopies());
    }

    [TestMethod]
    public void EquipRune_ReplacingArmorRune_PreservesOtherEquippedCopy()
    {
        var player = CreatePlayer();
        var first = CreateArmor(player);
        var second = CreateArmor(player);
        var oldRune = CreateInventoryRune(player, weaponRune: false);
        var newRune = CreateInventoryRune(player, weaponRune: false);
        player.EquipRune(first, oldRune);
        player.EquipRune(second, oldRune);
        var otherCopy = second.EquippedRune;

        player.EquipRune(first, newRune);

        Assert.AreSame(newRune, first.EquippedRune!.InventoryRune);
        Assert.AreSame(first, first.EquippedRune.Armor);
        Assert.AreSame(otherCopy, second.EquippedRune);
        Assert.AreSame(otherCopy, oldRune.EquippedRunes.Single());
        Assert.AreEqual(1, oldRune.Quantity);
        Assert.AreEqual(0, oldRune.GetNumberOfUnequippedCopies());
        Assert.AreEqual(2, newRune.Quantity);
        Assert.AreSame(first.EquippedRune, newRune.EquippedRunes.Single());
    }

    [TestMethod]
    public void EquipRune_IncompatibleReplacement_PreservesExistingArmorRune()
    {
        var player = CreatePlayer();
        var armor = CreateArmor(player);
        var existing = CreateInventoryRune(player, weaponRune: false);
        var incompatible = CreateInventoryRune(player);
        player.EquipRune(armor, existing);
        var original = armor.EquippedRune;

        Assert.ThrowsException<EquippedRuneException>(() => player.EquipRune(armor, incompatible));

        Assert.AreSame(original, armor.EquippedRune);
        Assert.AreSame(original, existing.EquippedRunes.Single());
        Assert.AreEqual(2, existing.Quantity);
        Assert.AreEqual(2, incompatible.Quantity);
        Assert.AreEqual(0, incompatible.EquippedRunes.Count);
    }

    [TestMethod]
    public void EquipRune_ReplacingWithSameRuneWithoutSpare_PreservesExistingRune()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon(player);
        var rune = CreateInventoryRune(player, quantity: 1);
        player.EquipRune(weapon, rune);
        var original = weapon.EquippedRune;

        Assert.ThrowsException<InventoryException>(() => player.EquipRune(weapon, rune));

        Assert.AreSame(original, weapon.EquippedRune);
        Assert.AreSame(original, rune.EquippedRunes.Single());
        Assert.AreEqual(1, rune.Quantity);
    }

    [TestMethod]
    public void EquipRune_ZeroQuantity_ThrowsWithoutChangingEquipment()
    {
        var player = CreatePlayer();
        var weapon = CreateWeapon(player);
        var rune = CreateInventoryRune(player, quantity: 0);

        Assert.ThrowsException<InventoryException>(() => player.EquipRune(weapon, rune));

        Assert.IsNull(weapon.EquippedRune);
        Assert.AreEqual(0, rune.Quantity);
        Assert.AreEqual(0, rune.EquippedRunes.Count);
    }
}
