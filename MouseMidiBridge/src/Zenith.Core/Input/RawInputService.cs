using System.Diagnostics;
using System.Runtime.InteropServices;
using Zenith.Core.Models;

namespace Zenith.Core.Input;

/// <summary>
/// Owns a hidden message-only window on a dedicated raw-input thread.
/// WM_INPUT processing never touches WPF, so high-frequency reports cannot be
/// throttled by UI rendering. UI consumers receive data through events and must
/// marshal only their own display updates.
/// </summary>
public sealed class RawInputService : IDisposable
{
    private readonly string _windowClassName = "ZenithRawInputMessageWindow_" + Guid.NewGuid().ToString("N");
    private const int MouseMoveAbsolute = 0x01;
    private const int WmAppRefreshDevices = 0x8001;

    private readonly object _lifecycleSync = new();
    private readonly object _deviceSync = new();
    private readonly ManualResetEventSlim _ready = new(false);
    private readonly Dictionary<IntPtr, RawMouseDevice> _devicesByHandle = new();
    private Thread? _thread;
    private NativeMethods.WndProc? _windowProc;
    private IntPtr _windowHandle;
    private IntPtr _inputBuffer;
    private uint _inputBufferSize;
    private volatile bool _isRunning;
    private volatile bool _disposed;
    private string _lastError = "";

    public event Action<RawMouseEvent>? InputReceived;
    public event Action<IReadOnlyList<RawMouseDevice>>? DevicesChanged;
    public event Action<string>? Error;

    public bool IsRunning => _isRunning;
    public string LastError => _lastError;

    public bool Start()
    {
        lock (_lifecycleSync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_thread is not null)
            {
                return _isRunning;
            }

            _ready.Reset();
            _lastError = "";
            _thread = new Thread(RawInputThreadMain)
            {
                IsBackground = true,
                Name = "ZENITH Raw Input"
            };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }

        if (!_ready.Wait(TimeSpan.FromSeconds(5)))
        {
            _lastError = "The raw-input thread did not start within 5 seconds.";
            return false;
        }

