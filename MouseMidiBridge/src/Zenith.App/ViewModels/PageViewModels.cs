using System.Windows.Input;
using Zenith.Core.Common;

namespace Zenith.App.ViewModels;

public sealed class NavigationItemViewModel : ObservableObject
{
    private bool _isSelected;

    public NavigationItemViewModel(string key, string label, string glyph, ICommand command)
    {
        Key = key;
        Label = label;
        Glyph = glyph;
        Command = command;
    }

    public string Key { get; }
    public string Label { get; }
    public string Glyph { get; }
    public ICommand Command { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

/// <summary>
/// Single workspace for both decks: assignment, calibration and feel.
/// </summary>
public sealed class JogsViewModel
{
    public JogsViewModel(MainViewModel owner)
    {
        Owner = owner;
        RefreshDevicesCommand = new RelayCommand(owner.RefreshDevices);
        SaveCommand = new RelayCommand(owner.SaveProfiles);
        ToggleCalibrationCommand = new RelayCommand(() => Calibration.IsOpen = !Calibration.IsOpen);
    }

    public MainViewModel Owner { get; }
    public JogWheelViewModel Left => Owner.Left;
    public JogWheelViewModel Right => Owner.Right;
    public CalibrationViewModel Calibration => Owner.CalibrationPage;
    public IReadOnlyList<AxisOption> Axes => OptionCatalog.Axes;
    public IReadOnlyList<ResponseCurveOption> ResponseCurves => OptionCatalog.ResponseCurves;
    public RelayCommand RefreshDevicesCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand ToggleCalibrationCommand { get; }
}

/// <summary>
/// Single workspace for MIDI routing, monitoring and diagnostics.
/// </summary>
public sealed class OutputViewModel
{
    public OutputViewModel(MainViewModel owner)
    {
        Owner = owner;
        RefreshPortsCommand = new RelayCommand(owner.RefreshMidiPorts);
        SaveCommand = new RelayCommand(owner.SaveProfiles);
        StartMonitoringCommand = new RelayCommand(() => owner.SetMonitoring(true));
        StopMonitoringCommand = new RelayCommand(() => owner.SetMonitoring(false));
        ResetCountersCommand = new RelayCommand(owner.ResetCounters);
        ClearMonitorCommand = new RelayCommand(owner.ClearMidiMonitor);
        ClearLogsCommand = new RelayCommand(owner.ClearLogs);
    }

    public MainViewModel Owner { get; }
    public JogWheelViewModel Left => Owner.Left;
    public JogWheelViewModel Right => Owner.Right;
    public IReadOnlyList<MidiModeOption> MidiModes => OptionCatalog.MidiModes;
    public IReadOnlyList<RelativeEncodingOption> RelativeEncodings => OptionCatalog.RelativeEncodings;
    public RelayCommand RefreshPortsCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand StartMonitoringCommand { get; }
    public RelayCommand StopMonitoringCommand { get; }
    public RelayCommand ResetCountersCommand { get; }
    public RelayCommand ClearMonitorCommand { get; }
    public RelayCommand ClearLogsCommand { get; }
}

public sealed class SetupGuideViewModel
{
    public SetupGuideViewModel(MainViewModel owner)
    {
        Owner = owner;
    }

    public MainViewModel Owner { get; }
}
