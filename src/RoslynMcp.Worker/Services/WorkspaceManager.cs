using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;

namespace RoslynMcp.Worker.Services;

/// <summary>
/// Управляет MSBuildWorkspace: загрузка, кэширование, пере-загрузка.
/// НЕ thread-safe — все вызовы должны быть последовательными.
/// </summary>
public sealed class WorkspaceManager : IDisposable
{
    private MSBuildWorkspace? _workspace;
    private Solution? _solution;
    private string? _loadedPath;
    private readonly TextWriter _logger;

    // Кэш compilations: ProjectId → Compilation
    private readonly Dictionary<ProjectId, Compilation?> _compilationCache = new();

    public bool IsLoaded => _solution != null;
    public string? LoadedPath => _loadedPath;
    public Solution? CurrentSolution => _solution;

    public WorkspaceManager(TextWriter logger)
    {
        _logger = logger;
    }

    public async Task<Solution> LoadSolutionAsync(string solutionPath, CancellationToken ct)
    {
        if (_loadedPath == solutionPath && _solution != null)
        {
            _logger.WriteLine($"[Workspace] Solution already loaded: {solutionPath}");
            return _solution;
        }

        Dispose(); // закрыть предыдущий
        _compilationCache.Clear();

        _workspace = MSBuildWorkspace.Create();
        _workspace.WorkspaceFailed += (sender, args) =>
        {
            if (args.Diagnostic.Kind == WorkspaceDiagnosticKind.Failure)
                _logger.WriteLine($"[Workspace] FAIL: {args.Diagnostic.Message}");
            else
                _logger.WriteLine($"[Workspace] WARN: {args.Diagnostic.Message}");
        };
        _workspace.SkipUnrecognizedProjects = true;

        _logger.WriteLine($"[Workspace] Loading solution: {solutionPath}");
        _solution = await _workspace.OpenSolutionAsync(solutionPath, cancellationToken: ct);
        _loadedPath = solutionPath;

        _logger.WriteLine($"[Workspace] Loaded {_solution.Projects.Count()} projects");
        return _solution;
    }

    public async Task<Solution> LoadProjectAsync(string projectPath, CancellationToken ct)
    {
        Dispose();
        _compilationCache.Clear();

        _workspace = MSBuildWorkspace.Create();
        _workspace.WorkspaceFailed += (sender, args) =>
            _logger.WriteLine($"[Workspace] {args.Diagnostic.Kind}: {args.Diagnostic.Message}");
        _workspace.SkipUnrecognizedProjects = true;

        _logger.WriteLine($"[Workspace] Loading project: {projectPath}");
        var project = await _workspace.OpenProjectAsync(projectPath, cancellationToken: ct);
        _solution = _workspace.CurrentSolution;
        _loadedPath = projectPath;

        _logger.WriteLine($"[Workspace] Loaded project: {project.Name}");
        return _solution;
    }

    public async Task<Compilation?> GetCompilationAsync(Project project, CancellationToken ct)
    {
        if (_compilationCache.TryGetValue(project.Id, out var cached))
            return cached;

        var compilation = await project.GetCompilationAsync(ct);
        _compilationCache[project.Id] = compilation;
        return compilation;
    }

    public async Task<SemanticModel?> GetSemanticModelAsync(Document document, CancellationToken ct)
    {
        return await document.GetSemanticModelAsync(ct);
    }

    public Project? FindProject(string name)
    {
        return _solution?.Projects.FirstOrDefault(p =>
            p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public Document? FindDocument(string filePath)
    {
        return _solution?.Projects
            .SelectMany(p => p.Documents)
            .FirstOrDefault(d =>
                d.FilePath != null &&
                d.FilePath.Equals(filePath, StringComparison.OrdinalIgnoreCase));
    }

    public void InvalidateCache()
    {
        _compilationCache.Clear();
    }

    public void Dispose()
    {
        _workspace?.Dispose();
        _workspace = null;
        _solution = null;
        _loadedPath = null;
        _compilationCache.Clear();
    }
}
