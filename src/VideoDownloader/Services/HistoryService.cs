using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using VideoDownloader.Models;

namespace VideoDownloader.Services;

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(List<HistoryEntry>))]
internal partial class HistoryJsonContext : JsonSerializerContext;

/// <summary>The most recent downloads (newest first), kept between sessions.</summary>
public sealed class HistoryService
{
    public const int MaxEntries = 50;

    private readonly string _file;

    public HistoryService(string? file = null) => _file = file ?? Path.Combine(AppPaths.DataDir, "history.json");

    public ObservableCollection<HistoryEntry> Entries { get; } = [];

    public void Load()
    {
        try
        {
            if (!File.Exists(_file)) return;
            using var stream = File.OpenRead(_file);
            var items = JsonSerializer.Deserialize(stream, HistoryJsonContext.Default.ListHistoryEntry) ?? [];
            Entries.Clear();
            foreach (var item in items.Take(MaxEntries)) Entries.Add(item);
        }
        catch
        {
            // A damaged history file is not worth failing over.
        }
    }

    public void Add(HistoryEntry entry)
    {
        Entries.Insert(0, entry);
        while (Entries.Count > MaxEntries) Entries.RemoveAt(Entries.Count - 1);
        Save();
    }

    public void Remove(HistoryEntry entry)
    {
        if (Entries.Remove(entry)) Save();
    }

    public void Clear()
    {
        Entries.Clear();
        Save();
    }

    private void Save()
    {
        try
        {
            var tmp = _file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Entries.ToList(), HistoryJsonContext.Default.ListHistoryEntry));
            File.Move(tmp, _file, overwrite: true);
        }
        catch
        {
            // ignore
        }
    }
}
