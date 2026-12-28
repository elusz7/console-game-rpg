using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.LoggingTests;

[TestClass]
public class EquipmentHelperLoggingTests
{
    private readonly Mock<IInputManager> _input = new();
    private readonly Mock<IOutputManager> _output = new();
    private readonly Mock<ILogger<EquipmentHelper>> _logger = new();
    private EquipmentHelper _helper = null!;
    private Player _player = null!;

    [TestInitialize]
    public void Setup()
    {
        _input.Setup(x => x.ReadBoundedInt(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .Throws(new AssertFailedException("Unexpected legacy menu prompt."));

        _input.Setup(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>()))
            .Throws(new AssertFailedException("Unexpected legacy confirmation prompt."));

        _input.Setup(x => x.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()))
            .Throws(new AssertFailedException("Unexpected equipment menu prompt."));

        _input.Setup(x => x.ConfirmAction(It.IsAny<string>()))
            .Throws(new AssertFailedException("Unexpected rune replacement confirmation."));

        _helper = new EquipmentHelper(_input.Object, _output.Object, _logger.Object);

        _player = new Player
        {
            Name = "Hero",
            Archetype = CreateArchetype("Martial Tester", ArchetypeType.Martial)
        };

        _player.Initialize();
        _player.Inventory.Capacity = 1000m;
    }

