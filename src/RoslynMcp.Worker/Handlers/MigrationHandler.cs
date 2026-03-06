using RoslynMcp.Contracts.IPC;
using RoslynMcp.Worker.Services;

namespace RoslynMcp.Worker.Handlers;

/// <summary>
/// Обработчики команд миграции. Полная реализация — в PART 5.
/// </summary>
public sealed class MigrationHandler
{
    private readonly WorkspaceManager _workspace;
    private readonly TextWriter _logger;

    public MigrationHandler(WorkspaceManager workspace, TextWriter logger)
    {
        _workspace = workspace;
        _logger = logger;
    }

    public Task<WorkerResponse> ExtractTypeAsync(WorkerRequest request, CancellationToken ct)
    {
        return Task.FromResult(WorkerResponse.Fail("Not implemented yet — see PART 5"));
    }

    public Task<WorkerResponse> CheckCompatibilityAsync(WorkerRequest request, CancellationToken ct)
    {
        return Task.FromResult(WorkerResponse.Fail("Not implemented yet — see PART 5"));
    }

    public Task<WorkerResponse> DowngradeSyntaxAsync(WorkerRequest request, CancellationToken ct)
    {
        return Task.FromResult(WorkerResponse.Fail("Not implemented yet — see PART 5"));
    }
}
