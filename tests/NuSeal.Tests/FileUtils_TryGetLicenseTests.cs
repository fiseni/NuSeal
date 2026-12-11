namespace Tests;

public sealed class FileUtils_TryGetLicenseTests : IDisposable
{
    private readonly string _testRootDirectory;
    private readonly string _subDirectory;
    private readonly string _subSubDirectory;
    private readonly string _targetAssemblyPath;
    private readonly string _productName;

    public FileUtils_TryGetLicenseTests()
    {
        // Create a unique test directory structure for each test run
        _testRootDirectory = Path.Combine(Path.GetTempPath(), $"NuSealTests_{Guid.NewGuid()}");
        _subDirectory = Path.Combine(_testRootDirectory, "SubDir");
        _subSubDirectory = Path.Combine(_subDirectory, "SubSubDir");

        Directory.CreateDirectory(_testRootDirectory);
        Directory.CreateDirectory(_subDirectory);
        Directory.CreateDirectory(_subSubDirectory);

        _targetAssemblyPath = Path.Combine(_subSubDirectory, "TargetAssembly.dll");
        File.WriteAllText(_targetAssemblyPath, "dummy content");

        _productName = "TestProduct";
    }

    [Fact]
    public void ReturnsThePathOfTheLicenseFile_GivenLicenseFileInParentDirectory()
    {
        var licenseFilePath = Path.Combine(_testRootDirectory, $"{_productName}.lic");
        File.WriteAllText(licenseFilePath, "license-content");

        var result = FileUtils.TryGetLicense(_targetAssemblyPath, _productName, out var licenseFile);

        result.Should().BeTrue();
        licenseFile!.Content.Should().Be("license-content");
        licenseFile.Location.Should().Be(licenseFilePath);
    }

    // The license is validated before the build; the output directory may not exist yet.
    [Fact]
    public void ReturnsTrue_GivenLicenseFileInParentDirectory_AndDirectoryThatDoesNotExist()
    {
        var licenseFilePath = Path.Combine(_testRootDirectory, $"{_productName}.lic");
        File.WriteAllText(licenseFilePath, "license-content");
        var targetAssemblyPath = Path.Combine(_subDirectory, "bin", "Release", "net10.0", "TargetAssembly.dll");

        var result = FileUtils.TryGetLicense(targetAssemblyPath, _productName, out var licenseFile);

        result.Should().BeTrue();
        licenseFile!.Location.Should().Be(licenseFilePath);
    }

    [Fact]
    public void ReturnsFalse_GivenNoLicenseFile()
    {
        var result = FileUtils.TryGetLicense(_targetAssemblyPath, _productName, out var licenseFile);

        result.Should().BeFalse();
        licenseFile.Should().BeNull();
    }

    [Fact]
    public void ReturnsTrue_GivenLicenseFileInSameDirectory()
    {
        var licenseContent = "license-content";
        var licenseFilePath = Path.Combine(_subSubDirectory, $"{_productName}.lic");
        File.WriteAllText(licenseFilePath, licenseContent);

        var result = FileUtils.TryGetLicense(_targetAssemblyPath, _productName, out var licenseFile);

        result.Should().BeTrue();
        licenseFile!.Content.Should().Be(licenseContent);
    }

    [Fact]
    public void ReturnsTrue_GivenLicenseFileInParentDirectory()
    {
        var licenseContent = "license-content";
        var licenseFilePath = Path.Combine(_subDirectory, $"{_productName}.lic");
        File.WriteAllText(licenseFilePath, licenseContent);

        var result = FileUtils.TryGetLicense(_targetAssemblyPath, _productName, out var licenseFile);

        result.Should().BeTrue();
        licenseFile!.Content.Should().Be(licenseContent);
    }

    [Fact]
    public void ReturnsTrue_GivenLicenseFileInRootDirectory()
    {
        var licenseContent = "license-content";
        var licenseFilePath = Path.Combine(_testRootDirectory, $"{_productName}.lic");
        File.WriteAllText(licenseFilePath, licenseContent);

        var result = FileUtils.TryGetLicense(_targetAssemblyPath, _productName, out var licenseFile);

        result.Should().BeTrue();
        licenseFile!.Content.Should().Be(licenseContent);
    }

