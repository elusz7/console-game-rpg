using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat.Messages;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class CombatHelperTests
{
    private Mock<IInputManager> _inputManagerMock = null!;
    private Mock<IOutputManager> _outputManagerMock = null!;

    private EquipmentHelper _equipmentHelper = null!;
    private CombatConsumableHelper _consumableHelper = null!;
    private CombatItemHelper _itemHelper = null!;
    private CombatTurnScheduler _turnScheduler = null!;
    private CombatRoundCoordinator _roundCoordinator = null!;
    private CombatSkillHelper _skillHelper = null!;
    private CombatHelper _combatHelper = null!;

    [TestInitialize]
    public void Setup()
    {
        // Create mocks for console input and output.
        _inputManagerMock = new Mock<IInputManager>();
        _outputManagerMock = new Mock<IOutputManager>();
        _inputManagerMock.Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Throws(new AssertFailedException("Unexpected combat menu prompt."));
        _inputManagerMock.Setup(x => x.ConfirmAction(
            "making a follow-up attack")).Returns(false);
        var combatActionDisplayHelper = new CombatActionDisplayHelper(_outputManagerMock.Object);
        var combatMenuDisplayHelper = new CombatMenuDisplayHelper(_outputManagerMock.Object);

        // Create the helpers required by CombatHelper.
        _equipmentHelper = new EquipmentHelper(
            _inputManagerMock.Object,
            _outputManagerMock.Object, NullLogger<EquipmentHelper>.Instance);
        _consumableHelper = new CombatConsumableHelper(_inputManagerMock.Object,
            _outputManagerMock.Object, NullLogger<CombatConsumableHelper>.Instance);
        _itemHelper = new CombatItemHelper(_equipmentHelper, _consumableHelper);

        _turnScheduler = new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance);
        _roundCoordinator = new CombatRoundCoordinator(_turnScheduler, NullLogger<CombatRoundCoordinator>.Instance,
            NullLogger<DamageResolver>.Instance);
        _skillHelper = new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance);

        _combatHelper = new CombatHelper(
            _inputManagerMock.Object,
            _outputManagerMock.Object,
            _itemHelper,
            _roundCoordinator,
            new CombatDisplayHelper(
                combatActionDisplayHelper,
                combatMenuDisplayHelper),
            _skillHelper,
            NullLogger<CombatHelper>.Instance);
    }

    /// <summary>
    /// Creates a player with the minimum state required for combat.
    /// </summary>
    private static Player CreateTestPlayer(
        int maxResource = 100,
        int currentResource = 100)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxResource);

        if (currentResource < 0 || currentResource > maxResource)
            throw new ArgumentOutOfRangeException(
                nameof(currentResource),
                "Current resource must be between zero and max resource.");

        var player = new Player(FixedRandom())
        {
            Name = "Test Player",
            Level = 1,
            CurrentHealth = 100,
            MaxHealth = 100,
            DodgeChance = 0,
            Archetype = new Archetype(maxResource)
            {
                Name = "Test Archetype",
                ArchetypeType = ArchetypeType.Martial,
                Speed = 10,
                MagicBonus = 50M,
                ResourceName = "Energy",
                Skills = new List<Skill>()
            }
        };

        player.Inventory = new Inventory
        {
            Player = player,
            Capacity = 100M,
            Items = new List<Item>()
        };

        player.Archetype.UseResource(maxResource - currentResource);

        return player;
    }

    /// <summary>
    /// Creates and equips a valid weapon for the test player.
    /// </summary>
    private static void EquipTestWeapon(Player player)
    {
        var weapon = new Weapon
        {
            Name = "Test Sword",
            AttackPower = 20,
            DamageType = DamageType.Martial,
            Durability = Item.MAX_DURABILITY,
            RequiredLevel = 1,
            Inventory = player.Inventory
        };

        player.Inventory.Items.Add(weapon);
        player.Equip(weapon);
    }

    /// <summary>
    /// Creates a valid weapon in the player's inventory without equipping it.
    /// </summary>
    private static Weapon CreateUnequippedTestWeapon(Player player)
    {
        return new Weapon
        {
            Name = "Test Sword",
            AttackPower = 20,
            DamageType = DamageType.Martial,
            Durability = Item.MAX_DURABILITY,
            RequiredLevel = 1,
            Inventory = player.Inventory
        };
    }

    /// <summary>
    /// Creates a health consumable for the test player.
    /// </summary>
    private static Consumable CreateTestHealthPotion(Player player)
    {
        return new Consumable
        {
            Name = "Health Potion",
            Description = "Restores health.",
            RequiredLevel = 1,
            Power = 20,
            Durability = 1,
            ConsumableType = ConsumableType.Health,
            Inventory = player.Inventory
        };
    }

    /// <summary>
    /// Creates an available offensive magic skill for the test player.
    /// </summary>
    private static MagicSkill CreateTestMagicSkill()
    {
        var skill = new MagicSkill
        {
            Name = "Test Fireball",
            Description = "A test offensive spell.",
            RequiredLevel = 1,
            Cost = 10,
            Power = 20,
            Cooldown = 2,
            TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Basic,
            DamageType = DamageType.Magical
        };

        skill.InitializeSkill(1);

        return skill;
    }

    /// <summary>
    /// Creates a monster that ends combat when its turn executes.
    /// </summary>
    private sealed class EndingCombatMonster(IRandomProvider random) : Monster(random)
    {
        public int AttackCount { get; private set; }

        public override AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies)
        {
            AttackCount++;
            CurrentHealth = 0;
            return new AttackResolutionResult(0, 0, DamageType.Martial, 0, 0, null, false, false);
        }
    }

    private sealed class ThrowingDamageMonster : Monster
    {
        public override AttackResolutionResult TakeDamage(AttackDamage attack)
        {
            throw new InvalidOperationException("Unexpected damage failure");
        }
    }

    /// <summary>
    /// Creates a living monster for combat tests.
    /// </summary>
    private static IRandomProvider FixedRandom(double roll = 0.99)
    {
        var random = new Mock<IRandomProvider>();
        random.Setup(r => r.NextDouble()).Returns(roll);
        return random.Object;
    }

    private static EndingCombatMonster CreateTestMonster(double dodgeRoll = 0.99)
    {
        return new EndingCombatMonster(FixedRandom(dodgeRoll))
        {
            Name = "Test Monster",
            Level = 1,
            CurrentHealth = 100,
            MaxHealth = 100,
            AggressionLevel = 1,
            AttackPower = 1,
            DodgeChance = 0,
            DamageType = DamageType.Martial
        };
    }

    /// <summary>
    /// Verifies that skipping a turn executes the selected action.
    /// </summary>
    [TestMethod]
    public void CombatRunner_PlayerSkipsTurn_ExecutesSkipAction()
    {
        // Arrange
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(new Queue<int>([3]).Dequeue);

        // Act
        _combatHelper.CombatRunner(player, [monster]);

        // Assert
        _outputManagerMock.Verify(
            x => x.WriteLine(
                It.Is<string>(message => message.Contains("Skipping Turn")),
                It.IsAny<ConsoleColor>()),
            Times.Once);
    }

    /// <summary>
    /// Verifies that a successful basic attack consumes the player's turn.
    /// </summary>
    [TestMethod]
    public void CombatRunner_PlayerAttacks_ExecutesSuccessfulAttack()
    {
        // Arrange
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();
        monster.CurrentHealth = 1;

        EquipTestWeapon(player);

        // The lethal attack should finish combat without another menu prompt.
        var choices = new Queue<int>([1]);

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(choices.Dequeue);

        // Act
        _combatHelper.CombatRunner(player, [monster]);

        // Assert
        Assert.IsTrue(monster.CurrentHealth <= 0,
            "The monster should be defeated by the player's attack.");
        Assert.AreEqual(0, monster.AttackCount);
        Assert.AreEqual(0, choices.Count);
        Assert.AreEqual(Item.MAX_DURABILITY - 1, player.Equipment.OfType<Weapon>().Single().Durability);

        _outputManagerMock.Verify(
            x => x.WriteLine(
                It.Is<string>(message => message.Contains("You attack with Test Sword")),
                It.IsAny<ConsoleColor>()),
            Times.Once);
    }

    /// <summary>
    /// Verifies that using an offensive skill successfully defeats its target.
    /// </summary>
    [TestMethod]
    public void CombatRunner_PlayerUsesMagicSkill_DefeatsMonster()
    {
        // Arrange
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();
        monster.CurrentHealth = 1;

        var skill = CreateTestMagicSkill();
        player.Archetype.Skills.Add(skill);

        // Select Use Skill (2), then select the first available skill (1).
        var choices = new Queue<int>([2, 1]);

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(choices.Dequeue);

        // Act
        _combatHelper.CombatRunner(player, [monster]);

        // Assert
        Assert.IsTrue(monster.CurrentHealth <= 0,
            "The magic skill should defeat the monster.");
        Assert.AreEqual(0, monster.AttackCount);
        Assert.AreEqual(1, skill.ElapsedTime, "The cooldown advances once at completed round end.");
        Assert.AreEqual(0, choices.Count);

        var expectedResource =
            player.Archetype.MaxResource
            - skill.Cost
            + player.Archetype.RecoveryRate;

        Assert.AreEqual(expectedResource, player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void CombatRunner_EncounterStartsWithFullResources()
    {
        // Arrange
        var player = CreateTestPlayer(100, 25);
        var monster = CreateTestMonster();

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(new Queue<int>([3]).Dequeue); // Skip Turn

        // Act
        _combatHelper.CombatRunner(player, [monster]);

        // Assert
        Assert.AreEqual(
            player.Archetype.MaxResource,
            player.Archetype.CurrentResource);
    }

    /// <summary>
    /// Verifies that a skill failure does not consume the player's turn.
    /// </summary>
    [TestMethod]
    public void CombatRunner_PlayerLacksSkillResources_CanChooseAnotherAction()
    {
        // Arrange
        var player = CreateTestPlayer(5, 5);
        var monster = CreateTestMonster();

        var skill = CreateTestMagicSkill();
        player.Archetype.Skills.Add(skill);

        // The skill exceeds maximum resources and is excluded before selection.
        // Select Use Skill (2), then Skip Turn (3).
        var choices = new Queue<int>([2, 3]);

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(choices.Dequeue);

        // Act
        _combatHelper.CombatRunner(player, [monster]);

        // Assert
        Assert.AreEqual(5, player.Archetype.CurrentResource,
            "The unavailable skill should not consume player resources.");
        Assert.AreEqual(0, choices.Count);
        Assert.AreEqual(1, monster.AttackCount);
        _outputManagerMock.Verify(x => x.WriteLine("No skills available to use currently.", ConsoleColor.Red),
            Times.Once);

        _outputManagerMock.Verify(
            x => x.WriteLine(
                It.Is<string>(message => message.Contains("Skipping Turn")),
                It.IsAny<ConsoleColor>()),
            Times.Once);
    }

    /// <summary>
    /// Verifies that using a health consumable heals the player and consumes their turn.
    /// </summary>
    [TestMethod]
    public void CombatRunner_PlayerUsesHealthConsumable_HealsPlayer()
    {
        // Arrange
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();

        player.CurrentHealth = 50;

        var potion = CreateTestHealthPotion(player);
        player.Inventory.Items.Add(potion);

        // Select Use Consumable (3) and decline the follow-up attack.
        var choices = new Queue<int>([3]);

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(choices.Dequeue);

        _inputManagerMock
            .Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(potion);

        // Act
        _combatHelper.CombatRunner(player, [monster]);

        // Assert
        Assert.AreEqual(70, player.CurrentHealth,
            "The health potion should restore 20 health.");

        Assert.AreEqual(0, potion.Durability,
            "The potion should lose one durability when used.");

        Assert.IsFalse(player.Inventory.Items.Contains(potion),
            "The depleted potion should be removed from the inventory.");
        Assert.IsNull(potion.Inventory);
        Assert.IsNull(potion.InventoryId);
        Assert.AreEqual(0, choices.Count);
        Assert.AreEqual(1, monster.AttackCount);
        _inputManagerMock.Verify(x => x.ConfirmAction(
            "making a follow-up attack"), Times.Once);
    }

    /// <summary>
    /// Verifies that cancelling consumable selection does not consume the player's turn.
    /// </summary>
    [TestMethod]
    public void CombatRunner_PlayerCancelsConsumableSelection_CanChooseAnotherAction()
    {
        // Arrange
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();

        var potion = CreateTestHealthPotion(player);
        player.Inventory.Items.Add(potion);

        // Select Use Consumable (3), cancel selection, then Skip Turn (4).
        var choices = new Queue<int>([3, 4]);

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(choices.Dequeue);

        _inputManagerMock
            .Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns((Item?)null);

        // Act
        _combatHelper.CombatRunner(player, [monster]);

        // Assert
        Assert.AreEqual(1, potion.Durability,
            "Cancelling consumable selection should not use the potion.");

        Assert.IsTrue(player.Inventory.Items.Contains(potion),
            "The potion should remain in the inventory.");

        _outputManagerMock.Verify(
            x => x.WriteLine(
                It.Is<string>(message => message.Contains("Skipping Turn")),
                It.IsAny<ConsoleColor>()),
            Times.Once);
    }

    /// <summary>
    /// Verifies that an unsuccessful attack without a weapon does not consume the player's turn.
    /// </summary>
    [TestMethod]
    public void CombatRunner_PlayerAttacksWithoutWeapon_EquipsWeaponAndRetries()
    {
        // Arrange
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();
        monster.CurrentHealth = 1;

        var weapon = CreateUnequippedTestWeapon(player);
        player.Inventory.Items.Add(weapon);

        // Select Attack, equip the weapon, then select Attack again.
        var choices = new Queue<int>([1, 1]);

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(choices.Dequeue);

        _inputManagerMock
            .Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(weapon);

        // Act
        _combatHelper.CombatRunner(player, [monster]);

        // Assert
        Assert.IsTrue(weapon.IsEquipped(),
            "The player should equip the selected weapon.");

        Assert.IsTrue(monster.CurrentHealth <= 0,
            "The player should successfully attack after equipping the weapon.");
        Assert.AreEqual(0, choices.Count);
        Assert.AreEqual(0, monster.AttackCount);

        _outputManagerMock.Verify(
            x => x.WriteLine(
                It.Is<string>(message => message.Contains("cannot attack with your bare hands")),
                ConsoleColor.Red),
            Times.Once);
    }

    // ------- player DOT effects
    private static ActiveEffect CreateDoT(
        ElementType element,
        int power,
        int duration,
        ITargetable? caster = null)
    {
        return new ActiveEffect(
            ActiveEffectType.ElementalDamageOverTime,
            new ElementalDamageOverTimeEffectKey(element),
            power,
            duration,
            sourceCaster: caster);
    }

    [TestMethod]
    public void CombatRunner_PlayerDoT_ProcessesAtBeginningOfPlayerTurn()
    {
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();

        player.ActiveEffectManager.Register(
            CreateDoT(ElementType.Fire, 10, 3));

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(new Queue<int>([3]).Dequeue); // Skip Turn

        _combatHelper.CombatRunner(player, [monster]);

        // DoT dealt 10 damage on the first tick (100 - 10 = 90).
        // Effects are cleared after combat ends, so we verify health instead.
        Assert.AreEqual(90, player.CurrentHealth);

        _outputManagerMock.Verify(
            x => x.WriteLine(
                CombatActionMessages.PlayerTakesElementalDoTDamage(ElementType.Fire, 10, 90, 100),
                It.IsAny<ConsoleColor>()),
            Times.AtLeastOnce);
    }

    [TestMethod]
    public void CombatRunner_PlayerDoT_KillsPlayer_SkipsPlayerAction()
    {
        var player = CreateTestPlayer();
        player.CurrentHealth = 5;

        var monster = CreateTestMonster();
        monster.AggressionLevel = 0;

        player.ActiveEffectManager.Register(
            CreateDoT(ElementType.Fire, 10, 3));

        _combatHelper.CombatRunner(player, [monster]);

        Assert.IsTrue(player.CurrentHealth <= 0);

        // The player should never reach the combat menu.
        _inputManagerMock.Verify(
            x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()),
            Times.Never);

        // The monster should not get to attack after the lethal player DoT.
        Assert.AreEqual(100, monster.CurrentHealth);
        Assert.AreEqual(0, monster.AttackCount);
    }

    // ------- Effect cleanup tests

    [TestMethod]
    public void CombatRunner_Victory_ClearsPlayerEffects()
    {
        // Arrange
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();
        monster.CurrentHealth = 1;

        EquipTestWeapon(player);

        // Register an active effect on the player before combat.
        player.ActiveEffectManager.Register(
            CreateDoT(ElementType.Fire, 10, 3));

        // Select Attack (1) to defeat the monster
        var choices = new Queue<int>([1]);

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(choices.Dequeue);

        // Act
        _combatHelper.CombatRunner(player, [monster]);

        // Assert
        Assert.IsTrue(monster.CurrentHealth <= 0,
            "The monster should be defeated by the player's attack.");
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count,
            "The player's active effects should be cleared after combat ends.");
    }

    [TestMethod]
    public void CombatRunner_PlayerDeath_ClearsPlayerEffects()
    {
        // Arrange
        var player = CreateTestPlayer();
        player.CurrentHealth = 5;

        var monster = CreateTestMonster();
        monster.AggressionLevel = 0; // Monster won't attack, DoT kills the player

        // Register a DoT effect that will kill the player.
        player.ActiveEffectManager.Register(
            CreateDoT(ElementType.Fire, 10, 3));

        // Act
        _combatHelper.CombatRunner(player, [monster]);

        // Assert
        Assert.IsTrue(player.CurrentHealth <= 0,
            "The player should die from the DoT effect.");
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count,
            "The player's active effects should be cleared after combat ends.");
    }

    [TestMethod]
    public void CombatRunner_Victory_ClearsMonsterEffects()
    {
        // Arrange
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();
        monster.CurrentHealth = 1;

        EquipTestWeapon(player);

        // Register an active effect on the monster before combat.
        monster.ActiveEffectManager.Register(
            CreateDoT(ElementType.Fire, 10, 3));

        // Select Attack (1) to defeat the monster
        var choices = new Queue<int>([1]);

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(choices.Dequeue);

        // Act
        _combatHelper.CombatRunner(player, [monster]);

        // Assert
        Assert.IsTrue(monster.CurrentHealth <= 0,
            "The monster should be defeated by the player's attack.");
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count,
            "The monster's active effects should be cleared after combat ends.");
    }

    [TestMethod]
    public void CombatRunner_PlayerDeath_ClearsMonsterEffects()
    {
        // Arrange
        var player = CreateTestPlayer();
        player.CurrentHealth = 5;

        var monster = CreateTestMonster();
        monster.AggressionLevel = 0; // Monster won't attack, DoT kills the player

        // Register a DoT effect on the player that will kill the player.
        player.ActiveEffectManager.Register(
            CreateDoT(ElementType.Fire, 10, 3));

        // Register an active effect on the monster.
        monster.ActiveEffectManager.Register(
            CreateDoT(ElementType.Fire, 10, 3));

        // Act
        _combatHelper.CombatRunner(player, [monster]);

        // Assert
        Assert.IsTrue(player.CurrentHealth <= 0,
            "The player should die from the DoT effect.");
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count,
            "The monster's active effects should be cleared after combat ends.");
        Assert.IsTrue(monster.CurrentHealth > 0,
            "The monster should remain alive when the player dies.");
    }


    [TestMethod]
    public void Combat_AttackTargetCancelled_DoesNotConsumeTurn()
    {
        var player = CreateTestPlayer();
        EquipTestWeapon(player);

        var first = CreateTestMonster();
        var second = CreateTestMonster();

        first.Name = "First Monster";
        second.Name = "Second Monster";

        var weapon = player.Equipment.OfType<Weapon>().Single();
        var originalDurability = weapon.Durability;

        // Attack -> cancel target -> Skip Turn.
        // No consumables: Attack=1, Skill=2, Skip=3.
        var choices = new Queue<int>([1, 3]);

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(choices.Dequeue);

        _inputManagerMock
            .Setup(x => x.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
            .Returns((Monster?)null);

        _combatHelper.CombatRunner(player, [first, second]);

        Assert.AreEqual(0, choices.Count);
        Assert.AreEqual(originalDurability, weapon.Durability);

        _inputManagerMock.Verify(x => x.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()),
            Times.Once);

        _outputManagerMock.Verify(x => x.WriteLine(
            It.Is<string>(s => s.Contains("Skipping Turn")),
            ConsoleColor.Cyan), Times.Once);
    }

    [TestMethod]
    public void Combat_FollowUpAttackCancelled_DoesNotRepeatAction()
    {
        var player = CreateTestPlayer();
        player.CurrentHealth = 50;

        var first = CreateTestMonster();
        var second = CreateTestMonster();

        var potion = CreateTestHealthPotion(player);
        player.Inventory.Items.Add(potion);

        Choose(3);

        _inputManagerMock.Setup(x => x.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(potion);

        // Accept the follow-up attack.
        _inputManagerMock.Setup(x => x.ConfirmAction("making a follow-up attack"))
            .Returns(true);

        // Then cancel target selection.
        _inputManagerMock.Setup(x => x.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
            .Returns((Monster?)null);

        _combatHelper.CombatRunner(player, [first, second]);

        Assert.AreEqual(70, player.CurrentHealth);
        Assert.AreEqual(0, potion.Durability);
        Assert.IsFalse(player.Inventory.Items.Contains(potion));

        // Using the potion consumed the turn even though
        // the optional follow-up attack was cancelled.
        VerifyMenuReads(1);

        _inputManagerMock.Verify(x => x.ReadMenuChoice(4, false), Times.Once);

        _inputManagerMock.Verify(x => x.ConfirmAction("making a follow-up attack"), Times.Once);

        _inputManagerMock.Verify(x => x.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()),
            Times.Once);

        Assert.AreEqual(1, first.AttackCount);
        Assert.AreEqual(1, second.AttackCount);
    }

    [TestMethod]
    public void Combat_FollowUpAttackKillsMonster_CleansUpDeath()
    {
        var player = CreateTestPlayer();
        player.CurrentHealth = 50;
        EquipTestWeapon(player);

        var monster = CreateTestMonster();
        monster.CurrentHealth = 1;

        // The monster has an active effect that should
        // be cleared when the follow-up attack kills it.
        monster.ActiveEffectManager.Register(
            CreateDoT(ElementType.Fire, 1, 3));

        var potion = CreateTestHealthPotion(player);
        player.Inventory.Items.Add(potion);

        Choose(3);

        _inputManagerMock.Setup(x => x.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(potion);

        _inputManagerMock.Setup(x => x.ConfirmAction("making a follow-up attack"))
            .Returns(true);

        _combatHelper.CombatRunner(player, [monster]);

        Assert.IsTrue(monster.CurrentHealth <= 0);
        Assert.AreEqual(0, monster.AttackCount);
        Assert.AreEqual(Item.MAX_DURABILITY - 1, player.Equipment.OfType<Weapon>().Single().Durability);
        Assert.AreEqual(70, player.CurrentHealth);
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);

        Assert.AreEqual(0, potion.Durability);
        Assert.IsFalse(player.Inventory.Items.Contains(potion));

        VerifyMenuReads(1);

        _inputManagerMock.Verify(x => x.ReadMenuChoice(4, false), Times.Once);

        _inputManagerMock.Verify(x => x.ConfirmAction("making a follow-up attack"), Times.Once);
    }

    [TestMethod]
    public void Combat_ConsumableUseThrows_PropagatesAndClearsEffects()
    {
        var player = CreateTestPlayer();
        player.CurrentHealth = 50;

        var monster = CreateTestMonster();

        var potion = CreateTestHealthPotion(player);
        potion.Power = -1;
        player.Inventory.Items.Add(potion);

        player.ActiveEffectManager.Register(
            CreateDoT(ElementType.Fire, 1, 3));

        monster.ActiveEffectManager.Register(
            CreateDoT(ElementType.Ice, 1, 3));

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(new Queue<int>([3]).Dequeue); // Use Consumable

        _inputManagerMock
            .Setup(x => x.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                It.IsAny<string?>()))
            .Returns(potion);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _combatHelper.CombatRunner(player, [monster]));

        Assert.AreEqual(1, potion.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(potion));

        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void Combat_PlayerAttackUnexpectedException_PropagatesAndClearsEffects()
    {
        var player = CreateTestPlayer();
        EquipTestWeapon(player);

        var monster = new ThrowingDamageMonster
        {
            Name = "Faulty Monster",
            CurrentHealth = 100,
            MaxHealth = 100,
            AggressionLevel = 0,
            AttackPower = 1,
            DodgeChance = 0,
            DamageType = DamageType.Martial
        };

        player.ActiveEffectManager.Register(
            CreateDoT(ElementType.Fire, 1, 3));

        monster.ActiveEffectManager.Register(
            CreateDoT(ElementType.Ice, 1, 3));

        _inputManagerMock
            .Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Returns(new Queue<int>([1]).Dequeue); // Attack

        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _combatHelper.CombatRunner(player, [monster]));

        Assert.AreEqual("Unexpected damage failure", exception.Message);

        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);

        Assert.AreEqual(100, monster.CurrentHealth);

        // An unexpected damage exception must not trigger
        // the weapon-recovery flow.
        _inputManagerMock.Verify(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>()), Times.Never);
    }

    private void Choose(params int[] choices)
    {
        var queue = new Queue<int>(choices);

        _inputManagerMock.Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(), It.IsAny<bool>()))
            .Returns(() => queue.Count > 0
                ? queue.Dequeue()
                : throw new AssertFailedException("Unexpected extra combat menu choice."));
    }

    private void VerifyMenuReads(int count)
    {
        _inputManagerMock.Verify(x => x.ReadMenuChoice(
            It.IsAny<int>(), It.IsAny<bool>()), Times.Exactly(count));
    }

    private static SupportSkill CreateHealingSkill()
    {
        var skill = new SupportSkill
        {
            Name = "Test Heal",
            RequiredLevel = 1,
            Cost = 10,
            Power = 20,
            Cooldown = 3,
            Duration = 0,
            TargetType = TargetType.Self,
            SkillCategory = SkillCategory.Support,
            StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost
        };
        skill.InitializeSkill(1);
        return skill;
    }

    [TestMethod]
    public void CombatRunner_NoLivingMonsters_RestoresResourceAndClearsEffectsWithoutPrompting()
    {
        var player = CreateTestPlayer(100, 25);
        var monster = CreateTestMonster();
        monster.CurrentHealth = 0;
        player.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 5, 3));
        monster.ActiveEffectManager.Register(CreateDoT(ElementType.Ice, 5, 3));

        _combatHelper.CombatRunner(player, [monster]);

        Assert.AreEqual(100, player.Archetype.CurrentResource);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(0, monster.AttackCount);
        VerifyMenuReads(0);
    }

    [TestMethod]
    public void CombatRunner_SkillOnCooldown_CanChooseAnotherAction()
    {
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();
        var skill = CreateTestMagicSkill();
        skill.ElapsedTime = 0;
        player.Archetype.Skills.Add(skill);
        Choose(2, 3);

        _combatHelper.CombatRunner(player, [monster]);

        Assert.AreEqual(100, player.Archetype.CurrentResource);
        Assert.AreEqual(1, skill.ElapsedTime);
        Assert.AreEqual(1, monster.AttackCount);
        VerifyMenuReads(2);
        _outputManagerMock.Verify(x => x.WriteLine("No skills available to use currently.", ConsoleColor.Red),
            Times.Once);
    }

    [TestMethod]
    public void CombatRunner_SkillSelectionCancelled_DoesNotConsumeTurn()
    {
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();
        var skill = CreateTestMagicSkill();
        player.Archetype.Skills.Add(skill);
        var elapsedBefore = skill.ElapsedTime;
        Choose(2, 0, 3);

        _combatHelper.CombatRunner(player, [monster]);

        Assert.AreEqual(100, player.Archetype.CurrentResource);
        Assert.AreEqual(elapsedBefore + 1, skill.ElapsedTime);
        Assert.AreEqual(1, monster.AttackCount);
        VerifyMenuReads(3);
    }

    [TestMethod]
    public void CombatRunner_SkillTargetCancelled_DoesNotConsumeTurn()
    {
        var player = CreateTestPlayer();
        var first = CreateTestMonster();
        var second = CreateTestMonster();
        var skill = CreateTestMagicSkill();
        player.Archetype.Skills.Add(skill);
        Choose(2, 1, 3);
        _inputManagerMock.Setup(x => x.Selector(It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(), It.IsAny<Func<Monster, ConsoleColor>>()))
            .Returns((Monster?)null);

        _combatHelper.CombatRunner(player, [first, second]);

        Assert.AreEqual(100, player.Archetype.CurrentResource);
        Assert.AreEqual(1, first.AttackCount);
        Assert.AreEqual(1, second.AttackCount);
        VerifyMenuReads(3);
        _outputManagerMock.Verify(
            x => x.WriteLine(It.Is<string>(message => message.Contains("Skill use cancelled")), ConsoleColor.Red),
            Times.Once);
    }

    [TestMethod]
    public void CombatRunner_InvalidSkillConfiguration_DoesNotConsumeTurn()
    {
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();
        var skill = CreateTestMagicSkill();
        skill.TargetType = TargetType.Self;
        player.Archetype.Skills.Add(skill);
        var elapsedBefore = skill.ElapsedTime;
        Choose(2, 1, 3);

        _combatHelper.CombatRunner(player, [monster]);

        Assert.AreEqual(100, player.Archetype.CurrentResource);
        Assert.AreEqual(elapsedBefore + 1, skill.ElapsedTime);
        Assert.AreEqual(1, monster.AttackCount);
        VerifyMenuReads(3);
        _outputManagerMock.Verify(
            x => x.WriteLine(It.Is<string>(message => message.Contains("cannot target self")), ConsoleColor.Red),
            Times.Once);
    }

    [TestMethod]
    public void CombatRunner_AllEnemySkill_CleansUpOnlyDefeatedMonstersBeforeSurvivorTurn()
    {
        var player = CreateTestPlayer();
        var first = CreateTestMonster();
        var survivor = CreateTestMonster();
        var third = CreateTestMonster();
        first.Name = "First";
        survivor.Name = "Survivor";
        third.Name = "Third";
        first.CurrentHealth = 1;
        third.CurrentHealth = 1;

        var skill = CreateTestMagicSkill();
        skill.TargetType = TargetType.AllEnemies;
        player.Archetype.Skills.Add(skill);

        first.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 1, 3));
        third.ActiveEffectManager.Register(CreateDoT(ElementType.Ice, 1, 3));
        var survivorDot = CreateDoT(ElementType.Fire, 1, 3, first);
        survivor.ActiveEffectManager.Register(survivorDot);
        var support = new SupportSkill
            { Name = "Defense Boost", StatAffected = StatType.Defense, SupportEffect = SupportEffectType.Boost };
        survivor.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(support), 2, 3, sourceCaster: third, sourceSkill: support));

        var observedSurvivorTurn = false;
        _roundCoordinator.MonsterActionExecuting += monster =>
        {
            Assert.AreSame(survivor, monster);
            Assert.AreEqual(0, first.ActiveEffectManager.ActiveEffects.Count);
            Assert.AreEqual(0, third.ActiveEffectManager.ActiveEffects.Count);
            Assert.AreSame(survivorDot, survivor.ActiveEffectManager.ActiveEffects.Single());
            Assert.AreEqual(2, survivorDot.RemainingDuration);
            Assert.AreEqual(89, survivor.CurrentHealth,
                "One magic hit and one DoT tick should resolve before the survivor acts.");
            observedSurvivorTurn = true;
        };
        Choose(2, 1);

        _combatHelper.CombatRunner(player, [first, survivor, third]);

        Assert.IsTrue(observedSurvivorTurn);
        Assert.AreEqual(0, first.AttackCount);
        Assert.AreEqual(1, survivor.AttackCount);
        Assert.AreEqual(0, third.AttackCount);
        Assert.AreEqual(100 - skill.Cost + player.Archetype.RecoveryRate, player.Archetype.CurrentResource);
        Assert.AreEqual(0, survivor.ActiveEffectManager.ActiveEffects.Count);
        VerifyMenuReads(2);
        _inputManagerMock.Verify(
            x => x.Selector(It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(), It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()), Times.Never);
    }

    [TestMethod]
    public void CombatRunner_SupportSkillFollowUpDeclined_ConsumesTurnOnce()
    {
        var player = CreateTestPlayer();
        player.CurrentHealth = 50;
        var monster = CreateTestMonster();
        var skill = CreateHealingSkill();
        player.Archetype.Skills.Add(skill);
        Choose(2, 1);

        _combatHelper.CombatRunner(player, [monster]);

        Assert.AreEqual(70, player.CurrentHealth);
        Assert.AreEqual(100 - skill.Cost + player.Archetype.RecoveryRate, player.Archetype.CurrentResource);
        Assert.AreEqual(1, skill.ElapsedTime);
        Assert.AreEqual(1, monster.AttackCount);
        VerifyMenuReads(2);
        _inputManagerMock.Verify(x => x.ConfirmAction(
            "making a follow-up attack"), Times.Once);
    }

    [TestMethod]
    public void CombatRunner_SupportSkillFollowUpKillsMonster_ConsumesTurnAndCleansUp()
    {
        var player = CreateTestPlayer();
        player.CurrentHealth = 50;
        EquipTestWeapon(player);
        var monster = CreateTestMonster();
        monster.CurrentHealth = 1;
        monster.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 1, 3));
        var skill = CreateHealingSkill();
        player.Archetype.Skills.Add(skill);
        Choose(2, 1);
        _inputManagerMock.Setup(x => x.ConfirmAction(
            "making a follow-up attack")).Returns(true);

        _combatHelper.CombatRunner(player, [monster]);

        Assert.AreEqual(70, player.CurrentHealth);
        Assert.IsTrue(monster.CurrentHealth <= 0);
        Assert.AreEqual(0, monster.AttackCount);
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(Item.MAX_DURABILITY - 1, player.Equipment.OfType<Weapon>().Single().Durability);
        Assert.AreEqual(1, skill.ElapsedTime);
        VerifyMenuReads(2);
    }

    [TestMethod]
    public void CombatRunner_SupportSkillFollowUpFailsWithoutWeapon_DoesNotRepeatSkill()
    {
        var player = CreateTestPlayer();
        player.CurrentHealth = 50;
        var monster = CreateTestMonster();
        var skill = CreateHealingSkill();
        player.Archetype.Skills.Add(skill);
        Choose(2, 1);
        _inputManagerMock.Setup(x => x.ConfirmAction(
            "making a follow-up attack")).Returns(true);

        _combatHelper.CombatRunner(player, [monster]);

        Assert.AreEqual(70, player.CurrentHealth);
        Assert.AreEqual(100 - skill.Cost + player.Archetype.RecoveryRate, player.Archetype.CurrentResource);
        Assert.AreEqual(1, skill.ElapsedTime);
        Assert.AreEqual(1, monster.AttackCount);
        VerifyMenuReads(2);
        _outputManagerMock.Verify(
            x => x.WriteLine(It.Is<string>(message => message.Contains("cannot attack with your bare hands")),
                ConsoleColor.Red), Times.Once);
    }

    [TestMethod]
    public void CombatRunner_DodgedAttack_StillConsumesTurn()
    {
        var player = CreateTestPlayer();
        EquipTestWeapon(player);
        var monster = CreateTestMonster(dodgeRoll: 0);
        monster.DodgeChance = 0.2M;
        int? healthBeforeMonsterAction = null;
        _roundCoordinator.MonsterActionExecuting += m => healthBeforeMonsterAction = m.CurrentHealth;
        Choose(1);

        _combatHelper.CombatRunner(player, [monster]);

        Assert.AreEqual(100, healthBeforeMonsterAction);
        Assert.AreEqual(1, monster.AttackCount);
        Assert.AreEqual(Item.MAX_DURABILITY - 1, player.Equipment.OfType<Weapon>().Single().Durability);
        VerifyMenuReads(1);
    }

    [TestMethod]
    public void CombatRunner_ExhaustedConsumable_DoesNotConsumeTurnOrOfferFollowUp()
    {
        var player = CreateTestPlayer();
        player.CurrentHealth = 50;
        var monster = CreateTestMonster();
        var potion = CreateTestHealthPotion(player);
        potion.Durability = 0;
        player.Inventory.Items.Add(potion);
        Choose(3, 4);
        _inputManagerMock.Setup(x => x.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(potion);

        _combatHelper.CombatRunner(player, [monster]);

        Assert.AreEqual(50, player.CurrentHealth);
        Assert.AreEqual(0, potion.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(potion));
        Assert.AreEqual(1, monster.AttackCount);
        VerifyMenuReads(2);
        _inputManagerMock.Verify(x => x.ConfirmAction(
            "making a follow-up attack"), Times.Never);
    }

    [TestMethod]
    public void CombatRunner_NoWeaponAndEquipmentSelectionCancelled_CanSkipTurn()
    {
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();
        var weapon = CreateUnequippedTestWeapon(player);
        player.Inventory.Items.Add(weapon);
        Choose(1, 3);
        _inputManagerMock.Setup(x => x.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns((Item?)null);

        _combatHelper.CombatRunner(player, [monster]);

        Assert.IsFalse(weapon.IsEquipped());
        Assert.AreEqual(Item.MAX_DURABILITY, weapon.Durability);
        Assert.AreEqual(1, monster.AttackCount);
        VerifyMenuReads(2);
    }

    #region Standardized Combat Menu

    [TestMethod]
    public void CombatRunner_MainMenu_DoesNotAllowBack()
    {
        var player = CreateTestPlayer();

        Choose(3);

        _combatHelper.CombatRunner(player, [CreateTestMonster()]);

        _inputManagerMock.Verify(x => x.ReadMenuChoice(3, false), Times.Once);

        _inputManagerMock.Verify(x => x.ReadMenuChoice(
            It.IsAny<int>(), true), Times.Never);
    }

    [TestMethod]
    public void CombatRunner_MainMenuWithConsumables_UsesFourPositiveOptions()
    {
        var player = CreateTestPlayer();

        var potion = CreateTestHealthPotion(player);
        player.Inventory.Items.Add(potion);

        Choose(4);

        _combatHelper.CombatRunner(player, [CreateTestMonster()]);

        _inputManagerMock.Verify(x => x.ReadMenuChoice(4, false), Times.Once);

        VerifyMenuReads(1);

        Assert.AreEqual(1, potion.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(potion));
        Assert.AreSame(player.Inventory, potion.Inventory);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(4)]
    [DataRow(int.MaxValue)]
    public void CombatRunner_InvalidMainMenuChoice_DoesNotConsumeTurn(int invalidChoice)
    {
        var player = CreateTestPlayer();

        EquipTestWeapon(player);

        var weapon = player.Equipment.OfType<Weapon>().Single();
        var monster = CreateTestMonster();
        var originalDurability = weapon.Durability;

        Choose(invalidChoice, 3);

        _combatHelper.CombatRunner(player, [monster]);

        Assert.AreEqual(originalDurability, weapon.Durability);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(100, player.Archetype.CurrentResource);

        Assert.AreEqual(1, monster.AttackCount);

        VerifyMenuReads(2);

        _outputManagerMock.Verify(x => x.WriteLine(
            "Invalid choice. Please try again.",
            ConsoleColor.Red), Times.Once);

        _outputManagerMock.Verify(x => x.WriteLine(
            It.Is<string>(s => s.Contains("Skipping Turn")),
            ConsoleColor.Cyan), Times.Once);
    }

    [TestMethod]
    public void CombatRunner_SkipTurn_DisplaysFeedbackAfterMenuIsCleared()
    {
        // Arrange
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();

        Choose(3);

        // Act
        _combatHelper.CombatRunner(player, [monster]);

        // Assert
        var invocations = _outputManagerMock.Invocations.ToList();

        var clearIndex = invocations.FindIndex(invocation =>
            invocation.Method.Name == nameof(IOutputManager.Clear));

        var skipMessageIndex = invocations.FindIndex(invocation =>
            invocation.Method.Name == nameof(IOutputManager.WriteLine) &&
            invocation.Arguments.Count > 0 &&
            Equals(invocation.Arguments[0], "Skipping Turn..."));

        Assert.IsTrue(clearIndex >= 0,
            "The combat menu should be cleared.");

        Assert.IsTrue(skipMessageIndex > clearIndex,
            "Skip-turn feedback should be written after clearing the combat menu.");

        _outputManagerMock.Verify(x => x.WriteLine(
            "Skipping Turn...", ConsoleColor.Cyan), Times.Once);

        Assert.AreEqual(0, player.ActionItems.Count,
            "Displayed combat action messages should be cleared.");
    }

    [TestMethod]
    public void CombatRunner_SkillMenu_AllowsBackWithoutConsumingTurn()
    {
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();

        var skill = CreateTestMagicSkill();
        var elapsedBefore = skill.ElapsedTime;

        player.Archetype.Skills.Add(skill);

        Choose(2, 0, 3);

        _combatHelper.CombatRunner(player, [monster]);

        _inputManagerMock.Verify(x => x.ReadMenuChoice(3, false), Times.Exactly(2));
        _inputManagerMock.Verify(x => x.ReadMenuChoice(1, true), Times.Once);

        Assert.AreEqual(100, player.Archetype.CurrentResource);
        Assert.AreEqual(elapsedBefore + 1, skill.ElapsedTime);
        Assert.AreEqual(1, monster.AttackCount);

        _outputManagerMock.Verify(x => x.WriteLine(
            "0. Back",
            ConsoleColor.Yellow), Times.Once);
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(2)]
    [DataRow(int.MaxValue)]
    public void CombatRunner_InvalidSkillMenuChoice_RetriesSkillMenuWithoutConsumingTurn(int invalidChoice)
    {
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();

        var skill = CreateTestMagicSkill();
        var elapsedBefore = skill.ElapsedTime;

        player.Archetype.Skills.Add(skill);

        // Open skills, invalid choice, back, skip turn.
        Choose(2, invalidChoice, 0, 3);

        _combatHelper.CombatRunner(player, [monster]);

        Assert.AreEqual(100, player.Archetype.CurrentResource);
        Assert.AreEqual(elapsedBefore + 1, skill.ElapsedTime);
        Assert.AreEqual(1, monster.AttackCount);

        _inputManagerMock.Verify(x => x.ReadMenuChoice(1, true), Times.Exactly(2));

        VerifyMenuReads(4);

        _outputManagerMock.Verify(x => x.WriteLine(
            "Invalid skill selection. Please try again.",
            ConsoleColor.Red), Times.Once);
    }

    [TestMethod]
    public void CombatRunner_MenuNavigation_DoesNotUseDirectNumericOrTextInput()
    {
        var player = CreateTestPlayer();
        var skill = CreateTestMagicSkill();

        player.Archetype.Skills.Add(skill);

        Choose(2, 0, 3);

        _combatHelper.CombatRunner(player, [CreateTestMonster()]);

        _inputManagerMock.Verify(x => x.ReadBoundedInt(
            It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);

        _inputManagerMock.Verify(x => x.ReadString(
            It.IsAny<string>(), It.IsAny<string[]?>()), Times.Never);
    }

    #endregion

    #region Combat Presentation

    [TestMethod]
    public void CombatRunner_DisplaysCurrentAndMaximumPlayerHealth()
    {
        var player = CreateTestPlayer();

        player.CurrentHealth = 75;

        Choose(3);

        _combatHelper.CombatRunner(player, [CreateTestMonster()]);

        _outputManagerMock.Verify(x => x.WriteLine(
            "Health: 75/100",
            ConsoleColor.Green), Times.Once);
    }

    [TestMethod]
    public void CombatRunner_DisplaysArchetypeResourceNameAndCapacity()
    {
        var player = CreateTestPlayer(20, 5);

        Choose(3);

        _combatHelper.CombatRunner(player, [CreateTestMonster()]);

        // Encounter initialization restores the player's resources.
        _outputManagerMock.Verify(x => x.WriteLine(
            "Energy: 20/20",
            ConsoleColor.Cyan), Times.Once);
    }

    [TestMethod]
    public void CombatRunner_DisplaysOnlyLivingEnemies()
    {
        var player = CreateTestPlayer();

        var alive = CreateTestMonster();
        alive.Name = "Living Enemy";
        alive.CurrentHealth = 75;

        var defeated = CreateTestMonster();
        defeated.Name = "Defeated Enemy";
        defeated.CurrentHealth = 0;

        Choose(3);

        _combatHelper.CombatRunner(player, [alive, defeated]);

        _outputManagerMock.Verify(x => x.WriteLine(
            "Living Enemy [Level: 1, Health: 75/100, Damage: Martial]",
            ConsoleColor.White), Times.Once);

        _outputManagerMock.Verify(x => x.WriteLine(
            It.Is<string>(s => s.Contains("Defeated Enemy [Level:")),
            ConsoleColor.White), Times.Never);
    }

    [TestMethod]
    public void CombatRunner_PlayerDoT_DisplaysHealthAfterDamageIsApplied()
    {
        var player = CreateTestPlayer();

        player.ActiveEffectManager.Register(
            CreateDoT(ElementType.Fire, 10, 3));

        Choose(3);

        _combatHelper.CombatRunner(player, [CreateTestMonster()]);

        _outputManagerMock.Verify(x => x.WriteLine(
            "Health: 90/100",
            ConsoleColor.Green), Times.Once);
    }

    [TestMethod]
    public void CombatRunner_SkillOnCooldown_DisplaysRemainingCooldownTurns()
    {
        var player = CreateTestPlayer();

        var skill = CreateTestMagicSkill();
        skill.Reset();

        player.Archetype.Skills.Add(skill);

        Choose(2, 3);

        _combatHelper.CombatRunner(player, [CreateTestMonster()]);

        _outputManagerMock.Verify(x => x.WriteLine(
            $"{skill.Name} [Unavailable: Cooldown: 2 turns remaining.]",
            ConsoleColor.DarkRed), Times.Once);

        _inputManagerMock.Verify(x => x.ReadMenuChoice(
            It.IsAny<int>(), true), Times.Never);
    }

    [TestMethod]
    public void CombatRunner_SkillExceedsMaximumResources_DisplaysCapacityRequirement()
    {
        var player = CreateTestPlayer(5, 5);

        var skill = CreateTestMagicSkill();

        player.Archetype.Skills.Add(skill);

        Choose(2, 3);

        _combatHelper.CombatRunner(player, [CreateTestMonster()]);

        _outputManagerMock.Verify(x => x.WriteLine(
            $"{skill.Name} [Unavailable: Requires 10 Energy (maximum: 5).]",
            ConsoleColor.DarkRed), Times.Once);

        Assert.AreEqual(5, player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void CombatRunner_LockedSkill_IsNotDisplayedOrSelectable()
    {
        var player = CreateTestPlayer();

        var skill = CreateTestMagicSkill();
        skill.Name = "Locked Skill";
        skill.RequiredLevel = 5;

        player.Archetype.Skills.Add(skill);

        Choose(2, 3);

        _combatHelper.CombatRunner(player, [CreateTestMonster()]);

        _outputManagerMock.Verify(x => x.WriteLine(
            It.Is<string>(s => s.Contains(skill.Name)),
            It.IsAny<ConsoleColor>()), Times.Never);

        _outputManagerMock.Verify(x => x.WriteLine(
            "\nUnavailable Skills",
            ConsoleColor.Yellow), Times.Never);

        _outputManagerMock.Verify(x => x.WriteLine(
            "No skills available to use currently.",
            ConsoleColor.Red), Times.Once);

        _inputManagerMock.Verify(x => x.ReadMenuChoice(
            It.IsAny<int>(), true), Times.Never);
    }

    [TestMethod]
    public void CombatRunner_ChargingUltimate_DisplaysRemainingChargeTurns()
    {
        var player = CreateTestPlayer();

        var ultimate = new UltimateSkill
        {
            Name = "Test Ultimate",
            RequiredLevel = 1,
            Cost = 20,
            Power = 50,
            Cooldown = 3,
            ElapsedTime = 1,
            TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Ultimate,
            DamageType = DamageType.Magical
        };

        player.Archetype.Skills.Add(ultimate);

        Choose(2, 3);

        _combatHelper.CombatRunner(player, [CreateTestMonster()]);

        _outputManagerMock.Verify(x => x.WriteLine(
            "Test Ultimate [Unavailable: Charging: 2 turns remaining.]",
            ConsoleColor.DarkRed), Times.Once);

        Assert.AreEqual(100, player.Archetype.CurrentResource);
        Assert.AreEqual(2, ultimate.ElapsedTime);
    }

    [TestMethod]
    public void CombatRunner_MixedSkillAvailability_OnlyUnlockedSkillsAreDisplayedAndUsableSkillsAreSelectable()
    {
        var player = CreateTestPlayer();

        var ready = CreateTestMagicSkill();
        ready.Name = "Ready Skill";

        var waiting = CreateTestMagicSkill();
        waiting.Name = "Waiting Skill";
        waiting.Reset();

        var locked = CreateTestMagicSkill();
        locked.Name = "Locked Skill";
        locked.RequiredLevel = 10;

        var excluded = CreateTestMagicSkill();
        excluded.Name = "Excluded Skill";
        excluded.Cost = 101;

        foreach (var skill in new[] { ready, waiting, locked, excluded })
            player.Archetype.Skills.Add(skill);

        Choose(2, 0, 3);

        _combatHelper.CombatRunner(player, [CreateTestMonster()]);

        _inputManagerMock.Verify(x => x.ReadMenuChoice(1, true), Times.Once);

        _outputManagerMock.Verify(x => x.WriteLine(
            It.Is<string>(s => s.StartsWith("1. Ready Skill")),
            It.IsAny<ConsoleColor>()), Times.Once);

        foreach (var unavailable in new[] { waiting, excluded })
        {
            _outputManagerMock.Verify(x => x.WriteLine(
                It.Is<string>(s => s.StartsWith($"{unavailable.Name} [Unavailable:")),
                ConsoleColor.DarkRed), Times.Once);

            _outputManagerMock.Verify(x => x.WriteLine(
                It.Is<string>(s => s.StartsWith($"2. {unavailable.Name}")),
                It.IsAny<ConsoleColor>()), Times.Never);
        }

        _outputManagerMock.Verify(x => x.WriteLine(
            It.Is<string>(s => s.Contains(locked.Name)),
            It.IsAny<ConsoleColor>()), Times.Never);
    }

    #endregion

    #region Target Selection Safety

    [TestMethod]
    public void CombatRunner_EmptyMonsterCollection_DoesNotPromptForAction()
    {
        var player = CreateTestPlayer(100, 25);

        _combatHelper.CombatRunner(player, []);

        Assert.AreEqual(100, player.Archetype.CurrentResource);
        Assert.AreEqual(100, player.CurrentHealth);

        VerifyMenuReads(0);

        _inputManagerMock.Verify(x => x.Selector(
            It.IsAny<List<Monster>>(),
            It.IsAny<Func<Monster, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Monster, ConsoleColor>>()), Times.Never);
    }

    [TestMethod]
    public void CombatRunner_SingleLivingTarget_AutomaticallySelectsTarget()
    {
        var player = CreateTestPlayer();

        EquipTestWeapon(player);

        var monster = CreateTestMonster();
        monster.CurrentHealth = 1;

        Choose(1);

        _combatHelper.CombatRunner(player, [monster]);

        Assert.IsTrue(monster.CurrentHealth <= 0);

        _inputManagerMock.Verify(x => x.Selector(
            It.IsAny<List<Monster>>(),
            It.IsAny<Func<Monster, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Monster, ConsoleColor>>()), Times.Never);
    }

    [TestMethod]
    public void CombatRunner_MultipleTargets_SelectorDisplaysLevelAndHealth()
    {
        var player = CreateTestPlayer();

        var first = CreateTestMonster();
        first.Name = "First Monster";
        first.CurrentHealth = 75;

        var second = CreateTestMonster();
        second.Name = "Second Monster";

        Choose(1, 3);

        _inputManagerMock.Setup(x => x.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
            .Returns((List<Monster> items, Func<Monster, string> formatter,
                string _, Func<Monster, ConsoleColor>? _) =>
            {
                Assert.AreEqual(2, items.Count);

                Assert.AreEqual(
                    "First Monster [Level: 1, Health: 75/100, Damage: Martial]",
                    formatter(first));

                return null;
            });

        _combatHelper.CombatRunner(player, [first, second]);

        VerifyMenuReads(2);
    }

    [TestMethod]
    public void CombatRunner_AttackTargetNotInEncounter_RejectsSelectionWithoutConsumingTurn()
    {
        var player = CreateTestPlayer();

        EquipTestWeapon(player);

        var weapon = player.Equipment.OfType<Weapon>().Single();
        var originalDurability = weapon.Durability;

        var first = CreateTestMonster();
        var second = CreateTestMonster();

        var unrelated = CreateTestMonster();
        unrelated.Name = first.Name;
        unrelated.Id = first.Id;

        Choose(1, 3);

        _inputManagerMock.Setup(x => x.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
            .Returns(unrelated);

        _combatHelper.CombatRunner(player, [first, second]);

        Assert.AreEqual(originalDurability, weapon.Durability);
        Assert.AreEqual(100, unrelated.CurrentHealth);

        Assert.AreEqual(1, first.AttackCount);
        Assert.AreEqual(1, second.AttackCount);

        VerifyMenuReads(2);
    }

    [TestMethod]
    public void CombatRunner_TargetDefeatedDuringSelection_RejectsStaleTarget()
    {
        var player = CreateTestPlayer();

        EquipTestWeapon(player);

        var weapon = player.Equipment.OfType<Weapon>().Single();
        var originalDurability = weapon.Durability;

        var first = CreateTestMonster();
        var second = CreateTestMonster();

        Choose(1, 3);

        _inputManagerMock.Setup(x => x.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
            .Returns(() =>
            {
                first.CurrentHealth = 0;

                return first;
            });

        _combatHelper.CombatRunner(player, [first, second]);

        Assert.AreEqual(originalDurability, weapon.Durability);

        Assert.AreEqual(0, first.CurrentHealth);
        Assert.AreEqual(0, first.AttackCount);
        Assert.AreEqual(1, second.AttackCount);

        VerifyMenuReads(2);

        _outputManagerMock.Verify(x => x.WriteLine(
            "The selected target is no longer available.",
            ConsoleColor.Red), Times.Once);
    }

    #endregion

    #region Runtime Skill Revalidation

    [TestMethod]
    public void CombatRunner_SkillBecomesUnavailableDuringSelection_DoesNotActivateSkill()
    {
        var player = CreateTestPlayer();
        var monster = CreateTestMonster();

        var skill = CreateTestMagicSkill();

        player.Archetype.Skills.Add(skill);

        Choose(2, 3);

        _inputManagerMock.Setup(x => x.ReadMenuChoice(1, true))
            .Returns(() =>
            {
                skill.Reset();

                return 1;
            });

        _combatHelper.CombatRunner(player, [monster]);

        Assert.AreEqual(100, player.Archetype.CurrentResource);

        // The explicit skipped turn advances the cooldown normally.
        Assert.AreEqual(1, skill.ElapsedTime);

        Assert.AreEqual(1, monster.AttackCount);

        VerifyMenuReads(3);

        _outputManagerMock.Verify(x => x.WriteLine(
            $"{skill.Name}: Cooldown: 2 turns remaining.",
            ConsoleColor.Red), Times.Once);
    }

    [TestMethod]
    public void CombatRunner_SkillRemovedDuringTargetSelection_DoesNotActivateSkill()
    {
        var player = CreateTestPlayer();

        var skill = CreateTestMagicSkill();
        var elapsedBefore = skill.ElapsedTime;

        player.Archetype.Skills.Add(skill);

        var first = CreateTestMonster();
        var second = CreateTestMonster();

        Choose(2, 1, 3);

        _inputManagerMock.Setup(x => x.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
            .Returns(() =>
            {
                player.Archetype.Skills.Remove(skill);

                return first;
            });

        _combatHelper.CombatRunner(player, [first, second]);

        Assert.AreEqual(100, player.Archetype.CurrentResource);

        // Removed skills are no longer advanced by the player's round processing.
        Assert.AreEqual(elapsedBefore, skill.ElapsedTime);

        Assert.AreEqual(1, first.AttackCount);
        Assert.AreEqual(1, second.AttackCount);

        VerifyMenuReads(3);

        _outputManagerMock.Verify(x => x.WriteLine(
            $"{skill.Name}: This skill does not belong to the player.",
            ConsoleColor.Red), Times.Once);
    }

    [TestMethod]
    public void CombatRunner_SkillCostChangesDuringSelection_DoesNotConsumeResources()
    {
        var player = CreateTestPlayer();

        var skill = CreateTestMagicSkill();
        var elapsedBefore = skill.ElapsedTime;

        player.Archetype.Skills.Add(skill);

        Choose(2, 3);

        _inputManagerMock.Setup(x => x.ReadMenuChoice(1, true))
            .Returns(() =>
            {
                skill.Cost = 101;

                return 1;
            });

        _combatHelper.CombatRunner(player, [CreateTestMonster()]);

        Assert.AreEqual(100, player.Archetype.CurrentResource);
        Assert.AreEqual(elapsedBefore + 1, skill.ElapsedTime);

        VerifyMenuReads(3);

        _outputManagerMock.Verify(x => x.WriteLine(
            $"{skill.Name}: Requires 101 Energy (maximum: 100).",
            ConsoleColor.Red), Times.Once);
    }

    [TestMethod]
    public void CombatRunner_UnsupportedSkillTargetType_DoesNotReportSuccessfulActivation()
    {
        var player = CreateTestPlayer();

        var skill = CreateTestMagicSkill();
        skill.TargetType = (TargetType)999;

        var elapsedBefore = skill.ElapsedTime;

        player.Archetype.Skills.Add(skill);

        Choose(2, 1, 3);

        var monster = CreateTestMonster();

        _combatHelper.CombatRunner(player, [monster]);

        Assert.AreEqual(100, player.Archetype.CurrentResource);
        Assert.AreEqual(elapsedBefore + 1, skill.ElapsedTime);
        Assert.AreEqual(1, monster.AttackCount);

        VerifyMenuReads(3);

        _outputManagerMock.Verify(x => x.WriteLine(
            "Unsupported combat skill target type.",
            ConsoleColor.Red), Times.Once);
    }

    #endregion
}