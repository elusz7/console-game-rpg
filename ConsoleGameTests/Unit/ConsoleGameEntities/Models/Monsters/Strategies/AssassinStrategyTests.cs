using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters.Strategies;

[TestClass]
public class AssassinStrategyTests
{
    private const decimal ExpectedMultiplier = 1.15M;
    private const decimal BaseAttackPower = 100M;
    private const decimal ExpectedBasicDamage = 115M;

    // -------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------

    private static DummyMonster CreateMonster(int health = 100, DamageType damageType = DamageType.Martial)
    {
        return new DummyMonster
        {
            AttackPower = BaseAttackPower,
            CurrentHealth = health,
            DamageType = damageType
        };
    }

    private static DummyPlayer CreatePlayer(int health = 500)
    {
        return new DummyPlayer
        {
            MaxHealth = 500,
            CurrentHealth = health,
            Archetype = new Archetype()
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

    // -------------------------------------------------------
    // Finishing basic attacks
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_BasicAttackCanDefeatTarget_PerformsFinishingBasicAttack()
    {
        var selector = new FakeSkillSelector(canBasicAttackDefeatTarget: true);
        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer(100);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsTrue(result.TargetDied);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_BasicAttackCanDefeatTarget_PrioritizesBasicAttackOverFinishingSkill()
    {
        var finishingSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(
            finishingDamageSkill: finishingSkill,
            canBasicAttackDefeatTarget: true);

        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer(100);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(finishingSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsTrue(result.TargetDied);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_FinishingBasicAttackAvailable_DoesNotEvaluateFinishingSkill()
    {
        var monster = CreateMonster();
        var player = CreatePlayer(100);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.CanBasicAttackDefeatTarget(monster, player, ExpectedMultiplier))
            .Returns(true);

        var strategy = new AssassinStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.CanBasicAttackDefeatTarget(monster, player, ExpectedMultiplier), Times.Once);
        selector.Verify(s => s.GetFinishingDamageSkill(monster, player), Times.Never);
        selector.VerifyNoOtherCalls();

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_FinishingBasicAttackAvailable_IgnoresAllSupportSkills()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var debuffSkill = CreateDebuffSkill(StatType.Defense);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(
            buffSkill: buffSkill,
            debuffSkill: debuffSkill,
            damageSkill: damageSkill,
            canBasicAttackDefeatTarget: true);

        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer(100);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsTrue(result.TargetDied);
    }

    [TestMethod]
    public void ExecuteAttack_FinishingBasicAttackEvaluation_UsesAssassinMultiplier()
    {
        var monster = CreateMonster();
        var player = CreatePlayer();

        var selector = new Mock<IMonsterSkillSelector>();

        var strategy = new AssassinStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.CanBasicAttackDefeatTarget(monster, player, ExpectedMultiplier), Times.Once);
    }

    // -------------------------------------------------------
    // Finishing damage skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_BasicAttackCannotDefeatTarget_UsesFinishingDamageSkill()
    {
        var finishingSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(
            finishingDamageSkill: finishingSkill,
            canBasicAttackDefeatTarget: false);

        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer(150);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(finishingSkill.Activated);
        Assert.AreEqual(1, finishingSkill.ActivationCount);
        Assert.AreSame(monster, finishingSkill.LastCaster);
        Assert.AreSame(player, finishingSkill.LastTarget);

        Assert.AreEqual(200M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsTrue(result.TargetDied);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(finishingSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_FinishingSkillAvailable_PrioritizesSkillOverSupport()
    {
        var finishingSkill = new DummyAttackSkill { Power = 200 };
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var debuffSkill = CreateDebuffSkill(StatType.Defense);

        var selector = new FakeSkillSelector(
            finishingDamageSkill: finishingSkill,
            buffSkill: buffSkill,
            debuffSkill: debuffSkill);

        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer(150);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(finishingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);

        Assert.AreEqual(200M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_FinishingSkillAvailable_PrioritizesFinishingSkillOverRegularDamageSkill()
    {
        var finishingSkill = new DummyAttackSkill { Power = 200 };
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var selector = new FakeSkillSelector(
            finishingDamageSkill: finishingSkill,
            damageSkill: damageSkill);

        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer(150);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(finishingSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(200M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_FinishingSkillSelected_DoesNotEvaluateLowerPriorityActions()
    {
        var finishingSkill = new DummyAttackSkill { Power = 200 };

        var monster = CreateMonster();
        var player = CreatePlayer(150);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.CanBasicAttackDefeatTarget(monster, player, ExpectedMultiplier))
            .Returns(false);

        selector.Setup(s => s.GetFinishingDamageSkill(monster, player))
            .Returns(finishingSkill);

        var strategy = new AssassinStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.CanBasicAttackDefeatTarget(monster, player, ExpectedMultiplier), Times.Once);
        selector.Verify(s => s.GetFinishingDamageSkill(monster, player), Times.Once);
        selector.VerifyNoOtherCalls();

        Assert.IsTrue(finishingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_FinishingSkillSelected_DoesNotPerformAdditionalBasicAttack()
    {
        var finishingSkill = new DummyAttackSkill { Power = 200 };

        var strategy = new AssassinStrategy(new FakeSkillSelector(finishingDamageSkill: finishingSkill));

        var monster = CreateMonster();
        monster.AttackElement = ElementType.Fire;
        monster.ElementalPower = 10;

        var player = CreatePlayer(150);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(finishingSkill.Activated);
        Assert.AreEqual(200M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Damage-amplifying debuffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(DamageType.Martial, StatType.Defense)]
    [DataRow(DamageType.Magical, StatType.Resistance)]
    public void ExecuteAttack_CompatibleMitigationDebuffAvailable_TargetsPlayer(DamageType damageType, StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);

        var strategy = new AssassinStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = CreateMonster(damageType: damageType);
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(monster, debuffSkill.LastCaster);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, StatType.Resistance)]
    [DataRow(DamageType.Magical, StatType.Defense)]
    public void ExecuteAttack_IncompatibleMitigationDebuffAvailable_DoesNotActivateDebuff(DamageType damageType, StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);

        var strategy = new AssassinStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = CreateMonster(damageType: damageType);
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_MitigationDebuffAvailable_PrioritizesDebuffOverOffensiveBuff()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Defense);
        var buffSkill = CreateBuffSkill(StatType.Attack);

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, buffSkill: buffSkill);
        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_MitigationDebuffAvailable_PrioritizesDebuffOverDamageSkill()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Defense);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(debuffSkill: debuffSkill, damageSkill: damageSkill);
        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(100, 50, StatType.Defense)]
    [DataRow(50, 100, StatType.Resistance)]
    [DataRow(100, 100, StatType.Defense)]
    public void ExecuteAttack_HybridMonster_PrioritizesDominantMitigationStat(int defense, int resistance, StatType expectedStat)
    {
        var defenseDebuff = CreateDebuffSkill(StatType.Defense);
        var resistanceDebuff = CreateDebuffSkill(StatType.Resistance);

        var monster = CreateMonster(damageType: DamageType.Hybrid);
        var recorder = CreatePlayer();

        var playerMock = new Mock<IPlayer>();

        playerMock.SetupGet(p => p.CurrentHealth).Returns(() => recorder.CurrentHealth);
        playerMock.SetupGet(p => p.ActiveEffectManager).Returns(recorder.ActiveEffectManager);
        playerMock.Setup(p => p.GetStat(StatType.Defense)).Returns(defense);
        playerMock.Setup(p => p.GetStat(StatType.Resistance)).Returns(resistance);

        playerMock.Setup(p => p.TakeDamage(It.IsAny<AttackDamage>()))
            .Returns((AttackDamage damage) => recorder.TakeDamage(damage));

        var player = playerMock.Object;
        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Defense))
            .Returns(defenseDebuff);

        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Resistance))
            .Returns(resistanceDebuff);

        var strategy = new AssassinStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedStat == StatType.Defense, defenseDebuff.Activated);
        Assert.AreEqual(expectedStat == StatType.Resistance, resistanceDebuff.Activated);
        Assert.AreEqual(ExpectedBasicDamage, recorder.DamageTaken);
        Assert.AreEqual(1, recorder.AttackCount);
    }

