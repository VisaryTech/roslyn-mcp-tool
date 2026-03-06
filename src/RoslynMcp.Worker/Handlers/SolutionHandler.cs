using RoslynMcp.Contracts.IPC;
using RoslynMcp.Contracts.Models;
using RoslynMcp.Worker.Services;

namespace RoslynMcp.Worker.Handlers;

public sealed class SolutionHandler
{
    private readonly WorkspaceManager _workspace;
    private readonly TextWriter _logger;

    public SolutionHandler(WorkspaceManager workspace, TextWriter logger)
    {
        _workspace = workspace;
        _logger = logger;
    }

    public async Task<WorkerResponse> LoadSolutionAsync(WorkerRequest request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.SolutionOrProjectPath))
            return WorkerResponse.Fail("solutionOrProjectPath is required");

        var path = request.SolutionOrProjectPath;
        if (!File.Exists(path))
            return WorkerResponse.Fail($"File not found: {path}");

        var solution = await _workspace.LoadSolutionAsync(path, ct);

        var metadata = new SolutionMetadata
        {
            SolutionPath = path,
            TotalSourceFiles = solution.Projects.Sum(p => p.Documents.Count())
        };

        foreach (var project in solution.Projects)
        {
            var info = BuildProjectInfo(project);
            metadata.Projects.Add(info);

            if (!string.IsNullOrEmpty(info.TargetFramework) &&
                !metadata.TargetFrameworks.Contains(info.TargetFramework))
                metadata.TargetFrameworks.Add(info.TargetFramework);
        }

        return new WorkerResponse
        {
            Success = true,
            SolutionMetadata = metadata,
            Projects = metadata.Projects
        };
    }

    public async Task<WorkerResponse> LoadProjectAsync(WorkerRequest request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.SolutionOrProjectPath))
            return WorkerResponse.Fail("solutionOrProjectPath is required");

        var path = request.SolutionOrProjectPath;
        if (!File.Exists(path))
            return WorkerResponse.Fail($"File not found: {path}");

        var solution = await _workspace.LoadProjectAsync(path, ct);
        var project = solution.Projects.FirstOrDefault();
        if (project == null)
            return WorkerResponse.Fail("Failed to load project");

        return new WorkerResponse
        {
            Success = true,
            Projects = new List<ProjectInfo> { BuildProjectInfo(project) }
        };
    }

    public WorkerResponse Unload()
    {
        _workspace.Dispose();
        return WorkerResponse.Ok("Solution unloaded");
    }

    private static ProjectInfo BuildProjectInfo(Microsoft.CodeAnalysis.Project project)
    {
        var info = new ProjectInfo
        {
            Name = project.Name,
            Path = project.FilePath ?? "",
            LanguageVersion = project.ParseOptions is Microsoft.CodeAnalysis.CSharp.CSharpParseOptions opts
                ? opts.LanguageVersion.ToString()
                : null,
            SourceFileCount = project.Documents.Count(),
            ProjectReferences = project.ProjectReferences
                .Select(pr => project.Solution.GetProject(pr.ProjectId)?.Name ?? pr.ProjectId.ToString())
                .ToList()
        };

        // Парсинг TargetFramework из .csproj (MSBuild properties недоступны через Roslyn API)
        if (!string.IsNullOrEmpty(project.FilePath) && File.Exists(project.FilePath))
        {
            try
            {
                var xml = System.Xml.Linq.XDocument.Load(project.FilePath);
                info.TargetFramework = xml.Descendants("TargetFramework").FirstOrDefault()?.Value ?? "";

                var multiTfm = xml.Descendants("TargetFrameworks").FirstOrDefault()?.Value;
                if (!string.IsNullOrEmpty(multiTfm))
                    info.TargetFrameworks = multiTfm.Split(';').ToList();

                info.OutputType = xml.Descendants("OutputType").FirstOrDefault()?.Value;

                info.NuGetPackages = xml.Descendants("PackageReference")
                    .Select(el => new NuGetPackageInfo
                    {
                        Name = el.Attribute("Include")?.Value ?? "",
                        Version = el.Attribute("Version")?.Value ?? ""
                    })
                    .Where(p => !string.IsNullOrEmpty(p.Name))
                    .ToList();
            }
            catch { /* парсинг .csproj опционален */ }
        }

        return info;
    }
}
