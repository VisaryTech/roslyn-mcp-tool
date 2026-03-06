using Microsoft.CodeAnalysis.CSharp;
using RoslynMcp.Worker.Migration;
using Xunit;
using Xunit.Abstractions;

namespace RoslynMcp.Tests;

public class SyntaxDowngraderTests
{
    private readonly ITestOutputHelper _output;

    public SyntaxDowngraderTests(ITestOutputHelper output) { _output = output; }

    [Fact]
    public void FileScopedNamespace_ConvertedToBlock()
    {
        var code = @"
namespace MyApp.Services;

public class OrderService
{
    public void Process() { }
}";

        var (result, transforms) = SyntaxDowngrader.DowngradeCode(code, LanguageVersion.CSharp8);

        _output.WriteLine(result);

        Assert.Contains("namespace MyApp.Services", result);
        Assert.Contains("{", result); // block namespace
        Assert.Contains("File-scoped namespace", transforms.First());
    }

    [Fact]
    public void InitAccessor_ConvertedToSet()
    {
        var code = @"
namespace Test;

public class Order
{
    public string Name { get; init; }
}";

        var (result, transforms) = SyntaxDowngrader.DowngradeCode(code, LanguageVersion.CSharp8);

        _output.WriteLine(result);

        Assert.Contains("set;", result);
        Assert.DoesNotContain("init;", result);
    }

    [Fact]
    public void IsNotNull_ConvertedToNotEquals()
    {
        var code = @"
namespace Test;

public class Checker
{
    public bool Check(object x) => x is not null;
}";

        var (result, transforms) = SyntaxDowngrader.DowngradeCode(code, LanguageVersion.CSharp8);

        _output.WriteLine(result);

        Assert.Contains("!=", result);
        Assert.DoesNotContain("is not null", result);
    }

    [Fact]
    public void Record_ConvertedToClass()
    {
        var code = @"
namespace Test;

public record OrderDto(string Name, int Quantity);
";

        var (result, transforms) = SyntaxDowngrader.DowngradeCode(code, LanguageVersion.CSharp8);

        _output.WriteLine(result);

        Assert.Contains("class OrderDto", result);
        Assert.DoesNotContain("record", result);
        Assert.Contains("public string Name", result);
        Assert.Contains("public int Quantity", result);
    }

    [Fact]
    public void NoDowngradeNeeded_ForCSharp8Code()
    {
        var code = @"
namespace Test
{
    public class SimpleClass
    {
        public string Name { get; set; }
        public void DoWork() { }
    }
}";

        var (result, transforms) = SyntaxDowngrader.DowngradeCode(code, LanguageVersion.CSharp8);

        Assert.Empty(transforms);
    }
}
