namespace Tests;

public sealed class AssetsTests : IDisposable
{
    private readonly string _testDirectory;

    public AssetsTests()
    {
        _testDirectory = Path.Combine(Path.GetTempPath(), $"NuSealTests_{Guid.NewGuid()}");
        Directory.CreateDirectory(_testDirectory);
    }

    [Fact]
    public void GenerateProps_ReturnUniqueAsset()
    {
        var parameters = CreateParameters(validationMode: null, validationScope: null, condition: null, "ProductA", "ProductB");

        var expectedContent = $"""
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">

              <PropertyGroup>
                <NuSealAssembly_{_packageToken}>$([MSBuild]::NormalizePath('$(MSBuildThisFileDirectory)', '..', 'tools', 'NuSeal_{_packageToken}.dll'))</NuSealAssembly_{_packageToken}>
                <NuSealBanner_{_packageToken}>

                </NuSealBanner_{_packageToken}>
              </PropertyGroup>

              <ItemGroup>
            <Pem_{_packageToken} Include="
            {PublicKeyPem}
            " ProductName="ProductA" />
            <Pem_{_packageToken} Include="
            {PublicKeyPem}
            " ProductName="ProductB" />
              </ItemGroup>

              <UsingTask
                TaskName="NuSeal.ValidateLicenseTask_{_packageToken}"
                AssemblyFile="$(NuSealAssembly_{_packageToken})"
                TaskFactory="TaskHostFactory" />

            </Project>
            """;

        var result = Assets.GenerateProps(parameters);

        result.Should().Be(expectedContent);
    }

    [Theory]
    [InlineData("Warning", "Direct", null, "")]
    [InlineData("Error", "Transitive", null, "Condition=\"'$(OutputType)' == 'Exe' Or '$(OutputType)' == 'WinExe'\"")]
    [InlineData("Error", "Direct", "'#(OutputType)' == 'Exe' Or '#(OutputType)' == 'WinExe'", "Condition=\"'$(OutputType)' == 'Exe' Or '$(OutputType)' == 'WinExe'\"")]
    [InlineData("Warning", "Transitive", "'#(OutputType)' == 'Exe'", "Condition=\"'$(OutputType)' == 'Exe'\"")]
    public void GenerateTargets_ReturnUniqueAsset(string validationMode, string validationScope, string? condition, string expectedCondition)
    {
        var parameters = CreateParameters(validationMode, validationScope, condition, "ProductA");

        var expectedContent = $"""
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">

              <Target Name="NuSealValidateLicense_{_packageToken}"
                      AfterTargets="AfterBuild"
                      {expectedCondition}>

                <NuSeal.ValidateLicenseTask_{_packageToken}
                  TargetAssemblyPath="$(TargetPath)"
                  ProjectDirectory="$(MSBuildProjectDirectory)"
                  ProtectedPackageId="Prefix.PackageId1"
                  Pems="@(Pem_{_packageToken})"
                  ValidationMode="{validationMode}"
                  ValidationScope="{validationScope}"
                  BannerOnInvalidLicense="$(NuSealBanner_{_packageToken})"
                  />

              </Target>

            </Project>
            """;

        var result = Assets.GenerateTargets(parameters);

        result.Should().Be(expectedContent);
    }

    [Fact]
    public void GeneratedAssets_AreValidXml()
    {
        var parameters = CreateParameters(validationMode: null, validationScope: "Transitive", condition: null, "ProductA", "ProductB");

        var action = () =>
        {
            System.Xml.Linq.XDocument.Parse(Assets.GenerateProps(parameters));
            System.Xml.Linq.XDocument.Parse(Assets.GenerateTargets(parameters));
        };

        action.Should().NotThrow();
    }

