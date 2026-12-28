using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters.Strategies;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters.Strategies;

[TestClass]
public class CautiousStrategyTests
{
    private const decimal ExpectedMultiplier = 0.8M;
    private const decimal ExpectedBasicDamage = 40M;

    // -------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------

    private static DummySupportSkill CreateHealingSkill(TargetType target = TargetType.Self)
    {
        return new DummySupportSkill
        {
            StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost,
            TargetType = target,
            Duration = 0
        };
    }

    private static DummySupportSkill CreateBuffSkill(StatType stat, TargetType target = TargetType.Self)
    {
        return new DummySupportSkill
        {
            StatAffected = stat,
            SupportEffect = SupportEffectType.Boost,
            TargetType = target
        };
    }

    private static DummySupportSkill CreateDebuffSkill(StatType stat)
    {
        return new DummySupportSkill
        {
            StatAffected = stat,
            SupportEffect = SupportEffectType.Reduce,
            TargetType = TargetType.SingleEnemy
        };
    }

    private static (IPlayer Target, DummyPlayer Recorder) CreatePlayer(int attack = 50, int magic = 25, int health = 500)
    {
        var recorder = new DummyPlayer { CurrentHealth = health, MaxHealth = health };
        var player = new Mock<IPlayer>();

        player.SetupGet(p => p.ActiveEffectManager).Returns(recorder.ActiveEffectManager);
        player.SetupGet(p => p.CurrentHealth).Returns(() => recorder.CurrentHealth);
        player.SetupGet(p => p.MaxHealth).Returns(() => recorder.MaxHealth);
        player.SetupSet(p => p.CurrentHealth = It.IsAny<int>())
            .Callback<int>(value => recorder.CurrentHealth = value);

        player.Setup(p => p.GetStat(StatType.Attack)).Returns(attack);
        player.Setup(p => p.GetStat(StatType.Magic)).Returns(magic);
        player.Setup(p => p.GetStat(StatType.Health)).Returns(() => (decimal)recorder.CurrentHealth);

        player.Setup(p => p.GetBaseStat(StatType.Attack)).Returns(attack);
        player.Setup(p => p.GetBaseStat(StatType.Magic)).Returns(magic);

        player.Setup(p => p.TakeDamage(It.IsAny<AttackDamage>()))
            .Returns((AttackDamage damage) => recorder.TakeDamage(damage));

        return (player.Object, recorder);
    }

    // -------------------------------------------------------
    // Constructor and argument validation
    // -------------------------------------------------------

