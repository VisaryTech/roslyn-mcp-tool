using RoslynMcp.Dispatcher.Routing;
using Xunit;
using Xunit.Abstractions;

namespace RoslynMcp.Tests;

/// <summary>
/// Tests on real user projects.
/// Skipped if projects are not found.
/// </summary>
public class RealProjectTests
{
    private readonly ITestOutputHelper _output;
    private readonly SdkVersionResolver _resolver;

    // Real project paths
    private const string Net9Project = @"E:\Repos\yanao\vis-9-api";
    private const string Net31Project = @"E:\Repos\yanao\vis-4-yanao";

    public RealProjectTests(ITestOutputHelper output)
    {
        _output = output;
        _resolver = new SdkVersionResolver(
            @"C:\Program Files\dotnet",
            new Dictionary<string, string>());
    }

    [SkippableFact]
    public void DetectTfm_Net9Project()
    {
        var csprojFiles = FindCsprojFiles(Net9Project);
        Skip.If(csprojFiles.Length == 0, $"Project not found: {Net9Project}");

        foreach (var csproj in csprojFiles.Take(20))
        {
            var tfm = _resolver.ParseTargetFramework(csproj);
            var sdk = SdkVersionResolver.TfmToSdkMajor(tfm);
            _output.WriteLine($"{Path.GetFileName(csproj)}: TFM={tfm}, SDK={sdk}");
        }
    }

    [SkippableFact]
    public void DetectTfm_Net31Project()
    {
        var csprojFiles = FindCsprojFiles(Net31Project);
        Skip.If(csprojFiles.Length == 0, $"Project not found: {Net31Project}");

        foreach (var csproj in csprojFiles.Take(20))
        {
            var tfm = _resolver.ParseTargetFramework(csproj);
            var sdk = SdkVersionResolver.TfmToSdkMajor(tfm);
            _output.WriteLine($"{Path.GetFileName(csproj)}: TFM={tfm}, SDK={sdk}");
        }
    }

    [SkippableFact]
    public void DetectSolutionTfms_Net9()
    {
        var slnFiles = Directory.Exists(Net9Project)
            ? Directory.GetFiles(Net9Project, "*.sln", SearchOption.TopDirectoryOnly)
            : Array.Empty<string>();

        Skip.If(slnFiles.Length == 0, "No .sln found in vis-9-api");

        var tfms = _resolver.ResolveSolutionTfms(slnFiles[0]);
        _output.WriteLine($"Solution: {slnFiles[0]}");
        _output.WriteLine($"Projects: {tfms.Count}");
        foreach (var (path, tfm) in tfms.Take(30))
            _output.WriteLine($"  {Path.GetFileName(path)}: {tfm}");
    }

    [SkippableFact]
    public void DetectSolutionTfms_Net31()
    {
        var slnFiles = Directory.Exists(Net31Project)
            ? Directory.GetFiles(Net31Project, "*.sln", SearchOption.TopDirectoryOnly)
            : Array.Empty<string>();

        Skip.If(slnFiles.Length == 0, "No .sln found in vis-4-yanao");

        var tfms = _resolver.ResolveSolutionTfms(slnFiles[0]);
        _output.WriteLine($"Solution: {slnFiles[0]}");
        _output.WriteLine($"Projects: {tfms.Count}");
        foreach (var (path, tfm) in tfms.Take(30))
            _output.WriteLine($"  {Path.GetFileName(path)}: {tfm}");
    }

    private static string[] FindCsprojFiles(string dir)
    {
        if (!Directory.Exists(dir)) return Array.Empty<string>();
        return Directory.GetFiles(dir, "*.csproj", SearchOption.AllDirectories);
    }
}
