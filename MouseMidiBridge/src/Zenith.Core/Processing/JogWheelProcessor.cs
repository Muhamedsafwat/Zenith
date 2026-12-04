using System.Diagnostics;
using Zenith.Core.Calibration;
using Zenith.Core.Models;

namespace Zenith.Core.Processing;

public readonly record struct JogProcessResult(
    bool Accepted,
    int RawAxisCounts,
    double SmoothedCounts,
    double RotationDegrees,
    double OutputUnits,
    double InstantaneousRpm);

/// <summary>
/// Converts a single device's raw relative movement into a number of virtual
/// rotation units. MIDI encoding is intentionally performed by the caller.
/// The calculation order is:
///   raw counts -> dead zone -> smoothing -> degrees using counts/rev ->
///   response curve -> acceleration -> sensitivity and output gain.
/// </summary>
public sealed class JogWheelProcessor
{
    private readonly JogWheelProfile _profile;
    private readonly object _sync = new();
    private double _smoothedCounts;
    private double _deadZoneCarry;
    private long _lastTimestampTicks;

    public JogWheelProcessor(JogWheelProfile profile)
    {
        _profile = profile;
    }

    public JogProcessResult Process(int deltaX, int deltaY, long timestampTicks)
    {
        var raw = CalibrationEngine.SelectAxisValue(deltaX, deltaY, _profile.Axis);
        if (raw == 0)
        {
            return default;
        }

        lock (_sync)
        {
            // A dead zone suppresses jitter, not slow playing. Sub-threshold
            // reports are carried until they become meaningful movement, so a
            // slow turn still advances the jog instead of being lost forever.
            var deadZone = _profile.DeadZoneCounts;
            if (deadZone > 0)
            {
                if (_deadZoneCarry != 0 && Math.Sign(raw) != Math.Sign(_deadZoneCarry))
                {
                    _deadZoneCarry = 0;
                }

                _deadZoneCarry += raw;
                if (Math.Abs(_deadZoneCarry) < deadZone)
                {
                    return new JogProcessResult(false, raw, 0, 0, 0, 0);
                }

                raw = (int)Math.Truncate(_deadZoneCarry);
                _deadZoneCarry -= raw;
            }

            var smoothing = Math.Clamp(_profile.Smoothing, 0.0, 0.95);
            var smoothed = smoothing <= 0
                ? raw
                : _smoothedCounts * smoothing + raw * (1.0 - smoothing);
            _smoothedCounts = smoothed;

            var elapsedSeconds = 0.0;
            if (_lastTimestampTicks != 0)
            {
                elapsedSeconds = Stopwatch.GetElapsedTime(_lastTimestampTicks, timestampTicks).TotalSeconds;
            }

            _lastTimestampTicks = timestampTicks;

            var cpr = _profile.EffectiveCountsPerRevolution;
            var rotationDegrees = smoothed / cpr * 360.0;

            var rpm = 0.0;
            if (elapsedSeconds > 0.000001)
            {
                rpm = Math.Abs(smoothed) / elapsedSeconds / cpr * 60.0;
            }

            var degreesPerReport = Math.Abs(rotationDegrees);
            var curveFactor = _profile.ResponseCurve switch
            {
                ResponseCurve.Soft => Math.Pow(Math.Max(degreesPerReport, 0.0001), -0.10),
                ResponseCurve.Sharp => Math.Pow(Math.Max(degreesPerReport, 0.0001), 0.10),
                _ => 1.0
            };
            curveFactor = Math.Clamp(curveFactor, 0.25, 4.0);

            var accelerationFactor = 1.0 + _profile.Acceleration * Math.Min(4.0, rpm / 120.0);
            var sign = _profile.InvertDirection ? -1.0 : 1.0;
            var outputUnits = rotationDegrees
                              * sign
                              * _profile.Sensitivity
                              * _profile.OutputGain
                              * curveFactor
                              * accelerationFactor;

            return new JogProcessResult(
                true,
                raw,
                smoothed,
                rotationDegrees,
                outputUnits,
                rpm);
        }
    }
}
