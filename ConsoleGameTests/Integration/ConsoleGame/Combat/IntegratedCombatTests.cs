    using ConsoleGame.Helpers;
    using ConsoleGame.Helpers.CombatHelpers;
    using ConsoleGame.Managers.Interfaces;
    using ConsoleGameEntities.Helpers;
    using ConsoleGameEntities.Interfaces;
    using ConsoleGameEntities.Interfaces.Capabilities;
    using ConsoleGameEntities.Models.Combat;
    using ConsoleGameEntities.Models.Combat.ActiveEffects;
    using ConsoleGameEntities.Models.PlayableCharacters;
    using ConsoleGameEntities.Models.Items;
    using ConsoleGameEntities.Models.Monsters;
    using ConsoleGameEntities.Models.Monsters.Strategies;
    using ConsoleGameEntities.Models.Skills;
    using Moq;
    using static ConsoleGameEntities.Models.Enums.ModelEnums;
    using Microsoft.Extensions.Logging.Abstractions;

    namespace ConsoleGameTests.Integration.ConsoleGame.Combat;

    /// <summary>
    /// End-to-end combat integration tests that exercise CombatHelper.CombatRunner from entry to exit.
    /// Uses real combat services and domain entities with deterministic random providers.
    /// Input, output, and selected combatant behavior are controlled through test doubles.
    /// </summary>
    [TestClass]
    public class IntegratedCombatTests
    {
        private sealed class FixedRandomProvider(double value = 0.99) : IRandomProvider
        {
            public double NextDouble() => value;

            public int Next() => (int)value;

            public int Next(int maxValue) => (int)(value * maxValue);

            public int Next(int minValue, int maxValue) => minValue + (int)(value * (maxValue - minValue));
        }

        // ---------------------------------------------------------------------------
        // Concrete (non-mocked) IInputManager implementation
        // ---------------------------------------------------------------------------

        private sealed class QueueInputManager(
            IEnumerable<int>? intQueue = null,
            IEnumerable<string>? stringQueue = null,
            IEnumerable<Item?>? itemQueue = null,
            IEnumerable<object>? selectorQueue = null)
            : IInputManager
        {
            private readonly Queue<int> _intQueue = new(intQueue ?? Array.Empty<int>());
            private readonly Queue<string> _stringQueue = new(stringQueue ?? Array.Empty<string>());
            private readonly Queue<Item?> _itemQueue = new(itemQueue ?? Array.Empty<Item?>());
            private readonly Queue<object> _selectorQueue = new(selectorQueue ?? Array.Empty<object>());

            public ConsoleKeyInfo ReadKey() => default;
            public string ReadString(string prompt, string[]? validation = null) => _stringQueue.Dequeue();

            public int ReadMenuChoice(int maxValue, bool allowBack = false) => DequeueInt();
            public int ReadBoundedInt(string prompt, int min, int max = int.MaxValue) => DequeueInt();
            public decimal ReadBoundedDecimal(string prompt, decimal min, decimal max = decimal.MaxValue) => 0m;
            public int? ReadSelection(string prompt, int count)
            {
                if (count == 0) return null;
                int choice = DequeueInt();
                return choice is 0 or -1 ? null : choice;
            }
            public string? ReadOptionalString(string prompt, string[]? validation = null)
            {
                var value = _stringQueue.Dequeue();
                return string.Equals(value, "/cancel", StringComparison.OrdinalIgnoreCase) ? null : value;
            }
            public T? GetOptionalEnumChoice<T>(string prompt) where T : struct, Enum
            {
                var values = Enum.GetValues<T>();
                int? choice = ReadSelection(prompt, values.Length);
                return choice.HasValue ? values[choice.Value - 1] : null;
            }

            public Action<int>? OnIntDequeued { get; init; }

            public T? Selector<T>(List<T> items, Func<T, string> displayTextSelector, string prompt,
                Func<T, ConsoleColor>? colorSelector = null)
            {
                if (typeof(T) == typeof(Item))
                    return (T)(object)(_itemQueue.Dequeue() ?? throw new InvalidOperationException("No item in queue"));

                if (_selectorQueue.TryDequeue(out var obj) && obj is T typed)
                    return typed;

                return items.Count > 0 ? items[0] : default;
            }

            public T? Viewer<T>(List<T> items, Func<T, string> displayTextSelector, string prompt,
                Func<T, ConsoleColor>? colorSelector = null)
            {
                return items.Count > 0 ? items[0] : default;
            }

            public Item? SelectItem(string prompt, List<Item> items, string? purpose = null)
            {
                return _itemQueue.Dequeue();
            }

            public bool LoopAgain(string action) => true;
            public bool ConfirmAction(string action)
            {
                if (!_stringQueue.TryDequeue(out var response))
                    throw new AssertFailedException($"Unexpected confirmation request: {action}");

                return response.ToLowerInvariant() switch
                {
                    "y" => true,
                    "n" => false,
                    _ => throw new AssertFailedException($"Invalid scripted confirmation: {response}")
                };
            }
            public T GetEnumChoice<T>(string prompt) where T : Enum => default!;
            public int DisplayEditMenu(List<string> properties) => 0;

            private int DequeueInt()
            {
                if (_intQueue.Count == 0)
                    throw new InvalidOperationException("No more integers in input queue.");

                var value = _intQueue.Dequeue();
                OnIntDequeued?.Invoke(value);
                return value;
            }
        }

        // ---------------------------------------------------------------------------
        // Concrete (non-mocked) IOutputManager implementation
        // ---------------------------------------------------------------------------

        private sealed class CaptureOutputManager : IOutputManager
        {
            public List<string> WrittenLines { get; } = new();

            public void Clear()
            {
            }

            public void Display()
            {
            }

            public void Write(string message, ConsoleColor color = ConsoleColor.White)
            {
            }

            public void WriteLine(string message, ConsoleColor color = ConsoleColor.White)
            {
                WrittenLines.Add(message);
            }

            public void WriteLine()
            {
            }
        }

        // ---------------------------------------------------------------------------
        // Helper: No-op monster skill selector (returns null for everything)
        // ---------------------------------------------------------------------------

        private sealed class EmptySkillSelector : MonsterSkillSelector
        {
            public override Skill? GetHighestDamageSkill(IMonster monster, IPlayer target, decimal basicAttackMultiplier = 1M) => null;

            public override BossSkill? GetStrongestBossSkill(IMonster monster, IPlayer target) => null;

            public override SupportSkill? GetDebuffSkill(IMonster monster, IPlayer target, StatType? affectedStat = null) => null;

            public override SupportSkill? GetHealingSkill(IMonster monster, decimal desiredHealingPower) => null;

            public override SupportSkill? GetBuffSkill(IMonster monster, StatType? affectedStat = null) => null;

            public override List<SupportSkill> GetSupportSkills(IMonster monster) => [];

            public override UltimateSkill? GetUltimateSkill(IMonster monster, IPlayer target) => null;

            public override SupportSkillSelection? GetAllyHealingSkill(MonsterCombatContext context, decimal healthThreshold = 1M) => null;

            public override SupportSkillSelection? GetAllyBuffSkill(MonsterCombatContext context, StatType? affectedStat = null, TargetType? targetType = null, int minimumTargets = 1) => null;

            public override SupportSkillSelection? GetBestAllySupportSkill(MonsterCombatContext context, StatType? affectedStat = null, decimal healingThreshold = 1M) => null;

            public override Skill? GetFinishingDamageSkill(IMonster monster, IPlayer target) => null;

            public override bool CanBasicAttackDefeatTarget(IMonster monster, IPlayer target, decimal basicAttackMultiplier = 1M) => false;
        }

        // ---------------------------------------------------------------------------
        // Helper: Monster that ends combat after its first attack (sets own health to 0)
        // ---------------------------------------------------------------------------
        private class EndingCombatMonster() : Monster(new FixedRandomProvider())
        {
            public int HealthAtScheduledTurn { get; private set; }

            public override AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies)
            {
                HealthAtScheduledTurn = CurrentHealth;
                CurrentHealth = 0;

                return new AttackResolutionResult(0, 0, DamageType.Martial, 0, 0, null, false, false);
            }
        }

        private sealed class EffectObservingMonster : EndingCombatMonster
        {
            public int AttackCount { get; private set; }

            public Action<Player>? OnAttack { get; set; }

            // Keep this monster alive until the specified attack.
            public int KillAfterAttack { get; init; } = 1;

            public override AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies)
            {
                AttackCount++;

                OnAttack?.Invoke((Player)target);

                var result = base.Attack(target, []);

                if (AttackCount < KillAfterAttack)
                    CurrentHealth = MaxHealth;

                return result;
            }
        }

        private sealed class ObservingBossMonster(IMonsterSkillSelector skillSelector)
            : BossMonster(skillSelector, new FixedRandomProvider())
        {
            public Action? OnPhaseTransition { get; set; }

            public List<int> MaxHealthAtAttack { get; } = [];

            public List<AttackResolutionResult> AttackResults { get; } = [];

            public override AttackResolutionResult TakeDamage(AttackDamage attack)
            {
                var previousMaxHealth = MaxHealth;
                var result = base.TakeDamage(attack);

                if (MaxHealth != previousMaxHealth)
                    OnPhaseTransition?.Invoke();

                return result;
            }

            public override AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies)
            {
                MaxHealthAtAttack.Add(MaxHealth);

                var result = base.Attack(target, []);
                AttackResults.Add(result);

                return result;
            }
        }

        private static ActiveEffect RegisterSupportEffect(ITargetable target, Monster sourceMonster, int power = 10,
            int duration = 3, StatType stat = StatType.Attack, SupportEffectType supportEffect = SupportEffectType.Boost)
        {
            var supportSkill = new SupportSkill
            {
                Name = "Test Support",
                Power = power,
                Duration = duration,
                Cooldown = duration + 2,
                RequiredLevel = 1,
                SkillCategory = SkillCategory.Support,
                StatAffected = stat,
                SupportEffect = supportEffect,
                TargetType = supportEffect == SupportEffectType.Reduce
                    ? TargetType.SingleEnemy
                    : ReferenceEquals(target, sourceMonster)
                        ? TargetType.Self
                        : TargetType.SingleAlly
            };

            sourceMonster.Skills.Add(supportSkill);

            var effect = new ActiveEffect(
                ActiveEffectType.SupportStatModifier,
                new SupportSkillEffectKey(supportSkill),
                power,
                duration,
                sourceCaster: sourceMonster,
                sourceSkill: supportSkill);

            target.ActiveEffectManager.Register(effect);

            return effect;
        }

        private static EffectObservingMonster CreateEffectObservingMonster(string name, int health = 100, decimal speed = 1M, int killAfterAttack = 1)
        {
            return new EffectObservingMonster
            {
                Name = name,
                CurrentHealth = health,
                MaxHealth = health,
                AggressionLevel = speed,
                KillAfterAttack = killAfterAttack
            };
        }

        private static ObservingBossMonster CreateObservingBoss(int health = 30, decimal attackPower = 20M, decimal speed = 1M)
        {
            return new ObservingBossMonster(new EmptySkillSelector())
            {
                Name = "Boss",
                Level = 1,
                AttackPower = attackPower,
                DefensePower = 0,
                Resistance = 0,
                AggressionLevel = speed,
                MaxHealth = health,
                CurrentHealth = health,
                DamageType = DamageType.Martial,
                AttackElement = ElementType.Fire,
                ElementalPower = 3,
                Skills = new List<Skill>()
            };
        }

        private static ActiveEffect RegisterSpeedBoostEffect(Monster target, int power, int duration)
        {
            return RegisterSupportEffect(target, target, power, duration, StatType.Speed);
        }

        // ---------------------------------------------------------------------------
        // Factory helpers
        // ---------------------------------------------------------------------------

        private static CombatHelper CreateCombatHelper(
            IInputManager inputManager,
            IOutputManager outputManager)
        {
            var equipmentHelper = new EquipmentHelper(inputManager, outputManager, NullLogger<EquipmentHelper>.Instance);
            var consumableHelper =
                new CombatConsumableHelper(inputManager, outputManager, NullLogger<CombatConsumableHelper>.Instance);
            var turnScheduler = new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance);
            var roundCoordinator = new CombatRoundCoordinator(turnScheduler, NullLogger<CombatRoundCoordinator>.Instance,
                NullLogger<DamageResolver>.Instance);
            var actionDisplayHelper = new CombatActionDisplayHelper(outputManager);
            var menuDisplayHelper = new CombatMenuDisplayHelper(outputManager);
            var combatDisplayerHelper = new CombatDisplayHelper(actionDisplayHelper, menuDisplayHelper);
            var skillHelper = new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance);

            return new CombatHelper(
                inputManager,
                outputManager,
                new CombatItemHelper(equipmentHelper, consumableHelper),
                roundCoordinator,
                combatDisplayerHelper,
                skillHelper,
                NullLogger<CombatHelper>.Instance);
        }

        private static CombatHelper CreateThrowingCombatHelper(
            Exception exception,
            CaptureOutputManager output)
        {
            var input = new Mock<IInputManager>(MockBehavior.Strict);

            input.Setup(x => x.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()))
                .Throws(exception);

            return CreateCombatHelper(input.Object, output);
        }

        private static Player CreatePlayer(decimal speed = 10M, int health = 100, int maxResource = 100, ArchetypeType archetypeType = ArchetypeType.Martial)
        {
            var player = new Player(new FixedRandomProvider())
            {
                Name = "Test Player",
                Level = 1,
                CurrentHealth = health,
                MaxHealth = health,
                DodgeChance = 0,
                Archetype = new Archetype(maxResource)
                {
                    Name = "Test Archetype",
                    ArchetypeType = archetypeType,
                    Skills = new List<Skill>(),
                    Speed = speed
                }
            };

            player.Inventory = new Inventory
            {
                Player = player,
                Items = [],
                Runes = [],
                Ingredients = []
            };

            return player;
        }

        private static void EquipTestWeapon(Player player)
        {
            var weapon = new Weapon
            {
                Name = "Test Sword",
                AttackPower = 20,
                DamageType = DamageType.Martial,
                Durability = 100,
                RequiredLevel = 1,
                Inventory = player.Inventory
            };

            player.Inventory.Items.Add(weapon);
            player.Equip(weapon);
        }

        private static Monster CreateTestMonster(string name = "Test Monster", decimal speed = 1M, int health = 100)
        {
            return new EndingCombatMonster
            {
                Name = name,
                CurrentHealth = health,
                MaxHealth = health,
                AggressionLevel = speed,
                AttackPower = 20,
                DodgeChance = 0,
                DamageType = DamageType.Martial
            };
        }

        private static ActiveEffect CreateDoT(ElementType element, decimal power, int duration, ITargetable? sourceCaster = null)
        {
            return new ActiveEffect(
                ActiveEffectType.ElementalDamageOverTime,
                new ElementalDamageOverTimeEffectKey(element),
                power,
                duration,
                sourceCaster: sourceCaster);
        }

        private static ActiveEffect CreateElementalStatus(ElementalStatusEffectType statusType, decimal power, int duration, ITargetable? sourceCaster = null)
        {
            return new ActiveEffect(
                ActiveEffectType.ElementalStatus,
                new ElementalStatusEffectKey(statusType),
                power,
                duration,
                sourceCaster: sourceCaster);
        }

        // ===========================================================================
        // 1. Encounter lifecycle and guaranteed cleanup
        // ===========================================================================

        /// <summary>
        /// Player defeats all monsters; all active effects are cleared.
        /// </summary>
        [TestMethod]
        public void CombatRunner_Victory_ClearsAllCombatantEffects()
        {
            // Arrange
            var player = CreatePlayer();
            var monster = CreateTestMonster();
            monster.CurrentHealth = 1;
            EquipTestWeapon(player);

            player.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));
            monster.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

            var output = new CaptureOutputManager();
            var input = new QueueInputManager(intQueue: [1]); // Attack
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.IsTrue(monster.CurrentHealth <= 0, "Monster should be defeated.");
            Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count,
                "Player effects should be cleared after victory.");
            Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count,
                "Monster effects should be cleared after victory.");
        }

        /// <summary>
        /// Player dies; all active effects are cleared.
        /// </summary>
        [TestMethod]
        public void CombatRunner_PlayerDeath_ClearsAllCombatantEffects()
        {
            // Arrange
            var player = CreatePlayer(health: 5);
            var monster = CreateTestMonster(speed: 0);

            player.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));
            monster.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

            var output = new CaptureOutputManager();
            var input = new QueueInputManager();
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.IsTrue(player.CurrentHealth <= 0, "Player should die from DoT.");
            Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count,
                "Player effects should be cleared after death.");
            Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count,
                "Monster effects should be cleared after player death.");
        }

        /// <summary>
        /// Exception escapes combat; all active effects are cleared.
        /// </summary>
        [TestMethod]
        public void CombatRunner_Exception_ClearsAllCombatantEffects()
        {
            var player = CreatePlayer(speed: 10);
            var monster = CreateTestMonster("Test Monster", speed: 1M, health: 100);

            player.ActiveEffectManager.Register(
                CreateDoT(ElementType.Fire, 10, 3));

            monster.ActiveEffectManager.Register(
                CreateDoT(ElementType.Ice, 10, 3));

            var expectedException = new InvalidOperationException("Simulated input failure.");

            var output = new CaptureOutputManager();
            var combatHelper = CreateThrowingCombatHelper(expectedException, output);

            var actualException = Assert.ThrowsException<InvalidOperationException>(() =>
                combatHelper.CombatRunner(player, [monster]));

            Assert.AreSame(expectedException, actualException);

            Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count,
                "Player effects should be cleared when combat exits through an exception.");

            Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count,
                "Monster effects should be cleared when combat exits through an exception.");

            Assert.AreEqual(90, player.CurrentHealth,
                "The player's DoT should process before the input exception.");

            Assert.AreEqual(100, monster.CurrentHealth,
                "The monster should not receive its scheduled turn.");
        }

        /// <summary>
        /// Cleanup does not swallow or replace the original exception.
        /// </summary>
        [TestMethod]
        public void CombatRunner_Exception_PropagatesOriginalException()
        {
            var player = CreatePlayer(speed: 10);
            var monster = CreateTestMonster("Test Monster", speed: 1M, health: 100);

            var expectedException = new InvalidOperationException("Original exception.");

            var output = new CaptureOutputManager();
            var combatHelper = CreateThrowingCombatHelper(expectedException, output);

            var actualException = Assert.ThrowsException<InvalidOperationException>(() =>
                combatHelper.CombatRunner(player, [monster]));

            Assert.AreSame(expectedException, actualException,
                "CombatRunner should propagate the original exception instance.");

            Assert.AreEqual(100, player.CurrentHealth);
            Assert.AreEqual(100, monster.CurrentHealth);
        }

        /// <summary>
        /// Player starts the encounter with full resource power.
        /// </summary>
        [TestMethod]
        public void CombatRunner_EncounterStartsWithFullResources()
        {
            // Arrange
            var player = CreatePlayer(maxResource: 100);
            player.Archetype.UseResource(75);
            var monster = CreateTestMonster();

            var output = new CaptureOutputManager();
            var input = new QueueInputManager(intQueue: [3]); // Skip Turn
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource,
                "Player resource should be restored to max at encounter start.");
        }

        /// <summary>
        /// No active effects leak into a subsequent encounter.
        /// </summary>
        [TestMethod]
        public void CombatRunner_EncounterEndsWithNoActiveEffects()
        {
            // Arrange — first encounter
            var player = CreatePlayer();
            var monster1 = CreateTestMonster("Monster1");
            monster1.CurrentHealth = 1;
            EquipTestWeapon(player);

            player.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

            var output1 = new CaptureOutputManager();
            var input1 = new QueueInputManager(intQueue: [1]); // Attack
            var combatHelper1 = CreateCombatHelper(input1, output1);

            // Act — first encounter
            combatHelper1.CombatRunner(player, [monster1]);

            // Assert — first encounter cleared effects
            Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count,
                "Effects should be cleared after first encounter.");

            // Arrange — second encounter with the same player
            var monster2 = CreateTestMonster("Monster2");
            monster2.CurrentHealth = 1;

            var output2 = new CaptureOutputManager();
            var input2 = new QueueInputManager(intQueue: [1]); // Attack
            var combatHelper2 = CreateCombatHelper(input2, output2);

            // Act — second encounter
            combatHelper2.CombatRunner(player, [monster2]);

            // Assert — no effects leaked from first encounter
            Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count,
                "No effects should leak into the second encounter.");
            Assert.IsTrue(monster2.CurrentHealth <= 0, "Second monster should be defeated.");
        }

        // ===========================================================================
        // 2. Death cleanup and dead-combatant processing
        // ===========================================================================

        /// <summary>
        /// Dead monster's own effects are cleared when killed by player attack.
        /// </summary>
        [TestMethod]
        public void CombatRunner_MonsterKilledByPlayerAttack_ClearsDeadMonsterEffects()
        {
            var player = CreatePlayer();
            EquipTestWeapon(player);

            var monster = CreateEffectObservingMonster("Defeated Monster", health: 1);

            monster.ActiveEffectManager.Register(CreateElementalStatus(ElementalStatusEffectType.Charred, 5, 3));

            var combatHelper = CreateCombatHelper(new QueueInputManager([1]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster]);

            Assert.IsTrue(monster.CurrentHealth <= 0);
            Assert.AreEqual(0, monster.AttackCount);
            Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
        }

        /// <summary>
        /// Skill-caused death triggers identical cleanup.
        /// </summary>
        [TestMethod]
        public void CombatRunner_MonsterKilledByPlayerSkill_ClearsDeadMonsterEffects()
        {
            var player = CreatePlayer();
            EquipTestWeapon(player);

            var monster = CreateEffectObservingMonster("Defeated Monster", health: 1);

            var skill = new MartialSkill
            {
                Name = "Power Slash",
                Description = "Test martial attack.",
                RequiredLevel = 1,
                Cost = 10,
                Power = 150,
                Cooldown = 2,
                TargetType = TargetType.SingleEnemy,
                SkillCategory = SkillCategory.Basic,
                DamageType = DamageType.Martial
            };

            skill.InitializeSkill(1);
            player.Archetype.Skills.Add(skill);

            monster.ActiveEffectManager.Register(CreateElementalStatus(ElementalStatusEffectType.Charred, 5, 3));

            var combatHelper = CreateCombatHelper(new QueueInputManager([2, 1]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster]);

            Assert.AreEqual(0, monster.AttackCount);
            Assert.IsTrue(monster.CurrentHealth <= 0);
            Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
        }

        /// <summary>
        /// DoT-caused death triggers identical cleanup.
        /// </summary>
        [TestMethod]
        public void CombatRunner_MonsterKilledByDoT_ClearsDeadMonsterEffects()
        {
            // Arrange
            var player = CreatePlayer();
            var monster = CreateTestMonster();
            monster.CurrentHealth = 5;

            monster.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

            var output = new CaptureOutputManager();
            var input = new QueueInputManager(intQueue: [3]); // Skip Turn
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.IsTrue(monster.CurrentHealth <= 0, "Monster should be dead from DoT.");
            Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count,
                "Dead monster's effects should be cleared after DoT kill.");
        }

        /// <summary>
        /// Dead monster's support effects on player are removed.
        /// </summary>
        [TestMethod]
        public void CombatRunner_DeadMonster_RemovesItsSupportEffectsFromPlayer()
        {
            // Arrange
            var player = CreatePlayer();
            EquipTestWeapon(player);

            var deadMonster = CreateTestMonster("Dead Monster");
            deadMonster.CurrentHealth = 1;

            var observer = CreateEffectObservingMonster("Observer");

            RegisterSupportEffect(player, deadMonster);

            var supportEffectPresentWhenObserverActs = true;

            observer.OnAttack = _ =>
            {
                supportEffectPresentWhenObserverActs =
                    player.ActiveEffectManager.ActiveEffects.Any(effect =>
                        ReferenceEquals(effect.SourceCaster, deadMonster));
            };

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([1]),
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [deadMonster, observer]);

            // Assert
            Assert.IsFalse(
                supportEffectPresentWhenObserverActs,
                "The dead monster's support effect should be removed from the player before another monster acts.");
        }

        /// <summary>
        /// Dead monster's support effects on surviving monsters are removed.
        /// </summary>
        [TestMethod]
        public void CombatRunner_DeadMonster_RemovesItsSupportEffectsFromOtherMonsters()
        {
            // Arrange
            var player = CreatePlayer();
            EquipTestWeapon(player);

            var deadMonster = CreateTestMonster("Dead Monster");
            deadMonster.CurrentHealth = 1;

            var observer = CreateEffectObservingMonster("Observer");

            RegisterSupportEffect(observer, deadMonster);

            var supportEffectPresentWhenObserverActs = true;

            observer.OnAttack = _ =>
            {
                supportEffectPresentWhenObserverActs =
                    observer.ActiveEffectManager.ActiveEffects.Any(effect =>
                        ReferenceEquals(effect.SourceCaster, deadMonster));
            };

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([1]),
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [deadMonster, observer]);

            // Assert
            Assert.IsFalse(
                supportEffectPresentWhenObserverActs,
                "The dead monster's support effect should be removed from another monster before that monster acts.");
        }

        /// <summary>
        /// Elemental status effects and DoTs from dead source remain on survivors.
        /// </summary>
        [TestMethod]
        public void CombatRunner_DeadMonster_PreservesItsElementalEffectsOnSurvivors()
        {
            // Arrange
            var player = CreatePlayer();
            EquipTestWeapon(player);

            var deadMonster = CreateTestMonster("Dead Monster");
            deadMonster.CurrentHealth = 1;

            var observer = CreateEffectObservingMonster("Observer");

            var elementalEffect = CreateDoT(
                ElementType.Fire,
                power: 1,
                duration: 3,
                sourceCaster: deadMonster);

            observer.ActiveEffectManager.Register(elementalEffect);

            var elementalEffectPreservedWhenObserverActs = false;

            observer.OnAttack = _ =>
            {
                elementalEffectPreservedWhenObserverActs =
                    observer.ActiveEffectManager.ActiveEffects.Any(effect => ReferenceEquals(effect, elementalEffect));
            };

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([1]),
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [deadMonster, observer]);

            // Assert
            Assert.IsTrue(
                elementalEffectPreservedWhenObserverActs,
                "The dead monster's elemental effect should remain on the surviving monster.");
        }

        /// <summary>
        /// Dead monster cannot act again.
        /// </summary>
        [TestMethod]
        public void CombatRunner_DeadMonster_DoesNotReceiveFurtherTurns()
        {
            // Arrange
            var player = CreatePlayer();
            EquipTestWeapon(player);

            var sourceMonster = CreateEffectObservingMonster(
                "Source Monster",
                health: 20,
                killAfterAttack: int.MaxValue);

            var observer = CreateEffectObservingMonster(
                "Observer",
                killAfterAttack: 2);

            var sourceAttackCountWhenObserverActs = -1;

            observer.OnAttack = _ => { sourceAttackCountWhenObserverActs = sourceMonster.AttackCount; };

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([3, 1]),
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [sourceMonster, observer]);

            // Assert
            Assert.AreEqual(
                1,
                sourceAttackCountWhenObserverActs,
                "The source monster should have acted once before dying, but must not receive another turn after its death.");
        }

        /// <summary>
        /// Dead monster receives no further DoT processing.
        /// </summary>
        [TestMethod]
        public void CombatRunner_DeadMonster_DoesNotProcessFurtherDoTTicks()
        {
            // Arrange
            var player = CreatePlayer();
            EquipTestWeapon(player);

            var sourceMonster = CreateEffectObservingMonster(
                "Source Monster",
                health: 20,
                killAfterAttack: int.MaxValue);

            var observer = CreateEffectObservingMonster(
                "Observer",
                killAfterAttack: 2);

            var dot = CreateDoT(
                ElementType.Fire,
                power: 1,
                duration: 3,
                sourceCaster: player);

            sourceMonster.ActiveEffectManager.Register(dot);

            var remainingDurationWhenObserverActs = -1;

            observer.OnAttack = _ => { remainingDurationWhenObserverActs = dot.RemainingDuration; };

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([3, 1]),
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [sourceMonster, observer]);

            // Assert
            Assert.AreEqual(
                2,
                remainingDurationWhenObserverActs,
                "The DoT should tick on the source monster's first turn, but not again after the source monster dies.");
        }

        /// <summary>
        /// Monster killed at the beginning of its scheduled turn does not attack.
        /// </summary>
        [TestMethod]
        public void CombatRunner_DoTKillsMonster_SkipsMonsterAction()
        {
            // Arrange
            var player = CreatePlayer();
            var monster = CreateEffectObservingMonster("DoT Target", health: 5);

            // Register a DoT that will kill the monster on its first tick
            monster.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

            var output = new CaptureOutputManager();
            var input = new QueueInputManager(intQueue: [3]); // Skip Turn since player's speed is higher
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.AreEqual(0, monster.AttackCount);
            Assert.IsTrue(monster.CurrentHealth <= 0, "Monster should be dead from DoT.");
            // The player should not have been attacked
            Assert.AreEqual(100, player.CurrentHealth, "Player should not have taken damage.");
        }

        /// <summary>
        /// Player killed by DoT does not execute their combat action.
        /// </summary>
        [TestMethod]
        public void CombatRunner_PlayerKilledByDoT_DoesNotTakeTurn()
        {
            // Arrange
            var player = CreatePlayer(health: 5);
            var monster = CreateTestMonster(speed: 0);

            player.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

            var output = new CaptureOutputManager();
            var input = new QueueInputManager(); // No input should be consumed
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.IsTrue(player.CurrentHealth <= 0, "Player should be dead from DoT.");
            // The player should not have reached the combat menu
            Assert.AreEqual(0, output.WrittenLines.Count(l => l.Contains("Your turn")),
                "Player should not have taken a turn.");
        }

        // ===========================================================================
        // 3. Boss phase transitions and death
        // ===========================================================================

        /// <summary>
        /// Boss retains active effects across a phase transition.
        /// </summary>
        [TestMethod]
        public void CombatRunner_BossPhaseTransition_PreservesBossEffects()
        {
            // Arrange
            var player = CreatePlayer();
            EquipTestWeapon(player);

            var boss = CreateObservingBoss();

            var bossEffect = CreateElementalStatus(
                ElementalStatusEffectType.Charred,
                power: 5,
                duration: 5);

            boss.ActiveEffectManager.Register(bossEffect);

            var effectPreservedAtTransition = false;
            var remainingDurationAtTransition = -1;

            boss.OnPhaseTransition = () =>
            {
                effectPreservedAtTransition =
                    boss.ActiveEffectManager.ActiveEffects.Any(effect => ReferenceEquals(effect, bossEffect));

                remainingDurationAtTransition = bossEffect.RemainingDuration;
            };

            // Keep combat running through the transition, then end it.
            var observer = CreateEffectObservingMonster(
                "Observer",
                speed: 0,
                killAfterAttack: 2);

            observer.OnAttack = _ =>
            {
                if (observer.AttackCount == 2)
                    boss.CurrentHealth = 0;
            };

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([1, 1]),
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [boss, observer]);

            // Assert
            Assert.IsTrue(
                effectPreservedAtTransition,
                "The boss's active effect should survive its phase transition.");

            Assert.IsTrue(
                remainingDurationAtTransition > 0,
                "The boss's effect should still have remaining duration at the transition.");
        }

        /// <summary>
        /// Other combatants retain their effects when boss changes phase.
        /// </summary>
        [TestMethod]
        public void CombatRunner_BossPhaseTransition_PreservesEffectsOnOtherCombatants()
        {
            // Arrange
            var player = CreatePlayer();
            EquipTestWeapon(player);

            var boss = CreateObservingBoss();

            var playerEffect = CreateDoT(
                ElementType.Fire,
                power: 5,
                duration: 5);

            player.ActiveEffectManager.Register(playerEffect);

            var effectPreservedAtTransition = false;
            var remainingDurationAtTransition = -1;

            boss.OnPhaseTransition = () =>
            {
                effectPreservedAtTransition =
                    player.ActiveEffectManager.ActiveEffects.Any(effect => ReferenceEquals(effect, playerEffect));

                remainingDurationAtTransition = playerEffect.RemainingDuration;
            };

            var observer = CreateEffectObservingMonster(
                "Observer",
                speed: 0,
                killAfterAttack: 2);

            observer.OnAttack = _ =>
            {
                if (observer.AttackCount == 2)
                    boss.CurrentHealth = 0;
            };

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([1, 1]),
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [boss, observer]);

            // Assert
            Assert.IsTrue(
                effectPreservedAtTransition,
                "The player's elemental effect should survive the boss's phase transition.");

            Assert.IsTrue(
                remainingDurationAtTransition > 0,
                "The player's effect should still have remaining duration at the transition.");
        }

        /// <summary>
        /// Boss survives phase transitions and continues receiving scheduled turns.
        /// </summary>
        [TestMethod]
        public void CombatRunner_BossPhaseTransition_BossStillGetsScheduledTurn()
        {
            // Arrange
            var player = CreatePlayer();
            EquipTestWeapon(player);

            var boss = CreateObservingBoss();

            var output = new CaptureOutputManager();
            var input = new QueueInputManager([1, 1, 1, 1, 1]);

            var combatHelper = CreateCombatHelper(input, output);

            var initialHealth = player.CurrentHealth;

            // Act
            combatHelper.CombatRunner(player, [boss]);

            // Assert
            Assert.IsTrue(
                boss.CurrentHealth <= 0,
                "Boss should be defeated after all three phases.");

            Assert.AreEqual(
                4,
                boss.AttackResults.Count,
                "Boss should receive four scheduled attacks across its three phases.");

            CollectionAssert.AreEqual(
                new[] { 30, 21, 21, 15 },
                boss.MaxHealthAtAttack.ToArray(),
                $"Unexpected boss phase attack sequence. Actual: [{string.Join(", ", boss.MaxHealthAtAttack)}]");

            var directDamage = boss.AttackResults.Sum(result => result.FinalStandardDamage + result.FinalElementalDamage);

            const int expectedDoTDamage = 4;

            var totalDamage = directDamage + expectedDoTDamage;

            Assert.AreEqual(
                initialHealth - totalDamage,
                player.CurrentHealth,
                "Player health should reflect both direct boss attack damage and scheduled elemental DoT damage.");

            Assert.IsTrue(
                output.WrittenLines.Any(line => line.Contains("phase 2")),
                "Boss should have transitioned to phase 2.");

            Assert.IsTrue(
                output.WrittenLines.Any(line => line.Contains("phase 3")),
                "Boss should have transitioned to phase 3.");
        }

        /// <summary>
        /// Final boss death clears its own effects.
        /// </summary>
        [TestMethod]
        public void CombatRunner_BossFinalPhaseDeath_ClearsBossEffects()
        {
            // Arrange
            var player = CreatePlayer();
            EquipTestWeapon(player);

            var boss = CreateObservingBoss(health: 20);

            var bossEffect = CreateElementalStatus(
                ElementalStatusEffectType.Charred,
                power: 5,
                duration: 10);

            boss.ActiveEffectManager.Register(bossEffect);

            var bossEffectCountAfterDeath = -1;
            var bossEffectDurationAfterDeath = -1;

            var observer = CreateEffectObservingMonster(
                "Observer",
                speed: 0,
                killAfterAttack: 3);

            observer.OnAttack = _ =>
            {
                if (boss.CurrentHealth <= 0)
                {
                    bossEffectCountAfterDeath =
                        boss.ActiveEffectManager.ActiveEffects.Count;

                    bossEffectDurationAfterDeath = bossEffect.RemainingDuration;
                }
            };

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([1, 1, 1]),
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [boss, observer]);

            // Assert
            Assert.IsTrue(boss.CurrentHealth <= 0, "Boss should be dead.");

            Assert.AreEqual(
                0,
                bossEffectCountAfterDeath,
                "Boss effects should be cleared immediately after its final death.");

            Assert.IsTrue(
                bossEffectDurationAfterDeath > 0,
                "The boss effect should still have duration remaining, proving it wasn't merely expired naturally.");
        }

        /// <summary>
        /// Final boss death removes its support effects from survivors.
        /// </summary>
        [TestMethod]
        public void CombatRunner_BossFinalPhaseDeath_RemovesBossSupportEffectsFromSurvivors()
        {
            // Arrange
            var player = CreatePlayer();
            EquipTestWeapon(player);

            var boss = CreateObservingBoss(health: 20);

            var supportSkill = new SupportSkill
            {
                Name = "Boss Buff",
                RequiredLevel = 1,
                Duration = 10,
                Cooldown = 12,
                Power = 4,
                StatAffected = StatType.Speed,
                SupportEffect = SupportEffectType.Boost,
                TargetType = TargetType.Self,
                SkillCategory = SkillCategory.Support,
                ElapsedTime = 12
            };

            supportSkill.InitializeSkill(1);
            boss.Skills.Add(supportSkill);

            var supportEffect = new ActiveEffect(
                ActiveEffectType.SupportStatModifier,
                new SupportSkillEffectKey(supportSkill),
                power: 4,
                duration: 10,
                sourceCaster: boss,
                sourceSkill: supportSkill);

            player.ActiveEffectManager.Register(supportEffect);

            var supportEffectPresentAfterBossDeath = true;
            var supportEffectDurationAfterDeath = -1;

            var observer = CreateEffectObservingMonster(
                "Observer",
                speed: 0,
                killAfterAttack: 3);

            observer.OnAttack = _ =>
            {
                if (boss.CurrentHealth <= 0)
                {
                    supportEffectPresentAfterBossDeath =
                        player.ActiveEffectManager.ActiveEffects.Any(effect => ReferenceEquals(effect, supportEffect));

                    supportEffectDurationAfterDeath = supportEffect.RemainingDuration;
                }
            };

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([1, 1, 1]),
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [boss, observer]);

            // Assert
            Assert.IsFalse(
                supportEffectPresentAfterBossDeath,
                "The boss's support effect should be removed from the player when the boss dies.");

            Assert.IsTrue(
                supportEffectDurationAfterDeath > 0,
                "The support effect should still have duration remaining, proving it was removed because of boss death rather than natural expiration.");
        }

        /// <summary>
        /// Elemental effects from boss remain on survivors (until combat end).
        /// </summary>
        [TestMethod]
        public void CombatRunner_BossFinalPhaseDeath_PreservesElementalEffectsOnSurvivors()
        {
            // Arrange
            var player = CreatePlayer();
            EquipTestWeapon(player);

            var boss = CreateObservingBoss(health: 20);

            var elementalEffect = CreateDoT(
                ElementType.Fire,
                power: 1,
                duration: 10,
                sourceCaster: boss);

            player.ActiveEffectManager.Register(elementalEffect);

            var elementalEffectPreservedAfterBossDeath = false;
            var remainingDurationAfterBossDeath = -1;

            var observer = CreateEffectObservingMonster(
                "Observer",
                speed: 0,
                killAfterAttack: 3);

            observer.OnAttack = _ =>
            {
                if (boss.CurrentHealth <= 0)
                {
                    elementalEffectPreservedAfterBossDeath =
                        player.ActiveEffectManager.ActiveEffects.Any(effect => ReferenceEquals(effect, elementalEffect));

                    remainingDurationAfterBossDeath = elementalEffect.RemainingDuration;
                }
            };

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([1, 1, 1]),
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [boss, observer]);

            // Assert
            Assert.IsTrue(
                elementalEffectPreservedAfterBossDeath,
                "The boss's elemental DoT should remain on the player after the boss dies.");

            Assert.IsTrue(
                remainingDurationAfterBossDeath > 0,
                "The elemental DoT should still have duration remaining after the boss dies.");
        }

        // ===========================================================================
        // 4. Effect timing and duration
        // ===========================================================================

        /// <summary>
        /// Player DoT ticks before player action.
        /// </summary>
        [TestMethod]
        public void CombatRunner_PlayerDoT_ProcessesAtBeginningOfPlayerTurn()
        {
            // Arrange
            var player = CreatePlayer();
            var monster = CreateTestMonster();

            player.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

            var output = new CaptureOutputManager();
            var input = new QueueInputManager(intQueue: [3]); // Skip Turn
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.AreEqual(90, player.CurrentHealth,
                "Player should have taken 10 DoT damage on the first tick.");
        }

        /// <summary>
        /// Monster DoT ticks before monster action.
        /// </summary>
        [TestMethod]
        public void CombatRunner_MonsterDoT_ProcessesAtBeginningOfMonsterTurn()
        {
            // Arrange
            var player = CreatePlayer();
            var monster = new RecordingMonster
            {
                Name = "Recording Monster",
                MaxHealth = 100,
                CurrentHealth = 50,
                AttackPower = 20,
                DefensePower = 0,
                Resistance = 0,
                AggressionLevel = 1,
                DamageType = DamageType.Martial
            };

            monster.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

            var output = new CaptureOutputManager();
            var input = new QueueInputManager(intQueue: [3]); // Skip Turn
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.AreEqual(40, monster.HealthAtScheduledTurn,
                "Monster should have taken 10 DoT damage on the first tick.");
        }

        private sealed class ThreeTurnMonster() : Monster(new FixedRandomProvider())
        {
            private int _turnCount;

            public override AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies)
            {
                _turnCount++;

                // End combat after the third scheduled monster turn.
                if (_turnCount == 3)
                    CurrentHealth = 0;

                return new AttackResolutionResult(0, 0, DamageType.Martial, 0, 0, null, false, false);
            }
        }

        /// <summary>
        /// Duration-three DoT produces exactly three scheduled ticks.
        /// </summary>
        [TestMethod]
        public void CombatRunner_DurationThreeDoT_ProducesExactlyThreeTicks()
        {
            // Arrange
            var player = CreatePlayer(health: 100);
            var monster = new ThreeTurnMonster
            {
                Name = "Three Turn Monster",
                CurrentHealth = 100,
                MaxHealth = 100,
                AggressionLevel = 1,
                AttackPower = 1,
                DodgeChance = 0,
                DamageType = DamageType.Martial
            };

            // Duration 3 DoT with power 10 — should tick 3 times for 30 total damage
            player.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

            var output = new CaptureOutputManager();
            // Skip turn each round — 3 rounds of DoT ticks
            var input = new QueueInputManager(intQueue: [3, 3, 3]);
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.AreEqual(70, player.CurrentHealth,
                "Player should have taken 30 damage from 3 DoT ticks (100 - 30 = 70).");
        }

        /// <summary>
        /// Newly applied DoT does not tick prematurely.
        /// </summary>
        [TestMethod]
        public void CombatRunner_DoTAppliedDuringCombat_StartsAtNextScheduledTick()
        {
            // Arrange
            var player = CreatePlayer();

            var monster = CreateEffectObservingMonster(
                "Monster",
                killAfterAttack: 2);

            ActiveEffect? appliedDot = null;
            var durationImmediatelyAfterApplication = -1;

            monster.OnAttack = target =>
            {
                if (appliedDot != null)
                    return;

                // The monster applies the DoT during its first scheduled attack.
                appliedDot = CreateDoT(
                    ElementType.Fire,
                    power: 10,
                    duration: 3,
                    sourceCaster: monster);

                target.ActiveEffectManager.Register(appliedDot);
                durationImmediatelyAfterApplication = appliedDot.RemainingDuration;
            };

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([3, 3]), // Skip both player turns
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.IsNotNull(appliedDot);

            Assert.AreEqual(
                3,
                durationImmediatelyAfterApplication,
                "The DoT must not tick immediately when applied during the monster's turn.");

            Assert.AreEqual(
                90,
                player.CurrentHealth,
                "The DoT should deal 10 damage at the beginning of the player's next scheduled turn.");

            Assert.AreEqual(
                2,
                appliedDot.RemainingDuration,
                "The DoT should consume exactly one duration when it ticks on the player's next turn.");
        }

        /// <summary>
        /// Once a DoT kills its target, subsequent DoTs do not process.
        /// </summary>
        [TestMethod]
        public void CombatRunner_DoTDeath_StopsSubsequentEffects()
        {
            // Arrange
            var player = CreatePlayer(health: 5);
            var monster = CreateTestMonster(speed: 0);

            // Register two DoTs — the first one kills the player
            player.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));
            player.ActiveEffectManager.Register(CreateDoT(ElementType.Ice, 10, 3));

            var output = new CaptureOutputManager();
            var input = new QueueInputManager();
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.IsTrue(player.CurrentHealth <= 0, "Player should be dead.");
            // The first DoT (Fire, 10 damage) kills the player (5 HP). The second DoT should not process.
            // Player health should be -5 (5 - 10 = -5), not -15 (5 - 10 - 10 = -15).
            Assert.AreEqual(-5, player.CurrentHealth,
                "Only the first DoT should have processed; the second should be skipped.");
        }

        /// <summary>
        /// A fully mitigated tick still consumes duration.
        /// </summary>
        [TestMethod]
        public void CombatRunner_ZeroDamageDoTTick_StillConsumesDuration()
        {
            var player = CreatePlayer();
            var affectedMonster = CreateEffectObservingMonster("Affected Monster");

            affectedMonster.Resilience = ElementType.Fire;

            var dot = CreateDoT(ElementType.Fire, 10, 3, player);
            affectedMonster.ActiveEffectManager.Register(dot);

            var healthAfterDotTick = -1;
            var durationAfterDotTick = -1;

            affectedMonster.OnAttack = _ =>
            {
                healthAfterDotTick = affectedMonster.CurrentHealth;
                durationAfterDotTick = dot.RemainingDuration;
            };

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [affectedMonster]);

            Assert.AreEqual(100, healthAfterDotTick);
            Assert.AreEqual(2, durationAfterDotTick);
        }

        [TestMethod]
        public void CombatRunner_PlayerSupportEffect_DoesNotDecrementAtEndOfPlayerTurn()
        {
            var player = CreatePlayer();
            var monster = CreateEffectObservingMonster("Observer", killAfterAttack: 2);

            var effect = RegisterSupportEffect(player, monster);

            var observedDurations = new List<int>();

            monster.OnAttack = _ => observedDurations.Add(effect.RemainingDuration);

            var combatHelper = CreateCombatHelper(new QueueInputManager([3, 3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster]);

            CollectionAssert.AreEqual(new[] { 3, 2 }, observedDurations);
        }

        [TestMethod]
        public void CombatRunner_MonsterSupportEffect_DoesNotDecrementAtEndOfMonsterTurn()
        {
            var player = CreatePlayer(speed: 10);

            var affectedMonster = CreateEffectObservingMonster("Affected Monster", speed: 5, killAfterAttack: 2);
            var observer = CreateEffectObservingMonster("Observer", speed: 1, killAfterAttack: 2);

            var effect = RegisterSupportEffect(affectedMonster, affectedMonster);

            var observedDurations = new List<int>();

            observer.OnAttack = _ => observedDurations.Add(effect.RemainingDuration);

            var combatHelper = CreateCombatHelper(new QueueInputManager([3, 3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [affectedMonster, observer]);

            CollectionAssert.AreEqual(new[] { 3, 2 }, observedDurations);
        }

        [TestMethod]
        public void CombatRunner_PreexistingSupportEffect_DecrementsExactlyOncePerRound()
        {
            var player = CreatePlayer();

            var monster = CreateEffectObservingMonster("Observer", killAfterAttack: 4);

            var effect = RegisterSupportEffect(player, monster, duration: 3);

            var observedDurations = new List<int>();
            var observedPresence = new List<bool>();

            monster.OnAttack = _ =>
            {
                observedDurations.Add(effect.RemainingDuration);
                observedPresence.Add(player.ActiveEffectManager.ActiveEffects.Contains(effect));
            };

            var combatHelper = CreateCombatHelper(new QueueInputManager([3, 3, 3, 3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster]);

            CollectionAssert.AreEqual(new[] { 3, 2, 1, 0 }, observedDurations);
            CollectionAssert.AreEqual(new[] { true, true, true, false }, observedPresence);
        }

        [TestMethod]
        public void CombatRunner_SupportEffectAppliedDuringRound_DoesNotDecrementDuringCastingRound()
        {
            var player = CreatePlayer();

            var monster = CreateEffectObservingMonster("Caster", killAfterAttack: 4);

            ActiveEffect? effect = null;
            var observedDurations = new List<int>();
            var observedPresence = new List<bool>();

            monster.OnAttack = _ =>
            {
                if (monster.AttackCount == 1)
                    effect = RegisterSupportEffect(player, monster, duration: 2);

                Assert.IsNotNull(effect);

                observedDurations.Add(effect.RemainingDuration);
                observedPresence.Add(player.ActiveEffectManager.ActiveEffects.Contains(effect));
            };

            var combatHelper = CreateCombatHelper(new QueueInputManager([3, 3, 3, 3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster]);

            Assert.IsNotNull(effect);

            CollectionAssert.AreEqual(new[] { 2, 2, 1, 0 }, observedDurations);
            CollectionAssert.AreEqual(new[] { true, true, true, false }, observedPresence);
        }

        [TestMethod]
        public void CombatRunner_SupportAppliedBeforeRecipientTurn_RetainsFullDurationDuringCastingRound()
        {
            // Arrange
            var player = CreatePlayer(speed: 10);
            EquipTestWeapon(player);

            var caster = CreateEffectObservingMonster(
                "Caster",
                health: 1,
                speed: 20,
                killAfterAttack: 3);

            ActiveEffect? effect = null;
            var observedDurations = new List<int>();

            caster.OnAttack = _ =>
            {
                if (caster.AttackCount == 1)
                    effect = RegisterSupportEffect(player, caster, duration: 2);
            };

            // Skip during the casting round, then defeat the caster
            // after observing the effect during the following round.
            var input = new QueueInputManager([3, 1])
            {
                OnIntDequeued = _ =>
                {
                    Assert.IsNotNull(effect);
                    Assert.IsTrue(player.ActiveEffectManager.ActiveEffects.Contains(effect));

                    observedDurations.Add(effect.RemainingDuration);
                }
            };

            var combatHelper = CreateCombatHelper(input, new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [caster]);

            // Assert
            Assert.IsNotNull(effect);

            CollectionAssert.AreEqual(
                new[] { 2, 2 },
                observedDurations,
                "The support effect should retain its full duration during the casting round and at the beginning of the following round.");

            Assert.AreEqual(2, caster.AttackCount);
            Assert.IsTrue(caster.CurrentHealth <= 0);
            Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
        }

        [TestMethod]
        public void CombatRunner_CombinedActiveEffects_AdvanceAtTheirRespectiveBoundaries()
        {
            var player = CreatePlayer(speed: 10);

            var affectedMonster = CreateEffectObservingMonster("Affected Monster", speed: 5, killAfterAttack: 2);
            var observer = CreateEffectObservingMonster("Observer", speed: 1, killAfterAttack: 2);

            var dot = CreateDoT(ElementType.Fire, power: 1, duration: 3, sourceCaster: player);
            var status = CreateElementalStatus(ElementalStatusEffectType.Charred, power: 1, duration: 3,
                sourceCaster: player);

            affectedMonster.ActiveEffectManager.Register(dot);
            affectedMonster.ActiveEffectManager.Register(status);

            var support = RegisterSupportEffect(affectedMonster, affectedMonster, duration: 3);

            var dotDuration = -1;
            var statusDuration = -1;
            var supportDuration = -1;

            observer.OnAttack = _ =>
            {
                if (observer.AttackCount != 1)
                    return;

                dotDuration = dot.RemainingDuration;
                statusDuration = status.RemainingDuration;
                supportDuration = support.RemainingDuration;
            };

            var combatHelper = CreateCombatHelper(new QueueInputManager([3, 3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [affectedMonster, observer]);

            Assert.AreEqual(2, dotDuration);
            Assert.AreEqual(2, statusDuration);
            Assert.AreEqual(3, supportDuration);
        }

        // ===========================================================================
        // 5. Speed scheduling
        // ===========================================================================

        /// <summary>
        /// Effective Speed determines initial turn order.
        /// </summary>
        [TestMethod]
        public void CombatRunner_UsesEffectiveSpeedAtRoundStart()
        {
            var order = new List<string>();

            var player = CreatePlayer(speed: 5);

            var fastMonster = CreateEffectObservingMonster("Fast Monster", speed: 6, killAfterAttack: 2);
            var mediumMonster = CreateEffectObservingMonster("Medium Monster", speed: 10, killAfterAttack: 2);

            RegisterSpeedBoostEffect(fastMonster, power: 10, duration: 3);

            fastMonster.OnAttack = _ => order.Add("Fast Monster");
            mediumMonster.OnAttack = _ => order.Add("Medium Monster");

            var input = new QueueInputManager([3, 3])
            {
                OnIntDequeued = _ => order.Add("Player")
            };

            var combatHelper = CreateCombatHelper(input, new CaptureOutputManager());

            combatHelper.CombatRunner(player, [mediumMonster, fastMonster]);

            CollectionAssert.AreEqual(
                new[] { "Fast Monster", "Medium Monster", "Player" },
                order.Take(3).ToArray());
        }

        /// <summary>
        /// Player Speed changes do not alter remaining scheduled turns.
        /// </summary>
        [TestMethod]
        public void CombatRunner_PlayerSpeedChangesDuringRound_DoesNotReorderTurns()
        {
            // Arrange
            var order = new List<string>();

            var player = CreatePlayer(speed: 5);

            var firstMonster = CreateEffectObservingMonster(
                "First Monster",
                speed: 10,
                killAfterAttack: int.MaxValue);

            var secondMonster = CreateEffectObservingMonster(
                "Second Monster",
                speed: 1,
                killAfterAttack: int.MaxValue);

            firstMonster.OnAttack = _ =>
            {
                order.Add("First Monster");

                // The player should still retain their scheduled position
                // ahead of Second Monster this round.
                player.Archetype.Speed = 0;
            };

            secondMonster.OnAttack = target =>
            {
                order.Add("Second Monster");

                // End combat after recording the final scheduled action.
                target.CurrentHealth = 0;
            };

            var input = new QueueInputManager([3])
            {
                OnIntDequeued = _ => order.Add("Player")
            };

            var combatHelper = CreateCombatHelper(
                input,
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [firstMonster, secondMonster]);

            // Assert
            CollectionAssert.AreEqual(
                new[] { "First Monster", "Player", "Second Monster" },
                order,
                "Changing player Speed during a round must not change the already scheduled player turn.");
        }

        /// <summary>
        /// Monster Speed changes do not alter remaining scheduled turns.
        /// </summary>
        [TestMethod]
        public void CombatRunner_MonsterSpeedChangesDuringRound_DoesNotReorderTurns()
        {
            // Arrange
            var order = new List<string>();

            var player = CreatePlayer(speed: 5);
            EquipTestWeapon(player);

            var firstMonster = CreateEffectObservingMonster(
                "First Monster",
                speed: 10);

            var secondMonster = CreateEffectObservingMonster(
                "Second Monster",
                health: 1,
                speed: 7,
                killAfterAttack: 2);

            firstMonster.OnAttack = _ =>
            {
                order.Add("First Monster");

                // Second Monster becomes slower than the player,
                // but its current scheduled position must not change.
                secondMonster.AggressionLevel = 0;
            };

            secondMonster.OnAttack = _ => order.Add("Second Monster");

            var input = new QueueInputManager([1])
            {
                OnIntDequeued = _ => order.Add("Player")
            };

            var combatHelper = CreateCombatHelper(input, new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [firstMonster, secondMonster]);

            // Assert
            CollectionAssert.AreEqual(
                new[] { "First Monster", "Second Monster", "Player" },
                order,
                "Changing a monster's Speed during a round must not reorder its already scheduled turn.");

            Assert.AreEqual(1, firstMonster.AttackCount);
            Assert.AreEqual(1, secondMonster.AttackCount);
            Assert.IsTrue(firstMonster.CurrentHealth <= 0);
            Assert.IsTrue(secondMonster.CurrentHealth <= 0);
        }

        /// <summary>
        /// Expiration affects the next round's schedule, not the current one.
        /// </summary>
        [TestMethod]
        public void CombatRunner_SpeedEffectExpiresAtRoundEnd_AffectsNextRoundOnly()
        {
            var order = new List<string>();
            var monsterSpeedsAtPlayerTurn = new List<decimal>();

            var player = CreatePlayer(speed: 10);

            var monster = CreateEffectObservingMonster("Monster", speed: 6, killAfterAttack: 2);

            var speedEffect = RegisterSpeedBoostEffect(monster, power: 10, duration: 1);

            monster.OnAttack = _ => order.Add("Monster");

            var input = new QueueInputManager([3, 3])
            {
                OnIntDequeued = _ =>
                {
                    order.Add("Player");
                    monsterSpeedsAtPlayerTurn.Add(monster.GetStat(StatType.Speed));
                }
            };

            var combatHelper = CreateCombatHelper(input, new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster]);

            CollectionAssert.AreEqual(
                new[] { "Monster", "Player", "Player", "Monster" },
                order);

            CollectionAssert.AreEqual(
                new[] { 12M, 6M },
                monsterSpeedsAtPlayerTurn);

            Assert.AreEqual(0, speedEffect.RemainingDuration);
        }

        /// <summary>
        /// Next round captures the updated effective Speed values.
        /// </summary>
        [TestMethod]
        public void CombatRunner_NewRound_UsesUpdatedSpeedValues()
        {
            // Arrange
            var order = new List<string>();

            var player = CreatePlayer(speed: 5);

            var monster = CreateEffectObservingMonster(
                "Monster",
                speed: 10,
                killAfterAttack: 2);

            monster.OnAttack = _ =>
            {
                order.Add("Monster");

                // Change player Speed after the first round's schedule
                // has already been created.
                if (monster.AttackCount == 1)
                    player.Archetype.Speed = 20;
            };

            var input = new QueueInputManager([3, 3])
            {
                OnIntDequeued = _ => order.Add("Player")
            };

            var combatHelper = CreateCombatHelper(
                input,
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            CollectionAssert.AreEqual(
                new[] { "Monster", "Player", "Player", "Monster" },
                order,
                "The first round should retain its original order, while the second round should use the player's updated Speed.");

            Assert.AreEqual(
                20,
                player.GetStat(StatType.Speed),
                "The player's updated Speed should be used for subsequent rounds.");
        }

        // ===========================================================================
        // 6. Elemental integration
        // ===========================================================================

        private sealed class RecordingAttackingMonster() : Monster(new FixedRandomProvider())
        {
            public AttackResolutionResult? LastAttackResult { get; private set; }

            public Action<IPlayer>? BeforeAttack { get; set; }

            public override AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies)
            {
                BeforeAttack?.Invoke(target);

                LastAttackResult = base.Attack(target, []);
                CurrentHealth = 0;

                return LastAttackResult;
            }
        }

        /// <summary>
        /// All six elemental DoTs process correctly.
        /// </summary>
        [TestMethod]
        [DataRow(ElementType.Fire)]
        [DataRow(ElementType.Lightning)]
        [DataRow(ElementType.Ice)]
        [DataRow(ElementType.Nature)]
        [DataRow(ElementType.Radiance)]
        [DataRow(ElementType.Abyssal)]
        public void CombatRunner_ElementalDoT_AllSixElements_ApplyCorrectDamage(ElementType element)
        {
            // Arrange
            var player = CreatePlayer(health: 100);
            var monster = CreateTestMonster();

            player.ActiveEffectManager.Register(CreateDoT(element, 10, 3));

            var output = new CaptureOutputManager();
            var input = new QueueInputManager(intQueue: [3]); // Skip Turn
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.AreEqual(90, player.CurrentHealth,
                $"Player should have taken 10 {element} DoT damage.");
        }

        /// <summary>
        /// All six status effects apply their intended interactions.
        /// </summary>
        [TestMethod]
        [DataRow(ElementalStatusEffectType.Charred)]
        [DataRow(ElementalStatusEffectType.Shocked)]
        [DataRow(ElementalStatusEffectType.Snared)]
        [DataRow(ElementalStatusEffectType.Frozen)]
        [DataRow(ElementalStatusEffectType.Blinded)]
        [DataRow(ElementalStatusEffectType.Corrupted)]
        public void CombatRunner_ElementalStatus_AllSixElements_ApplyCorrectEffects(ElementalStatusEffectType statusType)
        {
            // Arrange
            var player = CreatePlayer(speed: 10);
            player.Archetype.DefenseBonus = 10;
            player.Archetype.ResistanceBonus = 10;

            var monster = CreateEffectObservingMonster("Observer");

            player.ActiveEffectManager.Register(CreateElementalStatus(statusType, power: 5, duration: 3));

            var observedValue = -1.0M;

            monster.OnAttack = _ =>
            {
                observedValue = statusType switch
                {
                    ElementalStatusEffectType.Charred =>
                        player.GetStat(StatType.Defense),

                    ElementalStatusEffectType.Shocked =>
                        player.GetStat(StatType.Resistance),

                    ElementalStatusEffectType.Snared =>
                        player.GetStat(StatType.Speed),

                    ElementalStatusEffectType.Frozen =>
                        player.ActiveEffectManager.GetHealingReduction(),

                    ElementalStatusEffectType.Blinded =>
                        player.ActiveEffectManager.GetIncomingDamageIncrease(),

                    ElementalStatusEffectType.Corrupted =>
                        player.ActiveEffectManager.GetOutgoingDamageDecrease(),

                    _ => throw new ArgumentOutOfRangeException(nameof(statusType), statusType, null)
                };
            };

            var input = new QueueInputManager([3]); // Skip Turn
            var combatHelper = CreateCombatHelper(
                input,
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            var expectedValue = statusType switch
            {
                ElementalStatusEffectType.Charred => 5, // Defense: 10 - 5
                ElementalStatusEffectType.Shocked => 5, // Resistance: 10 - 5
                ElementalStatusEffectType.Snared => 5, // Speed: 10 - 5
                ElementalStatusEffectType.Frozen => 5, // Healing reduction
                ElementalStatusEffectType.Blinded => 5, // Incoming damage increase
                ElementalStatusEffectType.Corrupted => 5, // Outgoing damage decrease
                _ => throw new ArgumentOutOfRangeException(nameof(statusType))
            };

            Assert.AreEqual(
                expectedValue,
                observedValue,
                $"{statusType} should apply its intended modifier.");
        }

        /// <summary>
        /// Corruption affects actual player outgoing damage.
        /// </summary>
        [TestMethod]
        public void CombatRunner_CorruptedPlayer_AttackDamageIsReduced()
        {
            // Arrange
            var player = CreatePlayer();
            var monster = CreateTestMonster();
            monster.CurrentHealth = 100;

            EquipTestWeapon(player); // 20 attack power

            // Apply corruption — reduces outgoing damage by 15
            player.ActiveEffectManager.Register(
                CreateElementalStatus(ElementalStatusEffectType.Corrupted, 15, 3));

            var output = new CaptureOutputManager();
            var input = new QueueInputManager(intQueue: [1, 3]); // Attack, then Skip
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            var endingMonster = (EndingCombatMonster)monster;

            Assert.AreEqual(95, endingMonster.HealthAtScheduledTurn,
                "Corrupted player should deal reduced damage (20 - 15 = 5).");
        }

        /// <summary>
        /// Corruption affects actual monster outgoing damage.
        /// </summary>
        [TestMethod]
        public void CombatRunner_CorruptedMonster_AttackDamageIsReduced()
        {
            // Arrange
            var player = CreatePlayer(health: 100);
            player.DodgeChance = 0;

            var monster = new RecordingAttackingMonster
            {
                Name = "Corrupted Monster",
                CurrentHealth = 100,
                MaxHealth = 100,
                AttackPower = 20,
                DefensePower = 0,
                Resistance = 0,
                AggressionLevel = 1,
                DodgeChance = 0,
                DamageType = DamageType.Martial,
                Strategy = new DefaultStrategy(new EmptySkillSelector())
            };

            monster.ActiveEffectManager.Register(
                CreateElementalStatus(ElementalStatusEffectType.Corrupted, 15, 3));

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([3]), // Player skips; monster attacks
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.IsNotNull(monster.LastAttackResult);

            Assert.AreEqual(
                5,
                monster.LastAttackResult.FinalStandardDamage,
                "Corruption should reduce the monster's 20 attack damage by 15.");

            Assert.AreEqual(
                95,
                player.CurrentHealth,
                "The player should receive only 5 damage.");
        }

        /// <summary>
        /// Blind affects actual attack accuracy (increases incoming damage).
        /// </summary>
        [TestMethod]
        public void CombatRunner_BlindedCombatant_TakesIncreasedIncomingDamage()
        {
            // Arrange
            var player = CreatePlayer(health: 100);
            player.DodgeChance = 0;

            player.ActiveEffectManager.Register(
                CreateElementalStatus(ElementalStatusEffectType.Blinded, 5, 3));

            var monster = new RecordingAttackingMonster
            {
                Name = "Attacking Monster",
                CurrentHealth = 100,
                MaxHealth = 100,
                AttackPower = 20,
                DefensePower = 0,
                Resistance = 0,
                AggressionLevel = 1,
                DodgeChance = 0,
                DamageType = DamageType.Martial,
                Strategy = new DefaultStrategy(new EmptySkillSelector())
            };

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([3]),
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.IsNotNull(monster.LastAttackResult);

            Assert.AreEqual(
                25,
                monster.LastAttackResult.FinalStandardDamage,
                "Blinded should add 5 incoming damage to the monster's 20 damage attack.");

            Assert.AreEqual(
                75,
                player.CurrentHealth,
                "The player should receive 25 damage while Blinded.");
        }

        /// <summary>
        /// Charred affects defense.
        /// </summary>
        [TestMethod]
        public void CombatRunner_CharredCombatant_DefenseIsReduced()
        {
            // Arrange
            var player = CreatePlayer(health: 100);
            player.DodgeChance = 0;
            player.Archetype.DefenseBonus = 10;

            player.ActiveEffectManager.Register(
                CreateElementalStatus(ElementalStatusEffectType.Charred, 5, 3));

            var monster = new RecordingAttackingMonster
            {
                Name = "Attacking Monster",
                CurrentHealth = 100,
                MaxHealth = 100,
                AttackPower = 20,
                DefensePower = 0,
                Resistance = 0,
                AggressionLevel = 1,
                DodgeChance = 0,
                DamageType = DamageType.Martial,
                Strategy = new DefaultStrategy(new EmptySkillSelector())
            };

            // Capture Defense before the attack, while Charred is still active.
            var defenseAtAttack = -1M;
            monster.BeforeAttack = _ =>
                defenseAtAttack = player.GetStat(StatType.Defense);

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([3]),
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.AreEqual(5, defenseAtAttack,
                "Charred should reduce effective Defense from 10 to 5.");

            Assert.IsNotNull(monster.LastAttackResult);
            Assert.AreEqual(15, monster.LastAttackResult.FinalStandardDamage,
                "Reduced Defense should allow 15 damage through.");
        }

        /// <summary>
        /// Shocked affects resistance.
        /// </summary>
        [TestMethod]
        public void CombatRunner_ShockedCombatant_ResistanceIsReduced()
        {
            // Arrange
            var player = CreatePlayer(health: 100);
            player.DodgeChance = 0;
            player.Archetype.ResistanceBonus = 10;

            player.ActiveEffectManager.Register(
                CreateElementalStatus(ElementalStatusEffectType.Shocked, 5, 3));

            var monster = new RecordingAttackingMonster
            {
                Name = "Attacking Monster",
                CurrentHealth = 100,
                MaxHealth = 100,
                AttackPower = 20,
                DefensePower = 0,
                Resistance = 0,
                AggressionLevel = 1,
                DodgeChance = 0,
                DamageType = DamageType.Magical,
                Strategy = new DefaultStrategy(new EmptySkillSelector())
            };

            var resistanceAtAttack = -1M;
            monster.BeforeAttack = _ =>
                resistanceAtAttack = player.GetStat(StatType.Resistance);

            var combatHelper = CreateCombatHelper(
                new QueueInputManager([3]),
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.AreEqual(
                5,
                resistanceAtAttack,
                "Shocked should reduce effective Resistance from 10 to 5.");

            Assert.IsNotNull(monster.LastAttackResult);

            Assert.AreEqual(
                15,
                monster.LastAttackResult.FinalStandardDamage,
                "Reduced Resistance should allow 15 Magical damage through.");

            Assert.AreEqual(
                85,
                player.CurrentHealth,
                "The player should receive 15 damage.");
        }

        /// <summary>
        /// Snared affects Speed and next-round scheduling.
        /// </summary>
        [TestMethod]
        public void CombatRunner_SnaredCombatant_SpeedIsReduced()
        {
            // Arrange
            var order = new List<string>();
            var player = CreatePlayer(speed: 10);
            EquipTestWeapon(player);

            player.ActiveEffectManager.Register(
                CreateElementalStatus(ElementalStatusEffectType.Snared, 5, 3));

            var monster = CreateEffectObservingMonster(
                "Monster",
                health: 1,
                speed: 7,
                killAfterAttack: 3);

            var observedPlayerSpeeds = new List<decimal>();

            monster.OnAttack = _ => order.Add("Monster");

            // Skip the first turn and defeat the monster on the second turn.
            var input = new QueueInputManager([3, 1])
            {
                OnIntDequeued = _ =>
                {
                    order.Add("Player");
                    observedPlayerSpeeds.Add(player.GetStat(StatType.Speed));
                }
            };

            var combatHelper = CreateCombatHelper(input, new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            CollectionAssert.AreEqual(
                new[] { 5M, 5M },
                observedPlayerSpeeds,
                "Snared should reduce the player's effective Speed from 10 to 5 during both rounds.");

            CollectionAssert.AreEqual(
                new[] { "Monster", "Player", "Monster", "Player" },
                order,
                "The faster monster should act before the Snared player in both rounds.");

            Assert.AreEqual(2, monster.AttackCount);
            Assert.IsTrue(monster.CurrentHealth <= 0);
        }

        /// <summary>
        /// Frozen affects actual healing.
        /// </summary>
        [TestMethod]
        public void CombatRunner_FrozenCombatant_HealingIsReduced()
        {
            // Arrange
            var player = CreatePlayer(health: 100);
            player.CurrentHealth = 80;
            var monster = CreateTestMonster();

            // Apply frozen — reduces healing by 10
            player.ActiveEffectManager.Register(CreateElementalStatus(ElementalStatusEffectType.Frozen, 10, 3));

            var potion = new Consumable
            {
                Name = "Health Potion",
                Description = "Restores health.",
                RequiredLevel = 1,
                Power = 20,
                Durability = 1,
                ConsumableType = ConsumableType.Health,
                Inventory = player.Inventory
            };
            player.Inventory.Items.Add(potion);

            var output = new CaptureOutputManager();
            // Use Consumable (3), select the potion, then Skip (4)
            var input = new QueueInputManager(
                intQueue: [3],
                stringQueue: ["n"],
                itemQueue: [potion]);
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            // Player had 80 HP, potion heals 20, frozen reduces by 10, so actual healing is 10.
            // Player should have 90 HP (80 + 10 = 90).
            Assert.AreEqual(90, player.CurrentHealth,
                "Frozen player should receive reduced healing (20 - 10 = 10).");
        }

        private sealed class RecordingMonster() : Monster(new FixedRandomProvider())
        {
            public int HealthAtScheduledTurn { get; private set; }

            public override AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies)
            {
                HealthAtScheduledTurn = CurrentHealth;
                CurrentHealth = 0;

                return new AttackResolutionResult(0, 0, DamageType.Martial, 0, 0, null, false, false);
            }
        }

        /// <summary>
        /// Resilience correctly mitigates scheduled DoT damage.
        /// </summary>
        [TestMethod]
        public void CombatRunner_ElementalDoT_ResilienceNegatesDamage()
        {
            // Arrange
            var player = CreatePlayer();
            var monster = new RecordingMonster
            {
                Name = "Recording Monster",
                MaxHealth = 100,
                CurrentHealth = 100,
                AttackPower = 20,
                DefensePower = 0,
                Resistance = 0,
                AggressionLevel = 1,
                DamageType = DamageType.Martial,
                Resilience = ElementType.Fire
            };

            monster.Resilience = ElementType.Fire;
            monster.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

            var output = new CaptureOutputManager();
            var input = new QueueInputManager(intQueue: [3]); // Skip Turn
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.AreEqual(100, monster.HealthAtScheduledTurn,
                "Monster with Fire resilience should take 0 Fire DoT damage.");
        }

        /// <summary>
        /// Vulnerability correctly increases scheduled DoT damage.
        /// </summary>
        [TestMethod]
        public void CombatRunner_ElementalDoT_VulnerabilityIncreasesDamage()
        {
            // Arrange
            var player = CreatePlayer();
            var monster = new RecordingMonster
            {
                Name = "Recording Monster",
                MaxHealth = 100,
                CurrentHealth = 100,
                AttackPower = 20,
                DefensePower = 0,
                Resistance = 0,
                AggressionLevel = 1,
                DamageType = DamageType.Martial,
                Vulnerability = ElementType.Fire
            };

            monster.Vulnerability = ElementType.Fire;
            monster.ActiveEffectManager.Register(CreateDoT(ElementType.Fire, 10, 3));

            var output = new CaptureOutputManager();
            var input = new QueueInputManager(intQueue: [3]); // Skip Turn
            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            // Vulnerability increases damage by 1.5x: 10 * 1.5 = 15
            Assert.AreEqual(85, monster.HealthAtScheduledTurn,
                "Monster vulnerable to Fire should take 15 Fire DoT damage (10 * 1.5).");
        }

        /// <summary>
        /// A stronger DoT transfers source ownership to the stronger effect's caster.
        /// </summary>
        [TestMethod]
        public void CombatRunner_StrengthenedDoT_AdoptsStrongerSource()
        {
            var player = CreatePlayer();

            var monster = new RecordingMonster
            {
                Name = "Recording Monster",
                MaxHealth = 100,
                CurrentHealth = 100,
                AttackPower = 20,
                DefensePower = 0,
                Resistance = 0,
                AggressionLevel = 1,
                DamageType = DamageType.Martial
            };

            var sourceCaster = CreatePlayer();
            sourceCaster.Name = "Original Source";

            var secondCaster = CreatePlayer();
            secondCaster.Name = "Stronger Source";

            var originalDoT = CreateDoT(ElementType.Fire, 10, 3, sourceCaster);
            var strongerDoT = CreateDoT(ElementType.Fire, 20, 5, secondCaster);

            monster.ActiveEffectManager.Register(originalDoT);
            monster.ActiveEffectManager.Register(strongerDoT);

            var refreshedEffect = monster.ActiveEffectManager.ActiveEffects.Single();

            Assert.AreSame(originalDoT, refreshedEffect);
            Assert.AreSame(secondCaster, refreshedEffect.SourceCaster);
            Assert.AreEqual(20M, refreshedEffect.Power);
            Assert.AreEqual(5, refreshedEffect.Duration);
            Assert.AreEqual(5, refreshedEffect.RemainingDuration);

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster]);

            Assert.AreEqual(80, monster.HealthAtScheduledTurn,
                "The strengthened Fire DoT should deal 20 damage.");

            Assert.AreEqual(4, refreshedEffect.RemainingDuration);
        }

        /// <summary>
        /// Elemental damage triggers boss phase transition.
        /// </summary>
        [TestMethod]
        public void CombatRunner_ElementalDoT_TriggersBossPhaseTransition()
        {
            // Arrange
            var player = CreatePlayer(health: 5);

            var boss = CreateObservingBoss(
                health: 20,
                attackPower: 20,
                speed: 11);

            boss.ActiveEffectManager.Register(
                CreateDoT(
                    ElementType.Fire,
                    power: 20,
                    duration: 3,
                    sourceCaster: player));

            var output = new CaptureOutputManager();

            var combatHelper = CreateCombatHelper(
                new QueueInputManager(),
                output);

            // Act
            combatHelper.CombatRunner(player, [boss]);

            // Assert
            Assert.IsTrue(
                player.CurrentHealth <= 0,
                "The boss should defeat the player after its phase transition.");

            Assert.AreEqual(
                14,
                boss.MaxHealth,
                "The 20-point Fire DoT should defeat the first phase and transition the boss to phase two.");

            Assert.AreEqual(
                14,
                boss.CurrentHealth,
                "The boss should have its phase-two health after transitioning.");

            Assert.IsTrue(
                output.WrittenLines.Any(line => line.Contains("phase 2")),
                "The elemental damage should trigger the phase-two transition.");
        }

        private sealed class LethalMonster() : Monster(new FixedRandomProvider())
        {
            private int AttackCount { get; set; }

            public Action? OnAttack { get; init; }

            public override AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies)
            {
                AttackCount++;
                OnAttack?.Invoke();

                target.CurrentHealth = 0;

                return new AttackResolutionResult(0, 0, DamageType.Martial, 0, 0, null, false, false)
                {
                    TargetDied = true
                };
            }
        }

        // ===========================================================================
    // 7. Additional combat scheduling and lifecycle integration
    // ===========================================================================

        /// <summary>
        /// Player wins a Speed tie against a monster.
        /// </summary>
        [TestMethod]
        public void CombatRunner_EqualSpeed_PlayerActsBeforeMonster()
        {
            // Arrange
            var order = new List<string>();

            var player = CreatePlayer(speed: 5);

            var monster = CreateEffectObservingMonster(
                "Equal Speed Monster",
                speed: 5);

            monster.OnAttack = _ => order.Add("Monster");

            var input = new QueueInputManager([3])
            {
                OnIntDequeued = _ => order.Add("Player")
            };

            var combatHelper = CreateCombatHelper(
                input,
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            CollectionAssert.AreEqual(
                new[] { "Player", "Monster" },
                order,
                "The player should act before a monster with equal effective Speed.");
        }

        /// <summary>
        /// The player receives exactly one scheduled turn per round,
        /// regardless of the number of living monsters.
        /// </summary>
        [TestMethod]
        public void CombatRunner_MultipleMonsters_PlayerActsOnlyOncePerRound()
        {
            // Arrange
            var order = new List<string>();

            var player = CreatePlayer(speed: 10);

            var firstMonster = CreateEffectObservingMonster(
                "First Monster",
                speed: 5);

            var secondMonster = CreateEffectObservingMonster(
                "Second Monster",
                speed: 1);

            firstMonster.OnAttack = _ => order.Add("First Monster");
            secondMonster.OnAttack = _ => order.Add("Second Monster");

            var input = new QueueInputManager([3, 3])
            {
                OnIntDequeued = _ => order.Add("Player")
            };

            var combatHelper = CreateCombatHelper(
                input,
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [firstMonster, secondMonster]);

            // Assert
            CollectionAssert.AreEqual(
                new[] { "Player", "First Monster", "Second Monster" },
                order,
                "The player should receive exactly one turn before the scheduled monster turns.");

            Assert.AreEqual(
                1,
                firstMonster.AttackCount,
                "The first monster should act once.");

            Assert.AreEqual(
                1,
                secondMonster.AttackCount,
                "The second monster should act once.");
        }

        /// <summary>
        /// A monster killed by the player before its scheduled turn is skipped.
        /// </summary>
        [TestMethod]
        public void CombatRunner_MonsterKilledBeforeScheduledTurn_DoesNotAct()
        {
            // Arrange
            var player = CreatePlayer(speed: 10);
            EquipTestWeapon(player);

            var monster = CreateEffectObservingMonster(
                "Defeated Monster",
                health: 1,
                speed: 1);

            var input = new QueueInputManager([1]); // Attack

            var combatHelper = CreateCombatHelper(
                input,
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(player, [monster]);

            // Assert
            Assert.IsTrue(
                monster.CurrentHealth <= 0,
                "The player should defeat the monster.");

            Assert.AreEqual(
                0,
                monster.AttackCount,
                "A monster killed before its scheduled turn must not attack.");
        }

        /// <summary>
        /// When a monster kills the player, all remaining scheduled turns stop.
        /// </summary>
        [TestMethod]
        public void CombatRunner_PlayerKilledByMonsterAttack_StopsRemainingTurns()
        {
            // Arrange
            var order = new List<string>();

            var player = CreatePlayer(
                speed: 1,
                health: 5);

            player.DodgeChance = 0;

            var lethalMonster = new LethalMonster
            {
                Name = "Lethal Monster",
                CurrentHealth = 100,
                MaxHealth = 100,
                AggressionLevel = 10,
                AttackPower = 100,
                DamageType = DamageType.Martial,
                OnAttack = () => order.Add("Lethal Monster")
            };

            var remainingMonster = CreateEffectObservingMonster(
                "Remaining Monster",
                speed: 5,
                killAfterAttack: int.MaxValue);

            remainingMonster.OnAttack = _ => order.Add("Remaining Monster");

            var input = new QueueInputManager()
            {
                OnIntDequeued = _ => order.Add("Player")
            };

            var combatHelper = CreateCombatHelper(
                input,
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(
                player,
                [lethalMonster, remainingMonster]);

            // Assert
            Assert.IsTrue(
                player.CurrentHealth <= 0,
                "The lethal monster should kill the player.");

            CollectionAssert.AreEqual(
                new[] { "Lethal Monster" },
                order,
                "No remaining monster or player turns should execute after player death.");

            Assert.AreEqual(
                0,
                remainingMonster.AttackCount,
                "The remaining monster must not act after the player dies.");
        }

        /// <summary>
        /// Monsters that are already dead when combat begins are excluded.
        /// </summary>
        [TestMethod]
        public void CombatRunner_DeadMonsterAtEncounterStart_DoesNotAct()
        {
            // Arrange
            var player = CreatePlayer(speed: 10);

            var deadMonster = CreateEffectObservingMonster(
                "Already Dead Monster");

            deadMonster.CurrentHealth = 0;

            var livingMonster = CreateEffectObservingMonster(
                "Living Monster",
                speed: 1);

            var input = new QueueInputManager([3]);

            var combatHelper = CreateCombatHelper(
                input,
                new CaptureOutputManager());

            // Act
            combatHelper.CombatRunner(
                player,
                [deadMonster, livingMonster]);

            // Assert
            Assert.AreEqual(
                0,
                deadMonster.AttackCount,
                "A monster that is dead at encounter start must not receive a scheduled turn.");

            Assert.AreEqual(
                1,
                livingMonster.AttackCount,
                "The living monster should receive its scheduled turn.");
        }

        /// <summary>
        /// Combat does not start a round when every monster is already dead.
        /// </summary>
        [TestMethod]
        public void CombatRunner_NoLivingMonsters_DoesNotStartRound()
        {
            // Arrange
            var player = CreatePlayer(
                maxResource: 100);
            player.Archetype.UseResource(75);

            var firstDeadMonster = CreateEffectObservingMonster(
                "First Dead Monster");

            var secondDeadMonster = CreateEffectObservingMonster(
                "Second Dead Monster");

            firstDeadMonster.CurrentHealth = 0;
            secondDeadMonster.CurrentHealth = 0;

            var inputCount = 0;

            var input = new QueueInputManager()
            {
                OnIntDequeued = _ => inputCount++
            };

            var output = new CaptureOutputManager();

            var combatHelper = CreateCombatHelper(input, output);

            // Act
            combatHelper.CombatRunner(
                player,
                [firstDeadMonster, secondDeadMonster]);

            // Assert
            Assert.AreEqual(
                0,
                inputCount,
                "No player input should be requested when there are no living monsters.");

            Assert.AreEqual(
                player.Archetype.CurrentResource,
                player.Archetype.MaxResource,
                "Player resources should be at full at the start of every combat encounter.");

            Assert.AreEqual(
                0,
                firstDeadMonster.AttackCount,
                "The first dead monster must not act.");

            Assert.AreEqual(
                0,
                secondDeadMonster.AttackCount,
                "The second dead monster must not act.");

            Assert.AreEqual(
                0,
                output.WrittenLines.Count(line => line.Contains("Your turn")),
                "The player should not receive a combat turn when no living monsters exist.");
        }

        private static Monster CreateStrategyMonster(string name, IMonsterStrategy strategy, int health = 100, decimal attackPower = 20M, decimal speed = 5M)
        {
            return new Monster(new FixedRandomProvider())
            {
                Name = name,
                Level = 1,
                CurrentHealth = health,
                MaxHealth = health,
                AttackPower = attackPower,
                DefensePower = 0,
                Resistance = 0,
                AggressionLevel = speed,
                DodgeChance = 0,
                DamageType = DamageType.Martial,
                Strategy = strategy,
                Skills = []
            };
        }

        private static SupportSkill CreateIntegrationSupportSkill(string name, StatType stat, TargetType targetType,
            int power = 25, int duration = 2, int cooldown = 5)
        {
            var skill = new SupportSkill
            {
                Name = name,
                RequiredLevel = 1,
                Power = power,
                Duration = stat == StatType.Health ? 0 : duration,
                Cooldown = cooldown,
                TargetType = targetType,
                SkillCategory = SkillCategory.Support,
                StatAffected = stat,
                SupportEffect = targetType == TargetType.SingleEnemy
                    ? SupportEffectType.Reduce
                    : SupportEffectType.Boost
            };

            skill.InitializeSkill(1);
            skill.ElapsedTime = cooldown;

            return skill;
        }

        private static MartialSkill CreateIntegrationDamageSkill(int power = 150, int cooldown = 3)
        {
            var skill = new MartialSkill
            {
                Name = "Test Damage Skill",
                RequiredLevel = 1,
                Power = power,
                Cooldown = cooldown,
                TargetType = TargetType.SingleEnemy,
                SkillCategory = SkillCategory.Basic,
                DamageType = DamageType.Martial
            };

            skill.InitializeSkill(1);
            skill.ElapsedTime = cooldown;

            return skill;
        }

        private sealed class ContextRecordingStrategy : IMonsterStrategy
        {
            public MonsterCombatContext? LastContext { get; private set; }

            public int ExecutionCount { get; private set; }

            public AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
            {
                LastContext = context;
                ExecutionCount++;

                context.Caster.CurrentHealth = 0;

                return new AttackResolutionResult(0, 0, DamageType.Martial, 0, 0, null, false, false);
            }
        }

        [TestMethod]
        public void CombatRunner_MonsterStrategy_ReceivesEncounterCombatContext()
        {
            var player = CreatePlayer(speed: 10);

            var strategy = new ContextRecordingStrategy();

            var caster = CreateStrategyMonster("Caster", strategy, speed: 5);
            var firstAlly = CreateEffectObservingMonster("First Ally", speed: 3);
            var secondAlly = CreateEffectObservingMonster("Second Ally", speed: 1);

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [caster, firstAlly, secondAlly]);

            Assert.AreEqual(1, strategy.ExecutionCount);
            Assert.IsNotNull(strategy.LastContext);

            Assert.AreSame(caster, strategy.LastContext.Caster);
            Assert.AreSame(player, strategy.LastContext.Target);

            Assert.IsTrue(strategy.LastContext.Allies.Any(ally => ReferenceEquals(ally, firstAlly)));
            Assert.IsTrue(strategy.LastContext.Allies.Any(ally => ReferenceEquals(ally, secondAlly)));
        }

        [TestMethod]
        public void CombatRunner_GuardianWithInjuredAlly_HealsAllyBeforeScheduledTurn()
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var guardian = CreateStrategyMonster(
                "Guardian",
                new GuardianStrategy(new MonsterSkillSelector()),
                speed: 5);

            guardian.Skills.Add(CreateIntegrationSupportSkill(
                "Emergency Heal",
                StatType.Health,
                TargetType.SingleAlly,
                power: 25));

            var ally = CreateEffectObservingMonster("Injured Ally", health: 100, speed: 1);
            ally.CurrentHealth = 20;

            var observedHealth = -1;

            ally.OnAttack = _ =>
            {
                observedHealth = ally.CurrentHealth;
                guardian.CurrentHealth = 0;
            };

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [guardian, ally]);

            // 20 current HP + 25% of 100 maximum HP.
            Assert.AreEqual(45, observedHealth);

            // Guardian still performs its 0.8x basic attack.
            Assert.AreEqual(484, player.CurrentHealth);
        }

        [TestMethod]
        public void CombatRunner_GuardianGroupHealing_RestoresMultipleAllies()
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var guardian = CreateStrategyMonster(
                "Guardian",
                new GuardianStrategy(new MonsterSkillSelector()),
                speed: 5);

            guardian.Skills.Add(CreateIntegrationSupportSkill(
                "Group Heal",
                StatType.Health,
                TargetType.AllAllies,
                power: 25));

            var first = CreateEffectObservingMonster("First Ally", health: 100, speed: 3);
            var second = CreateEffectObservingMonster("Second Ally", health: 100, speed: 1);

            first.CurrentHealth = 20;
            second.CurrentHealth = 60;

            var firstObservedHealth = -1;
            var secondObservedHealth = -1;

            first.OnAttack = _ => firstObservedHealth = first.CurrentHealth;

            second.OnAttack = _ =>
            {
                secondObservedHealth = second.CurrentHealth;
                guardian.CurrentHealth = 0;
            };

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [guardian, first, second]);

            Assert.AreEqual(45, firstObservedHealth);
            Assert.AreEqual(85, secondObservedHealth);
            Assert.AreEqual(484, player.CurrentHealth);
        }

        [TestMethod]
        public void CombatRunner_GuardianHealsFrozenAlly_AppliesHealingReduction()
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var guardian = CreateStrategyMonster(
                "Guardian",
                new GuardianStrategy(new MonsterSkillSelector()),
                speed: 5);

            guardian.Skills.Add(CreateIntegrationSupportSkill(
                "Emergency Heal",
                StatType.Health,
                TargetType.SingleAlly,
                power: 25));

            var ally = CreateEffectObservingMonster("Frozen Ally", health: 100, speed: 1);
            ally.CurrentHealth = 20;

            ally.ActiveEffectManager.Register(CreateElementalStatus(ElementalStatusEffectType.Frozen, power: 10,
                duration: 3));

            var observedHealth = -1;

            ally.OnAttack = _ =>
            {
                observedHealth = ally.CurrentHealth;
                guardian.CurrentHealth = 0;
            };

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [guardian, ally]);

            // 20 + (25 - 10) = 35.
            Assert.AreEqual(35, observedHealth);
        }

        [TestMethod]
        public void CombatRunner_GuardianHealing_DoesNotResurrectDefeatedAlly()
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var guardian = CreateStrategyMonster(
                "Guardian",
                new GuardianStrategy(new MonsterSkillSelector()),
                speed: 5);

            guardian.Skills.Add(CreateIntegrationSupportSkill(
                "Group Heal",
                StatType.Health,
                TargetType.AllAllies,
                power: 25));

            var defeated = CreateEffectObservingMonster("Defeated Ally");
            defeated.CurrentHealth = 0;

            var survivor = CreateEffectObservingMonster("Surviving Ally", speed: 1);
            survivor.CurrentHealth = 20;

            var observedHealth = -1;

            survivor.OnAttack = _ =>
            {
                observedHealth = survivor.CurrentHealth;
                guardian.CurrentHealth = 0;
            };

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [guardian, defeated, survivor]);

            Assert.AreEqual(45, observedHealth);
            Assert.AreEqual(0, defeated.CurrentHealth);
            Assert.AreEqual(0, defeated.AttackCount);
        }

        [TestMethod]
        public void CombatRunner_CommanderGroupBuff_IncreasesMultipleAlliesEffectiveAttack()
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var commander = CreateStrategyMonster(
                "Commander",
                new CommanderStrategy(new MonsterSkillSelector()),
                speed: 5);

            var buffSkill = CreateIntegrationSupportSkill(
                "Rally",
                StatType.Attack,
                TargetType.AllAllies,
                power: 25);

            commander.Skills.Add(buffSkill);

            var first = CreateEffectObservingMonster("First Ally", speed: 3);
            var second = CreateEffectObservingMonster("Second Ally", speed: 1);

            first.AttackPower = 40;
            second.AttackPower = 80;

            first.DamageType = DamageType.Martial;
            second.DamageType = DamageType.Martial;

            var firstObservedAttack = -1M;
            var secondObservedAttack = -1M;

            first.OnAttack = _ => firstObservedAttack = first.GetStat(StatType.Attack);

            second.OnAttack = _ =>
            {
                secondObservedAttack = second.GetStat(StatType.Attack);
                commander.CurrentHealth = 0;
            };

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [commander, first, second]);

            // Each recipient receives a modifier based on its own base stat.
            Assert.AreEqual(50, firstObservedAttack);
            Assert.AreEqual(100, secondObservedAttack);

            Assert.AreEqual(480, player.CurrentHealth);
        }

        [TestMethod]
        public void CombatRunner_CommanderBuffsAlly_AllyAttackUsesEffectiveAttackPower()
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var commander = CreateStrategyMonster(
                "Commander",
                new CommanderStrategy(new MonsterSkillSelector()),
                speed: 5);

            commander.Skills.Add(CreateIntegrationSupportSkill(
                "Rally",
                StatType.Attack,
                TargetType.SingleAlly,
                power: 50));

            var ally = new RecordingAttackingMonster
            {
                Name = "Attacking Ally",
                Level = 1,
                MaxHealth = 100,
                CurrentHealth = 100,
                AttackPower = 40,
                AggressionLevel = 3,
                DamageType = DamageType.Martial,
                DodgeChance = 0,
                Strategy = new DefaultStrategy(new EmptySkillSelector())
            };

            var observer = CreateEffectObservingMonster("Observer", speed: 1);

            observer.OnAttack = _ => commander.CurrentHealth = 0;

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [commander, ally, observer]);

            Assert.IsNotNull(ally.LastAttackResult);

            // Ally: 40 base Attack + 20 support modifier.
            Assert.AreEqual(60, ally.LastAttackResult.FinalStandardDamage);

            // Commander: 20 damage.
            // Ally: 60 damage.
            Assert.AreEqual(420, player.CurrentHealth);
        }

        [TestMethod]
        public void CombatRunner_StackedAttackBoosts_RespectAggregateBoostCap()
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var monster = new RecordingAttackingMonster
            {
                Name = "Boosted Monster",
                Level = 1,
                MaxHealth = 100,
                CurrentHealth = 100,
                AttackPower = 20,
                AggressionLevel = 1,
                DamageType = DamageType.Martial,
                Strategy = new DefaultStrategy(new EmptySkillSelector())
            };

            RegisterSupportEffect(monster, monster, power: 15);
            RegisterSupportEffect(monster, monster, power: 15);

            var effectiveAttackAtTurn = -1M;

            monster.BeforeAttack = _ => effectiveAttackAtTurn = monster.GetStat(StatType.Attack);

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster]);

            // Raw Attack: 20.
            // Combined boosts: 30.
            // Maximum permitted boost: 20.
            Assert.AreEqual(40, effectiveAttackAtTurn);

            Assert.IsNotNull(monster.LastAttackResult);
            Assert.AreEqual(40, monster.LastAttackResult.FinalStandardDamage);
            Assert.AreEqual(460, player.CurrentHealth);
        }

        [TestMethod]
        public void CombatRunner_StackedAttackReductions_RespectAggregateReductionCap()
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var monster = new RecordingAttackingMonster
            {
                Name = "Weakened Monster",
                Level = 1,
                MaxHealth = 100,
                CurrentHealth = 100,
                AttackPower = 20,
                AggressionLevel = 1,
                DamageType = DamageType.Martial,
                Strategy = new DefaultStrategy(new EmptySkillSelector())
            };

            RegisterSupportEffect(monster, monster, power: 10, supportEffect: SupportEffectType.Reduce);
            RegisterSupportEffect(monster, monster, power: 10, supportEffect: SupportEffectType.Reduce);

            var effectiveAttackAtTurn = -1M;

            monster.BeforeAttack = _ => effectiveAttackAtTurn = monster.GetStat(StatType.Attack);

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster]);

            // Maximum reduction: 60% of 20 = 12.
            Assert.AreEqual(8, effectiveAttackAtTurn);

            Assert.IsNotNull(monster.LastAttackResult);
            Assert.AreEqual(8, monster.LastAttackResult.FinalStandardDamage);
            Assert.AreEqual(492, player.CurrentHealth);
        }

        [TestMethod]
        public void CombatRunner_OpposingAttackModifiers_ApplyIndependentCaps()
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var monster = new RecordingAttackingMonster
            {
                Name = "Modified Monster",
                Level = 1,
                MaxHealth = 100,
                CurrentHealth = 100,
                AttackPower = 20,
                AggressionLevel = 1,
                DamageType = DamageType.Martial,
                Strategy = new DefaultStrategy(new EmptySkillSelector())
            };

            RegisterSupportEffect(monster, monster, power: 100);
            RegisterSupportEffect(monster, monster, power: 100, supportEffect: SupportEffectType.Reduce);

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster]);

            // 20 + capped boost of 20 - capped reduction of 12 = 28.
            Assert.IsNotNull(monster.LastAttackResult);
            Assert.AreEqual(28, monster.LastAttackResult.FinalStandardDamage);
            Assert.AreEqual(472, player.CurrentHealth);
        }

        [DataTestMethod]
        [DataRow(100, 20)]
        [DataRow(71, 20)]
        [DataRow(70, 24)]
        [DataRow(41, 24)]
        [DataRow(40, 27)]
        [DataRow(21, 27)]
        [DataRow(20, 30)]
        [DataRow(1, 30)]
        public void CombatRunner_BerserkerBasicAttack_AppliesHealthBasedMultiplier(int health, int expectedDamage)
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var monster = new RecordingAttackingMonster
            {
                Name = "Berserker",
                Level = 1,
                MaxHealth = 100,
                CurrentHealth = health,
                AttackPower = 20,
                AggressionLevel = 1,
                DamageType = DamageType.Martial,
                DodgeChance = 0,
                Strategy = new BerserkerStrategy(new MonsterSkillSelector())
            };

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster]);

            Assert.IsNotNull(monster.LastAttackResult);
            Assert.AreEqual(expectedDamage, monster.LastAttackResult.FinalStandardDamage);
            Assert.AreEqual(500 - expectedDamage, player.CurrentHealth);
        }

        [DataTestMethod]
        [DataRow(100, true, 28)]
        [DataRow(70, true, 28)]
        [DataRow(40, true, 28)]
        [DataRow(20, false, 30)]
        public void CombatRunner_BerserkerDamageSelection_AccountsForHealthBasedBasicAttackDamage(int health,
            bool expectedSkill, int expectedDamage)
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var monster = new RecordingAttackingMonster
            {
                Name = "Berserker",
                Level = 1,
                MaxHealth = 100,
                CurrentHealth = health,
                AttackPower = 20,
                AggressionLevel = 1,
                DamageType = DamageType.Martial,
                DodgeChance = 0,
                Strategy = new BerserkerStrategy(new MonsterSkillSelector())
            };

            var damageSkill = CreateIntegrationDamageSkill(power: 140);
            monster.Skills.Add(damageSkill);

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster]);

            Assert.IsNotNull(monster.LastAttackResult);
            Assert.AreEqual(expectedDamage, monster.LastAttackResult.FinalStandardDamage);
            Assert.AreEqual(500 - expectedDamage, player.CurrentHealth);

            if (expectedSkill)
            {
                Assert.IsNotNull(monster.LastAttackResult.SkillResult);
                Assert.AreSame(damageSkill, monster.LastAttackResult.SkillResult.Skill);
            }
            else
            {
                Assert.IsNull(monster.LastAttackResult.SkillResult);
            }
        }

        [TestMethod]
        public void CombatRunner_TacticianCriticalHealth_SelectsHealingOverDamage()
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var monster = CreateStrategyMonster(
                "Tactician",
                new TacticianStrategy(new MonsterSkillSelector()),
                attackPower: 20,
                speed: 5);

            monster.CurrentHealth = 20;

            var healingSkill = CreateIntegrationSupportSkill(
                "Recovery",
                StatType.Health,
                TargetType.Self,
                power: 25);

            var damageSkill = CreateIntegrationDamageSkill(power: 200);

            monster.Skills.Add(healingSkill);
            monster.Skills.Add(damageSkill);

            var observer = CreateEffectObservingMonster("Observer", speed: 1);

            var healthAfterAction = -1;

            observer.OnAttack = _ =>
            {
                healthAfterAction = monster.CurrentHealth;
                monster.CurrentHealth = 0;
            };

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster, observer]);

            // Basic attack: 20.
            // Damage skill score: 40.
            // Healing score: 20 + 25 * 1.5 = 57.5.
            Assert.AreEqual(45, healthAfterAction);
            Assert.AreEqual(480, player.CurrentHealth);
        }

        [TestMethod]
        public void CombatRunner_TacticianMinorInjury_SelectsDamageOverHealing()
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var monster = CreateStrategyMonster(
                "Tactician",
                new TacticianStrategy(new MonsterSkillSelector()),
                attackPower: 20,
                speed: 5);

            monster.CurrentHealth = 95;

            monster.Skills.Add(CreateIntegrationSupportSkill(
                "Recovery",
                StatType.Health,
                TargetType.Self,
                power: 25));

            monster.Skills.Add(CreateIntegrationDamageSkill(power: 200));

            var observer = CreateEffectObservingMonster("Observer", speed: 1);

            var healthAfterAction = -1;

            observer.OnAttack = _ =>
            {
                healthAfterAction = monster.CurrentHealth;
                monster.CurrentHealth = 0;
            };

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster, observer]);

            // Healing score: 20 + 5 * 0.40 = 22.
            // Damage skill score: 40.
            Assert.AreEqual(95, healthAfterAction);
            Assert.AreEqual(460, player.CurrentHealth);
        }

        [TestMethod]
        public void CombatRunner_TacticianSelectsOffensiveBuff_FollowUpAttackUsesBoostedStat()
        {
            var player = CreatePlayer(speed: 10, health: 500);

            var monster = CreateStrategyMonster(
                "Tactician",
                new TacticianStrategy(new MonsterSkillSelector()),
                attackPower: 20,
                speed: 5);

            var buffSkill = CreateIntegrationSupportSkill(
                "Power Boost",
                StatType.Attack,
                TargetType.Self,
                power: 50,
                duration: 3,
                cooldown: 5);

            monster.Skills.Add(buffSkill);
            monster.Skills.Add(CreateIntegrationDamageSkill(power: 150));

            var observer = CreateEffectObservingMonster("Observer", speed: 1);

            var effectiveAttack = -1M;
            var buffPresent = false;

            observer.OnAttack = _ =>
            {
                effectiveAttack = monster.GetStat(StatType.Attack);

                buffPresent = monster.ActiveEffectManager.ActiveEffects.Any(effect =>
                    ReferenceEquals(effect.SourceSkill, buffSkill));

                monster.CurrentHealth = 0;
            };

            var combatHelper = CreateCombatHelper(new QueueInputManager([3]), new CaptureOutputManager());

            combatHelper.CombatRunner(player, [monster, observer]);

            // Damage skill score = 30.
            // Buff score = 20 + (10 * 4 * 0.65) = 46.
            // Actual follow-up attack = 20 + 10 = 30.
            Assert.IsTrue(buffPresent);
            Assert.AreEqual(30, effectiveAttack);
            Assert.AreEqual(470, player.CurrentHealth);
        }
    }