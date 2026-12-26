using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers;

[TestClass]
public class CombatRoundCoordinatorTests
{
    private CombatRoundCoordinator _coordinator = null!;

    [TestInitialize]
    public void Setup()
    {
        _coordinator = new CombatRoundCoordinator(new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance), NullLogger<CombatRoundCoordinator>.Instance, NullLogger<DamageResolver>.Instance);
    }

    private static IRandomProvider CreateRandom()
    {
        var random = new Mock<IRandomProvider>(MockBehavior.Strict);
        random.Setup(r => r.NextDouble()).Returns(0.9);
        return random.Object;
    }

    // Creates a player with predictable Speed and resource values.
    private static Player CreatePlayer(
        decimal speed = 10M,
        int currentResource = 5,
        int maxResource = 10,
        int recoveryRate = 2)
    {
        var player = new Player(CreateRandom())
        {
            Name = "Test player",
            Level = 5,
            DodgeChance = 0M,
            MaxHealth = 100,
            CurrentHealth = 100,
            Archetype = new Archetype(maxResource, recoveryRate)
            {
                Speed = speed,
            }
        };
        player.Archetype.UseResource(maxResource - currentResource);

        return player;
    }

    // Creates a monster with predictable Speed and health.
    private static Monster CreateMonster(string name, decimal speed, int health = 100)
    {
        var skillSelector = new Mock<IMonsterSkillSelector>().Object;

        return new Monster(CreateRandom())
        {
            Name = name,
            Level = 5,
            MaxHealth = 100,
            DodgeChance = 0M,
            AggressionLevel = speed,
            CurrentHealth = health,
            AttackPower = 1,
            DamageType = DamageType.Martial,
            Strategy = Monster.GetStrategyFor(
                MonsterBehaviorType.Default,
                skillSelector)
        };
    }
    
    private static SupportSkill CreateSelfSupportSkill()
    {
        return new SupportSkill
        {
            Name = "Speed Boost",
            Duration = 3,
            Cooldown = 5,
            Power = 80,
            StatAffected = StatType.Speed,
            SupportEffect = SupportEffectType.Boost,
            TargetType = TargetType.Self,
            ElapsedTime = 5
        };
    }

    // Executes a round with callbacks that prevent actual combat attacks.
    private void ExecuteRoundWithoutAttacks(Player player, List<Monster> monsters)
    {
        _coordinator.ExecuteRound(
            player,
            monsters,
            playerTurn: () => { },
            beforeMonsterTurn: monster => monster.CurrentHealth = 0,
            displayActions: () => { });
    }

    // The player's turn callback executes exactly once per round.
    [TestMethod]
    public void ExecuteRound_PlayerTurn_PlayerCallbackExecutesOnce()
    {
        var player = CreatePlayer();
        var monster = CreateMonster("Monster A", 5);
        int playerTurnCount = 0;

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () => playerTurnCount++,
            beforeMonsterTurn: m => m.CurrentHealth = 0,
            displayActions: () => { });

        Assert.AreEqual(1, playerTurnCount);
    }

    // Every scheduled monster gets its pre-turn callback.
    [TestMethod]
    public void ExecuteRound_MultipleMonsters_ProcessesEachMonsterTurn()
    {
        var player = CreatePlayer(speed: 1);
        var monsters = new List<Monster>
        {
            CreateMonster("Monster A", 8),
            CreateMonster("Monster B", 5),
            CreateMonster("Monster C", 3)
        };

        var processedMonsters = new List<Monster>();

        _coordinator.ExecuteRound(
            player,
            monsters,
            playerTurn: () => { },
            beforeMonsterTurn: monster =>
            {
                processedMonsters.Add(monster);
                monster.CurrentHealth = 0;
            },
            displayActions: () => { });

        CollectionAssert.AreEqual(monsters, processedMonsters);
    }

    // A monster defeated before its scheduled attack does not attack.
    [TestMethod]
    public void ExecuteRound_MonsterDefeatedBeforeTurn_SkipsItsAttack()
    {
        var player = CreatePlayer(speed: 5);
        var fasterMonster = CreateMonster("Faster Monster", 10);
        var slowerMonster = CreateMonster("Slower Monster", 3);

        var processedMonsters = new List<Monster>();

        _coordinator.ExecuteRound(
            player,
            [fasterMonster, slowerMonster],
            playerTurn: () => slowerMonster.CurrentHealth = 0,
            beforeMonsterTurn: monster =>
            {
                processedMonsters.Add(monster);
                monster.CurrentHealth = 0;
            },
            displayActions: () => { });

        // The slower monster is defeated before its turn, so its callback is skipped.
        CollectionAssert.AreEqual(
            new[] { fasterMonster },
            processedMonsters);
    }

    // Player and monster skill cooldowns each advance once per round.
    [TestMethod]
    public void ExecuteRound_SkillsExist_AdvancesCooldownsOnce()
    {
        var player = CreatePlayer();
        var monster = CreateMonster("Monster A", 5);

        var playerSkill = new MartialSkill
        {
            Name = "Player Skill",
            Cooldown = 5,
            ElapsedTime = 1
        };

        var monsterSkill = new MagicSkill
        {
            Name = "Monster Skill",
            Cooldown = 5,
            ElapsedTime = 2
        };

        player.Archetype.Skills.Add(playerSkill);
        monster.Skills.Add(monsterSkill);

        _coordinator.ExecuteRound(player, [monster], () => { }, _ => { }, () => { });

        Assert.AreEqual(2, playerSkill.ElapsedTime);
        Assert.AreEqual(3, monsterSkill.ElapsedTime);
    }

    // Player resource recovery occurs exactly once at the end of the round.
    [TestMethod]
    public void ExecuteRound_PlayerTurnCompletes_RecoversResourceOnce()
    {
        var player = CreatePlayer(
            currentResource: 3,
            maxResource: 10,
            recoveryRate: 2);

        var monster = CreateMonster("Monster A", 5);

        ExecuteRoundWithoutAttacks(player, [monster]);

        Assert.AreEqual(5, player.Archetype.CurrentResource);
    }

    // Resource recovery never exceeds the player's maximum resource.
    [TestMethod]
    public void ExecuteRound_PlayerResourceNearMaximum_DoesNotExceedMaximum()
    {
        var player = CreatePlayer(
            currentResource: 9,
            maxResource: 10,
            recoveryRate: 5);

        var monster = CreateMonster("Monster A", 5);

        ExecuteRoundWithoutAttacks(player, [monster]);

        Assert.AreEqual(10, player.Archetype.CurrentResource);
    }

    // The display callback executes after player and monster actions and at round end.
    [TestMethod]
    public void ExecuteRound_TurnsExecute_DisplayCallbackRunsAtExpectedPoints()
    {
        var player = CreatePlayer();
        var monster = CreateMonster("Monster A", 5);
        int displayCount = 0;

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () => { },
            beforeMonsterTurn: m => m.CurrentHealth = 0,
            displayActions: () => displayCount++);

        // After the player turn, monster defeat cleanup, and round completion.
        Assert.AreEqual(3, displayCount);
    }

    // Monsters already defeated before scheduling are excluded; cleanup is handled by the death path.
    [TestMethod]
    public void ExecuteRound_AlreadyDefeatedMonster_ExcludedWithoutAdvancingEffects()
    {
        var player = CreatePlayer();
        var defeatedMonster = CreateMonster("Defeated Monster", 8);
        var livingMonster = CreateMonster("Living Monster", 5);

        var supportSkill = new SupportSkill
        {
            Name = "Speed Boost",
            Duration = 3,
            Cooldown = 5,
            Power = 50,
            StatAffected = StatType.Speed,
            SupportEffect = SupportEffectType.Boost,
            TargetType = TargetType.Self,
            ElapsedTime = 5
        };

        defeatedMonster.Skills.Add(supportSkill);

        // Apply the effect while the monster is alive.
        supportSkill.Activate(defeatedMonster);

        // Verify the effect was registered and applied.
        Assert.AreEqual(1, defeatedMonster.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(12M, defeatedMonster.GetStat(StatType.Speed));

        // Defeat the monster before the round executes.
        defeatedMonster.CurrentHealth = 0;

        _coordinator.ExecuteRound(
            player,
            [defeatedMonster, livingMonster],
            playerTurn: () => { },
            beforeMonsterTurn: monster => monster.CurrentHealth = 0,
            displayActions: () => { });

        // The previously defeated monster was not processed for round-based effects.
        Assert.AreEqual(1, defeatedMonster.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(3, defeatedMonster.ActiveEffectManager.ActiveEffects.Single().RemainingDuration);
        Assert.AreEqual(0, livingMonster.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(5M, livingMonster.GetStat(StatType.Speed));
    }
    
    [TestMethod]
    public void ExecuteRound_PlayerSupportEffect_DecrementsAtEndOfRound()
    {
        var player = CreatePlayer(speed: 10);
        var monster = CreateMonster("Monster A", 5);

        var skill = CreateSelfSupportSkill();
        skill.Activate(player);

        var effect = player.ActiveEffectManager.ActiveEffects.Single();

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () =>
            {
                // The effect hasn't expired or decremented before the turn completes.
                Assert.AreEqual(3, effect.RemainingDuration);
            },
            beforeMonsterTurn: m =>
            {
                Assert.AreEqual(3, effect.RemainingDuration);
                m.CurrentHealth = 0;
            },
            displayActions: () => { });

        Assert.AreEqual(2, effect.RemainingDuration);
    }
    
    [TestMethod]
    public void ExecuteRound_MonsterSupportEffect_DecrementsAtEndOfRound()
    {
        var player = CreatePlayer(speed: 1);
        player.MaxHealth = 1000;
        player.CurrentHealth = 1000;
        var monster = CreateMonster("Monster A", 10);

        var skill = CreateSelfSupportSkill();
        skill.Activate(monster);

        var effect = monster.ActiveEffectManager.ActiveEffects.Single();

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () => Assert.AreEqual(3, effect.RemainingDuration),
            beforeMonsterTurn: _ =>
            {
                // The effect hasn't decremented before the monster acts.
                Assert.AreEqual(3, effect.RemainingDuration);
            },
            displayActions: () => { });

        Assert.AreEqual(2, effect.RemainingDuration);
    }
    
    [TestMethod]
    public void ExecuteRound_MultipleCombatants_SupportEffectsDecrementOnlyAtRoundEnd()
    {
        var player = CreatePlayer(speed: 10);
        var monster = CreateMonster("Monster A", 5);

        var playerSkill = CreateSelfSupportSkill();
        var monsterSkill = CreateSelfSupportSkill();

        playerSkill.Activate(player);
        monsterSkill.Activate(monster);

        var playerEffect = player.ActiveEffectManager.ActiveEffects.Single();
        var monsterEffect = monster.ActiveEffectManager.ActiveEffects.Single();

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () =>
            {
                Assert.AreEqual(3, playerEffect.RemainingDuration);
                Assert.AreEqual(3, monsterEffect.RemainingDuration);
            },
            beforeMonsterTurn: m =>
            {
                Assert.AreEqual(3, playerEffect.RemainingDuration);
                Assert.AreEqual(3, monsterEffect.RemainingDuration);
            },
            displayActions: () => { });

        Assert.AreEqual(2, playerEffect.RemainingDuration);
        Assert.AreEqual(2, monsterEffect.RemainingDuration);
    }
    
    [TestMethod]
    public void ExecuteRound_MonsterKilledBeforeAction_ClearsEffectsWithoutDecrementingThem()
    {
        var player = CreatePlayer(speed: 1);
        var monster = CreateMonster("Monster A", 10);

        var skill = CreateSelfSupportSkill();
        skill.Activate(monster);

        var effect = monster.ActiveEffectManager.ActiveEffects.Single();

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () => { },
            beforeMonsterTurn: m => m.CurrentHealth = 0,
            displayActions: () => { });

        Assert.AreEqual(3, effect.RemainingDuration);
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
    }
    
    // ---- DOT Ticks
    private static ActiveEffect CreateDoT(
        ElementType element,
        decimal power,
        int duration)
    {
        return new ActiveEffect(
            ActiveEffectType.ElementalDamageOverTime,
            new ElementalDamageOverTimeEffectKey(element),
            power,
            duration);
    }
    
    [TestMethod]
    public void ExecuteRound_PlayerTurnCallback_ProcessesDoTBeforePlayerAction()
    {
        var player = CreatePlayer(speed: 10);
        var monster = CreateMonster("Monster A", 5);

        player.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

        var actionExecuted = false;

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () =>
            {
                var result = player.ActiveEffectManager.ProcessDoTTicks(player);

                Assert.AreEqual(90, player.CurrentHealth);
                Assert.AreEqual(2, player.ActiveEffectManager.ActiveEffects.Single().RemainingDuration);

                actionExecuted = !result.EffectResults.Any(r => r.TargetDied);
            },
            beforeMonsterTurn: m => m.CurrentHealth = 0,
            displayActions: () => { });

        Assert.IsTrue(actionExecuted);
    }

    [TestMethod]
    public void ExecuteRound_PlayerTurnCallback_LethalDoT_SkipsPlayerActionAndStopsRound()
    {
        var player = CreatePlayer(speed: 10);
        player.CurrentHealth = 5;

        var monster = CreateMonster("Monster A", 5);
        int playerActionCount = 0;
        int monsterTurnCount = 0;

        player.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () =>
            {
                var result = player.ActiveEffectManager.ProcessDoTTicks(player);

                if (result.EffectResults.Any(r => r.TargetDied))
                    return;

                playerActionCount++;
            },
            beforeMonsterTurn: _ => monsterTurnCount++,
            displayActions: () => { });

        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(0, playerActionCount);
        Assert.AreEqual(0, monsterTurnCount);
    }
    
    [TestMethod]
    public void ExecuteRound_MonsterDoT_ProcessesAtBeginningOfMonsterTurn()
    {
        var player = CreatePlayer(speed: 1);
        player.MaxHealth = 1000;
        player.CurrentHealth = 1000;

        var monster = CreateMonster("Monster A", 10);

        var effect = CreateDoT(ElementType.Fire, 10, 3);
        monster.ActiveEffectManager.Register(effect);

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () => { },
            beforeMonsterTurn: m =>
            {
                // The DoT has already ticked before this callback.
                Assert.AreEqual(90, m.CurrentHealth);
                Assert.AreEqual(2, effect.RemainingDuration);
            },
            displayActions: () => { });

        Assert.AreEqual(90, monster.CurrentHealth);
        Assert.AreEqual(2, effect.RemainingDuration);
    }

    [TestMethod]
    public void ExecuteRound_MonsterDoT_KillsMonster_SkipsMonsterTurnButContinuesRound()
    {
        var player = CreatePlayer(speed: 1);
        var monster = CreateMonster("Monster A", 10, health: 5);

        monster.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

        int playerTurnCount = 0;
        int monsterTurnCount = 0;
        var startedTurns = 0;
        var executingActions = 0;
        var preventedTurns = 0;
        _coordinator.MonsterTurnStarted += _ => startedTurns++;
        _coordinator.MonsterActionExecuting += _ => executingActions++;
        _coordinator.MonsterTurnPreventedByDefeat += _ => preventedTurns++;

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () => playerTurnCount++,
            beforeMonsterTurn: _ => monsterTurnCount++,
            displayActions: () => { });

        Assert.IsTrue(monster.CurrentHealth <= 0);

        // The round continues to the player's scheduled turn.
        Assert.AreEqual(1, playerTurnCount);

        // A monster killed by its DoT never reaches its pre-action callback.
        Assert.AreEqual(0, monsterTurnCount);
        Assert.AreEqual(1, startedTurns);
        Assert.AreEqual(0, executingActions);
        Assert.AreEqual(1, preventedTurns);
    }

    [TestMethod]
    public void ExecuteRound_MonsterKilledBeforeTurn_DoesNotProcessDoT()
    {
        var player = CreatePlayer(speed: 10);
        var monster = CreateMonster("Monster A", 5);

        var effect = CreateDoT(ElementType.Fire, 10, 3);
        monster.ActiveEffectManager.Register(effect);

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () => monster.CurrentHealth = 0,
            beforeMonsterTurn: _ => Assert.Fail("A defeated monster should not take a turn."),
            displayActions: () => { });

        Assert.AreEqual(0, monster.CurrentHealth);
        Assert.AreEqual(3, effect.RemainingDuration);
        Assert.AreEqual(1, monster.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void ExecuteRound_PlayerDefeatsScheduledMonster_ReportsSnapshotAndSkippedTurn()
    {
        var player = CreatePlayer(speed: 10);
        var monster = CreateMonster("Monster A", 5);
        IReadOnlyList<CombatTurn>? scheduled = null;
        var startedTurns = 0;
        var executingActions = 0;
        var skippedTurns = 0;
        _coordinator.RoundScheduled += turns => scheduled = turns;
        _coordinator.MonsterTurnStarted += _ => startedTurns++;
        _coordinator.MonsterActionExecuting += _ => executingActions++;
        _coordinator.MonsterTurnSkipped += _ => skippedTurns++;

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () => monster.CurrentHealth = 0,
            beforeMonsterTurn: _ => Assert.Fail("A defeated scheduled monster should not execute its action."),
            displayActions: () => { });

        Assert.IsNotNull(scheduled);
        Assert.AreEqual(CombatantType.Player, scheduled[0].Type);
        Assert.AreEqual(player.GetStat(StatType.Speed), scheduled[0].EffectiveSpeed);
        Assert.AreEqual(monster.GetStat(StatType.Speed), scheduled[1].EffectiveSpeed);
        Assert.AreEqual(0, startedTurns);
        Assert.AreEqual(0, executingActions);
        Assert.AreEqual(1, skippedTurns);
    }
    
    private static BossMonster CreateBoss(decimal speed = 10M)
    {
        return new BossMonster(new Mock<IMonsterSkillSelector>().Object, CreateRandom())
        {
            Name = "Boss",
            Level = 1,
            ThreatLevel = ThreatLevel.Boss,
            AttackElement = ElementType.Fire,
            ElementalPower = 2,
            AttackPower = 10,
            DefensePower = 0,
            Resistance = 0,
            AggressionLevel = speed,
            MaxHealth = 300,
            CurrentHealth = 300,
            DamageType = DamageType.Martial,
            Skills = []
        };
    }
    
    [TestMethod]
    public void ExecuteRound_BossDoT_TriggersPhaseTransitionAndBossGetsTurn()
    {
        var player = CreatePlayer(speed: 1);
        player.MaxHealth = 1000;
        player.CurrentHealth = 1000;

        var boss = CreateBoss();
        boss.CurrentHealth = 10;

        boss.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

        int bossTurnCount = 0;
        ActiveEffectDoTDamageResults? received = null;

        _coordinator.ExecuteRound(
            player,
            [boss],
            playerTurn: () => { },
            beforeMonsterTurn: _ => bossTurnCount++,
            displayActions: () => { },
            onMonsterDoT: (monster, results) =>
            {
                Assert.AreSame(boss, monster);
                received = results;
            });

        Assert.IsTrue(boss.CurrentHealth > 0);
        Assert.AreEqual(210, boss.MaxHealth);
        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(1, bossTurnCount);
        Assert.IsNotNull(received);
        Assert.IsFalse(received.TargetDied);
        Assert.IsTrue(received.EffectResults.Single().BossPhaseTransitioned);
        Assert.AreEqual<int?>(1, received.EffectResults.Single().BossPhaseBefore);
        Assert.AreEqual<int?>(2, received.EffectResults.Single().BossPhaseAfter);
    }

    [TestMethod]
    public void ExecuteRound_BossFinalPhaseDoT_KillsBossAndSkipsBossTurn()
    {
        var player = CreatePlayer(speed: 1);
        var boss = CreateBoss();

        // Advance the boss through phases two and three.
        boss.ApplyElementalDamage(100000, ElementType.Fire);
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        Assert.AreEqual(150, boss.MaxHealth);
        Assert.AreEqual(150, boss.CurrentHealth);

        boss.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 200, 3));

        int bossTurnCount = 0;
        int playerTurnCount = 0;

        _coordinator.ExecuteRound(
            player,
            [boss],
            playerTurn: () => playerTurnCount++,
            beforeMonsterTurn: _ => bossTurnCount++,
            displayActions: () => { });

        Assert.IsTrue(boss.CurrentHealth <= 0);
        Assert.AreEqual(0, bossTurnCount);
        Assert.AreEqual(1, playerTurnCount);
    }
    
    
    [TestMethod]
    public void ExecuteRound_PlayerSpeedChangesDuringRound_PreservesOriginalTurnOrder()
    {
        var player = CreatePlayer(speed: 5);
        var monsterA = CreateMonster("Monster A", 10);
        var monsterB = CreateMonster("Monster B", 7);

        var monsters = new List<Monster> { monsterA, monsterB };
        var turnOrder = new List<string>();

        _coordinator.ExecuteRound(
            player,
            monsters,
            playerTurn: () => turnOrder.Add("Player"),
            beforeMonsterTurn: monster =>
            {
                turnOrder.Add(monster.Name);

                if (monster == monsterA)
                {
                    var skill = CreateSelfSupportSkill();
                    skill.Activate(player);

                    Assert.AreEqual(9M, player.GetStat(StatType.Speed));
                }

                monster.CurrentHealth = 0;
            },
            displayActions: () => { });

        CollectionAssert.AreEqual(
            new[] { "Monster A", "Monster B", "Player" },
            turnOrder);
    }

    [TestMethod]
    public void ExecuteRound_MonsterSpeedChangesDuringRound_PreservesOriginalTurnOrder()
    {
        var player = CreatePlayer(speed: 5);
        var monsterA = CreateMonster("Monster A", 10);
        var monsterB = CreateMonster("Monster B", 7);

        var monsters = new List<Monster> { monsterA, monsterB };
        var turnOrder = new List<string>();

        _coordinator.ExecuteRound(
            player,
            monsters,
            playerTurn: () => turnOrder.Add("Player"),
            beforeMonsterTurn: monster =>
            {
                turnOrder.Add(monster.Name);

                if (monster == monsterA)
                {
                    var skill = CreateSelfSupportSkill();
                    skill.Activate(monsterB);

                    Assert.AreEqual(12.6M, monsterB.GetStat(StatType.Speed));
                }

                monster.CurrentHealth = 0;
            },
            displayActions: () => { });

        CollectionAssert.AreEqual(
            new[] { "Monster A", "Monster B", "Player" },
            turnOrder);
    }

    [TestMethod]
    public void ExecuteRound_SpeedEffectExpiresAtRoundEnd_AffectsNextRoundOnly()
    {
        var player = CreatePlayer(speed: 5);
        var monster = CreateMonster("Monster A", 7);

        var skill = CreateSelfSupportSkill();
        skill.Duration = 1;
        skill.Activate(player);

        var firstRoundOrder = new List<string>();

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () =>
            {
                firstRoundOrder.Add("Player");
            },
            beforeMonsterTurn: m =>
            {
                firstRoundOrder.Add(m.Name);
                m.CurrentHealth = 0;
            },
            displayActions: () => { });

        // Player started with Speed 9 and therefore acted before the monster.
        CollectionAssert.AreEqual(
            new[] { "Player", "Monster A" },
            firstRoundOrder);

        // The Speed effect expired at the end of the completed round.
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(5M, player.GetStat(StatType.Speed));

        // Restore the monster for the next round.
        monster.CurrentHealth = 100;

        var secondRoundOrder = new List<string>();

        _coordinator.ExecuteRound(
            player,
            [monster],
            playerTurn: () => secondRoundOrder.Add("Player"),
            beforeMonsterTurn: m =>
            {
                secondRoundOrder.Add(m.Name);
                m.CurrentHealth = 0;
            },
            displayActions: () => { });

        // The next round captures the player's base Speed of 5.
        CollectionAssert.AreEqual(
            new[] { "Monster A", "Player" },
            secondRoundOrder);
    }

    private static ActiveEffect RegisterStatus(ITargetable target, ElementalStatusEffectType status, decimal power, int duration = 3, ITargetable? source = null)
    {
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(status), power, duration, sourceCaster: source);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    private static ActiveEffect RegisterSupport(ITargetable target, ITargetable source, decimal power = 1M, int duration = 3)
    {
        var skill = CreateSelfSupportSkill();
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), power, duration, sourceCaster: source, sourceSkill: skill);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    [TestMethod]
    public void ExecuteRound_NewPlayerSupportEffect_RetainsFullDurationUntilNextRound()
    {
        var player = CreatePlayer();
        var monster = CreateMonster("Monster", 5);
        var skill = CreateSelfSupportSkill();
        ActiveEffect? effect = null;

        _coordinator.ExecuteRound(player, [monster], () =>
        {
            skill.Activate(player);
            effect = player.ActiveEffectManager.ActiveEffects.Single();
            Assert.AreEqual(3, effect.RemainingDuration);
        }, _ => Assert.AreEqual(3, effect!.RemainingDuration), () => { });

        Assert.IsNotNull(effect);
        Assert.AreEqual(3, effect.RemainingDuration);

        _coordinator.ExecuteRound(player, [monster], () => { }, _ => { }, () => { });

        Assert.AreEqual(2, effect.RemainingDuration);
    }

    [TestMethod]
    public void ExecuteRound_NewMonsterSupportEffect_RetainsFullDurationUntilNextRound()
    {
        var player = CreatePlayer();
        var monster = CreateMonster("Monster", 5);
        var existing = RegisterSupport(monster, monster);
        ActiveEffect? added = null;

        _coordinator.ExecuteRound(player, [monster], () => { }, m =>
        {
            added = RegisterSupport(m, m);
        }, () => { });

        Assert.AreEqual(2, existing.RemainingDuration);
        Assert.IsNotNull(added);
        Assert.AreEqual(3, added.RemainingDuration);

        _coordinator.ExecuteRound(player, [monster], () => { }, _ => { }, () => { });

        Assert.AreEqual(1, existing.RemainingDuration);
        Assert.AreEqual(2, added.RemainingDuration);
    }

    [TestMethod]
    public void ExecuteRound_ReplacementEffectWithNewIdentity_DoesNotAdvanceNewDuration()
    {
        var player = CreatePlayer();
        var monster = CreateMonster("Monster", 5);
        var previous = RegisterSupport(player, player);
        ActiveEffect? replacement = null;

        _coordinator.ExecuteRound(player, [monster], () =>
        {
            player.ActiveEffectManager.RemoveById(previous.EffectId);
            replacement = RegisterSupport(player, player);
        }, _ => { }, () => { });

        Assert.IsNotNull(replacement);
        Assert.AreNotEqual(previous.EffectId, replacement.EffectId);
        Assert.AreEqual(3, replacement.RemainingDuration);
        Assert.AreEqual(3, previous.RemainingDuration);
        Assert.AreSame(replacement, player.ActiveEffectManager.ActiveEffects.Single());
    }

    [TestMethod]
    public void ExecuteRound_ElementalStatusesAdvanceAfterTheirOwnersTurn_SupportEffectsWaitUntilRoundEnd()
    {
        var player = CreatePlayer(speed: 10);
        var monster = CreateMonster("Monster", 5);
        var playerStatus = RegisterStatus(player, ElementalStatusEffectType.Snared, 1M);
        var monsterStatus = RegisterStatus(monster, ElementalStatusEffectType.Snared, 1M);
        var playerSupport = RegisterSupport(player, player);
        var monsterSupport = RegisterSupport(monster, monster);

        _coordinator.ExecuteRound(player, [monster], () =>
        {
            Assert.AreEqual(3, playerStatus.RemainingDuration);
            Assert.AreEqual(3, playerSupport.RemainingDuration);
        }, _ =>
        {
            Assert.AreEqual(2, playerStatus.RemainingDuration);
            Assert.AreEqual(3, monsterStatus.RemainingDuration);
            Assert.AreEqual(3, playerSupport.RemainingDuration);
            Assert.AreEqual(3, monsterSupport.RemainingDuration);
        }, () => { });

        Assert.AreEqual(2, playerStatus.RemainingDuration);
        Assert.AreEqual(2, monsterStatus.RemainingDuration);
        Assert.AreEqual(2, playerSupport.RemainingDuration);
        Assert.AreEqual(2, monsterSupport.RemainingDuration);
    }

    [TestMethod]
    public void ExecuteRound_MonsterKilledBeforeAction_RemovesItsSupportEffectsFromSurvivorsOnly()
    {
        var player = CreatePlayer(speed: 1);
        var defeated = CreateMonster("Defeated", 10);
        var survivor = CreateMonster("Survivor", 5);
        var ownSupport = RegisterSupport(defeated, defeated);
        var playerDebuff = RegisterSupport(player, defeated);
        var allyBuff = RegisterSupport(survivor, defeated);
        var independent = RegisterSupport(survivor, survivor);
        var status = RegisterStatus(survivor, ElementalStatusEffectType.Snared, 1M, source: defeated);
        var prevented = new List<Monster>();
        _coordinator.MonsterTurnPreventedByDefeat += prevented.Add;

        _coordinator.ExecuteRound(player, [defeated, survivor], () => { }, m =>
        {
            if (ReferenceEquals(defeated, m))
                m.CurrentHealth = 0;
            else
            {
                Assert.IsNull(player.ActiveEffectManager.GetById(playerDebuff.EffectId));
                Assert.IsNull(survivor.ActiveEffectManager.GetById(allyBuff.EffectId));
                Assert.AreSame(independent, survivor.ActiveEffectManager.GetById(independent.EffectId));
                Assert.AreSame(status, survivor.ActiveEffectManager.GetById(status.EffectId));
            }
        }, () => { });

        CollectionAssert.AreEqual(new[] { defeated }, prevented);
        Assert.AreEqual(0, defeated.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(3, ownSupport.RemainingDuration);
        Assert.AreEqual(2, independent.RemainingDuration);
        Assert.AreEqual(2, status.RemainingDuration);
    }

    [TestMethod]
    public void ExecuteRound_PlayerDiesDuringCallback_DoesNotAdvanceRoundState()
    {
        var player = CreatePlayer();
        var monster = CreateMonster("Monster", 5);
        var support = RegisterSupport(player, player);
        var status = RegisterStatus(player, ElementalStatusEffectType.Snared, 1M);
        var skill = new MartialSkill { Cooldown = 5, ElapsedTime = 1 };
        player.Archetype.Skills.Add(skill);
        var displays = 0;

        _coordinator.ExecuteRound(player, [monster], () => player.CurrentHealth = 0,
            _ => Assert.Fail("Later monster must not act."), () => displays++);

        Assert.AreEqual(3, support.RemainingDuration);
        Assert.AreEqual(3, status.RemainingDuration);
        Assert.AreEqual(1, skill.ElapsedTime);
        Assert.AreEqual(5, player.Archetype.CurrentResource);
        Assert.AreEqual(0, displays);
    }

    [TestMethod]
    public void ExecuteRound_MonsterLethalAttack_ReportsResolutionAndStopsLaterTurnsAndRoundAdvancement()
    {
        var player = CreatePlayer(speed: 1);
        player.CurrentHealth = 5;
        var monster = CreateMonster("Lethal monster", 10);
        monster.AttackPower = 10M;
        var later = CreateMonster("Later monster", 5);
        var support = RegisterSupport(monster, monster);
        var status = RegisterStatus(monster, ElementalStatusEffectType.Snared, 1M);
        var skill = new MartialSkill { Cooldown = 5, ElapsedTime = 1 };
        monster.Skills.Add(skill);
        var resolved = 0;
        var displays = 0;

        _coordinator.MonsterAttackResolved += (caster, result, monsterHealthBefore, playerHealthBefore) =>
        {
            resolved++;
            Assert.AreSame(monster, caster);
            Assert.AreEqual(100, monsterHealthBefore);
            Assert.AreEqual(5, playerHealthBefore);
            Assert.AreEqual(10, result.FinalStandardDamage);
            Assert.IsTrue(result.TargetDied);
        };

        _coordinator.ExecuteRound(player, [monster, later], () => Assert.Fail("Player must not act after defeat."),
            m => Assert.AreSame(monster, m), () => displays++);

        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, resolved);
        Assert.AreEqual(3, support.RemainingDuration);
        Assert.AreEqual(3, status.RemainingDuration);
        Assert.AreEqual(1, skill.ElapsedTime);
        Assert.AreEqual(5, player.Archetype.CurrentResource);
        Assert.AreEqual(0, displays);
    }

    [TestMethod]
    public void ExecuteRound_LethalMonsterDoT_CallbackReportsResolvedDamageAndActualHealthRemoved()
    {
        var player = CreatePlayer(speed: 1);
        var monster = CreateMonster("Monster", 10, health: 5);
        var first = CreateDoT(ElementType.Fire, 10M, 3);
        var second = CreateDoT(ElementType.Ice, 20M, 3);
        monster.ActiveEffectManager.Register(first);
        monster.ActiveEffectManager.Register(second);
        ActiveEffectDoTDamageResults? received = null;

        _coordinator.ExecuteRound(player, [monster], () => { }, _ => Assert.Fail("Defeated monster cannot attack."), () => { },
            (target, results) =>
            {
                Assert.AreSame(monster, target);
                received = results;
            });

        Assert.IsNotNull(received);
        Assert.AreEqual(1, received.TickCount);
        Assert.AreEqual(10L, received.TotalFinalDamage);
        Assert.AreEqual(5L, received.TotalActualHealthRemoved);
        Assert.AreEqual(5L, received.TotalOverkill);
        Assert.IsTrue(received.TargetDied);
        Assert.AreEqual(2, first.RemainingDuration);
        Assert.AreEqual(3, second.RemainingDuration);
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void ExecuteRound_SurvivingMonster_ReportsOrderedTurnEventsAndAttackResolution()
    {
        var player = CreatePlayer(speed: 1);
        var monster = CreateMonster("Monster", 10);
        monster.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 2.5M, 3));
        var events = new List<string>();

        _coordinator.RoundScheduled += _ => events.Add("Scheduled");
        _coordinator.MonsterTurnStarted += _ => events.Add("Started");
        _coordinator.MonsterActionExecuting += _ => events.Add("Executing");
        _coordinator.MonsterAttackResolved += (caster, result, monsterHealthBefore, playerHealthBefore) =>
        {
            events.Add("Resolved");
            Assert.AreSame(monster, caster);
            Assert.AreEqual(97, monsterHealthBefore);
            Assert.AreEqual(100, playerHealthBefore);
            Assert.AreEqual(1, result.FinalStandardDamage);
            Assert.IsFalse(result.IsDodged);
        };
        _coordinator.MonsterTurnSkipped += _ => Assert.Fail("Monster survived.");
        _coordinator.MonsterTurnPreventedByDefeat += _ => Assert.Fail("Monster survived.");

        _coordinator.ExecuteRound(player, [monster], () => events.Add("Player"), _ => events.Add("Before"), () => events.Add("Display"),
            (_, results) =>
            {
                events.Add("DoT");
                Assert.AreEqual(3L, results.TotalFinalDamage);
            });

        CollectionAssert.AreEqual(new[] { "Scheduled", "Started", "DoT", "Before", "Executing", "Resolved", "Display", "Player", "Display", "Display" }, events);
        Assert.AreEqual(99, player.CurrentHealth);
    }

    [TestMethod]
    public void ExecuteRound_MonsterSupportResolution_ForwardedOnceAndSubscriptionRemovedAfterAttack()
    {
        var player = CreatePlayer();
        var monster = CreateMonster("Monster", 5);
        var skill = CreateSelfSupportSkill();
        monster.Skills.Add(skill);
        var selector = new Mock<IMonsterSkillSelector>();
        selector.Setup(s => s.GetBuffSkill(monster, null)).Returns(skill);
        monster.Strategy = Monster.GetStrategyFor(MonsterBehaviorType.Default, selector.Object);
        var supportResults = new List<SkillResolutionResult>();
        AttackResolutionResult? attack = null;

        _coordinator.MonsterSupportResolved += (caster, result) =>
        {
            Assert.AreSame(monster, caster);
            supportResults.Add(result);
        };
        _coordinator.MonsterAttackResolved += (_, result, _, _) => attack = result;

        _coordinator.ExecuteRound(player, [monster], () => { }, _ => { }, () => { });

        Assert.AreEqual(1, supportResults.Count);
        Assert.AreSame(skill, supportResults[0].Skill);
        Assert.IsTrue(supportResults[0].HasSupportResults);
        Assert.IsNotNull(attack);
        Assert.AreSame(supportResults[0], attack.SkillResult);
        Assert.AreEqual(3, monster.ActiveEffectManager.ActiveEffects.Single().RemainingDuration);

        // A later direct activation outside the coordinator must not be forwarded.
        monster.ActiveEffectManager.ClearAll();
        skill.ElapsedTime = skill.Cooldown;
        skill.Activate(monster);

        Assert.AreEqual(1, supportResults.Count);
    }

    [TestMethod]
    public void ExecuteRound_MonsterSupportSubscriberThrows_TemporarySubscriptionStillRemoved()
    {
        var player = CreatePlayer();
        var monster = CreateMonster("Monster", 5);
        var skill = CreateSelfSupportSkill();
        monster.Skills.Add(skill);
        var selector = new Mock<IMonsterSkillSelector>();
        selector.Setup(s => s.GetBuffSkill(monster, null)).Returns(skill);
        monster.Strategy = Monster.GetStrategyFor(MonsterBehaviorType.Default, selector.Object);
        var calls = 0;
        _coordinator.MonsterSupportResolved += (_, _) =>
        {
            calls++;
            throw new InvalidOperationException("Simulated support observer failure.");
        };

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _coordinator.ExecuteRound(player, [monster], () => { }, _ => { }, () => { }));

        StringAssert.Contains(exception.Message, "Simulated support observer failure");
        Assert.AreEqual(1, calls);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.AreEqual(5, player.Archetype.CurrentResource);

        monster.ActiveEffectManager.ClearAll();
        skill.ElapsedTime = skill.Cooldown;
        skill.Activate(monster);

        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void ExecuteRound_EmptySchedule_DoesNotInvokePlayerOrMonsterTurnsOrTickSupport()
    {
        var player = CreatePlayer();
        var support = RegisterSupport(player, player);
        IReadOnlyList<CombatTurn>? scheduled = null;
        _coordinator.RoundScheduled += turns => scheduled = turns;

        _coordinator.ExecuteRound(player, [], () => Assert.Fail("No player turn should be scheduled."),
            _ => Assert.Fail("No monster turn should be scheduled."), () => { });

        Assert.IsNotNull(scheduled);
        Assert.AreEqual(0, scheduled.Count);
        Assert.AreEqual(3, support.RemainingDuration);
    }
}