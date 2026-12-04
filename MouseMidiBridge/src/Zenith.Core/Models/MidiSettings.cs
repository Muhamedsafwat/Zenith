using Zenith.Core.Common;

namespace Zenith.Core.Models;

/// <summary>
/// MIDI routing and encoding settings for one jog wheel.
/// These settings are independent of the physical calibration (counts per revolution).
/// </summary>
public sealed class MidiSettings : ObservableObject
{
    private string _outputDeviceName = "";
    private int _channel = 1;
    private MidiOutputMode _mode = MidiOutputMode.CcRelative;
    private int _ccNumber = 1;
    private RelativeEncoding _relativeEncoding = RelativeEncoding.BinaryOffset;
    private int _customPositiveBase = 64;
    private int _customNegativeBase = 64;
    private int _customMaxStep = 63;
    private double _pitchBendUnitsPerStep = 16.0;
    private bool _pitchBendSpringReturn = true;
    private double _pitchBendReturnUnitsPerSecond = 6000.0;

    public string OutputDeviceName
    {
        get => _outputDeviceName;
        set => SetProperty(ref _outputDeviceName, value ?? "");
    }

    /// <summary>MIDI channel in the user-facing range 1-16.</summary>
    public int Channel
    {
        get => _channel;
        set => SetProperty(ref _channel, Math.Clamp(value, 1, 16));
    }

    public MidiOutputMode Mode
    {
        get => _mode;
        set => SetProperty(ref _mode, value);
    }

    public int CcNumber
    {
        get => _ccNumber;
        set => SetProperty(ref _ccNumber, Math.Clamp(value, 0, 127));
    }

    public RelativeEncoding RelativeEncoding
    {
        get => _relativeEncoding;
        set => SetProperty(ref _relativeEncoding, value);
    }

    /// <summary>Value added to a positive custom relative delta (0-127).</summary>
    public int CustomPositiveBase
    {
        get => _customPositiveBase;
        set => SetProperty(ref _customPositiveBase, Math.Clamp(value, 0, 127));
    }

    /// <summary>Value added to a negative custom relative delta (0-127).</summary>
    public int CustomNegativeBase
    {
        get => _customNegativeBase;
        set => SetProperty(ref _customNegativeBase, Math.Clamp(value, 0, 127));
    }

    /// <summary>Largest absolute step emitted in one custom relative CC message (1-63).</summary>
    public int CustomMaxStep
    {
        get => _customMaxStep;
        set => SetProperty(ref _customMaxStep, Math.Clamp(value, 1, 63));
    }

    /// <summary>14-bit pitch-bend units generated per jog output unit.</summary>
    public double PitchBendUnitsPerStep
    {
        get => _pitchBendUnitsPerStep;
        set => SetProperty(ref _pitchBendUnitsPerStep, Math.Clamp(value, 0.1, 1024.0));
    }

    public bool PitchBendSpringReturn
    {
        get => _pitchBendSpringReturn;
        set => SetProperty(ref _pitchBendSpringReturn, value);
    }

    /// <summary>How quickly the virtual pitch-bend position returns to center, in 14-bit units per second.</summary>
    public double PitchBendReturnUnitsPerSecond
    {
        get => _pitchBendReturnUnitsPerSecond;
        set => SetProperty(ref _pitchBendReturnUnitsPerSecond, Math.Clamp(value, 1.0, 16383.0));
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(OutputDeviceName);

    public int EffectiveMaxStep => RelativeEncoding == RelativeEncoding.Custom ? CustomMaxStep : 63;

    public MidiSettings Clone()
    {
        return new MidiSettings
        {
            OutputDeviceName = OutputDeviceName,
            Channel = Channel,
            Mode = Mode,
            CcNumber = CcNumber,
            RelativeEncoding = RelativeEncoding,
            CustomPositiveBase = CustomPositiveBase,
            CustomNegativeBase = CustomNegativeBase,
            CustomMaxStep = CustomMaxStep,
            PitchBendUnitsPerStep = PitchBendUnitsPerStep,
            PitchBendSpringReturn = PitchBendSpringReturn,
            PitchBendReturnUnitsPerSecond = PitchBendReturnUnitsPerSecond
        };
    }

    public void CopyFrom(MidiSettings source)
    {
        OutputDeviceName = source.OutputDeviceName;
        Channel = source.Channel;
        Mode = source.Mode;
        CcNumber = source.CcNumber;
        RelativeEncoding = source.RelativeEncoding;
        CustomPositiveBase = source.CustomPositiveBase;
        CustomNegativeBase = source.CustomNegativeBase;
        CustomMaxStep = source.CustomMaxStep;
        PitchBendUnitsPerStep = source.PitchBendUnitsPerStep;
        PitchBendSpringReturn = source.PitchBendSpringReturn;
        PitchBendReturnUnitsPerSecond = source.PitchBendReturnUnitsPerSecond;
    }
}
