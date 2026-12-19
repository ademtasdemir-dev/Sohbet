using System.IO;
using System.Windows;
using Sohbet.Models;
using Sohbet.Services;
using Sohbet.UI;
using Whisper.net.LibraryLoader;
using Xunit;

namespace Sohbet.Tests;

public sealed class UpdateServiceTests
{
    private const string AssetBase = "https://github.com/ademtasdemir-dev/Sohbet/releases/download/";

    private static string ReleaseJson(string tag, string assetName, string? url = null, bool prerelease = false) => $$"""
        {
          "tag_name": "{{tag}}",
          "html_url": "https://github.com/ademtasdemir-dev/Sohbet/releases/tag/{{tag}}",
          "draft": false,
          "prerelease": {{(prerelease ? "true" : "false")}},
          "assets": [
            { "name": "notes.txt", "size": 10, "browser_download_url": "{{AssetBase}}{{tag}}/notes.txt" },
            { "name": "{{assetName}}", "size": 52428800, "browser_download_url": "{{url ?? AssetBase + tag + "/" + assetName}}" }
          ]
        }
        """;

    [Theory]
    [InlineData("v1.0.0", 1, 0, 0)]
    [InlineData("1.2.3", 1, 2, 3)]
    [InlineData("V2.0", 2, 0, 0)]
    [InlineData("v1.4.0-beta.1", 1, 4, 0)]
    public void TryParseVersion_AcceptsCommonTagFormats(string tag, int major, int minor, int patch)
    {
        Assert.True(UpdateService.TryParseVersion(tag, out var v));
        Assert.Equal(new Version(major, minor, patch), v);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    public void TryParseVersion_RejectsInvalidTags(string? tag)
    {
        Assert.False(UpdateService.TryParseVersion(tag, out _));
    }

    [Fact]
    public void ParseRelease_FindsNewerInstaller()
    {
        var info = UpdateService.ParseRelease(ReleaseJson("v1.1.0", "Sohbet-Setup-1.1.0.exe"), new Version(1, 0, 0, 0));

        Assert.NotNull(info);
        Assert.Equal(new Version(1, 1, 0), info.Version);
        Assert.Equal("Sohbet-Setup-1.1.0.exe", info.InstallerFileName);
        Assert.StartsWith(AssetBase, info.InstallerUrl);
        Assert.Equal(52428800, info.InstallerSizeBytes);
    }

    [Fact]
    public void ParseRelease_IgnoresSameOrOlderVersion()
    {
        // 1.0.0.0 (Assembly) und Tag v1.0.0 gelten als gleich
        Assert.Null(UpdateService.ParseRelease(ReleaseJson("v1.0.0", "Sohbet-Setup-1.0.0.exe"), new Version(1, 0, 0, 0)));
        Assert.Null(UpdateService.ParseRelease(ReleaseJson("v0.9.0", "Sohbet-Setup-0.9.0.exe"), new Version(1, 0, 0)));
    }

    [Fact]
    public void ParseRelease_IgnoresPrereleasesAndForeignOrMissingInstallers()
    {
        Assert.Null(UpdateService.ParseRelease(ReleaseJson("v2.0.0", "Sohbet-Setup-2.0.0.exe", prerelease: true), new Version(1, 0, 0)));
        Assert.Null(UpdateService.ParseRelease(ReleaseJson("v2.0.0", "Sohbet-portable.zip"), new Version(1, 0, 0)));
        Assert.Null(UpdateService.ParseRelease(
            ReleaseJson("v2.0.0", "Sohbet-Setup-2.0.0.exe", url: "https://example.com/Sohbet-Setup-2.0.0.exe"),
            new Version(1, 0, 0)));
    }

    [Fact]
    public void CurrentVersion_HasThreeComponents()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+$", UpdateService.CurrentVersionDisplay);
    }
}

public sealed class HardwareRecommendationTests
{
    private const long Gb = 1024L * 1024 * 1024;

    private static HardwareProfile Profile(long vramBytes, int cores, long ramGb) => new(
        vramBytes > 0 ? [new GpuInfo("Test GPU", vramBytes)] : [],
        cores,
        ramGb * Gb);

