namespace Tests;

public sealed class ConsumerParametersTests
{
    [Fact]
    public void Constructor_SetsDefaultOptions_GivenNull()
    {
        var parameters = new ConsumerParameters(
            outputPath: "path/to/output",
            packageId: "Package.Id",
            pems: Array.Empty<PemData>(),
            condition: null,
            propsFile: null,
            targetsFile: null,
            validationMode: null,
            validationScope: null,
            bannerOnInvalidLicense: null);

        parameters.ValidationMode.Should().Be("Error");
        parameters.ValidationScope.Should().Be("Direct");
        parameters.Options.ValidationScope.Should().Be(NuSealValidationScope.Direct);
        parameters.TargetCondition.Should().BeEmpty();
        parameters.Options.Should().NotBeNull();
    }

    [Fact]
    public void Constructor_HandlesNullPropsAndTargetsFiles()
    {
        var parameters = new ConsumerParameters(
            outputPath: "path/to/output",
            packageId: "Package.Id",
            pems: Array.Empty<PemData>(),
            condition: null,
            propsFile: null,
            targetsFile: null,
            validationMode: "Error",
            validationScope: "Transitive",
            bannerOnInvalidLicense: null);

        parameters.PropsFile.Should().BeNull();
        parameters.TargetsFile.Should().BeNull();
        parameters.TargetCondition.Should().Be("Condition=\"'$(OutputType)' == 'Exe' Or '$(OutputType)' == 'WinExe'\"");
    }

    [Fact]
    public void Constructor_SetsPropsAndTargetsToNull_GivenEmptyStrings()
    {
        var parameters = new ConsumerParameters(
            outputPath: "path/to/output",
            packageId: "Package.Id",
            pems: Array.Empty<PemData>(),
            condition: null,
            propsFile: "",
            targetsFile: "  ",
            validationMode: "Error",
            validationScope: "Transitive",
            bannerOnInvalidLicense: null);

        parameters.PropsFile.Should().BeNull();
        parameters.TargetsFile.Should().BeNull();
    }

    [Fact]
    public void PackageNames_ContainTheTokenOfThePackage()
    {
        var parameters = new ConsumerParameters(
            outputPath: "path/to/output",
            packageId: "My.Complex.Package.Id",
            pems: Array.Empty<PemData>(),
            condition: null,
            propsFile: null,
            targetsFile: null,
            validationMode: "Error",
            validationScope: "Transitive",
            bannerOnInvalidLicense: null);

        var token = PackageAssembly.GetToken("My.Complex.Package.Id");
        parameters.PackageToken.Should().Be(token);
        parameters.PackageAssemblyName.Should().Be($"NuSeal_{token}");
        parameters.PackageTaskName.Should().Be($"ValidateLicenseTask_{token}");
    }

    [Theory]
    [InlineData("Warning", "Direct", "Warning", "Direct")]
    [InlineData("warning", "direct", "Warning", "Direct")]
    [InlineData("ERROR", "TRANSITIVE", "Error", "Transitive")]
    [InlineData("Error", "Transitive", "Error", "Transitive")]
    [InlineData("Unknown", "Unknown", "Error", "Direct")]
    public void Constructor_HandlesValidationModeAndScopeCorrectly(
        string inputValidationMode,
        string inputValidationScope,
        string expectedMode,
        string expectedScope)
    {
        var parameters = new ConsumerParameters(
            outputPath: "path/to/output",
            packageId: "Package.Id",
            pems: Array.Empty<PemData>(),
            condition: null,
            propsFile: null,
            targetsFile: null,
            validationMode: inputValidationMode,
            validationScope: inputValidationScope,
            bannerOnInvalidLicense: null);

        parameters.ValidationMode.Should().Be(expectedMode);
        parameters.ValidationScope.Should().Be(expectedScope);
        parameters.Options.ValidationScope.ToString().Should().Be(expectedScope);
    }

    [Fact]
    public void Constructor_AddsAllowedLicenseConditions()
    {
        var pem = new PemData("Product", "public-key")
        {
            AllowedLicenses = ["AGPL-3.0", "MIT"]
        };

        var parameters = new ConsumerParameters(
            outputPath: "path/to/output",
            packageId: "Package.Id",
            pems: [pem],
            condition: null,
            propsFile: null,
            targetsFile: null,
            validationMode: null,
            validationScope: "transitive",
            bannerOnInvalidLicense: null);

        parameters.TargetCondition.Should().Be(
            "Condition=\"('$(OutputType)' == 'Exe' Or '$(OutputType)' == 'WinExe') And '$(ProductLicense)' != 'AGPL-3.0' And '$(ProductLicense)' != 'MIT'\"");
    }

