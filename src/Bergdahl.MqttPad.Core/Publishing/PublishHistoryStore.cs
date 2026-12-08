using System.Text.Json;
using System.Text.Json.Serialization;
using Bergdahl.MqttPad.Core.Profiles;

namespace Bergdahl.MqttPad.Core.Publishing;

/// <summary>
/// The last published messages of each server profile, newest first, in <c>history.json</c>.
/// The file is read on first use and written after every change. Use it from one thread.
/// </summary>
public sealed class PublishHistoryStore(string filePath)
{
    /// <summary>How many messages are kept per profile.</summary>
    public const int MaxEntries = 50;

    private const int FileVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private Dictionary<Guid, List<PublishHistoryEntry>>? _entries;

    public static PublishHistoryStore Default { get; } = new(Path.Combine(AppPaths.DataDirectory, "history.json"));

    public string FilePath { get; } = filePath;

    /// <summary>Set when the file couldn't be read on first use; it was moved aside and the history starts empty.</summary>
    public string? LoadWarning { get; private set; }

    /// <summary>A profile's messages, newest first.</summary>
    public IReadOnlyList<PublishHistoryEntry> Get(Guid profileId)
        => Entries.TryGetValue(profileId, out var list) ? list.ToList() : [];

    /// <summary>
    /// Adds a message at the top. An earlier entry for the same message is moved up rather than repeated,
    /// and only the newest <see cref="MaxEntries"/> are kept.
    /// </summary>
    /// <returns>The profile's messages after adding, newest first.</returns>
    public IReadOnlyList<PublishHistoryEntry> Add(Guid profileId, PublishHistoryEntry entry)
    {
        if (!Entries.TryGetValue(profileId, out var list))
        {
            list = [];
            Entries[profileId] = list;
        }

        list.RemoveAll(e => e.IsSameMessageAs(entry));
        list.Insert(0, entry);
        if (list.Count > MaxEntries)
        {
            list.RemoveRange(MaxEntries, list.Count - MaxEntries);
        }

        Save();
        return list.ToList();
    }

    public void Clear(Guid profileId)
    {
        if (Entries.Remove(profileId))
        {
            Save();
        }
    }

    /// <summary>Forgets the history of profiles that no longer exist.</summary>
    public void Prune(IEnumerable<Guid> existingProfileIds)
    {
        var keep = existingProfileIds.ToHashSet();
        var removed = Entries.Keys.Where(id => !keep.Contains(id)).ToList();
        foreach (var id in removed)
        {
            Entries.Remove(id);
        }

        if (removed.Count > 0)
        {
            Save();
        }
    }

    private Dictionary<Guid, List<PublishHistoryEntry>> Entries => _entries ??= Load();

    private Dictionary<Guid, List<PublishHistoryEntry>> Load()
    {
        if (!File.Exists(FilePath))
        {
            return [];
        }

        try
        {
            using var stream = File.OpenRead(FilePath);
            var file = JsonSerializer.Deserialize<HistoryFile>(stream, JsonOptions)
                ?? throw new JsonException("The file is empty.");
            return file.Profiles.ToDictionary(p => p.Key, p => p.Value.Take(MaxEntries).ToList());
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            var backup = $"{FilePath}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(FilePath, backup);
            LoadWarning = $"The publish history couldn't be read ({ex.Message}). It was moved to {backup}.";
            return [];
        }
    }

    private void Save()
    {
        var file = new HistoryFile { Version = FileVersion, Profiles = Entries };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);

        var tempPath = FilePath + ".tmp";
        using (var stream = File.Create(tempPath))
        {
            JsonSerializer.Serialize(stream, file, JsonOptions);
        }

        if (!OperatingSystem.IsWindows())
        {
            // Payloads may hold anything the user sent: readable by the user only, like the profiles.
            File.SetUnixFileMode(tempPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(tempPath, FilePath, overwrite: true);
    }

    private sealed class HistoryFile
    {
        public int Version { get; init; }

        public Dictionary<Guid, List<PublishHistoryEntry>> Profiles { get; init; } = [];
    }
}