    [Theory]
    [InlineData(16, 32, 64, "large-v3-turbo")]
    [InlineData(8, 16, 32, "large-v3-turbo-q5_0")]
    [InlineData(3, 8, 16, "small")]
    [InlineData(0, 16, 32, "large-v3-turbo-q5_0")]
    [InlineData(0, 8, 16, "small")]
    [InlineData(0, 4, 8, "base")]
    public void Recommend_PicksSensibleModelForHardware(int vramGb, int cores, int ramGb, string expected)
    {
        var rec = HardwareProbeService.Recommend(Profile(vramGb * Gb, cores, ramGb));
        Assert.Equal(expected, rec.ModelId);
        Assert.NotNull(WhisperModelInfo.FindById(rec.ModelId));
        Assert.False(string.IsNullOrWhiteSpace(rec.Reason));
    }

    [Fact]
    public void Catalog_OffersAllModelsFromTinyToLargeOnEveryPc()
    {
        var ids = WhisperModelInfo.Catalog.Select(m => m.Id).ToList();
        Assert.Equal(["tiny", "base", "small", "medium", "large-v3-turbo-q5_0", "large-v3-turbo", "large-v3"], ids);
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(WhisperModelInfo.Catalog, m => Assert.StartsWith("https://huggingface.co/ggerganov/whisper.cpp/", m.DownloadUrl));
    }

    [Fact]
    public void Detect_NeverThrows()
    {
        var profile = HardwareProbeService.Detect();
        Assert.True(profile.LogicalCores > 0);
        Assert.False(string.IsNullOrWhiteSpace(profile.Summary));
    }

    [Theory]
    [InlineData(17179869184L, 17179869184L)]
    [InlineData(-2147483648, 2147483648L)] // REG_DWORD mit gesetztem Vorzeichenbit (2 GB)
    public void ReadMemorySize_HandlesRegistryValueTypes(object raw, long expected)
    {
        Assert.Equal(expected, HardwareProbeService.ReadMemorySize(raw));
    }

    [Fact]
    public void GpuFallbackOrder_IsCudaThenVulkanThenCpu()
    {
        Assert.Equal(
            [RuntimeLibrary.Cuda, RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx],
            WhisperTranscriptionService.GetRuntimeOrder(useGpu: true));
        Assert.Equal(
            [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx],
            WhisperTranscriptionService.GetRuntimeOrder(useGpu: false));
    }
}

public sealed class OverlayAndSettingsTests
{
    [Fact]
    public void Normalize_ClampsOverlayOpacityAndMapsLegacyPositions()
    {
        var s = new AppSettings { OverlayOpacity = 0.05, OverlayPosition = "BottomCenter" };
        SettingsService.Normalize(s);
        Assert.Equal(AppSettings.MinOverlayOpacity, s.OverlayOpacity);
        Assert.Equal(OverlayPositions.TopCenter, s.OverlayPosition);

        s.OverlayOpacity = 4.0;
        s.OverlayPosition = "bottomright";
        SettingsService.Normalize(s);
        Assert.Equal(AppSettings.MaxOverlayOpacity, s.OverlayOpacity);
        Assert.Equal(OverlayPositions.BottomRight, s.OverlayPosition);

        s.OverlayOpacity = double.NaN;
        SettingsService.Normalize(s);
        Assert.Equal(AppSettings.MaxOverlayOpacity, s.OverlayOpacity);
    }