    [Fact]
    public void Constructor_AddsAllowedLicenseConditions_GivenMultiplePems()
    {
        var pem1 = new PemData("Product1", "public-key")
        {
            AllowedLicenses = ["AGPL-3.0", "MIT"]
        };
        var pem2 = new PemData("Product2", "another-public-key")
        {
            AllowedLicenses = ["GPL-3.0"]
        };
        var pem3 = new PemData("Product3", "yet-another-public-key");

        var parameters = new ConsumerParameters(
            outputPath: "path/to/output",
            packageId: "Package.Id",
            pems: [pem1, pem2, pem3],
            condition: null,
            propsFile: null,
            targetsFile: null,
            validationMode: null,
            validationScope: "transitive",
            bannerOnInvalidLicense: null);

        parameters.TargetCondition.Should().Be(
            "Condition=\"('$(OutputType)' == 'Exe' Or '$(OutputType)' == 'WinExe') And '$(Product1License)' != 'AGPL-3.0' And '$(Product1License)' != 'MIT' And '$(Product2License)' != 'GPL-3.0'\"");
    }

    [Fact]
    public void Constructor_AddsAllowedLicenseConditionsToConsumerCondition()
    {
        var pem = new PemData("Product", "public-key")
        {
            AllowedLicenses = ["AGPL-3.0", "MIT"]
        };

        var parameters = new ConsumerParameters(
            outputPath: "path/to/output",
            packageId: "Package.Id",
            pems: [pem],
            condition: "'$(Configuration)' == 'Release'",
            propsFile: null,
            targetsFile: null,
            validationMode: null,
            validationScope: null,
            bannerOnInvalidLicense: null);

        parameters.TargetCondition.Should().Be(
            "Condition=\"('$(Configuration)' == 'Release') And '$(ProductLicense)' != 'AGPL-3.0' And '$(ProductLicense)' != 'MIT'\"");
    }

    [Theory]
    [InlineData("Product", "ProductLicense")]
    [InlineData("Acme.Toolkit", "Acme_ToolkitLicense")]
    [InlineData("Acme Toolkit+Pro", "Acme_Toolkit_ProLicense")]
    [InlineData("Acme-Toolkit_2", "Acme-Toolkit_2License")]
    [InlineData("3DToolkit", "_3DToolkitLicense")]
    [InlineData("-Toolkit", "_-ToolkitLicense")]
    public void GetLicensePropertyName_ReturnsValidMSBuildPropertyName(string productName, string expected)
    {
        var result = ConsumerParameters.GetLicensePropertyName(productName);

        result.Should().Be(expected);
    }

    [Fact]
    public void Constructor_AddsAllowedLicenseConditions_GivenProductNameNotValidAsPropertyName()
    {
        var pem = new PemData("Acme.Toolkit", "public-key")
        {
            AllowedLicenses = ["MIT"]
        };

        var parameters = new ConsumerParameters(
            outputPath: "path/to/output",
            packageId: "Package.Id",
            pems: [pem],
            condition: null,
            propsFile: null,
            targetsFile: null,
            validationMode: null,
            validationScope: null,
            bannerOnInvalidLicense: null);

        parameters.TargetCondition.Should().Be("Condition=\"'$(Acme_ToolkitLicense)' != 'MIT'\"");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("  \r\n  \n\t")]
    public void BannerOnInvalidLicense_IsEmpty_GivenNoBanner(string? banner)
    {
        var parameters = CreateParametersWithBanner(banner);

        parameters.BannerOnInvalidLicense.Should().BeEmpty();
    }

    // The banner is a multi-line property in the project file of the author, indented as the rest of the file.
    [Fact]
    public void BannerOnInvalidLicense_HasNoSurroundingBlankLinesAndNoIndentation()
    {
        var banner = """

                  +---------+
                  |   Buy   |
                  +---------+

                    https://example.com
              
            """;

        var parameters = CreateParametersWithBanner(banner);

        var expected = string.Join(Environment.NewLine, "+---------+", "|   Buy   |", "+---------+", "", "https://example.com");
        parameters.BannerOnInvalidLicense.Should().Be(expected);
    }

