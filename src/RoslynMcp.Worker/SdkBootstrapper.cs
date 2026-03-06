using Microsoft.Build.Locator;

namespace RoslynMcp.Worker;

/// <summary>
/// Инициализация MSBuild SDK. ДОЛЖЕН вызываться ДО любого using Microsoft.CodeAnalysis!
/// </summary>
public static class SdkBootstrapper
{
    public static void Initialize(string? sdkPath, string? sdkVersion)
    {
        if (MSBuildLocator.IsRegistered)
            return;

        var instances = MSBuildLocator.QueryVisualStudioInstances().ToList();

        Console.Error.WriteLine($"[SdkBootstrapper] Found {instances.Count} MSBuild instances:");
        foreach (var inst in instances)
            Console.Error.WriteLine($"  - v{inst.Version} at {inst.MSBuildPath}");

        VisualStudioInstance? target = null;

        // Стратегия 1: Точный путь к SDK
        if (!string.IsNullOrEmpty(sdkPath))
        {
            target = instances.FirstOrDefault(i =>
                i.MSBuildPath.StartsWith(sdkPath, StringComparison.OrdinalIgnoreCase));

            if (target == null)
            {
                // Прямая регистрация по пути
                Console.Error.WriteLine($"[SdkBootstrapper] Registering MSBuild directly from: {sdkPath}");
                MSBuildLocator.RegisterMSBuildPath(sdkPath);
                return;
            }
        }

        // Стратегия 2: По major-версии SDK
        if (target == null && !string.IsNullOrEmpty(sdkVersion))
        {
            var majorMinor = sdkVersion.Split('.') is { Length: >= 1 } parts
                ? parts[0] : sdkVersion;

            target = instances
                .Where(i => i.Version.Major.ToString() == majorMinor)
                .OrderByDescending(i => i.Version)
                .FirstOrDefault();
        }

        // Стратегия 3: Последняя доступная версия
        target ??= instances
            .OrderByDescending(i => i.Version)
            .FirstOrDefault();

        if (target == null)
            throw new InvalidOperationException(
                "No MSBuild instance found. Install .NET SDK.");

        Console.Error.WriteLine(
            $"[SdkBootstrapper] Registering MSBuild v{target.Version} from {target.MSBuildPath}");

        MSBuildLocator.RegisterInstance(target);
    }
}
