namespace RoslynMcp.Contracts.Constants;

/// <summary>
/// Имена MCP-инструментов, видимых Claude Desktop.
/// </summary>
public static class ToolNames
{
    public const string LoadSolution = "roslyn_load_solution";
    public const string ListProjects = "roslyn_list_projects";
    public const string GetSdkStatus = "roslyn_sdk_status";
    public const string GetDiagnostics = "roslyn_get_diagnostics";
    public const string ValidateFile = "roslyn_validate_file";
    public const string FindReferences = "roslyn_find_references";
    public const string GoToDefinition = "roslyn_go_to_definition";
    public const string FindImplementations = "roslyn_find_implementations";
    public const string GetMembers = "roslyn_get_members";
    public const string SearchSymbols = "roslyn_search_symbols";
    public const string Rename = "roslyn_rename";
    public const string AnalyzePortability = "roslyn_analyze_portability";
    public const string TransferCode = "roslyn_transfer_code";
    public const string DowngradeSyntax = "roslyn_downgrade_syntax";
    public const string CompareAPIs = "roslyn_compare_apis";

    // --- Новые инструменты ---
    public const string CompareTypes = "roslyn_compare_types";
    public const string GetTypeHierarchy = "roslyn_get_type_hierarchy";
    public const string GetMethodBody = "roslyn_get_method_body";
    public const string DiffFiles = "roslyn_diff_files";
    public const string SuggestNugetCompatibility = "roslyn_suggest_nuget_compatibility";
    public const string BatchValidate = "roslyn_batch_validate";
}
