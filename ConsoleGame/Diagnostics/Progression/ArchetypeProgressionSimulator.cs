using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Models.ArchetypeProgressionSettings;

namespace ConsoleGame.Diagnostics.Progression;

internal static class ArchetypeProgressionSimulator
{
    private const int BasicAttackIndex = -1;

    #region Simulation Models

    // Immutable, precomputed scenario data.
    internal sealed record ActionOption(
        DamageOption Option,
        decimal Damage,
        decimal Cost,
        int Cooldown,
        bool IsUltimate);

    private sealed record PlanStep(int Action, PlanStep? Previous);

    private sealed record BeamState(
        decimal Resource,
        int[] NextAvailableTurn,
        decimal Damage,
        PlanStep? Path);

    private readonly record struct ResourceRecoveryResult(
        decimal EndingResource,
        decimal Recovered,
        decimal Wasted);

    private readonly record struct ActionAvailability(
        bool AnyReady,
        bool AnyAffordable,
        bool StrongerReadySkillUnaffordable);

    #endregion

    #region Measured Simulation Accounting

    private sealed class SimulationAccumulator
    {
        private readonly int _measuredTurns;

        private bool _started;

        private int _recordedTurns;

        private decimal _openingResource;
        private decimal _endingResource;

        private decimal _totalDamage;
        private decimal _basicAttackDamage;
        private decimal _skillDamage;
        private decimal _ultimateDamage;

        private decimal _resourceSpent;
        private decimal _resourceRecovered;
        private decimal _wastedResource;

        private decimal _resourceSum;
        private decimal _minimumResource = decimal.MaxValue;

        private int _skillUses;
        private int _basicAttacks;
        private int _ultimateUses;

        private int _resourceStarvedTurns;
        private int _resourceLimitedTurns;
        private int _strategicBasicAttacks;

        private readonly Dictionary<int, int> _skillUsage;
        private readonly Dictionary<int, decimal> _damageBySkill;

        internal SimulationAccumulator(int measuredTurns, ActionOption[] actions)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(measuredTurns);
            ArgumentNullException.ThrowIfNull(actions);

            _measuredTurns = measuredTurns;

            _skillUsage = actions.ToDictionary(action => action.Option.Skill.Id, _ => 0);

            _damageBySkill = actions.ToDictionary(action => action.Option.Skill.Id, _ => 0M);
        }

        internal void Begin(decimal openingResource)
        {
            if (_started)
                throw new InvalidOperationException("Measured simulation accounting has already started.");

            ArgumentOutOfRangeException.ThrowIfNegative(openingResource);

            _openingResource = openingResource;
            _endingResource = openingResource;

            _started = true;
        }

        internal void RecordAvailability(int selected, ActionAvailability availability)
        {
            EnsureStarted();

            checked
            {
                if (selected == BasicAttackIndex && availability.AnyReady && !availability.AnyAffordable)
                    _resourceStarvedTurns++;

                if (selected == BasicAttackIndex && availability.AnyAffordable)
                    _strategicBasicAttacks++;

                if (availability.StrongerReadySkillUnaffordable)
                    _resourceLimitedTurns++;
            }
        }

        internal void RecordBasicAttack(decimal damage)
        {
            EnsureStarted();

            ArgumentOutOfRangeException.ThrowIfNegative(damage);

            checked
            {
                _basicAttacks++;

                _basicAttackDamage += damage;
                _totalDamage += damage;
            }
        }

        internal void RecordSkill(ActionOption action, decimal resourceSpent)
        {
            EnsureStarted();

            ArgumentNullException.ThrowIfNull(action);

            ArgumentOutOfRangeException.ThrowIfNegative(action.Damage);
            ArgumentOutOfRangeException.ThrowIfNegative(resourceSpent);

            var skillId = action.Option.Skill.Id;

            if (!_skillUsage.ContainsKey(skillId))
                throw new InvalidOperationException($"Unrecognized modeled skill {skillId}.");

            checked
            {
                _skillUses++;

                _skillUsage[skillId]++;
                _damageBySkill[skillId] += action.Damage;

                _resourceSpent += resourceSpent;

                _skillDamage += action.Damage;
                _totalDamage += action.Damage;

                if (action.IsUltimate)
                {
                    _ultimateUses++;
                    _ultimateDamage += action.Damage;
                }
            }
        }

