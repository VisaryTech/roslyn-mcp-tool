using System.ComponentModel;
using ModelContextProtocol.Server;
using RoslynMcp.Contracts.Constants;
using RoslynMcp.Contracts.IPC;
using RoslynMcp.Dispatcher.Routing;

namespace RoslynMcp.Dispatcher.McpTools;

[McpServerToolType]
public sealed class NavigationTools
{
    private readonly WorkerProcessManager _workerManager;

    public NavigationTools(WorkerProcessManager workerManager)
    {
        _workerManager = workerManager;
    }

    [McpServerTool(Name = ToolNames.FindReferences)]
    [Description("Find all usages of a symbol (class, method, property) across the solution.")]
    public async Task<string> FindReferences(
        [Description("Path to .sln or .csproj")] string solutionPath,
        [Description("Path to .cs file where the symbol is")] string filePath,
        [Description("Line number (1-based)")] int line,
        [Description("Column number (1-based)")] int column = 1,
        CancellationToken ct = default)
    {
        var request = new WorkerRequest
        {
            Command = WorkerCommands.FindReferences,
            SolutionOrProjectPath = solutionPath,
            FilePath = filePath,
            Line = line,
            Column = column
        };

        var response = await _workerManager.SendCommandAsync(request, solutionPath, ct);
        if (!response.Success) return $"ERROR: {response.Error}";

        if (response.References == null || response.References.Count == 0)
            return "No references found";

        var lines = response.References
            .Select(r => $"  {Path.GetFileName(r.FilePath)}:{r.Line}:{r.Column}  {r.Preview}")
            .ToList();

        return $"{response.Text}\n\n{string.Join("\n", lines)}";
    }

    [McpServerTool(Name = ToolNames.GoToDefinition)]
    [Description("Go to definition of a symbol. Find the file and line where a class, method, or property is declared.")]
    public async Task<string> GoToDefinition(
        [Description("Path to .sln or .csproj")] string solutionPath,
        [Description("Path to .cs file")] string filePath,
        [Description("Line number (1-based)")] int line,
        [Description("Column number (1-based)")] int column = 1,
        CancellationToken ct = default)
    {
        var request = new WorkerRequest
        {
            Command = WorkerCommands.GoToDefinition,
            SolutionOrProjectPath = solutionPath,
            FilePath = filePath,
            Line = line,
            Column = column
        };

        var response = await _workerManager.SendCommandAsync(request, solutionPath, ct);
        if (!response.Success) return $"ERROR: {response.Error}";
        return response.Text ?? "Definition not found";
    }

    [McpServerTool(Name = ToolNames.GetMembers)]
    [Description("Get all members of a type (methods, properties, fields) with signatures. " +
                 "Optionally include source code for each member.")]
    public async Task<string> GetMembers(
        [Description("Path to .sln or .csproj")] string solutionPath,
        [Description("Full type name, e.g. MyApp.Services.OrderService")] string typeName,
        [Description("Include source code of each member")] bool includeSource = false,
        CancellationToken ct = default)
    {
        var request = new WorkerRequest
        {
            Command = WorkerCommands.GetMembers,
            SolutionOrProjectPath = solutionPath,
            TypeName = typeName,
            IncludeSource = includeSource
        };

        var response = await _workerManager.SendCommandAsync(request, solutionPath, ct);
        if (!response.Success) return $"ERROR: {response.Error}";

        if (response.Members == null || response.Members.Count == 0)
            return $"No members found for '{typeName}'";

        var lines = new List<string> { $"{response.Text}\n" };

        foreach (var m in response.Members)
        {
            var mods = new List<string>();
            if (m.IsStatic) mods.Add("static");
            if (m.IsAbstract) mods.Add("abstract");
            if (m.IsVirtual) mods.Add("virtual");
            if (m.IsOverride) mods.Add("override");
            if (m.IsAsync) mods.Add("async");

            var modsStr = mods.Count > 0 ? $" ({string.Join(", ", mods)})" : "";
            lines.Add($"  [{m.Kind}] {m.Accessibility} {m.Signature}{modsStr}");

            if (includeSource && m.SourceCode != null)
            {
                lines.Add("  ```csharp");
                lines.Add($"  {m.SourceCode}");
                lines.Add("  ```");
            }
        }

        return string.Join("\n", lines);
    }

    [McpServerTool(Name = ToolNames.SearchSymbols)]
    [Description("Search symbols by name with wildcard pattern: *Service, Get*, *Order*")]
    public async Task<string> SearchSymbols(
        [Description("Path to .sln or .csproj")] string solutionPath,
        [Description("Search pattern: *Service, Get*, *Order*")] string pattern,
        [Description("Max results")] int maxResults = 30,
        CancellationToken ct = default)
    {
        var request = new WorkerRequest
        {
            Command = WorkerCommands.SearchSymbols,
            SolutionOrProjectPath = solutionPath,
            SearchPattern = pattern,
            MaxResults = maxResults
        };

        var response = await _workerManager.SendCommandAsync(request, solutionPath, ct);
        if (!response.Success) return $"ERROR: {response.Error}";

        if (response.Symbols == null || response.Symbols.Count == 0)
            return $"No symbols matching '{pattern}'";

        var lines = new List<string> { $"{response.Text}\n" };
        foreach (var s in response.Symbols)
        {
            var file = s.FilePath != null ? $" at {Path.GetFileName(s.FilePath)}:{s.Line}" : "";
            lines.Add($"  [{s.Kind}] {s.FullName} ({s.Accessibility}){file}");
        }

        return string.Join("\n", lines);
    }

    [McpServerTool(Name = ToolNames.FindImplementations)]
    [Description("Find all implementations of an interface or overrides of a method.")]
    public async Task<string> FindImplementations(
        [Description("Path to .sln or .csproj")] string solutionPath,
        [Description("Symbol name (interface or method)")] string symbolName,
        CancellationToken ct = default)
    {
        var request = new WorkerRequest
        {
            Command = WorkerCommands.FindImplementations,
            SolutionOrProjectPath = solutionPath,
            SymbolName = symbolName
        };

        var response = await _workerManager.SendCommandAsync(request, solutionPath, ct);
        if (!response.Success) return $"ERROR: {response.Error}";
        return response.Text ?? "No implementations found";
    }
}
