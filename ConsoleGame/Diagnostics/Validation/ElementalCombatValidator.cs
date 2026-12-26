using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;

namespace ConsoleGame.Diagnostics.Validation;

public static class ElementalCombatValidator
{
    private const decimal ValidationTolerance = 0.000001M;

    public static void ValidateSingleHit(ElementalCombatStats s, int iterations, bool dodge, bool immuneToDot = false)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        s.Validate(iterations);
        s.ValidateCompleteHealthAccounting();

        ValidateDodge(s, iterations, dodge);
        ValidateApplications(s);
        ValidateDamage(s);
        ValidateDoTLifecycle(s);
        ValidateNonlethalProfile(s);

        if (immuneToDot)
            ValidateDoTImmunity(s);
    }

    private static void ValidateDodge(ElementalCombatStats s, int iterations, bool dodge)
    {
        var expectedDodges = dodge ? iterations : 0;

        if (s.Dodges != expectedDodges)
        {
            throw new InvalidOperationException(
                $"Controlled dodge outcome failed. Expected {expectedDodges}, observed {s.Dodges}.");
        }

        if (!dodge)
            return;

        if (s.Direct.Sum != 0M ||
            s.Dot.Sum != 0M ||
            s.TotalElemental.Sum != 0M ||
            s.HpRemoved.Sum != 0M)
        {
            throw new InvalidOperationException("Dodged attack caused resolved damage or HP loss.");
        }

        if (s.EligibleHits != 0 ||
            s.DotApplications != 0 ||
            s.StatusApplications != 0)
        {
            throw new InvalidOperationException("Dodged attack caused elemental effects.");
        }

        if (s.Ticks != 0 ||
            s.ZeroTicks != 0 ||
            s.LethalTicks != 0 ||
            s.BossPhaseTransitions != 0)
        {
            throw new InvalidOperationException("Dodged attack produced DoT activity.");
        }

        if (s.DotPower.Count != 0 ||
            s.DotDuration.Count != 0 ||
            s.StatusPower.Count != 0 ||
            s.StatusDuration.Count != 0 ||
            s.StatusBenefit.Count != 0)
        {
            throw new InvalidOperationException("Dodged attack produced elemental effect measurements.");
        }

        // RawDirect is intentionally not required to be zero.
        // Incoming raw damage may be recorded before dodge resolution.
    }

    private static void ValidateApplications(ElementalCombatStats s)
    {
        if (s.DotApplications != s.EligibleHits)
            throw new InvalidOperationException("Single-hit DoT applications do not reconcile with eligible elemental hits.");

        if (s.StatusApplications > s.EligibleHits)
            throw new InvalidOperationException("Status applications exceed eligible elemental hits.");

        if (s.EligibleHits == 0)
        {
            ValidateNoApplications(s);
            return;
        }

        if (s.Direct.Sum < s.EligibleHits)
            throw new InvalidOperationException("Resolved elemental damage is below the eligible hit count.");

        if (s.DotDuration.Count != s.DotApplications ||
            s.DotPower.Count != s.DotApplications)
        {
            throw new InvalidOperationException("Registered DoT observations do not reconcile with applications.");
        }

        if (s.StatusPower.Count != s.StatusApplications ||
            s.StatusDuration.Count != s.StatusApplications)
        {
            throw new InvalidOperationException("Registered status observations do not reconcile with applications.");
        }

        if (s.StatusBenefit.Count > s.StatusApplications)
            throw new InvalidOperationException("Status benefit observations exceed successful applications.");
    }

    private static void ValidateNoApplications(ElementalCombatStats s)
    {
        if (s.Direct.Sum != 0M)
            throw new InvalidOperationException("Positive elemental damage recorded without eligible hits.");

        if (s.DotApplications != 0 || s.StatusApplications != 0)
            throw new InvalidOperationException("Elemental effects applied without eligible hits.");

        if (s.Dot.Sum != 0M ||
            s.TickCount.Sum != 0M ||
            s.Ticks != 0 ||
            s.DamageByTurn.Count != 0)
        {
            throw new InvalidOperationException("DoT activity recorded without eligible applications.");
        }

        DiagnosticMetric[] measurements =
        [
            s.RawDot,
            s.MitigatedDot,
            s.FinalDot,
            s.Prevented,
            s.Amplified,
            s.DotRoundingAdjustment,
            s.ActualDotDamage,
            s.OverkillDotDamage,
            s.DotPower,
            s.DotDuration,
            s.StatusPower,
            s.StatusDuration,
            s.StatusBenefit
        ];

        if (measurements.Any(metric => metric.Count != 0 || metric.Sum != 0M))
            throw new InvalidOperationException("Elemental effect measurements recorded without applications.");

        if (s.DotHealthAccountedTicks != 0 ||
            s.DotHealthAccountedDamage != 0 ||
            s.DotHealthRemoved != 0 ||
            s.DotOverkill != 0)
        {
            throw new InvalidOperationException("DoT health accounting recorded without applications.");
        }
    }

    private static void ValidateDamage(ElementalCombatStats s)
    {
        if (s.TotalElemental.Sum != s.Direct.Sum + s.Dot.Sum)
            throw new InvalidOperationException("Single-hit elemental damage composition does not reconcile.");

        if (s.Dot.Sum != s.FinalDot.Sum)
            throw new InvalidOperationException("Single-hit resolved DoT damage does not reconcile.");

        var expectedMitigated = s.RawDot.Sum - s.Prevented.Sum + s.Amplified.Sum;

        if (Math.Abs(s.MitigatedDot.Sum - expectedMitigated) > ValidationTolerance)
            throw new InvalidOperationException("Single-hit DoT mitigation conservation failed.");

        var expectedFinal = s.MitigatedDot.Sum + s.DotRoundingAdjustment.Sum;

        if (Math.Abs(s.FinalDot.Sum - expectedFinal) > ValidationTolerance)
            throw new InvalidOperationException("Single-hit DoT rounding conservation failed.");

        if (s.DotHealthAccountedTicks != s.Ticks ||
            s.DotHealthAccountedDamage != s.FinalDot.Sum)
        {
            throw new InvalidOperationException("Single-hit DoT health accounting is incomplete.");
        }

        if ((decimal)s.DotHealthRemoved + s.DotOverkill != s.FinalDot.Sum)
            throw new InvalidOperationException("Single-hit DoT health conservation failed.");

        if (s.DotHealthRemoved > s.HpRemoved.Sum)
            throw new InvalidOperationException("Actual DoT HP removal exceeds total HP removal.");
    }

    private static void ValidateDoTLifecycle(ElementalCombatStats s)
    {
        if (s.TickCount.Sum != s.Ticks)
            throw new InvalidOperationException("Single-hit processed tick counts do not reconcile.");

        if (s.DotDuration.Sum != s.Ticks)
        {
            throw new InvalidOperationException(
                $"Single-hit DoT duration does not reconcile. Registered={s.DotDuration.Sum}, processed={s.Ticks}.");
        }

        if (s.DotApplications == 0)
            return;

        if (s.Ticks == 0)
            throw new InvalidOperationException("Single-hit DoT applications produced no processed ticks.");

        if (!s.DamageByTurn.TryGetValue(1, out var firstTick) ||
            firstTick.Count != s.DotApplications)
        {
            throw new InvalidOperationException("Single-hit initial DoT tick coverage does not reconcile.");
        }

        if (s.TickCount.Maximum != s.DotDuration.Maximum)
            throw new InvalidOperationException("Maximum processed tick count does not match maximum registered duration.");

        if (s.DotApplications == s.Samples &&
            s.TickCount.Minimum != s.DotDuration.Minimum)
        {
            throw new InvalidOperationException("Minimum processed tick count does not match minimum registered duration.");
        }
    }

    private static void ValidateNonlethalProfile(ElementalCombatStats s)
    {
        if (s.Deaths != 0)
            throw new InvalidOperationException("Synthetic nonlethal trial unexpectedly killed its target.");

        if (s.LethalTicks != 0)
            throw new InvalidOperationException("Synthetic nonlethal trial produced lethal DoT ticks.");

        if (s.BossPhaseTransitions != 0)
            throw new InvalidOperationException("Synthetic single-hit trial produced a boss phase transition.");

        if (s.DotOverkill != 0 || s.OverkillDotDamage.Sum != 0M)
            throw new InvalidOperationException("Synthetic nonlethal trial produced DoT overkill.");

        if (s.DotHealthRemoved != s.FinalDot.Sum)
            throw new InvalidOperationException("Resolved DoT damage does not match actual HP removal in nonlethal trial.");

        if (s.HpRemoved.Sum < s.TotalElemental.Sum)
            throw new InvalidOperationException("Actual HP removal is below resolved elemental damage in nonlethal trial.");
    }

    private static void ValidateDoTImmunity(ElementalCombatStats s)
    {
        if (s.Dot.Sum != 0M ||
            s.FinalDot.Sum != 0M ||
            s.MitigatedDot.Sum != 0M)
        {
            throw new InvalidOperationException("Matching monster resilience did not prevent DoT.");
        }

        if (s.DotHealthRemoved != 0 || s.DotOverkill != 0)
            throw new InvalidOperationException("DoT-immune target experienced DoT health damage.");

        if (s.DamagingTicks != 0 || s.ZeroTicks != s.Ticks)
            throw new InvalidOperationException("DoT-immune target produced damaging ticks.");

        if (s.Amplified.Sum != 0M)
            throw new InvalidOperationException("DoT-immune target amplified incoming DoT damage.");

        if (Math.Abs(s.Prevented.Sum - s.RawDot.Sum) > ValidationTolerance)
            throw new InvalidOperationException("DoT immunity did not prevent all raw tick damage.");

        if (Math.Abs(s.DotRoundingAdjustment.Sum) > ValidationTolerance)
            throw new InvalidOperationException("Fully prevented DoT produced a rounding adjustment.");

        if (s.Ticks > 0 &&
            (s.FinalDot.Minimum != 0M || s.FinalDot.Maximum != 0M))
        {
            throw new InvalidOperationException("DoT-immune target produced nonzero resolved tick observations.");
        }
    }
}