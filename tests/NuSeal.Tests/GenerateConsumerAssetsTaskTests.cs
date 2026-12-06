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
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.OutputPathNotSet);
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
                      AfterTargets="AfterBuild"
                      Condition="'$(OutputType)' == 'Exe' Or '$(OutputType)' == 'WinExe'">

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
