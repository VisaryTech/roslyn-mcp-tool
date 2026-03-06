using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace RoslynMcp.Contracts.Models;

/// <summary>
/// Фрагмент кода для переноса между проектами.
/// </summary>
public sealed class CodeFragment
{
    [JsonPropertyName("typeName")]
    public string TypeName { get; set; } = "";

    [JsonPropertyName("namespace")]
    public string Namespace { get; set; } = "";

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = ""; // Class, Interface, Enum, Record, Struct

    [JsonPropertyName("sourceCode")]
    public string SourceCode { get; set; } = "";

    [JsonPropertyName("filePath")]
    public string? FilePath { get; set; }

    [JsonPropertyName("usings")]
    public List<string> Usings { get; set; } = new();

    [JsonPropertyName("dependencies")]
    public List<string> Dependencies { get; set; } = new(); // типы, от которых зависит

    [JsonPropertyName("nugetDependencies")]
    public List<NuGetPackageInfo> NuGetDependencies { get; set; } = new();

    [JsonPropertyName("languageFeatures")]
    public List<string> LanguageFeatures { get; set; } = new(); // record, init, etc.
}