    private void Confirm(bool confirmed)
    {
        _input.Setup(x => x.ConfirmAction(It.IsAny<string>()))
            .Returns(confirmed);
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

    private (Weapon Item, InventoryRune Old, InventoryRune New) Replacement(bool confirmed = true)
    {
        var item = Sword();
        var oldRune = GiveRune();
        var newRune = GiveRune(102, "Frost");

        _player.EquipRune(item, oldRune);

        SelectItem(item);
        SelectRune(newRune);
        Confirm(confirmed);

        return (item, oldRune, newRune);
    }

    private sealed record Entry(LogLevel Level, Dictionary<string, object?> State, Exception? Exception);

    private List<Entry> Logs() => _logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => new Entry((LogLevel)i.Arguments[0], ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value), (Exception?)i.Arguments[3])).ToList();

    private List<Entry> Find(string template) => Logs().Where(e => Equals(e.State["{OriginalFormat}"], template)).ToList();

    private Entry Check(string template, LogLevel level, params (string Key, object? Value)[] properties)
    {
        var entries = Find(template);
        Assert.AreEqual(1, entries.Count, template);
        var entry = entries.Single();
        Assert.AreEqual(level, entry.Level);
        foreach (var (key, value) in properties)
        {
            Assert.IsTrue(entry.State.ContainsKey(key), key);
            Assert.AreEqual(value, entry.State[key], key);
        }
        return entry;
    }

    private void Absent(string template) => Assert.AreEqual(0, Find(template).Count, template);

    private void CheckOrder(params string[] templates) =>
        CollectionAssert.AreEqual(templates, Logs().Select(e => (string)e.State["{OriginalFormat}"]!).ToArray());

    private Weapon Sword(string name = "Sword", int id = 11, int durability = 10, DamageType damage = DamageType.Martial)
    {
        var item = new Weapon { Id = id, Name = name, RequiredLevel = 1, Durability = durability, AttackPower = 10, DamageType = damage };
        _player.Inventory.AddItem(item);
        return item;
    }

    private Armor Helmet(string name = "Helmet", int id = 21, ArmorType slot = ArmorType.Head)
    {
        var item = new Armor { Id = id, Name = name, RequiredLevel = 1, Durability = 10, DefensePower = 5, Resistance = 3, ArmorType = slot };
        _player.Inventory.AddItem(item);
        return item;
    }

    private InventoryRune GiveRune(int id = 101, string name = "Flame", bool armor = false, int quantity = 1, int tier = 1, RarityLevel rarity = RarityLevel.Common, ElementType element = ElementType.Fire)
    {
        Rune rune = armor ? new ArmorRune() : new WeaponRune { Duration = 3 };
        rune.Id = id;
        rune.Name = name;
        rune.Power = 2;
        rune.Element = element;
        rune.Rarity = rarity;
        rune.RuneType = armor ? "ArmorRune" : "WeaponRune";
        for (var copy = 0; copy < quantity; copy++)
            _player.Inventory.AddRune(rune, tier);
        return _player.Inventory.Runes.Single(r => r.RuneId == id && r.Tier == tier);
    }

    private void SelectItem(Item? item) => _input.Setup(x => x.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>())).Returns(item);
    private void SelectRune(InventoryRune? rune) => _input.Setup(x => x.Selector(It.IsAny<List<InventoryRune>>(), It.IsAny<Func<InventoryRune, string>>(), It.IsAny<string>(), It.IsAny<Func<InventoryRune, ConsoleColor>>())).Returns(rune);

    private const string Open = "Player {PlayerName} opened equipment management. Equipped items: {EquippedItemCount}";
    private const string Exit = "Player {PlayerName} exited equipment management. Equipped items: {EquippedItemCount}";
    private const string MenuLog = "Player {PlayerName} selected equipment management option {MenuOption}";
    private const string Eval = "Evaluated items available for equipping for player {PlayerName}. Weapons only: {WeaponsOnly}, Available items: {AvailableItemCount}";
    private const string Empty = "No items available for equipping for player {PlayerName}. Weapons only: {WeaponsOnly}";
    private const string Cancel = "Player {PlayerName} cancelled equipment selection.";
    private const string Selected = "Player {PlayerName} selected item {ItemName} for equipping. Item ID: {ItemId}, Required level: {RequiredLevel}, Durability: {Durability}";
    private const string Equipped = "Player {PlayerName} equipped item {ItemName}. Item ID: {ItemId}, Durability: {Durability}, Equipped items: {EquippedItemCount}";
    private const string Replaced = "Player {PlayerName} replaced equipped item {PreviousItemName} with {NewItemName}. Previous item ID: {PreviousItemId}, New item ID: {NewItemId}";
    private const string EquipFail = "Failed to equip item {ItemName} for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}";
    private const string UnequipEmpty = "Player {PlayerName} has no equipment available to unequip.";
    private const string UnequipEval = "Evaluated items available for unequipping for player {PlayerName}. Available items: {AvailableItemCount}";
    private const string UnequipCancel = "Player {PlayerName} cancelled item unequip selection.";
    private const string Unequipped = "Player {PlayerName} unequipped item {ItemName}. Item ID: {ItemId}, Remaining equipped items: {EquippedItemCount}";
    private const string RuneEval = "Evaluated equipment available for rune application for player {PlayerName}. Available items: {AvailableItemCount}";
    private const string RuneEmpty = "No equipment available for rune application for player {PlayerName}.";
    private const string RuneItemCancel = "Player {PlayerName} cancelled equipment selection for rune application.";
    private const string Compatible = "Evaluated compatible runes for player {PlayerName} and item {ItemName}. Compatible runes: {CompatibleRuneCount}";
    private const string NoRunes = "No compatible runes available for item {ItemName} for player {PlayerName}.";
    private const string RuneCancel = "Player {PlayerName} cancelled rune selection for item {ItemName}.";
    private const string RuneSelected = "Player {PlayerName} selected rune {RuneName} for item {ItemName}. Rune ID: {RuneId}, Tier: {RuneTier}, Rarity: {RuneRarity}, Element: {RuneElement}";
    private const string Confirmation = "Player {PlayerName} responded to rune replacement confirmation for item {ItemName}. Previous rune: {PreviousRuneName}, New rune: {NewRuneName}, Confirmed: {IsConfirmed}";
    private const string RuneSuccess = "Player {PlayerName} equipped rune {RuneName} on item {ItemName}. Rune ID: {RuneId}, Tier: {RuneTier}, Available copies before: {CopiesBefore}, Available copies after: {CopiesAfter}";
    private const string RuneReplace = "Player {PlayerName} replaced rune {PreviousRuneName} with {NewRuneName} on item {ItemName}. Previous rune ID: {PreviousRuneId}, Previous tier: {PreviousRuneTier}, New rune ID: {NewRuneId}, New tier: {NewRuneTier}";
    private const string RuneFail = "Failed to equip rune {RuneName} on item {ItemName} for player {PlayerName}. Exception type: {ExceptionType}, Reason: {Reason}";
    private const string RuneMissing = "Rune equipment failed because of an invalid rune relationship for player {PlayerName}. Rune: {RuneName}, Item: {ItemName}";
    private const string NoUnequippedRunes = "No unequipped runes available for player {PlayerName}.";
    private const string NoCompatibleEquipment = "No equipment compatible with available runes for player {PlayerName}.";
    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        Assert.AreEqual("inputManager", Assert.ThrowsException<ArgumentNullException>(() => new EquipmentHelper(null!, _output.Object, _logger.Object)).ParamName);
    }

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        Assert.AreEqual("outputManager", Assert.ThrowsException<ArgumentNullException>(() => new EquipmentHelper(_input.Object, null!, _logger.Object)).ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        Assert.AreEqual("logger", Assert.ThrowsException<ArgumentNullException>(() => new EquipmentHelper(_input.Object, _output.Object, null!)).ParamName);
    }

    [TestMethod]
    public void ManageEquipment_NullPlayer_DoesNotLogManagement()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _helper.ManageEquipment(null!));
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void EquipItem_NullPlayer_DoesNotLogEvaluation()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _helper.EquipItem(null!));
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void EquipRune_NullPlayer_DoesNotLogEvaluation()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _helper.EquipRune(null!));
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void ManageEquipment_Opened_LogsManagementStart()
    {
        Menu(0);
        _helper.ManageEquipment(_player);
        Check(Open, LogLevel.Debug, ("PlayerName", "Hero"), ("EquippedItemCount", 0));
    }

    [TestMethod]
    public void ManageEquipment_Exited_LogsManagementCompletion()
    {
        // Arrange
        Menu(0);

        // Act
        _helper.ManageEquipment(_player);

        // Assert
        Check(Exit, LogLevel.Debug,
            ("PlayerName", "Hero"),
            ("EquippedItemCount", 0));

        CheckOrder(Open, MenuLog, Exit);

        _input.Verify(x => x.ReadMenuChoice(3, true), Times.Once());
    }

    [TestMethod]
    public void ManageEquipment_MenuOptionSelected_LogsSelection()
    {
        // Arrange
        Menu(0);

        // Act
        _helper.ManageEquipment(_player);

        // Assert
        Check(MenuLog, LogLevel.Trace,
            ("PlayerName", "Hero"),
            ("MenuOption", 0));

        CheckOrder(Open, MenuLog, Exit);
    }

    [TestMethod]
    public void ManageEquipment_MultipleOptions_LogsEachSelection()
    {
        Menu(1, 2, 3, 0);
        _helper.ManageEquipment(_player);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 0 }, Find(MenuLog).Select(e => (int)e.State["MenuOption"]!).ToArray());
        Assert.IsTrue(Find(MenuLog).All(e => e.Level == LogLevel.Trace));
    }

    [TestMethod]
    public void EquipItem_AvailableItems_LogsEvaluation()
    {
        Sword();
        Helmet();
        Assert.IsFalse(_helper.EquipItem(_player));
        Check(Eval, LogLevel.Trace, ("PlayerName", "Hero"), ("WeaponsOnly", false), ("AvailableItemCount", 2));
    }

    [TestMethod]
    public void EquipItem_WeaponsOnly_LogsFilteredCount()
    {
        Sword();
        Helmet();
        Assert.IsFalse(_helper.EquipItem(_player, true));
        Check(Eval, LogLevel.Trace, ("PlayerName", "Hero"), ("WeaponsOnly", true), ("AvailableItemCount", 1));
    }

    [TestMethod]
    public void EquipItem_BrokenItemsExcluded_LogsAvailableCount()
    {
        Sword(durability: 0);
        Helmet();
        Assert.IsFalse(_helper.EquipItem(_player));
        Check(Eval, LogLevel.Trace, ("PlayerName", "Hero"), ("WeaponsOnly", false), ("AvailableItemCount", 1));
    }

    [TestMethod]
    public void EquipItem_AlreadyEquippedItemsExcluded_LogsAvailableCount()
    {
        _player.Equip(Sword());
        Helmet();
        Assert.IsFalse(_helper.EquipItem(_player));
        Check(Eval, LogLevel.Trace, ("PlayerName", "Hero"), ("WeaponsOnly", false), ("AvailableItemCount", 1));
    }

    [TestMethod]
    public void EquipItem_NoAvailableItems_LogsUnavailableEquipment()
    {
        Assert.IsFalse(_helper.EquipItem(_player));
        Check(Empty, LogLevel.Debug, ("PlayerName", "Hero"), ("WeaponsOnly", false));
        Absent(Equipped);
    }

    [TestMethod]
    public void EquipItem_SelectionCancelled_LogsCancellation()
    {
        Sword();
        SelectItem(null);
        Assert.IsFalse(_helper.EquipItem(_player));
        Check(Cancel, LogLevel.Trace, ("PlayerName", "Hero"));
        Absent(Equipped);
    }

    [TestMethod]
    public void EquipItem_ItemSelected_LogsItemDetails()
    {
        var item = Sword();
        SelectItem(item);
        Assert.IsTrue(_helper.EquipItem(_player));
        Assert.IsTrue(item.IsEquipped());
        Check(Selected, LogLevel.Trace, ("PlayerName", "Hero"), ("ItemName", item.Name), ("ItemId", item.Id), ("RequiredLevel", item.RequiredLevel), ("Durability", item.Durability));
    }

    [TestMethod]
    public void EquipItem_Success_LogsEquippedItem()
    {
        var item = Sword();
        SelectItem(item);
        Assert.IsTrue(_helper.EquipItem(_player));
        Assert.IsTrue(item.IsEquipped());
        Check(Equipped, LogLevel.Debug, ("PlayerName", "Hero"), ("ItemName", item.Name), ("ItemId", item.Id), ("Durability", item.Durability), ("EquippedItemCount", 1));
    }

    [TestMethod]
    public void EquipItem_ReplacesWeapon_LogsReplacement()
    {
        var oldItem = Sword("Old", 31);
        var newItem = Sword("New", 32);
        _player.Equip(oldItem);
        SelectItem(newItem);
        Assert.IsTrue(_helper.EquipItem(_player));
        Assert.IsFalse(oldItem.IsEquipped());
        Assert.IsTrue(newItem.IsEquipped());
        Check(Replaced, LogLevel.Debug, ("PlayerName", "Hero"), ("PreviousItemName", oldItem.Name), ("NewItemName", newItem.Name), ("PreviousItemId", oldItem.Id), ("NewItemId", newItem.Id));
    }

    [TestMethod]
    public void EquipItem_ReplacesArmor_LogsReplacement()
    {
        var oldItem = Helmet("Old", 31);
        var newItem = Helmet("New", 32);
        _player.Equip(oldItem);
        SelectItem(newItem);
        Assert.IsTrue(_helper.EquipItem(_player));
        Assert.IsFalse(oldItem.IsEquipped());
        Assert.IsTrue(newItem.IsEquipped());
        Check(Replaced, LogLevel.Debug, ("PlayerName", "Hero"), ("PreviousItemName", oldItem.Name), ("NewItemName", newItem.Name), ("PreviousItemId", oldItem.Id), ("NewItemId", newItem.Id));
    }

    [TestMethod]
    public void EquipItem_EquipmentException_LogsCaughtException()
    {
        var oldItem = Sword();
        _player.Equip(oldItem);
        var item = Sword("Magic", 12, damage: DamageType.Magical);
        SelectItem(item);
        Assert.IsFalse(_helper.EquipItem(_player));
        Assert.IsTrue(oldItem.IsEquipped());
        Assert.IsFalse(item.IsEquipped());
        var entry = Check(EquipFail, LogLevel.Debug, ("PlayerName", "Hero"), ("ItemName", item.Name), ("ItemId", item.Id));
        Assert.IsInstanceOfType(entry.Exception, typeof(EquipmentException));
        Assert.AreEqual(entry.Exception.Message, entry.State["Reason"]);
        Absent(Equipped);
    }

    [TestMethod]
    public void ManageEquipment_NoEquippedItems_LogsUnavailableEquipment()
    {
        Menu(2, 0);
        _helper.ManageEquipment(_player);
        Check(UnequipEmpty, LogLevel.Debug, ("PlayerName", "Hero"));
    }

    [TestMethod]
    public void ManageEquipment_UnequipSelected_LogsAvailableItems()
    {
        var item = Sword();
        _player.Equip(item);
        SelectItem(null);
        Menu(2, 0);
        _helper.ManageEquipment(_player);
        Check(UnequipEval, LogLevel.Trace, ("PlayerName", "Hero"), ("AvailableItemCount", 1));
        Assert.IsTrue(item.IsEquipped());
    }

    [TestMethod]
    public void ManageEquipment_UnequipCancelled_LogsCancellation()
    {
        var item = Sword();
        _player.Equip(item);
        SelectItem(null);
        Menu(2, 0);
        _helper.ManageEquipment(_player);
        Check(UnequipCancel, LogLevel.Trace, ("PlayerName", "Hero"));
        Assert.IsTrue(item.IsEquipped());
    }

    [TestMethod]
    public void ManageEquipment_UnequipSuccess_LogsUnequippedItem()
    {
        var item = Sword();
        _player.Equip(item);
        SelectItem(item);
        Menu(2, 0);
        _helper.ManageEquipment(_player);
        Check(Unequipped, LogLevel.Debug, ("PlayerName", "Hero"), ("ItemName", item.Name), ("ItemId", item.Id), ("EquippedItemCount", 0));
        Assert.IsFalse(item.IsEquipped());
    }

    [TestMethod]
    public void EquipRune_AvailableEquipment_LogsEvaluation()
    {
        // Arrange
        Sword();
        Helmet();

        GiveRune();
        GiveRune(102, "Ward", armor: true);

        // Act
        _helper.EquipRune(_player);

        // Assert
        Check(RuneEval, LogLevel.Trace,
            ("PlayerName", "Hero"),
            ("AvailableItemCount", 2));
    }

    [TestMethod]
    public void EquipRune_NoEquipment_LogsUnavailableEquipment()
    {
        _helper.EquipRune(_player);
        Check(RuneEmpty, LogLevel.Debug, ("PlayerName", "Hero"));
    }

    [TestMethod]
    public void EquipRune_EquipmentSelectionCancelled_LogsCancellation()
    {
        // Arrange
        Sword();
        GiveRune();

        SelectItem(null);

        // Act
        _helper.EquipRune(_player);

        // Assert
        Check(RuneItemCancel, LogLevel.Trace,
            ("PlayerName", "Hero"));

        Absent(RuneSelected);
        Absent(RuneSuccess);

        _input.Verify(x => x.SelectItem(
            "Select an item to equip a rune on",
            It.IsAny<List<Item>>(),
            null), Times.Once());
    }

    [TestMethod]
    public void EquipRune_WeaponSelected_LogsCompatibleWeaponRuneCount()
    {
        var item = Sword();
        GiveRune();
        GiveRune(102, "Ward", armor: true);
        SelectItem(item);
        _helper.EquipRune(_player);
        Check(Compatible, LogLevel.Trace, ("PlayerName", "Hero"), ("ItemName", item.Name), ("CompatibleRuneCount", 1));
    }

    [TestMethod]
    public void EquipRune_ArmorSelected_LogsCompatibleArmorRuneCount()
    {
        var item = Helmet();
        GiveRune();
        GiveRune(102, "Ward", armor: true);
        SelectItem(item);
        _helper.EquipRune(_player);
        Check(Compatible, LogLevel.Trace, ("PlayerName", "Hero"), ("ItemName", item.Name), ("CompatibleRuneCount", 1));
    }

    [TestMethod]
    public void EquipRune_NoUnequippedCopies_LogsUnavailableRunes()
    {
        // Arrange
        var first = Sword();
        var second = Sword("Other", 12);

        var rune = GiveRune();

        _player.EquipRune(first, rune);

        var originalAttachment = first.EquippedRune;

        // Act
        _helper.EquipRune(_player);

        // Assert
        Check(RuneEval, LogLevel.Trace,
            ("PlayerName", "Hero"),
            ("AvailableItemCount", 0));

        Check("No unequipped runes available for player {PlayerName}.",
            LogLevel.Debug,
            ("PlayerName", "Hero"));

        Absent(Compatible);
        Absent(RuneSelected);
        Absent(RuneSuccess);

        _input.Verify(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>()), Times.Never());

        Assert.AreEqual(0, rune.GetNumberOfUnequippedCopies());
        Assert.AreSame(originalAttachment, first.EquippedRune);
        Assert.IsNull(second.EquippedRune);
    }

    [TestMethod]
    public void EquipRune_NoCompatibleRunes_LogsUnavailableRunes()
    {
        // Arrange
        var item = Sword();

        GiveRune(102, "Ward", armor: true);

        // Act
        _helper.EquipRune(_player);

        // Assert
        Check(RuneEval, LogLevel.Trace,
            ("PlayerName", "Hero"),
            ("AvailableItemCount", 0));

        Check("No equipment compatible with available runes for player {PlayerName}.",
            LogLevel.Debug,
            ("PlayerName", "Hero"));

        Absent(Compatible);
        Absent(RuneSelected);
        Absent(RuneSuccess);

        Assert.IsNull(item.EquippedRune);

        _input.Verify(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>()), Times.Never());
    }

    [TestMethod]
    public void EquipRune_RuneSelectionCancelled_LogsCancellation()
    {
        var item = Sword();
        GiveRune();
        SelectItem(item);
        SelectRune(null);
        _helper.EquipRune(_player);
        Check(RuneCancel, LogLevel.Trace, ("PlayerName", "Hero"), ("ItemName", item.Name));
    }

    [TestMethod]
    public void EquipRune_RuneSelected_LogsRuneDetails()
    {
        var item = Sword();
        var rune = GiveRune();
        SelectItem(item);
        SelectRune(rune);
        _helper.EquipRune(_player);
        Assert.AreSame(rune, item.EquippedRune!.InventoryRune);
        Check(RuneSelected, LogLevel.Trace, ("PlayerName", "Hero"), ("RuneName", rune.Rune.Name), ("ItemName", item.Name), ("RuneId", rune.RuneId), ("RuneTier", rune.Tier), ("RuneRarity", rune.Rune.Rarity), ("RuneElement", rune.Rune.Element));
    }

    [TestMethod]
    public void EquipRune_ReplacementDeclined_LogsConfirmation()
    {
        // Arrange
        var (item, oldRune, newRune) = Replacement(false);

        // Act
        _helper.EquipRune(_player);

        // Assert
        Check(Confirmation, LogLevel.Trace,
            ("PlayerName", "Hero"),
            ("ItemName", item.Name),
            ("PreviousRuneName", oldRune.Rune.Name),
            ("NewRuneName", newRune.Rune.Name),
            ("IsConfirmed", false));

        Assert.AreSame(oldRune, item.EquippedRune!.InventoryRune);

        _input.Verify(x => x.ConfirmAction(
                $"replacing {oldRune.Rune.Name} with {newRune.Rune.Name} on {item.Name}"),
            Times.Once());

        Absent(RuneSuccess);
        Absent(RuneReplace);
        Absent(RuneFail);
        Absent(RuneMissing);

        CheckOrder(RuneEval, Compatible, RuneSelected, Confirmation);
    }

    [TestMethod]
    public void EquipRune_ReplacementAccepted_LogsConfirmation()
    {
        // Arrange
        var (item, oldRune, newRune) = Replacement();

        // Act
        _helper.EquipRune(_player);

        // Assert
        Check(Confirmation, LogLevel.Trace,
            ("PlayerName", "Hero"),
            ("ItemName", item.Name),
            ("PreviousRuneName", oldRune.Rune.Name),
            ("NewRuneName", newRune.Rune.Name),
            ("IsConfirmed", true));

        Assert.AreSame(newRune, item.EquippedRune!.InventoryRune);

        _input.Verify(x => x.ConfirmAction(
                $"replacing {oldRune.Rune.Name} with {newRune.Rune.Name} on {item.Name}"),
            Times.Once());

        CheckOrder(RuneEval, Compatible, RuneSelected, Confirmation, RuneSuccess, RuneReplace);
    }

    [TestMethod]
    public void EquipRune_Success_LogsAvailableCopyChanges()
    {
        var item = Sword();
        var rune = GiveRune();
        SelectItem(item);
        SelectRune(rune);
        _helper.EquipRune(_player);
        Assert.AreSame(rune, item.EquippedRune!.InventoryRune);
        Check(RuneSuccess, LogLevel.Debug, ("PlayerName", "Hero"), ("RuneName", rune.Rune.Name), ("ItemName", item.Name), ("RuneId", rune.RuneId), ("RuneTier", rune.Tier), ("CopiesBefore", 1), ("CopiesAfter", 0));
    }

    [TestMethod]
    public void EquipRune_ReplacementSuccess_LogsPreviousAndNewRune()
    {
        var (item, oldRune, newRune) = Replacement();
        _helper.EquipRune(_player);
        Check(RuneReplace, LogLevel.Debug, ("PlayerName", "Hero"), ("PreviousRuneName", oldRune.Rune.Name), ("NewRuneName", newRune.Rune.Name), ("ItemName", item.Name), ("PreviousRuneId", oldRune.RuneId), ("PreviousRuneTier", oldRune.Tier), ("NewRuneId", newRune.RuneId), ("NewRuneTier", newRune.Tier));
        Assert.AreEqual(0, oldRune.Quantity);
        Assert.AreSame(newRune, item.EquippedRune!.InventoryRune);
    }

    [TestMethod]
    public void EquipRune_ExpectedDomainException_LogsDebugException()
    {
        var item = Sword();
        var rune = GiveRune();
        SelectItem(item);
        _input.Setup(x => x.Selector(It.IsAny<List<InventoryRune>>(), It.IsAny<Func<InventoryRune, string>>(), It.IsAny<string>(), It.IsAny<Func<InventoryRune, ConsoleColor>>())).Returns(() => { _player.Inventory.Runes.Remove(rune); return rune; });
        _helper.EquipRune(_player);
        var entry = Check(RuneFail, LogLevel.Debug, ("PlayerName", "Hero"), ("RuneName", rune.Rune.Name), ("ItemName", item.Name), ("ExceptionType", nameof(InventoryException)));
        Assert.IsInstanceOfType(entry.Exception, typeof(InventoryException));
        Assert.AreEqual(entry.Exception.Message, entry.State["Reason"]);
    }

    [TestMethod]
    public void EquipRune_RuneNotFoundException_LogsWarning()
    {
        var (item, oldRune, newRune) = Replacement();
        oldRune.EquippedRunes.Clear(); // Deliberately simulate an inconsistent persisted relationship.
        _helper.EquipRune(_player);
        var entry = Check(RuneMissing, LogLevel.Warning, ("PlayerName", "Hero"), ("RuneName", newRune.Rune.Name), ("ItemName", item.Name));
        Assert.IsInstanceOfType(entry.Exception, typeof(RuneNotFoundException));
        CheckOrder(RuneEval, Compatible, RuneSelected, Confirmation, RuneMissing);
        Assert.AreSame(oldRune, item.EquippedRune!.InventoryRune);
        Assert.AreEqual(0, newRune.EquippedRunes.Count);
    }

    [TestMethod]
    public void EquipRune_FailedEquipment_DoesNotLogSuccess()
    {
        var item = Sword();
        var rune = GiveRune();
        SelectItem(item);
        _input.Setup(x => x.Selector(It.IsAny<List<InventoryRune>>(), It.IsAny<Func<InventoryRune, string>>(), It.IsAny<string>(), It.IsAny<Func<InventoryRune, ConsoleColor>>())).Returns(() => { _player.Inventory.Runes.Remove(rune); return rune; });
        _helper.EquipRune(_player);
        Absent(RuneSuccess);
        Assert.IsNull(item.EquippedRune);
    }

    [TestMethod]
    public void EquipItem_FailedEquipment_DoesNotLogReplacement()
    {
        var oldItem = Sword();
        _player.Equip(oldItem);
        var item = Sword("Magic", 12, damage: DamageType.Magical);
        SelectItem(item);
        Assert.IsFalse(_helper.EquipItem(_player));
        Assert.IsTrue(oldItem.IsEquipped());
        Assert.IsFalse(item.IsEquipped());
        Absent(Replaced);
    }

    [TestMethod]
    public void EquipRune_ReplacementDeclined_DoesNotLogReplacementSuccess()
    {
        var (item, oldRune, _) = Replacement(false);
        _helper.EquipRune(_player);
        Absent(RuneReplace);
        Absent(RuneSuccess);
        Assert.AreSame(oldRune, item.EquippedRune!.InventoryRune);
    }

    [TestMethod]
    public void EquipRune_ReplacementFailure_DoesNotLogReplacementSuccess()
    {
        var (item, oldRune, _) = Replacement();
        oldRune.EquippedRunes.Clear(); // Deliberately simulate an inconsistent persisted relationship.
        _helper.EquipRune(_player);
        Absent(RuneReplace);
        Absent(RuneSuccess);
        Assert.AreSame(oldRune, item.EquippedRune!.InventoryRune);
    }

    [TestMethod]
    public void ManageEquipment_Exception_DoesNotLogNormalExit()
    {
        // Arrange
        var error = new InvalidOperationException("Input failed");

        _input.Setup(x => x.ReadMenuChoice(3, true))
            .Throws(error);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => _helper.ManageEquipment(_player));

        // Assert
        Assert.AreSame(error, exception);

        Check(Open, LogLevel.Debug,
            ("PlayerName", "Hero"),
            ("EquippedItemCount", 0));

        Absent(MenuLog);
        Absent(Exit);

        CheckOrder(Open);
    }

    [TestMethod]
    public void EquipItem_Success_LogsEventsInExecutionOrder()
    {
        var item = Sword();
        SelectItem(item);
        Assert.IsTrue(_helper.EquipItem(_player));
        CheckOrder(Eval, Selected, Equipped);
    }

    [TestMethod]
    public void EquipItem_DifferentArmorSlot_LogsEquipmentWithoutReplacement()
    {
        var helmet = Helmet();
        var chest = Helmet("Chestplate", 22, ArmorType.Chest);
        _player.Equip(helmet);
        SelectItem(chest);

        Assert.IsTrue(_helper.EquipItem(_player));

        Check(Equipped, LogLevel.Debug, ("PlayerName", "Hero"), ("ItemId", chest.Id), ("ItemName", chest.Name), ("EquippedItemCount", 2));
        Assert.IsTrue(helmet.IsEquipped());
        Assert.IsTrue(chest.IsEquipped());
        CheckOrder(Eval, Selected, Equipped);
    }

    [TestMethod]
    public void EquipItem_RequiredLevelFailure_LogsFailureWithoutReplacement()
    {
        var original = Sword();
        var replacement = Sword("High Level Sword", 12);
        replacement.RequiredLevel = _player.Level + 1;
        _player.Equip(original);
        SelectItem(replacement);

        Assert.IsFalse(_helper.EquipItem(_player));

        Check(Selected, LogLevel.Trace, ("PlayerName", "Hero"), ("RequiredLevel", replacement.RequiredLevel));
        var entry = Check(EquipFail, LogLevel.Debug, ("PlayerName", "Hero"), ("ItemName", replacement.Name), ("ItemId", replacement.Id));
        Assert.IsInstanceOfType(entry.Exception, typeof(EquipmentException));
        Assert.AreEqual(entry.Exception.Message, entry.State["Reason"]);
        Assert.AreSame(original, _player.Equipment.Single());
        CheckOrder(Eval, Selected, EquipFail);
    }

    [TestMethod]
    public void EquipItem_NonfatalCurse_LogsSuccessfulEquipment()
    {
        var item = Sword();
        item.Curse();
        var healthBefore = _player.CurrentHealth;
        SelectItem(item);

        Assert.IsTrue(_helper.EquipItem(_player));

        Assert.IsTrue(item.IsEquipped());
        Assert.IsFalse(item.IsCursed());
        Assert.IsTrue(_player.CurrentHealth < healthBefore);
        Check(Equipped, LogLevel.Debug, ("PlayerName", "Hero"), ("ItemName", item.Name), ("ItemId", item.Id), ("EquippedItemCount", 1));
        CheckOrder(Eval, Selected, Equipped);
    }

    [TestMethod]
    public void EquipItem_FatalCurse_PropagatesWithoutLoggingNormalSuccess()
    {
        var original = Sword();
        var item = Sword("Cursed Sword", 12);
        _player.Equip(original);
        item.Curse();
        _player.CurrentHealth = 1;
        SelectItem(item);

        Assert.ThrowsException<PlayerDeathException>(() => _helper.EquipItem(_player));

        Assert.IsTrue(item.IsEquipped());
        Assert.IsFalse(original.IsEquipped());
        Assert.IsFalse(item.IsCursed());
        Check(Selected, LogLevel.Trace, ("PlayerName", "Hero"), ("ItemId", item.Id));
        CheckOrder(Eval, Selected);
    }

    [TestMethod]
    public void EquipItem_DisplayThrows_PreservesSuccessLogAndPropagatesException()
    {
        var item = Sword();
        SelectItem(item);
        var failure = new InvalidOperationException("Display failed");
        _output.Setup(x => x.Display()).Throws(failure);

        Assert.AreSame(failure, Assert.ThrowsException<InvalidOperationException>(() => _helper.EquipItem(_player)));

        Assert.IsTrue(item.IsEquipped());
        Assert.IsTrue(_player.ActionItems.Count > 0);
        Check(Equipped, LogLevel.Debug, ("PlayerName", "Hero"), ("ItemId", item.Id), ("EquippedItemCount", 1));
        CheckOrder(Eval, Selected, Equipped);
    }

    [TestMethod]
    public void ManageEquipment_UnequipsRunedItem_LogsCountsInOrder()
    {
        var sword = Sword();
        var helmet = Helmet();
        _player.Equip(sword);
        _player.Equip(helmet);
        var rune = GiveRune();
        _player.EquipRune(sword, rune);
        var attachment = sword.EquippedRune;
        SelectItem(sword);
        Menu(2, 0);

        _helper.ManageEquipment(_player);

        Check(Open, LogLevel.Debug, ("PlayerName", "Hero"), ("EquippedItemCount", 2));
        Check(UnequipEval, LogLevel.Trace, ("PlayerName", "Hero"), ("AvailableItemCount", 2));
        Check(Unequipped, LogLevel.Debug, ("PlayerName", "Hero"), ("ItemName", sword.Name), ("ItemId", sword.Id), ("EquippedItemCount", 1));
        Check(Exit, LogLevel.Debug, ("PlayerName", "Hero"), ("EquippedItemCount", 1));
        CollectionAssert.AreEqual(new[] { 2, 0 }, Find(MenuLog).Select(e => (int)e.State["MenuOption"]!).ToArray());
        Assert.AreSame(attachment, sword.EquippedRune);
        Assert.AreSame(attachment, rune.EquippedRunes.Single());
        Assert.AreEqual(1, rune.Quantity);
        CheckOrder(Open, MenuLog, UnequipEval, Unequipped, MenuLog, Exit);
    }

    [TestMethod]
    public void EquipRune_ArmorRuneWithMultipleCopies_LogsTierRarityAndAvailableCopies()
    {
        var item = Helmet();
        var rune = GiveRune(103, "Frost Ward", armor: true, quantity: 3, tier: 2, rarity: RarityLevel.Rare, element: ElementType.Ice);
        SelectItem(item);
        SelectRune(rune);

        _helper.EquipRune(_player);

        Check(RuneSelected, LogLevel.Trace, ("PlayerName", "Hero"), ("ItemName", item.Name), ("RuneName", rune.Rune.Name), ("RuneId", rune.RuneId), ("RuneTier", 2), ("RuneRarity", RarityLevel.Rare), ("RuneElement", ElementType.Ice));
        Check(RuneSuccess, LogLevel.Debug, ("PlayerName", "Hero"), ("ItemName", item.Name), ("RuneId", rune.RuneId), ("RuneTier", 2), ("CopiesBefore", 3), ("CopiesAfter", 2));
        Assert.AreSame(rune, item.EquippedRune!.InventoryRune);
        Assert.AreEqual(3, rune.Quantity);
        CheckOrder(RuneEval, Compatible, RuneSelected, RuneSuccess);
    }

    [TestMethod]
    public void EquipRune_SameStackReplacement_LogsActualCopyChangeAndReplacement()
    {
        var item = Sword();
        var rune = GiveRune(quantity: 3, tier: 2);
        _player.EquipRune(item, rune);
        SelectItem(item);
        SelectRune(rune);
        Confirm(true);

        _helper.EquipRune(_player);

        Check(Confirmation, LogLevel.Trace, ("PlayerName", "Hero"), ("PreviousRuneName", rune.Rune.Name), ("NewRuneName", rune.Rune.Name), ("IsConfirmed", true));
        Check(RuneSuccess, LogLevel.Debug, ("PlayerName", "Hero"), ("RuneId", rune.RuneId), ("RuneTier", 2), ("CopiesBefore", 2), ("CopiesAfter", 1));
        Check(RuneReplace, LogLevel.Debug, ("PlayerName", "Hero"), ("ItemName", item.Name), ("PreviousRuneId", rune.RuneId), ("NewRuneId", rune.RuneId), ("PreviousRuneTier", 2), ("NewRuneTier", 2));
        Assert.AreEqual(2, rune.Quantity);
        Assert.AreSame(item.EquippedRune, rune.EquippedRunes.Single());
        CheckOrder(RuneEval, Compatible, RuneSelected, Confirmation, RuneSuccess, RuneReplace);
    }

    [TestMethod]
    public void EquipRune_ReplacementOfDifferentTier_LogsBothTiers()
    {
        var item = Sword();
        var original = GiveRune(tier: 1);
        var replacement = GiveRune(quantity: 2, tier: 3);
        _player.EquipRune(item, original);
        SelectItem(item);
        SelectRune(replacement);
        Confirm(true);

        _helper.EquipRune(_player);

        Check(RuneSuccess, LogLevel.Debug, ("PlayerName", "Hero"), ("RuneId", replacement.RuneId), ("RuneTier", 3), ("CopiesBefore", 2), ("CopiesAfter", 1));
        Check(RuneReplace, LogLevel.Debug, ("PlayerName", "Hero"), ("PreviousRuneId", original.RuneId), ("PreviousRuneTier", 1), ("NewRuneId", replacement.RuneId), ("NewRuneTier", 3));
        Assert.AreEqual(0, original.Quantity);
        Assert.AreSame(replacement, item.EquippedRune!.InventoryRune);
        CheckOrder(RuneEval, Compatible, RuneSelected, Confirmation, RuneSuccess, RuneReplace);
    }
    
    [TestMethod]
    public void ManageEquipment_EquipCancelledThenRetried_LogsCancellationAndSuccessInOrder()
    {
        // Arrange
        var item = Sword();

        _input.SetupSequence(x => x.SelectItem(
                "Select an item to equip",
                It.IsAny<List<Item>>(),
                null))
            .Returns((Item?)null)
            .Returns(item)
            .Throws(new AssertFailedException("Unexpected additional item selection."));

        Menu(1, 1, 0);

        // Act
        _helper.ManageEquipment(_player);

        // Assert
        Assert.IsTrue(item.IsEquipped());
        Assert.AreSame(item, _player.Equipment.Single());

        Check(Open, LogLevel.Debug,
            ("PlayerName", "Hero"),
            ("EquippedItemCount", 0));

        Check(Cancel, LogLevel.Trace,
            ("PlayerName", "Hero"));

        Check(Equipped, LogLevel.Debug,
            ("PlayerName", "Hero"),
            ("ItemName", item.Name),
            ("ItemId", item.Id),
            ("EquippedItemCount", 1));

        Check(Exit, LogLevel.Debug,
            ("PlayerName", "Hero"),
            ("EquippedItemCount", 1));

        var evaluations = Find(Eval);

        Assert.AreEqual(2, evaluations.Count);

        foreach (var evaluation in evaluations)
        {
            Assert.AreEqual(LogLevel.Trace, evaluation.Level);
            Assert.AreEqual("Hero", evaluation.State["PlayerName"]);
            Assert.AreEqual(false, evaluation.State["WeaponsOnly"]);
            Assert.AreEqual(1, evaluation.State["AvailableItemCount"]);
        }

        CollectionAssert.AreEqual(
            new[] { 1, 1, 0 },
            Find(MenuLog).Select(e => (int)e.State["MenuOption"]!).ToArray());

        Absent(EquipFail);
        Absent(Replaced);

        CheckOrder(
            Open,
            MenuLog,
            Eval,
            Cancel,
            MenuLog,
            Eval,
            Selected,
            Equipped,
            MenuLog,
            Exit);

        _input.Verify(x => x.ReadMenuChoice(3, true), Times.Exactly(3));

        _output.Verify(x => x.Display(), Times.Once());
    }
    
    [TestMethod]
    public void EquipRune_InitialApplication_DoesNotLogConfirmationOrReplacement()
    {
        // Arrange
        var item = Sword();
        var rune = GiveRune(quantity: 2);

        SelectItem(item);
        SelectRune(rune);

        // Act
        _helper.EquipRune(_player);

        // Assert
        Assert.AreSame(rune, item.EquippedRune!.InventoryRune);

        Check(RuneSuccess, LogLevel.Debug,
            ("PlayerName", "Hero"),
            ("ItemName", item.Name),
            ("RuneName", rune.Rune.Name),
            ("RuneId", rune.RuneId),
            ("RuneTier", rune.Tier),
            ("CopiesBefore", 2),
            ("CopiesAfter", 1));

        Absent(Confirmation);
        Absent(RuneReplace);
        Absent(RuneFail);
        Absent(RuneMissing);

        _input.Verify(x => x.ConfirmAction(It.IsAny<string>()), Times.Never());

        CheckOrder(RuneEval, Compatible, RuneSelected, RuneSuccess);
    }
    
    [TestMethod]
    public void EquipRune_ConfirmationThrows_PropagatesWithoutLoggingOutcome()
    {
        // Arrange
        var (item, oldRune, newRune) = Replacement();

        var originalAttachment = item.EquippedRune;

        var error = new InvalidOperationException("Confirmation input failed.");

        _input.Setup(x => x.ConfirmAction(
                $"replacing {oldRune.Rune.Name} with {newRune.Rune.Name} on {item.Name}"))
            .Throws(error);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => _helper.EquipRune(_player));

        // Assert
        Assert.AreSame(error, exception);

        Assert.AreSame(originalAttachment, item.EquippedRune);
        Assert.AreSame(oldRune, item.EquippedRune!.InventoryRune);

        Assert.AreEqual(1, oldRune.Quantity);
        Assert.AreEqual(1, oldRune.EquippedRunes.Count);

        Assert.AreEqual(1, newRune.Quantity);
        Assert.AreEqual(0, newRune.EquippedRunes.Count);

        Absent(Confirmation);
        Absent(RuneSuccess);
        Absent(RuneReplace);
        Absent(RuneFail);
        Absent(RuneMissing);

        CheckOrder(RuneEval, Compatible, RuneSelected);
    }
    
    [TestMethod]
    public void EquipItem_DisplayThrowsEquipmentException_DoesNotLogEquipmentFailure()
    {
        // Arrange
        var item = Sword();

        SelectItem(item);

        var error = new EquipmentException("Equipment display failed.");

        _output.Setup(x => x.Display())
            .Throws(error);

        // Act
        var exception = Assert.ThrowsException<EquipmentException>(
            () => _helper.EquipItem(_player));

        // Assert
        Assert.AreSame(error, exception);

        Assert.IsTrue(item.IsEquipped());
        Assert.AreSame(item, _player.Equipment.Single());

        Assert.IsTrue(_player.ActionItems.Count > 0);

        Check(Equipped, LogLevel.Debug,
            ("PlayerName", "Hero"),
            ("ItemName", item.Name),
            ("ItemId", item.Id),
            ("EquippedItemCount", 1));

        Absent(EquipFail);
        Absent(Replaced);

        CheckOrder(Eval, Selected, Equipped);
    }
    
    [TestMethod]
    public void EquipRune_ReplacementOutputThrows_PreservesSuccessAndReplacementLogs()
    {
        // Arrange
        var (item, oldRune, newRune) = Replacement();

        var error = new RuneException("Rune display failed.");

        _output.Setup(x => x.WriteLine(
                $"\nSuccessfully equipped {newRune.Rune.Name} on {item.Name}!",
                ConsoleColor.Green))
            .Throws(error);

        // Act
        var exception = Assert.ThrowsException<RuneException>(
            () => _helper.EquipRune(_player));

        // Assert
        Assert.AreSame(error, exception);

        Assert.AreSame(newRune, item.EquippedRune!.InventoryRune);
        Assert.AreEqual(0, oldRune.Quantity);
        Assert.AreEqual(0, oldRune.EquippedRunes.Count);
        Assert.AreEqual(1, newRune.EquippedRunes.Count);

        Check(Confirmation, LogLevel.Trace,
            ("IsConfirmed", true));

        Check(RuneSuccess, LogLevel.Debug,
            ("PlayerName", "Hero"),
            ("RuneName", newRune.Rune.Name),
            ("ItemName", item.Name),
            ("CopiesBefore", 1),
            ("CopiesAfter", 0));

        Check(RuneReplace, LogLevel.Debug,
            ("PlayerName", "Hero"),
            ("PreviousRuneId", oldRune.RuneId),
            ("NewRuneId", newRune.RuneId));

        Absent(RuneFail);
        Absent(RuneMissing);

        CheckOrder(RuneEval, Compatible, RuneSelected, Confirmation, RuneSuccess, RuneReplace);
    }
}