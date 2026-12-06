using System.Reflection;
using System.Text.RegularExpressions;

namespace Tests;

public sealed class NuSealCodesTests
{
    private static readonly string[] _codes = typeof(NuSealCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(x => (string)x.GetRawConstantValue()!)
        .ToArray();

    [Fact]
    public void Codes_AreUniqueAndFollowTheFormat()
    {
        _codes.Should().NotBeEmpty();
        _codes.Should().OnlyHaveUniqueItems();
        _codes.Should().AllSatisfy(x => x.Should().MatchRegex("^NUSEAL[01][0-9]{2}$"));
    }

    // The codes are a public contract; the users refer to them in their projects (NoWarn, WarningsAsErrors).
    // If this test fails, a code was changed or removed. Don't do that; add a new code instead.
    [Fact]
    public void Codes_AreNotChanged()
    {
        var codes = typeof(NuSealCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .ToDictionary(x => x.Name, x => (string)x.GetRawConstantValue()!);

        codes.Should().Contain(new Dictionary<string, string>
        {
            ["PrivateAssetsNotSet"] = "NUSEAL001",
            ["OutputPathNotSet"] = "NUSEAL002",
            ["PackageIdNotSet"] = "NUSEAL003",
            ["PemNotDefined"] = "NUSEAL004",
            ["PemFileNotFound"] = "NUSEAL005",
            ["PemProductNameNotSet"] = "NUSEAL006",
            ["PemNotPublicKey"] = "NUSEAL007",
            ["AssetsGenerationFailed"] = "NUSEAL008",
            ["LicenseNotFound"] = "NUSEAL101",
            ["LicenseNotValid"] = "NUSEAL102",
            ["LicenseExpired"] = "NUSEAL103",
            ["LicenseExpiredWithinGracePeriod"] = "NUSEAL104",
            ["ValidationFailed"] = "NUSEAL105",
            ["ValidationArgumentsNotValid"] = "NUSEAL106",
        });
    }

    // The targets file is shipped as a static file, it can't use the constants.
    [Fact]
    public void TargetsFile_UsesTheCodeForPrivateAssets()
    {
        var content = File.ReadAllText(Path.Combine(GetRepositoryRoot(), "src", "NuSeal", "build", "NuSeal.targets"));

        var codes = Regex.Matches(content, "Code=\"([^\"]*)\"").Select(x => x.Groups[1].Value);

        codes.Should().Equal(NuSealCodes.PrivateAssetsNotSet);
        Regex.Matches(content, "<(Warning|Error)\\s").Should().HaveCount(1);
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("readme-nuget.md")]
    public void Readme_DocumentsAllCodes(string fileName)
    {
        var content = File.ReadAllText(Path.Combine(GetRepositoryRoot(), fileName));

        var documentedCodes = Regex.Matches(content, "NUSEAL[0-9]{3}").Select(x => x.Value).Distinct();

        documentedCodes.Should().BeEquivalentTo(_codes);
    }

    // Everything that the tasks emit must have a code. The tasks must use the LogCodedError, LogCodedWarning
    // and LogCodedMessage methods, and not the methods of MSBuild that don't accept a code.
    [Fact]
    public void Tasks_EmitNothingWithoutCode()
    {
        var sourceDirectory = Path.Combine(GetRepositoryRoot(), "src", "NuSeal");
        var sourceFiles = Directory.GetFiles(sourceDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(x => !x.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(x => !x.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(x => Path.GetFileName(x) != "TaskLoggingHelperExtensions.cs")
            .ToArray();

        sourceFiles.Should().NotBeEmpty();

        var violations = sourceFiles
            .SelectMany(file => File.ReadAllLines(file)
                .Select((line, index) => (file, line, number: index + 1))
                .Where(x => Regex.IsMatch(x.line, @"\.(LogError|LogWarning|LogErrorFromException|LogWarningFromException|LogMessage)\w*\(")))
            .Select(x => $"{Path.GetFileName(x.file)}({x.number}): {x.line.Trim()}");

        violations.Should().BeEmpty();
    }

    private static string GetRepositoryRoot([System.Runtime.CompilerServices.CallerFilePath] string callerFilePath = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(callerFilePath)!, "..", ".."));
}
