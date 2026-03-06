using System.ComponentModel;
using ModelContextProtocol.Server;
using RoslynMcp.Contracts.Constants;
using RoslynMcp.Contracts.IPC;
using RoslynMcp.Dispatcher.Routing;

namespace RoslynMcp.Dispatcher.McpTools;

[McpServerToolType]
public sealed class AnalysisTools
{
    private readonly WorkerProcessManager _workerManager;

    public AnalysisTools(WorkerProcessManager workerManager)
    {
        _workerManager = workerManager;
    }

    [McpServerTool(Name = ToolNames.GetDiagnostics)]
    [Description("Get compilation errors and warnings for a project via Roslyn. " +
                 "Solution must be loaded first via roslyn_load_solution.")]
    public async Task<string> GetDiagnostics(
        [Description("Path to .sln or .csproj")] string path,
        [Description("Project name (optional, if .sln loaded)")] string? projectName = null,
        [Description("Filter: Error, Warning, Info")] string? severity = null,
        [Description("Max results")] int maxResults = 50,
        CancellationToken ct = default)
    {
        var request = new WorkerRequest
        {
            Command = WorkerCommands.GetDiagnostics,
            SolutionOrProjectPath = path,
            ProjectName = projectName,
            Severity = severity,
            MaxResults = maxResults
        };

        var response = await _workerManager.SendCommandAsync(request, path, ct);

        if (!response.Success)
            return $"ERROR: {response.Error}";

        if (response.Diagnostics == null || response.Diagnostics.Count == 0)
            return "No diagnostics found";

        var lines = new List<string> { $"Found {response.Diagnostics.Count} diagnostics:", "" };

        foreach (var d in response.Diagnostics)
        {
            var icon = d.Severity switch { "Error" => "[ERROR]", "Warning" => "[WARN]", _ => "[INFO]" };
            var file = d.FilePath != null ? Path.GetFileName(d.FilePath) : "?";
            lines.Add($"{icon} {d.Id} ({d.Severity}) at {file}:{d.Line}:{d.Column}");
            lines.Add($"   {d.Message}");
        }

        return string.Join("\n", lines);
    }

    [McpServerTool(Name = ToolNames.ValidateFile)]
    [Description("Validate a specific .cs file for errors and warnings via Roslyn. " +
                 "Solution must be loaded first.")]
    public async Task<string> ValidateFile(
        [Description("Path to .sln or .csproj (loaded earlier)")] string solutionPath,
        [Description("Path to .cs file to validate")] string filePath,
        CancellationToken ct = default)
    {
        var request = new WorkerRequest
        {
            Command = WorkerCommands.ValidateFile,
            SolutionOrProjectPath = solutionPath,
            FilePath = filePath
        };

        var response = await _workerManager.SendCommandAsync(request, solutionPath, ct);

        if (!response.Success)
            return $"ERROR: {response.Error}";

        if (response.Diagnostics == null || response.Diagnostics.Count == 0)
            return $"{Path.GetFileName(filePath)} - valid, no issues";

        var lines = new List<string>();
        foreach (var d in response.Diagnostics)
        {
            lines.Add($"[{d.Severity}] {d.Id} Line {d.Line}: {d.Message}");
        }

        return string.Join("\n", lines);
    }

    [McpServerTool(Name = ToolNames.BatchValidate)]
    [Description("Validate multiple .cs files in one call. Returns errors and warnings for each file. " +
                 "Solution must be loaded first.")]
    public async Task<string> BatchValidate(
        [Description("Path to .sln or .csproj (loaded earlier)")] string solutionPath,
        [Description("Array of .cs file paths to validate")] string[] filePaths,
        CancellationToken ct = default)
    {
        var request = new WorkerRequest
        {
            Command = WorkerCommands.BatchValidate,
            SolutionOrProjectPath = solutionPath,
            FilePaths = filePaths.ToList()
        };

        var response = await _workerManager.SendCommandAsync(request, solutionPath, ct);

        if (!response.Success)
            return $"ERROR: {response.Error}";

        if (response.Diagnostics == null || response.Diagnostics.Count == 0)
            return response.Text ?? "All files valid";

        // Группировка по файлам
        var grouped = response.Diagnostics
            .GroupBy(d => d.FilePath ?? "unknown")
            .OrderBy(g => g.Key);

        var lines = new List<string> { $"{response.Text}\n" };
        foreach (var group in grouped)
        {
            lines.Add($"## {Path.GetFileName(group.Key)}");
            foreach (var d in group)
            {
                var icon = d.Severity == "Error" ? "[ERROR]" : "[WARN]";
                lines.Add($"  {icon} {d.Id} Line {d.Line}: {d.Message}");
            }
            lines.Add("");
        }

        return string.Join("\n", lines);
    }
}
