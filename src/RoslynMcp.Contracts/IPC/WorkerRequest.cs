using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace RoslynMcp.Contracts.IPC;

/// <summary>
/// Запрос от Dispatcher к Worker.
/// </summary>
public sealed class WorkerRequest
{
    /// <summary>Команда для Worker — значение из WorkerCommands.</summary>
    [JsonPropertyName("command")]
    public string Command { get; set; } = "";

    /// <summary>Путь к .sln или .csproj.</summary>
    [JsonPropertyName("solutionOrProjectPath")]
    public string? SolutionOrProjectPath { get; set; }

    /// <summary>Путь к конкретному .cs файлу (если применимо).</summary>
    [JsonPropertyName("filePath")]
    public string? FilePath { get; set; }

    /// <summary>Имя проекта (если нужно выбрать из solution).</summary>
    [JsonPropertyName("projectName")]
    public string? ProjectName { get; set; }

    /// <summary>Полное имя типа (namespace + class).</summary>
    [JsonPropertyName("typeName")]
    public string? TypeName { get; set; }

    /// <summary>Имя символа для поиска/переименования.</summary>
    [JsonPropertyName("symbolName")]
    public string? SymbolName { get; set; }

    /// <summary>Новое имя (для переименования).</summary>
    [JsonPropertyName("newName")]
    public string? NewName { get; set; }

    /// <summary>Строка (1-based).</summary>
    [JsonPropertyName("line")]
    public int? Line { get; set; }

    /// <summary>Столбец (1-based).</summary>
    [JsonPropertyName("column")]
    public int? Column { get; set; }

    /// <summary>Фильтр severity: Error, Warning, Info, Hidden.</summary>
    [JsonPropertyName("severity")]
    public string? Severity { get; set; }

    /// <summary>Паттерн поиска (wildcard: *Service, Get*).</summary>
    [JsonPropertyName("searchPattern")]
    public string? SearchPattern { get; set; }

    /// <summary>Код для валидации/компиляции (передаётся при миграции).</summary>
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    /// <summary>Исходный TargetFramework (при миграции).</summary>
    [JsonPropertyName("sourceTfm")]
    public string? SourceTfm { get; set; }

    /// <summary>Целевой TargetFramework (при миграции).</summary>
    [JsonPropertyName("targetTfm")]
    public string? TargetTfm { get; set; }

    /// <summary>Целевая версия C# (для SyntaxDowngrade).</summary>
    [JsonPropertyName("targetCSharpVersion")]
    public string? TargetCSharpVersion { get; set; }

    /// <summary>Максимальное количество результатов.</summary>
    [JsonPropertyName("maxResults")]
    public int MaxResults { get; set; } = 100;

    /// <summary>Включать ли исходный код в ответ.</summary>
    [JsonPropertyName("includeSource")]
    public bool IncludeSource { get; set; } = false;

    /// <summary>Список путей к файлам (для batch-операций).</summary>
    [JsonPropertyName("filePaths")]
    public List<string>? FilePaths { get; set; }
}
