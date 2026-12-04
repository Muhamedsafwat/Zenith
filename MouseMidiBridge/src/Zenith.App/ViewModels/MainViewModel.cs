using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Zenith.Core.Calibration;
using Zenith.Core.Common;
using Zenith.Core.Configuration;
using Zenith.Core.Diagnostics;
using Zenith.Core.Input;
using Zenith.Core.Midi;
using Zenith.Core.Models;
using Zenith.Core.Processing;

namespace Zenith.App.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private const string ApplicationVersion = "0.1.0";
    private readonly RawInputService _rawInput;
    private readonly MidiOutputService _midi;
    private readonly ProfileStore _profileStore;
    private readonly AppLog _log;
    private readonly DispatcherTimer _uiTimer;
    private readonly List<JogWheelViewModel> _jogList = new();
    private readonly ConcurrentDictionary<string, DeviceActivityStats> _activityByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<MidiMessageEvent> _pendingMidi = new();
    private readonly Dictionary<string, DeviceChoice> _deviceChoicesByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MidiPortChoice> _midiChoicesByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _calibrationSync = new();
    private readonly long[] _lastMessageCounts = new long[2];
    private readonly DeviceChoice _noDeviceChoice = new("", "— Not assigned —", "Not assigned", true);
    private readonly MidiPortChoice _noMidiChoice = new("", "— No MIDI output —", true);
    private CalibrationEngine? _activeCalibration;
    private JogWheelViewModel? _calibrationJog;
    private long _lastUiTimestamp;
    private volatile bool _isMonitoring = true;
    private volatile bool _disposed;
    private string _pendingMidiStatus = "";
    private string _pendingRawError = "";
    private string _rawInputStatusText = "Starting Raw Input…";
    private string _midiStatusText = "MIDI service not started";
    private string _midiPortSummary = "0 ports available";
    private string _activeMidiPortsText = "0 active";
    private string _assignmentWarning = "";
    private string _lastError = "";
    private string _profilePath = "";
    private object _currentPage = null!;
    private string _selectedNavKey = "dashboard";
    private bool _isRawInputRunning;

    public MainViewModel()
    {
        _log = new AppLog();
        _profileStore = new ProfileStore();
        _profilePath = _profileStore.ProfileFilePath;

        var profiles = _profileStore.LoadOrCreateDefault();
        while (profiles.Count < 2)
        {
            profiles = profiles.Concat(ProfileStore.CreateDefaults()).ToList();
        }

        Left = new JogWheelViewModel(this, profiles[0], true);
        Right = new JogWheelViewModel(this, profiles[1], false);
        _jogList.Add(Left);
        _jogList.Add(Right);

        Jogs = new ObservableCollection<JogWheelViewModel>(_jogList);
        Devices = new ObservableCollection<DeviceItemViewModel>();
        DeviceChoices = new ObservableCollection<DeviceChoice> { _noDeviceChoice };
        _deviceChoicesByPath[""] = _noDeviceChoice;
        MidiPortChoices = new ObservableCollection<MidiPortChoice> { _noMidiChoice };
        _midiChoicesByName[""] = _noMidiChoice;
        MidiMonitor = new ObservableCollection<MidiMessageEvent>();
        LogEntries = new ObservableCollection<LogEntry>();

        _midi = new MidiOutputService();
        _midi.MessageSent += OnMidiMessageSent;
        _midi.StatusChanged += OnMidiStatusChanged;

        _rawInput = new RawInputService();
        _rawInput.InputReceived += OnRawInput;
        _rawInput.DevicesChanged += OnDevicesChanged;
        _rawInput.Error += OnRawInputError;

        CalibrationPage = new CalibrationViewModel(this);
        JogsPage = new JogsViewModel(this);
        OutputPage = new OutputViewModel(this);
        GuidePage = new SetupGuideViewModel(this);

        NavigateCommand = new RelayCommand(p => Navigate(p as string ?? "dashboard"));
        RefreshDevicesCommand = new RelayCommand(RefreshDevices);
        RefreshMidiPortsCommand = new RelayCommand(RefreshMidiPorts);
        SaveProfilesCommand = new RelayCommand(SaveProfiles);
        ImportProfilesCommand = new RelayCommand(ImportProfiles);
        ExportProfilesCommand = new RelayCommand(ExportProfiles);
        OpenProfileFolderCommand = new RelayCommand(OpenProfileFolder);
        StartMonitoringCommand = new RelayCommand(() => SetMonitoring(true));
        StopMonitoringCommand = new RelayCommand(() => SetMonitoring(false));
        ToggleMonitoringCommand = new RelayCommand(() => SetMonitoring(!IsMonitoring));
        ResetCountersCommand = new RelayCommand(ResetCounters);
        ClearMidiMonitorCommand = new RelayCommand(ClearMidiMonitor);
        ClearLogsCommand = new RelayCommand(ClearLogs);
        ClearErrorCommand = new RelayCommand(() => LastError = "");
        AssignDeviceToLeftCommand = new RelayCommand(p => AssignDevice(p, true));
        AssignDeviceToRightCommand = new RelayCommand(p => AssignDevice(p, false));
        ClearLeftDeviceCommand = new RelayCommand(() => ClearDevice(true));
        ClearRightDeviceCommand = new RelayCommand(() => ClearDevice(false));

        BuildNavigation();
        AttachProfileEvents();
        Navigate("jogs");

        RebuildMidiPortChoices();
        RefreshDeviceChoices();
        UpdateAssignmentWarning();

        _lastUiTimestamp = Stopwatch.GetTimestamp();
        _uiTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };
        _uiTimer.Tick += (_, _) => UiTick();
        _uiTimer.Start();

        foreach (var warning in _profileStore.Warnings)
        {
            _log.Warning(warning);
        }

        _log.Info($"ZENITH Mouse-to-MIDI Bridge v{ApplicationVersion} starting.");
        _log.Info($"Profiles: {_profileStore.ProfileFilePath}");
        _log.Info($"{_midi.Devices.Count} MIDI output port(s) detected.");

        if (_midi.Devices.Count == 0)
        {
            _log.Warning("No MIDI output ports detected. Install loopMIDI (or another virtual MIDI driver) before testing MIDI output.");
        }

        var started = _rawInput.Start();
        IsRawInputRunning = started;
        RawInputStatusText = started
            ? "Raw Input active — listening for physical mice"
            : $"Raw Input failed — {_rawInput.LastError}";

        if (started)
        {
            _log.Info("Raw Input listener started on its own background message thread.");
        }
        else
        {
            _log.Error(RawInputStatusText);
            LastError = _rawInput.LastError;
        }

        MidiStatusText = _midi.LastStatus;
        MidiPortSummary = FormatPortSummary(_midi.Devices.Count);
        OnPropertyChanged(nameof(DeviceCountText));
        OnPropertyChanged(nameof(AssignedCountText));
    }

    public JogWheelViewModel Left { get; }
    public JogWheelViewModel Right { get; }
    public ObservableCollection<JogWheelViewModel> Jogs { get; }
    public ObservableCollection<DeviceItemViewModel> Devices { get; }
    public ObservableCollection<DeviceChoice> DeviceChoices { get; }
    public ObservableCollection<MidiPortChoice> MidiPortChoices { get; }
    public ObservableCollection<MidiMessageEvent> MidiMonitor { get; }
    public ObservableCollection<LogEntry> LogEntries { get; }
    public ObservableCollection<NavigationItemViewModel> NavigationItems { get; } = new();

    public CalibrationViewModel CalibrationPage { get; }
    public JogsViewModel JogsPage { get; }
    public OutputViewModel OutputPage { get; }
    public SetupGuideViewModel GuidePage { get; }

    public MidiOutputService Midi => _midi;
    public string AppVersion => ApplicationVersion;
    public string ProfilePath => _profilePath;
    public string RawInputStatusText
    {
        get => _rawInputStatusText;
        private set => SetProperty(ref _rawInputStatusText, value);
    }

    public bool IsRawInputRunning
    {
        get => _isRawInputRunning;
        private set
        {
            if (SetProperty(ref _isRawInputRunning, value))
            {
                OnPropertyChanged(nameof(RawInputHealthText));
            }
        }
    }

    public bool IsMonitoring => _isMonitoring;
    public string MonitoringText => IsMonitoring ? "LIVE" : "PAUSED";
    public string RawInputHealthText => IsRawInputRunning ? "SYSTEM READY" : "INPUT OFFLINE";

    public string MidiStatusText
    {
        get => _midiStatusText;
        private set => SetProperty(ref _midiStatusText, value);
    }

    public string MidiPortSummary
    {
        get => _midiPortSummary;
        private set => SetProperty(ref _midiPortSummary, value);
    }

    public string ActiveMidiPortsText
    {
        get => _activeMidiPortsText;
        private set => SetProperty(ref _activeMidiPortsText, value);
    }

    public string DeviceCountText => Devices.Count == 1 ? "1 physical mouse detected" : $"{Devices.Count} physical mice detected";
    public string AssignedCountText
    {
        get
        {
            var count = _jogList.Count(j => j.Profile.HasDevice);
            return $"{count}/2 jog wheels assigned";
        }
    }

    public bool HasDevices => Devices.Count > 0;

    public string AssignmentWarning
    {
        get => _assignmentWarning;
        private set
        {
            if (SetProperty(ref _assignmentWarning, value))
            {
                OnPropertyChanged(nameof(HasAssignmentWarning));
            }
        }
    }

    public bool HasAssignmentWarning => !string.IsNullOrWhiteSpace(AssignmentWarning);

    public string LastError
    {
        get => _lastError;
        private set
        {
            if (SetProperty(ref _lastError, value))
            {
                OnPropertyChanged(nameof(HasLastError));
            }
        }
    }

    public bool HasLastError => !string.IsNullOrWhiteSpace(LastError);

    public object CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    public string SelectedNavKey
    {
        get => _selectedNavKey;
        private set => SetProperty(ref _selectedNavKey, value);
    }

    public RelayCommand NavigateCommand { get; }
    public RelayCommand RefreshDevicesCommand { get; }
    public RelayCommand RefreshMidiPortsCommand { get; }
    public RelayCommand SaveProfilesCommand { get; }
    public RelayCommand ImportProfilesCommand { get; }
    public RelayCommand ExportProfilesCommand { get; }
    public RelayCommand OpenProfileFolderCommand { get; }
    public RelayCommand StartMonitoringCommand { get; }
    public RelayCommand StopMonitoringCommand { get; }
    public RelayCommand ToggleMonitoringCommand { get; }
    public RelayCommand ResetCountersCommand { get; }
    public RelayCommand ClearMidiMonitorCommand { get; }
    public RelayCommand ClearLogsCommand { get; }
    public RelayCommand ClearErrorCommand { get; }
    public RelayCommand AssignDeviceToLeftCommand { get; }
    public RelayCommand AssignDeviceToRightCommand { get; }
    public RelayCommand ClearLeftDeviceCommand { get; }
    public RelayCommand ClearRightDeviceCommand { get; }

    public void Navigate(string key)
    {
        var isOutput = key is "output" or "midi" or "diagnostics";
        var page = isOutput ? (object)OutputPage : JogsPage;
        var navKey = isOutput ? "output" : "jogs";

        CurrentPage = page;
        SelectedNavKey = navKey;
        foreach (var item in NavigationItems)
        {
            item.IsSelected = string.Equals(item.Key, SelectedNavKey, StringComparison.Ordinal);
        }
    }

    public void RefreshDevices()
    {
        try
        {
            _rawInput.RefreshDevices();
            LogInfo("Device list refreshed.");
        }
        catch (Exception ex)
        {
            LastError = $"Device refresh failed: {ex.Message}";
            _log.Error(LastError);
        }
    }

    public void RefreshMidiPorts()
    {
        try
        {
            _midi.RefreshDevices();
            RebuildMidiPortChoices();
            MidiStatusText = _midi.LastStatus;
            MidiPortSummary = FormatPortSummary(_midi.Devices.Count);
            LogInfo($"MIDI ports refreshed: {MidiPortSummary}.");
            OnPropertyChanged(nameof(ActiveMidiPortsText));
        }
        catch (Exception ex)
        {
            LastError = $"MIDI port refresh failed: {ex.Message}";
            _log.Error(LastError);
        }
    }

    public void SetMonitoring(bool enabled)
    {
        if (_disposed || _isMonitoring == enabled)
        {
            return;
        }

        _isMonitoring = enabled;
        OnPropertyChanged(nameof(IsMonitoring));
        OnPropertyChanged(nameof(MonitoringText));
        Left.NotifyLiveStateChanged();
        Right.NotifyLiveStateChanged();

        if (enabled)
        {
            _log.Info("Monitoring enabled. MIDI output is live for enabled jog wheels.");
        }
        else
        {
            // Do not replay a backlog when output resumes. Raw movement and the
            // on-screen rotation preview continue while paused.
            Left.Runtime.DiscardPendingOutput();
            Right.Runtime.DiscardPendingOutput();
            _log.Warning("Monitoring paused. Raw movement is still detected, but MIDI output is suppressed.");
        }
    }

    public void SaveProfiles()
    {
        try
        {
            _profileStore.Save(_jogList.Select(j => j.Profile));
            LastError = "";
            _log.Info("Profiles saved.");
        }
        catch (Exception ex)
        {
            LastError = $"Could not save profiles: {ex.Message}";
            _log.Error(LastError);
        }
    }

    public void ResetCounters()
    {
        foreach (var stats in _activityByPath.Values)
        {
            stats.Reset();
        }

        for (var i = 0; i < _jogList.Count; i++)
        {
            _jogList[i].Runtime.ResetCounters();
            _lastMessageCounts[i] = 0;
        }

        _log.Info("Diagnostic counters reset.");
    }

    public void ClearMidiMonitor()
    {
        MidiMonitor.Clear();
        OnPropertyChanged(nameof(MidiMonitor));
    }

    public void ClearLogs()
    {
        LogEntries.Clear();
        OnPropertyChanged(nameof(LogEntries));
    }

    public void TestMidi(JogWheelViewModel jog, int direction)
    {
        if (!jog.Profile.Midi.IsConfigured)
        {
            LastError = $"{jog.NameOrFallback}: select a MIDI output port before testing.";
            _log.Warning(LastError);
            return;
        }

        if (!IsMonitoring)
        {
            SetMonitoring(true);
        }

        jog.Runtime.SendTest(_midi, direction);
        _log.Info($"{jog.NameOrFallback}: sent MIDI test pulse ({(direction >= 0 ? "+" : "-")}).");
    }

    public CalibrationEngine? BeginCalibration(JogWheelViewModel jog, MouseAxis axis, double angleDegrees)
    {
        if (!jog.Profile.HasDevice)
        {
            return null;
        }

        var engine = new CalibrationEngine(
            jog.Profile.DevicePath,
            axis,
            angleDegrees,
            jog.Profile.CountsPerRevolution);
        engine.Start();

        lock (_calibrationSync)
        {
            _activeCalibration = engine;
            _calibrationJog = jog;
        }

        _log.Info($"{jog.NameOrFallback}: calibration started ({axis}, {angleDegrees:F0}°).");
        return engine;
    }

    public CalibrationResult? EndCalibration()
    {
        CalibrationEngine? engine;
        JogWheelViewModel? jog;
        lock (_calibrationSync)
        {
            engine = _activeCalibration;
            jog = _calibrationJog;
            _activeCalibration = null;
            _calibrationJog = null;
        }

        if (engine is null)
        {
            return null;
        }

        var result = engine.Finish();
        if (result.IsValid)
        {
            _log.Info($"{jog?.NameOrFallback ?? "Jog"}: calibration measured {result.CountsPerRevolution:N0} counts/rev.");
        }
        else
        {
            _log.Warning($"{jog?.NameOrFallback ?? "Jog"}: calibration invalid — {string.Join(" ", result.Errors)}");
        }

        return result;
    }

    public void ResetCalibration()
    {
        lock (_calibrationSync)
        {
            _activeCalibration?.Reset();
        }

        _log.Info("Active calibration counters reset.");
    }

    public void CancelCalibration()
    {
        lock (_calibrationSync)
        {
            _activeCalibration?.Stop();
            _activeCalibration = null;
            _calibrationJog = null;
        }

        _log.Info("Calibration cancelled.");
    }

    public CalibrationSnapshot? GetActiveCalibrationSnapshot()
    {
        lock (_calibrationSync)
        {
            return _activeCalibration?.GetSnapshot();
        }
    }

    public void OnJogAssignmentChanged()
    {
        foreach (var device in Devices)
        {
            device.SetAssignments(
                string.Equals(device.Path, Left.Profile.DevicePath, StringComparison.OrdinalIgnoreCase),
                string.Equals(device.Path, Right.Profile.DevicePath, StringComparison.OrdinalIgnoreCase));
        }

        RefreshDeviceChoices();
        UpdateAssignmentWarning();
        OnPropertyChanged(nameof(AssignedCountText));
    }

    private void AssignDevice(object? parameter, bool left)
    {
        if (parameter is not DeviceItemViewModel device)
        {
            return;
        }

        var jog = left ? Left : Right;
        jog.SelectedDevicePath = device.Path;
        _log.Info($"{jog.NameOrFallback}: assigned to {device.DisplayName}.");
        SaveProfiles();
    }

    private void ClearDevice(bool left)
    {
        var jog = left ? Left : Right;
        jog.Profile.DevicePath = "";
        jog.Profile.DeviceNameSnapshot = "";
        jog.SelectedDevicePath = "";
        OnJogAssignmentChanged();
        _log.Info($"{jog.NameOrFallback}: device assignment cleared.");
        SaveProfiles();
    }

    public void ClearDeviceFor(JogWheelViewModel jog)
    {
        ClearDevice(ReferenceEquals(jog, Left));
    }

    public string? GetDeviceDisplayNameForPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "";
        }

        var device = Devices.FirstOrDefault(d => string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase));
        if (device is not null)
        {
            return device.DisplayName;
        }

        return _deviceChoicesByPath.TryGetValue(path, out var choice) ? choice.ShortName : "";
    }

    public void LogInfo(string message) => _log.Info(message);
    public void LogWarning(string message) => _log.Warning(message);
    public void LogError(string message) => _log.Error(message);

    public void Shutdown()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _uiTimer.Stop();
            SaveProfiles();
            _rawInput.Stop();
            _rawInput.Dispose();
            _midi.Dispose();
            _log.Info("ZENITH shut down cleanly.");
        }
        catch
        {
            // Shutdown must not throw during application exit.
        }
    }

    public void Dispose() => Shutdown();

    private void BuildNavigation()
    {
        NavigationItems.Add(new NavigationItemViewModel("jogs", "Jogs", "\uE9F9", NavigateCommand));
        NavigationItems.Add(new NavigationItemViewModel("output", "MIDI Output", "\uE8D6", NavigateCommand));
        foreach (var item in NavigationItems)
        {
            item.IsSelected = item.Key == "jogs";
        }
    }

    private void AttachProfileEvents()
    {
        foreach (var jog in _jogList)
        {
            jog.Profile.PropertyChanged += OnProfilePropertyChanged;
            jog.Profile.Midi.PropertyChanged += OnMidiSettingsPropertyChanged;
        }
    }

    private void OnProfilePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(JogWheelProfile.DevicePath) or nameof(JogWheelProfile.Enabled) or nameof(JogWheelProfile.Name))
        {
            UpdateAssignmentWarning();
            OnPropertyChanged(nameof(AssignedCountText));
        }
    }

    private void OnMidiSettingsPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MidiSettings.OutputDeviceName))
        {
            OnPropertyChanged(nameof(ActiveMidiPortsText));
        }
    }

    private void OnRawInput(RawMouseEvent rawEvent)
    {
        if (_disposed || string.IsNullOrWhiteSpace(rawEvent.DevicePath))
        {
            return;
        }

        try
        {
            var stats = _activityByPath.GetOrAdd(rawEvent.DevicePath, _ => new DeviceActivityStats());
            stats.Add(rawEvent.DeltaX, rawEvent.DeltaY, rawEvent.TimestampTicks);

            CalibrationEngine? calibration;
            JogWheelViewModel? calibrationJog;
            lock (_calibrationSync)
            {
                calibration = _activeCalibration;
                calibrationJog = _calibrationJog;
            }

            if (calibration is not null &&
                string.Equals(calibration.DevicePath, rawEvent.DevicePath, StringComparison.OrdinalIgnoreCase))
            {
                calibration.AddDelta(rawEvent.DeltaX, rawEvent.DeltaY);
            }

            foreach (var jog in _jogList)
            {
                if (!string.Equals(jog.Profile.DevicePath, rawEvent.DevicePath, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var allowMidi = _isMonitoring && jog.Profile.Enabled && !ReferenceEquals(jog, calibrationJog);
                jog.Runtime.Process(rawEvent, _midi, allowMidi);
            }
        }
        catch (Exception ex)
        {
            Interlocked.Exchange(ref _pendingRawError, $"Input processing error: {ex.Message}");
        }
    }

    private void OnDevicesChanged(IReadOnlyList<RawMouseDevice> devices)
    {
        if (_disposed)
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            UpdateDevices(devices);
        }
        else
        {
            dispatcher.BeginInvoke(() => UpdateDevices(devices));
        }
    }

    private void UpdateDevices(IReadOnlyList<RawMouseDevice> devices)
    {
        if (_disposed)
        {
            return;
        }

        var oldPaths = Devices.Select(d => d.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var newPaths = devices.Select(d => d.DevicePath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var path in newPaths.Except(oldPaths, StringComparer.OrdinalIgnoreCase))
        {
            var device = devices.First(d => string.Equals(d.DevicePath, path, StringComparison.OrdinalIgnoreCase));
            _log.Info($"Mouse connected: {device.DisplayName} ({device.VendorProduct}).");
        }

        foreach (var path in oldPaths.Except(newPaths, StringComparer.OrdinalIgnoreCase))
        {
            _log.Warning($"Mouse disconnected: {path}.");
        }

        Devices.Clear();
        foreach (var device in devices)
        {
            var stats = _activityByPath.GetOrAdd(device.DevicePath, _ => new DeviceActivityStats());
            var item = new DeviceItemViewModel(
                device,
                stats,
                string.Equals(device.DevicePath, Left.Profile.DevicePath, StringComparison.OrdinalIgnoreCase),
                string.Equals(device.DevicePath, Right.Profile.DevicePath, StringComparison.OrdinalIgnoreCase));
            item.Update(stats.Snapshot(), 0);
            Devices.Add(item);
        }

        OnPropertyChanged(nameof(DeviceCountText));
        OnPropertyChanged(nameof(HasDevices));
        RefreshDeviceChoices();
        UpdateAssignmentWarning();
        OnPropertyChanged(nameof(AssignedCountText));
    }

    private void RefreshDeviceChoices()
    {
        var active = Devices.ToDictionary(d => d.Path, StringComparer.OrdinalIgnoreCase);
        var keep = new HashSet<string>(active.Keys, StringComparer.OrdinalIgnoreCase) { "" };

        foreach (var jog in _jogList)
        {
            if (jog.Profile.HasDevice)
            {
                keep.Add(jog.Profile.DevicePath);
            }
        }

        foreach (var device in Devices)
        {
            if (!_deviceChoicesByPath.TryGetValue(device.Path, out var choice))
            {
                choice = new DeviceChoice(
                    device.Path,
                    DeviceChoiceLabel(device),
                    device.DisplayName,
                    true);
                _deviceChoicesByPath[device.Path] = choice;
                DeviceChoices.Add(choice);
            }

            choice.DisplayName = DeviceChoiceLabel(device);
            choice.ShortName = device.DisplayName;
            choice.IsAvailable = true;
        }

        foreach (var jog in _jogList.Where(j => j.Profile.HasDevice))
        {
            var path = jog.Profile.DevicePath;
            if (!_deviceChoicesByPath.TryGetValue(path, out var choice))
            {
                var name = string.IsNullOrWhiteSpace(jog.Profile.DeviceNameSnapshot) ? "Assigned mouse" : jog.Profile.DeviceNameSnapshot;
                choice = new DeviceChoice(path, $"{name} (offline) · …{Tail(path)}", name, false);
                _deviceChoicesByPath[path] = choice;
                DeviceChoices.Add(choice);
            }
            else if (!choice.IsAvailable)
            {
                var name = string.IsNullOrWhiteSpace(jog.Profile.DeviceNameSnapshot) ? "Assigned mouse" : jog.Profile.DeviceNameSnapshot;
                choice.DisplayName = $"{name} (offline) · …{Tail(path)}";
                choice.ShortName = name;
            }
        }

        for (var i = DeviceChoices.Count - 1; i >= 0; i--)
        {
            var choice = DeviceChoices[i];
            if (!keep.Contains(choice.Path))
            {
                DeviceChoices.RemoveAt(i);
                _deviceChoicesByPath.Remove(choice.Path);
            }
        }
    }

    private void RebuildMidiPortChoices()
    {
        var devices = _midi.Devices;
        var active = devices.ToDictionary(d => d.Name, StringComparer.OrdinalIgnoreCase);
        var keep = new HashSet<string>(active.Keys, StringComparer.OrdinalIgnoreCase) { "" };

        foreach (var jog in _jogList)
        {
            if (jog.Profile.Midi.IsConfigured)
            {
                keep.Add(jog.Profile.Midi.OutputDeviceName);
            }
        }

        foreach (var device in devices)
        {
            if (!_midiChoicesByName.TryGetValue(device.Name, out var choice))
            {
                choice = new MidiPortChoice(device.Name, device.DisplayName, true);
                _midiChoicesByName[device.Name] = choice;
                MidiPortChoices.Add(choice);
            }

            choice.DisplayName = device.DisplayName;
            choice.IsAvailable = true;
        }

        foreach (var jog in _jogList.Where(j => j.Profile.Midi.IsConfigured))
        {
            var name = jog.Profile.Midi.OutputDeviceName;
            if (!_midiChoicesByName.TryGetValue(name, out var choice))
            {
                choice = new MidiPortChoice(name, $"{name} (not present)", false);
                _midiChoicesByName[name] = choice;
                MidiPortChoices.Add(choice);
            }
            else if (!choice.IsAvailable)
            {
                choice.DisplayName = $"{name} (not present)";
            }
        }

        for (var i = MidiPortChoices.Count - 1; i >= 0; i--)
        {
            var choice = MidiPortChoices[i];
            if (!keep.Contains(choice.Name))
            {
                MidiPortChoices.RemoveAt(i);
                _midiChoicesByName.Remove(choice.Name);
            }
        }

        MidiPortSummary = FormatPortSummary(devices.Count);
    }

    private void UpdateAssignmentWarning()
    {
        var warnings = new List<string>();

        if (Left.Profile.HasDevice &&
            Right.Profile.HasDevice &&
            string.Equals(Left.Profile.DevicePath, Right.Profile.DevicePath, StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add("Both jog wheels are assigned to the same mouse. They will receive identical movement.");
        }

        foreach (var jog in _jogList.Where(j => j.Profile.HasDevice))
        {
            var online = Devices.Any(d => string.Equals(d.Path, jog.Profile.DevicePath, StringComparison.OrdinalIgnoreCase));
            if (!online)
            {
                warnings.Add($"{jog.NameOrFallback}: the assigned mouse is offline. Reconnect it or reselect a device.");
            }
        }

        AssignmentWarning = string.Join(" ", warnings);
    }

    private void UiTick()
    {
        if (_disposed)
        {
            return;
        }

        var now = Stopwatch.GetTimestamp();
        var elapsed = Math.Max(0.001, Stopwatch.GetElapsedTime(_lastUiTimestamp, now).TotalSeconds);
        _lastUiTimestamp = now;

        DrainLogs();
        DrainMidiMonitor();

        var rawError = Interlocked.Exchange(ref _pendingRawError, "");
        if (!string.IsNullOrWhiteSpace(rawError))
        {
            LastError = rawError;
            _log.Error(rawError);
        }

        var midiStatus = Interlocked.Exchange(ref _pendingMidiStatus, "");
        if (!string.IsNullOrWhiteSpace(midiStatus) && !string.Equals(midiStatus, MidiStatusText, StringComparison.Ordinal))
        {
            MidiStatusText = midiStatus;
            _log.Info(midiStatus);
        }

        foreach (var device in Devices)
        {
            if (!_activityByPath.TryGetValue(device.Path, out var stats))
            {
                continue;
            }

            var snapshot = stats.Snapshot();
            var delta = Math.Max(0, snapshot.ReportCount - device.ReportCount);
            device.Update(snapshot, delta / elapsed);
        }

        for (var i = 0; i < _jogList.Count; i++)
        {
            var jog = _jogList[i];
            jog.Runtime.Flush(_midi, _isMonitoring && jog.Profile.Enabled);

            var snapshot = jog.Runtime.Snapshot();
            var deviceItem = string.IsNullOrWhiteSpace(jog.Profile.DevicePath)
                ? null
                : Devices.FirstOrDefault(d => string.Equals(d.Path, jog.Profile.DevicePath, StringComparison.OrdinalIgnoreCase));
            DeviceActivitySnapshot? activity = null;
            var reportRate = 0.0;
            if (deviceItem is not null)
            {
                if (_activityByPath.TryGetValue(deviceItem.Path, out var stats))
                {
                    activity = stats.Snapshot();
                }

                reportRate = deviceItem.ReportRate;
            }

            var messageDelta = Math.Max(0, snapshot.MidiMessages - _lastMessageCounts[i]);
            _lastMessageCounts[i] = snapshot.MidiMessages;
            var messageRate = messageDelta / elapsed;

            jog.UpdateFromRuntime(
                snapshot,
                activity,
                deviceItem?.DisplayName,
                deviceItem is not null,
                reportRate,
                messageRate);
        }

        CalibrationPage.Update(GetActiveCalibrationSnapshot());
        ActiveMidiPortsText = FormatActivePorts();
    }

    private void DrainLogs()
    {
        var entries = _log.Drain(80);
        if (entries.Count == 0)
        {
            return;
        }

        foreach (var entry in entries)
        {
            LogEntries.Insert(0, entry);
        }

        while (LogEntries.Count > 1000)
        {
            LogEntries.RemoveAt(LogEntries.Count - 1);
        }
    }

    private void DrainMidiMonitor()
    {
        var count = 0;
        while (count < 150 && _pendingMidi.TryDequeue(out var message))
        {
            MidiMonitor.Insert(0, message);
            count++;
        }

        while (MidiMonitor.Count > 400)
        {
            MidiMonitor.RemoveAt(MidiMonitor.Count - 1);
        }
    }

    private void OnMidiMessageSent(MidiMessageEvent message)
    {
        _pendingMidi.Enqueue(message);
    }

    private void OnMidiStatusChanged(string status)
    {
        Interlocked.Exchange(ref _pendingMidiStatus, status);
    }

    private void OnRawInputError(string message)
    {
        Interlocked.Exchange(ref _pendingRawError, message);
    }

    private string FormatActivePorts()
    {
        var configured = _jogList
            .Where(j => j.Profile.Midi.IsConfigured)
            .Select(j => j.Profile.Midi.OutputDeviceName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (configured.Count == 0)
        {
            return "0 active";
        }

        var open = configured.Count(name => _midi.IsPortOpen(name));
        return $"{open}/{configured.Count} active";
    }

    private static string FormatPortSummary(int count) => count == 1 ? "1 port available" : $"{count} ports available";

    private static string DeviceChoiceLabel(DeviceItemViewModel device)
    {
        return $"{device.DisplayName}  ·  {device.VendorProduct}  ·  …{Tail(device.Path)}";
    }

    private static string Tail(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "unknown";
        }

        return text.Length <= 14 ? text : text[^14..];
    }

    private void ImportProfiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import ZENITH profiles",
            Filter = "ZENITH profile (*.json)|*.json|All files (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var imported = _profileStore.Import(dialog.FileName);
            for (var i = 0; i < _jogList.Count && i < imported.Count; i++)
            {
                _jogList[i].Profile.CopyFrom(imported[i]);
                _jogList[i].Runtime.ResetCounters();
                _lastMessageCounts[i] = 0;
            }

            _midi.CloseAll();
            RebuildMidiPortChoices();
            RefreshDeviceChoices();
            UpdateAssignmentWarning();
            SaveProfiles();
            LastError = "";
            _log.Info($"Imported profiles from {dialog.FileName}.");
            OnPropertyChanged(nameof(AssignedCountText));
        }
        catch (Exception ex)
        {
            LastError = $"Profile import failed: {ex.Message}";
            _log.Error(LastError);
        }
    }

    private void ExportProfiles()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export ZENITH profiles",
            Filter = "ZENITH profile (*.json)|*.json|All files (*.*)|*.*",
            FileName = "zenith-profiles.json",
            AddExtension = true,
            DefaultExt = ".json"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            _profileStore.Export(dialog.FileName, _jogList.Select(j => j.Profile));
            LastError = "";
            _log.Info($"Profiles exported to {dialog.FileName}.");
        }
        catch (Exception ex)
        {
            LastError = $"Profile export failed: {ex.Message}";
            _log.Error(LastError);
        }
    }

    private void OpenProfileFolder()
    {
        try
        {
            var directory = Path.GetDirectoryName(_profileStore.ProfileFilePath);
            if (string.IsNullOrWhiteSpace(directory))
            {
                return;
            }

            Directory.CreateDirectory(directory);
            if (File.Exists(_profileStore.ProfileFilePath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_profileStore.ProfileFilePath}\"")
                {
                    UseShellExecute = true
                });
            }
            else
            {
                Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            LastError = $"Could not open profile folder: {ex.Message}";
            _log.Error(LastError);
        }
    }
}
