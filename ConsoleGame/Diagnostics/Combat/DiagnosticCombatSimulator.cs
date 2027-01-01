using ConsoleGame.Diagnostics.Progression;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Combat.DiagnosticCombatDecisionHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticThreatAssessmentHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGame.Diagnostics.Reporting.CombatEnduranceReporter;

namespace ConsoleGame.Diagnostics.Combat;

public static class DiagnosticCombatSimulator
{
    public const int MAXIMUM_ROUNDS = 250;
    public const int DEFAULT_WEAPONLESS_GRACE_ROUNDS = 5;

    private readonly record struct TargetHealthObservation(Monster Target, int HealthBefore);
    private readonly record struct EquipmentDurabilityObservation(Item Item, int DurabilityBefore);

    public static EncounterOutcome Encounter(Player player, List<Monster> monsters,
        CombatRoundCoordinator coordinator, CombatSkillHelper skillHelper, CombatPolicy policy,
        CombatEnduranceStats s, bool traceCombat, Action? onRoundStarted = null,
        Action? onRoundCompleted = null, Action? beforeCleanup = null,
        Action<Monster>? onBeforeMonsterTurn = null, bool restoreResource = true,
        Action<int>? onResourceObserved = null,
        CombatDecisionPolicy decisionPolicy = CombatDecisionPolicy.Legacy, Action? onEncounterStarted = null,
        Action<EncounterOutcome>? onEncounterFinished = null,
        Action<EncounterFailureSnapshot>? onEncounterFailure = null,
        int iteration = 0, int failureHistoryLimit = 100, bool maintenanceAware = false,
        Action<DoTEffectResult>? onPlayerDoTResolved = null,
        Action<Monster, DoTEffectResult>? onMonsterDoTResolved = null,
        Action<PlayerDeathAttribution?>? onPlayerDeathAttribution = null,
        int weaponlessGraceRounds = DEFAULT_WEAPONLESS_GRACE_ROUNDS,
        Action<WeaponlessCombatObservation, EncounterOutcome>? onWeaponlessObserved = null,
        AdaptiveProgressionOptions? readinessOptions = null, EquipmentInvestmentContext? investmentContext = null,
        IReadOnlyList<EquipmentInvestmentDecisionSnapshot>? recentInvestments = null,
        int? estimatedBasicAttacksRequired = null)
    {
        using var profileEncounter = DiagnosticProfiler.Measure(ProfileArea.Encounter, allocations: true);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(monsters);
        ArgumentNullException.ThrowIfNull(coordinator);
        ArgumentNullException.ThrowIfNull(skillHelper);
        ArgumentNullException.ThrowIfNull(s);

        if (!Enum.IsDefined(policy))
            throw new ArgumentOutOfRangeException(nameof(policy));

        if (!Enum.IsDefined(decisionPolicy))
            throw new ArgumentOutOfRangeException(nameof(decisionPolicy));

        if (onEncounterFailure != null)
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(failureHistoryLimit);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(weaponlessGraceRounds);

        ValidateOpeningPopulation(monsters);

        coordinator.ConfigureDamageResolvers(player, monsters);

        if (restoreResource)
            player.RecoverAllResourcePower();

        ObserveResource();

        // -------------------------------------------------------
        // Encounter state
        // -------------------------------------------------------

        // Combat scores may be reused across turns, but EquipBest refreshes the live usable loadout before every ranking.
        DiagnosticEquipmentScoreContext? equipmentScores = null;
        var startingMonsters = monsters.Where(m => m.CurrentHealth > 0).ToArray();
        var startingLivingMonsters = startingMonsters.Length;

        var encounterStrategyKeys = startingMonsters.ToDictionary<Monster, Monster, MonsterStrategyKey>(
            monster => monster,
            monster => new MonsterStrategyKey(monster.BehaviorType, monster.ThreatLevel),
            ReferenceEqualityComparer.Instance);

        var initialRounds = s.Rounds;
        var initialDirectKills = s.DirectHitKills;
        var initialDoTKills = s.DotKills;
        var initialIncomingDoTTicks = s.IncomingDoT.Ticks;
        var initialIncomingDoTDamage = s.IncomingDoT.ActualHealthRemoved;
        var initialOutgoingLethalTicks = s.OutgoingDoT.LethalTicks;

        long actualPlayerHPDamage = 0;
        long actualDirectPlayerHPDamage = 0;
        long actualDoTPlayerHPDamage = 0;

        var currentRound = 0;

        var monstersWithExecutedActions = new HashSet<Monster>(ReferenceEqualityComparer.Instance);
        var defeatedBeforeFirstAction = new HashSet<Monster>(ReferenceEqualityComparer.Instance);

        var directlyKilledMonsters = new HashSet<Monster>(ReferenceEqualityComparer.Instance);
        var dotKilledMonsters = new HashSet<Monster>(ReferenceEqualityComparer.Instance);

        var observedFirstRound = false;
        var acted = false;
        var roundOpen = false;

        EncounterOutcome? finalOutcome = null;
        PlayerDeathAttribution? deathAttribution = null;
        DiagnosticEncounterFailureCapture? failureCapture = null;
        ThreatTimeline? currentTimeline = null;

        // Encounter-local grace periods. Round zero denotes weaponless entry; the round
        // of a mid-combat break never counts toward the five additional full rounds.
        var enteredWithoutUsableWeapon = false;
        int? firstWeaponlessRound = null;
        int? weaponlessPeriodStartRound = null;
        var gracePeriodsStarted = 0;
        var completedWeaponlessGraceRounds = 0;
        var consecutiveWeaponlessGraceRounds = 0;
        var longestWeaponlessGracePeriod = 0;
        var weaponlessPlayerTurns = 0;
        var unarmedDamageSkillActivations = 0;
        var unarmedSupportActivations = 0;
        var weaponRecoveries = 0;

        void ObserveWeaponState()
        {
            if (GetEquippedWeapon(player) == null)
            {
                if (weaponlessPeriodStartRound.HasValue) return;
                firstWeaponlessRound ??= currentRound;
                // A final killing blow can also break the weapon; no new grace period
                // is needed when combat is already terminal.
                if (player.CurrentHealth <= 0 || !startingMonsters.Any(m => m.CurrentHealth > 0)) return;
                weaponlessPeriodStartRound = currentRound;
                consecutiveWeaponlessGraceRounds = 0;
                gracePeriodsStarted++;
                if (traceCombat)
                    Console.WriteLine(
                        $"[WEAPONLESS] Grace period started at round {currentRound}; limit={weaponlessGraceRounds}.");
            }
            else if (weaponlessPeriodStartRound.HasValue)
            {
                weaponlessPeriodStartRound = null;
                consecutiveWeaponlessGraceRounds = 0;
                weaponRecoveries++;
                if (traceCombat)
                    Console.WriteLine(
                        $"[WEAPONLESS] Usable weapon recovered at round {currentRound}; grace period reset.");
            }
        }

        WeaponlessCombatObservation CaptureWeaponlessObservation(EncounterOutcome outcome) => new(
            weaponlessGraceRounds, enteredWithoutUsableWeapon, firstWeaponlessRound, gracePeriodsStarted,
            completedWeaponlessGraceRounds, consecutiveWeaponlessGraceRounds, longestWeaponlessGracePeriod,
            weaponlessPlayerTurns, unarmedDamageSkillActivations, unarmedSupportActivations, weaponRecoveries,
            outcome == EncounterOutcome.WeaponlessStall);

        void RecordActivatedSkill(Skill skill)
        {
            // Called by the decision helper after a successful activation, before any basic follow-up.
            // Do not infer skill category from damage or cooldown deltas (zero-damage and zero-CD skills exist).
            if (GetEquippedWeapon(player) != null) return;
            if (skill is DamageSkill) unarmedDamageSkillActivations++;
            else if (skill is SupportSkill) unarmedSupportActivations++;
        }


        // -------------------------------------------------------
        // Resource observation
        // -------------------------------------------------------

        void ObserveResource()
        {
            var resource = player.Archetype.CurrentResource;

            if (resource < 0 || resource > player.Archetype.MaxResource)
                throw new InvalidOperationException("Observed player resource is outside its capacity.");

            onResourceObserved?.Invoke(resource);
        }

        // -------------------------------------------------------
        // Strategy statistics
        // -------------------------------------------------------

        MonsterStrategyKey GetStrategyKey(Monster monster)
        {
            if (encounterStrategyKeys.TryGetValue(monster, out var assignedKey))
                return assignedKey;

            throw new InvalidOperationException(
                $"Combat observation received for an unknown encounter monster: {monster.Name}.");
        }

        MonsterStrategyStats GetStrategyStats(Monster monster)
        {
            return s.GetStrategyStats(GetStrategyKey(monster));
        }

        void RecordEncounterExposure()
        {
            if (startingLivingMonsters > 0)
                s.ObservedCombatEncounters++;

            foreach (var group in encounterStrategyKeys.Values.GroupBy(key => key))
            {
                var strategy = s.GetStrategyStats(group.Key);

                checked
                {
                    strategy.EncountersPresent++;
                    strategy.MonstersEncountered += group.Count();
                }
            }
        }

        // -------------------------------------------------------
        // Initiative tracking
        // -------------------------------------------------------

        void OnRoundScheduled(IReadOnlyList<CombatTurn> turns)
{
    using var profileRoundScheduling = DiagnosticProfiler.Measure(ProfileArea.RoundScheduling, allocations: true);

    DiagnosticProfiler.Add(ProfileCount.RoundsScheduled);
    ArgumentNullException.ThrowIfNull(turns);

    var playerTurnCount = 0;
    var monsterTurnCount = 0;
    var playerEffectiveSpeed = 0M;
    var hasNegativeSpeed = false;

    foreach (var turn in turns)
    {
        if (turn.EffectiveSpeed < 0M)
            hasNegativeSpeed = true;

        if (turn.Type == CombatantType.Player)
        {
            playerTurnCount++;
            playerEffectiveSpeed = turn.EffectiveSpeed;
        }
        else if (turn.Type == CombatantType.Monster)
        {
            monsterTurnCount++;
        }
    }

    if (playerTurnCount != 1)
        throw new InvalidOperationException("Scheduled combat round must contain exactly one player turn.");

    if (hasNegativeSpeed)
        throw new InvalidOperationException("Negative effective combat speed.");

    if (monsterTurnCount == 0)
        throw new InvalidOperationException("Scheduled combat round contains no enemy turns.");

    checked
    {
        s.InitiativeRounds++;

        s.PlayerEffectiveSpeedTotal += playerEffectiveSpeed;
        s.PlayerEffectiveSpeedSamples++;

        foreach (var turn in turns)
        {
            if (turn.Type != CombatantType.Monster)
                continue;

            s.MonsterEffectiveSpeedTotal += turn.EffectiveSpeed;
            s.MonsterEffectiveSpeedSamples++;

            // A tie is counted for every enemy matching the player's speed.
            if (turn.EffectiveSpeed == playerEffectiveSpeed)
                s.InitiativeTies++;
        }
    }

    // Copy the actual frozen schedule; never re-sort the current round after speed changes.
    currentTimeline = new ThreatTimeline(Array.AsReadOnly(turns.ToArray()));

    if (failureCapture != null)
    {
        using var profileFailureThreatAssessment = DiagnosticProfiler.Measure(ProfileArea.FailureThreatAssessment, allocations: true);

        failureCapture.RecordPreActionThreat(currentRound, AssessBeforePlayerAction(player, startingMonsters, currentTimeline.CurrentRound));
    }

    var playerFirst = turns[0].Type == CombatantType.Player;

    if (playerFirst)
        s.PlayerFirstRounds++;

    if (observedFirstRound)
        return;

    observedFirstRound = true;

    if (playerFirst)
        s.PlayerFirstEncounters++;
}

        // -------------------------------------------------------
        // Monster turn tracking
        // -------------------------------------------------------

        void OnMonsterTurnStarted(Monster monster)
        {
            s.ExecutedEnemyTurns++;

            GetStrategyStats(monster).TurnsStarted++;
        }

        void OnMonsterActionExecuting(Monster monster)
        {
            monstersWithExecutedActions.Add(monster);

            GetStrategyStats(monster).ActionsExecuted++;
        }

        void RecordMonsterDefeatedBeforeFirstAction(Monster monster)
        {
            if (monster.CurrentHealth > 0 ||
                monstersWithExecutedActions.Contains(monster) ||
                !defeatedBeforeFirstAction.Add(monster))
            {
                return;
            }

            s.MonstersDefeatedBeforeFirstAction++;

            GetStrategyStats(monster).MonstersDefeatedBeforeFirstAction++;
        }

        void OnMonsterTurnSkipped(Monster monster)
        {
            s.ScheduledEnemyTurnsSkipped++;
            s.EnemyTurnsPreventedByDefeat++;

            RecordMonsterDefeatedBeforeFirstAction(monster);
        }

        void OnMonsterActionPrevented(Monster monster)
        {
            s.EnemyActionsPreventedByDefeat++;
            s.EnemyTurnsPreventedByDefeat++;

            RecordMonsterDefeatedBeforeFirstAction(monster);
        }

        // -------------------------------------------------------
        // Player death attribution
        // -------------------------------------------------------

        void RecordDoTPlayerDeath(DoTEffectResult result)
        {
            if (!result.TargetDied)
                return;

            if (deathAttribution != null)
                throw new InvalidOperationException("Multiple lethal player combat events were recorded.");

            if (!result.HasHealthAccounting || result.TargetHealthBefore is not > 0)
                throw new InvalidOperationException("Lethal player DoT is missing valid health accounting.");

            var monster = result.SourceCaster as Monster;

            MonsterStrategyKey? key = monster == null ? null : GetStrategyKey(monster);

            deathAttribution = new PlayerDeathAttribution(
                PlayerDeathCause.ElementalDoT,
                monster?.Name,
                monster?.Id,
                monster?.Level,
                key?.Behavior,
                key?.Threat,
                result.SourceSkill is Skill skill ? skill.Name : null,
                null,
                result.Element,
                result.TargetHealthBefore.Value,
                0,
                result.FinalDamage,
                currentRound);

            if (monster == null)
                return;

            var strategy = GetStrategyStats(monster);

            strategy.PlayerDeathsCaused++;
            strategy.DoTPlayerKills++;

            if (monster.CurrentHealth <= 0)
                strategy.PosthumousDoTPlayerKills++;
        }

        void RecordDirectPlayerDeath(Monster monster, AttackResolutionResult result, int playerHealthBefore)
        {
            if (playerHealthBefore <= 0 || player.CurrentHealth > 0)
                return;

            if (deathAttribution != null)
                throw new InvalidOperationException("Multiple lethal player combat events were recorded.");

            if (result.IsDodged)
                throw new InvalidOperationException("Dodged monster attack caused a player death.");

            var skill = result.SkillResult?.Skill;
            var key = GetStrategyKey(monster);

            var cause = skill switch
            {
                BossSkill => PlayerDeathCause.BossSkill,
                UltimateSkill => PlayerDeathCause.UltimateSkill,
                DamageSkill => PlayerDeathCause.DamageSkill,
                _ => PlayerDeathCause.BasicAttack
            };

            deathAttribution = new PlayerDeathAttribution(
                cause,
                monster.Name,
                monster.Id,
                monster.Level,
                key.Behavior,
                key.Threat,
                skill is DamageSkill ? skill.Name : null,
                skill is SupportSkill ? skill.Name : null,
                result.Element,
                playerHealthBefore,
                result.FinalStandardDamage,
                result.FinalElementalDamage,
                currentRound);

            var strategy = GetStrategyStats(monster);

            strategy.PlayerDeathsCaused++;
            strategy.DirectPlayerKills++;
        }

        // -------------------------------------------------------
        // Monster support tracking
        // -------------------------------------------------------

        void OnMonsterSupportResolved(Monster monster, SkillResolutionResult result)
        {
            ArgumentNullException.ThrowIfNull(result);

            if (result.Skill is not SupportSkill)
                throw new InvalidOperationException("Monster support event contains a non-support skill.");

            if (result.SupportResults.Count == 0 || result.AttackResults.Count != 0)
                throw new InvalidOperationException("Invalid structured monster support resolution.");

            GetStrategyStats(monster).AddSupport(monster, result);
        }

        // -------------------------------------------------------
        // Monster attack tracking
        // -------------------------------------------------------

        void OnMonsterAttackResolved(Monster monster, AttackResolutionResult result, int _, int playerHealthBefore)
        {
            ValidateAttackResult(result);

            var resolved = (long)result.FinalStandardDamage + result.FinalElementalDamage;

            var removed = (long)playerHealthBefore - Math.Max(0, player.CurrentHealth);

            if (playerHealthBefore <= 0 || removed < 0 ||
                removed != Math.Min((long)playerHealthBefore, resolved))
            {
                throw new InvalidOperationException("Monster attack actual HP removal does not reconcile.");
            }

            if (result.TargetDied != (player.CurrentHealth <= 0))
                throw new InvalidOperationException("Monster attack death result does not reconcile.");

            var strategy = GetStrategyStats(monster);

            checked
            {
                s.EnemyAttackAttempts++;
                strategy.AttackAttempts++;

                if (result.IsDodged)
                {
                    s.DodgedEnemyAttacks++;
                    strategy.AttacksDodged++;
                }
                else
                {
                    s.EnemyAttacksLanded++;
                    strategy.AttacksLanded++;
                }

                strategy.StandardDamageDealt += result.FinalStandardDamage;
                strategy.ElementalDamageDealt += result.FinalElementalDamage;

                actualPlayerHPDamage += removed;
                actualDirectPlayerHPDamage += removed;

                strategy.ActualPlayerHPDamage += removed;
            }

            switch (result.SkillResult?.Skill)
            {
                case BossSkill:
                    strategy.BossSkillsUsed++;
                    break;

                case UltimateSkill:
                    strategy.UltimateSkillsUsed++;
                    break;

                case DamageSkill:
                    strategy.DamageSkillsUsed++;
                    break;

                case SupportSkill:
                case null:
                    strategy.BasicAttacks++;
                    break;

                default:
                    throw new InvalidOperationException("Unsupported resolved monster attack skill.");
            }

            RecordDirectPlayerDeath(monster, result, playerHealthBefore);
        }

        // -------------------------------------------------------
        // Incoming DoT strategy attribution
        // -------------------------------------------------------

        void RecordMonsterDoTTick(DoTEffectResult result)
        {
            ValidateDoTResult(result);

            if (result.SourceCaster is not Monster monster)
            {
                checked
                {
                    s.UnattributedDoTTicks++;
                    s.UnattributedDoTDamage += result.FinalDamage;
                    s.UnattributedDoTHPDamage += result.ActualHealthRemoved;
                }

                return;
            }

            var strategy = GetStrategyStats(monster);

            checked
            {
                strategy.DoTTicks++;

                strategy.RawDoTDamage += result.InitialDamage;
                strategy.DoTDamageDealt += result.FinalDamage;

                strategy.DoTDamagePrevented += result.DamagePrevented;
                strategy.DoTDamageAmplified += result.DamageAmplified;
                strategy.DoTRoundingAdjustment += result.RoundingAdjustment;

                strategy.ActualDoTHPDamage += result.ActualHealthRemoved;
                strategy.ActualPlayerHPDamage += result.ActualHealthRemoved;

                if (result.FinalDamage > 0)
                    strategy.DamagingDoTTicks++;

                if (monster.CurrentHealth <= 0)
                {
                    strategy.PosthumousDoTTicks++;
                    strategy.PosthumousDoTDamage += result.FinalDamage;
                }
            }
        }

        // -------------------------------------------------------
        // Monster defeat classification
        // -------------------------------------------------------

        void RecordDirectMonsterDefeat(Monster monster, int healthBefore)
        {
            if (healthBefore <= 0 || monster.CurrentHealth > 0)
                return;

            if (dotKilledMonsters.Contains(monster))
                throw new InvalidOperationException("DoT defeat was also classified as a direct-hit defeat.");

            // Basic attack events and post-action observations can both
            // observe the same defeat. Record each monster only once.
            if (!directlyKilledMonsters.Add(monster))
                return;

            s.DirectHitKills++;

            if (healthBefore == monster.MaxHealth)
                s.OneHitKills++;

            RecordMonsterDefeatedBeforeFirstAction(monster);
        }

        void RecordDoTMonsterDefeat(Monster monster)
        {
            if (monster.CurrentHealth > 0)
                throw new InvalidOperationException("Lethal DoT observation recorded for a living monster.");

            if (directlyKilledMonsters.Contains(monster))
                throw new InvalidOperationException("Direct-hit defeat was also classified as a DoT defeat.");

            if (!dotKilledMonsters.Add(monster))
                throw new InvalidOperationException("Duplicate lethal monster DoT observation.");

            s.DotKills++;

            RecordMonsterDefeatedBeforeFirstAction(monster);
        }

        // -------------------------------------------------------
        // Player basic attack tracking
        // -------------------------------------------------------

        void OnBasicAttackResolved(Player _, ITargetable target, AttackResolutionResult result, int targetHealthBefore)
        {
            ValidateAttackResult(result);

            checked
            {
                s.BasicAttackResolvedDamage += (long)result.FinalStandardDamage + result.FinalElementalDamage;

                if (result.IsDodged)
                    s.DodgedPlayerAttacks++;
            }

            if (target is Monster monster && result.TargetDied)
                RecordDirectMonsterDefeat(monster, targetHealthBefore);
        }

        // -------------------------------------------------------
        // Player DoT processing
        // -------------------------------------------------------

        bool ProcessPlayerDoT()
        {
            var healthBeforeDoT = player.CurrentHealth;

            var dots = player.ActiveEffectManager.ProcessDoTTicks(player);

            var removed = (long)healthBeforeDoT - Math.Max(0, player.CurrentHealth);

            if (removed < 0 || !dots.HasCompleteHealthAccounting ||
                removed != dots.TotalActualHealthRemoved)
            {
                throw new InvalidOperationException("Incoming DoT health accounting does not reconcile.");
            }

            if (dots.TargetDied != (player.CurrentHealth <= 0))
                throw new InvalidOperationException("Incoming DoT death result does not reconcile.");

            foreach (var result in dots.EffectResults)
                ValidateDoTResult(result);

            s.IncomingDoT.Add(dots);

            checked
            {
                actualPlayerHPDamage += removed;
                actualDoTPlayerHPDamage += removed;
            }

            foreach (var result in dots.EffectResults)
            {
                RecordMonsterDoTTick(result);

                if (result.TargetDied)
                    RecordDoTPlayerDeath(result);

                onPlayerDoTResolved?.Invoke(result);
            }

            return player.CurrentHealth > 0 && !dots.TargetDied;
        }

        // -------------------------------------------------------
        // Player combat decisions
        // -------------------------------------------------------

        void EquipForCombat()
        {
            if (maintenanceAware && investmentContext != null)
                EquipBest(player, s, policy, s.RepairThreshold, investmentContext,
                    equipmentScores ??= new DiagnosticEquipmentScoreContext(player, investmentContext),
                    recordUpgrades: false);
            else if (maintenanceAware)
                EquipBest(player, s, policy, s.RepairThreshold, recordUpgrades: false);
            else
                EquipBest(player, s);
        }

        void RecoverWeaponIfAvailable()
        {
            // Observe the actual break before replacing the weapon, so immediate recovery
            // remains visible without charging a full grace round.
            ObserveWeaponState();
            if (player.CurrentHealth <= 0 || GetEquippedWeapon(player) != null ||
                !startingMonsters.Any(m => m.CurrentHealth > 0) ||
                !player.Inventory.Items.OfType<Weapon>().Any(w => Compatible(player, w))) return;

            EquipForCombat();
            ObserveWeaponState();
        }

        void ExecuteBasicAttack(List<Monster> targets)
        {
            BasicAttack(player, targets, s);
            // Production immediately unequips broken items. Re-evaluate a usable backup
            // before the next enemy action, but do not change production combat mechanics.
            RecoverWeaponIfAvailable();
        }

        void ExecutePlayerAction(List<Monster> targets)
        {
            using var profilePlayerAction = DiagnosticProfiler.Measure(ProfileArea.PlayerAction, allocations: true);

            ObserveWeaponState();
            EquipForCombat();
            ObserveWeaponState();

            // Equipment changes may cause an out-of-attack death.
            if (player.CurrentHealth <= 0) return;

            if (GetEquippedWeapon(player) == null)
                weaponlessPlayerTurns++;

            var timeline = currentTimeline ??
                           throw new InvalidOperationException(
                               "Player action has no frozen diagnostic round schedule.");

            ThreatAssessment? actionThreat = null;

            if (failureCapture != null)
            {
                using var profileFailureThreatAssessment =
                    DiagnosticProfiler.Measure(ProfileArea.FailureThreatAssessment, allocations: true);

                actionThreat = AssessAtPlayerAction(player, targets, timeline);

                failureCapture.RecordActionThreat(currentRound, actionThreat.Value);
            }

            if (policy == CombatPolicy.BasicOnly)
            {
                ExecuteBasicAttack(targets);
                return;
            }

            if (decisionPolicy == CombatDecisionPolicy.ThreatAware)
            {
                if (!TryUseThreatAwareAction(player, targets, skillHelper, policy, s, out var threatFollowUp,
                        maintenanceAware, timeline, onSkillActivated: RecordActivatedSkill,
                        initialThreat: actionThreat))
                {
                    TryThreatAwareFallbackConsumable(player, targets, policy, s, maintenanceAware, timeline);

                    if (GetEquippedWeapon(player) != null)
                        ExecuteBasicAttack(targets);
                }
                else if (threatFollowUp && GetEquippedWeapon(player) != null)
                {
                    ExecuteBasicAttack(targets);
                }

                return;
            }

            // Legacy retains historical action ordering and unarmed basic-attempt accounting.
            if (UseSupply(player, policy, s, maintenanceAware))
            {
                ExecuteBasicAttack(targets);
                return;
            }

            if (policy == CombatPolicy.Skills && UseSkill(player, targets, skillHelper, s, out var followUp,
                    onSkillActivated: RecordActivatedSkill))
            {
                if (followUp)
                    ExecuteBasicAttack(targets);

                return;
            }

            TryPreventativeConsumable(player, policy, s, maintenanceAware);
            ExecuteBasicAttack(targets);
        }

        // -------------------------------------------------------
        // Player turn execution
        // -------------------------------------------------------

        bool ExecutePlayerTurn(List<Monster> alive)
        {
            using var profilePlayerTurn = DiagnosticProfiler.Measure(ProfileArea.PlayerTurn, allocations: true);

            if (!ProcessPlayerDoT())
                return false;

            // Preserve stable ordering for monsters with identical health.
            var targets = alive.Where(monster => monster.CurrentHealth > 0)
                .OrderBy(monster => monster.CurrentHealth)
                .ToList();

            if (targets.Count == 0)
                return false;

            var healthBeforeAction = new TargetHealthObservation[targets.Count];

            for (var i = 0; i < targets.Count; i++)
            {
                var target = targets[i];

                healthBeforeAction[i] = new TargetHealthObservation(target, target.CurrentHealth);
            }

            try
            {
                ExecutePlayerAction(targets);

                acted = true;
            }
            finally
            {
                // Observe expenditure before the coordinator performs
                // natural end-of-round resource recovery.
                ObserveResource();
            }

            foreach (var observation in healthBeforeAction)
            {
                if (observation.Target.CurrentHealth <= 0)
                    RecordDirectMonsterDefeat(observation.Target, observation.HealthBefore);
            }

            foreach (var target in targets)
            {
                if (target.CurrentHealth <= 0)
                    CombatCleanUp.CleanupDeadMonster(target, player, alive);
            }

            return player.CurrentHealth > 0;
        }

        // -------------------------------------------------------
        // Equipment accounting
        // -------------------------------------------------------

        void RecordEquipmentBreaks(List<EquipmentDurabilityObservation> durability)
        {
            foreach (var observation in durability)
            {
                var item = observation.Item;
                var old = observation.DurabilityBefore;

                if (item.Durability < 0)
                    throw new InvalidOperationException("Negative equipment durability.");

                if (old <= 0 || item.Durability > 0)
                    continue;

                if (item is Weapon weapon)
                {
                    s.WeaponBreaks++;

                    if (weapon.EquippedRune != null)
                        s.RunedWeaponsBroken++;
                }
                else if (item is Armor armor)
                {
                    s.ArmorBreaks++;

                    if (armor.EquippedRune != null)
                        s.RunedArmorBroken++;
                }
            }
        }

        List<EquipmentDurabilityObservation> CaptureDurability()
        {
            var observations = new List<EquipmentDurabilityObservation>();

            foreach (var item in player.Inventory.Items)
            {
                if (item is Weapon or Armor)
                    observations.Add(new EquipmentDurabilityObservation(item, item.Durability));
            }

            return observations;
        }

        // -------------------------------------------------------
        // Weaponless grace-period accounting
        // -------------------------------------------------------

        void ObserveCompletedGraceRound()
        {
            ObserveWeaponState();
            if (!weaponlessPeriodStartRound.HasValue || currentRound <= weaponlessPeriodStartRound.Value) return;
            if (consecutiveWeaponlessGraceRounds >= weaponlessGraceRounds)
                throw new InvalidOperationException(
                    "Weaponless grace period exceeded its configured limit without recovery or termination.");
            completedWeaponlessGraceRounds++;
            consecutiveWeaponlessGraceRounds++;
            longestWeaponlessGracePeriod = Math.Max(longestWeaponlessGracePeriod, consecutiveWeaponlessGraceRounds);
        }

        // -------------------------------------------------------
        // Action capture
        // -------------------------------------------------------

        void CaptureAndClearActions()
        {
            failureCapture?.CaptureActions();

            ClearActions(player, monsters, traceCombat);
        }

        // -------------------------------------------------------
        // Round lifecycle
        // -------------------------------------------------------

        void BeginRound(int round)
        {
            if (roundOpen)
                throw new InvalidOperationException(
                    "Cannot begin a new diagnostic round before completing the previous round.");

            currentRound = round;
            currentTimeline = null;
            ObserveWeaponState();

            s.Rounds++;

            roundOpen = true;

            onRoundStarted?.Invoke();

            if (traceCombat)
                Console.WriteLine($"\n--- Round {currentRound} --- HP {player.CurrentHealth}/{player.MaxHealth}");
        }

        void FinishRound()
        {
            if (!roundOpen)
                return;

            roundOpen = false;

            ObserveResource();

            onRoundCompleted?.Invoke();
        }

        // -------------------------------------------------------
        // Encounter validation
        // -------------------------------------------------------

        void ValidateEncounterCompletion(EncounterOutcome outcome, int defeated)
        {
            var directKills = (long)s.DirectHitKills - initialDirectKills;
            var dotKills = (long)s.DotKills - initialDoTKills;

            if (directKills != directlyKilledMonsters.Count ||
                dotKills != dotKilledMonsters.Count)
            {
                throw new InvalidOperationException("Encounter monster defeat classifications do not reconcile.");
            }

            if (directKills + dotKills > defeated)
                throw new InvalidOperationException("Encounter classified defeats exceed actual monster defeats.");

            if (s.OutgoingDoT.LethalTicks - initialOutgoingLethalTicks != dotKills)
                throw new InvalidOperationException("Encounter lethal DoT observations do not reconcile.");

            if (defeatedBeforeFirstAction.Count > defeated)
                throw new InvalidOperationException("Defeats before first action exceed actual monster defeats.");

            if (actualPlayerHPDamage != actualDirectPlayerHPDamage + actualDoTPlayerHPDamage)
                throw new InvalidOperationException("Encounter actual player HP damage does not reconcile.");

            if (s.IncomingDoT.ActualHealthRemoved - initialIncomingDoTDamage != actualDoTPlayerHPDamage)
                throw new InvalidOperationException("Encounter incoming DoT HP damage does not reconcile.");

            if (s.IncomingDoT.Ticks < initialIncomingDoTTicks)
                throw new InvalidOperationException("Encounter incoming DoT tick count decreased.");

            if (s.Rounds - initialRounds > MAXIMUM_ROUNDS)
                throw new InvalidOperationException("Encounter exceeded the maximum diagnostic round count.");

            if (outcome == EncounterOutcome.Victory &&
                (player.CurrentHealth <= 0 || defeated != startingLivingMonsters))
            {
                throw new InvalidOperationException("Invalid encounter victory.");
            }

            if (outcome != EncounterOutcome.Death && player.CurrentHealth <= 0)
                throw new InvalidOperationException("Non-death encounter outcome recorded for a defeated player.");

            if (outcome == EncounterOutcome.WeaponlessStall &&
                (GetEquippedWeapon(player) != null || defeated == startingLivingMonsters ||
                 consecutiveWeaponlessGraceRounds != weaponlessGraceRounds ||
                 player.Inventory.Items.OfType<Weapon>().Any(w => Compatible(player, w))))
                throw new InvalidOperationException(
                    "Invalid weaponless stall: grace period or equipment availability does not reconcile.");

            if (outcome != EncounterOutcome.Death && deathAttribution != null)
                throw new InvalidOperationException("Player death attribution recorded for a surviving player.");
        }

        // -------------------------------------------------------
        // Encounter completion
        // -------------------------------------------------------

        EncounterOutcome Complete(EncounterOutcome outcome)
        {
            if (finalOutcome.HasValue)
            {
                if (finalOutcome.Value != outcome)
                    throw new InvalidOperationException("Conflicting diagnostic encounter outcomes.");

                return finalOutcome.Value;
            }

            var defeated = startingMonsters.Count(monster => monster.CurrentHealth <= 0);

            ValidateEncounterCompletion(outcome, defeated);

            finalOutcome = outcome;

            s.DiagnosticMonstersKilled = checked(s.DiagnosticMonstersKilled + defeated);

            foreach (var monster in startingMonsters)
            {
                var strategy = GetStrategyStats(monster);

                if (monster.CurrentHealth <= 0)
                {
                    strategy.MonstersDefeated++;

                    RecordMonsterDefeatedBeforeFirstAction(monster);
                }
                else
                {
                    strategy.MonstersSurvived++;
                }
            }

            if (outcome == EncounterOutcome.Victory)
            {
                if (s.Rounds - initialRounds == 1)
                    s.OneRoundVictories++;

                if (actualPlayerHPDamage == 0)
                    s.DamageFreeVictories++;
            }
            else if (outcome == EncounterOutcome.Death)
            {
                if (!acted)
                    s.DeathBeforeFirstAction++;

                foreach (var key in encounterStrategyKeys.Values.Distinct())
                    s.GetStrategyStats(key).FatalEncountersPresent++;

                if (deathAttribution?.HasMonsterAttribution == true)
                    s.AttributedPlayerDeaths++;
                else
                    s.UnattributedPlayerDeaths++;
            }

            s.ActualPlayerHPDamage = checked(s.ActualPlayerHPDamage + actualPlayerHPDamage);

            return outcome;
        }

        // -------------------------------------------------------
        // Encounter execution
        // -------------------------------------------------------

        try
        {
            coordinator.RoundScheduled += OnRoundScheduled;
            coordinator.MonsterTurnStarted += OnMonsterTurnStarted;
            coordinator.MonsterActionExecuting += OnMonsterActionExecuting;
            coordinator.MonsterTurnSkipped += OnMonsterTurnSkipped;
            coordinator.MonsterTurnPreventedByDefeat += OnMonsterActionPrevented;
            coordinator.MonsterAttackResolved += OnMonsterAttackResolved;
            coordinator.MonsterSupportResolved += OnMonsterSupportResolved;

            player.BasicAttackResolved += OnBasicAttackResolved;

            RecordEncounterExposure();

            if (traceCombat)
            {
                Console.WriteLine("\n========== ENCOUNTER START ==========");

                PrintCombatState(player, monsters);
            }

            onEncounterStarted?.Invoke();

            enteredWithoutUsableWeapon = GetEquippedWeapon(player) == null;
            if (enteredWithoutUsableWeapon) ObserveWeaponState();

            if (onEncounterFailure != null)
            {
                using var profile = DiagnosticProfiler.Measure(ProfileArea.FailureCaptureCreate, allocations: true);
                failureCapture = new DiagnosticEncounterFailureCapture(
                    player, monsters, skillHelper, s, iteration,
                    policy, decisionPolicy, failureHistoryLimit, readinessOptions, estimatedBasicAttacksRequired,
                    investmentContext, recentInvestments);
            }

            for (var round = 0; round < MAXIMUM_ROUNDS; round++)
            {
                if (player.CurrentHealth <= 0)
                    return Complete(EncounterOutcome.Death);

                var alive = startingMonsters.Where(monster => monster.CurrentHealth > 0).ToList();

                if (alive.Count == 0)
                    return Complete(EncounterOutcome.Victory);

                BeginRound(round + 1);

                var durability = CaptureDurability();

                var beforeHealth = Math.Max(0, player.CurrentHealth);

                var restoredBefore = s.HealthRestored;

                var roundResolved = false;

                try
                {
                    coordinator.ExecuteRound(
                        player,
                        alive,
                        () => ExecutePlayerTurn(alive),
                        monster => onBeforeMonsterTurn?.Invoke(monster),
                        CaptureAndClearActions,
                        (monster, dots) =>
                        {
                            if (!dots.HasCompleteHealthAccounting)
                                throw new InvalidOperationException("Outgoing DoT health accounting is incomplete.");

                            foreach (var result in dots.EffectResults)
                                ValidateDoTResult(result);

                            s.OutgoingDoT.Add(dots);

                            // TargetDied represents final defeat, not merely
                            // depletion of an intermediate boss phase.
                            if (dots.TargetDied)
                                RecordDoTMonsterDefeat(monster);

                            foreach (var result in dots.EffectResults)
                                onMonsterDoTResolved?.Invoke(monster, result);
                        });

                    roundResolved = true;
                    if (player.CurrentHealth > 0 && startingMonsters.Any(m => m.CurrentHealth > 0))
                        RecoverWeaponIfAvailable();
                }
                catch (PlayerDeathException)
                {
                    // A terminal round still contributes its actual
                    // damage, recovery, durability and resource observations.
                    roundResolved = true;

                    throw;
                }
                finally
                {
                    var restored = s.HealthRestored - restoredBefore;

                    var endingHealth = Math.Max(0, player.CurrentHealth);

                    var lost = (long)beforeHealth + restored - endingHealth;

                    if (restored < 0 || lost < 0)
                        throw new InvalidOperationException("Diagnostic round health accounting does not reconcile.");

                    s.HealthLost = checked(s.HealthLost + lost);

                    RecordEquipmentBreaks(durability);

                    if (roundResolved)
                        FinishRound();
                }

                if (player.CurrentHealth <= 0)
                    return Complete(EncounterOutcome.Death);

                // A normal coordinator return with a living player completed the scheduled round.
                // Count a full weaponless victory round, but give victory precedence over the cap.
                ObserveCompletedGraceRound();
                if (startingMonsters.All(monster => monster.CurrentHealth <= 0))
                    return Complete(EncounterOutcome.Victory);

                if (consecutiveWeaponlessGraceRounds >= weaponlessGraceRounds && GetEquippedWeapon(player) == null)
                {
                    if (traceCombat)
                        Console.WriteLine(
                            $"[WEAPONLESS] Grace exhausted after {consecutiveWeaponlessGraceRounds} additional rounds.");
                    return Complete(EncounterOutcome.WeaponlessStall);
                }
            }

            return Complete(EncounterOutcome.Timeout);
        }
        catch (PlayerDeathException)
        {
            if (!finalOutcome.HasValue)
                Complete(EncounterOutcome.Death);

            // Preserve the existing contract: callers such as the endurance
            // diagnostic may need to handle curse/equipment-related deaths.
            throw;
        }
        finally
        {
            coordinator.RoundScheduled -= OnRoundScheduled;
            coordinator.MonsterTurnStarted -= OnMonsterTurnStarted;
            coordinator.MonsterActionExecuting -= OnMonsterActionExecuting;
            coordinator.MonsterTurnSkipped -= OnMonsterTurnSkipped;
            coordinator.MonsterTurnPreventedByDefeat -= OnMonsterActionPrevented;
            coordinator.MonsterAttackResolved -= OnMonsterAttackResolved;
            coordinator.MonsterSupportResolved -= OnMonsterSupportResolved;

            player.BasicAttackResolved -= OnBasicAttackResolved;

            try
            {
                if (finalOutcome.HasValue)
                {
                    // All terminal combat statistics are finalized before
                    // external observers capture the encounter's exit state.

                    if (finalOutcome == EncounterOutcome.Death)
                        onPlayerDeathAttribution?.Invoke(deathAttribution);

                    // A terminal action may have unequipped a weapon before throwing a death exception.
                    ObserveWeaponState();
                    var weaponless = CaptureWeaponlessObservation(finalOutcome.Value);
                    if (failureCapture != null && finalOutcome.Value.IsFailure())
                    {
                        failureCapture.RecordWeaponlessProgress(weaponless);
                        failureCapture.CaptureActions();
                        onEncounterFailure!.Invoke(failureCapture.Complete(finalOutcome.Value, deathAttribution,
                            estimatedBasicAttacksRequired));
                    }

                    // Both successful and unsuccessful encounters expose the same detached observation.
                    // Aggregate accounting can be connected in the dependency pass.
                    onWeaponlessObserved?.Invoke(weaponless, finalOutcome.Value);
                    onEncounterFinished?.Invoke(finalOutcome.Value);

                    beforeCleanup?.Invoke();
                }
            }
            finally
            {
                try
                {
                    CombatCleanUp.CleanupEncounter(player, monsters);
                }
                finally
                {
                    ClearActions(player, monsters, traceCombat);

                    ObserveResource();
                }
            }
        }
    }

