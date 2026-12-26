using System.Diagnostics;
using System.Globalization;

namespace ConsoleGame.Diagnostics.Profiling;

// Supports synchronous diagnostic execution with independent thread-local profiling sessions.
// A future parallel runner must create an independent recorder per worker
// and explicitly aggregate timing, allocation and workload results.
public enum ProfileArea
{
    Endurance,
    Campaign,
    Floor,
    FloorGeneration,
    ReferenceDataRead,
    Encounter,
    RoundScheduling,
    PlayerTurn,
    PlayerAction,
    EquipmentSelection,
    ArmorScore,
    WeaponScore,
    SpareRetention,
    PurchaseEvaluation,
    EnchantmentEvaluation,
    LoadoutCapture,
    LoadoutAssessment,
    BaselineAssessment,
    ForecastLookup,
    ForecastBuild,
    ForecastQuantile,
    ProjectionEnumeration,
    MerchantVisit,
    MerchantRestock,
    InvestmentPass,
    SupplyPlanning,
    SupplyPass,
    HealthPurchase,
    RepairPurchase,
    SupplyShortage,
    HealthSnapshot,
    HealthPreparation,
    RepairSnapshot,
    RepairCoverage,
    SkillDecision,
    ThreatAwareDecision,
    ThreatAssessment,
    BasicDamagePreview,
    SkillDamagePreview,
    DamageResolutionPreview,
    FailureCaptureConstruction,
    FailureThreatAssessment,
    FailureActionCapture,
    FailureThreatCopy,
    FailureSnapshot,
    FailureStateCapture,
    FailureReadiness,
    RuneProgression,
    RuneMarginalUtility,
    LootUpgrade,
    Validation,
    ReportGeneration,
    ReportWrite,
    ReportFlush,
    RuneUtilityStateBuild,
    LoadoutAssessmentContextBuild,
    OffensiveProjection,
    DefensiveProjection,
    ElementalMitigationProjection,
    ProjectionAggregation,
    ProjectionOutcomeBuild,
    EquipmentScoreStateBuild,
    ArmorScoreSlotBuild,
    MerchantInvestmentStateRefresh,
    MerchantInvestmentQuote,
    EnchantmentOutcomeAggregation,
    FingerprintRecord,
    FingerprintSerialize,
    FingerprintCanonicalize,
    FingerprintHash,
    FingerprintFinalize,
    FingerprintPlayerObservation,
    FingerprintFloorObservation,
    FingerprintEncounterObservation,
    FingerprintCounterCapture,
    RuneSpecializedProgression,
    RuneCraftPass,
    RuneEquipPass,
    RuneFusionPass,
    RuneRecipeSearch,
    RuneUtilityContextBuild,
    MerchantInvestmentContextCreate,
    FailureCaptureCreate,
    EncounterPreparation,
    InvestmentContextBuild,
    RuneRecipeCatalogBuild,
    RuneInventorySnapshotBuild,
    RuneIngredientSnapshotBuild,
    RuneCandidateBuild,
    RuneCandidateRanking,
    RuneRecipePreparation,
    RuneTransmutationPlanning,
    RuneCraftTransaction,
    RuneFusionTransaction,
    RuneTransmutationTransaction,
    RuneEquipTransaction,
    RuneEquipmentRanking,

    // General diagnostic profiling
    DiagnosticExecution,
    DiagnosticLevel,
    DiagnosticConfiguration,
    DiagnosticSample,
    DiagnosticScopeCreation,
    DiagnosticPlayerCreation,
    DiagnosticPlayerGrowth,
    DiagnosticLoadoutPreparation,
    DiagnosticSupplyPreparation,
    DiagnosticResultAggregation,
    DiagnosticSharedWorldValidation,
    DiagnosticProgressReporting,

// Skill Progression
    SkillLevelConfiguration,
    SkillTargetCohortGeneration,
    SkillDefinitionSelection,
    SkillRuntimeLookup,
    SkillScenarioPreparation,
    SkillTargetCreation,
    SkillScenarioExecution,
    SkillTimelineExecution,
    SkillActivation,
    SkillStateReset,
    SkillBurstProbe,
    SkillFrozenProbe,
    SkillRejectionProbe,
    SkillStackingExecution,
    SkillAccountingValidation,

// Combat Survival
    SurvivalAvailabilityBuild,
    SurvivalConfigurationBuild,
    SurvivalSequence,
    SurvivalOpponentGeneration,
    SurvivalArenaPreparation,
    SurvivalEncounter,
    SurvivalRecovery,
    SurvivalSupplySnapshot,
    SurvivalDurabilitySnapshot,
    SurvivalOutcomeAccounting,
    SurvivalFingerprintAggregation,
    SurvivalAccountingValidation,