    [TestMethod]
    public void Constructor_NullSkillSelector_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new CautiousStrategy(null!));
    }

    [TestMethod]
    public void ExecuteAttack_NullContext_ThrowsArgumentNullException()
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(null!));
    }

    [TestMethod]
    public void ExecuteAttack_NullCaster_ThrowsArgumentNullException()
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());
        var (player, recorder) = CreatePlayer();

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(CreateCombatContext(null!, player)));

        Assert.AreEqual(0, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NullTarget_ThrowsArgumentNullException()
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());
        var monster = new DummyMonster();

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(CreateCombatContext(monster, null!)));

        Assert.AreEqual(100, monster.CurrentHealth);
    }

    // -------------------------------------------------------
    // Offensive stat reduction
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(100, 50, StatType.Attack)]
    [DataRow(50, 100, StatType.Magic)]
    [DataRow(100, 100, StatType.Attack)]
    public void ExecuteAttack_OffensiveDebuffAvailable_TargetsOffensiveStat(int attack, int magic, StatType affectedStat)
    {
        var debuffSkill = CreateDebuffSkill(affectedStat);

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(attack, magic);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(monster, debuffSkill.LastCaster);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(100, 25, StatType.Magic)]
    [DataRow(25, 100, StatType.Attack)]
    public void ExecuteAttack_PreferredOffensiveDebuffUnavailable_UsesAlternativeOffensiveDebuff(int attack, int magic, StatType availableStat)
    {
        var debuffSkill = CreateDebuffSkill(availableStat);
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            healingSkill: healingSkill);

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 20 };
        var (player, recorder) = CreatePlayer(attack, magic);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveDebuffAvailable_PrioritizesDebuffOverSelfHealing()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            healingSkill: healingSkill);

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 1 };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveDebuffAvailable_PrioritizesDebuffOverAllyHealing()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 1 };

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveDebuffAvailable_DoesNotEvaluateDamageSkill()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            damageSkill: damageSkill);

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Ally healing
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_InjuredAlly_UsesSingleAllyHealing()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var ally = new DummyMonster { CurrentHealth = 50 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.AreSame(ally, healingSkill.LastSingleTarget);
        Assert.AreEqual(0, healingSkill.LastMultipleTargets.Count);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(healingSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_GroupHealingAvailable_TargetsSelectedAllies()
    {
        var healingSkill = CreateHealingSkill(TargetType.AllAllies);

        var first = new DummyMonster { CurrentHealth = 25 };
        var second = new DummyMonster { CurrentHealth = 80 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [first, second], 45));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.IsNull(healingSkill.LastSingleTarget);

        Assert.AreEqual(2, healingSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, healingSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, healingSkill.LastMultipleTargets[1]);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(0, false)]
    [DataRow(1, true)]
    [DataRow(50, true)]
    [DataRow(74, true)]
    [DataRow(75, true)]
    [DataRow(76, false)]
    [DataRow(90, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_AllyHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();

        var ally = new DummyMonster { CurrentHealth = health };

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, damageSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(149, true)]
    [DataRow(150, true)]
    [DataRow(151, false)]
    public void ExecuteAttack_AllyHealingThreshold_UsesRecipientMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 50));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealingAvailable_PrioritizesAllyOverSelfHealing()
    {
        var healingSkill = CreateHealingSkill();
        var allyHealingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 50 };

        var selector = new FakeSkillSelector(
            healingSkill: healingSkill,
            allyHealingSkill: new SupportSkillSelection(allyHealingSkill, [ally], 25));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 1 };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(allyHealingSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealingAvailable_PrioritizesHealingOverDefensiveAllyBuff()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);

        var ally = new DummyMonster { CurrentHealth = 60 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25),
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Defensive ally buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    public void ExecuteAttack_DefensiveAllyBuffAvailable_TargetsAlly(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat, TargetType.SingleAlly);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(ally, buffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    public void ExecuteAttack_DefensiveGroupBuffAvailable_TargetsSelectedAllies(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat, TargetType.AllAllies);

        var first = new DummyMonster();
        var second = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(2, buffSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, buffSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, buffSkill.LastMultipleTargets[1]);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveAllyBuffAvailable_PrioritizesBuffOverSpeedDebuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var debuffSkill = CreateDebuffSkill(StatType.Speed);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveAllyBuffAvailable_PrioritizesBuffOverSelfHealing()
    {
        var buffSkill = CreateBuffSkill(StatType.Resistance, TargetType.SingleAlly);
        var healingSkill = CreateHealingSkill();

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            healingSkill: healingSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 10 };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Speed debuffs
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_SpeedDebuffAvailable_TargetsPlayer()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Speed);

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_SpeedDebuffAvailable_PrioritizesDebuffOverSelfHealing()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Speed);
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            healingSkill: healingSkill);

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 1 };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SpeedDebuffAvailable_PrioritizesDebuffOverSelfDefenseBuff()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Speed);
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            buffSkill: buffSkill);

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Self-healing
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(25, true)]
    [DataRow(50, true)]
    [DataRow(74, true)]
    [DataRow(75, true)]
    [DataRow(76, false)]
    [DataRow(90, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_SelfHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = health };
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(expectedHealing ? 1 : 0, healingSkill.ActivationCount);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        if (expectedHealing)
        {
            Assert.IsNotNull(result.SkillResult);
            Assert.AreSame(healingSkill, result.SkillResult.Skill);
        }
        else
        {
            Assert.IsNull(result.SkillResult);
        }
    }

    [DataTestMethod]
    [DataRow(149, true)]
    [DataRow(150, true)]
    [DataRow(151, false)]
    public void ExecuteAttack_SelfHealingThreshold_UsesMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    public void ExecuteAttack_SelfHealingAvailable_PrioritizesHealingOverDefensiveSelfBuff(StatType stat)
    {
        var healingSkill = CreateHealingSkill();
        var buffSkill = CreateBuffSkill(stat);

        var selector = new FakeSkillSelector(
            healingSkill: healingSkill,
            buffSkill: buffSkill);

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 75 };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.IsNull(healingSkill.LastSingleTarget);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelfHealingAvailable_PrioritizesHealingOverDamageSkill()
    {
        var healingSkill = CreateHealingSkill();
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(
            healingSkill: healingSkill,
            damageSkill: damageSkill);

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 50 };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Defensive self-buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    public void ExecuteAttack_DefensiveSelfBuffAvailable_ActivatesBuff(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);

        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(25)]
    [DataRow(75)]
    [DataRow(76)]
    [DataRow(100)]
    public void ExecuteAttack_DefensiveSelfBuffAvailable_HasNoHealthRestriction(int health)
    {
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = health };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefenseAndResistanceBuffsAvailable_PrioritizesDefense()
    {
        var defenseBuff = CreateBuffSkill(StatType.Defense);
        var resistanceBuff = CreateBuffSkill(StatType.Resistance);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetBuffSkill(It.IsAny<IMonster>(), StatType.Defense))
            .Returns(defenseBuff);

        selector.Setup(s => s.GetBuffSkill(It.IsAny<IMonster>(), StatType.Resistance))
            .Returns(resistanceBuff);

        var strategy = new CautiousStrategy(selector.Object);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(defenseBuff.Activated);
        Assert.IsFalse(resistanceBuff.Activated);
        Assert.AreEqual(1, recorder.AttackCount);

        selector.Verify(s => s.GetBuffSkill(monster, StatType.Defense), Times.Once);
        selector.Verify(s => s.GetBuffSkill(monster, StatType.Resistance), Times.Never);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_NonDefensiveSelfBuffAvailable_DoesNotActivateBuff(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);

        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveSelfBuffAvailable_PrioritizesBuffOverAllySpeedBuff()
    {
        var selfBuff = CreateBuffSkill(StatType.Resistance);
        var allyBuff = CreateBuffSkill(StatType.Speed, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            buffSkill: selfBuff,
            allyBuffSkill: new SupportSkillSelection(allyBuff, [ally], 75));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(selfBuff.Activated);
        Assert.IsFalse(allyBuff.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Ally Speed buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void ExecuteAttack_AllySpeedBuffAvailable_ActivatesBuff(TargetType targetType)
    {
        var buffSkill = CreateBuffSkill(StatType.Speed, targetType);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);

        Assert.AreSame(ally,
            targetType == TargetType.SingleAlly ? buffSkill.LastSingleTarget : buffSkill.LastMultipleTargets.Single());

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_AllySpeedBuffAvailable_PrioritizesBuffOverMitigationDebuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Speed, TargetType.SingleAlly);
        var debuffSkill = CreateDebuffSkill(StatType.Defense);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // General debuffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    public void ExecuteAttack_RemainingDebuffAvailable_TargetsPlayer(StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_RemainingDebuffAvailable_PrioritizesDebuffOverOffensiveAllyBuff()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Defense);
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_RemainingDebuffAvailable_PrioritizesDebuffOverDamageSkill()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Resistance);
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            damageSkill: damageSkill);

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Offensive ally buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    public void ExecuteAttack_OffensiveAllyBuffAvailable_ActivatesBuff(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat, TargetType.SingleAlly);

        var ally = new DummyMonster
        {
            DamageType = stat == StatType.Attack
                ? DamageType.Martial
                : DamageType.Magical
        };

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(ally, buffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveGroupBuffAvailable_TargetsSelectedAllies()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.AllAllies);

        var first = new DummyMonster();
        var second = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [first, second], 150));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(2, buffSkill.LastMultipleTargets.Count);
        Assert.AreSame(first, buffSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, buffSkill.LastMultipleTargets[1]);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveAllyBuffAvailable_PrioritizesBuffOverDamageSkill()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack, TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();

        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Damage skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoHigherPriorityAction_UsesDamageSkill()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreSame(monster, damageSkill.LastCaster);
        Assert.AreSame(player, damageSkill.LastTarget);

        Assert.AreEqual(70M, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillSelected_DoesNotApplyCautiousMultiplier()
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(100M, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillSelected_DoesNotPerformAdditionalBasicAttack()
    {
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster(ElementType.Fire, 10);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(100M, recorder.DamageTaken);
        Assert.AreEqual(0M, recorder.ElementalDamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSelection_UsesCautiousBasicAttackMultiplier()
    {
        var selector = new FakeSkillSelector();
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, _) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsNotNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(ExpectedMultiplier, selector.LastBasicAttackMultiplier.Value);
    }

    // -------------------------------------------------------
    // Basic attack fallback
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoSkillsAvailable_PerformsReducedBasicAttack()
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(10, 8)]
    [DataRow(20, 16)]
    [DataRow(33, 26)]
    [DataRow(50, 40)]
    [DataRow(75, 60)]
    [DataRow(100, 80)]
    public void ExecuteAttack_VaryingAttackPower_AppliesExpectedMultiplier(int attackPower, int expectedDamage)
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { AttackPower = attackPower };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(attackPower * ExpectedMultiplier, recorder.DamageTaken);
        Assert.AreEqual((long)expectedDamage, recorder.FinalStandardDamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void ExecuteAttack_DifferentDamageTypes_UsesSameMultiplier(DamageType damageType)
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { DamageType = damageType };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(25)]
    [DataRow(50)]
    [DataRow(75)]
    [DataRow(100)]
    public void ExecuteAttack_NoSkillsAvailable_MultiplierDoesNotDependOnHealth(int health)
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());

        var monster = new DummyMonster { CurrentHealth = health };
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Specialized skills are ignored
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_OnlyUltimateAvailable_DoesNotActivateUltimate()
    {
        var ultimateSkill = new DummyUltimateSkill();

        var selector = new FakeSkillSelector(ultimateSkill: ultimateSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(ultimateSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OnlyBossSkillAvailable_DoesNotActivateBossSkill()
    {
        var bossSkill = new DummyBossSkill();

        var selector = new FakeSkillSelector(bossSkill: bossSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(bossSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OnlyFinishingSkillAvailable_DoesNotUseAssassinSelection()
    {
        var finishingSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(
            finishingDamageSkill: finishingSkill,
            canBasicAttackDefeatTarget: true);

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 20);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(finishingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsTrue(result.TargetDied);
    }

    // -------------------------------------------------------
    // Elemental damage
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(ElementType.Fire)]
    [DataRow(ElementType.Ice)]
    [DataRow(ElementType.Lightning)]
    [DataRow(ElementType.Nature)]
    [DataRow(ElementType.Radiance)]
    [DataRow(ElementType.Abyssal)]
    public void ExecuteAttack_ElementalBasicAttack_PreservesElementAndPower(ElementType element)
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(element, 5);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(5M, recorder.ElementalDamageTaken);
        Assert.AreEqual(element, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NeutralBasicAttack_HasNoElementalDamage()
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(0M, recorder.ElementalDamageTaken);
        Assert.IsNull(recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(20)]
    public void ExecuteAttack_ElementalPower_DoesNotReceiveCautiousMultiplier(int elementalPower)
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(ElementType.Fire, elementalPower);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual((decimal)elementalPower, recorder.ElementalDamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveDebuff_FollowUpAttackIncludesElementalDamage()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster(ElementType.Lightning, 6);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(6M, recorder.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Lightning, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelfHealing_FollowUpAttackIncludesElementalDamage()
    {
        var healingSkill = CreateHealingSkill();

        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster(ElementType.Nature, 7)
        {
            CurrentHealth = 50
        };

        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(7M, recorder.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Nature, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DefensiveSelfBuff_FollowUpAttackIncludesElementalDamage()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense);

        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster(ElementType.Ice, 4);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(4M, recorder.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Ice, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealing_FollowUpAttackIncludesElementalDamage()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var ally = new DummyMonster { CurrentHealth = 50 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster(ElementType.Radiance, 8);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(8M, recorder.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Radiance, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyBuff_FollowUpAttackIncludesElementalDamage()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster(ElementType.Ice, 8);
        var (player, recorder) = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(8M, recorder.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Ice, recorder.ElementDealt);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Active effect interactions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(5, 0)]
    [DataRow(10, 0)]
    [DataRow(20, 10)]
    public void ExecuteAttack_CorruptedEffect_AppliesAfterCautiousMultiplier(int elementalPower, int expectedElementalDamage)
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(ElementType.Fire, elementalPower);
        var (player, recorder) = CreatePlayer();

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 10,
            duration: 3,
            sourceCaster: monster);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(30M, recorder.DamageTaken);
        Assert.AreEqual((decimal)expectedElementalDamage, recorder.ElementalDamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);

        if (expectedElementalDamage == 0)
            Assert.IsNull(recorder.ElementDealt);
        else
            Assert.AreEqual(ElementType.Fire, recorder.ElementDealt);
    }

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 20, 56)]
    [DataRow(SupportEffectType.Boost, 100, 80)]
    [DataRow(SupportEffectType.Reduce, 20, 24)]
    [DataRow(SupportEffectType.Reduce, 100, 16)]
    public void ExecuteAttack_ActiveAttackModifier_UsesCappedEffectiveAttack(SupportEffectType effectType, int power, int expectedDamage)
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer();

        var skill = new DummySupportSkill
        {
            StatAffected = StatType.Attack,
            SupportEffect = effectType,
            TargetType = effectType == SupportEffectType.Boost
                ? TargetType.Self
                : TargetType.SingleEnemy
        };

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power,
            3,
            sourceCaster: monster,
            sourceSkill: skill);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((decimal)expectedDamage, recorder.DamageTaken);
        Assert.AreEqual((decimal)power, effect.Power);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Attack resolution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NonLethalBasicAttack_PreservesTargetDiedFalse()
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 100);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(60, recorder.CurrentHealth);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalBasicAttack_PreservesTargetDied()
    {
        var strategy = new CautiousStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 40);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(recorder.CurrentHealth <= 0);
        Assert.AreEqual(1, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalDamageSkill_PreservesTargetDiedAndSkillResult()
    {
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 50);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(recorder.CurrentHealth <= 0);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_LethalSupportFollowUp_PreservesTargetDiedAndSkillResult()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill);
        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster();
        var (player, recorder) = CreatePlayer(health: 40);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(recorder.CurrentHealth <= 0);
        Assert.AreEqual(1, recorder.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Repeated execution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_AvailableActionsChange_ReevaluatesPrioritiesEachTurn()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Attack);
        var healingSkill = CreateHealingSkill();
        var buffSkill = CreateBuffSkill(StatType.Defense);
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var selector = new FakeSkillSelector(
            debuffSkill: debuffSkill,
            healingSkill: healingSkill,
            buffSkill: buffSkill,
            damageSkill: damageSkill);

        var strategy = new CautiousStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 50 };
        var (player, recorder) = CreatePlayer();

        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        selector.DebuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.HealingSkill = null;
        strategy.ExecuteAttack(context);

        selector.BuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.DamageSkill = null;
        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(1, damageSkill.ActivationCount);

        // Offensive debuff follow-up: 40
        // Healing follow-up: 40
        // Defensive buff follow-up: 40
        // Damage skill: 70
        // Basic attack: 40
        Assert.AreEqual(230M, recorder.DamageTaken);
        Assert.AreEqual(5, recorder.AttackCount);
        Assert.IsNull(result.SkillResult);
    }
}