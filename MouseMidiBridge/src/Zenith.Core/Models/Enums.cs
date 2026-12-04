namespace Zenith.Core.Models;

public enum MouseAxis
{
    X,
    Y,
    Combined
}

public enum ResponseCurve
{
    Linear,
    Soft,
    Sharp
}

public enum MidiOutputMode
{
    CcRelative,
    PitchBend
}

/// <summary>
/// Different DJ applications use different 7-bit relative CC encodings.
/// </summary>
public enum RelativeEncoding
{
    BinaryOffset,
    TwosComplement,
    SignedMagnitude,
    Custom
}

public enum CalibrationAngle
{
    Degrees90 = 90,
    Degrees180 = 180,
    Degrees360 = 360,
    Custom = 0
}