        internal void RecordRoundEnd(ResourceRecoveryResult recovery)
        {
            EnsureStarted();

            if (recovery.EndingResource < 0M || recovery.Recovered < 0M || recovery.Wasted < 0M)
                throw new InvalidOperationException("Invalid measured resource recovery.");

            checked
            {
                _recordedTurns++;

                _resourceRecovered += recovery.Recovered;
                _wastedResource += recovery.Wasted;

                _resourceSum += recovery.EndingResource;
            }

            _minimumResource = Math.Min(_minimumResource, recovery.EndingResource);
            _endingResource = recovery.EndingResource;

            if (_recordedTurns > _measuredTurns)
                throw new InvalidOperationException("Recorded turns exceed the measured simulation horizon.");
        }

        internal ArchetypeSimulationResult BuildResult(CombatProfile profile)
        {
            EnsureStarted();

            if (_recordedTurns != _measuredTurns)
            {
                throw new InvalidOperationException(
                    $"Measured turn count does not reconcile. Expected={_measuredTurns}, recorded={_recordedTurns}.");
            }

            return new ArchetypeSimulationResult(
                _measuredTurns,
                _totalDamage,
                _skillUses,
                _basicAttacks,
                _ultimateUses,
                _resourceStarvedTurns,
                _resourceLimitedTurns,
                _strategicBasicAttacks,
                _wastedResource,
                _resourceSum / _recordedTurns,
                _minimumResource,
                _endingResource,
                new Dictionary<int, int>(_skillUsage))
            {
                OpeningResource = _openingResource,
                ResourceSpent = _resourceSpent,
                ResourceRecovered = _resourceRecovered,

                BasicAttackDamageDealt = _basicAttackDamage,
                SkillDamageDealt = _skillDamage,
                UltimateDamageDealt = _ultimateDamage,

                DamageBySkill = new Dictionary<int, decimal>(_damageBySkill)
            };
        }

