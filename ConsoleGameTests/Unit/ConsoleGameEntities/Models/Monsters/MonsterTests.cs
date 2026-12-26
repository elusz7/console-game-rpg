using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters;

[TestClass]
public class MonsterTests
{
    private static readonly MonsterScalingProfile ScalingProfile = new(BaseDamage: 40, MaxHealth: 100);
    
    private static (
        int Level,
        decimal Attack,
        decimal Defense,
        decimal Resistance,
        decimal Aggression,
        int MaxHealth,
        int CurrentHealth,
        decimal DodgeChance) CaptureStats(Monster monster)
    {
        return (
            monster.Level,
            monster.AttackPower,
            monster.DefensePower,
            monster.Resistance,
            monster.AggressionLevel,
            monster.MaxHealth,
            monster.CurrentHealth,
            monster.DodgeChance);
    }
    
    private static Monster CreateMonster()
    {
        return new Monster
        {
            Name = "Test Monster",
            Level = 1,
            AttackPower = 100,
            CurrentHealth = 200,
            DefensePower = 50,
            Resistance = 30,
            AggressionLevel = 10,
            MaxHealth = 200,
            DodgeChance = 0,
            Affinity = ElementType.Ice
        };
    }

    private static Item CreateItem()
    {
        return new Item
        {
            Id = 6,
            Name = "Test Item",
            Value = 56.7M,
            RequiredLevel = 1,
            Durability = 1
        };
    }
    
    private static Player CreateTestPlayer()
    {
        var archetype = CreateArchetype(
            "Test Archetype",
            ArchetypeType.Martial);

        var player = CreatePlayer(
            "Test Player",
            archetype,
            CreateInventory(100));

        player.MaxHealth = 100;
        player.CurrentHealth = 100;
        player.DodgeChance = 0;

        return player;
    }
    private sealed class TestPlayer(AttackResolutionResult result) : Player
    {
        public override AttackResolutionResult TakeDamage(AttackDamage attack)
        {
            return result;
        }
    }
    

    private static Monster CreateElementalMonster(int elementalPower)
    {
        var monster = CreateMonster();

        monster.AttackPower = 0;
        monster.AttackElement = ElementType.Fire;
        monster.ElementalPower = elementalPower;
        monster.ThreatLevel = ThreatLevel.Low;

        return monster;
    }

    public static IEnumerable<object[]> ThreatLevelStatRangeData =>
    [
        [ThreatLevel.Low, 1.0M, 3.0M, 0.15M, 0.30M, 1.0M, 2.0M],
        [ThreatLevel.Medium, 2.0M, 4.0M, 0.25M, 0.45M, 1.5M, 3.0M],
        [ThreatLevel.High, 3.0M, 6.0M, 0.35M, 0.60M, 2.0M, 4.0M],
        [ThreatLevel.Elite, 5.0M, 7.0M, 0.45M, 0.75M, 3.0M, 5.0M],
        [ThreatLevel.Boss, 8.0M, 12.0M, 0.55M, 0.85M, 4.0M, 6.0M]
    ];

