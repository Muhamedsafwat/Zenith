namespace Zenith.Core.Models;

/// <summary>
/// A physical mouse as exposed by the Windows Raw Input API.
/// DevicePath is the stable identity used by profiles. DeviceHandle is only valid
/// for the current Windows session and is intentionally not persisted.
/// </summary>
public sealed record RawMouseDevice
{
    public required IntPtr DeviceHandle { get; init; }
    public required string DevicePath { get; init; }
    public required string DisplayName { get; init; }
    public string Manufacturer { get; init; } = "";
    public string ProductName { get; init; } = "";
    public string DeviceDescription { get; init; } = "";
    public int VendorId { get; init; }
    public int ProductId { get; init; }
    public int ButtonCount { get; init; }
    public int SampleRate { get; init; }
    public bool HasHorizontalWheel { get; init; }
    public bool IsConnected { get; init; } = true;

    public string VendorProduct
    {
        get
        {
            if (VendorId == 0 && ProductId == 0)
            {
                return "VID/PID unavailable";
            }

            return $"VID_{VendorId:X4} / PID_{ProductId:X4}";
        }
    }

    public string ShortPath
    {
        get
        {
            if (string.IsNullOrWhiteSpace(DevicePath))
            {
                return "No device path";
            }

            return DevicePath.Length <= 52
                ? DevicePath
                : "..." + DevicePath[^49..];
        }
    }

    public string HandleText => $"0x{DeviceHandle.ToInt64():X}";
}
