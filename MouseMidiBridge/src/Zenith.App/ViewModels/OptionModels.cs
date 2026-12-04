using Zenith.Core.Common;
using Zenith.Core.Models;

namespace Zenith.App.ViewModels;

public sealed record AxisOption(string Label, MouseAxis Value);
public sealed record ResponseCurveOption(string Label, ResponseCurve Value);
public sealed record MidiModeOption(string Label, MidiOutputMode Value);
public sealed record RelativeEncodingOption(string Label, RelativeEncoding Value);
public sealed record CalibrationAngleOption(string Label, double Degrees, bool IsCustom);

public static class OptionCatalog
{
    public static IReadOnlyList<AxisOption> Axes { get; } = new[]
    {
        new AxisOption("X axis", MouseAxis.X),
        new AxisOption("Y axis", MouseAxis.Y),
        new AxisOption("Combined X/Y", MouseAxis.Combined)
    };

    public static IReadOnlyList<ResponseCurveOption> ResponseCurves { get; } = new[]
    {
        new ResponseCurveOption("Linear (recommended)", ResponseCurve.Linear),
        new ResponseCurveOption("Soft (compress fast movement)", ResponseCurve.Soft),
        new ResponseCurveOption("Sharp (emphasise fast movement)", ResponseCurve.Sharp)
    };

    public static IReadOnlyList<MidiModeOption> MidiModes { get; } = new[]
    {
        new MidiModeOption("Relative CC", MidiOutputMode.CcRelative),
        new MidiModeOption("14-bit Pitch Bend", MidiOutputMode.PitchBend)
    };

    public static IReadOnlyList<RelativeEncodingOption> RelativeEncodings { get; } = new[]
    {
        new RelativeEncodingOption("Binary offset (center 64)", RelativeEncoding.BinaryOffset),
        new RelativeEncodingOption("Two's complement", RelativeEncoding.TwosComplement),
        new RelativeEncodingOption("Signed magnitude", RelativeEncoding.SignedMagnitude),
        new RelativeEncodingOption("Custom", RelativeEncoding.Custom)
    };

    public static IReadOnlyList<CalibrationAngleOption> CalibrationAngles { get; } = new[]
    {
        new CalibrationAngleOption("90°", 90, false),
        new CalibrationAngleOption("180°", 180, false),
        new CalibrationAngleOption("360°", 360, false),
        new CalibrationAngleOption("Custom angle", 0, true)
    };
}

public sealed class DeviceChoice : ObservableObject
{
    private string _displayName;
    private string _shortName;
    private bool _isAvailable;

    public DeviceChoice(string path, string displayName, string shortName, bool isAvailable)
    {
        Path = path;
        _displayName = displayName;
        _shortName = shortName;
        _isAvailable = isAvailable;
    }

    public string Path { get; }

    public string DisplayName
    {
        get => _displayName;
        set => SetProperty(ref _displayName, value);
    }

    public string ShortName
    {
        get => _shortName;
        set => SetProperty(ref _shortName, value);
    }

    public bool IsAvailable
    {
        get => _isAvailable;
        set => SetProperty(ref _isAvailable, value);
    }
}

public sealed class MidiPortChoice : ObservableObject
{
    private string _displayName;
    private bool _isAvailable;

    public MidiPortChoice(string name, string displayName, bool isAvailable)
    {
        Name = name;
        _displayName = displayName;
        _isAvailable = isAvailable;
    }

    public string Name { get; }

    public string DisplayName
    {
        get => _displayName;
        set => SetProperty(ref _displayName, value);
    }

    public bool IsAvailable
    {
        get => _isAvailable;
        set => SetProperty(ref _isAvailable, value);
    }
}
