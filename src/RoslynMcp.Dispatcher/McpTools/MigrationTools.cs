using System.ComponentModel;
using ModelContextProtocol.Server;
using RoslynMcp.Contracts.Constants;
using RoslynMcp.Dispatcher.Routing;

namespace RoslynMcp.Dispatcher.McpTools;

[McpServerToolType]
public sealed class MigrationTools
{
    private readonly WorkerProcessManager _workerManager;
    private readonly SdkVersionResolver _resolver;

    public MigrationTools(WorkerProcessManager workerManager, SdkVersionResolver resolver)
    {
        _workerManager = workerManager;
        _resolver = resolver;
    }

    [McpServerTool(Name = ToolNames.AnalyzePortability)]
    [Description("Analyze code compatibility when porting between .NET versions. " +
                 "E.g., from .NET 9 to .NET Core 3.1. Shows incompatible APIs, " +
                 "C# syntax issues, NuGet packages.")]
    public Task<string> AnalyzePortability(
        [Description("Path to source .sln/.csproj (porting FROM)")] string sourcePath,
        [Description("Path to target .sln/.csproj (porting TO)")] string targetPath,
        [Description("Full type name to analyze")] string typeName,
        CancellationToken ct = default)
    {
        // Full implementation in PART 5
        return Task.FromResult("NOT IMPLEMENTED YET - see PART 5");
    }

    [McpServerTool(Name = ToolNames.TransferCode)]
    [Description("Transfer a type (class, interface) from one project to another " +
                 "with automatic C# syntax and API adaptation.")]
    public Task<string> TransferCode(
        [Description("Path to source .sln/.csproj")] string sourcePath,
        [Description("Path to target .sln/.csproj")] string targetPath,
        [Description("Full type name")] string typeName,
        CancellationToken ct = default)
    {
        return Task.FromResult("NOT IMPLEMENTED YET - see PART 5");
    }

    [McpServerTool(Name = ToolNames.DowngradeSyntax)]
    [Description("Downgrade C# syntax version. E.g., C# 13 to C# 8 for .NET Core 3.1.")]
    public Task<string> DowngradeSyntax(
        [Description("C# source code")] string code,
        [Description("Target C# version: CSharp8, CSharp9, etc.")] string targetVersion,
        CancellationToken ct = default)
    {
        return Task.FromResult("NOT IMPLEMENTED YET - see PART 5");
    }
}