    // Diagnostic Loadout Construction
    LoadoutBuild,
    LoadoutClear,
    LoadoutTemplateSelection,
    LoadoutItemPreparation,
    LoadoutItemEnchantment,
    LoadoutRuneAttachment,
    LoadoutValidation,
    LoadoutRestore,

    // Survival Supply and Recovery
    SurvivalSupplySelection,
    SurvivalSupplyGeneration,
    SurvivalSupplyInventory,
    SurvivalEquipmentRecovery,
    SurvivalHealthRecovery,
    
    // Monster Generation
    MonsterTemplateLookup,
    MonsterTemplateSelection,
    MonsterRuntimeConstruction,
    MonsterStatGeneration,
    MonsterElementAssignment,
    MonsterSkillAssignment,
    MonsterSkillTemplateLookup,
    MonsterSkillSelection,
    MonsterSkillMaterialization,
    MonsterThreatTemplateQuery,
    MonsterNonBossTemplateQuery,
    MonsterSkillEligibility,
    MonsterSkillRegularAssignment,
    MonsterSkillBossAssignment,
    MonsterSkillUltimateAssignment,
    MonsterSkillCandidateFiltering,
    MonsterSkillWeightedSelection,
    MonsterSkillAssignmentLogging,
    MonsterSkillTemplateQuery,

// ThreatAware Combat Decisions
    ThreatMonsterEvaluation,
    ThreatScheduleValidation,
    ThreatAttackBudget,
    ThreatDamageCandidateEvaluation,
    ThreatConditionalForecast,
    ThreatDefenseCandidateEvaluation,
    ThreatHealingCandidateEvaluation,
    ThreatMaintenanceEvaluation,
}

public enum ProfileCount
{
    ContextSamples,
    ProjectionOutcomes,
    ForecastCacheHits,
    ForecastCacheMisses,
    RoundsScheduled,
    CompletedCampaigns,
    FullClears,
    FloorsReached,
    FloorsCleared,
    EncounterAttempts,
    CombatRounds,
    ReportBytesWritten,
    RuneUtilityCacheHits,
    RuneUtilityCacheMisses,
    RuneUtilityCacheInvalidations,
    BaselineAssessmentCacheHits,
    BaselineAssessmentCacheMisses,
    LoadoutProjectionCacheHits,
    LoadoutProjectionCacheMisses,
    ProjectionOutcomeCacheHits,
    ProjectionOutcomeCacheMisses,
    OffensiveSamplesComputed,
    OffensiveSamplesReused,
    DefensiveSamplesComputed,
    DefensiveSamplesReused,
    ElementalSamplesComputed,
    ElementalSamplesReused,
    ArmorScoreCacheHits,
    ArmorScoreCacheMisses,
    WeaponScoreCacheHits,
    WeaponScoreCacheMisses,
    ArmorScoreCacheInvalidations,
    EquipmentScoreCapacityResets,
    ArmorScoreSamplesComputed,
    ArmorScoreBaselineSamplesComputed,
    ArmorScoreBaselineSamplesReused,
    PurchaseQuoteCacheHits,
    PurchaseQuoteCacheMisses,
    EnchantmentQuoteCacheHits,
    EnchantmentQuoteCacheMisses,
    RejectedInvestmentQuoteCacheHits,
    MerchantInvestmentCacheInvalidations,
    MerchantInvestmentStateBuilds,
    MerchantInvestmentStateReuses,
    FingerprintObservations,
    FingerprintCanonicalBytes,
    RuneRecipeCatalogBuilds,
    RuneInventorySnapshots,
    RuneRecipePreparationRequests,
    RuneRecipePreparationRejectedHits,
    RuneCandidateRequests,
    RuneCandidatesEligible,
    RuneCandidatesRanked,
    RuneCraftTransactions,
    RuneFusionTransactions,
    RuneTransmutationTransactions,
    RuneEquipTransactions,

    // Skill Progression
    SkillArchetypeSamples,
    SkillTargetCohortsGenerated,
    SkillTargetsMaterialized,
    SkillTrialsCompleted,
    SkillTimelineRoundsCompleted,
    SkillActivationsAttempted,
    SkillActivationsCompleted,
    SkillStackingTrialsCompleted,
    SkillRejectionProbesCompleted,
    SkillPlayerResets,

// Combat Survival
    SurvivalSequences,
    SurvivalOpponentsGenerated,
    SurvivalEncountersAttempted,
    SurvivalOpponentsDefeated,
    SurvivalCombatRoundsCompleted,
    SurvivalRecoveryOperations,
    SurvivalSupplyPreparationOperations,
    SurvivalPlayerGrowthOperations,
    SurvivalLoadoutsPrepared,
    SurvivalServiceScopesCreated,
    
