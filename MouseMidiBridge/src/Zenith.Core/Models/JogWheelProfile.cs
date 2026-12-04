using Zenith.Core.Common;

namespace Zenith.Core.Models;

/// <summary>
/// Complete persisted configuration for one logical jog wheel.
/// The physical calibration value (CountsPerRevolution) is deliberately separate
/// from MIDI sensitivity and response shaping.
/// </summary>
public sealed class JogWheelProfile : ObservableObject
{
    private string _id = Guid.NewGuid().ToString("N");
    private string _name = "Jog Wheel";
    private string _deckName = "Left Deck";
    private bool _enabled = true;
    private string _devicePath = "";
    private string _deviceNameSnapshot = "";
    private MouseAxis _axis = MouseAxis.X;
    private bool _invertDirection;
    private double _countsPerRevolution = 3600.0;
    private bool _isCalibrated;
    private DateTimeOffset? _lastCalibratedUtc;
    private double _lastCalibrationAngle = 360.0;
    private double _sensitivity = 1.0;
    private double _outputGain = 1.0;
    private int _deadZoneCounts;
    private double _smoothing;
    private double _acceleration;
    private ResponseCurve _responseCurve = ResponseCurve.Linear;
    private int _maxOutputRateHz;
    private MidiSettings _midi = new();

    public int SchemaVersion { get; set; } = 1;

    public string Id
    {
        get => _id;
        set => SetProperty(ref _id, value ?? "");
    }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value ?? "Jog Wheel");
    }

    public string DeckName
    {
        get => _deckName;
        set => SetProperty(ref _deckName, value ?? "");
    }

    public bool Enabled
    {
        get => _enabled;
        set => SetProperty(ref _enabled, value);
    }

    /// <summary>Raw Input device interface path. Stable across restarts on the same USB port.</summary>
    public string DevicePath
    {
        get => _devicePath;
        set => SetProperty(ref _devicePath, value ?? "");
    }

    /// <summary>Human-readable device name captured when the profile was assigned.</summary>
    public string DeviceNameSnapshot
    {
        get => _deviceNameSnapshot;
        set => SetProperty(ref _deviceNameSnapshot, value ?? "");
    }

    public MouseAxis Axis
    {
        get => _axis;
        set => SetProperty(ref _axis, value);
    }

    public bool InvertDirection
    {
        get => _invertDirection;
        set => SetProperty(ref _invertDirection, value);
    }

    /// <summary>Raw mouse counts for one physical 360-degree wheel revolution.</summary>
    public double CountsPerRevolution
    {
        get => _countsPerRevolution;
        set => SetProperty(ref _countsPerRevolution, Math.Clamp(value, 1.0, 10_000_000.0));
    }

    public bool IsCalibrated
    {
        get => _isCalibrated;
        set => SetProperty(ref _isCalibrated, value);
    }

    public DateTimeOffset? LastCalibratedUtc
    {
        get => _lastCalibratedUtc;
        set => SetProperty(ref _lastCalibratedUtc, value);
    }

    public double LastCalibrationAngle
    {
        get => _lastCalibrationAngle;
        set => SetProperty(ref _lastCalibrationAngle, value);
    }

    /// <summary>Multiplier applied after physical rotation is calculated.</summary>
    public double Sensitivity
    {
        get => _sensitivity;
        set => SetProperty(ref _sensitivity, Math.Clamp(value, 0.01, 100.0));
    }

    /// <summary>Additional output scaling, useful for matching two decks.</summary>
    public double OutputGain
    {
        get => _outputGain;
        set => SetProperty(ref _outputGain, Math.Clamp(value, 0.01, 100.0));
    }

    /// <summary>Raw movement smaller than this (absolute counts per report) is ignored.</summary>
    public int DeadZoneCounts
    {
        get => _deadZoneCounts;
        set => SetProperty(ref _deadZoneCounts, Math.Clamp(value, 0, 1000));
    }

    /// <summary>0 = off. Values approach 0.95 for heavy smoothing; default is off for low latency.</summary>
    public double Smoothing
    {
        get => _smoothing;
        set => SetProperty(ref _smoothing, Math.Clamp(value, 0.0, 0.95));
    }

    /// <summary>0 = off. Adds gain as rotation speed increases.</summary>
    public double Acceleration
    {
        get => _acceleration;
        set => SetProperty(ref _acceleration, Math.Clamp(value, 0.0, 5.0));
    }

    public ResponseCurve ResponseCurve
    {
        get => _responseCurve;
        set => SetProperty(ref _responseCurve, value);
    }

    /// <summary>Optional MIDI output rate cap. 0 = unlimited. Movement is carried over, never discarded.</summary>
    public int MaxOutputRateHz
    {
        get => _maxOutputRateHz;
        set => SetProperty(ref _maxOutputRateHz, Math.Clamp(value, 0, 2000));
    }

    public MidiSettings Midi
    {
        get => _midi;
        set
        {
            if (SetProperty(ref _midi, value ?? new MidiSettings()))
            {
                OnPropertyChanged(nameof(Midi));
            }
        }
    }

    public bool HasDevice => !string.IsNullOrWhiteSpace(DevicePath);

    public double EffectiveCountsPerRevolution => CountsPerRevolution <= 0 ? 1.0 : CountsPerRevolution;

    public JogWheelProfile Clone()
    {
        return new JogWheelProfile
        {
            SchemaVersion = SchemaVersion,
            Id = Id,
            Name = Name,
            DeckName = DeckName,
            Enabled = Enabled,
            DevicePath = DevicePath,
            DeviceNameSnapshot = DeviceNameSnapshot,
            Axis = Axis,
            InvertDirection = InvertDirection,
            CountsPerRevolution = CountsPerRevolution,
            IsCalibrated = IsCalibrated,
            LastCalibratedUtc = LastCalibratedUtc,
            LastCalibrationAngle = LastCalibrationAngle,
            Sensitivity = Sensitivity,
            OutputGain = OutputGain,
            DeadZoneCounts = DeadZoneCounts,
            Smoothing = Smoothing,
            Acceleration = Acceleration,
            ResponseCurve = ResponseCurve,
            MaxOutputRateHz = MaxOutputRateHz,
            Midi = Midi.Clone()
        };
    }

    public void CopyFrom(JogWheelProfile source)
    {
        SchemaVersion = source.SchemaVersion;
        Id = source.Id;
        Name = source.Name;
        DeckName = source.DeckName;
        Enabled = source.Enabled;
        DevicePath = source.DevicePath;
        DeviceNameSnapshot = source.DeviceNameSnapshot;
        Axis = source.Axis;
        InvertDirection = source.InvertDirection;
        CountsPerRevolution = source.CountsPerRevolution;
        IsCalibrated = source.IsCalibrated;
        LastCalibratedUtc = source.LastCalibratedUtc;
        LastCalibrationAngle = source.LastCalibrationAngle;
        Sensitivity = source.Sensitivity;
        OutputGain = source.OutputGain;
        DeadZoneCounts = source.DeadZoneCounts;
        Smoothing = source.Smoothing;
        Acceleration = source.Acceleration;
        ResponseCurve = source.ResponseCurve;
        MaxOutputRateHz = source.MaxOutputRateHz;
        Midi.CopyFrom(source.Midi);
        OnPropertyChanged(nameof(Midi));
    }
}
