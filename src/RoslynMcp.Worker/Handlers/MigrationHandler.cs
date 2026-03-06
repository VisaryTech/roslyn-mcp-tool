using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using RoslynMcp.Contracts.IPC;
using RoslynMcp.Contracts.Models;
using RoslynMcp.Worker.Migration;
using RoslynMcp.Worker.Services;

namespace RoslynMcp.Worker.Handlers;

/// <summary>
/// Обработчики команд миграции кода между версиями .NET.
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

    /// <summary>
    /// Извлечь тип со всеми зависимостями из загруженного solution.
    /// </summary>
    public async Task<WorkerResponse> ExtractTypeAsync(WorkerRequest request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.TypeName))
            return WorkerResponse.Fail("typeName is required");

        if (!_workspace.IsLoaded)
        {
            if (string.IsNullOrEmpty(request.SolutionOrProjectPath))
                return WorkerResponse.Fail("No solution loaded and no path provided");

            await _workspace.LoadSolutionAsync(request.SolutionOrProjectPath, ct);
        }

        try
        {
            var extractor = new TypeExtractor(_workspace, _logger);
            var fragments = await extractor.ExtractTypeWithDependenciesAsync(request.TypeName, ct);

            return new WorkerResponse
            {
                Success = true,
                CodeFragments = fragments,
                Text = $"Extracted {fragments.Count} types: {string.Join(", ", fragments.Select(f => f.TypeName))}"
            };
        }
        catch (Exception ex)
        {
            return WorkerResponse.Fail(ex.Message);
        }
    }

    /// <summary>
    /// Проверить совместимость кода с целевым TFM.
    /// </summary>
    public Task<WorkerResponse> CheckCompatibilityAsync(WorkerRequest request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.Code))
            return Task.FromResult(WorkerResponse.Fail("code is required"));

        var targetTfm = request.TargetTfm ?? "netcoreapp3.1";

        var report = new PortabilityReport
        {
            SourceTfm = request.SourceTfm ?? "net9.0",
            TargetTfm = targetTfm,
            TypeName = request.TypeName ?? "unknown"
        };

        // Проверить API-совместимость
        var apiIssues = ApiCompatibilityChecker.CheckCodeForIncompatibleApis(request.Code, targetTfm);
        foreach (var (api, suggestion) in apiIssues)
        {
            report.ApiIssues.Add(new CompatibilityIssue
            {
                Severity = "Warning",
                Category = "API",
                Description = $"API '{api}' недоступен в {targetTfm}",
                Suggestion = suggestion,
                AutoFixable = false
            });
        }

        // Проверить синтаксические фичи
        var tree = CSharpSyntaxTree.ParseText(request.Code,
            new CSharpParseOptions(LanguageVersion.Latest));
        var root = tree.GetRoot();

        var features = new List<string>();
        var walker = new FeatureWalker(features);
        walker.Visit(root);

        var targetLangVersion = TfmToLanguageVersion(targetTfm);

        foreach (var feature in features)
        {
            if (ApiCompatibilityChecker.CSharpFeatures.TryGetValue(feature, out var info))
            {
                var autoFixable = feature is "file-scoped namespace" or "init accessor"
                    or "record" or "primary constructors" or "global using";

                report.SyntaxIssues.Add(new CompatibilityIssue
                {
                    Severity = "Error",
                    Category = "Syntax",
                    Description = $"Фича '{feature}' требует {info.version}, недоступна в {targetTfm}",
                    Suggestion = info.alternative,
                    AutoFixable = autoFixable
                });
            }
        }

        report.IsFullyCompatible = report.SyntaxIssues.Count == 0 && report.ApiIssues.Count == 0;
        report.Summary = report.IsFullyCompatible
            ? "Код полностью совместим с целевой платформой"
            : $"Найдено {report.SyntaxIssues.Count} проблем синтаксиса, {report.ApiIssues.Count} проблем API";

        return Task.FromResult(new WorkerResponse
        {
            Success = true,
            PortabilityReport = report,
            Text = report.Summary
        });
    }

    /// <summary>
    /// Понизить версию синтаксиса C#.
    /// </summary>
    public Task<WorkerResponse> DowngradeSyntaxAsync(WorkerRequest request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.Code))
            return Task.FromResult(WorkerResponse.Fail("code is required"));

        var targetVersion = ParseLanguageVersion(
            request.TargetCSharpVersion ?? "CSharp8");

        try
        {
            var (downgraded, transforms) =
                SyntaxDowngrader.DowngradeCode(request.Code, targetVersion);

            var result = new WorkerResponse
            {
                Success = true,
                Text = transforms.Count > 0
                    ? $"Применено {transforms.Count} трансформаций:\n" +
                      string.Join("\n", transforms.Select(t => $"  * {t}"))
                    : "Код не требует изменений для целевой версии C#",
                CodeFragments = new List<CodeFragment>
                {
                    new()
                    {
                        SourceCode = downgraded,
                        LanguageFeatures = transforms
                    }
                }
            };

            return Task.FromResult(result);
        }
        catch (Exception ex)
        {
            return Task.FromResult(WorkerResponse.Fail($"Downgrade failed: {ex.Message}"));
        }
    }

    // --- Утилиты ---

    private static LanguageVersion TfmToLanguageVersion(string tfm)
    {
        return tfm.ToLowerInvariant() switch
        {
            "netcoreapp2.2" or "netcoreapp2.1" => LanguageVersion.CSharp7_3,
            "netcoreapp3.0" or "netcoreapp3.1" => LanguageVersion.CSharp8,
            "net5.0" => LanguageVersion.CSharp9,
            "net6.0" => LanguageVersion.CSharp10,
            "net7.0" => LanguageVersion.CSharp11,
            "net8.0" => LanguageVersion.CSharp12,
            "net9.0" => LanguageVersion.CSharp13,
            "net10.0" => LanguageVersion.CSharp13, // C# 14 when available
            _ => LanguageVersion.CSharp8
        };
    }

    private static LanguageVersion ParseLanguageVersion(string version)
    {
        return version.ToLowerInvariant() switch
        {
            "csharp7" or "7" or "7.0" => LanguageVersion.CSharp7,
            "csharp7.3" or "7.3" => LanguageVersion.CSharp7_3,
            "csharp8" or "8" or "8.0" => LanguageVersion.CSharp8,
            "csharp9" or "9" or "9.0" => LanguageVersion.CSharp9,
            "csharp10" or "10" or "10.0" => LanguageVersion.CSharp10,
            "csharp11" or "11" or "11.0" => LanguageVersion.CSharp11,
            "csharp12" or "12" or "12.0" => LanguageVersion.CSharp12,
            "csharp13" or "13" or "13.0" => LanguageVersion.CSharp13,
            _ => LanguageVersion.CSharp8
        };
    }

    // Внутренний walker для обнаружения фич (дублируется из TypeExtractor для standalone использования)
    private sealed class FeatureWalker : CSharpSyntaxWalker
    {
        private readonly List<string> _features;
        private readonly HashSet<string> _seen = new();

        public FeatureWalker(List<string> features) { _features = features; }

        private void Add(string f) { if (_seen.Add(f)) _features.Add(f); }

        public override void VisitRecordDeclaration(Microsoft.CodeAnalysis.CSharp.Syntax.RecordDeclarationSyntax n)
        { Add("record"); base.VisitRecordDeclaration(n); }

        public override void VisitFileScopedNamespaceDeclaration(Microsoft.CodeAnalysis.CSharp.Syntax.FileScopedNamespaceDeclarationSyntax n)
        { Add("file-scoped namespace"); base.VisitFileScopedNamespaceDeclaration(n); }

        public override void VisitAccessorDeclaration(Microsoft.CodeAnalysis.CSharp.Syntax.AccessorDeclarationSyntax n)
        { if (n.Keyword.IsKind(SyntaxKind.InitKeyword)) Add("init accessor"); base.VisitAccessorDeclaration(n); }

        public override void VisitClassDeclaration(Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax n)
        { if (n.ParameterList != null) Add("primary constructors"); base.VisitClassDeclaration(n); }

        public override void VisitImplicitObjectCreationExpression(Microsoft.CodeAnalysis.CSharp.Syntax.ImplicitObjectCreationExpressionSyntax n)
        { Add("target-typed new"); base.VisitImplicitObjectCreationExpression(n); }

        public override void VisitUsingDirective(Microsoft.CodeAnalysis.CSharp.Syntax.UsingDirectiveSyntax n)
        { if (n.GlobalKeyword != default) Add("global using"); base.VisitUsingDirective(n); }
    }
}
