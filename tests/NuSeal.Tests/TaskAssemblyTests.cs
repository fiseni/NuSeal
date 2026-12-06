namespace Tests;

public sealed class TaskAssemblyTests
{
    // NuSeal's assembly is packed in the protected packages without any dependencies.
    // Everything it references must be provided by MSBuild on the end user's machine, in a version we don't control.
    // If we compile against a newer version than the one MSBuild provides (older SDKs and Visual Studio versions),
    // the validation task fails to load, and the license validation is skipped.
    // That happened with System.Text.Json, and with System.Memory (it's referenced once a Span or Memory based API is used).
    // So, we reference only the .NET Standard library and MSBuild itself.
    // If this test fails, a new reference was introduced. Use an API that doesn't require it.
    [Fact]
    public void ReferencesOnlyNetStandardAndMSBuild()
    {
        var references = typeof(ValidateLicenseTask_PackageToken0000).Assembly
            .GetReferencedAssemblies()
            .Select(x => x.Name);

        references.Should().BeEquivalentTo(
        [
            "netstandard",
            "Microsoft.Build.Framework",
            "Microsoft.Build.Utilities.Core",
        ]);
    }

    [Fact]
    public void MetadataMatchesTheAssembly()
    {
        var assemblyName = typeof(ValidateLicenseTask_PackageToken0000).Assembly.GetName();

        assemblyName.Name.Should().Be(NuSealMetadata.AssemblyName);
        assemblyName.Version!.ToString(3).Should().Be(NuSealMetadata.Version);
        NuSealMetadata.AssemblyName.Should().Be($"NuSeal_{NuSealMetadata.PackageTokenPlaceholder}");
        NuSealMetadata.ValidateTaskName.Should().Be($"ValidateLicenseTask_{NuSealMetadata.PackageTokenPlaceholder}");
    }

    // The props file is shipped as a static file, it can't use the constants.
    [Fact]
    public void PropsFileLoadsTheCurrentAssembly()
    {
        var propsFile = Path.Combine(GetRepositoryRoot(), "src", "NuSeal", "build", "NuSeal.props");

        var content = File.ReadAllText(propsFile);

        content.Should().Contain($"{NuSealMetadata.AssemblyName}.dll");
    }

    // The targets file is shipped as a static file, it can't use the constants.
    [Fact]
    public void TargetsFilePacksTheAssemblyIntoThePackageToolsFolder()
    {
        var targetsFile = Path.Combine(GetRepositoryRoot(), "src", "NuSeal", "build", "NuSeal.targets");

        var content = File.ReadAllText(targetsFile);

        content.Should().Contain($"<None Include=\"$(NuSealPackageAssembly)\" Pack=\"true\" PackagePath=\"{NuSealMetadata.PackageToolsFolder}\\\"");
    }

    private static string GetRepositoryRoot([System.Runtime.CompilerServices.CallerFilePath] string callerFilePath = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(callerFilePath)!, "..", ".."));
}
