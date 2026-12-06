using TrafficSim.Core.Common;
using TrafficSim.Core.Exceptions;

namespace TrafficSim.Core.Physics;

/// <summary>
/// Numerical ODE integrator for 1D longitudinal vehicle motion dx/dt = v, dv/dt = a(x, v).
/// Supports O(dt) Explicit Euler and O(dt^2) Heun (RK2) predictor-corrector schemes.
/// </summary>
public sealed class IdmKinematicsIntegrator
{
    public IntegrationScheme Scheme { get; }

    public IdmKinematicsIntegrator(IntegrationScheme scheme = IntegrationScheme.HeunRk2)
    {
        Scheme = scheme;
    }

    /// <summary>
    /// Advances a vehicle's longitudinal state by step dt (s) given leader position/speed or virtual obstacle.
    /// Guarantees physical non-negativity of speed (v &gt;= 0) and finite outputs.
    /// </summary>
    public KinematicState Step(
        KinematicState current,
        IdmParameters parameters,
        double dt,
        double? leaderRearPositionS,
        double leaderSpeedV)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(parameters);
        NumericGuard.EnsureInRange(dt, 1e-5, 5.0, nameof(dt));
        NumericGuard.EnsureNonNegative(leaderSpeedV, nameof(leaderSpeedV));

        double EvaluateAcceleration(double posS, double speedV, double leadPosOffset)
        {
            if (!leaderRearPositionS.HasValue)
            {
                return parameters.ComputeFreeRoadAcceleration(speedV);
            }

            double netGap = (leaderRearPositionS.Value + leadPosOffset) - posS;
            double deltaV = speedV - leaderSpeedV;
            return parameters.ComputeAcceleration(speedV, netGap, deltaV);
        }

        double x0 = current.PositionS;
        double v0 = current.SpeedV;
        double a1 = EvaluateAcceleration(x0, v0, 0.0);

        if (Scheme == IntegrationScheme.ExplicitEuler)
        {
            double vNext = Math.Max(0.0, v0 + a1 * dt);
            double xNext = vNext <= 0.0 && v0 <= 0.0 ? x0 : x0 + v0 * dt;
            return new KinematicState(xNext, vNext, a1);
        }

        // Heun's RK2 Predictor-Corrector: O(dt^2) global accuracy
        double vPred = Math.Max(0.0, v0 + a1 * dt);
        double xPred = x0 + v0 * dt;
        double a2 = EvaluateAcceleration(xPred, vPred, leaderSpeedV * dt);

        double aAvg = 0.5 * (a1 + a2);
        double vRk2 = Math.Max(0.0, v0 + aAvg * dt);
        double dx = 0.5 * (v0 + vRk2) * dt;
        double xRk2 = x0 + Math.Max(0.0, dx);

        return new KinematicState(xRk2, vRk2, aAvg);
    }
}