        private void EnsureStarted()
        {
            if (!_started)
                throw new InvalidOperationException("Measured simulation accounting has not started.");
        }
    }

    #endregion

    #region Action Construction

    internal static ActionOption[] BuildActions(IEnumerable<DamageOption> options, CombatProfile profile, int enemyCount)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(enemyCount);

        ValidateCombatProfile(profile);

        return options.Select(option =>
            {
                var skill = option.Skill;

                var damage = option.GetExpectedDamage(enemyCount);
                var cost = (decimal)skill.Cost;

                if (damage < 0M || cost < 0M || skill.Cooldown < 0)
                {
                    throw new InvalidOperationException(
                        $"Invalid modeled action for skill {skill.Id}: {skill.Name}.");
                }

                return new ActionOption(
                    option,
                    damage,
                    cost,
                    Math.Max(1, skill.Cooldown),
                    skill is UltimateSkill);
            })
            .Where(action => IsAffordable(action.Cost, profile.MaxResource) && action.Damage > profile.BasicAttackDamage)
            .OrderByDescending(action => action.Damage)
            .ThenBy(action => action.Cost)
            .ThenBy(action => action.Option.Skill.Id)
            .ToArray();
    }

    private static int[] InitialCooldowns(ActionOption[] actions)
    {
        return actions.Select(action =>
            action.IsUltimate
                ? checked(Math.Max(0, action.Option.Skill.Cooldown) + 1)
                : 1)
            .ToArray();
    }

    #endregion

    #region Action Availability

    private static bool IsAffordable(decimal cost, decimal resource)
        => cost <= resource;

    private static bool CanUse(ActionOption[] actions, int[] next, int index, int turn, decimal resource)
        => next[index] <= turn && IsAffordable(actions[index].Cost, resource);

    private static ActionAvailability MeasureAvailability(ActionOption[] actions, int[] next, int turn,
        decimal resource, decimal selectedDamage)
    {
        var anyReady = false;
        var anyAffordable = false;
        var strongerReadySkillUnaffordable = false;

        for (var index = 0; index < actions.Length; index++)
        {
            if (next[index] > turn)
                continue;

            anyReady = true;

            var action = actions[index];

            if (IsAffordable(action.Cost, resource))
            {
                anyAffordable = true;
                continue;
            }

            if (action.Damage > selectedDamage)
                strongerReadySkillUnaffordable = true;
        }

        return new ActionAvailability(
            anyReady,
            anyAffordable,
            strongerReadySkillUnaffordable);
    }

    private static int[] GetAffordableActions(ActionOption[] actions, int[] next, int turn, decimal resource)
    {
        return Enumerable.Range(0, actions.Length)
            .Where(index => CanUse(actions, next, index, turn, resource))
            .ToArray();
    }

    #endregion

    #region Rotation Strategy Selection

    private static int SelectAction(CombatProfile profile, ActionOption[] actions, int[] next, int turn,
        int lastTurn, decimal resource, RotationStrategy strategy, decimal supportReserve)
    {
        var affordable = GetAffordableActions(actions, next, turn, resource);

        if (affordable.Length == 0)
            return BasicAttackIndex;

        return strategy switch
        {
            RotationStrategy.Greedy => affordable[0],

            RotationStrategy.ResourceEfficient => SelectResourceEfficientAction(
                profile, actions, affordable),

            RotationStrategy.UltimatePriority => SelectUltimatePriorityAction(
                profile, actions, next, affordable, turn, lastTurn, resource),

            RotationStrategy.Balanced => SelectBalancedAction(
                actions, affordable, resource, supportReserve),

            _ => throw new ArgumentOutOfRangeException(nameof(strategy))
        };
    }

    private static int SelectResourceEfficientAction(CombatProfile profile, ActionOption[] actions, int[] affordable)
    {
        return affordable.OrderByDescending(index =>
                actions[index].Cost == 0M
                    ? decimal.MaxValue
                    : (actions[index].Damage - profile.BasicAttackDamage) / actions[index].Cost)
            .ThenByDescending(index => actions[index].Damage)
            .ThenBy(index => actions[index].Cost)
            .ThenBy(index => actions[index].Option.Skill.Id)
            .First();
    }

    private static int SelectUltimatePriorityAction(CombatProfile profile, ActionOption[] actions,
        int[] next, int[] affordable, int turn, int lastTurn, decimal resource)
    {
        var readyUltimate = affordable.FirstOrDefault(
            index => actions[index].IsUltimate, BasicAttackIndex);

        if (readyUltimate >= 0)
            return readyUltimate;

        // Find the earliest ultimate that can be both charged and funded
        // before the measured encounter ends.
        var ultimate = Enumerable.Range(0, actions.Length)
            .Where(index => actions[index].IsUltimate)
            .Select(index => (
                Index: index,
                ReadyTurn: GetEarliestUltimateTurn(
                    actions[index], next[index], turn, resource, profile.RecoveryPerTurn)))
            .Where(candidate => candidate.ReadyTurn <= lastTurn)
            .OrderBy(candidate => candidate.ReadyTurn)
            .ThenByDescending(candidate => actions[candidate.Index].Damage)
            .ThenBy(candidate => actions[candidate.Index].Cost)
            .FirstOrDefault((Index: BasicAttackIndex, ReadyTurn: decimal.MaxValue));

        if (ultimate.Index < 0)
            return affordable[0];

        var roundsUntilReady = ultimate.ReadyTurn - turn;

        var reserveNow = Math.Max(
            0M,
            actions[ultimate.Index].Cost - roundsUntilReady * profile.RecoveryPerTurn);

        return affordable.FirstOrDefault(
            index => resource - actions[index].Cost + EPSILON >= reserveNow,
            BasicAttackIndex);
    }

    private static int SelectBalancedAction(ActionOption[] actions, int[] affordable,
        decimal resource, decimal supportReserve)
    {
        // Reserve must remain immediately after spending,
        // not merely after round-end recovery.
        return affordable.FirstOrDefault(
            index => resource - actions[index].Cost + EPSILON >= supportReserve,
            BasicAttackIndex);
    }

    private static decimal GetEarliestUltimateTurn(ActionOption action, int nextAvailable,
        int turn, decimal resource, decimal recovery)
    {
        var deficit = Math.Max(0M, action.Cost - resource);

        if (deficit == 0M)
            return Math.Max(nextAvailable, turn);

        // Avoid adding a turn number to decimal.MaxValue.
        // This represents an ultimate that cannot currently be funded.
        if (recovery <= 0M)
            return decimal.MaxValue;

        var recoveryTurns = Math.Ceiling(deficit / recovery);

        if (recoveryTurns > decimal.MaxValue - turn)
            return decimal.MaxValue;

        return Math.Max(nextAvailable, turn + recoveryTurns);
    }

    #endregion

    #region Shared Action Execution

    private static decimal GetActionDamage(CombatProfile profile, ActionOption[] actions, int selected)
    {
        return selected == BasicAttackIndex
            ? profile.BasicAttackDamage
            : actions[selected].Damage;
    }

    private static decimal ExecuteAction(ActionOption[] actions, int[] next, int selected,
        int turn, ref decimal resource)
    {
        if (selected == BasicAttackIndex)
            return 0M;

        if (selected < 0 || selected >= actions.Length)
            throw new ArgumentOutOfRangeException(nameof(selected));

        if (!CanUse(actions, next, selected, turn, resource))
        {
            throw new InvalidOperationException(
                $"Attempted to activate unavailable skill {actions[selected].Option.Skill.Name} on turn {turn}.");
        }

        var action = actions[selected];

        var resourceBefore = resource;

        resource -= action.Cost;

        next[selected] = checked(turn + action.Cooldown);

        var resourceSpent = resourceBefore - resource;

        if (resource < 0M || resourceSpent != action.Cost)
            throw new InvalidOperationException("Modeled skill resource expenditure did not reconcile.");

        return resourceSpent;
    }

    private static ResourceRecoveryResult RecoverResource(CombatProfile profile, decimal resource)
    {
        if (resource < 0M || resource > profile.MaxResource)
            throw new InvalidOperationException("Resource pool is outside valid capacity before recovery.");

        var availableCapacity = profile.MaxResource - resource;

        var recovered = Math.Min(profile.RecoveryPerTurn, availableCapacity);

        var wasted = profile.RecoveryPerTurn - recovered;

        var endingResource = resource + recovered;

        if (endingResource < 0M || endingResource > profile.MaxResource)
            throw new InvalidOperationException("Resource pool is outside valid capacity after recovery.");

        return new ResourceRecoveryResult(
            endingResource,
            recovered,
            wasted);
    }

    #endregion

    #region Simulation Execution

    internal static ArchetypeSimulationResult Simulate(CombatProfile profile, ActionOption[] actions,
        RotationStrategy strategy, int measuredTurns, decimal supportReserve)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(measuredTurns);

        ValidateSimulationArguments(profile, actions, strategy, supportReserve);

        var warmup = measuredTurns == SUSTAINED_ROUNDS ? WARMUP_TURNS : 0;

        var lastTurn = checked(measuredTurns + warmup);

        var plan = strategy == RotationStrategy.BurstDamage
            ? BuildBurstPlan(profile, actions, lastTurn, warmup)
            : null;

        var next = InitialCooldowns(actions);

        var resource = profile.MaxResource;

        var accounting = new SimulationAccumulator(measuredTurns, actions);

        for (var turn = 1; turn <= lastTurn; turn++)
        {
            var measuring = turn > warmup;

            // Capture opening resource before the first measured action,
            // after all warmup expenditure and recovery have completed.
            if (turn == warmup + 1)
                accounting.Begin(resource);

            var selected = plan is null
                ? SelectAction(profile, actions, next, turn, lastTurn, resource, strategy, supportReserve)
                : plan[turn - 1];

            ValidateSelectedAction(actions, next, selected, turn, resource);

            var damage = GetActionDamage(profile, actions, selected);

            if (measuring)
            {
                var availability = MeasureAvailability(actions, next, turn, resource, damage);

                accounting.RecordAvailability(selected, availability);
            }

            var resourceSpent = ExecuteAction(actions, next, selected, turn, ref resource);

            if (measuring)
            {
                if (selected == BasicAttackIndex)
                    accounting.RecordBasicAttack(damage);
                else
                    accounting.RecordSkill(actions[selected], resourceSpent);
            }

            var recovery = RecoverResource(profile, resource);

            resource = recovery.EndingResource;

            if (measuring)
                accounting.RecordRoundEnd(recovery);
        }

        return accounting.BuildResult(profile);
    }

    private static void ValidateSelectedAction(ActionOption[] actions, int[] next, int selected,
        int turn, decimal resource)
    {
        if (selected < BasicAttackIndex || selected >= actions.Length)
            throw new InvalidOperationException($"Invalid selected action index {selected} on turn {turn}.");

        if (selected >= 0 && !CanUse(actions, next, selected, turn, resource))
        {
            throw new InvalidOperationException(
                $"Selected action {actions[selected].Option.Skill.Name} is unavailable on turn {turn}.");
        }
    }

    #endregion

    #region BurstDamage Planning

    // Beam search considers basic attacks even when skills are affordable,
    // allowing deliberate resource preservation.
    //
    // Equivalent resource/cooldown states are deduplicated while retaining
    // the path with the highest accumulated measured damage.
    private static int[] BuildBurstPlan(CombatProfile profile, ActionOption[] actions, int lastTurn, int warmup)
    {
        if (actions.Length == 0)
            return Enumerable.Repeat(BasicAttackIndex, lastTurn).ToArray();

        var initialState = BuildBurstInitialState(profile, actions, lastTurn, warmup);

        var beam = new List<BeamState> { initialState };

        var resourceValue = CalculateResourceValue(profile, actions);

        for (var turn = warmup + 1; turn <= lastTurn; turn++)
        {
            var candidates = ExpandBeam(profile, actions, beam, turn);

            if (candidates.Count == 0)
                throw new InvalidOperationException($"Burst planner produced no candidates on turn {turn}.");

            beam = SelectBeamCandidates(candidates, resourceValue, turn, lastTurn);
        }

        var best = beam.OrderByDescending(state => state.Damage)
            .ThenByDescending(state => state.Resource)
            .First();

        return ReconstructPlan(best, lastTurn);
    }

    private static BeamState BuildBurstInitialState(CombatProfile profile, ActionOption[] actions,
        int lastTurn, int warmup)
    {
        var resource = profile.MaxResource;

        var next = InitialCooldowns(actions);

        PlanStep? path = null;

        // Preserve the original Greedy warmup for BurstDamage.
        // Warmup establishes resource and cooldown state but contributes
        // no measured damage or diagnostic accounting.
        for (var turn = 1; turn <= warmup; turn++)
        {
            var selected = SelectAction(
                profile, actions, next, turn, lastTurn, resource, RotationStrategy.Greedy, 0M);

            ExecuteAction(actions, next, selected, turn, ref resource);

            resource = RecoverResource(profile, resource).EndingResource;

            path = new PlanStep(selected, path);
        }

        return new BeamState(
            resource,
            next,
            0M,
            path);
    }

    private static decimal CalculateResourceValue(CombatProfile profile, ActionOption[] actions)
    {
        return actions.Where(action => action.Cost > 0M)
            .Select(action => (action.Damage - profile.BasicAttackDamage) / action.Cost)
            .DefaultIfEmpty(0M)
            .Max();
    }

    private static Dictionary<(decimal Resource, string Cooldowns), BeamState> ExpandBeam(
        CombatProfile profile, ActionOption[] actions, IReadOnlyCollection<BeamState> beam, int turn)
    {
        var candidates = new Dictionary<(decimal Resource, string Cooldowns), BeamState>();

        foreach (var state in beam)
        {
            for (var selected = BasicAttackIndex; selected < actions.Length; selected++)
            {
                if (selected >= 0 &&
                    !CanUse(actions, state.NextAvailableTurn, selected, turn, state.Resource))
                {
                    continue;
                }

                var candidate = CreateBeamCandidate(profile, actions, state, selected, turn);

                var key = CreateBeamStateKey(candidate, turn);

                if (candidates.TryGetValue(key, out var existing) && existing.Damage >= candidate.Damage)
                    continue;

                candidates[key] = candidate;
            }
        }

        return candidates;
    }

    private static BeamState CreateBeamCandidate(CombatProfile profile, ActionOption[] actions,
        BeamState state, int selected, int turn)
    {
        var next = (int[])state.NextAvailableTurn.Clone();

        var resource = state.Resource;

        var damage = GetActionDamage(profile, actions, selected);

        ExecuteAction(actions, next, selected, turn, ref resource);

        resource = RecoverResource(profile, resource).EndingResource;

        var totalDamage = checked(state.Damage + damage);

        return new BeamState(
            resource,
            next,
            totalDamage,
            new PlanStep(selected, state.Path));
    }

    private static (decimal Resource, string Cooldowns) CreateBeamStateKey(BeamState state, int turn)
    {
        // Normalize cooldowns relative to the next decision boundary.
        // Skills already ready at that boundary all share a cooldown value of zero.
        var cooldowns = string.Join(",", state.NextAvailableTurn.Select(
            next => Math.Max(0, next - turn - 1)));

        return (state.Resource, cooldowns);
    }

    private static List<BeamState> SelectBeamCandidates(
        Dictionary<(decimal Resource, string Cooldowns), BeamState> candidates,
        decimal resourceValue, int turn, int lastTurn)
    {
        // Preserve the existing resource valuation heuristic.
        // Its influence fades out near the end of the measured horizon.
        var resourceWeight = 0.35M * resourceValue *
                             Math.Min(1M, (lastTurn - turn) / 5M);

        return candidates.Values.OrderByDescending(
                state => state.Damage + state.Resource * resourceWeight)
            .ThenByDescending(state => state.Damage)
            .ThenByDescending(state => state.Resource)
            .Take(BURST_BEAM_WIDTH)
            .ToList();
    }

    private static int[] ReconstructPlan(BeamState best, int lastTurn)
    {
        var plan = new int[lastTurn];

        var step = best.Path;

        for (var index = lastTurn - 1; index >= 0; index--)
        {
            if (step is null)
                throw new InvalidOperationException("Incomplete burst plan.");

            plan[index] = step.Action;

            step = step.Previous;
        }

        if (step != null)
            throw new InvalidOperationException("Burst plan exceeds the configured simulation horizon.");

        return plan;
    }

    #endregion

    #region Simulation Argument Validation

    private static void ValidateCombatProfile(CombatProfile profile)
    {
        if (profile.MaxResource < 0M ||
            profile.RecoveryPerTurn < 0M ||
            profile.BasicAttackDamage < 0M)
        {
            throw new ArgumentException("Invalid archetype combat profile.", nameof(profile));
        }
    }

    private static void ValidateSimulationArguments(CombatProfile profile, ActionOption[] actions,
        RotationStrategy strategy, decimal supportReserve)
    {
        ValidateCombatProfile(profile);

        if (!Enum.IsDefined(strategy))
            throw new ArgumentOutOfRangeException(nameof(strategy));

        if (supportReserve < 0M || supportReserve > profile.MaxResource)
            throw new ArgumentOutOfRangeException(nameof(supportReserve));

        var skillIds = new HashSet<int>();

        foreach (var action in actions)
        {
            ArgumentNullException.ThrowIfNull(action);

            if (action.Damage <= profile.BasicAttackDamage ||
                action.Cost < 0M ||
                !IsAffordable(action.Cost, profile.MaxResource) ||
                action.Cooldown <= 0)
            {
                throw new InvalidOperationException(
                    $"Invalid modeled action for skill {action.Option.Skill.Id}.");
            }

            if (!skillIds.Add(action.Option.Skill.Id))
                throw new InvalidOperationException($"Duplicate modeled skill ID {action.Option.Skill.Id}.");
        }
    }

    #endregion
}