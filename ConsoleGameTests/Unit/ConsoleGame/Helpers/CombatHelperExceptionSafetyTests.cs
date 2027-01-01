using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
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
public class CombatHelperExceptionSafetyTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private CombatHelper _sut = null!;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>();
        _output = new Mock<IOutputManager>();
        _input.Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(),
                It.IsAny<bool>()))
            .Throws(new AssertFailedException("Unexpected combat menu prompt."));
        _input.Setup(x => x.ConfirmAction("making a follow-up attack"))
            .Returns(false);
        var equipmentHelper = new EquipmentHelper(_input.Object, _output.Object, NullLogger<EquipmentHelper>.Instance);
        var consumableHelper = new CombatConsumableHelper(_input.Object,
            _output.Object, NullLogger<CombatConsumableHelper>.Instance);
        var itemHelper = new CombatItemHelper(equipmentHelper, consumableHelper);
        _sut = new CombatHelper(
            _input.Object, _output.Object, itemHelper,
            new CombatRoundCoordinator(new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance),
                NullLogger<CombatRoundCoordinator>.Instance, NullLogger<DamageResolver>.Instance),
            new CombatDisplayHelper(
                new CombatActionDisplayHelper(_output.Object),
                new CombatMenuDisplayHelper(_output.Object)),
            new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance),
            NullLogger<CombatHelper>.Instance);
    }


    private static IRandomProvider FixedRandom()
    {
        var random = new Mock<IRandomProvider>();
        random.Setup(r => r.NextDouble()).Returns(0.99);
        return random.Object;
    }

    private static Player Player(int maxResource = 100)
    {
        var player = new Player(FixedRandom())
        {
            Name = "Combat helper test player",
            Level = 1,
            MaxHealth = 100,
            CurrentHealth = 100,
            DodgeChance = 0,
            Archetype = new Archetype(maxResource)
            {
                Name = "Tester",
                ArchetypeType = ArchetypeType.Martial,
                HealthBase = 10,
                Speed = 10,
                MagicBonus = 50M,
                ResourceName = "Energy",
                Skills = []
            }
        };
        player.Inventory = new Inventory { Player = player, Capacity = 1000M, Items = [] };
        Assert.AreSame(player, player.Inventory.Player);
        return player;
    }

    // Script the monster's outgoing action to finish the encounter, while
    // leaving its real incoming damage resolution intact.
    private class EndsEncounterMonster() : Monster(FixedRandom())
    {
        public int Attacks { get; private set; }

        public override AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies)
        {
            Attacks++;
            CurrentHealth = 0;
            return new AttackResolutionResult(0, 0, DamageType.Martial, 0, 0, null, false, false);
        }
    }

    private static EndsEncounterMonster Monster(int health = 100, string name = "Goblin") =>
        new EndsEncounterMonster
        {
            Name = name,
            Level = 1,
            MaxHealth = health,
            CurrentHealth = health,
            AggressionLevel = 0,
            AttackPower = 1,
            DodgeChance = 0,
            DamageType = DamageType.Martial
        };

    private static Weapon GiveWeapon(Player player, bool equip)
    {
        var weapon = new Weapon
        {
            Name = "Test sword",
            AttackPower = 30,
            Durability = Item.MAX_DURABILITY,
            RequiredLevel = 1,
            DamageType = DamageType.Martial
        };

        player.Inventory.AddItem(weapon);

        if (equip)
            player.Equip(weapon);

        return weapon;
    }

    private static Consumable GivePotion(Player player, int durability = 1)
    {
        var potion = new Consumable
        {
            Name = "Potion",
            RequiredLevel = 1,
            ConsumableType = ConsumableType.Health,
            Power = 20,
            Durability = durability
        };

        player.Inventory.AddItem(potion);
        return potion;
    }

    private static MagicSkill DamageSkill(TargetType targetType = TargetType.SingleEnemy,
        int cost = 10, int power = 50)
    {
        var skill = new MagicSkill
        {
            Name = "Blast", RequiredLevel = 1, Cost = cost,
            Power = power, Cooldown = 2,
            TargetType = targetType,
            SkillCategory = SkillCategory.Basic,
            DamageType = DamageType.Magical
        };
        skill.InitializeSkill(1);
        return skill;
    }

    private static SupportSkill HealingSkill()
    {
        var skill = new SupportSkill
        {
            Name = "Heal", RequiredLevel = 1,
            Cost = 10, Power = 5, Cooldown = 3, Duration = 0,
            TargetType = TargetType.Self,
            SkillCategory = SkillCategory.Support,
            StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost
        };
        skill.InitializeSkill(1);
        return skill;
    }

    // Guard against infinite loops if an action fails and CombatHelper requests
    // more menu input than expected. The same mock handles normal and skill menus.
    private void Choices(params int[] values)
    {
        var pending = new Queue<int>(values);

        _input.Setup(x => x.ReadMenuChoice(
                It.IsAny<int>(), It.IsAny<bool>()))
            .Returns(() => pending.Count > 0
                ? pending.Dequeue()
                : throw new AssertFailedException("Unexpected extra combat menu choice."));
    }

    private void VerifyMenuReads(int count) =>
        _input.Verify(x => x.ReadMenuChoice(
            It.IsAny<int>(), It.IsAny<bool>()), Times.Exactly(count));

    private void AssertSkipOnce() =>
        _output.Verify(x => x.WriteLine(
            It.Is<string>(s => s.Contains("Skipping Turn")),
            It.IsAny<ConsoleColor>()), Times.Once);

    [TestMethod]
    public void Combat_SkillCancelled_DoesNotConsumeTurnOrResources()
    {
        var player = Player();
        var skill = DamageSkill();
        player.Archetype.Skills.Add(skill);
        var enemy = Monster();
        // Use Skill, cancel at the skill prompt (0), then Skip Turn.
        Choices(2, 0, 3);

        _sut.CombatRunner(player, [enemy]);

        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.IsFalse(skill.IsOnCooldown);
        AssertSkipOnce();
        _input.Verify(x => x.ReadMenuChoice(
            It.IsAny<int>(),
            It.IsAny<bool>()), Times.Exactly(3));
    }

    [TestMethod]
    public void Combat_SkillTargetCancelled_DoesNotConsumeResources()
    {
        var player = Player();
        var skill = DamageSkill();
        player.Archetype.Skills.Add(skill);
        var first = Monster(name: "A");
        var second = Monster(name: "B");
        Choices(2, 1, 3); // Skill, first skill, cancel target, then skip.
        _input.Setup(x => x.Selector(
                It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(), It.IsAny<Func<Monster, ConsoleColor>>()))
            .Returns((Monster?)null);

        _sut.CombatRunner(player, [first, second]);

        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.IsFalse(skill.IsOnCooldown);
        _output.Verify(x => x.WriteLine(
            It.Is<string>(s => s.Contains("Skill use cancelled")),
            ConsoleColor.Red), Times.Once);
        AssertSkipOnce();
    }

    [TestMethod]
    public void Combat_SkillOnCooldown_DisplaysUnavailableAndAllowsOtherAction()
    {
        var player = Player();
        var skill = DamageSkill();
        skill.Reset();
        player.Archetype.Skills.Add(skill);
        Choices(2, 3); // Skill unavailable; skip instead.
        _sut.CombatRunner(player, [Monster()]);

        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        AssertSkipOnce();
        _output.Verify(x => x.WriteLine(
            It.Is<string>(s => s.Contains("No skills available")),
            ConsoleColor.Red), Times.Once);
    }

    [TestMethod]
    public void Combat_SkillInsufficientResources_DoesNotConsumeTurn()
    {
        // CombatRunner restores resources to MaxResource when an encounter starts.
        // A skill whose Cost exceeds that maximum must not be selectable.
        var player = Player(maxResource: 5);
        var skill = DamageSkill(cost: 10);
        player.Archetype.Skills.Add(skill);
        Choices(2, 3);

        _sut.CombatRunner(player, [Monster()]);

        Assert.AreEqual(5, player.Archetype.CurrentResource);
        Assert.IsFalse(skill.IsOnCooldown);
        AssertSkipOnce();
        _output.Verify(x => x.WriteLine(
            It.Is<string>(s => s.Contains("No skills available")),
            ConsoleColor.Red), Times.Once);
    }

    [TestMethod]
    public void Combat_SelfSupportSkill_Success_OffersFollowUpAttack()
    {
        var player = Player();
        player.CurrentHealth = 80;
        var skill = HealingSkill();
        player.Archetype.Skills.Add(skill);
        GiveWeapon(player, equip: true);
        var enemy = Monster(health: 1);
        Choices(2, 1);
        _input.Setup(x => x.ConfirmAction("making a follow-up attack"))
            .Returns(true);

        _sut.CombatRunner(player, [enemy]);

        Assert.AreEqual(85, player.CurrentHealth);
        Assert.IsTrue(enemy.CurrentHealth <= 0);
        Assert.AreEqual(0, enemy.Attacks);
        Assert.AreEqual(1, skill.ElapsedTime);
        VerifyMenuReads(2);
        Assert.AreEqual(Math.Min(player.Archetype.MaxResource,
                player.Archetype.MaxResource - skill.Cost + player.Archetype.RecoveryRate),
            player.Archetype.CurrentResource);
        _input.Verify(x => x.ConfirmAction(
            "making a follow-up attack"), Times.Once);
    }

    [TestMethod]
    public void Combat_AllEnemiesSkill_KillsMultipleMonsters_CleansUpEach()
    {
        var player = Player();
        var skill = DamageSkill(TargetType.AllEnemies);
        player.Archetype.Skills.Add(skill);
        var first = Monster(health: 1, name: "A");
        var second = Monster(health: 1, name: "B");
        first.ActiveEffectManager.Register(DoT());
        second.ActiveEffectManager.Register(DoT());
        Choices(2, 1);

        _sut.CombatRunner(player, [first, second]);

        Assert.IsTrue(first.CurrentHealth <= 0);
        Assert.IsTrue(second.CurrentHealth <= 0);
        Assert.AreEqual(0, first.Attacks);
        Assert.AreEqual(0, second.Attacks);
        Assert.AreEqual(1, skill.ElapsedTime);
        VerifyMenuReads(2);
        Assert.AreEqual(0, first.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(0, second.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(Math.Min(player.Archetype.MaxResource,
                player.Archetype.MaxResource - skill.Cost + player.Archetype.RecoveryRate),
            player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void Combat_ConsumableUseFails_DoesNotConsumeTurn()
    {
        var player = Player();
        var potion = GivePotion(player, durability: 0);
        Choices(3, 4); // Consumable failure, then skip (four options exist).
        _input.Setup(x => x.SelectItem(It.IsAny<string>(),
                It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(potion);

        _sut.CombatRunner(player, [Monster()]);

        Assert.AreEqual(0, potion.Durability);
        Assert.IsTrue(player.Inventory.Items.Contains(potion));
        Assert.AreEqual(100, player.CurrentHealth);
        VerifyMenuReads(2);
        _input.Verify(x => x.ConfirmAction(
            "making a follow-up attack"), Times.Never);
        AssertSkipOnce();
    }

    [TestMethod]
    public void Combat_ConsumableUseSucceeds_OffersFollowUpAttack()
    {
        var player = Player();
        player.CurrentHealth = 50;
        GiveWeapon(player, equip: true);
        var potion = GivePotion(player);
        var enemy = Monster(health: 1);
        Choices(3);
        _input.Setup(x => x.SelectItem(It.IsAny<string>(),
                It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(potion);
        _input.Setup(x => x.ConfirmAction("making a follow-up attack"))
            .Returns(true);

        _sut.CombatRunner(player, [enemy]);

        Assert.AreEqual(70, player.CurrentHealth);
        Assert.IsFalse(player.Inventory.Items.Contains(potion));
        Assert.IsNull(potion.Inventory);
        Assert.IsNull(potion.InventoryId);
        Assert.IsTrue(enemy.CurrentHealth <= 0);
        Assert.AreEqual(0, enemy.Attacks);
        VerifyMenuReads(1);
        _input.Verify(x => x.ConfirmAction(
            "making a follow-up attack"), Times.Once);
    }

    [TestMethod]
    public void Combat_AttackWithoutWeapon_EquipsWeaponAndRetries()
    {
        var player = Player();
        var weapon = GiveWeapon(player, equip: false);
        var enemy = Monster(health: 1);
        Choices(1, 1);
        _input.Setup(x => x.SelectItem(It.IsAny<string>(),
                It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(weapon);

        _sut.CombatRunner(player, [enemy]);

        Assert.IsTrue(weapon.IsEquipped());
        Assert.IsTrue(enemy.CurrentHealth <= 0);
        Assert.AreEqual(0, enemy.Attacks);
        Assert.AreEqual(Item.MAX_DURABILITY - 1, weapon.Durability);
        _input.Verify(x => x.SelectItem(It.IsAny<string>(),
            It.IsAny<List<Item>>(), It.IsAny<string?>()), Times.Once);
        _input.Verify(x => x.ReadMenuChoice(
            It.IsAny<int>(),
            It.IsAny<bool>()), Times.Exactly(2));
    }

    // This subclass models a programming fault inside Activate(), rather than
    // a recognized gameplay failure (cooldown, cost, invalid target, etc.).
    private sealed class CrashingSkill : MagicSkill
    {
        public InvalidOperationException Failure { get; } = new("Unexpected damage processing bug");

        public override SkillResolutionResult Activate(ITargetable caster,
            ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
            => throw Failure;
    }

    private static ActiveEffect DoT() => new(
        ActiveEffectType.ElementalDamageOverTime,
        new ElementalDamageOverTimeEffectKey(ElementType.Fire), 1, 3);

    [TestMethod]
    public void Combat_UnexpectedSkillException_PropagatesAndClearsEffects()
    {
        var player = Player();
        var skill = new CrashingSkill
        {
            Name = "Crashing skill", RequiredLevel = 1, Cost = 10,
            Power = 10, Cooldown = 2, TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Basic, DamageType = DamageType.Magical
        };
        skill.InitializeSkill(1);
        player.Archetype.Skills.Add(skill);
        var enemy = Monster();
        player.ActiveEffectManager.Register(DoT());
        enemy.ActiveEffectManager.Register(DoT());
        Choices(2, 1);

        var actual = Assert.ThrowsException<InvalidOperationException>(() => _sut.CombatRunner(player, [enemy]));

        Assert.AreSame(skill.Failure, actual);
        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.AreEqual(0, enemy.Attacks);
        AssertEffectsCleared(player, enemy);
        VerifyMenuReads(2);
        _output.Verify(x => x.Clear(), Times.Once);
    }

    private sealed class ThrowsWhenDamagedMonster : EndsEncounterMonster
    {
        public InvalidOperationException Failure { get; } = new("Target damage failed");

        public override AttackResolutionResult TakeDamage(AttackDamage attack)
            => throw Failure;
    }

    [TestMethod]
    public void Combat_MultiTargetSkillPartialFailure_DoesNotGrantFreeTurn()
    {
        // First monster is damaged before the second monster throws. The helper
        // must not re-open the action menu as if nothing happened.
        var player = Player();
        var skill = DamageSkill(TargetType.AllEnemies, power: 5);
        player.Archetype.Skills.Add(skill);
        var first = Monster(health: 100, name: "First");
        var second = new ThrowsWhenDamagedMonster
        {
            Name = "Second", Level = 1, MaxHealth = 100,
            CurrentHealth = 100, AggressionLevel = 0,
            AttackPower = 1, DodgeChance = 0, DamageType = DamageType.Martial
        };
        player.ActiveEffectManager.Register(DoT());
        first.ActiveEffectManager.Register(DoT());
        second.ActiveEffectManager.Register(DoT());
        Choices(2, 1); // No extra choice is provided after the partial action.

        // A real damage skill applies 2.5 damage (rounded to 3) before the second target throws.
        var actual =
            Assert.ThrowsException<InvalidOperationException>(() => _sut.CombatRunner(player, [first, second]));

        Assert.AreSame(second.Failure, actual);
        Assert.AreEqual(97, first.CurrentHealth, "The first target was already damaged.");
        Assert.AreEqual(100, second.CurrentHealth);
        Assert.AreEqual(player.Archetype.MaxResource - skill.Cost, player.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime, "The skill resets without a completed round advancing its cooldown.");
        Assert.AreEqual(0, first.Attacks);
        Assert.AreEqual(0, second.Attacks);
        AssertEffectsCleared(player, first, second);
        VerifyMenuReads(2);
        _output.Verify(x => x.Clear(), Times.Once);
    }

    private static void AssertEffectsCleared(Player player, params Monster[] monsters)
    {
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
        foreach (var monster in monsters)
            Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count, monster.Name);
    }

    private static ThrowsWhenDamagedMonster FaultyTarget() => new()
    {
        Name = "Faulty target",
        Level = 1,
        MaxHealth = 100,
        CurrentHealth = 100,
        AggressionLevel = 0,
        DamageType = DamageType.Martial,
        DodgeChance = 0
    };

    private sealed class RejectedSkill(Exception failure) : MagicSkill
    {
        public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null,
            List<ITargetable>? multipleEnemies = null)
            => throw failure;
    }

    [DataTestMethod]
    [DataRow(typeof(SkillCooldownException))]
    [DataRow(typeof(SkillResourceException))]
    [DataRow(typeof(InvalidTargetException))]
    [DataRow(typeof(InvalidSkillLevelException))]
    [DataRow(typeof(InvalidSkillConfigurationException))]
    public void Combat_RecognizedSkillExceptionBeforeApplication_AllowsAnotherAction(Type exceptionType)
    {
        var player = Player();
        var enemy = Monster();
        var failure = (Exception)Activator.CreateInstance(exceptionType, "Scripted validation failure")!;
        var skill = new RejectedSkill(failure)
        {
            Name = "Rejected skill", RequiredLevel = 1, Cost = 10, Power = 20, Cooldown = 3,
            TargetType = TargetType.SingleEnemy, SkillCategory = SkillCategory.Basic, DamageType = DamageType.Magical
        };
        skill.InitializeSkill(1);
        var elapsedBefore = skill.ElapsedTime;
        player.Archetype.Skills.Add(skill);
        Choices(2, 1, 3);

        _sut.CombatRunner(player, [enemy]);

        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.AreEqual(elapsedBefore + 1, skill.ElapsedTime);
        Assert.AreEqual(1, enemy.Attacks);
        AssertSkipOnce();
        VerifyMenuReads(3);
        _output.Verify(x => x.WriteLine(failure.Message, ConsoleColor.Red), Times.Once);
        _input.Verify(x => x.ConfirmAction(
            "making a follow-up attack"), Times.Never);
    }

    [TestMethod]
    public void Combat_HealingSkillWithoutApplicableTarget_RefundsCostAndAllowsAnotherAction()
    {
        var player = Player();
        var enemy = Monster();
        var skill = HealingSkill();
        var elapsedBefore = skill.ElapsedTime;
        player.Archetype.Skills.Add(skill);
        Choices(2, 1, 3);

        _sut.CombatRunner(player, [enemy]);

        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.AreEqual(elapsedBefore + 1, skill.ElapsedTime);
        Assert.AreEqual(1, enemy.Attacks);
        AssertSkipOnce();
        VerifyMenuReads(3);
        _input.Verify(x => x.ConfirmAction(
            "making a follow-up attack"), Times.Never);
    }

    [TestMethod]
    public void Combat_UnexpectedInputException_PropagatesOriginalExceptionAndClearsEffects()
    {
        var player = Player();
        var enemy = Monster();
        player.ActiveEffectManager.Register(DoT());
        enemy.ActiveEffectManager.Register(DoT());
        var failure = new InvalidOperationException("Input failed");
        _input.Setup(x => x.ReadMenuChoice(
            It.IsAny<int>(),
            It.IsAny<bool>())).Throws(failure);

        var actual = Assert.ThrowsException<InvalidOperationException>(() => _sut.CombatRunner(player, [enemy]));

        Assert.AreSame(failure, actual);
        Assert.AreEqual(99, player.CurrentHealth);
        Assert.AreEqual(100, enemy.CurrentHealth);
        Assert.AreEqual(0, enemy.Attacks);
        AssertEffectsCleared(player, enemy);
        VerifyMenuReads(1);
        _output.Verify(x => x.Clear(), Times.Once);
    }

    private sealed class ThrowsWhenAttackingMonster : EndsEncounterMonster
    {
        public InvalidOperationException Failure { get; } = new("Monster action failed");

        public override AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies) => throw Failure;
    }

    [TestMethod]
    public void Combat_UnexpectedMonsterAttackException_ClearsEffectsWithoutCompletingRound()
    {
        var player = Player();
        var enemy = new ThrowsWhenAttackingMonster
            { Name = "Faulty enemy", Level = 1, MaxHealth = 100, CurrentHealth = 100, AggressionLevel = 0 };
        var skill = DamageSkill();
        skill.Reset();
        player.Archetype.Skills.Add(skill);
        player.ActiveEffectManager.Register(DoT());
        enemy.ActiveEffectManager.Register(DoT());
        Choices(3);

        var actual = Assert.ThrowsException<InvalidOperationException>(() => _sut.CombatRunner(player, [enemy]));

        Assert.AreSame(enemy.Failure, actual);
        Assert.AreEqual(99, player.CurrentHealth);
        Assert.AreEqual(99, enemy.CurrentHealth);
        Assert.AreEqual(0, skill.ElapsedTime, "An interrupted round must not advance cooldowns.");
        AssertEffectsCleared(player, enemy);
        VerifyMenuReads(1);
    }

    [TestMethod]
    public void Combat_ConsumableFollowUpUnexpectedException_DoesNotUndoSuccessfulConsumption()
    {
        var player = Player();
        player.CurrentHealth = 50;

        var potion = GivePotion(player);
        var weapon = GiveWeapon(player, equip: true);
        var enemy = FaultyTarget();

        player.ActiveEffectManager.Register(DoT());
        enemy.ActiveEffectManager.Register(DoT());

        Choices(3);

        _input.Setup(x => x.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(potion);

        _input.Setup(x => x.ConfirmAction("making a follow-up attack"))
            .Returns(true);

        var actual = Assert.ThrowsException<InvalidOperationException>(() =>
            _sut.CombatRunner(player, [enemy]));

        Assert.AreSame(enemy.Failure, actual);
        Assert.AreEqual(69, player.CurrentHealth);
        Assert.AreEqual(0, potion.Durability);
        Assert.IsFalse(player.Inventory.Items.Contains(potion));
        Assert.IsNull(potion.Inventory);
        Assert.IsNull(potion.InventoryId);
        Assert.AreEqual(Item.MAX_DURABILITY, weapon.Durability);

        Assert.AreEqual(0, enemy.Attacks);
        AssertEffectsCleared(player, enemy);

        VerifyMenuReads(1);

        _input.Verify(x => x.ConfirmAction("making a follow-up attack"), Times.Once);
    }

    [TestMethod]
    public void Combat_SupportFollowUpUnexpectedException_DoesNotUndoSuccessfulSkill()
    {
        var player = Player();
        player.CurrentHealth = 80;

        var skill = HealingSkill();
        player.Archetype.Skills.Add(skill);

        GiveWeapon(player, equip: true);

        var enemy = FaultyTarget();

        player.ActiveEffectManager.Register(DoT());
        enemy.ActiveEffectManager.Register(DoT());

        Choices(2, 1);

        _input.Setup(x => x.ConfirmAction("making a follow-up attack"))
            .Returns(true);

        var actual = Assert.ThrowsException<InvalidOperationException>(() =>
            _sut.CombatRunner(player, [enemy]));

        Assert.AreSame(enemy.Failure, actual);
        Assert.AreEqual(84, player.CurrentHealth);
        Assert.AreEqual(player.Archetype.MaxResource - skill.Cost, player.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);

        Assert.AreEqual(0, enemy.Attacks);
        AssertEffectsCleared(player, enemy);

        VerifyMenuReads(2);

        _input.Verify(x => x.ConfirmAction("making a follow-up attack"), Times.Once);
    }

    [TestMethod]
    public void Combat_MultiTargetSkillPartialLethalFailure_ClearsDefeatedAndSurvivingTargets()
    {
        var player = Player();
        var skill = DamageSkill(TargetType.AllEnemies);
        player.Archetype.Skills.Add(skill);
        var first = Monster(health: 1, name: "First");
        var second = FaultyTarget();
        var third = Monster(name: "Third");
        player.ActiveEffectManager.Register(DoT());
        first.ActiveEffectManager.Register(DoT());
        second.ActiveEffectManager.Register(DoT());
        third.ActiveEffectManager.Register(DoT());
        Choices(2, 1);

        var actual =
            Assert.ThrowsException<InvalidOperationException>(() => _sut.CombatRunner(player, [first, second, third]));

        Assert.AreSame(second.Failure, actual);
        Assert.IsTrue(first.CurrentHealth <= 0);
        Assert.AreEqual(100, second.CurrentHealth);
        Assert.AreEqual(100, third.CurrentHealth, "Targets after an exceptional failure must not be processed.");
        Assert.AreEqual(player.Archetype.MaxResource - skill.Cost, player.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.AreEqual(0, first.Attacks);
        Assert.AreEqual(0, second.Attacks);
        Assert.AreEqual(0, third.Attacks);
        AssertEffectsCleared(player, first, second, third);
        VerifyMenuReads(2);
    }

    #region Standardized Input Exception Safety

    [TestMethod]
    public void Combat_SkillMenuInputThrows_ClearsEffectsWithoutActivatingSkill()
    {
        var player = Player();
        var enemy = Monster();

        var skill = DamageSkill();
        var elapsedBefore = skill.ElapsedTime;

        player.Archetype.Skills.Add(skill);

        player.ActiveEffectManager.Register(DoT());
        enemy.ActiveEffectManager.Register(DoT());

        var expected = new InvalidOperationException("Skill menu input failed.");

        _input.Setup(x => x.ReadMenuChoice(3, false)).Returns(2);
        _input.Setup(x => x.ReadMenuChoice(1, true)).Throws(expected);

        var actual = Assert.ThrowsException<InvalidOperationException>(() =>
            _sut.CombatRunner(player, [enemy]));

        Assert.AreSame(expected, actual);

        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.AreEqual(elapsedBefore, skill.ElapsedTime);
        Assert.AreEqual(0, enemy.Attacks);

        AssertEffectsCleared(player, enemy);

        _output.Verify(x => x.Clear(), Times.Once);
    }

    [TestMethod]
    public void Combat_TargetSelectionThrows_DoesNotActivateSkillAndClearsEffects()
    {
        var player = Player();
        var first = Monster(name: "First");
        var second = Monster(name: "Second");

        var skill = DamageSkill();
        var elapsedBefore = skill.ElapsedTime;

        player.Archetype.Skills.Add(skill);

        player.ActiveEffectManager.Register(DoT());
        first.ActiveEffectManager.Register(DoT());
        second.ActiveEffectManager.Register(DoT());

        Choices(2, 1);

        var expected = new InvalidOperationException("Target selection failed.");

        _input.Setup(x => x.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
            .Throws(expected);

        var actual = Assert.ThrowsException<InvalidOperationException>(() =>
            _sut.CombatRunner(player, [first, second]));

        Assert.AreSame(expected, actual);

        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.AreEqual(elapsedBefore, skill.ElapsedTime);

        Assert.AreEqual(0, first.Attacks);
        Assert.AreEqual(0, second.Attacks);

        AssertEffectsCleared(player, first, second);

        _output.Verify(x => x.Clear(), Times.Once);
    }

    [TestMethod]
    public void Combat_ConsumableFollowUpConfirmationThrows_DoesNotUndoConsumption()
    {
        var player = Player();
        var enemy = Monster();

        player.CurrentHealth = 50;

        var potion = GivePotion(player);

        player.ActiveEffectManager.Register(DoT());
        enemy.ActiveEffectManager.Register(DoT());

        Choices(3);

        _input.Setup(x => x.SelectItem(
            It.IsAny<string>(),
            It.IsAny<List<Item>>(),
            It.IsAny<string?>())).Returns(potion);

        var expected = new InvalidOperationException("Follow-up confirmation failed.");

        _input.Setup(x => x.ConfirmAction("making a follow-up attack"))
            .Throws(expected);

        var actual = Assert.ThrowsException<InvalidOperationException>(() =>
            _sut.CombatRunner(player, [enemy]));

        Assert.AreSame(expected, actual);

        // One DoT damage followed by twenty health restored.
        Assert.AreEqual(69, player.CurrentHealth);

        Assert.AreEqual(0, potion.Durability);
        Assert.IsFalse(player.Inventory.Items.Contains(potion));

        Assert.IsNull(potion.Inventory);
        Assert.IsNull(potion.InventoryId);

        Assert.AreEqual(0, enemy.Attacks);

        AssertEffectsCleared(player, enemy);

        VerifyMenuReads(1);
    }

    [TestMethod]
    public void Combat_SupportFollowUpConfirmationThrows_DoesNotUndoSuccessfulSkill()
    {
        var player = Player();
        var enemy = Monster();

        player.CurrentHealth = 80;

        var skill = HealingSkill();

        player.Archetype.Skills.Add(skill);

        player.ActiveEffectManager.Register(DoT());
        enemy.ActiveEffectManager.Register(DoT());

        Choices(2, 1);

        var expected = new InvalidOperationException("Follow-up confirmation failed.");

        _input.Setup(x => x.ConfirmAction("making a follow-up attack"))
            .Throws(expected);

        var actual = Assert.ThrowsException<InvalidOperationException>(() =>
            _sut.CombatRunner(player, [enemy]));

        Assert.AreSame(expected, actual);

        Assert.AreEqual(84, player.CurrentHealth);

        Assert.AreEqual(
            player.Archetype.MaxResource - skill.Cost,
            player.Archetype.CurrentResource);

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.AreEqual(0, enemy.Attacks);

        AssertEffectsCleared(player, enemy);

        VerifyMenuReads(2);
    }

    #endregion
}