namespace Tests;

public sealed class TaskAssemblyTests
{
    // Mono.Cecil is packed next to NuSeal's assembly in the NuSeal package. It's used only to create the assemblies of the protected packages.
    // Those assemblies are packed without any dependencies, and they must not reference it (see PackageAssemblyTests).
    [Fact]
    public void ReferencesOnlyNetStandardMSBuildAndCecil()
    {
        var references = typeof(ValidateLicenseTask).Assembly
            .GetReferencedAssemblies()
            .Select(x => x.Name);

        references.Should().BeEquivalentTo(
        [
            "netstandard",
            "Microsoft.Build.Framework",
            "Microsoft.Build.Utilities.Core",
            "Mono.Cecil",
        ]);
    }

    [Fact]
    public void MetadataMatchesTheAssembly()
    {
        var assemblyName = typeof(ValidateLicenseTask).Assembly.GetName();

        assemblyName.Name.Should().Be(NuSealMetadata.AssemblyName);
        assemblyName.Version!.ToString(3).Should().Be(NuSealMetadata.Version);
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

        content.Should().Contain($"<None Include=\"$(NuSealPackageAssembly)\" Pack=\"true\" PackagePath=\"{NuSealMetadata.PackageToolsFolder}\" ");
    }

    // A package path that is a directory must not end with a backslash. On Linux the backslash is not a directory separator,
    // so the file name is appended after it, and the package gets entries with a double slash (e.g. tools//NuSeal_x.dll).
    [Theory]
    [InlineData("src/NuSeal/build/NuSeal.targets")]
    [InlineData("src/NuSeal/NuSeal.csproj")]
    [InlineData("README.md")]
    [InlineData("readme-nuget.md")]
    public void PackagePaths_DoNotEndWithBackslash(string file)
    {
        var content = File.ReadAllText(Path.Combine(GetRepositoryRoot(), file));

        var packagePaths = System.Text.RegularExpressions.Regex.Matches(content, "PackagePath=\"([^\"]*)\"").Select(x => x.Groups[1].Value).ToArray();

        packagePaths.Should().NotBeEmpty();
        packagePaths.Should().NotContain(x => x.EndsWith('\\'));
    }

    private static string GetRepositoryRoot([System.Runtime.CompilerServices.CallerFilePath] string callerFilePath = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(callerFilePath)!, "..", ".."));
}
