using System.Diagnostics;
using Zenith.Core.Common;
using Zenith.Core.Diagnostics;
using Zenith.Core.Models;

namespace Zenith.App.ViewModels;

public sealed class DeviceItemViewModel : ObservableObject
{
    private readonly DeviceActivityStats _stats;
    private DeviceActivitySnapshot _snapshot;
    private double _reportRate;
    private bool _isAssignedLeft;
    private bool _isAssignedRight;
    private bool _isRecentlyActive;

    public DeviceItemViewModel(RawMouseDevice device, DeviceActivityStats stats, bool assignedLeft, bool assignedRight)
    {
        Device = device;
        _stats = stats;
        _snapshot = stats.Snapshot();
        _isAssignedLeft = assignedLeft;
        _isAssignedRight = assignedRight;
    }

    public RawMouseDevice Device { get; }
    public string DevicePath => Device.DevicePath;
    public string Path => Device.DevicePath;
    public string DisplayName => Device.DisplayName;
    public string Manufacturer => string.IsNullOrWhiteSpace(Device.Manufacturer) ? "Unknown manufacturer" : Device.Manufacturer;
    public string ProductName => string.IsNullOrWhiteSpace(Device.ProductName) ? Device.DisplayName : Device.ProductName;
    public string VendorProduct => Device.VendorProduct;
    public string ShortPath => Device.ShortPath;
    public string HandleText => Device.HandleText;
    public int ButtonCount => Device.ButtonCount;
    public string ButtonCountText => Device.ButtonCount > 0 ? Device.ButtonCount.ToString() : "Unknown";
    public string SampleRateText => Device.SampleRate > 0 ? $"{Device.SampleRate} Hz" : "Unknown";
    public string HorizontalWheelText => Device.HasHorizontalWheel ? "Yes" : "No";
    public string StatusText => "ONLINE";
    public long ReportCount => _snapshot.ReportCount;

    public string AssignmentText
    {
        get
        {
            if (_isAssignedLeft && _isAssignedRight)
            {
                return "ASSIGNED TO A + B";
            }

            if (_isAssignedLeft)
            {
                return "ASSIGNED TO A";
            }

            if (_isAssignedRight)
            {
                return "ASSIGNED TO B";
            }

            return "UNASSIGNED";
        }
    }

    public bool IsAssigned => _isAssignedLeft || _isAssignedRight;
    public bool IsAssignedLeft => _isAssignedLeft;
    public bool IsAssignedRight => _isAssignedRight;
    public bool IsRecentlyActive => _isRecentlyActive;

    public string LastXText => FormatSigned(_snapshot.LastX);
    public string LastYText => FormatSigned(_snapshot.LastY);
    public string TotalXText => _snapshot.TotalX.ToString("N0");
    public string TotalYText => _snapshot.TotalY.ToString("N0");
    public string ReportCountText => _snapshot.ReportCount.ToString("N0");
    public string ReportRateText => $"{_reportRate:N0}/s";
    public double ReportRate => _reportRate;

    public void SetAssignments(bool left, bool right)
    {
        if (_isAssignedLeft == left && _isAssignedRight == right)
        {
            return;
        }

        _isAssignedLeft = left;
        _isAssignedRight = right;
        OnPropertyChanged(nameof(IsAssignedLeft));
        OnPropertyChanged(nameof(IsAssignedRight));
        OnPropertyChanged(nameof(IsAssigned));
        OnPropertyChanged(nameof(AssignmentText));
    }

    public void Update(DeviceActivitySnapshot snapshot, double reportRate)
    {
        _snapshot = snapshot;
        _reportRate = reportRate;
        _isRecentlyActive = snapshot.LastTimestampTicks != 0 &&
                            Stopwatch.GetElapsedTime(snapshot.LastTimestampTicks, Stopwatch.GetTimestamp()).TotalMilliseconds < 500;

        OnPropertyChanged(nameof(LastXText));
        OnPropertyChanged(nameof(LastYText));
        OnPropertyChanged(nameof(TotalXText));
        OnPropertyChanged(nameof(TotalYText));
        OnPropertyChanged(nameof(ReportCountText));
        OnPropertyChanged(nameof(ReportRateText));
        OnPropertyChanged(nameof(ReportCount));
        OnPropertyChanged(nameof(IsRecentlyActive));
    }

    private static string FormatSigned(int value)
    {
        return value == 0 ? "0" : value.ToString("+#;-#;0");
    }
}
