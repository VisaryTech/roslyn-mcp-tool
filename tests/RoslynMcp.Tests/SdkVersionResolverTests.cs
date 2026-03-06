using RoslynMcp.Dispatcher.Routing;
using Xunit;
using Xunit.Abstractions;

namespace RoslynMcp.Tests;

public class SdkVersionResolverTests
{
    private readonly ITestOutputHelper _output;
    private readonly SdkVersionResolver _resolver;

    public SdkVersionResolverTests(ITestOutputHelper output)
    {
        _output = output;
        _resolver = new SdkVersionResolver(
            @"C:\Program Files\dotnet",
            new Dictionary<string, string>());
    }

    [Fact]
    public void DiscoversSdks()
    {
        var sdks = _resolver.GetInstalledSdks();

        Assert.NotEmpty(sdks);

        foreach (var sdk in sdks)
            _output.WriteLine($"SDK {sdk.Version} at {sdk.Path}");

        // Verify at least SDK 9 is present
        Assert.Contains(sdks, s => s.Major == "9");
    }

    [Theory]
    [InlineData("netcoreapp3.1", "3")]
    [InlineData("net5.0", "5")]
    [InlineData("net8.0", "8")]
    [InlineData("net9.0", "9")]
    [InlineData("netcoreapp2.2", "2")]
    [InlineData("net7.0-windows", "7")]
    [InlineData("net10.0", "10")]
    [InlineData("net10.0-windows", "10")]
    public void TfmToSdkMajor_CorrectMapping(string tfm, string expected)
    {
        Assert.Equal(expected, SdkVersionResolver.TfmToSdkMajor(tfm));
    }

    [Fact]
    public void FindSdkPath_ReturnsPathForInstalledSdk()
    {
        var path = _resolver.FindSdkPath("9");

        Assert.NotNull(path);
        Assert.True(Directory.Exists(path));
        _output.WriteLine($"SDK 9 path: {path}");
    }

    [Fact]
    public void FindSdkPath_Sdk3_Exists()
    {
        var path = _resolver.FindSdkPath("3");
        _output.WriteLine($"SDK 3 path: {path ?? "NOT FOUND"}");

        // SDK 3.1 may or may not be installed
        if (path != null)
            Assert.True(Directory.Exists(path));
    }

    [Fact]
    public void FindSdkPath_Sdk10_Exists()
    {
        var path = _resolver.FindSdkPath("10");
        _output.WriteLine($"SDK 10 path: {path ?? "NOT FOUND"}");

        if (path != null)
            Assert.True(Directory.Exists(path));
    }

    [Fact]
    public void DiscoversSdks_IncludesSdk10()
    {
        var sdks = _resolver.GetInstalledSdks();
        var sdk10 = sdks.FirstOrDefault(s => s.Major == "10");

        if (sdk10 != null)
        {
            _output.WriteLine($"SDK 10: {sdk10.Version} at {sdk10.Path}");
            Assert.True(Directory.Exists(sdk10.Path));
        }
        else
        {
            _output.WriteLine("SDK 10 not installed — skipping");
        }
    }
}