    [DataTestMethod]
    [DynamicData(nameof(ThreatLevelStatRangeData), DynamicDataSourceType.Property)]
    public void SetLevel_SetsExpectedStatRanges_ForThreatLevel(ThreatLevel threat, decimal minimumHealthMultiplier, decimal maximumHealthMultiplier, decimal minimumAttackMultiplier, decimal maximumAttackMultiplier, decimal minimumMitigationMultiplier, decimal maximumMitigationMultiplier)
    {
        const int level = 10;
        var monster = CreateMonster();
        monster.ThreatLevel = threat;

        monster.SetLevel(level, ScalingProfile);

        Assert.AreEqual(level, monster.Level);
        Assert.IsTrue(monster.MaxHealth >= ScalingProfile.BaseDamage * minimumHealthMultiplier &&
                      monster.MaxHealth < ScalingProfile.BaseDamage * maximumHealthMultiplier,
            $"Unexpected health for {threat}: {monster.MaxHealth}");

        Assert.IsTrue(monster.AttackPower >= ScalingProfile.MaxHealth * minimumAttackMultiplier &&
                      monster.AttackPower <= ScalingProfile.MaxHealth * maximumAttackMultiplier,
            $"Unexpected attack power for {threat}: {monster.AttackPower}");

        var totalMitigation = monster.DefensePower + monster.Resistance;
        Assert.IsTrue(totalMitigation >= level * minimumMitigationMultiplier &&
                      totalMitigation <= level * maximumMitigationMultiplier,
            $"Unexpected combined mitigation for {threat}: {totalMitigation}");

        Assert.IsTrue(monster.DefensePower >= 0M);
        Assert.IsTrue(monster.Resistance >= 0M);
        Assert.IsTrue(monster.DefensePower >= monster.Resistance);

        var minimumSpeed = 2M + (int)threat;
        var maximumSpeed = 4M + (int)threat;
        Assert.IsTrue(monster.AggressionLevel >= minimumSpeed && monster.AggressionLevel <= maximumSpeed);
        Assert.AreEqual(0.030M, monster.DodgeChance);
        Assert.AreEqual(monster.MaxHealth, monster.CurrentHealth);
    }

    [TestMethod]
    public void Heal_IncreasesCurrentHealth()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 50;

        monster.Heal(20);

