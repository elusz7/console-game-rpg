using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Helpers;

[TestClass]
public class MonsterScalingProfileHelperTests
{
    private static Archetype CreateArchetype(ArchetypeType type = ArchetypeType.Martial, bool core = true) => new()
    {
        Name = "Scaling Test", IsCore = core, ArchetypeType = type, HealthBase = 10,
        AttackBonus = 12M, DefenseBonus = 4M, MagicBonus = 8M, ResistanceBonus = 2M,
        AttackMultiplier = 2M, DefenseMultiplier = 1M, MagicMultiplier = 3M, ResistanceMultiplier = 0.5M
    };

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, 16)]
    [DataRow(ArchetypeType.Magical, 10)]
    [DataRow(ArchetypeType.Hybrid, 13)]
    public void FromArchetypeTemplate_LevelOne_UsesIntrinsicDamageByType(ArchetypeType type, int expectedDamage)
    {
        var profile = MonsterScalingProfileHelper.FromArchetypeTemplate(CreateArchetype(type), 1);

        Assert.AreEqual((decimal)expectedDamage, profile.BaseDamage);
        Assert.AreEqual(25, profile.MaxHealth);
    }

    [TestMethod]
    public void FromArchetypeTemplate_ProjectsMultipleLevelsWithFractionalGrowth()
    {
        var profile = MonsterScalingProfileHelper.FromArchetypeTemplate(CreateArchetype(ArchetypeType.Hybrid), 3, 2);

        Assert.AreEqual(21.5M, profile.BaseDamage);
        Assert.AreEqual(37, profile.MaxHealth);
    }

    [TestMethod]
    public void FromPlayer_UsesCurrentIntrinsicStatsRatherThanRuntimeHealthOrEquipment()
    {
        var player = new Player { Archetype = CreateArchetype(), Level = 3, CurrentHealth = 1, MaxHealth = 999 };
        player.Equipment.Add(new Weapon { AttackPower = 500 });
        var profile = MonsterScalingProfileHelper.FromPlayer(player, 2);

        Assert.AreEqual(18M, profile.BaseDamage);
        Assert.AreEqual(37, profile.MaxHealth);
    }

    [TestMethod]
    public void FromPlayerAtLevel_ProjectsOnlyRemainingLevelsAndPreservesPlayer()
    {
        var archetype = CreateArchetype();
        archetype.AttackBonus = 20M;
        var player = new Player { Archetype = archetype, Level = 4, CurrentHealth = 7, MaxHealth = 50 };

        var profile = MonsterScalingProfileHelper.FromPlayerAtLevel(player, 6);

        Assert.AreEqual(new MonsterScalingProfile(30M, 55), profile);
        Assert.AreSame(archetype, player.Archetype);
        Assert.AreEqual(20M, archetype.AttackBonus);
        Assert.AreEqual(4M, archetype.DefenseBonus);
        Assert.AreEqual(4, player.Level);
        Assert.AreEqual(7, player.CurrentHealth);
        Assert.AreEqual(50, player.MaxHealth);
    }

    [TestMethod]
    public void FromArchetypeTemplate_RepeatProjection_DoesNotCompoundStats()
    {
        var archetype = CreateArchetype();
        var first = MonsterScalingProfileHelper.FromArchetypeTemplate(archetype, 4);
        var second = MonsterScalingProfileHelper.FromArchetypeTemplate(archetype, 4);

        Assert.AreEqual(new MonsterScalingProfile(25M, 43), first);
        Assert.AreEqual(first, second);
        Assert.AreEqual(12M, archetype.AttackBonus);
        Assert.AreEqual(4M, archetype.DefenseBonus);
    }

    [TestMethod]
    public void FromArchetypeTemplates_AveragesOnlyCoreProfiles()
    {
        var martial = CreateArchetype();
        var magical = CreateArchetype(ArchetypeType.Magical);
        magical.HealthBase = 8;
        var custom = CreateArchetype(core: false);
        custom.AttackBonus = 1000M;
        custom.HealthBase = 100;

        var result = MonsterScalingProfileHelper.FromArchetypeTemplates([martial, magical, custom], 2);

        Assert.AreEqual(16.25M, result.BaseDamage);
        Assert.AreEqual(29, result.MaxHealth);
    }

    [TestMethod]
    public void FromArchetypeTemplates_ReferenceWeaponPowerIncludedOnce()
    {
        var result = MonsterScalingProfileHelper.FromArchetypeTemplates([CreateArchetype(), CreateArchetype(ArchetypeType.Magical)], 1, 5);
        Assert.AreEqual(new MonsterScalingProfile(18M, 25), result);
    }

    [TestMethod]
    public void FromArchetypeTemplate_LowIntrinsicDamage_ClampsToOne()
    {
        var archetype = CreateArchetype();
        archetype.AttackBonus = 0M;
        archetype.DefenseBonus = 0M;
        Assert.AreEqual(1M, MonsterScalingProfileHelper.FromArchetypeTemplate(archetype, 1).BaseDamage);
    }

    [TestMethod]
    public void FromArchetypeTemplates_NoCoreArchetypes_Throws()
    {
        Assert.ThrowsException<InvalidOperationException>(() => MonsterScalingProfileHelper.FromArchetypeTemplates([], 1));
        Assert.ThrowsException<InvalidOperationException>(() => MonsterScalingProfileHelper.FromArchetypeTemplates([CreateArchetype(core: false)], 1));
    }

    [TestMethod]
    public void FromPlayerAtLevel_TargetBelowCurrentLevel_Throws()
    {
        var player = new Player { Archetype = CreateArchetype(), Level = 4 };
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => MonsterScalingProfileHelper.FromPlayerAtLevel(player, 3));
    }

    [TestMethod]
    public void ProfileCreation_InvalidLevelOrWeaponPower_Throws()
    {
        var archetype = CreateArchetype();
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => MonsterScalingProfileHelper.FromArchetypeTemplate(archetype, 0));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => MonsterScalingProfileHelper.FromArchetypeTemplate(archetype, 1, -1));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => MonsterScalingProfileHelper.FromArchetypeTemplates([archetype], 1, -1));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => MonsterScalingProfileHelper.FromArchetypeTemplates([archetype], 0));
    }

    [TestMethod]
    public void ProfileCreation_NullArguments_Throw()
    {
        Assert.ThrowsException<ArgumentNullException>(() => MonsterScalingProfileHelper.FromPlayer(null!));
        Assert.ThrowsException<ArgumentNullException>(() => MonsterScalingProfileHelper.FromPlayerAtLevel(null!, 1));
        Assert.ThrowsException<ArgumentNullException>(() => MonsterScalingProfileHelper.FromArchetypeTemplate(null!, 1));
        Assert.ThrowsException<ArgumentNullException>(() => MonsterScalingProfileHelper.FromArchetypeTemplates(null!, 1));
    }

    [TestMethod]
    public void FromArchetypeTemplate_InvalidArchetypeType_Throws()
    {
        Assert.ThrowsException<InvalidOperationException>(() => MonsterScalingProfileHelper.FromArchetypeTemplate(CreateArchetype((ArchetypeType)999), 1));
    }
}
