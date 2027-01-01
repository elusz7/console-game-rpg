using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging.Abstractions;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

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

    private static Skill CreateSkill(string kind = "Martial", string? name = null, int requiredLevel = 1, int cost = 10,
        int cooldown = 3, int elapsed = 3)
    {
        Skill skill = kind switch
        {
            "Martial" => new MartialSkill
            {
                DamageType = DamageType.Martial, TargetType = TargetType.SingleEnemy,
                SkillCategory = SkillCategory.Basic
            },
            "Magic" => new MagicSkill
            {
                DamageType = DamageType.Magical, TargetType = TargetType.SingleEnemy,
                SkillCategory = SkillCategory.Basic
            },
            "Support" => new SupportSkill
            {
                TargetType = TargetType.Self, StatAffected = StatType.Attack, SupportEffect = SupportEffectType.Boost,
                Duration = 2, SkillCategory = SkillCategory.Support
            },
            "Ultimate" => new UltimateSkill
            {
                DamageType = DamageType.Hybrid, TargetType = TargetType.SingleEnemy,
                SkillCategory = SkillCategory.Ultimate
            },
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
    public void GetAvailableSkills_RegularSkillCostExceedsMaximumResources_IsExcludedRegardlessOfCooldown(string kind,
        int elapsed)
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

        AssertAvailability(player, [ready1, ready2, ultimateReady1, ultimateReady2],
            [waiting1, waiting2, ultimateWaiting1, ultimateWaiting2]);

        foreach (var skill in new[] { ready1, ready2, ultimateReady1, ultimateReady2 })
            Assert.IsTrue(_helper.IsSkillUsable(player, skill));

        foreach (var skill in new[]
                     { waiting1, waiting2, ultimateWaiting1, ultimateWaiting2, locked, ultimateExcluded, excluded })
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

    #region Unavailable Skill Argument Validation

    [TestMethod]
    public void GetUnavailableSkills_NullPlayer_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.GetUnavailableSkills(null!));

        Assert.AreEqual("player", exception.ParamName);
    }

    [TestMethod]
    public void GetUnavailableSkillReason_NullPlayer_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.GetUnavailableSkillReason(null!, CreateSkill()));

        Assert.AreEqual("player", exception.ParamName);
    }

    [TestMethod]
    public void GetUnavailableSkillReason_NullSkill_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.GetUnavailableSkillReason(CreatePlayer(), null!));

        Assert.AreEqual("skill", exception.ParamName);
    }

    #endregion

    #region Unavailable Skill Collections

    [TestMethod]
    public void GetUnavailableSkills_NoSkills_ReturnsEmptyCollection()
    {
        var player = CreatePlayer();

        var unavailable = _helper.GetUnavailableSkills(player);

        Assert.AreEqual(0, unavailable.Count);
    }

    [TestMethod]
    public void GetUnavailableSkills_AllSkillsUsable_ReturnsEmptyCollection()
    {
        var player = CreatePlayer();

        AddSkills(player,
            CreateSkill("Martial"),
            CreateSkill("Magic"),
            CreateSkill("Support"),
            CreateSkill("Ultimate"));

        var unavailable = _helper.GetUnavailableSkills(player);

        Assert.AreEqual(0, unavailable.Count);
    }

    [TestMethod]
    public void GetUnavailableSkills_IncludesWaitingLockedAndExcludedSkills()
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 10);

        var ready = CreateSkill(name: "Ready", cost: 10);
        var cooldown = CreateSkill(name: "Cooldown", elapsed: 0);
        var insufficient = CreateSkill(name: "Insufficient", cost: 15);
        var excessiveCost = CreateSkill(name: "Excessive Cost", cost: 25);
        var locked = CreateSkill(name: "Locked", requiredLevel: 6);

        var readyUltimate = CreateSkill("Ultimate", "Ready Ultimate", cost: 10);
        var chargingUltimate = CreateSkill("Ultimate", "Charging Ultimate", elapsed: 0);
        var unaffordableUltimate = CreateSkill("Ultimate", "Unaffordable Ultimate", cost: 15);
        var lockedUltimate = CreateSkill("Ultimate", "Locked Ultimate", requiredLevel: 6);

        AddSkills(player,
            ready,
            cooldown,
            insufficient,
            excessiveCost,
            locked,
            readyUltimate,
            chargingUltimate,
            unaffordableUltimate,
            lockedUltimate);

        var unavailable = _helper.GetUnavailableSkills(player);

        CollectionAssert.AreEqual(new Skill[]
        {
            cooldown,
            insufficient,
            excessiveCost,
            locked,
            chargingUltimate,
            unaffordableUltimate,
            lockedUltimate
        }, unavailable);

        AssertAvailability(
            player,
            [ready, readyUltimate],
            [cooldown, insufficient, chargingUltimate]);
    }

    [TestMethod]
    public void GetUnavailableSkills_PreservesRegularBeforeUltimateAndRelativeOrdering()
    {
        var player = CreatePlayer(currentResource: 5);

        var firstUltimate = CreateSkill("Ultimate", "First Ultimate");
        var firstRegular = CreateSkill("Magic", "First Regular");
        var secondUltimate = CreateSkill("Ultimate", "Second Ultimate", elapsed: 0);
        var secondRegular = CreateSkill("Support", "Second Regular", elapsed: 0);
        var thirdRegular = CreateSkill("Martial", "Third Regular", requiredLevel: 10);

        AddSkills(player,
            firstUltimate,
            firstRegular,
            secondUltimate,
            secondRegular,
            thirdRegular);

        var unavailable = _helper.GetUnavailableSkills(player);

        CollectionAssert.AreEqual(new Skill[]
        {
            firstRegular,
            secondRegular,
            thirdRegular,
            firstUltimate,
            secondUltimate
        }, unavailable);
    }

    [TestMethod]
    public void GetUnavailableSkills_EachReturnedSkillIsNotUsableAndHasExplanation()
    {
        var player = CreatePlayer(currentResource: 5);

        AddSkills(player,
            CreateSkill(cost: 10),
            CreateSkill(elapsed: 0),
            CreateSkill(requiredLevel: 10),
            CreateSkill(cost: 25),
            CreateSkill("Ultimate", cost: 10),
            CreateSkill("Ultimate", elapsed: 0),
            CreateSkill(cost: 5));

        var unavailable = _helper.GetUnavailableSkills(player);

        Assert.AreEqual(6, unavailable.Count);

        foreach (var skill in unavailable)
        {
            Assert.IsFalse(_helper.IsSkillUsable(player, skill));

            var reason = _helper.GetUnavailableSkillReason(player, skill);

            Assert.IsFalse(string.IsNullOrWhiteSpace(reason),
                $"Unavailable skill '{skill.Name}' should have a reason.");
        }
    }

    [TestMethod]
    public void GetUnavailableSkills_UsableAndUnavailableCollectionsAreMutuallyExclusive()
    {
        var player = CreatePlayer(currentResource: 10);

        var ready = CreateSkill(cost: 10);
        var waiting = CreateSkill(elapsed: 0);
        var locked = CreateSkill(requiredLevel: 6);
        var excluded = CreateSkill(cost: 25);
        var readyUltimate = CreateSkill("Ultimate", cost: 5);
        var unavailableUltimate = CreateSkill("Ultimate", cost: 15);

        AddSkills(player,
            ready,
            waiting,
            locked,
            excluded,
            readyUltimate,
            unavailableUltimate);

        var available = _helper.GetAvailableSkills(player);
        var unavailable = _helper.GetUnavailableSkills(player);

        Assert.IsFalse(available.UsableSkills.Any(usable =>
            unavailable.Any(skill => ReferenceEquals(skill, usable))));

        Assert.AreEqual(
            player.Archetype.Skills.Count,
            available.UsableSkills.Count + unavailable.Count);
    }

    #endregion

    #region Availability Reason - Usable and Locked Skills

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    [DataRow("Ultimate")]
    public void GetUnavailableSkillReason_UsableSkill_ReturnsNull(string kind)
    {
        var player = CreatePlayer();
        var skill = CreateSkill(kind);

        AddSkills(player, skill);

        Assert.IsTrue(_helper.IsSkillUsable(player, skill));
        Assert.IsNull(_helper.GetUnavailableSkillReason(player, skill));
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    [DataRow("Ultimate")]
    public void GetUnavailableSkillReason_LockedSkill_DisplaysRequiredLevel(string kind)
    {
        var player = CreatePlayer(level: 5);

        var skill = CreateSkill(kind, requiredLevel: 8);

        AddSkills(player, skill);

        var reason = _helper.GetUnavailableSkillReason(player, skill);

        Assert.AreEqual("Requires level 8 (current level: 5).", reason);
        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Ultimate")]
    public void GetUnavailableSkillReason_LockedSkill_LevelRequirementTakesPrecedence(string kind)
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 5, level: 5);

        var skill = CreateSkill(kind, requiredLevel: 8, cost: 25, elapsed: 0);

        AddSkills(player, skill);

        var reason = _helper.GetUnavailableSkillReason(player, skill);

        Assert.AreEqual("Requires level 8 (current level: 5).", reason);
    }

    #endregion

    #region Availability Reason - Regular Skill Cooldowns

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    public void GetUnavailableSkillReason_RegularSkillOnCooldown_DisplaysRemainingTurns(string kind)
    {
        var player = CreatePlayer();

        var skill = CreateSkill(kind, cooldown: 3, elapsed: 1);

        AddSkills(player, skill);

        var reason = _helper.GetUnavailableSkillReason(player, skill);

        Assert.AreEqual("Cooldown: 2 turns remaining.", reason);
        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
    }

    [TestMethod]
    public void GetUnavailableSkillReason_OneCooldownTurnRemaining_UsesSingularLabel()
    {
        var player = CreatePlayer();

        var skill = CreateSkill(cooldown: 3, elapsed: 2);

        AddSkills(player, skill);

        Assert.AreEqual(
            "Cooldown: 1 turn remaining.",
            _helper.GetUnavailableSkillReason(player, skill));
    }

    [TestMethod]
    public void GetUnavailableSkillReason_CooldownCompleted_DoesNotDisplayCooldownReason()
    {
        var player = CreatePlayer();

        var skill = CreateSkill(cooldown: 3, elapsed: 3);

        AddSkills(player, skill);

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, skill));
    }

    #endregion

    #region Availability Reason - Ultimate Skill Charging

    [TestMethod]
    public void GetUnavailableSkillReason_UltimateCharging_DisplaysRemainingChargeTurns()
    {
        var player = CreatePlayer();

        var ultimate = CreateSkill("Ultimate", cooldown: 5, elapsed: 2);

        AddSkills(player, ultimate);

        var reason = _helper.GetUnavailableSkillReason(player, ultimate);

        Assert.AreEqual("Charging: 3 turns remaining.", reason);
        Assert.IsFalse(_helper.IsSkillUsable(player, ultimate));
    }

    [TestMethod]
    public void GetUnavailableSkillReason_UltimateOneChargeTurnRemaining_UsesSingularLabel()
    {
        var player = CreatePlayer();

        var ultimate = CreateSkill("Ultimate", cooldown: 5, elapsed: 4);

        AddSkills(player, ultimate);

        Assert.AreEqual(
            "Charging: 1 turn remaining.",
            _helper.GetUnavailableSkillReason(player, ultimate));
    }

    [TestMethod]
    public void GetUnavailableSkillReason_ChargedAffordableUltimate_ReturnsNull()
    {
        var player = CreatePlayer();

        var ultimate = CreateSkill("Ultimate", cooldown: 5, elapsed: 5);

        AddSkills(player, ultimate);

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, ultimate));
        Assert.IsTrue(_helper.IsSkillUsable(player, ultimate));
    }

    #endregion

    #region Availability Reason - Resource Requirements

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    [DataRow("Ultimate")]
    public void GetUnavailableSkillReason_InsufficientResources_DisplaysCostAndAvailableResources(string kind)
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 5);
        player.Archetype.ResourceName = "Mana";

        var skill = CreateSkill(kind, cost: 10);

        AddSkills(player, skill);

        var reason = _helper.GetUnavailableSkillReason(player, skill);

        Assert.AreEqual("Requires 10 Mana (available: 5).", reason);
        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
    }

    [DataTestMethod]
    [DataRow("Mana")]
    [DataRow("Rage")]
    [DataRow("Energy")]
    [DataRow("Focus")]
    public void GetUnavailableSkillReason_UsesArchetypeResourceName(string resourceName)
    {
        var player = CreatePlayer(currentResource: 5);
        player.Archetype.ResourceName = resourceName;

        var skill = CreateSkill(cost: 10);

        AddSkills(player, skill);

        Assert.AreEqual(
            $"Requires 10 {resourceName} (available: 5).",
            _helper.GetUnavailableSkillReason(player, skill));
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    public void GetUnavailableSkillReason_MissingResourceName_UsesGenericResourceLabel(string? resourceName)
    {
        var player = CreatePlayer(currentResource: 5);
        player.Archetype.ResourceName = resourceName!;

        var skill = CreateSkill(cost: 10);

        AddSkills(player, skill);

        Assert.AreEqual(
            "Requires 10 resources (available: 5).",
            _helper.GetUnavailableSkillReason(player, skill));
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    [DataRow("Ultimate")]
    public void GetUnavailableSkillReason_CostExceedsMaximum_DisplaysMaximumResourceCapacity(string kind)
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 20);
        player.Archetype.ResourceName = "Mana";

        var skill = CreateSkill(kind, cost: 25);

        AddSkills(player, skill);

        var reason = _helper.GetUnavailableSkillReason(player, skill);

        Assert.AreEqual("Requires 25 Mana (maximum: 20).", reason);

        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
        AssertAvailability(player, [], []);

        CollectionAssert.Contains(
            _helper.GetUnavailableSkills(player),
            skill);
    }

    [TestMethod]
    public void GetUnavailableSkillReason_CostEqualsMaximumButExceedsCurrent_DisplaysCurrentResourceRequirement()
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 19);
        player.Archetype.ResourceName = "Mana";

        var skill = CreateSkill(cost: 20);

        AddSkills(player, skill);

        Assert.AreEqual(
            "Requires 20 Mana (available: 19).",
            _helper.GetUnavailableSkillReason(player, skill));
    }

    [TestMethod]
    public void GetUnavailableSkillReason_ExactCurrentResourceBalance_ReturnsNull()
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 10);

        var skill = CreateSkill(cost: 10);

        AddSkills(player, skill);

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, skill));
        Assert.IsTrue(_helper.IsSkillUsable(player, skill));
    }

    #endregion

    #region Availability Reason - Multiple Restrictions

    [TestMethod]
    public void GetUnavailableSkillReason_RegularSkillOnCooldownAndUnaffordable_DisplaysBothReasons()
    {
        var player = CreatePlayer(currentResource: 5);
        player.Archetype.ResourceName = "Mana";

        var skill = CreateSkill(cost: 10, cooldown: 3, elapsed: 1);

        AddSkills(player, skill);

        Assert.AreEqual(
            "Cooldown: 2 turns remaining. Requires 10 Mana (available: 5).",
            _helper.GetUnavailableSkillReason(player, skill));

        AssertAvailability(player, [], [skill]);
    }

    [TestMethod]
    public void GetUnavailableSkillReason_RegularSkillOnCooldownAndCostExceedsMaximum_DisplaysBothReasons()
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 10);
        player.Archetype.ResourceName = "Mana";

        var skill = CreateSkill(cost: 25, cooldown: 3, elapsed: 1);

        AddSkills(player, skill);

        Assert.AreEqual(
            "Cooldown: 2 turns remaining. Requires 25 Mana (maximum: 20).",
            _helper.GetUnavailableSkillReason(player, skill));

        AssertAvailability(player, [], []);
    }

    [TestMethod]
    public void GetUnavailableSkillReason_UltimateChargingAndUnaffordable_DisplaysBothReasons()
    {
        var player = CreatePlayer(currentResource: 5);
        player.Archetype.ResourceName = "Mana";

        var ultimate = CreateSkill("Ultimate", cost: 10, cooldown: 5, elapsed: 2);

        AddSkills(player, ultimate);

        Assert.AreEqual(
            "Charging: 3 turns remaining. Requires 10 Mana (available: 5).",
            _helper.GetUnavailableSkillReason(player, ultimate));

        AssertAvailability(player, [], [ultimate]);
    }

    [TestMethod]
    public void GetUnavailableSkillReason_UltimateChargingAndCostExceedsMaximum_DisplaysBothReasons()
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 10);
        player.Archetype.ResourceName = "Mana";

        var ultimate = CreateSkill("Ultimate", cost: 25, cooldown: 5, elapsed: 2);

        AddSkills(player, ultimate);

        Assert.AreEqual(
            "Charging: 3 turns remaining. Requires 25 Mana (maximum: 20).",
            _helper.GetUnavailableSkillReason(player, ultimate));

        // Uncharged ultimates retain their existing waiting classification,
        // even when their resource cost exceeds maximum capacity.
        AssertAvailability(player, [], [ultimate]);
    }

    #endregion

    #region Availability Reason - Runtime Ownership

    [TestMethod]
    public void GetUnavailableSkillReason_SkillNotOwnedByPlayer_DisplaysOwnershipReason()
    {
        var player = CreatePlayer();

        var skill = CreateSkill();

        Assert.AreEqual(
            "This skill does not belong to the player.",
            _helper.GetUnavailableSkillReason(player, skill));

        Assert.IsFalse(_helper.IsSkillUsable(player, skill));
    }

    [TestMethod]
    public void GetUnavailableSkillReason_DifferentSkillWithSameIdAndName_DisplaysOwnershipReason()
    {
        var player = CreatePlayer();

        var owned = CreateSkill(name: "Strike");
        var other = CreateSkill(name: "Strike");

        owned.Id = 42;
        other.Id = 42;

        AddSkills(player, owned);

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, owned));

        Assert.AreEqual(
            "This skill does not belong to the player.",
            _helper.GetUnavailableSkillReason(player, other));
    }

    [TestMethod]
    public void GetUnavailableSkillReason_RemovedSkill_DisplaysOwnershipReason()
    {
        var player = CreatePlayer();

        var skill = CreateSkill();

        AddSkills(player, skill);

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, skill));

        player.Archetype.Skills.Remove(skill);

        Assert.AreEqual(
            "This skill does not belong to the player.",
            _helper.GetUnavailableSkillReason(player, skill));

        Assert.AreEqual(0, _helper.GetUnavailableSkills(player).Count);
    }

    #endregion

    #region Dynamic Availability Feedback

    [TestMethod]
    public void GetUnavailableSkillReason_ResourceRecovery_UpdatesReasonThenReturnsNull()
    {
        var player = CreatePlayer(currentResource: 5);
        player.Archetype.ResourceName = "Mana";

        var skill = CreateSkill(cost: 10);

        AddSkills(player, skill);

        Assert.AreEqual(
            "Requires 10 Mana (available: 5).",
            _helper.GetUnavailableSkillReason(player, skill));

        player.Archetype.RecoverResource(3);

        Assert.AreEqual(
            "Requires 10 Mana (available: 8).",
            _helper.GetUnavailableSkillReason(player, skill));

        player.Archetype.RecoverResource(2);

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, skill));
        Assert.AreEqual(0, _helper.GetUnavailableSkills(player).Count);
    }

    [TestMethod]
    public void GetUnavailableSkillReason_ResourceSpending_MakesPreviouslyAvailableSkillUnavailable()
    {
        var player = CreatePlayer(currentResource: 10);
        player.Archetype.ResourceName = "Mana";

        var skill = CreateSkill(cost: 10);

        AddSkills(player, skill);

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, skill));

        player.Archetype.UseResource(1);

        Assert.AreEqual(
            "Requires 10 Mana (available: 9).",
            _helper.GetUnavailableSkillReason(player, skill));

        CollectionAssert.AreEqual(
            new Skill[] { skill },
            _helper.GetUnavailableSkills(player));
    }

    [DataTestMethod]
    [DataRow("Martial", "Cooldown")]
    [DataRow("Magic", "Cooldown")]
    [DataRow("Support", "Cooldown")]
    [DataRow("Ultimate", "Charging")]
    public void GetUnavailableSkillReason_CooldownProgress_UpdatesRemainingTurns(string kind, string label)
    {
        var player = CreatePlayer();

        var skill = CreateSkill(kind, cooldown: 3, elapsed: 1);

        AddSkills(player, skill);

        Assert.AreEqual(
            $"{label}: 2 turns remaining.",
            _helper.GetUnavailableSkillReason(player, skill));

        skill.UpdateElapsedTime();

        Assert.AreEqual(
            $"{label}: 1 turn remaining.",
            _helper.GetUnavailableSkillReason(player, skill));

        skill.UpdateElapsedTime();

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, skill));

        Assert.AreEqual(0, _helper.GetUnavailableSkills(player).Count);
    }

    [TestMethod]
    public void GetUnavailableSkillReason_CooldownReset_MakesPreviouslyAvailableSkillUnavailable()
    {
        var player = CreatePlayer();

        var skill = CreateSkill(cooldown: 3, elapsed: 3);

        AddSkills(player, skill);

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, skill));

        skill.Reset();

        Assert.AreEqual(
            "Cooldown: 3 turns remaining.",
            _helper.GetUnavailableSkillReason(player, skill));

        CollectionAssert.AreEqual(
            new Skill[] { skill },
            _helper.GetUnavailableSkills(player));
    }

    [TestMethod]
    public void GetUnavailableSkillReason_LevelIncrease_RemovesLockedReason()
    {
        var player = CreatePlayer(level: 4);

        var skill = CreateSkill(requiredLevel: 5);

        AddSkills(player, skill);

        Assert.AreEqual(
            "Requires level 5 (current level: 4).",
            _helper.GetUnavailableSkillReason(player, skill));

        player.Level = 5;

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, skill));

        Assert.AreEqual(0, _helper.GetUnavailableSkills(player).Count);
    }

    [TestMethod]
    public void GetUnavailableSkillReason_MaximumResourceIncrease_UpdatesCapacityReason()
    {
        var player = CreatePlayer(maxResource: 10, currentResource: 10);
        player.Archetype.ResourceName = "Mana";

        var skill = CreateSkill(cost: 15);

        AddSkills(player, skill);

        Assert.AreEqual(
            "Requires 15 Mana (maximum: 10).",
            _helper.GetUnavailableSkillReason(player, skill));

        player.Archetype.SetMaxResource(15);

        Assert.AreEqual(
            "Requires 15 Mana (available: 10).",
            _helper.GetUnavailableSkillReason(player, skill));

        player.Archetype.RecoverResource(5);

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, skill));
    }

    [TestMethod]
    public void GetUnavailableSkillReason_UltimateFinishesChargingWithoutResources_RetainsResourceReason()
    {
        var player = CreatePlayer(currentResource: 5);
        player.Archetype.ResourceName = "Mana";

        var ultimate = CreateSkill("Ultimate", cost: 10, cooldown: 3, elapsed: 2);

        AddSkills(player, ultimate);

        Assert.AreEqual(
            "Charging: 1 turn remaining. Requires 10 Mana (available: 5).",
            _helper.GetUnavailableSkillReason(player, ultimate));

        AssertAvailability(player, [], [ultimate]);

        ultimate.UpdateElapsedTime();

        Assert.AreEqual(
            "Requires 10 Mana (available: 5).",
            _helper.GetUnavailableSkillReason(player, ultimate));

        AssertAvailability(player, [], []);

        CollectionAssert.AreEqual(
            new Skill[] { ultimate },
            _helper.GetUnavailableSkills(player));

        player.Archetype.RecoverResource(5);

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, ultimate));

        AssertAvailability(player, [ultimate], []);
    }

    #endregion

    #region Availability Feedback State Integrity

    [TestMethod]
    public void GetUnavailableSkills_RepeatedQueries_DoNotModifyCombatState()
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 5);

        var regular = CreateSkill(cost: 10, elapsed: 1);
        var ultimate = CreateSkill("Ultimate", cost: 15, elapsed: 2);

        AddSkills(player, regular, ultimate);

        for (var i = 0; i < 3; i++)
        {
            var unavailable = _helper.GetUnavailableSkills(player);

            CollectionAssert.AreEqual(
                new Skill[] { regular, ultimate },
                unavailable);
        }

        Assert.AreEqual(5, player.Archetype.CurrentResource);
        Assert.AreEqual(20, player.Archetype.MaxResource);
        Assert.AreEqual(1, regular.ElapsedTime);
        Assert.AreEqual(2, ultimate.ElapsedTime);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(0, player.ActionItems.Count);

        CollectionAssert.AreEqual(
            new Skill[] { regular, ultimate },
            player.Archetype.Skills.ToList());
    }

    [TestMethod]
    public void GetUnavailableSkillReason_RepeatedQueries_DoNotModifyCombatState()
    {
        var player = CreatePlayer(currentResource: 5);
        player.Archetype.ResourceName = "Mana";

        var regular = CreateSkill(cost: 10, elapsed: 1);
        var ultimate = CreateSkill("Ultimate", cost: 15, elapsed: 2);

        AddSkills(player, regular, ultimate);

        var regularReason = _helper.GetUnavailableSkillReason(player, regular);
        var ultimateReason = _helper.GetUnavailableSkillReason(player, ultimate);

        for (var i = 0; i < 3; i++)
        {
            Assert.AreEqual(
                regularReason,
                _helper.GetUnavailableSkillReason(player, regular));

            Assert.AreEqual(
                ultimateReason,
                _helper.GetUnavailableSkillReason(player, ultimate));
        }

        Assert.AreEqual(5, player.Archetype.CurrentResource);
        Assert.AreEqual(1, regular.ElapsedTime);
        Assert.AreEqual(2, ultimate.ElapsedTime);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(0, player.ActionItems.Count);
    }

    [TestMethod]
    public void GetUnavailableSkills_ReturnsIndependentCollections()
    {
        var player = CreatePlayer();

        var skill = CreateSkill(elapsed: 0);

        AddSkills(player, skill);

        var first = _helper.GetUnavailableSkills(player);
        var second = _helper.GetUnavailableSkills(player);

        Assert.AreNotSame(first, second);

        first.Clear();

        Assert.AreEqual(1, second.Count);
        Assert.AreEqual(1, player.Archetype.Skills.Count);

        Assert.AreSame(skill, second.Single());
        Assert.AreSame(skill, player.Archetype.Skills.Single());
    }

    [TestMethod]
    public void GetUnavailableSkills_PreviousCollectionMembershipRemainsUnchanged()
    {
        var player = CreatePlayer(currentResource: 5);

        var skill = CreateSkill(cost: 10);

        AddSkills(player, skill);

        var first = _helper.GetUnavailableSkills(player);

        player.Archetype.RecoverResource(5);

        var second = _helper.GetUnavailableSkills(player);

        Assert.AreEqual(1, first.Count);
        Assert.AreSame(skill, first.Single());

        Assert.AreEqual(0, second.Count);
        Assert.AreNotSame(first, second);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Support")]
    [DataRow("Ultimate")]
    public void AvailabilityFeedback_AgreesWithSharedEligibilityClassification(string kind)
    {
        var player = CreatePlayer(maxResource: 20, currentResource: 10);

        var skills = new[]
        {
            CreateSkill(kind, "Available", cost: 10),
            CreateSkill(kind, "Free Skill", cost: 0, cooldown: 0, elapsed: 0),
            CreateSkill(kind, "Locked", requiredLevel: 6),
            CreateSkill(kind, "Unaffordable", cost: 15),
            CreateSkill(kind, "Exceeds Capacity", cost: 25),
            CreateSkill(kind, "On Cooldown", elapsed: 0),
            CreateSkill(kind, "Multiple Restrictions", cost: 15, elapsed: 0)
        };

        AddSkills(player, skills);

        var available = _helper.GetAvailableSkills(player);
        var unavailable = _helper.GetUnavailableSkills(player);

        foreach (var skill in skills)
        {
            var isUsable = _helper.IsSkillUsable(player, skill);
            var reason = _helper.GetUnavailableSkillReason(player, skill);

            Assert.AreEqual(
                isUsable,
                available.UsableSkills.Any(s => ReferenceEquals(s, skill)),
                skill.Name);

            Assert.AreEqual(
                !isUsable,
                unavailable.Any(s => ReferenceEquals(s, skill)),
                skill.Name);

            Assert.AreEqual(
                isUsable,
                reason == null,
                skill.Name);
        }
    }

    #endregion
}