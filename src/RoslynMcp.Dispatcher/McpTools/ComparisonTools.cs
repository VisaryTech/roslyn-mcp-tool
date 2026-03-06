using System.ComponentModel;
using System.Xml.Linq;
using ModelContextProtocol.Server;
using RoslynMcp.Contracts.Constants;
using RoslynMcp.Contracts.IPC;
using RoslynMcp.Dispatcher.Routing;

namespace RoslynMcp.Dispatcher.McpTools;

[McpServerToolType]
public sealed class ComparisonTools
{
    private readonly WorkerProcessManager _workerManager;
    private readonly SdkVersionResolver _resolver;

    public ComparisonTools(WorkerProcessManager workerManager, SdkVersionResolver resolver)
    {
        _workerManager = workerManager;
        _resolver = resolver;
    }

    [McpServerTool(Name = ToolNames.CompareTypes)]
    [Description("Compare two types from different solutions. Shows member differences, " +
                 "missing/added members, and signature changes. " +
                 "Useful for comparing types between vis-4-yanao and vis-9-api.")]
    public async Task<string> CompareTypes(
        [Description("Path to .sln/.csproj of first solution (source)")] string sourcePath,
        [Description("Path to .sln/.csproj of second solution (target)")] string targetPath,
        [Description("Full type name to compare, e.g. MyApp.Services.OrderService")] string typeName,
        CancellationToken ct = default)
    {
        // Загрузить и извлечь тип из source
        var loadSourceReq = new WorkerRequest
        {
            Command = WorkerCommands.LoadSolution,
            SolutionOrProjectPath = sourcePath
        };
        await _workerManager.SendCommandAsync(loadSourceReq, sourcePath, ct);

        var getMembersSourceReq = new WorkerRequest
        {
            Command = WorkerCommands.GetMembers,
            SolutionOrProjectPath = sourcePath,
            TypeName = typeName,
            IncludeSource = false
        };
        var sourceResp = await _workerManager.SendCommandAsync(getMembersSourceReq, sourcePath, ct);

        // Загрузить и извлечь тип из target
        var loadTargetReq = new WorkerRequest
        {
            Command = WorkerCommands.LoadSolution,
            SolutionOrProjectPath = targetPath
        };
        await _workerManager.SendCommandAsync(loadTargetReq, targetPath, ct);

        var getMembersTargetReq = new WorkerRequest
        {
            Command = WorkerCommands.GetMembers,
            SolutionOrProjectPath = targetPath,
            TypeName = typeName,
            IncludeSource = false
        };
        var targetResp = await _workerManager.SendCommandAsync(getMembersTargetReq, targetPath, ct);

        // Построить diff
        var lines = new List<string>
        {
            $"## Сравнение типа: {typeName}",
            $"Source: {Path.GetFileName(sourcePath)}",
            $"Target: {Path.GetFileName(targetPath)}",
            ""
        };

        var sourceMembers = sourceResp.Members ?? new List<Contracts.Models.MemberInfo>();
        var targetMembers = targetResp.Members ?? new List<Contracts.Models.MemberInfo>();

        if (!sourceResp.Success && !targetResp.Success)
            return $"ERROR: Type '{typeName}' not found in either solution";

        if (!sourceResp.Success)
        {
            lines.Add($"Type NOT FOUND in source ({Path.GetFileName(sourcePath)})");
            lines.Add($"Type EXISTS in target with {targetMembers.Count} members");
            return string.Join("\n", lines);
        }

        if (!targetResp.Success)
        {
            lines.Add($"Type EXISTS in source with {sourceMembers.Count} members");
            lines.Add($"Type NOT FOUND in target ({Path.GetFileName(targetPath)})");
            return string.Join("\n", lines);
        }

        var sourceByName = sourceMembers.ToDictionary(m => m.Signature ?? m.Name, m => m);
        var targetByName = targetMembers.ToDictionary(m => m.Signature ?? m.Name, m => m);

        // Только в source
        var onlyInSource = sourceByName.Keys.Except(targetByName.Keys).ToList();
        if (onlyInSource.Count > 0)
        {
            lines.Add($"### Только в Source ({onlyInSource.Count}):");
            foreach (var sig in onlyInSource)
                lines.Add($"  + {sig}");
            lines.Add("");
        }

        // Только в target
        var onlyInTarget = targetByName.Keys.Except(sourceByName.Keys).ToList();
        if (onlyInTarget.Count > 0)
        {
            lines.Add($"### Только в Target ({onlyInTarget.Count}):");
            foreach (var sig in onlyInTarget)
                lines.Add($"  - {sig}");
            lines.Add("");
        }

        // Общие
        var common = sourceByName.Keys.Intersect(targetByName.Keys).ToList();
        lines.Add($"### Общие члены: {common.Count}");

        if (onlyInSource.Count == 0 && onlyInTarget.Count == 0)
            lines.Add("Типы идентичны по набору членов.");

        return string.Join("\n", lines);
    }

