using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;
using RoslynMcp.Contracts.Models;
using RoslynMcp.Worker.Services;

namespace RoslynMcp.Worker.Migration;

/// <summary>
/// Извлекает тип (класс, интерфейс) со всеми зависимостями из проекта.
/// </summary>
public sealed class TypeExtractor
{
    private readonly WorkspaceManager _workspace;
    private readonly TextWriter _logger;

    public TypeExtractor(WorkspaceManager workspace, TextWriter logger)
    {
        _workspace = workspace;
        _logger = logger;
    }

    /// <summary>
    /// Извлечь тип и все его зависимости (базовые классы, интерфейсы, используемые типы).
    /// </summary>
    public async Task<List<CodeFragment>> ExtractTypeWithDependenciesAsync(
        string typeName, CancellationToken ct)
    {
        var solution = _workspace.CurrentSolution;
        if (solution == null)
            throw new InvalidOperationException("No solution loaded");

        // Найти тип
        INamedTypeSymbol? typeSymbol = null;
        Project? sourceProject = null;

        foreach (var project in solution.Projects)
        {
            var compilation = await _workspace.GetCompilationAsync(project, ct);
            if (compilation == null) continue;

            typeSymbol = compilation.GetTypeByMetadataName(typeName);
            if (typeSymbol == null)
            {
                // Попробовать по короткому имени
                typeSymbol = compilation.GetSymbolsWithName(typeName, SymbolFilter.Type)
                    .OfType<INamedTypeSymbol>()
                    .FirstOrDefault();
            }

            if (typeSymbol != null)
            {
                sourceProject = project;
                break;
            }
        }

        if (typeSymbol == null)
            throw new InvalidOperationException($"Type '{typeName}' not found in solution");

        var fragments = new List<CodeFragment>();
        var visited = new HashSet<string>();

        await ExtractRecursiveAsync(typeSymbol, sourceProject!, fragments, visited, ct);

        return fragments;
    }

    private async Task ExtractRecursiveAsync(
        INamedTypeSymbol typeSymbol, Project project,
        List<CodeFragment> fragments, HashSet<string> visited,
        CancellationToken ct)
    {
        var fullName = typeSymbol.ToDisplayString();
        if (!visited.Add(fullName)) return;

        // Извлечь исходный код
        var syntaxRef = typeSymbol.DeclaringSyntaxReferences.FirstOrDefault();
        if (syntaxRef == null)
        {
            _logger.WriteLine($"[TypeExtractor] No source for {fullName} (metadata type)");
            return;
        }

        var syntaxNode = await syntaxRef.GetSyntaxAsync(ct);
        var sourceCode = syntaxNode.ToFullString();

        // Собрать using'и из файла
        var tree = syntaxNode.SyntaxTree;
        var root = await tree.GetRootAsync(ct);
        var usings = root.DescendantNodes()
            .OfType<UsingDirectiveSyntax>()
            .Select(u => u.ToString().Trim())
            .ToList();

        // Определить зависимости
        var dependencies = new List<string>();
        var languageFeatures = new List<string>();

        // Проверить базовый тип
        if (typeSymbol.BaseType != null &&
            typeSymbol.BaseType.SpecialType == SpecialType.None &&
            IsProjectType(typeSymbol.BaseType))
        {
            dependencies.Add(typeSymbol.BaseType.ToDisplayString());
        }

        // Проверить интерфейсы
        foreach (var iface in typeSymbol.Interfaces)
        {
            if (IsProjectType(iface))
                dependencies.Add(iface.ToDisplayString());
        }

        // Анализировать синтаксические фичи
        DetectLanguageFeatures(syntaxNode, languageFeatures);

        // Собрать NuGet-зависимости (из using'ов)
        var nugetDeps = new List<NuGetPackageInfo>();

        var fragment = new CodeFragment
        {
            TypeName = typeSymbol.Name,
            Namespace = typeSymbol.ContainingNamespace.ToDisplayString(),
            Kind = typeSymbol.TypeKind.ToString(),
            SourceCode = sourceCode,
            FilePath = tree.FilePath,
            Usings = usings,
            Dependencies = dependencies,
            NuGetDependencies = nugetDeps,
            LanguageFeatures = languageFeatures
        };

        fragments.Add(fragment);

        // Рекурсивно извлечь зависимости
        foreach (var depName in dependencies)
        {
            var compilation = await _workspace.GetCompilationAsync(project, ct);
            var depType = compilation?.GetTypeByMetadataName(depName);
            if (depType != null)
                await ExtractRecursiveAsync(depType, project, fragments, visited, ct);
        }
    }

    private static bool IsProjectType(INamedTypeSymbol type)
    {
        return type.Locations.Any(l => l.IsInSource);
    }

    private static void DetectLanguageFeatures(SyntaxNode node, List<string> features)
    {
        var walker = new FeatureDetectionWalker(features);
        walker.Visit(node);
    }

    /// <summary>Обходит AST и обнаруживает использование C# фич.</summary>
    private sealed class FeatureDetectionWalker : CSharpSyntaxWalker
    {
        private readonly List<string> _features;
        private readonly HashSet<string> _seen = new();

        public FeatureDetectionWalker(List<string> features) { _features = features; }

        private void Add(string feature)
        {
            if (_seen.Add(feature)) _features.Add(feature);
        }

        public override void VisitRecordDeclaration(RecordDeclarationSyntax node)
        {
            Add("record");
            base.VisitRecordDeclaration(node);
        }

        public override void VisitFileScopedNamespaceDeclaration(FileScopedNamespaceDeclarationSyntax node)
        {
            Add("file-scoped namespace");
            base.VisitFileScopedNamespaceDeclaration(node);
        }

        public override void VisitImplicitObjectCreationExpression(ImplicitObjectCreationExpressionSyntax node)
        {
            Add("target-typed new");
            base.VisitImplicitObjectCreationExpression(node);
        }

        public override void VisitAccessorDeclaration(AccessorDeclarationSyntax node)
        {
            if (node.Keyword.IsKind(SyntaxKind.InitKeyword))
                Add("init accessor");
            base.VisitAccessorDeclaration(node);
        }

        public override void VisitClassDeclaration(ClassDeclarationSyntax node)
        {
            if (node.ParameterList != null)
                Add("primary constructors");
            base.VisitClassDeclaration(node);
        }

        public override void VisitCollectionExpression(CollectionExpressionSyntax node)
        {
            Add("collection expressions");
            base.VisitCollectionExpression(node);
        }

        public override void VisitUsingDirective(UsingDirectiveSyntax node)
        {
            if (node.GlobalKeyword != default)
                Add("global using");
            base.VisitUsingDirective(node);
        }
    }
}
