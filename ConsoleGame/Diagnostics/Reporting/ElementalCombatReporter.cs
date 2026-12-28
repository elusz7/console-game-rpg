using ConsoleGame.Diagnostics.Models.Stats;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;

namespace ConsoleGame.Diagnostics.Reporting;

public static class ElementalCombatReporter
{
    private const decimal MinimumExpectedProcObservations = 10M;
    private const decimal ProcWarningStandardDeviations = 4M;

    #region Header and Footer

    public static void PrintHeader(int iterations, int maximumLevel, int seed, string archetype)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumLevel);
        ArgumentException.ThrowIfNullOrWhiteSpace(archetype);

        Console.WriteLine("================ ELEMENTAL COMBAT DIAGNOSTIC ================");
        Console.WriteLine($"Trials per profile: {iterations:N0}; maximum level: {maximumLevel}; seed: {seed}; reference archetype: {archetype}");

        Console.WriteLine();
        Console.WriteLine("SIMULATION SCOPE");
        Console.WriteLine("Controlled synthetic opponents and equipment.");
        Console.WriteLine("Actual production attacks, rune equipment, effect registration, DoT ticks and status expiration.");
        Console.WriteLine("One qualifying attack followed by owner-turn DoT and status advancement until expiration.");
        Console.WriteLine("No intervening actions or effect reapplication in single-hit rows.");
        Console.WriteLine("Artificial high HP prevents overkill in ordinary single-hit profiles.");
        Console.WriteLine("HP removed includes standard direct damage.");
        Console.WriteLine("Elemental totals exclude standard damage and subsequent tactical benefits.");

        Console.WriteLine();
        Console.WriteLine("ARMOR AND MONSTER PROFILES");
        Console.WriteLine("Armor comparisons use the same four synthetic pieces with zero, one or four matching runes, or four nonmatching runes.");
        Console.WriteLine("Incoming elemental power = 2 + level.");
        Console.WriteLine("Threat controls status chance, power and duration.");
        Console.WriteLine("Synthetic powers are not actual campaign distributions.");

        Console.WriteLine();
        Console.WriteLine("RANDOMNESS");
        Console.WriteLine("Weapon rune status chance uses injected random; seed does control those rolls.");
        Console.WriteLine("Monster status rolls use an independent seeded stream.");
        Console.WriteLine("Observed status proc frequencies are descriptive statistical measurements.");

        Console.WriteLine();
        Console.WriteLine("MEASUREMENT CONVENTIONS");
        Console.WriteLine("Triples = min/mean/max; '-' indicates no applicable observations.");
        Console.WriteLine("Raw damage, mitigation, amplification and modifier calculations retain decimal precision.");
        Console.WriteLine("Final resolved damage and actual HP removed remain integral combat outcomes.");
        Console.WriteLine("DoT rounding adjustments are signed and recorded separately from mitigation.");
        Console.WriteLine("Resolved damage may include overkill; actual HP removed excludes overkill.");
        Console.WriteLine("Status application and DoT application are independently measured.");
        Console.WriteLine("Application rates use eligible landed positive-elemental hits unless otherwise stated.");
        Console.WriteLine("Pooled ratios use aggregate numerators and denominators.");
    }

    public static void PrintFooter()
    {
        Console.WriteLine();
        Console.WriteLine("INTERPRETATION");

        Console.WriteLine();
        Console.WriteLine("ELEMENTAL DAMAGE");
        Console.WriteLine("Direct elemental damage describes the resolved elemental component of the initial attack.");
        Console.WriteLine("Total elemental damage includes direct elemental damage and subsequent resolved DoT.");
        Console.WriteLine("Actual total HP removed may additionally include standard direct damage.");
        Console.WriteLine("Resolved elemental damage does not include the tactical value of subsequent status effects.");

        Console.WriteLine();
        Console.WriteLine("DAMAGE OVER TIME");
        Console.WriteLine("Mitigated DoT damage equals raw damage minus prevention plus amplification.");
        Console.WriteLine("Final DoT damage equals mitigated damage plus signed rounding adjustment.");
        Console.WriteLine("Health-accounted damage equals actual HP removed plus overkill.");
        Console.WriteLine("DoT prevention and amplification are relative to raw tick damage, not actual HP loss.");
        Console.WriteLine("Zero-damage ticks are processed ticks resolving to zero final damage.");
        Console.WriteLine("Intermediate boss phase transitions, if present, are not lethal ticks.");
        Console.WriteLine("Conditional tick-position averages include only samples reaching the corresponding tick.");
        Console.WriteLine("Unconditional tick-position averages divide by the complete profile sample population.");

        Console.WriteLine();
        Console.WriteLine("STATUS EFFECTS");
        Console.WriteLine("Status magnitude is conditional on successful application.");
        Console.WriteLine("Stat reductions reflect effective stat floors; other values represent effect-manager modifiers.");
        Console.WriteLine("Forced status probes report actual stat, healing or damage changes independently of proc frequency.");
        Console.WriteLine("Corrupted reports raw outgoing damage before mitigation.");
        Console.WriteLine("Status power, duration and effective magnitude describe different measurements.");
        Console.WriteLine("Status magnitude values from different elements are not directly interchangeable measures of combat value.");

        Console.WriteLine();
        Console.WriteLine("STATISTICAL INTERPRETATION");
        Console.WriteLine("Expected proc rates describe the configured probability per eligible hit.");
        Console.WriteLine("Observed proc rates fluctuate because of finite sampling.");
        Console.WriteLine("Proc uncertainty warnings use an approximate binomial standard deviation.");
        Console.WriteLine("Warnings are informational and are not structural validation failures.");
        Console.WriteLine("Small expected success or failure populations are excluded from the normal-approximation warning.");

        Console.WriteLine();
        Console.WriteLine("Structural validation passed; observed proc rates are informational, not guaranteed exact percentages.");
        Console.WriteLine("================ END ELEMENTAL COMBAT ================");
    }

    #endregion

    #region Profile Reporting

    public static void PrintTableHeader()
    {
        Console.WriteLine();
        Console.WriteLine("ELEMENTAL COMBAT PROFILES");

        Console.WriteLine(
            "Profile | N | Dodge% | Eligible | StatusProc% | ExpectedProc% | DoT%Eligible | DirectElem | DoT | TotalElemental | ActualHPRemoved | Deaths | LethalTicks");
    }

    public static void PrintRow(string name, ElementalCombatStats s, decimal expectedProc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(s);

        if (expectedProc is < 0M or > 100M)
            throw new ArgumentOutOfRangeException(nameof(expectedProc));

        s.Validate();

        PrintProfileSummary(name, s, expectedProc);

        if (s.Samples == 0)
        {
            Console.WriteLine("  No profile observations.");
            return;
        }

        PrintAttackObservations(s);
        PrintElementalDamage(s);

        PrintDoTApplications(s);
        PrintDoTDamage(s);
        PrintDoTEffectiveness(s);
        PrintDoTHealthAccounting(s);
        PrintDoTByTurn(s);

        PrintStatusApplications(s, expectedProc);
        PrintStatusEffectiveness(s);

        PrintProcUncertainty(s, expectedProc);

        Console.WriteLine();
    }

    private static void PrintProfileSummary(string name, ElementalCombatStats s, decimal expectedProc)
    {
        Console.WriteLine(
            $"{name} | {s.Samples:N0} | {Pct(s.Dodges, s.Samples, "F1")} | {s.EligibleHits:N0} | {PctWithCount(s.StatusApplications, s.EligibleHits)} | {expectedProc:F2} | {Pct(s.DotApplications, s.EligibleHits, "F1")} | {s.Direct} | {s.Dot} | {s.TotalElemental} | {s.HpRemoved} | {s.Deaths:N0} | {s.LethalTicks:N0}");
    }

    #endregion

    #region Initial Attack Observations

    private static void PrintAttackObservations(ElementalCombatStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  INITIAL ATTACK OBSERVATIONS");

        var landed = (long)s.Samples - s.Dodges;
        var ineligibleLanded = landed - s.EligibleHits;

        Console.WriteLine($"    Attack samples: {s.Samples:N0}");
        Console.WriteLine($"    Dodged attacks: {PctWithCount(s.Dodges, s.Samples)}");
        Console.WriteLine($"    Non-dodged attacks: {PctWithCount(landed, s.Samples)}");

        Console.WriteLine($"    Eligible elemental hits: {s.EligibleHits:N0}");
        Console.WriteLine($"    Ineligible non-dodged hits: {ineligibleLanded:N0}");

        Console.WriteLine($"    Eligibility among all attack samples: {PctWithCount(s.EligibleHits, s.Samples)}");
        Console.WriteLine($"    Eligibility among non-dodged attacks: {PctWithCount(s.EligibleHits, landed)}");

        Console.WriteLine("    Non-dodged attacks do not necessarily resolve to positive elemental damage.");
    }

    #endregion

    #region Elemental Damage

    private static void PrintElementalDamage(ElementalCombatStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  ELEMENTAL DAMAGE COMPOSITION");

        Console.WriteLine($"    Raw direct elemental damage: {s.RawDirect}");
        Console.WriteLine($"    Resolved direct elemental damage: {s.Direct}");
        Console.WriteLine($"    Resolved DoT damage: {s.Dot}");
        Console.WriteLine($"    Total resolved elemental damage: {s.TotalElemental}");
        Console.WriteLine($"    Actual total HP removed: {s.HpRemoved}");

        var rawDirect = s.RawDirect.Sum;
        var direct = s.Direct.Sum;
        var dot = s.Dot.Sum;
        var total = s.TotalElemental.Sum;
        var hpRemoved = s.HpRemoved.Sum;

        Console.WriteLine();
        Console.WriteLine("    Pooled damage totals:");

        Console.WriteLine($"      Raw direct elemental damage={rawDirect:N2}");
        Console.WriteLine($"      Resolved direct elemental damage={direct:N0}");
        Console.WriteLine($"      Resolved DoT damage={dot:N0}");
        Console.WriteLine($"      Total resolved elemental damage={total:N0}");
        Console.WriteLine($"      Actual total HP removed={hpRemoved:N0}");

        Console.WriteLine();
        Console.WriteLine("    Elemental damage composition:");

        Console.WriteLine($"      Direct elemental share%={Pct(direct, total)}");
        Console.WriteLine($"      DoT share%={Pct(dot, total)}");

        Console.WriteLine($"      Resolved direct/raw direct ratio={Ratio(direct, rawDirect)}");
        Console.WriteLine($"      DoT/direct elemental ratio={Ratio(dot, direct)}");

        Console.WriteLine();
        Console.WriteLine("    Pooled damage averages:");

        Console.WriteLine($"      Raw direct damage per attack sample={Ratio(rawDirect, s.Samples)}");
        Console.WriteLine($"      Resolved direct elemental damage per attack sample={Ratio(direct, s.Samples)}");
        Console.WriteLine($"      Resolved DoT damage per attack sample={Ratio(dot, s.Samples)}");
        Console.WriteLine($"      Total elemental damage per attack sample={Ratio(total, s.Samples)}");
        Console.WriteLine($"      Actual HP removed per attack sample={Ratio(hpRemoved, s.Samples)}");

        Console.WriteLine($"      DoT damage per application={Ratio(dot, s.DotApplications)}");

        Console.WriteLine("    Actual total HP removed includes standard direct damage and is not an elemental-only measurement.");
        Console.WriteLine("    The resolved/raw direct ratio may reflect dodge, mitigation, amplification and rounding.");
    }

    #endregion

    #region DoT Applications

    private static void PrintDoTApplications(ElementalCombatStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  DAMAGE-OVER-TIME APPLICATIONS");

        Console.WriteLine($"    DoT applications: {s.DotApplications:N0}");

        Console.WriteLine($"    Application rate among eligible hits: {PctWithCount(s.DotApplications, s.EligibleHits)}");
        Console.WriteLine($"    Application rate among all attack samples: {PctWithCount(s.DotApplications, s.Samples)}");

        Console.WriteLine($"    Eligible hits without DoT application: {s.EligibleHits - s.DotApplications:N0}");

        Console.WriteLine($"    Registered DoT power: {s.DotPower} (N={s.DotPower.Count:N0})");
        Console.WriteLine($"    Registered DoT duration: {s.DotDuration} (N={s.DotDuration.Count:N0})");

        Console.WriteLine($"    Processed tick count per sample: {s.TickCount}");
        Console.WriteLine($"    Pooled ticks per application: {Ratio(s.Ticks, s.DotApplications)}");

        Console.WriteLine("    Registered power and duration are conditional on recorded DoT applications.");
    }

    #endregion

    #region DoT Damage Accounting

    private static void PrintDoTDamage(ElementalCombatStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  DAMAGE-OVER-TIME DAMAGE ACCOUNTING");

        Console.WriteLine("    Tick damage observations (min/mean/max):");

        Console.WriteLine($"      Raw damage: {s.RawDot}");
        Console.WriteLine($"      Damage prevented: {s.Prevented}");
        Console.WriteLine($"      Damage amplified: {s.Amplified}");
        Console.WriteLine($"      Mitigated damage: {s.MitigatedDot}");
        Console.WriteLine($"      Signed rounding adjustment: {s.DotRoundingAdjustment}");
        Console.WriteLine($"      Final resolved damage: {s.FinalDot}");

        var raw = s.RawDot.Sum;
        var prevented = s.Prevented.Sum;
        var amplified = s.Amplified.Sum;
        var mitigated = s.MitigatedDot.Sum;
        var rounding = s.DotRoundingAdjustment.Sum;
        var final = s.FinalDot.Sum;

        Console.WriteLine();
        Console.WriteLine("    Pooled tick damage accounting:");

        Console.WriteLine($"      Raw damage={raw:N2}");
        Console.WriteLine($"      Prevented damage={prevented:N2}");
        Console.WriteLine($"      Amplified damage={amplified:N2}");
        Console.WriteLine($"      Mitigated damage={mitigated:N2}");
        Console.WriteLine($"      Signed rounding adjustment={rounding:+0.00;-0.00;0.00}");
        Console.WriteLine($"      Final resolved damage={final:N0}");

        Console.WriteLine();
        Console.WriteLine("    Pooled damage effectiveness:");

        Console.WriteLine($"      Prevention%={Pct(prevented, raw)}");
        Console.WriteLine($"      Amplification%={Pct(amplified, raw)}");

        Console.WriteLine($"      Net mitigation%={Pct(prevented - amplified, raw)}");
        Console.WriteLine($"      Mitigated/raw damage ratio={Ratio(mitigated, raw)}");
        Console.WriteLine($"      Final/raw damage ratio={Ratio(final, raw)}");

        Console.WriteLine($"      Mean raw damage per tick={Ratio(raw, s.Ticks)}");
        Console.WriteLine($"      Mean mitigated damage per tick={Ratio(mitigated, s.Ticks)}");
        Console.WriteLine($"      Mean final damage per tick={Ratio(final, s.Ticks)}");

        Console.WriteLine($"      Mean signed rounding per tick={Ratio(rounding, s.Ticks, "F4")}");

        Console.WriteLine("    Negative net mitigation indicates amplification exceeded prevention.");
    }

    #endregion

    #region DoT Tick Effectiveness

    private static void PrintDoTEffectiveness(ElementalCombatStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  DAMAGE-OVER-TIME TICK EFFECTIVENESS");

        var damagingTicks = s.Ticks - s.ZeroTicks;

        Console.WriteLine($"    Processed ticks: {s.Ticks:N0}");
        Console.WriteLine($"    Damaging ticks: {PctWithCount(damagingTicks, s.Ticks)}");
        Console.WriteLine($"    Zero-damage ticks: {PctWithCount(s.ZeroTicks, s.Ticks)}");

        Console.WriteLine($"    Lethal ticks: {PctWithCount(s.LethalTicks, s.Ticks)}");

        Console.WriteLine($"    Lethal share of damaging ticks: {PctWithCount(s.LethalTicks, damagingTicks)}");

        Console.WriteLine($"    Mean damage per processed tick: {Ratio(s.FinalDot.Sum, s.Ticks)}");
        Console.WriteLine($"    Mean damage per damaging tick: {Ratio(s.FinalDot.Sum, damagingTicks)}");

        Console.WriteLine($"    Deaths: {s.Deaths:N0}");
        Console.WriteLine($"    Death rate per attack sample: {PctWithCount(s.Deaths, s.Samples)}");

        Console.WriteLine($"    Lethal DoT ticks per application%: {Pct(s.LethalTicks, s.DotApplications)}");

        Console.WriteLine("    Death observations may include the initial direct attack.");
        Console.WriteLine("    Lethal ticks specifically describe deaths caused by DoT processing.");
    }

    #endregion

    #region DoT Health Accounting

    private static void PrintDoTHealthAccounting(ElementalCombatStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  DAMAGE-OVER-TIME HEALTH ACCOUNTING");

        var final = s.FinalDot.Sum;
        var accounted = s.HealthAccountedDamage;
        var actual = s.DotHPRemoved;
        var overkill = s.DotOverkill;

        var unaccountedTicks = s.Ticks - s.HealthAccountedTicks;
        var unaccountedDamage = final - accounted;

        Console.WriteLine($"    Final resolved DoT damage: {final:N0}");
        Console.WriteLine($"    Health-accounted DoT damage: {accounted:N0}");

        Console.WriteLine($"    Actual DoT HP removed: {actual:N0}");
        Console.WriteLine($"    DoT overkill: {overkill:N0}");

        Console.WriteLine($"    Health-accounted ticks: {PctWithCount(s.HealthAccountedTicks, s.Ticks)}");

        Console.WriteLine($"    Health-accounted damage%: {Pct(accounted, final)}");

        Console.WriteLine($"    Unaccounted ticks: {unaccountedTicks:N0}");
        Console.WriteLine($"    Unaccounted resolved damage: {unaccountedDamage:N0}");

        Console.WriteLine();
        Console.WriteLine("    Health-accounted damage effectiveness:");

        Console.WriteLine($"      Actual HP removal efficiency%={Pct(actual, accounted)}");
        Console.WriteLine($"      Overkill%={Pct(overkill, accounted)}");

        Console.WriteLine($"      Actual HP removed per accounted tick={Ratio(actual, s.HealthAccountedTicks)}");
        Console.WriteLine($"      Overkill per accounted tick={Ratio(overkill, s.HealthAccountedTicks)}");

        Console.WriteLine($"      Actual DoT HP removed per attack sample={Ratio(actual, s.Samples)}");

        Console.WriteLine("    Actual HP removal and overkill percentages use health-accounted damage as their denominator.");

        if (unaccountedTicks > 0 || unaccountedDamage > 0M)
        {
            Console.WriteLine("    WARNING: incomplete DoT health metadata; actual HP removal totals are partial.");
        }
    }

    #endregion

    #region DoT Damage by Tick Position

    private static void PrintDoTByTurn(ElementalCombatStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  DAMAGE-OVER-TIME BY PROCESSED TICK POSITION");

        if (s.DamageByTurn.Count == 0)
        {
            Console.WriteLine("    No processed tick observations.");
            return;
        }

        Console.WriteLine(
            $"    {"Tick",6} {"Samples",10} {"Coverage%",12} {"Resolved min/mean/max",26} {"Total damage",15} {"Damage/Profile",16}");

        foreach (var (turn, metric) in s.DamageByTurn.OrderBy(x => x.Key))
        {
            Console.WriteLine(
                $"    {turn,6} {metric.Count,10:N0} {Pct(metric.Count, s.DotApplications),12} {metric.Format(),26} {metric.Sum,15:N0} {Ratio(metric.Sum, s.Samples),16}");
        }

        Console.WriteLine();
        Console.WriteLine("    Samples count applications reaching the corresponding processed tick.");
        Console.WriteLine("    Coverage% uses recorded DoT applications as its denominator.");
        Console.WriteLine("    Conditional damage triples exclude applications that did not reach the tick.");
        Console.WriteLine("    Damage/Profile is unconditional damage per original attack sample.");
        Console.WriteLine("    Tick positions are ordinal observations, not absolute combat round numbers.");
    }

    #endregion

    #region Status Applications

    private static void PrintStatusApplications(ElementalCombatStats s, decimal expectedProc)
    {
        Console.WriteLine();
        Console.WriteLine("  ELEMENTAL STATUS APPLICATIONS");

        var expectedApplications = s.EligibleHits * expectedProc / 100M;

        Console.WriteLine($"    Eligible elemental hits: {s.EligibleHits:N0}");
        Console.WriteLine($"    Successful status applications: {s.StatusApplications:N0}");

        Console.WriteLine($"    Eligible hits without status application: {s.EligibleHits - s.StatusApplications:N0}");

        Console.WriteLine($"    Observed application rate: {PctWithCount(s.StatusApplications, s.EligibleHits)}");
        Console.WriteLine($"    Expected application probability: {expectedProc:F2}%");

        Console.WriteLine($"    Expected application count: {expectedApplications:N2}");

        Console.WriteLine($"    Application rate among all attack samples: {PctWithCount(s.StatusApplications, s.Samples)}");

        if (s.EligibleHits == 0)
        {
            Console.WriteLine("    Observed versus expected application comparison: -");
            return;
        }

        var observedProc = PercentageValue(s.StatusApplications, s.EligibleHits);
        var countDifference = s.StatusApplications - expectedApplications;
        var percentageDifference = observedProc - expectedProc;

        Console.WriteLine($"    Observed minus expected applications: {countDifference:+0.00;-0.00;0.00}");

        Console.WriteLine($"    Observed minus expected proc rate: {percentageDifference:+0.00;-0.00;0.00} percentage points");

        Console.WriteLine($"    Observed/expected application ratio: {Ratio(s.StatusApplications, expectedApplications)}");
    }

    private static void PrintStatusEffectiveness(ElementalCombatStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  ELEMENTAL STATUS EFFECTIVENESS");

        Console.WriteLine($"    Registered status power: {s.StatusPower} (N={s.StatusPower.Count:N0})");
        Console.WriteLine($"    Registered status duration: {s.StatusDuration} (N={s.StatusDuration.Count:N0})");
        Console.WriteLine($"    Effective status magnitude: {s.StatusBenefit} (N={s.StatusBenefit.Count:N0})");

        if (s.StatusApplications == 0)
        {
            Console.WriteLine("    No successful status application observations.");
            return;
        }

        Console.WriteLine();
        Console.WriteLine("    Conditional status averages:");

        Console.WriteLine($"      Mean registered power: {Mean(s.StatusPower)}");
        Console.WriteLine($"      Mean registered duration: {Mean(s.StatusDuration)}");
        Console.WriteLine($"      Mean effective magnitude: {Mean(s.StatusBenefit)}");

        Console.WriteLine();
        Console.WriteLine("    Proc-weighted status observations:");

        Console.WriteLine($"      Registered power per eligible hit: {Ratio(s.StatusPower.Sum, s.EligibleHits)}");
        Console.WriteLine($"      Effective magnitude per eligible hit: {Ratio(s.StatusBenefit.Sum, s.EligibleHits)}");

        Console.WriteLine($"      Registered power per attack sample: {Ratio(s.StatusPower.Sum, s.Samples)}");
        Console.WriteLine($"      Effective magnitude per attack sample: {Ratio(s.StatusBenefit.Sum, s.Samples)}");

        Console.WriteLine("    Proc-weighted magnitude includes attacks without a successful status application.");
        Console.WriteLine("    Magnitudes should only be compared directly between compatible status effects.");
    }

    #endregion

    #region Proc Uncertainty

    private static void PrintProcUncertainty(ElementalCombatStats s, decimal expectedProc)
    {
        Console.WriteLine();
        Console.WriteLine("  STATUS PROC STATISTICAL OBSERVATIONS");

        if (s.EligibleHits == 0)
        {
            Console.WriteLine("    No eligible hits; proc uncertainty is not applicable.");
            return;
        }

        var probability = expectedProc / 100M;
        var expected = s.EligibleHits * probability;
        var expectedFailures = s.EligibleHits - expected;

        Console.WriteLine($"    Expected successful applications: {expected:N2}");
        Console.WriteLine($"    Expected unsuccessful applications: {expectedFailures:N2}");

        if (probability is 0M or 1M)
        {
            Console.WriteLine("    Configured probability is deterministic; binomial variance is zero.");

            if (s.StatusApplications != expected)
                Console.WriteLine("    WARNING: observed application count differs from the deterministic expectation.");

            return;
        }

        if (expected < MinimumExpectedProcObservations ||
            expectedFailures < MinimumExpectedProcObservations)
        {
            Console.WriteLine("    Insufficient expected successes or failures for the normal-approximation warning.");
            return;
        }

        var variance = s.EligibleHits * probability * (1M - probability);
        var standardDeviation = DecimalSqrt(variance);

        var difference = s.StatusApplications - expected;
        var standardizedDifference = SafeRatio(difference, standardDeviation);

        var standardError = standardDeviation / s.EligibleHits * 100M;

        var warningDistance = ProcWarningStandardDeviations * standardDeviation;

        var lowerCount = Math.Max(0M, expected - warningDistance);
        var upperCount = Math.Min(s.EligibleHits, expected + warningDistance);

        Console.WriteLine($"    Binomial variance: {variance:N4}");
        Console.WriteLine($"    Expected count standard deviation: {standardDeviation:N4}");

        Console.WriteLine($"    Proc-rate standard error: {standardError:F4} percentage points");

        Console.WriteLine($"    Standardized count difference: {standardizedDifference:+0.00;-0.00;0.00}");

        Console.WriteLine($"    Approximate {ProcWarningStandardDeviations:F0}-SD count band: {lowerCount:F2}-{upperCount:F2}");

        if (Math.Abs(difference) > warningDistance)
        {
            Console.WriteLine($"    WARNING: proc count more than {ProcWarningStandardDeviations:F0} binomial standard deviations from expectation.");
            Console.WriteLine("    This warning is informational and is not a structural test failure.");
        }
        else
        {
            Console.WriteLine("    Observed proc count is within the configured statistical warning band.");
        }
    }

    private static decimal DecimalSqrt(decimal value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);

        if (value == 0M)
            return 0M;

        const decimal tolerance = 0.000000000001M;
        const int maximumIterations = 128;

        var estimate = value >= 1M ? value : 1M;

        for (var i = 0; i < maximumIterations; i++)
        {
            var next = (estimate + value / estimate) / 2M;

            if (Math.Abs(next - estimate) <= tolerance)
                return next;

            estimate = next;
        }

        return estimate;
    }

    #endregion
}