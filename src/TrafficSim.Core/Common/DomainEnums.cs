namespace TrafficSim.Core.Common;

/// <summary>
/// Cardinal approach directions entering the 4-way urban intersection.
/// </summary>
public enum ApproachDirection
{
    North = 0,
    South = 1,
    East = 2,
    West = 3
}

/// <summary>
/// Orthogonal traffic signal movement axes controlled at the intersection.
/// </summary>
public enum SignalAxis
{
    NorthSouth = 0,
    EastWest = 1,
    AllRedClearance = 2
}

/// <summary>
/// Standard 3-aspect traffic signal indication.
/// </summary>
public enum LightColor
{
    Red = 0,
    Yellow = 1,
    Green = 2
}

/// <summary>
/// Urban heterogeneous vehicle classes modeled in Vietnamese city traffic.
/// </summary>
public enum VehicleKind
{
    Car = 0,
    Bus = 1,
    Motorbike = 2
}

/// <summary>
/// Time-stepping numerical ODE integration scheme for longitudinal vehicle dynamics.
/// </summary>
public enum IntegrationScheme
{
    ExplicitEuler = 0,
    HeunRk2 = 1
}