    [Fact]
    public void ReturnsFirstLicenseFound_GivenMultipleLicenseFiles()
    {
        var licenseContentRoot = "license-content-root";
        var licenseContentParent = "license-content-parent";
        var licenseContentSame = "license-content-same";

        File.WriteAllText(Path.Combine(_testRootDirectory, $"{_productName}.lic"), licenseContentRoot);
        File.WriteAllText(Path.Combine(_subDirectory, $"{_productName}.lic"), licenseContentParent);
        File.WriteAllText(Path.Combine(_subSubDirectory, $"{_productName}.lic"), licenseContentSame);

        var result = FileUtils.TryGetLicense(_targetAssemblyPath, _productName, out var licenseFile);

        result.Should().BeTrue();
        // Should find the one in the same directory first
        licenseFile!.Content.Should().Be(licenseContentSame);
    }

    [Fact]
    public void TrimsLicenseContent_GivenLicenseWithWhitespace()
    {
        var licenseContent = "  license-content-with-whitespace  \r\n  ";
        var licenseFilePath = Path.Combine(_subSubDirectory, $"{_productName}.lic");
        File.WriteAllText(licenseFilePath, licenseContent);

        var result = FileUtils.TryGetLicense(_targetAssemblyPath, _productName, out var licenseFile);

        result.Should().BeTrue();
        licenseFile!.Content.Should().Be("license-content-with-whitespace");
    }

    [Fact]
    public void ReturnsFalse_GivenInvalidTargetAssemblyPath()
    {
        var invalidPath = Path.Combine(_subSubDirectory, "NonExistent.dll");

        var result = FileUtils.TryGetLicense(invalidPath, _productName, out var licenseFile);

        result.Should().BeFalse();
        licenseFile.Should().BeNull();
    }

    [Fact]
    public void ReturnsFalse_GivenNullTargetAssemblyPath()
    {
        var result = FileUtils.TryGetLicense(null!, _productName, out var licenseFile);

        result.Should().BeFalse();
        licenseFile.Should().BeNull();
    }

    [Fact]
    public void ReturnsFalse_GivenEmptyTargetAssemblyPath()
    {
        var result = FileUtils.TryGetLicense("", _productName, out var licenseFile);

        result.Should().BeFalse();
        licenseFile.Should().BeNull();
    }

    [Fact]
    public void UsesProductNameForLicenseFile_GivenDifferentProductNames()
    {
        var licenseContent = "license-content";
        var otherProductName = "OtherProduct";

        // Create license file for a different product
        File.WriteAllText(Path.Combine(_subSubDirectory, $"{otherProductName}.lic"), licenseContent);

        var result = FileUtils.TryGetLicense(_targetAssemblyPath, _productName, out var licenseFile);

        result.Should().BeFalse();
        licenseFile.Should().BeNull();
    }

    [Fact]
    public void ReturnsFalse_GivenEmptyProductName()
    {
        var licenseContent = "license-content";
        // Create license file with empty name
        File.WriteAllText(Path.Combine(_subSubDirectory, ".lic"), licenseContent);

        var result = FileUtils.TryGetLicense(_targetAssemblyPath, "", out var licenseFile);

        result.Should().BeFalse();
        licenseFile.Should().BeNull();
    }

    [Fact]
    public void TryGetLicenseFromDirectory_ReturnsTrue_GivenLicenseFileInSameDirectory()
    {
        var licenseContent = "license-content";
        File.WriteAllText(Path.Combine(_subSubDirectory, $"{_productName}.lic"), licenseContent);

        var result = FileUtils.TryGetLicenseFromDirectory(_subSubDirectory, _productName, out var licenseFile);

        result.Should().BeTrue();
        licenseFile!.Content.Should().Be(licenseContent);
    }

    [Fact]
    public void TryGetLicenseFromDirectory_ReturnsTrue_GivenLicenseFileInParentDirectory()
    {
        var licenseContent = "license-content";
        File.WriteAllText(Path.Combine(_testRootDirectory, $"{_productName}.lic"), licenseContent);

        var result = FileUtils.TryGetLicenseFromDirectory(_subSubDirectory, _productName, out var licenseFile);

        result.Should().BeTrue();
        licenseFile!.Content.Should().Be(licenseContent);
    }

    [Fact]
    public void TryGetLicenseFromDirectory_ReturnsFalse_GivenLicenseFileInChildDirectory()
    {
        File.WriteAllText(Path.Combine(_subSubDirectory, $"{_productName}.lic"), "license-content");

        var result = FileUtils.TryGetLicenseFromDirectory(_subDirectory, _productName, out var licenseFile);

        result.Should().BeFalse();
        licenseFile.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void TryGetLicenseFromDirectory_ReturnsFalse_GivenNoDirectory(string? directory)
    {
        var result = FileUtils.TryGetLicenseFromDirectory(directory, _productName, out var licenseFile);

        result.Should().BeFalse();
        licenseFile.Should().BeNull();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_testRootDirectory, true);
        }
        catch
        {
        }
    }
}
