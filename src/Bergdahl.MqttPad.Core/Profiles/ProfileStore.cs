using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bergdahl.MqttPad.Core.Profiles;

/// <summary>What <see cref="ProfileStore.Load"/> found.</summary>
/// <param name="Profiles">The saved profiles, in their saved order.</param>
/// <param name="SelectedProfileId">The profile that was selected when the app last saved, if any.</param>
/// <param name="Warning">Set when the file couldn't be read; it was moved aside and an empty list returned.</param>
public sealed record ProfileLoadResult(IReadOnlyList<ServerProfile> Profiles, Guid? SelectedProfileId, string? Warning);

/// <summary>Reads and writes the server profiles file, <c>profiles.json</c>.</summary>
public sealed class ProfileStore(string filePath)
{
    private const int FileVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static ProfileStore Default { get; } = new(Path.Combine(AppPaths.DataDirectory, "profiles.json"));

    public string FilePath { get; } = filePath;

    public ProfileLoadResult Load()
    {
        if (!File.Exists(FilePath))
        {
            return new ProfileLoadResult([], null, null);
        }

        try
        {
            using var stream = File.OpenRead(FilePath);
            var file = JsonSerializer.Deserialize<ProfileFile>(stream, JsonOptions)
                ?? throw new JsonException("The file is empty.");
            return new ProfileLoadResult(file.Profiles, file.SelectedProfileId, null);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            // Keep the unreadable file so nothing is lost when the app saves over it.
            var backup = $"{FilePath}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(FilePath, backup);
            return new ProfileLoadResult([], null, $"The server profiles file couldn't be read ({ex.Message}). It was moved to {backup}.");
        }
    }

    public void Save(IEnumerable<ServerProfile> profiles, Guid? selectedProfileId)
    {
        var file = new ProfileFile
        {
            Version = FileVersion,
            SelectedProfileId = selectedProfileId,
            Profiles = profiles.Select(ForSaving).ToList()
        };

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);

        // Write a temporary file and move it over the old one, so a crash can't leave half a file.
        var tempPath = FilePath + ".tmp";
        using (var stream = File.Create(tempPath))
        {
            JsonSerializer.Serialize(stream, file, JsonOptions);
        }

        if (!OperatingSystem.IsWindows())
        {
            // The file may hold passwords: readable by the user only.
            File.SetUnixFileMode(tempPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(tempPath, FilePath, overwrite: true);
    }

    private static ServerProfile ForSaving(ServerProfile profile)
    {
        var copy = profile.Clone();
        if (!copy.SavePassword)
        {
            copy.Password = null;
        }

        return copy;
    }

    private sealed class ProfileFile
    {
        public int Version { get; init; }

        public Guid? SelectedProfileId { get; init; }

        public List<ServerProfile> Profiles { get; init; } = [];
    }
}
