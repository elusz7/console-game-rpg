using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Services;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class MonsterScalingProfileServiceTests
{
    private static Archetype CreateArchetype(ArchetypeType type = ArchetypeType.Martial, bool core = true) => new()
    {
        Name = "Scaling Test", IsCore = core, ArchetypeType = type, HealthBase = 10,
        AttackBonus = 12M, DefenseBonus = 4M, MagicBonus = 8M, ResistanceBonus = 2M,
        AttackMultiplier = 2M, DefenseMultiplier = 1M, MagicMultiplier = 3M, ResistanceMultiplier = 0.5M
    };

    private static Mock<IArchetypeDao> CreateDao()
    {
        var dao = new Mock<IArchetypeDao>(MockBehavior.Strict);
        dao.Setup(d => d.GetAllArchetypes()).Returns([CreateArchetype(), CreateArchetype(ArchetypeType.Magical)]);
        return dao;
    }

    [TestMethod]
    public void CreateProfile_WeightOne_ReturnsIndividualWithoutQueryingDao()
    {
        var dao = new Mock<IArchetypeDao>(MockBehavior.Strict);
        var service = new MonsterScalingProfileService(dao.Object, new(1M));
        var player = new Player { Archetype = CreateArchetype(), Level = 1 };

        Assert.AreEqual(new MonsterScalingProfile(16M, 25), service.CreateProfile(player));
        dao.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(0, 1300)]
    [DataRow(25, 1375)]
    [DataRow(50, 1450)]
    [DataRow(75, 1525)]
    public void CreateProfile_Weights_UseExpectedSharedBlend(int weightPercent, int expectedHundredths)
    {
        var dao = CreateDao();
        var service = new MonsterScalingProfileService(dao.Object, new(weightPercent / 100M));
        var player = new Player { Archetype = CreateArchetype(), Level = 1 };

        Assert.AreEqual(new MonsterScalingProfile(expectedHundredths / 100M, 25), service.CreateProfile(player));
        dao.Verify(d => d.GetAllArchetypes(), Times.Once);
    }

    [TestMethod]
    public void CreateProfileAtLevel_ProjectsPlayerAndSharedProfilesWithoutMutation()
    {
        var dao = CreateDao();
        var archetype = CreateArchetype();
        archetype.AttackBonus = 22M;
        var player = new Player { Archetype = archetype, Level = 2, MaxHealth = 50, CurrentHealth = 5 };
        var service = new MonsterScalingProfileService(dao.Object, new(0.5M));

        var result = service.CreateProfileAtLevel(player, 3);

        Assert.AreEqual(new MonsterScalingProfile(24.25M, 37), result);
        Assert.AreEqual(22M, archetype.AttackBonus);
        Assert.AreEqual(4M, archetype.DefenseBonus);
        Assert.AreEqual(2, player.Level);
        Assert.AreEqual(5, player.CurrentHealth);
        dao.Verify(d => d.GetAllArchetypes(), Times.Once);
    }

    [TestMethod]
    public void CreateProfileFromTemplate_WeightOne_ProjectsWithoutDao()
    {
        var dao = new Mock<IArchetypeDao>(MockBehavior.Strict);
        var service = new MonsterScalingProfileService(dao.Object, new(1M));
        var template = CreateArchetype();

        Assert.AreEqual(new MonsterScalingProfile(22M, 37), service.CreateProfileFromTemplate(template, 3));
        Assert.AreEqual(12M, template.AttackBonus);
        dao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateProfileFromTemplate_BlendedWeight_UsesProjectedSharedProfile()
    {
        var dao = CreateDao();
        var service = new MonsterScalingProfileService(dao.Object, new(0.5M));

        Assert.AreEqual(new MonsterScalingProfile(17.625M, 31), service.CreateProfileFromTemplate(CreateArchetype(), 2));
        dao.Verify(d => d.GetAllArchetypes(), Times.Once);
    }

    [TestMethod]
    public void CreateSharedProfile_ExcludesNonCoreArchetypes()
    {
        var dao = new Mock<IArchetypeDao>();
        var custom = CreateArchetype(core: false);
        custom.AttackBonus = 1000M;
        dao.Setup(d => d.GetAllArchetypes()).Returns([CreateArchetype(), CreateArchetype(ArchetypeType.Magical), custom]);
        var service = new MonsterScalingProfileService(dao.Object, new(0M));

        Assert.AreEqual(new MonsterScalingProfile(19.5M, 37), service.CreateSharedProfile(3));
    }

    [TestMethod]
    public void CreateSharedProfile_NoCoreArchetypes_Throws()
    {
        var dao = new Mock<IArchetypeDao>();
        dao.Setup(d => d.GetAllArchetypes()).Returns([CreateArchetype(core: false)]);
        var service = new MonsterScalingProfileService(dao.Object, new(0M));
        Assert.ThrowsException<InvalidOperationException>(() => service.CreateSharedProfile(1));
    }

    [TestMethod]
    public void CreateSharedProfile_DaoFailure_PropagatesOriginalException()
    {
        var dao = new Mock<IArchetypeDao>();
        var failure = new InvalidOperationException("Database unavailable");
        dao.Setup(d => d.GetAllArchetypes()).Throws(failure);
        var service = new MonsterScalingProfileService(dao.Object, new(0M));

        Assert.AreSame(failure, Assert.ThrowsException<InvalidOperationException>(() => service.CreateSharedProfile(1)));
    }

    [TestMethod]
    public void Constructor_InvalidDependenciesOrWeight_Throws()
    {
        var dao = new Mock<IArchetypeDao>();
        Assert.ThrowsException<ArgumentNullException>(() => new MonsterScalingProfileService(null!, new(1M)));
        Assert.ThrowsException<ArgumentNullException>(() => new MonsterScalingProfileService(dao.Object, null!));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => new MonsterScalingProfileService(dao.Object, new(-0.01M)));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => new MonsterScalingProfileService(dao.Object, new(1.01M)));
    }

    [TestMethod]
    public void ProfileCreation_InvalidInputs_DoNotQueryDao()
    {
        var dao = new Mock<IArchetypeDao>(MockBehavior.Strict);
        var service = new MonsterScalingProfileService(dao.Object, new(0.5M));
        var player = new Player { Archetype = CreateArchetype(), Level = 2 };

        Assert.ThrowsException<ArgumentNullException>(() => service.CreateProfile(null!));
        Assert.ThrowsException<ArgumentNullException>(() => service.CreateProfileAtLevel(null!, 2));
        Assert.ThrowsException<ArgumentNullException>(() => service.CreateProfileFromTemplate(null!, 2));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => service.CreateProfileAtLevel(player, 0));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => service.CreateProfileAtLevel(player, 1));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => service.CreateProfileFromTemplate(CreateArchetype(), 0));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => service.CreateSharedProfile(0));
        dao.VerifyNoOtherCalls();
    }
}