    #region Basic Attack Execution

    private static void BasicAttack(Player p, List<Monster> targets, CombatEnduranceStats s)
    {
        if (p.CurrentHealth <= 0)
            return;

        var target = targets.FirstOrDefault(monster => monster.CurrentHealth > 0);

        if (target == null)
            return;

        if (GetEquippedWeapon(p) == null)
        {
            s.NoWeaponTurns++;

            return;
        }

        AttackResolutionResult result;

        try
        {
            result = p.Attack(target);
        }
        catch (AttackException)
        {
            // Fully suppressed attack: pass the turn.
            return;
        }

        ValidateAttackResult(result);

        checked
        {
            s.Attacks++;

            s.DamageDealt += (long)result.FinalStandardDamage + result.FinalElementalDamage;

            s.ElementalDamageDealt += result.FinalElementalDamage;
        }
    }

    #endregion

    #region Shared Combat Validation

    private static void ValidateOpeningPopulation(IEnumerable<Monster> monsters)
    {
        var references = new HashSet<Monster>(ReferenceEqualityComparer.Instance);

        foreach (var monster in monsters)
        {
            ArgumentNullException.ThrowIfNull(monster);

            if (!references.Add(monster))
                throw new InvalidOperationException("Duplicate runtime monster reference in diagnostic encounter.");

            if (monster.MaxHealth <= 0 || monster.CurrentHealth > monster.MaxHealth)
                throw new InvalidOperationException("Invalid diagnostic encounter monster health.");

            if (!Enum.IsDefined(monster.BehaviorType) || !Enum.IsDefined(monster.ThreatLevel))
                throw new InvalidOperationException("Invalid diagnostic encounter monster classification.");
        }
    }

