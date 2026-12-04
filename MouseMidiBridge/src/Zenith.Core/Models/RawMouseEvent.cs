namespace Zenith.Core.Models;

/// <summary>
/// One relative movement report from a specific raw input device.
/// </summary>
public readonly record struct RawMouseEvent(
    IntPtr DeviceHandle,
    string DevicePath,
    int DeltaX,
    int DeltaY,
    long TimestampTicks);
