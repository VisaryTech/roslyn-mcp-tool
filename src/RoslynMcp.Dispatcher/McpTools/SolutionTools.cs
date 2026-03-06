using System.ComponentModel;
using ModelContextProtocol.Server;
using RoslynMcp.Contracts.Constants;
using RoslynMcp.Contracts.IPC;
using RoslynMcp.Dispatcher.Routing;

namespace RoslynMcp.Dispatcher.McpTools;

[McpServerToolType]
public sealed class SolutionTools
{
    private readonly WorkerProcessManager _workerManager;
    private readonly SdkVersionResolver _resolver;

    public SolutionTools(WorkerProcessManager workerManager, SdkVersionResolver resolver)
    {
        _workerManager = workerManager;
        _resolver = resolver;
    }

    [McpServerTool(Name = ToolNames.LoadSolution)]
    [Description("Load a .NET solution (.sln) or project (.csproj) for Roslyn analysis. " +
                 "Automatically detects TargetFramework and starts Worker with the right SDK. " +
                 "Supports .NET Core 2.2, 3.1, 5, 7, 8, 9, 10.")]
    public async Task<string> LoadSolution(
        [Description("Full path to .sln or .csproj file")] string path,
        CancellationToken ct = default)
    {
        if (!File.Exists(path))
            return $"ERROR: File not found: {path}";

        var request = new WorkerRequest
        {
            Command = path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase)
                ? WorkerCommands.LoadSolution
                : WorkerCommands.LoadProject,
            SolutionOrProjectPath = path
        };

        var response = await _workerManager.SendCommandAsync(request, path, ct);

        if (!response.Success)
            return $"ERROR: {response.Error}\n{response.ErrorDetails}";

        if (response.SolutionMetadata != null)
        {
            var meta = response.SolutionMetadata;
            var lines = new List<string>
            {
                $"Loaded: {Path.GetFileName(meta.SolutionPath)}",
                $"Projects: {meta.Projects.Count}, Source files: {meta.TotalSourceFiles}",
                $"Target frameworks: {string.Join(", ", meta.TargetFrameworks)}",
                ""
            };

            foreach (var p in meta.Projects)
            {
                lines.Add($"  {p.Name} [{p.TargetFramework}] - {p.SourceFileCount} files");
            }

            return string.Join("\n", lines);
        }

        return response.Text ?? "Solution loaded";
    }

    [McpServerTool(Name = ToolNames.ListProjects)]
    [Description("List projects in a loaded solution with details: " +
                 "TargetFramework, file count, NuGet packages, project references.")]
    public async Task<string> ListProjects(
        [Description("Path to .sln file")] string solutionPath,
        CancellationToken ct = default)
    {
        var request = new WorkerRequest
        {
            Command = WorkerCommands.LoadSolution,
            SolutionOrProjectPath = solutionPath
        };

        var response = await _workerManager.SendCommandAsync(request, solutionPath, ct);

        if (!response.Success)
            return $"ERROR: {response.Error}";

        if (response.Projects == null || response.Projects.Count == 0)
            return "No projects found";

        var lines = new List<string>();
        foreach (var p in response.Projects)
        {
            lines.Add($"## {p.Name}");
            lines.Add($"  Path: {p.Path}");
            lines.Add($"  TFM: {p.TargetFramework}");
            lines.Add($"  C# version: {p.LanguageVersion ?? "default"}");
            lines.Add($"  Files: {p.SourceFileCount}");
            lines.Add($"  Output: {p.OutputType ?? "Library"}");

            if (p.ProjectReferences?.Count > 0)
                lines.Add($"  References: {string.Join(", ", p.ProjectReferences)}");

            if (p.NuGetPackages?.Count > 0)
            {
                lines.Add($"  NuGet packages ({p.NuGetPackages.Count}):");
                foreach (var pkg in p.NuGetPackages.Take(20))
                    lines.Add($"    - {pkg.Name} {pkg.Version}");
                if (p.NuGetPackages.Count > 20)
                    lines.Add($"    ... and {p.NuGetPackages.Count - 20} more");
            }
            lines.Add("");
        }

        return string.Join("\n", lines);
    }

    [McpServerTool(Name = ToolNames.GetSdkStatus)]
    [Description("Show MCP Roslyn status: installed .NET SDKs, running Worker processes, memory usage.")]
    public string GetSdkStatus()
    {
        var sdks = _resolver.GetInstalledSdks();
        var workers = _workerManager.GetWorkerStatuses();

        var lines = new List<string>
        {
            "## Installed .NET SDKs",
            ""
        };

        foreach (var sdk in sdks.OrderBy(s => s.Version))
            lines.Add($"  - {sdk.Version} ({sdk.Path})");

        lines.Add("");
        lines.Add("## Worker processes");
        lines.Add("");

        if (workers.Count == 0)
        {
            lines.Add("  No running Workers");
        }
        else
        {
            foreach (var (name, running) in workers)
                lines.Add($"  - {name}: {(running ? "running" : "stopped")}");
        }

        lines.Add("");
        lines.Add($"Dispatcher memory: {GC.GetTotalMemory(false) / 1024.0 / 1024.0:F1} MB");

        return string.Join("\n", lines);
    }
}
