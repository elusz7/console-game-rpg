using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging.Abstractions;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers;

[TestClass]
public class CombatSkillHelperTests
{
    private CombatSkillHelper _helper = null!;

    [TestInitialize]
    public void Setup()
    {
        _helper = new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance);
    }

    private static Player CreatePlayer(int maxResource = 20, int currentResource = 20, int level = 5)
    {
        var player = new Player
        {
            Name = "Test Player",
            Level = level,
            CurrentHealth = 100,
            MaxHealth = 100,
            Archetype = new Archetype(maxResource)
            {
                Name = "Test Archetype",
                ArchetypeType = ArchetypeType.Hybrid,
                Skills = new List<Skill>()
            }
        };

        player.Archetype.UseResource(maxResource - currentResource);
        return player;
    }

    private static Skill CreateSkill(string kind = "Martial", string? name = null, int requiredLevel = 1, int cost = 10, int cooldown = 3, int elapsed = 3)
    {
        Skill skill = kind switch
        {
            "Martial" => new MartialSkill { DamageType = DamageType.Martial, TargetType = TargetType.SingleEnemy, SkillCategory = SkillCategory.Basic },
            "Magic" => new MagicSkill { DamageType = DamageType.Magical, TargetType = TargetType.SingleEnemy, SkillCategory = SkillCategory.Basic },
            "Support" => new SupportSkill { TargetType = TargetType.Self, StatAffected = StatType.Attack, SupportEffect = SupportEffectType.Boost, Duration = 2, SkillCategory = SkillCategory.Support },
            "Ultimate" => new UltimateSkill { DamageType = DamageType.Hybrid, TargetType = TargetType.SingleEnemy, SkillCategory = SkillCategory.Ultimate },
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        skill.Name = name ?? $"Test {kind}";
        skill.Description = "Test skill.";
        skill.RequiredLevel = requiredLevel;
        skill.Cost = cost;
        skill.Power = 30;
        skill.Cooldown = cooldown;
        skill.ElapsedTime = elapsed;
        return skill;
    }

    private static void AddSkills(Player player, params Skill[] skills)
    {
        foreach (var skill in skills)
            player.Archetype.Skills.Add(skill);
    }

    private void AssertAvailability(Player player, Skill[] expectedUsable, Skill[] expectedWaiting)
    {
        var result = _helper.GetAvailableSkills(player);

        Assert.AreEqual(expectedUsable.Length, result.UsableSkills.Count);
        Assert.AreEqual(expectedWaiting.Length, result.WaitingSkills.Count);

        for (var i = 0; i < expectedUsable.Length; i++)
            Assert.AreSame(expectedUsable[i], result.UsableSkills[i], $"Usable skill at index {i}.");

        for (var i = 0; i < expectedWaiting.Length; i++)
            Assert.AreSame(expectedWaiting[i], result.WaitingSkills[i], $"Waiting skill at index {i}.");
    }

    // Argument validation

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new CombatSkillHelper(null!));
    }

    [TestMethod]
    public void GetAvailableSkills_NullPlayer_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _helper.GetAvailableSkills(null!));
    }

    [TestMethod]
    public void IsSkillUsable_NullPlayer_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _helper.IsSkillUsable(null!, CreateSkill()));
    }

    [TestMethod]
    public void IsSkillUsable_NullSkill_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _helper.IsSkillUsable(CreatePlayer(), null!));
    }

    [TestMethod]
    public void GetAvailableSkills_NoSkills_ReturnsEmptyCollections()
    {
        var player = CreatePlayer();

        AssertAvailability(player, [], []);
        Assert.IsFalse(_helper.IsSkillUsable(player, CreateSkill()));
    }

    // Shared classification: both public methods must agree on availability.

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    [DataRow("Ultimate")]
    public void GetAvailableSkills_UnlockedReadyAffordableSkill_IsUsable(string kind)
    {
        var player = CreatePlayer();
        var skill = CreateSkill(kind, requiredLevel: 5, cost: 20, elapsed: 3);
        AddSkills(player, skill);

        // Exactly the required level, available resources and cooldown boundary.
        AssertAvailability(player, [skill], []);
        Assert.IsTrue(_helper.IsSkillUsable(player, skill));
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    [DataRow("Ultimate")]
    public void GetAvailableSkills_LockedSkill_IsExcludedEvenIfReadyAndAffordable(string kind)
    {
        var player = CreatePlayer(level: 4);
        var skill = CreateSkill(kind, requiredLevel: 5);
        AddSkills(player, skill);

        AssertAvailability(player, [], []);
        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    [DataRow("Ultimate")]
    public void GetAvailableSkills_LockedSkill_IsExcludedEvenWhenOnCooldown(string kind)
    {
        var player = CreatePlayer(level: 4);
        var skill = CreateSkill(kind, requiredLevel: 5, elapsed: 0);
        AddSkills(player, skill);

        AssertAvailability(player, [], []);
        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    [DataRow("Ultimate")]
    public void GetAvailableSkills_SkillOneTickBeforeReadiness_IsWaiting(string kind)
    {
        var player = CreatePlayer();
        var skill = CreateSkill(kind, cooldown: 3, elapsed: 2);
        AddSkills(player, skill);

        AssertAvailability(player, [], [skill]);
        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    [DataRow("Ultimate")]
    public void GetAvailableSkills_SkillPastCooldownBoundary_IsUsable(string kind)
    {
        var player = CreatePlayer();
        var skill = CreateSkill(kind, cooldown: 3, elapsed: 4);
        AddSkills(player, skill);

        AssertAvailability(player, [skill], []);
        Assert.IsTrue(_helper.IsSkillUsable(player, skill));
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    public void GetAvailableSkills_RegularSkillWithInsufficientCurrentResources_IsWaiting(string kind)
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 5);
        var skill = CreateSkill(kind, cost: 10);
        AddSkills(player, skill);

        AssertAvailability(player, [], [skill]);
        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    public void GetAvailableSkills_RegularSkillCostEqualsMaximumResources_IsWaitingWhenUnaffordable(string kind)
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 19);
        var skill = CreateSkill(kind, cost: 20);
        AddSkills(player, skill);

        AssertAvailability(player, [], [skill]);
        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
    }

    [DataTestMethod]
    [DataRow("Martial", 0)]
    [DataRow("Martial", 3)]
    [DataRow("Magic", 0)]
    [DataRow("Magic", 3)]
    [DataRow("Support", 0)]
    [DataRow("Support", 3)]
    public void GetAvailableSkills_RegularSkillCostExceedsMaximumResources_IsExcludedRegardlessOfCooldown(string kind, int elapsed)
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 10);
        var skill = CreateSkill(kind, cost: 21, elapsed: elapsed);
        AddSkills(player, skill);

        AssertAvailability(player, [], []);
        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
    }

    [TestMethod]
    public void GetAvailableSkills_RegularSkillOnCooldownAndUnaffordable_IsWaitingOnlyOnce()
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 5);
        var skill = CreateSkill(cost: 10, elapsed: 0);
        AddSkills(player, skill);

        AssertAvailability(player, [], [skill]);
        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    [DataRow("Ultimate")]
    public void GetAvailableSkills_ZeroCostAndZeroCooldown_IsUsableWithoutResources(string kind)
    {
        var player = CreatePlayer(maxResource: 0, currentResource: 0);
        var skill = CreateSkill(kind, cost: 0, cooldown: 0, elapsed: 0);
        AddSkills(player, skill);

        AssertAvailability(player, [skill], []);
        Assert.IsTrue(_helper.IsSkillUsable(player, skill));
    }

    // Ultimate skills deliberately use different waiting/exclusion rules.

    [DataTestMethod]
    [DataRow(5, 10)]
    [DataRow(5, 20)]
    [DataRow(5, 21)]
    public void GetAvailableSkills_UnchargedUltimate_IsWaitingRegardlessOfAffordability(int currentResource, int cost)
    {
        var player = CreatePlayer(maxResource: 20, currentResource: currentResource);
        var ultimate = CreateSkill("Ultimate", cost: cost, elapsed: 0);
        AddSkills(player, ultimate);

        AssertAvailability(player, [], [ultimate]);
        Assert.IsFalse(_helper.IsSkillUsable(player, ultimate));
    }

    [DataTestMethod]
    [DataRow(5, 10)]
    [DataRow(5, 20)]
    [DataRow(5, 21)]
    public void GetAvailableSkills_ReadyUnaffordableUltimate_IsExcludedRatherThanWaiting(int currentResource, int cost)
    {
        var player = CreatePlayer(maxResource: 20, currentResource: currentResource);
        var ultimate = CreateSkill("Ultimate", cost: cost);
        AddSkills(player, ultimate);

        AssertAvailability(player, [], []);
        Assert.IsFalse(_helper.IsSkillUsable(player, ultimate));
    }

    [TestMethod]
    public void GetAvailableSkills_TypeRatherThanCategoryDeterminesUltimateClassification()
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 5);
        var regular = CreateSkill(cost: 10);
        regular.SkillCategory = SkillCategory.Ultimate;
        var ultimate = CreateSkill("Ultimate", cost: 10);
        ultimate.SkillCategory = SkillCategory.Basic;
        AddSkills(player, regular, ultimate);

        AssertAvailability(player, [], [regular]);
        Assert.IsFalse(_helper.IsSkillUsable(player, regular));
        Assert.IsFalse(_helper.IsSkillUsable(player, ultimate));
    }

    // Runtime identity and ordering

    [TestMethod]
    public void IsSkillUsable_SkillNotOwnedByPlayer_ReturnsFalse()
    {
        var player = CreatePlayer();
        var skill = CreateSkill();

        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
        AssertAvailability(player, [], []);
    }

    [TestMethod]
    public void IsSkillUsable_DifferentSkillWithSameIdAndName_ReturnsFalse()
    {
        var player = CreatePlayer();
        var owned = CreateSkill(name: "Strike");
        var other = CreateSkill(name: "Strike");
        owned.Id = 42;
        other.Id = 42;
        AddSkills(player, owned);

        Assert.IsTrue(_helper.IsSkillUsable(player, owned));
        Assert.IsFalse(_helper.IsSkillUsable(player, other));
        AssertAvailability(player, [owned], []);
    }

    [TestMethod]
    public void IsSkillUsable_CloneBelongsToDifferentPlayer_ReturnsFalseEvenWithSameConfiguration()
    {
        var firstPlayer = CreatePlayer();
        var secondPlayer = CreatePlayer();
        var firstSkill = CreateSkill();
        var secondSkill = firstSkill.Clone();
        secondSkill.ElapsedTime = secondSkill.Cooldown;
        AddSkills(firstPlayer, firstSkill);
        AddSkills(secondPlayer, secondSkill);

        Assert.IsTrue(_helper.IsSkillUsable(firstPlayer, firstSkill));
        Assert.IsTrue(_helper.IsSkillUsable(secondPlayer, secondSkill));
        Assert.IsFalse(_helper.IsSkillUsable(firstPlayer, secondSkill));
        Assert.IsFalse(_helper.IsSkillUsable(secondPlayer, firstSkill));
    }

    [TestMethod]
    public void IsSkillUsable_TwoOwnedSkillsWithSameIdentityFields_AreEvaluatedIndependently()
    {
        var player = CreatePlayer();
        var ready = CreateSkill(name: "Strike");
        var waiting = CreateSkill(name: "Strike", elapsed: 0);
        ready.Id = 42;
        waiting.Id = 42;
        AddSkills(player, waiting, ready);

        AssertAvailability(player, [ready], [waiting]);
        Assert.IsTrue(_helper.IsSkillUsable(player, ready));
        Assert.IsFalse(_helper.IsSkillUsable(player, waiting));
    }

    [TestMethod]
    public void GetAvailableSkills_MixedSkills_PreservesRegularBeforeUltimateAndRelativeOrdering()
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 10);
        var ultimateReady1 = CreateSkill("Ultimate", "Ultimate A", cost: 10);
        var ultimateWaiting1 = CreateSkill("Ultimate", "Ultimate B", elapsed: 0);
        var ready1 = CreateSkill("Magic", "Magic A");
        var waiting1 = CreateSkill("Support", "Support A", cost: 15);
        var locked = CreateSkill("Magic", "Locked", requiredLevel: 6);
        var ultimateReady2 = CreateSkill("Ultimate", "Ultimate C", cost: 5);
        var ready2 = CreateSkill("Martial", "Martial A");
        var ultimateExcluded = CreateSkill("Ultimate", "Ultimate D", cost: 15);
        var waiting2 = CreateSkill("Magic", "Magic B", elapsed: 0);
        var excluded = CreateSkill("Support", "Excluded", cost: 21);
        var ultimateWaiting2 = CreateSkill("Ultimate", "Ultimate E", elapsed: 1);
        AddSkills(player, ultimateReady1, ultimateWaiting1, ready1, waiting1, locked,
            ultimateReady2, ready2, ultimateExcluded, waiting2, excluded, ultimateWaiting2);

        AssertAvailability(player, [ready1, ready2, ultimateReady1, ultimateReady2], [waiting1, waiting2, ultimateWaiting1, ultimateWaiting2]);

        foreach (var skill in new[] { ready1, ready2, ultimateReady1, ultimateReady2 })
            Assert.IsTrue(_helper.IsSkillUsable(player, skill));

        foreach (var skill in new[] { waiting1, waiting2, ultimateWaiting1, ultimateWaiting2, locked, ultimateExcluded, excluded })
            Assert.IsFalse(_helper.IsSkillUsable(player, skill));
    }

    // Availability is recalculated from current runtime state.

    [TestMethod]
    public void GetAvailableSkills_ResourceRecoveryAndSpending_ReclassifiesRegularAndUltimateSkills()
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 5);
        var regular = CreateSkill(cost: 10);
        var ultimate = CreateSkill("Ultimate", cost: 10);
        AddSkills(player, regular, ultimate);

        AssertAvailability(player, [], [regular]);

        player.Archetype.RecoverResource(5);

        AssertAvailability(player, [regular, ultimate], []);
        Assert.IsTrue(_helper.IsSkillUsable(player, regular));
        Assert.IsTrue(_helper.IsSkillUsable(player, ultimate));

        player.Archetype.UseResource(1);

        AssertAvailability(player, [], [regular]);
        Assert.IsFalse(_helper.IsSkillUsable(player, regular));
        Assert.IsFalse(_helper.IsSkillUsable(player, ultimate));
    }

    [TestMethod]
    public void GetAvailableSkills_MaximumResourceIncrease_MakesPreviouslyExcludedRegularSkillWait()
    {
        var player = CreatePlayer(maxResource: 10, currentResource: 10);
        var skill = CreateSkill(cost: 15);
        AddSkills(player, skill);

        AssertAvailability(player, [], []);

        player.Archetype.SetMaxResource(15);

        AssertAvailability(player, [], [skill]);
        Assert.IsFalse(_helper.IsSkillUsable(player, skill));

        player.Archetype.RecoverResource(5);

        AssertAvailability(player, [skill], []);
        Assert.IsTrue(_helper.IsSkillUsable(player, skill));
    }

    [TestMethod]
    public void GetAvailableSkills_LevelIncrease_UnlocksRegularAndUltimateSkills()
    {
        var player = CreatePlayer(level: 2);
        var regular = CreateSkill(requiredLevel: 3);
        var ultimate = CreateSkill("Ultimate", requiredLevel: 3, elapsed: 0);
        AddSkills(player, regular, ultimate);

        AssertAvailability(player, [], []);

        player.Level = 3;

        AssertAvailability(player, [regular], [ultimate]);
        Assert.IsTrue(_helper.IsSkillUsable(player, regular));
        Assert.IsFalse(_helper.IsSkillUsable(player, ultimate));
    }

    [TestMethod]
    public void GetAvailableSkills_CooldownProgressAndReset_ReclassifiesRegularAndUltimateSkills()
    {
        var player = CreatePlayer();
        var regular = CreateSkill(elapsed: 2);
        var ultimate = CreateSkill("Ultimate", elapsed: 2);
        AddSkills(player, regular, ultimate);

        AssertAvailability(player, [], [regular, ultimate]);

        regular.UpdateElapsedTime();
        ultimate.UpdateElapsedTime();

        AssertAvailability(player, [regular, ultimate], []);
        Assert.IsTrue(_helper.IsSkillUsable(player, regular));
        Assert.IsTrue(_helper.IsSkillUsable(player, ultimate));

        regular.Reset();
        ultimate.Reset();

        AssertAvailability(player, [], [regular, ultimate]);
        Assert.IsFalse(_helper.IsSkillUsable(player, regular));
        Assert.IsFalse(_helper.IsSkillUsable(player, ultimate));
    }

    [TestMethod]
    public void GetAvailableSkills_UltimateFinishesChargingWithoutResources_TransitionsFromWaitingToExcluded()
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 5);
        var ultimate = CreateSkill("Ultimate", cost: 10, elapsed: 2);
        AddSkills(player, ultimate);

        AssertAvailability(player, [], [ultimate]);

        ultimate.UpdateElapsedTime();

        AssertAvailability(player, [], []);
        Assert.IsFalse(_helper.IsSkillUsable(player, ultimate));

        player.Archetype.RecoverResource(5);

        AssertAvailability(player, [ultimate], []);
        Assert.IsTrue(_helper.IsSkillUsable(player, ultimate));
    }

    [TestMethod]
    public void IsSkillUsable_RemovedSkill_IsNoLongerUsable()
    {
        var player = CreatePlayer();
        var skill = CreateSkill();
        AddSkills(player, skill);
        Assert.IsTrue(_helper.IsSkillUsable(player, skill));

        player.Archetype.Skills.Remove(skill);

        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
        AssertAvailability(player, [], []);
    }

    [TestMethod]
    public void GetAvailableSkills_RepeatedQueries_DoNotConsumeResourcesAdvanceCooldownOrModifySkillCollection()
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 10);
        var ready = CreateSkill(cost: 10);
        var ultimate = CreateSkill("Ultimate", elapsed: 1);
        AddSkills(player, ultimate, ready);

        for (var i = 0; i < 3; i++)
        {
            AssertAvailability(player, [ready], [ultimate]);
            Assert.IsTrue(_helper.IsSkillUsable(player, ready));
            Assert.IsFalse(_helper.IsSkillUsable(player, ultimate));
        }

        Assert.AreEqual(10, player.Archetype.CurrentResource);
        Assert.AreEqual(20, player.Archetype.MaxResource);
        Assert.AreEqual(3, ready.ElapsedTime);
        Assert.AreEqual(1, ultimate.ElapsedTime);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(0, player.ActionItems.Count);
        CollectionAssert.AreEqual(new Skill[] { ultimate, ready }, player.Archetype.Skills.ToList());
    }

    [TestMethod]
    public void GetAvailableSkills_ReturnsNewCollectionsWithoutChangingPreviouslyReturnedMembership()
    {
        var player = CreatePlayer();
        var skill = CreateSkill();
        AddSkills(player, skill);
        var first = _helper.GetAvailableSkills(player);

        skill.Reset();

        var second = _helper.GetAvailableSkills(player);

        Assert.AreNotSame(first.UsableSkills, second.UsableSkills);
        Assert.AreNotSame(first.WaitingSkills, second.WaitingSkills);
        Assert.AreEqual(1, first.UsableSkills.Count);
        Assert.AreSame(skill, first.UsableSkills[0]);
        Assert.AreEqual(0, first.WaitingSkills.Count);
        Assert.AreEqual(0, second.UsableSkills.Count);
        Assert.AreEqual(1, second.WaitingSkills.Count);
        Assert.AreSame(skill, second.WaitingSkills[0]);

        second.WaitingSkills.Clear();

        Assert.AreEqual(1, player.Archetype.Skills.Count);
        AssertAvailability(player, [], [skill]);
    }
}