using System.Text.Json.Serialization;

namespace RoslynMcp.Contracts.Models;

public sealed class FilePosition
{
    [JsonPropertyName("filePath")]
    public string FilePath { get; set; } = "";

    [JsonPropertyName("line")]
    public int Line { get; set; }

    [JsonPropertyName("column")]
    public int Column { get; set; }

    [JsonPropertyName("endLine")]
    public int EndLine { get; set; }

    [JsonPropertyName("endColumn")]
    public int EndColumn { get; set; }

    [JsonPropertyName("preview")]
    public string? Preview { get; set; } // фрагмент строки для контекста
}
