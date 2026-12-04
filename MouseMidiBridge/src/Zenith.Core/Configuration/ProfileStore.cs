using System.Text.Json;
using System.Text.Json.Serialization;
using Zenith.Core.Models;

namespace Zenith.Core.Configuration;

public sealed class ProfileBundle
{
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset SavedUtc { get; set; } = DateTimeOffset.UtcNow;
    public string Application { get; set; } = "ZENITH Mouse-to-MIDI Bridge";
    public List<JogWheelProfile> Profiles { get; set; } = new();
}

/// <summary>
/// JSON profile persistence. The default store lives under %APPDATA%\ZENITH.
/// Import/export uses the same schema so profiles can be backed up or shared.
/// </summary>
public sealed class ProfileStore
{
    private static readonly JsonSerializerOptions JsonOptions = CreateOptions();

    public ProfileStore(string? profileFilePath = null)
    {
        ProfileFilePath = profileFilePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ZENITH",
            "profiles.json");
    }

    public string ProfileFilePath { get; }
    public string LastError { get; private set; } = "";
    public List<string> Warnings { get; } = new();

    public static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: true));
        return options;
    }

    public IReadOnlyList<JogWheelProfile> LoadOrCreateDefault()
    {
        Warnings.Clear();
        LastError = "";

        try
        {
            if (!File.Exists(ProfileFilePath))
            {
                var defaults = CreateDefaults();
                Save(defaults);
                Warnings.Add($"No profile file existed. Created defaults at {ProfileFilePath}.");
                return defaults;
            }

            var json = File.ReadAllText(ProfileFilePath);
            var bundle = DeserializeBundle(json);
            var profiles = NormalizeProfiles(bundle.Profiles);

            if (profiles.Count == 0)
            {
                throw new InvalidDataException("The profile file did not contain any usable jog profiles.");
            }

            return profiles;
        }
        catch (Exception ex)
        {
            LastError = $"Could not load profiles: {ex.Message}";
            Warnings.Add(LastError);
            BackupInvalidFile();
            var defaults = CreateDefaults();
            try
            {
                Save(defaults);
                Warnings.Add("Default profiles were recreated. The previous file was preserved as a .invalid backup.");
            }
            catch (Exception saveEx)
            {
                Warnings.Add($"Could not save replacement defaults: {saveEx.Message}");
            }

            return defaults;
        }
    }

    public void Save(IEnumerable<JogWheelProfile> profiles)
    {
        var bundle = new ProfileBundle
        {
            SchemaVersion = 1,
            SavedUtc = DateTimeOffset.UtcNow,
            Profiles = profiles.Select(p => p.Clone()).ToList()
        };

        var directory = Path.GetDirectoryName(ProfileFilePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temp = ProfileFilePath + ".tmp";
        var json = JsonSerializer.Serialize(bundle, JsonOptions);
        File.WriteAllText(temp, json);
        File.Move(temp, ProfileFilePath, overwrite: true);
    }

    public IReadOnlyList<JogWheelProfile> Import(string filePath)
    {
        var json = File.ReadAllText(filePath);
        var bundle = DeserializeBundle(json);
        var profiles = NormalizeProfiles(bundle.Profiles);
        if (profiles.Count == 0)
        {
            throw new InvalidDataException("The selected file contains no jog profiles.");
        }

        return profiles;
    }

    public void Export(string filePath, IEnumerable<JogWheelProfile> profiles)
    {
        var bundle = new ProfileBundle
        {
            SchemaVersion = 1,
            SavedUtc = DateTimeOffset.UtcNow,
            Profiles = profiles.Select(p => p.Clone()).ToList()
        };

        var json = JsonSerializer.Serialize(bundle, JsonOptions);
        File.WriteAllText(filePath, json);
    }

    public static List<JogWheelProfile> CreateDefaults()
    {
        return new List<JogWheelProfile>
        {
            new()
            {
                Id = "left",
                Name = "Left Jog",
                DeckName = "Left Deck",
                Enabled = true,
                Axis = MouseAxis.X,
                CountsPerRevolution = 3600,
                IsCalibrated = false,
                Midi = new MidiSettings
                {
                    Channel = 1,
                    CcNumber = 1,
                    Mode = MidiOutputMode.CcRelative,
                    RelativeEncoding = RelativeEncoding.BinaryOffset
                }
            },
            new()
            {
                Id = "right",
                Name = "Right Jog",
                DeckName = "Right Deck",
                Enabled = true,
                Axis = MouseAxis.X,
                CountsPerRevolution = 3600,
                IsCalibrated = false,
                Midi = new MidiSettings
                {
                    Channel = 1,
                    CcNumber = 2,
                    Mode = MidiOutputMode.CcRelative,
                    RelativeEncoding = RelativeEncoding.BinaryOffset
                }
            }
        };
    }

    private static ProfileBundle DeserializeBundle(string json)
    {
        try
        {
            var bundle = JsonSerializer.Deserialize<ProfileBundle>(json, JsonOptions);
            if (bundle is not null)
            {
                bundle.Profiles ??= new List<JogWheelProfile>();
                if (bundle.Profiles.Count > 0)
                {
                    return bundle;
                }
            }
        }
        catch (JsonException)
        {
            // Fall through to the alternate shapes below.
        }

        try
        {
            var list = JsonSerializer.Deserialize<List<JogWheelProfile>>(json, JsonOptions);
            if (list is not null)
            {
                return new ProfileBundle { Profiles = list };
            }
        }
        catch (JsonException)
        {
            // Fall through to a single profile.
        }

        var single = JsonSerializer.Deserialize<JogWheelProfile>(json, JsonOptions)
                     ?? throw new InvalidDataException("The JSON is not a valid ZENITH profile file.");

        return new ProfileBundle { Profiles = new List<JogWheelProfile> { single } };
    }

    private List<JogWheelProfile> NormalizeProfiles(IEnumerable<JogWheelProfile>? source)
    {
        var profiles = new List<JogWheelProfile>();
        var now = DateTimeOffset.UtcNow;

        foreach (var profile in source ?? Enumerable.Empty<JogWheelProfile>())
        {
            if (profile is null)
            {
                continue;
            }

            profile.Midi ??= new MidiSettings();
            profile.Id = string.IsNullOrWhiteSpace(profile.Id) ? Guid.NewGuid().ToString("N") : profile.Id.Trim();
            profile.Name = string.IsNullOrWhiteSpace(profile.Name) ? "Jog Wheel" : profile.Name.Trim();
            profile.DeckName = string.IsNullOrWhiteSpace(profile.DeckName) ? profile.Name : profile.DeckName.Trim();
            profile.CountsPerRevolution = Math.Clamp(profile.CountsPerRevolution, 1, 10_000_000);
            profile.Sensitivity = Math.Clamp(profile.Sensitivity <= 0 ? 1 : profile.Sensitivity, 0.01, 100);
            profile.OutputGain = Math.Clamp(profile.OutputGain <= 0 ? 1 : profile.OutputGain, 0.01, 100);
            profile.DeadZoneCounts = Math.Clamp(profile.DeadZoneCounts, 0, 1000);
            profile.Smoothing = Math.Clamp(profile.Smoothing, 0, 0.95);
            profile.Acceleration = Math.Clamp(profile.Acceleration, 0, 5);
            profile.MaxOutputRateHz = Math.Clamp(profile.MaxOutputRateHz, 0, 2000);
            profile.LastCalibrationAngle = Math.Clamp(profile.LastCalibrationAngle <= 0 ? 360 : profile.LastCalibrationAngle, 1, 3600);
            profile.Midi.Channel = Math.Clamp(profile.Midi.Channel, 1, 16);
            profile.Midi.CcNumber = Math.Clamp(profile.Midi.CcNumber, 0, 127);
            profile.Midi.CustomPositiveBase = Math.Clamp(profile.Midi.CustomPositiveBase, 0, 127);
            profile.Midi.CustomNegativeBase = Math.Clamp(profile.Midi.CustomNegativeBase, 0, 127);
            profile.Midi.CustomMaxStep = Math.Clamp(profile.Midi.CustomMaxStep, 1, 63);
            profile.Midi.PitchBendUnitsPerStep = Math.Clamp(profile.Midi.PitchBendUnitsPerStep <= 0 ? 16 : profile.Midi.PitchBendUnitsPerStep, 0.1, 1024);
            profile.Midi.PitchBendReturnUnitsPerSecond = Math.Clamp(profile.Midi.PitchBendReturnUnitsPerSecond, 1, 16383);

            if (profiles.Any(p => string.Equals(p.Id, profile.Id, StringComparison.OrdinalIgnoreCase)))
            {
                profile.Id = Guid.NewGuid().ToString("N");
            }

            profiles.Add(profile);
            if (profiles.Count == 2)
            {
                break;
            }
        }

        if (profiles.Count == 0)
        {
            profiles.AddRange(CreateDefaults());
        }
        else if (profiles.Count == 1)
        {
            var defaults = CreateDefaults();
            var fallback = defaults[0];
            if (string.Equals(profiles[0].Id, "left", StringComparison.OrdinalIgnoreCase))
            {
                fallback = defaults[1];
            }

            profiles.Add(fallback);
        }

        foreach (var profile in profiles.Where(p => p.LastCalibratedUtc is null && p.IsCalibrated))
        {
            profile.LastCalibratedUtc = now;
        }

        return profiles;
    }

    private void BackupInvalidFile()
    {
        try
        {
            if (File.Exists(ProfileFilePath))
            {
                var backup = $"{ProfileFilePath}.invalid-{DateTime.Now:yyyyMMdd-HHmmss}.json";
                File.Copy(ProfileFilePath, backup, overwrite: false);
            }
        }
        catch
        {
            // Backup is best-effort; loading defaults must still proceed.
        }
    }
}