    MonsterTemplateCacheHits,
    MonsterTemplateCacheMisses,
    MonsterSkillTemplateCacheHits,
    MonsterSkillTemplateCacheMisses,

// ThreatAware Combat Decisions
    ThreatDecisionsEvaluated,
    ThreatAssessmentsComputed,
    ThreatActionAssessmentsReused,
    ThreatDamageCandidatesEvaluated,
    ThreatConditionalForecastsComputed,
    ThreatConditionalForecastsAvoided,
    ThreatDefenseCandidatesEvaluated,
}

public readonly record struct ProfileMeasurement(
    long Calls,
    long Ticks,
    long MaximumTicks,
    long AllocatedBytes,
    long AllocationSamples)
{
    public double TotalMilliseconds => Ticks * 1000.0 / Stopwatch.Frequency;
    public double AverageMilliseconds => Calls == 0 ? 0 : TotalMilliseconds / Calls;
    public double MaximumMilliseconds => MaximumTicks * 1000.0 / Stopwatch.Frequency;
    public double AverageAllocatedBytes => AllocationSamples == 0 ? 0 : (double)AllocatedBytes / AllocationSamples;
    public double AllocationCoverage => Calls == 0 ? 0 : (double)AllocationSamples / Calls;
}

public static class DiagnosticProfiler
{
    [ThreadStatic] private static DiagnosticProfileSession? _current;

    public static bool IsEnabled => _current != null;

    public static DiagnosticProfileSession BeginReport(string name)
    {
        if (_current != null)
            throw new InvalidOperationException("A diagnostic profile is already active on this thread.");
        return _current = new DiagnosticProfileSession(name);
    }

    internal static void Detach(DiagnosticProfileSession session)
    {
        if (ReferenceEquals(_current, session)) _current = null;
    }

    public static ProfileTimingScope Measure(ProfileArea area, bool allocations = false)
    {
        var session = _current;
        return session == null ? default : new ProfileTimingScope(session, area, allocations || IsAllocationArea(area));
    }

    // Attribute allocations to selected subsystem and batch-level operations.
// Avoid automatic allocation sampling for high-frequency individual actions.
    private static bool IsAllocationArea(ProfileArea area) => area is
        // Combat Endurance
        ProfileArea.EquipmentSelection or ProfileArea.LootUpgrade or ProfileArea.SpareRetention or
        ProfileArea.EquipmentScoreStateBuild or ProfileArea.ArmorScoreSlotBuild or
        ProfileArea.HealthSnapshot or ProfileArea.RepairSnapshot or ProfileArea.RepairCoverage or
        ProfileArea.HealthPreparation or ProfileArea.SupplyShortage or

// ThreatAware Combat Decisions
        ProfileArea.ThreatAwareDecision or
        ProfileArea.ThreatAssessment or
        ProfileArea.ThreatMonsterEvaluation or
        ProfileArea.ThreatAttackBudget or
        ProfileArea.ThreatDamageCandidateEvaluation or
        ProfileArea.ThreatConditionalForecast or
        ProfileArea.ThreatDefenseCandidateEvaluation or
        ProfileArea.ThreatHealingCandidateEvaluation or
        ProfileArea.ThreatMaintenanceEvaluation or

        // General diagnostics
        ProfileArea.DiagnosticExecution or ProfileArea.DiagnosticLevel or
        ProfileArea.DiagnosticConfiguration or ProfileArea.DiagnosticSample or
        ProfileArea.DiagnosticScopeCreation or ProfileArea.DiagnosticPlayerCreation or
        ProfileArea.DiagnosticPlayerGrowth or ProfileArea.DiagnosticLoadoutPreparation or
        ProfileArea.DiagnosticSupplyPreparation or ProfileArea.DiagnosticResultAggregation or
        ProfileArea.DiagnosticSharedWorldValidation or ProfileArea.DiagnosticProgressReporting or

        // Skill Progression
        ProfileArea.SkillLevelConfiguration or ProfileArea.SkillTargetCohortGeneration or
        ProfileArea.SkillDefinitionSelection or ProfileArea.SkillRuntimeLookup or
        ProfileArea.SkillScenarioPreparation or ProfileArea.SkillTargetCreation or
        ProfileArea.SkillScenarioExecution or ProfileArea.SkillTimelineExecution or
        ProfileArea.SkillBurstProbe or ProfileArea.SkillFrozenProbe or
        ProfileArea.SkillRejectionProbe or ProfileArea.SkillStackingExecution or
        ProfileArea.SkillAccountingValidation or

        // Combat Survival
        ProfileArea.SurvivalAvailabilityBuild or ProfileArea.SurvivalConfigurationBuild or
        ProfileArea.SurvivalSequence or ProfileArea.SurvivalOpponentGeneration or
        ProfileArea.SurvivalArenaPreparation or ProfileArea.SurvivalEncounter or
        ProfileArea.SurvivalRecovery or ProfileArea.SurvivalSupplySnapshot or
        ProfileArea.SurvivalDurabilitySnapshot or ProfileArea.SurvivalOutcomeAccounting or
        ProfileArea.SurvivalFingerprintAggregation or ProfileArea.SurvivalAccountingValidation or

