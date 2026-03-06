using System.ComponentModel;
using ModelContextProtocol.Server;
using RoslynMcp.Contracts.Constants;
using RoslynMcp.Contracts.IPC;
using RoslynMcp.Dispatcher.Routing;

namespace RoslynMcp.Dispatcher.McpTools;

[McpServerToolType]
public sealed class RefactoringTools
{
    private readonly WorkerProcessManager _workerManager;

    public RefactoringTools(WorkerProcessManager workerManager)
    {
        _workerManager = workerManager;
    }

    [McpServerTool(Name = ToolNames.Rename)]
    [Description("Rename a symbol (class, method, property, variable) and update all references across the solution.")]
    public async Task<string> Rename(
        [Description("Path to .sln or .csproj")] string solutionPath,
        [Description("Path to .cs file with the symbol")] string filePath,
        [Description("Symbol line (1-based)")] int line,
        [Description("Symbol column (1-based)")] int column,
        [Description("New name")] string newName,
        CancellationToken ct = default)
    {
        var request = new WorkerRequest
        {
            Command = WorkerCommands.Rename,
            SolutionOrProjectPath = solutionPath,
            FilePath = filePath,
            Line = line,
            Column = column,
            NewName = newName
        };

        var response = await _workerManager.SendCommandAsync(request, solutionPath, ct);

        if (!response.Success) return $"ERROR: {response.Error}";

        var result = response.Text ?? "Rename completed";

        if (response.ModifiedFiles?.Count > 0)
        {
            result += "\n\nModified files:\n" +
                string.Join("\n", response.ModifiedFiles.Select(f => $"  - {f}"));
        }

        return result;
    }
}
