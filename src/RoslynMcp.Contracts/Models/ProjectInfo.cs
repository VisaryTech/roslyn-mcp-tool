using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace RoslynMcp.Contracts.Models;

public sealed class ProjectInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("path")]
    public string Path { get; set; } = "";

    [JsonPropertyName("targetFramework")]
    public string TargetFramework { get; set; } = "";

    [JsonPropertyName("targetFrameworks")]
    public List<string>? TargetFrameworks { get; set; }

    [JsonPropertyName("sdkVersion")]
    public string? SdkVersion { get; set; }

    [JsonPropertyName("languageVersion")]
    public string? LanguageVersion { get; set; }

    [JsonPropertyName("outputType")]
    public string? OutputType { get; set; } // Exe, Library

    [JsonPropertyName("sourceFileCount")]
    public int SourceFileCount { get; set; }

    [JsonPropertyName("nugetPackages")]
    public List<NuGetPackageInfo>? NuGetPackages { get; set; }

    [JsonPropertyName("projectReferences")]
    public List<string>? ProjectReferences { get; set; }
}

public sealed class NuGetPackageInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("version")]
    public string Version { get; set; } = "";
}