        return _isRunning;
    }

    public void Stop()
    {
        Thread? thread;
        IntPtr hwnd;

        lock (_lifecycleSync)
        {
            thread = _thread;
            hwnd = _windowHandle;
            _thread = null;
        }

        if (thread is null)
        {
            return;
        }

        try
        {
            if (hwnd != IntPtr.Zero)
            {
                NativeMethods.PostMessage(hwnd, NativeMethods.WmClose, IntPtr.Zero, IntPtr.Zero);
            }

            if (!thread.Join(TimeSpan.FromSeconds(3)))
            {
                ReportError("Raw-input thread did not exit cleanly.");
            }
        }
        finally
        {
            _isRunning = false;
        }
    }

    /// <summary>
    /// Enumerates physical Raw Input mouse devices. Can be called from the UI
    /// thread for a manual refresh; the dictionary is synchronized.
    /// </summary>
    public IReadOnlyList<RawMouseDevice> RefreshDevices()
    {
        var result = new List<RawMouseDevice>();
        uint count = 0;

        var listResult = NativeMethods.GetRawInputDeviceList(
            null,
            ref count,
            (uint)Marshal.SizeOf<NativeMethods.RAWINPUTDEVICELIST>());

        if (listResult == uint.MaxValue || count == 0)
        {
            PublishDevices(result);
            return result;
        }

        var list = new NativeMethods.RAWINPUTDEVICELIST[count];
        listResult = NativeMethods.GetRawInputDeviceList(
            list,
            ref count,
            (uint)Marshal.SizeOf<NativeMethods.RAWINPUTDEVICELIST>());

        if (listResult == uint.MaxValue)
        {
            ReportError($"GetRawInputDeviceList failed (Win32 error {NativeMethods.GetLastError()}).");
            PublishDevices(result);
            return result;
        }

        var map = new Dictionary<IntPtr, RawMouseDevice>();

        for (var i = 0u; i < count; i++)
        {
            var item = list[i];
            if (item.dwType != NativeMethods.RimTypeMouse)
            {
                continue;
            }

            var device = BuildDevice(item.hDevice);
            map[item.hDevice] = device;
            result.Add(device);
        }

        result.Sort((a, b) =>
        {
            var byName = string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
            return byName != 0 ? byName : string.CompareOrdinal(a.DevicePath, b.DevicePath);
        });

        lock (_deviceSync)
        {
            _devicesByHandle.Clear();
            foreach (var pair in map)
            {
                _devicesByHandle[pair.Key] = pair.Value;
            }
        }

        PublishDevices(result);
        return result;
    }

    public IReadOnlyList<RawMouseDevice> GetDeviceSnapshot()
    {
        lock (_deviceSync)
        {
            return _devicesByHandle.Values
                .OrderBy(d => d.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(d => d.DevicePath, StringComparer.Ordinal)
                .ToArray();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();

        if (_inputBuffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_inputBuffer);
            _inputBuffer = IntPtr.Zero;
        }

        _ready.Dispose();
    }

    private void RawInputThreadMain()
    {
        try
        {
            var module = NativeMethods.GetModuleHandle(null);
            _windowProc = WindowProc;

            var windowClass = new NativeMethods.WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEX>(),
                lpfnWndProc = _windowProc,
                hInstance = module,
                lpszClassName = _windowClassName
            };

            var atom = NativeMethods.RegisterClassEx(ref windowClass);
            if (atom == 0)
            {
                _lastError = $"Could not register the raw-input window class (Win32 error {NativeMethods.GetLastError()}).";
                ReportError(_lastError);
                _ready.Set();
                return;
            }

            var hwnd = NativeMethods.CreateWindowEx(
                0,
                _windowClassName,
                "ZENITH Raw Input",
                0,
                0,
                0,
                0,
                0,
                NativeMethods.HwndMessage,
                IntPtr.Zero,
                module,
                IntPtr.Zero);

            if (hwnd == IntPtr.Zero)
            {
                _lastError = $"Could not create the raw-input message window (Win32 error {NativeMethods.GetLastError()}).";
                ReportError(_lastError);
                _ready.Set();
                return;
            }

            _windowHandle = hwnd;

            var rawDevices = new[]
            {
                new NativeMethods.RAWINPUTDEVICE
                {
                    usUsagePage = NativeMethods.HidUsagePageGeneric,
                    usUsage = NativeMethods.HidUsageMouse,
                    dwFlags = NativeMethods.RidevInputSink | NativeMethods.RidevDevNotify,
                    hwndTarget = hwnd
                }
            };

            if (!NativeMethods.RegisterRawInputDevices(
                    rawDevices,
                    1,
                    (uint)Marshal.SizeOf<NativeMethods.RAWINPUTDEVICE>()))
            {
                _lastError = $"RegisterRawInputDevices failed (Win32 error {NativeMethods.GetLastError()}).";
                ReportError(_lastError);
                _ready.Set();
                NativeMethods.DestroyWindow(hwnd);
                _windowHandle = IntPtr.Zero;
                return;
            }

            _isRunning = true;
            _lastError = "";
            RefreshDevices();
            _ready.Set();

            while (true)
            {
                var messageResult = NativeMethods.GetMessage(out var message, IntPtr.Zero, 0, 0);
                if (messageResult <= 0)
                {
                    break;
                }

                NativeMethods.TranslateMessage(ref message);
                NativeMethods.DispatchMessage(ref message);
            }
        }
        catch (Exception ex)
        {
            _lastError = $"Raw-input thread failure: {ex.Message}";
            ReportError(_lastError);
            _ready.Set();
        }
        finally
        {
            _isRunning = false;
            _windowHandle = IntPtr.Zero;

            if (_inputBuffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_inputBuffer);
                _inputBuffer = IntPtr.Zero;
                _inputBufferSize = 0;
            }

            NativeMethods.UnregisterClass(_windowClassName, NativeMethods.GetModuleHandle(null));
            _windowProc = null;
        }
    }

    private IntPtr WindowProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            switch (message)
            {
                case NativeMethods.WmInput:
                    ProcessRawInput(lParam);
                    return NativeMethods.DefWindowProc(hwnd, message, wParam, lParam);

                case NativeMethods.WmInputDeviceChange:
                    RefreshDevices();
                    return NativeMethods.DefWindowProc(hwnd, message, wParam, lParam);

                case WmAppRefreshDevices:
                    RefreshDevices();
                    return IntPtr.Zero;

                case NativeMethods.WmClose:
                    NativeMethods.DestroyWindow(hwnd);
                    NativeMethods.PostQuitMessage(0);
                    return IntPtr.Zero;
            }
        }
        catch (Exception ex)
        {
            ReportError($"Raw-input message handling error: {ex.Message}");
        }

        return NativeMethods.DefWindowProc(hwnd, message, wParam, lParam);
    }

    private void ProcessRawInput(IntPtr rawInputHandle)
    {
        var headerSize = (uint)Marshal.SizeOf<NativeMethods.RAWINPUTHEADER>();
        uint size = 0;
        NativeMethods.GetRawInputData(rawInputHandle, NativeMethods.RidInput, IntPtr.Zero, ref size, headerSize);

        if (size == 0)
        {
            return;
        }

        if (size > _inputBufferSize)
        {
            if (_inputBuffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_inputBuffer);
            }

            _inputBuffer = Marshal.AllocHGlobal((int)size);
            _inputBufferSize = size;
        }

        var copied = NativeMethods.GetRawInputData(
            rawInputHandle,
            NativeMethods.RidInput,
            _inputBuffer,
            ref size,
            headerSize);

        if (copied == uint.MaxValue || copied == 0)
        {
            return;
        }

        var header = Marshal.PtrToStructure<NativeMethods.RAWINPUTHEADER>(_inputBuffer);
        if (header.dwType != NativeMethods.RimTypeMouse)
        {
            return;
        }

        var mouse = Marshal.PtrToStructure<NativeMethods.RAWMOUSE>(
            IntPtr.Add(_inputBuffer, (int)headerSize));

        if ((mouse.usFlags & MouseMoveAbsolute) != 0)
        {
            // Absolute pointing devices (touch screens, tablets) do not provide
            // the relative quadrature-like reports needed for wheel calibration.
            return;
        }

        if (mouse.lLastX == 0 && mouse.lLastY == 0)
        {
            return;
        }

        RawMouseDevice? device;
        lock (_deviceSync)
        {
            _devicesByHandle.TryGetValue(header.hDevice, out device);
        }

        if (device is null)
        {
            device = BuildDevice(header.hDevice);
            lock (_deviceSync)
            {
                _devicesByHandle[header.hDevice] = device;
            }
        }

        InputReceived?.Invoke(new RawMouseEvent(
            header.hDevice,
            device.DevicePath,
            mouse.lLastX,
            mouse.lLastY,
            Stopwatch.GetTimestamp()));
    }

    private RawMouseDevice BuildDevice(IntPtr handle)
    {
        var path = GetDevicePath(handle);
        var properties = DevicePropertyReader.Read(path);
        var (vendorId, productId) = DevicePropertyReader.ParseUsbIds(path);

        var info = new NativeMethods.RID_DEVICE_INFO
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.RID_DEVICE_INFO>()
        };
        var infoSize = info.cbSize;

        var infoResult = NativeMethods.GetRawInputDeviceInfo(
            handle,
            NativeMethods.RidiDeviceInfo,
            ref info,
            ref infoSize);

        var hasInfo = infoResult != uint.MaxValue;

        if (vendorId == 0 && productId == 0 && hasInfo)
        {
            vendorId = (int)info.hid.dwVendorId;
            productId = (int)info.hid.dwProductId;
        }

        var displayName = DevicePropertyReader.BuildDisplayName(path, properties);
        var productName = string.IsNullOrWhiteSpace(properties.FriendlyName)
            ? properties.Description
            : properties.FriendlyName;

        return new RawMouseDevice
        {
            DeviceHandle = handle,
            DevicePath = path,
            DisplayName = displayName,
            Manufacturer = properties.Manufacturer,
            ProductName = productName,
            DeviceDescription = properties.Description,
            VendorId = vendorId,
            ProductId = productId,
            ButtonCount = hasInfo ? (int)info.mouse.dwNumberOfButtons : 0,
            SampleRate = hasInfo ? (int)info.mouse.dwSampleRate : 0,
            HasHorizontalWheel = hasInfo && info.mouse.fHasHorizontalWheel != 0
        };
    }

    private static string GetDevicePath(IntPtr handle)
    {
        uint size = 0;
        var result = NativeMethods.GetRawInputDeviceInfo(
            handle,
            NativeMethods.RidiDeviceName,
            IntPtr.Zero,
            ref size);

        if (result == uint.MaxValue || size == 0)
        {
            return "";
        }

        var buffer = Marshal.AllocHGlobal((int)size * sizeof(char));
        try
        {
            result = NativeMethods.GetRawInputDeviceInfo(
                handle,
                NativeMethods.RidiDeviceName,
                buffer,
                ref size);

            if (result == uint.MaxValue)
            {
                return "";
            }

            return (Marshal.PtrToStringUni(buffer, (int)result) ?? "").TrimEnd('\0').Trim();
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private void PublishDevices(IReadOnlyList<RawMouseDevice> devices)
    {
        DevicesChanged?.Invoke(devices);
    }

    private void ReportError(string message)
    {
        _lastError = message;
        Error?.Invoke(message);
    }
}
