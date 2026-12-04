using System.ComponentModel;
using Zenith.Core.Common;
using Zenith.Core.Diagnostics;
using Zenith.Core.Models;
using Zenith.Core.Processing;

namespace Zenith.App.ViewModels;

public sealed class JogWheelViewModel : ObservableObject
{
    private readonly MainViewModel _owner;
    private readonly JogRuntime _runtime;
    private readonly bool _isLeft;
    private bool _isDeviceOnline;
    private string _deviceDisplayName = "";
    private string _deviceStatusText = "NOT ASSIGNED";
    private string _midiConnectionText = "No MIDI port selected";
    private string _lastMidiText = "No MIDI messages yet";
    private double _wheelAngle;
    private double _rpm;
    private double _rotationDegrees;
    private double _latencyMs;
    private double _messageRate;
    private double _deviceReportRate;
    private long _totalRawCounts;
    private long _inputReports;
    private long _midiMessages;
    private long _lastInputReportCount;
    private int _lastX;
    private int _lastY;
    private long _totalX;
    private long _totalY;
    private long _deviceReportCount;
    private bool _isAdvancedOpen;

    public JogWheelViewModel(MainViewModel owner, JogWheelProfile profile, bool isLeft)
    {
        _owner = owner;
        _isLeft = isLeft;
        _runtime = new JogRuntime(profile);
        Profile.PropertyChanged += OnProfilePropertyChanged;
        Profile.Midi.PropertyChanged += OnMidiPropertyChanged;
        TestPlusCommand = new RelayCommand(() => _owner.TestMidi(this, 1));
        TestMinusCommand = new RelayCommand(() => _owner.TestMidi(this, -1));
        ClearDeviceCommand = new RelayCommand(() => _owner.ClearDeviceFor(this));
        ResetResponseCommand = new RelayCommand(ResetResponse);
    }

    public RelayCommand TestPlusCommand { get; }
    public RelayCommand TestMinusCommand { get; }
    public RelayCommand ClearDeviceCommand { get; }
    public RelayCommand ResetResponseCommand { get; }
    public MainViewModel Owner => _owner;

    public JogWheelProfile Profile => _runtime.Profile;
    public JogRuntime Runtime => _runtime;
    public bool IsLeft => _isLeft;
    public bool IsRight => !_isLeft;
    public string DeckLetter => _isLeft ? "A" : "B";
    public string DeckSlotText => _isLeft ? "LEFT DECK" : "RIGHT DECK";
    public string Name => Profile.Name;
    public string DeckName => Profile.DeckName;
    public string NameOrFallback => string.IsNullOrWhiteSpace(Profile.Name) ? (_isLeft ? "Left Jog" : "Right Jog") : Profile.Name;

