using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;
using RoslynMcp.Contracts.IPC;
using RoslynMcp.Contracts.Models;
using RoslynMcp.Worker.Services;

using RoslynSymbolInfo = Microsoft.CodeAnalysis.SymbolInfo;

namespace RoslynMcp.Worker.Handlers;

public sealed class NavigationHandler
{
    private readonly WorkspaceManager _workspace;
    private readonly TextWriter _logger;

    public NavigationHandler(WorkspaceManager workspace, TextWriter logger)
    {
        _workspace = workspace;
        _logger = logger;
    }

    public async Task<WorkerResponse> FindReferencesAsync(WorkerRequest request, CancellationToken ct)
    {
        var symbol = await FindSymbolAsync(request, ct);
        if (symbol == null)
            return WorkerResponse.Fail("Symbol not found");

        var refs = await SymbolFinder.FindReferencesAsync(
            symbol, _workspace.CurrentSolution!, ct);

        var positions = new List<FilePosition>();

        foreach (var refGroup in refs)
        {
            foreach (var location in refGroup.Locations)
            {
                var span = location.Location.GetLineSpan();
                var sourceText = await location.Document.GetTextAsync(ct);
                var lineText = sourceText.Lines[span.StartLinePosition.Line].ToString().Trim();

                positions.Add(new FilePosition
                {
                    FilePath = span.Path ?? location.Document.FilePath ?? "",
                    Line = span.StartLinePosition.Line + 1,
                    Column = span.StartLinePosition.Character + 1,
                    EndLine = span.EndLinePosition.Line + 1,
                    EndColumn = span.EndLinePosition.Character + 1,
                    Preview = lineText.Length > 200 ? lineText[..200] + "..." : lineText
                });
            }
        }

        return new WorkerResponse
        {
            Success = true,
            References = positions.Take(request.MaxResults).ToList(),
            Text = $"Found {positions.Count} references to '{symbol.Name}'"
        };
    }

    public async Task<WorkerResponse> GoToDefinitionAsync(WorkerRequest request, CancellationToken ct)
    {
        var symbol = await FindSymbolAsync(request, ct);
        if (symbol == null)
            return WorkerResponse.Fail("Symbol not found");

        var location = symbol.Locations.FirstOrDefault(l => l.IsInSource);
        if (location == null)
            return WorkerResponse.Fail($"Symbol '{symbol.Name}' has no source location (may be from metadata)");

        var span = location.GetLineSpan();

        return new WorkerResponse
        {
            Success = true,
            References = new List<FilePosition>
            {
                new()
                {
                    FilePath = span.Path ?? "",
                    Line = span.StartLinePosition.Line + 1,
                    Column = span.StartLinePosition.Character + 1,
                    EndLine = span.EndLinePosition.Line + 1,
                    EndColumn = span.EndLinePosition.Character + 1
                }
            },
            Text = $"Definition of '{symbol.Name}' at {span.Path}:{span.StartLinePosition.Line + 1}"
        };
    }