    [McpServerTool(Name = ToolNames.DiffFiles)]
    [Description("Diff between two files from different solutions or paths. " +
                 "Shows added, removed, and changed lines.")]
    public Task<string> DiffFiles(
        [Description("Path to first file")] string filePathA,
        [Description("Path to second file")] string filePathB,
        CancellationToken ct = default)
    {
        if (!File.Exists(filePathA))
            return Task.FromResult($"ERROR: File not found: {filePathA}");
        if (!File.Exists(filePathB))
            return Task.FromResult($"ERROR: File not found: {filePathB}");

        var linesA = File.ReadAllLines(filePathA);
        var linesB = File.ReadAllLines(filePathB);

        var result = new List<string>
        {
            $"## Diff: {Path.GetFileName(filePathA)} vs {Path.GetFileName(filePathB)}",
            $"--- {filePathA} ({linesA.Length} lines)",
            $"+++ {filePathB} ({linesB.Length} lines)",
            ""
        };

        // Простой line-by-line diff (LCS-based)
        var diff = ComputeSimpleDiff(linesA, linesB);
        result.AddRange(diff);

        if (diff.Count == 0)
            result.Add("Files are identical.");

        return Task.FromResult(string.Join("\n", result));
    }

    [McpServerTool(Name = ToolNames.SuggestNugetCompatibility)]
    [Description("Check NuGet package compatibility when migrating between projects. " +
                 "Compares PackageReference lists from two .csproj files.")]
    public Task<string> SuggestNugetCompatibility(
        [Description("Path to source .csproj")] string sourceCsproj,
        [Description("Path to target .csproj")] string targetCsproj,
        CancellationToken ct = default)
    {
        if (!File.Exists(sourceCsproj))
            return Task.FromResult($"ERROR: File not found: {sourceCsproj}");
        if (!File.Exists(targetCsproj))
            return Task.FromResult($"ERROR: File not found: {targetCsproj}");

        var sourcePackages = ParsePackageReferences(sourceCsproj);
        var targetPackages = ParsePackageReferences(targetCsproj);

        var sourceTfm = _resolver.ParseTargetFramework(sourceCsproj);
        var targetTfm = _resolver.ParseTargetFramework(targetCsproj);

        var lines = new List<string>
        {
            $"## NuGet Compatibility Report",
            $"Source: {Path.GetFileName(sourceCsproj)} ({sourceTfm})",
            $"Target: {Path.GetFileName(targetCsproj)} ({targetTfm})",
            ""
        };

        // Пакеты в source, отсутствующие в target
        var missing = sourcePackages
            .Where(sp => !targetPackages.Any(tp =>
                tp.Name.Equals(sp.Name, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (missing.Count > 0)
        {
            lines.Add($"### Отсутствуют в Target ({missing.Count}):");
            foreach (var pkg in missing)
                lines.Add($"  [MISSING] {pkg.Name} {pkg.Version}");
            lines.Add("");
        }

        // Пакеты с разными версиями
        var versionDiffs = new List<(string Name, string SourceVer, string TargetVer)>();
        foreach (var sp in sourcePackages)
        {
            var tp = targetPackages.FirstOrDefault(t =>
                t.Name.Equals(sp.Name, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(tp.Name) && tp.Version != sp.Version)
                versionDiffs.Add((sp.Name, sp.Version, tp.Version));
        }

        if (versionDiffs.Count > 0)
        {
            lines.Add($"### Разные версии ({versionDiffs.Count}):");
            foreach (var d in versionDiffs)
                lines.Add($"  [VERSION] {d.Name}: {d.SourceVer} -> {d.TargetVer}");
            lines.Add("");
        }

        // Совпадающие
        var matching = sourcePackages
            .Where(sp => targetPackages.Any(tp =>
                tp.Name.Equals(sp.Name, StringComparison.OrdinalIgnoreCase) &&
                tp.Version == sp.Version))
            .ToList();

        lines.Add($"### Совпадают: {matching.Count} пакетов");

        if (missing.Count == 0 && versionDiffs.Count == 0)
            lines.Add("\nВсе пакеты совместимы!");
        else if (missing.Count > 0)
            lines.Add($"\nДобавьте {missing.Count} отсутствующих пакетов в целевой проект.");

        return Task.FromResult(string.Join("\n", lines));
    }

    // --- Вспомогательные ---

    private static List<(string Name, string Version)> ParsePackageReferences(string csprojPath)
    {
        try
        {
            var xml = XDocument.Load(csprojPath);
            return xml.Descendants("PackageReference")
                .Select(el => (
                    Name: el.Attribute("Include")?.Value ?? "",
                    Version: el.Attribute("Version")?.Value ?? ""
                ))
                .Where(p => !string.IsNullOrEmpty(p.Name))
                .ToList();
        }
        catch
        {
            return new List<(string, string)>();
        }
    }

    private static List<string> ComputeSimpleDiff(string[] linesA, string[] linesB)
    {
        var result = new List<string>();
        int i = 0, j = 0;
        int chunkStart = -1;
        var chunk = new List<string>();

        while (i < linesA.Length || j < linesB.Length)
        {
            if (i < linesA.Length && j < linesB.Length && linesA[i] == linesB[j])
            {
                // Flush accumulated diff chunk
                if (chunk.Count > 0)
                {
                    result.Add($"@@ lines {chunkStart + 1} @@");
                    result.AddRange(chunk);
                    result.Add("");
                    chunk.Clear();
                    chunkStart = -1;
                }
                i++;
                j++;
            }
            else
            {
                if (chunkStart == -1) chunkStart = Math.Max(i, j);

                // Ищем следующее совпадение
                var foundInB = -1;
                for (int k = j; k < Math.Min(j + 10, linesB.Length); k++)
                {
                    if (i < linesA.Length && linesA[i] == linesB[k])
                    {
                        foundInB = k;
                        break;
                    }
                }

                if (foundInB >= 0)
                {
                    // Строки добавлены в B
                    while (j < foundInB)
                    {
                        chunk.Add($"+ {linesB[j]}");
                        j++;
                    }
                }
                else if (i < linesA.Length)
                {
                    // Строка удалена из A
                    chunk.Add($"- {linesA[i]}");
                    i++;

                    // Проверим, есть ли замена в B
                    if (j < linesB.Length)
                    {
                        chunk.Add($"+ {linesB[j]}");
                        j++;
                    }
                }
                else
                {
                    // Строка добавлена в B (конец файла A)
                    chunk.Add($"+ {linesB[j]}");
                    j++;
                }

                // Ограничить размер diff
                if (result.Count + chunk.Count > 500)
                {
                    result.Add($"@@ lines {chunkStart + 1} @@");
                    result.AddRange(chunk);
                    result.Add("");
                    result.Add($"... diff truncated (>{500} lines) ...");
                    return result;
                }
            }
        }

        // Flush remaining chunk
        if (chunk.Count > 0)
        {
            result.Add($"@@ lines {chunkStart + 1} @@");
            result.AddRange(chunk);
        }

        return result;
    }
}