    public string SelectedDevicePath
    {
        get => Profile.DevicePath;
        set
        {
            if (value is null)
            {
                return;
            }

            if (string.Equals(Profile.DevicePath, value, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            Profile.DevicePath = value;
            Profile.DeviceNameSnapshot = _owner.GetDeviceDisplayNameForPath(value) ?? "";
            OnPropertyChanged();
            OnPropertyChanged(nameof(DevicePathText));
            OnPropertyChanged(nameof(HasDevice));
            _owner.OnJogAssignmentChanged();
        }
    }

    public string DevicePathText => string.IsNullOrWhiteSpace(Profile.DevicePath) ? "No mouse assigned" : Profile.DevicePath;

    public string DeviceDisplayName
    {
        get => _deviceDisplayName;
        private set => SetProperty(ref _deviceDisplayName, value);
    }

    public string DeviceStatusText
    {
        get => _deviceStatusText;
        private set => SetProperty(ref _deviceStatusText, value);
    }

    public bool IsDeviceOnline
    {
        get => _isDeviceOnline;
        private set
        {
            if (SetProperty(ref _isDeviceOnline, value))
            {
                OnPropertyChanged(nameof(IsLive));
                OnPropertyChanged(nameof(OutputStateText));
            }
        }
    }

    public bool HasDevice => Profile.HasDevice;
    public bool IsEnabled => Profile.Enabled;

    /// <summary>Expands the per-deck response controls. UI-only, not persisted.</summary>
    public bool IsAdvancedOpen
    {
        get => _isAdvancedOpen;
        set => SetProperty(ref _isAdvancedOpen, value);
    }

    public string MidiConnectionText
    {
        get => _midiConnectionText;
        private set => SetProperty(ref _midiConnectionText, value);
    }

    public string LastMidiText
    {
        get => _lastMidiText;
        private set => SetProperty(ref _lastMidiText, value);
    }

    public double WheelAngle
    {
        get => _wheelAngle;
        private set => SetProperty(ref _wheelAngle, value);
    }

    public double Rpm
    {
        get => _rpm;
        private set => SetProperty(ref _rpm, value);
    }

    public string RpmText => $"{Rpm:F1} RPM";

    public double RotationDegrees
    {
        get => _rotationDegrees;
        private set => SetProperty(ref _rotationDegrees, value);
    }

    public string RotationText => $"{RotationDegrees:F1}°";

    public double LatencyMs
    {
        get => _latencyMs;
        private set => SetProperty(ref _latencyMs, value);
    }

    public string LatencyText => LatencyMs <= 0 ? "—" : $"{LatencyMs:F2} ms";

    public double MessageRate
    {
        get => _messageRate;
        private set => SetProperty(ref _messageRate, value);
    }

    public string MessageRateText => $"{MessageRate:F0}/s";

    public double DeviceReportRate
    {
        get => _deviceReportRate;
        private set => SetProperty(ref _deviceReportRate, value);
    }

    public string DeviceReportRateText => $"{DeviceReportRate:F0}/s";

    public long TotalRawCounts
    {
        get => _totalRawCounts;
        private set
        {
            if (SetProperty(ref _totalRawCounts, value))
            {
                OnPropertyChanged(nameof(TotalRawCountsText));
            }
        }
    }

    public string TotalRawCountsText => TotalRawCounts.ToString("N0");

    public long InputReports
    {
        get => _inputReports;
        private set
        {
            if (SetProperty(ref _inputReports, value))
            {
                OnPropertyChanged(nameof(InputReportsText));
            }
        }
    }

    public string InputReportsText => InputReports.ToString("N0");

    public long MidiMessages
    {
        get => _midiMessages;
        private set
        {
            if (SetProperty(ref _midiMessages, value))
            {
                OnPropertyChanged(nameof(MidiMessagesText));
            }
        }
    }

    public string MidiMessagesText => MidiMessages.ToString("N0");

    public int LastX
    {
        get => _lastX;
        private set
        {
            if (SetProperty(ref _lastX, value))
            {
                OnPropertyChanged(nameof(LastXText));
            }
        }
    }

    public string LastXText => FormatSigned(LastX);

    public int LastY
    {
        get => _lastY;
        private set
        {
            if (SetProperty(ref _lastY, value))
            {
                OnPropertyChanged(nameof(LastYText));
            }
        }
    }

    public string LastYText => FormatSigned(LastY);

    public long TotalX
    {
        get => _totalX;
        private set
        {
            if (SetProperty(ref _totalX, value))
            {
                OnPropertyChanged(nameof(TotalXText));
            }
        }
    }

    public string TotalXText => TotalX.ToString("N0");

    public long TotalY
    {
        get => _totalY;
        private set
        {
            if (SetProperty(ref _totalY, value))
            {
                OnPropertyChanged(nameof(TotalYText));
            }
        }
    }

    public string TotalYText => TotalY.ToString("N0");

    public long DeviceReportCount
    {
        get => _deviceReportCount;
        private set => SetProperty(ref _deviceReportCount, value);
    }

    public bool IsLive => IsDeviceOnline
                          && Profile.Enabled
                          && _owner.IsMonitoring
                          && !string.IsNullOrWhiteSpace(Profile.Midi.OutputDeviceName);

    public string OutputStateText
    {
        get
        {
            if (!Profile.HasDevice)
            {
                return "NO MOUSE";
            }

            if (!IsDeviceOnline)
            {
                return "MOUSE OFFLINE";
            }

            if (!Profile.Enabled)
            {
                return "OUTPUT DISABLED";
            }

            if (string.IsNullOrWhiteSpace(Profile.Midi.OutputDeviceName))
            {
                return "NO MIDI PORT";
            }

            return _owner.IsMonitoring ? "LIVE" : "PAUSED";
        }
    }

    public string CalibrationStatusText
    {
        get
        {
            if (!Profile.IsCalibrated)
            {
                return "NOT CALIBRATED — provisional counts/rev";
            }

            var date = Profile.LastCalibratedUtc?.ToLocalTime().ToString("yyyy-MM-dd") ?? "earlier";
            return $"CALIBRATED {date} • {Profile.CountsPerRevolution:N0} counts/rev";
        }
    }

    public string CountsPerRevolutionText => $"{Profile.CountsPerRevolution:N0} counts/rev";
    public string AxisText => Profile.Axis.ToString();
    public string MidiPortDisplayName => string.IsNullOrWhiteSpace(Profile.Midi.OutputDeviceName)
        ? "No MIDI port selected"
        : Profile.Midi.OutputDeviceName;

    public void NotifyLiveStateChanged()
    {
        OnPropertyChanged(nameof(IsLive));
        OnPropertyChanged(nameof(OutputStateText));
    }

    public void UpdateFromRuntime(
        JogRuntimeSnapshot snapshot,
        DeviceActivitySnapshot? activity,
        string? onlineDeviceName,
        bool isOnline,
        double deviceReportRate,
        double messageRate)
    {
        var newInput = snapshot.InputReports != _lastInputReportCount;
        _lastInputReportCount = snapshot.InputReports;

        IsDeviceOnline = isOnline;
        DeviceStatusText = isOnline ? "ONLINE" : Profile.HasDevice ? "DISCONNECTED" : "NOT ASSIGNED";
        DeviceDisplayName = isOnline
            ? onlineDeviceName ?? "Connected mouse"
            : Profile.HasDevice
                ? string.IsNullOrWhiteSpace(Profile.DeviceNameSnapshot) ? "Assigned mouse offline" : $"{Profile.DeviceNameSnapshot} (offline)"
                : "No mouse assigned";

        WheelAngle = snapshot.DisplayAngle;
        RotationDegrees = snapshot.TotalRotationDegrees;
        TotalRawCounts = snapshot.TotalRawCounts;
        InputReports = snapshot.InputReports;
        MidiMessages = snapshot.MidiMessages;
        LatencyMs = snapshot.LastLatencyMs;
        LastMidiText = string.IsNullOrWhiteSpace(snapshot.LastMidiDescription) ? "No MIDI messages yet" : snapshot.LastMidiDescription;

        if (newInput)
        {
            Rpm = snapshot.InstantaneousRpm;
        }
        else
        {
            Rpm *= 0.65;
            if (Rpm < 0.1)
            {
                Rpm = 0;
            }
        }

        MessageRate = messageRate;
        DeviceReportRate = deviceReportRate;

        if (activity is not null)
        {
            LastX = activity.Value.LastX;
            LastY = activity.Value.LastY;
            TotalX = activity.Value.TotalX;
            TotalY = activity.Value.TotalY;
            DeviceReportCount = activity.Value.ReportCount;
        }
        else
        {
            LastX = 0;
            LastY = 0;
            TotalX = 0;
            TotalY = 0;
            DeviceReportCount = 0;
        }

        if (string.IsNullOrWhiteSpace(Profile.Midi.OutputDeviceName))
        {
            MidiConnectionText = "No MIDI port selected";
        }
        else
        {
            MidiConnectionText = _owner.Midi.IsPortOpen(Profile.Midi.OutputDeviceName)
                ? "MIDI port open"
                : "Port configured — opens on first message";
        }

        OnPropertyChanged(nameof(IsLive));
        OnPropertyChanged(nameof(OutputStateText));
    }

    private void OnProfilePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(JogWheelProfile.Midi):
                Profile.Midi.PropertyChanged -= OnMidiPropertyChanged;
                Profile.Midi.PropertyChanged += OnMidiPropertyChanged;
                break;
            case nameof(JogWheelProfile.Name):
                OnPropertyChanged(nameof(Name));
                OnPropertyChanged(nameof(NameOrFallback));
                break;
            case nameof(JogWheelProfile.DeckName):
                OnPropertyChanged(nameof(DeckName));
                break;
            case nameof(JogWheelProfile.Enabled):
                OnPropertyChanged(nameof(IsEnabled));
                OnPropertyChanged(nameof(IsLive));
                OnPropertyChanged(nameof(OutputStateText));
                break;
            case nameof(JogWheelProfile.DevicePath):
                OnPropertyChanged(nameof(SelectedDevicePath));
                OnPropertyChanged(nameof(DevicePathText));
                OnPropertyChanged(nameof(HasDevice));
                OnPropertyChanged(nameof(IsLive));
                OnPropertyChanged(nameof(OutputStateText));
                break;
            case nameof(JogWheelProfile.DeviceNameSnapshot):
                if (!IsDeviceOnline)
                {
                    DeviceDisplayName = string.IsNullOrWhiteSpace(Profile.DeviceNameSnapshot)
                        ? "No mouse assigned"
                        : $"{Profile.DeviceNameSnapshot} (offline)";
                }

                break;
            case nameof(JogWheelProfile.Axis):
                OnPropertyChanged(nameof(AxisText));
                break;
            case nameof(JogWheelProfile.CountsPerRevolution):
            case nameof(JogWheelProfile.IsCalibrated):
            case nameof(JogWheelProfile.LastCalibratedUtc):
            case nameof(JogWheelProfile.LastCalibrationAngle):
                OnPropertyChanged(nameof(CountsPerRevolutionText));
                OnPropertyChanged(nameof(CalibrationStatusText));
                break;
        }
    }

    private void OnMidiPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MidiSettings.OutputDeviceName))
        {
            OnPropertyChanged(nameof(MidiPortDisplayName));
            OnPropertyChanged(nameof(MidiConnectionText));
            OnPropertyChanged(nameof(IsLive));
            OnPropertyChanged(nameof(OutputStateText));
        }
    }

    private static string FormatSigned(int value) => value == 0 ? "0" : value.ToString("+#;-#;0");

    private void ResetResponse()
    {
        Profile.Sensitivity = 1.0;
        Profile.OutputGain = 1.0;
        Profile.DeadZoneCounts = 0;
        Profile.Smoothing = 0.0;
        Profile.Acceleration = 0.0;
        Profile.ResponseCurve = ResponseCurve.Linear;
        Profile.MaxOutputRateHz = 0;
        _owner.LogInfo($"{NameOrFallback}: response settings reset to linear defaults.");
    }
}
