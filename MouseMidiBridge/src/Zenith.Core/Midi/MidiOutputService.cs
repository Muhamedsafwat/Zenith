using System.Text;

namespace Zenith.Core.Midi;

public sealed record MidiOutputDevice(int Index, string Name, string Technology)
{
    public string DisplayName => $"{Name}  [{Technology}]";
}

public sealed record MidiMessageEvent(
    DateTimeOffset Timestamp,
    string DeviceName,
    uint Message,
    string Description,
    int Data1,
    int Data2)
{
    public string Hex => $"0x{Message:X6}";
    public string TimeText => Timestamp.ToString("HH:mm:ss.fff");
}

/// <summary>
/// WinMM-based MIDI output. loopMIDI and other virtual MIDI drivers expose
/// ordinary Windows MIDI output ports, so no proprietary SDK is required.
/// </summary>
public sealed class MidiOutputService : IDisposable
{
    private const uint MmsyserrNoerror = 0;
    private const uint CallbackNull = 0;

    private readonly object _sync = new();
    private readonly Dictionary<string, OpenPort> _openPorts = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<MidiOutputDevice> _devices = new();
    private string _lastStatus = "";
    private bool _disposed;

    public event Action<MidiMessageEvent>? MessageSent;
    public event Action<string>? StatusChanged;

    public MidiOutputService()
    {
        RefreshDevices();
    }

    public IReadOnlyList<MidiOutputDevice> Devices
    {
        get
        {
            lock (_sync)
            {
                return _devices.ToArray();
            }
        }
    }

    public string LastStatus
    {
        get
        {
            lock (_sync)
            {
                return _lastStatus;
            }
        }
    }

    public void RefreshDevices()
    {
        lock (_sync)
        {
            _devices.Clear();
            var count = NativeMethods.midiOutGetNumDevs();
            for (var i = 0u; i < count; i++)
            {
                var result = NativeMethods.midiOutGetDevCaps(
                    new UIntPtr(i),
                    out var caps,
                    (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MIDIOUTCAPS>());

                if (result != MmsyserrNoerror)
                {
                    continue;
                }

                var name = (caps.szPname ?? "").TrimEnd('\0').Trim();
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = $"MIDI Output {i}";
                }

                _devices.Add(new MidiOutputDevice((int)i, name, TechnologyName(caps.wTechnology)));
            }

            SetStatusLocked(_devices.Count == 0
                ? "No MIDI output ports found. Install a virtual MIDI driver such as loopMIDI."
                : $"{_devices.Count} MIDI output port(s) available.");
        }
    }

    public bool IsPortOpen(string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            return false;
        }

