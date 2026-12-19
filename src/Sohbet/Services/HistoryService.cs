using System.IO;
using System.Text.Json;
using Sohbet.Models;

namespace Sohbet.Services;

/// <summary>
/// Speichert den Diktat-Verlauf ausschließlich lokal in %LocalAppData%\Sohbet\history.json.
/// </summary>
public sealed class HistoryService
{
    public const int DefaultMaxEntries = 500;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };
    private readonly object _ioLock = new();

    public string FilePath { get; }
    public int MaxEntries { get; }

    public HistoryService(string filePath, int maxEntries = DefaultMaxEntries)
    {
        FilePath = filePath;
        MaxEntries = Math.Max(1, maxEntries);
    }

    /// <summary>Lädt den Verlauf, neueste Einträge zuerst. Bei Fehlern wird eine leere Liste geliefert.</summary>
    public IReadOnlyList<TranscriptionRecord> Load()
    {
        lock (_ioLock)
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    return [];
                }

                var items = JsonSerializer.Deserialize<List<TranscriptionRecord>>(File.ReadAllText(FilePath), JsonOptions) ?? [];
                return items
                    .Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Text))
                    .OrderByDescending(r => r.Timestamp)
                    .Take(MaxEntries)
                    .ToList();
            }
            catch
            {
                return [];
            }
        }
    }

    public void Save(IEnumerable<TranscriptionRecord> records)
    {
        var snapshot = records.OrderByDescending(r => r.Timestamp).Take(MaxEntries).ToList();
        lock (_ioLock)
        {
            try
            {
                var dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var tempPath = FilePath + ".tmp";
                File.WriteAllText(tempPath, JsonSerializer.Serialize(snapshot, JsonOptions));
                File.Move(tempPath, FilePath, overwrite: true);
            }
            catch
            {
                // Verlauf ist optional – Schreibfehler dürfen die App nie stören
            }
        }
    }

    public void Delete()
    {
        lock (_ioLock)
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    File.Delete(FilePath);
                }
            }
            catch
            {
                // Ignorieren
            }
        }
    }
}
