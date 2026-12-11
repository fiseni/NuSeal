using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Tests;

public sealed class GenerateConsumerAssetsTaskTests : IDisposable
{
    private readonly TestBuildEngine _buildEngine;
    private readonly string _testDirectory;

    public GenerateConsumerAssetsTaskTests()
    {
        _buildEngine = new TestBuildEngine();
        _testDirectory = Path.Combine(Path.GetTempPath(), $"NuSealTests_{Guid.NewGuid()}");
        Directory.CreateDirectory(_testDirectory);
    }

    [Fact]
    public void ReturnsFalse_LogsError_GivenExceptionInProcessing()
    {
        // The output path can't be created, a file with the same name exists.
        var invalidOutputPath = Path.Combine(_testDirectory, "file.txt");
        File.WriteAllText(invalidOutputPath, "Dummy content");

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = invalidOutputPath,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ConsumerPropsFile = null,
            ConsumerTargetsFile = null,
            ValidationMode = null,
            ValidationScope = null,
        };
        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.AssetsGenerationFailed);
    }

    [Fact]
    public void ReturnsTrueAndGeneratesAssets_GivenNonExistentOutputPath()
    {
        var nonExistentPath = Path.Combine(_testDirectory, "nonexistent", "nested");

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = nonExistentPath,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ConsumerPropsFile = null,
            ConsumerTargetsFile = null,
            ValidationMode = null,
            ValidationScope = null,
        };
        var result = task.Execute();

        result.Should().BeTrue();
        File.Exists(Path.Combine(nonExistentPath, "Prefix.PackageId1.props")).Should().BeTrue();
        File.Exists(Path.Combine(nonExistentPath, "Prefix.PackageId1.targets")).Should().BeTrue();
        File.Exists(task.NuSealPackageAssembly).Should().BeTrue();
        Path.GetDirectoryName(task.NuSealPackageAssembly).Should().Be(nonExistentPath);
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsFalse_LogsError_GivenNonExistentPemFile()
    {
        var pemItem = new TaskItem(Path.Combine(_testDirectory, "nonexistent.pem"));
        pemItem.SetMetadata("ProductName", "ProductA");

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = [pemItem],
            ConsumerPropsFile = null,
            ConsumerTargetsFile = null,
            ValidationMode = null,
            ValidationScope = null,
        };
        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.PemFileNotFound);
        File.Exists(Path.Combine(_testDirectory, "Prefix.PackageId1.props")).Should().BeFalse();
    }

    [Theory]
    [InlineData(PemKind.PrivateKey)]
    [InlineData(PemKind.PublicAndPrivateKey)]
    [InlineData(PemKind.NotAKey)]
    [InlineData(PemKind.Empty)]
    public void ReturnsFalse_LogsError_GivenPemIsNotSolelyAPublicKey(PemKind pemKind)
    {
        var keys = RsaKeyGenerator.GeneratePem();
        var pemContent = pemKind switch
        {
            PemKind.PrivateKey => keys.PrivateKey,
            PemKind.PublicAndPrivateKey => $"{keys.PublicKey}{Environment.NewLine}{keys.PrivateKey}",
            PemKind.NotAKey => "this is not a key",
            _ => "",
        };
        var pemFile = Path.Combine(_testDirectory, "key.pem");
        File.WriteAllText(pemFile, pemContent);
        var pemItem = new TaskItem(pemFile);
        pemItem.SetMetadata("ProductName", "ProductA");

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = [pemItem],
            ConsumerPropsFile = null,
            ConsumerTargetsFile = null,
            ValidationMode = null,
            ValidationScope = null,
        };
        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.PemNotPublicKey);
        File.Exists(Path.Combine(_testDirectory, "Prefix.PackageId1.props")).Should().BeFalse();
    }

    public enum PemKind
    {
        PrivateKey,
        PublicAndPrivateKey,
        NotAKey,
        Empty,
    }

    // MSBuild reports a missing value of a [Required] parameter on its own (MSB4044), and the task is never executed.
    // The task validates its parameters, so the errors have our codes and messages.
    [Fact]
    public void HasNoRequiredParameters()
    {
        var requiredParameters = typeof(GenerateConsumerAssetsTask).GetProperties()
            .Where(x => x.IsDefined(typeof(RequiredAttribute), inherit: true))
            .Select(x => x.Name);

        requiredParameters.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsFalse_LogsError_GivenNoParameters()
    {
        // That's the state of the task if MSBuild is given empty values; it doesn't set the parameters at all.
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
        };
        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Select(x => x.Code).Should().Equal(NuSealCodes.OutputPathNotSet, NuSealCodes.PackageIdNotSet, NuSealCodes.PemNotDefined);
    }

    [Fact]
    public void ReturnsFalse_LogsError_GivenNullPems()
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = null!,
        };
        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.PemNotDefined);
    }

    [Fact]
    public void ReturnsFalse_LogsError_GivenEmptyConsumerOutputPath()
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = "",
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ConsumerPropsFile = null,
            ConsumerTargetsFile = null,
            ValidationMode = null,
            ValidationScope = null,
        };
        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.OutputPathNotSet);
    }

    [Fact]
    public void ReturnsFalse_LogsError_GivenEmptyConsumerPackageId()
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ConsumerPropsFile = null,
            ConsumerTargetsFile = null,
            ValidationMode = null,
            ValidationScope = null,
        };
        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.PackageIdNotSet);
    }

    [Fact]
    public void ReturnsFalse_LogsError_GivenEmptyPems()
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = Array.Empty<ITaskItem>(),
            ConsumerPropsFile = null,
            ConsumerTargetsFile = null,
            ValidationMode = null,
            ValidationScope = null,
        };
        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.PemNotDefined);
    }

    [Fact]
    public void ReturnsFalse_LogsError_GivenPemWithMissingProductName()
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("Product1", ""),
            ConsumerPropsFile = null,
            ConsumerTargetsFile = null,
            ValidationMode = null,
            ValidationScope = null,
        };
        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.PemProductNameNotSet);
    }

    [Fact]
    public void ReturnTrueAndGeneratesAssets()
    {
        var consumerPropsFile = Path.Combine(_testDirectory, "consumer.props");
        var consumerProps = """
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                <PropertyGroup>
                    <TestProperty>PropsTestValue</TestProperty>
                </PropertyGroup>
            </Project>
            """;
        File.WriteAllText(consumerPropsFile, consumerProps);

        var consumerTargetsFile = Path.Combine(_testDirectory, "consumer.targets");
        var consumerTargets = """
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                <PropertyGroup>
                    <TestProperty>TargetsTestValue</TestProperty>
                </PropertyGroup>
            </Project>
            """;
        File.WriteAllText(consumerTargetsFile, consumerTargets);

        var packageToken = PackageAssembly.GetToken("Prefix.PackageId1");

        var expectedProps = $"""
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">

              <PropertyGroup>
                <NuSealAssembly_{packageToken}>$([MSBuild]::NormalizePath('$(MSBuildThisFileDirectory)', '..', 'tools', 'NuSeal_{packageToken}.dll'))</NuSealAssembly_{packageToken}>
                <NuSealBanner_{packageToken}>

                </NuSealBanner_{packageToken}>
              </PropertyGroup>

              <ItemGroup>
            <Pem_{packageToken} Include="
            {PublicKeyPem}
            " ProductName="ProductA" />
            <Pem_{packageToken} Include="
            {PublicKeyPem}
            " ProductName="ProductB" />
              </ItemGroup>

              <UsingTask
                TaskName="NuSeal.ValidateLicenseTask_{packageToken}"
                AssemblyFile="$(NuSealAssembly_{packageToken})"
                TaskFactory="TaskHostFactory" />


                <PropertyGroup>
                    <TestProperty>PropsTestValue</TestProperty>
                </PropertyGroup>

            </Project>
            """;

        var expectedTargets = $"""
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">

              <Target Name="NuSealValidateLicense_{packageToken}"
                      BeforeTargets="BeforeBuild"
                      Condition="'$(OutputType)' == 'Exe' Or '$(OutputType)' == 'WinExe' Or '$(NuGetProjectStyle)' != 'PackageReference'">

                <NuSeal.ValidateLicenseTask_{packageToken}
                  TargetAssemblyPath="$(TargetPath)"
                  ProjectDirectory="$(MSBuildProjectDirectory)"
                  ProtectedPackageId="Prefix.PackageId1"
                  Pems="@(Pem_{packageToken})"
                  ValidationMode="Error"
                  ValidationScope="Transitive"
                  BannerOnInvalidLicense="$(NuSealBanner_{packageToken})"
                  />

              </Target>


                <PropertyGroup>
                    <TestProperty>TargetsTestValue</TestProperty>
                </PropertyGroup>

            </Project>
            """;

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA", "ProductB"),
            ConsumerPropsFile = consumerPropsFile,
            ConsumerTargetsFile = consumerTargetsFile,
            ValidationMode = "Error",
            ValidationScope = "Transitive",
        };
        var result = task.Execute();

        var generatedProps = File.ReadAllText(Path.Combine(_testDirectory, "Prefix.PackageId1.props"));
        var generatedTargets = File.ReadAllText(Path.Combine(_testDirectory, "Prefix.PackageId1.targets"));
        var expectedPackageAssemblyFile = Path.Combine(_testDirectory, $"NuSeal_{packageToken}.dll");

        result.Should().BeTrue();
        generatedProps.Should().Be(expectedProps);
        generatedTargets.Should().Be(expectedTargets);
        task.NuSealPackageAssembly.Should().Be(expectedPackageAssemblyFile);
        File.Exists(expectedPackageAssemblyFile).Should().BeTrue();
        System.Reflection.AssemblyName.GetAssemblyName(expectedPackageAssemblyFile).Name.Should().Be($"NuSeal_{packageToken}");
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void GeneratesAssetsWithBanner_GivenBannerOnInvalidLicense()
    {
        var packageToken = PackageAssembly.GetToken("Prefix.PackageId1");
        var newLine = Environment.NewLine;

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            BannerOnInvalidLicense = "\r\n      Get a license at https://example.com\r\n        Thank you!\r\n    ",
        };
        var result = task.Execute();

        var generatedProps = File.ReadAllText(Path.Combine(_testDirectory, "Prefix.PackageId1.props"));
        var generatedTargets = File.ReadAllText(Path.Combine(_testDirectory, "Prefix.PackageId1.targets"));

        result.Should().BeTrue();
        generatedProps.Should().Contain($"<NuSealBanner_{packageToken}>{newLine}Get a license at https://example.com{newLine}Thank you!{newLine}    </NuSealBanner_{packageToken}>");
        generatedTargets.Should().Contain($"BannerOnInvalidLicense=\"$(NuSealBanner_{packageToken})\"");
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \r\n  ")]
    public void GeneratesAssetsWithEmptyBanner_GivenNoBannerOnInvalidLicense(string? banner)
    {
        var packageToken = PackageAssembly.GetToken("Prefix.PackageId1");
        var newLine = Environment.NewLine;

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            BannerOnInvalidLicense = banner,
        };
        var result = task.Execute();

        var generatedProps = File.ReadAllText(Path.Combine(_testDirectory, "Prefix.PackageId1.props"));
        var generatedTargets = File.ReadAllText(Path.Combine(_testDirectory, "Prefix.PackageId1.targets"));

        result.Should().BeTrue();
        generatedProps.Should().Contain($"<NuSealBanner_{packageToken}>{newLine}{newLine}    </NuSealBanner_{packageToken}>");
        generatedTargets.Should().Contain($"BannerOnInvalidLicense=\"$(NuSealBanner_{packageToken})\"");
    }

    // The product names, the allowed licenses and the condition are written to the generated assets as they are.
    // A value that breaks the assets breaks the builds of all end users, so it's refused while the package is created.
    [Theory]
    [InlineData("R&D Kit", "'&'")]
    [InlineData("Acme<Toolkit", "'<'")]
    [InlineData("Acme>Toolkit", "'>'")]
    [InlineData("Acme \"Toolkit\"", "'\"'")]
    [InlineData("Acme$(Toolkit)", "'$'")]
    [InlineData("Acme@(Toolkit)", "'@'")]
    [InlineData("100% Toolkit", "'%'")]
    [InlineData("Acme/Toolkit", "'/'")]
    [InlineData("Acme\\Toolkit", "'\\'")]
    [InlineData("Acme:Toolkit", "':'")]
    [InlineData("Acme*", "'*'")]
    [InlineData("Acme?", "'?'")]
    [InlineData("Acme|Toolkit", "'|'")]
    [InlineData("Acme\nToolkit", "U+000A")]
    [InlineData("Acme\tToolkit", "U+0009")]
    public void ReturnsFalse_LogsError_GivenProductNameWithInvalidCharacter(string productName, string expectedCharacter)
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA", productName),
        };

        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        var error = _buildEngine.Errors.Should().ContainSingle().Subject;
        error.Code.Should().Be(NuSealCodes.ProductNameNotValid);
        error.Message.Should().StartWith($"The product name '{productName}' defined in `NuSealPem` contains the character {expectedCharacter}, which is not allowed.");
        error.Message.Should().EndWith("any of these characters: & < > \" $ @ % \\ / : * ? |");
        File.Exists(Path.Combine(_testDirectory, "Prefix.PackageId1.props")).Should().BeFalse();
    }

    [Theory]
    [InlineData("Bob's Free", "'''")]
    [InlineData("\"MIT\"", "'\"'")]
    [InlineData("R&D", "'&'")]
    [InlineData("<MIT", "'<'")]
    [InlineData("MIT>", "'>'")]
    [InlineData("$(License)", "'$'")]
    [InlineData("@(License)", "'@'")]
    [InlineData("MIT 100%", "'%'")]
    [InlineData("AGPL\r\n-3.0", "U+000D")]
    public void ReturnsFalse_LogsError_GivenAllowedLicenseWithInvalidCharacter(string allowedLicense, string expectedCharacter)
    {
        var pemItems = GeneratePemTaskItems("ProductA", "ProductB");
        pemItems[1].SetMetadata("AllowedLicenses", $"MIT;{allowedLicense}");

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = pemItems,
        };

        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        var error = _buildEngine.Errors.Should().ContainSingle().Subject;
        error.Code.Should().Be(NuSealCodes.AllowedLicenseNotValid);
        error.Message.Should().StartWith($"The allowed license '{allowedLicense}' defined in `NuSealPem` contains the character {expectedCharacter}, which is not allowed.");
        error.Message.Should().EndWith("any of these characters: & < > \" ' $ @ %");
        File.Exists(Path.Combine(_testDirectory, "Prefix.PackageId1.props")).Should().BeFalse();
    }

    [Theory]
    [InlineData("'#(A)' == 'x\u0001'", "U+0001")]
    [InlineData("\"'#(A)' == 'x'\u001B\"", "U+001B")]
    public void ReturnsFalse_LogsError_GivenConditionWithControlCharacter(string condition, string expectedCharacter)
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ConsumerCondition = condition,
        };

        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        var error = _buildEngine.Errors.Should().ContainSingle().Subject;
        error.Code.Should().Be(NuSealCodes.ConditionNotValid);
        error.Message.Should().Be($"The condition defined in `NuSealCondition` contains the control character {expectedCharacter}, which is not allowed.");
        File.Exists(Path.Combine(_testDirectory, "Prefix.PackageId1.targets")).Should().BeFalse();
    }

    // The characters that are special in XML are escaped, and MSBuild gets the condition exactly as the author defined it.
    [Theory]
    [InlineData("'#(Version)' < '5'", "'$(Version)' < '5'")]
    [InlineData("'#(Company)' == 'R&D' Or '#(Company)' == '&lt;'", "'$(Company)' == 'R&D' Or '$(Company)' == '&lt;'")]
    [InlineData("#(OutputType.Contains(\"x\"))", "$(OutputType.Contains(\"x\"))")]
    [InlineData("\"'#(Version)' < '5'\"", "'$(Version)' < '5'")]
    public void GeneratesAssetsWithTheConditionAsDefined_GivenConditionWithXmlCharacters(string condition, string expectedCondition)
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ConsumerCondition = condition,
            CheckCondition = true,
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Errors.Should().BeEmpty();

        var targets = System.Xml.Linq.XDocument.Load(Path.Combine(_testDirectory, "Prefix.PackageId1.targets"));
        targets.Descendants().Single(x => x.Name.LocalName == "Target").Attribute("Condition")!.Value.Should().Be(expectedCondition);

        var conditionCheck = System.Xml.Linq.XDocument.Load(task.NuSealConditionCheckFile);
        conditionCheck.Descendants().Single(x => x.Name.LocalName == "Target").Attribute("Condition")!.Value.Should().Be(expectedCondition);
    }

    // The file contains only the condition defined by the author, so the errors of MSBuild are about what the author wrote.
    [Fact]
    public void GeneratesConditionCheckFile_GivenConditionAndCheckCondition()
    {
        var pemItems = GeneratePemTaskItems("ProductA");
        pemItems[0].SetMetadata("AllowedLicenses", "MIT");

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = pemItems,
            ConsumerCondition = "'#(OutputType)' == 'Exe",
            ValidationScope = "Transitive",
            CheckCondition = true,
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Errors.Should().BeEmpty();

        Path.IsPathRooted(task.NuSealConditionCheckFile).Should().BeTrue();
        Path.GetDirectoryName(task.NuSealConditionCheckFile).Should().Be(_testDirectory);
        Path.GetFileName(task.NuSealConditionCheckFile).Should().MatchRegex(@"^Prefix\.PackageId1\.ConditionCheck\.[0-9a-f]{16}\.targets$");

        var conditionCheck = System.Xml.Linq.XDocument.Load(task.NuSealConditionCheckFile);
        var target = conditionCheck.Root!.Elements().Should().ContainSingle().Subject;
        target.Name.LocalName.Should().Be("Target");
        target.Attribute("Name")!.Value.Should().Be("_NuSealConditionCheckTarget");
        target.Attribute("Condition")!.Value.Should().Be("'$(OutputType)' == 'Exe");
        target.HasElements.Should().BeFalse();

        var targets = File.ReadAllText(Path.Combine(_testDirectory, "Prefix.PackageId1.targets"));
        targets.Should().Contain("Condition=\"('$(OutputType)' == 'Exe) And '$(ProductALicense)' != 'MIT'\"");
    }

    // There is nothing to check if the author didn't define a condition; the one we generate is known to be valid.
    [Theory]
    [InlineData(true, null, "Direct")]
    [InlineData(true, "", "Transitive")]
    [InlineData(true, "   ", "Transitive")]
    [InlineData(false, "'#(OutputType)' == 'Exe'", "Direct")]
    public void DoesNotGenerateConditionCheckFile_GivenNoConditionOrNoCheckCondition(bool checkCondition, string? condition, string validationScope)
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ConsumerCondition = condition,
            ValidationScope = validationScope,
            CheckCondition = checkCondition,
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Errors.Should().BeEmpty();
        task.NuSealConditionCheckFile.Should().BeEmpty();
        Directory.GetFiles(_testDirectory, "*ConditionCheck*").Should().BeEmpty();
    }

    // MSBuild keeps the imported files in caches, by name. A changed condition is never checked with the file of the previous one.
    [Fact]
    public void GeneratesConditionCheckFileWithOtherName_GivenOtherCondition()
    {
        string Execute(string condition)
        {
            var task = new GenerateConsumerAssetsTask()
            {
                BuildEngine = _buildEngine,
                ConsumerOutputPath = _testDirectory,
                ConsumerPackageId = "Prefix.PackageId1",
                ConsumerPems = GeneratePemTaskItems("ProductA"),
                ConsumerCondition = condition,
                CheckCondition = true,
            };
            task.Execute().Should().BeTrue();
            return task.NuSealConditionCheckFile;
        }

        var file1 = Execute("'#(OutputType)' == 'Exe'");
        var file2 = Execute("'#(OutputType)' == 'exe'");
        var file3 = Execute("'#(OutputType)' == 'Exe'");

        file2.Should().NotBe(file1);
        file3.Should().Be(file1);
    }

    // Whatever is accepted must produce assets that the end users' builds can load.
    [Theory]
    [InlineData("Acme.Toolkit", "MIT", null)]
    [InlineData("Acme Toolkit+Pro (2)", "Apache-2.0 WITH LLVM-exception;(MIT OR Apache-2.0);GPL-2.0+", "'#(OutputType)' == 'Exe'")]
    [InlineData("O'Reilly Toolkit #1", "AGPL-3.0", "\"'#(OutputType)' == 'Exe' Or '#(OutputType)' == 'WinExe'\"")]
    [InlineData("Ürün_2-β", "", "'#(Version)' > '5' And ##(Compile->Count()) > 0")]
    [InlineData("Product", "MIT", "\r\n      '#(OutputType)' == 'Exe'\r\n      Or '#(OutputType)' == 'WinExe'\r\n    ")]
    public void GeneratesAssetsThatAreValidXml_GivenValuesWithoutInvalidCharacters(string productName, string allowedLicenses, string? condition)
    {
        var pemItems = GeneratePemTaskItems(productName);
        pemItems[0].SetMetadata("AllowedLicenses", allowedLicenses);

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = pemItems,
            ConsumerCondition = condition,
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Errors.Should().BeEmpty();

        var props = System.Xml.Linq.XDocument.Load(Path.Combine(_testDirectory, "Prefix.PackageId1.props"));
        var targets = System.Xml.Linq.XDocument.Load(Path.Combine(_testDirectory, "Prefix.PackageId1.targets"));

        props.Descendants().Single(x => x.Name.LocalName.StartsWith("Pem_")).Attribute("ProductName")!.Value.Should().Be(productName);
        var target = targets.Descendants().Single(x => x.Name.LocalName == "Target");
        foreach (var allowedLicense in allowedLicenses.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            target.Attribute("Condition")!.Value.Should().Contain($"!= '{allowedLicense}'");
        }
    }

    // All arguments are validated before anything is generated, and all problems are reported at once.
    [Fact]
    public void ReportsAllProblems_GivenSeveralArgumentsThatAreNotValid()
    {
        var pemItems = GeneratePemTaskItems("R&D Kit", "ProductB");
        pemItems[1].SetMetadata("AllowedLicenses", "MIT;Bob's Free");

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix..PackageId1",
            ConsumerPems = pemItems,
            ConsumerCondition = "'#(Version)' == '5\u0001'",
            ConsumerPropsFile = Path.Combine(_testDirectory, "missing.props"),
            ValidationMode = "Warn",
            ValidationScope = "All",
        };

        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Errors.Select(x => x.Code).Should().Equal(
            NuSealCodes.PackageIdNotValid,
            NuSealCodes.ProductNameNotValid,
            NuSealCodes.AllowedLicenseNotValid,
            NuSealCodes.ConditionNotValid,
            NuSealCodes.ValidationModeNotValid,
            NuSealCodes.ValidationScopeNotValid,
            NuSealCodes.IncludedFileNotFound);
        Directory.GetFiles(_testDirectory, "Prefix*").Should().BeEmpty();
    }

    [Fact]
    public void ReportsEachPem_GivenSeveralPemsThatAreNotValid()
    {
        var missingPemItem = new TaskItem(Path.Combine(_testDirectory, "missing.pem"));
        missingPemItem.SetMetadata("ProductName", "ProductA");
        var privateKeyFile = Path.Combine(_testDirectory, "private.pem");
        File.WriteAllText(privateKeyFile, RsaKeyGenerator.GeneratePem().PrivateKey);
        var privateKeyItem = new TaskItem(privateKeyFile);

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = [missingPemItem, privateKeyItem],
        };

        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Errors.Select(x => x.Code).Should().Equal(
            NuSealCodes.PemFileNotFound,
            NuSealCodes.PemNotPublicKey,
            NuSealCodes.PemProductNameNotSet);
    }

    [Theory]
    [InlineData("R&D")]
    [InlineData("Prefix..PackageId")]
    [InlineData(".PackageId")]
    [InlineData("PackageId-")]
    [InlineData("Package Id")]
    [InlineData("Package/Id")]
    [InlineData("PackageId\n")]
    [InlineData("A12345678901234567890123456789012345678901234567890123456789012345678901234567890123456789012345678901")]
    public void ReturnsFalse_LogsError_GivenPackageIdThatIsNotValid(string packageId)
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = packageId,
            ConsumerPems = GeneratePemTaskItems("ProductA"),
        };

        var result = task.Execute();

        result.Should().BeFalse();
        var error = _buildEngine.Errors.Should().ContainSingle().Subject;
        error.Code.Should().Be(NuSealCodes.PackageIdNotValid);
        error.Message.Should().StartWith($"The package ID '{packageId}' is not valid.");
        Directory.GetFiles(_testDirectory, "*.props").Should().BeEmpty();
    }

    [Theory]
    [InlineData("Warn")]
    [InlineData("Errors")]
    [InlineData(" Warning ")]
    [InlineData("2")]
    [InlineData("Direct")]
    public void ReturnsFalse_LogsError_GivenValidationModeThatIsNotValid(string validationMode)
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ValidationMode = validationMode,
        };

        var result = task.Execute();

        result.Should().BeFalse();
        var error = _buildEngine.Errors.Should().ContainSingle().Subject;
        error.Code.Should().Be(NuSealCodes.ValidationModeNotValid);
        error.Message.Should().Be($"The value '{validationMode}' of `NuSealValidationMode` is not valid. The available values are: Error, Warning.");
        File.Exists(Path.Combine(_testDirectory, "Prefix.PackageId1.props")).Should().BeFalse();
    }

    [Theory]
    [InlineData("All")]
    [InlineData("Transitiv")]
    [InlineData(" Transitive ")]
    [InlineData("2")]
    [InlineData("Warning")]
    public void ReturnsFalse_LogsError_GivenValidationScopeThatIsNotValid(string validationScope)
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ValidationScope = validationScope,
        };

        var result = task.Execute();

        result.Should().BeFalse();
        var error = _buildEngine.Errors.Should().ContainSingle().Subject;
        error.Code.Should().Be(NuSealCodes.ValidationScopeNotValid);
        error.Message.Should().Be($"The value '{validationScope}' of `NuSealValidationScope` is not valid. The available values are: Direct, Transitive.");
        File.Exists(Path.Combine(_testDirectory, "Prefix.PackageId1.props")).Should().BeFalse();
    }

    // An empty value means the default. The case is ignored, as MSBuild does in the conditions.
    [Theory]
    [InlineData(null, null, "Error", "Direct")]
    [InlineData("", "", "Error", "Direct")]
    [InlineData("  ", "  ", "Error", "Direct")]
    [InlineData("Error", "Direct", "Error", "Direct")]
    [InlineData("warning", "transitive", "Warning", "Transitive")]
    [InlineData("WARNING", "TRANSITIVE", "Warning", "Transitive")]
    public void GeneratesAssets_GivenValidValidationModeAndScope(string? validationMode, string? validationScope, string expectedMode, string expectedScope)
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ValidationMode = validationMode,
            ValidationScope = validationScope,
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Errors.Should().BeEmpty();
        var targets = File.ReadAllText(Path.Combine(_testDirectory, "Prefix.PackageId1.targets"));
        targets.Should().Contain($"ValidationMode=\"{expectedMode}\"").And.Contain($"ValidationScope=\"{expectedScope}\"");
    }

    // A file that doesn't exist is not ignored. The package would be created without the content the author expects to be there.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReturnsFalse_LogsError_GivenIncludedFileThatDoesNotExist(bool isPropsFile)
    {
        var file = Path.Combine(_testDirectory, "missing.xml");

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ConsumerPropsFile = isPropsFile ? file : null,
            ConsumerTargetsFile = isPropsFile ? null : file,
        };

        var result = task.Execute();

        result.Should().BeFalse();
        var error = _buildEngine.Errors.Should().ContainSingle().Subject;
        error.Code.Should().Be(NuSealCodes.IncludedFileNotFound);
        error.Message.Should().Be($"The file '{file}' defined in `{(isPropsFile ? "NuSealIncludePropsFile" : "NuSealIncludeTargetsFile")}` does not exist.");
        File.Exists(Path.Combine(_testDirectory, "Prefix.PackageId1.props")).Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("this is not xml")]
    [InlineData("<Project><PropertyGroup></Project>")]
    [InlineData("<Project></Project><Project></Project>")]
    [InlineData("<Root><PropertyGroup /></Root>")]
    [InlineData("<Project><PropertyGroup><A>R&D</A></PropertyGroup></Project>")]
    public void ReturnsFalse_LogsError_GivenIncludedFileThatIsNotValid(string content)
    {
        var file = Path.Combine(_testDirectory, "custom.targets");
        File.WriteAllText(file, content);

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ConsumerTargetsFile = file,
        };

        var result = task.Execute();

        result.Should().BeFalse();
        var error = _buildEngine.Errors.Should().ContainSingle().Subject;
        error.Code.Should().Be(NuSealCodes.IncludedFileNotValid);
        error.Message.Should().StartWith($"The file '{file}' defined in `NuSealIncludeTargetsFile` is not a valid MSBuild file. ");
        File.Exists(Path.Combine(_testDirectory, "Prefix.PackageId1.targets")).Should().BeFalse();
    }

    [Theory]
    [InlineData("<Project />")]
    [InlineData("<Project></Project>")]
    [InlineData("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Project xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\n  <PropertyGroup><A>R&amp;D</A></PropertyGroup>\n</Project>")]
    public void GeneratesAssetsThatAreValidXml_GivenValidIncludedFiles(string content)
    {
        var file = Path.Combine(_testDirectory, "custom.xml");
        File.WriteAllText(file, content);

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ConsumerPropsFile = file,
            ConsumerTargetsFile = file,
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Errors.Should().BeEmpty();
        System.Xml.Linq.XDocument.Load(Path.Combine(_testDirectory, "Prefix.PackageId1.props")).Root!.Name.LocalName.Should().Be("Project");
        System.Xml.Linq.XDocument.Load(Path.Combine(_testDirectory, "Prefix.PackageId1.targets")).Root!.Name.LocalName.Should().Be("Project");
    }

    // The merge is done on the text of the files. If it ever produces something that is not valid,
    // we fail instead of creating a package that breaks the builds of the end users.
    [Fact]
    public void ReturnsFalse_LogsError_GivenIncludedFileThatCanNotBeMerged()
    {
        var file = Path.Combine(_testDirectory, "custom.props");
        File.WriteAllText(file, "<!-- <Project> -->\n<Project><PropertyGroup><A>1</A></PropertyGroup></Project>");

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ConsumerPropsFile = file,
        };

        var result = task.Execute();

        result.Should().BeFalse();
        var error = _buildEngine.Errors.Should().ContainSingle().Subject;
        error.Code.Should().Be(NuSealCodes.AssetsGenerationFailed);
        error.Message.Should().Contain("The generated file 'Prefix.PackageId1.props' is not a valid MSBuild file.");
        File.Exists(Path.Combine(_testDirectory, "Prefix.PackageId1.props")).Should().BeFalse();
        File.Exists(Path.Combine(_testDirectory, "Prefix.PackageId1.targets")).Should().BeFalse();
    }

    // The content of the included files is packed exactly as the author wrote it.
    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void GeneratesAssetsWithIdenticalContent_GivenIncludedFiles(string lineEnding)
    {
        var propsContent = "\n  <!-- R&D </Target> -->\n  <PropertyGroup>\n\t<CustomProperty   Condition='\"a\" == \"a\"'\n                    Label = \"x\">a > b</CustomProperty >\n  </PropertyGroup>\n".Replace("\n", lineEnding);
        var targetsContent = "\n  <Target Name='CustomTarget'\n          AfterTargets=\"Build\">\n    <Message Text=\"line1&#xA;line2\"   Importance='high'/>\n  </Target>\n".Replace("\n", lineEnding);

        var propsFile = Path.Combine(_testDirectory, "custom.props");
        var targetsFile = Path.Combine(_testDirectory, "custom.targets");
        File.WriteAllText(propsFile, $"<?xml version=\"1.0\" encoding=\"utf-8\"?>{lineEnding}<Project xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">{propsContent}</Project>{lineEnding}");
        File.WriteAllText(targetsFile, $"<Project>{targetsContent}</Project>");

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems("ProductA"),
            ConsumerPropsFile = propsFile,
            ConsumerTargetsFile = targetsFile,
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Errors.Should().BeEmpty();
        File.ReadAllText(Path.Combine(_testDirectory, "Prefix.PackageId1.props")).Should().Contain($"{propsContent}{lineEnding}</Project>");
        File.ReadAllText(Path.Combine(_testDirectory, "Prefix.PackageId1.targets")).Should().Contain($"{targetsContent}{lineEnding}</Project>");
    }

    // The whitespace around the product name is not part of it.
    [Theory]
    [InlineData(" ProductA")]
    [InlineData("ProductA ")]
    [InlineData("\r\n    ProductA\r\n  ")]
    public void GeneratesAssetsWithTrimmedProductName(string productName)
    {
        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = GeneratePemTaskItems(productName),
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Errors.Should().BeEmpty();
        File.ReadAllText(Path.Combine(_testDirectory, "Prefix.PackageId1.props")).Should().Contain("ProductName=\"ProductA\"");
    }

    // The list of the allowed licenses may be formatted in several lines. The whitespace around the names is not part of them.
    [Fact]
    public void GeneratesAssetsWithTrimmedAllowedLicenses()
    {
        var pemItems = GeneratePemTaskItems("ProductA");
        pemItems[0].SetMetadata("AllowedLicenses", " AGPL-3.0;\r\n    MIT ; ;Apache-2.0 WITH LLVM-exception");

        var task = new GenerateConsumerAssetsTask()
        {
            BuildEngine = _buildEngine,
            ConsumerOutputPath = _testDirectory,
            ConsumerPackageId = "Prefix.PackageId1",
            ConsumerPems = pemItems,
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Errors.Should().BeEmpty();
        File.ReadAllText(Path.Combine(_testDirectory, "Prefix.PackageId1.targets")).Should().Contain(
            "Condition=\"'$(ProductALicense)' != 'AGPL-3.0' And '$(ProductALicense)' != 'MIT' And '$(ProductALicense)' != 'Apache-2.0 WITH LLVM-exception'\"");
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

    private ITaskItem[] GeneratePemTaskItems(params string[] productNames)
    {
        return productNames.Select(productName =>
        {
            var path = Path.Combine(_testDirectory, $"{Guid.NewGuid()}.pem");
            File.WriteAllText(path, PublicKeyPem);
            var taskItem = new TaskItem(path);
            if (!string.IsNullOrWhiteSpace(productName))
            {
                taskItem.SetMetadata("ProductName", productName);
            }
            return taskItem;
        }).ToArray();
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
}
