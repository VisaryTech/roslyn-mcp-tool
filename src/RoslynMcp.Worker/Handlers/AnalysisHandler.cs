using Microsoft.CodeAnalysis;
using RoslynMcp.Contracts.IPC;
using RoslynMcp.Contracts.Models;
using RoslynMcp.Worker.Services;

namespace RoslynMcp.Worker.Handlers;

public sealed class AnalysisHandler
{
    private readonly WorkspaceManager _workspace;
    private readonly TextWriter _logger;

    public AnalysisHandler(WorkspaceManager workspace, TextWriter logger)
    {
        _workspace = workspace;
        _logger = logger;
    }

    public async Task<WorkerResponse> GetDiagnosticsAsync(WorkerRequest request, CancellationToken ct)
    {
        var solution = _workspace.CurrentSolution;
        if (solution == null)
            return WorkerResponse.Fail("No solution loaded. Call LoadSolution first.");

        var diagnostics = new List<DiagnosticInfo>();
        var severityFilter = ParseSeverity(request.Severity);

        var projects = string.IsNullOrEmpty(request.ProjectName)
            ? solution.Projects
            : solution.Projects.Where(p =>
                p.Name.Equals(request.ProjectName, StringComparison.OrdinalIgnoreCase));

        foreach (var project in projects)
        {
            var compilation = await _workspace.GetCompilationAsync(project, ct);
            if (compilation == null) continue;

            var diags = compilation.GetDiagnostics(ct)
                .Where(d => severityFilter == null || d.Severity == severityFilter.Value)
                .Take(request.MaxResults);

            foreach (var d in diags)
            {
                var span = d.Location.GetLineSpan();
                diagnostics.Add(new DiagnosticInfo
                {
                    Id = d.Id,
                    Message = d.GetMessage(),
                    Severity = d.Severity.ToString(),
                    FilePath = span.Path,
                    Line = span.StartLinePosition.Line + 1,
                    Column = span.StartLinePosition.Character + 1,
                    EndLine = span.EndLinePosition.Line + 1,
                    EndColumn = span.EndLinePosition.Character + 1,
                    Category = d.Descriptor.Category
                });
            }
        }

        return new WorkerResponse
        {
            Success = true,
            Diagnostics = diagnostics,
            Text = $"Found {diagnostics.Count} diagnostics"
        };
    }

    public async Task<WorkerResponse> ValidateFileAsync(WorkerRequest request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.FilePath))
            return WorkerResponse.Fail("filePath is required");

        var document = _workspace.FindDocument(request.FilePath);
        if (document == null)
            return WorkerResponse.Fail($"File not found in loaded solution: {request.FilePath}");

        var semanticModel = await _workspace.GetSemanticModelAsync(document, ct);
        if (semanticModel == null)
            return WorkerResponse.Fail("Failed to get semantic model");

        var diagnostics = semanticModel.GetDiagnostics(cancellationToken: ct)
            .Where(d => d.Severity >= DiagnosticSeverity.Warning)
            .Take(request.MaxResults)
            .Select(d =>
            {
                var span = d.Location.GetLineSpan();
                return new DiagnosticInfo
                {
                    Id = d.Id,
                    Message = d.GetMessage(),
                    Severity = d.Severity.ToString(),
                    FilePath = span.Path,
                    Line = span.StartLinePosition.Line + 1,
                    Column = span.StartLinePosition.Character + 1,
                    EndLine = span.EndLinePosition.Line + 1,
                    EndColumn = span.EndLinePosition.Character + 1
                };
            })
            .ToList();

        return new WorkerResponse
        {
            Success = true,
            Diagnostics = diagnostics,
            Text = diagnostics.Count == 0
                ? "File is valid — no errors or warnings"
                : $"Found {diagnostics.Count} issues"
        };
    }

    public async Task<WorkerResponse> BatchValidateAsync(WorkerRequest request, CancellationToken ct)
    {
        if (request.FilePaths == null || request.FilePaths.Count == 0)
            return WorkerResponse.Fail("filePaths is required (list of .cs file paths)");

        var solution = _workspace.CurrentSolution;
        if (solution == null)
            return WorkerResponse.Fail("No solution loaded. Call LoadSolution first.");

        var diagnostics = new List<DiagnosticInfo>();
        var validatedCount = 0;

        foreach (var filePath in request.FilePaths)
        {
            var document = _workspace.FindDocument(filePath);
            if (document == null)
            {
                diagnostics.Add(new DiagnosticInfo
                {
                    Id = "RMCP001",
                    Message = $"File not found in loaded solution: {filePath}",
                    Severity = "Error",
                    FilePath = filePath,
                    Line = 0, Column = 0
                });
                continue;
            }

            var semanticModel = await _workspace.GetSemanticModelAsync(document, ct);
            if (semanticModel == null) continue;

            var fileDiags = semanticModel.GetDiagnostics(cancellationToken: ct)
                .Where(d => d.Severity >= DiagnosticSeverity.Warning)
                .Take(request.MaxResults);

            foreach (var d in fileDiags)
            {
                var span = d.Location.GetLineSpan();
                diagnostics.Add(new DiagnosticInfo
                {
                    Id = d.Id,
                    Message = d.GetMessage(),
                    Severity = d.Severity.ToString(),
                    FilePath = span.Path ?? filePath,
                    Line = span.StartLinePosition.Line + 1,
                    Column = span.StartLinePosition.Character + 1,
                    EndLine = span.EndLinePosition.Line + 1,
                    EndColumn = span.EndLinePosition.Character + 1
                });
            }

            validatedCount++;
        }

        return new WorkerResponse
        {
            Success = true,
            Diagnostics = diagnostics,
            Text = diagnostics.Count == 0
                ? $"All {validatedCount} files are valid — no errors or warnings"
                : $"Found {diagnostics.Count} issues in {validatedCount} files"
        };
    }

    private static DiagnosticSeverity? ParseSeverity(string? severity)
    {
        return severity?.ToLowerInvariant() switch
        {
            "error" => DiagnosticSeverity.Error,
            "warning" => DiagnosticSeverity.Warning,
            "info" => DiagnosticSeverity.Info,
            "hidden" => DiagnosticSeverity.Hidden,
            _ => null
        };
    }
}
