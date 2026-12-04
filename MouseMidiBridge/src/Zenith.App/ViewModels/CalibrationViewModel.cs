using Zenith.Core.Calibration;
using Zenith.Core.Common;
using Zenith.Core.Models;

namespace Zenith.App.ViewModels;

public sealed class CalibrationViewModel : ObservableObject
{
    private readonly MainViewModel _owner;
    private JogWheelViewModel? _selectedJog;
    private MouseAxis _selectedAxis;
    private CalibrationAngleOption _selectedAngleOption;
    private double _customAngle = 90;
    private double _manualCountsPerRevolution;
    private bool _isActive;
    private double _progress;
    private double _accumulatedCounts;
    private double _signedCounts;
    private double _estimatedCountsPerRevolution;
    private string _durationText = "0.0 s";
    private int _lastDelta;
    private string _statusMessage = "Select a jog wheel and a calibration angle, then rotate the physical wheel.";
    private bool _statusIsError;
    private string _warningsText = "";
    private CalibrationResult? _lastResult;
    private bool _deviceReady;
    private bool _isOpen;

    public CalibrationViewModel(MainViewModel owner)
    {
        _owner = owner;
        Owner = owner;
        _selectedJog = owner.Left;
        _selectedAxis = _selectedJog?.Profile.Axis ?? MouseAxis.X;
        _selectedAngleOption = OptionCatalog.CalibrationAngles[2];
        _manualCountsPerRevolution = _selectedJog?.Profile.CountsPerRevolution ?? 3600;
        _isOpen = owner.Jogs.Any(j => !j.Profile.IsCalibrated);

        StartCommand = new RelayCommand(StartCalibration);
        FinishCommand = new RelayCommand(FinishCalibration);
        ResetCommand = new RelayCommand(ResetCalibration);
        ApplyCommand = new RelayCommand(ApplyCalibration);
        CancelCommand = new RelayCommand(CancelCalibration);
        OpenCommand = new RelayCommand(OpenCalibration);
        CloseCommand = new RelayCommand(() => IsOpen = false);
    }

    public MainViewModel Owner { get; }
    public IReadOnlyList<JogWheelViewModel> Jogs => Owner.Jogs;
    public IReadOnlyList<AxisOption> Axes => OptionCatalog.Axes;
    public IReadOnlyList<CalibrationAngleOption> AngleOptions => OptionCatalog.CalibrationAngles;

    public RelayCommand StartCommand { get; }
    public RelayCommand FinishCommand { get; }
    public RelayCommand ResetCommand { get; }
    public RelayCommand ApplyCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand OpenCommand { get; }
    public RelayCommand CloseCommand { get; }