        Assert.AreEqual(70, monster.CurrentHealth);
    }

    [TestMethod]
    public void ClearActionItems_RemovesAll()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 10;
        monster.AddActionItem("Test action");
        Assert.IsTrue(monster.ActionItems.Count > 0);

        monster.ClearActionItems();

        Assert.AreEqual(0, monster.ActionItems.Count);
    }

    [TestMethod]
    public void AddActionItem_AddsAction()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 10;
        monster.AddActionItem("Test action");
        Assert.IsTrue(monster.ActionItems.Values.Contains("Test action"));
    }

    [TestMethod]
    public void AddActionItem_Skill_AddsAction()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 10;
        var skill = new MartialSkill { Name = "Fireball" };
        monster.AddActionItem(skill);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("uses Fireball")));
    }

    [TestMethod]
    public void Loot_NoLoot()
    {
        var monster = CreateMonster();

        var item = monster.Loot();

        Assert.IsNull(item);
    }

    [TestMethod]
    public void Loot_HasLoot()
    {
        var monster = CreateMonster();
        var item = CreateItem();

        monster.SetLoot(item);

        var loot = monster.Loot();

        Assert.IsNotNull(loot);
        Assert.AreSame(item, loot);
        Assert.IsNull(loot.Monster);
        Assert.IsNull(loot.MonsterId);
        Assert.IsNull(monster.Treasure);
    }

    [TestMethod]
    public void SetLoot()
    {
        var monster = CreateMonster();
        var loot = CreateItem();

        Assert.IsNull(loot.Monster);
        Assert.IsNull(loot.MonsterId);
        Assert.IsNull(monster.Treasure);

        monster.SetLoot(loot);

        Assert.IsNotNull(loot.Monster);
        Assert.IsNotNull(loot.MonsterId);
        Assert.IsNotNull(monster.Treasure);
    }
    
    [TestMethod]
    public void MakeBasicAttack_ElementalHit_RegistersDamageOverTime()
    {
        var monster = CreateElementalMonster(8);
        var player = CreateTestPlayer();

        monster.MakeBasicAttack(player);

        var effects = player.ActiveEffectManager.GetByType(
            ActiveEffectType.ElementalDamageOverTime);

        Assert.AreEqual(1, effects.Count);
        Assert.AreEqual(2M, effects[0].Power);
        Assert.AreEqual(3, effects[0].Duration);
        Assert.AreSame(monster, effects[0].SourceCaster);
    }
    
    [TestMethod]
    public void MakeBasicAttack_ElementalHit_UsesQuarterElementalPowerForDoT()
    {
        var monster = CreateElementalMonster(12);
        var player = CreateTestPlayer();

        monster.MakeBasicAttack(player);

        var effect = player.ActiveEffectManager
            .GetByType(ActiveEffectType.ElementalDamageOverTime)
            .Single();

        Assert.AreEqual(3M, effect.Power);
    }
    
    [TestMethod]
    public void MakeBasicAttack_LowElementalPower_UsesMinimumDoTPowerOfOne()
    {
        var monster = CreateElementalMonster(1);
        var player = CreateTestPlayer();

        monster.MakeBasicAttack(player);

        var effect = player.ActiveEffectManager
            .GetByType(ActiveEffectType.ElementalDamageOverTime)
            .Single();

        Assert.AreEqual(1M, effect.Power);
    }
    
    [TestMethod]
    public void MakeBasicAttack_ElementalHit_RegistersThreeTurnDoT()
    {
        var monster = CreateElementalMonster(8);
        var player = CreateTestPlayer();

        monster.MakeBasicAttack(player);

        var effect = player.ActiveEffectManager
            .GetByType(ActiveEffectType.ElementalDamageOverTime)
            .Single();

        Assert.AreEqual(3, effect.Duration);
        Assert.AreEqual(3, effect.RemainingDuration);
    }
    
    [TestMethod]
    public void MakeBasicAttack_ElementalHit_UsesAttackElementForDoTIdentity()
    {
        var monster = CreateElementalMonster(8);
        monster.AttackElement = ElementType.Ice;

        var player = CreateTestPlayer();

        monster.MakeBasicAttack(player);

        var effect = player.ActiveEffectManager
            .GetByType(ActiveEffectType.ElementalDamageOverTime)
            .Single();

        Assert.AreEqual(
            new ElementalDamageOverTimeEffectKey(ElementType.Ice),
            effect.EffectIdentityKey);
    }
    
    [TestMethod]
    public void MakeBasicAttack_DodgedAttack_DoesNotRegisterDamageOverTime()
    {
        var monster = CreateElementalMonster(8);

        var player = new TestPlayer(new AttackResolutionResult(
            IncomingStandardDamage: 0,
            FinalStandardDamage: 0,
            StandardDamageType: DamageType.Martial,
            IncomingElementalDamage: 8,
            FinalElementalDamage: 0,
            Element: ElementType.Fire,
            IsDodged: true,
            IsCritical: false));

        monster.MakeBasicAttack(player);

        var effects = player.ActiveEffectManager.GetByType(
            ActiveEffectType.ElementalDamageOverTime);

        Assert.AreEqual(0, effects.Count);
    }
    
    [TestMethod]
    public void MakeBasicAttack_NegatedElementalDamage_DoesNotRegisterDamageOverTime()
    {
        var monster = CreateElementalMonster(8);

        var player = new TestPlayer(new AttackResolutionResult(
            IncomingStandardDamage: 0,
            FinalStandardDamage: 0,
            StandardDamageType: DamageType.Martial,
            IncomingElementalDamage: 8,
            FinalElementalDamage: 0,
            Element: ElementType.Fire,
            IsDodged: false,
            IsCritical: false));

        monster.MakeBasicAttack(player);

        var effects = player.ActiveEffectManager.GetByType(
            ActiveEffectType.ElementalDamageOverTime);

        Assert.AreEqual(0, effects.Count);
    }
    
    private sealed class TrackingPlayer : Player
    {
        public int DamageCalls { get; private set; }

        public override AttackResolutionResult TakeDamage(AttackDamage attack)
        {
            DamageCalls++;

            throw new AssertFailedException(
                "TakeDamage should not be called.");
        }
    }
    
    [TestMethod]
    public void MakeBasicAttack_NullTarget_ThrowsArgumentNullException()
    {
        // Arrange
        var monster = CreateMonster();
        var originalActionCount = monster.ActionItems.Count;

        // Act
        Assert.ThrowsException<ArgumentNullException>(
            () => monster.MakeBasicAttack(null!));

        // Assert
        Assert.AreEqual(originalActionCount, monster.ActionItems.Count);
    }
    
    public static IEnumerable<object[]> InvalidAttackMultiplierData =>
    [
        [-1M],
        [decimal.MinValue]
    ];

    [DataTestMethod]
    [DynamicData(nameof(InvalidAttackMultiplierData), DynamicDataSourceType.Property)]
    public void MakeBasicAttack_InvalidMultiplier_ThrowsArgumentOutOfRangeException(decimal multiplier)
    {
        var monster = CreateMonster();
        var player = CreateTestPlayer();
        var originalHealth = player.CurrentHealth;
        var originalActionCount = monster.ActionItems.Count;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => monster.MakeBasicAttack(player, multiplier));

        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalActionCount, monster.ActionItems.Count);
    }
    
    [TestMethod]
    public void MakeBasicAttack_DamageOverflow_DoesNotModifyTarget()
    {
        // Arrange
        var monster = CreateMonster();

        monster.AttackPower = decimal.MaxValue;
        monster.ElementalPower = 0;
        monster.DamageType = DamageType.Martial;

        var player = new TrackingPlayer();

        var originalActionCount = monster.ActionItems.Count;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => monster.MakeBasicAttack(player, multiplier: 2.0M));

        // Assert
        Assert.AreEqual(0, player.DamageCalls);
        Assert.AreEqual(originalActionCount, monster.ActionItems.Count);
        Assert.AreEqual(decimal.MaxValue, monster.AttackPower);
    }
    
    [TestMethod]
    public void ApplyElementalStatusEffect_NaN_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var monster = CreateMonster();
        monster.ThreatLevel = ThreatLevel.Medium;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => monster.ApplyElementalStatusEffect(double.NaN));
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-100)]
    public void SetLevel_InvalidLevel_DoesNotModifyMonster(int invalidLevel)
    {
        var monster = CreateMonster();
        monster.ThreatLevel = ThreatLevel.Medium;
        monster.CurrentHealth = 150;

        var originalStats = CaptureStats(monster);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => monster.SetLevel(invalidLevel, ScalingProfile));

        Assert.AreEqual(originalStats, CaptureStats(monster));
    }
    
    [TestMethod]
    public void SetLevel_StatOverflow_DoesNotModifyMonster()
    {
        var monster = CreateMonster();
        monster.ThreatLevel = ThreatLevel.High;
        monster.CurrentHealth = 150;

        var originalStats = CaptureStats(monster);

        Assert.ThrowsException<OverflowException>(
            () => monster.SetLevel(int.MaxValue, ScalingProfile));

        Assert.AreEqual(originalStats, CaptureStats(monster));
    }

    [TestMethod]
    public void SetLoot_NullItem_ThrowsArgumentNullException()
    {
        // Arrange
        var monster = CreateMonster();
        monster.Id = 5;

        var originalItem = CreateItem();
        monster.SetLoot(originalItem);

        // Act
        Assert.ThrowsException<ArgumentNullException>(
            () => monster.SetLoot(null!));

        // Assert
        Assert.AreSame(originalItem, monster.Treasure);
        Assert.AreSame(monster, originalItem.Monster);
        Assert.AreEqual(monster.Id, originalItem.MonsterId);
    }

    [TestMethod]
    public void SetLevel_NullScalingProfile_DoesNotModifyMonster()
    {
        // The scaling generator must validate the profile before generating statistics.
        var monster = CreateMonster();
        monster.ThreatLevel = ThreatLevel.Medium;
        monster.CurrentHealth = 150;

        var originalStats = CaptureStats(monster);

        Assert.ThrowsException<ArgumentNullException>(
            () => monster.SetLevel(5, null!));

        Assert.AreEqual(originalStats, CaptureStats(monster));
    }
    
    [DataTestMethod]
    [DataRow(0, 100)]
    [DataRow(-1, 100)]
    [DataRow(40, 0)]
    [DataRow(40, -1)]
    [DataRow(0, 0)]
    [DataRow(-1, -1)]
    public void SetLevel_InvalidScalingProfile_DoesNotModifyMonster(int baseDamage, int maxHealth)
    {
        // Invalid profile data must be rejected, not silently clamped to valid stats.
        var monster = CreateMonster();
        monster.ThreatLevel = ThreatLevel.Medium;
        monster.CurrentHealth = 150;

        var originalStats = CaptureStats(monster);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
        {
            var profile = new MonsterScalingProfile(baseDamage, maxHealth);
            monster.SetLevel(5, profile);
        });

        Assert.AreEqual(originalStats, CaptureStats(monster));
    }
    
    [TestMethod]
    public void SetLevel_ReferenceDamageOverflow_DoesNotModifyMonster()
    {
        var monster = CreateMonster();
        monster.ThreatLevel = ThreatLevel.Boss;
        monster.CurrentHealth = 150;

        var originalStats = CaptureStats(monster);

        var profile = new MonsterScalingProfile(int.MaxValue, 100);

        Assert.ThrowsException<OverflowException>(
            () => monster.SetLevel(10, profile));

        Assert.AreEqual(originalStats, CaptureStats(monster));
    }
    
    private static Monster CreateDeterministicMonster(ThreatLevel threat, DamageType damageType = DamageType.Martial, double roll = 0.0)
    {
        var random = new Mock<IRandomProvider>();

        random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);

        random.Setup(r => r.NextDouble()).Returns(roll);

        return new Monster(random.Object)
        {
            Name = "Deterministic scaling monster",
            Level = 1,
            ThreatLevel = threat,
            DamageType = damageType
        };
    }
    
    [DataTestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void SetLevel_HigherReferenceDamage_IncreasesMonsterHealth(ThreatLevel threat)
    {
        var weaker = CreateDeterministicMonster(threat);
        var stronger = CreateDeterministicMonster(threat);

        weaker.SetLevel(10, new MonsterScalingProfile(40, 100));
        stronger.SetLevel(10, new MonsterScalingProfile(80, 100));

        Assert.IsTrue(stronger.MaxHealth > weaker.MaxHealth);
        Assert.AreEqual(weaker.MaxHealth * 2, stronger.MaxHealth);

        Assert.AreEqual(weaker.AttackPower, stronger.AttackPower);
        Assert.AreEqual(weaker.DefensePower, stronger.DefensePower);
        Assert.AreEqual(weaker.Resistance, stronger.Resistance);
        Assert.AreEqual(weaker.AggressionLevel, stronger.AggressionLevel);
        Assert.AreEqual(weaker.DodgeChance, stronger.DodgeChance);
    }
    
    [DataTestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void SetLevel_HigherReferenceHealth_IncreasesMonsterAttack(ThreatLevel threat)
    {
        var weaker = CreateDeterministicMonster(threat);
        var stronger = CreateDeterministicMonster(threat);

        weaker.SetLevel(10, new MonsterScalingProfile(40, 100));
        stronger.SetLevel(10, new MonsterScalingProfile(40, 200));

        Assert.IsTrue(stronger.AttackPower > weaker.AttackPower);
        Assert.AreEqual(weaker.AttackPower * 2, stronger.AttackPower);

        Assert.AreEqual(weaker.MaxHealth, stronger.MaxHealth);
        Assert.AreEqual(weaker.DefensePower, stronger.DefensePower);
        Assert.AreEqual(weaker.Resistance, stronger.Resistance);
        Assert.AreEqual(weaker.AggressionLevel, stronger.AggressionLevel);
        Assert.AreEqual(weaker.DodgeChance, stronger.DodgeChance);
    }
    
    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(20)]
    public void SetLevel_SameLevelAsTemplate_StillGeneratesRuntimeStatistics(int level)
    {
        var monster = CreateDeterministicMonster(ThreatLevel.Medium);

        monster.Level = level;
        monster.MaxHealth = 0;
        monster.CurrentHealth = 0;
        monster.AttackPower = 0;
        monster.DefensePower = 0;
        monster.Resistance = 0;
        monster.AggressionLevel = 0;

        monster.SetLevel(level, ScalingProfile);

        Assert.AreEqual(level, monster.Level);
        Assert.IsTrue(monster.MaxHealth > 0);
        Assert.AreEqual(monster.MaxHealth, monster.CurrentHealth);
        Assert.IsTrue(monster.AttackPower > 0);
        Assert.IsTrue(monster.DefensePower > 0);
        Assert.IsTrue(monster.Resistance > 0);
        Assert.IsTrue(monster.AggressionLevel > 0);
    }
    
    [TestMethod]
    public void SetLevel_PreviousCombatStatistics_DoNotAffectGeneratedStatistics()
    {
        var first = CreateDeterministicMonster(ThreatLevel.High);
        var second = CreateDeterministicMonster(ThreatLevel.High);

        first.MaxHealth = 1;
        first.CurrentHealth = 1;
        first.AttackPower = 1;
        first.DefensePower = 1;
        first.Resistance = 1;
        first.AggressionLevel = 1;

        second.MaxHealth = 10000;
        second.CurrentHealth = 5000;
        second.AttackPower = 5000;
        second.DefensePower = 5000;
        second.Resistance = 5000;
        second.AggressionLevel = 50;

        first.SetLevel(10, ScalingProfile);
        second.SetLevel(10, ScalingProfile);

        Assert.AreEqual(CaptureStats(first), CaptureStats(second));
    }
    
    [TestMethod]
    public void SetLevel_RepeatedScaling_DoesNotCompoundStatistics()
    {
        var monster = CreateDeterministicMonster(ThreatLevel.High);

        monster.SetLevel(10, ScalingProfile);

        var firstStats = CaptureStats(monster);

        monster.SetLevel(10, ScalingProfile);

        Assert.AreEqual(firstStats, CaptureStats(monster));
    }
    
    [TestMethod]
    public void SetLevel_PreviouslyDamagedMonster_RestoresFullHealth()
    {
        var monster = CreateMonster();
        monster.ThreatLevel = ThreatLevel.Medium;
        monster.CurrentHealth = 1;

        monster.SetLevel(5, ScalingProfile);

        Assert.IsTrue(monster.MaxHealth > 0);
        Assert.AreEqual(monster.MaxHealth, monster.CurrentHealth);
    }
    
    public static IEnumerable<object[]> ExpectedDodgeChanceData =>
    [
        [1, 0.003M],
        [5, 0.015M],
        [10, 0.030M],
        [15, 0.045M],
        [20, 0.060M],
        [30, 0.090M]
    ];

    [DataTestMethod]
    [DynamicData(nameof(ExpectedDodgeChanceData), DynamicDataSourceType.Property)]
    public void SetLevel_SetsExpectedDodgeChance(int level, decimal expectedDodge)
    {
        var monster = CreateMonster();
        monster.ThreatLevel = ThreatLevel.Medium;

        monster.SetLevel(level, ScalingProfile);

        Assert.AreEqual(expectedDodge, monster.DodgeChance, 0.000001M);
    }
    
    [TestMethod]
    public void SetLevel_DoesNotModifyMonsterIdentity()
    {
        var monster = CreateMonster();

        monster.Id = 15;
        monster.Name = "Test Monster";
        monster.Description = "Test description";
        monster.ThreatLevel = ThreatLevel.High;
        monster.DamageType = DamageType.Magical;
        monster.MonsterType = "Monster";
        monster.Mythos = MythosType.Runeborn;
        monster.CreatureFamily = CreatureFamily.Undead;
        monster.IsCore = true;

        monster.SetLevel(10, ScalingProfile);

        Assert.AreEqual(15, monster.Id);
        Assert.AreEqual("Test Monster", monster.Name);
        Assert.AreEqual("Test description", monster.Description);
        Assert.AreEqual(ThreatLevel.High, monster.ThreatLevel);
        Assert.AreEqual(DamageType.Magical, monster.DamageType);
        Assert.AreEqual("Monster", monster.MonsterType);
        Assert.AreEqual(MythosType.Runeborn, monster.Mythos);
        Assert.AreEqual(CreatureFamily.Undead, monster.CreatureFamily);
        Assert.IsTrue(monster.IsCore);
    }

    [DataTestMethod]
    [DataRow(1, 30, 90)]
    [DataRow(5, 30, 90)]
    [DataRow(6, 32, 96)]
    [DataRow(9, 38, 114)]
    [DataRow(10, 40, 120)]
    [DataRow(11, 43, 130)]
    [DataRow(15, 56, 168)]
    [DataRow(20, 72, 216)]
    [DataRow(30, 104, 312)]
    public void SetLevel_RegularMonsterHealth_UsesEarlyAndLateScalingRanges(int level, int expectedMin, int expectedExclusiveMax)
    {
        var randomMock = new Mock<IRandomProvider>();
        randomMock.Setup(r => r.NextDouble()).Returns(0.5);
        randomMock.Setup(r => r.Next(expectedMin, expectedExclusiveMax)).Returns(expectedMin);

        var monster = new Monster(randomMock.Object) { ThreatLevel = ThreatLevel.Low, DamageType = DamageType.Martial };

        monster.SetLevel(level, ScalingProfile);

        Assert.AreEqual(expectedMin, monster.MaxHealth);
        Assert.AreEqual(expectedMin, monster.CurrentHealth);
        randomMock.Verify(r => r.Next(expectedMin, expectedExclusiveMax), Times.Once);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(20)]
    [DataRow(30)]
    public void SetLevel_BossThreatBaseMonster_HealthRangeDoesNotUseRegularHealthScaling(int level)
    {
        var randomMock = new Mock<IRandomProvider>();
        randomMock.Setup(r => r.NextDouble()).Returns(0.5);
        randomMock.Setup(r => r.Next(320, 480)).Returns(479);

        // Base monster with Boss threat isolates raw generation from BossMonster phase scaling.
        var monster = new Monster(randomMock.Object) { ThreatLevel = ThreatLevel.Boss, DamageType = DamageType.Martial };

        monster.SetLevel(level, ScalingProfile);

        Assert.AreEqual(479, monster.MaxHealth);
        Assert.AreEqual(479, monster.CurrentHealth);
        randomMock.Verify(r => r.Next(320, 480), Times.Once);
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.Low, false)]
    [DataRow(ThreatLevel.Medium, false)]
    [DataRow(ThreatLevel.High, false)]
    [DataRow(ThreatLevel.Elite, false)]
    [DataRow(ThreatLevel.Low, true)]
    [DataRow(ThreatLevel.Medium, true)]
    [DataRow(ThreatLevel.High, true)]
    [DataRow(ThreatLevel.Elite, true)]
    public void SetLevel_LowReferenceDamage_UsesRegularMonsterHealthFloor(ThreatLevel threat, bool useUpperBoundary)
    {
        var randomMock = new Mock<IRandomProvider>();
        randomMock.Setup(r => r.NextDouble()).Returns(0.5);
        var expectedHealth = useUpperBoundary ? 24 : 14;
        randomMock.Setup(r => r.Next(14, 25)).Returns(expectedHealth);
        var monster = new Monster(randomMock.Object) { ThreatLevel = threat, DamageType = DamageType.Martial };

        monster.SetLevel(1, new MonsterScalingProfile(1M, 100));

        Assert.AreEqual(expectedHealth, monster.MaxHealth);
        Assert.AreEqual(expectedHealth, monster.CurrentHealth);
        randomMock.Verify(r => r.Next(14, 25), Times.Once);
    }

    [TestMethod]
    public void SetLevel_LowBossReferenceDamage_DoesNotUseRegularMonsterHealthFloor()
    {
        var randomMock = new Mock<IRandomProvider>();
        randomMock.Setup(r => r.NextDouble()).Returns(0.5);
        randomMock.Setup(r => r.Next(8, 12)).Returns(8);
        var monster = new Monster(randomMock.Object) { ThreatLevel = ThreatLevel.Boss, DamageType = DamageType.Martial };

        monster.SetLevel(1, new MonsterScalingProfile(1M, 100));

        Assert.AreEqual(8, monster.MaxHealth);
        Assert.AreEqual(8, monster.CurrentHealth);
        randomMock.Verify(r => r.Next(8, 12), Times.Once);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, 2250, 750)]
    [DataRow(DamageType.Magical, 750, 2250)]
    [DataRow(DamageType.Hybrid, 1500, 1500)]
    public void SetLevel_MitigationAllocation_PreservesTotalBudgetByDamageType(DamageType damageType, int expectedDefenseCents, int expectedResistanceCents)
    {
        var monster = CreateDeterministicMonster(ThreatLevel.High, damageType, roll: 0.5);

        monster.SetLevel(10, ScalingProfile);

        Assert.AreEqual(expectedDefenseCents / 100M, monster.DefensePower);
        Assert.AreEqual(expectedResistanceCents / 100M, monster.Resistance);
        Assert.AreEqual(30M, monster.DefensePower + monster.Resistance);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, 51, 50)]
    [DataRow(DamageType.Magical, 50, 51)]
    [DataRow(DamageType.Hybrid, 51, 50)]
    public void SetLevel_FractionalMitigation_PreservesTotalAfterRounding(DamageType damageType, int expectedDefenseCents, int expectedResistanceCents)
    {
        var randomMock = new Mock<IRandomProvider>();
        // Attack roll, total mitigation roll, dominant mitigation roll, speed roll.
        randomMock.SetupSequence(r => r.NextDouble()).Returns(0.0).Returns(0.01).Returns(0.0).Returns(0.0);
        randomMock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int _) => min);
        var monster = new Monster(randomMock.Object) { ThreatLevel = ThreatLevel.Low, DamageType = damageType };

        monster.SetLevel(1, ScalingProfile);

        Assert.AreEqual(expectedDefenseCents / 100M, monster.DefensePower);
        Assert.AreEqual(expectedResistanceCents / 100M, monster.Resistance);
        Assert.AreEqual(1.01M, monster.DefensePower + monster.Resistance);
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void SetLevel_MinimumReferenceHealth_EnforcesAttackPowerFloor(ThreatLevel threat)
    {
        var monster = CreateDeterministicMonster(threat);

        monster.SetLevel(10, new MonsterScalingProfile(40M, 1));

        Assert.AreEqual(1M, monster.AttackPower);
    }

    [DataTestMethod]
    [DataRow(-0.1)]
    [DataRow(1.0)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void SetLevel_InvalidProbability_DoesNotModifyMonster(double invalidRoll)
    {
        var monster = CreateDeterministicMonster(ThreatLevel.High, roll: invalidRoll);
        var originalStats = CaptureStats(monster);

        Assert.ThrowsException<InvalidOperationException>(() => monster.SetLevel(10, ScalingProfile));

        Assert.AreEqual(originalStats, CaptureStats(monster));
    }

    [TestMethod]
    public void SetLevel_HealthRollFailure_DoesNotCommitGeneratedStats()
    {
        var randomMock = new Mock<IRandomProvider>();
        randomMock.Setup(r => r.NextDouble()).Returns(0.5);
        randomMock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Throws(new InvalidOperationException("Health generation failed."));

        var monster = new Monster(randomMock.Object)
        {
            Level = 3,
            ThreatLevel = ThreatLevel.High,
            DamageType = DamageType.Hybrid,
            MaxHealth = 80,
            CurrentHealth = 45,
            AttackPower = 12.5M,
            DefensePower = 5.75M,
            Resistance = 6.25M,
            AggressionLevel = 3.5M,
            DodgeChance = 0.009M
        };
        var originalStats = CaptureStats(monster);

        Assert.ThrowsException<InvalidOperationException>(() => monster.SetLevel(10, ScalingProfile));

        Assert.AreEqual(originalStats, CaptureStats(monster));
    }

    [TestMethod]
    public void SetLevel_InvalidThreatLevel_DoesNotModifyMonster()
    {
        var monster = CreateMonster();
        monster.ThreatLevel = (ThreatLevel)999;
        var originalStats = CaptureStats(monster);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => monster.SetLevel(10, ScalingProfile));

        Assert.AreEqual(originalStats, CaptureStats(monster));
    }

    [TestMethod]
    public void SetLevel_InvalidDamageType_DoesNotModifyMonster()
    {
        var monster = CreateMonster();
        monster.ThreatLevel = ThreatLevel.Medium;
        monster.DamageType = (DamageType)999;
        var originalStats = CaptureStats(monster);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => monster.SetLevel(10, ScalingProfile));

        Assert.AreEqual(originalStats, CaptureStats(monster));
    }
}
