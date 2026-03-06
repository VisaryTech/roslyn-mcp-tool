namespace RoslynMcp.Contracts.Constants;

/// <summary>
/// Константы команд Worker'а. Используются в WorkerRequest.Command.
/// </summary>
public static class WorkerCommands
{
    // --- Управление ---
    public const string Ping = "ping";
    public const string Shutdown = "shutdown";
    public const string GetStatus = "get_status";

    // --- Загрузка ---
    public const string LoadSolution = "load_solution";
    public const string LoadProject = "load_project";
    public const string UnloadSolution = "unload_solution";

    // --- Анализ ---
    public const string GetDiagnostics = "get_diagnostics";
    public const string ValidateFile = "validate_file";
    public const string GetCodeMetrics = "get_code_metrics";
    public const string FindUnusedCode = "find_unused_code";

    // --- Навигация ---
    public const string FindReferences = "find_references";
    public const string GoToDefinition = "go_to_definition";
    public const string FindImplementations = "find_implementations";
    public const string GetMembers = "get_members";
    public const string SearchSymbols = "search_symbols";

    // --- Рефакторинг ---
    public const string Rename = "rename";
    public const string ExtractInterface = "extract_interface";

    // --- Миграция ---
    public const string ExtractTypeWithDependencies = "extract_type_with_deps";
    public const string CheckCompatibility = "check_compatibility";
    public const string DowngradeSyntax = "downgrade_syntax";
    public const string ValidateCode = "validate_code";

    // --- Новые команды ---
    public const string GetTypeHierarchy = "get_type_hierarchy";
    public const string GetMethodBody = "get_method_body";
    public const string BatchValidate = "batch_validate";
}
