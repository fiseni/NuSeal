using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Tests;

public sealed class ValidateLicenseTaskTests : IDisposable
{
    private readonly RsaPemPair _rsaPemPair;
    private readonly TestBuildEngine _buildEngine;
    private readonly string _tempDir;
    private readonly string _targetAssemblyPath;
    private readonly List<string> _environmentVariables = [];

    public ValidateLicenseTaskTests()
    {
        _rsaPemPair = RsaKeyGenerator.GeneratePem();
        _buildEngine = new TestBuildEngine();
        _tempDir = Path.Combine(Path.GetTempPath(), $"NuSealTests_{Guid.NewGuid()}");
        Directory.CreateDirectory(_tempDir);
        _targetAssemblyPath = Path.Combine(_tempDir, "MainApp.dll");
        File.WriteAllText(_targetAssemblyPath, "Dummy content");
    }

    [Fact]
    public void ReturnsTrue_GivenValidLicense()
    {
        var productName = "TestProduct";
        CreateValidLicense(productName);

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsWarning_GivenNoLicenseAndWarningMode()
    {
        var productName = "TestProduct";

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Warning",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.LicenseNotFound);
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsFalse_LogsError_GivenNoLicenseAndErrorMode()
    {
        var productName = "TestProduct";

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.LicenseNotFound);
    }

    [Fact]
    public void ReturnsTrue_LogsMessage_GivenNoPems()
    {
        var productName = "TestProduct";
        CreateValidLicense(productName);

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = Array.Empty<ITaskItem>(),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        AssertSingleHighImportanceMessage(NuSealCodes.ValidationArgumentsNotValid);
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsWarning_GivenWarningMode_ExpiredWithinGracePeriodLicense()
    {
        var productName = "TestProduct";

        var licenseParameters = new LicenseParameters
        {
            ProductName = productName,
            PrivateKeyPem = _rsaPemPair.PrivateKey,
            ExpirationDate = DateTime.UtcNow.AddDays(-1),
            GracePeriodInDays = 7
        };

        CreateLicense(licenseParameters);

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Warning",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.LicenseExpiredWithinGracePeriod);
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsWarning_GivenErrorMode_ExpiredWithinGracePeriodLicense()
    {
        var productName = "TestProduct";

        var licenseParameters = new LicenseParameters
        {
            ProductName = productName,
            PrivateKeyPem = _rsaPemPair.PrivateKey,
            ExpirationDate = DateTime.UtcNow.AddDays(-1),
            GracePeriodInDays = 7
        };

        CreateLicense(licenseParameters);

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.LicenseExpiredWithinGracePeriod);
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsWarning_GivenWarningMode_ExpiredOutsideGracePeriodLicense()
    {
        var productName = "TestProduct";

        var licenseParameters = new LicenseParameters
        {
            ProductName = productName,
            PrivateKeyPem = _rsaPemPair.PrivateKey,
            ExpirationDate = DateTime.UtcNow.AddDays(-10),
            GracePeriodInDays = 1
        };

        CreateLicense(licenseParameters);

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Warning",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.LicenseExpired);
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsFalse_LogsError_GivenErrorMode_ExpiredOutsideGracePeriodLicense()
    {
        var productName = "TestProduct";

        var licenseParameters = new LicenseParameters
        {
            ProductName = productName,
            PrivateKeyPem = _rsaPemPair.PrivateKey,
            ExpirationDate = DateTime.UtcNow.AddDays(-10),
            GracePeriodInDays = 1
        };

        CreateLicense(licenseParameters);

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.LicenseExpired);
    }

    [Fact]
    public void ReturnsTrue_LogsMessage_GivenNullTargetAssemblyPath()
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = null!,
            ProtectedPackageId = "x",
            Pems = GeneratePemTaskItems("x"),
            ValidationMode = "x",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        AssertSingleHighImportanceMessage(NuSealCodes.ValidationArgumentsNotValid);
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsMessage_GivenEmptyTargetAssemblyPath()
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = "",
            ProtectedPackageId = "x",
            Pems = GeneratePemTaskItems("x"),
            ValidationMode = "x",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        AssertSingleHighImportanceMessage(NuSealCodes.ValidationArgumentsNotValid);
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsMessage_GivenWhitespaceTargetAssemblyPath()
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = "  ",
            ProtectedPackageId = "x",
            Pems = GeneratePemTaskItems("x"),
            ValidationMode = "x",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        AssertSingleHighImportanceMessage(NuSealCodes.ValidationArgumentsNotValid);
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsMessage_GivenNullProtectedPackageId()
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = "x",
            ProtectedPackageId = null!,
            Pems = GeneratePemTaskItems("x"),
            ValidationMode = "x",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        AssertSingleHighImportanceMessage(NuSealCodes.ValidationArgumentsNotValid);
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsMessage_GivenEmptyProtectedPackageId()
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = "x",
            ProtectedPackageId = "",
            Pems = GeneratePemTaskItems("x"),
            ValidationMode = "x",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        AssertSingleHighImportanceMessage(NuSealCodes.ValidationArgumentsNotValid);
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsMessage_GivenWhitespaceProtectedPackageId()
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = "x",
            ProtectedPackageId = "  ",
            Pems = GeneratePemTaskItems("x"),
            ValidationMode = "x",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        AssertSingleHighImportanceMessage(NuSealCodes.ValidationArgumentsNotValid);
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsMessage_GivenNullPems()
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = "x",
            ProtectedPackageId = "x",
            Pems = null!,
            ValidationMode = "x",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        AssertSingleHighImportanceMessage(NuSealCodes.ValidationArgumentsNotValid);
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsMessage_GivenEmptyPems()
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = "x",
            ProtectedPackageId = "x",
            Pems = Array.Empty<ITaskItem>(),
            ValidationMode = "x",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        AssertSingleHighImportanceMessage(NuSealCodes.ValidationArgumentsNotValid);
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsMessage_GivenNullValidationMode()
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = "x",
            ProtectedPackageId = "x",
            Pems = GeneratePemTaskItems("x"),
            ValidationMode = null!,
        };

        var result = task.Execute();

        result.Should().BeTrue();
        AssertSingleHighImportanceMessage(NuSealCodes.ValidationArgumentsNotValid);
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsMessage_GivenEmptyValidationMode()
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = "x",
            ProtectedPackageId = "x",
            Pems = GeneratePemTaskItems("x"),
            ValidationMode = "",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        AssertSingleHighImportanceMessage(NuSealCodes.ValidationArgumentsNotValid);
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_LogsMessage_GivenWhitespaceValidationMode()
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = "x",
            ProtectedPackageId = "x",
            Pems = GeneratePemTaskItems("x"),
            ValidationMode = "  ",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        AssertSingleHighImportanceMessage(NuSealCodes.ValidationArgumentsNotValid);
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    // The validation scope is accepted, but it's not used by the validation; the scope is applied while the assets are generated.
    // A missing or unknown value must not be a reason to skip the validation.
    [Theory]
    [InlineData("Direct")]
    [InlineData("Transitive")]
    [InlineData("x")]
    [InlineData("")]
    [InlineData(null)]
    public void ValidatesLicense_GivenAnyValidationScope(string? validationScope)
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = "Error",
            ValidationScope = validationScope!,
        };

        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.LicenseNotFound);
    }

    // The project directory is an additional location to search for the license; the output directory tree is always searched.
    // A missing value must not be a reason to skip the validation.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ValidatesLicense_GivenNoProjectDirectory(string? projectDirectory)
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = projectDirectory!,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = "Error",
        };

        var resultWithoutLicense = task.Execute();

        resultWithoutLicense.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.LicenseNotFound);

        _buildEngine.Errors.Clear();
        CreateValidLicense("TestProduct");

        var resultWithLicense = task.Execute();

        resultWithLicense.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_GivenValidLicenseInProjectTree_WhenOutputIsOutsideOfProjectTree()
    {
        var productName = "TestProduct";
        var (projectDirectory, targetAssemblyPath) = CreateProjectWithOutputOutsideOfProjectTree();
        CreateValidLicense(productName, Directory.GetParent(projectDirectory)!.FullName);

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = targetAssemblyPath,
            ProjectDirectory = projectDirectory,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_GivenInvalidLicenseInOutputTree_AndValidLicenseInProjectTree()
    {
        var productName = "TestProduct";
        var (projectDirectory, targetAssemblyPath) = CreateProjectWithOutputOutsideOfProjectTree();
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(targetAssemblyPath)!, $"{productName}.lic"), "not-a-license");
        CreateValidLicense(productName, projectDirectory);

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = targetAssemblyPath,
            ProjectDirectory = projectDirectory,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsFalse_LogsError_GivenInvalidLicenseInProjectTree()
    {
        var productName = "TestProduct";
        var (projectDirectory, targetAssemblyPath) = CreateProjectWithOutputOutsideOfProjectTree();
        File.WriteAllText(Path.Combine(projectDirectory, $"{productName}.lic"), "not-a-license");

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = targetAssemblyPath,
            ProjectDirectory = projectDirectory,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.LicenseNotValid);
    }

    [Fact]
    public void ReturnsFalse_LogsError_GivenNoLicenseInOutputTreeNorProjectTree()
    {
        var productName = "TestProduct";
        var (projectDirectory, targetAssemblyPath) = CreateProjectWithOutputOutsideOfProjectTree();

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = targetAssemblyPath,
            ProjectDirectory = projectDirectory,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeFalse();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().ContainSingle().Which.Code.Should().Be(NuSealCodes.LicenseNotFound);
    }

    // A missing license and a license that is not valid are different problems for the end user.
    // They are reported with different codes, and the message tells what to do or which file is the problem.
    [Theory]
    [InlineData("Error")]
    [InlineData("Warning")]
    public void ReportsLicenseNotFound_WithTheExpectedFileNames_GivenNoLicense(string validationMode)
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("ProductA", "ProductB"),
            ValidationMode = validationMode,
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic(validationMode);
        result.Should().Be(validationMode == "Warning");
        code.Should().Be(NuSealCodes.LicenseNotFound);
        message.Should().Contain("'TestPackageId'").And.Contain("'ProductA.lic' or 'ProductB.lic'");
    }

    [Theory]
    [InlineData("Error")]
    [InlineData("Warning")]
    public void ReportsLicenseNotValid_WithTheLicenseFile_GivenFileThatIsNotALicense(string validationMode)
    {
        var licenseFile = Path.Combine(_tempDir, "TestProduct.lic");
        File.WriteAllText(licenseFile, "not-a-license");

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = validationMode,
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic(validationMode);
        result.Should().Be(validationMode == "Warning");
        code.Should().Be(NuSealCodes.LicenseNotValid);
        message.Should().Contain("'TestPackageId'").And.Contain($"'{licenseFile}'");
    }

    [Fact]
    public void ReportsLicenseNotValid_GivenLicenseOfAnotherProduct()
    {
        // A properly signed license, but for another product.
        var license = License.Create(new LicenseParameters { ProductName = "OtherProduct", PrivateKeyPem = _rsaPemPair.PrivateKey });
        File.WriteAllText(Path.Combine(_tempDir, "TestProduct.lic"), license);

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeFalse();
        GetSingleDiagnostic("Error").Code.Should().Be(NuSealCodes.LicenseNotValid);
    }

    [Fact]
    public void ReportsLicenseNotValid_GivenLicenseSignedWithAnotherKey()
    {
        var otherKey = RsaKeyGenerator.GeneratePem();
        var license = License.Create(new LicenseParameters { ProductName = "TestProduct", PrivateKeyPem = otherKey.PrivateKey });
        File.WriteAllText(Path.Combine(_tempDir, "TestProduct.lic"), license);

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeFalse();
        GetSingleDiagnostic("Error").Code.Should().Be(NuSealCodes.LicenseNotValid);
    }

    [Fact]
    public void ReportsLicenseExpired_WithTheLicenseFile()
    {
        var license = License.Create(new LicenseParameters
        {
            ProductName = "TestProduct",
            PrivateKeyPem = _rsaPemPair.PrivateKey,
            ExpirationDate = DateTime.UtcNow.AddDays(-10),
        });
        var licenseFile = Path.Combine(_tempDir, "TestProduct.lic");
        File.WriteAllText(licenseFile, license);

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic("Error");
        result.Should().BeFalse();
        code.Should().Be(NuSealCodes.LicenseExpired);
        message.Should().Contain("'TestPackageId'").And.Contain($"'{licenseFile}'");
    }

    // If there are several license files and none of them is valid, we report the one that is closest to a valid license.
    // An expired license tells more to the end user than a file that is not a license at all.
    [Fact]
    public void ReportsTheLicenseClosestToValid_GivenSeveralLicensesThatAreNotValid()
    {
        var (projectDirectory, targetAssemblyPath) = CreateProjectWithOutputOutsideOfProjectTree();
        var outputTreeLicenseFile = Path.Combine(Path.GetDirectoryName(targetAssemblyPath)!, "TestProduct.lic");
        var projectTreeLicenseFile = Path.Combine(projectDirectory, "TestProduct.lic");
        File.WriteAllText(outputTreeLicenseFile, "not-a-license");
        File.WriteAllText(projectTreeLicenseFile, License.Create(new LicenseParameters
        {
            ProductName = "TestProduct",
            PrivateKeyPem = _rsaPemPair.PrivateKey,
            ExpirationDate = DateTime.UtcNow.AddDays(-10),
        }));

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = targetAssemblyPath,
            ProjectDirectory = projectDirectory,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic("Error");
        result.Should().BeFalse();
        code.Should().Be(NuSealCodes.LicenseExpired);
        message.Should().Contain($"'{projectTreeLicenseFile}'").And.NotContain(outputTreeLicenseFile);
    }

    // The same file is usually found through both trees (the output is inside of the project directory). It's reported once.
    [Fact]
    public void ReportsOnce_GivenLicenseFoundThroughBothTrees()
    {
        var projectDirectory = Path.Combine(_tempDir, "App");
        var outputDirectory = Path.Combine(projectDirectory, "bin", "Debug");
        Directory.CreateDirectory(outputDirectory);
        var targetAssemblyPath = Path.Combine(outputDirectory, "MainApp.dll");
        File.WriteAllText(targetAssemblyPath, "Dummy content");
        File.WriteAllText(Path.Combine(projectDirectory, "TestProduct.lic"), "not-a-license");

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = targetAssemblyPath,
            ProjectDirectory = projectDirectory,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeFalse();
        GetSingleDiagnostic("Error").Code.Should().Be(NuSealCodes.LicenseNotValid);
    }

    // The authors may define a banner that is displayed if the license is not valid.
    // It's part of the error or the warning we report, on a new line after our message.
    [Theory]
    [InlineData("Error")]
    [InlineData("Warning")]
    public void ReportsLicenseNotFound_WithTheBanner_GivenBanner(string validationMode)
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = validationMode,
            BannerOnInvalidLicense = "Get a license at https://example.com\nThank you!",
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic(validationMode);
        result.Should().Be(validationMode == "Warning");
        code.Should().Be(NuSealCodes.LicenseNotFound);
        message.Should().EndWith($"to the content of the license.{Environment.NewLine}Get a license at https://example.com\nThank you!");
    }

    [Theory]
    [InlineData("Error")]
    [InlineData("Warning")]
    public void ReportsLicenseNotValid_WithTheBanner_GivenBanner(string validationMode)
    {
        var licenseFile = Path.Combine(_tempDir, "TestProduct.lic");
        File.WriteAllText(licenseFile, "not-a-license");

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = validationMode,
            BannerOnInvalidLicense = "Get a license at https://example.com",
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic(validationMode);
        result.Should().Be(validationMode == "Warning");
        code.Should().Be(NuSealCodes.LicenseNotValid);
        message.Should().EndWith($"License file: '{licenseFile}'.{Environment.NewLine}Get a license at https://example.com");
    }

    [Theory]
    [InlineData("Error")]
    [InlineData("Warning")]
    public void ReportsLicenseExpired_WithTheBanner_GivenBanner(string validationMode)
    {
        CreateLicense(new LicenseParameters
        {
            ProductName = "TestProduct",
            PrivateKeyPem = _rsaPemPair.PrivateKey,
            ExpirationDate = DateTime.UtcNow.AddDays(-10),
        });
        var licenseFile = Path.Combine(_tempDir, "TestProduct.lic");

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = validationMode,
            BannerOnInvalidLicense = "Get a license at https://example.com",
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic(validationMode);
        result.Should().Be(validationMode == "Warning");
        code.Should().Be(NuSealCodes.LicenseExpired);
        message.Should().EndWith($"License file: '{licenseFile}'.{Environment.NewLine}Get a license at https://example.com");
    }

    // The license is still accepted within the grace period. It's not an invalid license.
    [Fact]
    public void ReportsWithoutBanner_GivenLicenseExpiredWithinGracePeriod()
    {
        CreateLicense(new LicenseParameters
        {
            ProductName = "TestProduct",
            PrivateKeyPem = _rsaPemPair.PrivateKey,
            ExpirationDate = DateTime.UtcNow.AddDays(-1),
            GracePeriodInDays = 7,
        });

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = "Error",
            BannerOnInvalidLicense = "Get a license at https://example.com",
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic("Warning");
        result.Should().BeTrue();
        code.Should().Be(NuSealCodes.LicenseExpiredWithinGracePeriod);
        message.Should().NotContain("Get a license");
    }

    [Fact]
    public void ReportsNothing_GivenValidLicenseAndBanner()
    {
        CreateValidLicense("TestProduct");

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = "Error",
            BannerOnInvalidLicense = "Get a license at https://example.com",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n    \r\n  ")]
    public void ReportsWithoutBanner_GivenNoBanner(string? banner)
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = "Error",
            BannerOnInvalidLicense = banner!,
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic("Error");
        result.Should().BeFalse();
        code.Should().Be(NuSealCodes.LicenseNotFound);
        message.Should().EndWith("to the content of the license.");
    }

    // The banner is the value of a multi-line property in the generated assets; it's surrounded by line breaks and the indentation of the closing tag.
    // They are not part of the banner.
    [Fact]
    public void ReportsWithTheTrimmedBanner_GivenBannerSurroundedByWhitespace()
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = "Error",
            BannerOnInvalidLicense = "\n+-----+\n| Buy |\n+-----+\n\nhttps://example.com\n\n    ",
        };

        task.Execute();

        var (_, message) = GetSingleDiagnostic("Error");
        message.Should().EndWith($"to the content of the license.{Environment.NewLine}+-----+\n| Buy |\n+-----+\n\nhttps://example.com");
    }

    // The banner is a literal text, it's never used as a format string.
    [Fact]
    public void ReportsWithTheBannerAsItIs_GivenBannerWithBraces()
    {
        var banner = "{0} {1} {2} {3} {name} {{escaped}} { } }{";

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct"),
            ValidationMode = "Error",
            BannerOnInvalidLicense = banner,
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic("Error");
        result.Should().BeFalse();
        code.Should().Be(NuSealCodes.LicenseNotFound);
        message.Should().EndWith($"to the content of the license.{Environment.NewLine}{banner}");
    }

    // The end users may provide the content of the license in an environment variable, instead of a license file (e.g. in CI environments).
    // The name of the variable is the product name followed by "License".
    [Fact]
    public void ReturnsTrue_GivenValidLicenseInEnvironmentVariable()
    {
        var productName = CreateProductWithLicenseVariable(x => CreateValidLicenseContent(x));

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_GivenValidLicenseInEnvironmentVariable_GivenProductNameNotValidAsVariableName()
    {
        var productName = $"Acme.Toolkit {Guid.NewGuid():N}";
        SetEnvironmentVariable(productName.Replace('.', '_').Replace(' ', '_') + "License", CreateValidLicenseContent(productName));

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    // A valid license in any of the locations is sufficient.
    [Fact]
    public void ReturnsTrue_GivenValidLicenseInEnvironmentVariable_AndInvalidLicenseFile()
    {
        var productName = CreateProductWithLicenseVariable(x => CreateValidLicenseContent(x));
        File.WriteAllText(Path.Combine(_tempDir, $"{productName}.lic"), "not-a-license");

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_GivenInvalidLicenseInEnvironmentVariable_AndValidLicenseFile()
    {
        var productName = CreateProductWithLicenseVariable(_ => "not-a-license");
        CreateValidLicense(productName);

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnsTrue_GivenValidLicenseInEnvironmentVariableOfAnyProduct()
    {
        var productName = CreateProductWithLicenseVariable(x => CreateValidLicenseContent(x));

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("TestProduct", productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Messages.Should().BeEmpty();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Error")]
    [InlineData("Warning")]
    public void ReportsLicenseNotFound_WithTheExpectedVariableNames_GivenNoLicense(string validationMode)
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems("ProductA", "Product.B"),
            ValidationMode = validationMode,
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic(validationMode);
        result.Should().Be(validationMode == "Warning");
        code.Should().Be(NuSealCodes.LicenseNotFound);
        message.Should().Be(
            "No license found for the NuGet package 'TestPackageId'. " +
            "Place the license file 'ProductA.lic' or 'Product.B.lic' in the project directory, or in any of its parent directories. " +
            "Alternatively, set the environment variable 'ProductALicense' or 'Product_BLicense' to the content of the license.");
    }

    // A variable that is defined but empty is the same as no variable; e.g. a secret that is not available to the CI workflow.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ReportsLicenseNotFound_GivenEnvironmentVariableWithoutContent(string value)
    {
        var productName = CreateProductWithLicenseVariable(_ => value);

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        result.Should().BeFalse();
        GetSingleDiagnostic("Error").Code.Should().Be(NuSealCodes.LicenseNotFound);
    }

    [Theory]
    [InlineData("Error")]
    [InlineData("Warning")]
    public void ReportsLicenseNotValid_WithTheEnvironmentVariable_GivenVariableThatIsNotALicense(string validationMode)
    {
        var productName = CreateProductWithLicenseVariable(_ => "not-a-license");

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = validationMode,
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic(validationMode);
        result.Should().Be(validationMode == "Warning");
        code.Should().Be(NuSealCodes.LicenseNotValid);
        message.Should().Be($"The license for the NuGet package 'TestPackageId' is not valid. Environment variable: '{productName}License'.");
    }

    [Fact]
    public void ReportsLicenseExpired_WithTheEnvironmentVariable()
    {
        var productName = CreateProductWithLicenseVariable(x => CreateExpiredLicenseContent(x));

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic("Error");
        result.Should().BeFalse();
        code.Should().Be(NuSealCodes.LicenseExpired);
        message.Should().Be($"The license for the NuGet package 'TestPackageId' has expired. Please renew your license. Environment variable: '{productName}License'.");
    }

    [Fact]
    public void ReportsLicenseExpiredWithinGracePeriod_WithTheEnvironmentVariable()
    {
        var productName = CreateProductWithLicenseVariable(x => License.Create(new LicenseParameters
        {
            ProductName = x,
            PrivateKeyPem = _rsaPemPair.PrivateKey,
            ExpirationDate = DateTime.UtcNow.AddDays(-1),
            GracePeriodInDays = 7,
        }));

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic("Warning");
        result.Should().BeTrue();
        code.Should().Be(NuSealCodes.LicenseExpiredWithinGracePeriod);
        message.Should().EndWith($"Please renew your license soon. Environment variable: '{productName}License'.");
    }

    // The license closest to a valid license is reported, wherever it's found.
    [Fact]
    public void ReportsTheEnvironmentVariable_GivenExpiredLicenseInEnvironmentVariable_AndFileThatIsNotALicense()
    {
        var productName = CreateProductWithLicenseVariable(x => CreateExpiredLicenseContent(x));
        var licenseFile = Path.Combine(_tempDir, $"{productName}.lic");
        File.WriteAllText(licenseFile, "not-a-license");

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic("Error");
        result.Should().BeFalse();
        code.Should().Be(NuSealCodes.LicenseExpired);
        message.Should().Contain($"Environment variable: '{productName}License'").And.NotContain(licenseFile);
    }

    [Fact]
    public void ReportsTheLicenseFile_GivenExpiredLicenseFile_AndEnvironmentVariableThatIsNotALicense()
    {
        var productName = CreateProductWithLicenseVariable(_ => "not-a-license");
        var licenseFile = Path.Combine(_tempDir, $"{productName}.lic");
        File.WriteAllText(licenseFile, CreateExpiredLicenseContent(productName));

        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProjectDirectory = _tempDir,
            ProtectedPackageId = "TestPackageId",
            Pems = GeneratePemTaskItems(productName),
            ValidationMode = "Error",
        };

        var result = task.Execute();

        var (code, message) = GetSingleDiagnostic("Error");
        result.Should().BeFalse();
        code.Should().Be(NuSealCodes.LicenseExpired);
        message.Should().Contain($"License file: '{licenseFile}'").And.NotContain("Environment variable");
    }

    // We don't break the end users' builds for our own failures, not even if they treat warnings as errors.
    // So, it's a message and not a warning. The importance is high, so it's shown with the default verbosity.
    [Theory]
    [InlineData("Error")]
    [InlineData("Warning")]
    public void ReturnsTrue_LogsMessage_GivenUnexpectedFailure(string validationMode)
    {
        var task = new ValidateLicenseTask
        {
            BuildEngine = _buildEngine,
            TargetAssemblyPath = _targetAssemblyPath,
            ProtectedPackageId = "TestPackageId",
            Pems = [new ThrowingTaskItem()],
            ValidationMode = validationMode,
        };

        var result = task.Execute();

        result.Should().BeTrue();
        _buildEngine.Warnings.Should().BeEmpty();
        _buildEngine.Errors.Should().BeEmpty();
        var message = AssertSingleHighImportanceMessage(NuSealCodes.ValidationFailed);
        message.Should().Contain("'TestPackageId'").And.Contain("Something went wrong");
    }

    private string? AssertSingleHighImportanceMessage(string code)
    {
        var message = _buildEngine.Messages.Should().ContainSingle().Subject;
        message.Code.Should().Be(code);
        message.Importance.Should().Be(MessageImportance.High);
        return message.Message;
    }

    private (string? Code, string? Message) GetSingleDiagnostic(string severity)
    {
        _buildEngine.Messages.Should().BeEmpty();

        if (severity == "Warning")
        {
            _buildEngine.Errors.Should().BeEmpty();
            var warning = _buildEngine.Warnings.Should().ContainSingle().Subject;
            return (warning.Code, warning.Message);
        }

        _buildEngine.Warnings.Should().BeEmpty();
        var error = _buildEngine.Errors.Should().ContainSingle().Subject;
        return (error.Code, error.Message);
    }

    private sealed class ThrowingTaskItem : ITaskItem
    {
        public string ItemSpec { get; set; } = "public-key";
        public System.Collections.ICollection MetadataNames => Array.Empty<string>();
        public int MetadataCount => 0;
        public string GetMetadata(string metadataName) => throw new InvalidOperationException("Something went wrong");
        public void SetMetadata(string metadataName, string metadataValue) { }
        public void RemoveMetadata(string metadataName) { }
        public void CopyMetadataTo(ITaskItem destinationItem) { }
        public System.Collections.IDictionary CloneCustomMetadata() => new Dictionary<string, string>();
    }

    // The project is in "{temp}/src/App" and the output in "{temp}/out"; neither tree contains the other.
    private (string ProjectDirectory, string TargetAssemblyPath) CreateProjectWithOutputOutsideOfProjectTree()
    {
        var projectDirectory = Path.Combine(_tempDir, "src", "App");
        var outputDirectory = Path.Combine(_tempDir, "out");
        Directory.CreateDirectory(projectDirectory);
        Directory.CreateDirectory(outputDirectory);
        var targetAssemblyPath = Path.Combine(outputDirectory, "MainApp.dll");
        File.WriteAllText(targetAssemblyPath, "Dummy content");
        return (projectDirectory, targetAssemblyPath);
    }

    private void CreateValidLicense(string productName)
        => CreateValidLicense(productName, _tempDir);

    private void CreateValidLicense(string productName, string directory)
    {
        var licenseParams = new LicenseParameters
        {
            ProductName = productName,
            PrivateKeyPem = _rsaPemPair.PrivateKey,
        };
        var license = License.Create(licenseParams);
        var licenseFilePath = Path.Combine(directory, $"{productName}.lic");
        File.WriteAllText(licenseFilePath, license);
    }

    private string CreateValidLicenseContent(string productName)
        => License.Create(new LicenseParameters { ProductName = productName, PrivateKeyPem = _rsaPemPair.PrivateKey });

    private string CreateExpiredLicenseContent(string productName)
        => License.Create(new LicenseParameters
        {
            ProductName = productName,
            PrivateKeyPem = _rsaPemPair.PrivateKey,
            ExpirationDate = DateTime.UtcNow.AddDays(-10),
        });

    // The environment variables are shared by all tests in the process, and the tests run in parallel.
    // So, the tests that need a license variable use a product of their own.
    private string CreateProductWithLicenseVariable(Func<string, string> createLicense)
    {
        var productName = $"Product{Guid.NewGuid():N}";
        SetEnvironmentVariable($"{productName}License", createLicense(productName));
        return productName;
    }

    private void SetEnvironmentVariable(string name, string value)
    {
        _environmentVariables.Add(name);
        Environment.SetEnvironmentVariable(name, value);
    }

    private void CreateLicense(LicenseParameters licenseParameters)
    {
        var license = License.Create(licenseParameters);
        var licenseFilePath = Path.Combine(_tempDir, $"{licenseParameters.ProductName}.lic");
        File.WriteAllText(licenseFilePath, license);
    }

    private ITaskItem[] GeneratePemTaskItems(params string[] productNames)
    {
        return productNames.Select(productName =>
        {
            var taskItem = new TaskItem(_rsaPemPair.PublicKey);
            taskItem.SetMetadata("ProductName", productName);
            return taskItem;
        }).ToArray();
    }

    public void Dispose()
    {
        foreach (var name in _environmentVariables)
        {
            Environment.SetEnvironmentVariable(name, null);
        }

        try
        {
            Directory.Delete(_tempDir, true);
        }
        catch
        {
        }
    }
}