    // -------------------------------------------------------
    // Offensive self-buffs
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(DamageType.Martial, StatType.Attack)]
    [DataRow(DamageType.Magical, StatType.Magic)]
    public void ExecuteAttack_CompatibleOffensiveBuffAvailable_ActivatesBuff(DamageType damageType, StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);

        var strategy = new AssassinStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = CreateMonster(damageType: damageType);
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveBuffAvailable_PrioritizesBuffOverSpeedBuff()
    {
        var attackBuff = CreateBuffSkill(StatType.Attack);
        var speedBuff = CreateBuffSkill(StatType.Speed);

        var monster = CreateMonster();
        var player = CreatePlayer();

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.GetBuffSkill(monster, StatType.Attack)).Returns(attackBuff);
        selector.Setup(s => s.GetBuffSkill(monster, StatType.Speed)).Returns(speedBuff);

        var strategy = new AssassinStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(attackBuff.Activated);
        Assert.IsFalse(speedBuff.Activated);
        Assert.AreEqual(1, player.AttackCount);

        selector.Verify(s => s.GetBuffSkill(monster, StatType.Speed), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_OffensiveBuffAvailable_PrioritizesBuffOverDamageSkill()
    {
        var buffSkill = CreateBuffSkill(StatType.Attack);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(buffSkill: buffSkill, damageSkill: damageSkill);
        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, StatType.Magic)]
    [DataRow(DamageType.Magical, StatType.Attack)]
    [DataRow(DamageType.Martial, StatType.Defense)]
    [DataRow(DamageType.Martial, StatType.Resistance)]
    public void ExecuteAttack_UnsupportedSelfBuffAvailable_DoesNotActivateBuff(DamageType damageType, StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);

        var strategy = new AssassinStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = CreateMonster(damageType: damageType);
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Self Speed buffs
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_SpeedBuffAvailable_ActivatesSelfBuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Speed);

        var strategy = new AssassinStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = CreateMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_SpeedBuffAvailable_PrioritizesBuffOverDamageSkill()
    {
        var buffSkill = CreateBuffSkill(StatType.Speed);
        var damageSkill = new DummyAttackSkill { Power = 200 };

        var selector = new FakeSkillSelector(buffSkill: buffSkill, damageSkill: damageSkill);
        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SpeedBuffAndSpeedDebuffAvailable_PrioritizesSelfBuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Speed);
        var debuffSkill = CreateDebuffSkill(StatType.Speed);

        var selector = new FakeSkillSelector(buffSkill: buffSkill, debuffSkill: debuffSkill);
        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Regular damage skills
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoHigherPriorityAction_UsesDamageSkill()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new AssassinStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = CreateMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreSame(monster, damageSkill.LastCaster);
        Assert.AreSame(player, damageSkill.LastTarget);

        Assert.AreEqual(140M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(140)]
    [DataRow(160)]
    [DataRow(200)]
    public void ExecuteAttack_DamageSkillSelected_DoesNotApplyAssassinMultiplier(int power)
    {
        var damageSkill = new DummyAttackSkill { Power = power };

        var strategy = new AssassinStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = CreateMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual((decimal)power, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillSelected_DoesNotPerformAdditionalBasicAttack()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var strategy = new AssassinStrategy(new FakeSkillSelector(damageSkill: damageSkill));

        var monster = CreateMonster();
        monster.AttackElement = ElementType.Fire;
        monster.ElementalPower = 10;

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(140M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSelection_UsesAssassinBasicAttackMultiplier()
    {
        var monster = CreateMonster();
        var player = CreatePlayer();

        var selector = new Mock<IMonsterSkillSelector>();

        var strategy = new AssassinStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillAvailable_PrioritizesDamageOverSpeedDebuff()
    {
        var damageSkill = new DummyAttackSkill { Power = 140 };
        var debuffSkill = CreateDebuffSkill(StatType.Speed);

        var selector = new FakeSkillSelector(damageSkill: damageSkill, debuffSkill: debuffSkill);
        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(140M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Player Speed debuffs
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoHigherPriorityAction_UsesSpeedDebuff()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Speed);

        var strategy = new AssassinStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = CreateMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(monster, debuffSkill.LastCaster);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    public void ExecuteAttack_OffensiveStatReductionAvailable_DoesNotActivateDebuff(StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);

        var strategy = new AssassinStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = CreateMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    // -------------------------------------------------------
    // Healing and ally support restrictions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(10)]
    [DataRow(25)]
    [DataRow(50)]
    [DataRow(100)]
    public void ExecuteAttack_SelfHealingAvailable_IgnoresHealingRegardlessOfHealth(int health)
    {
        var healingSkill = CreateHealingSkill();

        var strategy = new AssassinStrategy(new FakeSkillSelector(healingSkill: healingSkill));

        var monster = CreateMonster(health);
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void ExecuteAttack_CriticallyInjuredAlly_IgnoresAllyHealing(TargetType targetType)
    {
        var healingSkill = CreateHealingSkill(targetType);
        var ally = new DummyMonster { CurrentHealth = 1 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsFalse(healingSkill.Activated);
        Assert.AreEqual(1, ally.CurrentHealth);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack, TargetType.SingleAlly)]
    [DataRow(StatType.Magic, TargetType.SingleAlly)]
    [DataRow(StatType.Defense, TargetType.SingleAlly)]
    [DataRow(StatType.Resistance, TargetType.SingleAlly)]
    [DataRow(StatType.Speed, TargetType.SingleAlly)]
    [DataRow(StatType.Attack, TargetType.AllAllies)]
    [DataRow(StatType.Speed, TargetType.AllAllies)]
    public void ExecuteAttack_AllyBuffAvailable_DoesNotActivateBuff(StatType stat, TargetType targetType)
    {
        var buffSkill = CreateBuffSkill(stat, targetType);
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_CriticalHealthAndInjuredAllies_DoesNotRequestHealingOrAllySupport()
    {
        var monster = CreateMonster(1);
        var player = CreatePlayer();
        var ally = new DummyMonster { CurrentHealth = 1 };

        var selector = new Mock<IMonsterSkillSelector>();

        var strategy = new AssassinStrategy(selector.Object);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        selector.Verify(s => s.GetHealingSkill(It.IsAny<IMonster>(), It.IsAny<decimal>()), Times.Never);

        selector.Verify(s => s.GetAllyHealingSkill(It.IsAny<MonsterCombatContext>(), It.IsAny<decimal>()), Times.Never);

        selector.Verify(s => s.GetAllyBuffSkill(
            It.IsAny<MonsterCombatContext>(),
            It.IsAny<StatType?>(),
            It.IsAny<TargetType?>(),
            It.IsAny<int>()), Times.Never);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Complete action priority chain
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    public void ExecuteAttack_VaryingAvailableActions_FollowsCompletePriorityChain(int expectedPriority)
    {
        var finishingSkill = new DummyAttackSkill { Power = 200 };
        var mitigationDebuff = CreateDebuffSkill(StatType.Defense);
        var offensiveBuff = CreateBuffSkill(StatType.Attack);
        var speedBuff = CreateBuffSkill(StatType.Speed);
        var damageSkill = new DummyAttackSkill { Power = 140 };
        var speedDebuff = CreateDebuffSkill(StatType.Speed);

        var monster = CreateMonster();

        var player = CreatePlayer(expectedPriority switch
        {
            1 => 100,
            2 => 150,
            _ => 500
        });

        var context = CreateCombatContext(monster, player);

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.CanBasicAttackDefeatTarget(monster, player, ExpectedMultiplier))
            .Returns(expectedPriority == 1);

        if (expectedPriority <= 2)
        {
            selector.Setup(s => s.GetFinishingDamageSkill(monster, player))
                .Returns(finishingSkill);
        }

        if (expectedPriority <= 3)
        {
            selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Defense))
                .Returns(mitigationDebuff);
        }

        if (expectedPriority <= 4)
        {
            selector.Setup(s => s.GetBuffSkill(monster, StatType.Attack))
                .Returns(offensiveBuff);
        }

        if (expectedPriority <= 5)
        {
            selector.Setup(s => s.GetBuffSkill(monster, StatType.Speed))
                .Returns(speedBuff);
        }

        if (expectedPriority <= 6)
        {
            selector.Setup(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier))
                .Returns(damageSkill);
        }

        if (expectedPriority <= 7)
        {
            selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Speed))
                .Returns(speedDebuff);
        }

        var strategy = new AssassinStrategy(selector.Object);

        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(expectedPriority == 2, finishingSkill.Activated);
        Assert.AreEqual(expectedPriority == 3, mitigationDebuff.Activated);
        Assert.AreEqual(expectedPriority == 4, offensiveBuff.Activated);
        Assert.AreEqual(expectedPriority == 5, speedBuff.Activated);
        Assert.AreEqual(expectedPriority == 6, damageSkill.Activated);
        Assert.AreEqual(expectedPriority == 7, speedDebuff.Activated);

        var totalActivations = finishingSkill.ActivationCount
                               + mitigationDebuff.ActivationCount
                               + offensiveBuff.ActivationCount
                               + speedBuff.ActivationCount
                               + damageSkill.ActivationCount
                               + speedDebuff.ActivationCount;

        Assert.AreEqual(expectedPriority is 1 or 8 ? 0 : 1, totalActivations);

        var expectedDamage = expectedPriority switch
        {
            2 => 200,
            6 => 140,
            _ => ExpectedBasicDamage
        };

        Assert.AreEqual(expectedDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.AreEqual(expectedPriority is 1 or 2, result.TargetDied);

        Skill? expectedSkill = expectedPriority switch
        {
            2 => finishingSkill,
            3 => mitigationDebuff,
            4 => offensiveBuff,
            5 => speedBuff,
            6 => damageSkill,
            7 => speedDebuff,
            _ => null
        };

        if (expectedSkill == null)
        {
            Assert.IsNull(result.SkillResult);
        }
        else
        {
            Assert.IsNotNull(result.SkillResult);
            Assert.AreSame(expectedSkill, result.SkillResult.Skill);
        }
    }

    // -------------------------------------------------------
    // Basic attack fallback
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoSkillsAvailable_PerformsEnhancedBasicAttack()
    {
        var strategy = new AssassinStrategy(new FakeSkillSelector());

        var monster = CreateMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(10)]
    [DataRow(20)]
    [DataRow(33)]
    [DataRow(50)]
    [DataRow(75)]
    [DataRow(100)]
    [DataRow(200)]
    public void ExecuteAttack_VaryingAttackPower_AppliesExpectedMultiplier(int attackPower)
    {
        var strategy = new AssassinStrategy(new FakeSkillSelector());

        var monster = CreateMonster();
        monster.AttackPower = attackPower;

        var player = CreatePlayer();

        var expectedDamage = (int)Math.Round(attackPower * ExpectedMultiplier, MidpointRounding.AwayFromZero);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(attackPower * ExpectedMultiplier, player.DamageTaken);
        Assert.AreEqual((long)expectedDamage, player.FinalStandardDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(20)]
    [DataRow(50)]
    [DataRow(75)]
    [DataRow(100)]
    public void ExecuteAttack_NoSkillsAvailable_MultiplierDoesNotDependOnHealth(int health)
    {
        var strategy = new AssassinStrategy(new FakeSkillSelector());

        var monster = CreateMonster(health);
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OnlyUltimateAndBossSkillAvailable_PerformsBasicAttack()
    {
        var ultimateSkill = new DummyUltimateSkill();
        var bossSkill = new DummyBossSkill();

        var selector = new FakeSkillSelector(ultimateSkill: ultimateSkill, bossSkill: bossSkill);
        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(ultimateSkill.Activated);
        Assert.IsFalse(bossSkill.Activated);

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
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
        var strategy = new AssassinStrategy(new FakeSkillSelector());

        var monster = CreateMonster();
        monster.AttackElement = element;
        monster.ElementalPower = 10;

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(10M, player.ElementalDamageTaken);
        Assert.AreEqual(element, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NeutralBasicAttack_HasNoElementalDamage()
    {
        var strategy = new AssassinStrategy(new FakeSkillSelector());

        var monster = CreateMonster();
        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.IsNull(player.ElementDealt);
    }

    [TestMethod]
    public void ExecuteAttack_FinishingBasicAttack_PreservesElementalDamage()
    {
        var selector = new FakeSkillSelector(canBasicAttackDefeatTarget: true);
        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        monster.AttackElement = ElementType.Fire;
        monster.ElementalPower = 10;

        var player = CreatePlayer(120);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(10M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Fire, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsTrue(result.TargetDied);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_SelfBuffSelected_FollowUpAttackIncludesElementalDamage(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);

        var strategy = new AssassinStrategy(new FakeSkillSelector(buffSkill: buffSkill));

        var monster = CreateMonster();
        monster.AttackElement = ElementType.Ice;
        monster.ElementalPower = 8;

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(8M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Ice, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_DebuffSelected_FollowUpAttackIncludesElementalDamage(StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);

        var strategy = new AssassinStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = CreateMonster();
        monster.AttackElement = ElementType.Lightning;
        monster.ElementalPower = 6;

        var player = CreatePlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(6M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Lightning, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Active effect interactions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(5, 0)]
    [DataRow(10, 0)]
    [DataRow(20, 10)]
    public void ExecuteAttack_CorruptedEffect_AppliesAfterAssassinMultiplier(int elementalPower, int expectedElementalDamage)
    {
        var strategy = new AssassinStrategy(new FakeSkillSelector());

        var monster = CreateMonster();
        monster.AttackElement = ElementType.Fire;
        monster.ElementalPower = elementalPower;

        var player = CreatePlayer();

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 10,
            duration: 3,
            sourceCaster: monster);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(105M, player.DamageTaken);
        Assert.AreEqual((decimal)expectedElementalDamage, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);

        if (expectedElementalDamage == 0)
            Assert.IsNull(player.ElementDealt);
        else
            Assert.AreEqual(ElementType.Fire, player.ElementDealt);
    }

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 20, 138)]
    [DataRow(SupportEffectType.Boost, 200, 230)]
    [DataRow(SupportEffectType.Reduce, 20, 92)]
    [DataRow(SupportEffectType.Reduce, 200, 46)]
    public void ExecuteAttack_ActiveAttackModifier_UsesCappedEffectiveAttack(SupportEffectType effectType, int power, int expectedDamage)
    {
        var strategy = new AssassinStrategy(new FakeSkillSelector());

        var monster = CreateMonster();
        var player = CreatePlayer();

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
            sourceCaster: effectType == SupportEffectType.Boost ? monster : player,
            sourceSkill: skill);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual((decimal)power, effect.Power);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_ActiveSpeedBoost_DoesNotDirectlyIncreaseBasicDamage()
    {
        var strategy = new AssassinStrategy(new FakeSkillSelector());

        var monster = CreateMonster();
        monster.AggressionLevel = 50;

        var player = CreatePlayer();

        var speedBuff = CreateBuffSkill(StatType.Speed);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(speedBuff),
            power: 20,
            duration: 3,
            sourceCaster: monster,
            sourceSkill: speedBuff);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(70M, monster.GetStat(StatType.Speed));
        Assert.AreEqual(ExpectedBasicDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_ActiveAttackBoost_FinishingSkillUsesEffectiveAttack()
    {
        var finishingSkill = new DummyAttackSkill { Power = 200 };

        var strategy = new AssassinStrategy(new FakeSkillSelector(finishingDamageSkill: finishingSkill));

        var monster = CreateMonster();
        var player = CreatePlayer(200);

        var buffSkill = CreateBuffSkill(StatType.Attack);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(buffSkill),
            power: 20,
            duration: 3,
            sourceCaster: monster,
            sourceSkill: buffSkill);

        monster.ActiveEffectManager.Register(effect);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(finishingSkill.Activated);
        Assert.AreEqual(240M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsTrue(result.TargetDied);
    }

    // -------------------------------------------------------
    // Attack resolution
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NonLethalBasicAttack_PreservesTargetDiedFalse()
    {
        var strategy = new AssassinStrategy(new FakeSkillSelector());

        var monster = CreateMonster();
        var player = CreatePlayer(200);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(85, player.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalBasicAttack_PreservesTargetDied()
    {
        var strategy = new AssassinStrategy(new FakeSkillSelector(canBasicAttackDefeatTarget: true));

        var monster = CreateMonster();
        var player = CreatePlayer((int)ExpectedBasicDamage);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalFinishingSkill_PreservesTargetDiedAndSkillResult()
    {
        var finishingSkill = new DummyAttackSkill { Power = 200 };

        var strategy = new AssassinStrategy(new FakeSkillSelector(finishingDamageSkill: finishingSkill));

        var monster = CreateMonster();
        var player = CreatePlayer(200);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(finishingSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(finishingSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_LethalSupportFollowUp_PreservesTargetDiedAndSkillResult()
    {
        var debuffSkill = CreateDebuffSkill(StatType.Defense);

        var strategy = new AssassinStrategy(new FakeSkillSelector(debuffSkill: debuffSkill));

        var monster = CreateMonster();
        var player = CreatePlayer(100);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(debuffSkill, result.SkillResult.Skill);
    }

    // -------------------------------------------------------
    // Repeated execution and finishing opportunities
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_TargetBecomesVulnerable_ReevaluatesFinishingOpportunity()
    {
        var monster = CreateMonster();
        var player = CreatePlayer(200);

        var damageSkill = new DummyAttackSkill { Power = 140 };

        var selector = new Mock<IMonsterSkillSelector>();

        selector.Setup(s => s.CanBasicAttackDefeatTarget(monster, player, ExpectedMultiplier))
            .Returns(() => player.CurrentHealth <= ExpectedBasicDamage);

        selector.Setup(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier))
            .Returns(damageSkill);

        var strategy = new AssassinStrategy(selector.Object);

        var context = CreateCombatContext(monster, player);

        var firstResult = strategy.ExecuteAttack(context);

        Assert.IsFalse(firstResult.TargetDied);
        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(60, player.CurrentHealth);
        Assert.AreEqual(140M, player.DamageTaken);

        var secondResult = strategy.ExecuteAttack(context);

        Assert.IsTrue(secondResult.TargetDied);
        Assert.IsNull(secondResult.SkillResult);

        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreEqual(255M, player.DamageTaken);
        Assert.AreEqual(2, player.AttackCount);

        selector.Verify(s => s.CanBasicAttackDefeatTarget(monster, player, ExpectedMultiplier), Times.Exactly(2));
        selector.Verify(s => s.GetHighestDamageSkill(monster, player, ExpectedMultiplier), Times.Once);
    }

    [TestMethod]
    public void ExecuteAttack_FinishingSkillNoLongerSelected_FallsBackToRegularDamageSkill()
    {
        var finishingSkill = new DummyAttackSkill { Power = 200 };
        var damageSkill = new DummyAttackSkill { Power = 140 };

        var selector = new FakeSkillSelector(
            finishingDamageSkill: finishingSkill,
            damageSkill: damageSkill);

        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();

        var firstPlayer = CreatePlayer(150);
        var secondPlayer = CreatePlayer();

        var firstResult = strategy.ExecuteAttack(CreateCombatContext(monster, firstPlayer));

        Assert.IsTrue(firstResult.TargetDied);

        selector.FinishingDamageSkill = null;

        var secondResult = strategy.ExecuteAttack(CreateCombatContext(monster, secondPlayer));

        Assert.AreEqual(1, finishingSkill.ActivationCount);
        Assert.AreEqual(1, damageSkill.ActivationCount);

        Assert.AreEqual(200M, firstPlayer.DamageTaken);
        Assert.AreEqual(140M, secondPlayer.DamageTaken);

        Assert.AreEqual(1, firstPlayer.AttackCount);
        Assert.AreEqual(1, secondPlayer.AttackCount);

        Assert.IsNotNull(secondResult.SkillResult);
        Assert.AreSame(damageSkill, secondResult.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_AvailableActionsChange_ReevaluatesPrioritiesEachTurn()
    {
        var mitigationDebuff = CreateDebuffSkill(StatType.Defense);
        var offensiveBuff = CreateBuffSkill(StatType.Attack);
        var damageSkill = new DummyAttackSkill { Power = 140 };
        var speedDebuff = CreateDebuffSkill(StatType.Speed);

        var selector = new FakeSkillSelector(
            debuffSkill: mitigationDebuff,
            buffSkill: offensiveBuff,
            damageSkill: damageSkill);

        var strategy = new AssassinStrategy(selector);

        var monster = CreateMonster();
        var player = CreatePlayer();

        player.MaxHealth = 1000;
        player.CurrentHealth = 1000;

        var context = CreateCombatContext(monster, player);

        strategy.ExecuteAttack(context);

        selector.DebuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.BuffSkill = null;
        strategy.ExecuteAttack(context);

        selector.DamageSkill = null;
        selector.DebuffSkill = speedDebuff;
        strategy.ExecuteAttack(context);

        selector.DebuffSkill = null;
        var result = strategy.ExecuteAttack(context);

        Assert.AreEqual(1, mitigationDebuff.ActivationCount);
        Assert.AreEqual(1, offensiveBuff.ActivationCount);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreEqual(1, speedDebuff.ActivationCount);

        // Mitigation debuff follow-up: 115
        // Offensive buff follow-up: 115
        // Damage skill: 140
        // Speed debuff follow-up: 115
        // Basic attack: 115
        Assert.AreEqual(600M, player.DamageTaken);
        Assert.AreEqual(5, player.AttackCount);
        Assert.AreEqual(400, player.CurrentHealth);
        Assert.IsNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(95, false, 95)]
    [DataRow(96, true, 180)]
    public void ExecuteAttack_RealSelector_RespectsMitigatedFinishingThreshold(int health, bool usesSkill, int expectedDamage)
    {
        var skill = CreateReadyDamageSkill(200);
        var monster = CreateMonster();
        monster.Skills.Add(skill);
        var player = CreateCombatPlayer(health, defense: 20M);

        var result = new AssassinStrategy(new MonsterSkillSelector()).ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedDamage, result.FinalStandardDamage);
        Assert.AreEqual(health - expectedDamage, player.CurrentHealth);
        Assert.IsTrue(result.TargetDied);
        Assert.AreEqual(usesSkill, skill.IsOnCooldown);
        if (usesSkill)
            Assert.AreSame(skill, result.SkillResult!.Skill);
        else
            Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_RealSelector_RoundedBasicDamageCanFinishTargetWithoutConsumingSkill()
    {
        var skill = CreateReadyDamageSkill(200);
        var monster = CreateMonster();
        monster.AttackPower = 50M;
        monster.Skills.Add(skill);
        var player = CreateCombatPlayer(58);

        var result = new AssassinStrategy(new MonsterSkillSelector()).ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(57.5M, result.IncomingStandardDamage);
        Assert.AreEqual(58, result.FinalStandardDamage);
        Assert.AreEqual(0, player.CurrentHealth);
        Assert.IsTrue(result.TargetDied);
        Assert.IsNull(result.SkillResult);
        Assert.IsFalse(skill.IsOnCooldown);
    }

    [TestMethod]
    public void ExecuteAttack_DefeatedTarget_SkipsFinishingSelection()
    {
        var monster = CreateMonster();
        var player = CreatePlayer(0);
        var selector = new Mock<IMonsterSkillSelector>();

        new AssassinStrategy(selector.Object).ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.CanBasicAttackDefeatTarget(It.IsAny<IMonster>(), It.IsAny<IPlayer>(), It.IsAny<decimal>()), Times.Never);
        selector.Verify(s => s.GetFinishingDamageSkill(It.IsAny<IMonster>(), It.IsAny<IPlayer>()), Times.Never);
    }

    [TestMethod]
    public void ExecuteAttack_RealSelector_PredictedLethalBasicAttackCanStillBeDodged()
    {
        var skill = CreateReadyDamageSkill(200);
        var monster = CreateMonster();
        monster.Skills.Add(skill);
        var player = CreateCombatPlayer(100, dodgeRoll: 0);
        player.DodgeChance = 0.2M;

        var result = new AssassinStrategy(new MonsterSkillSelector()).ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(result.IsDodged);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(115M, result.IncomingStandardDamage);
        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.IsNull(result.SkillResult);
        Assert.IsFalse(skill.IsOnCooldown);
    }

    [TestMethod]
    public void ExecuteAttack_HybridPreferredMitigationDebuffUnavailable_UsesSecondaryStat()
    {
        var monster = CreateMonster(damageType: DamageType.Hybrid);
        var player = CreateCombatPlayer(defense: 40M);
        player.Archetype.ResistanceBonus = 20M;
        var selector = new Mock<IMonsterSkillSelector>();
        var debuff = CreateDebuffSkill(StatType.Resistance);
        selector.Setup(s => s.GetDebuffSkill(monster, player, StatType.Resistance)).Returns(debuff);

        var result = new AssassinStrategy(selector.Object).ExecuteAttack(CreateCombatContext(monster, player));

        selector.Verify(s => s.GetDebuffSkill(monster, player, StatType.Defense), Times.Once);
        selector.Verify(s => s.GetDebuffSkill(monster, player, StatType.Resistance), Times.Once);
        Assert.AreSame(debuff, result.SkillResult!.Skill);
        Assert.IsTrue(debuff.Activated);
        Assert.AreEqual(95, result.FinalStandardDamage);
    }

    private static Player CreateCombatPlayer(int health = 500, decimal defense = 0M, double dodgeRoll = 0.99)
    {
        var random = new Mock<IRandomProvider>();
        random.Setup(r => r.NextDouble()).Returns(dodgeRoll);
        return new Player(random.Object)
        {
            Name = "Combat Target",
            CurrentHealth = health,
            MaxHealth = health,
            DodgeChance = 0M,
            Archetype = new Archetype { DefenseBonus = defense }
        };
    }

    private static MartialSkill CreateReadyDamageSkill(int power)
    {
        return new MartialSkill
        {
            Name = "Power Strike", Power = power, RequiredLevel = 1,
            DamageType = DamageType.Martial, TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Basic, Cooldown = 3, ElapsedTime = 3
        };
    }
}