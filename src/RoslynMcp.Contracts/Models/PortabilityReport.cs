using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace RoslynMcp.Contracts.Models;

/// <summary>
/// Отчёт о совместимости кода при миграции между версиями .NET.
/// </summary>
public sealed class PortabilityReport
{
    [JsonPropertyName("sourceTfm")]
    public string SourceTfm { get; set; } = "";

    [JsonPropertyName("targetTfm")]
    public string TargetTfm { get; set; } = "";

    [JsonPropertyName("typeName")]
    public string TypeName { get; set; } = "";

    [JsonPropertyName("isFullyCompatible")]
    public bool IsFullyCompatible { get; set; }

    [JsonPropertyName("syntaxIssues")]
    public List<CompatibilityIssue> SyntaxIssues { get; set; } = new();

    [JsonPropertyName("apiIssues")]
    public List<CompatibilityIssue> ApiIssues { get; set; } = new();

    [JsonPropertyName("nugetIssues")]
    public List<CompatibilityIssue> NuGetIssues { get; set; } = new();

    [JsonPropertyName("summary")]
    public string Summary { get; set; } = "";
}

public sealed class CompatibilityIssue
{
    [JsonPropertyName("severity")]
    public string Severity { get; set; } = ""; // Error, Warning, Info

    [JsonPropertyName("category")]
    public string Category { get; set; } = ""; // Syntax, API, NuGet

    [JsonPropertyName("description")]
    public string Description { get; set; } = "";

    [JsonPropertyName("location")]
    public string? Location { get; set; }

    [JsonPropertyName("suggestion")]
    public string? Suggestion { get; set; }

    [JsonPropertyName("autoFixable")]
    public bool AutoFixable { get; set; }
}
