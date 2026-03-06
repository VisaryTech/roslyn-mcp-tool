using System.Collections.Generic;
using System.Text.Json.Serialization;
using RoslynMcp.Contracts.Models;

namespace RoslynMcp.Contracts.IPC;

/// <summary>
/// Ответ от Worker к Dispatcher.
/// </summary>
public sealed class WorkerResponse
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("error")]
    public string? Error { get; set; }

    [JsonPropertyName("errorDetails")]
    public string? ErrorDetails { get; set; }

    // --- Результаты разных команд ---

    [JsonPropertyName("solutionMetadata")]
    public SolutionMetadata? SolutionMetadata { get; set; }

    [JsonPropertyName("projects")]
    public List<ProjectInfo>? Projects { get; set; }

    [JsonPropertyName("diagnostics")]
    public List<DiagnosticInfo>? Diagnostics { get; set; }

    [JsonPropertyName("symbols")]
    public List<SymbolInfo>? Symbols { get; set; }

    [JsonPropertyName("members")]
    public List<MemberInfo>? Members { get; set; }

    [JsonPropertyName("codeFragments")]
    public List<CodeFragment>? CodeFragments { get; set; }

    [JsonPropertyName("portabilityReport")]
    public PortabilityReport? PortabilityReport { get; set; }

    [JsonPropertyName("references")]
    public List<FilePosition>? References { get; set; }

    [JsonPropertyName("text")]
    public string? Text { get; set; }

    [JsonPropertyName("modifiedFiles")]
    public List<string>? ModifiedFiles { get; set; }

    // --- Метрики ---

    [JsonPropertyName("elapsedMs")]
    public long ElapsedMs { get; set; }

    [JsonPropertyName("memoryMb")]
    public double MemoryMb { get; set; }

    public static WorkerResponse Ok(string? text = null) =>
        new() { Success = true, Text = text };

    public static WorkerResponse Fail(string error, string? details = null) =>
        new() { Success = false, Error = error, ErrorDetails = details };
}
