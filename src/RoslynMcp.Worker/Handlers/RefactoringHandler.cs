using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Rename;
using RoslynMcp.Contracts.IPC;
using RoslynMcp.Worker.Services;

namespace RoslynMcp.Worker.Handlers;

public sealed class RefactoringHandler
{
    private readonly WorkspaceManager _workspace;
    private readonly TextWriter _logger;

    public RefactoringHandler(WorkspaceManager workspace, TextWriter logger)
    {
        _workspace = workspace;
        _logger = logger;
    }

    public async Task<WorkerResponse> RenameAsync(WorkerRequest request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.NewName))
            return WorkerResponse.Fail("newName is required");

        var solution = _workspace.CurrentSolution;
        if (solution == null)
            return WorkerResponse.Fail("No solution loaded");

        // Найти символ
        ISymbol? symbol = null;
        Document? document = null;

        if (!string.IsNullOrEmpty(request.FilePath) && request.Line > 0)
        {
            document = _workspace.FindDocument(request.FilePath);
            if (document == null)
                return WorkerResponse.Fail($"File not found: {request.FilePath}");

            var text = await document.GetTextAsync(ct);
            var line = request.Line!.Value - 1;
            var col = (request.Column ?? 1) - 1;
            var position = text.Lines[line].Start + col;

            var model = await document.GetSemanticModelAsync(ct);
            var root = await document.GetSyntaxRootAsync(ct);
            var token = root!.FindToken(position);
            var symbolInfo = model!.GetSymbolInfo(token.Parent!);
            symbol = symbolInfo.Symbol ?? symbolInfo.CandidateSymbols.FirstOrDefault();

            // Также проверить GetDeclaredSymbol для деклараций
            if (symbol == null)
                symbol = model.GetDeclaredSymbol(token.Parent!);
        }

        if (symbol == null)
            return WorkerResponse.Fail("Could not find symbol to rename");

        _logger.WriteLine($"[Refactoring] Renaming '{symbol.Name}' → '{request.NewName}'");

        var newSolution = await Renamer.RenameSymbolAsync(
            solution, symbol, new SymbolRenameOptions(), request.NewName, ct);

        // Определить изменённые файлы
        var changes = newSolution.GetChanges(solution);
        var modifiedFiles = new List<string>();

        foreach (var projectChange in changes.GetProjectChanges())
        {
            foreach (var docId in projectChange.GetChangedDocuments())
            {
                var doc = newSolution.GetDocument(docId);
                if (doc?.FilePath != null)
                    modifiedFiles.Add(doc.FilePath);
            }
        }

        // Записать изменения на диск
        foreach (var projectChange in changes.GetProjectChanges())
        {
            foreach (var docId in projectChange.GetChangedDocuments())
            {
                var doc = newSolution.GetDocument(docId);
                if (doc?.FilePath == null) continue;

                var text = await doc.GetTextAsync(ct);
                await File.WriteAllTextAsync(doc.FilePath, text.ToString(), ct);
            }
        }

        // Перезагрузить workspace
        _workspace.InvalidateCache();

        return new WorkerResponse
        {
            Success = true,
            ModifiedFiles = modifiedFiles,
            Text = $"Renamed '{symbol.Name}' → '{request.NewName}' in {modifiedFiles.Count} files"
        };
    }
}
