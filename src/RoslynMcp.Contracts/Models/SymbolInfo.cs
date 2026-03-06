using System.Text.Json.Serialization;

namespace RoslynMcp.Contracts.Models;

public sealed class SymbolInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("fullName")]
    public string FullName { get; set; } = "";

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = ""; // Class, Method, Property, Field, Interface, Enum, etc.

    [JsonPropertyName("accessibility")]
    public string Accessibility { get; set; } = ""; // Public, Private, Internal, Protected

    [JsonPropertyName("filePath")]
    public string? FilePath { get; set; }

    [JsonPropertyName("line")]
    public int Line { get; set; }

    [JsonPropertyName("column")]
    public int Column { get; set; }

    [JsonPropertyName("containingType")]
    public string? ContainingType { get; set; }

    [JsonPropertyName("containingNamespace")]
    public string? ContainingNamespace { get; set; }

    [JsonPropertyName("returnType")]
    public string? ReturnType { get; set; }

    [JsonPropertyName("documentation")]
    public string? Documentation { get; set; }
}
