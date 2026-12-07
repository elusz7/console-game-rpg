using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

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


    private static Player Player(int maxResource = 100)
    {
        var player = new Player
        {
            Name = "Combat helper test player",
            Archetype = new Archetype(maxResource)
            {
                Name = "Tester",
                ArchetypeType = ArchetypeType.Martial,
                Skills = new List<Skill>()
            }
        };

        player.Initialize();

        // Keep combat fixtures deterministic.
        player.MaxHealth = 100;
        player.CurrentHealth = 100;
        player.DodgeChance = 0;
        player.Inventory.Capacity = 1000m;

        Assert.AreSame(player, player.Inventory.Player);

        return player;
    }

    // The monster ends an encounter on its first attack. Its speed of 0 ensures
    // the player gets the first turn (ties go to the player).
    private class EndsEncounterMonster : Monster
    {
        public override AttackResolutionResult Attack(IPlayer target)
        {
            CurrentHealth = 0;
            return new AttackResolutionResult(0, 0, DamageType.Martial, 0, 0, null, false, false);
        }
    }

    private static Monster Monster(int health = 100, string name = "Goblin") =>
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
            Durability = 100,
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
            Cost = 10, Power = 5, Cooldown = 3, Duration = 1,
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
        _input.Setup(x => x.ReadInt(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>()))
            .Returns(() => pending.Count > 0
                ? pending.Dequeue()
                : throw new AssertFailedException("Unexpected extra combat menu choice."));
    }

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
        // Use Skill, cancel at the skill prompt (-1), then Skip Turn.
        Choices(2, -1, 3);

        _sut.CombatRunner(player, [enemy]);

        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.IsFalse(skill.IsOnCooldown);
        AssertSkipOnce();
        _input.Verify(x => x.ReadInt(It.IsAny<string>(), It.IsAny<int>(),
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
        _input.Setup(x => x.Viewer(
                It.IsAny<List<Skill>>(), It.IsAny<Func<Skill, string>>(),
                It.IsAny<string>(), It.IsAny<Func<Skill, ConsoleColor>>()))
            .Returns((Skill?)null);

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
        _input.Setup(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>()))
            .Returns("y");

        _sut.CombatRunner(player, [enemy]);

        Assert.AreEqual(85, player.CurrentHealth);
        Assert.IsTrue(enemy.CurrentHealth <= 0);
        Assert.AreEqual(Math.Min(player.Archetype.MaxResource,
                player.Archetype.MaxResource - skill.Cost + player.Archetype.RecoveryRate),
            player.Archetype.CurrentResource);
        _input.Verify(x => x.ReadString(It.IsAny<string>(),
            It.IsAny<string[]?>()), Times.Once);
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
        _input.Setup(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>()))
            .Returns("y");

        _sut.CombatRunner(player, [enemy]);

        Assert.AreEqual(70, player.CurrentHealth);
        Assert.IsFalse(player.Inventory.Items.Contains(potion));
        Assert.IsTrue(enemy.CurrentHealth <= 0);
        _input.Verify(x => x.ReadString(It.IsAny<string>(),
            It.IsAny<string[]?>()), Times.Once);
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
        _input.Verify(x => x.SelectItem(It.IsAny<string>(),
            It.IsAny<List<Item>>(), It.IsAny<string?>()), Times.Once);
        _input.Verify(x => x.ReadInt(It.IsAny<string>(),
            It.IsAny<int>(), It.IsAny<bool>()), Times.Exactly(2));
    }

    // This subclass models a programming fault inside Activate(), rather than
    // a recognized gameplay failure (cooldown, cost, invalid target, etc.).
    private sealed class CrashingSkill : MagicSkill
    {
        public override SkillResolutionResult Activate(ITargetable caster,
            ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
            => throw new InvalidOperationException("Unexpected damage processing bug");
    }

    private static ActiveEffect DoT() => new(
        ActiveEffectType.ElementalDamageOverTime,
        new ElementalDamageOverTimeEffectKey(ElementType.Fire), 1, 3);

    [TestMethod]
    public void Combat_UnexpectedSkillException_PropagatesAndClearsEffects()
    {
        // EXPECTED RED until CombatHelper.ExecuteSkill stops swallowing all exceptions.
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

        try
        {
            Assert.ThrowsException<InvalidOperationException>(
                () => _sut.CombatRunner(player, [enemy]));
        }
        finally
        {
            Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
            Assert.AreEqual(0, enemy.ActiveEffectManager.ActiveEffects.Count);
        }
    }

    private sealed class ThrowsWhenDamagedMonster : EndsEncounterMonster
    {
        public override AttackResolutionResult TakeDamage(AttackDamage attack)
            => throw new InvalidOperationException("Second target damage failed");
    }

    [TestMethod]
    public void Combat_MultiTargetSkillPartialFailure_DoesNotGrantFreeTurn()
    {
        // EXPECTED RED until partial multi-target application is handled safely.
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
        Choices(2, 1); // No extra choice is provided after the partial action.

        // An unexpected exception is allowed to propagate (CombatRunner still
        // clears effects). This is preferable to a free second player action.
        Assert.ThrowsException<InvalidOperationException>(
            () => _sut.CombatRunner(player, [first, second]));

        Assert.IsTrue(first.CurrentHealth < 100, "The first target was already damaged.");
        Assert.AreEqual(100, second.CurrentHealth);
        Assert.AreEqual(player.Archetype.MaxResource - skill.Cost,
            player.Archetype.CurrentResource);
    }
}
