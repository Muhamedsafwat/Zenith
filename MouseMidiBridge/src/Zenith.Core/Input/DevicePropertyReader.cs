using System.Globalization;
using System.Text;

namespace Zenith.Core.Input;

internal sealed record DeviceProperties(string FriendlyName, string Manufacturer, string Description);

internal static class DevicePropertyReader
{
    private const uint DevPropTypeString = 0x00000012;
    private const int CrSuccess = 0;
    private const int CrBufferSmall = 26;

    private static readonly Guid DevicePropertyGuid = new("a45c254e-df1c-4efd-8020-67d146a850e0");
    private static readonly NativeMethods.DEVPROPKEY FriendlyNameKey = new() { fmtid = DevicePropertyGuid, pid = 14 };
    private static readonly NativeMethods.DEVPROPKEY ManufacturerKey = new() { fmtid = DevicePropertyGuid, pid = 13 };
    private static readonly NativeMethods.DEVPROPKEY DescriptionKey = new() { fmtid = DevicePropertyGuid, pid = 2 };

    public static DeviceProperties Read(string devicePath)
    {
        if (string.IsNullOrWhiteSpace(devicePath))
        {
            return new DeviceProperties("", "", "");
        }

        return new DeviceProperties(
            GetString(devicePath, FriendlyNameKey),
            GetString(devicePath, ManufacturerKey),
            GetString(devicePath, DescriptionKey));
    }

    public static (int VendorId, int ProductId) ParseUsbIds(string devicePath)
    {
        if (string.IsNullOrWhiteSpace(devicePath))
        {
            return (0, 0);
        }

        var vendor = ParseHexAfter(devicePath, "VID_");
        var product = ParseHexAfter(devicePath, "PID_");
        return (vendor, product);
    }

    public static string BuildDisplayName(string devicePath, DeviceProperties properties)
    {
        if (!string.IsNullOrWhiteSpace(properties.FriendlyName))
        {
            return properties.FriendlyName.Trim();
        }

        if (!string.IsNullOrWhiteSpace(properties.Description))
        {
            return properties.Description.Trim();
        }

        if (!string.IsNullOrWhiteSpace(devicePath))
        {
            var last = devicePath.Split('#', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            if (!string.IsNullOrWhiteSpace(last))
            {
                return last.Replace('_', ' ');
            }
        }

        return "Unnamed mouse";
    }

    private static int ParseHexAfter(string text, string marker)
    {
        var index = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return 0;
        }

        var start = index + marker.Length;
        var length = 0;
        while (start + length < text.Length && length < 4 && Uri.IsHexDigit(text[start + length]))
        {
            length++;
        }

        return length == 4 && int.TryParse(text.AsSpan(start, length), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0;
    }

    private static string GetString(string devicePath, NativeMethods.DEVPROPKEY key)
    {
        try
        {
            uint size = 0;
            var result = NativeMethods.CM_Get_Device_Interface_Property(
                devicePath,
                ref key,
                out var propertyType,
                null,
                ref size,
                0);

            if (result != CrSuccess && result != CrBufferSmall)
            {
                return "";
            }

            if (propertyType != DevPropTypeString || size == 0 || size > 64 * 1024)
            {
                return "";
            }

            var buffer = new byte[size];
            result = NativeMethods.CM_Get_Device_Interface_Property(
                devicePath,
                ref key,
                out propertyType,
                buffer,
                ref size,
                0);

            if (result != CrSuccess)
            {
                return "";
            }

            var value = Encoding.Unicode.GetString(buffer, 0, (int)Math.Min(size, (uint)buffer.Length));
            return value.TrimEnd('\0').Trim();
        }
        catch
        {
            return "";
        }
    }
}
