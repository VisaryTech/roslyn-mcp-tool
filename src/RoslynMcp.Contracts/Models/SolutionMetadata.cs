using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace RoslynMcp.Contracts.Models;

public sealed class SolutionMetadata
{
    [JsonPropertyName("solutionPath")]
    public string SolutionPath { get; set; } = "";

    [JsonPropertyName("projects")]
    public List<ProjectInfo> Projects { get; set; } = new();

    [JsonPropertyName("targetFrameworks")]
    public List<string> TargetFrameworks { get; set; } = new();

    [JsonPropertyName("totalSourceFiles")]
    public int TotalSourceFiles { get; set; }
}
