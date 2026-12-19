using System.Globalization;
using System.Text.Json.Serialization;

namespace Sohbet.Models;

public sealed class WhisperModelInfo
{
    public required string Id { get; init; }
    /// <summary>Kurzname wie in der Oberfläche, z. B. "Whisper large-v3-turbo".</summary>
    public required string DisplayName { get; init; }
    public required string FileName { get; init; }
    public required string DownloadUrl { get; init; }
    public required long ExpectedSizeMb { get; init; }
    /// <summary>Kurzes Merkmal für das Badge, z. B. "Sehr schnell" oder "Beste Qualität".</summary>
    public required string Trait { get; init; }
    public required string Description { get; init; }

    public string SizeDisplay => FormatSize(ExpectedSizeMb);

    public static string FormatSize(double megabytes) => megabytes >= 1000
        ? (megabytes / 1024.0).ToString("0.0", CultureInfo.GetCultureInfo("de-DE")) + " GB"
        : megabytes.ToString("0", CultureInfo.InvariantCulture) + " MB";

    /// <summary>
    /// Alle Modelle sind auf jedem PC wählbar – unabhängig von der Hardware.
    /// Die Reihenfolge geht von klein/schnell zu groß/präzise.
    /// </summary>
    public static IReadOnlyList<WhisperModelInfo> Catalog { get; } =
    [
        new WhisperModelInfo
        {
            Id = "tiny",
            DisplayName = "Whisper tiny",
            FileName = "ggml-tiny.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-tiny.bin",
            ExpectedSizeMb = 75,
            Trait = "Kompakt",
            Description = "Extrem schnell, minimale Dateigröße, geringste CPU-Last. Gut für Schnelltests."
        },
        new WhisperModelInfo
        {
            Id = "base",
            DisplayName = "Whisper base",
            FileName = "ggml-base.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin",
            ExpectedSizeMb = 142,
            Trait = "Sehr schnell",
            Description = "Leichtgewichtig für ältere oder schwache Hardware. Deutsch und Englisch gut."
        },
        new WhisperModelInfo
        {
            Id = "small",
            DisplayName = "Whisper small",
            FileName = "ggml-small.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin",
            ExpectedSizeMb = 466,
            Trait = "Schnell",
            Description = "Schnelle Transkription, ressourcenschonend – sehr gute Balance auf PCs ohne starke GPU."
        },
        new WhisperModelInfo
        {
            Id = "medium",
            DisplayName = "Whisper medium",
            FileName = "ggml-medium.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-medium.bin",
            ExpectedSizeMb = 1530,
            Trait = "Ausgewogen",
            Description = "Sehr hohe Genauigkeit bei ausgewogenem Ressourcenverbrauch."
        },
        new WhisperModelInfo
        {
            Id = "large-v3-turbo-q5_0",
            DisplayName = "Whisper large-v3-turbo (Q5)",
            FileName = "ggml-large-v3-turbo-q5_0.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin",
            ExpectedSizeMb = 574,
            Trait = "Bestes Preis-Leistungs-Verhältnis",
            Description = "Fast die Qualität von large-v3-turbo bei einem Drittel der Größe. Läuft auf GPU und modernen CPUs."
        },
        new WhisperModelInfo
        {
            Id = "large-v3-turbo",
            DisplayName = "Whisper large-v3-turbo",
            FileName = "ggml-large-v3-turbo.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo.bin",
            ExpectedSizeMb = 1620,
            Trait = "Beste Qualität",
            Description = "Höchste Genauigkeit für komplexe Audioaufnahmen und Fachbegriffe bei hohem Tempo. Vollständig offline."
        },
        new WhisperModelInfo
        {
            Id = "large-v3",
            DisplayName = "Whisper large-v3",
            FileName = "ggml-large-v3.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3.bin",
            ExpectedSizeMb = 3095,
            Trait = "Maximale Präzision",
            Description = "Höchste Erkennungsqualität auch bei schwierigen Akzenten – deutlich langsamer, ideal mit starker GPU."
        }
    ];

    public static WhisperModelInfo? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return Catalog.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record TranscriptionRecord(
    DateTime Timestamp,
    string Text,
    string DetectedLanguage,
    double AudioDurationSeconds,
    long TranscriptionMs,
    string ModelId,
    string BackendUsed)
{
    [JsonIgnore]
    public string TimeFormatted => Timestamp.ToString("HH:mm:ss");

    [JsonIgnore]
    public string LanguageDisplay => string.IsNullOrWhiteSpace(DetectedLanguage)
        ? "—"
        : DetectedLanguage.ToUpperInvariant();

    [JsonIgnore]
    public int WordCount => CountWords(Text);

    /// <summary>Die ersten Wörter des Diktats als Titel in der Verlaufsliste.</summary>
    [JsonIgnore]
    public string Title => BuildTitle(Text);

    [JsonIgnore]
    public string MetaSummary =>
        $"{FormatRelativeDate(Timestamp, DateTime.Now)} • {LanguageDisplay} • {WordCount} {(WordCount == 1 ? "Wort" : "Wörter")}";

    [JsonIgnore]
    public string TechSummary => $"{TranscriptionMs} ms · {BackendUsed} · {ModelId}";

    public static int CountWords(string? text) => string.IsNullOrWhiteSpace(text)
        ? 0
        : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    public static string BuildTitle(string? text, int maxWords = 7)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "(leer)";
        }

        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var title = string.Join(' ', words.Take(maxWords)).TrimEnd(',', ';', ':');
        return words.Length > maxWords ? title + " …" : title;
    }

    public static string FormatRelativeDate(DateTime timestamp, DateTime now)
    {
        var de = CultureInfo.GetCultureInfo("de-DE");
        if (timestamp.Date == now.Date)
        {
            return $"Heute, {timestamp:HH:mm}";
        }

        if (timestamp.Date == now.Date.AddDays(-1))
        {
            return $"Gestern, {timestamp:HH:mm}";
        }

        return timestamp.Year == now.Year
            ? timestamp.ToString("d. MMM, HH:mm", de)
            : timestamp.ToString("d. MMM yyyy", de);
    }
}

public sealed record ModelDownloadProgress(
    string ModelId,
    long BytesDownloaded,
    long? TotalBytes,
    double ProgressPercent,
    double SpeedMbps);
