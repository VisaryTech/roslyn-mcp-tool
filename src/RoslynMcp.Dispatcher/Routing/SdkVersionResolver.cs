using System.Xml.Linq;

namespace RoslynMcp.Dispatcher.Routing;

/// <summary>
/// Определяет нужную версию SDK для проекта.
/// Парсит .csproj как XML — БЕЗ MSBuild (MSBuild в Worker'е).
/// </summary>
public sealed class SdkVersionResolver
{
    private readonly string _dotnetRoot;
    private readonly Dictionary<string, string> _overrides;
    private List<InstalledSdk>? _cachedSdks;

    public SdkVersionResolver(string dotnetRoot, Dictionary<string, string> overrides)
    {
        _dotnetRoot = dotnetRoot;
        _overrides = overrides;
    }

    /// <summary>Определить SDK major version для .csproj файла.</summary>
    public string ResolveSdkMajorVersion(string csprojPath)
    {
        var tfm = ParseTargetFramework(csprojPath);
        return TfmToSdkMajor(tfm);
    }

    /// <summary>Парсинг TargetFramework из .csproj (чистый XML, без MSBuild).</summary>
    public string ParseTargetFramework(string csprojPath)
    {
        try
        {
            var xml = XDocument.Load(csprojPath);

            // Попробовать <TargetFramework>
            var tfm = xml.Descendants("TargetFramework").FirstOrDefault()?.Value;
            if (!string.IsNullOrEmpty(tfm))
                return tfm;

            // Попробовать <TargetFrameworks> (multi-targeting) — берём первый
            var multiTfm = xml.Descendants("TargetFrameworks").FirstOrDefault()?.Value;
            if (!string.IsNullOrEmpty(multiTfm))
                return multiTfm.Split(';')[0].Trim();

            return "net9.0"; // fallback
        }
        catch
        {
            return "net9.0";
        }
    }

    /// <summary>Определить TFM для всех проектов в solution.</summary>
    public Dictionary<string, string> ResolveSolutionTfms(string solutionPath)
    {
        var result = new Dictionary<string, string>();
        var dir = Path.GetDirectoryName(solutionPath) ?? ".";

        foreach (var line in File.ReadLines(solutionPath))
        {
            // Project("{...}") = "Name", "Path.csproj", "{...}"
            if (!line.TrimStart().StartsWith("Project(")) continue;

            var parts = line.Split('"');
            // parts[5] = относительный путь к .csproj
            if (parts.Length < 6) continue;

            var relativePath = parts[5];
            if (!relativePath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)) continue;

            var fullPath = Path.GetFullPath(Path.Combine(dir, relativePath));
            if (!File.Exists(fullPath)) continue;

            var tfm = ParseTargetFramework(fullPath);
            result[fullPath] = tfm;
        }

        return result;
    }

    /// <summary>Маппинг TFM → major-версия SDK.</summary>
    public static string TfmToSdkMajor(string tfm)
    {
        return tfm.ToLowerInvariant() switch
        {
            "netcoreapp2.2" or "netcoreapp2.1" => "2",
            "netcoreapp3.0" or "netcoreapp3.1" => "3",
            "net5.0" or "net5.0-windows" => "5",
            "net6.0" or "net6.0-windows" => "6",
            "net7.0" or "net7.0-windows" => "7",
            "net8.0" or "net8.0-windows" => "8",
            "net9.0" or "net9.0-windows" => "9",
            "net10.0" or "net10.0-windows" => "10",
            // netstandard — библиотечный TFM, не привязан к конкретному SDK
            // Возвращаем специальный маркер, который должен быть отфильтрован при выборе SDK
            _ when tfm.StartsWith("netstandard") => "netstandard",
            _ when tfm.StartsWith("netcoreapp") => tfm.Replace("netcoreapp", "").Split('.')[0],
            _ when tfm.StartsWith("net") && !tfm.StartsWith("netstandard") =>
                tfm.Replace("net", "").Split('.')[0],
            _ => "9" // fallback
        };
    }

    /// <summary>Является ли TFM реальным runtime-таргетом (не netstandard).</summary>
    public static bool IsRuntimeTfm(string tfm)
    {
        var lower = tfm.ToLowerInvariant();
        return !lower.StartsWith("netstandard") && !lower.StartsWith("netframework");
    }

    /// <summary>Найти конкретный путь к SDK для major-версии.</summary>
    public string? FindSdkPath(string majorVersion)
    {
        // Сначала проверить overrides
        var tfmKey = _overrides.Keys.FirstOrDefault(k =>
            TfmToSdkMajor(k) == majorVersion);
        if (tfmKey != null && _overrides.TryGetValue(tfmKey, out var overridePath))
            return overridePath;

        // Поиск в dotnet/sdk/
        var sdks = GetInstalledSdks();
        var match = sdks
            .Where(s => s.Major == majorVersion)
            .OrderByDescending(s => s.Version)
            .FirstOrDefault();

        return match?.Path;
    }

    /// <summary>Получить список установленных SDK.</summary>
    public List<InstalledSdk> GetInstalledSdks()
    {
        if (_cachedSdks != null) return _cachedSdks;

        var sdkDir = Path.Combine(_dotnetRoot, "sdk");
        _cachedSdks = new List<InstalledSdk>();

        if (!Directory.Exists(sdkDir))
            return _cachedSdks;

        foreach (var dir in Directory.GetDirectories(sdkDir))
        {
            var name = Path.GetFileName(dir);
            if (!char.IsDigit(name[0])) continue;

            // Проверить наличие MSBuild.dll
            if (!File.Exists(Path.Combine(dir, "MSBuild.dll"))) continue;

            var parts = name.Split('.');
            _cachedSdks.Add(new InstalledSdk
            {
                Version = name,
                Major = parts[0],
                Path = dir
            });
        }

        return _cachedSdks;
    }
}

public sealed class InstalledSdk
{
    public string Version { get; set; } = "";
    public string Major { get; set; } = "";
    public string Path { get; set; } = "";
}
