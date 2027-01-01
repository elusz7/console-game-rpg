using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers.LoggingTests;

[TestClass]
public class CombatConsumableHelperLoggingTests
{
    private const string PlayerName = "Combat consumable test player";

    private const string Evaluation =
        "Evaluated available consumables for player {PlayerName}. Available consumables: {ConsumableCount}";

    private const string Unavailable = "No consumables available for player {PlayerName}.";
    private const string Cancelled = "Player {PlayerName} cancelled consumable selection.";

    private const string Selected =
        "Player {PlayerName} selected consumable {ConsumableName}. Consumable type: {ConsumableType}, Power: {ConsumablePower}, Remaining uses: {Durability}";

    private const string Success =
        "Player {PlayerName} successfully used consumable {ConsumableName}. Consumable type: {ConsumableType}, Power: {ConsumablePower}, Uses before: {UsesBefore}, Uses after: {UsesAfter}, Health before: {HealthBefore}, Health after: {HealthAfter}, Resource before: {ResourceBefore}, Resource after: {ResourceAfter}";

    private const string Failure =
        "Failed to use consumable {ConsumableName} for player {PlayerName}. Consumable type: {ConsumableType}, Reason: {Reason}";

    private const string Targets =
        "Evaluated durability consumable targets for player {PlayerName}. Consumable: {ConsumableName}, Available targets: {TargetCount}";

    private const string NoTargets =
        "No equipment available for durability consumable {ConsumableName} for player {PlayerName}.";

    private const string TargetCancelled =
        "Player {PlayerName} cancelled target selection for durability consumable {ConsumableName}.";

    private const string Restored =
        "Player {PlayerName} used durability consumable {ConsumableName} on item {ItemName}. Item ID: {ItemId}, Durability before: {DurabilityBefore}, Durability after: {DurabilityAfter}";

    private const string InvalidConsumableSelection =
        "Selected consumable {ItemName} is no longer available for player {PlayerName}. Item ID: {ItemId}";

    private const string InvalidRepairTarget =
        "Selected durability consumable target {ItemName} is no longer available for player {PlayerName}. Consumable: {ConsumableName}, Item ID: {ItemId}";

    private readonly Mock<IInputManager> _input = new();
    private readonly Mock<IOutputManager> _output = new();
    private readonly Mock<ILogger<CombatConsumableHelper>> _logger = new();
    private CombatConsumableHelper _helper = null!;

    [TestInitialize]
    public void Setup()
    {
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        _helper = new CombatConsumableHelper(_input.Object, _output.Object, _logger.Object);
    }

    private static Player NewPlayer()
    {
        var player = new Player
            { Name = PlayerName, Archetype = CreateArchetype("Martial Tester", ArchetypeType.Martial) };
        player.Initialize();
        player.Inventory.Capacity = 1000m;
        return player;
    }

    private static Consumable AddPotion(Player player, ConsumableType type = ConsumableType.Health, int power = 5,
        int durability = 2)
    {
        var potion = new Consumable
            { Name = "Test Potion", ConsumableType = type, Power = power, Durability = durability, RequiredLevel = 1 };
        player.Inventory.AddItem(potion);
        return potion;
    }

    private static Weapon AddWeapon(Player player, int durability = 10)
    {
        var weapon = new Weapon
        {
            Name = "Test Sword", RequiredLevel = 1, Durability = durability, AttackPower = 10,
            DamageType = DamageType.Martial
        };
        player.Inventory.AddItem(weapon);
        return weapon;
    }

