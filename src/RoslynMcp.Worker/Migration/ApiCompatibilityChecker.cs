namespace RoslynMcp.Worker.Migration;

/// <summary>
/// Проверяет совместимость API при переносе кода между версиями .NET.
/// Содержит базу знаний о API, которые есть в новых версиях но отсутствуют в старых.
/// </summary>
public static class ApiCompatibilityChecker
{
    /// <summary>
    /// API и типы, которые есть в .NET 5+ но отсутствуют в .NET Core 3.1.
    /// Ключ: полное имя типа/метода, Значение: рекомендация по замене.
    /// </summary>
    public static readonly Dictionary<string, string> Net5PlusOnlyApis = new()
    {
        // Типы, отсутствующие в .NET Core 3.1
        ["System.DateOnly"] = "Используйте DateTime и берите только Date часть",
        ["System.TimeOnly"] = "Используйте TimeSpan или DateTime.TimeOfDay",
        ["System.Half"] = "Используйте float",
        ["System.Collections.Generic.PriorityQueue"] = "Используйте SortedSet<T> или NuGet-пакет",
        ["System.Runtime.Versioning.SupportedOSPlatformAttribute"] = "Используйте #if директивы",
        ["System.Runtime.Versioning.UnsupportedOSPlatformAttribute"] = "Используйте #if директивы",

        // Методы LINQ, добавленные в .NET 6+
        ["Enumerable.Chunk"] = "Реализуйте вручную через Skip/Take",
        ["Enumerable.DistinctBy"] = "Используйте GroupBy(...).Select(g => g.First())",
        ["Enumerable.ExceptBy"] = "Используйте Where + Contains",
        ["Enumerable.IntersectBy"] = "Используйте Where + Contains",
        ["Enumerable.MaxBy"] = "Используйте OrderByDescending(...).First()",
        ["Enumerable.MinBy"] = "Используйте OrderBy(...).First()",
        ["Enumerable.UnionBy"] = "Используйте Union + DistinctBy workaround",
        ["Enumerable.TryGetNonEnumeratedCount"] = "Используйте collection is ICollection<T> c ? c.Count : ...",
        ["Enumerable.Index"] = "Используйте Select((item, index) => ...)",
        ["Enumerable.CountBy"] = "Используйте GroupBy(...).ToDictionary(g => g.Key, g => g.Count())",
        ["Enumerable.AggregateBy"] = "Используйте GroupBy + Aggregate",

        // String методы
        ["String.ReplaceLineEndings"] = "Используйте Replace(\"\\r\\n\", newline).Replace(\"\\r\", newline).Replace(\"\\n\", newline)",

        // ASP.NET Core
        ["Microsoft.AspNetCore.Builder.WebApplication"] = "Используйте IHostBuilder + Startup паттерн",
        ["Microsoft.AspNetCore.Http.Results"] = "Используйте return Ok(), NotFound() и т.д. из ControllerBase",

        // EF Core различия
        ["Microsoft.EntityFrameworkCore.RelationalQueryableExtensions.ExecuteUpdateAsync"] = "Доступно только в EF Core 7+. Используйте загрузку + модификацию + SaveChanges",
        ["Microsoft.EntityFrameworkCore.RelationalQueryableExtensions.ExecuteDeleteAsync"] = "Доступно только в EF Core 7+. Используйте RemoveRange + SaveChanges",
    };

    /// <summary>
    /// Синтаксические фичи C# и минимальная версия.
    /// </summary>
    public static readonly Dictionary<string, (string version, string alternative)> CSharpFeatures = new()
    {
        ["record"] = ("C# 9.0", "Используйте class с Equals/GetHashCode"),
        ["init accessor"] = ("C# 9.0", "Используйте set (private set для защиты)"),
        ["top-level statements"] = ("C# 9.0", "Используйте static void Main()"),
        ["target-typed new"] = ("C# 9.0", "Используйте явный new TypeName()"),
        ["pattern matching (not, and, or)"] = ("C# 9.0", "Используйте if/else или switch"),
        ["file-scoped namespace"] = ("C# 10.0", "Используйте блочный namespace { }"),
        ["global using"] = ("C# 10.0", "Добавьте using в каждый файл"),
        ["constant interpolated strings"] = ("C# 10.0", "Используйте string.Format или конкатенацию"),
        ["raw string literals"] = ("C# 11.0", "Используйте @\"...\" verbatim strings"),
        ["required members"] = ("C# 11.0", "Валидируйте в конструкторе"),
        ["primary constructors"] = ("C# 12.0", "Используйте явный конструктор"),
        ["collection expressions"] = ("C# 12.0", "Используйте new List<T> { ... }"),
        ["params collections"] = ("C# 13.0", "Используйте params T[]"),
    };

    /// <summary>
    /// Проверить использование API из кода и вернуть список несовместимостей.
    /// </summary>
    public static List<(string api, string suggestion)> CheckCodeForIncompatibleApis(
        string sourceCode, string targetTfm)
    {
        var issues = new List<(string api, string suggestion)>();

        if (!IsOlderThanNet5(targetTfm)) return issues;

        foreach (var (api, suggestion) in Net5PlusOnlyApis)
        {
            // Простая проверка по наличию имени типа в коде
            var shortName = api.Split('.').Last();
            if (sourceCode.Contains(shortName))
            {
                issues.Add((api, suggestion));
            }
        }

        return issues;
    }

    private static bool IsOlderThanNet5(string tfm)
    {
        return tfm.StartsWith("netcoreapp") || tfm == "net5.0";
    }
}
