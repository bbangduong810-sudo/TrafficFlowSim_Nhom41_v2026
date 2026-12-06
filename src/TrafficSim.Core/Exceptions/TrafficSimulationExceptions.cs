namespace TrafficSim.Core.Exceptions;

/// <summary>
/// Base domain exception for all scientific and discrete-event anomalies in the traffic simulation.
/// </summary>
public abstract class TrafficSimulationException : Exception
{
    public string ErrorCode { get; }

    protected TrafficSimulationException(string errorCode, string message)
        : base(message)
    {
        ErrorCode = errorCode;
    }

    protected TrafficSimulationException(string errorCode, string message, Exception innerException)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }
}

/// <summary>
/// Thrown when physical, numerical, or stochastic parameters violate domain bounds (e.g., dt &lt;= 0, v0 &lt;= 0).
/// </summary>
public sealed class InvalidParameterException : TrafficSimulationException
{
    public string ParameterName { get; }

    public InvalidParameterException(string parameterName, string message)
        : base("ERR_INVALID_PARAM", $"[{parameterName}] {message}")
    {
        ParameterName = parameterName;
    }
}

/// <summary>
/// Thrown when NaN, Infinity, or division-by-zero instability is detected during numerical integration.
/// </summary>
public sealed class NumericalInstabilityException : TrafficSimulationException
{
    public double OffendingValue { get; }

    public NumericalInstabilityException(string context, double offendingValue)
        : base("ERR_NUMERICAL_INSTABILITY", $"Numerical instability ({offendingValue}) detected in {context}.")
    {
        OffendingValue = offendingValue;
    }
}

/// <summary>
/// Thrown when conflicting signal axes (North-South and East-West) are simultaneously assigned Green/Yellow right-of-way.
/// </summary>
public sealed class PhaseConflictException : TrafficSimulationException
{
    public PhaseConflictException(string message)
        : base("ERR_PHASE_CONFLICT", message)
    {
    }
}

/// <summary>
/// Thrown when an iterative fixed-point or equilibrium calculation fails to converge within maxIterations.
/// </summary>
public sealed class NonConvergenceException : TrafficSimulationException
{
    public int MaxIterations { get; }
    public double ResidualError { get; }

    public NonConvergenceException(int maxIterations, double residualError, string context)
        : base("ERR_NON_CONVERGENCE", $"{context} failed to converge within {maxIterations} iterations (residual = {residualError:E4}).")
    {
        MaxIterations = maxIterations;
        ResidualError = residualError;
    }
}

/// <summary>
/// Thrown when external JSON configuration or scenario preset files are malformed or missing required fields.
/// </summary>
public sealed class ConfigurationException : TrafficSimulationException
{
    public ConfigurationException(string message)
        : base("ERR_CONFIGURATION", message)
    {
    }

    public ConfigurationException(string message, Exception innerException)
        : base("ERR_CONFIGURATION", message, innerException)
    {
    }
}

/// <summary>
/// Centralized mathematical guard enforcing finite numbers and domain invariants (DRY).
/// </summary>
public static class NumericGuard
{
    public static double EnsureFinite(double value, string context)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new NumericalInstabilityException(context, value);
        }
        return value;
    }

    public static double EnsurePositive(double value, string paramName)
    {
        EnsureFinite(value, paramName);
        if (value <= 0.0)
        {
            throw new InvalidParameterException(paramName, $"Value must be strictly positive (> 0), but got {value}.");
        }
        return value;
    }

    public static double EnsureNonNegative(double value, string paramName)
    {
        EnsureFinite(value, paramName);
        if (value < 0.0)
        {
            throw new InvalidParameterException(paramName, $"Value must be non-negative (>= 0), but got {value}.");
        }
        return value;
    }

    public static double EnsureInRange(double value, double minInclusive, double maxInclusive, string paramName)
    {
        EnsureFinite(value, paramName);
        if (value < minInclusive || value > maxInclusive)
        {
            throw new InvalidParameterException(
                paramName,
                $"Value {value} is outside valid range [{minInclusive}, {maxInclusive}].");
        }
        return value;
    }

    public static int EnsurePositiveInt(int value, string paramName)
    {
        if (value <= 0)
        {
            throw new InvalidParameterException(paramName, $"Integer parameter must be > 0, but got {value}.");
        }
        return value;
    }
}
