using RoslynMcp.Contracts.Constants;
using RoslynMcp.Contracts.IPC;
using RoslynMcp.Worker.Handlers;
using RoslynMcp.Worker.Services;

namespace RoslynMcp.Worker;

/// <summary>
/// Маршрутизирует WorkerRequest к соответствующему обработчику.
/// </summary>
public sealed class CommandDispatcher : IDisposable
{
    private readonly WorkspaceManager _workspace;
    private readonly SolutionHandler _solutionHandler;
    private readonly AnalysisHandler _analysisHandler;
    private readonly NavigationHandler _navigationHandler;
    private readonly RefactoringHandler _refactoringHandler;
    private readonly MigrationHandler _migrationHandler;

    public CommandDispatcher(TextWriter logger)
    {
        _workspace = new WorkspaceManager(logger);
        _solutionHandler = new SolutionHandler(_workspace, logger);
        _analysisHandler = new AnalysisHandler(_workspace, logger);
        _navigationHandler = new NavigationHandler(_workspace, logger);
        _refactoringHandler = new RefactoringHandler(_workspace, logger);
        _migrationHandler = new MigrationHandler(_workspace, logger);
    }

    public async Task<WorkerResponse> HandleAsync(WorkerRequest request, CancellationToken ct)
    {
        return request.Command switch
        {
            // Управление
            WorkerCommands.Ping => WorkerResponse.Ok("pong"),
            WorkerCommands.GetStatus => GetStatus(),

            // Загрузка solution/project
            WorkerCommands.LoadSolution => await _solutionHandler.LoadSolutionAsync(request, ct),
            WorkerCommands.LoadProject => await _solutionHandler.LoadProjectAsync(request, ct),
            WorkerCommands.UnloadSolution => _solutionHandler.Unload(),

            // Анализ
            WorkerCommands.GetDiagnostics => await _analysisHandler.GetDiagnosticsAsync(request, ct),
            WorkerCommands.ValidateFile => await _analysisHandler.ValidateFileAsync(request, ct),
            WorkerCommands.BatchValidate => await _analysisHandler.BatchValidateAsync(request, ct),

            // Навигация
            WorkerCommands.FindReferences => await _navigationHandler.FindReferencesAsync(request, ct),
            WorkerCommands.GoToDefinition => await _navigationHandler.GoToDefinitionAsync(request, ct),
            WorkerCommands.GetMembers => await _navigationHandler.GetMembersAsync(request, ct),
            WorkerCommands.SearchSymbols => await _navigationHandler.SearchSymbolsAsync(request, ct),
            WorkerCommands.FindImplementations => await _navigationHandler.FindImplementationsAsync(request, ct),
            WorkerCommands.GetTypeHierarchy => await _navigationHandler.GetTypeHierarchyAsync(request, ct),
            WorkerCommands.GetMethodBody => await _navigationHandler.GetMethodBodyAsync(request, ct),

            // Рефакторинг
            WorkerCommands.Rename => await _refactoringHandler.RenameAsync(request, ct),

            // Миграция
            WorkerCommands.ExtractTypeWithDependencies =>
                await _migrationHandler.ExtractTypeAsync(request, ct),
            WorkerCommands.CheckCompatibility =>
                await _migrationHandler.CheckCompatibilityAsync(request, ct),
            WorkerCommands.DowngradeSyntax =>
                await _migrationHandler.DowngradeSyntaxAsync(request, ct),

            _ => WorkerResponse.Fail($"Unknown command: {request.Command}")
        };
    }

    private WorkerResponse GetStatus()
    {
        return new WorkerResponse
        {
            Success = true,
            Text = _workspace.IsLoaded
                ? $"Loaded: {_workspace.LoadedPath}"
                : "No solution loaded",
            MemoryMb = Math.Round(GC.GetTotalMemory(false) / 1024.0 / 1024.0, 1)
        };
    }

    public void Dispose() => _workspace.Dispose();
}