    /// <summary>Whether the calibration section is expanded on the Jogs screen.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        set => SetProperty(ref _isOpen, value);
    }

    public JogWheelViewModel? SelectedJog
    {
        get => _selectedJog;
        set
        {
            if (value is null || ReferenceEquals(_selectedJog, value))
            {
                return;
            }

            if (IsActive)
            {
                SetStatus("Finish, reset, or cancel the active calibration before switching jog wheels.", true);
                return;
            }

            _selectedJog = value;
            _selectedAxis = value.Profile.Axis;
            _manualCountsPerRevolution = value.Profile.CountsPerRevolution;
            _lastResult = null;
            _warningsText = "";
            SetStatus($"Ready to calibrate {value.NameOrFallback}.", false);
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedAxis));
            OnPropertyChanged(nameof(ManualCountsPerRevolution));
            OnPropertyChanged(nameof(CurrentProfileCountsText));
            OnPropertyChanged(nameof(SelectedDeviceText));
            OnPropertyChanged(nameof(DeviceReady));
            OnPropertyChanged(nameof(HasWarnings));
        }
    }

    public MouseAxis SelectedAxis
    {
        get => _selectedAxis;
        set
        {
            if (SetProperty(ref _selectedAxis, value))
            {
                OnPropertyChanged(nameof(AxisText));
            }
        }
    }

    public CalibrationAngleOption SelectedAngleOption
    {
        get => _selectedAngleOption;
        set
        {
            if (value is null)
            {
                return;
            }

            if (SetProperty(ref _selectedAngleOption, value))
            {
                OnPropertyChanged(nameof(IsCustomAngle));
                OnPropertyChanged(nameof(EffectiveAngle));
                OnPropertyChanged(nameof(EffectiveAngleText));
            }
        }
    }

    public bool IsCustomAngle => SelectedAngleOption.IsCustom;

    public double CustomAngle
    {
        get => _customAngle;
        set
        {
            if (SetProperty(ref _customAngle, Math.Clamp(value, 1, 3600)))
            {
                OnPropertyChanged(nameof(EffectiveAngle));
                OnPropertyChanged(nameof(EffectiveAngleText));
            }
        }
    }

    public double EffectiveAngle => SelectedAngleOption.IsCustom ? CustomAngle : SelectedAngleOption.Degrees;
    public string EffectiveAngleText => $"{EffectiveAngle:F0}°";

    public double ManualCountsPerRevolution
    {
        get => _manualCountsPerRevolution;
        set
        {
            if (SetProperty(ref _manualCountsPerRevolution, Math.Clamp(value, 1, 10_000_000)))
            {
                OnPropertyChanged(nameof(ManualCountsText));
            }
        }
    }

    public string ManualCountsText => $"{ManualCountsPerRevolution:N2} counts/rev";

    public bool IsActive
    {
        get => _isActive;
        private set
        {
            if (SetProperty(ref _isActive, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(StartButtonText));
            }
        }
    }

    public bool IsIdle => !IsActive;
    public string StartButtonText => IsActive ? "CALIBRATION RUNNING" : "START CALIBRATION";

    public double Progress
    {
        get => _progress;
        private set
        {
            if (SetProperty(ref _progress, Math.Clamp(value, 0, 1)))
            {
                OnPropertyChanged(nameof(ProgressPercentText));
            }
        }
    }

    public string ProgressPercentText => $"{Progress * 100:F0}%";

    public double AccumulatedCounts
    {
        get => _accumulatedCounts;
        private set
        {
            if (SetProperty(ref _accumulatedCounts, value))
            {
                OnPropertyChanged(nameof(AccumulatedCountsText));
            }
        }
    }

    public string AccumulatedCountsText => AccumulatedCounts.ToString("N0");

    public double SignedCounts
    {
        get => _signedCounts;
        private set
        {
            if (SetProperty(ref _signedCounts, value))
            {
                OnPropertyChanged(nameof(SignedCountsText));
            }
        }
    }

    public string SignedCountsText => SignedCounts.ToString("N0");

    public double EstimatedCountsPerRevolution
    {
        get => _estimatedCountsPerRevolution;
        private set
        {
            if (SetProperty(ref _estimatedCountsPerRevolution, value))
            {
                OnPropertyChanged(nameof(EstimatedCountsText));
            }
        }
    }

    public string EstimatedCountsText => EstimatedCountsPerRevolution <= 0
        ? "—"
        : $"{EstimatedCountsPerRevolution:N0} counts/rev";

    public string DurationText
    {
        get => _durationText;
        private set => SetProperty(ref _durationText, value);
    }

    public int LastDelta
    {
        get => _lastDelta;
        private set
        {
            if (SetProperty(ref _lastDelta, value))
            {
                OnPropertyChanged(nameof(LastDeltaText));
            }
        }
    }

    public string LastDeltaText => LastDelta == 0 ? "0" : LastDelta.ToString("+#;-#;0");

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool StatusIsError
    {
        get => _statusIsError;
        private set => SetProperty(ref _statusIsError, value);
    }

    public string WarningsText
    {
        get => _warningsText;
        private set
        {
            if (SetProperty(ref _warningsText, value))
            {
                OnPropertyChanged(nameof(HasWarnings));
            }
        }
    }

    public bool HasWarnings => !string.IsNullOrWhiteSpace(WarningsText);

    public string CurrentProfileCountsText => SelectedJog is null
        ? "—"
        : $"{SelectedJog.Profile.CountsPerRevolution:N0} counts/rev";

    public string SelectedDeviceText => SelectedJog is null
        ? "No jog selected"
        : SelectedJog.HasDevice
            ? SelectedJog.DeviceDisplayName
            : "No mouse assigned";

    public bool DeviceReady => SelectedJog?.HasDevice == true && SelectedJog.IsDeviceOnline;

    public string AxisText => SelectedAxis switch
    {
        MouseAxis.X => "X axis",
        MouseAxis.Y => "Y axis",
        _ => "Combined X/Y"
    };

    public void Update(CalibrationSnapshot? snapshot)
    {
        DeviceReadyCheck();
        if (snapshot is null || !snapshot.IsActive)
        {
            return;
        }

        IsActive = true;
        AccumulatedCounts = snapshot.TotalAbsoluteCounts;
        SignedCounts = snapshot.SignedCounts;
        EstimatedCountsPerRevolution = snapshot.EstimatedCountsPerRevolution;
        Progress = snapshot.ProgressFraction;
        DurationText = $"{snapshot.DurationSeconds:F1} s";
        LastDelta = snapshot.LastAxisValue;
    }

    private void DeviceReadyCheck()
    {
        var ready = DeviceReady;
        if (_deviceReady != ready)
        {
            _deviceReady = ready;
            OnPropertyChanged(nameof(DeviceReady));
        }

        OnPropertyChanged(nameof(SelectedDeviceText));
        OnPropertyChanged(nameof(CurrentProfileCountsText));
    }

    private void StartCalibration()
    {
        if (SelectedJog is null)
        {
            SetStatus("Select a jog wheel first.", true);
            return;
        }

        if (!SelectedJog.HasDevice)
        {
            SetStatus("Assign a physical mouse to this jog wheel in Device Setup.", true);
            return;
        }

        if (!SelectedJog.IsDeviceOnline)
        {
            SetStatus("The assigned mouse is offline. Reconnect it or reselect a device.", true);
            return;
        }

        if (EffectiveAngle is <= 0 or > 3600)
        {
            SetStatus("Calibration angle must be between 1 and 3600 degrees.", true);
            return;
        }

        if (!Owner.IsMonitoring)
        {
            Owner.SetMonitoring(true);
        }

        _owner.BeginCalibration(SelectedJog, SelectedAxis, EffectiveAngle);
        _lastResult = null;
        WarningsText = "";
        IsActive = true;
        Progress = 0;
        AccumulatedCounts = 0;
        SignedCounts = 0;
        EstimatedCountsPerRevolution = 0;
        DurationText = "0.0 s";
        LastDelta = 0;
        SetStatus($"Calibration started. Rotate the wheel exactly {EffectiveAngle:F0}° in one direction, then press Finish.", false);
    }

    private void FinishCalibration()
    {
        if (!IsActive)
        {
            SetStatus("Start a calibration before finishing it.", true);
            return;
        }

        var result = _owner.EndCalibration();
        IsActive = false;
        if (result is null)
        {
            SetStatus("The calibration engine did not return a result.", true);
            return;
        }

        if (!result.IsValid)
        {
            WarningsText = string.Join(Environment.NewLine, result.Warnings);
            SetStatus(string.Join(" ", result.Errors), true);
            return;
        }

        _lastResult = result;
        ManualCountsPerRevolution = result.CountsPerRevolution;
        WarningsText = string.Join(Environment.NewLine, result.Warnings);
        SetStatus(
            $"Captured {result.TotalAbsoluteCounts:N0} counts over {result.AngleDegrees:F0}°. " +
            $"Calculated {result.CountsPerRevolution:N0} counts/rev. Review and press Apply.",
            false);
    }

    private void ResetCalibration()
    {
        if (IsActive)
        {
            _owner.ResetCalibration();
        }

        _lastResult = null;
        IsActive = false;
        Progress = 0;
        AccumulatedCounts = 0;
        SignedCounts = 0;
        EstimatedCountsPerRevolution = 0;
        DurationText = "0.0 s";
        LastDelta = 0;
        WarningsText = "";
        ManualCountsPerRevolution = SelectedJog?.Profile.CountsPerRevolution ?? 3600;
        SetStatus("Calibration counters reset. Press Start Calibration to redo the measurement.", false);
    }

    private void ApplyCalibration()
    {
        if (SelectedJog is null)
        {
            SetStatus("Select a jog wheel first.", true);
            return;
        }

        if (ManualCountsPerRevolution <= 0)
        {
            SetStatus("Counts per revolution must be greater than zero.", true);
            return;
        }

        var profile = SelectedJog.Profile;
        profile.CountsPerRevolution = ManualCountsPerRevolution;
        profile.IsCalibrated = true;
        profile.LastCalibratedUtc = DateTimeOffset.UtcNow;
        profile.LastCalibrationAngle = _lastResult?.AngleDegrees ?? EffectiveAngle;
        _owner.SaveProfiles();
        SetStatus($"Calibration applied to {SelectedJog.NameOrFallback}: {profile.CountsPerRevolution:N0} counts/rev.", false);
        OnPropertyChanged(nameof(CurrentProfileCountsText));
    }

    private void CancelCalibration()
    {
        if (IsActive)
        {
            _owner.CancelCalibration();
        }

        IsActive = false;
        Progress = 0;
        AccumulatedCounts = 0;
        SignedCounts = 0;
        EstimatedCountsPerRevolution = 0;
        DurationText = "0.0 s";
        SetStatus("Calibration cancelled. No calibration values were changed.", false);
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        StatusIsError = isError;
    }

    private void OpenCalibration(object? parameter)
    {
        if (parameter is JogWheelViewModel jog)
        {
            SelectedJog = jog;
        }

        IsOpen = true;
    }
}