        lock (_sync)
        {
            return _openPorts.TryGetValue(deviceName.Trim(), out var port) && port.Handle != IntPtr.Zero;
        }
    }

    public bool SendCc(string? deviceName, int channel, int ccNumber, int value, string? description = null)
    {
        channel = Math.Clamp(channel, 1, 16);
        ccNumber = Math.Clamp(ccNumber, 0, 127);
        value = Math.Clamp(value, 0, 127);
        var status = 0xB0 | (channel - 1);
        var message = (uint)(status | (ccNumber << 8) | (value << 16));
        var text = description ?? $"CC ch{channel} #{ccNumber} = {value}";
        return SendRaw(deviceName, message, text, ccNumber, value);
    }

    public bool SendPitchBend(string? deviceName, int channel, int value14, string? description = null)
    {
        channel = Math.Clamp(channel, 1, 16);
        value14 = Math.Clamp(value14, 0, 16383);
        var status = 0xE0 | (channel - 1);
        var lsb = value14 & 0x7F;
        var msb = (value14 >> 7) & 0x7F;
        var message = (uint)(status | (lsb << 8) | (msb << 16));
        var text = description ?? $"Pitch Bend ch{channel} = {value14} (center 8192)";
        return SendRaw(deviceName, message, text, value14 & 0x7F, value14 >> 7);
    }

    public bool SendRaw(string? deviceName, uint message, string description, int data1 = 0, int data2 = 0)
    {
        if (_disposed || string.IsNullOrWhiteSpace(deviceName))
        {
            return false;
        }

        var key = deviceName.Trim();
        OpenPort? port;

        lock (_sync)
        {
            if (!_openPorts.TryGetValue(key, out port))
            {
                port = TryOpenPortLocked(key);
                if (port is null)
                {
                    return false;
                }

                _openPorts[key] = port;
            }
        }

        uint result;
        lock (port.Sync)
        {
            result = NativeMethods.midiOutShortMsg(port.Handle, message);
        }

        if (result != MmsyserrNoerror)
        {
            RemovePort(key, $"MIDI send failed on '{key}': {GetErrorText(result)}");
            return false;
        }

        RaiseMessageSent(new MidiMessageEvent(
            DateTimeOffset.Now,
            key,
            message,
            description,
            data1,
            data2));
        return true;
    }

    public void CloseAll()
    {
        List<OpenPort> ports;
        lock (_sync)
        {
            ports = _openPorts.Values.ToList();
            _openPorts.Clear();
        }

        foreach (var port in ports)
        {
            lock (port.Sync)
            {
                if (port.Handle != IntPtr.Zero)
                {
                    NativeMethods.midiOutClose(port.Handle);
                    port.Handle = IntPtr.Zero;
                }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseAll();
    }

    private OpenPort? TryOpenPortLocked(string key)
    {
        var device = _devices.FirstOrDefault(d =>
            string.Equals(d.Name, key, StringComparison.OrdinalIgnoreCase));
        if (device is null)
        {
            SetStatusLocked($"MIDI port '{key}' is not present. Refresh the port list or reconnect the virtual MIDI device.");
            return null;
        }

        var result = NativeMethods.midiOutOpen(
            out var handle,
            (uint)device.Index,
            IntPtr.Zero,
            IntPtr.Zero,
            CallbackNull);

        if (result != MmsyserrNoerror)
        {
            SetStatusLocked($"Could not open MIDI port '{key}': {GetErrorText(result)}");
            return null;
        }

        SetStatusLocked($"MIDI port opened: {key}");
        return new OpenPort(key, device.Index, handle);
    }

    private void RemovePort(string key, string status)
    {
        OpenPort? port;
        lock (_sync)
        {
            if (!_openPorts.TryGetValue(key, out port))
            {
                SetStatusLocked(status);
                return;
            }

            _openPorts.Remove(key);
            SetStatusLocked(status);
        }

        lock (port.Sync)
        {
            if (port.Handle != IntPtr.Zero)
            {
                NativeMethods.midiOutClose(port.Handle);
                port.Handle = IntPtr.Zero;
            }
        }
    }

    private void SetStatusLocked(string status)
    {
        if (string.Equals(_lastStatus, status, StringComparison.Ordinal))
        {
            return;
        }

        _lastStatus = status;
        // The event is raised outside the lock by the public caller where possible.
        // StatusChanged handlers must marshal to their UI thread.
        StatusChanged?.Invoke(status);
    }

    private void RaiseMessageSent(MidiMessageEvent message)
    {
        MessageSent?.Invoke(message);
    }

    private static string TechnologyName(ushort technology)
    {
        return technology switch
        {
            1 => "MIDI port",
            2 => "Synth",
            3 => "Square-wave synth",
            4 => "FM synth",
            5 => "MIDI mapper",
            6 => "Wavetable synth",
            7 => "Software synth",
            _ => "MIDI output"
        };
    }

    private static string GetErrorText(uint error)
    {
        var builder = new StringBuilder(256);
        var result = NativeMethods.midiOutGetErrorText(error, builder, (uint)builder.Capacity);
        return result == MmsyserrNoerror ? builder.ToString().TrimEnd('\0') : $"WinMM error {error}";
    }

    private sealed class OpenPort(string name, int index, IntPtr handle)
    {
        public string Name { get; } = name;
        public int Index { get; } = index;
        public IntPtr Handle { get; set; } = handle;
        public object Sync { get; } = new();
    }
}