        // Diagnostic Loadout Construction
        ProfileArea.LoadoutBuild or
        ProfileArea.LoadoutClear or
        ProfileArea.LoadoutTemplateSelection or
        ProfileArea.LoadoutItemPreparation or
        ProfileArea.LoadoutItemEnchantment or
        ProfileArea.LoadoutRuneAttachment or
        ProfileArea.LoadoutValidation or
        ProfileArea.LoadoutRestore or
        ProfileArea.SurvivalSupplySelection or
        ProfileArea.SurvivalSupplyGeneration or
        ProfileArea.SurvivalSupplyInventory or
        ProfileArea.SurvivalEquipmentRecovery or
        ProfileArea.SurvivalHealthRecovery or
        
        // Monster Generation
        ProfileArea.MonsterTemplateLookup or
        ProfileArea.MonsterTemplateSelection or
        ProfileArea.MonsterRuntimeConstruction or
        ProfileArea.MonsterStatGeneration or
        ProfileArea.MonsterElementAssignment or
        ProfileArea.MonsterSkillAssignment or
        ProfileArea.MonsterSkillTemplateLookup or
        ProfileArea.MonsterSkillSelection or
        ProfileArea.MonsterSkillMaterialization or 
        ProfileArea.MonsterThreatTemplateQuery or
        ProfileArea.MonsterNonBossTemplateQuery
        or ProfileArea.MonsterSkillEligibility
        or ProfileArea.MonsterSkillRegularAssignment
        or ProfileArea.MonsterSkillBossAssignment
        or ProfileArea.MonsterSkillUltimateAssignment
        or ProfileArea.MonsterSkillCandidateFiltering
        or ProfileArea.MonsterSkillWeightedSelection
        or ProfileArea.MonsterSkillAssignmentLogging
        or ProfileArea.MonsterSkillTemplateQuery
        ;

    public static void Add(ProfileCount count, long value = 1) => _current?.Add(count, value);
    public static void SetConfiguration(string configuration) => _current?.SetConfiguration(configuration);

    public static ProfileArchetypeScope BeginArchetype(string archetype, string policy)
    {
        var session = _current;
        return session == null ? default : new ProfileArchetypeScope(session, archetype, policy);
    }
}

// A stack-local scope: no per-invocation heap allocation or string creation.
// Dispose exactly once (normally via using). Timings are inclusive.
public readonly struct ProfileTimingScope : IDisposable
{
    private readonly DiagnosticProfileSession? _session;
    private readonly ProfileBucket? _group;
    private readonly ProfileArea _area;
    private readonly long _started;
    private readonly long _allocated;
    private readonly bool _measureAllocations;

    internal ProfileTimingScope(DiagnosticProfileSession session, ProfileArea area, bool allocations)
    {
        _session = session;
        _group = session.CurrentGroup;
        _area = area;
        _measureAllocations = allocations;
        _allocated = allocations ? GC.GetAllocatedBytesForCurrentThread() : 0;
        _started = Stopwatch.GetTimestamp();
    }

    public void Dispose()
    {
        if (_session == null) return;
        var elapsed = Stopwatch.GetTimestamp() - _started;
        var allocated = _measureAllocations ? GC.GetAllocatedBytesForCurrentThread() - _allocated : 0;
        _session.Record(_area, elapsed, allocated, _measureAllocations, _group);
    }
}

public readonly struct ProfileArchetypeScope : IDisposable
{
    private readonly DiagnosticProfileSession? _session;
    private readonly ProfileBucket? _previous;

    internal ProfileArchetypeScope(DiagnosticProfileSession session, string archetype, string policy)
    {
        _session = session;
        _previous = session.CurrentGroup;
        session.SelectGroup(archetype, policy);
    }

    public void Dispose()
    {
        if (_session != null) _session.CurrentGroup = _previous;
    }
}

internal sealed class ProfileBucket
{
    internal readonly ProfileMeasurement[] Areas = new ProfileMeasurement[Enum.GetValues<ProfileArea>().Length];
    internal readonly long[] Counts = new long[Enum.GetValues<ProfileCount>().Length];

    internal void Record(ProfileArea area, long ticks, long allocated, bool measuredAllocation)
    {
        ref var metric = ref Areas[(int)area];
        metric = new ProfileMeasurement(metric.Calls + 1, metric.Ticks + ticks, Math.Max(metric.MaximumTicks, ticks),
            metric.AllocatedBytes + allocated, metric.AllocationSamples + (measuredAllocation ? 1 : 0));
    }
}