    private static void ValidateAttackResult(AttackResolutionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.IncomingStandardDamage < 0M ||
            result.IncomingElementalDamage < 0M ||
            result.FinalStandardDamage < 0 ||
            result.FinalElementalDamage < 0)
        {
            throw new InvalidOperationException("Negative diagnostic attack damage observation.");
        }

        if (result.IsDodged &&
            (result.FinalStandardDamage != 0 || result.FinalElementalDamage != 0 || result.TargetDied))
        {
            throw new InvalidOperationException("Dodged diagnostic attack produced damage or a defeat.");
        }

        // Raw damage is deliberately not compared against resolved damage.
        // Amplification, minimum damage rules and rounding may increase it.
    }

    private static void ValidateDoTResult(DoTEffectResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (!result.HasHealthAccounting)
            throw new InvalidOperationException("Diagnostic DoT result is missing health accounting.");

        if (result.InitialDamage < 0M ||
            result.MitigatedDamage < 0M ||
            result.FinalDamage < 0 ||
            result.DamagePrevented < 0M ||
            result.DamageAmplified < 0M ||
            result.ActualHealthRemoved < 0 ||
            result.Overkill < 0)
        {
            throw new InvalidOperationException("Negative diagnostic DoT damage observation.");
        }

        if (result.TargetHealthBefore is not > 0 || result.TargetHealthAfter == null)
            throw new InvalidOperationException("Invalid diagnostic DoT target health observation.");

        if (result.InitialDamage - result.DamagePrevented + result.DamageAmplified != result.MitigatedDamage)
            throw new InvalidOperationException("Diagnostic DoT mitigation accounting does not reconcile.");

        if (result.MitigatedDamage + result.RoundingAdjustment != result.FinalDamage)
            throw new InvalidOperationException("Diagnostic DoT rounding accounting does not reconcile.");

        if (Math.Abs(result.RoundingAdjustment) > 0.5M)
            throw new InvalidOperationException("Diagnostic DoT rounding exceeds the permitted adjustment.");

        if ((long)result.ActualHealthRemoved + result.Overkill != result.FinalDamage)
            throw new InvalidOperationException("Diagnostic DoT overkill accounting does not reconcile.");

        var expectedRemoval = Math.Min(result.TargetHealthBefore.Value, result.FinalDamage);

        if (result.ActualHealthRemoved != expectedRemoval)
            throw new InvalidOperationException("Diagnostic DoT actual HP removal does not reconcile.");

        var expectedHealth = result.TargetHealthBefore.Value - result.ActualHealthRemoved;

        if (Math.Max(0, result.TargetHealthAfter.Value) != expectedHealth)
            throw new InvalidOperationException("Diagnostic DoT ending health does not reconcile.");

        if (result.BossPhaseTransitioned && result.TargetDied)
            throw new InvalidOperationException("Boss DoT phase transition was also classified as a final defeat.");

        if (result.TargetDied && expectedHealth != 0)
            throw new InvalidOperationException("Lethal diagnostic DoT left the target with remaining health.");
    }

    #endregion
}