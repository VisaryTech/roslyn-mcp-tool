using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using RoslynMcp.Contracts.Constants;
using RoslynMcp.Contracts.IPC;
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
    [Description("Анализирует совместимость типа при переносе между версиями .NET. " +
                 "Проверяет синтаксис C#, API, NuGet-зависимости. " +
                 "Например: из vis-9-api (net9.0) в vis-4-yanao (netcoreapp3.1).")]
    public async Task<string> AnalyzePortability(
        [Description("Путь к .sln/.csproj ИСТОЧНИКА (откуда переносим)")] string sourcePath,
        [Description("Путь к .sln/.csproj ПРИЁМНИКА (куда переносим)")] string targetPath,
        [Description("Полное имя типа для анализа, например MyApp.Services.OrderService")] string typeName,
        CancellationToken ct = default)
    {
        // Шаг 1: Извлечь тип из источника
        var extractRequest = new WorkerRequest
        {
            Command = WorkerCommands.ExtractTypeWithDependencies,
            SolutionOrProjectPath = sourcePath,
            TypeName = typeName
        };

        var extractResponse = await _workerManager.SendCommandAsync(extractRequest, sourcePath, ct);

        if (!extractResponse.Success)
            return $"ERROR при извлечении типа: {extractResponse.Error}";

        if (extractResponse.CodeFragments == null || extractResponse.CodeFragments.Count == 0)
            return $"Тип '{typeName}' не найден в {Path.GetFileName(sourcePath)}";

        // Шаг 2: Проверить совместимость с приёмником
        var targetTfm = _resolver.ParseTargetFramework(targetPath);
        var sourceTfm = _resolver.ParseTargetFramework(sourcePath);

        var allCode = string.Join("\n\n", extractResponse.CodeFragments.Select(f => f.SourceCode));

        var checkRequest = new WorkerRequest
        {
            Command = WorkerCommands.CheckCompatibility,
            Code = allCode,
            SourceTfm = sourceTfm,
            TargetTfm = targetTfm,
            TypeName = typeName
        };

        // Для CheckCompatibility используем Worker любой версии (синтаксический анализ)
        var checkResponse = await _workerManager.SendCommandAsync(checkRequest, sourcePath, ct);

        // Формируем отчёт
        var lines = new List<string>
        {
            $"## Отчёт совместимости: {typeName}",
            $"Источник: {Path.GetFileName(sourcePath)} ({sourceTfm})",
            $"Приёмник: {Path.GetFileName(targetPath)} ({targetTfm})",
            ""
        };

        // Извлечённые типы
        lines.Add($"### Извлечено типов: {extractResponse.CodeFragments.Count}");
        foreach (var f in extractResponse.CodeFragments)
        {
            lines.Add($"  - {f.Kind} {f.Namespace}.{f.TypeName}");
            if (f.LanguageFeatures.Count > 0)
                lines.Add($"    C# фичи: {string.Join(", ", f.LanguageFeatures)}");
            if (f.Dependencies.Count > 0)
                lines.Add($"    Зависимости: {string.Join(", ", f.Dependencies)}");
        }
        lines.Add("");

        if (checkResponse.PortabilityReport != null)
        {
            var report = checkResponse.PortabilityReport;

            if (report.SyntaxIssues.Count > 0)
            {
                lines.Add($"### Проблемы синтаксиса ({report.SyntaxIssues.Count}):");
                foreach (var issue in report.SyntaxIssues)
                {
                    var fix = issue.AutoFixable ? " [АВТО-FIX]" : " [РУЧНОЙ FIX]";
                    lines.Add($"  * {issue.Description}{fix}");
                    lines.Add($"     -> {issue.Suggestion}");
                }
                lines.Add("");
            }

            if (report.ApiIssues.Count > 0)
            {
                lines.Add($"### Проблемы API ({report.ApiIssues.Count}):");
                foreach (var issue in report.ApiIssues)
                {
                    lines.Add($"  * {issue.Description}");
                    lines.Add($"     -> {issue.Suggestion}");
                }
                lines.Add("");
            }

            if (report.IsFullyCompatible)
                lines.Add("Код полностью совместим! Можно переносить без изменений.");
            else
                lines.Add(report.Summary);
        }

        return string.Join("\n", lines);
    }

    [McpServerTool(Name = ToolNames.TransferCode)]
    [Description("Перенести тип из одного проекта в другой с автоматической адаптацией " +
                 "синтаксиса C#. Для переноса из .NET 9 в .NET Core 3.1 автоматически " +
                 "понижает C# 13 -> C# 8 (record->class, init->set, и т.д.).")]
    public async Task<string> TransferCode(
        [Description("Путь к .sln/.csproj источника")] string sourcePath,
        [Description("Путь к .sln/.csproj приёмника")] string targetPath,
        [Description("Полное имя типа для переноса")] string typeName,
        CancellationToken ct = default)
    {
        // Шаг 1: Извлечь тип
        var extractRequest = new WorkerRequest
        {
            Command = WorkerCommands.ExtractTypeWithDependencies,
            SolutionOrProjectPath = sourcePath,
            TypeName = typeName,
            IncludeSource = true
        };

        var extractResponse = await _workerManager.SendCommandAsync(extractRequest, sourcePath, ct);

        if (!extractResponse.Success)
            return $"ERROR: {extractResponse.Error}";

        if (extractResponse.CodeFragments == null || extractResponse.CodeFragments.Count == 0)
            return $"Тип '{typeName}' не найден";

        var targetTfm = _resolver.ParseTargetFramework(targetPath);
        var targetCSharp = TfmToCSharpVersion(targetTfm);

        var results = new List<string>
        {
            $"## Перенос {typeName} -> {Path.GetFileName(targetPath)} ({targetTfm})",
            ""
        };

        // Шаг 2: Для каждого фрагмента -- даунгрейд синтаксиса
        foreach (var fragment in extractResponse.CodeFragments)
        {
            results.Add($"### {fragment.Kind} {fragment.TypeName}");

            var downgradeRequest = new WorkerRequest
            {
                Command = WorkerCommands.DowngradeSyntax,
                Code = fragment.SourceCode,
                TargetCSharpVersion = targetCSharp
            };

            var downgradeResponse = await _workerManager.SendCommandAsync(
                downgradeRequest, sourcePath, ct);

            if (downgradeResponse.Success && downgradeResponse.CodeFragments?.Count > 0)
            {
                var downgraded = downgradeResponse.CodeFragments[0];
                results.Add($"Трансформации: {downgradeResponse.Text}");
                results.Add("");
                results.Add("```csharp");
                results.Add(downgraded.SourceCode);
                results.Add("```");
            }
            else
            {
                results.Add("Даунгрейд не требуется или ошибка:");
                results.Add("```csharp");
                results.Add(fragment.SourceCode);
                results.Add("```");
            }

            results.Add("");
        }

        results.Add("---");
        results.Add("Скопируйте адаптированный код в целевой проект. " +
                    "Проверьте и добавьте необходимые using-директивы и NuGet-пакеты.");

        return string.Join("\n", results);
    }

    [McpServerTool(Name = ToolNames.DowngradeSyntax)]
    [Description("Понизить синтаксис C# кода до указанной версии. " +
                 "Автоматически заменяет: record->class, init->set, " +
                 "file-scoped namespace->block, primary constructor->explicit, и др.")]
    public async Task<string> DowngradeSyntax(
        [Description("Исходный код C#")] string code,
        [Description("Целевая версия C#: 8, 9, 10, 11, 12")] string targetVersion = "8",
        CancellationToken ct = default)
    {
        var request = new WorkerRequest
        {
            Command = WorkerCommands.DowngradeSyntax,
            Code = code,
            TargetCSharpVersion = $"CSharp{targetVersion}"
        };

        // Используем любой Worker (парсинг не зависит от SDK)
        var worker = await _workerManager.GetWorkerForSdkAsync("9", ct);
        var response = await worker.SendCommandAsync(
            request, 30_000, ct);

        if (!response.Success)
            return $"ERROR: {response.Error}";

        var result = response.Text ?? "";
        if (response.CodeFragments?.Count > 0)
        {
            result += "\n\n```csharp\n" + response.CodeFragments[0].SourceCode + "\n```";
        }

        return result;
    }

    private static string TfmToCSharpVersion(string tfm)
    {
        return tfm.ToLowerInvariant() switch
        {
            "netcoreapp2.2" or "netcoreapp2.1" => "CSharp7",
            "netcoreapp3.0" or "netcoreapp3.1" => "CSharp8",
            "net5.0" => "CSharp9",
            "net6.0" => "CSharp10",
            "net7.0" => "CSharp11",
            "net8.0" => "CSharp12",
            "net9.0" => "CSharp13",
            "net10.0" => "CSharp13", // C# 14 when available
            _ => "CSharp8"
        };
    }
}