    public async Task<WorkerResponse> GetMembersAsync(WorkerRequest request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.TypeName))
            return WorkerResponse.Fail("typeName is required");

        var solution = _workspace.CurrentSolution;
        if (solution == null)
            return WorkerResponse.Fail("No solution loaded");

        // Поиск типа по полному имени
        INamedTypeSymbol? typeSymbol = null;
        foreach (var project in solution.Projects)
        {
            var compilation = await _workspace.GetCompilationAsync(project, ct);
            if (compilation == null) continue;

            typeSymbol = compilation.GetTypeByMetadataName(request.TypeName);
            if (typeSymbol != null) break;

            // Поиск по короткому имени
            var candidates = compilation.GetSymbolsWithName(
                request.TypeName, SymbolFilter.Type).OfType<INamedTypeSymbol>();
            typeSymbol = candidates.FirstOrDefault();
            if (typeSymbol != null) break;
        }

        if (typeSymbol == null)
            return WorkerResponse.Fail($"Type '{request.TypeName}' not found");

        var members = typeSymbol.GetMembers()
            .Where(m => !m.IsImplicitlyDeclared)
            .Take(request.MaxResults)
            .Select(m => new MemberInfo
            {
                Name = m.Name,
                Kind = m.Kind.ToString(),
                Accessibility = m.DeclaredAccessibility.ToString(),
                IsStatic = m.IsStatic,
                IsAbstract = m.IsAbstract,
                IsVirtual = m.IsVirtual,
                IsOverride = m.IsOverride,
                Signature = m.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                ReturnType = m is IMethodSymbol method ? method.ReturnType.ToDisplayString() :
                             m is IPropertySymbol prop ? prop.Type.ToDisplayString() :
                             m is IFieldSymbol field ? field.Type.ToDisplayString() : null,
                IsAsync = m is IMethodSymbol ms && ms.IsAsync,
                Parameters = m is IMethodSymbol mp
                    ? mp.Parameters.Select(p => new Contracts.Models.ParameterInfo
                    {
                        Name = p.Name,
                        Type = p.Type.ToDisplayString(),
                        HasDefault = p.HasExplicitDefaultValue,
                        DefaultValue = p.HasExplicitDefaultValue ? p.ExplicitDefaultValue?.ToString() : null
                    }).ToList()
                    : null,
                Documentation = m.GetDocumentationCommentXml(),
                FilePath = m.Locations.FirstOrDefault(l => l.IsInSource)?.GetLineSpan().Path,
                Line = m.Locations.FirstOrDefault(l => l.IsInSource)
                    ?.GetLineSpan().StartLinePosition.Line + 1 ?? 0,
                SourceCode = request.IncludeSource ? GetSourceCode(m) : null
            })
            .ToList();

        return new WorkerResponse
        {
            Success = true,
            Members = members,
            Text = $"Type '{typeSymbol.Name}' has {members.Count} members"
        };
    }

    public async Task<WorkerResponse> SearchSymbolsAsync(WorkerRequest request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.SearchPattern))
            return WorkerResponse.Fail("searchPattern is required");

        var solution = _workspace.CurrentSolution;
        if (solution == null) return WorkerResponse.Fail("No solution loaded");

        var pattern = request.SearchPattern;
        var symbols = new List<Contracts.Models.SymbolInfo>();

        foreach (var project in solution.Projects)
        {
            var compilation = await _workspace.GetCompilationAsync(project, ct);
            if (compilation == null) continue;

            // Wildcard: *Service → заканчивается на "Service"
            //           Get*    → начинается с "Get"
            //           *Order* → содержит "Order"
            Func<string, bool> predicate = pattern switch
            {
                _ when pattern.StartsWith("*") && pattern.EndsWith("*") =>
                    name => name.Contains(pattern.Trim('*'), StringComparison.OrdinalIgnoreCase),
                _ when pattern.StartsWith("*") =>
                    name => name.EndsWith(pattern.TrimStart('*'), StringComparison.OrdinalIgnoreCase),
                _ when pattern.EndsWith("*") =>
                    name => name.StartsWith(pattern.TrimEnd('*'), StringComparison.OrdinalIgnoreCase),
                _ => name => name.Equals(pattern, StringComparison.OrdinalIgnoreCase)
            };

            var found = compilation.GetSymbolsWithName(predicate, SymbolFilter.All)
                .Take(request.MaxResults);

            foreach (var s in found)
            {
                var loc = s.Locations.FirstOrDefault(l => l.IsInSource);
                var span = loc?.GetLineSpan();

                symbols.Add(new Contracts.Models.SymbolInfo
                {
                    Name = s.Name,
                    FullName = s.ToDisplayString(),
                    Kind = s.Kind.ToString(),
                    Accessibility = s.DeclaredAccessibility.ToString(),
                    FilePath = span?.Path,
                    Line = span?.StartLinePosition.Line + 1 ?? 0,
                    Column = span?.StartLinePosition.Character + 1 ?? 0,
                    ContainingType = s.ContainingType?.ToDisplayString(),
                    ContainingNamespace = s.ContainingNamespace?.ToDisplayString(),
                    Documentation = s.GetDocumentationCommentXml()
                });
            }
        }

        return new WorkerResponse
        {
            Success = true,
            Symbols = symbols.Take(request.MaxResults).ToList(),
            Text = $"Found {symbols.Count} symbols matching '{pattern}'"
        };
    }

    public async Task<WorkerResponse> FindImplementationsAsync(WorkerRequest request, CancellationToken ct)
    {
        var symbol = await FindSymbolAsync(request, ct);
        if (symbol == null)
            return WorkerResponse.Fail("Symbol not found");

        var solution = _workspace.CurrentSolution!;
        IEnumerable<ISymbol> implementations;

        if (symbol is INamedTypeSymbol typeSymbol)
        {
            implementations = await SymbolFinder.FindImplementationsAsync(typeSymbol, solution, cancellationToken: ct);
        }
        else if (symbol is IMethodSymbol || symbol is IPropertySymbol)
        {
            implementations = await SymbolFinder.FindOverridesAsync(symbol, solution, cancellationToken: ct);
        }
        else
        {
            return WorkerResponse.Fail($"FindImplementations not supported for {symbol.Kind}");
        }

        var positions = implementations
            .SelectMany(s => s.Locations.Where(l => l.IsInSource))
            .Select(loc =>
            {
                var span = loc.GetLineSpan();
                return new FilePosition
                {
                    FilePath = span.Path ?? "",
                    Line = span.StartLinePosition.Line + 1,
                    Column = span.StartLinePosition.Character + 1
                };
            })
            .Take(request.MaxResults)
            .ToList();

        return new WorkerResponse
        {
            Success = true,
            References = positions,
            Text = $"Found {positions.Count} implementations"
        };
    }

    public async Task<WorkerResponse> GetTypeHierarchyAsync(WorkerRequest request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.TypeName))
            return WorkerResponse.Fail("typeName is required");

        var solution = _workspace.CurrentSolution;
        if (solution == null)
            return WorkerResponse.Fail("No solution loaded");

        var typeSymbol = await FindTypeAsync(request.TypeName, ct);
        if (typeSymbol == null)
            return WorkerResponse.Fail($"Type '{request.TypeName}' not found");

        var symbols = new List<Contracts.Models.SymbolInfo>();

        // Ancestors (базовые типы — снизу вверх, потом reverse)
        var ancestors = new List<Contracts.Models.SymbolInfo>();
        var current = typeSymbol.BaseType;
        while (current != null && current.SpecialType != SpecialType.System_Object)
        {
            var loc = current.Locations.FirstOrDefault(l => l.IsInSource);
            var span = loc?.GetLineSpan();
            ancestors.Add(new Contracts.Models.SymbolInfo
            {
                Name = current.Name,
                FullName = current.ToDisplayString(),
                Kind = "BaseClass",
                Accessibility = current.DeclaredAccessibility.ToString(),
                FilePath = span?.Path,
                Line = span?.StartLinePosition.Line + 1 ?? 0,
                ContainingNamespace = current.ContainingNamespace?.ToDisplayString()
            });
            current = current.BaseType;
        }
        ancestors.Reverse();
        symbols.AddRange(ancestors);

        // Сам тип
        {
            var loc = typeSymbol.Locations.FirstOrDefault(l => l.IsInSource);
            var span = loc?.GetLineSpan();
            symbols.Add(new Contracts.Models.SymbolInfo
            {
                Name = typeSymbol.Name,
                FullName = typeSymbol.ToDisplayString(),
                Kind = "Current",
                Accessibility = typeSymbol.DeclaredAccessibility.ToString(),
                FilePath = span?.Path,
                Line = span?.StartLinePosition.Line + 1 ?? 0,
                ContainingNamespace = typeSymbol.ContainingNamespace?.ToDisplayString()
            });
        }

        // Interfaces
        foreach (var iface in typeSymbol.AllInterfaces)
        {
            var loc = iface.Locations.FirstOrDefault(l => l.IsInSource);
            var span = loc?.GetLineSpan();
            symbols.Add(new Contracts.Models.SymbolInfo
            {
                Name = iface.Name,
                FullName = iface.ToDisplayString(),
                Kind = "Interface",
                Accessibility = iface.DeclaredAccessibility.ToString(),
                FilePath = span?.Path,
                Line = span?.StartLinePosition.Line + 1 ?? 0,
                ContainingNamespace = iface.ContainingNamespace?.ToDisplayString()
            });
        }

        // Derived classes
        var derived = await SymbolFinder.FindDerivedClassesAsync(
            typeSymbol, solution, cancellationToken: ct);
        foreach (var d in derived.Take(request.MaxResults))
        {
            var loc = d.Locations.FirstOrDefault(l => l.IsInSource);
            var span = loc?.GetLineSpan();
            symbols.Add(new Contracts.Models.SymbolInfo
            {
                Name = d.Name,
                FullName = d.ToDisplayString(),
                Kind = "DerivedClass",
                Accessibility = d.DeclaredAccessibility.ToString(),
                FilePath = span?.Path,
                Line = span?.StartLinePosition.Line + 1 ?? 0,
                ContainingNamespace = d.ContainingNamespace?.ToDisplayString()
            });
        }

        return new WorkerResponse
        {
            Success = true,
            Symbols = symbols,
            Text = $"Type hierarchy for '{typeSymbol.Name}': " +
                   $"{ancestors.Count} ancestors, " +
                   $"{typeSymbol.AllInterfaces.Length} interfaces, " +
                   $"{derived.Count()} derived classes"
        };
    }

    public async Task<WorkerResponse> GetMethodBodyAsync(WorkerRequest request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.TypeName))
            return WorkerResponse.Fail("typeName is required");
        if (string.IsNullOrEmpty(request.SymbolName))
            return WorkerResponse.Fail("symbolName is required (method or property name)");

        var solution = _workspace.CurrentSolution;
        if (solution == null)
            return WorkerResponse.Fail("No solution loaded");

        var typeSymbol = await FindTypeAsync(request.TypeName, ct);
        if (typeSymbol == null)
            return WorkerResponse.Fail($"Type '{request.TypeName}' not found");

        var members = typeSymbol.GetMembers(request.SymbolName);
        if (members.IsEmpty)
            return WorkerResponse.Fail(
                $"Member '{request.SymbolName}' not found in type '{request.TypeName}'");

        var results = new List<string>();
        foreach (var member in members)
        {
            var syntaxRef = member.DeclaringSyntaxReferences.FirstOrDefault();
            if (syntaxRef == null) continue;

            var node = await syntaxRef.GetSyntaxAsync(ct);
            var loc = member.Locations.FirstOrDefault(l => l.IsInSource);
            var span = loc?.GetLineSpan();

            results.Add($"// {member.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}");
            results.Add($"// File: {span?.Path}:{span?.StartLinePosition.Line + 1}");
            results.Add(node.ToFullString().Trim());
        }

        if (results.Count == 0)
            return WorkerResponse.Fail($"No source code found for '{request.SymbolName}'");

        return new WorkerResponse
        {
            Success = true,
            Text = string.Join("\n\n", results)
        };
    }

    // --- Вспомогательные ---

    private async Task<INamedTypeSymbol?> FindTypeAsync(string typeName, CancellationToken ct)
    {
        var solution = _workspace.CurrentSolution;
        if (solution == null) return null;

        foreach (var project in solution.Projects)
        {
            var compilation = await _workspace.GetCompilationAsync(project, ct);
            if (compilation == null) continue;

            var type = compilation.GetTypeByMetadataName(typeName);
            if (type != null) return type;

            var candidates = compilation.GetSymbolsWithName(
                typeName, SymbolFilter.Type).OfType<INamedTypeSymbol>();
            var found = candidates.FirstOrDefault();
            if (found != null) return found;
        }

        return null;
    }

    private async Task<ISymbol?> FindSymbolAsync(WorkerRequest request, CancellationToken ct)
    {
        var solution = _workspace.CurrentSolution;
        if (solution == null) return null;

        // По файлу + позиции
        if (!string.IsNullOrEmpty(request.FilePath) && request.Line > 0)
        {
            var document = _workspace.FindDocument(request.FilePath);
            if (document == null) return null;

            var text = await document.GetTextAsync(ct);
            var line = request.Line!.Value - 1;
            var col = (request.Column ?? 1) - 1;

            if (line >= text.Lines.Count) return null;

            var position = text.Lines[line].Start + col;
            var model = await document.GetSemanticModelAsync(ct);
            if (model == null) return null;

            var symbolInfo = model.GetSymbolInfo(
                (await document.GetSyntaxRootAsync(ct))!
                    .FindToken(position).Parent!);

            return symbolInfo.Symbol ?? symbolInfo.CandidateSymbols.FirstOrDefault();
        }

        // По имени символа
        if (!string.IsNullOrEmpty(request.SymbolName))
        {
            foreach (var project in solution.Projects)
            {
                var compilation = await _workspace.GetCompilationAsync(project, ct);
                if (compilation == null) continue;

                // Сначала как тип
                var type = compilation.GetTypeByMetadataName(request.SymbolName);
                if (type != null) return type;

                // Затем поиск по имени
                var found = compilation.GetSymbolsWithName(request.SymbolName).FirstOrDefault();
                if (found != null) return found;
            }
        }

        return null;
    }

    private static string? GetSourceCode(ISymbol symbol)
    {
        var location = symbol.Locations.FirstOrDefault(l => l.IsInSource);
        if (location == null) return null;

        var syntaxRef = symbol.DeclaringSyntaxReferences.FirstOrDefault();
        if (syntaxRef == null) return null;

        var node = syntaxRef.GetSyntax();
        return node.ToFullString().Trim();
    }
}
