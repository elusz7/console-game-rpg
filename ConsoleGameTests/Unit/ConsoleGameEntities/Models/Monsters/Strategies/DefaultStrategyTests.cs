using ConsoleGameEntities.Interfaces;
using Moq;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Skills;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters.Strategies;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters.Strategies;

[TestClass]
public class DefaultStrategyTests
{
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

    private static DummySupportSkill CreateBuffSkill(StatType stat = StatType.Attack, TargetType target = TargetType.Self)
    {
        return new DummySupportSkill
        {
            StatAffected = stat,
            SupportEffect = SupportEffectType.Boost,
            TargetType = target
        };
    }

    private static DummySupportSkill CreateDebuffSkill(StatType stat = StatType.Defense)
    {
        return new DummySupportSkill
        {
            StatAffected = stat,
            SupportEffect = SupportEffectType.Reduce,
            TargetType = TargetType.SingleEnemy
        };
    }

    // -------------------------------------------------------
    // Constructor and argument validation
    // -------------------------------------------------------

    [TestMethod]
    public void Constructor_NullSkillSelector_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new DefaultStrategy(null!));
    }

    [TestMethod]
    public void Constructor_Parameterless_CreatesUsableStrategy()
    {
        var strategy = new DefaultStrategy();
        var monster = new DummyMonster();
        var player = new DummyPlayer { Archetype = new Archetype() };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsNotNull(result);
        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NullContext_ThrowsArgumentNullException()
    {
        var strategy = new DefaultStrategy(new FakeSkillSelector());

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(null!));
    }

    [TestMethod]
    public void ExecuteAttack_NullCaster_ThrowsArgumentNullException()
    {
        var strategy = new DefaultStrategy(new FakeSkillSelector());
        var player = new DummyPlayer();
        var context = CreateCombatContext(null!, player);

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(context));

        Assert.AreEqual(0, player.AttackCount);
        Assert.AreEqual(0M, player.DamageTaken);
    }

    [TestMethod]
    public void ExecuteAttack_NullTarget_ThrowsArgumentNullException()
    {
        var strategy = new DefaultStrategy(new FakeSkillSelector());
        var monster = new DummyMonster();
        var context = CreateCombatContext(monster, null!);

        var originalHealth = monster.CurrentHealth;
        var originalActionCount = monster.ActionItems.Count;

        Assert.ThrowsException<ArgumentNullException>(() => strategy.ExecuteAttack(context));

        Assert.AreEqual(originalHealth, monster.CurrentHealth);
        Assert.AreEqual(originalActionCount, monster.ActionItems.Count);
    }

    // -------------------------------------------------------
    // Self-healing
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_LowHealth_UsesSelfHealingSkill()
    {
        var healingSkill = CreateHealingSkill();
        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 30 };
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.IsNull(healingSkill.LastSingleTarget);
        Assert.AreEqual(0, healingSkill.LastMultipleTargets.Count);

        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNotNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(20, true)]
    [DataRow(32, true)]
    [DataRow(33, true)]
    [DataRow(34, false)]
    [DataRow(50, false)]
    [DataRow(75, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_SelfHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(expectedHealing ? 1 : 0, healingSkill.ActivationCount);
        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(65, true)]
    [DataRow(66, true)]
    [DataRow(67, false)]
    public void ExecuteAttack_SelfHealingThreshold_UsesMaximumHealth(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill();
        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster
        {
            MaxHealth = 200,
            CurrentHealth = health
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_LowHealthButNoHealingSkill_FallsBackToBuff()
    {
        var buffSkill = CreateBuffSkill();
        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = 20 };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Ally healing
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_CriticallyInjuredAlly_UsesAllyHealingSkill()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = 20 };

        var selection = new SupportSkillSelection(healingSkill, [ally], 25);
        var selector = new FakeSkillSelector(allyHealingSkill: selection);
        var strategy = new DefaultStrategy(selector);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.AreSame(ally, healingSkill.LastSingleTarget);
        Assert.AreEqual(0, healingSkill.LastMultipleTargets.Count);

        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNotNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_CriticallyInjuredAllies_UsesGroupHealingSkill()
    {
        var healingSkill = CreateHealingSkill(TargetType.AllAllies);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var first = new DummyMonster { CurrentHealth = 20 };
        var second = new DummyMonster { CurrentHealth = 40 };

        var selection = new SupportSkillSelection(healingSkill, [first, second], 50);
        var selector = new FakeSkillSelector(allyHealingSkill: selection);
        var strategy = new DefaultStrategy(selector);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreSame(monster, healingSkill.LastCaster);
        Assert.IsNull(healingSkill.LastSingleTarget);
        Assert.AreEqual(2, healingSkill.LastMultipleTargets.Count);

        Assert.AreSame(first, healingSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, healingSkill.LastMultipleTargets[1]);

        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNotNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(29, true)]
    [DataRow(30, true)]
    [DataRow(31, false)]
    [DataRow(40, false)]
    [DataRow(50, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_CriticalAllyHealingThreshold_ControlsPriority(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill();

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = health };

        var selection = new SupportSkillSelection(healingSkill, [ally], 25);

        var selector = new FakeSkillSelector(
            buffSkill: buffSkill,
            allyHealingSkill: selection);

        var strategy = new DefaultStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(!expectedHealing, buffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Self-buffs
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_BuffAvailable_UsesSelfBuff()
    {
        var buffSkill = CreateBuffSkill();
        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.IsNull(buffSkill.LastSingleTarget);

        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNotNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(20)]
    [DataRow(33)]
    [DataRow(34)]
    [DataRow(50)]
    [DataRow(75)]
    [DataRow(100)]
    public void ExecuteAttack_NoHealingAvailable_BuffHasNoHealthRestriction(int health)
    {
        var buffSkill = CreateBuffSkill();
        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster { CurrentHealth = health };
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_SelectedSelfBuff_ActivatesRegardlessOfAffectedStat(StatType stat)
    {
        var buffSkill = CreateBuffSkill(stat);
        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Player debuffs
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_DebuffAvailable_TargetsPlayer()
    {
        var debuffSkill = CreateDebuffSkill();
        var selector = new FakeSkillSelector(debuffSkill: debuffSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(1, debuffSkill.ActivationCount);
        Assert.AreSame(monster, debuffSkill.LastCaster);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);
        Assert.AreEqual(0, debuffSkill.LastMultipleTargets.Count);

        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNotNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ExecuteAttack_SelectedDebuff_TargetsPlayerRegardlessOfAffectedStat(StatType stat)
    {
        var debuffSkill = CreateDebuffSkill(stat);
        var selector = new FakeSkillSelector(debuffSkill: debuffSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreSame(player, debuffSkill.LastSingleTarget);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // General ally support
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoHigherPrioritySupport_UsesSingleAllyBuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster();

        var selection = new SupportSkillSelection(buffSkill, [ally], 75);
        var selector = new FakeSkillSelector(allyBuffSkill: selection);
        var strategy = new DefaultStrategy(selector);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.AreSame(ally, buffSkill.LastSingleTarget);
        Assert.AreEqual(0, buffSkill.LastMultipleTargets.Count);

        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNotNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_NoHigherPrioritySupport_UsesGroupAllyBuff()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.AllAllies);

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var first = new DummyMonster();
        var second = new DummyMonster();

        var selection = new SupportSkillSelection(buffSkill, [first, second], 150);
        var selector = new FakeSkillSelector(allyBuffSkill: selection);
        var strategy = new DefaultStrategy(selector);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player, first, second));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, buffSkill.ActivationCount);
        Assert.AreSame(monster, buffSkill.LastCaster);
        Assert.IsNull(buffSkill.LastSingleTarget);
        Assert.AreEqual(2, buffSkill.LastMultipleTargets.Count);

        Assert.AreSame(first, buffSkill.LastMultipleTargets[0]);
        Assert.AreSame(second, buffSkill.LastMultipleTargets[1]);

        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNotNull(result.SkillResult);
    }

    [DataTestMethod]
    [DataRow(31, true)]
    [DataRow(40, true)]
    [DataRow(49, true)]
    [DataRow(50, true)]
    [DataRow(51, false)]
    [DataRow(75, false)]
    [DataRow(100, false)]
    public void ExecuteAttack_GeneralAllyHealingThreshold_UsesExpectedBehavior(int health, bool expectedHealing)
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = health };

        var selection = new SupportSkillSelection(healingSkill, [ally], 25);
        var selector = new FakeSkillSelector(allyHealingSkill: selection);
        var strategy = new DefaultStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.AreEqual(expectedHealing, healingSkill.Activated);
        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_GeneralAllyHealingAvailable_PrioritizesHealingOverAllyBuff()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = 40 };

        var healingSelection = new SupportSkillSelection(healingSkill, [ally], 25);
        var buffSelection = new SupportSkillSelection(buffSkill, [ally], 75);

        var selector = new FakeSkillSelector(
            allyBuffSkill: buffSelection,
            allyHealingSkill: healingSelection);

        var strategy = new DefaultStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealingThresholdNotMet_FallsBackToAllyBuff()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = 75 };

        var healingSelection = new SupportSkillSelection(healingSkill, [ally], 25);
        var buffSelection = new SupportSkillSelection(buffSkill, [ally], 75);

        var selector = new FakeSkillSelector(
            allyBuffSkill: buffSelection,
            allyHealingSkill: healingSelection);

        var strategy = new DefaultStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsFalse(healingSkill.Activated);
        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Action priority and short-circuiting
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_AllActionTypesAvailable_PrioritizesSelfHealing()
    {
        var healingSkill = CreateHealingSkill();
        var allyHealingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill();
        var debuffSkill = CreateDebuffSkill();
        var allyBuffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();

        var monster = new DummyMonster { CurrentHealth = 20 };
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = 10 };

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            debuffSkill: debuffSkill,
            healingSkill: healingSkill,
            buffSkill: buffSkill,
            allyBuffSkill: new SupportSkillSelection(allyBuffSkill, [ally], 75),
            allyHealingSkill: new SupportSkillSelection(allyHealingSkill, [ally], 25));

        var strategy = new DefaultStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(allyHealingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.IsFalse(allyBuffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);

        Assert.AreEqual(1, healingSkill.ActivationCount);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_CriticalAllyHealingAvailable_PrioritizesItOverOtherSupport()
    {
        var allyHealingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var buffSkill = CreateBuffSkill();
        var debuffSkill = CreateDebuffSkill();
        var allyBuffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            debuffSkill: debuffSkill,
            buffSkill: buffSkill,
            allyBuffSkill: new SupportSkillSelection(allyBuffSkill, [ally], 75),
            allyHealingSkill: new SupportSkillSelection(allyHealingSkill, [ally], 25));

        var strategy = new DefaultStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(allyHealingSkill.Activated);
        Assert.IsFalse(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.IsFalse(allyBuffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);

        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelfBuffAvailable_PrioritizesItOverDebuffAndAllySupport()
    {
        var buffSkill = CreateBuffSkill();
        var debuffSkill = CreateDebuffSkill();
        var allyBuffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var allyHealingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = 40 };

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            debuffSkill: debuffSkill,
            buffSkill: buffSkill,
            allyBuffSkill: new SupportSkillSelection(allyBuffSkill, [ally], 75),
            allyHealingSkill: new SupportSkillSelection(allyHealingSkill, [ally], 25));

        var strategy = new DefaultStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(debuffSkill.Activated);
        Assert.IsFalse(allyBuffSkill.Activated);
        Assert.IsFalse(allyHealingSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);

        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_DebuffAvailable_PrioritizesItOverGeneralAllySupport()
    {
        var debuffSkill = CreateDebuffSkill();
        var allyBuffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var allyHealingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = 40 };

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            debuffSkill: debuffSkill,
            allyBuffSkill: new SupportSkillSelection(allyBuffSkill, [ally], 75),
            allyHealingSkill: new SupportSkillSelection(allyHealingSkill, [ally], 25));

        var strategy = new DefaultStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.IsFalse(allyBuffSkill.Activated);
        Assert.IsFalse(allyHealingSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);

        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_GeneralAllyHealingAvailable_PrioritizesItOverDamageSkill()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = 40 };

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new DefaultStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyBuffAvailable_PrioritizesItOverDamageSkill()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);
        var damageSkill = new DummyAttackSkill();

        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new DefaultStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SupportSelected_DoesNotEvaluateDamageSkill()
    {
        var buffSkill = CreateBuffSkill();
        var damageSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(
            damageSkill: damageSkill,
            buffSkill: buffSkill);

        var strategy = new DefaultStrategy(selector);
        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsFalse(damageSkill.Activated);
        Assert.IsNull(selector.LastBasicAttackMultiplier);
    }

    // -------------------------------------------------------
    // Damage skills and basic attacks
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_NoSupportAvailable_UsesDamageSkill()
    {
        var damageSkill = new DummyAttackSkill();
        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var expectedDamage = damageSkill.CalculateDamagePower(monster);

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(1, damageSkill.ActivationCount);
        Assert.AreSame(monster, damageSkill.LastCaster);
        Assert.AreSame(player, damageSkill.LastTarget);

        Assert.AreEqual(expectedDamage, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNotNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkillActivated_DoesNotPerformAdditionalBasicAttack()
    {
        var damageSkill = new DummyAttackSkill();
        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster(ElementType.Fire, 10);
        var player = new DummyPlayer();

        var expectedDamage = damageSkill.CalculateDamagePower(monster);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(damageSkill.Activated);
        Assert.AreEqual(expectedDamage, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NoSkillsAvailable_PerformsBasicAttack()
    {
        var selector = new FakeSkillSelector();
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSelection_UsesDefaultBasicAttackMultiplier()
    {
        var selector = new FakeSkillSelector();
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsNotNull(selector.LastBasicAttackMultiplier);
        Assert.AreEqual(1.0M, selector.LastBasicAttackMultiplier.Value, 0.0001M);
    }

    [TestMethod]
    public void ExecuteAttack_OnlyUltimateAvailable_DoesNotActivateUltimate()
    {
        var ultimateSkill = new DummyUltimateSkill();
        var selector = new FakeSkillSelector(ultimateSkill: ultimateSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(ultimateSkill.Activated);
        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OnlyBossSkillAvailable_DoesNotActivateBossSkill()
    {
        var bossSkill = new DummyBossSkill();
        var selector = new FakeSkillSelector(bossSkill: bossSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(bossSkill.Activated);
        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_OnlyFinishingSkillAvailable_DoesNotUseAssassinSelection()
    {
        var finishingSkill = new DummyAttackSkill();

        var selector = new FakeSkillSelector(
            finishingDamageSkill: finishingSkill,
            canBasicAttackDefeatTarget: true);

        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 20 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsFalse(finishingSkill.Activated);
        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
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
    public void ExecuteAttack_BasicAttack_PreservesElementalDamage(ElementType element)
    {
        var strategy = new DefaultStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(element, 5);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(5M, player.ElementalDamageTaken);
        Assert.AreEqual(element, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_NeutralBasicAttack_HasNoElementalDamage()
    {
        var strategy = new DefaultStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.IsNull(player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(20)]
    public void ExecuteAttack_BasicAttack_PreservesConfiguredElementalPower(int elementalPower)
    {
        var strategy = new DefaultStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(ElementType.Fire, elementalPower);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(elementalPower, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Fire, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelfHealing_FollowUpAttackIncludesElementalDamage()
    {
        var healingSkill = CreateHealingSkill();
        var selector = new FakeSkillSelector(healingSkill: healingSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster(ElementType.Nature, 7)
        {
            CurrentHealth = 20
        };

        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(7M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Nature, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_SelfBuff_FollowUpAttackIncludesElementalDamage()
    {
        var buffSkill = CreateBuffSkill();
        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster(ElementType.Ice, 4);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(4M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Ice, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_Debuff_FollowUpAttackIncludesElementalDamage()
    {
        var debuffSkill = CreateDebuffSkill();
        var selector = new FakeSkillSelector(debuffSkill: debuffSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster(ElementType.Lightning, 6);
        var player = new DummyPlayer();

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(debuffSkill.Activated);
        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(6M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Lightning, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyBuff_FollowUpAttackIncludesElementalDamage()
    {
        var buffSkill = CreateBuffSkill(StatType.Defense, TargetType.SingleAlly);

        var monster = new DummyMonster(ElementType.Radiance, 8);
        var player = new DummyPlayer();
        var ally = new DummyMonster();

        var selector = new FakeSkillSelector(
            allyBuffSkill: new SupportSkillSelection(buffSkill, [ally], 75));

        var strategy = new DefaultStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(buffSkill.Activated);
        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(8M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Radiance, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_AllyHealing_FollowUpAttackIncludesElementalDamage()
    {
        var healingSkill = CreateHealingSkill(TargetType.SingleAlly);

        var monster = new DummyMonster(ElementType.Nature, 8);
        var player = new DummyPlayer();
        var ally = new DummyMonster { CurrentHealth = 20 };

        var selector = new FakeSkillSelector(
            allyHealingSkill: new SupportSkillSelection(healingSkill, [ally], 25));

        var strategy = new DefaultStrategy(selector);

        strategy.ExecuteAttack(CreateCombatContext(monster, player, ally));

        Assert.IsTrue(healingSkill.Activated);
        Assert.AreEqual(monster.AttackPower, player.DamageTaken);
        Assert.AreEqual(8M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Nature, player.ElementDealt);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Active effect interaction
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_CorruptedEffect_ReducesBasicAttackDamage()
    {
        var strategy = new DefaultStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 10,
            duration: 3,
            sourceCaster: monster);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(monster.AttackPower - 10, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_CorruptedEffect_ReducesStandardAndElementalDamage()
    {
        var strategy = new DefaultStrategy(new FakeSkillSelector());

        var monster = new DummyMonster(ElementType.Fire, 20);
        var player = new DummyPlayer();

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 10,
            duration: 3,
            sourceCaster: monster);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(monster.AttackPower - 10, player.DamageTaken);
        Assert.AreEqual(10M, player.ElementalDamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_ActiveAttackBoost_UsesEffectiveAttackStat()
    {
        var strategy = new DefaultStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var buffSkill = CreateBuffSkill();

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(buffSkill),
            power: 20,
            duration: 3,
            sourceCaster: monster,
            sourceSkill: buffSkill);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(monster.AttackPower + 20, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_ActiveAttackReduction_UsesEffectiveAttackStat()
    {
        var strategy = new DefaultStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var debuffSkill = CreateDebuffSkill(StatType.Attack);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(debuffSkill),
            power: 20,
            duration: 3,
            sourceCaster: player,
            sourceSkill: debuffSkill);

        monster.ActiveEffectManager.Register(effect);

        strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(monster.AttackPower - 20, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
    }

    // -------------------------------------------------------
    // Attack resolution results
    // -------------------------------------------------------

    [TestMethod]
    public void ExecuteAttack_SupportSkill_ReturnsAssociatedSkillResult()
    {
        var buffSkill = CreateBuffSkill();
        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
        Assert.IsFalse(result.TargetDied);
    }

    [TestMethod]
    public void ExecuteAttack_DamageSkill_ReturnsAssociatedSkillResult()
    {
        var damageSkill = new DummyAttackSkill();
        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer();

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_LethalBasicAttack_PreservesTargetDied()
    {
        var strategy = new DefaultStrategy(new FakeSkillSelector());

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 20 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ExecuteAttack_LethalDamageSkill_PreservesTargetDiedAndSkillResult()
    {
        var damageSkill = new DummyAttackSkill();
        var selector = new FakeSkillSelector(damageSkill: damageSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 20 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(damageSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_LethalSupportFollowUp_PreservesTargetDiedAndSkillResult()
    {
        var buffSkill = CreateBuffSkill();
        var selector = new FakeSkillSelector(buffSkill: buffSkill);
        var strategy = new DefaultStrategy(selector);

        var monster = new DummyMonster();
        var player = new DummyPlayer { CurrentHealth = 20 };

        var result = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.IsTrue(buffSkill.Activated);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(player.CurrentHealth <= 0);
        Assert.AreEqual(1, player.AttackCount);
        Assert.IsNotNull(result.SkillResult);
        Assert.AreSame(buffSkill, result.SkillResult.Skill);
    }

    [TestMethod]
    public void ExecuteAttack_CriticalHealth_PassesExactMissingHealthToSelector()
    {
        var selector = new FakeSkillSelector(healingSkill: CreateHealingSkill());
        var monster = new DummyMonster { MaxHealth = 301, CurrentHealth = 99 };

        new DefaultStrategy(selector).ExecuteAttack(CreateCombatContext(monster, new DummyPlayer()));

        Assert.AreEqual(202M, selector.LastDesiredHealingPower!.Value);
    }

    [TestMethod]
    public void ExecuteAttack_RealSelector_ActivatesHealingAndConsumesCooldown()
    {
        var skill = new SupportSkill
        {
            Name = "Heal", RequiredLevel = 1, Power = 25, StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost, TargetType = TargetType.Self,
            SkillCategory = SkillCategory.Support, Cooldown = 5, ElapsedTime = 5
        };
        var monster = new DummyMonster { CurrentHealth = 20, Skills = [skill] };
        var player = new DummyPlayer { Archetype = new Archetype() };

        var result = new DefaultStrategy().ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(45, monster.CurrentHealth);
        Assert.IsTrue(skill.IsOnCooldown);
        Assert.AreEqual(1, player.AttackCount);
        Assert.AreSame(skill, result.SkillResult!.Skill);
        Assert.AreEqual(1, result.SkillResult.SupportResults.Count);
        Assert.AreEqual(25L, result.SkillResult.TotalHealingRestored);
    }

    [TestMethod]
    public void ExecuteAttack_RealSelector_ActivatesBuffBeforeBasicAttack()
    {
        var skill = new SupportSkill
        {
            Name = "Strengthen", RequiredLevel = 1, Power = 50, StatAffected = StatType.Attack,
            SupportEffect = SupportEffectType.Boost, TargetType = TargetType.Self,
            SkillCategory = SkillCategory.Support, Duration = 2, Cooldown = 5, ElapsedTime = 5
        };
        var monster = new DummyMonster { Skills = [skill] };
        var player = new DummyPlayer { Archetype = new Archetype() };

        var result = new DefaultStrategy().ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(75M, monster.GetStat(StatType.Attack));
        Assert.AreEqual(75M, player.DamageTaken);
        Assert.AreEqual(1, player.AttackCount);
        Assert.AreSame(skill, result.SkillResult!.Skill);
        Assert.IsTrue(skill.IsOnCooldown);
        Assert.AreEqual(1, monster.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void ExecuteAttack_RealSelector_DoesNotReuseSkillOnCooldown()
    {
        var skill = new SupportSkill
        {
            Name = "Heal", RequiredLevel = 1, Power = 10, StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost, TargetType = TargetType.Self,
            SkillCategory = SkillCategory.Support, Cooldown = 5, ElapsedTime = 5
        };
        var monster = new DummyMonster { CurrentHealth = 10, Skills = [skill] };
        var player = new DummyPlayer { CurrentHealth = 500, MaxHealth = 500, Archetype = new Archetype() };
        var strategy = new DefaultStrategy();

        var first = strategy.ExecuteAttack(CreateCombatContext(monster, player));
        var second = strategy.ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreSame(skill, first.SkillResult!.Skill);
        Assert.IsNull(second.SkillResult);
        Assert.AreEqual(20, monster.CurrentHealth);
        Assert.AreEqual(2, player.AttackCount);
        Assert.IsTrue(skill.IsOnCooldown);
    }

    [TestMethod]
    public void ExecuteAttack_FractionalBasicDamage_PreservesIncomingPrecision()
    {
        var monster = new DummyMonster { AttackPower = 50.5M };
        var player = new DummyPlayer();

        var result = new DefaultStrategy(new FakeSkillSelector()).ExecuteAttack(CreateCombatContext(monster, player));

        Assert.AreEqual(50.5M, result.IncomingStandardDamage);
        Assert.AreEqual(51, result.FinalStandardDamage);
        Assert.AreEqual(49, player.CurrentHealth);
        Assert.AreEqual(1, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(2)]
    public void ExecuteAttack_DamageSkillReturnsUnexpectedResultCount_ThrowsWithoutFallback(int count)
    {
        var skill = new InvalidResultSkill(count);
        var monster = new DummyMonster();
        var player = new DummyPlayer();
        var strategy = new DefaultStrategy(new FakeSkillSelector(damageSkill: skill));

        Assert.ThrowsException<InvalidOperationException>(() => strategy.ExecuteAttack(CreateCombatContext(monster, player)));

        Assert.AreEqual(1, skill.Calls);
        Assert.AreEqual(0, player.AttackCount);
    }

    [TestMethod]
    public void ExecuteAttack_UnsupportedSelfSupportTarget_ThrowsWithoutBasicAttack()
    {
        var skill = CreateBuffSkill(target: TargetType.AllAllies);
        var strategy = new DefaultStrategy(new FakeSkillSelector(buffSkill: skill));
        var player = new DummyPlayer();

        Assert.ThrowsException<InvalidOperationException>(() => strategy.ExecuteAttack(CreateCombatContext(new DummyMonster(), player)));

        Assert.IsFalse(skill.Activated);
        Assert.AreEqual(0, player.AttackCount);
    }

    [DataTestMethod]
    [DataRow(TargetType.SingleAlly, 0)]
    [DataRow(TargetType.SingleAlly, 2)]
    [DataRow(TargetType.AllAllies, 0)]
    public void ExecuteAttack_InvalidAllySelection_ThrowsWithoutActivation(TargetType target, int count)
    {
        var skill = CreateBuffSkill(target: target);
        var allies = Enumerable.Range(0, count).Select(_ => new DummyMonster()).ToArray();
        var selection = new SupportSkillSelection(skill, allies, 10M);
        var player = new DummyPlayer();
        var context = CreateCombatContext(new DummyMonster(), player, allies);
        var selector = new Mock<IMonsterSkillSelector>();
        selector.Setup(x => x.GetBestAllySupportSkill(context, null, 0.50M)).Returns(selection);
        var strategy = new DefaultStrategy(selector.Object);

        Assert.ThrowsException<InvalidOperationException>(() => strategy.ExecuteAttack(context));

        Assert.IsFalse(skill.Activated);
        Assert.AreEqual(0, player.AttackCount);
    }

    private sealed class InvalidResultSkill(int count) : DummyAttackSkill
    {
        public int Calls { get; private set; }

        public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
        {
            Calls++;
            var result = new AttackResolutionResult(10M, 10, DamageType.Martial, 0M, 0, null, false, false);
            return new SkillResolutionResult(this, Enumerable.Repeat(result, count).ToArray());
        }
    }
}