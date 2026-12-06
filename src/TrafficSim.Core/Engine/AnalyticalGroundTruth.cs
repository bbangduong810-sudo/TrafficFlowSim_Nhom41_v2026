using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Physics;

namespace TrafficSim.Core.Engine;

/// <summary>
/// Closed-form analytical reference solutions and Newton-Raphson solver for scientific verification (A5.1 &amp; A5.2).
/// Zero external math library wrappers — 100% transparent mathematical derivation.
/// </summary>
public static class AnalyticalGroundTruth
{
    /// <summary>
    /// Solves the exact analytical implicit velocity solution for free-road IDM acceleration (delta = 4, v(0) = 0):
    /// dv/dt = a_max * (1 - (v / v0)^4)
    /// Analytical integral: (v0 / (4 * a_max)) * [ ln((1 + u)/(1 - u)) + 2 * arctan(u) ] = t, where u = v(t) / v0.
    /// Inverted via Newton-Raphson with explicit stopping criteria (toleranceEps, maxIterations).
    /// </summary>
    public static double SolveExactIdmFreeRoadSpeed(
        IdmParameters idm,
        double timeSeconds,
        double toleranceEps = 1e-12,
        int maxIterations = 80)
    {
        ArgumentNullException.ThrowIfNull(idm);
        if (Math.Abs(idm.AccelerationExponentDelta - 4.0) > 1e-9)
        {
            throw new InvalidParameterException(nameof(idm), "Closed-form arctanh+arctan integral requires delta == 4.0.");
        }
        NumericGuard.EnsureNonNegative(timeSeconds, nameof(timeSeconds));
        NumericGuard.EnsurePositive(toleranceEps, nameof(toleranceEps));
        NumericGuard.EnsurePositiveInt(maxIterations, nameof(maxIterations));

        if (timeSeconds == 0.0)
        {
            return 0.0;
        }

        double v0 = idm.DesiredSpeedV0;
        double aMax = idm.MaxAccelA;
        double scale = v0 / (4.0 * aMax);

        // Initial asymptotic guess u0 = tanh(aMax * t / v0) in (0, 1)
        double u = Math.Clamp(Math.Tanh((aMax * timeSeconds) / v0), 1e-12, 1.0 - 1e-12);

        for (int iter = 1; iter <= maxIterations; iter++)
        {
            double residualF = scale * (Math.Log((1.0 + u) / (1.0 - u)) + 2.0 * Math.Atan(u)) - timeSeconds;
            double derivativeFp = v0 / (aMax * (1.0 - Math.Pow(u, 4)));

            if (Math.Abs(derivativeFp) <= 1e-15)
            {
                throw new NumericalInstabilityException("Newton-Raphson zero derivative in IDM analytical solver", derivativeFp);
            }

            double deltaU = residualF / derivativeFp;
            u = Math.Clamp(u - deltaU, 0.0, 1.0 - 1e-13);

            if (Math.Abs(deltaU) <= toleranceEps && Math.Abs(residualF) <= toleranceEps)
            {
                return NumericGuard.EnsureFinite(u * v0, nameof(SolveExactIdmFreeRoadSpeed));
            }
        }

        double finalResidual = Math.Abs(scale * (Math.Log((1.0 + u) / (1.0 - u)) + 2.0 * Math.Atan(u)) - timeSeconds);
        throw new NonConvergenceException(maxIterations, finalResidual, nameof(SolveExactIdmFreeRoadSpeed));
    }

    /// <summary>
    /// Computes textbook Webster (1958) uniform delay per vehicle d_u (seconds/veh):
    /// d_u = [0.5 * C * (1 - g/C)^2] / [1 - min(0.99, x) * (g/C)], where x = q / (s * (g/C)).
    /// </summary>
    public static double ComputeWebsterUniformDelaySeconds(
        double cycleLengthSeconds,
        double effectiveGreenSeconds,
        double arrivalFlowVehPerHour,
        double saturationFlowVehPerHour)
    {
        NumericGuard.EnsurePositive(cycleLengthSeconds, nameof(cycleLengthSeconds));
        NumericGuard.EnsureInRange(effectiveGreenSeconds, 1.0, cycleLengthSeconds - 1.0, nameof(effectiveGreenSeconds));
        NumericGuard.EnsureNonNegative(arrivalFlowVehPerHour, nameof(arrivalFlowVehPerHour));
        NumericGuard.EnsurePositive(saturationFlowVehPerHour, nameof(saturationFlowVehPerHour));

        double greenRatio = effectiveGreenSeconds / cycleLengthSeconds;
        double capacityVehPerHour = saturationFlowVehPerHour * greenRatio;
        double degreeOfSaturationX = arrivalFlowVehPerHour / capacityVehPerHour;

        double numerator = 0.5 * cycleLengthSeconds * Math.Pow(1.0 - greenRatio, 2);
        double denominator = 1.0 - Math.Min(0.99, degreeOfSaturationX) * greenRatio;
        return NumericGuard.EnsureFinite(numerator / denominator, nameof(ComputeWebsterUniformDelaySeconds));
    }

    /// <summary>
    /// Computes empirical numerical convergence order p = log2(error(h) / error(h/2)).
    /// </summary>
    public static double ComputeConvergenceOrder(double errorCoarseH, double errorFineHalfH)
    {
        NumericGuard.EnsurePositive(errorCoarseH, nameof(errorCoarseH));
        NumericGuard.EnsurePositive(errorFineHalfH, nameof(errorFineHalfH));
        return Math.Log2(errorCoarseH / errorFineHalfH);
    }
}
