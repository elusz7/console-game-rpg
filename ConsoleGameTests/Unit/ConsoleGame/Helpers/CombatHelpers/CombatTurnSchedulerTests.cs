using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers;

[TestClass]
public class CombatTurnSchedulerTests
{
    private CombatTurnScheduler _scheduler = null!;

    [TestInitialize]
    public void Setup()
    {
        _scheduler = new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance);
    }

    private static Player CreatePlayer(decimal speed)
        => new()
        {
            Name = "Test player",
            Level = 5,
            CurrentHealth = 100,
            MaxHealth = 100,
            Archetype = new Archetype(20) { Speed = speed }
        };

    private static Monster CreateMonster(string name, decimal speed, int health = 100)
        => new()
        {
            Name = name,
            AggressionLevel = speed,
            CurrentHealth = health,
            MaxHealth = 100
        };

    private static ActiveEffect RegisterSpeedModifier(ITargetable target, SupportEffectType type, decimal power, int duration = 3)
    {
        var skill = new SupportSkill
        {
            Name = "Speed modifier",
            Duration = duration,
            StatAffected = StatType.Speed,
            SupportEffect = type,
            TargetType = TargetType.Self
        };

        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), power, duration, sourceCaster: target, sourceSkill: skill);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    private static ActiveEffect RegisterSnared(ITargetable target, decimal power, int duration = 3)
    {
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Snared), power, duration);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    // A null expected monster identifies the player's turn. Verify captured speed,
    // combatant type and object reference at every position.
    private static void AssertTurns(IEnumerable<CombatTurn> turns, params (Monster? Monster, decimal Speed)[] expected)
    {
        var actual = turns.ToList();
        Assert.AreEqual(expected.Length, actual.Count);

        for (var i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i].Monster == null ? CombatantType.Player : CombatantType.Monster, actual[i].Type, $"Combatant type at index {i}.");
            Assert.AreSame(expected[i].Monster, actual[i].Monster, $"Combatant reference at index {i}.");
            Assert.AreEqual(expected[i].Speed, actual[i].EffectiveSpeed, $"Effective Speed at index {i}.");
        }
    }

    // Input validation and empty rounds

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new CombatTurnScheduler(null!));
    }

    [TestMethod]
    public void ScheduleTurns_NullPlayer_ThrowsArgumentNullExceptionImmediately()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _scheduler.ScheduleTurns(null!, []));

        Assert.AreEqual("player", exception.ParamName);
    }

    [TestMethod]
    public void ScheduleTurns_NullMonsters_ThrowsArgumentNullExceptionImmediately()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _scheduler.ScheduleTurns(CreatePlayer(5M), null!));

        Assert.AreEqual("monsters", exception.ParamName);
    }

    [TestMethod]
    public void ScheduleTurns_EmptyMonsterList_ReturnsNoTurns()
    {
        var turns = _scheduler.ScheduleTurns(CreatePlayer(5M), []);

        AssertTurns(turns);
    }

    [TestMethod]
    public void ScheduleTurns_AllMonstersDefeated_ReturnsNoTurnsIncludingPlayerTurn()
    {
        var zero = CreateMonster("Zero health", 10M, 0);
        var negative = CreateMonster("Negative health", 20M, -5);

        AssertTurns(_scheduler.ScheduleTurns(CreatePlayer(5M), [zero, negative]));
    }

    // Turn ordering and exact decimal speed snapshots

    [TestMethod]
    public void ScheduleTurns_EarlyMageAgainstOrdinaryMonsters_PlayerActsFirstAndCapturesSpeeds()
    {
        var player = CreatePlayer(3M);
        var low = CreateMonster("Low-speed monster", 1M);
        var medium = CreateMonster("Medium-speed monster", 2M);
        var tied = CreateMonster("Tie-speed monster", 3M);

        AssertTurns(_scheduler.ScheduleTurns(player, [low, medium, tied]), (null, 3M), (tied, 3M), (medium, 2M), (low, 1M));
    }

    [TestMethod]
    public void ScheduleTurns_PlayerFasterThanAllMonsters_PlayerActsFirst()
    {
        var player = CreatePlayer(10M);
        var first = CreateMonster("Monster A", 8M);
        var second = CreateMonster("Monster B", 5M);

        AssertTurns(_scheduler.ScheduleTurns(player, [first, second]), (null, 10M), (first, 8M), (second, 5M));
    }

    [TestMethod]
    public void ScheduleTurns_PlayerSlowerThanAllMonsters_PlayerActsLast()
    {
        var player = CreatePlayer(3M);
        var first = CreateMonster("Monster A", 8M);
        var second = CreateMonster("Monster B", 5M);

        AssertTurns(_scheduler.ScheduleTurns(player, [first, second]), (first, 8M), (second, 5M), (null, 3M));
    }

    [TestMethod]
    public void ScheduleTurns_PlayerTiedWithMonster_PlayerActsBeforeMonster()
    {
        var monster = CreateMonster("Monster", 7M);

        AssertTurns(_scheduler.ScheduleTurns(CreatePlayer(7M), [monster]), (null, 7M), (monster, 7M));
    }

    [TestMethod]
    public void ScheduleTurns_MonstersHaveEqualSpeed_OriginalOrderIsPreserved()
    {
        var player = CreatePlayer(1M);
        var first = CreateMonster("Z", 8M);
        var second = CreateMonster("A", 8M);
        var third = CreateMonster("M", 8M);

        AssertTurns(_scheduler.ScheduleTurns(player, [first, second, third]), (first, 8M), (second, 8M), (third, 8M), (null, 1M));
    }

    [TestMethod]
    public void ScheduleTurns_MultipleMonsters_PlayerActsExactlyOnce()
    {
        var player = CreatePlayer(5M);
        var fast = CreateMonster("Fast", 8M);
        var tied = CreateMonster("Tied", 5M);
        var slow = CreateMonster("Slow", 3M);
        var slowest = CreateMonster("Slowest", 1M);

        var turns = _scheduler.ScheduleTurns(player, [fast, tied, slow, slowest]).ToList();

        Assert.AreEqual(1, turns.Count(t => t.Type == CombatantType.Player));
        Assert.AreEqual(4, turns.Count(t => t.Type == CombatantType.Monster));
        AssertTurns(turns, (fast, 8M), (null, 5M), (tied, 5M), (slow, 3M), (slowest, 1M));
    }

    [TestMethod]
    public void ScheduleTurns_FractionalSpeeds_AreNotTruncatedOrRounded()
    {
        var player = CreatePlayer(5.25M);
        var faster = CreateMonster("Faster", 5.26M);
        var slower = CreateMonster("Slower", 5.24M);
        var tied = CreateMonster("Tied", 5.25M);

        AssertTurns(_scheduler.ScheduleTurns(player, [slower, tied, faster]), (faster, 5.26M), (null, 5.25M), (tied, 5.25M), (slower, 5.24M));
    }

    [TestMethod]
    public void ScheduleTurns_MultipleMonstersTiedWithPlayer_PlayerWinsTieAndMonsterOrderRemainsStable()
    {
        var player = CreatePlayer(4.5M);
        var tied1 = CreateMonster("Z", 4.5M);
        var fastest = CreateMonster("Fastest", 7M);
        var tied2 = CreateMonster("A", 4.5M);
        var slow = CreateMonster("Slow", 4M);

        AssertTurns(_scheduler.ScheduleTurns(player, [tied1, fastest, tied2, slow]), (fastest, 7M), (null, 4.5M), (tied1, 4.5M), (tied2, 4.5M), (slow, 4M));
    }

    [TestMethod]
    public void ScheduleTurns_AllEffectiveSpeedsZero_PlayerActsFirstAndMonsterOrderRemainsStable()
    {
        var player = CreatePlayer(0M);
        var negative = CreateMonster("Negative", -3M);
        var zero = CreateMonster("Zero", 0M);

        AssertTurns(_scheduler.ScheduleTurns(player, [negative, zero]), (null, 0M), (negative, 0M), (zero, 0M));
    }

    [TestMethod]
    public void ScheduleTurns_NegativeBasePlayerSpeed_IsClampedToZero()
    {
        var player = CreatePlayer(-2.5M);
        var monster = CreateMonster("Monster", 0.1M);

        AssertTurns(_scheduler.ScheduleTurns(player, [monster]), (monster, 0.1M), (null, 0M));
        Assert.AreEqual(-2.5M, player.Archetype.Speed);
    }

    [TestMethod]
    public void ScheduleTurns_DeadMonsters_AreExcluded()
    {
        var player = CreatePlayer(5M);
        var alive = CreateMonster("Alive", 8M);
        var dead = CreateMonster("Dead", 10M, 0);
        var overkilled = CreateMonster("Overkilled", 20M, -10);

        AssertTurns(_scheduler.ScheduleTurns(player, [dead, alive, overkilled]), (alive, 8M), (null, 5M));
    }

    [TestMethod]
    public void ScheduleTurns_DefeatedMonstersBetweenTiedLivingMonsters_PreservesLivingOrder()
    {
        var player = CreatePlayer(4M);
        var first = CreateMonster("First", 6M, 1);
        var dead = CreateMonster("Dead", 6M, 0);
        var second = CreateMonster("Second", 6M, 1);

        AssertTurns(_scheduler.ScheduleTurns(player, [first, dead, second]), (first, 6M), (second, 6M), (null, 4M));
    }

    [TestMethod]
    public void ScheduleTurns_BossUsesEffectiveSpeedLikeOtherMonsters()
    {
        var player = CreatePlayer(5M);
        var boss = new BossMonster { Name = "Boss", AggressionLevel = 6M, CurrentHealth = 100, MaxHealth = 100 };
        var fast = CreateMonster("Fast", 8M);

        RegisterSnared(boss, 2M);

        AssertTurns(_scheduler.ScheduleTurns(player, [boss, fast]), (fast, 8M), (null, 5M), (boss, 4M));
    }

    // Active modifiers must affect the captured speed rather than raw base speed.

    [TestMethod]
    public void ScheduleTurns_PlayerSpeedBoostBeforeScheduling_ChangesOrder()
    {
        var player = CreatePlayer(5M);
        var monster = CreateMonster("Monster", 8M);
        var effect = RegisterSpeedModifier(player, SupportEffectType.Boost, 4M);

        AssertTurns(_scheduler.ScheduleTurns(player, [monster]), (null, 9M), (monster, 8M));
        Assert.AreEqual(5M, player.Archetype.Speed);
        Assert.AreEqual(3, effect.RemainingDuration);
    }

    [TestMethod]
    public void ScheduleTurns_MonsterSpeedBoostBeforeScheduling_ChangesOrder()
    {
        var player = CreatePlayer(5M);
        var monster = CreateMonster("Monster", 4M);
        var effect = RegisterSpeedModifier(monster, SupportEffectType.Boost, 2.5M);

        AssertTurns(_scheduler.ScheduleTurns(player, [monster]), (monster, 6.5M), (null, 5M));
        Assert.AreEqual(4M, monster.AggressionLevel);
        Assert.AreEqual(3, effect.RemainingDuration);
    }

    [TestMethod]
    public void ScheduleTurns_PlayerSnaredBeforeScheduling_ChangesOrder()
    {
        var player = CreatePlayer(8M);
        var monster = CreateMonster("Monster", 6M);
        var effect = RegisterSnared(player, 2.5M);

        AssertTurns(_scheduler.ScheduleTurns(player, [monster]), (monster, 6M), (null, 5.5M));
        Assert.AreEqual(3, effect.RemainingDuration);
    }

    [TestMethod]
    public void ScheduleTurns_MonsterSnaredBeforeScheduling_ChangesOrder()
    {
        var player = CreatePlayer(5M);
        var monster = CreateMonster("Monster", 8M);
        RegisterSnared(monster, 3.25M);

        AssertTurns(_scheduler.ScheduleTurns(player, [monster]), (null, 5M), (monster, 4.75M));
    }

    [TestMethod]
    public void ScheduleTurns_CombinedBoostReductionAndSnared_CapturesExactModifiedSpeed()
    {
        var player = CreatePlayer(8M);
        var monster = CreateMonster("Monster", 7M);
        var boost = RegisterSpeedModifier(player, SupportEffectType.Boost, 2.25M);
        var reduction = RegisterSpeedModifier(player, SupportEffectType.Reduce, 1.5M);
        var snared = RegisterSnared(player, 1.75M);

        // 8 + 2.25 - 1.5 - 1.75 = 7; player wins the resulting tie.
        AssertTurns(_scheduler.ScheduleTurns(player, [monster]), (null, 7M), (monster, 7M));
        Assert.AreEqual(8M, player.Archetype.Speed);
        Assert.AreEqual(3, boost.RemainingDuration);
        Assert.AreEqual(3, reduction.RemainingDuration);
        Assert.AreEqual(3, snared.RemainingDuration);
    }

    [TestMethod]
    public void ScheduleTurns_ExcessiveSupportModifiers_UsesCappedEffectiveSpeeds()
    {
        var player = CreatePlayer(5M);
        var monster = CreateMonster("Monster", 10M);
        RegisterSpeedModifier(player, SupportEffectType.Boost, 100M);
        RegisterSpeedModifier(monster, SupportEffectType.Reduce, 100M);

        // Boost capped at 100% of base Speed; reduction at 60%.
        AssertTurns(_scheduler.ScheduleTurns(player, [monster]), (null, 10M), (monster, 4M));
    }

    [TestMethod]
    public void ScheduleTurns_SnaredExceedsBaseSpeed_ClampsEffectiveSpeedAtZero()
    {
        var player = CreatePlayer(5M);
        var monster = CreateMonster("Monster", 4M);
        RegisterSnared(player, 10M);

        AssertTurns(_scheduler.ScheduleTurns(player, [monster]), (monster, 4M), (null, 0M));
    }

    // Round snapshots must be created before enumeration and stay immutable
    // with respect to later combatant changes.

    [TestMethod]
    public void ScheduleTurns_PlayerSpeedChangesDuringRound_UsesCapturedSpeed()
    {
        var player = CreatePlayer(5M);
        var first = CreateMonster("Monster A", 10M);
        var second = CreateMonster("Monster B", 7M);
        var monsters = new List<Monster> { first, second };
        var turns = _scheduler.ScheduleTurns(player, monsters);

        RegisterSpeedModifier(player, SupportEffectType.Boost, 4M);
        Assert.AreEqual(9M, player.GetStat(StatType.Speed));

        AssertTurns(turns, (first, 10M), (second, 7M), (null, 5M));
        AssertTurns(_scheduler.ScheduleTurns(player, monsters), (first, 10M), (null, 9M), (second, 7M));
    }

    [TestMethod]
    public void ScheduleTurns_MonsterSpeedChangesDuringRound_UsesCapturedSpeed()
    {
        var player = CreatePlayer(5M);
        var first = CreateMonster("Monster A", 10M);
        var second = CreateMonster("Monster B", 7M);
        var monsters = new List<Monster> { first, second };
        var turns = _scheduler.ScheduleTurns(player, monsters);

        RegisterSpeedModifier(second, SupportEffectType.Boost, 4M);
        Assert.AreEqual(11M, second.GetStat(StatType.Speed));

        AssertTurns(turns, (first, 10M), (second, 7M), (null, 5M));
        AssertTurns(_scheduler.ScheduleTurns(player, monsters), (second, 11M), (first, 10M), (null, 5M));
    }

    [TestMethod]
    public void ScheduleTurns_MultipleSpeedChangesDuringRound_PreservesOriginalOrder()
    {
        var player = CreatePlayer(5M);
        var first = CreateMonster("Monster A", 10M);
        var second = CreateMonster("Monster B", 7M);
        var third = CreateMonster("Monster C", 3M);
        var monsters = new List<Monster> { first, second, third };
        var turns = _scheduler.ScheduleTurns(player, monsters);

        RegisterSpeedModifier(player, SupportEffectType.Boost, 4M);
        RegisterSpeedModifier(second, SupportEffectType.Boost, 4M);

        AssertTurns(turns, (first, 10M), (second, 7M), (null, 5M), (third, 3M));
        AssertTurns(_scheduler.ScheduleTurns(player, monsters), (second, 11M), (first, 10M), (null, 9M), (third, 3M));
    }

    [TestMethod]
    public void ScheduleTurns_BaseSpeedsChangeBeforeEnumeration_OriginalSnapshotIsUnchanged()
    {
        var player = CreatePlayer(5M);
        var monster = CreateMonster("Monster", 8M);
        var turns = _scheduler.ScheduleTurns(player, [monster]);

        player.Archetype.Speed = 20M;
        monster.AggressionLevel = 1M;

        AssertTurns(turns, (monster, 8M), (null, 5M));
        AssertTurns(_scheduler.ScheduleTurns(player, [monster]), (null, 20M), (monster, 1M));
    }

    [TestMethod]
    public void ScheduleTurns_SpeedEffectRemovedAfterScheduling_OnlyNextRoundUsesUnmodifiedSpeed()
    {
        var player = CreatePlayer(5M);
        var monster = CreateMonster("Monster", 7M);
        RegisterSpeedModifier(player, SupportEffectType.Boost, 4M);
        var turns = _scheduler.ScheduleTurns(player, [monster]);

        player.ActiveEffectManager.ClearAll();

        AssertTurns(turns, (null, 9M), (monster, 7M));
        AssertTurns(_scheduler.ScheduleTurns(player, [monster]), (monster, 7M), (null, 5M));
    }

    [TestMethod]
    public void ScheduleTurns_MonsterDefeatedAfterScheduling_RemainsInSnapshotButNotNextRound()
    {
        var player = CreatePlayer(5M);
        var first = CreateMonster("First", 8M);
        var second = CreateMonster("Second", 3M);
        var monsters = new List<Monster> { first, second };
        var turns = _scheduler.ScheduleTurns(player, monsters);

        first.CurrentHealth = 0;

        // Execution-time death checks belong to the round coordinator.
        AssertTurns(turns, (first, 8M), (null, 5M), (second, 3M));
        AssertTurns(_scheduler.ScheduleTurns(player, monsters), (null, 5M), (second, 3M));
    }

    [TestMethod]
    public void ScheduleTurns_MonsterListChangesAfterScheduling_OnlyNextRoundUsesUpdatedMembership()
    {
        var player = CreatePlayer(5M);
        var first = CreateMonster("First", 8M);
        var second = CreateMonster("Second", 3M);
        var added = CreateMonster("Added", 10M);
        var monsters = new List<Monster> { first, second };
        var turns = _scheduler.ScheduleTurns(player, monsters);

        monsters.Remove(first);
        monsters.Add(added);

        AssertTurns(turns, (first, 8M), (null, 5M), (second, 3M));
        AssertTurns(_scheduler.ScheduleTurns(player, monsters), (added, 10M), (null, 5M), (second, 3M));
    }

    [TestMethod]
    public void ScheduleTurns_RepeatedEnumeration_DoesNotRecalculateMonsterSpeed()
    {
        var monster = new Mock<Monster>();
        monster.Object.Name = "Monster";
        monster.Object.CurrentHealth = 100;
        monster.Setup(m => m.GetStat(StatType.Speed)).Returns(6.25M);

        var turns = _scheduler.ScheduleTurns(CreatePlayer(5M), [monster.Object]);

        monster.Verify(m => m.GetStat(StatType.Speed), Times.Once);
        AssertTurns(turns, (monster.Object, 6.25M), (null, 5M));
        AssertTurns(turns, (monster.Object, 6.25M), (null, 5M));
        monster.Verify(m => m.GetStat(StatType.Speed), Times.Once);
    }

    [TestMethod]
    public void ScheduleTurns_DefeatedMonster_DoesNotEvaluateItsSpeed()
    {
        var dead = new Mock<Monster>();
        dead.Object.Name = "Dead";
        dead.Object.CurrentHealth = 0;
        var alive = CreateMonster("Alive", 4M);

        AssertTurns(_scheduler.ScheduleTurns(CreatePlayer(5M), [dead.Object, alive]), (null, 5M), (alive, 4M));

        dead.Verify(m => m.GetStat(StatType.Speed), Times.Never);
    }

    [TestMethod]
    public void ScheduleTurns_DoesNotReorderSourceListOrMutateCombatantState()
    {
        var player = CreatePlayer(5M);
        var slow = CreateMonster("Slow", 1M);
        var fast = CreateMonster("Fast", 9M);
        var dead = CreateMonster("Dead", 10M, 0);
        var monsters = new List<Monster> { slow, dead, fast };
        var effect = RegisterSpeedModifier(player, SupportEffectType.Boost, 1M);

        AssertTurns(_scheduler.ScheduleTurns(player, monsters), (fast, 9M), (null, 6M), (slow, 1M));

        CollectionAssert.AreEqual(new[] { slow, dead, fast }, monsters);
        Assert.AreEqual(5M, player.Archetype.Speed);
        Assert.AreEqual(1M, slow.AggressionLevel);
        Assert.AreEqual(9M, fast.AggressionLevel);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(100, slow.CurrentHealth);
        Assert.AreEqual(100, fast.CurrentHealth);
        Assert.AreEqual(0, dead.CurrentHealth);
        Assert.AreEqual(20, player.Archetype.CurrentResource);
        Assert.AreEqual(3, effect.RemainingDuration);
        Assert.AreEqual(0, player.ActionItems.Count);
        Assert.AreEqual(0, slow.ActionItems.Count);
        Assert.AreEqual(0, fast.ActionItems.Count);
    }
}