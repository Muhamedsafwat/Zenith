using System.Diagnostics;
using Zenith.Core.Midi;
using Zenith.Core.Models;

namespace Zenith.Core.Processing;

public readonly record struct JogRuntimeSnapshot(
    long TotalRawCounts,
    double TotalRotationDegrees,
    double DisplayAngle,
    double InstantaneousRpm,
    long InputReports,
    long MidiMessages,
    double LastLatencyMs,
    string LastMidiDescription,
    int LastRawAxisCounts);

/// <summary>
/// Per-jog runtime: owns response processing, MIDI encoding, accumulated
/// rotation, and diagnostic counters. Process() is called on the raw-input
/// thread; Flush() is called by the UI timer for pitch-bend return and any
/// rate-limited carry-over.
/// </summary>
public sealed class JogRuntime
{
    private readonly JogWheelProfile _profile;
    private readonly JogWheelProcessor _processor;
    private readonly object _outputSync = new();
    private double _ccResidual;
    private double _pitchBendPosition = 8192;
    private double _pendingOutputUnits;
    private double _pitchBendResidualUnits;
    private long _lastMidiTimestamp;
    private long _lastPitchUpdateTimestamp;
    private long _totalRawCounts;
    private long _inputReports;
    private long _midiMessages;
    private double _displayAngle;
    private double _lastLatencyMs;
    private double _lastRpm;
    private string _lastMidiDescription = "";
    private int _lastRawAxisCounts;

    public JogRuntime(JogWheelProfile profile)
    {
        _profile = profile;
        _processor = new JogWheelProcessor(profile);
        _lastPitchUpdateTimestamp = Stopwatch.GetTimestamp();
        _lastMidiTimestamp = Stopwatch.GetTimestamp();
    }

    public JogWheelProfile Profile => _profile;

    public void Process(RawMouseEvent rawEvent, MidiOutputService midi, bool allowMidiOutput)
    {
        var result = _processor.Process(rawEvent.DeltaX, rawEvent.DeltaY, rawEvent.TimestampTicks);
        if (!result.Accepted)
        {
            return;
        }

        Interlocked.Add(ref _totalRawCounts, Math.Abs((long)result.RawAxisCounts));
        Interlocked.Increment(ref _inputReports);
        Interlocked.Exchange(ref _lastRawAxisCounts, result.RawAxisCounts);
        Volatile.Write(ref _lastRpm, result.InstantaneousRpm);

        lock (_outputSync)
        {
            _displayAngle = NormalizeAngle(_displayAngle + result.RotationDegrees);
            if (!allowMidiOutput)
            {
                return;
            }

            _pendingOutputUnits += result.OutputUnits;

            if (!CanEmitNow(rawEvent.TimestampTicks))
            {
                return;
            }

            var messages = EmitPendingLocked(midi);
            if (messages > 0)
            {
                Interlocked.Add(ref _midiMessages, messages);
                var latency = Stopwatch.GetElapsedTime(rawEvent.TimestampTicks, Stopwatch.GetTimestamp()).TotalMilliseconds;
                _lastLatencyMs = _lastLatencyMs <= 0 ? latency : _lastLatencyMs * 0.9 + latency * 0.1;
            }
        }
    }

    /// <summary>
    /// Flushes rate-limited carry-over and implements the optional pitch-bend
    /// spring return. Safe to call from the UI timer.
    /// </summary>
    public void Flush(MidiOutputService midi, bool allowMidiOutput)
    {
        lock (_outputSync)
        {
            var now = Stopwatch.GetTimestamp();
            var emitted = 0;

            if (allowMidiOutput && Math.Abs(_pendingOutputUnits) > 0.001)
            {
                if (CanEmitNow(now))
                {
                    emitted += EmitPendingLocked(midi);
                }
            }

            if (_profile.Midi.Mode == MidiOutputMode.PitchBend && _profile.Midi.PitchBendSpringReturn)
            {
                var elapsed = Stopwatch.GetElapsedTime(_lastPitchUpdateTimestamp, now).TotalSeconds;
                _lastPitchUpdateTimestamp = now;
                if (elapsed > 0 && elapsed < 1.0 && allowMidiOutput)
                {
                    var distance = 8192.0 - _pitchBendPosition;
                    if (Math.Abs(distance) > 0.5)
                    {
                        var step = Math.Sign(distance) * Math.Min(
                            Math.Abs(distance),
                            _profile.Midi.PitchBendReturnUnitsPerSecond * elapsed);
                        var next = _pitchBendPosition + step;
                        if (SendPitchBendLocked(midi, next))
                        {
                            emitted++;
                        }
                    }
                }
            }

            if (emitted > 0)
            {
                Interlocked.Add(ref _midiMessages, emitted);
                _lastMidiDescription = _profile.Midi.Mode == MidiOutputMode.PitchBend
                    ? $"Pitch Bend spring return @ {_pitchBendPosition:F0}"
                    : _lastMidiDescription;
            }
        }
    }

    public void SendTest(MidiOutputService midi, int direction)
    {
        var settings = _profile.Midi;
        if (string.IsNullOrWhiteSpace(settings.OutputDeviceName))
        {
            return;
        }

        if (settings.Mode == MidiOutputMode.CcRelative)
        {
            var delta = Math.Sign(direction) * 10;
            RelativeMidiEncoder.EncodeDelta(delta, settings, (encoded, chunk) =>
            {
                if (midi.SendCc(settings.OutputDeviceName, settings.Channel, settings.CcNumber, encoded,
                        $"TEST jog CC #{settings.CcNumber} delta {chunk:+#;-#;0} (encoded {encoded})"))
                {
                    Interlocked.Increment(ref _midiMessages);
                    _lastMidiDescription = $"TEST CC {encoded}";
                }
            });
        }
        else
        {
            lock (_outputSync)
            {
                var next = Math.Clamp(_pitchBendPosition + direction * 1200.0, 0, 16383);
                if (SendPitchBendLocked(midi, next))
                {
                    Interlocked.Increment(ref _midiMessages);
                }
            }
        }
    }

