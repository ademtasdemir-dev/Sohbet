using System.Runtime.InteropServices;
using Microsoft.Win32;
using Sohbet.Models;

namespace Sohbet.Services;

public sealed record GpuInfo(string Name, long DedicatedMemoryBytes)
{
    public double DedicatedMemoryGb => DedicatedMemoryBytes / (1024.0 * 1024.0 * 1024.0);
}

public sealed record HardwareProfile(IReadOnlyList<GpuInfo> Gpus, int LogicalCores, long TotalRamBytes)
{
    public GpuInfo? BestGpu => Gpus.OrderByDescending(g => g.DedicatedMemoryBytes).FirstOrDefault();

    public double TotalRamGb => TotalRamBytes / (1024.0 * 1024.0 * 1024.0);

    public string Summary
    {
        get
        {
            var parts = new List<string>();
            var gpu = BestGpu;
            parts.Add(gpu is null
                ? "Keine dedizierte GPU erkannt"
                : gpu.DedicatedMemoryBytes > 0
                    ? $"{gpu.Name} ({gpu.DedicatedMemoryGb:0} GB VRAM)"
                    : gpu.Name);
            parts.Add($"{LogicalCores} CPU-Threads");
            if (TotalRamBytes > 0)
            {
                parts.Add($"{TotalRamGb:0} GB RAM");
            }

            return string.Join(" · ", parts);
        }
    }
}

public sealed record ModelRecommendation(string ModelId, string Reason);

/// <summary>
/// Ermittelt die Hardware ohne Admin-Rechte und ohne WMI (schnell, auch offline)
/// und leitet daraus eine <b>unverbindliche</b> Modell-Empfehlung ab.
/// Es werden niemals Modelle gesperrt – alle Modelle sind auf jedem PC wählbar.
/// </summary>
public static class HardwareProbeService
{
    private const string DisplayClassKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    private static readonly string[] IgnoredAdapters =
    [
        "Microsoft Basic Display",
        "Microsoft Remote Display",
        "Microsoft Hyper-V",
        "Virtual Display",
        "Parsec",
        "Citrix",
        "VMware SVGA",
        "VirtualBox"
    ];

    public static HardwareProfile Detect()
    {
        IReadOnlyList<GpuInfo> gpus;
        try
        {
            gpus = DetectGpus();
        }
        catch
        {
            gpus = [];
        }

        return new HardwareProfile(gpus, Environment.ProcessorCount, GetTotalRamBytes());
    }

    public static ModelRecommendation Recommend(HardwareProfile profile)
    {
        const long gb = 1024L * 1024 * 1024;
        var vram = profile.BestGpu?.DedicatedMemoryBytes ?? 0;

        if (vram >= 10 * gb)
        {
            return new ModelRecommendation("large-v3-turbo", "Starke GPU mit viel Grafikspeicher erkannt – volle Qualität bei hohem Tempo.");
        }

        if (vram >= 4 * gb)
        {
            return new ModelRecommendation("large-v3-turbo-q5_0", "GPU mit ausreichend Grafikspeicher erkannt – beste Balance aus Qualität und Tempo.");
        }

        if (vram >= 2 * gb)
        {
            return new ModelRecommendation("small", "GPU mit wenig Grafikspeicher erkannt – kompaktes Modell für flüssiges Diktieren.");
        }

        var ramGb = profile.TotalRamBytes / (double)gb;
        if (profile.LogicalCores >= 12 && ramGb >= 15)
        {
            return new ModelRecommendation("large-v3-turbo-q5_0", "Leistungsstarke CPU erkannt – das kompakte Turbo-Modell läuft auch ohne GPU zügig.");
        }

        if (profile.LogicalCores >= 6 && ramGb >= 7)
        {
            return new ModelRecommendation("small", "Keine starke GPU erkannt – ressourcenschonendes Modell für die CPU.");
        }

        return new ModelRecommendation("base", "Einfache Hardware erkannt – leichtgewichtiges Modell für schnelle Ergebnisse.");
    }

    internal static IReadOnlyList<GpuInfo> DetectGpus()
    {
        var result = new List<GpuInfo>();
        using var classKey = Registry.LocalMachine.OpenSubKey(DisplayClassKey, writable: false);
        if (classKey is null)
        {
            return result;
        }

        foreach (var subKeyName in classKey.GetSubKeyNames())
        {
            if (!subKeyName.All(char.IsDigit))
            {
                continue;
            }

            try
            {
                using var adapterKey = classKey.OpenSubKey(subKeyName, writable: false);
                if (adapterKey?.GetValue("DriverDesc") is not string name || string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                if (IgnoredAdapters.Any(i => name.Contains(i, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var memory = ReadMemorySize(adapterKey.GetValue("HardwareInformation.qwMemorySize"))
                             ?? ReadMemorySize(adapterKey.GetValue("HardwareInformation.MemorySize"))
                             ?? 0;

                if (result.All(g => !g.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    result.Add(new GpuInfo(name.Trim(), memory));
                }
            }
            catch
            {
                // Einzelne unlesbare Einträge überspringen
            }
        }

        return result;
    }

    internal static long? ReadMemorySize(object? value) => value switch
    {
        long l when l > 0 => l,
        int i when i != 0 => (uint)i,
        byte[] { Length: >= 8 } b => BitConverter.ToInt64(b, 0),
        byte[] { Length: >= 4 } b => BitConverter.ToUInt32(b, 0),
        _ => null
    };

    private static long GetTotalRamBytes()
    {
        try
        {
            var status = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            return GlobalMemoryStatusEx(ref status) ? (long)status.ullTotalPhys : 0;
        }
        catch
        {
            return 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