    [Theory]
    [InlineData("Single line", "Single line")]
    [InlineData("   Single line   ", "Single line")]
    [InlineData("Line 1\nLine 2", "Line 1\nLine 2")]
    [InlineData("Line 1\r\nLine 2", "Line 1\nLine 2")]
    [InlineData("Line 1\rLine 2", "Line 1\nLine 2")]
    [InlineData("\r\n\r\n  Line 1  \r\n  Line 2\t\r\n\r\n", "Line 1\nLine 2")]
    [InlineData("  Line 1\n    Line 2\n Line 3", "Line 1\nLine 2\nLine 3")]
    [InlineData("\tLine 1\n\t\tLine 2", "Line 1\nLine 2")]
    [InlineData("  Line 1\n\n  Line 2", "Line 1\n\nLine 2")]
    [InlineData("  Line 1\n      \n  Line 2", "Line 1\n\nLine 2")]
    [InlineData("  |  Boxed  |  \n", "|  Boxed  |")]
    [InlineData("  A & B <c>\n  100% $(P) @(I)", "A &amp; B &lt;c&gt;\n100%25 %24(P) %40(I)")]
    public void NormalizeBanner_ReturnsTrimmedAndEscapedLines(string banner, string expected)
    {
        var result = ConsumerParameters.NormalizeBanner(banner);

        result.Should().Be(expected.Replace("\n", Environment.NewLine));
    }

    [Theory]
    [InlineData("Plain text, with 'quotes' and \"double quotes\"; and {braces}.", "Plain text, with 'quotes' and \"double quotes\"; and {braces}.")]
    [InlineData("$(Property) @(Item) %(Metadata)", "%24(Property) %40(Item) %25(Metadata)")]
    [InlineData("100% %24 %25", "100%25 %2524 %2525")]
    [InlineData("<a href=\"x\">A & B</a>", "&lt;a href=\"x\"&gt;A &amp; B&lt;/a&gt;")]
    [InlineData("&amp; ]]>", "&amp;amp; ]]&gt;")]
    public void EscapeMsBuildString_EscapesTheSpecialCharactersOfMSBuildAndXml(string value, string expected)
    {
        var result = ConsumerParameters.EscapeMsBuildString(value);

        result.Should().Be(expected);
    }

    private static ConsumerParameters CreateParametersWithBanner(string? banner)
        => new(
            outputPath: "path/to/output",
            packageId: "Prefix.PackageId",
            pems: [new PemData("Product", "public-key")],
            condition: null,
            propsFile: null,
            targetsFile: null,
            validationMode: null,
            validationScope: null,
            bannerOnInvalidLicense: banner);

    [Fact]
    public void Constructor_SetsPropertiesCorrectly()
    {
        var outputPath = "path/to/output";
        var packageId = "Prefix.PackageId";
        var pems = new[] { new PemData("Product", "public-key") };
        var condition = "'#(OutputType)' == 'Exe' Or '#(OutputType)' == 'WinExe'";
        var propsFile = "props.props";
        var targetsFile = "targets.targets";
        var validationMode = "Warning";
        var validationScope = "Direct";

        var parameters = new ConsumerParameters(
            outputPath: outputPath,
            packageId: packageId,
            pems: pems,
            condition: condition,
            propsFile: propsFile,
            targetsFile: targetsFile,
            validationMode: validationMode,
            validationScope: validationScope,
            bannerOnInvalidLicense: null);

        parameters.OutputPath.Should().Be(outputPath);
        parameters.PackageId.Should().Be(packageId);
        parameters.Pems.Should().BeSameAs(pems);
        parameters.TargetCondition.Should().Be("Condition=\"'$(OutputType)' == 'Exe' Or '$(OutputType)' == 'WinExe'\"");
        parameters.PropsFile.Should().Be(propsFile);
        parameters.TargetsFile.Should().Be(targetsFile);
        parameters.ValidationMode.Should().Be("Warning");
        parameters.Options.ValidationScope.Should().Be(NuSealValidationScope.Direct);
        parameters.PackageToken.Should().Be(PackageAssembly.GetToken("Prefix.PackageId"));
        parameters.Options.Should().NotBeNull();
    }
}
