using TrafficSim.Core.Exceptions;

namespace TrafficSim.Core.Common;

/// <summary>
/// Immutable 2D Euclidean vector (SI unit: meters or m/s) with operator overloading.
/// </summary>
public readonly struct Vector2D : IEquatable<Vector2D>
{
    private const double ZeroDivisorEps = 1e-12;

    public double X { get; }
    public double Y { get; }

    public static Vector2D Zero => new(0.0, 0.0);

    public Vector2D(double x, double y)
    {
        X = NumericGuard.EnsureFinite(x, nameof(x));
        Y = NumericGuard.EnsureFinite(y, nameof(y));
    }

    public double NormSquared() => X * X + Y * Y;

    public double Norm() => Math.Sqrt(NormSquared());

    public double Dot(Vector2D other) => X * other.X + Y * other.Y;

    public double DistanceTo(Vector2D other) => (this - other).Norm();

    public Vector2D Normalized()
    {
        double norm = Norm();
        if (norm <= ZeroDivisorEps)
        {
            throw new InvalidParameterException(nameof(Vector2D), "Cannot normalize a near-zero vector.");
        }
        return new Vector2D(X / norm, Y / norm);
    }

    public Vector2D Lerp(Vector2D target, double alpha)
    {
        double clamped = NumericGuard.EnsureInRange(alpha, 0.0, 1.0, nameof(alpha));
        return this + (target - this) * clamped;
    }

    public bool NearEquals(Vector2D other, double tolerance = 1e-6)
    {
        NumericGuard.EnsurePositive(tolerance, nameof(tolerance));
        return Math.Abs(X - other.X) <= tolerance && Math.Abs(Y - other.Y) <= tolerance;
    }

    public static Vector2D operator +(Vector2D a, Vector2D b) => new(a.X + b.X, a.Y + b.Y);

    public static Vector2D operator -(Vector2D a, Vector2D b) => new(a.X - b.X, a.Y - b.Y);

    public static Vector2D operator -(Vector2D v) => new(-v.X, -v.Y);

    public static Vector2D operator *(Vector2D v, double scalar)
    {
        NumericGuard.EnsureFinite(scalar, nameof(scalar));
        return new Vector2D(v.X * scalar, v.Y * scalar);
    }

    public static Vector2D operator *(double scalar, Vector2D v) => v * scalar;

    public static Vector2D operator /(Vector2D v, double divisor)
    {
        NumericGuard.EnsureFinite(divisor, nameof(divisor));
        if (Math.Abs(divisor) <= ZeroDivisorEps)
        {
            throw new InvalidParameterException(nameof(divisor), "Vector division by zero or near-zero scalar is prohibited.");
        }
        return new Vector2D(v.X / divisor, v.Y / divisor);
    }

    public static bool operator ==(Vector2D left, Vector2D right) => left.Equals(right);

    public static bool operator !=(Vector2D left, Vector2D right) => !left.Equals(right);

    public bool Equals(Vector2D other) => X.Equals(other.X) && Y.Equals(other.Y);

    public override bool Equals(object? obj) => obj is Vector2D other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(X, Y);

    public override string ToString() => $"({X:F2}, {Y:F2})";
}
