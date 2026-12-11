using System.Text.RegularExpressions;

namespace IntegrationTests;

// What a package author experiences: referencing the NuSeal package and packing a protected package.
[Collection(IntegrationCollection.Name)]
public sealed class AuthorPackTests(TestWorkspace workspace)
{
    public static TheoryData<BuildHost> Hosts => BuildHosts.Available;

    [Fact]
    public void NuSealPackage_ContainsTheBuildFilesAndTheTask()
    {
        var entries = TestWorkspace.GetPackageEntries(workspace.NuSealPackageFile);

        entries.Should().Contain([
            "build/NuSeal.props",
            "build/NuSeal.targets",
            "buildMultiTargeting/NuSeal.props",
            "buildMultiTargeting/NuSeal.targets",
            "tasks/netstandard2.0/NuSeal.dll",
            "tasks/netstandard2.0/Mono.Cecil.dll",
        ]);
        entries.Should().NotContain(x => x.Contains("//") || x.Contains('\\'));
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void Pack_CreatesThePackageWithTheAssets(BuildHost host)
    {
        var author = workspace.CreateAuthorProject();

        var result = workspace.Pack(host, author.ProjectFile);

        result.ShouldSucceed();
        result.ShouldHaveNuSealWarnings();

        var entries = TestWorkspace.GetPackageEntries(author.PackageFile);
        entries.Should().Contain([$"build/{author.PackageId}.props", $"build/{author.PackageId}.targets"]);
        entries.Should().NotContain(x => x.StartsWith("buildTransitive/"));
        entries.Should().NotContain(x => x.Contains("//") || x.Contains('\\'));

        // The assembly created for the package is the one that the packed props file loads the task from.
        var assembly = entries.Should().ContainSingle(x => Regex.IsMatch(x, "^tools/NuSeal_[0-9a-f]{16}\\.dll$")).Subject;
        var props = TestWorkspace.ReadPackageEntry(author.PackageFile, $"build/{author.PackageId}.props");
        props.Should().Contain($"'{Path.GetFileName(assembly)}'");

        // NuSeal is needed only to create the package. The end users don't get it as a dependency.
        var nuspec = TestWorkspace.ReadPackageEntry(author.PackageFile, $"{author.PackageId}.nuspec");
        nuspec.Should().NotContain("id=\"NuSeal\"");
    }

    // The outer build of a multi-targeted project is the one that packs, and the one that checks the condition.
    [Theory]
    [MemberData(nameof(Hosts))]
    public void Pack_CreatesThePackage_GivenMultiTargetedProjectWithCondition(BuildHost host)
    {
        var author = workspace.CreateAuthorProject(
            properties: "<NuSealCondition>'#(OutputType)' == 'Exe' And 1 &lt; 2</NuSealCondition>",
            targetFrameworks: "netstandard2.0;netstandard2.1");

        var result = workspace.Pack(host, author.ProjectFile);

        result.ShouldSucceed();
        var targets = TestWorkspace.ReadPackageEntry(author.PackageFile, $"build/{author.PackageId}.targets");
        targets.Should().Contain("Condition=\"'$(OutputType)' == 'Exe' And 1 &lt; 2\"");
        Directory.EnumerateFiles(author.Directory, "*ConditionCheck*", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public void Pack_AddsTheTransitiveAssets_GivenTransitiveScope()
    {
        var author = workspace.GetAuthorPackage("<NuSealValidationScope>Transitive</NuSealValidationScope>");

        var entries = TestWorkspace.GetPackageEntries(author.PackageFile);

        entries.Should().Contain([
            $"build/{author.PackageId}.props",
            $"build/{author.PackageId}.targets",
            $"buildTransitive/{author.PackageId}.props",
            $"buildTransitive/{author.PackageId}.targets",
        ]);
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void Pack_ReportsAllProblems_AndCreatesNoPackage_GivenSettingsThatAreNotValid(BuildHost host)
    {
        var author = workspace.CreateAuthorProject("<NuSealValidationMode>Warn</NuSealValidationMode><NuSealValidationScope>All</NuSealValidationScope>");

        var result = workspace.Pack(host, author.ProjectFile);

        result.ShouldFail();
        result.ShouldHaveNuSealErrors("NUSEAL013", "NUSEAL014");
        File.Exists(author.PackageFile).Should().BeFalse();
    }

    // MSBuild is the one that checks the condition; its error is followed by ours.
    [Theory]
    [MemberData(nameof(Hosts))]
    public void Pack_Fails_AndCreatesNoPackage_GivenConditionThatIsNotValid(BuildHost host)
    {
        var author = workspace.CreateAuthorProject("<NuSealCondition>'#(OutputType)' == 'Exe</NuSealCondition>");

        var result = workspace.Pack(host, author.ProjectFile);

        result.ShouldFail();
        result.ShouldHaveNuSealErrors("NUSEAL011");
        result.Errors.Should().Contain(x => x.StartsWith("MSB"));
        File.Exists(author.PackageFile).Should().BeFalse();
    }

    [Fact]
    public void Pack_Fails_AndCreatesNoPackage_GivenOptionOfTheTargetsFileThatIsNotValid()
    {
        var author = workspace.CreateAuthorProject("<NuSealPackAssets>disabled</NuSealPackAssets>");

        var result = workspace.Pack(BuildHost.Dotnet, author.ProjectFile);

        result.ShouldFail();
        result.ShouldHaveNuSealErrors("NUSEAL017");
        File.Exists(author.PackageFile).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void Clean_RemovesTheGeneratedFiles(BuildHost host)
    {
        var author = workspace.CreateAuthorProject();
        workspace.Pack(host, author.ProjectFile).ShouldSucceed();
        GetGeneratedFiles(author).Should().HaveCount(3);

        var result = workspace.Clean(host, author.ProjectFile);

        result.ShouldSucceed();
        GetGeneratedFiles(author).Should().BeEmpty();
    }

    private static string[] GetGeneratedFiles(AuthorProject author)
    {
        var bin = Path.Combine(author.Directory, "bin");
        return Directory.EnumerateFiles(bin, "*", SearchOption.AllDirectories)
            .Where(x => Regex.IsMatch(Path.GetFileName(x), $"^({Regex.Escape(author.PackageId)}\\.(props|targets)|NuSeal_[0-9a-f]{{16}}\\.dll)$"))
            .ToArray();
    }
}
