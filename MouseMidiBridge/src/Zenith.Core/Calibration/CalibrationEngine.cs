using System.Diagnostics;
using Zenith.Core.Models;

namespace Zenith.Core.Calibration;

public sealed record CalibrationSnapshot(
    bool IsActive,
    string DevicePath,
    MouseAxis Axis,
    double AngleDegrees,
    double TotalAbsoluteCounts,
    double SignedCounts,
    long EventCount,
    double EstimatedCountsPerRevolution,
    double ReferenceCountsPerRevolution,
    double ProgressFraction,
    double DurationSeconds,
    int LastAxisValue)
{
    public double EstimatedDegrees => AngleDegrees;
}

public sealed record CalibrationResult(
    bool IsValid,
    double CountsPerRevolution,
    double TotalAbsoluteCounts,
    double SignedCounts,
    double AngleDegrees,
    long EventCount,
    double DurationSeconds,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Errors)
{
    public static CalibrationResult Invalid(params string[] errors)
    {
        return new CalibrationResult(false, 0, 0, 0, 0, 0, 0, Array.Empty<string>(), errors);
    }
}

/// <summary>
/// Accumulates actual Raw Input counts during a manual wheel rotation.
/// Calibration never uses cursor pixels or Windows pointer ballistics.
/// </summary>
public sealed class CalibrationEngine
{
    private readonly object _sync = new();
    private readonly string _devicePath;
    private readonly MouseAxis _axis;
    private readonly double _angleDegrees;
    private readonly double _referenceCpr;
    private bool _active;
    private double _totalAbsolute;
    private double _signed;
    private long _eventCount;
    private int _lastAxisValue;
    private long _startedTimestamp;
    private long _lastTimestamp;

    public CalibrationEngine(string devicePath, MouseAxis axis, double angleDegrees, double referenceCpr)
    {
        _devicePath = devicePath ?? "";
        _axis = axis;
        _angleDegrees = angleDegrees;
        _referenceCpr = referenceCpr <= 0 ? 1 : referenceCpr;
    }

    public string DevicePath => _devicePath;
    public MouseAxis Axis => _axis;
    public double AngleDegrees => _angleDegrees;

    public void Start()
    {
        lock (_sync)
        {
            _active = true;
            _totalAbsolute = 0;
            _signed = 0;
            _eventCount = 0;
            _lastAxisValue = 0;
            _startedTimestamp = Stopwatch.GetTimestamp();
            _lastTimestamp = _startedTimestamp;
        }
    }

    public void Stop()
    {
        lock (_sync)
        {
            _active = false;
        }
    }

    public void Reset()
    {
        lock (_sync)
        {
            _totalAbsolute = 0;
            _signed = 0;
            _eventCount = 0;
            _lastAxisValue = 0;
            _startedTimestamp = Stopwatch.GetTimestamp();
            _lastTimestamp = _startedTimestamp;
        }
    }

    public void AddDelta(int deltaX, int deltaY)
    {
        if (deltaX == 0 && deltaY == 0)
        {
            return;
        }

        var value = SelectAxisValue(deltaX, deltaY, _axis);
        if (value == 0)
        {
            return;
        }

        lock (_sync)
        {
            if (!_active)
            {
                return;
            }

            _totalAbsolute += Math.Abs(value);
            _signed += value;
            _eventCount++;
            _lastAxisValue = value;
            _lastTimestamp = Stopwatch.GetTimestamp();
        }
    }

    public CalibrationSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            var elapsed = _eventCount == 0
                ? 0
                : Stopwatch.GetElapsedTime(_startedTimestamp, _lastTimestamp).TotalSeconds;
            var cpr = _angleDegrees > 0
                ? _totalAbsolute * 360.0 / _angleDegrees
                : 0;
            var target = Math.Max(1.0, _referenceCpr * _angleDegrees / 360.0);
            var progress = Math.Clamp(_totalAbsolute / target, 0.0, 1.0);

            return new CalibrationSnapshot(
                _active,
                _devicePath,
                _axis,
                _angleDegrees,
                _totalAbsolute,
                _signed,
                _eventCount,
                cpr,
                _referenceCpr,
                progress,
                elapsed,
                _lastAxisValue);
        }
    }

    public CalibrationResult Finish()
    {
        lock (_sync)
        {
            _active = false;

            var warnings = new List<string>();
            var errors = new List<string>();
            var elapsed = _eventCount == 0
                ? 0
                : Stopwatch.GetElapsedTime(_startedTimestamp, _lastTimestamp).TotalSeconds;

            if (_angleDegrees <= 0 || _angleDegrees > 3600)
            {
                errors.Add("Calibration angle must be greater than 0 and no more than 3600 degrees.");
            }

            if (_eventCount == 0 || _totalAbsolute < 1)
            {
                errors.Add("No movement was measured. Select the correct mouse and axis, then rotate the wheel during calibration.");
            }

            var cpr = _angleDegrees > 0 ? _totalAbsolute * 360.0 / _angleDegrees : 0;

            if (cpr is > 0 and < 100)
            {
                warnings.Add($"Measured {cpr:F0} counts/revolution is very low. Check that the selected axis is the one that moves when the wheel turns.");
            }

            if (cpr > 5_000_000)
            {
                warnings.Add("Measured counts/revolution is extremely high. Check the selected axis and try a shorter calibration angle.");
            }

            if (_totalAbsolute > 40)
            {
                var directionRatio = _totalAbsolute <= 0 ? 0 : Math.Abs(_signed) / _totalAbsolute;
                if (directionRatio < 0.55)
                {
                    warnings.Add("The wheel changed direction significantly during calibration. For best results, rotate steadily in one direction.");
                }
            }

            if (_eventCount < 5)
            {
                warnings.Add("Very few movement reports were captured. Repeat the calibration if the wheel was moved slowly.");
            }

            var valid = errors.Count == 0 && cpr > 0;
            return new CalibrationResult(
                valid,
                cpr,
                _totalAbsolute,
                _signed,
                _angleDegrees,
                _eventCount,
                elapsed,
                warnings,
                errors);
        }
    }

    public static int SelectAxisValue(int deltaX, int deltaY, MouseAxis axis)
    {
        return axis switch
        {
            MouseAxis.X => deltaX,
            MouseAxis.Y => deltaY,
            _ => CombineAxes(deltaX, deltaY)
        };
    }

    public static int CombineAxes(int deltaX, int deltaY)
    {
        if (deltaX == 0 && deltaY == 0)
        {
            return 0;
        }

        var magnitude = Math.Sqrt((double)deltaX * deltaX + (double)deltaY * deltaY);
        var signSource = Math.Abs(deltaX) >= Math.Abs(deltaY) ? deltaX : deltaY;
        var rounded = (int)Math.Round(magnitude, MidpointRounding.AwayFromZero);
        if (rounded == 0)
        {
            rounded = 1;
        }

        return signSource < 0 ? -rounded : rounded;
    }
}