public sealed class DiagnosticProfileSession : IDisposable
{
    private readonly string _name;
    private readonly long _started = Stopwatch.GetTimestamp();
    private readonly long _startingAllocation = GC.GetAllocatedBytesForCurrentThread();
    private readonly ProfileBucket _total = new();
    private readonly Dictionary<(string Archetype, string Policy), ProfileBucket> _groups = new();
    private long? _finished;
    private long _allocated;
    private string _configuration = "Configuration not yet captured.";

    private readonly int _startingGen0Collections = GC.CollectionCount(0);
    private readonly int _startingGen1Collections = GC.CollectionCount(1);
    private readonly int _startingGen2Collections = GC.CollectionCount(2);
    private readonly long _startingHeapMemory = GC.GetTotalMemory(false);
    private readonly TimeSpan _startingGcPauseDuration = GC.GetTotalPauseDuration();
    private int _gen0Collections;
    private int _gen1Collections;
    private int _gen2Collections;
    private long _endingHeapMemory;
    private TimeSpan _gcPauseDuration;

    internal ProfileBucket? CurrentGroup { get; set; }

    internal DiagnosticProfileSession(string name) => _name = name;

    internal void SetConfiguration(string configuration) => _configuration = configuration;

    internal void SelectGroup(string archetype, string policy)
    {
        var key = (archetype, policy);
        if (!_groups.TryGetValue(key, out var group)) _groups.Add(key, group = new ProfileBucket());
        CurrentGroup = group;
    }

    internal void Record(ProfileArea area, long ticks, long allocated, bool measuredAllocation, ProfileBucket? group)
    {
        _total.Record(area, ticks, allocated, measuredAllocation);
        group?.Record(area, ticks, allocated, measuredAllocation);
    }

    internal void Add(ProfileCount count, long value)
    {
        _total.Counts[(int)count] += value;
        if (CurrentGroup != null) CurrentGroup.Counts[(int)count] += value;
    }

    public ProfileMeasurement GetMeasurement(ProfileArea area) => _total.Areas[(int)area];
    public long GetCount(ProfileCount count) => _total.Counts[(int)count];

    public void Finish()
    {
        if (_finished.HasValue) return;

        _finished = Stopwatch.GetTimestamp();
        _allocated = GC.GetAllocatedBytesForCurrentThread() - _startingAllocation;

        _gen0Collections = GC.CollectionCount(0) - _startingGen0Collections;
        _gen1Collections = GC.CollectionCount(1) - _startingGen1Collections;
        _gen2Collections = GC.CollectionCount(2) - _startingGen2Collections;
        _endingHeapMemory = GC.GetTotalMemory(false);
        _gcPauseDuration = GC.GetTotalPauseDuration() - _startingGcPauseDuration;

        DiagnosticProfiler.Detach(this);
    }

    public void Dispose() => Finish();

    public void WriteReport(TextWriter writer, bool succeeded)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (!_finished.HasValue) throw new InvalidOperationException("Finish the profile before writing its report.");
        var elapsedMs = (_finished.Value - _started) * 1000.0 / Stopwatch.Frequency;
        writer.WriteLine("================ DIAGNOSTIC PERFORMANCE PROFILE ================");
        writer.WriteLine($"Report: {_name}");
        writer.WriteLine($"Status: {(succeeded ? "Completed" : "Failed / partial")}");
        writer.WriteLine(_configuration);
        writer.WriteLine(
            FormattableString.Invariant(
                $"Wall time: {elapsedMs / 1000:F3} s; thread allocations: {_allocated:N0} bytes"));

