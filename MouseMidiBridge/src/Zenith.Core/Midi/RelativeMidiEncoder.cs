using Zenith.Core.Models;

namespace Zenith.Core.Midi;

/// <summary>
/// Encodes relative jog movement using the common 7-bit relative CC conventions.
/// Values are split into multiple messages when a single report exceeds the
/// encoding's range, so fast movement is never silently dropped.
/// </summary>
public static class RelativeMidiEncoder
{
    public static int MaxStep(MidiSettings settings)
    {
        return settings.RelativeEncoding switch
        {
            RelativeEncoding.BinaryOffset => 63,
            RelativeEncoding.TwosComplement => 63,
            RelativeEncoding.SignedMagnitude => 63,
            RelativeEncoding.Custom => Math.Max(1, Math.Min(
                settings.CustomMaxStep,
                Math.Min(127 - settings.CustomPositiveBase, Math.Max(1, settings.CustomNegativeBase)))),
            _ => 63
        };
    }

    public static int Encode(int delta, MidiSettings settings)
    {
        return settings.RelativeEncoding switch
        {
            RelativeEncoding.BinaryOffset => Math.Clamp(64 + delta, 0, 127),
            RelativeEncoding.TwosComplement => EncodeTwosComplement(delta),
            RelativeEncoding.SignedMagnitude => EncodeSignedMagnitude(delta),
            RelativeEncoding.Custom => EncodeCustom(delta, settings),
            _ => Math.Clamp(64 + delta, 0, 127)
        };
    }

    /// <summary>
    /// Splits a signed movement value into encoded 7-bit chunks.
    /// The callback receives the encoded CC value and the signed chunk size.
    /// </summary>
    public static void EncodeDelta(int delta, MidiSettings settings, Action<int, int> emit)
    {
        if (delta == 0)
        {
            return;
        }

        var maxStep = MaxStep(settings);
        while (delta != 0)
        {
            var chunk = Math.Clamp(delta, -maxStep, maxStep);
            emit(Encode(chunk, settings), chunk);
            delta -= chunk;
        }
    }

    private static int EncodeTwosComplement(int delta)
    {
        delta = Math.Clamp(delta, -63, 63);
        return delta < 0 ? 128 + delta : delta;
    }

    private static int EncodeSignedMagnitude(int delta)
    {
        delta = Math.Clamp(delta, -63, 63);
        return delta < 0 ? 0x40 | -delta : delta;
    }

    private static int EncodeCustom(int delta, MidiSettings settings)
    {
        var value = delta < 0
            ? settings.CustomNegativeBase + delta
            : settings.CustomPositiveBase + delta;
        return Math.Clamp(value, 0, 127);
    }
}