    [Fact]
    public void NewSettings_ArePersistedAndLegacyFilesStillLoad()
    {
        var dir = Path.Combine(Path.GetTempPath(), "Sohbet_Settings_" + Guid.NewGuid().ToString("N"));
        try
        {
            var svc = new SettingsService(dir);
            Assert.Equal(OverlayStyle.Standard, svc.Current.OverlayStyle);
            Assert.Equal(OverlayPositions.TopCenter, svc.Current.OverlayPosition);
            Assert.Equal(AppTheme.Dark, svc.Current.Theme);
            Assert.True(svc.Current.CheckForUpdatesOnStartup);

            var s = svc.Current.Clone();
            s.OverlayStyle = OverlayStyle.Compact;
            s.OverlayPosition = OverlayPositions.BottomLeft;
            s.OverlayOpacity = 0.55;
            s.Theme = AppTheme.Light;
            s.SaveHistory = false;
            svc.Save(s);

            var reloaded = new SettingsService(dir).Current;
            Assert.Equal(OverlayStyle.Compact, reloaded.OverlayStyle);
            Assert.Equal(OverlayPositions.BottomLeft, reloaded.OverlayPosition);
            Assert.Equal(0.55, reloaded.OverlayOpacity, 3);
            Assert.Equal(AppTheme.Light, reloaded.Theme);
            Assert.False(reloaded.SaveHistory);

            // Alte Einstellungsdatei (Enums als Zahl, frühere Overlay-Position) muss weiterhin laden
            File.WriteAllText(Path.Combine(dir, "settings.json"),
                "{\"RecordingMode\":1,\"HotkeyModifiers\":6,\"HotkeyVirtualKey\":32,\"OverlayPosition\":\"BottomCenter\"}");
            var legacy = new SettingsService(dir).Current;
            Assert.Equal(RecordingMode.Toggle, legacy.RecordingMode);
            Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Shift, legacy.HotkeyModifiers);
            Assert.Equal(OverlayPositions.TopCenter, legacy.OverlayPosition);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("TopCenter", 860, 8)]
    [InlineData("TopLeft", 8, 8)]
    [InlineData("TopRight", 1712, 8)]
    [InlineData("BottomLeft", 8, 960)]
    [InlineData("BottomRight", 1712, 960)]
    public void OverlayPosition_StaysInsideWorkAreaAboveTaskbar(string position, double expectedLeft, double expectedTop)
    {
        // 1920x1080-Bildschirm mit 48 px Taskleiste => Arbeitsbereich endet bei 1032
        var workArea = new Rect(0, 0, 1920, 1032);
        var (left, top) = RecordingOverlayWindow.CalculatePosition(position, workArea, 200, 64, 8);

        Assert.Equal(expectedLeft, left);
        Assert.Equal(expectedTop, top);
        Assert.True(top + 64 <= workArea.Bottom);
    }
}

public sealed class HistoryTests
{
    [Fact]
    public void HistoryService_RoundTripsNewestFirstAndCapsEntries()
    {
        var file = Path.Combine(Path.GetTempPath(), "Sohbet_History_" + Guid.NewGuid().ToString("N"), "history.json");
        try
        {
            var service = new HistoryService(file, maxEntries: 3);
            var now = new DateTime(2026, 12, 19, 14, 20, 0);
            var records = Enumerable.Range(0, 5)
                .Select(i => new TranscriptionRecord(now.AddMinutes(i), $"Diktat Nummer {i}", i % 2 == 0 ? "de" : "tr", 2.5, 400, "small", "CPU"))
                .ToList();

            service.Save(records);
            var loaded = service.Load();

            Assert.Equal(3, loaded.Count);
            Assert.Equal("Diktat Nummer 4", loaded[0].Text);
            Assert.Equal("DE", loaded[0].LanguageDisplay);
            Assert.Equal(3, loaded[0].WordCount);

            service.Delete();
            Assert.Empty(service.Load());
        }
        finally
        {
            var dir = Path.GetDirectoryName(file)!;
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void HistoryService_ReturnsEmptyListForCorruptFile()
    {
        var file = Path.Combine(Path.GetTempPath(), "Sohbet_Corrupt_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(file, "{ kaputt");
            Assert.Empty(new HistoryService(file).Load());
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
        }
    }

    [Fact]
    public void TranscriptionRecord_FormatsTitleWordsAndRelativeDates()
    {
        Assert.Equal(0, TranscriptionRecord.CountWords("   "));
        Assert.Equal(4, TranscriptionRecord.CountWords("Merhaba, bugün nasılsın  arkadaşım?"));
        Assert.Equal("Eins zwei drei …", TranscriptionRecord.BuildTitle("Eins zwei drei vier fünf", maxWords: 3));
        Assert.Equal("Kurz", TranscriptionRecord.BuildTitle("Kurz"));

        var now = new DateTime(2026, 12, 19, 18, 0, 0);
        Assert.Equal("Heute, 14:20", TranscriptionRecord.FormatRelativeDate(new DateTime(2026, 12, 19, 14, 20, 0), now));
        Assert.Equal("Gestern, 17:40", TranscriptionRecord.FormatRelativeDate(new DateTime(2026, 12, 18, 17, 40, 0), now));
        Assert.StartsWith("1. Dez", TranscriptionRecord.FormatRelativeDate(new DateTime(2026, 12, 1, 9, 5, 0), now));
    }
}