    private void Select(params Item?[] items)
    {
        var queue = new Queue<Item?>(items);
        _input.Setup(x => x.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(queue.Dequeue);
    }

    private sealed record LogEntry(LogLevel Level, Dictionary<string, object?> Properties, Exception? Exception)
    {
        public string Template => (string)Properties["{OriginalFormat}"]!;
    }

    private List<LogEntry> Logs() => _logger.Invocations
        .Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => new LogEntry((LogLevel)i.Arguments[0],
            ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value),
            (Exception?)i.Arguments[3]))
        .ToList();

    private LogEntry AssertLog(LogLevel level, string template, params (string Key, object? Value)[] properties)
    {
        var matches = Logs().Where(l => l.Template == template).ToList();
        Assert.AreEqual(1, matches.Count, template);
        var log = matches[0];
        Assert.AreEqual(level, log.Level);
        Assert.AreEqual(PlayerName, log.Properties["PlayerName"]);
        foreach (var (key, value) in properties)
            Assert.AreEqual(value, log.Properties[key], key);
        return log;
    }

    private void AssertAbsent(string template) => Assert.IsFalse(Logs().Any(l => l.Template == template), template);

    private void AssertFailure<T>(Consumable potion) where T : Exception
    {
        var log = AssertLog(LogLevel.Debug, Failure, ("ConsumableName", potion.Name),
            ("ConsumableType", potion.ConsumableType));
        Assert.IsNotNull(log.Exception);
        Assert.IsInstanceOfType(log.Exception, typeof(T));
        Assert.AreEqual(log.Exception.Message, log.Properties["Reason"]);
        AssertAbsent(Success);
        AssertAbsent(Restored);
    }

    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatConsumableHelper(null!, _output.Object, _logger.Object));
        Assert.AreEqual("inputManager", ex.ParamName);
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatConsumableHelper(_input.Object, null!, _logger.Object));
        Assert.AreEqual("outputManager", ex.ParamName);
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatConsumableHelper(_input.Object, _output.Object, null!));
        Assert.AreEqual("logger", ex.ParamName);
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void UseConsumable_NullPlayer_DoesNotLogEvaluation()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => _helper.UseConsumable(null!));
        Assert.AreEqual("player", ex.ParamName);
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void UseConsumable_AvailableConsumables_LogsEvaluation()
    {
        var player = NewPlayer();
        AddPotion(player);
        AddPotion(player, ConsumableType.Resource);
        AddWeapon(player);
        Select((Item?)null);
        Assert.IsFalse(_helper.UseConsumable(player));
        AssertLog(LogLevel.Trace, Evaluation, ("ConsumableCount", 2));
    }

    [TestMethod]
    public void UseConsumable_NoConsumables_LogsUnavailableConsumables()
    {
        var player = NewPlayer();
        AddWeapon(player);
        Assert.IsFalse(_helper.UseConsumable(player));
        AssertLog(LogLevel.Trace, Evaluation, ("ConsumableCount", 0));
        AssertLog(LogLevel.Debug, Unavailable);
        AssertAbsent(Selected);
        AssertAbsent(Success);
        AssertAbsent(Failure);
        CollectionAssert.AreEqual(new[] { Evaluation, Unavailable }, Logs().Select(l => l.Template).ToArray());
        _input.Verify(x => x.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()), Times.Never);
    }

    [TestMethod]
    public void UseConsumable_SelectionCancelled_LogsCancellation()
    {
        var player = NewPlayer();
        var potion = AddPotion(player);
        Select((Item?)null);
        Assert.IsFalse(_helper.UseConsumable(player));
        AssertLog(LogLevel.Trace, Cancelled);
        AssertAbsent(Selected);
        AssertAbsent(Success);
        AssertAbsent(Failure);
        CollectionAssert.AreEqual(new[] { Evaluation, Cancelled }, Logs().Select(l => l.Template).ToArray());
        Assert.AreEqual(2, potion.Durability);
    }

    [TestMethod]
    public void UseConsumable_ConsumableSelected_LogsDetails()
    {
        var player = NewPlayer();
        var potion = AddPotion(player);
        Select(potion);
        Assert.IsTrue(_helper.UseConsumable(player));
        AssertLog(LogLevel.Trace, Selected, ("ConsumableName", potion.Name), ("ConsumableType", ConsumableType.Health),
            ("ConsumablePower", 5), ("Durability", 2));
    }

    [TestMethod]
    public void UseConsumable_HealthConsumable_LogsActualHealing()
    {
        var player = NewPlayer();
        player.CurrentHealth = player.MaxHealth - 2;
        var before = player.CurrentHealth;
        var resourceBefore = player.Archetype.CurrentResource;
        var potion = AddPotion(player, power: 5);
        Select(potion);
        Assert.IsTrue(_helper.UseConsumable(player));
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        AssertLog(LogLevel.Debug, Success, ("ConsumableName", potion.Name), ("ConsumableType", ConsumableType.Health),
            ("ConsumablePower", 5), ("UsesBefore", 2), ("UsesAfter", 1), ("HealthBefore", before),
            ("HealthAfter", player.MaxHealth), ("ResourceBefore", resourceBefore), ("ResourceAfter", resourceBefore));
    }

    [TestMethod]
    public void UseConsumable_ResourceConsumable_LogsActualRecovery()
    {
        var player = NewPlayer();
        player.Archetype.UseResource(2);
        var before = player.Archetype.CurrentResource;
        var healthBefore = player.CurrentHealth;
        var potion = AddPotion(player, ConsumableType.Resource, power: 5);
        Select(potion);
        Assert.IsTrue(_helper.UseConsumable(player));
        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        AssertLog(LogLevel.Debug, Success, ("ConsumableName", potion.Name), ("ConsumableType", ConsumableType.Resource),
            ("ConsumablePower", 5), ("UsesBefore", 2), ("UsesAfter", 1), ("HealthBefore", healthBefore),
            ("HealthAfter", healthBefore), ("ResourceBefore", before), ("ResourceAfter", player.Archetype.MaxResource));
    }

    [TestMethod]
    public void UseConsumable_Success_LogsRemainingUses()
    {
        var player = NewPlayer();
        player.CurrentHealth = player.MaxHealth - 10;
        var potion = AddPotion(player, durability: 1);
        Select(potion);
        Assert.IsTrue(_helper.UseConsumable(player));
        AssertLog(LogLevel.Debug, Success, ("UsesBefore", 1), ("UsesAfter", 0));
        Assert.AreEqual(0, potion.Durability);
        Assert.IsFalse(player.Inventory.Items.Contains(potion));
    }

    [TestMethod]
    public void UseConsumable_ItemDurabilityException_LogsCaughtException()
    {
        var player = NewPlayer();
        var potion = AddPotion(player, durability: 0);
        var before = potion.Durability;
        Select(potion);
        Assert.IsFalse(_helper.UseConsumable(player));
        AssertFailure<ItemDurabilityException>(potion);
        Assert.AreEqual(before, potion.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(potion));
    }

    [TestMethod]
    public void UseConsumable_InvalidTargetException_LogsCaughtException()
    {
        // Arrange
        var player = NewPlayer();
        var potion = AddPotion(player, ConsumableType.Health);

        // Simulate invalid runtime state after successful inventory addition.
        potion.ConsumableType = (ConsumableType)999;

        var before = potion.Durability;
        Select(potion);

        // Act
        var result = _helper.UseConsumable(player);

        // Assert
        Assert.IsFalse(result);
        AssertFailure<InvalidTargetException>(potion);
        Assert.AreEqual(before, potion.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(potion));
    }

    [TestMethod]
    public void UseConsumable_FailedUsage_DoesNotLogSuccess()
    {
        var player = NewPlayer();
        var potion = AddPotion(player, power: -1);
        Select(potion);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _helper.UseConsumable(player));
        AssertLog(LogLevel.Trace, Selected, ("ConsumablePower", -1));
        AssertAbsent(Success);
        AssertAbsent(Failure);
        Assert.AreEqual(2, potion.Durability);
    }

    [TestMethod]
    public void UseConsumable_DurabilityConsumable_LogsAvailableTargets()
    {
        var player = NewPlayer();
        var potion = AddPotion(player, ConsumableType.Durability);
        AddPotion(player);
        var sword = AddWeapon(player);
        player.Inventory.AddItem(new Armor
            { Name = "Test Armor", RequiredLevel = 1, Durability = 12, ArmorType = ArmorType.Chest });
        AddWeapon(player, 0);
        AddWeapon(player, Item.MAX_DURABILITY);
        Select(potion, sword);
        Assert.IsTrue(_helper.UseConsumable(player));
        AssertLog(LogLevel.Trace, Targets, ("ConsumableName", potion.Name), ("TargetCount", 2));
    }

    [TestMethod]
    public void UseConsumable_DurabilityConsumableNoTargets_LogsUnavailableTargets()
    {
        var player = NewPlayer();
        var potion = AddPotion(player, ConsumableType.Durability);
        AddWeapon(player, 0);
        AddWeapon(player, Item.MAX_DURABILITY);
        AddPotion(player, ConsumableType.Health);
        Select(potion);
        Assert.IsFalse(_helper.UseConsumable(player));
        AssertLog(LogLevel.Trace, Targets, ("ConsumableName", potion.Name), ("TargetCount", 0));
        AssertLog(LogLevel.Debug, NoTargets, ("ConsumableName", potion.Name));
        AssertAbsent(Success);
        AssertAbsent(Restored);
        AssertAbsent(Failure);
        CollectionAssert.AreEqual(new[] { Evaluation, Selected, Targets, NoTargets },
            Logs().Select(l => l.Template).ToArray());
        Assert.AreEqual(2, potion.Durability);
    }

    [TestMethod]
    public void UseConsumable_DurabilityTargetCancelled_LogsCancellation()
    {
        var player = NewPlayer();
        var potion = AddPotion(player, ConsumableType.Durability);
        var sword = AddWeapon(player);
        Select(potion, null);
        Assert.IsFalse(_helper.UseConsumable(player));
        AssertLog(LogLevel.Trace, TargetCancelled, ("ConsumableName", potion.Name));
        AssertAbsent(Restored);
        AssertAbsent(Success);
        AssertAbsent(Failure);
        CollectionAssert.AreEqual(new[] { Evaluation, Selected, Targets, TargetCancelled },
            Logs().Select(l => l.Template).ToArray());
        Assert.AreEqual(10, sword.Durability);
        Assert.AreEqual(2, potion.Durability);
    }

    [TestMethod]
    public void UseConsumable_DurabilityRestored_LogsDurabilityChanges()
    {
        var player = NewPlayer();
        var potion = AddPotion(player, ConsumableType.Durability);
        var sword = AddWeapon(player);
        Select(potion, sword);
        Assert.IsTrue(_helper.UseConsumable(player));
        Assert.AreEqual(15, sword.Durability);
        Assert.AreEqual(1, potion.Durability);
        AssertLog(LogLevel.Debug, Restored, ("ConsumableName", potion.Name), ("ItemName", sword.Name),
            ("ItemId", sword.Id), ("DurabilityBefore", 10), ("DurabilityAfter", 15));
    }

    [TestMethod]
    public void UseConsumable_DurabilityCapped_LogsActualRestoration()
    {
        var player = NewPlayer();
        var potion = AddPotion(player, ConsumableType.Durability);
        var sword = AddWeapon(player, Item.MAX_DURABILITY - 2);
        Select(potion, sword);
        Assert.IsTrue(_helper.UseConsumable(player));
        Assert.AreEqual(Item.MAX_DURABILITY, sword.Durability);
        Assert.AreEqual(1, potion.Durability);
        AssertLog(LogLevel.Debug, Restored, ("ConsumableName", potion.Name), ("ItemName", sword.Name),
            ("ItemId", sword.Id), ("DurabilityBefore", Item.MAX_DURABILITY - 2),
            ("DurabilityAfter", Item.MAX_DURABILITY));
    }

    [TestMethod]
    public void UseConsumable_DurabilityFailure_DoesNotLogRestoration()
    {
        var player = NewPlayer();
        var potion = AddPotion(player, ConsumableType.Durability, durability: 0);
        var sword = AddWeapon(player);
        Select(potion, sword);
        Assert.IsFalse(_helper.UseConsumable(player));
        AssertFailure<ItemDurabilityException>(potion);
        CollectionAssert.AreEqual(new[] { Evaluation, Selected, Targets, Failure },
            Logs().Select(l => l.Template).ToArray());
        Assert.AreEqual(10, sword.Durability);
        Assert.AreEqual(0, potion.Durability);
    }

    [TestMethod]
    public void UseConsumable_Success_LogsEventsInExecutionOrder()
    {
        var player = NewPlayer();
        var potion = AddPotion(player, ConsumableType.Durability);
        var sword = AddWeapon(player);
        Select(potion, sword);
        Assert.IsTrue(_helper.UseConsumable(player));
        CollectionAssert.AreEqual(new[] { Evaluation, Selected, Targets, Restored, Success },
            Logs().Select(l => l.Template).ToArray());
        _output.Verify(x => x.Display(), Times.Once);
    }

    [TestMethod]
    public void UseConsumable_HealthConsumableWithFrozenStatus_LogsReducedHealing()
    {
        var player = NewPlayer();
        player.CurrentHealth = player.MaxHealth - 10;
        var healthBefore = player.CurrentHealth;
        var frozen = new ActiveEffect(ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen), 3, 3, sourceCaster: Mock.Of<ITargetable>());
        player.ActiveEffectManager.Register(frozen);
        var potion = AddPotion(player, power: 5);
        Select(potion);

        Assert.IsTrue(_helper.UseConsumable(player));

        Assert.AreEqual(healthBefore + 2, player.CurrentHealth);
        AssertLog(LogLevel.Debug, Success, ("ConsumableName", potion.Name), ("ConsumableType", ConsumableType.Health),
            ("ConsumablePower", 5), ("HealthBefore", healthBefore), ("HealthAfter", healthBefore + 2),
            ("UsesBefore", 2), ("UsesAfter", 1));
        AssertAbsent(Failure);
    }

    [TestMethod]
    public void UseConsumable_HealthConsumableWithFullyPreventedHealing_LogsUnchangedHealth()
    {
        var player = NewPlayer();
        player.CurrentHealth = player.MaxHealth - 10;
        var healthBefore = player.CurrentHealth;
        var frozen = new ActiveEffect(ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen), 7, 3, sourceCaster: Mock.Of<ITargetable>());
        player.ActiveEffectManager.Register(frozen);
        var potion = AddPotion(player, power: 5);
        Select(potion);

        Assert.IsTrue(_helper.UseConsumable(player));

        Assert.AreEqual(healthBefore, player.CurrentHealth);
        Assert.AreEqual(1, potion.Durability);
        AssertLog(LogLevel.Debug, Success, ("ConsumablePower", 5), ("HealthBefore", healthBefore),
            ("HealthAfter", healthBefore), ("UsesBefore", 2), ("UsesAfter", 1));
        AssertAbsent(Failure);
    }

    [TestMethod]
    public void UseConsumable_DurabilityConsumableLastUse_LogsRemainingUsesAndUnchangedPlayerStats()
    {
        var player = NewPlayer();
        player.CurrentHealth = player.MaxHealth - 10;
        player.Archetype.UseResource(2);
        var healthBefore = player.CurrentHealth;
        var resourceBefore = player.Archetype.CurrentResource;
        var potion = AddPotion(player, ConsumableType.Durability, durability: 1);
        var sword = AddWeapon(player);
        sword.Id = 42;
        Select(potion, sword);

        Assert.IsTrue(_helper.UseConsumable(player));

        AssertLog(LogLevel.Debug, Restored, ("ConsumableName", potion.Name), ("ItemName", sword.Name), ("ItemId", 42),
            ("DurabilityBefore", 10), ("DurabilityAfter", 15));
        AssertLog(LogLevel.Debug, Success, ("ConsumableName", potion.Name),
            ("ConsumableType", ConsumableType.Durability), ("ConsumablePower", 5), ("UsesBefore", 1), ("UsesAfter", 0),
            ("HealthBefore", healthBefore), ("HealthAfter", healthBefore), ("ResourceBefore", resourceBefore),
            ("ResourceAfter", resourceBefore));
        Assert.IsFalse(player.Inventory.Items.Contains(potion));
        Assert.IsNull(potion.Inventory);
        Assert.IsNull(potion.InventoryId);
        AssertAbsent(Failure);
    }

    #region Selection Safety Logging

    [TestMethod]
    public void UseConsumable_NonConsumableSelection_LogsRejectionWithoutSuccess()
    {
        var player = NewPlayer();

        var potion = AddPotion(player);
        var sword = AddWeapon(player);

        sword.Id = 42;

        Select(sword);

        Assert.IsFalse(_helper.UseConsumable(player));

        var entry = AssertLog(LogLevel.Debug, InvalidConsumableSelection,
            ("ItemName", sword.Name),
            ("ItemId", sword.Id));

        Assert.IsNull(entry.Exception);

        AssertAbsent(Selected);
        AssertAbsent(Success);
        AssertAbsent(Failure);
        AssertAbsent(Restored);

        CollectionAssert.AreEqual(
            new[] { Evaluation, InvalidConsumableSelection },
            Logs().Select(l => l.Template).ToArray());

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(10, sword.Durability);
    }

    [TestMethod]
    public void UseConsumable_UnownedConsumable_LogsRejectionWithoutSuccess()
    {
        var player = NewPlayer();

        var owned = AddPotion(player);

        var unowned = new Consumable
        {
            Id = 42,
            Name = "Unowned Potion",
            ConsumableType = ConsumableType.Health,
            Power = 5,
            Durability = 2,
            RequiredLevel = 1
        };

        Select(unowned);

        Assert.IsFalse(_helper.UseConsumable(player));

        var entry = AssertLog(LogLevel.Debug, InvalidConsumableSelection,
            ("ItemName", unowned.Name),
            ("ItemId", unowned.Id));

        Assert.IsNull(entry.Exception);

        AssertAbsent(Selected);
        AssertAbsent(Success);
        AssertAbsent(Failure);

        Assert.AreEqual(2, owned.Durability);
        Assert.AreEqual(2, unowned.Durability);
    }

    [TestMethod]
    public void UseConsumable_ConsumableRemovedDuringSelection_LogsStaleSelection()
    {
        var player = NewPlayer();

        var potion = AddPotion(player);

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

        var entry = AssertLog(LogLevel.Debug, InvalidConsumableSelection,
            ("ItemName", potion.Name),
            ("ItemId", potion.Id));

        Assert.IsNull(entry.Exception);

        AssertAbsent(Selected);
        AssertAbsent(Success);
        AssertAbsent(Failure);

        CollectionAssert.AreEqual(
            new[] { Evaluation, InvalidConsumableSelection },
            Logs().Select(l => l.Template).ToArray());
    }

    [TestMethod]
    public void UseConsumable_UnownedRepairTarget_LogsRejectionWithoutRestoration()
    {
        var player = NewPlayer();

        var potion = AddPotion(player, ConsumableType.Durability);
        AddWeapon(player);

        var unowned = new Weapon
        {
            Id = 42,
            Name = "Unowned Sword",
            RequiredLevel = 1,
            Durability = 10,
            AttackPower = 10,
            DamageType = DamageType.Martial
        };

        Select(potion, unowned);

        Assert.IsFalse(_helper.UseConsumable(player));

        var entry = AssertLog(LogLevel.Debug, InvalidRepairTarget,
            ("ItemName", unowned.Name),
            ("ItemId", unowned.Id),
            ("ConsumableName", potion.Name));

        Assert.IsNull(entry.Exception);

        AssertAbsent(Success);
        AssertAbsent(Restored);
        AssertAbsent(Failure);

        CollectionAssert.AreEqual(
            new[] { Evaluation, Selected, Targets, InvalidRepairTarget },
            Logs().Select(l => l.Template).ToArray());

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(10, unowned.Durability);
    }

    [TestMethod]
    public void UseConsumable_RepairTargetRemovedDuringSelection_LogsStaleTarget()
    {
        var player = NewPlayer();

        var potion = AddPotion(player, ConsumableType.Durability);
        var sword = AddWeapon(player);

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

        var entry = AssertLog(LogLevel.Debug, InvalidRepairTarget,
            ("ItemName", sword.Name),
            ("ItemId", sword.Id),
            ("ConsumableName", potion.Name));

        Assert.IsNull(entry.Exception);

        AssertAbsent(Success);
        AssertAbsent(Restored);
        AssertAbsent(Failure);

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(10, sword.Durability);
    }

    [TestMethod]
    public void UseConsumable_DurabilityPotionRemovedDuringTargetSelection_LogsStaleConsumable()
    {
        var player = NewPlayer();

        var potion = AddPotion(player, ConsumableType.Durability);
        var sword = AddWeapon(player);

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

        var entry = AssertLog(LogLevel.Debug, InvalidConsumableSelection,
            ("ItemName", potion.Name),
            ("ItemId", potion.Id));

        Assert.IsNull(entry.Exception);

        AssertAbsent(Success);
        AssertAbsent(Restored);
        AssertAbsent(Failure);
        AssertAbsent(InvalidRepairTarget);

        CollectionAssert.AreEqual(
            new[] { Evaluation, Selected, Targets, InvalidConsumableSelection },
            Logs().Select(l => l.Template).ToArray());

        Assert.AreEqual(10, sword.Durability);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(Item.MAX_DURABILITY)]
    public void UseConsumable_TargetBecomesIneligibleDuringSelection_LogsRejectionWithoutSuccess(int durability)
    {
        var player = NewPlayer();

        var potion = AddPotion(player, ConsumableType.Durability);
        var sword = AddWeapon(player);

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

        var entry = AssertLog(LogLevel.Debug, InvalidRepairTarget,
            ("ItemName", sword.Name),
            ("ItemId", sword.Id),
            ("ConsumableName", potion.Name));

        Assert.IsNull(entry.Exception);

        AssertAbsent(Success);
        AssertAbsent(Restored);
        AssertAbsent(Failure);

        Assert.AreEqual(2, potion.Durability);
        Assert.AreEqual(durability, sword.Durability);
    }

    [TestMethod]
    public void UseConsumable_DisplayThrowsAfterSuccessfulUse_PreservesSuccessLog()
    {
        var player = NewPlayer();

        player.CurrentHealth = player.MaxHealth - 10;

        var healthBefore = player.CurrentHealth;

        var potion = AddPotion(player);

        Select(potion);

        var error = new InvalidOperationException("Combat results display failed.");

        _output.Setup(x => x.Display()).Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                _helper.UseConsumable(player)));

        AssertLog(LogLevel.Debug, Success,
            ("ConsumableName", potion.Name),
            ("HealthBefore", healthBefore),
            ("HealthAfter", healthBefore + 5),
            ("UsesBefore", 2),
            ("UsesAfter", 1));

        AssertAbsent(Failure);

        CollectionAssert.AreEqual(
            new[] { Evaluation, Selected, Success },
            Logs().Select(l => l.Template).ToArray());

        Assert.AreEqual(1, potion.Durability);
        Assert.IsTrue(player.ActionItems.Count > 0);
    }

    #endregion
}