    /// <summary>
    /// Drops movement that has not been encoded yet. Used when output is paused
    /// so resuming cannot replay an old backlog in one jump.
    /// </summary>
    public void DiscardPendingOutput()
    {
        lock (_outputSync)
        {
            _pendingOutputUnits = 0;
            _ccResidual = 0;
            _pitchBendResidualUnits = 0;
        }
    }

    public void ResetCounters()
    {
        Interlocked.Exchange(ref _totalRawCounts, 0);
        Interlocked.Exchange(ref _inputReports, 0);
        Interlocked.Exchange(ref _midiMessages, 0);
        Interlocked.Exchange(ref _lastRawAxisCounts, 0);
        _lastLatencyMs = 0;
        _lastRpm = 0;
        _lastMidiDescription = "";
        lock (_outputSync)
        {
            _displayAngle = 0;
            _ccResidual = 0;
            _pendingOutputUnits = 0;
            _pitchBendPosition = 8192;
            _pitchBendResidualUnits = 0;
        }
    }

    public JogRuntimeSnapshot Snapshot()
    {
        lock (_outputSync)
        {
            return new JogRuntimeSnapshot(
                Interlocked.Read(ref _totalRawCounts),
                Interlocked.Read(ref _totalRawCounts) / _profile.EffectiveCountsPerRevolution * 360.0,
                _displayAngle,
                Volatile.Read(ref _lastRpm),
                Interlocked.Read(ref _inputReports),
                Interlocked.Read(ref _midiMessages),
                _lastLatencyMs,
                _lastMidiDescription,
                Volatile.Read(ref _lastRawAxisCounts));
        }
    }

    private bool CanEmitNow(long timestampTicks)
    {
        var maxRate = _profile.MaxOutputRateHz;
        if (maxRate <= 0)
        {
            return true;
        }

        var minimumInterval = 1.0 / maxRate;
        var elapsed = Stopwatch.GetElapsedTime(_lastMidiTimestamp, timestampTicks).TotalSeconds;
        return elapsed >= minimumInterval;
    }

    private int EmitPendingLocked(MidiOutputService midi)
    {
        var settings = _profile.Midi;
        if (string.IsNullOrWhiteSpace(settings.OutputDeviceName))
        {
            _pendingOutputUnits = 0;
            return 0;
        }

        if (settings.Mode == MidiOutputMode.PitchBend)
        {
            var units = _pendingOutputUnits;
            _pendingOutputUnits = 0;
            _lastMidiTimestamp = Stopwatch.GetTimestamp();

            var bendDelta = units * settings.PitchBendUnitsPerStep;
            _pitchBendResidualUnits += bendDelta;
            var whole = (long)Math.Truncate(_pitchBendResidualUnits);
            _pitchBendResidualUnits -= whole;
            if (whole == 0)
            {
                return 0;
            }

            var next = Math.Clamp(_pitchBendPosition + whole, 0, 16383);
            return SendPitchBendLocked(midi, next) ? 1 : 0;
        }

        var exact = _ccResidual + _pendingOutputUnits;
        _pendingOutputUnits = 0;
        _lastMidiTimestamp = Stopwatch.GetTimestamp();

        var totalTicks = (long)Math.Truncate(exact);
        _ccResidual = exact - totalTicks;
        if (totalTicks == 0)
        {
            return 0;
        }

        var sent = 0;
        var direction = Math.Sign(totalTicks);
        var clamped = (int)Math.Clamp(Math.Abs(totalTicks), 0, 2_000_000) * direction;

        RelativeMidiEncoder.EncodeDelta(clamped, settings, (encoded, chunk) =>
        {
            if (midi.SendCc(
                    settings.OutputDeviceName,
                    settings.Channel,
                    settings.CcNumber,
                    encoded,
                    $"Jog CC #{settings.CcNumber} ch{settings.Channel} delta {chunk:+#;-#;0} encoded {encoded}"))
            {
                sent++;
            }
        });

        if (sent > 0)
        {
            _lastMidiDescription = $"CC #{settings.CcNumber} ch{settings.Channel} delta {clamped:+#;-#;0}";
        }

        return sent;
    }

    private bool SendPitchBendLocked(MidiOutputService midi, double nextPosition)
    {
        _pitchBendPosition = Math.Clamp(nextPosition, 0, 16383);
        var value = (int)Math.Round(_pitchBendPosition, MidpointRounding.AwayFromZero);
        var sent = midi.SendPitchBend(
            _profile.Midi.OutputDeviceName,
            _profile.Midi.Channel,
            value,
            $"Jog Pitch Bend ch{_profile.Midi.Channel} = {value}");
        if (sent)
        {
            _lastPitchUpdateTimestamp = Stopwatch.GetTimestamp();
            _lastMidiDescription = $"Pitch Bend {value}";
        }

        return sent;
    }

    private static double NormalizeAngle(double angle)
    {
        angle %= 360.0;
        return angle < 0 ? angle + 360.0 : angle;
    }
}
