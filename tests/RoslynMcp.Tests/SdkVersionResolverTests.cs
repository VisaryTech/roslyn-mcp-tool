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
}