        writer.WriteLine("\nMEMORY AND GARBAGE COLLECTION");
        writer.WriteLine(FormattableString.Invariant($"Starting managed memory: {_startingHeapMemory:N0} bytes"));
        writer.WriteLine(FormattableString.Invariant($"Ending managed memory: {_endingHeapMemory:N0} bytes"));
        writer.WriteLine(
            FormattableString.Invariant(
                $"Managed memory change: {_endingHeapMemory - _startingHeapMemory:+#,0;-#,0;0} bytes"));
        writer.WriteLine(FormattableString.Invariant($"Generation 0 collections: {_gen0Collections:N0}"));
        writer.WriteLine(FormattableString.Invariant($"Generation 1 collections: {_gen1Collections:N0}"));
        writer.WriteLine(FormattableString.Invariant($"Generation 2 collections: {_gen2Collections:N0}"));
        writer.WriteLine(
            FormattableString.Invariant($"Total GC pause duration: {_gcPauseDuration.TotalMilliseconds:F3} ms"));
        writer.WriteLine(
            "GC counts, pause duration and managed memory estimates are process-wide; allocation measurements are current-thread only.");
        writer.WriteLine(
            "Managed memory measurements are boundary snapshots, not peak memory or retained object measurements.");
        writer.WriteLine();
        writer.WriteLine(
            "Timings are INCLUSIVE elapsed wall time. Nested rows overlap; do not sum them or their percentages. Exclusive CPU/time is not measured.");
        writer.WriteLine(
            "ProjectionEnumeration includes time spent in its consumer between yields; ForecastQuantile isolates quantile selection.");
        writer.WriteLine(
            "Allocation samples are inclusive, current-thread only, and do not represent retained heap size. Nested allocation scopes overlap the total allocation figure.");
        writer.WriteLine(
            "Selected scopes measure allocations on every invocation. Ranked allocation rows overlap; never sum them. Bytes/sample is cumulative allocation divided by measured calls.");
        writer.WriteLine(
            "Workload-normalized measurements divide inclusive subsystem measurements by corresponding workload counters.");
        writer.WriteLine(
            "Allocation rates per workload unit are reported only for scopes with complete allocation sampling.");
        writer.WriteLine(
            "Stage 4B.2: RuneRecipePreparation measures uncached preparation attempts; request counters include cached rejections. RuneCandidateBuild/Ranking and RuneEquipmentRanking measure adaptive batches. Transaction scopes include unchanged production service calls; transaction counters count returned calls.");
        writer.WriteLine(
            "FingerprintRecord includes serialization, canonicalization, and hash append; observation scopes additionally include caller-side payload construction. FingerprintCanonicalBytes excludes framing/category/finalization bytes.");
        writer.WriteLine(
            "FailureCaptureCreate includes object/field initialization; FailureCaptureConstruction begins inside the constructor. RuneCraftPass includes successful craft/fuse/equip work. RuneSpecializedProgression is separate from adaptive RuneProgression.");
        writer.WriteLine(
            "ReferenceDataRead counts visible materialized DAO calls, not SQL statements. FloorGeneration includes internal production factory/DAO work.");
        writer.WriteLine(
            "Forecast cache observations are pre-lookup hits/misses for the sequential runner; the process-wide cache is not reset.");
        writer.WriteLine(
            "RuneMarginalUtility measures cache misses only; RuneUtilityStateBuild measures per-armor snapshot construction. Rune utility cache hits/misses count requests, and invalidations count discarded nonempty cache states.");
        writer.WriteLine(
            "Loadout projection cache counts nonzero enchantment requests; ContextSamples counts actual assessment aggregation samples. Component counters cover shared contexts only; independent AssessCurrent calls retain original instrumentation.");
        writer.WriteLine(
            "Equipment score caches count requests in shared scoring contexts; ArmorScore/WeaponScore time measures cache misses plus any independent reference calls. State build and slot build are separate inclusive scopes.");
        writer.WriteLine(
            "Merchant quote counters count complete hypothetical requests, including null results. PurchaseEvaluation/EnchantmentEvaluation measure actual evaluations; ProjectionOutcomes counts outcomes consumed on misses. State refresh excludes gold/capacity; execution eligibility is live.");
        writer.WriteLine(
            "ReportWrite/ReportFlush measure synchronous stream operations (including buffering), not physical disk latency. Production logging providers are cleared by the diagnostic runner.");
        writer.WriteLine(
            "Instrumentation has overhead; compare profiled and unprofiled Release runs and normalize by workload. Failed runs may not contain final aggregate outcome counters.");
        writer.WriteLine(
            "ThreatAware decision scopes include candidate evaluation, forecasting and selected action execution. Nested threat scopes overlap and must not be summed.");

        writer.WriteLine(
            "Threat action assessment reuse is limited to the same unchanged player-action state. Reused assessments may be attributed to FailureThreatAssessment rather than ThreatAwareDecision.");

        writer.WriteLine(
            "Conditional forecast avoidance counts candidate evaluations that do not require a new defeat forecast. These observations are not persistent cache hits.");

        writer.WriteLine(
            "ThreatAssessmentsComputed includes assessments performed outside ThreatAware decisions, including failure capture. Assessments per decision represent report-wide workload ratios.");
        WriteBucket(writer, _total, elapsedMs, succeeded);
        if (_groups.Count > 0)
        {
            writer.WriteLine("\nPER-ARCHETYPE / CONFIGURATION (same inclusive timing rules)");
            foreach (var entry in _groups)
            {
                writer.WriteLine($"\n{entry.Key.Archetype} | {entry.Key.Policy}");
                WriteBucket(writer, entry.Value, elapsedMs, succeeded);
            }
        }
        