    // The packages of different authors are imported into the same project of the end user.
    // Nothing in the generated assets may have the same name for two packages.
    [Theory]
    [InlineData("Author1.Package", "Author2.Package")]
    [InlineData("Author.AB", "AuthorA.B")] // The IDs that differ only in the position of a dot.
    [InlineData("Author.Package", "AuthorPackage")]
    [InlineData("Author.Package", "Author-Package")] // The IDs that differ only in the characters that are not valid in every MSBuild name.
    [InlineData("Author.Package", "Author_Package")]
    public void GeneratedAssets_ShareNoNames_GivenDifferentPackages(string packageId1, string packageId2)
    {
        var parameters1 = CreateParameters(packageId1, "ProductA");
        var parameters2 = CreateParameters(packageId2, "ProductA");

        var names1 = GetNames(Assets.GenerateProps(parameters1)).Concat(GetNames(Assets.GenerateTargets(parameters1))).ToArray();
        var names2 = GetNames(Assets.GenerateProps(parameters2)).Concat(GetNames(Assets.GenerateTargets(parameters2))).ToArray();

        names1.Should().NotBeEmpty();
        names1.Should().NotIntersectWith(names2);

        // The properties, the items, the registered task, the target, the task, and the file name of the assembly.
        static IEnumerable<string> GetNames(string asset)
        {
            var document = System.Xml.Linq.XDocument.Parse(asset);
            foreach (var element in document.Root!.Elements())
            {
                var elementName = element.Name.LocalName;
                if (elementName == "PropertyGroup" || elementName == "ItemGroup")
                {
                    foreach (var child in element.Elements())
                    {
                        yield return child.Name.LocalName;
                    }
                }
                else if (elementName == "UsingTask")
                {
                    yield return element.Attribute("TaskName")!.Value;
                }
                else if (elementName == "Target")
                {
                    yield return element.Attribute("Name")!.Value;
                    foreach (var child in element.Elements())
                    {
                        yield return child.Name.LocalName;
                    }
                }
            }

            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(asset, @"NuSeal_[A-Za-z0-9_]+.dll"))
            {
                yield return match.Value;
            }
        }
    }

    [Fact]
    public void AppendConsumerAsset_ReturnsMergedContent()
    {
        var input = """
            <Project>
                <PropertyGroup>
                    <NuSealVersion>1.0.0</NuSealVersion>
                </PropertyGroup>
            </Project>
            """;

        var consumerAssetFile = Path.Combine(_testDirectory, "consumer.props");
        var consumerAsset = """
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                <PropertyGroup>
                    <TestProperty>TestValue</TestProperty>
                </PropertyGroup>
            </Project>
            """;
        File.WriteAllText(consumerAssetFile, consumerAsset);

        var expectedContent = """
            <Project>
                <PropertyGroup>
                    <NuSealVersion>1.0.0</NuSealVersion>
                </PropertyGroup>

                <PropertyGroup>
                    <TestProperty>TestValue</TestProperty>
                </PropertyGroup>

            </Project>
            """;

        var result = Assets.AppendConsumerAsset(input, consumerAssetFile);

        result.Should().Be(expectedContent);
    }

    [Fact]
    public void AppendConsumerAsset_ReturnInput_GivenEmptyAsset()
    {
        var input = """
            <Project>
                <PropertyGroup>
                    <NuSealVersion>1.0.0</NuSealVersion>
                </PropertyGroup>
            </Project>
            """;

        var consumerAssetFile = Path.Combine(_testDirectory, "consumer.props");
        var consumerAsset = """
                <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                </Project>
                """;
        File.WriteAllText(consumerAssetFile, consumerAsset);

        var result = Assets.AppendConsumerAsset(input, consumerAssetFile);

        result.Should().Be(input);
    }

    [Fact]
    public void AppendConsumerAsset_ReturnInput_GivenAssetFileDoesntExist()
    {
        var input = "test content";
        var file = Path.Combine(_testDirectory, "nonexistent.props");

        var result = Assets.AppendConsumerAsset(input, file);

        result.Should().Be(input);
    }

    [Fact]
    public void AppendConsumerAsset_ReturnInput_GivenNullAssetFile()
    {
        var input = "test content";

        var result = Assets.AppendConsumerAsset(input, null);

        result.Should().Be(input);
    }

    [Fact]
    public void RemoveProjectTags_GivenValidContent()
    {
        var input = """
            <Project Sdk=""Microsoft.NET.Sdk"">
                <PropertyGroup>
                    <TestProperty>TestValue</TestProperty>
                </PropertyGroup>
            </Project>
            """;

        var expected = """

                <PropertyGroup>
                    <TestProperty>TestValue</TestProperty>
                </PropertyGroup>

            """;

        var result = Assets.RemoveProjectTags(input, "filename");

        result.Should().Be(expected);
    }

    [Fact]
    public void RemoveProjectTags_RemovesXmlDeclarationAndAnythingOutsideProjectTags()
    {
        var input = """
            <?xml version="1.0" encoding="utf-8"?>
            <!-- Some header -->
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                <PropertyGroup>
                    <TestProperty>TestValue</TestProperty>
                </PropertyGroup>
            </Project>

            """;

        var expected = """

                <PropertyGroup>
                    <TestProperty>TestValue</TestProperty>
                </PropertyGroup>

            """;

        var result = Assets.RemoveProjectTags(input, "filename");

        result.Should().Be(expected);
    }

    [Fact]
    public void AppendConsumerAsset_ReturnsValidXml_GivenAssetWithXmlDeclaration()
    {
        var input = """
            <Project>
                <PropertyGroup>
                    <NuSealVersion>1.0.0</NuSealVersion>
                </PropertyGroup>
            </Project>
            """;

        var consumerAssetFile = Path.Combine(_testDirectory, "consumer.props");
        var consumerAsset = """
            <?xml version="1.0" encoding="utf-8"?>
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                <PropertyGroup>
                    <TestProperty>TestValue</TestProperty>
                </PropertyGroup>
            </Project>
            """;
        File.WriteAllText(consumerAssetFile, consumerAsset);

        var result = Assets.AppendConsumerAsset(input, consumerAssetFile);

        result.Should().NotContain("<?xml");
        var document = System.Xml.Linq.XDocument.Parse(result);
        document.Descendants("TestProperty").Should().ContainSingle();
        document.Descendants("NuSealVersion").Should().ContainSingle();
    }

    [Fact]
    public void RemoveProjectTags_ThrowsArgumentException_GivenNoProjectStartTag()
    {
        var input = """
                <PropertyGroup>
                    <TestProperty>TestValue</TestProperty>
                </PropertyGroup>
            </Project>
            """;

        var action = () =>
        {
            Assets.RemoveProjectTags(input, "filename");
        };

        action.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RemoveProjectTags_ThrowsArgumentException_GivenNoEndTag()
    {
        var input = """
            <Project Sdk=""Microsoft.NET.Sdk"">
                <PropertyGroup>
                    <TestProperty>TestValue</TestProperty>
                </PropertyGroup>
            """;

        var action = () =>
        {
            Assets.RemoveProjectTags(input, "filename");
        };

        action.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RemoveProjectTags_ThrowsArgumentException_GivenNoClosingTags()
    {
        var input = """
            <Project Sdk=""Microsoft.NET.Sdk""
                <PropertyGroup
            """;

        var action = () =>
        {
            Assets.RemoveProjectTags(input, "filename");
        };

        action.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RemoveProjectTags_ThrowsArgumentException_GivenOpenAngleBracketButNoProjectTag()
    {
        var input = """
            <This is not a project tag but has an open angle bracket
                <PropertyGroup>
                    <TestProperty>TestValue</TestProperty>
                </PropertyGroup>
            """;

        var action = () =>
        {
            Assets.RemoveProjectTags(input, "filename");
        };

        action.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void DetectLineEnding_ReturnCRLF_GivenCRLF()
    {
        var input = "some\r\ntext";

        var result = Assets.DetectLineEnding(input);

        result.Should().Be("\r\n");
    }

    [Fact]
    public void DetectLineEnding_ReturnLF_GivenLF()
    {
        var input = "some\ntext";

        var result = Assets.DetectLineEnding(input);

        result.Should().Be("\n");
    }

    [Fact]
    public void DetectLineEnding_ReturnLF_GivenNoNewLine()
    {
        var input = "some text";

        var result = Assets.DetectLineEnding(input);

        result.Should().Be("\n");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_testDirectory, true);
        }
        catch
        {
        }
    }

    private static readonly string _packageToken = PackageAssembly.GetToken("Prefix.PackageId1");

    // The banner is a literal text. The characters that are special for XML and MSBuild are escaped, and its lines are not indented.
    [Fact]
    public void GenerateProps_ReturnsAssetWithBanner_GivenBanner()
    {
        var parameters = CreateParametersWithBanner("""
            +---------+
            |   Buy   |
            +---------+

            Visit <https://example.com?a=1&b=2>, 100% $(NotAProperty) @(NotAnItem) %(NotMetadata)
            """);

        var expectedContent = $"""
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">

              <PropertyGroup>
                <NuSealAssembly_{_packageToken}>$([MSBuild]::NormalizePath('$(MSBuildThisFileDirectory)', '..', 'tools', 'NuSeal_{_packageToken}.dll'))</NuSealAssembly_{_packageToken}>
                <NuSealBanner_{_packageToken}>
            +---------+
            |   Buy   |
            +---------+

            Visit &lt;https://example.com?a=1&amp;b=2&gt;, 100%25 %24(NotAProperty) %40(NotAnItem) %25(NotMetadata)
                </NuSealBanner_{_packageToken}>
              </PropertyGroup>

              <ItemGroup>
            <Pem_{_packageToken} Include="
            {PublicKeyPem}
            " ProductName="ProductA" />
              </ItemGroup>

              <UsingTask
                TaskName="NuSeal.ValidateLicenseTask_{_packageToken}"
                AssemblyFile="$(NuSealAssembly_{_packageToken})"
                TaskFactory="TaskHostFactory" />

            </Project>
            """;

        var result = Assets.GenerateProps(parameters);

        result.Should().Be(expectedContent);
        System.Xml.Linq.XDocument.Parse(result).Should().NotBeNull();
    }

    [Fact]
    public void GenerateTargets_ReturnsAssetWithBannerArgument_GivenBanner()
    {
        var parameters = CreateParametersWithBanner("Line 1\nLine 2");

        var expectedContent = $"""
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">

              <Target Name="NuSealValidateLicense_{_packageToken}"
                      AfterTargets="AfterBuild"
                      >

                <NuSeal.ValidateLicenseTask_{_packageToken}
                  TargetAssemblyPath="$(TargetPath)"
                  ProjectDirectory="$(MSBuildProjectDirectory)"
                  ProtectedPackageId="Prefix.PackageId1"
                  Pems="@(Pem_{_packageToken})"
                  ValidationMode="Error"
                  ValidationScope="Direct"
                  BannerOnInvalidLicense="$(NuSealBanner_{_packageToken})"
                  />

              </Target>

            </Project>
            """;

        var result = Assets.GenerateTargets(parameters);

        result.Should().Be(expectedContent);
    }

    private ConsumerParameters CreateParametersWithBanner(string banner)
        => new(
            outputPath: _testDirectory,
            packageId: "Prefix.PackageId1",
            pems: GeneratePemData("ProductA"),
            condition: null,
            propsFile: null,
            targetsFile: null,
            validationMode: null,
            validationScope: null,
            bannerOnInvalidLicense: banner);

    private ConsumerParameters CreateParameters(string? validationMode, string? validationScope, string? condition, params string[] productNames)
        => CreateParameters("Prefix.PackageId1", validationMode, validationScope, condition, productNames);

    private ConsumerParameters CreateParameters(string packageId, params string[] productNames)
        => CreateParameters(packageId, validationMode: null, validationScope: null, condition: null, productNames);

    private ConsumerParameters CreateParameters(string packageId, string? validationMode, string? validationScope, string? condition, string[] productNames)
        => new(
            outputPath: _testDirectory,
            packageId: packageId,
            pems: GeneratePemData(productNames),
            condition: condition,
            propsFile: null,
            targetsFile: null,
            validationMode: validationMode,
            validationScope: validationScope,
            bannerOnInvalidLicense: null);

    private static PemData[] GeneratePemData(params string[] productNames)
    {
        return productNames.Select(productName => new PemData(productName, PublicKeyPem)).ToArray();
    }

    private const string PublicKeyPem = """
        -----BEGIN PUBLIC KEY-----
        MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAygsSRxp1MInUqDz2nPk+
        +BPP8ojPdydEg8inQbx7SonV+HBuUfRnbhp/0w298bQP0X1fz+RwnjUDdakV9vsa
        zrK3RH/Ulq0tLrQXKBRZVP2rot4SWWYcdncnvYIiXSpAK2kisxYX1BL56wAEigKX
        CoCmQl8YleATGf2EEZ80tOmL6eEtJZ3rFxcaIbdx6z10XwIkvMM4CgbEPIpGZqva
        lceYsQ/KioeoxbyjBiNOu3DnkjpzhgbDg/dMKMVvZ1DiJBWvaKkToVDpfGFFpwUs
        OEvTfMysHGQ/YqQU+AoGjQJr3/n4X9+THSsXF+Ga7mxMc9x9SwOMebM9q6LDUoG7
        cQIDAQAB
        -----END PUBLIC KEY-----
        """;
}
