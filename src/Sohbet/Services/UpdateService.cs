using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace Sohbet.Services;

public sealed record UpdateInfo(
    Version Version,
    string TagName,
    string ReleasePageUrl,
    string InstallerUrl,
    string InstallerFileName,
    long InstallerSizeBytes);

/// <summary>
/// Prüft über die GitHub Releases API, ob eine neuere Sohbet-Version vorliegt,
/// lädt den Installer (Sohbet-Setup-*.exe) herunter und startet ihn.
/// </summary>
public sealed class UpdateService
{
    public const string RepositoryOwner = "ademtasdemir-dev";
    public const string RepositoryName = "Sohbet";
    public const string RepositoryUrl = $"https://github.com/{RepositoryOwner}/{RepositoryName}";
    public const string ReleasesPageUrl = RepositoryUrl + "/releases";

    private const string LatestReleaseApiUrl = $"https://api.github.com/repos/{RepositoryOwner}/{RepositoryName}/releases/latest";
    private const string TrustedDownloadPrefix = RepositoryUrl + "/releases/download/";

    public static Version CurrentVersion { get; } = Normalize(
        Assembly.GetEntryAssembly()?.GetName().Version
        ?? typeof(UpdateService).Assembly.GetName().Version
        ?? new Version(1, 0, 0));

    public static string CurrentVersionDisplay => $"{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    // Muss nach CurrentVersion stehen (statische Initialisierung erfolgt in Quelltext-Reihenfolge).
    private static readonly HttpClient Http = CreateClient();

    /// <summary>
    /// Liefert Informationen zur neueren Version oder <c>null</c>, wenn die App aktuell ist
    /// bzw. noch kein Release existiert. Netzwerkfehler werden als Exception weitergereicht.
    /// </summary>
    public async Task<UpdateInfo?> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        using var response = await Http.GetAsync(LatestReleaseApiUrl, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null; // Noch kein veröffentlichtes Release
        }

        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return ParseRelease(json, CurrentVersion);
    }

    public async Task<string> DownloadInstallerAsync(
        UpdateInfo update,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var targetDir = Path.Combine(Path.GetTempPath(), "Sohbet-Update");
        Directory.CreateDirectory(targetDir);
        var targetPath = Path.Combine(targetDir, Path.GetFileName(update.InstallerFileName));
        var partPath = targetPath + ".part";

        try
        {
            using var response = await Http.GetAsync(update.InstallerUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? update.InstallerSizeBytes;

            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var destination = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    done += read;
                    if (total > 0)
                    {
                        progress?.Report(Math.Clamp(done * 100.0 / total, 0, 100));
                    }
                }
            }

            var length = new FileInfo(partPath).Length;
            if (length < 1024 * 1024 || (update.InstallerSizeBytes > 0 && length != update.InstallerSizeBytes))
            {
                throw new InvalidOperationException("Der heruntergeladene Installer ist unvollständig.");
            }

            File.Move(partPath, targetPath, overwrite: true);
            return targetPath;
        }
        catch
        {
            try
            {
                if (File.Exists(partPath)) File.Delete(partPath);
            }
            catch
            {
                // Ignorieren
            }

            throw;
        }
    }

    /// <summary>Startet den Installer im Silent-Modus (mit Fortschrittsanzeige). Die App muss sich danach beenden.</summary>
    public static void LaunchInstaller(string installerPath)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = "/SILENT /SP- /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS",
            UseShellExecute = true
        });
    }

    internal static UpdateInfo? ParseRelease(string json, Version currentVersion)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) return null;
        if (root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True) return null;

        var tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() : null;
        if (!TryParseVersion(tag, out var remoteVersion) || remoteVersion <= Normalize(currentVersion))
        {
            return null;
        }

        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
            var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
            if (!IsInstallerAssetName(name) || !IsTrustedDownloadUrl(url))
            {
                continue;
            }

            var size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var sz) ? sz : 0;
            var page = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? ReleasesPageUrl : ReleasesPageUrl;
            return new UpdateInfo(remoteVersion, tag!, page, url!, name!, size);
        }

        return null;
    }

    internal static bool IsInstallerAssetName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.StartsWith("Sohbet-Setup-", StringComparison.OrdinalIgnoreCase)
        && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

    internal static bool IsTrustedDownloadUrl(string? url) =>
        !string.IsNullOrWhiteSpace(url)
        && url.StartsWith(TrustedDownloadPrefix, StringComparison.OrdinalIgnoreCase);

    internal static bool TryParseVersion(string? tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        var cleaned = tag.Trim().TrimStart('v', 'V');
        var dash = cleaned.IndexOfAny(['-', '+']);
        if (dash >= 0)
        {
            cleaned = cleaned[..dash];
        }

        if (!Version.TryParse(cleaned, out var parsed))
        {
            return false;
        }

        version = Normalize(parsed);
        return true;
    }

    /// <summary>Vergleicht nur Major.Minor.Patch (1.0.0.0 == 1.0.0).</summary>
    internal static Version Normalize(Version v) =>
        new(Math.Max(0, v.Major), Math.Max(0, v.Minor), Math.Max(0, v.Build));

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Sohbet-Updater/{CurrentVersionDisplay}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}