        writer.WriteLine(
            "Monster and monster skill template caches are shared across diagnostic service scopes and reset before each report. Cache counters measure lookup requests; DAO query scopes measure actual materialized queries.");
        writer.WriteLine(
            "Monster template caches retain read-only detached definitions and return independent lists. Monster skill template caches return cloned definitions. Both caches are reset between diagnostic reports. Template query scopes measure cache misses and uncached DAO calls.");
    }

    private static void WriteBucket(TextWriter writer, ProfileBucket bucket, double reportMs, bool succeeded)
    {
        writer.WriteLine("\nRanked subsystem timings (descending inclusive total):");
        writer.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "{0,-40} {1,12} {2,15} {3,12} {4,12} {5,10} {6,15} {7,10}",
            "Subsystem", "Calls", "Total ms", "Avg ms", "Max ms", "% report", "Alloc bytes*", "Samples"));
        foreach (var area in Enum.GetValues<ProfileArea>().OrderByDescending(a => bucket.Areas[(int)a].Ticks))
        {
            var m = bucket.Areas[(int)area];
            if (m.Calls == 0) continue;
            var percent = reportMs > 0 ? 100 * m.TotalMilliseconds / reportMs : 0;
            writer.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0,-40} {1,12:N0} {2,15:F3} {3,12:F5} {4,12:F3} {5,10:F2} {6,15:N0} {7,10:N0}",
                area, m.Calls, m.TotalMilliseconds, m.AverageMilliseconds, m.MaximumMilliseconds, percent,
                m.AllocatedBytes, m.AllocationSamples));
        }

        writer.WriteLine("\nRanked allocation scopes (descending inclusive bytes; overlapping):");
        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0,-40} {1,18} {2,18} {3,13} {4,12}",
            "Subsystem", "Alloc bytes", "Bytes/sample", "Samples", "Coverage"));
        foreach (var area in Enum.GetValues<ProfileArea>().OrderByDescending(a => bucket.Areas[(int)a].AllocatedBytes))
        {
            var m = bucket.Areas[(int)area];
            if (m.AllocationSamples == 0) continue;
            writer.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0,-40} {1,18:N0} {2,18:N1} {3,13:N0} {4,12:P1}",
                area, m.AllocatedBytes, m.AverageAllocatedBytes, m.AllocationSamples, m.AllocationCoverage));
        }

        writer.WriteLine("Workload counters:");
        foreach (var count in Enum.GetValues<ProfileCount>())
            writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0,-40} {1,15:N0}", count,
                bucket.Counts[(int)count]));
        var hits = bucket.Counts[(int)ProfileCount.ForecastCacheHits];
        var misses = bucket.Counts[(int)ProfileCount.ForecastCacheMisses];
        if (hits + misses > 0)
            writer.WriteLine(
                FormattableString.Invariant($"  Forecast cache hit rate: {100.0 * hits / (hits + misses):F2}%"));
        var runeHits = bucket.Counts[(int)ProfileCount.RuneUtilityCacheHits];
        var runeMisses = bucket.Counts[(int)ProfileCount.RuneUtilityCacheMisses];
        if (runeHits + runeMisses > 0)
            writer.WriteLine(
                FormattableString.Invariant(
                    $"  Rune utility cache hit rate: {100.0 * runeHits / (runeHits + runeMisses):F2}%"));
        WriteCacheRate("Baseline assessment", ProfileCount.BaselineAssessmentCacheHits,
            ProfileCount.BaselineAssessmentCacheMisses);
        WriteCacheRate("Loadout projection", ProfileCount.LoadoutProjectionCacheHits,
            ProfileCount.LoadoutProjectionCacheMisses);
        WriteCacheRate("Projection outcome sequence", ProfileCount.ProjectionOutcomeCacheHits,
            ProfileCount.ProjectionOutcomeCacheMisses);
        WriteCacheRate("Armor score", ProfileCount.ArmorScoreCacheHits, ProfileCount.ArmorScoreCacheMisses);
        WriteCacheRate("Weapon score", ProfileCount.WeaponScoreCacheHits, ProfileCount.WeaponScoreCacheMisses);
        WriteCacheRate("Purchase quote", ProfileCount.PurchaseQuoteCacheHits, ProfileCount.PurchaseQuoteCacheMisses);
        WriteCacheRate("Enchantment quote", ProfileCount.EnchantmentQuoteCacheHits,
            ProfileCount.EnchantmentQuoteCacheMisses);
        WriteCacheRate("Monster template", ProfileCount.MonsterTemplateCacheHits, ProfileCount.MonsterTemplateCacheMisses);
        WriteCacheRate("Monster skill template", ProfileCount.MonsterSkillTemplateCacheHits, ProfileCount.MonsterSkillTemplateCacheMisses);
        var threatDecisions = bucket.Counts[(int)ProfileCount.ThreatDecisionsEvaluated];
        var reusedAssessments = bucket.Counts[(int)ProfileCount.ThreatActionAssessmentsReused];

        if (threatDecisions > 0)
        {
            writer.WriteLine(FormattableString.Invariant(
                $"  Threat action assessment reuse rate: {100.0 * reusedAssessments / threatDecisions:F2}%"));
        }

        var computedForecasts = bucket.Counts[(int)ProfileCount.ThreatConditionalForecastsComputed];
        var avoidedForecasts = bucket.Counts[(int)ProfileCount.ThreatConditionalForecastsAvoided];
        var totalForecastRequests = computedForecasts + avoidedForecasts;

        if (totalForecastRequests > 0)
        {
            writer.WriteLine(FormattableString.Invariant(
                $"  Conditional forecast avoidance rate: {100.0 * avoidedForecasts / totalForecastRequests:F2}%"));
        }

        var threatAssessments = bucket.Counts[(int)ProfileCount.ThreatAssessmentsComputed];

        if (threatDecisions > 0 && threatAssessments > 0)
        {
            writer.WriteLine(FormattableString.Invariant(
                $"  Total threat assessments per evaluated decision: {(double)threatAssessments / threatDecisions:F3}"));
        }
        void WriteCacheRate(string name, ProfileCount hit, ProfileCount miss)
        {
            var h = bucket.Counts[(int)hit];
            var m = bucket.Counts[(int)miss];
            if (h + m > 0)
                writer.WriteLine(FormattableString.Invariant($"  {name} cache hit rate: {100.0 * h / (h + m):F2}%"));
        }

        var campaign = bucket.Areas[(int)ProfileArea.Campaign];
        if (campaign.Calls > 0)
            writer.WriteLine(
                FormattableString.Invariant($"  Mean campaign scope: {campaign.AverageMilliseconds:F3} ms"));

        if (!succeeded)
        {
            writer.WriteLine("\nNormalized workload measurements omitted because the diagnostic did not complete.");
            return;
        }

        writer.WriteLine("\nNormalized workload measurements:");
        WriteWorkloadRate("Skill archetype sample", ProfileArea.DiagnosticSample, ProfileCount.SkillArchetypeSamples);
        WriteWorkloadRate("Skill trial", ProfileArea.SkillScenarioExecution, ProfileCount.SkillTrialsCompleted);
        WriteWorkloadRate("Skill timeline round", ProfileArea.SkillTimelineExecution,
            ProfileCount.SkillTimelineRoundsCompleted);
        WriteWorkloadRate("Skill stacking trial", ProfileArea.SkillStackingExecution,
            ProfileCount.SkillStackingTrialsCompleted);
        WriteWorkloadRate("Survival sequence", ProfileArea.SurvivalSequence, ProfileCount.SurvivalSequences);
        WriteWorkloadRate("Survival encounter", ProfileArea.SurvivalEncounter,
            ProfileCount.SurvivalEncountersAttempted);
        WriteWorkloadRate("Survival encounter cost per round", ProfileArea.SurvivalEncounter,
            ProfileCount.SurvivalCombatRoundsCompleted);
        WriteWorkloadRate("Survival opponent generation", ProfileArea.SurvivalOpponentGeneration,
            ProfileCount.SurvivalOpponentsGenerated);
        WriteWorkloadRate("Survival recovery operation", ProfileArea.SurvivalRecovery,
            ProfileCount.SurvivalRecoveryOperations);
        // ThreatAware Combat Decisions
        WriteWorkloadRate("ThreatAware decision", ProfileArea.ThreatAwareDecision,
            ProfileCount.ThreatDecisionsEvaluated);

        WriteWorkloadRate("Threat assessment", ProfileArea.ThreatAssessment,
            ProfileCount.ThreatAssessmentsComputed);

        WriteWorkloadRate("Conditional threat forecast", ProfileArea.ThreatConditionalForecast,
            ProfileCount.ThreatConditionalForecastsComputed);

        WriteWorkloadRate("Damage candidate evaluation", ProfileArea.ThreatDamageCandidateEvaluation,
            ProfileCount.ThreatDamageCandidatesEvaluated);

        WriteWorkloadRate("Defense candidate evaluation", ProfileArea.ThreatDefenseCandidateEvaluation,
            ProfileCount.ThreatDefenseCandidatesEvaluated);

        void WriteWorkloadRate(string name, ProfileArea area, ProfileCount count)
        {
            var measurement = bucket.Areas[(int)area];
            var workload = bucket.Counts[(int)count];

            if (workload <= 0 || measurement.Calls == 0) return;

            writer.WriteLine(
                FormattableString.Invariant($"  {name}: {measurement.TotalMilliseconds / workload:F5} ms/unit"));

            if (measurement.AllocationSamples == measurement.Calls)
                writer.WriteLine(FormattableString.Invariant(
                    $"    Allocations: {(double)measurement.AllocatedBytes / workload:N1} bytes/unit"));
        }
    }
}