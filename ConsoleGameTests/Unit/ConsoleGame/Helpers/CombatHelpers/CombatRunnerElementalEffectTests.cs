using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers;

[TestClass]
public class CombatRunnerElementalEffectTests
{
    private static readonly ElementType[] Elements =
    [
        ElementType.Fire,
        ElementType.Ice,
        ElementType.Lightning,
        ElementType.Nature,
        ElementType.Radiance,
        ElementType.Abyssal
    ];

    private static Monster CreateMonster()
    {
        return new Monster
        {
            Name = "Effect Test Monster",
            Level = 1,
            AttackPower = 10,
            DefensePower = 5,
            Resistance = 3,
            AggressionLevel = 10,
            MaxHealth = 200,
            CurrentHealth = 200,
            DodgeChance = 0,
            DamageType = DamageType.Martial
        };
    }

    private static ActiveEffect CreateDot(ElementType element, decimal power, int duration, ITargetable? caster = null)
    {
        return new ActiveEffect(
            ActiveEffectType.ElementalDamageOverTime,
            new ElementalDamageOverTimeEffectKey(element),
            power,
            duration,
            sourceCaster: caster ?? Mock.Of<ITargetable>());
    }

    private static ActiveEffect CreateStatus(
        ElementalStatusEffectType status,
        int power,
        int duration,
        ITargetable? caster = null)
    {
        return new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(status),
            power,
            duration,
            sourceCaster: caster ?? Mock.Of<ITargetable>());
    }

    [DataTestMethod]
    [DataRow(ElementType.Fire)]
    [DataRow(ElementType.Ice)]
    [DataRow(ElementType.Lightning)]
    [DataRow(ElementType.Nature)]
    [DataRow(ElementType.Radiance)]
    [DataRow(ElementType.Abyssal)]
    public void CombatRunner_ElementalDoT_ResilienceAppliesToAllElements(ElementType element)
    {
        var target = CreateMonster();
        target.Resilience = element;
        var effect = CreateDot(element, 12, 2);
        target.ActiveEffectManager.Register(effect);

        var result = target.ActiveEffectManager.ProcessDoTTicks(target);

        Assert.AreEqual(200, target.CurrentHealth, $"{element} resilience should negate its DoT.");
        var tick = result.EffectResults.Single();
        Assert.AreEqual(0, tick.FinalDamage);
        Assert.AreEqual(element, tick.Element);
        Assert.AreEqual(12M, tick.InitialDamage);
        Assert.AreEqual(0M, tick.MitigatedDamage);
        Assert.AreEqual(12M, result.TotalDamagePrevented);
        Assert.AreEqual(0L, result.TotalActualHealthRemoved);
        Assert.AreEqual(1, result.ZeroDamageTicks);
        Assert.AreEqual(0, result.DamagingTicks);
        Assert.AreEqual<long?>(effect.EffectId, tick.EffectId);
        Assert.AreEqual<int?>(2, tick.RemainingDurationBefore);
        Assert.AreEqual<int?>(1, tick.RemainingDurationAfter);
        Assert.AreEqual<int?>(200, tick.TargetHealthBefore);
        Assert.AreEqual<int?>(200, tick.TargetHealthAfter);
        Assert.IsFalse(result.TargetDied);
    }

    [DataTestMethod]
    [DataRow(ElementType.Fire)]
    [DataRow(ElementType.Ice)]
    [DataRow(ElementType.Lightning)]
    [DataRow(ElementType.Nature)]
    [DataRow(ElementType.Radiance)]
    [DataRow(ElementType.Abyssal)]
    public void CombatRunner_ElementalDoT_VulnerabilityAppliesToAllElements(ElementType element)
    {
        var target = CreateMonster();
        target.Vulnerability = element;
        target.ActiveEffectManager.Register(CreateDot(element, 10, 2));

        var result = target.ActiveEffectManager.ProcessDoTTicks(target);

        Assert.AreEqual(185, target.CurrentHealth, $"{element} vulnerability should increase its DoT by 50%.");
        var tick = result.EffectResults.Single();
        Assert.AreEqual(15, tick.FinalDamage);
        Assert.AreEqual(10M, tick.InitialDamage);
        Assert.AreEqual(15M, tick.MitigatedDamage);
        Assert.AreEqual(5M, result.TotalDamageAmplified);
        Assert.AreEqual(15L, result.TotalActualHealthRemoved);
        Assert.AreEqual(1, result.DamagingTicks);
        Assert.IsTrue(result.HasCompleteHealthAccounting);
        Assert.AreEqual<int?>(200, tick.TargetHealthBefore);
        Assert.AreEqual<int?>(185, tick.TargetHealthAfter);
        Assert.IsFalse(result.TargetDied);
    }

    [TestMethod]
    public void CombatRunner_ElementalDoT_RefreshPreservesOriginalDurationRules()
    {
        var target = CreateMonster();
        var manager = target.ActiveEffectManager;
        var originalCaster = CreateMonster();
        var strongerCaster = CreateMonster();
        var original = CreateDot(ElementType.Fire, 10, 5, originalCaster);
        manager.Register(original);
        var originalId = original.EffectId;
        manager.ProcessDoTTicks(target);
        Assert.AreEqual(4, original.RemainingDuration);

        var stronger = CreateDot(ElementType.Fire, 15, 3, strongerCaster);
        var strengthened = manager.Register(stronger);
        Assert.AreEqual(RegistrationStatus.Strengthened, strengthened.Registration);
        Assert.AreEqual(15M, original.Power);
        Assert.AreEqual(3, original.Duration);
        Assert.AreEqual(3, original.RemainingDuration);
        Assert.AreSame(strongerCaster, original.SourceCaster);
        Assert.AreEqual(originalId, original.EffectId);
        Assert.AreSame(original, strengthened.Effect);

        var strengthenedTick = manager.ProcessDoTTicks(target).EffectResults.Single();
        Assert.AreSame(strongerCaster, strengthenedTick.SourceCaster);
        Assert.AreEqual(2, original.RemainingDuration);

        var equal = CreateDot(ElementType.Fire, 15, 6, originalCaster);
        var refreshed = manager.Register(equal);
        Assert.AreEqual(RegistrationStatus.Refreshed, refreshed.Registration);
        Assert.AreEqual(15M, original.Power);
        Assert.AreEqual(6, original.Duration);
        Assert.AreEqual(6, original.RemainingDuration);

        Assert.AreSame(strongerCaster, original.SourceCaster);
        Assert.AreEqual(originalId, original.EffectId);

        var weaker = CreateDot(ElementType.Fire, 8, 9, originalCaster);
        var rejected = manager.Register(weaker);
        Assert.AreEqual(RegistrationStatus.RejectedWeaker, rejected.Registration);
        Assert.AreEqual(15M, original.Power);
        Assert.AreEqual(6, original.RemainingDuration);
        Assert.AreSame(strongerCaster, original.SourceCaster);
        Assert.AreEqual(originalId, original.EffectId);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
    }

    [TestMethod]
    public void CombatRunner_ElementalDoT_DifferentElementsCoexist()
    {
        var target = CreateMonster();
        var manager = target.ActiveEffectManager;
        var effects = Elements.Select(element => CreateDot(element, 5, 3)).ToList();

        foreach (var effect in effects)
            manager.Register(effect);

        Assert.AreEqual(Elements.Length, manager.ActiveEffects.Count);
        CollectionAssert.AreEquivalent(
            Elements,
            manager.ActiveEffects
                .Select(effect => ((ElementalDamageOverTimeEffectKey)effect.EffectIdentityKey).Element)
                .ToArray());

        var tick = manager.ProcessDoTTicks(target);
        Assert.AreEqual(Elements.Length, tick.ProcessedEffects.Count);
        Assert.AreEqual(Elements.Length, tick.EffectResults.Count);
        Assert.AreEqual(200 - (Elements.Length * 5), target.CurrentHealth);
        Assert.AreEqual(30M, tick.TotalInitialDamage);
        Assert.AreEqual(30L, tick.TotalFinalDamage);
        Assert.AreEqual(30L, tick.TotalActualHealthRemoved);
        Assert.IsTrue(tick.HasCompleteHealthAccounting);
        Assert.IsTrue(effects.All(effect => effect.RemainingDuration == 2));
    }

    [TestMethod]
    public void CombatRunner_ElementalStatus_RefreshDoesNotDuplicateEffect()
    {
        var manager = new ActiveEffectManager();
        var original = CreateStatus(ElementalStatusEffectType.Charred, 3, 2);
        manager.Register(original);
        manager.TickTurnBased();

        var refreshed = manager.Register(CreateStatus(ElementalStatusEffectType.Charred, 5, 4));

        Assert.AreEqual(RegistrationStatus.Strengthened, refreshed.Registration);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
        Assert.AreSame(original, manager.ActiveEffects.Single());
        Assert.AreEqual(5M, original.Power);
        Assert.AreEqual(4, original.RemainingDuration);
        Assert.AreEqual(-5M, manager.GetStatModifier(StatType.Defense, 10));
    }

    [TestMethod]
    public void CombatRunner_ElementalStatus_ExpirationRestoresBaseStats()
    {
        var monster = CreateMonster();
        var baseDefense = monster.GetStat(StatType.Defense);
        var baseResistance = monster.GetStat(StatType.Resistance);
        var baseSpeed = monster.GetStat(StatType.Speed);

        monster.ActiveEffectManager.Register(CreateStatus(ElementalStatusEffectType.Charred, 4, 1));
        monster.ActiveEffectManager.Register(CreateStatus(ElementalStatusEffectType.Shocked, 3, 1));
        monster.ActiveEffectManager.Register(CreateStatus(ElementalStatusEffectType.Snared, 2, 1));

        Assert.AreEqual(baseDefense - 4, monster.GetStat(StatType.Defense));
        Assert.AreEqual(baseResistance - 3, monster.GetStat(StatType.Resistance));
        Assert.AreEqual(baseSpeed - 2, monster.GetStat(StatType.Speed));

        var tick = monster.ActiveEffectManager.TickTurnBased();

        Assert.AreEqual(3, tick.ExpiredEffects.Count);
        Assert.AreEqual(baseDefense, monster.GetStat(StatType.Defense));
        Assert.AreEqual(baseResistance, monster.GetStat(StatType.Resistance));
        Assert.AreEqual(baseSpeed, monster.GetStat(StatType.Speed));
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
    }

    private static Player CreatePlayer(int health = 100, int speed = 20)
    {
        var player = new Player
        {
            Name = "Cleanup Test Player",
            Level = 1,
            CurrentHealth = health,
            MaxHealth = 100,
            DodgeChance = 0,
            Archetype = new Archetype(10)
            {
                Name = "Cleanup Archetype",
                ArchetypeType = ArchetypeType.Martial,
                Speed = speed,
                Skills = []
            },
            Inventory = new Inventory { Items = [] }
        };
        player.Inventory.Player = player;
        return player;
    }

    private static CombatHelper CreateCombatHelper(IInputManager input, IOutputManager output)
    {
        var equipmentHelper = new EquipmentHelper(input, output, NullLogger<EquipmentHelper>.Instance);
        var consumableHelper = new CombatConsumableHelper(input, output, NullLogger<CombatConsumableHelper>.Instance);
        var itemHelper = new CombatItemHelper(equipmentHelper, consumableHelper);
        var coordinator = new CombatRoundCoordinator(new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance), NullLogger<CombatRoundCoordinator>.Instance, NullLogger<DamageResolver>.Instance);
        return new CombatHelper(input, output, itemHelper, coordinator,
            new CombatDisplayHelper(new CombatActionDisplayHelper(output), new CombatMenuDisplayHelper(output)),
            new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance), NullLogger<CombatHelper>.Instance);
    }

    [TestMethod]
    public void CombatRunner_ElementalStatus_DeathCleanupRemovesEffects()
    {
        var player = CreatePlayer(health: 1, speed: 0);
        player.ActiveEffectManager.Register(CreateStatus(ElementalStatusEffectType.Charred, 4, 3));
        player.ActiveEffectManager.Register(CreateDot(ElementType.Fire, 5, 3));

        var monster = new LethalTestMonster
        {
            Name = "Lethal Test Monster",
            Level = 1,
            AttackPower = 100,
            DefensePower = 1,
            Resistance = 1,
            AggressionLevel = 100,
            MaxHealth = 100,
            CurrentHealth = 100,
            DodgeChance = 0,
            DamageType = DamageType.Martial
        };
        monster.ActiveEffectManager.Register(CreateStatus(ElementalStatusEffectType.Shocked, 2, 3));

        var input = new Mock<IInputManager>(MockBehavior.Strict);
        var output = new Mock<IOutputManager>();
        var combat = CreateCombatHelper(input.Object, output.Object);

        combat.CombatRunner(player, [monster]);

        Assert.AreEqual(0, player.CurrentHealth);
        Assert.AreEqual(100, monster.CurrentHealth, "The surviving monster should also be cleaned up.");
        Assert.AreEqual(1, monster.AttackCount);
        input.VerifyNoOtherCalls();
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count,
            "Player elemental effects should be cleared when the player dies.");
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count,
            "Combatant effects should be cleared when combat ends due to player death.");
    }

    [TestMethod]
    public void CombatRunner_ElementalDoT_ReportsMitigationRoundingAndLethalOverkill()
    {
        var target = CreateMonster();
        target.CurrentHealth = 6;
        target.Resilience = ElementType.Fire;
        target.Vulnerability = ElementType.Ice;
        var fire = CreateDot(ElementType.Fire, 12, 1);
        var ice = CreateDot(ElementType.Ice, 5, 2);
        var lightning = CreateDot(ElementType.Lightning, 10, 3);
        target.ActiveEffectManager.Register(fire);
        target.ActiveEffectManager.Register(ice);
        target.ActiveEffectManager.Register(lightning);

        var result = target.ActiveEffectManager.ProcessDoTTicks(target);

        Assert.AreEqual(2, result.TickCount);
        Assert.AreEqual(1, result.ZeroDamageTicks);
        Assert.AreEqual(1, result.DamagingTicks);
        Assert.AreEqual(17M, result.TotalInitialDamage);
        Assert.AreEqual(7.5M, result.TotalMitigatedDamage);
        Assert.AreEqual(12M, result.TotalDamagePrevented);
        Assert.AreEqual(2.5M, result.TotalDamageAmplified);
        Assert.AreEqual(0.5M, result.TotalRoundingAdjustment);
        Assert.AreEqual(8L, result.TotalFinalDamage);
        Assert.AreEqual(6L, result.TotalActualHealthRemoved);
        Assert.AreEqual(2L, result.TotalOverkill);
        Assert.AreEqual(-2, target.CurrentHealth);
        Assert.IsTrue(result.HasCompleteHealthAccounting);
        Assert.IsTrue(result.TargetDied);
        Assert.IsNotNull(result.LethalTick);
        Assert.AreEqual(ElementType.Ice, result.LethalTick.Element);
        Assert.AreEqual<int?>(6, result.LethalTick.TargetHealthBefore);
        Assert.AreEqual<int?>(-2, result.LethalTick.TargetHealthAfter);
        Assert.AreSame(fire, result.ExpiredEffects.Single());
        Assert.AreEqual(1, ice.RemainingDuration);
        Assert.AreEqual(3, lightning.RemainingDuration, "Effects after a lethal tick must not advance.");
        Assert.AreEqual(2, target.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void CombatRunner_ElementalDoT_PlayerArmorRuneMitigatesOnlyMatchingElement()
    {
        var player = CreatePlayer();
        var armor = new Armor { Name = "Fire Resistant Armor", Durability = 10 };
        var rune = new ArmorRune { Name = "Fire Rune", Element = ElementType.Fire, Power = 3, Rarity = RarityLevel.Common };
        var inventoryRune = new InventoryRune { Rune = rune, Tier = 2, Quantity = 1 };
        armor.EquipRune(new EquippedRune { InventoryRune = inventoryRune, Tier = 2 });
        player.Equipment.Add(armor);
        player.ActiveEffectManager.Register(CreateDot(ElementType.Fire, 8, 2));
        player.ActiveEffectManager.Register(CreateDot(ElementType.Ice, 8, 2));

        var result = player.ActiveEffectManager.ProcessDoTTicks(player);

        Assert.AreEqual(3, result.EffectResults.Single(tick => tick.Element == ElementType.Fire).FinalDamage);
        Assert.AreEqual(8, result.EffectResults.Single(tick => tick.Element == ElementType.Ice).FinalDamage);
        Assert.AreEqual(5M, result.TotalDamagePrevented);
        Assert.AreEqual(11L, result.TotalActualHealthRemoved);
        Assert.AreEqual(89, player.CurrentHealth);
    }

    [TestMethod]
    public void CombatRunner_ElementalStatus_TurnAdvancementDoesNotDecrementDoT()
    {
        var monster = CreateMonster();
        var dot = CreateDot(ElementType.Fire, 5, 2);
        var status = CreateStatus(ElementalStatusEffectType.Charred, 2, 1);
        monster.ActiveEffectManager.Register(dot);
        monster.ActiveEffectManager.Register(status);

        var damage = monster.ActiveEffectManager.ProcessDoTTicks(monster);

        Assert.AreEqual(1, dot.RemainingDuration);
        Assert.AreEqual(1, status.RemainingDuration);
        Assert.AreEqual(195, monster.CurrentHealth);
        Assert.AreEqual(3M, monster.GetStat(StatType.Defense));
        Assert.AreEqual(1, damage.TickCount);

        var turn = monster.ActiveEffectManager.TickTurnBased();

        Assert.AreSame(status, turn.ExpiredEffects.Single());
        Assert.AreEqual(1, dot.RemainingDuration);
        Assert.AreEqual(5M, monster.GetStat(StatType.Defense));
        Assert.AreSame(dot, monster.ActiveEffectManager.ActiveEffects.Single());
    }

    [TestMethod]
    public void CombatRunner_DeadCasterCleanup_PreservesElementalEffectsOnSurvivors()
    {
        var player = CreatePlayer();
        var defeated = CreateMonster();
        defeated.CurrentHealth = 0;
        var survivor = CreateMonster();
        var playerDot = CreateDot(ElementType.Fire, 5, 3, defeated);
        var survivorStatus = CreateStatus(ElementalStatusEffectType.Shocked, 2, 3, defeated);
        player.ActiveEffectManager.Register(playerDot);
        survivor.ActiveEffectManager.Register(survivorStatus);
        defeated.ActiveEffectManager.Register(CreateDot(ElementType.Ice, 3, 2, player));
        var support = new SupportSkill { Name = "Defense Boost", StatAffected = StatType.Defense, SupportEffect = SupportEffectType.Boost, TargetType = TargetType.Self, SkillCategory = SkillCategory.Support };
        player.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(support), 3, 3, sourceCaster: defeated, sourceSkill: support));
        survivor.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(support), 3, 3, sourceCaster: defeated, sourceSkill: support));

        CombatCleanUp.CleanupDeadMonster(defeated, player, [defeated, survivor]);

        Assert.AreEqual(0, defeated.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreSame(playerDot, player.ActiveEffectManager.ActiveEffects.Single());
        Assert.AreSame(survivorStatus, survivor.ActiveEffectManager.ActiveEffects.Single());
        Assert.AreSame(defeated, playerDot.SourceCaster);
        Assert.AreSame(defeated, survivorStatus.SourceCaster);
        Assert.AreEqual(3, playerDot.RemainingDuration);
        Assert.AreEqual(3, survivorStatus.RemainingDuration);
    }

    [TestMethod]
    public void CombatRunner_LastMonsterKilledByDoT_ClearsAllEncounterEffects()
    {
        var player = CreatePlayer(speed: 20);
        var monster = CreateMonster();
        monster.CurrentHealth = 5;

        player.ActiveEffectManager.Register(CreateStatus(ElementalStatusEffectType.Frozen, 2, 3, monster));
        monster.ActiveEffectManager.Register(CreateStatus(ElementalStatusEffectType.Charred, 2, 3, player));
        monster.ActiveEffectManager.Register(CreateDot(ElementType.Fire, 5, 3, player));

        var input = new Mock<IInputManager>(MockBehavior.Strict);
        var output = new Mock<IOutputManager>();

        input.Setup(x => x.ReadMenuChoice(3, false)).Returns(3);

        var combat = CreateCombatHelper(input.Object, output.Object);

        combat.CombatRunner(player, [monster]);

        Assert.AreEqual(0, monster.CurrentHealth);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);

        input.Verify(x => x.ReadMenuChoice(3, false), Times.Once);
        input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CombatRunner_PlayerKilledByDoT_ClearsBothCombatantsEffectsWithoutPrompt()
    {
        var player = CreatePlayer(health: 5, speed: 20);
        var monster = CreateMonster();
        player.ActiveEffectManager.Register(CreateDot(ElementType.Fire, 5, 3, monster));
        player.ActiveEffectManager.Register(CreateStatus(ElementalStatusEffectType.Frozen, 2, 3, monster));
        monster.ActiveEffectManager.Register(CreateStatus(ElementalStatusEffectType.Charred, 2, 3, player));
        var input = new Mock<IInputManager>(MockBehavior.Strict);
        var output = new Mock<IOutputManager>();
        var combat = CreateCombatHelper(input.Object, output.Object);

        combat.CombatRunner(player, [monster]);

        Assert.AreEqual(0, player.CurrentHealth);
        Assert.AreEqual(200, monster.CurrentHealth);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
        input.VerifyNoOtherCalls();
    }

    private sealed class LethalTestMonster : Monster
    {
        public int AttackCount { get; private set; }

        public override AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies)
        {
            AttackCount++;
            var damage = target.CurrentHealth;
            target.CurrentHealth = 0;

            return new AttackResolutionResult(damage, damage, DamageType.Martial, 0, 0, null, false, false) { TargetDied = true };
        }
    }
}